using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Xml.Serialization;
using HarmonyLib;
using Spacechase.Shared.Patching;
using SpaceCore.Events;
using SpaceShared;
using StardewModdingAPI;
using StardewValley;
using StardewValley.Events;

namespace SpaceCore.Patches
{
    /// <summary>Applies Harmony patches to <see cref="Utility"/>.</summary>
    [SuppressMessage("ReSharper", "InconsistentNaming", Justification = DiagnosticMessages.NamedForHarmony)]
    internal class SerializationPatcher : BasePatcher
    {
        /*********
        ** Public methods
        *********/
        private static FieldInfo? StructModelTypeField;
        private static PropertyInfo? ModelScopeProp;
        private static PropertyInfo? TypeScopeProp;
        private static MethodInfo? GetTypeDescMethod;
        private static ConstructorInfo? FieldModelCtor;

        /// <inheritdoc />
        public override void Apply(Harmony harmony, IMonitor monitor)
        {
            Assembly xmlAsm = typeof(XmlSerializer).Assembly;
            Type? structModelType = xmlAsm.GetType("System.Xml.Serialization.StructModel") ?? AccessTools.TypeByName("System.Xml.Serialization.StructModel");
            Type? fieldModelType = xmlAsm.GetType("System.Xml.Serialization.FieldModel") ?? AccessTools.TypeByName("System.Xml.Serialization.FieldModel");
            Type? typeDescType = xmlAsm.GetType("System.Xml.Serialization.TypeDesc") ?? AccessTools.TypeByName("System.Xml.Serialization.TypeDesc");

            if (structModelType != null)
            {
                StructModelTypeField = AccessTools.Field(structModelType, "_type");
                ModelScopeProp = AccessTools.Property(structModelType, "ModelScope");
                if (ModelScopeProp != null)
                {
                    TypeScopeProp = AccessTools.Property(ModelScopeProp.PropertyType, "TypeScope");
                    if (TypeScopeProp != null)
                    {
                        GetTypeDescMethod = AccessTools.Method(
                            TypeScopeProp.PropertyType,
                            "GetTypeDesc",
                            new[] { typeof(Type), typeof(MemberInfo), typeof(bool), typeof(bool) }
                        );
                    }
                }
            }
            if (fieldModelType != null && typeDescType != null)
            {
                FieldModelCtor = AccessTools.Constructor(fieldModelType, new[] { typeof(MemberInfo), typeof(Type), typeDescType });
            }

            harmony.Patch(
                original: AccessTools.Method(structModelType, "GetMemberInfos"),
                postfix: this.GetHarmonyMethod(nameof(After_GetMemberInfos))
            );

            harmony.Patch(
                original: AccessTools.Method(structModelType, "GetPropertyModel"),
                postfix: this.GetHarmonyMethod(nameof(After_GetPropertyModel))
            );
        }

        /*********
        ** Private methods
        *********/
        /// <summary>The method to call after <see cref="StructModel.GetMemberInfos"/>.</summary>
        private static void After_GetMemberInfos(object __instance, ref MemberInfo[] __result)
        {
            var type = (Type)StructModelTypeField!.GetValue(__instance)!;
            if (!SpaceCore.CustomProperties.TryGetValue(type, out var customProps))
                return;

            var ret = new List<MemberInfo>(__result.Length + customProps.Count);
            ret.AddRange(__result);
            foreach (var prop in customProps)
                ret.Add(prop.Value.GetFakePropertyInfo());
            __result = ret.ToArray();
        }

        /// <summary>The method to call after <see cref="StructModel.GetPropertyModel"/>.</summary>
        private static void After_GetPropertyModel(object __instance, PropertyInfo propertyInfo, ref object __result)
        {
            if (__result == null
                && propertyInfo.DeclaringType != null
                && SpaceCore.CustomProperties.TryGetValue(propertyInfo.DeclaringType, out var customProps)
                && customProps.TryGetValue(propertyInfo.Name, out var myProp))
            {
                object modelScope = ModelScopeProp!.GetValue(__instance)!;
                object typeScope = TypeScopeProp!.GetValue(modelScope)!;
                object typeDesc = GetTypeDescMethod!.Invoke(typeScope, new object[] { propertyInfo.PropertyType, propertyInfo, true, false })!;
                __result = FieldModelCtor!.Invoke(new object[] { propertyInfo, myProp.PropertyType, typeDesc });
            }
        }
    }
}
