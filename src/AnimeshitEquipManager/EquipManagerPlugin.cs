using System;
using System.IO;
using System.Reflection;
using AnimeshitEquipManager.Localization;
using AnimeshitEquipManager.Modules;
using BepInEx;
using BepInEx.Configuration;
using BepInEx.Logging;
using BepInEx.Unity.IL2CPP;
using HarmonyLib;

namespace AnimeshitEquipManager
{
	[BepInPlugin(Guid, "Animeshit Equip Manager", Version)]
	public sealed class EquipManagerPlugin : BasePlugin
	{
		internal const string Guid = "com.animeshit.equipmanager";
		internal const string Version = BuildInfo.Version;

		/// <summary>Shared log source; hides the instance property of BasePlugin.</summary>
		internal static new ManualLogSource Log;

		/// <summary>Gate for the per-resolution diagnostic logs; off by default.</summary>
		internal static bool VerboseLogging;

		/// <summary>
		/// Master switch of the equipment display features (hiding and the context menu). The
		/// Bot Appearance area is a separate module with its own switch and is not affected
		/// by this one.
		/// </summary>
		internal static bool GearManagerEnabled = true;

		private static ConfigEntry<bool> _gearSwitchEntry;
		private static ConfigEntry<string> _languageEntry;
		private static ConfigEntry<bool> _verboseEntry;
		private static ConfigFile _config;
		private static bool _languageAutoPending;
		private static bool _languageRebindPending;
		private static int _nextLanguageCheck;
		private static bool _loggedFirstUpdate;

		private Harmony _harmony;

		public override void Load()
		{
			Log = base.Log;
			_config = base.Config;

			// Bind the language switch first: it applies a stored override (and triggers the
			// game-language detection) so every entry bound afterwards is tagged with the
			// active language.
			try { BindLanguageSwitch(base.Config); }
			catch (Exception ex)
			{
				Log.LogWarning("[L10n] could not bind the language switch: " + ex.Message);
			}

			try { L10n.Refresh(); }
			catch (Exception ex)
			{
				Log.LogWarning("L10n.Refresh failed at startup: " + ex.Message);
			}

			// Per-resolution [Owners] and [Visibility] lines exist for diagnosing a silent
			// misclassification; they are off by default so the steady state logs nothing.
			_verboseEntry = base.Config.Bind(
				"Diagnostics", "VerboseLogging", false, BuildVerboseDescription());
			VerboseLogging = _verboseEntry.Value;

			Visibility.Bind(base.Config);

			// Second module: AI bot appearance. Owns the [Bot Appearance] entries and posts
			// the scheme to the companion server mod.
			BotAppearanceControl.Bind(base.Config);

			// Master switch of the equipment display features. Turning it off restores every
			// hidden model immediately and stops the hiding and the context menu; turning it
			// back on re-applies the current configuration at once.
			_gearSwitchEntry = base.Config.Bind(
				"General", "Enabled", true, BuildEnabledDescription());
			GearManagerEnabled = _gearSwitchEntry.Value;
			_gearSwitchEntry.SettingChanged += OnGearSwitchChanged;

			// A language switch relabels the settings page. The rebind is deferred to the next
			// tick: it replaces config entries, which must not happen inside the SettingChanged
			// callback of the language entry itself.
			L10n.LanguageChanged += OnLanguageChanged;

			// Clear hidden status; the config entries are already bound at this point.
			Visibility.Reset();

			_harmony = new Harmony(Guid);
			try
			{
				_harmony.PatchAll(typeof(EquipManagerPlugin).Assembly);
				Log.LogInfo(
					"SPT 5.0.1 equipment visibility ready. 8 slots x player/AI, config default " +
					"is hidden. Right-click equipped gear to toggle each audience. " +
					"[Clock] rawTickCount=" + MonoClock.RawTickCount +
					", relativeNow=" + MonoClock.Now);
			}
			catch (Exception ex)
			{
				_harmony.UnpatchSelf();
				Visibility.Reset();
				Log.LogError("Equipment visibility patches could not start: " + ex);
			}

			// Clothing service tab for the bundled Animeshit_Trader (Hirohito San). Isolated from
			// the visibility patches: a missing client method only skips this hook.
			try { Patches.TraderClothingServicePatch.Apply(_harmony); }
			catch (Exception ex)
			{
				Log.LogWarning("[Trader] clothing service hook setup failed: " + ex.Message);
			}

			base.AddComponent<EquipDriver>();
		}

		public override bool Unload()
		{
			Visibility.Reset();
			BotAppearanceControl.Unbind();
			L10n.LanguageChanged -= OnLanguageChanged;
			if (_gearSwitchEntry != null)
			{
				_gearSwitchEntry.SettingChanged -= OnGearSwitchChanged;
			}
			if (_languageEntry != null)
			{
				_languageEntry.SettingChanged -= OnLanguageSettingChanged;
			}
			if (_harmony != null)
			{
				_harmony.UnpatchSelf();
				_harmony = null;
			}
			return true;
		}

		/// <summary>Called every frame by the EquipDriver component; residual work only.</summary>
		internal static void Tick()
		{
			// One-shot proof that the component is ticking at all; without it a silent session
			// cannot be split into "Update never ran" and "a throttle swallowed everything".
			if (!_loggedFirstUpdate)
			{
				_loggedFirstUpdate = true;
				Log?.LogInfo("[Heartbeat] Update running, clock=" + MonoClock.Now);
			}

			// Async slot models still loading when hidden are watched per frame, and the
			// configured safety net re-forces captured renderers at its interval. Everything
			// else is event-driven: toggles, registrations, model rebuilds.
			Visibility.Reconcile();

			// Bot appearance web panel hotkey (default F7).
			BotAppearanceControl.Tick();

			if (_languageRebindPending)
			{
				_languageRebindPending = false;
				RebindLocalizedConfig();
				NudgeBetterBepInEx();
			}

			// Poll the game language so a localized display follows the game language when no
			// manual override is set.
			int now = MonoClock.Now;
			if (unchecked(now - _nextLanguageCheck) < 2000) return;
			_nextLanguageCheck = now;

			try { L10n.Refresh(); }
			catch (Exception ex)
			{
				Log?.LogWarning("L10n.Refresh failed: " + ex.Message);
			}

			// First run: mirror the game language into the dropdown once it is readable.
			SyncLanguageDefault();
		}

		private const string LanguageSection = "General";
		private const string LanguageKey = "Language";

		private static void OnLanguageChanged()
		{
			_languageRebindPending = true;
		}

		/// <summary>
		/// Binds the General.Language dropdown (EN / ZH). The entry lives in a fixed section so
		/// switching the language never moves it. A value stored in the file is a user choice
		/// and wins over the game language; on first run the dropdown defaults to the game
		/// language, which may only be readable after Load (see SyncLanguageDefault).
		/// </summary>
		private static void BindLanguageSwitch(ConfigFile config)
		{
			_config = config;

			string stored;
			bool hasStored = TryReadConfigValue(config, LanguageSection, LanguageKey, out stored);
			string initial = hasStored ? NormalizeLanguageOption(stored) : "EN";

			_languageEntry = config.Bind(
				LanguageSection,
				LanguageKey,
				initial,
				BuildLanguageDescription());
			_languageEntry.SettingChanged += OnLanguageSettingChanged;

			if (hasStored)
			{
				L10n.SetPreferredLanguage(LanguageCodeOf(_languageEntry.Value));
				// Tags were built before the override was applied: rebuild the entry with the
				// description of the language that is now active.
				RebindEntry(ref _languageEntry, BuildLanguageDescription(), OnLanguageSettingChanged);
				return;
			}

			if (L10n.GameLanguageKnown)
			{
				// Game language already readable: pin the default right away.
				_languageEntry.Value = LanguageLabelOf(L10n.GameLanguageCode);
				L10n.SetPreferredLanguage(L10n.GameLanguageCode);
				RebindEntry(ref _languageEntry, BuildLanguageDescription(), OnLanguageSettingChanged);
				return;
			}

			// Game language not loaded yet: keep following it until the first reliable
			// detection. The stored value is still an auto default, not a user choice.
			_languageAutoPending = true;
		}

		private static void OnLanguageSettingChanged(object sender, EventArgs args)
		{
			_languageAutoPending = false;
			if (_languageEntry == null) return;
			L10n.SetPreferredLanguage(LanguageCodeOf(_languageEntry.Value));
		}

		/// <summary>
		/// Called from the language poll. On first run, once the game language is readable,
		/// mirrors it into the dropdown and persists it, which pins the default the user sees.
		/// </summary>
		private static void SyncLanguageDefault()
		{
			if (!_languageAutoPending || !L10n.GameLanguageKnown) return;
			_languageAutoPending = false;

			string code = L10n.GameLanguageCode;
			string label = LanguageLabelOf(code);

			if (_languageEntry != null && _languageEntry.Value != label)
			{
				_languageEntry.Value = label; // raises OnLanguageSettingChanged
			}
			L10n.SetPreferredLanguage(code);

			try { if (_config != null) _config.Save(); }
			catch { }
		}

		private static string NormalizeLanguageOption(string raw)
		{
			string value = raw == null ? string.Empty : raw.Trim().ToUpperInvariant();
			return value == "ZH" || value == "CHS" || value == "CH" ? "ZH" : "EN";
		}

		private static string LanguageCodeOf(string label)
		{
			return NormalizeLanguageOption(label) == "ZH" ? "chs" : "en";
		}

		private static string LanguageLabelOf(string code)
		{
			return code == "chs" ? "ZH" : "EN";
		}

		// ---------------- Localized settings-page text ----------------

		private static ConfigDescription BuildLanguageDescription()
		{
			var o = L10n.Current;
			string group = L10n.Text(o.GroupGeneral, "General");
			string label = L10n.Text(o.LabelLanguage, "Language");
			string desc = L10n.Text(o.DescLanguage,
				"Display language of the plugin UI and this settings page. EN = English, " +
				"ZH = Simplified Chinese. On first run the default follows the game " +
				"language; picking a value here overrides the game language from then on.");

			return new ConfigDescription(
				desc,
				new AcceptableValueList<string>("EN", "ZH"),
				ConfigTags.Build(label, group, desc, 2, false));
		}

		private static ConfigDescription BuildEnabledDescription()
		{
			var o = L10n.Current;
			string group = L10n.Text(o.GroupGeneral, "General");
			string label = L10n.Text(o.LabelEnabled, "Enabled");
			string desc = L10n.Text(o.DescEnabled,
				"Master switch of the equipment display features: slot hiding and the " +
				"right-click toggles. Turning it off restores every hidden model immediately; " +
				"turning it back on re-applies the current configuration.");

			return new ConfigDescription(
				desc, null, ConfigTags.Build(label, group, desc, 1, false));
		}

		private static ConfigDescription BuildVerboseDescription()
		{
			var o = L10n.Current;
			string group = L10n.Text(o.GroupDiagnostics, "Diagnostics");
			string label = L10n.Text(o.LabelVerbose, "Verbose logging");
			string desc = L10n.Text(o.DescVerbose,
				"Print one bounded line per equipment audience resolution and per tracked " +
				"slot model. Enable only while tracing a classification problem; the startup " +
				"line and registration lines are always printed.");

			return new ConfigDescription(
				desc, null, ConfigTags.Build(label, group, desc, 1, false));
		}

		/// <summary>
		/// Rebind every plugin-owned config entry with the tags of the active language,
		/// preserving values and event handlers. Slot entries are handled by Visibility.
		/// </summary>
		private static void RebindLocalizedConfig()
		{
			if (_config == null) return;
			try
			{
				RebindEntry(ref _languageEntry, BuildLanguageDescription(), OnLanguageSettingChanged);
				RebindEntry(ref _gearSwitchEntry, BuildEnabledDescription(), OnGearSwitchChanged);
				RebindEntry(ref _verboseEntry, BuildVerboseDescription(), null);

				if (_gearSwitchEntry != null) GearManagerEnabled = _gearSwitchEntry.Value;
				if (_verboseEntry != null) VerboseLogging = _verboseEntry.Value;

				Visibility.RebindForLanguage();
				BotAppearanceControl.RebindForLanguage();
				_config.Save();
			}
			catch (Exception ex)
			{
				Log?.LogWarning("[L10n] could not relabel the config entries: " + ex.Message);
			}
		}

		private static void RebindEntry<T>(
			ref ConfigEntry<T> entry, ConfigDescription description, EventHandler handler)
		{
			if (_config == null || entry == null) return;

			ConfigEntry<T> old = entry;
			ConfigDefinition definition = old.Definition;
			T value = old.Value;
			if (handler != null) old.SettingChanged -= handler;
			_config.Remove(definition);

			ConfigEntry<T> fresh = _config.Bind(definition.Section, definition.Key, value, description);
			if (handler != null) fresh.SettingChanged += handler;
			entry = fresh;
		}

		/// <summary>
		/// Ask BetterBepInEx to rebuild its cached settings model on the next menu open.
		/// Its row labels are snapshots taken at model build time, and its rebuild trigger is
		/// a signature derived from config entry counts, which our in-place tag refresh keeps
		/// unchanged. Resetting the cached signature makes the next open re-read the localized
		/// labels. Fails silently (only a log line) when BetterBepInEx is absent or changed.
		/// </summary>
		private static void NudgeBetterBepInEx()
		{
			try
			{
				Type pluginType = AccessTools.TypeByName("BetterBepInEx.BetterBepInExPlugin");
				if (pluginType == null) return;

				object instance = null;
				FieldInfo instanceField = pluginType.GetField("Instance",
					BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
				if (instanceField != null) instance = instanceField.GetValue(null);
				if (instance == null)
				{
					PropertyInfo instanceProperty = pluginType.GetProperty("Instance",
						BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
					if (instanceProperty != null) instance = instanceProperty.GetValue(null, null);
				}
				if (instance == null) return;

				FieldInfo signature = pluginType.GetField("_builtSignature",
					BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
				if (signature == null) return;

				signature.SetValue(instance, long.MinValue);
				Log?.LogInfo("[L10n] BetterBepInEx settings model will rebuild on the next menu open.");
			}
			catch (Exception ex)
			{
				Log?.LogWarning("[L10n] BetterBepInEx refresh nudge failed: " + ex.Message);
			}
		}

		/// <summary>Reads a raw value from the config file, used to tell a stored user choice
		/// from a default before the entry is bound.</summary>
		private static bool TryReadConfigValue(
			ConfigFile config, string section, string key, out string value)
		{
			value = null;
			try
			{
				string path = config != null ? config.ConfigFilePath : null;
				if (string.IsNullOrEmpty(path) || !File.Exists(path)) return false;

				string current = string.Empty;
				foreach (string rawLine in File.ReadAllLines(path))
				{
					string line = rawLine.Trim();
					if (line.Length == 0 || line.StartsWith("#") || line.StartsWith(";")) continue;

					if (line.StartsWith("[") && line.EndsWith("]"))
					{
						current = line.Substring(1, line.Length - 2).Trim();
						continue;
					}

					if (!string.Equals(current, section, StringComparison.Ordinal)) continue;

					int separator = line.IndexOf('=');
					if (separator <= 0) continue;

					string entryKey = line.Substring(0, separator).Trim();
					if (!string.Equals(entryKey, key, StringComparison.Ordinal)) continue;

					value = line.Substring(separator + 1).Trim();
					return true;
				}
			}
			catch { }
			return false;
		}

		private static void OnGearSwitchChanged(object sender, EventArgs args)
		{
			ConfigEntry<bool> entry = sender as ConfigEntry<bool>;
			if (entry == null) return;

			GearManagerEnabled = entry.Value;
			if (GearManagerEnabled)
			{
				Log?.LogInfo(
					"[Switch] equipment features enabled; re-applying the visibility configuration.");
				Visibility.RefreshAll();
			}
			else
			{
				Log?.LogInfo(
					"[Switch] equipment features disabled; restoring every hidden model.");
				Visibility.DisableAll();
			}
		}
	}
}
