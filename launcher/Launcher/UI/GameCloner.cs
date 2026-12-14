using Launcher.Game.Rewriter;
using System.IO;
using System.Text.Json;

namespace Launcher.UI;

internal static class GameCloner
{
    static string StatePath => Path.Combine(FileTool.InternalFilesDir, "cloner_state.json");
    static string PrewrittenMarkerPath => Path.Combine(GameAssemblyManager.AssembliesDirPath, "stardew-prewritten.txt");

    sealed class ClonerState
    {
        public int LastLauncherBuildCode { get; set; }
    }

    static bool NeedsSetup()
    {
        try
        {
            if (!File.Exists(StatePath) || !File.Exists(GameAssemblyManager.StardewValleyFilePath))
                return true;
            using var stream = File.OpenRead(StatePath);
            return JsonSerializer.Deserialize<ClonerState>(stream)?.LastLauncherBuildCode != ApkTool.LauncherBuildCode;
        }
        catch (IOException)
        {
            return true;
        }
        catch (JsonException)
        {
            return true;
        }
    }

    public static void Setup()
    {
        bool needsSetup = NeedsSetup();
        if (needsSetup)
        {
            TaskTool.NewLine("Copying game assemblies");
            GameAssemblyManager.VerifyAssemblies();
            GameAssemblyManager.VerifyLibs();
        }

        GameAssemblyManager.LoadAssembly(GameAssemblyManager.MonoGameDLLFileName);
        if (!needsSetup)
            return;

        // Fast path: if game-assemblies.zip shipped StardewValley.dll pre-rewritten by
        // StardewGameRewriter + StardewAudioRewriter at build time, skip the 9.3 MiB runtime Cecil rewrite.
        if (!File.Exists(PrewrittenMarkerPath))
        {
            TaskTool.NewLine("Patching StardewValley.dll");
            using (var stream = File.Open(GameAssemblyManager.StardewValleyFilePath, FileMode.Open, FileAccess.ReadWrite))
            using (var assembly = StardewGameRewriter.ReadAssembly(stream))
            {
                StardewGameRewriter.Rewrite(assembly);
                StardewAudioRewriter.Rewrite(assembly);
                assembly.Write();
            }
        }

        var state = new ClonerState { LastLauncherBuildCode = ApkTool.LauncherBuildCode };
        File.WriteAllText(StatePath, JsonSerializer.Serialize(state));
        TaskTool.NewLine("Game files ready");
    }
}
