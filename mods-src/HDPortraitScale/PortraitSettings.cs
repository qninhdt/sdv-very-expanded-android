using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using StardewModdingAPI;
using StardewValley.Menus;

namespace HDPortraitScale;

[HarmonyPatch]
internal static class PortraitSettings
{
    const string PortraitPackId = "VeryExpanded.HDPortraits";
    static IModRegistry? registry;

    internal static void Register(IModRegistry modRegistry, Harmony harmony)
    {
        registry = modRegistry;
        harmony.CreateClassProcessor(typeof(PortraitSettings)).Patch();
    }

    [HarmonyTargetMethod]
    static MethodBase FindOptionsConstructor()
        => AccessTools.Constructor(AccessTools.TypeByName("StardewValley.Menus.OptionsPage"),
            [typeof(int), typeof(int), typeof(int), typeof(int), typeof(float), typeof(float)]);

    [HarmonyPostfix]
    static void AddOption(List<OptionsElement> ___options)
    {
        var pack = registry?.Get(PortraitPackId);
        var api = registry?.GetApi<IConfigMenuApi>("spacechase0.GenericModConfigMenu");
        if (pack is null || api is null)
            return;

        ___options.Insert(1, new OptionsButton("SVVE AI Portraits", () =>
        {
            api.OpenModMenuAsChildMenu(pack.Manifest);
        }));
    }
}

public interface IConfigMenuApi
{
    void OpenModMenuAsChildMenu(IManifest mod);
}
