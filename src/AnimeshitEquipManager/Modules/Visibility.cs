using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using BepInEx.Configuration;
using BepInEx.Logging;
using EFT;
using EFT.InventoryLogic;
using EFT.Visual;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using UnityEngine;
using AnimeshitEquipManager.Localization;

namespace AnimeshitEquipManager.Modules
{
	internal static class Visibility
	{
		/// <summary>
		/// The master switch of the equipment display features. Bookkeeping (tracking, ownership
		/// caches) keeps running while it is off, so re-enabling restores the correct state with
		/// a single RefreshAll; only the visible effects are gated.
		/// </summary>
		private static bool Active
		{
			get { return EquipManagerPlugin.GearManagerEnabled; }
		}

		internal static void Track(PlayerBody.SlotView view)
		{
			if (view == null || !Visibility.Slots.Contains(view.EquipmentSlot))
			{
				return;
			}
			Visibility.Views.Add(view);
			Visibility.Dirty.Add(view);
			Visibility.Refresh(view);
		}

		/// <summary>
		/// Full re-resolution of one view. Runs only for dirty views (newly tracked, ownership
		/// information changed, the configuration was toggled) and for views whose slot model is
		/// still watched while loading; a clean view returns its cached audience without touching
		/// reflection, Unity or the log. This is what keeps the steady state free of per-frame
		/// work: nothing marks views dirty except real events.
		/// </summary>
		private static Audience Refresh(PlayerBody.SlotView view)
		{
			// The master switch gates only the visible effects: the view stays tracked (the
			// dirty flag is kept), so re-enabling the features re-resolves it in one pass.
			if (!Active) return Audience.Unknown;

			// A pending view must keep re-running until its renderers appear or the watch
			// expires, whatever its cached state says.
			if (!PendingModels.ContainsKey(view) && !Visibility.Dirty.Contains(view))
			{
				Audience cached;
				return Resolved.TryGetValue(view, out cached) ? cached : Audience.Unknown;
			}

			Audience audience = Owners.Resolve(view);
			bool hidden = Visibility.IsHidden(audience, view.EquipmentSlot);
			LogTarget(view, audience, hidden);

			Resolved[view] = audience;
			Visibility.Dirty.Remove(view);

			if (hidden)
			{
				Visibility.Apply(view);
				return audience;
			}
			Visibility.Restore(view);
			return audience;
		}

		/// <summary>
		/// Keeps the unknown set in sync on every pass and logs the transition lines only while
		/// verbose logging is enabled; the per-slot lines allocate their key strings on every
		/// reconcile pass otherwise.
		/// </summary>
		private static void LogTarget(PlayerBody.SlotView view, Audience audience, bool hidden)
		{
			if (audience == Audience.Unknown)
			{
				// Previews of unrelated players stay unknown on purpose, so they are not logged.
				Unknown.Add(view);
				return;
			}

			Unknown.Remove(view);

			if (!EquipManagerPlugin.VerboseLogging || _targetLogs >= MaxTargetLogs) return;

			// One line per (slot, audience, equipment): the same gear resolves the same way for every
			// model that renders it.
			string equipmentId = Owners.EquipmentIdOf(view);
			if (!TargetKeys.Add(view.EquipmentSlot + "|" + audience + "|" + equipmentId)) return;

			_targetLogs++;
			EquipManagerPlugin.Log?.LogInfo("[Visibility] slot=" + view.EquipmentSlot +
				" audience=" + audience + " hidden=" + hidden +
				" equipment=" + (equipmentId ?? "(none)"));
		}

		private static void HideRenderer(Renderer renderer, Dictionary<Renderer, bool> states)
		{
			if (renderer == null) return;
			if (!states.ContainsKey(renderer))
			{
				states.Add(renderer, renderer.forceRenderingOff);
			}
			renderer.forceRenderingOff = true;
		}

		private static void HideRenderers(
			Il2CppArrayBase<Renderer> renderers, Dictionary<Renderer, bool> states)
		{
			if (renderers == null) return;

			for (int i = 0; i < renderers.Length; i++)
			{
				HideRenderer(renderers[i], states);
			}
		}

		/// <summary>
		/// Hide the view. The first pass captures the original renderer states (which walks the
		/// model hierarchy); every later pass only re-forces the already captured renderers,
		/// because a hierarchy walk per view at the reconcile cadence is exactly the kind of work
		/// that shows up in the frame time of a full raid.
		/// </summary>
		private static void Apply(PlayerBody.SlotView view)
		{
			Dictionary<Renderer, bool> states;
			if (!Visibility.Saved.TryGetValue(view, out states))
			{
				Visibility.Saved.Add(view, states = new Dictionary<Renderer, bool>());
				CaptureAndHide(view, states);
				return;
			}

			// Nothing captured yet means the slot model had not finished loading; keep the full
			// capture path so the fresh renderers are picked up as soon as they appear.
			if (states.Count == 0)
			{
				CaptureAndHide(view, states);
				return;
			}

			// Re-force the captured renderers without a hierarchy walk. Runs only for dirty
			// views (track, toggle, ownership event) or while the model is watched loading; the
			// low-frequency safety net covers renderer re-enables that happen outside those
			// events.
			foreach (Renderer renderer in states.Keys)
			{
				if (renderer != null && !renderer.forceRenderingOff) renderer.forceRenderingOff = true;
			}
		}

		private static void CaptureAndHide(PlayerBody.SlotView view, Dictionary<Renderer, bool> states)
		{
			HideRenderers(view.Renderers, states);

			Il2CppReferenceArray<Dress> dresses = view.Dresses;
			if (dresses != null)
			{
				for (int i = 0; i < dresses.Length; i++)
				{
					Dress dress = dresses[i];
					if (dress != null) HideRenderers(dress.Renderers, states);
				}
			}

			// The renderer list of a slot can be rebuilt (another LOD, a dress swap, a model reuse
			// between screens) without the view being recreated, so the whole model of the slot is
			// hidden as well.
			GameObject model = view.Model;
			if (model != null)
			{
				HideRenderers(model.GetComponentsInChildren<Renderer>(true), states);
			}

			if (states.Count > 0) return;

			// The slot model loads asynchronously. When it has not spawned yet there is nothing to
			// hide, so the view is watched every frame until its renderers appear, instead of
			// letting the freshly loaded gear render visibly until the next throttled pass.
			if ((model == null || view.Renderers == null || view.Renderers.Length == 0) &&
				!PendingModels.ContainsKey(view))
			{
				PendingModels.Add(view, MonoClock.Now + PendingModelTimeoutMs);
			}
		}

		internal static void Restore(PlayerBody.SlotView view)
		{
			Dictionary<Renderer, bool> dictionary;
			if (!Visibility.Saved.TryGetValue(view, out dictionary))
			{
				return;
			}
			foreach (KeyValuePair<Renderer, bool> keyValuePair in dictionary)
			{
				if (keyValuePair.Key != null)
				{
					keyValuePair.Key.forceRenderingOff = keyValuePair.Value;
				}
			}
			Visibility.Saved.Remove(view);
		}

		internal static void Forget(PlayerBody.SlotView view)
		{
			Visibility.Restore(view);
			Visibility.Views.Remove(view);
			Unknown.Remove(view);
			Resolved.Remove(view);
			Dirty.Remove(view);
			PendingModels.Remove(view);
		}

		/// <summary>
		/// The flag a single audience owns. A set flag means the model is hidden for it.
		/// Teammate still has a flag so stored config values keep parsing, but nothing resolves
		/// to Teammate this version.
		/// </summary>
		private static AudienceMask BitOf(Audience audience)
		{
			switch (audience)
			{
				case Audience.Player: return AudienceMask.Player;
				case Audience.AI: return AudienceMask.AI;
				case Audience.Teammate: return AudienceMask.Teammate;
				default: return 0;
			}
		}

		/// <summary>Audiences that take effect this version; Teammate is stored but inert.</summary>
		private static AudienceMask ActiveMask(AudienceMask mask)
		{
			return mask & (AudienceMask.Player | AudienceMask.AI);
		}

		internal static AudienceMask HiddenMask(EquipmentSlot slot)
		{
			AudienceMask mask;
			return Hidden.TryGetValue(slot, out mask) ? mask : DefaultMask;
		}

		internal static bool IsHidden(Audience audience, EquipmentSlot slot)
		{
			AudienceMask bit = BitOf(audience);
			return bit != 0 && (HiddenMask(slot) & bit) != 0;
		}

		/// <summary>
		/// Flip the flag of one audience, persist it and refresh every tracked view.
		/// </summary>
		internal static void Toggle(Audience audience, EquipmentSlot slot)
		{
			if (!Active || !Slots.Contains(slot)) return;

			// Teammate management is suspended this version: the stored bit is preserved but
			// nothing toggles it at runtime.
			if (audience != Audience.Player && audience != Audience.AI) return;

			AudienceMask bit = BitOf(audience);
			if (bit == 0) return;

			AudienceMask value = HiddenMask(slot) ^ bit;

			ConfigEntry<AudienceMask> entry = FindEntry(slot);
			if (entry != null)
			{
				// Flip the persisted value; the runtime state is updated below.
				_settingFromCode = true;
				try { entry.Value = value; }
				finally { _settingFromCode = false; }
			}

			ApplySetting(slot, value);
			RefreshAll();
			LogState(slot, value);
		}

		/// <summary>
		/// Bind the slot visibility settings: one localized category with a single multi-select
		/// entry per slot. Every entry is a [Flags] mask, so the ConfigurationManager draws one
		/// checkbox per audience. The Teammate flag is kept in the mask so values stored by an
		/// earlier version survive, but nothing resolves to Teammate this version: the bit is
		/// stored and ignored. Values are migrated from the legacy flat section or from any
		/// previously shipped layout and language, and every slot defaults to hidden.
		/// </summary>
		internal static void Bind(ConfigFile config)
		{
			_config = config;
			_fileValues = ReadFileValues(config);

			// Safety net for the captured renderers of hidden views. The interval list doubles
			// as an off switch: 0 disables the net entirely.
			ConfigEntry<int> safetyNet = config.Bind(
				"Diagnostics",
				"SafetyNetIntervalMs",
				10000,
				BuildSafetyNetDescription());
			_safetyNetEntry = safetyNet;
			SafetyNetIntervalMs = safetyNet.Value;

			foreach (SlotSetting previous in SlotSettings)
			{
				previous.Entry.SettingChanged -= OnSlotSettingChanged;
			}
			SlotSettings.Clear();
			Hidden.Clear();

			BindSlots();

			PruneForeignSections();
			LogConfigSummary();
		}

		/// <summary>
		/// Event-driven residual work only. There is no periodic re-resolution: ownership
		/// changes, configuration toggles and model rebuilds arrive as events that mark views
		/// dirty, and a clean view costs nothing. What remains here is the per-frame watch of
		/// slot models that were still loading when they were hidden, and the low-frequency
		/// safety net for the captured renderers of hidden views.
		/// </summary>
		internal static void Reconcile()
		{
			if (!Active) return;

			// Views whose slot model was still loading when they were hidden must be re-applied
			// as soon as their renderers appear, without waiting for any event.
			if (PendingModels.Count > 0)
			{
				ReconcilePendingModels();
			}

			// Cheap safety net: re-force the already captured renderers of hidden views at a
			// low interval. No resolution, no hierarchy walks, no allocation; it only covers
			// renderer re-enables that happen outside the model lifecycle events (LOD swaps,
			// animation system control). 0 disables it.
			if (SafetyNetIntervalMs > 0 && Saved.Count > 0)
			{
				int now = MonoClock.Now;
				if (unchecked(now - _lastSafetyNetTick) >= SafetyNetIntervalMs)
				{
					_lastSafetyNetTick = now;
					ReassertHidden();
				}
			}
		}

		private static void ReassertHidden()
		{
			foreach (KeyValuePair<PlayerBody.SlotView, Dictionary<Renderer, bool>> hidden in Saved)
			{
				Dictionary<Renderer, bool> states = hidden.Value;
				if (states == null) continue;

				foreach (Renderer renderer in states.Keys)
				{
					if (renderer != null && !renderer.forceRenderingOff) renderer.forceRenderingOff = true;
				}
			}
		}

		/// <summary>
		/// Per-frame pass over the views whose slot model had not finished loading when they were
		/// hidden. A view leaves the watch once its renderers have been captured, once it resolves
		/// as visible or unresolvable, or when the deadline expires so an unresolvable preview
		/// falls back to the throttled reconcile instead of a per-frame resolve.
		/// </summary>
		private static void ReconcilePendingModels()
		{
			_settled.Clear();
			int now = MonoClock.Now;

			foreach (KeyValuePair<PlayerBody.SlotView, int> pending in PendingModels)
			{
				PlayerBody.SlotView view = pending.Key;
				if (view == null || !Views.Contains(view))
				{
					_settled.Add(view);
					continue;
				}

				try
				{
					Audience audience = Refresh(view);

					Dictionary<Renderer, bool> captured;
					bool done =
						audience == Audience.Unknown ||
						!Saved.TryGetValue(view, out captured) ||
						captured.Count > 0 ||
						unchecked(now - pending.Value) >= 0;

					if (done) _settled.Add(view);
				}
				catch
				{
					_settled.Add(view);
				}
			}

			for (int i = 0; i < _settled.Count; i++)
			{
				PendingModels.Remove(_settled[i]);
			}
			_settled.Clear();
		}

		/// <summary>
		/// Refresh the localized display tags (display name, category, description) of every
		/// slot entry and the safety net entry after the language changed. The config definitions
		/// themselves never change: section and keys are stable ASCII identifiers, so the config
		/// file layout is independent of the language and settings-page caches keep valid keys.
		/// ConfigEntryBase.Description is immutable, so each entry is rebound in place with the
		/// same definition and value.
		/// </summary>
		internal static void RebindForLanguage()
		{
			if (_config == null) return;

			try
			{
				var rebound = new List<SlotSetting>();
				foreach (SlotSetting setting in SlotSettings)
				{
					ConfigDefinition definition = setting.Entry.Definition;
					AudienceMask value = setting.Entry.Value;
					setting.Entry.SettingChanged -= OnSlotSettingChanged;
					_config.Remove(definition);

					ConfigEntry<AudienceMask> entry = _config.Bind(
						definition.Section, definition.Key, value, BuildDescription(setting.Slot));
					entry.SettingChanged += OnSlotSettingChanged;
					rebound.Add(new SlotSetting(setting.Slot, entry));
				}

				SlotSettings.Clear();
				SlotSettings.AddRange(rebound);

				if (_safetyNetEntry != null)
				{
					ConfigDefinition definition = _safetyNetEntry.Definition;
					int value = _safetyNetEntry.Value;
					_config.Remove(definition);
					ConfigEntry<int> entry = _config.Bind(
						definition.Section, definition.Key, value, BuildSafetyNetDescription());
					_safetyNetEntry = entry;
					SafetyNetIntervalMs = entry.Value;
				}

				_config.Save();
			}
			catch (Exception ex)
			{
				WarnConfigOnce("could not relabel the slot config after a language change: " + ex.Message);
			}
		}

		private static void BindSlots()
		{
			string section = SlotConfigSection;

			for (int i = 0; i < ConfigSlots.Length; i++)
			{
				EquipmentSlot slot = ConfigSlots[i].Key;
				string englishName = ConfigSlots[i].Value;
				string key = englishName;

				AudienceMask value = ResolveValue(section, key, slot, englishName);

				ConfigEntry<AudienceMask> entry = _config.Bind(
					section,
					key,
					value,
					BuildDescription(slot));

				entry.SettingChanged += OnSlotSettingChanged;
				SlotSettings.Add(new SlotSetting(slot, entry));
				ApplySetting(slot, entry.Value);
			}
		}

		private static ConfigDescription BuildDescription(EquipmentSlot slot)
		{
			var o = L10n.Current;
			string slotName = L10n.SlotLabel(slot, EnglishSlotName(slot));
			string group = SlotGroupLabel();
			string description = L10n.Format(
				L10n.Text(o.SlotDescriptionFormat,
					"Audiences the {0} model is hidden from. Tick an audience to hide the model " +
					"for it; tick both to hide it everywhere. Default value: Player, AI (hidden " +
					"for everyone). Teammate is kept from earlier versions but has no effect in " +
					"this version."),
				slotName);

			return new ConfigDescription(
				description,
				null,
				ConfigTags.Build(slotName, group, description, OrderOf(slot), false));
		}

		private static ConfigDescription BuildSafetyNetDescription()
		{
			var o = L10n.Current;
			string group = L10n.Text(o.GroupDiagnostics, "Diagnostics");
			string label = L10n.Text(o.LabelSafetyNet, "Safety net interval (ms)");
			string description = L10n.Text(o.DescSafetyNet,
				"Interval in milliseconds of the hidden-renderer safety net: re-forcing the " +
				"already captured renderers of hidden views without any resolution or " +
				"hierarchy walk, covering re-enables that happen outside the model " +
				"lifecycle events (LOD swaps, animation control). 0 disables it.");

			return new ConfigDescription(
				description,
				new AcceptableValueList<int>(2000, 5000, 10000, 0),
				ConfigTags.Build(label, group, description, 0, false));
		}

		/// <summary>
		/// Resolve the initial value for a slot: the current localized entry, then the legacy
		/// flat section, then the boolean entries of any previously shipped layout or language,
		/// then the hidden-by-default mask.
		/// </summary>
		private static AudienceMask ResolveValue(
			string section, string key, EquipmentSlot slot, string englishName)
		{
			string raw;
			AudienceMask parsed;

			if (TryGetFileValue(section, key, out raw) && TryParseMask(raw, out parsed)) return parsed;

			string slotId = ((int)slot).ToString();

			// Legacy flat section: "<Audience> <English slot name>" = bool.
			AudienceMask legacy = LegacyMask(
				audience => LegacySection,
				audience => audience + " " + englishName);

			foreach (LanguageOptions options in L10n.GetAllLanguageOptions())
		{
				LanguageOptions captured = options;

				// Previously shipped layout: one section per audience, keyed by localized names.
				legacy |= LegacyMask(
					audience => AudienceNameOf(captured, audience),
					audience => SlotNameOf(captured, slotId, EnglishSlotName(slot)));

				// The current layout under another language, written by an earlier run.
				string otherSection = SlotGroupNameOf(captured);
				string otherKey = SlotNameOf(captured, slotId, englishName);
				if (otherSection == section && otherKey == key) continue;

				if (TryGetFileValue(otherSection, otherKey, out raw) && TryParseMask(raw, out parsed))
				{
					return parsed;
				}
			}

			return legacy != 0 ? legacy : DefaultMask;
		}

		/// <summary>
		/// Compose a mask from the boolean entries of one old-style layout, where every audience
		/// had its own section and every slot its own key.
		/// </summary>
		private static AudienceMask LegacyMask(
			Func<Audience, string> sectionName, Func<Audience, string> keyName)
		{
			AudienceMask mask = 0;

			foreach (Audience audience in AllAudiences)
			{
				bool hidden;
				if (TryGetLegacyBool(sectionName(audience), keyName(audience), out hidden) && hidden)
				{
					mask |= BitOf(audience);
				}
			}

			return mask;
		}

		private static bool TryGetLegacyBool(string section, string key, out bool hidden)
		{
			hidden = false;
			string raw;
			return TryGetFileValue(section, key, out raw) && bool.TryParse(raw, out hidden);
		}

		/// <summary>
		/// Parse a mask out of a raw config value. Values written by older versions are plain
		/// booleans, which map onto "hidden for everyone" / "hidden for nobody".
		/// </summary>
		private static bool TryParseMask(string raw, out AudienceMask mask)
		{
			mask = 0;
			if (string.IsNullOrEmpty(raw)) return false;

			raw = raw.Trim();
			if (raw.Length == 0) return false;

			try
			{
				mask = (AudienceMask)Enum.Parse(typeof(AudienceMask), raw, true);
				return true;
			}
			catch { }

			bool hidden;
			if (bool.TryParse(raw, out hidden))
			{
				mask = hidden ? DefaultMask : 0;
				return true;
			}

			return false;
		}

		private static bool TryGetFileValue(string section, string key, out string value)
		{
			value = null;
			return _fileValues != null && _fileValues.TryGetValue(section + "\n" + key, out value);
		}

		/// <summary>Stable ASCII section/key names of the slot entries (language independent).</summary>
		private static string SectionForConfig()
		{
			return SlotConfigSection;
		}

		/// <summary>Localized category label shown on the settings page.</summary>
		internal static string SlotGroupLabel()
		{
			return L10n.Text(L10n.Current.ConfigSlotGroup, SlotConfigSection);
		}

		private static string SlotGroupNameOf(LanguageOptions options)
		{
			if (options != null && !string.IsNullOrEmpty(options.ConfigSlotGroup))
			{
				return options.ConfigSlotGroup.Trim();
			}
			return "Equipment Slot";
		}

		private static string AudienceNameOf(LanguageOptions options, Audience audience)
		{
			if (options != null)
			{
				string name = null;
				switch (audience)
				{
					case Audience.Player: name = options.AudiencePlayer; break;
					case Audience.AI: name = options.AudienceAI; break;
					case Audience.Teammate: name = options.AudienceTeammate; break;
				}
				if (!string.IsNullOrEmpty(name)) return name.Trim();
			}
			return audience.ToString();
		}

		private static string SlotNameOf(LanguageOptions options, string slotId, string englishFallback)
		{
			if (options != null && options.Slots != null)
			{
				string name;
				if (options.Slots.TryGetValue(slotId, out name) && !string.IsNullOrEmpty(name))
				{
					return name.Trim();
				}
			}
			return englishFallback;
		}

		internal static string EnglishSlotName(EquipmentSlot slot)
		{
			for (int i = 0; i < ConfigSlots.Length; i++)
			{
				if (ConfigSlots[i].Key == slot) return ConfigSlots[i].Value;
			}
			return slot.ToString();
		}

		private static int OrderOf(EquipmentSlot slot)
		{
			for (int i = 0; i < ConfigSlots.Length; i++)
			{
				if (ConfigSlots[i].Key == slot) return i * 10;
			}
			return 0;
		}

		/// <summary>
		/// Read the raw config file so values from the legacy layout or from another language can
		/// be migrated. Unbound entries are not reachable through the ConfigFile API.
		/// </summary>
		private static Dictionary<string, string> ReadFileValues(ConfigFile config)
		{
			var values = new Dictionary<string, string>(StringComparer.Ordinal);
			try
			{
				string path = config.ConfigFilePath;
				if (string.IsNullOrEmpty(path) || !File.Exists(path)) return values;

				string section = string.Empty;
				foreach (string rawLine in File.ReadAllLines(path))
				{
					string line = rawLine.Trim();
					if (line.Length == 0 || line.StartsWith("#") || line.StartsWith(";")) continue;

					if (line.StartsWith("[") && line.EndsWith("]"))
					{
						section = line.Substring(1, line.Length - 2).Trim();
						continue;
					}

					int separator = line.IndexOf('=');
					if (separator <= 0) continue;

					string key = line.Substring(0, separator).Trim();
					string raw = line.Substring(separator + 1).Trim();
					if (key.Length == 0 || raw.Length == 0) continue;

					values[section + "\n" + key] = raw;
				}
			}
			catch { }
			return values;
		}

		/// <summary>
		/// Remove slot entries left over from other languages, from the old per-audience layout or
		/// from the legacy flat section, so the config file only keeps the single category of the
		/// current language while the values have already been migrated.
		/// </summary>
		private static void PruneForeignSections()
		{
			try
			{
				string keep = SectionForConfig();
				var stale = new List<ConfigDefinition>();

				foreach (ConfigDefinition definition in _config.Keys)
				{
					if (IsSlotEntry(definition) && definition.Section != keep)
					{
						stale.Add(definition);
					}
				}

				bool changed = stale.Count > 0;
				foreach (ConfigDefinition definition in stale)
				{
					_config.Remove(definition);
				}

				changed |= ClearOrphanedEntries(_config);
				if (changed) _config.Save();
			}
			catch { }
		}

		/// <summary>
		/// True for every definition that belongs to a slot visibility layout: the single group of
		/// any shipped language, the old per-audience groups of any language, and the legacy flat
		/// section.
		/// </summary>
		private static bool IsSlotEntry(ConfigDefinition definition)
		{
			if (definition.Section == LegacySection) return true;

			foreach (LanguageOptions options in L10n.GetAllLanguageOptions())
			{
				bool slotKey = false;
				for (int i = 0; i < ConfigSlots.Length; i++)
				{
					string key = SlotNameOf(options, ((int)ConfigSlots[i].Key).ToString(),
						ConfigSlots[i].Value);
					if (definition.Key == key) { slotKey = true; break; }
				}
				if (!slotKey) continue;

				if (definition.Section == SlotGroupNameOf(options)) return true;

				foreach (Audience audience in AllAudiences)
				{
					if (definition.Section == AudienceNameOf(options, audience)) return true;
				}
			}
			return false;
		}

		/// <summary>
		/// Clear entries that are on disk but not bound, so a migrated config file does not keep
		/// duplicated legacy or foreign-language sections.
		/// </summary>
		private static bool ClearOrphanedEntries(ConfigFile config)
		{
			try
			{
				PropertyInfo property = typeof(ConfigFile).GetProperty("OrphanedEntries",
					BindingFlags.NonPublic | BindingFlags.Instance);
				if (property == null) return false;

				var dict = property.GetValue(config) as System.Collections.IDictionary;
				if (dict == null || dict.Count == 0) return false;

				dict.Clear();
				return true;
			}
			catch { return false; }
		}

		private static void LogConfigSummary()
		{
			EquipManagerPlugin.Log?.LogInfo("[Config] file: " +
				(_config != null ? _config.ConfigFilePath : "(none)") +
				", section=" + SectionForConfig() +
				", label=" + SlotGroupLabel() +
				", entries=" + SlotSettings.Count);
		}

		private static string DescribeMask(AudienceMask mask)
		{
			AudienceMask active = ActiveMask(mask);
			if (active == 0) return "visible for everyone";

			var parts = new List<string>(2);
			foreach (Audience audience in ActiveAudiences)
			{
				if ((active & BitOf(audience)) != 0) parts.Add(audience.ToString());
			}
			return "hidden for " + string.Join("/", parts.ToArray());
		}

		private static void WarnConfigOnce(string message)
		{
			if (_warnedConfig) return;
			_warnedConfig = true;
			EquipManagerPlugin.Log?.LogWarning("[Config] " + message);
		}

		private static void OnSlotSettingChanged(object sender, EventArgs args)
		{
			if (_settingFromCode) return;

			ConfigEntry<AudienceMask> entry = sender as ConfigEntry<AudienceMask>;
			if (entry == null) return;

			SlotSetting setting = null;
			foreach (SlotSetting candidate in SlotSettings)
			{
				if (ReferenceEquals(candidate.Entry, entry)) { setting = candidate; break; }
			}
			if (setting == null) return;

			AudienceMask previous = HiddenMask(setting.Slot);
			ApplySetting(setting.Slot, entry.Value);

			// A change of the stored Teammate bit alone has no runtime effect this version:
			// the value is kept, but nothing is refreshed and nothing is logged.
			if (ActiveMask(previous) == ActiveMask(entry.Value))
			{
				// Persist the value (the config entry does that itself) and stop here.
				return;
			}

			RefreshAll();
			LogState(setting.Slot, entry.Value);
		}

		private static void ApplySetting(EquipmentSlot slot, AudienceMask mask)
		{
			Hidden[slot] = mask;
		}

		private static ConfigEntry<AudienceMask> FindEntry(EquipmentSlot slot)
		{
			foreach (SlotSetting setting in SlotSettings)
			{
				if (setting.Slot == slot) return setting.Entry;
			}
			return null;
		}

		private static void LogState(EquipmentSlot slot, AudienceMask mask)
		{
			EquipManagerPlugin.Log?.LogInfo(
				"[" + SectionForConfig() + "] " + slot + ": " + DescribeMask(mask));
		}

		/// <summary>
		/// Re-resolve every tracked view. Called only by events: a configuration toggle, the
		/// player registration, the master switch. Marks all views dirty first, because a clean
		/// view would otherwise return its cached audience.
		/// </summary>
		internal static void RefreshAll()
		{
			if (!Active) return;
			if (Views.Count == 0) return;

			foreach (PlayerBody.SlotView view in Views)
			{
				Dirty.Add(view);
				Refresh(view);
			}
		}

		/// <summary>
		/// Turn the display features off at runtime: restore every hidden renderer and clear
		/// the effect state. Tracking and the ownership bookkeeping stay alive, so a later
		/// re-enable re-applies the current configuration with a single RefreshAll.
		/// </summary>
		internal static void DisableAll()
		{
			foreach (PlayerBody.SlotView slotView in Views)
			{
				Visibility.Restore(slotView);
			}
			Visibility.Saved.Clear();
			Resolved.Clear();
			Dirty.Clear();
			PendingModels.Clear();
		}

		internal static void Reset()
		{
			foreach (PlayerBody.SlotView slotView in Visibility.Views)
			{
				Visibility.Restore(slotView);
			}
			Visibility.Views.Clear();
			Visibility.Saved.Clear();
			Unknown.Clear();
			Resolved.Clear();
			Dirty.Clear();
			TargetKeys.Clear();
			PendingModels.Clear();
			_settled.Clear();
			_targetLogs = 0;
			Owners.Reset();
		}

		/// <summary>Slot -> audiences the model is hidden from. Mirrors the bound entries.</summary>
		private static readonly Dictionary<EquipmentSlot, AudienceMask> Hidden =
			new Dictionary<EquipmentSlot, AudienceMask>();

		/// <summary>Default of a slot without a stored value: hidden for every active audience.</summary>
		private const AudienceMask DefaultMask = AudienceMask.Player | AudienceMask.AI;

		internal static readonly HashSet<EquipmentSlot> Slots = new HashSet<EquipmentSlot>
		{
			(EquipmentSlot)12, (EquipmentSlot)11, (EquipmentSlot)14,
			(EquipmentSlot)6,  (EquipmentSlot)7,  (EquipmentSlot)10,
			(EquipmentSlot)9,  (EquipmentSlot)4
		};

private static readonly HashSet<PlayerBody.SlotView> Views = new HashSet<PlayerBody.SlotView>();
private static readonly HashSet<PlayerBody.SlotView> Unknown = new HashSet<PlayerBody.SlotView>();

/// <summary>Views that must be fully re-resolved on their next Refresh.</summary>
private static readonly HashSet<PlayerBody.SlotView> Dirty = new HashSet<PlayerBody.SlotView>();

/// <summary>Last resolved audience per view; the fast path of Refresh reads this.</summary>
private static readonly Dictionary<PlayerBody.SlotView, Audience> Resolved =
	new Dictionary<PlayerBody.SlotView, Audience>();

private static readonly Dictionary<PlayerBody.SlotView, Dictionary<Renderer, bool>> Saved =
	new Dictionary<PlayerBody.SlotView, Dictionary<Renderer, bool>>();

/// <summary>
/// Views whose slot model was still loading when they were hidden, with the tick deadline
/// after which the per-frame watch gives up and falls back to the throttled reconcile.
/// </summary>
private static readonly Dictionary<PlayerBody.SlotView, int> PendingModels =
	new Dictionary<PlayerBody.SlotView, int>();

/// <summary>Reusable scratch list of ReconcilePendingModels; avoids a per-frame allocation.</summary>
private static readonly List<PlayerBody.SlotView> _settled = new List<PlayerBody.SlotView>();

		private const string LegacySection = "Slot Visibility";

		/// <summary>Canonical config section of the slot entries; never renamed by language.</summary>
		private const string SlotConfigSection = "Equipment Slot";

		/// <summary>Every audience a stored mask may carry; Teammate is kept for migration only.</summary>
		private static readonly Audience[] AllAudiences =
		{
			Audience.Player, Audience.AI, Audience.Teammate
		};

		/// <summary>Audiences that take effect this version.</summary>
		private static readonly Audience[] ActiveAudiences =
		{
			Audience.Player, Audience.AI
		};

		// English display names used in descriptions and as a stable fallback. The actual
		// config keys come from the localized slot names.
		private static readonly KeyValuePair<EquipmentSlot, string>[] ConfigSlots =
		{
			new KeyValuePair<EquipmentSlot, string>((EquipmentSlot)11, "Headwear"),
			new KeyValuePair<EquipmentSlot, string>((EquipmentSlot)12, "Earpiece"),
			new KeyValuePair<EquipmentSlot, string>((EquipmentSlot)10, "Face Cover"),
			new KeyValuePair<EquipmentSlot, string>((EquipmentSlot)9,  "Eyewear"),
			new KeyValuePair<EquipmentSlot, string>((EquipmentSlot)7,  "Armor Vest"),
			new KeyValuePair<EquipmentSlot, string>((EquipmentSlot)6,  "Tactical Vest"),
			new KeyValuePair<EquipmentSlot, string>((EquipmentSlot)4,  "Backpack"),
			new KeyValuePair<EquipmentSlot, string>((EquipmentSlot)14, "Armband"),
		};

		private static readonly List<SlotSetting> SlotSettings = new List<SlotSetting>();

		private static ConfigFile _config;
		private static ConfigEntry<int> _safetyNetEntry;
		private static Dictionary<string, string> _fileValues;
		private static bool _settingFromCode;
		private static bool _warnedConfig;

		private const int MaxTargetLogs = 80;

		/// <summary>How long a hidden view is watched per frame while its model loads.</summary>
		private const int PendingModelTimeoutMs = 5000;

		/// <summary>Interval of the hidden-renderer safety net; 0 disables it.</summary>
		private static int SafetyNetIntervalMs = 10000;
		private static int _lastSafetyNetTick;

		private static int _targetLogs;
		private static readonly HashSet<string> TargetKeys = new HashSet<string>(StringComparer.Ordinal);

		private sealed class SlotSetting
		{
			internal readonly EquipmentSlot Slot;
			internal readonly ConfigEntry<AudienceMask> Entry;

			internal SlotSetting(EquipmentSlot slot, ConfigEntry<AudienceMask> entry)
			{
				Slot = slot;
				Entry = entry;
			}
		}
	}
}