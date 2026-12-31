using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace AnimeshitEquipManager.Server
{
	/// <summary>
	/// Serves GF2 preset artwork for the web panel:
	///   GET /animeshit/equipmanager/icon/{source}/{slug}/{kind}   (source = gf2)
	///   GET /animeshit/equipmanager/icon/{name}/{kind}            (legacy GF2 display name)
	/// kind is "outfit" (topId icon), "bottom" (bottomId icon) or "head".
	/// Animeshit presets have no artwork; their tiles are rendered as placeholder blocks and
	/// never request this route.
	/// </summary>
	[ApiController]
	[AllowAnonymous]
	public sealed class PresetIconController : ControllerBase
	{
		[HttpGet("/animeshit/equipmanager/icon/{source}/{slug}/{kind}")]
		public IActionResult GetIcon(string source, string slug, string kind)
		{
			string path;
			try
			{
				path = BotAppearanceStore.ResolvePresetIconFile(source, slug, kind);
			}
			catch
			{
				path = null;
			}
			if (string.IsNullOrEmpty(path)) return NotFound();
			return PhysicalFile(path, "image/png");
		}

		[HttpGet("/animeshit/equipmanager/icon/{name}/{kind}")]
		public IActionResult GetLegacyIcon(string name, string kind)
		{
			string path;
			try
			{
				path = BotAppearanceStore.ResolveIconFile(name, kind);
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
