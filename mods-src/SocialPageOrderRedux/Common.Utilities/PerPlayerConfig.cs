using Newtonsoft.Json;
using StardewValley;

namespace Common.Utilities;

public static class PerPlayerConfig
{
	public static void SaveConfigOption<T>(Farmer farmer, string key, T value)
	{
		if (farmer != null)
		{
			string value2 = JsonConvert.SerializeObject((object)value);
			farmer.modData[key] = value2;
		}
	}

	public static bool TryLoadConfigOption<T>(Farmer farmer, string key, out T value)
	{
		if (farmer != null && farmer.modData.TryGetValue(key, out var value2))
		{
			value = JsonConvert.DeserializeObject<T>(value2);
			return true;
		}
		value = default(T);
		return false;
	}

	public static T LoadConfigOption<T>(Farmer farmer, string key, T defaultValue)
	{
		if (!TryLoadConfigOption<T>(farmer, key, out var value))
		{
			return defaultValue;
		}
		return value;
	}
}
