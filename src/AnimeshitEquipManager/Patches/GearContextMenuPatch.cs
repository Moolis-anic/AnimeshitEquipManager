using System;
using AnimeshitEquipManager.Localization;
using AnimeshitEquipManager.Modules;
using EFT.InventoryLogic;
using EFT.UI;
using HarmonyLib;

namespace AnimeshitEquipManager.Patches
{
	/// <summary>
	/// Adds the appearance entry to the right-click menu of equipped items. The menu is
	/// two-level: one dynamic interaction labelled "Appearance" / "外观" opens a native
	/// submenu whose entries are dynamic interactions created by <see cref="AppearanceSubmenu"/>.
	/// Only the Player and AI audiences exist in this version: teammate management is
	/// suspended while PitFireTeam is not ported.
	///
	/// IL2CPP interop types do not support `is`/`as`, so downcasts go through TryCast, and the
	/// DynamicContextInteraction constructor has no optional parameters in the interop
	/// assembly: all six arguments are passed explicitly.
	/// </summary>
	[HarmonyPatch(typeof(ItemUiContext), "GetItemContextInteractions")]
	internal static class GearContextMenuPatch
	{
		internal const string KeyPrefix = "AnimeshitEquipManager.Appearance.";

		internal static string Key(EquipmentSlot slot)
		{
			return KeyPrefix + (int)slot;
		}

		internal static string ToggleKey(Audience audience, EquipmentSlot slot)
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

			// Remember the menu state so the hover/click hooks can open the native submenu.
			AppearanceSubmenu.RegisterMenu(__instance, equipmentSlot);

			// Single top-level entry labelled "Appearance" / "外观": hovering or clicking it
			// opens the native second-level menu for this slot, whose entries read
			// "Show/Hide <audience> <slot>" for the Player and AI audiences.
			string id = Key(equipmentSlot);
			string label = L10n.MenuAppearanceLabel();
			EquipmentSlot capturedSlot = equipmentSlot;
			Action callback = delegate
			{
				AppearanceSubmenu.OnLevel1Clicked(__instance, capturedSlot);
			};

			__result._dynamicInteractions[id] = new DynamicContextInteraction(
				id, label, callback, null, null, null);
		}
	}
}
