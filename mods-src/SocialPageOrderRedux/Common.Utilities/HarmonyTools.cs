using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;
using StardewModdingAPI;

namespace Common.Utilities;

public static class HarmonyTools
{
	public enum ParameterLocation
	{
		FromLocal,
		FromArgument
	}

	public static int RemoveFunctionCall(List<CodeInstruction> instructions, int position, bool willReplaceMethod = false, bool relocateLabels = true)
	{
		if (!willReplaceMethod && GetReturnCount(instructions[position].opcode, instructions[position].operand) > 0)
		{
			throw new ArgumentException("Do not try to remove a method that pushes to the stack.");
		}
		(int, int) dependencies = GetDependencies(instructions, position);
		for (int num = dependencies.Item2 - 1; num > dependencies.Item1 - 1; num--)
		{
			if (relocateLabels && instructions[num].labels.Any())
			{
				instructions[num + 1].labels.AddRange(instructions[num].labels);
			}
			instructions.RemoveAt(num);
		}
		return dependencies.Item1;
	}

	public static int AddFunctionCall(MethodBase baseMethod, List<CodeInstruction> instructions, int position, MethodInfo method, ParameterLocation[] parameterLocations)
	{
		List<CodeInstruction> list = MakeFunctionCallCodes(baseMethod, method, parameterLocations);
		for (int num = list.Count - 1; num >= 0; num--)
		{
			instructions.Insert(position, list[num]);
		}
		return position + list.Count;
	}

	public static List<CodeInstruction> MakeFunctionCallCodes(MethodBase baseMethod, MethodInfo method, ParameterLocation[] parameterLocations)
	{
		if (parameterLocations.Length != GetParameterCount(method))
		{
			throw new ArgumentException("The method's parameter count must match the length of parameterLocations!");
		}
		List<CodeInstruction> list = new List<CodeInstruction>();
		int num = 0;
		if (!method.IsStatic)
		{
			num = 1;
			list.Add(Load(baseMethod, method.DeclaringType, parameterLocations[0]));
		}
		for (int i = 0; i < method.GetParameters().Length; i++)
		{
			list.Add(Load(baseMethod, method.GetParameters()[i].ParameterType, parameterLocations[i + num]));
		}
		list.Add(new CodeInstruction(OpCodes.Call, method));
		return list;
	}

	private static CodeInstruction Load(MethodBase method, Type type, ParameterLocation location)
	{
		if (location == ParameterLocation.FromArgument)
		{
			int parameterNumber = GetParameterNumber(method, type);
			return LoadArg(parameterNumber, isAddress: false);
		}
		int firstLocalWithType = GetFirstLocalWithType(method, type);
		return LoadLocal(firstLocalWithType, isAddress: false);
	}

	private static int GetParameterNumber(MethodBase method, Type parameterType)
	{
		int num = 0;
		if (!method.IsStatic)
		{
			if (method.DeclaringType.IsAssignableTo(parameterType))
			{
				return 0;
			}
			num++;
		}
		for (int i = 0; i < method.GetParameters().Length; i++)
		{
			if (method.GetParameters()[i].ParameterType.IsAssignableTo(parameterType))
			{
				return i + num;
			}
		}
		throw new ArgumentException($"There is no parameter of type {parameterType}!");
	}

	private static int GetFirstLocalWithType(MethodBase method, Type type)
	{
		if (!method.HasMethodBody())
		{
			throw new ArgumentException("The given method has no body!");
		}
		foreach (LocalVariableInfo localVariable in method.GetMethodBody().LocalVariables)
		{
			if (localVariable.LocalType.IsAssignableTo(type))
			{
				return localVariable.LocalIndex;
			}
		}
		throw new ArgumentException($"There is no local variable of type {type}!");
	}

	private static CodeInstruction LoadArg(int number, bool isAddress)
	{
		if (isAddress)
		{
			if (number < 255)
			{
				return new CodeInstruction(OpCodes.Ldarga_S, (byte)number);
			}
			return new CodeInstruction(OpCodes.Ldarga, (ushort)number);
		}
		if (number < 255)
		{
			return number switch
			{
				0 => new CodeInstruction(OpCodes.Ldarg_0), 
				1 => new CodeInstruction(OpCodes.Ldarg_1), 
				2 => new CodeInstruction(OpCodes.Ldarg_2), 
				3 => new CodeInstruction(OpCodes.Ldarg_3), 
				_ => new CodeInstruction(OpCodes.Ldarg_S, (byte)number), 
			};
		}
		return new CodeInstruction(OpCodes.Ldarg, (ushort)number);
	}

	private static CodeInstruction LoadLocal(int number, bool isAddress)
	{
		if (isAddress)
		{
			if (number < 255)
			{
				return new CodeInstruction(OpCodes.Ldloca_S, (byte)number);
			}
			return new CodeInstruction(OpCodes.Ldloca, (ushort)number);
		}
		if (number < 255)
		{
			return number switch
			{
				0 => new CodeInstruction(OpCodes.Ldloc_0), 
				1 => new CodeInstruction(OpCodes.Ldloc_1), 
				2 => new CodeInstruction(OpCodes.Ldloc_2), 
				3 => new CodeInstruction(OpCodes.Ldloc_3), 
				_ => new CodeInstruction(OpCodes.Ldloc_S, (byte)number), 
			};
		}
		return new CodeInstruction(OpCodes.Ldloc, (ushort)number);
	}

	public static (int, int) GetDependencies(List<CodeInstruction> instructions, int position)
	{
		int num = GetParameterCount(instructions[position].opcode, instructions[position].operand);
		if (num == 0)
		{
			return (position, position + 1);
		}
		int num2 = position - 1;
		while (true)
		{
			CodeInstruction codeInstruction = instructions[num2];
			num -= GetReturnCount(codeInstruction.opcode, codeInstruction.operand);
			num += GetParameterCount(codeInstruction.opcode, codeInstruction.operand);
			if (num < 0)
			{
				throw new ArgumentException("Invalid program!");
			}
			if (num == 0)
			{
				break;
			}
			if (--num2 < 0)
			{
				throw new ArgumentException("Invalid program!");
			}
		}
		return (num2, position + 1);
	}

	public static int GetParameterCount(OpCode opCode, object operand)
	{
		return opCode.StackBehaviourPop switch
		{
			StackBehaviour.Pop0 => 0, 
			StackBehaviour.Pop1 => 1, 
			StackBehaviour.Pop1_pop1 => 2, 
			StackBehaviour.Popi => 1, 
			StackBehaviour.Popi_pop1 => 2, 
			StackBehaviour.Popi_popi => 2, 
			StackBehaviour.Popi_popi8 => 2, 
			StackBehaviour.Popi_popi_popi => 3, 
			StackBehaviour.Popi_popr4 => 2, 
			StackBehaviour.Popi_popr8 => 2, 
			StackBehaviour.Popref => 1, 
			StackBehaviour.Popref_pop1 => 2, 
			StackBehaviour.Popref_popi => 2, 
			StackBehaviour.Popref_popi_popi => 3, 
			StackBehaviour.Popref_popi_popi8 => 3, 
			StackBehaviour.Popref_popi_popr4 => 3, 
			StackBehaviour.Popref_popi_popr8 => 3, 
			StackBehaviour.Popref_popi_popref => 3, 
			StackBehaviour.Popref_popi_pop1 => 3, 
			StackBehaviour.Varpop => (operand is MethodInfo method) ? GetParameterCount(method) : (-1), 
			_ => -1, 
		};
	}

	public static int GetParameterCount(MethodInfo method)
	{
		return method.GetParameters().Length + ((!method.IsStatic) ? 1 : 0);
	}

	public static int GetReturnCount(OpCode opCode, object operand)
	{
		return opCode.StackBehaviourPush switch
		{
			StackBehaviour.Push0 => 0, 
			StackBehaviour.Push1 => 1, 
			StackBehaviour.Push1_push1 => 1, 
			StackBehaviour.Pushi => 1, 
			StackBehaviour.Pushi8 => 1, 
			StackBehaviour.Pushr4 => 1, 
			StackBehaviour.Pushr8 => 1, 
			StackBehaviour.Pushref => 1, 
			StackBehaviour.Varpush => (!(operand is MethodInfo methodInfo) || !(methodInfo.ReturnType == typeof(void))) ? 1 : 0, 
			_ => -1, 
		};
	}

	public static void Print(IMonitor monitor, IEnumerable<CodeInstruction> codes)
	{
		foreach (CodeInstruction code in codes)
		{
			monitor.Log($"{code.opcode} | {code.operand}");
		}
	}
}
