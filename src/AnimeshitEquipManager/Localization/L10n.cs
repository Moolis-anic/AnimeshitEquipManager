using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using BepInEx;
using EFT.InventoryLogic;
using HarmonyLib;

namespace AnimeshitEquipManager.Localization
{
	/// <summary>
	/// Localization entry point.
	///
	/// Lifecycle:
	///   * First access loads lang/&lt;code&gt;.json (or lang/en.json as fallback).
	///   * Refresh() re-detects the game language; the file is only re-read
	///     when the language actually changed.
	///   * Hot paths (context menu construction) only touch cached fields.
	/// </summary>
	internal static class L10n
	{
		private static string _languageCode;
		private static LanguageOptions _options;

		/// <summary>Mapped language code of the game language last detected ("en" / "chs").</summary>
		private static string _gameCode = "en";

		/// <summary>True once the game language was actually readable (not the English fallback).</summary>
		private static bool _gameKnown;

		/// <summary>Manual display language ("en" / "chs"); null follows the game language.</summary>
		private static string _preferred;

		internal static string GameLanguageCode
		{
			get { return _gameCode; }
		}

		internal static bool GameLanguageKnown
		{
			get { return _gameKnown; }
		}

		/// <summary>
		/// Pin the display language ("en" / "chs"); null follows the game language again.
		/// Reloads the bundle and raises LanguageChanged when the effective language changed.
		/// </summary>
		internal static void SetPreferredLanguage(string code)
		{
			if (_preferred == code) return;
			_preferred = code;
			Refresh();
		}

		private static Type _localizationType;
		private static bool _localizationTypeResolved;

		internal static LanguageOptions Current
		{
			get
			{
				if (_options == null) Refresh();
				return _options;
			}
		}

		internal static string AudienceName(Audience audience)
		{
			var o = Current;
			switch (audience)
			{
				case Audience.Player: return o.AudiencePlayer;
				case Audience.AI: return o.AudienceAI;
				case Audience.Teammate: return o.AudienceTeammate;
				default: return audience.ToString();
			}
		}

		internal static string SlotName(EquipmentSlot slot)
		{
			string key = ((int)slot).ToString();
			var slots = Current.Slots;
			if (slots != null && slots.TryGetValue(key, out string name) && name != null)
			{
				return name;
			}
			return " " + slot;
		}

		/// <summary>
		/// Every shipped language bundle (embedded English plus each lang/*.json file).
		/// Used to recognize config sections that were created under another language.
		/// </summary>
		internal static List<LanguageOptions> GetAllLanguageOptions()
		{
			var result = new List<LanguageOptions>();
			var seen = new HashSet<string>(StringComparer.Ordinal);

			AddOptions(result, seen, EmbeddedEnglishLanguageProvider.Fallback);

			try
			{
				string dir = GetLangDirectory();
				if (Directory.Exists(dir))
				{
					foreach (string file in Directory.GetFiles(dir, "*.json"))
					{
						try
						{
							var options = ParseLanguageOptions(File.ReadAllText(file));
							AddOptions(result, seen, options);
						}
						catch { }
					}
				}
			}
			catch { }

			return result;
		}

		private static void AddOptions(
			List<LanguageOptions> result, HashSet<string> seen, LanguageOptions options)
		{
			if (options == null) return;

			string marker = (options.MenuAppearance ?? string.Empty) + "\u0001" +
				(options.ConfigSlotGroup ?? string.Empty) + "\u0001" +
				(options.Slots != null ? options.Slots.Count.ToString() : "0") + "\u0001" +
				(options.AudienceTeammate ?? string.Empty);
			if (!seen.Add(marker)) return;

			result.Add(options);
		}

		/// <summary>
		/// Re-detect the game language and reload the language file if it changed.
		/// Cheap when the language has not changed.
		/// </summary>
		internal static void Refresh()
		{
			string rawCulture;
			string memberName;
			string gameCode = DetectLanguage(out rawCulture, out memberName);

			_gameCode = gameCode;
			_gameKnown = rawCulture != null;

			// A manual choice from the settings page wins over the game language.
			string code = _preferred ?? gameCode;

			if (code == _languageCode && _options != null) return;

			_languageCode = code;
			_options = LoadFor(code);

			var log = EquipManagerPlugin.Log;
			if (log != null)
			{
				if (rawCulture != null)
				{
					log.LogInfo("[L10n] raw culture = '" + rawCulture + "'" +
						(memberName == null ? "" : " via " + memberName) +
						" -> '" + gameCode + "'" +
						(_preferred != null ? " (override: " + _preferred + ")" : ""));
				}
				log.LogInfo("[L10n] language=" + code);
			}

			var handler = LanguageChanged;
			if (handler != null)
			{
				try { handler(); }
				catch (Exception ex)
				{
					EquipManagerPlugin.Log?.LogWarning(
						"[L10n] LanguageChanged handler failed: " + ex.Message);
				}
			}
		}

		// ---------------- JSON parsing (self-contained, no Newtonsoft) ----------------

		/// <summary>
		/// Parses a language bundle with the built-in MiniJson reader. Newtonsoft.Json ships as
		/// an IL2CPP interop assembly here and its generic DeserializeObject&lt;T&gt; throws on
		/// plugin-defined types, so the bundle is mapped field by field instead.
		/// </summary>
		private static LanguageOptions ParseLanguageOptions(string json)
		{
			Dictionary<string, object> root = MiniJson.ParseObject(json);
			if (root == null) return null;

			var options = new LanguageOptions();
			options.AudiencePlayer = GetString(root, "AudiencePlayer");
			options.AudienceAI = GetString(root, "AudienceAI");
			options.AudienceTeammate = GetString(root, "AudienceTeammate");
			options.ConfigSlotGroup = GetString(root, "ConfigSlotGroup");
			options.Slots = GetStringMap(root, "Slots");
			options.MenuAppearance = GetString(root, "MenuAppearance");
			options.MenuAudiencePlayer = GetString(root, "MenuAudiencePlayer");
			options.MenuAudienceAI = GetString(root, "MenuAudienceAI");
			options.ShowFormat = GetString(root, "ShowFormat");
			options.HideFormat = GetString(root, "HideFormat");
			options.GroupGeneral = GetString(root, "GroupGeneral");
			options.GroupDiagnostics = GetString(root, "GroupDiagnostics");
			options.LabelLanguage = GetString(root, "LabelLanguage");
			options.DescLanguage = GetString(root, "DescLanguage");
			options.LabelEnabled = GetString(root, "LabelEnabled");
			options.DescEnabled = GetString(root, "DescEnabled");
			options.LabelVerbose = GetString(root, "LabelVerbose");
			options.DescVerbose = GetString(root, "DescVerbose");
			options.LabelSafetyNet = GetString(root, "LabelSafetyNet");
			options.DescSafetyNet = GetString(root, "DescSafetyNet");
			options.SlotDescriptionFormat = GetString(root, "SlotDescriptionFormat");
			options.GroupBotAppearance = GetString(root, "GroupBotAppearance");
			options.LabelBotEnabled = GetString(root, "LabelBotEnabled");
			options.DescBotEnabled = GetString(root, "DescBotEnabled");
			options.LabelBotOpenPanel = GetString(root, "LabelBotOpenPanel");
			options.DescBotOpenPanel = GetString(root, "DescBotOpenPanel");
			return options;
		}

		private static string GetString(Dictionary<string, object> map, string key)
		{
			object value;
			if (map == null || !map.TryGetValue(key, out value)) return null;
			return value as string;
		}

		private static Dictionary<string, string> GetStringMap(
			Dictionary<string, object> map, string key)
		{
			object value;
			if (map == null || !map.TryGetValue(key, out value)) return null;
			var nested = value as Dictionary<string, object>;
			if (nested == null) return null;

			var result = new Dictionary<string, string>(StringComparer.Ordinal);
			foreach (KeyValuePair<string, object> pair in nested)
			{
				string text = pair.Value as string;
				if (text != null) result[pair.Key] = text;
			}
			return result;
		}

		// ---------------- Text helpers ----------------

		/// <summary>Trimmed localized text with an English fallback when the key is empty.</summary>
		internal static string Text(string value, string fallback)
		{
			if (string.IsNullOrEmpty(value)) return fallback;
			string trimmed = value.Trim();
			return trimmed.Length == 0 ? fallback : trimmed;
		}

		/// <summary>Replaces the {0} placeholder without pulling in the formatting runtime.</summary>
		internal static string Format(string template, string arg)
		{
			if (template == null) return arg ?? string.Empty;
			return template.Replace("{0}", arg ?? string.Empty);
		}

		/// <summary>Replaces the {0} and {1} placeholders without pulling in the formatting runtime.</summary>
		internal static string Format(string template, string arg0, string arg1)
		{
			if (template == null) return (arg0 ?? string.Empty) + (arg1 ?? string.Empty);
			return template.Replace("{0}", arg0 ?? string.Empty).Replace("{1}", arg1 ?? string.Empty);
		}

		/// <summary>Localized slot display name (trimmed) with the English name as fallback.</summary>
		internal static string SlotLabel(EquipmentSlot slot, string englishFallback)
		{
			return Text(SlotName(slot), englishFallback);
		}

		/// <summary>Level-1 entry label ("Appearance" / "外观").</summary>
		internal static string MenuAppearanceLabel()
		{
			return Text(Current.MenuAppearance, "Appearance");
		}

		/// <summary>
		/// Audience name used in the right-click submenu (Player / Enemy). Kept separate from
		/// <see cref="AudienceName"/> because the latter also feeds the config migration.
		/// </summary>
		internal static string MenuAudienceName(Audience audience)
		{
			var o = Current;
			switch (audience)
			{
				case Audience.Player: return Text(o.MenuAudiencePlayer, "Player");
				case Audience.AI: return Text(o.MenuAudienceAI, "Enemy");
				case Audience.Teammate: return Text(AudienceName(audience), "Teammate");
				default: return audience.ToString();
			}
		}

		/// <summary>
		/// Level-2 toggle label: the hidden state decides between "Show" and "Hide", followed by
		/// the audience and the equipment slot ("Show Player Headwear" / "显示玩家头盔").
		/// </summary>
		internal static string ToggleLabel(bool hidden, Audience audience, EquipmentSlot slot)
		{
			var o = Current;
			string audienceName = Text(MenuAudienceName(audience), audience.ToString());
			string slotName = SlotLabel(slot, slot.ToString());
			if (hidden)
			{
				return Format(Text(o.ShowFormat, "Show {0} {1}"), audienceName, slotName);
			}
			return Format(Text(o.HideFormat, "Hide {0} {1}"), audienceName, slotName);
		}

		// ---------------- Loader ----------------

		private static LanguageOptions LoadFor(string code)
		{
			string dir  = GetLangDirectory();
			string path = Path.Combine(dir, code + ".json");
			if (!File.Exists(path))
			{
				path = Path.Combine(dir, "en.json");
			}

			LanguageOptions loaded = null;
			if (File.Exists(path))
			{
				try
				{
					string json = File.ReadAllText(path);
					loaded = ParseLanguageOptions(json);
					EquipManagerPlugin.Log?.LogInfo("[L10n] loaded " + path);
				}
				catch (Exception ex)
				{
					EquipManagerPlugin.Log?.LogWarning(
						"[L10n] failed to parse " + path + ": " + ex.Message);
				}
			}
			else
			{
				EquipManagerPlugin.Log?.LogWarning(
					"[L10n] no language file found for '" + code + "'; searched '" + dir +
					"'. Using embedded English defaults.");
			}

			return Merge(EmbeddedEnglishLanguageProvider.Fallback, loaded);
		}

		/// <summary>
		/// Non-destructive merge: any field left null by the user JSON
		/// keeps its English default. Slots are merged per key.
		/// </summary>
		private static LanguageOptions Merge(LanguageOptions fallback, LanguageOptions user)
		{
			if (user == null) return fallback;

			return new LanguageOptions
			{
				AudiencePlayer = user.AudiencePlayer ?? fallback.AudiencePlayer,
				AudienceAI = user.AudienceAI ?? fallback.AudienceAI,
				AudienceTeammate = user.AudienceTeammate ?? fallback.AudienceTeammate,
				Slots = MergeSlots(fallback.Slots, user.Slots),
				ConfigSlotGroup = user.ConfigSlotGroup ?? fallback.ConfigSlotGroup,
				MenuAppearance = user.MenuAppearance ?? fallback.MenuAppearance,
				MenuAudiencePlayer = user.MenuAudiencePlayer ?? fallback.MenuAudiencePlayer,
				MenuAudienceAI = user.MenuAudienceAI ?? fallback.MenuAudienceAI,
				ShowFormat = user.ShowFormat ?? fallback.ShowFormat,
				HideFormat = user.HideFormat ?? fallback.HideFormat,

				GroupGeneral = user.GroupGeneral ?? fallback.GroupGeneral,
				GroupDiagnostics = user.GroupDiagnostics ?? fallback.GroupDiagnostics,
				LabelLanguage = user.LabelLanguage ?? fallback.LabelLanguage,
				DescLanguage = user.DescLanguage ?? fallback.DescLanguage,
				LabelEnabled = user.LabelEnabled ?? fallback.LabelEnabled,
				DescEnabled = user.DescEnabled ?? fallback.DescEnabled,
				LabelVerbose = user.LabelVerbose ?? fallback.LabelVerbose,
				DescVerbose = user.DescVerbose ?? fallback.DescVerbose,
				LabelSafetyNet = user.LabelSafetyNet ?? fallback.LabelSafetyNet,
				DescSafetyNet = user.DescSafetyNet ?? fallback.DescSafetyNet,
				SlotDescriptionFormat = user.SlotDescriptionFormat ?? fallback.SlotDescriptionFormat,

				GroupBotAppearance = user.GroupBotAppearance ?? fallback.GroupBotAppearance,
				LabelBotEnabled = user.LabelBotEnabled ?? fallback.LabelBotEnabled,
				DescBotEnabled = user.DescBotEnabled ?? fallback.DescBotEnabled,
				LabelBotOpenPanel = user.LabelBotOpenPanel ?? fallback.LabelBotOpenPanel,
				DescBotOpenPanel = user.DescBotOpenPanel ?? fallback.DescBotOpenPanel,
			};
		}

		private static Dictionary<string, string> MergeSlots(
			Dictionary<string, string> fallback, Dictionary<string, string> user)
		{
			if (user == null) return fallback;
			if (fallback == null) return user;

			var merged = new Dictionary<string, string>(fallback, StringComparer.Ordinal);
			foreach (var pair in user)
			{
				if (!string.IsNullOrEmpty(pair.Value)) merged[pair.Key] = pair.Value;
			}
			return merged;
		}

		private static string GetLangDirectory()
		{
			string dllPath = Assembly.GetExecutingAssembly().Location;
			if (!string.IsNullOrEmpty(dllPath))
			{
				string dllDir = Path.GetDirectoryName(dllPath);
				if (!string.IsNullOrEmpty(dllDir))
				{
					string candidate = Path.Combine(dllDir, "lang");
					if (Directory.Exists(candidate)) return candidate;
				}
			}

			try
			{
				string pluginsRoot = BepInEx.Paths.PluginPath;
				if (!string.IsNullOrEmpty(pluginsRoot))
				{
					string byName = Path.Combine(pluginsRoot, "AnimeshitEquipManager", "lang");
					if (Directory.Exists(byName)) return byName;

					string direct = Path.Combine(pluginsRoot, "lang");
					if (Directory.Exists(direct)) return direct;
				}
			}
			catch { }

			string fallbackDir = string.IsNullOrEmpty(dllPath)
				? "."
				: (Path.GetDirectoryName(dllPath) ?? ".");
			return Path.Combine(fallbackDir, "lang");
		}

		// ---------------- Language detection ----------------

		private static string DetectLanguage(out string rawCulture, out string memberName)
		{
			rawCulture = null;
			memberName = null;
			try
			{
				Type t = _localizationType;
				if (t == null && !_localizationTypeResolved)
				{
					t = AccessTools.TypeByName("EFT.LocalizationManager");
					_localizationTypeResolved = true;
					_localizationType = t;
				}
				if (t == null) return "en";

				object instance = GetInstance(t);
				if (instance == null) return "en";

				object raw = GetLanguageValue(t, instance, out memberName);
				if (raw == null)
				{
					memberName = null;
					return "en";
				}

				rawCulture = raw.ToString();
				return MapLocale(rawCulture);
			}
			catch (Exception ex)
			{
				EquipManagerPlugin.Log?.LogWarning("[L10n] detect failed: " + ex.Message);
				return "en";
			}
		}

		private static object GetInstance(Type t)
		{
			PropertyInfo p = t.GetProperty("Instance",
				BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static);
			if (p != null)
			{
				object v = p.GetValue(null);
				if (v != null) return v;
			}

			FieldInfo f = t.GetField("Instance",
				BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static);
			if (f != null)
			{
				object v = f.GetValue(null);
				if (v != null) return v;
			}

			return null;
		}

		private static object GetLanguageValue(Type t, object instance, out string memberName)
		{
			memberName = null;

			// 1)  Culture (EFT.LocalizationManager)
			PropertyInfo cultureProp = t.GetProperty("Culture",
				BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
			if (cultureProp != null)
			{
				try
				{
					object v = cultureProp.GetValue(instance);
					if (v != null)
					{
						memberName = "Culture";
						return v;
					}
				}
				catch { /* Continue */ }
			}

			// 2) Instance field _currentApplicationCulture
			FieldInfo currentCulture = t.GetField("_currentApplicationCulture",
				BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
			if (currentCulture != null)
			{
				try
				{
					object v = currentCulture.GetValue(instance);
					if (v != null)
					{
						memberName = "_currentApplicationCulture";
						return v;
					}
				}
				catch { /* Continue */ }
			}

			// 3) Instance field _culture
			FieldInfo cultureField = t.GetField("_culture",
				BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
			if (cultureField != null)
			{
				try
				{
					object v = cultureField.GetValue(instance);
					if (v != null)
					{
						memberName = "_culture";
						return v;
					}
				}
				catch { /* Continue */ }
			}

			// 4) Backward compatibility: Legacy property names
			string[] legacy =
			{
				"CurrentLanguage", "SelectedLanguage", "Language",
				"CurrentLocale", "Locale"
			};
			foreach (string name in legacy)
			{
				PropertyInfo p = t.GetProperty(name,
					BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
				if (p == null) continue;
				try
				{
					object v = p.GetValue(instance);
					if (v != null)
					{
						memberName = name;
						return v;
					}
				}
				catch {}
			}

			return null;
		}

		/// <summary>
		/// Maps the game language identifier (e.g. "en", "ch", "zh-CN") to our file suffix.
		/// Only Simplified Chinese has a translated JSON; everything else falls back to English.
		/// </summary>
		private static string MapLocale(string raw)
		{
			if (string.IsNullOrEmpty(raw)) return "en";

			string lower = raw.Trim().ToLowerInvariant().Replace('_', '-');

			if (lower == "ch" || lower == "chs" || lower == "cht" || lower == "zh")
			{
				return "chs";
			}
			if (lower.StartsWith("zh") || lower.StartsWith("ch")) return "chs";
			return "en";
		}

		internal static event Action LanguageChanged;
	}
}