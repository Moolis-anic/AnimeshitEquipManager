using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;

namespace AnimeshitEquipManager.Server
{
	internal sealed class Gf2LoadResult
	{
		internal string SourceDir;
		internal readonly List<BotPreset> Presets = new List<BotPreset>();
		internal readonly List<string> Issues = new List<string>();
		internal int TopCount;
		internal int BottomCount;
		internal int HeadCount;
	}

	/// <summary>
	/// Builds the bot preset catalog straight from the GF2 Skin Pack database files
	/// (db/CustomClothing/*.json and db/CustomHeads/*.json). The GF2 assembly is never
	/// referenced: its customization table registration order is irrelevant because the ids
	/// are read from the same JSON files it loads.
	///
	/// A preset is a complete head + outfit triple: the head model plus the top (Body + Hands)
	/// and bottom (Feet) registered under the same character name.
	/// </summary>
	internal static class Gf2PresetLoader
	{
		internal sealed class TopEntry
		{
			internal string Display;
			internal string Body;
			internal string Hands;
		}

		internal sealed class BottomEntry
		{
			internal string Display;
			internal string Feet;
		}

		internal sealed class HeadEntry
		{
			internal string Display;
			internal string Id;
		}

		/// <summary>
		/// Finds the GF2 Skin Pack folder: configured path first, then the default sibling
		/// "GF2 Skin Pack" of our own mod folder, then any sibling exposing the GF2 db layout.
		/// </summary>
		internal static string FindGf2Folder(string modFolder, string configuredPath)
		{
			string modsDir = string.IsNullOrEmpty(modFolder)
				? null
				: Path.GetDirectoryName(modFolder.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar));

			if (!string.IsNullOrWhiteSpace(configuredPath))
			{
				string candidate = Path.IsPathRooted(configuredPath)
					? configuredPath
					: (modsDir != null ? Path.Combine(modsDir, configuredPath) : configuredPath);
				if (HasGf2Layout(candidate)) return candidate;
			}

			if (modsDir == null || !Directory.Exists(modsDir)) return null;

			string named = Path.Combine(modsDir, "GF2 Skin Pack");
			if (HasGf2Layout(named)) return named;

			try
			{
				foreach (string dir in Directory.GetDirectories(modsDir))
				{
					if (HasGf2Layout(dir)) return dir;
				}
			}
			catch { }

			return null;
		}

		internal static bool HasGf2Layout(string folder)
		{
			if (string.IsNullOrEmpty(folder) || !Directory.Exists(folder)) return false;
			return Directory.Exists(Path.Combine(folder, "db", "CustomClothing"))
				|| Directory.Exists(Path.Combine(folder, "db", "CustomHeads"));
		}

		internal static Gf2LoadResult Load(string gf2Folder)
		{
			var result = new Gf2LoadResult { SourceDir = gf2Folder };
			if (string.IsNullOrEmpty(gf2Folder) || !Directory.Exists(gf2Folder))
			{
				result.Issues.Add("GF2 Skin Pack folder not found");
				return result;
			}

			var tops = new Dictionary<string, TopEntry>(StringComparer.Ordinal);
			var bottoms = new Dictionary<string, BottomEntry>(StringComparer.Ordinal);
			var heads = new Dictionary<string, HeadEntry>(StringComparer.Ordinal);

			// ---- clothing ----
			string clothingDir = Path.Combine(gf2Folder, "db", "CustomClothing");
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

							string key = KeyOf(name);
							if (string.IsNullOrEmpty(key)) continue;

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
								if (!tops.ContainsKey(key)) tops[key] = new TopEntry { Display = name, Body = body, Hands = hands };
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
								if (!bottoms.ContainsKey(key)) bottoms[key] = new BottomEntry { Display = name, Feet = feet };
							}
						}
					}
				}
				catch (Exception ex)
				{
					result.Issues.Add("Clothing file '" + Path.GetFileName(file) + "' could not be parsed: " + ex.Message);
				}
			}

			// ---- heads ----
			string headsDir = Path.Combine(gf2Folder, "db", "CustomHeads");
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
							string name = HeadLocaleName(prop.Value);
							if (string.IsNullOrEmpty(name)) continue;

							string key = KeyOf(name);
							if (string.IsNullOrEmpty(key)) continue;

							result.HeadCount++;
							if (!heads.ContainsKey(key)) heads[key] = new HeadEntry { Display = name, Id = id };
						}
					}
				}
				catch (Exception ex)
				{
					result.Issues.Add("Heads file '" + Path.GetFileName(file) + "' could not be parsed: " + ex.Message);
				}
			}

			// ---- pairing: one preset per character name ----
			var ordered = new List<KeyValuePair<string, HeadEntry>>(heads);
			ordered.Sort((a, b) => string.Compare(a.Value.Display, b.Value.Display, StringComparison.OrdinalIgnoreCase));

			foreach (KeyValuePair<string, HeadEntry> pair in ordered)
			{
				string key = pair.Key;
				HeadEntry head = pair.Value;

				TopEntry top;
				BottomEntry bottom;
				bool hasTop = tops.TryGetValue(key, out top);
				bool hasBottom = bottoms.TryGetValue(key, out bottom);

				if (!hasTop) result.Issues.Add("Head '" + head.Display + "': no matching top");
				if (!hasBottom) result.Issues.Add("Head '" + head.Display + "': no matching bottom");
				if (!hasTop || !hasBottom) continue;

				string name = CleanHeadName(head.Display);
				result.Presets.Add(new BotPreset
				{
					Name = name,
					Head = head.Id,
					Body = top.Body,
					Hands = top.Hands,
					Feet = bottom.Feet,
				});
			}

			foreach (KeyValuePair<string, TopEntry> pair in tops)
			{
				if (!heads.ContainsKey(pair.Key)) result.Issues.Add("Top '" + pair.Value.Display + "': no matching head");
			}
			foreach (KeyValuePair<string, BottomEntry> pair in bottoms)
			{
				if (!heads.ContainsKey(pair.Key)) result.Issues.Add("Bottom '" + pair.Value.Display + "': no matching head");
			}

			return result;
		}

		private static IEnumerable<string> JsonFiles(string dir)
		{
			if (!Directory.Exists(dir)) return new string[0];
			string[] files = Directory.GetFiles(dir, "*.json");
			Array.Sort(files, StringComparer.OrdinalIgnoreCase);
			return files;
		}

		/// <summary>Pairing key: lower-cased display name without the Top/Bottom/Head/upper/lower suffix.</summary>
		internal static string KeyOf(string display)
		{
			string s = (display ?? string.Empty).Trim().ToLowerInvariant();
			string[] suffixes = { " top", " bottom", " head", " upper", " lower" };
			bool stripped = true;
			while (stripped)
			{
				stripped = false;
				foreach (string suffix in suffixes)
				{
					if (s.EndsWith(suffix, StringComparison.Ordinal))
					{
						s = s.Substring(0, s.Length - suffix.Length).TrimEnd();
						stripped = true;
					}
				}
			}
			return s;
		}

		private static string CleanHeadName(string headDisplay)
		{
			string name = (headDisplay ?? string.Empty).Trim();
			if (name.EndsWith(" head", StringComparison.OrdinalIgnoreCase))
			{
				name = name.Substring(0, name.Length - 5).TrimEnd();
			}
			return name;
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
