using System;
using AnimeshitEquipManager.Modules;
using EFT.UI;
using HarmonyLib;
using UnityEngine;

namespace AnimeshitEquipManager.Patches
{
	/// <summary>
	/// Captures the native button the interaction container creates for the level-1 Appearance
	/// dynamic interaction. The container appends the new button to _buttonsContainer, so the
	/// last child right after CreateDynamicContextButton is the one bound to our entry; the
	/// pointer-enter patch and the click callback match that exact instance to open the
	/// second-level menu anchored to it.
	/// </summary>
	[HarmonyPatch(typeof(InteractionButtonsContainer), nameof(InteractionButtonsContainer.CreateDynamicContextButton))]
	internal static class DynamicSubMenuButtonPatch
	{
		[HarmonyPostfix]
		internal static void Postfix(InteractionButtonsContainer __instance, DynamicContextInteraction interaction)
		{
			if (__instance == null || interaction == null) return;

			string id = interaction.Id;
			if (string.IsNullOrEmpty(id)) return;
			if (!id.StartsWith(GearContextMenuPatch.KeyPrefix, StringComparison.Ordinal)) return;

			RectTransform container = __instance._buttonsContainer;
			if (container == null || container.childCount == 0) return;

			Transform child = container.GetChild(container.childCount - 1);
			if (child == null) return;

			SimpleContextMenuButton button = child.GetComponent<SimpleContextMenuButton>();
			if (button == null) return;

			AppearanceSubmenu.RegisterDynamicButton(__instance, id, button);
		}
	}
}
