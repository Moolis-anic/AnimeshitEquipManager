using System;
using System.Reflection;
using AnimeshitEquipManager.Modules;
using EFT.Trading;
using EFT.UI;
using HarmonyLib;

namespace AnimeshitEquipManager.Patches
{
	/// <summary>
	/// Offers the clothing service view for the bundled Animeshit_Trader (Hirohito San). The
	/// client only offers it where the trader resolves to a clothing seller; see
	/// <see cref="TraderClothingAccess"/>. Both hooks are guarded: vanilla Ragman and every
	/// other trader keep their stock behaviour.
	///
	/// Applied explicitly (not through PatchAll) so a missing or renamed client method only
	/// skips the clothing service instead of taking the equipment visibility patches down.
	/// </summary>
	internal static class TraderClothingServicePatch
	{
		private static bool _applied;

		internal static void Apply(Harmony harmony)
		{
			if (_applied || harmony == null) return;

			int hooked = 0;
			hooked += TryPatch(harmony, typeof(TacticalClothingView), "CheckAvailable",
				nameof(TacticalClothingAvailablePrefix), nameof(TacticalClothingAvailablePostfix));
			hooked += TryPatch(harmony, typeof(ServicesScreen), "CheckAvailableServices",
				nameof(ServicesAvailablePrefix), nameof(ServicesAvailablePostfix));
			_applied = true;

			EquipManagerPlugin.Log?.LogInfo(
				"[Trader] clothing service hooks applied: " + hooked + "/2");
		}

		private static int TryPatch(
			Harmony harmony, Type targetType, string methodName, string prefixName, string postfixName)
		{
			try
			{
				MethodInfo target = AccessTools.Method(targetType, methodName);
				if (target == null)
				{
					EquipManagerPlugin.Log?.LogWarning(
						"[Trader] " + targetType.Name + "." + methodName +
						" not found; clothing service hook skipped");
					return 0;
				}

				MethodInfo prefix = typeof(TraderClothingServicePatch).GetMethod(
					prefixName, BindingFlags.Static | BindingFlags.NonPublic);
				MethodInfo postfix = typeof(TraderClothingServicePatch).GetMethod(
					postfixName, BindingFlags.Static | BindingFlags.NonPublic);

				harmony.Patch(
					target,
					prefix != null ? new HarmonyMethod(prefix) : null,
					postfix != null ? new HarmonyMethod(postfix) : null);
				return 1;
			}
			catch (Exception ex)
			{
				EquipManagerPlugin.Log?.LogWarning(
					"[Trader] could not hook " + targetType.Name + "." + methodName + ": " + ex.Message);
				return 0;
			}
		}

		private static void TacticalClothingAvailablePrefix()
		{
			TraderClothingAccess.EnsureMapping();
		}

		private static void TacticalClothingAvailablePostfix(Trader trader, ref bool __result)
		{
			if (__result) return;
			if (TraderClothingAccess.IsClothingTrader(trader)) __result = true;
		}

		private static void ServicesAvailablePrefix()
		{
			TraderClothingAccess.EnsureMapping();
		}

		private static void ServicesAvailablePostfix(Trader trader, ref bool __result)
		{
			if (__result) return;
			if (TraderClothingAccess.IsClothingTrader(trader)) __result = true;
		}
	}
}
