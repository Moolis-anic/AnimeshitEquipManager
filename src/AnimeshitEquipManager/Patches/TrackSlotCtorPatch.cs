using AnimeshitEquipManager.Modules;
using EFT;
using EFT.InventoryLogic;
using HarmonyLib;
using UnityEngine;

namespace AnimeshitEquipManager.Patches
{
	/// <summary>
	/// Tracks every equipment slot view from construction on, so a slot that is created before
	/// its model exists is still watched. The constructor signature of this game version is
	/// (PlayerBody, Slot, Transform, EquipmentSlot, Slot, Transform, bool).
	/// </summary>
	[HarmonyPatch(
		typeof(PlayerBody.SlotView),
		MethodType.Constructor,
		new[]
		{
			typeof(PlayerBody),
			typeof(Slot),
			typeof(Transform),
			typeof(EquipmentSlot),
			typeof(Slot),
			typeof(Transform),
			typeof(bool)
		})]
	internal static class TrackSlotCtorPatch
	{
		private static void Postfix(PlayerBody.SlotView __instance)
		{
			Visibility.Track(__instance);
		}
	}
}
