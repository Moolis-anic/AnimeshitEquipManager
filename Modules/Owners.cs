using System;
using System.Collections.Generic;
using System.Reflection;
using System.Runtime.CompilerServices;
using EFT;
using EFT.InventoryLogic;
using EFT.UI;

namespace AnimeshitEquipManager.Modules
{
	/// <summary>
	/// Audience of the gear models the game renders through PlayerBody.SlotView.
	///
	/// Live models are resolved through the Player component above them. Preview models (inventory
	/// paper-doll, Hideout, other player profile, matchmaker, bot inspection) have no Player above
	/// them, so they are resolved through the identity of the equipment they render:
	///   1. equipment already seen for a live player,
	///   2. the equipment of the current session, which is always the local player,
	///   3. the equipment owned by one of the profiles PitFireTeam loaded (teammates),
	///   4. the profile the equipment links back to through its item owner.
	/// Anything else stays Unknown, which leaves that preview untouched instead of hiding the gear
	/// of an unrelated player.
	/// </summary>
	internal static class Owners
	{
		internal static void Register(Player player, bool aiControlled)
		{
			if (player == null) return;

			Audience audience = aiControlled ? Audience.AI : Audience.Player;

			Players.Remove(player);
			Players.Add(player, new Owner { Audience = audience });

			RememberProfile(player, audience);
		}

		internal static Audience Resolve(PlayerBody.SlotView view)
		{
			Player player = view._playerBody != null
				? view._playerBody.GetComponentInParent<Player>()
				: null;

			string equipmentId = EquipmentIdOf(view);

			if (player != null)
			{
				Audience audience = AudienceOfPlayer(player);
				if (audience != Audience.Unknown)
				{
					// AI is the leftover classification: caching it onto the equipment would make every
					// later preview of the same gear inherit it, even after the player turned out to be a
					// PitFireTeam teammate.
					if (audience != Audience.AI && !string.IsNullOrEmpty(equipmentId))
					{
						EquipmentOwners[equipmentId] = audience;
					}
					RememberProfile(player, audience);
				}
				LogResolution("view", equipmentId, audience,
					player.IsYourPlayer ? "isYourPlayer" : "livePlayer", ProfileIdOf(player));
				return audience;
			}

			// Preview without a Player ancestor.
			if (string.IsNullOrEmpty(equipmentId)) return Audience.Unknown;

			Audience cached;
			if (EquipmentOwners.TryGetValue(equipmentId, out cached)) return cached;

			string sessionEquipmentId = SessionEquipmentId();
			if (!string.IsNullOrEmpty(sessionEquipmentId) && sessionEquipmentId == equipmentId)
			{
				LogResolution("preview", equipmentId, Audience.Player, "sessionEquipment", null);
				return Remember(equipmentId, Audience.Player);
			}

			// Teammate avatars and the team profile window only carry a profile wrapper, so the
			// equipment those profiles own is what identifies them.
			if (PitTeamInterop.TeammateOwnsEquipment(equipmentId))
			{
				LogResolution("preview", equipmentId, Audience.Teammate, "teammateEquipment", null);
				return Remember(equipmentId, Audience.Teammate);
			}

			// The owner chain of the equipment links back to its profile, which covers previews whose
			// equipment id differs from the session equipment, for example the other side's model on
			// the side selection screen.
			string profileId = EquipmentProfileId(EquipmentOf(view));
			Audience profileAudience = AudienceOfProfile(profileId);
			if (profileAudience != Audience.Unknown)
			{
				LogResolution("preview", equipmentId, profileAudience, "profileChain", profileId);
				return Remember(equipmentId, profileAudience);
			}

			LogResolution("preview", equipmentId, Audience.Unknown, "unresolved", profileId);
			return Audience.Unknown;
		}

		private static Audience Remember(string equipmentId, Audience audience)
		{
			EquipmentOwners[equipmentId] = audience;
			return audience;
		}

		/// <summary>
		/// Registers an equipment whose owner was identified outside the ordinary resolution paths.
		/// PitFireTeam builds squad portraits, hiring previews and the profile window from an
		/// OtherPlayerProfile that only exists while its building coroutine runs, so the profile is
		/// never reachable through the plugin object graph; the constructor patch therefore hands
		/// the equipment over here the moment it is built. Later requests for the same equipment id
		/// (the avatar icon, the 3D preview, the profile window model) then resolve as Teammate.
		/// Returns true when the registration changed a cached audience, so the caller can decide
		/// whether a view refresh is worth its cost.
		/// </summary>
		internal static bool RegisterExternalOwner(string equipmentId, Audience audience, string accountId)
		{
			if (string.IsNullOrEmpty(equipmentId) || audience == Audience.Unknown) return false;
			if (!EquipmentOwners.TryGetValue(equipmentId, out Audience existing))
			{
				EquipmentOwners[equipmentId] = audience;
				LogExternalRegistration(equipmentId, audience, accountId);
				return true;
			}
			if (existing == Audience.AI)
			{
				// A raid classification that raced ahead of the profile screen: the wrapped profile
				// is the stronger evidence, because the AI mark comes from a bot that had not been
				// recruited yet.
				EquipmentOwners[equipmentId] = audience;
				LogExternalRegistration(equipmentId, audience, accountId);
				return true;
			}
			return false;
		}

		private static void LogExternalRegistration(string equipmentId, Audience audience, string accountId)
		{
			var log = EquipManagerPlugin.Log;
			if (log == null) return;
			log.LogInfo("[Owners] registered external " + audience +
				" equipment=" + equipmentId +
				" accountId=" + (accountId ?? "(none)"));
		}

		/// <summary>
		/// One bounded line per (context, equipment, audience, resolution path). This makes a
		/// silent misclassification visible in the log: which path claimed a model, whether the
		/// teammate profile sources were discovered, and which profile the owner chain pointed at.
		/// </summary>
		private static void LogResolution(
			string context, string equipmentId, Audience audience, string via, string profileId)
		{
			// Diagnostics only: every tracked model re-resolves at the reconcile cadence and this
			// method would otherwise allocate its key string on each pass.
			if (!EquipManagerPlugin.VerboseLogging) return;
			if (LoggedResolutions.Count >= MaxResolutionLogs) return;

			string key = context + "|" + equipmentId + "|" + audience + "|" + via;
			if (!LoggedResolutions.Add(key)) return;

			var log = EquipManagerPlugin.Log;
			if (log == null) return;

			log.LogInfo("[Owners] " + context +
				" equipment=" + (equipmentId ?? "(none)") +
				" audience=" + audience +
				" via=" + via +
				" profile=" + (profileId ?? "(none)") +
				" sources=" + PitTeamInterop.ProfileSourceCount +
				" sourcesResolved=" + PitTeamInterop.ProfileSourcesResolved);
		}

		/// <summary>
		/// Audience of a live player: the local player, a PitFireTeam teammates, a player that was
		/// already registered, or an AI.
		/// </summary>
		private static Audience AudienceOfPlayer(Player player)
		{
			if (player.IsYourPlayer) return Audience.Player;

			string profileId = ProfileIdOf(player);

			// Cheap dictionary hits first: every tracked model re-resolves at the reconcile
			// cadence, so the reflective teammate scans must only run for players that are not
			// settled yet. AI is never written to ProfileOwners, so a settled mark is always
			// Player or Teammate and never hides a late recruitment.
			if (!string.IsNullOrEmpty(profileId))
			{
				Audience known;
				if (ProfileOwners.TryGetValue(profileId, out known) && known != Audience.Unknown)
				{
					return known;
				}
			}

			if (PitTeamInterop.IsTeammate(player)) return Audience.Teammate;

			// PitFireTeam only lists its followers while it tracks a raid. Before that, the same player
			// is matched through the profiles PitFireTeam loaded, otherwise a teammate would stay "AI"
			// and keep the slots that only AI is supposed to show.
			if (!PitTeamInterop.Ready && PitTeamInterop.IsTeammateProfile(profileId))
			{
				return Audience.Teammate;
			}

			// The Player.Init registration of a bot is the leftover classification; it is only
			// consulted for a player that was never identified as anything else.
			Owner owner;
			if (Players.TryGetValue(player, out owner) && owner.Audience != Audience.AI)
			{
				return owner.Audience;
			}

			return player.IsAI ? Audience.AI : Audience.Unknown;
		}

		private static string ProfileIdOf(Player player)
		{
			try { return player.ProfileId; }
			catch { return null; }
		}

		/// <summary>
		/// Audience of a profile id: the local player, one of the PitFireTeam teammates, or a profile
		/// already seen for a live player.
		/// </summary>
		internal static Audience AudienceOfProfile(string profileId)
		{
			if (string.IsNullOrEmpty(profileId)) return Audience.Unknown;

			if (profileId == SessionProfileId()) return Audience.Player;

			if (PitTeamInterop.IsTeammateProfile(profileId)) return Audience.Teammate;

			Audience cached;
			return ProfileOwners.TryGetValue(profileId, out cached) ? cached : Audience.Unknown;
		}

		/// <summary>
		/// Remember the profile and the equipment of a player, so a model without a Player ancestor
		/// can be recognised by the equipment it renders.
		/// </summary>
		private static void RememberProfile(Player player, Audience audience)
		{
			if (player == null || audience == Audience.Unknown) return;

			// AI is the leftover classification and is never remembered: a teammate that was
			// misclassified while PitFireTeam was not ready yet must not poison the profile or
			// the equipment caches, otherwise later previews inherit the wrong audience.
			if (audience == Audience.AI) return;

			try
			{
				Profile profile = player.Profile;
				if (profile == null) return;

				if (!string.IsNullOrEmpty(profile.Id)) ProfileOwners[profile.Id] = audience;

				Inventory inventory = profile.Inventory;
				InventoryEquipment equipment = inventory != null ? inventory.Equipment : null;
				if (equipment != null && !string.IsNullOrEmpty(equipment.Id))
				{
					EquipmentOwners[equipment.Id] = audience;
				}
			}
			catch { }
		}

		/// <summary>
		/// Equipment id the view renders: the parent of the slot, or the equipment found through the
		/// address of the contained item when the slot does not expose a parent directly.
		/// </summary>
		internal static string EquipmentIdOf(PlayerBody.SlotView view)
		{
			InventoryEquipment equipment = EquipmentOf(view);
			if (equipment != null && !string.IsNullOrEmpty(equipment.Id)) return equipment.Id;

			try
			{
				Item contained = view.ContainedItem != null ? view.ContainedItem.Value : null;
				SlotItemAddress address =
					contained != null ? contained.CurrentAddress as SlotItemAddress : null;
				InventoryEquipment owner = (address != null && address.Slot != null)
					? address.Slot.ParentItem as InventoryEquipment
					: null;
				if (owner != null && !string.IsNullOrEmpty(owner.Id)) return owner.Id;
			}
			catch { }

			return null;
		}

		private static InventoryEquipment EquipmentOf(PlayerBody.SlotView view)
		{
			Slot slot = view._slot;
			return (slot != null ? slot.ParentItem : null) as InventoryEquipment;
		}

		/// <summary>
		/// Audience of an equipment that is rendered without a SlotView, for example the clone the
		/// game passes to PlayerIconRequest for an avatar icon. Same resolution order as the preview
		/// path of Resolve, but driven by the equipment instance alone. Unknown is not cached.
		/// </summary>
		internal static Audience ResolveEquipmentAudience(InventoryEquipment equipment)
		{
			if (equipment == null) return Audience.Unknown;

			string equipmentId = equipment.Id;
			if (string.IsNullOrEmpty(equipmentId)) return Audience.Unknown;

			Audience cached;
			if (EquipmentOwners.TryGetValue(equipmentId, out cached)) return cached;

			string sessionEquipmentId = SessionEquipmentId();
			if (!string.IsNullOrEmpty(sessionEquipmentId) && sessionEquipmentId == equipmentId)
			{
				LogResolution("equipment", equipmentId, Audience.Player, "sessionEquipment", null);
				return Remember(equipmentId, Audience.Player);
			}

			if (PitTeamInterop.TeammateOwnsEquipment(equipmentId))
			{
				LogResolution("equipment", equipmentId, Audience.Teammate, "teammateEquipment", null);
				return Remember(equipmentId, Audience.Teammate);
			}

			string profileId = EquipmentProfileId(equipment);
			Audience profileAudience = AudienceOfProfile(profileId);
			if (profileAudience != Audience.Unknown)
			{
				LogResolution("equipment", equipmentId, profileAudience, "profileChain", profileId);
				return Remember(equipmentId, profileAudience);
			}

			LogResolution("equipment", equipmentId, Audience.Unknown, "unresolved", profileId);
			return Audience.Unknown;
		}

		/// <summary>
		/// Profile id that owns the equipment a preview renders. The profile is only reachable through
		/// the owner chain of the equipment and that chain is game-version specific, so the members are
		/// looked up by name; a missing member simply leaves the preview unknown.
		/// </summary>
		private static string EquipmentProfileId(InventoryEquipment equipment)
		{
			if (equipment == null) return null;

			object owner = ReadMember(equipment, OwnerMemberNames);
			string profileId = ReadId(ReadMember(owner, ProfileMemberNames));
			if (profileId != null) return profileId;

			// Inventory controllers expose the profile under names that differ between their subclasses,
			// so the member is also searched by type.
			profileId = ReadId(FindMemberOfType(owner, typeof(Profile)));
			if (profileId != null) return profileId;

			return ReadId(ReadMember(equipment, ProfileMemberNames));
		}

		/// <summary>
		/// First non-null value of a member whose declared type matches, looked up on the type and its
		/// base types. Used where the member name is not stable between game classes.
		/// </summary>
		private static object FindMemberOfType(object target, Type memberType)
		{
			if (target == null) return null;

			Type type = target.GetType();
			MemberInfo[] members;
			if (!TypedMembers.TryGetValue(type, out members))
			{
				var found = new List<MemberInfo>(2);
				for (Type current = type;
					current != null && current != typeof(object);
					current = current.BaseType)
				{
					try
					{
						FieldInfo[] fields = current.GetFields(BindingFlags.Public |
							BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.DeclaredOnly);
						for (int i = 0; i < fields.Length; i++)
						{
							if (memberType.IsAssignableFrom(fields[i].FieldType)) found.Add(fields[i]);
						}

						PropertyInfo[] properties = current.GetProperties(BindingFlags.Public |
							BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.DeclaredOnly);
						for (int i = 0; i < properties.Length; i++)
						{
							if (properties[i].CanRead && properties[i].GetIndexParameters().Length == 0 &&
								memberType.IsAssignableFrom(properties[i].PropertyType))
							{
								found.Add(properties[i]);
							}
						}
					}
					catch { }
				}

				members = found.ToArray();
				TypedMembers[type] = members;
			}

			for (int i = 0; i < members.Length; i++)
			{
				object value = ReadMemberValue(target, members[i]);
				if (value != null) return value;
			}
			return null;
		}

		private static object ReadMemberValue(object target, MemberInfo member)
		{
			try
			{
				FieldInfo field = member as FieldInfo;
				return field != null
					? field.GetValue(target)
					: ((PropertyInfo)member).GetValue(target, null);
			}
			catch { return null; }
		}

		private static Profile SessionProfile()
		{
			try
			{
				ItemUiContext context = ItemUiContext.Instance;
				IClientSession session = context != null ? context.ClientSession : null;
				return session != null ? session.Profile : null;
			}
			catch { return null; }
		}

		private static string SessionProfileId()
		{
			try
			{
				Profile profile = SessionProfile();
				return profile != null ? profile.Id : null;
			}
			catch { return null; }
		}

		private static string SessionEquipmentId()
		{
			try
			{
				Profile profile = SessionProfile();
				Inventory inventory = profile != null ? profile.Inventory : null;
				InventoryEquipment equipment = inventory != null ? inventory.Equipment : null;
				return equipment != null ? equipment.Id : null;
			}
			catch { return null; }
		}

		private static object ReadMember(object target, string[] names)
		{
			if (target == null) return null;

			Type type = target.GetType();
			for (int i = 0; i < names.Length; i++)
			{
				try
				{
					PropertyInfo property = type.GetProperty(names[i],
						BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
					if (property != null && property.CanRead &&
						property.GetIndexParameters().Length == 0)
					{
						return property.GetValue(target, null);
					}

					FieldInfo field = type.GetField(names[i],
						BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
					if (field != null) return field.GetValue(target);
				}
				catch { }
			}
			return null;
		}

		private static string ReadId(object target)
		{
			return ReadMember(target, IdMemberNames) as string;
		}

		internal static void Reset()
		{
			Players = new ConditionalWeakTable<Player, Owner>();
			EquipmentOwners.Clear();
			ProfileOwners.Clear();
			TypedMembers.Clear();
		}

		private static ConditionalWeakTable<Player, Owner> Players =
			new ConditionalWeakTable<Player, Owner>();

		/// <summary>Equipment id to audience, learned from live players and from resolved previews.</summary>
		private static readonly Dictionary<string, Audience> EquipmentOwners =
			new Dictionary<string, Audience>();

		/// <summary>Profile id to audience, learned from live players.</summary>
		private static readonly Dictionary<string, Audience> ProfileOwners =
			new Dictionary<string, Audience>();

		/// <summary>Per type: members declared as a Profile, whatever their name.</summary>
		private static readonly Dictionary<Type, MemberInfo[]> TypedMembers =
			new Dictionary<Type, MemberInfo[]>();

		/// <summary>Bounded diagnostic: one line per distinct audience resolution.</summary>
		private static readonly HashSet<string> LoggedResolutions = new HashSet<string>();
		private const int MaxResolutionLogs = 32;

		// The owner/profile chain of an item is not part of this plugin's compile-time contract with
		// the game, so the members are looked up by name.
		private static readonly string[] OwnerMemberNames = { "Owner", "_owner", "owner" };

		private static readonly string[] ProfileMemberNames = { "Profile", "_profile", "profile" };

		private static readonly string[] IdMemberNames = { "Id", "_id", "id", "ProfileId" };

		private sealed class Owner
		{
			internal Audience Audience;
		}
	}
}
