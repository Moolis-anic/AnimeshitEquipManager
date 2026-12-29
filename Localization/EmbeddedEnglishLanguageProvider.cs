using System.Collections.Generic;

namespace AnimeshitEquipManager.Localization
{
	internal static class EmbeddedEnglishLanguageProvider
	{
		private static LanguageOptions _cached;

		internal static LanguageOptions Fallback
		{
			get
			{
				if (_cached == null) _cached = Create();
				return _cached;
			}
		}

		internal static LanguageOptions Create()
		{
			return new LanguageOptions
			{
				Show = "Show",
				Hide = "Hide",
				Appearance = " Appearance",

				AudiencePlayer = "Player",
				AudienceAI = "AI",
				AudienceTeammate = "Teammate",

				Slots = new Dictionary<string, string>
				{
					{ "4",  " Backpack" },
					{ "6",  " Tactical Vest" },
					{ "7",  " Armor Vest" },
					{ "9",  " Eyewear" },
					{ "10", " Face Cover" },
					{ "11", " Headwear" },
					{ "12", " Earpiece" },
					{ "14", " Armband" },
				},

				ConfigSlotGroup = "Equipment Slot",

				MenuAppearance = "Appearance",
				ShowFormat = "Show {0} Appearance",
				HideFormat = "Hide {0} Appearance",

				GroupGeneral = "General",
				GroupDiagnostics = "Diagnostics",
				LabelLanguage = "Language",
				DescLanguage =
					"Display language of the plugin UI and this settings page. EN = English, " +
					"ZH = Simplified Chinese. On first run the default follows the game " +
					"language; picking a value here overrides the game language from then on.",
				LabelEnabled = "Enabled",
				DescEnabled =
					"Master switch of the equipment display features: slot hiding and the " +
					"right-click toggles. Turning it off restores every hidden model immediately " +
					"and turning it back on re-applies the current configuration. This does not " +
					"affect the AI appearance (botskin) module.",
				LabelVerbose = "Verbose logging",
				DescVerbose =
					"Print one bounded line per equipment audience resolution and per tracked " +
					"slot model. Enable only while tracing a classification problem; the startup " +
					"line and registration lines are always printed.",
				LabelSafetyNet = "Safety net interval (ms)",
				DescSafetyNet =
					"Interval in milliseconds of the hidden-renderer safety net: re-forcing the " +
					"already captured renderers of hidden views without any resolution or " +
					"hierarchy walk, covering re-enables that happen outside the model " +
					"lifecycle events (LOD swaps, animation control). 0 disables it.",
				SlotDescriptionFormat =
					"Audiences the {0} model is hidden from. Tick an audience to hide the model " +
					"for it; tick both to hide it everywhere. Default value: Player, AI (hidden " +
					"for everyone). Teammate is kept from earlier versions but has no effect in " +
					"this version.",

				GroupBotAppearance = "Bot Appearance",
				LabelBotEnabled = "Enable bot appearance",
				DescBotEnabled =
					"Master switch of the AI bot appearance module. When enabled, the server " +
					"replaces generated bots' models according to the card presets edited in the " +
					"web panel. Presets come from GF2 Skin Pack.",
				LabelBotOpenPanel = "Open web panel hotkey",
				DescBotOpenPanel =
					"Press this key to open the Bot Appearance web panel in your browser (default F7).",
			};
		}
	}
}
