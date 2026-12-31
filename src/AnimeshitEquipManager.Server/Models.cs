using System;
using System.Collections.Generic;
using System.Text.Json.Serialization;
using SPTarkov.Server.Core.Models.Utils;

namespace AnimeshitEquipManager.Server
{
	/// <summary>
	/// One selectable bot appearance: a head model paired with an outfit
	/// (top = Body + Hands, bottom = Feet). All ids come from the customization table
	/// registered by the source pack (GF2 Skin Pack or Animeshit).
	/// </summary>
	internal sealed class BotPreset
	{
		/// <summary>Stable config key: "&lt;source&gt;:&lt;slug&gt;" (e.g. gf2:voymastina, animeshit:alva).</summary>
		internal string Key;
		/// <summary>Display name shown on the web panel, unique within one source.</summary>
		internal string Name;
		/// <summary>Source pack id: "gf2" or "animeshit".</summary>
		internal string Source;
		/// <summary>Source pack label: "GF2 Skin Pack" or "Animeshit".</summary>
		internal string SourceName;
		/// <summary>True when the source provides artwork for this preset (GF2 only).</summary>
		internal bool HasIcon;
		internal string Head;
		internal string Body;
		internal string Hands;
		internal string Feet;

		internal string Slug
		{
			get
			{
				int idx = Key == null ? -1 : Key.IndexOf(':');
				return idx >= 0 ? Key.Substring(idx + 1) : Key;
			}
		}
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

		/// <summary>Optional GF2 Skin Pack folder override (relative to user/mods or absolute).</summary>
		[JsonPropertyName("gf2Path")]
		public string Gf2Path { get; set; }

		/// <summary>Optional Animeshit folder override (relative to user/mods or absolute).</summary>
		[JsonPropertyName("animeshitPath")]
		public string AnimeshitPath { get; set; }

		/// <summary>Card id -> "vanilla" | "random" | preset key ("gf2:voymastina" / "animeshit:alva").</summary>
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
