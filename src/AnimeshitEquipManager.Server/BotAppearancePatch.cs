using System;
using System.Reflection;
using SPTarkov.Reflection.Patching;
using SPTarkov.Server.Core.Generators.Bot;
using SPTarkov.Server.Core.Models.Eft.Common.Tables;
using SPTarkov.Server.Core.Models.Spt.Bots;

namespace AnimeshitEquipManager.Server
{
	/// <summary>
	/// Postfix on the server's bot factory: after the bot is generated (customization included),
	/// the configured preset replaces Head / Body / Hands / Feet according to the bot category.
	/// </summary>
	[IgnoreAutoPatch]
	internal sealed class BotAppearancePatch : AbstractPatch
	{
		internal BotAppearancePatch() : base("com.animeshit.equipmanager.server.botappearance")
		{
		}

		protected override MethodBase GetTargetMethod()
		{
			return typeof(BotGenerator).GetMethod(
				nameof(BotGenerator.PrepareAndGenerateBot),
				BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
		}

		[PatchPostfix]
		public static void Postfix(BotBase __result, BotGenerationDetails botGenerationDetails)
		{
			try
			{
				BotAppearanceStore.Apply(__result, botGenerationDetails);
			}
			catch (Exception ex)
			{
				BotAppearanceStore.LogError("[Bot Appearance] postfix failed: " + ex.Message);
			}
		}
	}
}
