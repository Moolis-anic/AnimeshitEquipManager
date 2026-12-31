using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using AnimeshitEquipManager.Localization;
using BepInEx.Configuration;
using SPTushonka.Common.Http;
using UnityEngine;

namespace AnimeshitEquipManager.Modules
{
	/// <summary>
	/// Second module of the plugin: AI bot appearance. The model replacement happens on the
	/// server (AnimeshitEquipManager.Server) and the card assignment is edited in the server's
	/// web panel; the BepInEx settings page only keeps the module switch and the hotkey that
	/// opens the web panel in the browser.
	///
	/// Config layout:
	///   [Bot Appearance]
	///   Enabled = false
	///   OpenPanelKey = F7
	/// </summary>
	internal static class BotAppearanceControl
	{
		internal const string Route = "/animeshit/equipmanager/botappearance";
		private const string PresetsRoute = "/animeshit/equipmanager/botpresets";
		private const string PanelPath = "/animeshitequipmanager";
		private const string Section = "Bot Appearance";

		/// <summary>2.0.2-alpha per-category entries, removed when found in an existing config.</summary>
		private static readonly string[] RemovedCategoryKeys = { "PMC", "Scav", "Boss", "Follower", "Raider", "Other" };

		private static readonly string[] KeyOptions =
		{
			"None", "F1", "F2", "F3", "F4", "F5", "F6", "F7", "F8", "F9", "F10", "F11", "F12",
			"Insert", "Home", "Delete", "End", "PageUp", "PageDown",
		};

		private static ConfigFile _config;
		private static ConfigEntry<bool> _enabledEntry;
		private static ConfigEntry<string> _openKeyEntry;
		private static KeyCode _openKey = KeyCode.F7;

		private static bool _suppressPush;
		private static bool _committed;
		private static readonly SemaphoreSlim SyncGate = new SemaphoreSlim(1, 1);
		private static string _lastAckedState;
		private static string _lastWarnedState;
		private static bool _warnedNoHost;

		internal static void Bind(ConfigFile config)
		{
			_config = config;
			CleanupOldEntries(config);

			_enabledEntry = config.Bind(Section, "Enabled", false, BuildEnabledDescription());
			_enabledEntry.SettingChanged += OnEnabledChanged;

			_openKeyEntry = config.Bind(Section, "OpenPanelKey", "F7", BuildOpenKeyDescription());
			_openKeyEntry.SettingChanged += OnOpenKeyChanged;
			_openKey = KeyOf(_openKeyEntry.Value);

			_committed = false;
			Task.Run(InitialSync);
		}

		internal static void Unbind()
		{
			if (_enabledEntry != null) _enabledEntry.SettingChanged -= OnEnabledChanged;
			if (_openKeyEntry != null) _openKeyEntry.SettingChanged -= OnOpenKeyChanged;
			_config = null;
		}

		/// <summary>Removes the 2.0.2-alpha category dropdown entries left in an existing config.</summary>
		private static void CleanupOldEntries(ConfigFile config)
		{
			try
			{
				bool removed = false;
				foreach (string key in RemovedCategoryKeys)
				{
					if (config.Remove(new ConfigDefinition(Section, key))) removed = true;
				}
				if (removed)
				{
					config.Save();
					EquipManagerPlugin.Log?.LogInfo(
						"[Bots] removed obsolete category entries; card assignments now live in the web panel.");
				}
			}
			catch (Exception ex)
			{
				EquipManagerPlugin.Log?.LogWarning("[Bots] could not clean up old entries: " + ex.Message);
			}
		}

		/// <summary>Rebuilds every entry tag with the active language; values are preserved.</summary>
		internal static void RebindForLanguage()
		{
			if (_config == null || _enabledEntry == null) return;

			try
			{
				RebindEnabled();
				RebindOpenKey();
				_config.Save();
			}
			catch (Exception ex)
			{
				EquipManagerPlugin.Log?.LogWarning("[Bots] could not relabel the config entries: " + ex.Message);
			}
		}

		private static void RebindEnabled()
		{
			ConfigEntry<bool> old = _enabledEntry;
			ConfigDefinition definition = old.Definition;
			bool value = old.Value;
			old.SettingChanged -= OnEnabledChanged;
			_config.Remove(definition);
			ConfigEntry<bool> fresh = _config.Bind(definition.Section, definition.Key, value, BuildEnabledDescription());
			fresh.SettingChanged += OnEnabledChanged;
			_enabledEntry = fresh;
		}

		private static void RebindOpenKey()
		{
			ConfigEntry<string> old = _openKeyEntry;
			ConfigDefinition definition = old.Definition;
			string value = old.Value;
			old.SettingChanged -= OnOpenKeyChanged;
			_config.Remove(definition);
			ConfigEntry<string> fresh = _config.Bind(definition.Section, definition.Key, value, BuildOpenKeyDescription());
			fresh.SettingChanged += OnOpenKeyChanged;
			_openKeyEntry = fresh;
		}

		private static void OnOpenKeyChanged(object sender, EventArgs args)
		{
			if (_openKeyEntry != null) _openKey = KeyOf(_openKeyEntry.Value);
		}

		// ---------------- hotkey ----------------

		/// <summary>Called every frame from the plugin driver; opens the web panel on key down.</summary>
		internal static void Tick()
		{
			if (_openKey == KeyCode.None) return;
			if (!Input.GetKeyDown(_openKey)) return;
			OpenPanel();
		}

		private static void OpenPanel()
		{
			string host = null;
			try { host = RequestHandler.Host; }
			catch { }

			if (string.IsNullOrEmpty(host))
			{
				if (!_warnedNoHost)
				{
					_warnedNoHost = true;
					EquipManagerPlugin.Log?.LogWarning(
						"[Bots] server address unknown; open the panel manually at http://127.0.0.1:6969" + PanelPath);
				}
				return;
			}

			string url = host.TrimEnd('/') + PanelPath;
			EquipManagerPlugin.Log?.LogInfo("[Bots] opening panel: " + url);
			try { Application.OpenURL(url); }
			catch (Exception ex)
			{
				EquipManagerPlugin.Log?.LogWarning("[Bots] could not open the browser: " + ex.Message);
			}
		}

		private static KeyCode KeyOf(string name)
		{
			switch ((name ?? string.Empty).Trim().ToUpperInvariant())
			{
				case "F1": return KeyCode.F1;
				case "F2": return KeyCode.F2;
				case "F3": return KeyCode.F3;
				case "F4": return KeyCode.F4;
				case "F5": return KeyCode.F5;
				case "F6": return KeyCode.F6;
				case "F7": return KeyCode.F7;
				case "F8": return KeyCode.F8;
				case "F9": return KeyCode.F9;
				case "F10": return KeyCode.F10;
				case "F11": return KeyCode.F11;
				case "F12": return KeyCode.F12;
				case "INSERT": return KeyCode.Insert;
				case "HOME": return KeyCode.Home;
				case "DELETE": return KeyCode.Delete;
				case "END": return KeyCode.End;
				case "PAGEUP": return KeyCode.PageUp;
				case "PAGEDOWN": return KeyCode.PageDown;
				default: return KeyCode.None;
			}
		}

		// ---------------- server sync (enabled only) ----------------

		private static void OnEnabledChanged(object sender, EventArgs args)
		{
			if (_suppressPush) return;
			if (_enabledEntry == null) return;
			bool value = _enabledEntry.Value;
			Task.Run(() => PushEnabled(value));
		}

		/// <summary>Reads the server-side enabled state on startup and mirrors it locally.</summary>
		private static async Task InitialSync()
		{
			try
			{
				string json = await RequestHandler.GetJsonAsync(PresetsRoute).ConfigureAwait(false);
				Dictionary<string, object> root = MiniJson.ParseObject(json);
				object settingsObj;
				if (root == null || !root.TryGetValue("settings", out settingsObj)) return;
				var settings = settingsObj as Dictionary<string, object>;
				object enabledObj;
				if (settings == null || !settings.TryGetValue("enabled", out enabledObj)) return;
				bool remote = enabledObj is bool && (bool)enabledObj;
				if (_enabledEntry != null && _enabledEntry.Value != remote)
				{
					_suppressPush = true;
					try { _enabledEntry.Value = remote; }
					finally { _suppressPush = false; }
					EquipManagerPlugin.Log?.LogInfo("[Bots] mirrored server state: enabled=" + (remote ? "true" : "false"));
				}
			}
			catch
			{
				// Server module missing or not reachable yet: keep the local value, no spam.
			}
		}

		private static async Task PushEnabled(bool enabled)
		{
			await SyncGate.WaitAsync().ConfigureAwait(false);
			try
			{
				string state = enabled ? "{\"enabled\":true}" : "{\"enabled\":false}";
				string response;
				try
				{
					response = await RequestHandler.PostJsonAsync(Route, state).ConfigureAwait(false);
				}
				catch (Exception ex)
				{
					WarnOnce(state, "server unreachable (" + ex.Message + ")");
					return;
				}

				bool ok = response != null &&
					response.IndexOf("\"ok\":true", StringComparison.Ordinal) >= 0;
				if (!ok)
				{
					WarnOnce(state, "server answered: " + Truncate(response, 160));
					return;
				}

				if (!_committed || _lastAckedState != state)
				{
					_committed = true;
					_lastAckedState = state;
					EquipManagerPlugin.Log?.LogInfo("[Bots] module state synced: " + state);
				}
			}
			finally
			{
				SyncGate.Release();
			}
		}

		private static void WarnOnce(string state, string reason)
		{
			if (_lastWarnedState == state) return;
			_lastWarnedState = state;
			EquipManagerPlugin.Log?.LogWarning(
				"[Bots] sync failed (is the server mod AnimeshitEquipManager.Server installed?): " + reason);
		}

		private static string Truncate(string text, int max)
		{
			if (string.IsNullOrEmpty(text)) return "(empty)";
			return text.Length <= max ? text : text.Substring(0, max) + "...";
		}

		// ---------------- localized descriptions ----------------

		private static ConfigDescription BuildEnabledDescription()
		{
			var o = L10n.Current;
			string group = L10n.Text(o.GroupBotAppearance, "Bot Appearance");
			string label = L10n.Text(o.LabelBotEnabled, "Enable bot appearance");
			string desc = L10n.Text(o.DescBotEnabled,
				"Master switch of the AI bot appearance module. When enabled, the server replaces " +
				"generated bots' models according to the card presets edited in the web panel. " +
				"Presets come from installed GF2 Skin Pack and Animeshit packs.");

			return new ConfigDescription(desc, null, ConfigTags.Build(label, group, desc, 0, false));
		}

		private static ConfigDescription BuildOpenKeyDescription()
		{
			var o = L10n.Current;
			string group = L10n.Text(o.GroupBotAppearance, "Bot Appearance");
			string label = L10n.Text(o.LabelBotOpenPanel, "Open web panel hotkey");
			string desc = L10n.Text(o.DescBotOpenPanel,
				"Press this key to open the Bot Appearance web panel in your browser (default F7).");

			return new ConfigDescription(
				desc,
				new AcceptableValueList<string>(KeyOptions),
				ConfigTags.Build(label, group, desc, 10, false));
		}
	}
}
