using System;
using AnimeshitEquipManager.Localization;
using AnimeshitEquipManager.Modules;
using BepInEx;
using BepInEx.Configuration;
using BepInEx.Logging;
using HarmonyLib;

namespace AnimeshitEquipManager
{
	[BepInPlugin("com.animeshit.equipmanager", "Animeshit Equip Manager", "1.4.0")]
	[BepInDependency("xyz.pit.fireteam", BepInDependency.DependencyFlags.SoftDependency)]
	public sealed class EquipManagerPlugin : BaseUnityPlugin
	{
		private void Awake()
		{
			EquipManagerPlugin.Log = base.Logger;

			try { L10n.Refresh(); }
			catch (Exception ex)
			{
				EquipManagerPlugin.Log.LogWarning("L10n.Refresh failed at startup: " + ex.Message);
			}

			BotAppearanceControl.Bind(base.Config);
			L10n.LanguageChanged += BotAppearanceControl.ApplyLocalizedNames;
			L10n.LanguageChanged += BotAppearanceControl.ApplyLocalizedDescription;
			L10n.LanguageChanged += Visibility.RebindForLanguage;
			Visibility.Bind(base.Config);
			PitTeamInterop.Probe();

			// Per-resolution [Owners] and [Visibility] lines exist for diagnosing a silent
			// misclassification; they are off by default so the steady state logs nothing.
			VerboseLogging = base.Config.Bind(
				"Diagnostics", "VerboseLogging", false,
				"Print one bounded line per equipment audience resolution and per tracked slot " +
				"model. Enable only while tracing a classification problem; the startup line, " +
				"registration lines and avatar strip lines are always printed.").Value;

			// Master switch of the equipment display features. Turning it off restores every
			// hidden model immediately and stops the hiding, the context menu and the avatar
			// stripping; turning it back on re-applies the current configuration at once. The
			// AI appearance (botskin) settings keep their own independent switch and are not
			// touched by this one.
			ConfigEntry<bool> gearSwitch = base.Config.Bind(
				"General", "Enabled", true,
				"Master switch of the equipment display features: slot hiding, the right-click " +
				"toggles and the avatar icon stripping. Turning it off restores every hidden " +
				"model immediately and turning it back on re-applies the current configuration. " +
				"This does not affect the AI appearance (botskin) settings, which have their " +
				"own switch.");
			_gearSwitchEntry = gearSwitch;
			GearManagerEnabled = gearSwitch.Value;
			gearSwitch.SettingChanged += OnGearSwitchChanged;

			// Clear hidden status
			// Localization refresh is triggered before the right-click menu is built
			// because the game language is only loaded after Awake.
			Visibility.Reset();

			this.harmony = new Harmony("com.animeshit.equipmanager");
			try
			{
				this.harmony.PatchAll(typeof(EquipManagerPlugin).Assembly);
				EquipManagerPlugin.Log.LogInfo(
					"SPT 4.1.6 equipment visibility ready. 8 slots x player/AI/teammate, " +
					"config default is hidden. Right-click equipped gear to toggle each audience. " +
					"[Clock] rawTickCount=" + MonoClock.RawTickCount +
					", relativeNow=" + MonoClock.Now);
			}
			catch (Exception ex)
			{
				this.harmony.UnpatchSelf();
				Visibility.Reset();
				EquipManagerPlugin.Log.LogError(
					"Equipment visibility patches could not start: " + ex);
			}
		}

		private void OnDestroy()
		{
			Visibility.Reset();
			BotAppearanceControl.Unbind();
			L10n.LanguageChanged -= BotAppearanceControl.ApplyLocalizedNames;
			L10n.LanguageChanged -= BotAppearanceControl.ApplyLocalizedDescription;
			L10n.LanguageChanged -= Visibility.RebindForLanguage;
			if (_gearSwitchEntry != null)
			{
				_gearSwitchEntry.SettingChanged -= OnGearSwitchChanged;
			}
			Harmony harmony = this.harmony;
			if (harmony == null) return;
			harmony.UnpatchSelf();
		}

		private int _nextLanguageCheck;
		private bool _loggedFirstUpdate;

		private void Update()
		{
			// One-shot proof that the component is ticking at all; without it a silent session
			// cannot be split into "Update never ran" and "a throttle swallowed everything".
			if (!_loggedFirstUpdate)
			{
				_loggedFirstUpdate = true;
				EquipManagerPlugin.Log?.LogInfo("[Heartbeat] Update running, clock=" + MonoClock.Now);
			}

		// Residual work only: async slot models are watched per frame and the configured safety
		// net re-forces the captured renderers of hidden views at its interval. Everything else
		// is event-driven: toggles, registrations, recruitments, model rebuilds.
		Visibility.Reconcile();
		PitTeamInterop.PollProfileSources();

			// Poll the game language so the localized config section/key and description are
			// applied as soon as the game finishes loading its language (Awake is too early).
			int now = MonoClock.Now;
			if (unchecked(now - _nextLanguageCheck) < 2000) return;
			_nextLanguageCheck = now;

			try { L10n.Refresh(); }
			catch (Exception ex)
			{
				EquipManagerPlugin.Log?.LogWarning("L10n.Refresh failed: " + ex.Message);
			}
		}

		internal static ManualLogSource Log;

		/// <summary>Gate for the per-resolution diagnostic logs; off by default.</summary>
		internal static bool VerboseLogging;

		/// <summary>
		/// Master switch of the equipment display features (hiding, context menu, avatar
		/// stripping). The AI appearance (botskin) settings are independent of it.
		/// </summary>
		internal static bool GearManagerEnabled = true;

		private static ConfigEntry<bool> _gearSwitchEntry;

		private static void OnGearSwitchChanged(object sender, EventArgs args)
		{
			ConfigEntry<bool> entry = sender as ConfigEntry<bool>;
			if (entry == null) return;

			GearManagerEnabled = entry.Value;
			if (GearManagerEnabled)
			{
				EquipManagerPlugin.Log?.LogInfo(
					"[Switch] equipment features enabled; re-applying the visibility configuration.");
				Visibility.RefreshAll();
			}
			else
			{
				EquipManagerPlugin.Log?.LogInfo(
					"[Switch] equipment features disabled; restoring every hidden model.");
				Visibility.DisableAll();
			}
		}

		private Harmony harmony;
	}
}