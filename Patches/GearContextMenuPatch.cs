using System;
using AnimeshitEquipManager.Localization;
using AnimeshitEquipManager.Modules;
using EFT.InventoryLogic;
using EFT.UI;
using HarmonyLib;

namespace AnimeshitEquipManager.Patches
{
	/// <summary>
	/// Adds the appearance entries to the right-click menu of equipped items. Only the Player
	/// and AI audiences exist in this version: teammate management is suspended while
	/// PitFireTeam is not ported.
	///
	/// IL2CPP interop types do not support `is`/`as`, so downcasts go through TryCast, and the
	/// DynamicContextInteraction constructor has no optional parameters in the interop
	/// assembly: all six arguments are passed explicitly.
	/// </summary>
	[HarmonyPatch(typeof(ItemUiContext), "GetItemContextInteractions")]
	internal static class GearContextMenuPatch
	{
		internal static string Key(Audience audience, EquipmentSlot slot)
		{
			return "AnimeshitEquipManager.Toggle." + audience + "." + (int)slot;
		}

		[HarmonyPriority(0)]
		internal static void Postfix(
			ItemUiContext __instance,
			ItemContext itemContext,
			ContextInteractions<EItemInfoButton> __result)
		{
			if (!EquipManagerPlugin.GearManagerEnabled) return;
			if (__result == null || itemContext == null) return;

			Item item = itemContext.Item;
			if (item == null) return;

			ItemAddress current = item.CurrentAddress;
			SlotItemAddress slotAddress = current != null ? current.TryCast<SlotItemAddress>() : null;
			if (slotAddress == null) return;

			Slot slot = slotAddress.Slot;
			Item parent = slot != null ? slot.ParentItem : null;
			if (parent == null || parent.TryCast<InventoryEquipment>() == null) return;

			EquipmentSlot equipmentSlot;
			if (!Enum.TryParse(slot.ID, out equipmentSlot)) return;
			if (!Visibility.Slots.Contains(equipmentSlot)) return;

			L10n.Refresh();

			Add(__instance, __result, Audience.Player, equipmentSlot);
			Add(__instance, __result, Audience.AI, equipmentSlot);
		}

		private static void Add(
			ItemUiContext context,
			ContextInteractions<EItemInfoButton> interactions,
			Audience audience,
			EquipmentSlot slot)
		{
			var o = L10n.Current;

			string key = Key(audience, slot);
			string label =
				(Visibility.IsHidden(audience, slot) ? o.Show : o.Hide)
				+ L10n.AudienceName(audience)
				+ L10n.SlotName(slot)
				+ o.Appearance;

			Action callback = delegate
			{
				Visibility.Toggle(audience, slot);
				context.ContextMenu.Close();
			};

			interactions._dynamicInteractions[key] = new DynamicContextInteraction(
				key, label, callback, null, null, null);
		}
	}
}
