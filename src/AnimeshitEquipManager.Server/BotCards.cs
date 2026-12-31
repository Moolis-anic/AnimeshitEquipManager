using System;
using System.Collections.Generic;

namespace AnimeshitEquipManager.Server
{
	/// <summary>One card on the web panel: a boss (or squad / faction) plus its followers.</summary>
	internal sealed class BotCard
	{
		internal string Id;
		internal string NameZh;
		internal string NameEn;
		/// <summary>badge key: boss | squad | pmc | scav | special</summary>
		internal string Badge;
		internal string[] Roles;
	}

	/// <summary>
	/// Card table of the bot appearance web panel. Boss and its followers share one card
	/// (one preset assignment) so a boss and its escort always look like the same series.
	/// Roles are SPT bot type names (SPT_Data/database/bots/types/&lt;role&gt;.json).
	/// </summary>
	internal static class BotCards
	{
		internal static readonly BotCard[] All =
		{
			Card("reshala", "雷沙拉", "Reshala", "boss", "bossbully", "followerbully"),
			Card("glukhar", "格鲁哈尔", "Glukhar", "boss", "bossgluhar", "followergluharassault", "followergluharscout", "followergluharsecurity"),
			Card("killa", "基拉", "Killa", "boss", "bosskilla"),
			Card("tagilla", "塔基拉", "Tagilla", "boss", "bosstagilla"),
			Card("shturman", "施图尔曼", "Shturman", "boss", "bosskojaniy", "followerkojaniy"),
			Card("sanitar", "赛尼塔", "Sanitar", "boss", "bosssanitar", "followersanitar"),
			Card("kaban", "卡班", "Kaban", "boss", "bossboar", "followerboar", "followerboarclose1", "followerboarclose2", "bossboarsniper"),
			Card("kollontay", "科隆泰", "Kollontay", "boss", "bosskolontay", "followerkolontayassault", "followerkolontaysecurity"),
			Card("zryachiy", "兹里亚奇", "Zryachiy", "boss", "bosszryachiy", "followerzryachiy"),
			Card("partisan", "游击队", "Partisan", "boss", "bosspartisan"),
			Card("wedge", "楔子", "The Wedge", "boss", "bosswedge", "followerwedgelab"),
			Card("knight_trio", "三狗小队", "Knight / Big Pipe / Birdeye", "squad", "bossknight", "followerbigpipe", "followerbirdeye"),
			Card("cultist_squad", "邪教徒小队", "Cultist Priest / Cultist Warrior", "squad", "sectantpriest", "sectantwarrior"),
			Card("scav", "拾荒者", "Scav", "scav", "assault", "marksman", "civilian"),
			Card("usec", "USEC", "USEC", "pmc", "pmcusec"),
			Card("bear", "BEAR", "BEAR", "pmc", "pmcbear"),
			Card("black_division", "黑色军团", "Black Division", "special", "blackdivision"),
		};

		private static readonly Dictionary<string, BotCard> ByRole = BuildByRole();
		private static readonly Dictionary<string, BotCard> ById = BuildById();

		internal static BotCard FindById(string id)
		{
			if (string.IsNullOrEmpty(id)) return null;
			BotCard card;
			return ById.TryGetValue(id, out card) ? card : null;
		}

		internal static BotCard ForRole(string roleLower)
		{
			if (string.IsNullOrEmpty(roleLower)) return null;
			BotCard card;
			return ByRole.TryGetValue(roleLower, out card) ? card : null;
		}

		internal static HashSet<string> AllRoleSet()
		{
			return new HashSet<string>(ByRole.Keys, StringComparer.Ordinal);
		}

		private static BotCard Card(string id, string zh, string en, string badge, params string[] roles)
		{
			return new BotCard { Id = id, NameZh = zh, NameEn = en, Badge = badge, Roles = roles };
		}

		private static Dictionary<string, BotCard> BuildByRole()
		{
			var map = new Dictionary<string, BotCard>(StringComparer.Ordinal);
			foreach (BotCard card in All)
			{
				foreach (string role in card.Roles) map[role] = card;
			}
			return map;
		}

		private static Dictionary<string, BotCard> BuildById()
		{
			var map = new Dictionary<string, BotCard>(StringComparer.Ordinal);
			foreach (BotCard card in All) map[card.Id] = card;
			return map;
		}
	}

	/// <summary>Reads the SPT bot type list (types/*.json file names) at runtime.</summary>
	internal static class BotTypeCatalog
	{
		internal static List<string> ReadAllTypes(string modFolder, out string typesDir)
		{
			typesDir = null;
			var result = new List<string>();
			try
			{
				// modFolder = .../SPT_Runtime/user/mods/<this mod> -> SPT_Runtime
				string runtime = System.IO.Path.GetFullPath(
					System.IO.Path.Combine(modFolder, "..", "..", ".."));
				typesDir = System.IO.Path.Combine(runtime, "SPT_Data", "database", "bots", "types");
				if (!System.IO.Directory.Exists(typesDir)) return result;

				foreach (string file in System.IO.Directory.GetFiles(typesDir, "*.json"))
				{
					string name = System.IO.Path.GetFileNameWithoutExtension(file);
					if (!string.IsNullOrEmpty(name)) result.Add(name.ToLowerInvariant());
				}
				result.Sort(StringComparer.Ordinal);
			}
			catch { }
			return result;
		}
	}
}
