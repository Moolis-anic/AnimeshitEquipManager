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
	/// Loads the optional preset packs (GF2 Skin Pack and Animeshit), validates every preset
	/// id against the customization table, restores config.json, registers the bot generation
	/// postfix and reports the web panel summary. TypePriority 300200 runs after the packs'
	/// loaders (GF2 300001; Animeshit items 299800, clothing 300100; Trader 299900).
	/// Missing packs are skipped with one info line; nothing fails when neither is installed.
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
				Dictionary<string, string> overrides = ReadPathOverrides(Path.Combine(modFolder, "config.json"));

				var sourceInfos = new List<PresetSourceInfo>();
				var allPresets = new List<BotPreset>();

				foreach (string sourceId in PresetPackLoader.AllSources)
				{
					string label = PresetPackLoader.LabelOf(sourceId);
					string configKey = PresetPackLoader.ConfigKeyOf(sourceId);
					string configured;
					overrides.TryGetValue(configKey, out configured);

					string folder = PresetPackLoader.FindPackFolder(modFolder, PresetPackLoader.FolderNameOf(sourceId), configured);
					var info = new PresetSourceInfo
					{
						Id = sourceId,
						Label = label,
						Folder = folder ?? string.Empty,
						Present = folder != null,
					};
					if (folder == null)
					{
						_log.Info("[Bot Appearance] source " + sourceId + ": " + label + " not installed, skipped");
						sourceInfos.Add(info);
						continue;
					}

					PackLoadResult loaded = PresetPackLoader.Load(sourceId, label, folder);
					foreach (string issue in loaded.Issues)
					{
						_log.Warning("[Bot Appearance] " + sourceId + ": " + issue);
					}

					List<BotPreset> valid = ValidateAndFilter(loaded.Presets, sourceId);
					info.Count = valid.Count;
					sourceInfos.Add(info);
					allPresets.AddRange(valid);

					_log.Success("[Bot Appearance] source " + sourceId + ": " + folder +
						" presets=" + valid.Count +
						" (heads=" + loaded.HeadCount + ", tops=" + loaded.TopCount + ", bottoms=" + loaded.BottomCount + ")");
				}

				BotAppearanceStore.Initialize(_log, modFolder, sourceInfos, allPresets);

				new BotAppearancePatch().Enable();

				AppearanceSnapshot snapshot = BotAppearanceStore.GetSnapshot();
				var sourceSummary = new List<string>();
				foreach (PresetSourceInfo info in snapshot.Sources)
				{
					sourceSummary.Add(info.Id + ":" + (info.Present ? info.Count.ToString() : "absent"));
				}
				_log.Info("[Bot Appearance] sources{" + string.Join(", ", sourceSummary) + "} cards=" + snapshot.Cards.Count +
					" roles=" + BotCards.AllRoleSet().Count +
					" unassigned=" + snapshot.Unassigned.Count +
					" web=/animeshitequipmanager");
				BotAppearanceStore.LogScheme("loaded");
				_log.Success("[Bot Appearance] ready: " + snapshot.Presets.Count +
					" presets, GenerateBot postfix enabled, config=" + BotAppearanceStore.ConfigPath);
			}
			catch (Exception ex)
			{
				_log.Error("[Bot Appearance] loader failed: " + ex);
			}

			return Task.CompletedTask;
		}

		/// <summary>Reads optional "gf2Path" / "animeshitPath" overrides from config.json.</summary>
		internal static Dictionary<string, string> ReadPathOverrides(string configPath)
		{
			var result = new Dictionary<string, string>(StringComparer.Ordinal);
			try
			{
				if (!File.Exists(configPath)) return result;
				using (JsonDocument doc = JsonDocument.Parse(File.ReadAllText(configPath)))
				{
					if (doc.RootElement.ValueKind != JsonValueKind.Object) return result;
					foreach (string key in new[] { "gf2Path", "animeshitPath" })
					{
						JsonElement value;
						if (doc.RootElement.TryGetProperty(key, out value) && value.ValueKind == JsonValueKind.String)
						{
							string text = value.GetString();
							if (!string.IsNullOrWhiteSpace(text)) result[key] = text;
						}
					}
				}
			}
			catch { }
			return result;
		}

		/// <summary>
		/// Every preset id must exist in the customization table (populated by the pack mod
		/// itself). Presets with missing ids are dropped so a card can never produce an
		/// invisible or broken bot model.
		/// </summary>
		private List<BotPreset> ValidateAndFilter(List<BotPreset> presets, string sourceId)
		{
			var valid = new List<BotPreset>();
			if (_templateTable == null)
			{
				valid.AddRange(presets);
				return valid;
			}

			int dropped = 0;
			foreach (BotPreset preset in presets)
			{
				string missingPart = null;
				if (!HasId(preset.Head)) missingPart = "head";
				else if (!HasId(preset.Body)) missingPart = "body";
				else if (!HasId(preset.Hands)) missingPart = "hands";
				else if (!HasId(preset.Feet)) missingPart = "feet";

				if (missingPart == null)
				{
					valid.Add(preset);
				}
				else
				{
					dropped++;
					_log.Warning("[Bot Appearance] " + sourceId + ": preset '" + preset.Name + "' dropped: " +
						missingPart + " id is not registered in the customization table");
				}
			}
			if (dropped > 0)
			{
				_log.Warning("[Bot Appearance] " + sourceId + ": dropped " + dropped +
					" preset(s); is the source pack mod itself installed and loaded?");
			}
			return valid;
		}

		private bool HasId(string id)
		{
			try
			{
				return !string.IsNullOrEmpty(id) && _templateTable.Customization.ContainsKey(new MongoId(id));
			}
			catch
			{
				return false;
			}
		}
	}
}
