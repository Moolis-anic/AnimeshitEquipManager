using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using SPTarkov.DI.Annotations;
using SPTarkov.Server.Core.DI;
using SPTarkov.Server.Core.Models.Common;
using SPTarkov.Server.Core.Models.Utils;
using SPTarkov.Server.Core.Utils;

namespace AnimeshitEquipManager.Server
{
	/// <summary>
	/// HTTP routes used by the client plugin:
	///   GET  /animeshit/equipmanager/botpresets     -> preset catalog + current scheme
	///   POST /animeshit/equipmanager/botappearance  -> replace scheme, persisted to config.json
	/// One route per URL on purpose (GET and POST share no path).
	/// Same StaticRouter pattern as the other SPT 5.0 server mods.
	/// </summary>
	[Injectable(InjectionType.Transient, 2147483647)]
	public sealed class BotAppearanceRouter : StaticRouter
	{
		public BotAppearanceRouter(JsonUtil jsonUtil)
			: base(jsonUtil, new RouteAction[]
			{
				new RouteAction(
					"/animeshit/equipmanager/botpresets",
					(string url, IRequestData info, MongoId sessionId, string output, CancellationToken ct) =>
						new ValueTask<object>(BotAppearanceStore.BuildPresetsJson()),
					null),
				new RouteAction<BotAppearanceRequest>(
					"/animeshit/equipmanager/botappearance",
					(string url, BotAppearanceRequest info, MongoId sessionId, string output, CancellationToken ct) =>
						new ValueTask<string>(BotAppearanceStore.ApplyRequest(info))),
			})
		{
		}
	}
}
