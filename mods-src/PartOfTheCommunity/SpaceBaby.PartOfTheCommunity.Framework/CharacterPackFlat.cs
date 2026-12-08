using System;
using System.Collections.Generic;

namespace SpaceBaby.PartOfTheCommunity.Framework;

public class CharacterPackFlat
{
	public Dictionary<string, CharacterEntry> Characters { get; set; } = new Dictionary<string, CharacterEntry>(StringComparer.OrdinalIgnoreCase);
}
