using Launcher.Game.Rewriter;
using Newtonsoft.Json;
using System.IO;

namespace Launcher.UI;

internal static class GameCloner
{
    static string StatePath => Path.Combine(FileTool.InternalFilesDir, "cloner_state.json");

    sealed class ClonerState
    {
        public int LastLauncherBuildCode { get; set; }
    }

    static bool NeedsSetup()
    {
        try
        {
            return JsonConvert.DeserializeObject<ClonerState>(File.ReadAllText(StatePath))?.LastLauncherBuildCode
                    != ApkTool.LauncherBuildCode
                || !File.Exists(GameAssemblyManager.StardewValleyFilePath);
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

        TaskTool.NewLine("Patching StardewValley.dll");
        using (var stream = File.Open(GameAssemblyManager.StardewValleyFilePath, FileMode.Open, FileAccess.ReadWrite))
        using (var assembly = StardewGameRewriter.ReadAssembly(stream))
        {
            StardewGameRewriter.Rewrite(assembly);
            StardewAudioRewriter.Rewrite(assembly);
            assembly.Write();
        }

        var state = new ClonerState { LastLauncherBuildCode = ApkTool.LauncherBuildCode };
        File.WriteAllText(StatePath, JsonConvert.SerializeObject(state));
        TaskTool.NewLine("Game files ready");
    }
}
