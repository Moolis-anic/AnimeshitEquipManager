using System;
using AnimeshitEquipManager.Localization;
using AnimeshitEquipManager.Modules;
using BepInEx;
using BepInEx.Logging;
using HarmonyLib;

namespace AnimeshitEquipManager
{
	[BepInPlugin("com.animeshit.equipmanager", "Animeshit Equip Manager", "1.2.3")]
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

			// Both polls own their throttle. Keep them in front of the language gate: a single
			// stalled gate must never starve visibility reconciliation or teammate discovery.
			// Re-resolve tracked views: unresolved ones are retried a few times per second, because a
			// profile source is often only filled while the game builds the screen that shows it.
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

		private Harmony harmony;
	}
}