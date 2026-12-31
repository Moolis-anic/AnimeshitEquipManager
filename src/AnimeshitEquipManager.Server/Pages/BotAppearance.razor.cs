using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;

namespace AnimeshitEquipManager.Server.Pages
{
	/// <summary>
	/// Web control panel for the bot appearance module. Boss + followers share one card;
	/// each card picks vanilla / random / a preset key from any installed pack (GF2 Skin
	/// Pack, Animeshit). Edits live in a draft until Save. Random picks exclude presets
	/// fixed on any card.
	/// </summary>
	public partial class BotAppearance : ComponentBase
	{
		private static readonly List<KeyValuePair<string, string>> Filters = new List<KeyValuePair<string, string>>
		{
			new KeyValuePair<string, string>("all", "全部 All"),
			new KeyValuePair<string, string>("boss", "Boss"),
			new KeyValuePair<string, string>("squad", "小队 Squad"),
			new KeyValuePair<string, string>("pmc", "PMC"),
			new KeyValuePair<string, string>("scav", "Scav"),
			new KeyValuePair<string, string>("special", "特殊 Special"),
		};

		private AppearanceSnapshot _snapshot;
		private bool _enabled;
		private Dictionary<string, string> _draft = new Dictionary<string, string>(StringComparer.Ordinal);
		private List<BotPreset> _presets = new List<BotPreset>();
		private Dictionary<string, BotPreset> _presetByKey = new Dictionary<string, BotPreset>(StringComparer.OrdinalIgnoreCase);
		private List<PresetSourceInfo> _sources = new List<PresetSourceInfo>();
		private List<string> _unassigned = new List<string>();
		private string _query = string.Empty;
		private string _filter = "all";
		private string _pickerCardId;
		private string _pickerSource = "all";
		private string _message;
		private bool _messageIsError;

		protected override void OnInitialized()
		{
			LoadFromStore();
		}

		private void LoadFromStore()
		{
			_snapshot = BotAppearanceStore.GetSnapshot();
			_enabled = _snapshot.Enabled;
			_presets = _snapshot.Presets;
			_sources = _snapshot.Sources;
			_unassigned = _snapshot.Unassigned;
			_presetByKey = new Dictionary<string, BotPreset>(StringComparer.OrdinalIgnoreCase);
			foreach (BotPreset preset in _presets) _presetByKey[preset.Key] = preset;
			_draft = new Dictionary<string, string>(StringComparer.Ordinal);
			foreach (CardView view in _snapshot.Cards) _draft[view.Card.Id] = view.Selection;
		}

		private int CardRoleCount()
		{
			if (_snapshot == null) return 0;
			int count = 0;
			foreach (CardView view in _snapshot.Cards) count += view.Card.Roles.Length;
			return count;
		}

		private string SourceSummary()
		{
			var parts = new List<string>();
			foreach (PresetSourceInfo source in _sources)
			{
				if (!source.Present) continue;
				parts.Add(source.Label + " (" + source.Count + ")");
			}
			if (parts.Count == 0) return "未找到预设包 · no preset pack";
			return string.Join(" · ", parts);
		}

		private int _dirtyCount
		{
			get
			{
				if (_snapshot == null) return 0;
				int count = 0;
				foreach (CardView view in _snapshot.Cards)
				{
					if (!string.Equals(DraftValue(view.Card.Id), view.Selection, StringComparison.Ordinal)) count++;
				}
				return count;
			}
		}

		private string DraftValue(string cardId)
		{
			string value;
			return _draft.TryGetValue(cardId, out value) && !string.IsNullOrEmpty(value) ? value : "vanilla";
		}

		private void OnQueryInput(ChangeEventArgs args)
		{
			_query = args.Value == null ? string.Empty : args.Value.ToString();
		}

		private void SetFilter(string key)
		{
			_filter = key;
		}

		private bool MatchesFilter(CardView view)
		{
			if (_filter != "all" && view.Card.Badge != _filter) return false;
			if (string.IsNullOrWhiteSpace(_query)) return true;
			string q = _query.Trim();
			if (view.Card.NameZh.IndexOf(q, StringComparison.OrdinalIgnoreCase) >= 0) return true;
			if (view.Card.NameEn.IndexOf(q, StringComparison.OrdinalIgnoreCase) >= 0) return true;
			if (view.Card.Id.IndexOf(q, StringComparison.OrdinalIgnoreCase) >= 0) return true;
			foreach (string role in view.Card.Roles)
			{
				if (role.IndexOf(q, StringComparison.OrdinalIgnoreCase) >= 0) return true;
			}
			string selection = DraftValue(view.Card.Id);
			if (selection.IndexOf(q, StringComparison.OrdinalIgnoreCase) >= 0) return true;
			BotPreset preset = PresetForKey(selection);
			if (preset != null && preset.SourceName != null &&
				preset.SourceName.IndexOf(q, StringComparison.OrdinalIgnoreCase) >= 0) return true;
			return false;
		}

		private IEnumerable<CardView> VisibleCards()
		{
			if (_snapshot == null) return new List<CardView>();
			return _snapshot.Cards.Where(MatchesFilter);
		}

		private BotPreset PresetForKey(string key)
		{
			if (string.IsNullOrEmpty(key) || key == "vanilla" || key == "random") return null;
			BotPreset preset;
			return _presetByKey.TryGetValue(key, out preset) ? preset : null;
		}

		private string SelectionLabel(string selection)
		{
			if (selection == "vanilla") return "原版 Vanilla";
			if (selection == "random") return "随机 Random (" + RandomPoolForDraft().Count + "/" + _presets.Count + ")";
			BotPreset preset = PresetForKey(selection);
			if (preset == null) return selection;
			return preset.Name + " · " + SourceShort(preset.Source);
		}

		private static string SourceShort(string source)
		{
			return source == PresetPackLoader.Animeshit ? "Animeshit" : "GF2";
		}

		private static string BadgeText(string badge)
		{
			switch (badge)
			{
				case "boss": return "Boss";
				case "squad": return "小队 Squad";
				case "pmc": return "PMC";
				case "scav": return "Scav";
				default: return "特殊 Special";
			}
		}

		private string IconUrl(BotPreset preset, string kind)
		{
			if (preset == null) return string.Empty;
			return "/animeshit/equipmanager/icon/" + Uri.EscapeDataString(preset.Source) + "/" +
				Uri.EscapeDataString(preset.Slug) + "/" + kind;
		}

		private static string Monogram(string name)
		{
			if (string.IsNullOrEmpty(name)) return "?";
			foreach (char c in name.Trim())
			{
				if (char.IsLetterOrDigit(c)) return char.ToUpperInvariant(c).ToString();
			}
			return "?";
		}

		private string PreviewClass(BotPreset preset)
		{
			if (preset == null || preset.HasIcon) return "aem-preview-art";
			return "aem-preview-art aem-placeholder aem-src-" + preset.Source;
		}

		private string TileArtClass(BotPreset preset)
		{
			if (preset == null || preset.HasIcon) return "aem-tile-art";
			return "aem-tile-art aem-placeholder aem-src-" + preset.Source;
		}

		// ---------------- card picker ----------------

		private void OpenPicker(string cardId)
		{
			_pickerCardId = cardId;
			_pickerSource = "all";
		}

		private void ClosePicker()
		{
			_pickerCardId = null;
		}

		private bool CurrentPick(string value)
		{
			return _pickerCardId != null && string.Equals(DraftValue(_pickerCardId), value, StringComparison.Ordinal);
		}

		private void Pick(string value)
		{
			if (_pickerCardId == null) return;
			_draft[_pickerCardId] = value;
			_pickerCardId = null;
			_message = null;
		}

		private bool HasMultipleSources()
		{
			int present = 0;
			foreach (PresetSourceInfo source in _sources)
			{
				if (source.Present && SourcePresetCount(source.Id) > 0) present++;
			}
			return present > 1;
		}

		private int SourcePresetCount(string sourceId)
		{
			int count = 0;
			foreach (BotPreset preset in _presets)
			{
				if (preset.Source == sourceId) count++;
			}
			return count;
		}

		private List<PresetSourceInfo> VisiblePickerSources()
		{
			var list = new List<PresetSourceInfo>();
			foreach (PresetSourceInfo source in _sources)
			{
				if (!source.Present || SourcePresetCount(source.Id) == 0) continue;
				if (_pickerSource != "all" && _pickerSource != source.Id) continue;
				list.Add(source);
			}
			return list;
		}

		private IEnumerable<BotPreset> PresetsForSource(string sourceId)
		{
			return _presets.Where(p => p.Source == sourceId);
		}

		private void SetPickerSource(string sourceId)
		{
			_pickerSource = sourceId;
		}

		/// <summary>Card (other than currentCardId) whose draft fixes this preset key, if any.</summary>
		private BotCard FixedCardFor(string presetKey, string currentCardId)
		{
			if (_snapshot == null) return null;
			foreach (CardView view in _snapshot.Cards)
			{
				if (view.Card.Id == currentCardId) continue;
				string value = DraftValue(view.Card.Id);
				if (value == "vanilla" || value == "random") continue;
				if (string.Equals(value, presetKey, StringComparison.OrdinalIgnoreCase)) return view.Card;
			}
			return null;
		}

		/// <summary>Preset keys a random card would draw from given the current draft.</summary>
		private List<string> RandomPoolForDraft()
		{
			var fixedKeys = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
			foreach (string value in _draft.Values)
			{
				if (string.IsNullOrEmpty(value) || value == "vanilla" || value == "random") continue;
				fixedKeys.Add(value);
			}
			var pool = new List<string>();
			foreach (BotPreset preset in _presets)
			{
				if (!fixedKeys.Contains(preset.Key)) pool.Add(preset.Key);
			}
			return pool;
		}

		// ---------------- actions ----------------

		private void Save()
		{
			string error;
			bool ok = BotAppearanceStore.SaveCards(_draft, out error);
			if (!ok)
			{
				_message = "保存失败 / Save failed: " + (error ?? "unknown error");
				_messageIsError = true;
				return;
			}
			LoadFromStore();
			_message = "已保存，下一只生成的 bot 生效 · Saved, applies to the next generated bot";
			_messageIsError = false;
		}

		private void Discard()
		{
			LoadFromStore();
			_pickerCardId = null;
			_message = "已放弃未保存的更改 · Discarded";
			_messageIsError = false;
		}

		private void OnEnabledChanged(ChangeEventArgs args)
		{
			bool next = args.Value is bool && (bool)args.Value;
			string error;
			bool ok = BotAppearanceStore.SetEnabled(next, out error);
			_enabled = ok ? next : !next;
			if (!ok)
			{
				_message = "开关保存失败 / Toggle failed: " + (error ?? "unknown error");
				_messageIsError = true;
			}
			else
			{
				_message = next ? "Bot 外观已启用 · Module enabled" : "Bot 外观已关闭 · Module disabled";
				_messageIsError = false;
			}
		}
	}
}
