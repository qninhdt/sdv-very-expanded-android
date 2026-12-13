using System.IO.Compression;
using System.Security.Cryptography;
using System.Text.Json;
using Launcher.Game;
using Launcher.Provisioning;

var root = Path.Combine(Path.GetTempPath(), $"svve-updates-{Guid.NewGuid():N}");
Directory.CreateDirectory(root);
try
{
    var store = new ContentUpdateStore(root);
    var original = new Dictionary<string, string>
    {
        ["Mods/Portraits/a.png"] = "old image",
        ["Mods/Portraits/b.png"] = "image to remove",
        ["Mods/Portraits/unchanged.png"] = "unchanged image",
        ["i18n/vi/old.json"] = "text to remove"
    };
    foreach (var (path, text) in original)
        Write(path, text);
    Write("Mods/Portraits/config.json", """{"Enabled":false}""");
    Write("Saves/Farm/save", "my farm");
    store.SetInstalled(new ContentIndex(1, 1, original.ToDictionary(pair => pair.Key, pair => Fingerprint(pair.Value))));

    string added = "i18n/vi/mods/Lemurkat.EastScarpNPCs/config.json";
    string changed = "Mods/Portraits/a.png";
    string removed = "Mods/Portraits/b.png";
    var files = new Dictionary<string, string> { [added] = "new translation", [changed] = "new image" };
    var delta = new ContentDelta(3, 1, 1, files.ToDictionary(pair => pair.Key, pair => Fingerprint(pair.Value)), [removed, "i18n/vi/old.json"]);
    string archive = Path.Combine(root, "content.zip");
    Zip(archive, "content-delta.json", delta, files);

    Reject(() => store.Stage(archive, 3, 2, 1, default));
    Reject(() => store.Stage(archive, 3, 1, 0, default));
    using (var cancelled = new CancellationTokenSource())
    {
        cancelled.Cancel();
        try
        {
            store.Stage(archive, 3, 1, 1, cancelled.Token);
            throw new Exception("Expected cancellation.");
        }
        catch (OperationCanceledException) { }
    }

    Zip(archive, "content-delta.json", delta, new Dictionary<string, string>(files) { [changed] = "bad image" });
    Reject(() => store.Stage(archive, 3, 1, 1, default));
    Require(store.PendingVersion is null && store.Installed?.Version == 1, "Invalid downloads leave version 1 active.");

    Zip(archive, "content-delta.json", delta, files);
    store.Stage(archive, 3, 1, 1, default);
    Require(store.PendingVersion == 3 && Read(changed) == "old image", "Staging leaves the game untouched.");

    // Simulate a process death after backing up a removal and applying a replacement.
    const string transaction = ".svve-content-update";
    Write($"{transaction}/applying", "true");
    foreach (string path in new[] { removed, changed })
    {
        string backup = Path.Combine(root, transaction, "original", path);
        Directory.CreateDirectory(Path.GetDirectoryName(backup)!);
        File.Move(Path.Combine(root, path), backup);
    }
    Write(changed, files[changed]);
    store.Recover();
    Require(store.PendingVersion is null && Read(changed) == original[changed] && Read(removed) == original[removed],
        "Interrupted commit restores the old files.");

    store.Stage(archive, 3, 1, 1, default);
    Require(store.ApplyPending(1), "Delta applies.");
    Require(store.Installed?.Version == 3 && Read(added) == files[added] && Read(changed) == files[changed]
        && !File.Exists(Path.Combine(root, removed)), "Delta replaces, adds and deletes files.");

    store.Recover();
    Require(store.Installed?.Version == 1 && Read(changed) == original[changed] && Read(removed) == original[removed]
        && !File.Exists(Path.Combine(root, added)), "Startup failure rolls back the content index and files.");
    store.Stage(archive, 3, 1, 1, default);
    Require(store.ApplyPending(1), "Retry after rollback.");
    store.ConfirmLaunch();
    store.Recover();
    Require(store.Installed?.Version == 3, "Confirmed content survives restart.");

    var all = new Dictionary<string, string> { [added] = "translation", ["Mods/Portraits/unchanged.png"] = "unchanged image" };
    var full = new ContentIndex(8, 1, all.ToDictionary(pair => pair.Key, pair => Fingerprint(pair.Value)));
    Zip(archive, ContentUpdateStore.IndexName, full, all);
    store.Stage(archive, 8, null, 1, default);
    Require(store.ApplyPending(1) && store.Installed?.Version == 8 && Read(added) == all[added]
        && !File.Exists(Path.Combine(root, changed)), "A full content package catches up from older versions.");
    Require(Read("Mods/Portraits/config.json") == """{"Enabled":false}""" && Read("Saves/Farm/save") == "my farm",
        "Save and portrait preferences survive both updates.");

    store.ConfirmLaunch();
    var outside = new Dictionary<string, string> { ["Mods/../Saves/Farm/save"] = "broken" };
    Zip(archive, ContentUpdateStore.IndexName, new ContentIndex(9, 1,
        outside.ToDictionary(pair => pair.Key, pair => Fingerprint(pair.Value))), outside);
    Reject(() => store.Stage(archive, 9, null, 1, default));

    string sparseRoot = Path.Combine(root, "sparse");
    Directory.CreateDirectory(sparseRoot);
    const string manifestPath = "Mods/Portraits/manifest.json";
    const string configPath = "Mods/Portraits/config.json";
    const string kept = "Mods/Portraits/kept.png";
    var baselineFiles = new Dictionary<string, string>
    {
        [manifestPath] = "{}",
        [removed] = "image to remove",
        [kept] = "kept in the APK",
        [changed] = "bundled image"
    };
    var placement = new Dictionary<string, PackagedFile>();
    var assets = new Dictionary<string, string>();
    foreach (var (path, value) in baselineFiles.Append(KeyValuePair.Create(configPath, """{"Enabled":false}""")))
    {
        string name = $"payload/{Fingerprint(value).Sha256}{Path.GetExtension(path)}";
        placement[path] = new PackagedFile(name, path.EndsWith(".png", StringComparison.Ordinal));
        assets[name] = value;
    }
    var layout = new ContentLayout("apk-one", placement);
    var sparse = new ContentUpdateStore(sparseRoot, layout);
    var baseline = new ContentIndex(1, 1, baselineFiles.ToDictionary(pair => pair.Key, pair => Fingerprint(pair.Value)));
    sparse.PrepareBaseline(baseline, 1, name => new MemoryStream(System.Text.Encoding.UTF8.GetBytes(assets[name])));
    bool Local(string path) => File.Exists(Path.Combine(sparseRoot, path));
    Require(sparse.Installed?.Layout == layout.Id && Local(manifestPath) && Local(configPath)
        && !Local(kept) && !Local(changed), "A clean APK prepares only physical files.");

    var overrideFiles = new Dictionary<string, string> { [changed] = "downloaded image" };
    Zip(archive, "content-delta.json",
        new ContentDelta(2, 1, 1, overrideFiles.ToDictionary(item => item.Key, item => Fingerprint(item.Value)), [removed]),
        overrideFiles);
    sparse.Stage(archive, 2, 1, 1, default);
    Require(sparse.ApplyPending(1) && Local(changed) && !sparse.Installed!.Files.ContainsKey(removed)
        && !layout.TryGetStreamed(changed, sparse.Installed.Files[changed], out _),
        "A delta overlays a changed APK asset and hides a deleted asset.");
    sparse.ConfirmLaunch();

    baselineFiles.Remove(removed);
    var catchUp = new ContentIndex(3, 1, baselineFiles.ToDictionary(pair => pair.Key, pair => Fingerprint(pair.Value)));
    Zip(archive, ContentUpdateStore.IndexName, catchUp, baselineFiles);
    sparse.Stage(archive, 3, null, 1, default);
    Require(sparse.ApplyPending(1) && sparse.Installed?.Version == 3 && !Local(changed) && !Local(kept)
        && Local(configPath) && layout.TryGetStreamed(changed, sparse.Installed.Files[changed], out _),
        "Full fallback reuses unchanged APK files and clears overrides that revert to the APK baseline.");
    sparse.ConfirmLaunch();

    var rebase = new ContentUpdateStore(sparseRoot, layout with { Id = "apk-two" });
    rebase.PrepareBaseline(baseline, 1, name => new MemoryStream(System.Text.Encoding.UTF8.GetBytes(assets[name])));
    Require(rebase.Installed?.Version == 3 && rebase.Installed.Layout == "apk-two" && !rebase.Installed.Files.ContainsKey(removed),
        "An APK replacement keeps a newer content version when its inputs are still available.");

    string changedInApk = "new APK image";
    var replacementFiles = new Dictionary<string, ContentFile>(baseline.Files) { [changed] = Fingerprint(changedInApk) };
    var replacementPlacement = new Dictionary<string, PackagedFile>(placement)
    {
        [changed] = new($"payload/{Fingerprint(changedInApk).Sha256}.png", Streamed: true)
    };
    var replacement = new ContentUpdateStore(sparseRoot, new ContentLayout("apk-three", replacementPlacement));
    replacement.PrepareBaseline(baseline with { Files = replacementFiles }, 1,
        name => new MemoryStream(System.Text.Encoding.UTF8.GetBytes(assets[name])));
    Require(replacement.Installed?.Version == 1 && Local(configPath) && !Local(changed),
        "An APK replacement with unavailable older assets restores a complete baseline.");

    using var rsa = RSA.Create(2048);
    var asset = new UpdateAsset("https://github.com/example/asset", 5, new string('a', 64));
    var manifest = new UpdateManifest(1, "com.qninhdt.svve",
        new AppRelease("1.0.0", 1, new() { ["arm64"] = asset }), new ContentRelease(8, 1, asset, new() { [3] = asset }));
    byte[] bytes = JsonSerializer.SerializeToUtf8Bytes(manifest, ContentUpdateStore.Json);
    byte[] signature = rsa.SignData(bytes, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
    Require(UpdateManifest.Verify(bytes, signature, rsa.ExportSubjectPublicKeyInfoPem()).Content.Version == 8, "Signed manifest loads.");
    var newer = manifest with { App = manifest.App with { VersionCode = 2 },
        Content = manifest.Content with { Full = asset with { Size = 10 } } };
    Require(newer.PickUpdate(3, 1, "arm64") is { SourceVersion: 3, ContentVersion: 8 }, "Prefer the smaller matching delta.");
    Require(newer.PickUpdate(4, 1, "arm64") is { SourceVersion: null, ContentVersion: 8 }, "Use full content without a matching delta.");
    Require(manifest.PickUpdate(3, 1, "arm64")?.SourceVersion is null, "Skip a delta as large as the full download.");
    var needsApp = newer with { Content = newer.Content with { MinimumAppCode = 2 } };
    Require(needsApp.PickUpdate(3, 1, "arm64") is { AppCode: 2 }, "Require compatible APK before content.");
    Reject(() => needsApp.PickUpdate(3, 1, "x64"));
    Require(newer.PickUpdate(8, 2, "arm64") is null, "No update when current.");
    var target = asset with { Size = 10 };
    var patched = needsApp with { App = needsApp.App with { Apks = new() { ["arm64"] = target }, Patches = new() { [1] = asset } } };
    Require(patched.PickUpdate(3, 1, "arm64")?.FullApk == target, "Patch has the signed APK fallback.");
    Require(patched.PickUpdate(8, 0, "arm64")?.Asset == target, "Unknown APK source uses the full APK.");
    var runtime = patched with { Runtime = new RuntimeRelease(3, 2, asset) };
    Require(runtime.PickUpdate(8, 2, "arm64", 2)?.RuntimeVersion == 3, "Runtime update for the current APK.");
    Require(runtime.PickUpdate(8, 2, "arm64", 3) is null, "No runtime downgrade.");
    Require(runtime.PickUpdate(8, 1, "arm64")?.IsApk == true, "Runtime only works on its exact APK.");
    UpdateManifest VerifySigned(UpdateManifest value)
    {
        byte[] data = JsonSerializer.SerializeToUtf8Bytes(value, ContentUpdateStore.Json);
        return UpdateManifest.Verify(data, rsa.SignData(data, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1),
            rsa.ExportSubjectPublicKeyInfoPem());
    }
    Require(VerifySigned(runtime).App.Patches![1] == asset, "Signed patches and runtime deserialize.");
    Reject(() => VerifySigned(runtime with { Runtime = new RuntimeRelease(1, 9, asset) }));
    Reject(() => VerifySigned(patched with { App = patched.App with { Patches = new() { [2] = asset } } }));
    Require((patched with { App = patched.App with { EmbeddedContent = 8 }, Content = newer.Content })
        .PickUpdate(3, 1, "arm64")?.FullApk == target, "Skip redundant content when patch includes it.");
    var runtimeRoot = Path.Combine(root, "runtime");
    var slots = new RuntimeStore(runtimeRoot, 2);
    string bundle = Path.Combine(root, "runtime.zip");
    using (var zip = ZipFile.Open(bundle, ZipArchiveMode.Create))
        zip.CreateEntryFromFile(archive, "smapi.zip");
    slots.Stage(bundle, 1, default);
    Require(slots.PendingVersion == 1 && slots.Version == 0, "Runtime download leaves active assemblies alone.");
    slots.BeginLaunch();
    Require(slots.Version == 1 && File.Exists(Path.Combine(slots.DirectoryPath!, "smapi.zip")), "Trial runtime is ready.");
    slots.ConfirmLaunch();
    slots.Stage(bundle, 2, default);
    slots.BeginLaunch();
    slots = new RuntimeStore(runtimeRoot, 2);
    slots.BeginLaunch();
    Require(slots.Version == 1 && !Directory.Exists(Path.Combine(runtimeRoot, "2", "2")), "Failed launch restores prior runtime.");
    Reject(() => slots.Stage(archive, 3, default));
    var upgraded = new RuntimeStore(runtimeRoot, 3);
    upgraded.BeginLaunch();
    Require(upgraded.Version == 0 && !Directory.Exists(Path.Combine(runtimeRoot, "2")), "APK upgrade resets runtime.");

    string patch = Path.Combine(root, "apk.patch");
    using (var writer = new BinaryWriter(new GZipStream(File.Create(patch), CompressionLevel.Fastest)))
    {
        writer.Write("SVVE1"u8);
        writer.Write(1L);
        writer.Write(2L);
        writer.Write(-1L);
        writer.Write(1L);
        writer.Write((byte)'!');
    }
    Write("base.apk", "abcd");
    string rebuilt = Path.Combine(root, "new.apk");
    var expected = asset with { Size = 3, Sha256 = Fingerprint("bc!").Sha256 };
    ApkPatch.Apply(Path.Combine(root, "base.apk"), patch, rebuilt, expected, default);
    Require(Read("new.apk") == "bc!", "APK reconstruction copies and inserts bytes.");
    Reject(() => ApkPatch.Apply(Path.Combine(root, "base.apk"), patch, rebuilt, asset with { Size = 3 }, default));
    Reject(() => ApkPatch.Apply(Path.Combine(root, "base.apk"), patch, rebuilt, expected with { Size = 1 }, default));
    if (args.Length == 3)
    {
        using var apk = File.OpenRead(args[2]);
        var actual = asset with { Size = apk.Length, Sha256 = Convert.ToHexString(SHA256.HashData(apk)) };
        ApkPatch.Apply(args[0], args[1], rebuilt, actual, default);
        Console.WriteLine($"Verified APK {actual.Size} bytes, SHA-256 {actual.Sha256}");
    }
    bytes[0] ^= 1;
    Reject(() => UpdateManifest.Verify(bytes, signature, rsa.ExportSubjectPublicKeyInfoPem()));
    Console.WriteLine("SVVE update tests passed.");
}
finally
{
    Directory.Delete(root, recursive: true);
}

void Write(string path, string text)
{
    string destination = Path.Combine(root, path);
    Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
    File.WriteAllText(destination, text);
}

string Read(string path) => File.ReadAllText(Path.Combine(root, path));
static ContentFile Fingerprint(string text)
{
    var bytes = System.Text.Encoding.UTF8.GetBytes(text);
    return new ContentFile(bytes.LongLength, Convert.ToHexString(SHA256.HashData(bytes)));
}

static void Zip<T>(string path, string metadataName, T metadata, Dictionary<string, string> entries)
{
    File.Delete(path);
    using var zip = ZipFile.Open(path, ZipArchiveMode.Create);
    foreach (var (name, value) in entries.Append(KeyValuePair.Create(metadataName, JsonSerializer.Serialize(metadata, ContentUpdateStore.Json))))
    {
        using var writer = new StreamWriter(zip.CreateEntry(name).Open());
        writer.Write(value);
    }
}

static void Reject(Action run)
{
    try
    {
        run();
        throw new Exception("Expected update rejection.");
    }
    catch (InvalidDataException) { }
}

static void Require(bool ok, string message)
{
    if (!ok)
        throw new Exception(message);
}
