using AnimeshitEquipManager.Modules;
using EFT;
using HarmonyLib;

namespace AnimeshitEquipManager.Patches
{
	/// <summary>
	/// Player.Init in this game version has no aiControlled parameter; whether a player is a
	/// bot is read from Player.IsAI at runtime instead. The postfix registers the local
	/// player's profile and equipment (for preview resolution) and re-resolves the tracked
	/// views once, because a model can be built before ownership is final.
	/// </summary>
	[HarmonyPatch(typeof(Player), "Init")]
	internal static class PlayerOwnerPatch
	{
		private static void Postfix(Player __instance)
		{
			Owners.Register(__instance);
			Visibility.RefreshAll();
		}
	}
}
