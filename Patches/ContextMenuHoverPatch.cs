using AnimeshitEquipManager.Modules;
using EFT.UI;
using HarmonyLib;

namespace AnimeshitEquipManager.Patches
{
	/// <summary>
	/// Dynamic interactions do not carry the native submenu flag, so the level-1 Appearance
	/// entry opens its second level on pointer enter, like native submenu entries do.
	/// </summary>
	[HarmonyPatch(typeof(SimpleContextMenuButton), nameof(SimpleContextMenuButton.OnPointerEnter))]
	internal static class ContextMenuHoverPatch
	{
		[HarmonyPostfix]
		internal static void Postfix(SimpleContextMenuButton __instance)
		{
			AppearanceSubmenu.OnButtonPointerEnter(__instance);
		}
	}
}
