using StardewModdingAPI;
using StardewValley;

namespace Common.Utilities;

public static class PerSaveConfig
{
	public static void SaveConfigOption<TModel>(IModHelper helper, string key, TModel value) where TModel : class
	{
		if (Game1.IsMasterGame && Context.IsWorldReady)
		{
			helper.Data.WriteSaveData(key, value);
		}
	}

	public static bool TryLoadConfigOption<TModel>(IModHelper helper, string key, out TModel value) where TModel : class
	{
		if (!Game1.IsMasterGame || !Context.IsWorldReady)
		{
			value = null;
			return false;
		}
		value = helper.Data.ReadSaveData<TModel>(key);
		return value != null;
	}

	public static TModel LoadConfigOption<TModel>(IModHelper helper, string key, TModel defaultValue) where TModel : class
	{
		if (!TryLoadConfigOption<TModel>(helper, key, out var value))
		{
			return defaultValue;
		}
		return value;
	}
}
