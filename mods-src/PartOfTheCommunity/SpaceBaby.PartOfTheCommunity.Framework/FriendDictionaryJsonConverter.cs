using System;
using System.Collections.Generic;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace SpaceBaby.PartOfTheCommunity.Framework;

internal sealed class FriendDictionaryJsonConverter : JsonConverter<Dictionary<string, bool>>
{
	public override Dictionary<string, bool> ReadJson(JsonReader reader, Type objectType, Dictionary<string, bool> existingValue, bool hasExistingValue, JsonSerializer serializer)
	{
		//IL_0017: Unknown result type (might be due to invalid IL or missing references)
		//IL_001e: Invalid comparison between Unknown and I4
		//IL_002a: Unknown result type (might be due to invalid IL or missing references)
		//IL_002f: Unknown result type (might be due to invalid IL or missing references)
		//IL_0030: Unknown result type (might be due to invalid IL or missing references)
		//IL_0032: Invalid comparison between Unknown and I4
		//IL_003e: Unknown result type (might be due to invalid IL or missing references)
		//IL_0043: Unknown result type (might be due to invalid IL or missing references)
		//IL_0034: Unknown result type (might be due to invalid IL or missing references)
		//IL_0036: Invalid comparison between Unknown and I4
		//IL_00ac: Unknown result type (might be due to invalid IL or missing references)
		//IL_00b1: Unknown result type (might be due to invalid IL or missing references)
		//IL_011e: Unknown result type (might be due to invalid IL or missing references)
		//IL_013b: Unknown result type (might be due to invalid IL or missing references)
		//IL_005e: Unknown result type (might be due to invalid IL or missing references)
		//IL_0065: Invalid comparison between Unknown and I4
		Dictionary<string, bool> dictionary = existingValue ?? new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
		dictionary.Clear();
		if ((int)reader.TokenType == 11)
		{
			return dictionary;
		}
		JToken val = JToken.Load(reader);
		JTokenType type = val.Type;
		if ((int)type != 1)
		{
			if ((int)type != 2)
			{
				throw new JsonSerializationException($"Unexpected token {val.Type} when parsing friends. Expected an object or an array of strings.");
			}
			foreach (JToken item in val.Children())
			{
				string text = Extensions.Value<string>((IEnumerable<JToken>)item)?.Trim();
				if (!string.IsNullOrWhiteSpace(text))
				{
					dictionary[text] = true;
				}
			}
		}
		else
		{
			foreach (JProperty item2 in val.Children<JProperty>())
			{
				bool value = (((int)item2.Value.Type == 9) ? Extensions.Value<bool>((IEnumerable<JToken>)item2.Value) : item2.Value.ToObject<bool>(serializer));
				dictionary[item2.Name] = value;
			}
		}
		return dictionary;
	}

	public override void WriteJson(JsonWriter writer, Dictionary<string, bool> value, JsonSerializer serializer)
	{
		serializer.Serialize(writer, (object)(value ?? new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase)));
	}
}
