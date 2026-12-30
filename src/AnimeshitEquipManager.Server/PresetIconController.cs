using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace AnimeshitEquipManager.Server
{
	/// <summary>
	/// Serves preset artwork for the web panel: GET /animeshit/equipmanager/icon/{preset}/{kind}
	/// where kind is "outfit" (topId icon), "bottom" (bottomId icon) or "head".
	/// Files are read from the active icon source pack (GF2 Skin Pack icons folder today);
	/// a future pack implementation only changes BotAppearanceStore.ResolveIconFile.
	/// </summary>
	[ApiController]
	[AllowAnonymous]
	public sealed class PresetIconController : ControllerBase
	{
		[HttpGet("/animeshit/equipmanager/icon/{preset}/{kind}")]
		public IActionResult GetIcon(string preset, string kind)
		{
			string path;
			try
			{
				path = BotAppearanceStore.ResolveIconFile(preset, kind);
			}
			catch
			{
				path = null;
			}
			if (string.IsNullOrEmpty(path)) return NotFound();
			return PhysicalFile(path, "image/png");
		}
	}
}
