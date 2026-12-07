using System;
using System.Collections.Generic;
using StardewModdingAPI;

namespace Common.Integrations;

public interface IContentPatcherAPI
{
	bool IsConditionsApiReady { get; }

	void RegisterToken(IManifest mod, string name, Func<IEnumerable<string>?> getValue);

	void RegisterToken(IManifest mod, string name, object token);
}
