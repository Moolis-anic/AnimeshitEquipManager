# Changelog

All notable changes to this project are documented in this file.

The format is based on [Keep a Changelog](https://keepachangelog.com/en/1.1.0/),
and this project adheres to [Semantic Versioning](https://semver.org/spec/v2.0.0.html).

## [2.0.3-alpha] - 2026-12-29

### Added

- Web control panel served by the server mod: `http://<server>:<port>/animeshitequipmanager`
  (`IModBlazorMetadata` + Razor page + `wwwroot/css/app.css`, linked from the SIC home page).
  Boss and its followers share one bilingual card (17 cards / 36 bot types): 雷沙拉 Reshala,
  格鲁哈尔 Glukhar, 基拉 Killa, 塔基拉 Tagilla, 施图尔曼 Shturman, 赛尼塔 Sanitar, 卡班 Kaban,
  科隆泰 Kollontay, 兹里亚奇 Zryachiy, 游击队 Partisan, 楔子 The Wedge, 三狗小队 Knight / Big
  Pipe / Birdeye, 邪教徒小队 Cultist Priest / Cultist Warrior, 拾荒者 Scav, USEC, BEAR,
  黑色军团 Black Division. Each card picks `原版 vanilla`, `随机 random` or a preset with
  artwork from the GF2 Skin Pack icons; changes are held as a draft until Save.
- Random picks exclude presets fixed on any other card (the picker marks them "已固定：XX",
  the random tile shows the selectable pool size); an empty pool falls back to vanilla with a
  warning.
- `GET /animeshit/equipmanager/icon/{preset}/{kind}` (kind: outfit / bottom / head) serves
  preset artwork; an icon source abstraction keeps room for a future Animeshit pack.
- `config.json` switched to per-card assignments `"cards": { "<cardId>": "vanilla|random|<preset>" }`;
  a 2.0.2-alpha `categories` config is migrated automatically (boss > follower, pmc -> usec/bear,
  scav -> scav card). The 36 event/special types outside the card table are listed read-only on
  the page and stay vanilla.

### Changed

- Bot Appearance in the BepInEx settings page is reduced to `Enabled` and `OpenPanelKey`
  (default **F7**). The 2.0.2-alpha per-category dropdowns and the client-side preset catalog
  are removed and old config keys are cleaned up on load. The hotkey opens the web panel in the
  browser through the server address; `Enabled` mirrors the server-side switch on startup and
  only posts on user change.
- `POST /animeshit/equipmanager/botappearance` now only accepts `{"enabled": bool}`;
  `GET .../botpresets` returns presets, cards, unassigned types, random pool and settings.
- Language bundles: en.json mirrors the trimmed chs.json; the bot section keeps
  `GroupBotAppearance`, `LabelBotEnabled`, `DescBotEnabled` and adds `LabelBotOpenPanel`,
  `DescBotOpenPanel`.

## [2.0.2-alpha] - 2026-12-29

### Added

- Second settings section **Bot Appearance / 机器人外观** (AI bot model control): one master
  switch plus one dropdown per bot category (`PMC`, `Scav`, `Boss`, `Follower`, `Raider`,
  `Other`). Each dropdown offers `vanilla` (keep the generated model), `random` (random preset
  per bot) and every preset name found in the GF2 Skin Pack database.
- New server companion mod `AnimeshitEquipManager.Server` (SPT 5.0, `IModMetadata` +
  `[Injectable] IOnLoad` like GF2 Skin Pack):
  - reads GF2 Skin Pack `db/CustomClothing/*.json` + `db/CustomHeads/*.json` at startup and
    pairs each head with its matching top (Body + Hands) and bottom (Feet) by character name
    (`Top/Bottom/Head` and `upper/lower` suffixes stripped) into presets; unpaired entries are
    logged. 25 presets from the shipped GF2 data (incl. `Mityl upper/lower`).
  - postfix on `BotGenerator.PrepareAndGenerateBot` replaces `Customization.Head/Body/Hands/Feet`
    (`MongoId?`) according to the selected category scheme; voice and dog tag stay vanilla.
  - `GET /animeshit/equipmanager/botpresets`, `GET/POST /animeshit/equipmanager/botappearance`
    (`StaticRouter`, same pattern as MoreCheckmarksBackend). Scheme is persisted to
    `config.json` in the server mod folder.
- Client keeps the same preset list locally (reads the GF2 db files from
  `SPT_Runtime/user/mods/GF2 Skin Pack/db`) and POSTs the scheme to the server module on
  startup and on every change via `SPTushonka.Common.Http.RequestHandler` (SPT 5.0's
  replacement for SPT.Common.Http).
- Build output now stages `dist/BepInEx/...` (client) and `dist/SPT_Runtime/...` (server) so
  the whole `dist/` folder can be zipped and extracted over a game root.

## [2.0.1] - 2026-12-29

### Fixed

- Language bundles failed to parse under IL2CPP: `JsonConvert.DeserializeObject<T>` on the
  interop Newtonsoft assembly throws on plugin-defined types (generic method store). The
  language files are now read by a self-contained JSON reader and the Newtonsoft reference is
  gone. Both EN and ZH now load, so the language dropdown applies to the right-click menu and
  the settings page.
- Settings page localization: the config definitions are stable ASCII section/key names and the
  displayed labels are localized through `DisplayNameAttribute` / `CategoryAttribute` /
  `DescriptionAttribute` tags (plus a named `ConfigurationManagerAttributes` for order), so the
  config file layout never changes with the language. Switching the language rebinds the
  entries with the new labels and asks BetterBepInEx to rebuild its cached settings model on
  the next menu open.

### Changed

- Right-click menu is now two-level: one entry labelled with the equipment slot
  (Backpack / 背包, Headwear / 头盔, ...) opens a native submenu with
  `Show/Hide Player Appearance` and `Show/Hide AI Appearance` entries reflecting the
  current state. The submenu uses the game's own `BaseEmptyContextInteractions` as a
  dynamic-only context (instantiating the abstract `ContextInteractions<EItemInfoButton>` base
  directly made the native `Redraw` throw `EntryPointNotFoundException`), opens on pointer
  enter via `SetSubInteractions`, and the level-1 dynamic button is captured from
  `CreateDynamicContextButton` to anchor the submenu and show its arrow.
- Startup binds the language switch before the other settings so they are created with the
  active language labels.

## [2.0.0] - 2026-12-29

### Changed (SPT 5.0.1 / IL2CPP port)

- Ported to the IL2CPP build of the game (SPT 5.0.1, BepInEx 6 IL2CPP, .NET 10). The plugin is
  now a `BasePlugin` with a driver component for the per-frame update; the SDK-style project
  compiles with the bundled dotnet-sdk and deploys itself to `BepInEx\plugins\AnimeshitEquipManager`.
- Game API adaptation: `Player.Init` no longer carries an `aiControlled` flag (bots are read from
  `Player.IsAI`), IL2CPP interop types use `TryCast` instead of `is`/`as`, renderer arrays are
  `Il2CppReferenceArray`, and the context menu constructor takes all six arguments explicitly.
- The hide pipeline itself is unchanged: event-driven dirty tracking, per-audience and per-slot
  render target capture (`forceRenderingOff`), the pending-model watch and the configurable
  safety net.

### Suspended

- Teammate equipment management is suspended for this version: PitFireTeam has not been ported
  to SPT 5.0.1. The teammate detection, follower recruitment patch, profile wrapper patch and
  avatar icon stripping are removed. Stored Teammate bits are kept in the config file and are
  ignored at runtime (no refresh, no log). Teammates (bots) follow the AI settings.
- The AI appearance (botskin) module is removed from this build; it is planned to return as a
  separate section in a later version.

### Removed

- Pitch-specific diagnostics for teammate profile sources and the avatar icon request patch.

## [1.4.0] - 2026-11-21

### Added

- Master switch `General.Enabled` (default on) for the equipment display features. Turning
  it off restores every hidden model immediately and stops the slot hiding, the right-click
  toggles and the avatar icon stripping; turning it back on re-applies the current
  configuration at once, without a restart.
- The switch gates only the visible effects. Tracking and the ownership caches keep running
  while it is off (event-driven, no steady-state cost), so a mid-raid off/on flip
  re-classifies players and teammates correctly on re-enable. The AI appearance (botskin)
  settings keep their own independent switch and are not affected.

## [1.3.0] - 2026-11-16

### Changed (event-driven visibility)

- Tracked slot views now carry a resolved-audience cache and a dirty set. A view is fully
  re-resolved only when something actually changed it: creation, a model rebuild, a
  configuration toggle, a player or teammate registration. A clean view returns its cached
  audience without touching reflection, Unity or the log.
- The periodic in-raid refresh is gone. `Reconcile` now only watches slot models that were
  still loading when they were hidden (bounded, per-frame) and runs a low-frequency safety
  net that re-forces the captured renderers of hidden views - no resolution, no hierarchy
  walks, no allocation. The frame cost of the steady state is two integer comparisons.
- Safety net interval is configurable: `Diagnostics.SafetyNetIntervalMs` with 2000 / 5000 /
  10000 / 0 (off), default 10000.
- Events that replace the polls: the PitFireTeam follower recruitment
  (`BossPlayers.AddBotFollower` postfix) reclassifies a freshly recruited teammate
  immediately; the first successful teammate-profile discovery and every new
  `OtherPlayerProfile` registration refresh the tracked views once. The recruitment patch
  resolves its target by name; if pitTeam renames the method the patch logs a warning and
  reclassification waits for the next registration event instead.
- `RegisterExternalOwner` now reports whether it changed a cached audience, so the profile
  patch only refreshes views when an audience actually flipped.
- The pending-model watch list no longer allocates per frame; the unknown-retry cadence
  bookkeeping (`UnknownSince`, fast/slow reconcile intervals, per-view re-assert throttle)
  is removed along with the polling it served.

## [1.2.3] - 2026-11-16

### Changed (performance)

- `AudienceOfPlayer` checks the profile-owner cache before the reflective teammate scans, so
  settled players cost dictionary lookups instead of running the follower scans on every
  reconcile pass of every tracked model.
- `PitTeamInterop.IsTeammate` caches a failed full scan per player for two seconds; a
  recruited teammate is still matched instantly through the follower dictionary key, and the
  singleton read is cached for one second.
- The hidden-slot re-assertion no longer walks the model hierarchy per view per pass. The
  first pass captures the renderer states (hierarchy walk), later passes only re-force the
  captured renderers, and even that is throttled to one run per view per 500 ms.
- Unknown views are retried at the fast cadence for 5 s and then drop to the slow cadence
  instead of keeping every pass at ten per second forever.
- Per-resolution `[Owners]` / `[Visibility]` diagnostic lines are now behind the new
  `Diagnostics.VerboseLogging` config entry (default off). The startup line, teammate
  registration lines and avatar strip lines are always printed.

## [1.2.2] - 2026-11-16

### Fixed

- Squad roster portraits and the teammate profile window were unclassified (audience Unknown)
  until a raid happened to cache the equipment ids: PitFireTeam builds them from an
  `OtherPlayerProfile` that only lives inside the building coroutine
  (`Session.GetOtherPlayerProfile` → `new OtherPlayerProfile(descriptor)` →
  `PlayerIconRequest(profile.Equipment, ...)`), so the profile is never reachable through the
  plugin's stored object graph. This is why an avatar only refreshed after the teammate's
  equipment was changed and saved, which re-issued the icon request once the raid-side cache
  could resolve the owner.
- A constructor postfix on `EFT.OtherPlayerProfile(OtherPlayerProfileDescriptor)` now
  registers the wrapped equipment as Teammate-owned the moment it is built, before the
  portrait request and the profile window model consume it. One choke point covers the squad
  roster portraits, the hiring preview and the profile window (`ViewedProfile`). Guarded on
  PitFireTeam being loaded; an AI classification that raced ahead is replaced by the stronger
  profile evidence.

### Notes

- Verified against the 1.2.1 log: clock overflow confirmed negative (`[Clock]
  rawTickCount=-270358718`), teammate discovery healthy (`sources=87, complete=True`), raid
  teammates all resolved `Teammate via=livePlayer`, and `[Icon] stripped` fired only for the
  post-save re-request described above.

## [1.2.1] - 2026-11-15

### Fixed

- All throttles now use a plugin-relative millisecond clock. `Environment.TickCount` turns
  negative roughly 24.9 days after the machine boots; comparing it with a zero-initialized
  "last tick" makes `now - last` negative forever, so teammate profile discovery, the
  continuous re-assertion of hidden slots and the language poll silently stopped running.
  On such a session the teammate profile window resolved as the local player, config toggles
  never reached an existing model, and avatar icons were never stripped.
- Reconciliation and teammate discovery no longer sit behind the language poll's throttle in
  `Update`. Each poll owns its own throttle, so one stalled gate cannot starve the others.

### Added

- The startup line prints the raw `Environment.TickCount` and the plugin-relative clock value;
  `[Heartbeat]` confirms the component is ticking at all.
- One bounded `[Owners]` line per distinct audience resolution, showing the resolution path
  (`isYourPlayer` / `livePlayer` / `sessionEquipment` / `teammateEquipment` /
  `profileChain` / `unresolved`), the equipment and profile ids, and the number of discovered
  PitFireTeam profile sources.

### Notes

- Runtime verification of the squad profile window, the squad roster avatars and in-raid
  teammates is still pending. `[Clock]`, `[PitTeamInterop] teammate profile sources=`,
  `[Owners]` and `[Icon]` are the checkpoints in `BepInEx/LogOutput.log`.

[1.2.1]: ../../releases/tag/v1.2.1

## [1.2.0] - 2026-11-14

### Fixed

- AI and teammate gear no longer influence each other: the AI classification learned at
  `Player.Init` is never written into the profile or equipment caches, so a teammate that was
  misclassified while PitFireTeam was not ready yet cannot poison later previews.
- A teammate keeps its audience while a raid winds down or a body outlives the follower list;
  the last known audience is consulted before the leftover AI classification.
- Teammate recognition now also scans `BossPlayers._followers` and the pending-follower set
  (`_shallBeFollower`), which closes the recruitment race where a follower was still rendered
  as AI and the matching gear appeared while it should be hidden.
- Slot models that load asynchronously are now re-applied every frame until their renderers
  have been captured, so freshly loaded gear can no longer render visibly for a frame or more.
- Avatar icons (the PitFireTeam squad roster portraits) follow the hidden slots: the equipment
  passed to `PlayerIconRequest` is replaced with a clone that has the hidden slots removed,
  which changes the icon hash and forces a clean re-render instead of reusing a cached sprite
  that still shows the gear. The original equipment and its cache entry stay intact.
- The teammate profile window resolution now also handles equipment rendered without a
  SlotView through the same audience resolution.

### Known issues

- An avatar in the PitFireTeam teammate list can still show slots that should be hidden when
  the owner's audience cannot be resolved from the equipment alone (1.2.0 covers it when the
  gear is known from a raid, the session, or a loaded teammate profile). If a case remains,
  enable the plugin log and trace the missing "[Icon]" line.
- The teammate profile window model may stay unresponsive to toggles in some sessions; the
  cause is expected to be an unresolved audience for the window's equipment and needs a
  runtime log to confirm before further changes.

[1.2.0]: ../../releases/tag/v1.2.0

## [1.1.0] - 2026-10-05

### Added

- Single multi-select config group (`Equipment Slot` / `装备插槽`): one row per slot with
  `Player` / `AI` / `Teammate` checkboxes. A ticked audience means the slot is hidden for that
  audience, so ticking all three hides it for everyone.
- The Teammate checkboxes are always present, whether PitFireTeam is installed or not.
- Preview models are covered as well: inventory paper-doll, Hideout character, other-player profile
  screens (including the PitFireTeam teammate profile), side selection and squad previews.
- PitFireTeam teammate detection: the follower list during a raid, and teammate profile ownership in
  the menu, so a teammate is recognised by the equipment it renders.
- Gear context menu entries to toggle each audience for the equipped item.
- Automatic config migration: values from the old per-audience groups and from the legacy
  `[Slot Visibility]` section are merged into the new layout, and the stale sections are removed.
- English and Chinese localization (`lang/en.json`, `lang/chs.json`).

### Changed

- Configuration layout: three per-audience groups with 24 boolean entries became a single group with
  eight multi-select entries.
- Hidden state is re-asserted continuously (re-checked within 100 ms), so a model rebuild or re-sync
  can no longer restore renderers that have to stay hidden.
- Logging is quiet by default: one config summary line at startup, one line per
  (slot, audience, equipment), and a single "resolved" transition line per preview. Diagnostic
  fields and unrelated previews are no longer logged.

### Fixed

- Hideout and inventory paper-doll previews apply the saved settings without entering a raid first.
- The teammate profile window and the side selection / squad previews follow the Teammate checkboxes.
- Renaming the config group after a game language change no longer loses values or creates
  duplicate sections.
- A teammate is no longer classified as AI while PitFireTeam's follower list is not ready yet: the
  loaded teammate profiles are consulted as well, and AI is no longer remembered for an equipment,
  so a teammate preview can no longer inherit AI and keep the slots that only AI is meant to show.
- The profile behind an equipment is also looked up by member type, which covers inventory
  controllers that expose it under a different name.
- Teammate profiles kept in collections (`List<Profile>`, `Dictionary<...>`) are discovered too,
  which the pre-raid squad preview depends on.

### Known issues

- An avatar in the PitFireTeam teammate list can still show slots that should be hidden. That screen
  does not produce any plugin log, so the case is parked until it can be traced.

[1.1.0]: ../../releases/tag/v1.1.0
