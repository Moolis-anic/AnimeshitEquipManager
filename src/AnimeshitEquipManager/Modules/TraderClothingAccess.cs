using System;
using EFT;
using EFT.Trading;
using Il2CppSystem.Collections.Generic;
using MongoID = EFT.MongoID;

namespace AnimeshitEquipManager.Modules
{
	/// <summary>
	/// Clothing-service access for the bundled Animeshit_Trader (Hirohito San).
	///
	/// The retail client decides whether a trader gets the "Services" tab (the clothing shop)
	/// by resolving the trader id to a <see cref="Profile.ETraderType"/> through
	/// <see cref="Profile.TraderInfo.TraderIdToType"/>; only Ragman is in that table, so a
	/// modded trader never gets the tab even when the server flags him customization_seller.
	/// The SPT client normally feeds modded clothing traders from
	/// /singleplayer/moddedTraders, a hook this client build does not carry. This module maps
	/// Hirohito's trader id onto the Ragman trader type so the vanilla services UI picks its
	/// clothing view for him as well.
	/// </summary>
	internal static class TraderClothingAccess
	{
		/// <summary>Trader id declared in bundled/Animeshit_Trader/data/base.json.</summary>
		internal const string TraderId = "6974ef8b2a166b73d20a5877";

		private static MongoID _traderKey;
		private static bool _mapped;
		private static int _warnCount;

		/// <summary>
		/// True when the trader is the modded Hirohito San trader and the server reports him as
		/// a customization seller, i.e. the clothing view may be offered for him.
		/// </summary>
		internal static bool IsClothingTrader(Trader trader)
		{
			if (trader == null) return false;
			try
			{
				GlobalConfiguration.TraderSettings settings = trader.Settings;
				if (settings == null) return false;
				string id = settings.Id;
				return id == TraderId && settings.CustomizationSeller;
			}
			catch
			{
				return false;
			}
		}

		/// <summary>
		/// Adds Hirohito's id to the trader type table the first time it is needed. Mutates the
		/// existing table in place when it is a concrete dictionary, so references captured by
		/// the client stay valid; otherwise replaces the static table with an extended copy.
		/// </summary>
		internal static void EnsureMapping()
		{
			if (_mapped) return;
			try
			{
				if (_traderKey == null) _traderKey = new MongoID(TraderId);

				IReadOnlyDictionary<MongoID, Profile.ETraderType> map =
					Profile.TraderInfo.TraderIdToType;
				if (map == null) return;

				Profile.ETraderType existing;
				if (map.TryGetValue(_traderKey, out existing))
				{
					// Already known (mapped by us in an earlier session or by another mod).
					if (existing == Profile.ETraderType.Ragman) _mapped = true;
					return;
				}

				Dictionary<MongoID, Profile.ETraderType> mutable =
					map.TryCast<Dictionary<MongoID, Profile.ETraderType>>();
				if (mutable != null)
				{
					mutable.Add(_traderKey, Profile.ETraderType.Ragman);
					_mapped = true;
					EquipManagerPlugin.Log?.LogInfo(
						"[Trader] clothing service enabled for trader " + TraderId +
						" (mapped to the Ragman trader type)");
					return;
				}

				var copy = new Dictionary<MongoID, Profile.ETraderType>();
				foreach (KeyValuePair<MongoID, Profile.ETraderType> pair in map)
				{
					copy.Add(pair.Key, pair.Value);
				}
				copy.Add(_traderKey, Profile.ETraderType.Ragman);
				Profile.TraderInfo.TraderIdToType = copy;
				_mapped = true;
				EquipManagerPlugin.Log?.LogInfo(
					"[Trader] clothing service enabled for trader " + TraderId +
					" (trader type table replaced with an extended copy)");
			}
			catch (Exception ex)
			{
				if (_warnCount >= 3) return;
				_warnCount++;
				EquipManagerPlugin.Log?.LogWarning(
					"[Trader] could not map the clothing trader: " + ex.Message);
			}
		}
	}
}
