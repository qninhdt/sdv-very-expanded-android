using System;
using System.Runtime.CompilerServices;

[assembly: IgnoresAccessChecksTo("StardewValley")]
[assembly: IgnoresAccessChecksTo("StardewValley.GameData")]
[assembly: IgnoresAccessChecksTo("MonoGame.Framework")]
[assembly: IgnoresAccessChecksTo("xTile")]
[assembly: IgnoresAccessChecksTo("StardewModdingAPI")]

namespace System.Runtime.CompilerServices
{
    [AttributeUsage(AttributeTargets.Assembly, AllowMultiple = true)]
    internal sealed class IgnoresAccessChecksToAttribute : Attribute
    {
        public string AssemblyName { get; }
        public IgnoresAccessChecksToAttribute(string assemblyName) => AssemblyName = assemblyName;
    }
}
