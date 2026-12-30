using System;
using System.Collections.Generic;
using System.Text.Json.Serialization;
using SPTarkov.Server.Core.Models.Utils;

namespace AnimeshitEquipManager.Server
{
	/// <summary>
	/// One selectable bot appearance: a head model paired with the matching outfit
	/// (top = Body + Hands, bottom = Feet). All values are customization template ids
	/// registered by the source pack (GF2 Skin Pack today).
	/// </summary>
	internal sealed class BotPreset
	{
		internal string Name;
		internal string Head;
		internal string Body;
		internal string Hands;
		internal string Feet;
		/// <summary>Icon/preset source pack id, "gf2" for GF2 Skin Pack.</summary>
		internal string Source = "gf2";
	}

	/// <summary>
	/// Persistent server-side settings. The client plugin only toggles "enabled"; the card
	/// assignments are edited in the web panel and stored here.
	/// </summary>
	public sealed class BotAppearanceConfig
	{
		internal const string Vanilla = "vanilla";
		internal const string Random = "random";

		[JsonPropertyName("enabled")]
		public bool Enabled { get; set; } = false;

		/// <summary>Optional GF2 folder override (relative to user/mods or absolute).</summary>
		[JsonPropertyName("gf2Path")]
		public string Gf2Path { get; set; }

		/// <summary>Card id -> "vanilla" | "random" | preset name.</summary>
		[JsonPropertyName("cards")]
		public Dictionary<string, string> Cards { get; set; } = CreateDefaultCards();

		internal static Dictionary<string, string> CreateDefaultCards()
		{
			var map = new Dictionary<string, string>(StringComparer.Ordinal);
			foreach (BotCard card in BotCards.All) map[card.Id] = Vanilla;
			return map;
		}
	}

	/// <summary>POST body of /animeshit/equipmanager/botappearance: {"enabled": bool}.</summary>
	public sealed class BotAppearanceRequest : IRequestData
	{
		[JsonPropertyName("enabled")]
		public bool? Enabled { get; set; }
	}
}
