using System.Collections.Generic;

namespace AnimeshitEquipManager
{
	/// <summary>
	/// Serializable bundle of every UI string this plugin may display.
	/// Property names are the JSON keys used in lang/&lt;code&gt;.json.
	/// Missing values fall back to <see cref="Localization.EmbeddedEnglishLanguageProvider"/>.
	/// </summary>
	public class LanguageOptions
	{
		// Legacy concatenation fields: kept so older language files still parse and a stored
		// migration marker stays unique per language.
		public string Show { get; set; }
		public string Hide { get; set; }
		public string Appearance { get; set; }

		public string AudiencePlayer { get; set; }
		public string AudienceAI { get; set; }
		public string AudienceTeammate { get; set; }

		/// <summary>EquipmentSlot integer value (as string) -> display name.</summary>
		public Dictionary<string, string> Slots { get; set; }

		/// <summary>Section title of the per-slot audience selection (config category label).</summary>
		public string ConfigSlotGroup { get; set; }

		// Right-click menu (two-level).
		/// <summary>Label of the level-1 entry that opens the appearance submenu.</summary>
		public string MenuAppearance { get; set; }
		/// <summary>Level-2 toggle label while the model is currently visible; {0} = audience name.</summary>
		public string ShowFormat { get; set; }
		/// <summary>Level-2 toggle label while the model is currently hidden; {0} = audience name.</summary>
		public string HideFormat { get; set; }

		// Settings page labels and descriptions (shown by ConfigurationManager / BetterBepInEx).
		public string GroupGeneral { get; set; }
		public string GroupDiagnostics { get; set; }
		public string LabelLanguage { get; set; }
		public string DescLanguage { get; set; }
		public string LabelEnabled { get; set; }
		public string DescEnabled { get; set; }
		public string LabelVerbose { get; set; }
		public string DescVerbose { get; set; }
		public string LabelSafetyNet { get; set; }
		public string DescSafetyNet { get; set; }
		/// <summary>Per-slot description; {0} = localized slot name.</summary>
		public string SlotDescriptionFormat { get; set; }

		// AI bot appearance module (second section of the settings page).
		public string GroupBotAppearance { get; set; }
		public string LabelBotEnabled { get; set; }
		public string DescBotEnabled { get; set; }
		public string LabelBotOpenPanel { get; set; }
		public string DescBotOpenPanel { get; set; }
	}
}
