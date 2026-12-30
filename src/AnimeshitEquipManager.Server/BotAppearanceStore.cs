using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;
using SPTarkov.Common.Models.Logging;
using SPTarkov.Server.Core.Models.Common;
using SPTarkov.Server.Core.Models.Eft.Common.Tables;
using SPTarkov.Server.Core.Models.Spt.Bots;

namespace AnimeshitEquipManager.Server
{
	/// <summary>Immutable view of one card for the web page / routes.</summary>
	internal sealed class CardView
	{
		internal BotCard Card;
		internal string Selection;
	}

	/// <summary>Snapshot consumed by the Razor page and the GET route.</summary>
	internal sealed class AppearanceSnapshot
	{
		internal bool Enabled;
		internal string Gf2Folder;
		internal List<BotPreset> Presets = new List<BotPreset>();
		internal List<CardView> Cards = new List<CardView>();
		internal List<string> Unassigned = new List<string>();
		internal List<string> RandomPool = new List<string>();
		internal List<string> FixedPresets = new List<string>();
	}

	/// <summary>
	/// Shared state of the bot appearance module: the loaded preset catalog, the persisted
	/// card scheme, the per-bot application called from the GenerateBot postfix, and the
	/// helpers used by the web panel and routes.
	/// </summary>
	internal static class BotAppearanceStore
	{
		private static readonly object Gate = new object();
		private static readonly JsonSerializerOptions WriteOptions = new JsonSerializerOptions
		{
			WriteIndented = true,
			DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
		};

		private static ISptLogger<BotAppearanceLoader> _log;
		private static string _modFolder;
		private static string _configPath;
		private static string _gf2Folder;
		private static BotAppearanceConfig _config = new BotAppearanceConfig();
		private static readonly List<BotPreset> Presets = new List<BotPreset>();
		private static readonly Dictionary<string, BotPreset> PresetsByName =
			new Dictionary<string, BotPreset>(StringComparer.OrdinalIgnoreCase);
		private static readonly HashSet<string> LoggedSelections = new HashSet<string>(StringComparer.Ordinal);
		private static readonly List<string> UnassignedRoles = new List<string>();
		private const int MaxSelectionLogs = 64;

		internal static string Gf2Folder
		{
			get { lock (Gate) return _gf2Folder; }
		}

		internal static string ConfigPath
		{
			get { lock (Gate) return _configPath; }
		}

		internal static void Initialize(
			ISptLogger<BotAppearanceLoader> log,
			string modFolder,
			string gf2Folder,
			Gf2LoadResult loaded)
		{
			lock (Gate)
			{
				_log = log;
				_modFolder = modFolder;
				_gf2Folder = gf2Folder;
				Presets.Clear();
				PresetsByName.Clear();
				Presets.AddRange(loaded.Presets);
				foreach (BotPreset preset in Presets)
				{
					if (string.IsNullOrEmpty(preset.Source)) preset.Source = "gf2";
					PresetsByName[preset.Name] = preset;
				}

				UnassignedRoles.Clear();
				List<string> allTypes = BotTypeCatalog.ReadAllTypes(modFolder, out _);
				HashSet<string> cardRoles = BotCards.AllRoleSet();
				foreach (string type in allTypes)
				{
					if (!cardRoles.Contains(type)) UnassignedRoles.Add(type);
				}

				_configPath = System.IO.Path.Combine(modFolder, "config.json");
				_config = LoadConfig(_configPath, log);
				Sanitize(_config);
			}
		}

		// ---------------- config file ----------------

		private static BotAppearanceConfig LoadConfig(string path, ISptLogger<BotAppearanceLoader> log)
		{
			BotAppearanceConfig parsed = null;
			bool migrated = false;
			try
			{
				if (File.Exists(path))
				{
					string json = File.ReadAllText(path);
					using (JsonDocument doc = JsonDocument.Parse(json))
					{
						// 2.0.2-alpha layout: "categories" instead of "cards".
						JsonElement cardsElement, categoriesElement;
						bool hasCards = doc.RootElement.TryGetProperty("cards", out cardsElement) &&
							cardsElement.ValueKind == JsonValueKind.Object;
						bool hasCategories = doc.RootElement.TryGetProperty("categories", out categoriesElement) &&
							categoriesElement.ValueKind == JsonValueKind.Object;
						if (!hasCards && hasCategories)
						{
							parsed = MigrateFromCategories(doc.RootElement, categoriesElement);
							migrated = true;
						}
					}
					if (!migrated) parsed = JsonSerializer.Deserialize<BotAppearanceConfig>(json);
				}
			}
			catch (Exception ex)
			{
				log?.Warning("[Bot Appearance] config.json could not be parsed, using defaults: " + ex.Message);
				parsed = null;
			}

			if (parsed == null) parsed = new BotAppearanceConfig();
			if (migrated)
			{
				try
				{
					SaveConfig(path, parsed);
					log?.Info("[Bot Appearance] migrated old category scheme to per-card scheme: " +
						DescribeCards(parsed.Cards));
				}
				catch (Exception ex)
				{
					log?.Warning("[Bot Appearance] migrated config could not be saved: " + ex.Message);
				}
			}
			else if (!File.Exists(path))
			{
				try { SaveConfig(path, parsed); }
				catch (Exception ex) { log?.Warning("[Bot Appearance] config.json could not be written: " + ex.Message); }
			}
			return parsed;
		}

		/// <summary>
		/// Old 6-category layout -> card layout: boss wins, follower is the fallback for cards
		/// with followers, pmc -> usec + bear, scav -> scav card, raider/other dropped.
		/// </summary>
		private static BotAppearanceConfig MigrateFromCategories(JsonElement root, JsonElement categoriesElement)
		{
			Func<string, string> read = key =>
			{
				JsonElement value;
				if (categoriesElement.TryGetProperty(key, out value) && value.ValueKind == JsonValueKind.String)
				{
					string text = value.GetString();
					if (!string.IsNullOrEmpty(text)) return text;
				}
				return "vanilla";
			};

			string oldBoss = read("boss");
			string oldFollower = read("follower");
			string oldPmc = read("pmc");
			string oldScav = read("scav");

			var config = new BotAppearanceConfig();
			config.Cards = new Dictionary<string, string>(StringComparer.Ordinal);
			foreach (BotCard card in BotCards.All)
			{
				string value = "vanilla";
				bool hasBossRole = card.Roles.Any(r => r.StartsWith("boss", StringComparison.Ordinal));
				bool hasFollowerRole = card.Roles.Any(r => r.StartsWith("follower", StringComparison.Ordinal));
				if (hasBossRole && !string.Equals(oldBoss, "vanilla", StringComparison.OrdinalIgnoreCase)) value = oldBoss;
				else if (hasFollowerRole && !string.Equals(oldFollower, "vanilla", StringComparison.OrdinalIgnoreCase)) value = oldFollower;
				else if (card.Id == "scav" && !string.Equals(oldScav, "vanilla", StringComparison.OrdinalIgnoreCase)) value = oldScav;
				else if ((card.Id == "usec" || card.Id == "bear") && !string.Equals(oldPmc, "vanilla", StringComparison.OrdinalIgnoreCase)) value = oldPmc;
				config.Cards[card.Id] = value;
			}

			JsonElement enabledElement;
			if (root.TryGetProperty("enabled", out enabledElement) &&
				(enabledElement.ValueKind == JsonValueKind.True || enabledElement.ValueKind == JsonValueKind.False))
			{
				config.Enabled = enabledElement.GetBoolean();
			}
			JsonElement gf2Element;
			if (root.TryGetProperty("gf2Path", out gf2Element) && gf2Element.ValueKind == JsonValueKind.String)
			{
				config.Gf2Path = gf2Element.GetString();
			}
			return config;
		}

		private static void SaveConfig(string path, BotAppearanceConfig config)
		{
			string dir = System.IO.Path.GetDirectoryName(path);
			if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
			File.WriteAllText(path, JsonSerializer.Serialize(config, WriteOptions));
		}

		/// <summary>Clamps the config to the known card ids and resolvable values.</summary>
		private static void Sanitize(BotAppearanceConfig config)
		{
			if (config.Cards == null) config.Cards = BotAppearanceConfig.CreateDefaultCards();
			var clean = new Dictionary<string, string>(StringComparer.Ordinal);
			foreach (BotCard card in BotCards.All)
			{
				string value;
				if (!config.Cards.TryGetValue(card.Id, out value) || !IsSelectable(value))
				{
					clean[card.Id] = BotAppearanceConfig.Vanilla;
				}
				else
				{
					clean[card.Id] = Canonical(value);
				}
			}
			config.Cards = clean;
		}

		private static bool IsSelectable(string value)
		{
			return Canonical(value) != null;
		}

		/// <summary>Returns "vanilla", "random", the catalog preset name, or null when unknown.</summary>
		private static string Canonical(string value)
		{
			if (string.IsNullOrEmpty(value)) return null;
			string trimmed = value.Trim();
			if (string.Equals(trimmed, BotAppearanceConfig.Vanilla, StringComparison.OrdinalIgnoreCase))
			{
				return BotAppearanceConfig.Vanilla;
			}
			if (string.Equals(trimmed, BotAppearanceConfig.Random, StringComparison.OrdinalIgnoreCase))
			{
				return BotAppearanceConfig.Random;
			}
			BotPreset preset;
			return PresetsByName.TryGetValue(trimmed, out preset) ? preset.Name : null;
		}

		private static string DescribeCards(Dictionary<string, string> cards)
		{
			if (cards == null) return "{}";
			var parts = new List<string>();
			foreach (BotCard card in BotCards.All)
			{
				string value;
				if (cards.TryGetValue(card.Id, out value) && !string.Equals(value, "vanilla", StringComparison.OrdinalIgnoreCase))
				{
					parts.Add(card.Id + "=" + value);
				}
			}
			return parts.Count == 0 ? "(all vanilla)" : string.Join(", ", parts);
		}

		// ---------------- derived views ----------------

		/// <summary>Presets fixed on at least one card. Random picks must exclude them.</summary>
		private static List<string> FixedPresetNamesLocked()
		{
			var list = new List<string>();
			var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
			foreach (BotCard card in BotCards.All)
			{
				string value;
				if (!_config.Cards.TryGetValue(card.Id, out value)) continue;
				string canonical = Canonical(value);
				if (canonical == null || canonical == BotAppearanceConfig.Vanilla || canonical == BotAppearanceConfig.Random) continue;
				if (seen.Add(canonical)) list.Add(canonical);
			}
			return list;
		}

		private static List<BotPreset> RandomPoolLocked()
		{
			List<string> fixedNames = FixedPresetNamesLocked();
			var fixedSet = new HashSet<string>(fixedNames, StringComparer.OrdinalIgnoreCase);
			var pool = new List<BotPreset>();
			foreach (BotPreset preset in Presets)
			{
				if (!fixedSet.Contains(preset.Name)) pool.Add(preset);
			}
			return pool;
		}

		internal static AppearanceSnapshot GetSnapshot()
		{
			lock (Gate)
			{
				var snapshot = new AppearanceSnapshot
				{
					Enabled = _config.Enabled,
					Gf2Folder = _gf2Folder,
					Presets = new List<BotPreset>(Presets),
					Unassigned = new List<string>(UnassignedRoles),
					FixedPresets = FixedPresetNamesLocked(),
				};
				foreach (BotCard card in BotCards.All)
				{
					string value;
					snapshot.Cards.Add(new CardView
					{
						Card = card,
						Selection = _config.Cards.TryGetValue(card.Id, out value) ? Canonical(value) ?? BotAppearanceConfig.Vanilla : BotAppearanceConfig.Vanilla,
					});
				}
				foreach (BotPreset preset in RandomPoolLocked()) snapshot.RandomPool.Add(preset.Name);
				return snapshot;
			}
		}

		internal static List<string> AllPresetNames()
		{
			lock (Gate) return Presets.Select(p => p.Name).ToList();
		}

		// ---------------- mutations (web page + routes) ----------------

		internal static bool SetEnabled(bool enabled, out string error)
		{
			error = null;
			lock (Gate)
			{
				var next = _config;
				if (next.Enabled == enabled) return true;
				next.Enabled = enabled;
				try { SaveConfig(_configPath, next); }
				catch (Exception ex)
				{
					next.Enabled = !enabled;
					error = "config.json could not be saved: " + ex.Message;
					_log?.Error("[Bot Appearance] " + error);
					return false;
				}
				_log?.Info("[Bot Appearance] module " + (enabled ? "enabled" : "disabled"));
				return true;
			}
		}

		/// <summary>Replaces the whole card table (web panel Save).</summary>
		internal static bool SaveCards(Dictionary<string, string> cards, out string error)
		{
			error = null;
			if (cards == null)
			{
				error = "no cards submitted";
				return false;
			}

			lock (Gate)
			{
				var clean = new Dictionary<string, string>(StringComparer.Ordinal);
				foreach (BotCard card in BotCards.All)
				{
					string value;
					if (!cards.TryGetValue(card.Id, out value) || value == null)
					{
						clean[card.Id] = BotAppearanceConfig.Vanilla;
						continue;
					}
					string canonical = Canonical(value);
					if (canonical == null)
					{
						error = "unknown selection for '" + card.Id + "': " + value;
						return false;
					}
					clean[card.Id] = canonical;
				}

				var next = _config.CloneWithCards(clean);
				try { SaveConfig(_configPath, next); }
				catch (Exception ex)
				{
					error = "config.json could not be saved: " + ex.Message;
					_log?.Error("[Bot Appearance] " + error);
					return false;
				}

				_config = next;
				LoggedSelections.Clear();
				LogSchemeLocked("cards updated");
				return true;
			}
		}

		internal static void LogScheme(string what)
		{
			lock (Gate) LogSchemeLocked(what);
		}

		private static BotAppearanceConfig CloneWithCards(this BotAppearanceConfig source, Dictionary<string, string> cards)
		{
			return new BotAppearanceConfig
			{
				Enabled = source.Enabled,
				Gf2Path = source.Gf2Path,
				Cards = cards,
			};
		}

		private static void LogSchemeLocked(string what)
		{
			if (_log == null) return;
			List<string> fixedNames = FixedPresetNamesLocked();
			List<BotPreset> pool = RandomPoolLocked();
			_log.Info("[Bot Appearance] " + what + ": enabled=" + _config.Enabled +
				" cards{" + DescribeCards(_config.Cards) + "}");
			_log.Info("[Bot Appearance] random pool: " + pool.Count + "/" + Presets.Count +
				(fixedNames.Count == 0 ? " (no fixed presets)" : " (excluded fixed: " + string.Join(", ", fixedNames) + ")"));
			if (pool.Count == 0 && Presets.Count > 0)
			{
				_log.Warning("[Bot Appearance] every preset is fixed on a card; random cards fall back to vanilla.");
			}
		}

		// ---------------- icons ----------------

		/// <summary>
		/// Resolves the icon file of a preset for the web panel. kind: outlier "outfit" (topId
		/// icon), "bottom" (bottomId icon), "head" (head id icon, may not exist).
		/// </summary>
		internal static string ResolveIconFile(string presetName, string kind)
		{
			BotPreset preset;
			string folder;
			lock (Gate)
			{
				if (!PresetsByName.TryGetValue(presetName ?? string.Empty, out preset)) return null;
				folder = _gf2Folder;
			}
			if (string.IsNullOrEmpty(folder)) return null;

			string id = null;
			switch ((kind ?? "outfit").Trim().ToLowerInvariant())
			{
				case "outfit": id = preset.Body; break;
				case "bottom": id = preset.Feet; break;
				case "head": id = preset.Head; break;
			}
			if (string.IsNullOrEmpty(id)) return null;

			string path = System.IO.Path.Combine(folder, "icons", id + ".png");
			return File.Exists(path) ? path : null;
		}

		// ---------------- routes ----------------

		internal static string BuildPresetsJson()
		{
			AppearanceSnapshot snapshot = GetSnapshot();
			var presets = new List<Dictionary<string, object>>();
			foreach (BotPreset preset in snapshot.Presets)
			{
				presets.Add(new Dictionary<string, object>
				{
					{ "name", preset.Name },
					{ "head", preset.Head },
					{ "body", preset.Body },
					{ "hands", preset.Hands },
					{ "feet", preset.Feet },
					{ "source", preset.Source },
				});
			}
			var cards = new List<Dictionary<string, object>>();
			foreach (CardView view in snapshot.Cards)
			{
				cards.Add(new Dictionary<string, object>
				{
					{ "id", view.Card.Id },
					{ "nameZh", view.Card.NameZh },
					{ "nameEn", view.Card.NameEn },
					{ "badge", view.Card.Badge },
					{ "roles", view.Card.Roles },
				});
			}
			var payload = new Dictionary<string, object>
			{
				{ "ok", true },
				{ "gf2Folder", snapshot.Gf2Folder ?? "" },
				{ "presets", presets },
				{ "cards", cards },
				{ "unassigned", snapshot.Unassigned },
				{ "randomPool", snapshot.RandomPool },
				{ "fixedPresets", snapshot.FixedPresets },
				{
					"settings", new Dictionary<string, object>
					{
						{ "enabled", snapshot.Enabled },
						{ "cards", snapshot.Cards.ToDictionary(c => c.Card.Id, c => c.Selection) },
					}
				},
			};
			return JsonSerializer.Serialize(payload);
		}

		internal static string ApplyRequest(BotAppearanceRequest request)
		{
			if (request == null) return Error("empty request");
			if (!request.Enabled.HasValue) return Error("enabled is required");

			string error;
			if (!SetEnabled(request.Enabled.Value, out error)) return Error(error);
			return "{\"ok\":true,\"enabled\":" + (request.Enabled.Value ? "true" : "false") + "}";
		}

		private static string Error(string message)
		{
			return JsonSerializer.Serialize(new Dictionary<string, object>
			{
				{ "ok", false },
				{ "error", message ?? "" },
			});
		}

		// ---------------- bot generation ----------------

		internal static void Apply(BotBase bot, BotGenerationDetails details)
		{
			if (bot == null || details == null) return;

			string role = details.EventRole;
			if (string.IsNullOrEmpty(role)) role = details.Role;
			if (string.IsNullOrEmpty(role)) return;
			role = role.Trim().ToLowerInvariant();

			BotCard card = BotCards.ForRole(role);
			if (card == null) return; // unassigned special type: stays vanilla

			BotPreset preset;
			bool random;
			lock (Gate)
			{
				if (!_config.Enabled || Presets.Count == 0) return;

				string selection;
				if (!_config.Cards.TryGetValue(card.Id, out selection) || string.IsNullOrEmpty(selection)) return;
				if (string.Equals(selection, BotAppearanceConfig.Vanilla, StringComparison.OrdinalIgnoreCase)) return;

				random = string.Equals(selection, BotAppearanceConfig.Random, StringComparison.OrdinalIgnoreCase);
				if (random)
				{
					// Random picks must not collide with presets fixed on other cards.
					List<BotPreset> pool = RandomPoolLocked();
					if (pool.Count == 0)
					{
						WarnRandomPoolEmptyLocked();
						return;
					}
					preset = pool[Random.Shared.Next(pool.Count)];
				}
				else if (!PresetsByName.TryGetValue(selection, out preset))
				{
					return;
				}

				LogSelectionOnceLocked(card.Id, selection, preset);
			}

			if (bot.Customization == null) return;
			bot.Customization.Head = new MongoId(preset.Head);
			bot.Customization.Body = new MongoId(preset.Body);
			bot.Customization.Hands = new MongoId(preset.Hands);
			bot.Customization.Feet = new MongoId(preset.Feet);
			// Voice and DogTag are intentionally left as generated by the server.
		}

		private static bool _warnedRandomPoolEmpty;

		private static void WarnRandomPoolEmptyLocked()
		{
			if (_warnedRandomPoolEmpty) return;
			_warnedRandomPoolEmpty = true;
			_log?.Warning("[Bot Appearance] random pool is empty (every preset is fixed on a card); " +
				"random cards fall back to vanilla until a fixed card or the random card is changed.");
		}

		internal static void LogError(string message)
		{
			lock (Gate)
			{
				if (_log != null) _log.Error(message);
				else Console.WriteLine("[AnimeshitEquipManager.Server] " + message);
			}
		}

		private static void LogSelectionOnceLocked(string cardId, string selection, BotPreset preset)
		{
			// Bounded per session: one line per distinct (card, selection, preset) triple.
			if (LoggedSelections.Count >= MaxSelectionLogs) return;
			string key = cardId + "|" + selection + "|" + preset.Name;
			if (!LoggedSelections.Add(key)) return;
			_log?.Info("[Bot Appearance] card=" + cardId + " -> " + selection +
				(string.Equals(selection, BotAppearanceConfig.Random, StringComparison.OrdinalIgnoreCase)
					? " (" + preset.Name + ")"
					: ""));
		}
	}
}
