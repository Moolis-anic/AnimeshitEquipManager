using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace AnimeshitEquipManager.Server
{
	/// <summary>State of one optional preset pack (GF2 Skin Pack or Animeshit) for logs and UI.</summary>
	internal sealed class PresetSourceInfo
	{
		internal string Id;
		internal string Label;
		internal string Folder;
		internal int Count;
		internal bool Present;
	}

	internal sealed class PackLoadResult
	{
		internal string SourceId;
		internal string Label;
		internal string Folder;
		internal int HeadCount;
		internal int TopCount;
		internal int BottomCount;
		internal readonly List<BotPreset> Presets = new List<BotPreset>();
		internal readonly List<string> Issues = new List<string>();
	}

	/// <summary>
	/// Builds preset catalogs straight from a skin pack's db files
	/// (db/CustomClothing/*.json and db/CustomHeads/*.json). The pack's own assembly is never
	/// referenced: the customization ids are read from the same JSON files the pack loads.
	///
	/// A preset is one head model plus one outfit (top = Body + Hands, bottom = Feet).
	/// Packs are optional and independent; each is probed by fixed sibling folder name with
	/// an optional path override in config.json (gf2Path / animeshitPath).
	/// </summary>
	internal static class PresetPackLoader
	{
		internal const string Gf2 = "gf2";
		internal const string Animeshit = "animeshit";

		internal static readonly string[] AllSources = { Gf2, Animeshit };

		internal static string LabelOf(string sourceId)
		{
			return sourceId == Animeshit ? "Animeshit" : "GF2 Skin Pack";
		}

		internal static string FolderNameOf(string sourceId)
		{
			return sourceId == Animeshit ? "Animeshit" : "GF2 Skin Pack";
		}

		internal static string ConfigKeyOf(string sourceId)
		{
			return sourceId == Animeshit ? "animeshitPath" : "gf2Path";
		}

		internal static string FindPackFolder(string modFolder, string defaultFolderName, string configuredPath)
		{
			string modsDir = string.IsNullOrEmpty(modFolder)
				? null
				: Path.GetDirectoryName(modFolder.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar));

			if (!string.IsNullOrWhiteSpace(configuredPath))
			{
				string candidate = Path.IsPathRooted(configuredPath)
					? configuredPath
					: (modsDir != null ? Path.Combine(modsDir, configuredPath) : configuredPath);
				if (HasLayout(candidate)) return candidate;
			}

			if (modsDir != null && Directory.Exists(modsDir))
			{
				string named = Path.Combine(modsDir, defaultFolderName);
				if (HasLayout(named)) return named;
			}

			return null;
		}

		internal static bool HasLayout(string folder)
		{
			if (string.IsNullOrEmpty(folder) || !Directory.Exists(folder)) return false;
			return Directory.Exists(Path.Combine(folder, "db", "CustomClothing"))
				|| Directory.Exists(Path.Combine(folder, "db", "CustomHeads"));
		}

		private sealed class OutfitEntry
		{
			internal string BaseLower;
			internal string BaseDisplay;
			internal string Suffix;
			internal string SuffixLower;
			internal string TopDisplay;
			internal string BottomDisplay;
			internal string Body;
			internal string Hands;
			internal string Feet;
			internal bool Assigned;
		}

		private sealed class HeadEntry
		{
			internal string Id;
			internal string BaseLower;
			internal string BaseDisplay;
			internal string Suffix;
			internal string SuffixLower;
			internal string RawDisplay;
		}

		internal static PackLoadResult Load(string sourceId, string label, string folder)
		{
			var result = new PackLoadResult { SourceId = sourceId, Label = label, Folder = folder };
			if (string.IsNullOrEmpty(folder) || !Directory.Exists(folder))
			{
				result.Issues.Add("pack folder not found");
				return result;
			}

			var tops = new Dictionary<string, OutfitEntry>(StringComparer.Ordinal);
			var bottoms = new Dictionary<string, OutfitEntry>(StringComparer.Ordinal);
			var heads = new List<HeadEntry>();

			// ---- clothing ----
			string clothingDir = Path.Combine(folder, "db", "CustomClothing");
			foreach (string file in JsonFiles(clothingDir))
			{
				try
				{
					using (JsonDocument doc = JsonDocument.Parse(File.ReadAllText(file)))
					{
						if (doc.RootElement.ValueKind != JsonValueKind.Array) continue;
						foreach (JsonElement entry in doc.RootElement.EnumerateArray())
						{
							string type = GetString(entry, "type");
							string name = LocaleName(entry);
							if (string.IsNullOrEmpty(type) || string.IsNullOrEmpty(name)) continue;

							string baseDisplay, suffix;
							if (!TrySplitClothName(name, out baseDisplay, out suffix))
							{
								result.Issues.Add("Clothing name '" + name + "' has no upper/lower/top/bottom suffix");
								continue;
							}

							if (string.Equals(type, "top", StringComparison.OrdinalIgnoreCase))
							{
								string body = GetString(entry, "topId");
								string hands = GetString(entry, "handsId");
								if (string.IsNullOrEmpty(body) || string.IsNullOrEmpty(hands))
								{
									result.Issues.Add("Top '" + name + "': missing topId/handsId in " + Path.GetFileName(file));
									continue;
								}
								result.TopCount++;
								string key = ClothKey(baseDisplay, suffix);
								if (!tops.ContainsKey(key))
								{
									tops[key] = new OutfitEntry
									{
										BaseLower = baseDisplay.ToLowerInvariant(),
										BaseDisplay = baseDisplay,
										Suffix = suffix,
										SuffixLower = suffix.ToLowerInvariant(),
										TopDisplay = name,
										Body = body,
										Hands = hands,
									};
								}
							}
							else if (string.Equals(type, "bottom", StringComparison.OrdinalIgnoreCase))
							{
								string feet = GetString(entry, "bottomId");
								if (string.IsNullOrEmpty(feet))
								{
									result.Issues.Add("Bottom '" + name + "': missing bottomId in " + Path.GetFileName(file));
									continue;
								}
								result.BottomCount++;
								string key = ClothKey(baseDisplay, suffix);
								if (!bottoms.ContainsKey(key))
								{
									bottoms[key] = new OutfitEntry
									{
										BaseLower = baseDisplay.ToLowerInvariant(),
										BaseDisplay = baseDisplay,
										Suffix = suffix,
										SuffixLower = suffix.ToLowerInvariant(),
										BottomDisplay = name,
										Feet = feet,
									};
								}
							}
						}
					}
				}
				catch (Exception ex)
				{
					result.Issues.Add("Clothing file '" + Path.GetFileName(file) + "' could not be parsed: " + ex.Message);
				}
			}

			// ---- pair top + bottom into complete outfits ----
			var outfits = new List<OutfitEntry>();
			foreach (KeyValuePair<string, OutfitEntry> pair in tops)
			{
				OutfitEntry bottom;
				if (!bottoms.TryGetValue(pair.Key, out bottom))
				{
					result.Issues.Add("Top '" + pair.Value.TopDisplay + "': no matching bottom");
					continue;
				}
				OutfitEntry outfit = pair.Value;
				outfit.BottomDisplay = bottom.BottomDisplay;
				outfit.Feet = bottom.Feet;
				outfits.Add(outfit);
			}
			foreach (KeyValuePair<string, OutfitEntry> pair in bottoms)
			{
				if (!tops.ContainsKey(pair.Key))
				{
					result.Issues.Add("Bottom '" + pair.Value.BottomDisplay + "': no matching top");
				}
			}

			// ---- heads ----
			string headsDir = Path.Combine(folder, "db", "CustomHeads");
			foreach (string file in JsonFiles(headsDir))
			{
				try
				{
					using (JsonDocument doc = JsonDocument.Parse(File.ReadAllText(file)))
					{
						if (doc.RootElement.ValueKind != JsonValueKind.Object) continue;
						foreach (JsonProperty prop in doc.RootElement.EnumerateObject())
						{
							string id = prop.Name;
							if (string.IsNullOrEmpty(id) || prop.Value.ValueKind != JsonValueKind.Object) continue;
							string rawName = HeadLocaleName(prop.Value);
							if (string.IsNullOrEmpty(rawName)) continue;

							string baseDisplay, suffix;
							if (!TrySplitHeadName(rawName, out baseDisplay, out suffix))
							{
								result.Issues.Add("Head name '" + rawName + "' has no Head suffix");
								continue;
							}
							result.HeadCount++;
							heads.Add(new HeadEntry
							{
								Id = id,
								BaseLower = baseDisplay.ToLowerInvariant(),
								BaseDisplay = TitleCase(baseDisplay),
								Suffix = suffix,
								SuffixLower = suffix.ToLowerInvariant(),
								RawDisplay = rawName,
							});
						}
					}
				}
				catch (Exception ex)
				{
					result.Issues.Add("Heads file '" + Path.GetFileName(file) + "' could not be parsed: " + ex.Message);
				}
			}

			// A head with a suffix (Kanna Head2) owns only outfits with the same suffix; a head
			// without suffix accepts its base outfit plus variant outfits that have no own head
			// (Kotachi W/Armor). Outfits whose base extends a head name become variants of that
			// head (Klukai Speed Star -> Klukai).
			var headSuffixKeys = new HashSet<string>(StringComparer.Ordinal);
			foreach (HeadEntry head in heads)
			{
				headSuffixKeys.Add(head.BaseLower + "|" + head.SuffixLower);
			}

			var usedByKey = new Dictionary<string, bool>(StringComparer.Ordinal);
			foreach (HeadEntry head in heads)
			{
				var matches = new List<OutfitEntry>();
				foreach (OutfitEntry outfit in outfits)
				{
					if (outfit.Assigned) continue;
					if (!string.Equals(outfit.BaseLower, head.BaseLower, StringComparison.Ordinal)) continue;

					if (head.SuffixLower.Length > 0)
					{
						if (string.Equals(outfit.SuffixLower, head.SuffixLower, StringComparison.Ordinal)) matches.Add(outfit);
					}
					else if (outfit.SuffixLower.Length == 0)
					{
						matches.Add(outfit);
					}
					else if (!headSuffixKeys.Contains(outfit.BaseLower + "|" + outfit.SuffixLower))
					{
						matches.Add(outfit);
					}
				}

				// Outfit base starts with the head name followed by a variant suffix
				// (e.g. "Klukai Speed Star upper" -> head "Klukai").
				if (head.SuffixLower.Length == 0)
				{
					foreach (OutfitEntry outfit in outfits)
					{
						if (outfit.Assigned || outfit.SuffixLower.Length > 0) continue;
						if (!outfit.BaseLower.StartsWith(head.BaseLower + " ", StringComparison.Ordinal)) continue;
						bool ownedByLongerHead = false;
						foreach (HeadEntry other in heads)
						{
							if (other.BaseLower.Length > head.BaseLower.Length &&
								string.Equals(other.BaseLower, outfit.BaseLower, StringComparison.Ordinal))
							{
								ownedByLongerHead = true;
								break;
							}
						}
						if (!ownedByLongerHead) matches.Add(outfit);
					}
				}

				if (matches.Count == 0)
				{
					result.Issues.Add("Head '" + head.RawDisplay + "': no matching top/bottom");
					continue;
				}

				matches.Sort((a, b) => string.Compare(DisplayOf(head, a), DisplayOf(head, b), StringComparison.OrdinalIgnoreCase));
				foreach (OutfitEntry outfit in matches)
				{
					outfit.Assigned = true;
					string display = DisplayOf(head, outfit);
					string slug = SlugOf(display);
					string key = sourceId + ":" + slug;
					if (usedByKey.ContainsKey(key))
					{
						result.Issues.Add("Duplicate preset key '" + key + "' for head '" + head.RawDisplay + "'");
						continue;
					}
					usedByKey[key] = true;

					bool hasIcon = false;
					if (sourceId == Gf2)
					{
						string iconDir = Path.Combine(folder, "icons");
						hasIcon = File.Exists(Path.Combine(iconDir, outfit.Body + ".png"))
							|| File.Exists(Path.Combine(iconDir, outfit.Feet + ".png"));
					}

					result.Presets.Add(new BotPreset
					{
						Key = key,
						Name = display,
						Source = sourceId,
						SourceName = label,
						HasIcon = hasIcon,
						Head = head.Id,
						Body = outfit.Body,
						Hands = outfit.Hands,
						Feet = outfit.Feet,
					});
				}
			}

			foreach (OutfitEntry outfit in outfits)
			{
				if (!outfit.Assigned)
				{
					result.Issues.Add("Outfit '" + outfit.TopDisplay + "': no matching head");
				}
			}

			return result;
		}

		private static string DisplayOf(HeadEntry head, OutfitEntry outfit)
		{
			if (head.SuffixLower.Length == 0 &&
				!string.Equals(outfit.BaseLower, head.BaseLower, StringComparison.Ordinal))
			{
				// Variant whose base extends the head name (Klukai Speed Star).
				return TitleCase(outfit.BaseDisplay);
			}
			return head.BaseDisplay + FormatSuffix(outfit.Suffix);
		}

		private static string FormatSuffix(string suffix)
		{
			if (string.IsNullOrEmpty(suffix)) return string.Empty;
			bool digits = true;
			foreach (char c in suffix)
			{
				if (!char.IsDigit(c)) { digits = false; break; }
			}
			return digits ? " " + suffix : " (" + suffix + ")";
		}

		private static string ClothKey(string baseDisplay, string suffix)
		{
			return baseDisplay.Trim().ToLowerInvariant() + "|" + (suffix ?? string.Empty).Trim().ToLowerInvariant();
		}

		private static bool TrySplitClothName(string name, out string baseDisplay, out string suffix)
		{
			Match m = Regex.Match(name.Trim(), @"^(.*?)\s+(upper|lower|top|bottom)\s*(.*)$", RegexOptions.IgnoreCase);
			if (!m.Success)
			{
				baseDisplay = name.Trim();
				suffix = string.Empty;
				return false;
			}
			baseDisplay = m.Groups[1].Value.Trim();
			suffix = m.Groups[3].Value.Trim();
			return baseDisplay.Length > 0;
		}

		private static bool TrySplitHeadName(string name, out string baseDisplay, out string suffix)
		{
			Match m = Regex.Match(name.Trim(), @"^(.*?)\s+head\s*(.*)$", RegexOptions.IgnoreCase);
			if (!m.Success)
			{
				baseDisplay = name.Trim();
				suffix = string.Empty;
				return false;
			}
			baseDisplay = m.Groups[1].Value.Trim();
			suffix = m.Groups[2].Value.Trim();
			return baseDisplay.Length > 0;
		}

		/// <summary>Uppercases an all-lowercase word segment, leaving existing casing (KMS, M4A1, PPSh) untouched.</summary>
		private static string TitleCase(string value)
		{
			if (string.IsNullOrEmpty(value)) return string.Empty;
			char[] chars = value.Trim().ToCharArray();
			bool atBoundary = true;
			for (int i = 0; i < chars.Length; i++)
			{
				char c = chars[i];
				if (c == ' ' || c == '-' || c == '/' || c == '(' || c == ')')
				{
					atBoundary = true;
					continue;
				}
				if (atBoundary && char.IsLetter(c) && char.IsLower(c))
				{
					chars[i] = char.ToUpperInvariant(c);
				}
				atBoundary = false;
			}
			return new string(chars);
		}

		internal static string SlugOf(string name)
		{
			var sb = new System.Text.StringBuilder();
			bool dash = false;
			foreach (char c in (name ?? string.Empty).Trim().ToLowerInvariant())
			{
				if ((c >= 'a' && c <= 'z') || (c >= '0' && c <= '9'))
				{
					sb.Append(c);
					dash = false;
				}
				else if (sb.Length > 0 && !dash)
				{
					sb.Append('-');
					dash = true;
				}
			}
			if (sb.Length > 0 && sb[sb.Length - 1] == '-') sb.Length--;
			return sb.ToString();
		}

		private static IEnumerable<string> JsonFiles(string dir)
		{
			if (!Directory.Exists(dir)) return new string[0];
			string[] files = Directory.GetFiles(dir, "*.json");
			Array.Sort(files, StringComparer.OrdinalIgnoreCase);
			return files;
		}

		private static string LocaleName(JsonElement entry)
		{
			JsonElement locales;
			if (!entry.TryGetProperty("locales", out locales) || locales.ValueKind != JsonValueKind.Object) return null;
			JsonElement en;
			if (!locales.TryGetProperty("en", out en)) return null;
			if (en.ValueKind == JsonValueKind.String) return en.GetString();
			if (en.ValueKind == JsonValueKind.Object)
			{
				JsonElement name;
				if (en.TryGetProperty("name", out name) && name.ValueKind == JsonValueKind.String) return name.GetString();
			}
			return null;
		}

		private static string HeadLocaleName(JsonElement head)
		{
			JsonElement locales;
			if (!head.TryGetProperty("locales", out locales)) return null;
			if (locales.ValueKind == JsonValueKind.String) return locales.GetString();
			if (locales.ValueKind != JsonValueKind.Object) return null;
			JsonElement en;
			if (!locales.TryGetProperty("en", out en)) return null;
			if (en.ValueKind == JsonValueKind.String) return en.GetString();
			if (en.ValueKind == JsonValueKind.Object)
			{
				JsonElement name;
				if (en.TryGetProperty("name", out name) && name.ValueKind == JsonValueKind.String) return name.GetString();
			}
			return null;
		}

		private static string GetString(JsonElement element, string property)
		{
			JsonElement value;
			if (!element.TryGetProperty(property, out value)) return null;
			return value.ValueKind == JsonValueKind.String ? value.GetString() : null;
		}
	}
}
