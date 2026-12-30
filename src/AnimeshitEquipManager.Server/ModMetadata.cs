using System.Collections.Generic;
using SemanticVersioning;
using SPTarkov.Server.Core.Models.Spt.Mod;
using SPTarkov.Server.Web;

namespace AnimeshitEquipManager.Server
{
	/// <summary>
	/// SPT mod metadata (the 5.0 replacement for package.json) plus the web integration marker:
	/// IModBlazorMetadata links this mod's wwwroot (css) and registers its Razor page and MVC
	/// controller with the SPT web server. HomePage adds the card to the SIC mod links section.
	/// </summary>
	public class ModMetadata : IModMetadata, IModBlazorMetadata
	{
		public string ModGuid { get; init; } = "com.animeshit.equipmanager.server";
		public string Name { get; init; } = "Animeshit Equip Manager Server";
		public string Author { get; init; } = "Mitarkov";
		public List<string> Contributors { get; init; } = new List<string>();
		public Version Version { get; init; } = new Version(BuildInfo.Version, false);
		public Range SptVersion { get; init; } = new Range("~5.0.0", false);
		public bool HasPrepatcher { get; init; } = false;
		public List<string> Incompatibilities { get; init; } = new List<string>();
		public Dictionary<string, Range> ModDependencies { get; init; } = new Dictionary<string, Range>();
		public string Url { get; init; } = "";
		public string License { get; init; } = "MIT";

		// IModBlazorMetadata: null WWWRootUrl = serve from the assembly-named wwwroot prefix.
		public string WWWRootUrl { get; init; } = null;
		public string HomePage { get; init; } = "/animeshitequipmanager";
		public string HomePageDescription { get; init; } = "Bot 外观预设卡片 / Bot appearance presets per boss card";
	}
}
