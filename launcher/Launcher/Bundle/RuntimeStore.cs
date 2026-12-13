using System;
using System.IO;
using System.IO.Compression;
using System.Threading;

namespace Launcher.Provisioning;

internal sealed class RuntimeStore(string root, long appCode)
{
    string Prefix => Path.Combine(root, appCode.ToString());
    string Pending => Path.Combine(Prefix, "pending");
    string Trial => Path.Combine(Prefix, "trial");
    string Active => Path.Combine(Prefix, "active");
    string Slot(int version) => Path.Combine(Prefix, version.ToString());
    internal int Version { get; private set; }
    internal int PendingVersion => ReadVersion(Pending);
    internal string? DirectoryPath => Version > 0 ? Slot(Version) : null;

    static int ReadVersion(string path) => File.Exists(path) ? int.Parse(File.ReadAllText(path)) : 0;

    internal void Stage(string archive, int version, CancellationToken token)
    {
        if (version <= Version || PendingVersion != 0 || File.Exists(Trial))
            throw new InvalidDataException("Incompatible runtime version.");
        using var zip = ZipFile.OpenRead(archive);
        if (zip.GetEntry("smapi.zip") is null || zip.Entries.Count > 2)
            throw new InvalidDataException("Missing runtime files.");
        string slot = Slot(version);
        if (Directory.Exists(slot))
            Directory.Delete(slot, true);
        Directory.CreateDirectory(slot);
        foreach (var entry in zip.Entries)
        {
            token.ThrowIfCancellationRequested();
            if (entry.FullName is not ("smapi.zip" or "game-assemblies.zip") || entry.Length is <= 0 or > 128 * 1024 * 1024)
                throw new InvalidDataException("Invalid runtime file.");
            string path = Path.Combine(slot, entry.FullName);
            entry.ExtractToFile(path);
            using var nested = ZipFile.OpenRead(path);
            if (nested.Entries.Count == 0)
                throw new InvalidDataException("Empty runtime file.");
        }
        token.ThrowIfCancellationRequested();
        File.WriteAllText(Pending + ".new", version.ToString());
        File.Move(Pending + ".new", Pending);
    }

    internal void BeginLaunch()
    {
        if (!Directory.Exists(root))
            return;
        // A trial left behind never reached the title screen. Keep the last working slot.
        foreach (string path in Directory.GetDirectories(root))
            if (path != Prefix)
                Directory.Delete(path, true);
        if (!Directory.Exists(Prefix))
            return;
        File.Delete(Trial);
        int active = ReadVersion(Active);
        Version = active;
        if (PendingVersion > active)
        {
            File.Move(Pending, Trial);
            Version = ReadVersion(Trial);
        }
        foreach (string path in Directory.GetDirectories(Prefix))
            if (path != Slot(active) && path != DirectoryPath)
                Directory.Delete(path, true);
    }

    internal void ConfirmLaunch()
    {
        if (File.Exists(Trial))
            File.Move(Trial, Active, true);
    }
}
