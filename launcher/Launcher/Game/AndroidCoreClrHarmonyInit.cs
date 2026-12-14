#nullable enable
using Android.App;
using HarmonyLib;
using Mono.Cecil;
using MonoMod.Core.Platforms;
using MonoMod.Core.Platforms.Memory;
using MonoMod.Utils;
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace Launcher.Game;

/// <summary>
/// Bootstraps MonoMod.Core 1.4+ / Harmony 3 on .NET 11 CoreCLR for Android (Bionic).
///
/// MonoMod.Core's stock LinuxSystem assumes glibc (__errno_location, glibc _SC_PAGESIZE=30,
/// and dropping an embedded .so into /tmp/mm-exhelper.so.XXXXXX), and PlatformTriple.CreateCurrentSystem()
/// throws NotImplementedException for OSKind.Android. This class installs an Android Bionic
/// ISystem backed by our NDK-built libmm_exhelper.so in NativeLibraryDir before Harmony initializes.
/// </summary>
internal static class AndroidCoreClrHarmonyInit
{
    private static int _initialized;

    public static void EnsureInitialized()
    {
        if (System.Threading.Interlocked.Exchange(ref _initialized, 1) != 0)
            return;

        Console.WriteLine($"[CoreCLR] Runtime: {RuntimeInformation.FrameworkDescription}, OS: {RuntimeInformation.OSDescription}, Arch: {RuntimeInformation.ProcessArchitecture}");
        Console.WriteLine($"[CoreCLR] MonoMod PlatformDetection: OS={PlatformDetection.OS}, Arch={PlatformDetection.Architecture}, Runtime={PlatformDetection.Runtime}");

        // Only needed when running on CoreCLR + Android (MonoMod throws NotImplementedException for OSKind.Android).
        var system = new AndroidBionicSystem();
        var arch = PlatformTriple.CreateCurrentArchitecture(system);
        system.SetArchitecture(arch);
        var runtime = PlatformTriple.CreateCurrentRuntime(system, arch);
        var triple = new PlatformTriple(arch, system, runtime);
        PlatformTriple.SetPlatformTriple(triple);

        Console.WriteLine($"[CoreCLR] PlatformTriple installed: {triple.HostTriple} ({arch.GetType().Name}, {system.GetType().Name}, {runtime.GetType().Name})");

        // Fix MonoMod.Utils 25.x bug: Extensions.Is(MemberReference, MemberInfo) checks minfo.DeclaringType
        // BEFORE unwrapping TypeSpecification/IModifierType (e.g. modreq(IsVolatile) on a nested enum field
        // like MonoGameAndroidGameView._internalState), causing ResolveReflection to return null.
        PatchMonoModExtensionsIs();
    }

    private static void PatchMonoModExtensionsIs()
    {
        try
        {
            var isMethod = typeof(MonoMod.Utils.Extensions).GetMethod(
                nameof(MonoMod.Utils.Extensions.Is),
                BindingFlags.Public | BindingFlags.Static,
                binder: null,
                types: new[] { typeof(MemberReference), typeof(MemberInfo) },
                modifiers: null);
            var prefix = typeof(AndroidCoreClrHarmonyInit).GetMethod(
                nameof(Prefix_MonoModExtensionsIs),
                BindingFlags.NonPublic | BindingFlags.Static);
            if (isMethod != null && prefix != null)
            {
                var h = new Harmony("AndroidCoreClrFix");
                h.Patch(isMethod, prefix: new HarmonyMethod(prefix));
                Console.WriteLine("[CoreCLR] Patched MonoMod.Utils.Extensions.Is for modreq/modopt nested types");
            }
        }
        catch (Exception ex)
        {
            Console.WriteLine($"[CoreCLR] Warning: failed to patch MonoMod.Utils.Extensions.Is: {ex}");
        }
    }

    private static void Prefix_MonoModExtensionsIs(ref MemberReference? mref)
    {
        while (mref is IModifierType mod)
            mref = mod.ElementType;
    }

    private static class Bionic
    {
        public const int PROT_NONE = 0;
        public const int PROT_READ = 1;
        public const int PROT_WRITE = 2;
        public const int PROT_EXEC = 4;

        public const int MAP_PRIVATE = 0x02;
        public const int MAP_ANONYMOUS = 0x20;
        public const int MAP_FIXED_NOREPLACE = 0x100000;

        public const int O_CLOEXEC = 0x80000;

        public const int EPERM = 1;
        public const int EAGAIN = 11;
        public const int ENOMEM = 12;
        public const int EACCES = 13;
        public const int EFAULT = 14;
        public const int ENOSYS = 38;

        [DllImport("libc", EntryPoint = "__errno")]
        private static extern unsafe int* __errno();

        public static unsafe int Errno => *__errno();

        [DllImport("libc", EntryPoint = "read")]
        public static extern nint Read(int fd, nint buf, nint count);

        [DllImport("libc", EntryPoint = "write")]
        public static extern nint Write(int fd, nint buf, nint count);

        [DllImport("libc", EntryPoint = "pipe2")]
        public static extern unsafe int Pipe2(int* pipefd, int flags);

        [DllImport("libc", EntryPoint = "mmap")]
        public static extern nint Mmap(nint addr, nuint length, int prot, int flags, int fd, nint offset);

        [DllImport("libc", EntryPoint = "munmap")]
        public static extern int Munmap(nint addr, nuint length);

        [DllImport("libc", EntryPoint = "mprotect")]
        public static extern int Mprotect(nint addr, nuint len, int prot);

        [DllImport("libc", EntryPoint = "mincore")]
        public static extern unsafe int Mincore(nint addr, nuint len, byte* vec);
    }

    private sealed class AndroidBionicSystem : ISystem
    {
        private readonly Abi _defaultAbi;
        private readonly nint _pageSize;
        private readonly AndroidMmapAllocator _allocator;
        private readonly object _nehLock = new();
        private IArchitecture? _arch;
        private AndroidNativeExceptionHelper? _neh;

        public OSKind Target => OSKind.Android;
        public SystemFeature Features => SystemFeature.RWXPages | SystemFeature.RXPages;
        public Abi? DefaultAbi => _defaultAbi;
        public IMemoryAllocator MemoryAllocator => _allocator;

        public INativeExceptionHelper? NativeExceptionHelper
        {
            get
            {
                if (_neh != null)
                    return _neh;
                lock (_nehLock)
                {
                    _neh ??= CreateNativeExceptionHelper();
                    return _neh;
                }
            }
        }

        public AndroidBionicSystem()
        {
            _pageSize = Environment.SystemPageSize;
            _allocator = new AndroidMmapAllocator(_pageSize);

            var sysVType = typeof(PlatformTriple).Assembly.GetType("MonoMod.Core.Platforms.Systems.SystemVABI", throwOnError: true)!;
            var archKind = PlatformDetection.Architecture;
            if (archKind == ArchitectureKind.Arm64)
            {
                var classify = (Classifier)Delegate.CreateDelegate(
                    typeof(Classifier),
                    sysVType.GetMethod("ClassifyARM64", BindingFlags.Public | BindingFlags.Static)!);
                _defaultAbi = new Abi(
                    new[] { SpecialArgumentKind.ThisPointer, SpecialArgumentKind.UserArguments },
                    classify,
                    ReturnsReturnBuffer: false);
            }
            else if (archKind == ArchitectureKind.x86_64)
            {
                var classify = (Classifier)Delegate.CreateDelegate(
                    typeof(Classifier),
                    sysVType.GetMethod("ClassifyAMD64", BindingFlags.Public | BindingFlags.Static)!);
                _defaultAbi = new Abi(
                    new[] { SpecialArgumentKind.ReturnBuffer, SpecialArgumentKind.ThisPointer, SpecialArgumentKind.UserArguments },
                    classify,
                    ReturnsReturnBuffer: true);
            }
            else
            {
                throw new PlatformNotSupportedException($"Unsupported Android architecture: {archKind}");
            }
        }

        public void SetArchitecture(IArchitecture value)
        {
            _arch = value;
        }

        public IEnumerable<LoadedModule> EnumerateLoadedModules()
        {
            var seen = new Dictionary<string, (nint start, nint end)>(StringComparer.Ordinal);
            using var reader = new StreamReader("/proc/self/maps");
            string? line;
            while ((line = reader.ReadLine()) != null)
            {
                // Format: start-end perms offset dev inode pathname
                int dash = line.IndexOf('-');
                if (dash <= 0)
                    continue;
                int space1 = line.IndexOf(' ', dash + 1);
                if (space1 <= dash + 1)
                    continue;

                if (!ulong.TryParse(line.AsSpan(0, dash), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out ulong start))
                    continue;
                if (!ulong.TryParse(line.AsSpan(dash + 1, space1 - dash - 1), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out ulong end))
                    continue;

                // Find 6th column (pathname)
                int col = 1;
                int pos = space1;
                while (pos < line.Length && col < 5)
                {
                    while (pos < line.Length && line[pos] == ' ') pos++;
                    while (pos < line.Length && line[pos] != ' ') pos++;
                    col++;
                }
                while (pos < line.Length && line[pos] == ' ') pos++;
                if (pos >= line.Length)
                    continue;

                string path = line.Substring(pos);
                if (path.Length == 0 || path[0] != '/')
                    continue;

                if (seen.TryGetValue(path, out var range))
                {
                    nint s = (nint)Math.Min((ulong)range.start, start);
                    nint e = (nint)Math.Max((ulong)range.end, end);
                    seen[path] = (s, e);
                }
                else
                {
                    seen[path] = ((nint)start, (nint)end);
                }
            }

            foreach (var kvp in seen)
            {
                yield return new LoadedModule((ulong)kvp.Value.start, kvp.Key, (ulong)(kvp.Value.end - kvp.Value.start));
            }
        }

        public IEnumerable<string?> EnumerateLoadedModuleFiles()
        {
            foreach (var mod in EnumerateLoadedModules())
                yield return mod.FileName;
        }

        public nint GetSizeOfReadableMemory(nint start, nint guess)
        {
            nint page = _allocator.RoundDownToPageBoundary(start);
            if (!AndroidMmapAllocator.PageReadable(page))
                return 0;

            page += _pageSize;
            nint readable = page - start;
            while (readable < guess)
            {
                if (!AndroidMmapAllocator.PageReadable(page))
                    return readable;
                readable += _pageSize;
                page += _pageSize;
            }
            return readable;
        }

        public unsafe void PatchData(PatchTargetKind patchKind, nint patchTarget, ReadOnlySpan<byte> data, Span<byte> backup)
        {
            if (patchKind == PatchTargetKind.Executable)
                Protect(patchTarget, data.Length, Bionic.PROT_READ | Bionic.PROT_WRITE | Bionic.PROT_EXEC);
            else
                Protect(patchTarget, data.Length, Bionic.PROT_READ | Bionic.PROT_WRITE);

            var span = new Span<byte>((void*)patchTarget, data.Length);
            span.TryCopyTo(backup);
            data.CopyTo(span);

            if (patchKind == PatchTargetKind.Executable)
                FlushInstructionCache(patchTarget, (nuint)span.Length);
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        public unsafe void FlushInstructionCache(nint address, nuint size)
        {
            if (NativeExceptionHelper is AndroidNativeExceptionHelper helper)
                helper.ClearCache((void*)address, size);
        }

        public nint GetNativeJitHookConfig(uint runtimeId, int runtimeMajMin)
        {
            throw new NotImplementedException();
        }

        private void Protect(nint addr, nint size, int prot)
        {
            nint page = _allocator.RoundDownToPageBoundary(addr);
            size += addr - page;
            if (Bionic.Mprotect(page, (nuint)size, prot) != 0)
                throw new Win32Exception(Bionic.Errno, $"mprotect(0x{page:X}, {size}, {prot}) failed");
        }

        private AndroidNativeExceptionHelper CreateNativeExceptionHelper()
        {
            if (_arch == null)
                throw new InvalidOperationException("IArchitecture not initialized on AndroidBionicSystem");

            string? nativeLibDir = Application.Context?.ApplicationInfo?.NativeLibraryDir;
            string? extractedPath = !string.IsNullOrEmpty(nativeLibDir)
                ? Path.Combine(nativeLibDir, "libmm_exhelper.so")
                : null;
            string libPath = !string.IsNullOrEmpty(extractedPath) && File.Exists(extractedPath)
                ? extractedPath
                : "libmm_exhelper.so";

            Console.WriteLine($"[CoreCLR] Loading MonoMod exhelper from: {libPath}");
            if (!NativeLibrary.TryLoad(libPath, out nint handle))
            {
                string? apkPath = Application.Context?.ApplicationInfo?.SourceDir;
                string abi = _arch.Target == ArchitectureKind.Arm64 ? "arm64-v8a" : "x86_64";
                string apkLib = !string.IsNullOrEmpty(apkPath) ? $"{apkPath}!/lib/{abi}/libmm_exhelper.so" : "libmm_exhelper.so";
                Console.WriteLine($"[CoreCLR] Fallback loading MonoMod exhelper from: {apkLib}");
                handle = NativeLibrary.Load(apkLib);
            }
            try
            {
                nint getExPtr = NativeLibrary.GetExport(handle, "eh_get_exception_ptr");
                nint m2n = NativeLibrary.GetExport(handle, "eh_managed_to_native");
                nint n2m = NativeLibrary.GetExport(handle, "eh_native_to_managed");
                nint clearCache = 0;
                if (_arch.Target == ArchitectureKind.Arm64)
                    clearCache = NativeLibrary.GetExport(handle, "mmh_clear_cache");
                else
                    NativeLibrary.TryGetExport(handle, "mmh_clear_cache", out clearCache);

                return new AndroidNativeExceptionHelper(_arch, getExPtr, m2n, n2m, clearCache);
            }
            catch
            {
                NativeLibrary.Free(handle);
                throw;
            }
        }
    }

    private sealed class AndroidNativeExceptionHelper : INativeExceptionHelper
    {
        private readonly IArchitecture _arch;
        private readonly nint _getExPtr;
        private readonly nint _m2n;
        private readonly nint _n2m;
        private readonly nint _clearCache;

        public unsafe GetExceptionSlot GetExceptionSlot => () => ((delegate* unmanaged[Cdecl]<nint*>)_getExPtr)();

        public AndroidNativeExceptionHelper(IArchitecture arch, nint getExPtr, nint m2n, nint n2m, nint clearCache)
        {
            _arch = arch;
            _getExPtr = getExPtr;
            _m2n = m2n;
            _n2m = n2m;
            _clearCache = clearCache;
        }

        public nint CreateManagedToNativeHelper(nint target, out IDisposable? handle)
        {
            var mem = _arch.CreateSpecialEntryStub(_m2n, target);
            handle = mem;
            return mem.BaseAddress;
        }

        public nint CreateNativeToManagedHelper(nint target, out IDisposable? handle)
        {
            var mem = _arch.CreateSpecialEntryStub(_n2m, target);
            handle = mem;
            return mem.BaseAddress;
        }

        public unsafe void ClearCache(void* addr, nuint size)
        {
            if (_clearCache != 0)
                ((delegate* unmanaged[Cdecl]<void*, nuint, void>)_clearCache)(addr, size);
        }
    }

    private sealed class AndroidMmapAllocator : PagedMemoryAllocator
    {
        private static readonly int PipeReadFd;
        private static readonly int PipeWriteFd;
        private bool _canTestPageAllocation = true;

        unsafe static AndroidMmapAllocator()
        {
            int* fds = stackalloc int[2];
            if (Bionic.Pipe2(fds, Bionic.O_CLOEXEC) == -1)
                throw new Win32Exception(Bionic.Errno, "pipe2 failed for AndroidMmapAllocator");
            PipeReadFd = fds[0];
            PipeWriteFd = fds[1];
        }

        public AndroidMmapAllocator(nint pageSize) : base(pageSize) { }

        public static unsafe bool PageReadable(nint page)
        {
            if (Bionic.Write(PipeWriteFd, page, 1) == -1)
            {
                int err = Bionic.Errno;
                if (err == Bionic.EFAULT)
                    return false;
                throw new Win32Exception(err, $"write(2) page probe failed with errno={err}");
            }
            byte b = 0;
            if (Bionic.Read(PipeReadFd, (nint)(&b), 1) == -1)
                throw new Win32Exception(Bionic.Errno, "read(2) page probe cleanup failed");
            return true;
        }

        private unsafe bool TryCheckPageAllocated(nint page, out bool isAllocated)
        {
            byte vec = 0;
            if (Bionic.Mincore(page, 1, &vec) == -1)
            {
                int err = Bionic.Errno;
                switch (err)
                {
                    case Bionic.EAGAIN:
                        return TryCheckPageAllocated(page, out isAllocated);
                    case Bionic.ENOMEM:
                        isAllocated = false;
                        return true;
                    case Bionic.ENOSYS:
                    case Bionic.EACCES:
                    case Bionic.EPERM:
                        isAllocated = true;
                        return false;
                    default:
                        isAllocated = true;
                        return false;
                }
            }
            isAllocated = true;
            return true;
        }

        protected override bool TryAllocateNewPage(AllocationRequest request, [MaybeNullWhen(false)] out IAllocatedMemory allocated)
        {
            int prot = Bionic.PROT_READ | Bionic.PROT_WRITE | (request.Executable ? Bionic.PROT_EXEC : 0);
            nint addr = Bionic.Mmap(0, (nuint)PageSize, prot, Bionic.MAP_PRIVATE | Bionic.MAP_ANONYMOUS, -1, 0);
            if (addr == -1 || addr == 0)
            {
                allocated = null;
                return false;
            }

            var page = new Page(this, addr, (uint)PageSize, request.Executable);
            InsertAllocatedPage(page);
            if (!page.TryAllocate((uint)request.Size, (uint)request.Alignment, out var alloc))
            {
                RegisterForCleanup(page);
                allocated = null;
                return false;
            }
            allocated = alloc;
            return true;
        }

        protected override bool TryAllocateNewPage(PositionedAllocationRequest request, nint targetPage, nint lowPageBound, nint highPageBound, [MaybeNullWhen(false)] out IAllocatedMemory allocated)
        {
            if (!_canTestPageAllocation)
            {
                allocated = null;
                return false;
            }

            int prot = Bionic.PROT_READ | Bionic.PROT_WRITE | (request.Base.Executable ? Bionic.PROT_EXEC : 0);
            nint pagesNeeded = request.Base.Size / PageSize + 1;
            nint low = targetPage - PageSize;
            nint high = targetPage;
            nint chosen = -1;

            while (low >= lowPageBound || high <= highPageBound)
            {
                if (high <= highPageBound)
                {
                    bool allFree = true;
                    for (nint i = 0; i < pagesNeeded; i++)
                    {
                        if (!TryCheckPageAllocated(high + PageSize * i, out bool isAlloc))
                        {
                            _canTestPageAllocation = false;
                            allocated = null;
                            return false;
                        }
                        if (isAlloc)
                        {
                            high += PageSize;
                            allFree = false;
                            break;
                        }
                    }
                    if (allFree)
                    {
                        chosen = high;
                        break;
                    }
                }

                if (low >= lowPageBound)
                {
                    bool allFree = true;
                    for (nint i = 0; i < pagesNeeded; i++)
                    {
                        if (!TryCheckPageAllocated(low + PageSize * i, out bool isAlloc))
                        {
                            _canTestPageAllocation = false;
                            allocated = null;
                            return false;
                        }
                        if (isAlloc)
                        {
                            low -= PageSize;
                            allFree = false;
                            break;
                        }
                    }
                    if (allFree)
                    {
                        chosen = low;
                        break;
                    }
                }
            }

            if (chosen == -1)
            {
                allocated = null;
                return false;
            }

            nint addr = Bionic.Mmap(chosen, (nuint)PageSize, prot, Bionic.MAP_PRIVATE | Bionic.MAP_ANONYMOUS | Bionic.MAP_FIXED_NOREPLACE, -1, 0);
            if (addr == -1 || addr == 0)
            {
                allocated = null;
                return false;
            }

            var page = new Page(this, addr, (uint)PageSize, request.Base.Executable);
            InsertAllocatedPage(page);
            if (!page.TryAllocate((uint)request.Base.Size, (uint)request.Base.Alignment, out var alloc))
            {
                RegisterForCleanup(page);
                allocated = null;
                return false;
            }

            if (alloc.BaseAddress < request.LowBound || alloc.BaseAddress + alloc.Size >= request.HighBound)
            {
                alloc.Dispose();
                allocated = null;
                return false;
            }

            allocated = alloc;
            return true;
        }

        protected override bool TryFreePage(Page page, [NotNullWhen(false)] out string? errorMsg)
        {
            if (Bionic.Munmap(page.BaseAddr, page.Size) != 0)
            {
                errorMsg = new Win32Exception(Bionic.Errno).Message;
                return false;
            }
            errorMsg = null;
            return true;
        }
    }
}
