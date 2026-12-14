using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Threading.Tasks;
using StardewModdingAPI.Framework;
using StardewModdingAPI.Internal;

namespace StardewModdingAPI.Mobile;
internal class AndroidModFixManager
{
    class OnModLoadedCallbackList
    {
        List<Action<Assembly>> callbackList = new();
        public void InvokeAll(Assembly asm)
        {
            foreach (var callback in this.callbackList)
            {
                callback.Invoke(asm);
            }
        }

        internal void AddCallback(Action<Assembly> callback)
        {
            this.callbackList.Add(callback);
        }

        internal void EnqueueAll(Queue<(Action<Assembly> Callback, Assembly Asm)> queue, Assembly asm)
        {
            foreach (var callback in this.callbackList)
                queue.Enqueue((callback, asm));
        }
    }
    Dictionary<string, OnModLoadedCallbackList> OnModLoadedRegistry = new();
    Dictionary<string, OnModLoadedCallbackList> OnModLoadedDeferredRegistry = new();
    readonly Queue<(Action<Assembly> Callback, Assembly Asm)> DeferredInGameQueue = new();
    readonly Queue<Action> DeferredCoreActions = new();
    readonly object DeferredQueueLock = new();
    public static AndroidModFixManager Instance { get; private set; }
    public IMonitor monitor;
    AndroidModFixManager()
    {
        Instance = this;
        this.monitor = SCore.Instance.SMAPIMonitor;
    }

    public static AndroidModFixManager Init()
    {
        Instance = new();
        AppDomain.CurrentDomain.AssemblyLoad += CurrentDomain_AssemblyLoad;

        return Instance;
    }

    static void CurrentDomain_AssemblyLoad(object? sender, AssemblyLoadEventArgs args)
    {
        Instance.OnAsmLoad(args.LoadedAssembly);
    }
    public static Action<Assembly> OnModLoaded;
    private void OnAsmLoad(Assembly asm)
    {
        OnModLoaded?.Invoke(asm);

        string name = asm.GetName().Name;
        string dllFileName = name + ".dll";
        if (this.OnModLoadedRegistry.TryGetValue(dllFileName, out var cbList))
        {
            try
            {
                cbList.InvokeAll(asm);
            }
            catch (Exception ex)
            {
                var monitor = SCore.Instance.SMAPIMonitor;
                monitor.Log(ex.ToString(), LogLevel.Error);
            }
        }

        if (this.OnModLoadedDeferredRegistry.TryGetValue(dllFileName, out var deferredList))
        {
            lock (this.DeferredQueueLock)
            {
                deferredList.EnqueueAll(this.DeferredInGameQueue, asm);
            }
        }
    }

    public void RegisterOnModLoaded(string asmDllFileName, Action<Assembly> callback)
    {
        //create new item
        if (this.OnModLoadedRegistry.TryGetValue(asmDllFileName, out var cbList) is false)
        {
            cbList = new();
            this.OnModLoadedRegistry.Add(asmDllFileName, cbList);
        }
        //added
        cbList.AddCallback(callback);
    }

    /// <summary>
    /// Register an in-game-only mod optimizer callback to run after the Title Screen is visible
    /// (staggered 1 per frame, or flushed immediately before save load) instead of blocking Loading mods.
    /// </summary>
    public void RegisterOnModLoadedDeferred(string asmDllFileName, Action<Assembly> callback)
    {
        if (!this.OnModLoadedDeferredRegistry.TryGetValue(asmDllFileName, out var cbList))
        {
            cbList = new();
            this.OnModLoadedDeferredRegistry.Add(asmDllFileName, cbList);
        }
        cbList.AddCallback(callback);
    }

    /// <summary>
    /// Register an in-game-only SMAPI core Harmony optimizer to apply after Title Screen is visible
    /// (staggered 1 per frame, or flushed immediately before save load / new game).
    /// </summary>
    internal void RegisterDeferredCoreAction(Action callback)
    {
        lock (this.DeferredQueueLock)
            this.DeferredCoreActions.Enqueue(callback);
    }

    internal bool HasPendingDeferredOptimizers
    {
        get
        {
            lock (this.DeferredQueueLock)
                return this.DeferredCoreActions.Count > 0 || this.DeferredInGameQueue.Count > 0 || Optimizer.DeferredHarmonyBootManager.HasPending;
        }
    }

    /// <summary>Execute at most one deferred in-game optimizer callback on the main thread.</summary>
    internal bool RunNextDeferredInGameOptimizer()
    {
        Action? coreAction = null;
        (Action<Assembly> Callback, Assembly Asm) item = default;
        lock (this.DeferredQueueLock)
        {
            if (this.DeferredCoreActions.Count > 0)
                coreAction = this.DeferredCoreActions.Dequeue();
            else if (this.DeferredInGameQueue.Count > 0)
                item = this.DeferredInGameQueue.Dequeue();
            else
                return false;
        }

        try
        {
            if (coreAction != null)
                coreAction();
            else
                item.Callback(item.Asm);
        }
        catch (Exception ex)
        {
            SCore.Instance?.SMAPIMonitor.Log(ex.ToString(), LogLevel.Error);
        }
        return true;
    }

    /// <summary>Synchronously apply all remaining deferred in-game optimizers (called before save load if any remain).</summary>
    internal void EnsureDeferredInGameOptimizersApplied()
    {
        Optimizer.DeferredHarmonyBootManager.EnsureAllApplied();
        while (this.RunNextDeferredInGameOptimizer())
        {
        }
    }

    //key: AssemblyName, value: callback
    Dictionary<string, Action<Mono.Cecil.AssemblyDefinition>> OnRewriteModDictionary = new();
    internal void RegisterRewriteModAssemblyDef(string v, Action<Mono.Cecil.AssemblyDefinition> callback)
    {
        this.OnRewriteModDictionary.TryAdd(v, callback);
    }

    internal void TryRewriteMod(Framework.ModLoading.AssemblyParseResult assembly, out bool hasRewrite, out Exception exception)
    {
        string assemblyName = assembly.Definition.Name.Name;
        hasRewrite = false;
        exception = null;

        if (this.OnRewriteModDictionary.TryGetValue(assemblyName, out var callback))
        {
            var monitor = SCore.Instance.SMAPIMonitor;
            this.OnRewriteModDictionary.Remove(assemblyName);

            monitor.Log("Try ModFixManager rewrite mod: " + assembly.Definition.Name);
            try
            {
                callback.Invoke(assembly.Definition);
                hasRewrite = true;
                monitor.Log("Done rewrite mod: " + assembly.Definition.Name);
            }
            catch (Exception ex)
            {
                monitor.Log(ex.ToString(), LogLevel.Error);
                exception = ex;
            }
        }
    }

    internal delegate void OnPostfixModEntryDelegate(IMod mod);
    static Dictionary<string, OnPostfixModEntryDelegate> EventOnPostfixModEntry = new();
    internal void RegisterOnPostModEntry(string asmFileName, OnPostfixModEntryDelegate onPostModEntry)
    {
        EventOnPostfixModEntry[asmFileName] = onPostModEntry;
    }

    internal void OnPostfixModEntry(IMod mod)
    {
        try
        {
            string asmFileName = new AssemblyName(mod.GetType().Assembly.FullName).Name + ".dll";
            if (EventOnPostfixModEntry.TryGetValue(asmFileName, out var callback))
            {
                callback(mod);
            }
        }
        catch (Exception ex)
        {
            var monitor = SCore.Instance.SMAPIMonitor;
            monitor.Log(ex.GetLogSummary(), LogLevel.Error);
        }
    }
}
