using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Linq;
using ContentPatcher.Framework.Conditions;
using ContentPatcher.Framework.ConfigModels;
using ContentPatcher.Framework.Locations;
using ContentPatcher.Framework.Tokens;
using ContentPatcher.Framework.Tokens.ValueProviders;
using ContentPatcher.Framework.Validators;
using Pathoschild.Stardew.Common.Integrations.Profiler;
using Pathoschild.Stardew.Common.Utilities;
using StardewModdingAPI;
using StardewModdingAPI.Enums;
using StardewModdingAPI.Events;
using StardewValley;

namespace ContentPatcher.Framework;

/// <summary>Manages the content assets for a screen.</summary>
/// <remarks>There's only one instance in single-player, but multiple instances in split-screen mode.</remarks>
internal class ScreenManager
{
    /*********
    ** Fields
    *********/
    /// <summary>The public SMAPI APIs.</summary>
    private readonly IModHelper Helper;

    /// <summary>Encapsulates monitoring and logging.</summary>
    private readonly IMonitor Monitor;

    /// <summary>The content packs whose configuration changed.</summary>
    private readonly HashSet<LoadedContentPack> QueuedForConfigUpdates = [];

    /// <summary>Whether the next tick is the first one for the current screen.</summary>
    private bool IsFirstTick = true;


    /*********
    ** Accessors
    *********/
    /// <summary>Handles loading and unloading patches.</summary>
    public PatchLoader PatchLoader { get; }

    /// <summary>Manages the available contextual tokens.</summary>
    public TokenManager TokenManager { get; }

    /// <summary>Manages loaded patches.</summary>
    public PatchManager PatchManager { get; }

    /// <summary>Handles loading custom location data and adding it to the game.</summary>
    public CustomLocationManager CustomLocationManager { get; }

    /// <summary>Whether <see cref="Initialize"/> has been called for this instance.</summary>
    public bool IsInitialized { get; private set; }


    /*********
    ** Public methods
    *********/
    /// <summary>Construct an instance.</summary>
    /// <param name="helper">The public SMAPI APIs.</param>
    /// <param name="monitor">Encapsulates monitoring and logging.</param>
    /// <param name="installedMods">The installed mod IDs.</param>
    /// <param name="modTokens">The custom tokens provided by mods.</param>
    /// <param name="assetValidators">Handle special validation logic on loaded or edited assets.</param>
    /// <param name="profiler">The integration with the Profiler mod.</param>
    public ScreenManager(IModHelper helper, IMonitor monitor, IInvariantSet installedMods, ModProvidedToken[] modTokens, IAssetValidator[] assetValidators, ProfilerIntegration profiler)
    {
        this.Helper = helper;
        this.Monitor = monitor;
        this.TokenManager = new TokenManager(helper.GameContent, installedMods, modTokens);
        this.PatchManager = new PatchManager(this.Monitor, this.TokenManager, assetValidators, profiler, helper.GameContent);
        this.PatchLoader = new PatchLoader(this.PatchManager, this.TokenManager, this.Monitor, installedMods, helper.GameContent.ParseAssetName);
        this.CustomLocationManager = new CustomLocationManager(this.Monitor, helper.GameContent);
    }

    /// <summary>Initialize the mod and content packs.</summary>
    /// <param name="contentPacks">The content packs to load.</param>
    /// <param name="installedMods">The installed mod IDs.</param>
    public void Initialize(LoadedContentPack[] contentPacks, IInvariantSet installedMods)
    {
        if (this.IsInitialized)
            this.Monitor.Log($"{nameof(ScreenManager)}.{nameof(this.Initialize)} was called more than once for screen {Context.ScreenId}.", LogLevel.Error);

        this.IsInitialized = true;
        // Initialize global tokens once before parallel pack loading (avoids redundant double UpdateContext(All))
        this.TokenManager.UpdateContext(out _, ContextUpdateType.All);

        if (contentPacks.Length > 0)
        {
            // Register contexts first so parallel workers can look them up without writing to the token manager.
            var modContexts = new ModTokenContext[contentPacks.Length];
            for (int i = 0; i < contentPacks.Length; i++)
                modContexts[i] = this.TokenManager.TrackLocalTokens(contentPacks[i].ContentPack);

            this.LoadPatchesInParallel(contentPacks, modContexts, installedMods);

            foreach (LoadedContentPack pack in contentPacks)
            {
                try
                {
                    foreach (CustomLocationConfig? location in pack.Content.CustomLocations)
                    {
                        if (!this.CustomLocationManager.TryAddCustomLocationConfig(location, pack.ContentPack, out string? error))
                            this.Monitor.Log($"Ignored {pack.Manifest.Name} > custom location '{location?.Name}': {error}", LogLevel.Warn);
                    }
                }
                catch (Exception ex)
                {
                    this.Monitor.Log($"Error loading custom locations for content pack '{pack.Manifest.Name}'. Technical details:\n{ex}", LogLevel.Error);
                }
            }

            this.CustomLocationManager.EnforceUniqueNames();

            // R7: Release root ContentConfig JSON/JToken trees now that all patches & custom locations are loaded
            for (int i = 0; i < contentPacks.Length; i++)
                contentPacks[i].ClearRawContent();
        }

        // Patches and modContexts were already context-updated during LoadPatchesInParallel;
        // coalesce Data/Locations for custom locations into the single initial invalidation pass to avoid double-reloading it!
        if (this.CustomLocationManager.HasCustomLocations)
            this.PatchManager.QueueInitialReloadAsset(this.Helper.GameContent.ParseAssetName("Data/Locations"));
        this.PatchManager.UpdateContext(this.Helper.GameContent, InvariantSets.Empty, ContextUpdateType.All);
    }

    /// <inheritdoc cref="IContentEvents.AssetRequested" />
    public void OnAssetRequested(AssetRequestedEventArgs e)
    {
        bool ignoreLoads = this.CustomLocationManager.OnAssetRequested(e);
        this.PatchManager.OnAssetRequested(e, ignoreLoads);
    }

    /// <summary>Raised when the low-level stage in the game's loading process has changed. This is an advanced event for mods which need to run code at specific points in the loading process. The available stages or when they happen might change without warning in future versions (e.g. due to changes in the game's load process), so mods using this event are more likely to break or have bugs.</summary>
    /// <param name="oldStage">The previous load stage.</param>
    /// <param name="newStage">The new load stage.</param>
    public void OnLoadStageChanged(LoadStage oldStage, LoadStage newStage)
    {
        // add locations
        if (newStage is LoadStage.CreatedInitialLocations or LoadStage.SaveAddedLocations)
            this.CustomLocationManager.AddTmxlLocations(saveLocations: SaveGame.loaded?.locations, gameLocations: Game1.locations);

        // update context
        switch (newStage)
        {
            case LoadStage.SaveParsed:
            case LoadStage.SaveLoadedBasicInfo or LoadStage.CreatedBasicInfo:
                this.Monitor.VerboseLog($"Updating context: load stage changed to {newStage}.");

                this.TokenManager.IsSaveParsed = true;
                this.TokenManager.IsSaveBasicInfoLoaded = newStage != LoadStage.SaveParsed;

                this.UpdateContext(ContextUpdateType.All);
                break;

            case LoadStage.Preloaded:
            case LoadStage.Loaded:
                this.Monitor.VerboseLog($"Updating context: load stage changed to {newStage}.");

                if (!this.TokenManager.IsSaveLoaded)
                {
                    this.TokenManager.IsSaveParsed = true;
                    this.TokenManager.IsSaveBasicInfoLoaded = true;
                    this.TokenManager.IsSaveLoaded = true;

                    this.UpdateContext(ContextUpdateType.All);
                }
                break;

            case LoadStage.None:
            case LoadStage.ReturningToTitle:
                this.Monitor.VerboseLog($"Updating context: load stage changed to {newStage}.");

                this.TokenManager.IsSaveParsed = false;
                this.TokenManager.IsSaveBasicInfoLoaded = false;
                this.TokenManager.IsSaveLoaded = false;

                this.UpdateContext(ContextUpdateType.All);
                break;
        }
    }

    /// <summary>The method invoked when a new day starts.</summary>
    public void OnDayStarted()
    {
        this.Monitor.VerboseLog("Updating context: new day started.");

        this.TokenManager.IsSaveParsed = true;
        this.TokenManager.IsSaveBasicInfoLoaded = true;

        this.UpdateContext(ContextUpdateType.All);
    }

    /// <summary>The method invoked when the in-game clock changes.</summary>
    public void OnTimeChanged()
    {
        this.Monitor.VerboseLog("Updating context: clock changed.");
        this.UpdateContext(ContextUpdateType.OnTimeChange);
    }

    /// <summary>The method invoked when the player warps.</summary>
    public void OnWarped()
    {
        this.Monitor.VerboseLog("Updating context: player warped.");
        this.UpdateContext(ContextUpdateType.OnLocationChange);
    }

    /// <summary>Raised after the game performs its overall update tick (≈60 times per second).</summary>
    public void OnUpdateTicked()
    {
        this.IsFirstTick = false;

        if (this.QueuedForConfigUpdates.Any())
        {
            foreach (var contentPack in this.QueuedForConfigUpdates)
                this.ApplyNewConfig(contentPack);

            this.QueuedForConfigUpdates.Clear();
        }
    }

    /// <summary>Raised after the game language is changed, and after SMAPI handles the change.</summary>
    public void OnLocaleChanged()
    {
        // update if locale changes after initialization
        if (!this.IsFirstTick)
            this.UpdateContext(ContextUpdateType.All);
    }

    /// <summary>Raised after a content pack's configuration changed.</summary>
    /// <param name="contentPack">The content pack instance.</param>
    public void OnContentPackConfigChanged(LoadedContentPack contentPack)
    {
        this.QueuedForConfigUpdates.Add(contentPack);
    }

    /// <summary>Update the current context.</summary>
    /// <param name="updateType">The context update type.</param>
    public void UpdateContext(ContextUpdateType updateType)
    {
        this.TokenManager.UpdateContext(out IInvariantSet changedGlobalTokens, updateType);
        this.PatchManager.UpdateContext(this.Helper.GameContent, changedGlobalTokens, updateType);
    }


    /*********
    ** Private methods
    *********/
    /// <summary>Parse patches in parallel and commit them in pack order.</summary>
    [SuppressMessage("ReSharper", "AccessToModifiedClosure", Justification = "The value is used immediately, so this isn't an issue.")]
    private void LoadPatchesInParallel(LoadedContentPack[] packs, ModTokenContext[] modContexts, IInvariantSet installedMods)
    {
        var timer = System.Diagnostics.Stopwatch.StartNew();
        // Use flat worker count matched to mobile big+little cores (avoid oversubscription & GC lock contention)
        int workers = Math.Clamp(Environment.ProcessorCount, 2, 6);

        // Step 2: Register each pack's Config, DynamicTokens, AliasTokenNames, and prepare root patches in parallel
        var preparedRootPatches = new PatchConfig[packs.Length][];
        System.Threading.Tasks.Parallel.For(
            0,
            packs.Length,
            new System.Threading.Tasks.ParallelOptions { MaxDegreeOfParallelism = workers },
            i =>
            {
                LoadedContentPack current = packs[i];
                ModTokenContext modContext = modContexts[i];
                this.Monitor.VerboseLog($"Loading content pack '{current.Manifest.Name}'...");

                try
                {
                    ContentConfig content = current.Content;
                    InvariantDictionary<ConfigField> config = current.Config;

                    TokenParser tokenParser = new TokenParser(modContext, current.Manifest, current.Migrator, installedMods);
                    {
                        if (config.Any())
                            this.Monitor.VerboseLog($"   found config.json with {config.Count} fields...");

                        foreach (KeyValuePair<string, ConfigField> pair in config)
                            this.AddConfigToken(pair.Key, pair.Value, modContext, current);

                        IDictionary<string, int> dynamicTokenCountByName = new InvariantDictionary<int>();
                        foreach (DynamicTokenConfig entry in content.DynamicTokens)
                        {
                            void LogSkip(string reason) => this.Monitor.Log($"Ignored {current.Manifest.Name} > dynamic token '{entry.Name}': {reason}", LogLevel.Warn);

                            LogPathBuilder localPath = current.LogPath.With(nameof(content.DynamicTokens));
                            {
                                string label = string.IsNullOrWhiteSpace(entry.Name) ? "unnamed" : entry.Name;
                                dynamicTokenCountByName.TryAdd(label, -1);
                                int discriminator = ++dynamicTokenCountByName[label];
                                localPath = localPath.With($"{entry.Name} {discriminator}");
                            }

                            if (string.IsNullOrWhiteSpace(entry.Name))
                            {
                                LogSkip("the token name can't be empty.");
                                continue;
                            }
                            if (entry.Name.Contains(InternalConstants.PositionalInputArgSeparator))
                            {
                                LogSkip($"the token name can't have positional input arguments ({InternalConstants.PositionalInputArgSeparator} character).");
                                continue;
                            }
                            if (Enum.TryParse<ConditionType>(entry.Name, true, out _))
                            {
                                LogSkip("the token name is already used by a global token.");
                                continue;
                            }
                            if (config.ContainsKey(entry.Name))
                            {
                                LogSkip("the token name is already used by a config token.");
                                continue;
                            }

                            if (!this.PatchLoader.TryParseConditions(entry.When, tokenParser, localPath.With(nameof(entry.When)), out Condition[] conditions, out IInvariantSet immutableRequiredModIds, out string? conditionError))
                            {
                                this.Monitor.Log($"Ignored {current.Manifest.Name} > '{entry.Name}' token: its {nameof(DynamicTokenConfig.When)} field is invalid: {conditionError}.", LogLevel.Warn);
                                continue;
                            }

                            IManagedTokenString? values;
                            if (!string.IsNullOrWhiteSpace(entry.Value))
                            {
                                if (!tokenParser.TryParseString(entry.Value, immutableRequiredModIds, localPath.With(nameof(entry.Value)), out string? valueError, out values))
                                {
                                    LogSkip($"the token value is invalid: {valueError}");
                                    continue;
                                }
                            }
                            else
                                values = new LiteralString("", localPath.With(nameof(entry.Value)));

                            modContext.AddDynamicToken(entry.Name, values, conditions);
                        }
                    }

                    {
                        InvariantDictionary<string?> aliasTokenNames = new();
                        foreach ((string key, string? value) in content.AliasTokenNames)
                            aliasTokenNames[key.Trim()] = value?.Trim();

                        foreach ((string key, string? value) in aliasTokenNames)
                        {
                            void LogSkip(string reason) => this.Monitor.Log($"Ignored {current.Manifest.Name} > alias token name '{key}': {reason}", LogLevel.Warn);

                            if (string.IsNullOrWhiteSpace(key))
                                LogSkip("the alias can't be blank.");
                            else if (string.IsNullOrWhiteSpace(value))
                                LogSkip("the target value can't be blank.");
                            else if (aliasTokenNames.ContainsKey(value))
                                LogSkip("you can't create an alias which targets another alias.");
                            else if (Enum.TryParse<ConditionType>(key, true, out _))
                                LogSkip("you can't create an alias with the same name as a global token.");
                            else if (config.ContainsKey(key))
                                LogSkip("you can't create an alias with the same name as a config token.");
                            else
                                modContext.AddAliasTokenName(key, value);
                        }
                    }

                    // Pre-warm file lookup cache on this pack's worker & evaluate dynamic/config tokens before parallel patch load
                    current.ContentPack.HasFile("manifest.json");
                    modContext.UpdateContext(InvariantSets.Empty);

                    preparedRootPatches[i] = this.PatchLoader.PrepareRootPatches(current, content.Changes, current.LogPath);
                }
                catch (Exception ex)
                {
                    this.Monitor.Log($"Error loading content pack '{current.Manifest.Name}'. Technical details:\n{ex}", LogLevel.Error);
                    preparedRootPatches[i] = [];
                }
            }
        );

        long prepareMs = timer.ElapsedMilliseconds;
        // Step 3: Build flat chunked work items across ALL packs. Isolate top-level Include patches into single-item
        // high-weight tasks so big nested Include files (SVE, RSV, East Scarp) fan out across all CPU cores evenly.
        var workItems = new List<(int PackIndex, int Start, int Count, int Weight)>(packs.Length * 4);
        for (int i = 0; i < packs.Length; i++)
        {
            PatchConfig[] prepared = preparedRootPatches[i];
            if (prepared == null || prepared.Length == 0)
                continue;

            const int chunkSize = 8;
            int runStart = -1;
            for (int idx = 0; idx < prepared.Length; idx++)
            {
                if (string.Equals(prepared[idx].Action, "Include", StringComparison.OrdinalIgnoreCase))
                {
                    if (runStart >= 0)
                    {
                        workItems.Add((i, runStart, idx - runStart, idx - runStart));
                        runStart = -1;
                    }
                    int weight = 500;
                    string? rawFrom = prepared[idx].FromFile;
                    if (!string.IsNullOrEmpty(rawFrom) && !rawFrom.Contains("{{", StringComparison.Ordinal))
                    {
                        try
                        {
                            string firstPath = rawFrom.Split(',')[0].Trim();
                            int changes = ContentConfigBinaryCache.GetIncludeWeight(packs[i].ContentPack, firstPath);
                            if (changes > 0)
                                weight += changes;
                            else
                            {
                                var fi = new System.IO.FileInfo(packs[i].ContentPack.GetFullPath(firstPath));
                                if (fi.Exists)
                                    weight += (int)(fi.Length / 1024);
                            }
                        }
                        catch { }
                    }
                    workItems.Add((i, idx, 1, weight));
                    continue;
                }

                if (runStart < 0)
                    runStart = idx;
                if (idx - runStart + 1 >= chunkSize)
                {
                    workItems.Add((i, runStart, chunkSize, chunkSize));
                    runStart = -1;
                }
            }
            if (runStart >= 0)
                workItems.Add((i, runStart, prepared.Length - runStart, prepared.Length - runStart));
        }

        var chunkBatches = new PatchManager.ParallelLoadBatch?[workItems.Count];
        int[] scheduleOrder = Enumerable.Range(0, workItems.Count)
            .OrderByDescending(idx => workItems[idx].Weight)
            .ToArray();

        var timings = this.Monitor.IsVerbose ? new (long Start, long End, long Commit)[workItems.Count] : null;
        long scheduleMs = timer.ElapsedMilliseconds;
        var progressCallback = AppContext.GetData("SVVE.ContentPatcherProgress") as Action<int, int>;
        int totalWeight = 0;
        for (int i = 0; i < workItems.Count; i++)
            totalWeight += Math.Max(1, workItems[i].Weight);
        int completedWeight = 0;
        // Parallel.For partitions ranges. Hand out expensive subtrees first even on slower cores.
        int next = -1;
        System.Threading.Tasks.Parallel.For(
            0,
            scheduleOrder.Length,
            new System.Threading.Tasks.ParallelOptions { MaxDegreeOfParallelism = workers },
            _ =>
            {
                int workIdx = scheduleOrder[System.Threading.Interlocked.Increment(ref next)];
                if (timings != null)
                    timings[workIdx].Start = timer.ElapsedMilliseconds;
                var item = workItems[workIdx];
                LoadedContentPack current = packs[item.PackIndex];
                PatchManager.ParallelLoadBatch batch = this.PatchManager.BeginParallelBatch();
                try
                {
                    this.PatchLoader.LoadPreparedPatchesRange(
                        contentPack: current,
                        preparedPatches: preparedRootPatches[item.PackIndex],
                        startIndex: item.Start,
                        count: item.Count,
                        rootIndexPath: [current.Index],
                        path: current.LogPath
                    );
                    chunkBatches[workIdx] = batch;
                }
                catch (Exception ex)
                {
                    this.Monitor.Log($"Error loading content pack '{current.Manifest.Name}'. Technical details:\n{ex}", LogLevel.Error);
                }
                finally
                {
                    this.PatchManager.EndParallelBatch();
                    if (timings != null)
                        timings[workIdx].End = timer.ElapsedMilliseconds;
                    if (progressCallback != null)
                    {
                        int done = System.Threading.Interlocked.Add(ref completedWeight, Math.Max(1, item.Weight));
                        progressCallback(done, totalWeight);
                    }
                }
            }
        );
        long parsedMs = timer.ElapsedMilliseconds;
        for (int i = 0; i < workItems.Count; i++)
        {
            long committing = timings != null ? timer.ElapsedMilliseconds : 0;
            if (chunkBatches[i] is { } batch)
                this.PatchManager.CommitParallelBatch(batch, modContexts[workItems[i].PackIndex]);
            if (timings != null)
                timings[i].Commit = timer.ElapsedMilliseconds - committing;
        }
        this.Monitor.Log($"Patch load (ms) prepare={prepareMs} schedule={scheduleMs - prepareMs} parse={parsedMs - scheduleMs} commit={timer.ElapsedMilliseconds - parsedMs}", LogLevel.Trace);
        if (timings != null)
        {
            // Include the last worker even when its task was short but started late.
            var slowest = scheduleOrder.OrderByDescending(i => timings[i].End - timings[i].Start + timings[i].Commit).Take(10);
            foreach (int i in slowest.Union(scheduleOrder.OrderByDescending(i => timings[i].End).Take(1)))
            {
                var item = workItems[i];
                var timing = timings[i];
                this.Monitor.VerboseLog($"Patch load {packs[item.PackIndex].Manifest.UniqueID} root={item.Start} count={item.Count} start={timing.Start}ms end={timing.End}ms commit={timing.Commit}ms");
            }
        }
    }

    /// <summary>Reapply a content pack when its configuration changes.</summary>
    /// <param name="contentPack">The content pack to reapply.</param>
    private void ApplyNewConfig(LoadedContentPack contentPack)
    {
        // reset config tokens
        ModTokenContext modContext = this.TokenManager.TrackLocalTokens(contentPack.ContentPack);
        foreach (var token in contentPack.Config)
            this.AddConfigToken(token.Key, token.Value, modContext, contentPack);

        // update tokens
        this.TokenManager.UpdateContext(out _);

        // unload patches
        this.PatchLoader.UnloadPatchesLoadedBy(contentPack);

        // reload changes to force-reset config token references
        if (!contentPack.TryReloadContent(out string? loadContentError))
        {
            this.Monitor.Log($"Failed to reload content pack '{contentPack.Manifest.Name}' for configuration changes: {loadContentError}. The content pack may not be in a valid state.", LogLevel.Error); // should never happen
            return;
        }

        // update patches
        this.PatchLoader.LoadPatches(
            contentPack: contentPack,
            rawPatches: contentPack.Content.Changes,
            inheritLocalTokens: null,
            rootIndexPath: [contentPack.Index],
            path: contentPack.LogPath,
            parentPatch: null
        );

        // apply any changes
        this.UpdateContext(ContextUpdateType.All);
    }

    /// <summary>Register a config token for a content pack.</summary>
    /// <param name="name">The field name.</param>
    /// <param name="field">The config field.</param>
    /// <param name="modContext">The mod context to which to add the token.</param>
    /// <param name="contentPack">The content pack for which to add the token.</param>
    private void AddConfigToken(string name, ConfigField field, ModTokenContext modContext, LoadedContentPack contentPack)
    {
        modContext.RemoveLocalToken(name); // only needed when resetting a token for Generic Mod Config Menu, but has no effect otherwise

        IValueProvider valueProvider = new ImmutableValueProvider(
            name: name,
            values: field.Value,
            allowedValues: field.AllowValues,
            canHaveMultipleValues: field.AllowMultiple,
            isMutable: true // avoid inlining config values since they can be edited at runtime (e.g. via Generic Mod Config Menu)
        );
        IToken token = new Token(valueProvider, scope: contentPack.Manifest.UniqueID);
        modContext.AddLocalToken(token);
    }
}
