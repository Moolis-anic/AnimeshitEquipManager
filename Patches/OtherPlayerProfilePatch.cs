using System;
using AnimeshitEquipManager.Modules;
using EFT;
using HarmonyLib;

namespace AnimeshitEquipManager.Patches
{
	/// <summary>
	/// PitFireTeam builds its squad roster portraits, hiring previews and the teammate profile
	/// window from an OtherPlayerProfile that the game constructs from a
	/// OtherPlayerProfileDescriptor fetched per account. That wrapper only lives inside the
	/// building coroutine and never reaches the plugin's stored fields, so the plugin object
	/// graph cannot tie the equipment it carries to a teammate - which left the squad list
	/// avatars and the profile window unclassified (audience Unknown) until a raid happened to
	/// cache the equipment ids.
	///
	/// The constructor is the single choke point all three screens share
	/// (LoadTeammatePortraitCoroutine, TeammateHiringPreview, OtherPlayerProfileScreen), and the
	/// equipment it builds keeps the stable item ids that the raid-side resolution already keys
	/// on. Registering the equipment here makes the audience known before the portrait request
	/// and the profile window model are created, so avatar icons are stripped on the first
	/// opening of the squad screen and the profile window responds to visibility toggles
	/// without a prior raid.
	///
	/// Guarded on pitTeam being loaded: without it the constructor is not used by the game in
	/// a way this plugin cares about, and registering nothing keeps the plugin inert.
	/// </summary>
	[HarmonyPatch(
		typeof(OtherPlayerProfile),
		MethodType.Constructor,
		new[] { typeof(OtherPlayerProfileDescriptor) })]
	internal static class OtherPlayerProfilePatch
	{
		private static void Postfix(OtherPlayerProfile __instance, OtherPlayerProfileDescriptor descriptor)
		{
			if (!PitTeamInterop.Available) return;

			try
			{
				EFT.InventoryLogic.InventoryEquipment equipment = __instance.Equipment;
				if (equipment == null) return;

				string accountId = descriptor != null ? descriptor.AccountId : null;
				if (Owners.RegisterExternalOwner(equipment.Id, Audience.Teammate, accountId))
				{
					// Views created before this wrapper existed can have resolved as Unknown; one
					// refresh re-classifies them. Fires only when an audience actually changed.
					Visibility.RefreshAll();
				}
			}
			catch (Exception ex)
			{
				EquipManagerPlugin.Log?.LogWarning(
					"[OtherPlayerProfile] could not register the wrapped teammate equipment: " + ex.Message);
			}
		}
	}
}
