using System.Collections.Generic;
using System.Reflection;
using AnimeshitEquipManager.Modules;
using HarmonyLib;

namespace AnimeshitEquipManager.Patches
{
	/// <summary>
	/// A bot enters a raid classified as AI and is only flipped to Teammate when PitFireTeam
	/// recruits it. With the periodic re-resolution gone there is no poll left that would
	/// notice the flip, so the recruitment method itself is patched: its postfix re-resolves
	/// every tracked view once, which is exactly the moment the follower dictionary has
	/// learned the profile.
	///
	/// The method is private and the pitTeam types are not referenced, so the target is
	/// resolved by name at patch time. When the name can not be found the patch simply does
	/// not apply and a recruited teammate is reclassified at the next registration event
	/// (gear save, window reopen); the warning makes that state visible.
	/// </summary>
	[HarmonyPatch]
	internal static class BossPlayersFollowerPatch
	{
		private static IEnumerable<MethodBase> TargetMethods()
		{
			System.Type bossPlayers;
			if (!PitTeamInterop.TryGetBossPlayersType(out bossPlayers)) yield break;

			MethodBase method = AccessTools.DeclaredMethod(bossPlayers, "AddBotFollower");
			if (method == null)
			{
				EquipManagerPlugin.Log?.LogWarning(
					"[PitTeamInterop] BossPlayers.AddBotFollower not found; a recruited teammate " +
					"is reclassified at the next registration event instead of immediately.");
				yield break;
			}
			yield return method;
		}

		private static void Postfix()
		{
			Visibility.RefreshAll();
		}
	}
}
