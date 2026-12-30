# Animeshit Equip Manager — Server (SPT 5.0)

**Version:** 2.0.3-alpha · **Author:** Mitarkov · **License:** MIT

Server companion of the Animeshit Equip Manager client plugin. Replaces the appearance
(head + outfit) of AI bots when they are generated, following a per-card preset scheme that
is edited in the **web control panel** of the SPT server. Presets are read from the
**GF2 Skin Pack** mod database at startup (head + matching top/bottom pairs).

This project lives in the Animeshit Equip Manager monorepo under
`src/AnimeshitEquipManager.Server`; build, packaging and branch details are in the repository
root `README.md`. This file is copied next to the deployed DLL as the server mod's own guide.

## Requirements

- SPT 5.0.x (verified layout: 5.0.1)
- `GF2 Skin Pack` server mod installed (`db/CustomClothing` + `db/CustomHeads` are the preset
  source, `icons/` provides the preset artwork). Without it presets are empty and bots stay
  vanilla.

## Install

Extract the archive over the game root so the folder ends up at:

```
SPT_Runtime\user\mods\AnimeshitEquipManager.Server\AnimeshitEquipManager.Server.dll
SPT_Runtime\user\mods\AnimeshitEquipManager.Server\wwwroot\css\app.css
SPT_Runtime\user\mods\AnimeshitEquipManager.Server\README.md
```

## Web control panel

Open `http://<server>:<port>/animeshitequipmanager` (also linked from the SIC home page).
The client plugin opens it with the hotkey (default **F7**).

- Cards are bosses/squads/factions. A boss and its followers share one card, so they always
  use the same preset. Card names are bilingual (中文 / English).
- Each card selects: `原版 Vanilla`, `随机 Random` or a preset name (with artwork).
- **Random excludes presets fixed on any card**: the picker shows which card fixes a preset
  and the random tile shows the selectable pool size (e.g. `24/25`).
- Save writes `config.json`; the change applies to the next generated bot.
- Types outside the card table (event/special bots) are listed read-only at the bottom and
  stay vanilla.

## config.json

```json
{
  "enabled": false,
  "cards": {
    "reshala": "vanilla",
    "glukhar": "vanilla",
    "killa": "vanilla",
    "tagilla": "vanilla",
    "shturman": "vanilla",
    "sanitar": "vanilla",
    "kaban": "vanilla",
    "kollontay": "vanilla",
    "zryachiy": "vanilla",
    "partisan": "vanilla",
    "wedge": "vanilla",
    "knight_trio": "vanilla",
    "cultist_squad": "vanilla",
    "scav": "vanilla",
    "usec": "vanilla",
    "bear": "vanilla",
    "black_division": "vanilla"
  }
}
```

Values: `vanilla`, `random` or a preset name. Optional `"gf2Path"` overrides the GF2 folder
(relative to `user/mods` or absolute). A 2.0.2-alpha config with `categories` is migrated
automatically.

## Cards

| Card | 中文 | English | Roles |
|---|---|---|---|
| reshala | 雷沙拉 | Reshala | bossbully, followerbully |
| glukhar | 格鲁哈尔 | Glukhar | bossgluhar, followergluharassault, followergluharscout, followergluharsecurity |
| killa | 基拉 | Killa | bosskilla |
| tagilla | 塔基拉 | Tagilla | bosstagilla |
| shturman | 施图尔曼 | Shturman | bosskojaniy, followerkojaniy |
| sanitar | 赛尼塔 | Sanitar | bosssanitar, followersanitar |
| kaban | 卡班 | Kaban | bossboar, followerboar, followerboarclose1, followerboarclose2, bossboarsniper |
| kollontay | 科隆泰 | Kollontay | bosskolontay, followerkolontayassault, followerkolontaysecurity |
| zryachiy | 兹里亚奇 | Zryachiy | bosszryachiy, followerzryachiy |
| partisan | 游击队 | Partisan | bosspartisan |
| wedge | 楔子 | The Wedge | bosswedge, followerwedgelab |
| knight_trio | 三狗小队 | Knight / Big Pipe / Birdeye | bossknight, followerbigpipe, followerbirdeye |
| cultist_squad | 邪教徒小队 | Cultist Priest / Cultist Warrior | sectantpriest, sectantwarrior |
| scav | 拾荒者 | Scav | assault, marksman, civilian |
| usec | USEC | USEC | pmcusec |
| bear | BEAR | BEAR | pmcbear |
| black_division | 黑色军团 | Black Division | blackdivision |

## Routes

- `GET /animeshit/equipmanager/botpresets` — presets, cards, unassigned types, random pool,
  settings
- `POST /animeshit/equipmanager/botappearance` — `{"enabled": bool}` (used by the client
  plugin; cards are edited in the web panel)
- `GET /animeshit/equipmanager/icon/{preset}/{kind}` — preset artwork (kind: outfit / bottom /
  head) from the icon source pack

## Log lines

- `[Bot Appearance] GF2 source: ...`
- `[Bot Appearance] presets: N (heads=, tops=, bottoms=)`
- `[Bot Appearance] cards=17 roles=36 unassigned=36 web=/animeshitequipmanager`
- `[Bot Appearance] random pool: N/25 (excluded fixed: ...)`
- `[Bot Appearance] card=<id> -> ...`
