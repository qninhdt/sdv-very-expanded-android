[Nexusmods Page](https://www.nexusmods.com/stardewvalley/mods/26194)

QuickSave provides a C# API that you can use to add compatibility to your mod.\
Simply embed the following file into your project and call `ModRegistry.GetApi` after GameLaunched.\
[IQuickSaveAPI.cs](https://gitlab.com/delixx/stardew-valley/quicksave/-/blob/main/QuickSave/API/IQuickSaveAPI.cs?ref_type=heads)

**Example:**
```cs
public override void Entry(IModHelper helper)
{
    helper.Events.GameLoop.GameLaunched += GameLaunched;
}

private static void GameLaunched(object sender, StardewModdingAPI.Events.GameLaunchedEventArgs e)
{
    if (!Helper.ModRegistry.IsLoaded("DLX.QuickSave"))
        return;

    var api = Helper.ModRegistry.GetApi<IQuickSaveAPI>("DLX.QuickSave")
    api.SavingEvent += Api_SavingEvent;
}

private static void Api_SavingEvent(object sender, ISavingEventArgs e)
{
    //Your code could go here
}
```