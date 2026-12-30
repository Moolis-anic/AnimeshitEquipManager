using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using SPTarkov.Common.Models.Logging;
using SPTarkov.DI.Annotations;
using SPTarkov.Server.Core.DI;
using SPTarkov.Server.Core.Helpers.Server;
using SPTarkov.Server.Core.Models.Common;
using SPTarkov.Server.Core.Models.Spt.Tables;

namespace AnimeshitEquipManager.Server
{
	/// <summary>
	/// Loads the preset catalog from the GF2 Skin Pack db files, restores config.json,
	/// registers the bot generation postfix and reports the web panel summary. TypePriority
	/// 300200 runs after GF2's loader (300001) so the customization table already contains
	/// the GF2 entries when ids are validated.
	/// </summary>
	[Injectable(InjectionType.Transient, 300200)]
	public sealed class BotAppearanceLoader : IOnLoad
	{
		private readonly ISptLogger<BotAppearanceLoader> _log;
		private readonly ModHelper _modHelper;
		private readonly TemplateTable _templateTable;

		public BotAppearanceLoader(ISptLogger<BotAppearanceLoader> log, ModHelper modHelper, TemplateTable templateTable)
		{
			_log = log;
			_modHelper = modHelper;
			_templateTable = templateTable;
		}

		public Task OnLoadAsync(CancellationToken cancellationToken)
		{
			try
			{
				string modFolder = _modHelper.GetAbsolutePathToModFolder(Assembly.GetExecutingAssembly());
				string configured = ReadGf2PathOverride(Path.Combine(modFolder, "config.json"));
				string gf2Folder = Gf2PresetLoader.FindGf2Folder(modFolder, configured);

				Gf2LoadResult loaded = Gf2PresetLoader.Load(gf2Folder);
				BotAppearanceStore.Initialize(_log, modFolder, gf2Folder, loaded);

				if (gf2Folder == null)
				{
					_log.Warning("[Bot Appearance] GF2 Skin Pack db not found next to this mod; " +
						"presets are empty, bots stay vanilla until it is installed.");
				}
				else
				{
					_log.Success("[Bot Appearance] GF2 source: " + gf2Folder);
					_log.Info("[Bot Appearance] presets: " + loaded.Presets.Count +
						" (heads=" + loaded.HeadCount + ", tops=" + loaded.TopCount + ", bottoms=" + loaded.BottomCount + ")");
				}

				foreach (string issue in loaded.Issues)
				{
					_log.Warning("[Bot Appearance] unpaired: " + issue);
				}

				ValidateAgainstCustomizationTable(loaded.Presets);

				new BotAppearancePatch().Enable();

				AppearanceSnapshot snapshot = BotAppearanceStore.GetSnapshot();
				_log.Info("[Bot Appearance] cards=" + snapshot.Cards.Count +
					" roles=" + BotCards.AllRoleSet().Count +
					" unassigned=" + snapshot.Unassigned.Count +
					" web=/animeshitequipmanager");
				BotAppearanceStore.LogScheme("loaded");
				_log.Success("[Bot Appearance] ready: " + loaded.Presets.Count +
					" presets, GenerateBot postfix enabled, config=" + BotAppearanceStore.ConfigPath);
			}
			catch (Exception ex)
			{
				_log.Error("[Bot Appearance] loader failed: " + ex);
			}

			return Task.CompletedTask;
		}

		/// <summary>Reads the optional "gf2Path" from our config.json before presets are loaded.</summary>
		internal static string ReadGf2PathOverride(string configPath)
		{
			try
			{
				if (!File.Exists(configPath)) return null;
				using (JsonDocument doc = JsonDocument.Parse(File.ReadAllText(configPath)))
				{
					JsonElement value;
					if (doc.RootElement.ValueKind == JsonValueKind.Object &&
						doc.RootElement.TryGetProperty("gf2Path", out value) &&
						value.ValueKind == JsonValueKind.String)
					{
						return value.GetString();
					}
				}
			}
			catch { }
			return null;
		}

		/// <summary>
		/// Cross-checks every preset id against the customization table (which already
		/// contains GF2's entries at this priority). A missing id would produce a bot with an
		/// invisible or broken part, so it is reported loudly.
		/// </summary>
		private void ValidateAgainstCustomizationTable(List<BotPreset> presets)
		{
			if (_templateTable == null || presets.Count == 0) return;

			int missing = 0;
			foreach (BotPreset preset in presets)
			{
				CheckId(preset, "head", preset.Head, ref missing);
				CheckId(preset, "body", preset.Body, ref missing);
				CheckId(preset, "hands", preset.Hands, ref missing);
				CheckId(preset, "feet", preset.Feet, ref missing);
			}
			if (missing > 0)
			{
				_log.Warning("[Bot Appearance] " + missing + " preset id(s) are not registered in the " +
					"customization table; GF2 Skin Pack may not be loaded.");
			}
		}

		private void CheckId(BotPreset preset, string part, string id, ref int missing)
		{
			try
			{
				if (!string.IsNullOrEmpty(id) && _templateTable.Customization.ContainsKey(new MongoId(id))) return;
				missing++;
				_log.Warning("[Bot Appearance] preset '" + preset.Name + "': " + part + " id " + id +
					" missing from customization table");
			}
			catch (Exception ex)
			{
				missing++;
				_log.Warning("[Bot Appearance] preset '" + preset.Name + "': " + part + " id check failed: " + ex.Message);
			}
		}
	}
}
