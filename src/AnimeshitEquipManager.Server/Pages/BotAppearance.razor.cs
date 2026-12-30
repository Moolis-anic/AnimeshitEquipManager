using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;

namespace AnimeshitEquipManager.Server.Pages
{
	/// <summary>
	/// Web control panel for the bot appearance module. Boss + followers share one card;
	/// each card picks vanilla / random / a preset name. Edits live in a draft until Save.
	/// Random picks exclude presets fixed on any card (shown in the picker).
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
		private List<string> _unassigned = new List<string>();
		private string _gf2Folder = string.Empty;
		private string _query = string.Empty;
		private string _filter = "all";
		private string _pickerCardId;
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
			_unassigned = _snapshot.Unassigned;
			_gf2Folder = _snapshot.Gf2Folder ?? string.Empty;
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
			return selection.IndexOf(q, StringComparison.OrdinalIgnoreCase) >= 0;
		}

		private IEnumerable<CardView> VisibleCards()
		{
			if (_snapshot == null) return new List<CardView>();
			return _snapshot.Cards.Where(MatchesFilter);
		}

		private string SelectionLabel(string selection)
		{
			if (selection == "vanilla") return "原版 Vanilla";
			if (selection == "random") return "随机 Random (" + RandomPoolForDraft().Count + "/" + _presets.Count + ")";
			return selection;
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

		private string IconUrl(string presetName, string kind)
		{
			return "/animeshit/equipmanager/icon/" + Uri.EscapeDataString(presetName ?? string.Empty) + "/" + kind;
		}

		// ---------------- card picker ----------------

		private void OpenPicker(string cardId)
		{
			_pickerCardId = cardId;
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

		/// <summary>Card (other than currentCardId) whose draft fixes this preset, if any.</summary>
		private BotCard FixedCardFor(string presetName, string currentCardId)
		{
			if (_snapshot == null) return null;
			foreach (CardView view in _snapshot.Cards)
			{
				if (view.Card.Id == currentCardId) continue;
				string value = DraftValue(view.Card.Id);
				if (value == "vanilla" || value == "random") continue;
				if (string.Equals(value, presetName, StringComparison.OrdinalIgnoreCase)) return view.Card;
			}
			return null;
		}

		/// <summary>Preset names a random card would draw from given the current draft.</summary>
		private List<string> RandomPoolForDraft()
		{
			var fixedNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
			foreach (string value in _draft.Values)
			{
				if (string.IsNullOrEmpty(value) || value == "vanilla" || value == "random") continue;
				fixedNames.Add(value);
			}
			var pool = new List<string>();
			foreach (BotPreset preset in _presets)
			{
				if (!fixedNames.Contains(preset.Name)) pool.Add(preset.Name);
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
