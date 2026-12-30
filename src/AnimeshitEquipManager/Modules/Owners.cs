using System;
using System.Collections.Generic;
using System.Reflection;
using EFT;
using EFT.InventoryLogic;
using EFT.UI;

namespace AnimeshitEquipManager.Modules
{
	/// <summary>
	/// Audience of the gear models the game renders through PlayerBody.SlotView.
	///
	/// Live models are resolved through the Player component above them: the local player is
	/// Player, a bot is AI. Preview models (inventory paper-doll, Hideout, matchmaker, other
	/// players) have no Player above them, so they are resolved through the identity of the
	/// equipment they render:
	///   1. equipment already seen for the local player,
	///   2. the equipment of the current session, which is always the local player,
	///   3. the profile the equipment links back to through its item owner.
	/// Anything else stays Unknown, which leaves that preview untouched instead of hiding the
	/// gear of an unrelated player.
	///
	/// Teammate management is suspended for this version (PitFireTeam is not ported yet): no
	/// model resolves as Teammate and the stored Teammate bits are ignored at runtime.
	/// </summary>
	internal static class Owners
	{
		/// <summary>
		/// Remember the local player's profile and equipment ids, so a preview without a
		/// Player ancestor can be recognized by the equipment it renders. Called from the
		/// Player.Init postfix; anything that is not the local player is not remembered.
		/// </summary>
		internal static void Register(Player player)
		{
			if (player == null) return;
			RememberProfile(player, AudienceOfPlayer(player));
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
				if (audience == Audience.Player && !string.IsNullOrEmpty(equipmentId))
				{
					EquipmentOwners[equipmentId] = audience;
				}
				RememberProfile(player, audience);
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

			// The owner chain of the equipment links back to its profile, which covers previews
			// whose equipment id differs from the session equipment, for example the other
			// side's model on the side selection screen.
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
		/// One bounded line per (context, equipment, audience, resolution path). This makes a
		/// silent misclassification visible in the log: which path claimed a model and which
		/// profile the owner chain pointed at.
		/// </summary>
		private static void LogResolution(
			string context, string equipmentId, Audience audience, string via, string profileId)
		{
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
				" profile=" + (profileId ?? "(none)"));
		}

		/// <summary>
		/// Audience of a live player: the local player or a bot. The local player is
		/// recognized by IsYourPlayer first and by the session profile id second, so a view
		/// resolved before IsYourPlayer flipped still lands on Player.
		/// </summary>
		private static Audience AudienceOfPlayer(Player player)
		{
			try
			{
				if (player.IsYourPlayer) return Audience.Player;

				string profileId = ProfileIdOf(player);
				if (!string.IsNullOrEmpty(profileId) &&
					string.Equals(profileId, SessionProfileId(), StringComparison.Ordinal))
				{
					return Audience.Player;
				}

				return player.IsAI ? Audience.AI : Audience.Unknown;
			}
			catch { return Audience.Unknown; }
		}

		private static string ProfileIdOf(Player player)
		{
			try { return player.ProfileId; }
			catch { return null; }
		}

		/// <summary>Audience of a profile id: the local player, or a profile already seen.</summary>
		internal static Audience AudienceOfProfile(string profileId)
		{
			if (string.IsNullOrEmpty(profileId)) return Audience.Unknown;

			if (profileId == SessionProfileId()) return Audience.Player;

			Audience cached;
			return ProfileOwners.TryGetValue(profileId, out cached) ? cached : Audience.Unknown;
		}

		/// <summary>
		/// Remember the profile and the equipment of the local player, so a model without a
		/// Player ancestor can be recognised by the equipment it renders. Bots are never
		/// remembered: a preview of a bot's gear stays Unknown and untouched.
		/// </summary>
		private static void RememberProfile(Player player, Audience audience)
		{
			if (player == null || audience != Audience.Player) return;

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
		/// Equipment id the view renders: the parent of the slot, or the equipment found through
		/// the address of the contained item when the slot does not expose a parent directly.
		/// IL2CPP types do not support `is`/`as`, so the downcasts go through TryCast.
		/// </summary>
		internal static string EquipmentIdOf(PlayerBody.SlotView view)
		{
			InventoryEquipment equipment = EquipmentOf(view);
			if (equipment != null && !string.IsNullOrEmpty(equipment.Id)) return equipment.Id;

			try
			{
				Item contained = view.ContainedItem != null ? view.ContainedItem.Value : null;
				ItemAddress current = contained != null ? contained.CurrentAddress : null;
				SlotItemAddress address = current != null ? current.TryCast<SlotItemAddress>() : null;
				Item parent = address != null && address.Slot != null ? address.Slot.ParentItem : null;
				InventoryEquipment owner = parent != null ? parent.TryCast<InventoryEquipment>() : null;
				if (owner != null && !string.IsNullOrEmpty(owner.Id)) return owner.Id;
			}
			catch { }

			return null;
		}

		private static InventoryEquipment EquipmentOf(PlayerBody.SlotView view)
		{
			Slot slot = view._slot;
			Item parent = slot != null ? slot.ParentItem : null;
			return parent != null ? parent.TryCast<InventoryEquipment>() : null;
		}

		/// <summary>
		/// Profile id that owns the equipment a preview renders. The profile is only reachable
		/// through the owner chain of the equipment and that chain is game-version specific, so
		/// the members are looked up by name; a missing member simply leaves the preview unknown.
		/// </summary>
		private static string EquipmentProfileId(InventoryEquipment equipment)
		{
			if (equipment == null) return null;

			object owner = ReadMember(equipment, OwnerMemberNames);
			string profileId = ReadId(ReadMember(owner, ProfileMemberNames));
			if (profileId != null) return profileId;

			// Inventory controllers expose the profile under names that differ between their
			// subclasses, so the member is also searched by type.
			profileId = ReadId(FindMemberOfType(owner, typeof(Profile)));
			if (profileId != null) return profileId;

			return ReadId(ReadMember(equipment, ProfileMemberNames));
		}

		/// <summary>
		/// First non-null value of a member whose declared type matches, looked up on the type
		/// and its base types. Used where the member name is not stable between game classes.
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
			EquipmentOwners.Clear();
			ProfileOwners.Clear();
			TypedMembers.Clear();
			LoggedResolutions.Clear();
		}

		/// <summary>Equipment id to audience, learned from the local player and resolved previews.</summary>
		private static readonly Dictionary<string, Audience> EquipmentOwners =
			new Dictionary<string, Audience>();

		/// <summary>Profile id to audience, learned from the local player.</summary>
		private static readonly Dictionary<string, Audience> ProfileOwners =
			new Dictionary<string, Audience>();

		/// <summary>Per type: members declared as a Profile, whatever their name.</summary>
		private static readonly Dictionary<Type, MemberInfo[]> TypedMembers =
			new Dictionary<Type, MemberInfo[]>();

		/// <summary>Bounded diagnostic: one line per distinct audience resolution.</summary>
		private static readonly HashSet<string> LoggedResolutions = new HashSet<string>();
		private const int MaxResolutionLogs = 32;

		// The owner/profile chain of an item is not part of this plugin's compile-time contract
		// with the game, so the members are looked up by name.
		private static readonly string[] OwnerMemberNames = { "Owner", "_owner", "owner" };

		private static readonly string[] ProfileMemberNames = { "Profile", "_profile", "profile" };

		private static readonly string[] IdMemberNames = { "Id", "_id", "id", "ProfileId" };
	}
}
