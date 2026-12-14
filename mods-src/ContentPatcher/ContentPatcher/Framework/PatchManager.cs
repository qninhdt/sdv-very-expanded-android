using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Text;
using ContentPatcher.Framework.Conditions;
using ContentPatcher.Framework.ConfigModels;
using ContentPatcher.Framework.Patches;
using ContentPatcher.Framework.Validators;
using Microsoft.Xna.Framework.Graphics;
using Pathoschild.Stardew.Common;
using Pathoschild.Stardew.Common.Integrations.Profiler;
using Pathoschild.Stardew.Common.Utilities;
using StardewModdingAPI;
using StardewModdingAPI.Events;
using StardewValley;
using StardewValley.Extensions;
using xTile;

namespace ContentPatcher.Framework;

//
// Optimization notes:
//   - Don't remove entries from PatchesAffectedByToken / PatchesByCurrentTarget when removing patches:
//        1. Dictionary inserts are much more expensive than lookups, so this leads to thrashing where the same
//           keys are repeatedly removed & re-added and the dictionary tree gets repeatedly rebalanced.
//        2. Some of the code assumes that a previously indexed key is guaranteed to be in the lookups, to avoid
//           repeating does-entry-exist checks every time.
//

/// <summary>Manages loaded patches.</summary>
internal class PatchManager
{
    private const string PortraitRoot = "Portraits/";
    private const string HdPortraitRoot = PortraitRoot + "VeryExpanded/Override/";
    private readonly IGameContentHelper GameContent;
    /*********
    ** Fields
    *********/
    /// <summary>Manages the available contextual tokens.</summary>
    private readonly TokenManager TokenManager;

    /// <summary>Encapsulates monitoring and logging.</summary>
    private readonly IMonitor Monitor;

    /// <summary>Handle special validation logic on loaded or edited assets.</summary>
    private readonly IAssetValidator[] AssetValidators;

    /// <summary>The patches which are permanently disabled for this session.</summary>
    private readonly List<DisabledPatch> PermanentlyDisabledPatches = [];

    /// <summary>The patches to apply (kept sorted by <see cref="PatchIndexComparer"/>; O(1) append when monotonic).</summary>
    private readonly List<IPatch> Patches = [];

    /// <summary>Whether <see cref="Patches"/> needs sorting before ordered enumeration.</summary>
    private bool PatchesNeedSort;

    /// <summary>The patches to apply, indexed by token.</summary>
    private readonly InvariantDictionary<HashSet<IPatch>> PatchesAffectedByToken = new();

    /// <summary>The patches whose <see cref="IPatch.UpdateRate"/> includes <see cref="UpdateRate.OnTimeChange"/> (~90 of 22,000+ patches).</summary>
    private readonly HashSet<IPatch> TimeChangePatches = new(new ObjectReferenceComparer<IPatch>());

    /// <summary>The patches whose <see cref="IPatch.UpdateRate"/> includes <see cref="UpdateRate.OnLocationChange"/>.</summary>
    private readonly HashSet<IPatch> LocationChangePatches = new(new ObjectReferenceComparer<IPatch>());

    /// <summary>The patches to apply, indexed by asset name (kept sorted by <see cref="PatchIndexComparer"/>; O(1) append when monotonic).</summary>
    private readonly Dictionary<IAssetName, List<IPatch>> PatchesByCurrentTarget = [];

    /// <summary>Target asset buckets that received an out-of-order insertion and need sorting before read.</summary>
    private readonly HashSet<IAssetName> UnsortedTargetBuckets = [];

    /// <summary>The values under which each patch is indexed in <see cref="PatchesAffectedByToken"/> and <see cref="PatchesByCurrentTarget"/>.</summary>
    private readonly Dictionary<IPatch, IndexedPatchValues> IndexedPatchValues = new(new ObjectReferenceComparer<IPatch>());

    /// <summary>The new patches which haven't received a context update yet.</summary>
    private readonly HashSet<IPatch> PendingPatches = [];

    /// <summary>Target assets for ready patches committed from parallel batches (already context-updated during load), pending initial cache invalidation.</summary>
    private readonly HashSet<IAssetName> PendingInitialReloadAssets = [];

    /// <summary>Assets for which patches were removed, which should be reloaded on the next context update.</summary>
    private readonly HashSet<IAssetName> AssetsWithRemovedPatches = [];

    /// <summary>The token changes queued for periodic update types.</summary>
    private readonly Dictionary<ContextUpdateType, MutableInvariantSet> QueuedTokenChanges = new()
    {
        [ContextUpdateType.OnTimeChange] = [],
        [ContextUpdateType.OnLocationChange] = [],
        [ContextUpdateType.All] = []
    };

    /// <summary>The integration with the Profiler mod, if it's installed.</summary>
    private readonly ProfilerIntegration? Profiler;

    /// <summary>A low-level content manager which is detached from SMAPI's content API, used to check whether an asset exists in the base game's content folder.</summary>
    private readonly LocalizedContentManager RawFileContentManager;


    /*********
    ** Public methods
    *********/
    /// <summary>Construct an instance.</summary>
    /// <param name="monitor">Encapsulates monitoring and logging.</param>
    /// <param name="tokenManager">Manages the available contextual tokens.</param>
    /// <param name="assetValidators">Handle special validation logic on loaded or edited assets.</param>
    /// <param name="profiler">The integration with the Profiler mod.</param>
    public PatchManager(IMonitor monitor, TokenManager tokenManager, IAssetValidator[] assetValidators, ProfilerIntegration profiler, IGameContentHelper gameContent)
    {
        this.Monitor = monitor;
        this.GameContent = gameContent;
        this.TokenManager = tokenManager;
        this.AssetValidators = assetValidators;
        this.RawFileContentManager = new LocalizedContentManager(Game1.content.ServiceProvider, Game1.content.RootDirectory);
        this.Profiler = profiler.IsLoaded
            ? profiler
            : null; // lets us avoid allocating arguments if Profiler isn't loaded
    }

    /****
    ** Patching
    ****/
    /// <summary>Cached generic <see cref="ApplyPatchesToAsset{T}"/> delegates keyed by asset <see cref="Type"/>.</summary>
    private static readonly System.Collections.Concurrent.ConcurrentDictionary<Type, Action<PatchManager, AssetRequestedEventArgs, LoadPatch[], IPatch[]>> ApplyMethodCache = new();

    /// <summary>Thread-local batch collector active during parallel initial content pack loading.</summary>
    [ThreadStatic]
    private static ParallelLoadBatch? CurrentParallelBatch;

    internal readonly struct PreIndexedPatch
    {
        public readonly IPatch Patch;
        public readonly IInvariantSet RawTokens;
        public readonly IInvariantSet ResolvedTokens;

        public PreIndexedPatch(IPatch patch, IInvariantSet rawTokens, IInvariantSet resolvedTokens)
        {
            this.Patch = patch;
            this.RawTokens = rawTokens;
            this.ResolvedTokens = resolvedTokens;
        }
    }

    internal sealed class ParallelLoadBatch
    {
        public readonly List<PreIndexedPatch> Patches = new(128);
        public readonly List<DisabledPatch> Disabled = new();
    }

    internal bool IsInParallelBatch => CurrentParallelBatch != null;

    internal ParallelLoadBatch? GetCurrentParallelBatch() => CurrentParallelBatch;

    internal void SetCurrentParallelBatch(ParallelLoadBatch? batch) => CurrentParallelBatch = batch;

    public ParallelLoadBatch BeginParallelBatch()
    {
        var batch = new ParallelLoadBatch();
        CurrentParallelBatch = batch;
        return batch;
    }

    public void EndParallelBatch()
    {
        CurrentParallelBatch = null;
    }

    internal void MergeIntoParallelBatch(ParallelLoadBatch target, ParallelLoadBatch child)
    {
        if (child.Patches.Count > 0)
            target.Patches.AddRange(child.Patches);
        if (child.Disabled.Count > 0)
            target.Disabled.AddRange(child.Disabled);
    }

    public void CommitParallelBatch(ParallelLoadBatch batch, ModTokenContext modContext)
    {
        if (batch.Disabled.Count > 0)
            this.PermanentlyDisabledPatches.AddRange(batch.Disabled);

        bool verbose = this.Monitor.IsVerbose;
        foreach (PreIndexedPatch entry in batch.Patches)
        {
            IPatch patch = entry.Patch;
            if (verbose)
                this.Monitor.Log($"      added {patch.Type} {patch.TargetAsset}.");

            this.AddPatchToMasterList(patch);
            this.IndexPrecomputedPatch(patch, entry.RawTokens, entry.ResolvedTokens);

            if (patch is IncludePatch includePatch)
                includePatch.ClearPatchesJustLoaded();

            if (patch.IsReady)
            {
                if (patch.TargetAsset != null)
                    this.PendingInitialReloadAssets.Add(patch.TargetAsset);
                if (patch is LoadPatch && !patch.FromAssetExists())
                    this.Monitor.Log($"Patch error: {patch.Path} has a {nameof(PatchConfig.FromFile)} which matches non-existent file '{patch.FromAsset}'.", LogLevel.Error);
            }
        }
    }

    private void AddPatchToMasterList(IPatch patch)
    {
        if (!this.PatchesNeedSort && this.Patches.Count > 0 && PatchIndexComparer.Instance.Compare(this.Patches[^1], patch) > 0)
            this.PatchesNeedSort = true;
        this.Patches.Add(patch);
    }

    private void AddPatchToTargetBucket(IAssetName target, IPatch patch)
    {
        List<IPatch> list = this.GetPatchesByTarget(target);
        if (list.Count > 0 && PatchIndexComparer.Instance.Compare(list[^1], patch) > 0)
            this.UnsortedTargetBuckets.Add(target);
        list.Add(patch);
    }

    private void IndexPrecomputedPatch(IPatch patch, IInvariantSet rawTokens, IInvariantSet resolvedTokens)
    {
        IAssetName? curTarget = patch.TargetAsset;
        var values = new IndexedPatchValues
        {
            Target = curTarget,
            RawTokens = rawTokens,
            ResolvedTokens = resolvedTokens
        };
        this.IndexedPatchValues[patch] = values;

        if (curTarget is not null)
            this.AddPatchToTargetBucket(curTarget, patch);

        foreach (string tokenName in resolvedTokens)
            this.GetPatchesAffectedByToken(tokenName).Add(patch);

        if (patch.UpdateRate.HasFlag(UpdateRate.OnTimeChange))
            this.TimeChangePatches.Add(patch);
        if (patch.UpdateRate.HasFlag(UpdateRate.OnLocationChange))
            this.LocationChangePatches.Add(patch);
    }

    /// <inheritdoc cref="IContentEvents.AssetRequested" />
    /// <param name="e">The event data.</param>
    /// <param name="ignoreLoadPatches">Whether to ignore any load patches for this asset.</param>
    public void OnAssetRequested(AssetRequestedEventArgs e, bool ignoreLoadPatches)
    {
        IAssetName asset = e.NameWithoutLocale;
        if (!ignoreLoadPatches && e.DataType == typeof(Texture2D) && e.Name.LocaleCode is null
            && asset.StartsWith(PortraitRoot) && !asset.StartsWith(HdPortraitRoot))
        {
            var hdAlias = this.GameContent.ParseAssetName(HdPortraitRoot + asset.Name[PortraitRoot.Length..]);
            LoadPatch? hdPortrait = this.GetPatches(hdAlias).OfType<LoadPatch>()
                .Where(p => p.ContentPack.Manifest.UniqueID == "VeryExpanded.HDPortraits" && p.IsReady && p.FromAssetExists())
                .OrderBy(p => p.Priority)
                .LastOrDefault();
            if (hdPortrait is not null)
            {
                // Original portrait packs can contain exclusive loaders and edits built for 64px frames.
                e.LoadFrom(() => this.ApplyLoad<Texture2D>(hdPortrait, asset)!, AssetLoadPriority.High,
                    onBehalfOf: hdPortrait.ContentPack.Manifest.UniqueID);
                return;
            }
        }

        LoadPatch[] loaders = !ignoreLoadPatches
            ? this.GetCurrentLoaders(e).ToArray()
            : [];

        IPatch[] editors = this.GetCurrentEditors(e).ToArray();

        if (loaders.Any() || editors.Any())
        {
            Action<PatchManager, AssetRequestedEventArgs, LoadPatch[], IPatch[]> apply = ApplyMethodCache.GetOrAdd(
                e.DataType,
                static dataType =>
                {
                    MethodInfo method = typeof(PatchManager)
                        .GetMethod(nameof(PatchManager.ApplyPatchesToAsset), BindingFlags.Instance | BindingFlags.NonPublic)!
                        .MakeGenericMethod(dataType);
                    return (Action<PatchManager, AssetRequestedEventArgs, LoadPatch[], IPatch[]>)Delegate.CreateDelegate(
                        typeof(Action<PatchManager, AssetRequestedEventArgs, LoadPatch[], IPatch[]>),
                        method
                    );
                }
            );

            apply(this, e, loaders, editors);
        }
    }

    /// <summary>Update the current context.</summary>
    /// <param name="contentHelper">The content helper through which to invalidate assets.</param>
    /// <param name="globalChangedTokens">The global token values which changed.</param>
    /// <param name="updateType">The context update type.</param>
    public void UpdateContext(IGameContentHelper contentHelper, IInvariantSet globalChangedTokens, ContextUpdateType updateType)
    {
        bool verbose = this.Monitor.IsVerbose;

        if (verbose)
            this.Monitor.Log($"Updating context for {updateType} tick...");


        // Patches can have variable update rates, so we keep track of updated tokens here so
        // we update patches at their next update point.
        {
            MutableInvariantSet affectedTokens = new MutableInvariantSet(globalChangedTokens);

            if (updateType == ContextUpdateType.All)
            {
                // all token updates apply at day start
                foreach (MutableInvariantSet tokenQueue in this.QueuedTokenChanges.Values)
                {
                    affectedTokens.UnionWith(tokenQueue);
                    tokenQueue.Clear();
                }
            }
            else
            {
                // queue token changes for other update points
                foreach ((ContextUpdateType curType, MutableInvariantSet queued) in this.QueuedTokenChanges)
                {
                    if (curType != updateType)
                        queued.AddRange(globalChangedTokens);
                }

                // get queued changes for the current update point
                affectedTokens.AddRange(this.QueuedTokenChanges[updateType]);
                this.QueuedTokenChanges[updateType].Clear();
            }

            globalChangedTokens = affectedTokens.Lock();
        }

        // get changes to apply
        Queue<IPatch> patchQueue = new(this.GetPatchesToUpdate(globalChangedTokens, updateType));
        HashSet<IAssetName> reloadAssetNames = new(this.AssetsWithRemovedPatches);
        if (this.PendingInitialReloadAssets.Count > 0)
        {
            reloadAssetNames.UnionWith(this.PendingInitialReloadAssets);
            this.PendingInitialReloadAssets.Clear();
        }
        if (!patchQueue.Any() && !reloadAssetNames.Any())
            return;

        // reset queued patches
        // This needs to be done *before* we update patches, to avoid clearing patches added by Include patches
        HashSet<IPatch> wasPending = new(this.PendingPatches, new ObjectReferenceComparer<IPatch>());
        this.PendingPatches.Clear();
        this.AssetsWithRemovedPatches.Clear();

        // init for verbose logging
        List<PatchAuditChange>? verbosePatchesReloaded = verbose
            ? []
            : null;

        // update patches
        IAssetName? prevAssetName = null;
        HashSet<IPatch> newPatches = new(new ObjectReferenceComparer<IPatch>());
        while (patchQueue.Any())
        {
            IPatch patch = patchQueue.Dequeue();

            // log asset name
            if (verbose && prevAssetName != patch.TargetAsset)
            {
                this.Monitor.Log($"   {patch.TargetAsset}:");
                prevAssetName = patch.TargetAsset;
            }

            // track old values
            string? wasFromAsset = patch.FromAsset;
            IAssetName? wasTargetAsset = patch.TargetAsset;
            bool wasReady = patch.IsReady && !wasPending.Contains(patch);

            // update patch
            ModTokenContext tokenContext = this.TokenManager.TrackLocalTokens(patch.ContentPack);
            bool changed;
            try
            {
                changed = patch.UpdateContext(tokenContext);
            }
            catch (Exception ex)
            {
                this.Monitor.Log($"Patch error: {patch.Path} failed on context update (see log file for details).\n{ex.Message}", LogLevel.Error);
                this.Monitor.Log(ex.ToString());
                changed = false;
            }
            bool isReady = patch.IsReady;

            // handle specific patch types
            switch (patch.Type)
            {
                case PatchType.EditData:
                    // force update index
                    // This is only needed for EditData patches which use FromFile, since the
                    // loaded file may include tokens which couldn't be analyzed when the patch
                    // was added. This scenario was deprecated in Content Patcher 1.16, when
                    // Include patches were added.
                    if (patch.FromAsset != wasFromAsset)
                        this.IndexPatch(patch, this.TokenManager.TrackLocalTokens(patch.ContentPack));
                    break;

                case PatchType.Include:
                    // queue new patches
                    if (patch is IncludePatch { PatchesJustLoaded: not null } include)
                    {
                        foreach (IPatch includedPatch in include.PatchesJustLoaded)
                        {
                            newPatches.Add(includedPatch);
                            patchQueue.Enqueue(includedPatch);
                        }
                        include.ClearPatchesJustLoaded();
                    }
                    break;

                case PatchType.Load:
                    // warn for invalid load patch
                    // Other patch types show an error when they're applied instead, but that's
                    // not possible for a load patch since we can't cleanly abort a load.
                    if (patch is LoadPatch loadPatch && patch.IsReady && !patch.FromAssetExists())
                        this.Monitor.Log($"Patch error: {patch.Path} has a {nameof(PatchConfig.FromFile)} which matches non-existent file '{loadPatch.FromAsset}'.", LogLevel.Error);
                    break;
            }

            // if the patch was just added via Include, it implicitly changed too
            changed = changed || newPatches.Contains(patch);

            // track patches to reload
            bool reloadAsset = isReady != wasReady || (isReady && changed);
            if (reloadAsset)
            {
                patch.IsApplied = false;
                if (wasReady && wasTargetAsset != null)
                    reloadAssetNames.Add(wasTargetAsset);
                if (isReady && patch.TargetAsset != null)
                    reloadAssetNames.Add(patch.TargetAsset);
            }

            // update index for target change
            if (!wasTargetAsset?.IsEquivalentTo(patch.TargetAsset) ?? patch.TargetAsset is not null)
                this.IndexPatch(patch, tokenContext);

            // log change
            if (verbose)
            {
                verbosePatchesReloaded!.Add(new PatchAuditChange(patch, wasReady, wasFromAsset, wasTargetAsset, reloadAsset));

                List<string> changes = [];
                if (wasReady != isReady)
                    changes.Add(isReady ? "enabled" : "disabled");
                if (wasTargetAsset != patch.TargetAsset)
                    changes.Add($"target: {wasTargetAsset} => {patch.TargetAsset}");
                string changesStr = string.Join(", ", changes);

                this.Monitor.Log($"      [{(isReady ? "X" : " ")}] {patch.Path}: {(changes.Any() ? changesStr : "OK")}");
            }
        }

        // log changes
        if (verbosePatchesReloaded?.Count > 0)
        {
            StringBuilder report = new StringBuilder();
            report.AppendLine($"{verbosePatchesReloaded.Count} patches were rechecked for {updateType} tick.");

            foreach (PatchAuditChange entry in verbosePatchesReloaded.OrderByHuman(p => p.Patch.Path.ToString()))
            {
                var patch = entry.Patch;

                List<string> notes = [];

                if (entry.WillInvalidate)
                {
                    IEnumerable<IAssetName> assetNames = new[] { entry.WasTargetAsset, patch.TargetAsset }
                        .WhereNotNull()
                        .Distinct();
                    notes.Add($"invalidates {string.Join(", ", assetNames.Select(p => p.Name).OrderByHuman())}");
                }

                if (entry.WasReady != patch.IsReady)
                    notes.Add(patch.IsReady ? "=> ready" : "=> not ready");
                if (entry.WasFromAsset != patch.FromAsset)
                    notes.Add($"{nameof(patch.FromAsset)} '{entry.WasFromAsset}' => '{patch.FromAsset}'");
                if (entry.WasTargetAsset != patch.TargetAsset)
                    notes.Add($"{nameof(patch.TargetAsset)} '{entry.WasTargetAsset}' => '{patch.TargetAsset}'");

                report.AppendLine($"   - {patch.Type} {patch.Path}");
                foreach (string note in notes)
                    report.AppendLine($"      - {note}");
            }

            this.Monitor.Log(report.ToString());
        }

        // reload assets if needed
        if (reloadAssetNames.Any())
        {
            foreach (IAssetName alias in reloadAssetNames.Where(name => name.StartsWith(HdPortraitRoot)).ToArray())
                reloadAssetNames.Add(this.GameContent.ParseAssetName(PortraitRoot + alias.Name[HdPortraitRoot.Length..]));

            if (verbose)
            {
                this.Monitor.Log($"   reloading {reloadAssetNames.Count} assets: {string.Join(", ", reloadAssetNames.OrderByHuman(p => p.Name))}");
                contentHelper.InvalidateCache(asset =>
                {
                    bool match = reloadAssetNames.Contains(asset.NameWithoutLocale);
                    this.Monitor.Log($"      [{(match ? "X" : " ")}] reload {asset.Name}");
                    return match;
                });
            }
            else
            {
                contentHelper.InvalidateCache((IReadOnlySet<IAssetName>)reloadAssetNames);
            }
        }
    }

    /****
    ** Patches
    ****/
    /// <summary>Queue an asset name to be invalidated together with the initial patch context flush.</summary>
    /// <param name="assetName">The asset name to invalidate.</param>
    public void QueueInitialReloadAsset(IAssetName assetName)
    {
        this.PendingInitialReloadAssets.Add(assetName);
    }

    /// <summary>Add a patch.</summary>
    /// <param name="patch">The patch to add.</param>
    public void Add(IPatch patch)
    {
        // set initial context
        ModTokenContext modContext = this.TokenManager.TrackLocalTokens(patch.ContentPack);
        patch.UpdateContext(modContext);

        // During parallel initial pack loading, precompute ResolvedTokens on the worker thread
        // and collect into the worker's thread-local batch for O(1) main-thread commit.
        ParallelLoadBatch? batch = CurrentParallelBatch;
        if (batch != null)
        {
            IInvariantSet rawTokens = patch.GetTokensUsed();
            IInvariantSet resolvedTokens = this.ResolveTokensUsed(rawTokens, modContext);
            batch.Patches.Add(new PreIndexedPatch(patch, rawTokens, resolvedTokens));
            return;
        }

        // add to patch list
        if (this.Monitor.IsVerbose)
            this.Monitor.Log($"      added {patch.Type} {patch.TargetAsset}.");
        this.AddPatchToMasterList(patch);
        this.PendingPatches.Add(patch);

        // update indexes
        this.IndexPatch(patch, modContext);
    }

    /// <summary>Remove a patch.</summary>
    /// <param name="patch">The patch to remove.</param>
    public void Remove(IPatch patch)
    {
        // remove from patch list
        if (this.Monitor.IsVerbose)
            this.Monitor.Log($"      removed {patch.Path}.");
        if (!this.Patches.Remove(patch))
            return;

        // mark asset to reload
        if (patch is { IsApplied: true, TargetAsset: not null })
            this.AssetsWithRemovedPatches.Add(patch.TargetAsset);

        // update indexes
        this.DeIndexPatch(patch);
    }

    /// <summary>Add a patch that's permanently disabled for this session.</summary>
    /// <param name="patch">The patch to add.</param>
    public void AddPermanentlyDisabled(DisabledPatch patch)
    {
        ParallelLoadBatch? batch = CurrentParallelBatch;
        if (batch != null)
        {
            batch.Disabled.Add(patch);
            return;
        }

        this.PermanentlyDisabledPatches.Add(patch);
    }

    /// <summary>Optional callback installed by <see cref="ScreenManager"/> to ensure deferred Stage 2 in-game patches are committed before full enumeration or in-game asset access.</summary>
    internal Action? EnsureStage2CompleteCallback;

    /// <summary>Get valid patches regardless of context.</summary>
    public IEnumerable<IPatch> GetPatches()
    {
        this.EnsureStage2CompleteCallback?.Invoke();
        if (this.PatchesNeedSort)
        {
            this.Patches.Sort(PatchIndexComparer.Instance);
            this.PatchesNeedSort = false;
        }
        return this.Patches;
    }

    /// <summary>Get valid patches regardless of context.</summary>
    /// <param name="assetName">The asset name for which to find patches.</param>
    public IEnumerable<IPatch> GetPatches(IAssetName assetName)
    {
        if (this.EnsureStage2CompleteCallback != null && InGameTargetClassifier.IsStrictlyInGameTarget(assetName.Name))
            this.EnsureStage2CompleteCallback();
        if (this.PatchesByCurrentTarget.TryGetValue(assetName, out List<IPatch>? patches))
        {
            if (this.UnsortedTargetBuckets.Remove(assetName))
                patches.Sort(PatchIndexComparer.Instance);
            return patches;
        }
        return [];
    }

    /// <summary>Get all valid patches grouped by their current target value.</summary>
    public IEnumerable<KeyValuePair<IAssetName, IEnumerable<IPatch>>> GetPatchesByTarget()
    {
        this.EnsureStage2CompleteCallback?.Invoke();
        foreach ((IAssetName assetName, List<IPatch> list) in this.PatchesByCurrentTarget)
        {
            if (this.UnsortedTargetBuckets.Remove(assetName))
                list.Sort(PatchIndexComparer.Instance);
            yield return new KeyValuePair<IAssetName, IEnumerable<IPatch>>(assetName, list);
        }
    }

    /// <summary>Get patches which are permanently disabled for this session, along with the reason they were.</summary>
    public IEnumerable<DisabledPatch> GetPermanentlyDisabledPatches()
    {
        return this.PermanentlyDisabledPatches;
    }

    /// <summary>Get patches which load the given asset in the current context.</summary>
    /// <param name="request">The asset request being intercepted.</param>
    public IEnumerable<LoadPatch> GetCurrentLoaders(AssetRequestedEventArgs request)
    {
        // If this is a request for a localized asset which isn't normally localized (like `Data/Buildings.fr-FR`)
        // *or* a new mod-provided asset, only load the base name. If the content manager doesn't find the
        // localized form, it'll load the base form next.
        IAssetName assetName = request.Name;
        IAssetName baseAssetName = request.NameWithoutLocale;
        bool skipLocalizedAssetByDefault =
            assetName.LocaleCode != null
            && (
                !this.RawFileContentManager.DoesAssetExist<object>($"{baseAssetName}.fr-FR") // check fr-FR instead of the actual locale, since we do want to load it for a custom language
                || !this.RawFileContentManager.DoesAssetExist<object>($"{baseAssetName}")
            );

        // find matching loader
        return this
            .GetPatches(baseAssetName)
            .Where(patch =>
                patch.IsReady
                && (patch.TargetLocale is not null
                    ? string.Equals(patch.TargetLocale, assetName.LocaleCode, StringComparison.InvariantCultureIgnoreCase)
                    : !skipLocalizedAssetByDefault
                )
            )
            .OfType<LoadPatch>();
    }

    /// <summary>Get patches which edit the given asset in the current context.</summary>
    /// <param name="request">The asset request being intercepted.</param>
    public IEnumerable<IPatch> GetCurrentEditors(AssetRequestedEventArgs request)
    {
        PatchType? patchType = this.GetEditType(request.DataType);
        if (patchType == null)
            return [];

        return this
            .GetPatches(request.NameWithoutLocale)
            .Where(patch =>
                patch.Type == patchType
                && patch.IsReady
                && (
                    patch.TargetLocale is null
                    || string.Equals(patch.TargetLocale, request.Name.LocaleCode, StringComparison.InvariantCultureIgnoreCase)
                )
            );
    }

    /*********
    ** Private methods
    *********/
    /// <summary>Apply load and edit patches to an asset.</summary>
    /// <typeparam name="T">The asset type.</typeparam>
    /// <param name="e">The asset requested context.</param>
    /// <param name="loaders">The load patch to apply.</param>
    /// <param name="editors">The edit patch to apply.</param>
    private void ApplyPatchesToAsset<T>(AssetRequestedEventArgs e, LoadPatch[] loaders, IPatch[] editors)
        where T : notnull
    {
        IAssetName assetName = e.NameWithoutLocale;

        // validate & select loader by priority
        LoadPatch? loader = null;
        foreach (LoadPatch candidate in loaders)
        {
            // skip if patch is invalid
            if (!candidate.FromAssetExists())
            {
                this.Monitor.Log($"Can't apply load \"{candidate.Path}\" to {candidate.TargetAsset}: the {nameof(PatchConfig.FromFile)} file '{candidate.FromAsset}' doesn't exist.", LogLevel.Warn);
                continue;
            }

            // skip if we already found a better match
            if (loader?.Priority > candidate.Priority)
                continue;

            // abort if we have multiple exclusive patches
            const int exclusivePriority = (int)AssetLoadPriority.Exclusive;
            if (candidate.Priority is exclusivePriority && loader?.Priority == exclusivePriority)
            {
                IPatch[] exclusiveLoaders = loaders.Where(p => p.Priority == exclusivePriority).ToArray<IPatch>();
                string[] modNames = exclusiveLoaders.Select(p => p.ContentPack.Manifest.Name).Distinct().OrderByHuman().ToArray();
                string[] patchNames = exclusiveLoaders.Select(p => p.Path.ToString()).OrderByHuman().ToArray();
                switch (modNames.Length)
                {
                    case 1:
                        this.Monitor.Log($"'{modNames[0]}' has multiple patches with the '{nameof(AssetLoadPriority.Exclusive)}' priority which load the '{assetName}' asset at the same time ({string.Join(", ", patchNames)}). None will be applied. You should report this to the content pack author.", LogLevel.Error);
                        break;

                    case 2:
                        this.Monitor.Log($"Two content packs want to load the '{assetName}' asset with the '{nameof(AssetLoadPriority.Exclusive)}' priority ({string.Join(" and ", modNames)}). Neither will be applied. You should remove one of the content packs, or ask the authors about compatibility.", LogLevel.Error);
                        this.Monitor.Log($"Affected patches: {string.Join(", ", patchNames)}");
                        break;

                    default:
                        this.Monitor.Log($"Multiple content packs want to load the '{assetName}' asset with the '{nameof(AssetLoadPriority.Exclusive)}' priority ({string.Join(", ", modNames)}). None will be applied. You should remove some of the content packs, or ask the authors about compatibility.", LogLevel.Error);
                        this.Monitor.Log($"Affected patches: {string.Join(", ", patchNames)}");
                        break;
                }

                loader = null;
                break;
            }

            // else best match so far
            loader = candidate;
        }

        // apply selected load patch
        if (loader != null)
        {
            e.LoadFrom(
                load: () => this.ApplyLoad<T>(loader, assetName)!, // only returns null when invalid, in which case there's no other way to abort
                priority: (AssetLoadPriority)loader.Priority,
                onBehalfOf: loader.ContentPack.Manifest.UniqueID
            );
        }

        // apply edit patches
        if (editors.Any())
        {
            List<List<IPatch>> editGroups = this.SortAndGroupEditPatches(editors);
            foreach (List<IPatch> group in editGroups)
            {
                List<IPatch> patches = group; // avoid capturing foreach variable in the deferred callback
                IPatch samplePatch = patches[0];

                e.Edit(
                    apply: data => this.ApplyEdits<T>(patches, data),
                    priority: (AssetEditPriority)samplePatch.Priority,
                    onBehalfOf: samplePatch.ContentPack.Manifest.UniqueID
                );
            }
        }

        // log result
        if (this.Monitor.IsVerbose)
            this.Monitor.Log($"asset requested: can [{(loaders.Any() ? "X" : " ")}] load [{(editors.Any() ? "X" : " ")}] edit {assetName}");
    }

    /// <summary>Apply a load patch to an asset.</summary>
    /// <typeparam name="T">The asset type.</typeparam>
    /// <param name="patch">The patch to apply.</param>
    /// <param name="assetName">The asset name to load.</param>
    /// <returns>Returns the loaded asset data.</returns>
    private T? ApplyLoad<T>(LoadPatch patch, IAssetName assetName)
        where T : notnull
    {
        using IDisposable? _ = this.Profiler?.RecordSection(patch.ContentPack.Manifest.UniqueID, "ApplyLoad", patch.Path.ToString());

        if (this.Monitor.IsVerbose)
            this.Monitor.Log($"Patch \"{patch.Path}\" loaded {assetName}.");

        try
        {
            // apply runtime migration
            {
                T? data = default;
                if (patch.Migrator.TryApplyLoadPatch(patch, assetName, ref data, out string? error))
                {
                    patch.IsApplied = true;
                    return data;
                }

                if (error != null)
                {
                    this.Monitor.Log($"Can't apply patch {patch.Path} to {assetName}: {error}.", LogLevel.Error);
                    return default;
                }
            }

            // else load normally
            {
                T data = patch.Load<T>(assetName);

                foreach (IAssetValidator validator in this.AssetValidators)
                {
                    if (!validator.TryValidate(assetName, data, patch, out string? error))
                    {
                        this.Monitor.Log($"Can't apply patch {patch.Path} to {assetName}: {error}.", LogLevel.Error);
                        return default;
                    }
                }

                patch.IsApplied = true;
                return data;
            }
        }
        catch (Exception ex)
        {
            this.Monitor.Log($"Can't apply patch {patch.Path} to {assetName}:\n{ex}.", LogLevel.Error);
            return default;
        }
    }

    /// <summary>Update token indexes for a lazy <see cref="EditDataPatch"/> after its deferred fields are materialized.</summary>
    private void ReindexDeferredPatchTokens(EditDataPatch patch)
    {
        ModTokenContext modContext = this.TokenManager.TrackLocalTokens(patch.ContentPack);
        IInvariantSet rawTokens = patch.GetTokensUsed();
        IInvariantSet resolvedTokens = this.ResolveTokensUsed(rawTokens, modContext);

        if (this.IndexedPatchValues.TryGetValue(patch, out IndexedPatchValues? indexed))
        {
            foreach (string tokenName in resolvedTokens)
            {
                if (!indexed.ResolvedTokens.Contains(tokenName))
                    this.GetPatchesAffectedByToken(tokenName).Add(patch);
            }
            indexed.RawTokens = rawTokens;
            indexed.ResolvedTokens = resolvedTokens;
        }
    }

    /// <summary>Apply edit patches to an asset.</summary>
    /// <typeparam name="T">The asset type.</typeparam>
    /// <param name="patches">The patches to apply.</param>
    /// <param name="asset">The asset data to edit.</param>
    private void ApplyEdits<T>(ICollection<IPatch> patches, IAssetData asset)
        where T : notnull
    {
        foreach (IPatch patch in patches)
        {
            using IDisposable? _ = this.Profiler?.RecordSection(patch.ContentPack.Manifest.UniqueID, "ApplyEdit", patch.Path.ToString());

            if (this.Monitor.IsVerbose)
                this.Monitor.Log($"Applied patch \"{patch.Path}\" to {asset.Name}.");

            try
            {
                if (patch is EditDataPatch editData && editData.HasDeferredFields)
                {
                    ModTokenContext modContext = this.TokenManager.TrackLocalTokens(editData.ContentPack);
                    bool ready = editData.EnsureFieldsParsed(modContext);
                    this.ReindexDeferredPatchTokens(editData);
                    if (!ready)
                        continue;
                }

                // apply runtime migration
                if (patch.Migrator.TryApplyEditPatch<T>(patch, asset, out string? error))
                    patch.IsApplied = true;
                else if (error != null)
                    this.Monitor.Log($"Can't apply patch {patch.Path} to {asset.Name}: {error}.", LogLevel.Error);

                // else apply normally
                else
                {
                    patch.Edit<T>(asset);
                    patch.IsApplied = true;
                }
            }
            catch (Exception ex)
            {
                this.Monitor.Log($"Unhandled exception applying patch: {patch.Path}.\n{ex}", LogLevel.Error);
                patch.IsApplied = false;
            }
        }
    }

    /// <summary>Get the patch type which applies when editing a given asset type.</summary>
    /// <param name="assetType">The asset type.</param>
    private PatchType? GetEditType(Type assetType)
    {
        if (typeof(Texture2D).IsAssignableFrom(assetType))
            return PatchType.EditImage;
        if (typeof(Map).IsAssignableFrom(assetType))
            return PatchType.EditMap;
        else
            return PatchType.EditData;
    }

    /// <summary>Get the tokens which need a context update.</summary>
    /// <param name="globalChangedTokens">The global token values which changed.</param>
    /// <param name="updateType">The context update type.</param>
    private HashSet<IPatch> GetPatchesToUpdate(IInvariantSet globalChangedTokens, ContextUpdateType updateType)
    {
        // add patches which depend on a changed token
        var patches = new HashSet<IPatch>(new ObjectReferenceComparer<IPatch>());
        if (updateType is ContextUpdateType.OnTimeChange or ContextUpdateType.OnLocationChange)
        {
            // Fast path: intersect changed tokens with the tiny subset of patches actually subscribed
            // to this update rate (~90 OnTimeChange patches vs scanning thousands of OnDayStart patches
            // every 7 seconds!), always looping over the smaller HashSet with zero enumerator boxing.
            HashSet<IPatch> ratePatches = updateType == ContextUpdateType.OnTimeChange
                ? this.TimeChangePatches
                : this.LocationChangePatches;

            if (ratePatches.Count > 0 && globalChangedTokens.Count > 0)
            {
                foreach (string tokenName in globalChangedTokens)
                {
                    if (!this.PatchesAffectedByToken.TryGetValue(tokenName, out HashSet<IPatch>? affectedPatches) || affectedPatches.Count == 0)
                        continue;

                    if (affectedPatches.Count <= ratePatches.Count)
                    {
                        foreach (IPatch patch in affectedPatches)
                        {
                            if (ratePatches.Contains(patch))
                                patches.Add(patch);
                        }
                    }
                    else
                    {
                        foreach (IPatch patch in ratePatches)
                        {
                            if (affectedPatches.Contains(patch))
                                patches.Add(patch);
                        }
                    }
                }
            }
        }
        else
        {
            foreach (string tokenName in globalChangedTokens)
            {
                if (this.PatchesAffectedByToken.TryGetValue(tokenName, out HashSet<IPatch>? affectedPatches))
                {
                    foreach (IPatch patch in affectedPatches)
                        patches.Add(patch);
                }
            }
        }

        // add uninitialized patches
        patches.AddRange(this.PendingPatches);

        return patches;
    }

    /// <summary>Sort a list of patches by priority and group sequential edits by mod.</summary>
    /// <param name="patches">The patches to group.</param>
    private List<List<IPatch>> SortAndGroupEditPatches(IEnumerable<IPatch> patches)
    {
        List<List<IPatch>> groups = [];

        string? lastModId = null;
        List<IPatch> group = [];
        foreach (IPatch patch in patches.OrderBy(p => p.Priority))
        {
            string modId = patch.ContentPack.Manifest.UniqueID;
            if (modId != lastModId)
            {
                lastModId = modId;
                if (group.Count > 0)
                {
                    groups.Add(group);
                    group = [];
                }
            }

            group.Add(patch);
        }

        if (group.Any())
            groups.Add(group);

        return groups;
    }

    /// <summary>Update the internal patch lookups for a patch's current values.</summary>
    /// <param name="patch">The patch to index.</param>
    /// <param name="modContext">The token context for the mod which owns the patch.</param>
    private void IndexPatch(IPatch patch, ModTokenContext modContext)
    {
        // get previous indexed values
        bool isNew = false;
        if (!this.IndexedPatchValues.TryGetValue(patch, out IndexedPatchValues? prevValues))
        {
            isNew = true;
            this.IndexedPatchValues[patch] = prevValues = new IndexedPatchValues();
        }

        // index by target
        {
            IAssetName? curTarget = patch.TargetAsset;
            IAssetName? prevTarget = prevValues.Target;

            if (isNew || (!prevTarget?.IsEquivalentTo(curTarget) ?? curTarget is not null))
            {
                if (this.Monitor.IsVerbose)
                    this.Monitor.Log($"[patch index: by target] {patch.Path}: {(prevTarget is not null ? $"{prevTarget} > " : "")}{patch.TargetAsset}");

                if (!isNew && prevTarget is not null)
                    this.PatchesByCurrentTarget[prevTarget].Remove(patch);

                if (curTarget is not null)
                    this.AddPatchToTargetBucket(curTarget, patch);
            }

            prevValues.Target = curTarget;
        }

        // index by tokens
        {
            IInvariantSet curRawTokens = patch.GetTokensUsed();
            IInvariantSet prevRawTokens = prevValues.RawTokens;

            if (isNew || !curRawTokens.SetEquals(prevRawTokens))
            {
                IInvariantSet resolvedTokens = this.ResolveTokensUsed(curRawTokens, modContext);

                if (this.Monitor.IsVerbose)
                    this.Monitor.Log($"[patch index: by tokens] {patch.Path}: ({string.Join(", ", prevValues.ResolvedTokens)}) > ({string.Join(", ", resolvedTokens)})");

                if (!isNew)
                {
                    foreach (string prevToken in prevValues.ResolvedTokens)
                    {
                        if (!resolvedTokens.Contains(prevToken))
                            this.PatchesAffectedByToken[prevToken].Remove(patch);
                    }
                }

                foreach (string tokenName in resolvedTokens)
                    this.GetPatchesAffectedByToken(tokenName).Add(patch);

                prevValues.RawTokens = curRawTokens;
                prevValues.ResolvedTokens = resolvedTokens;
            }

            if (isNew)
            {
                if (patch.UpdateRate.HasFlag(UpdateRate.OnTimeChange))
                    this.TimeChangePatches.Add(patch);
                if (patch.UpdateRate.HasFlag(UpdateRate.OnLocationChange))
                    this.LocationChangePatches.Add(patch);
            }
        }
    }

    /// <summary>Remove a patch from the internal indexes.</summary>
    /// <param name="patch">The patch to index.</param>
    private void DeIndexPatch(IPatch patch)
    {
        this.TimeChangePatches.Remove(patch);
        this.LocationChangePatches.Remove(patch);
        if (this.IndexedPatchValues.Remove(patch, out IndexedPatchValues? prevValues))
        {
            if (prevValues.Target is not null)
                this.PatchesByCurrentTarget[prevValues.Target].Remove(patch);

            foreach (string tokenName in prevValues.ResolvedTokens)
                this.PatchesAffectedByToken[tokenName].Remove(patch);
        }
    }

    /// <summary>Resolve token aliases and add indirect tokens to a list of used tokens.</summary>
    /// <param name="rawTokens">The raw tokens to resolve.</param>
    /// <param name="modContext">The token context for the mod which owns the patch.</param>
    private IInvariantSet ResolveTokensUsed(IInvariantSet rawTokens, ModTokenContext modContext)
    {
        MutableInvariantSet resolvedTokens = [];

        foreach (string rawToken in rawTokens)
        {
            // resolve token alias
            string resolved = modContext.ResolveAlias(rawToken);
            resolvedTokens.Add(resolved);

            // get indirect tokens
            foreach (string token in modContext.GetTokensWhichAffect(resolved))
                resolvedTokens.Add(token);
        }

        return resolvedTokens.GetImmutable();
    }

    /// <summary>Get an entry from <see cref="PatchesByCurrentTarget"/>, adding it if needed.</summary>
    /// <param name="assetName">The target asset name.</param>
    private List<IPatch> GetPatchesByTarget(IAssetName assetName)
    {
        if (this.PatchesByCurrentTarget.TryGetValue(assetName, out List<IPatch>? list))
            return list;

        list = new List<IPatch>(4);
        this.PatchesByCurrentTarget[assetName] = list;
        return list;
    }

    /// <summary>Get an entry from <see cref="PatchesAffectedByToken"/>, adding it if needed.</summary>
    /// <param name="tokenName">The token name.</param>
    private HashSet<IPatch> GetPatchesAffectedByToken(string tokenName)
    {
        if (this.PatchesAffectedByToken.TryGetValue(tokenName, out HashSet<IPatch>? set))
            return set;

        set = [];
        this.PatchesAffectedByToken[tokenName] = set;
        return set;
    }
}
