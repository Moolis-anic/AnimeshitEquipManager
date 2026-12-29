using System;
using System.Collections.Generic;
using AnimeshitEquipManager.Modules;
using EFT;
using EFT.InventoryLogic;
using HarmonyLib;

namespace AnimeshitEquipManager.Patches
{
	/// <summary>
	/// Avatar icons (the PitFireTeam squad roster portraits, profile cards) are not live
	/// PlayerBody models: the game renders them once into a sprite through PlayerIconCreator and
	/// caches the sprite by a hash of the equipment. They never produce PlayerBody.SlotView
	/// callbacks, so renderer hiding cannot reach them and they keep showing slots that are
	/// hidden for the owner's audience.
	///
	/// Instead, the equipment handed to PlayerIconRequest is replaced with a clone that has the
	/// hidden slots removed. The removal changes the icon hash, which forces a fresh render of a
	/// clean portrait; the untouched cache entry of the visible gear is reused automatically once
	/// the gear is shown again. The original equipment is never modified, and the clone is only
	/// swapped in when something was actually removed, so fully visible gear keeps the exact
	/// original hash.
	/// </summary>
	[HarmonyPatch(
		typeof(PlayerIconRequest),
		MethodType.Constructor,
		new[] { typeof(InventoryEquipment), typeof(BodyCustomization) })]
	internal static class PlayerIconRequestPatch
	{
		private static void Prefix(ref InventoryEquipment equipment)
		{
			// Master switch off: the avatar icons render from the untouched original equipment.
			if (!EquipManagerPlugin.GearManagerEnabled || equipment == null) return;

			try
			{
				Audience audience = Owners.ResolveEquipmentAudience(equipment);
				if (audience == Audience.Unknown) return;

				InventoryEquipment clone = equipment.CloneItemWithSameId<InventoryEquipment>();
				if (clone == null) return;

				int removed = Visibility.StripHiddenSlots(audience, clone);
				if (removed <= 0) return;

				string equipmentId = equipment.Id;
				equipment = clone;
				LogStrip(audience, equipmentId, removed);
			}
			catch (Exception ex)
			{
				EquipManagerPlugin.Log?.LogWarning(
					"[Icon] could not strip hidden slots from an avatar request: " + ex.Message);
			}
		}

		private static readonly HashSet<string> _loggedStrips = new HashSet<string>();

		private static void LogStrip(Audience audience, string equipmentId, int removed)
		{
			string key = audience + "|" + equipmentId;
			if (!_loggedStrips.Add(key)) return;
			EquipManagerPlugin.Log?.LogInfo(
				"[Icon] stripped " + removed + " hidden slot(s) from a " + audience +
				" avatar icon, equipment=" + (equipmentId ?? "(none)"));
		}
	}
}
