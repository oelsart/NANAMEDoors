using HarmonyLib;
using RimWorld;
using System.Reflection;
using System.Reflection.Emit;
using UnityEngine;
using Verse;
using Verse.AI;

namespace NanameDoors;

[StaticConstructorOnStartup]
internal class HarmonyPatches
{
	static HarmonyPatches()
	{
		var harmony = new Harmony("com.harmony.rimworld.nanamedoors");
		harmony.PatchAll(Assembly.GetExecutingAssembly());
	}
}

//DiagonalDoorの時StuckOpen無効化
[HarmonyPatch(typeof(Building_Door), "StuckOpen", MethodType.Getter)]
public static class Patch_Building_Door_StuckOpen
{
	public static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions,
		ILGenerator ILGenerator)
	{
		var codes = instructions.ToList();
		var label = ILGenerator.DefineLabel();
		codes[0] = codes[0].WithLabels(label);
		codes.InsertRange(0,
		[
			CodeInstruction.LoadArgument(0),
			new CodeInstruction(OpCodes.Isinst, typeof(Building_DiagonalDoor)),
			new CodeInstruction(OpCodes.Brfalse_S, label),
			new CodeInstruction(OpCodes.Ldc_I4_0),
			new CodeInstruction(OpCodes.Ret)
		]);
		return codes;
	}
}

[HarmonyPatch(typeof(Map), nameof(Map.FinalizeInit))]
public static class Patch_Map_FinalizeInit
{
	public static void Prefix(Map __instance)
	{
		foreach (var door in __instance.listerThings.GetThingsOfType<Building_DiagonalDoor>())
		{
			door.PreFinalizeInit();
		}
	}
}

//DoorからDoorへ移動する時コストが加算されるが、斜め移動の場合それを無視
[HarmonyPatch(typeof(PathGrid), "CalculatedCostAt")]
public static class Patch_PathGrid_CalculatedCostAt
{
	public static void Postfix(IntVec3 c, IntVec3 prevCell, Map ___map, ref int __result)
	{
		if (c.GetEdifice(___map) is Building_DiagonalDoor diagonalDoor)
		{
			if (diagonalDoor.wallPos.Contains(c) && __result < PathGrid.ImpassableCost - 100)
			{
				__result += 100;
				return;
			}

			if (prevCell.IsValid && prevCell.GetEdifice(___map) == diagonalDoor)
			{
				__result -= 45; //ドアからドアへ移動する時のコストを斜め移動時打ち消し
			}
		}
	}
}

[HarmonyPatch(typeof(BuildingSource), "SetBuildingData")]
public static class Patch_BuildingSource_SetBuildingData
{
	public static bool Prefix(int index, Map ___map)
	{
		return ___map.edificeGrid[index] is not Building_DiagonalDoor;
	}
}

[HarmonyPatch(typeof(Pawn_PathFollower), "NextCellDoorToWaitForOrManuallyOpen")]
public static class Patch_Pawn_PathFollower_NextCellDoorToWaitForOrManuallyOpen
{
	public static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions,
		ILGenerator generator)
	{
		var codes = instructions.ToList();
		var pos = codes.FindLastIndex(c => c.opcode == OpCodes.Ldloc_0);
		var labelLdloc = generator.DefineLabel();
		var labelLdnull = codes[pos - 1].operand;
		codes[pos] = codes[pos].WithLabels(labelLdloc);
		codes.InsertRange(pos,
		[
			CodeInstruction.LoadLocal(0),
			new CodeInstruction(OpCodes.Isinst, typeof(Building_DiagonalDoor)),
			new CodeInstruction(OpCodes.Brfalse_S, labelLdloc),
			CodeInstruction.LoadLocal(0),
			CodeInstruction.Call(typeof(Building_DiagonalDoor), "get_DrawPos"),
			CodeInstruction.LoadLocal(0),
			CodeInstruction.LoadField(typeof(Building_DiagonalDoor), "doorOffset"),
			new CodeInstruction(OpCodes.Ldc_R4, 0.5f),
			CodeInstruction.Call(typeof(Vector3), "op_Multiply", [typeof(Vector3), typeof(float)]),
			CodeInstruction.Call(typeof(Vector3), "op_Subtraction"),
			CodeInstruction.Call(typeof(IntVec3), "FromVector3", [typeof(Vector3)]),
			CodeInstruction.LoadArgument(0),
			CodeInstruction.LoadField(typeof(Pawn_PathFollower), "nextCell"),
			CodeInstruction.Call(typeof(IntVec3), "op_Equality"),
			new CodeInstruction(OpCodes.Brtrue_S, labelLdnull),
		]);
		return codes;
	}
}

[HarmonyPatch(typeof(Designator_Dropdown), "SetupFloatMenu")]
public static class Patch_Designator_Dropdown_SetupFloatMenu
{
	private static readonly AccessTools.FieldRef<FloatMenu, List<FloatMenuOption>> options =
		AccessTools.FieldRefAccess<FloatMenu, List<FloatMenuOption>>("options");

	private static bool Prepare()
	{
		return !ModCompat.MaterialSubMenu.Active && !ModCompat.NanameWalls.Active;
	}

	public static void Postfix(List<Designator> ___elements, Window __result)
	{
		if (__result is FloatMenu floatMenu &&
		    ___elements.All(static d => d is Designator_Build { PlacingDef: ThingDef { MadeFromStuff: true } }))
		{
			var optionList = options(floatMenu);
			optionList.Clear();
			foreach (var element in ___elements)
			{
				element.ProcessInput(Event.current);
				if (Find.WindowStack.TryGetWindow<FloatMenu>(out var floatMenu2))
				{
					optionList.AddRange(options(floatMenu2));
					floatMenu2.Close(false);
				}
				else
				{
					LongEventHandler.ExecuteWhenFinished(() =>
					{
						__result.Close(false);
						Find.DesignatorManager.Deselect();
					});
					return;
				}
			}
		}
	}
}

[HarmonyPatch("NoCrowdedContextMenu.Utilities.MenuOptionUtility", "OnBuildingPickerCreated")]
public static class Patch_MenuOptionUtility_OnBuildingPickerCreated
{
	private static bool Prepare() => ModCompat.ReplaceContextMenu.Active;

	public static void Prefix(List<Designator> buildings)
	{
		if (buildings.ElementAtOrDefault(0) is not Designator_Build designator_Build ||
		    buildings.ElementAtOrDefault(1) is not Designator_Build designator_Build2 ||
		    designator_Build.PlacingDef is not ThingDef { MadeFromStuff: true } thingDef ||
		    designator_Build2.PlacingDef is not ThingDef { MadeFromStuff: true } thingDef2 ||
		    !NanameDoors.Mod.nanameDoors.ContainsKey(thingDef) ||
		    !NanameDoors.Mod.nanameDoors.ContainsValue(thingDef2)) return;

		var count = designator_Build.Map.resourceCounter.AllCountedAmounts.Keys
			.Count(item => !item.IsStuff || !item.stuffProps.CanMake(thingDef) || (!DebugSettings.godMode &&
			                                                                       designator_Build.Map.listerThings
				                                                                       .ThingsOfDef(item).Count <= 0));

		for (var i = 0; i < count - 1; i++)
		{
			buildings.Insert(0, designator_Build);
		}

		for (var i = 0; i < count - 1; i++)
		{
			buildings.Add(designator_Build2);
		}
	}
}