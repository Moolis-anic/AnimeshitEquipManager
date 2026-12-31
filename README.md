# Animeshit Equip Manager

**Version:** 2.0.3-beta · **Author:** Mitarkov · **Target:** SPT 5.0.x (verified on 5.0.1)

SPT mod monorepo containing two tracked projects (released together) plus two optional bundled
server mods staged from the ignored `bundled/` folder:

- **Client plugin** (`src/AnimeshitEquipManager`): BepInEx 6 (IL2CPP) plugin that controls
  equipment slot visibility per audience (Player / AI), adds the two-level appearance submenu
  to the equipment right-click menu, exposes the Bot Appearance switch plus the `F7`
  hotkey that opens the web control panel, and unlocks the clothing service tab for the
  bundled Hirohito San trader.
- **Server mod** (`src/AnimeshitEquipManager.Server`): SPT 5.0 server companion that serves
  the bot appearance web control panel (`/animeshitequipmanager`). It reads optional preset
  packs — **GF2 Skin Pack** (28 presets with artwork) and **Animeshit** (38 presets, no
  artwork, placeholder tiles) — and applies the per-card scheme when bots are generated.
  Each pack is optional: present packs are loaded, missing packs are skipped.
- **Bundled SPT 5.0 ports** (`bundled/`, local-only, ignored by git): `Animeshit` (custom
  clothing, heads, items, voices) and `Animeshit_Trader` (Hirohito San trader); built and
  staged into `SPT_Runtime/user/mods/` when the ignored folder exists.

## Repository layout

```text
.
├─ src/
│  ├─ AnimeshitEquipManager/            # client BepInEx plugin
│  └─ AnimeshitEquipManager.Server/     # server mod (Razor web panel)
├─ bundled/                             # ignored: bundled mod sources + assets (local only)
├─ AnimeshitEquipManager.sln            # solution with the two tracked projects
├─ Directory.Build.props                # shared paths + package metadata (version, author)
├─ Directory.Build.targets              # generated BuildInfo.Version from $(Version)
├─ CHANGELOG.md                         # shared changelog
├─ LICENSE                              # MIT
├─ BepInEx/                             # ignored: staged client output (zip root)
└─ SPT_Runtime/                         # ignored: staged server output (zip root)
```

## Requirements

- SPT 5.0.x game folder (verified against 5.0.1) with BepInEx 6 IL2CPP.
- Client runtime dependency: `SPTushonka.Common` in `BepInEx\plugins\sptushonka`.
- Optional preset packs for bot appearance: `GF2 Skin Pack` and/or `Animeshit` in
  `SPT_Runtime\user\mods` (the bundled `Animeshit` port depends on `WTT-ServerCommonLib`).
- .NET 10 SDK (the workspace bundles one under `tools/dotnet-sdk`).

## Build

All shared settings live in `Directory.Build.props`: `GameDir` defaults to
`F:\Games\EscapeFromTarkov`, `StageRoot` defaults to the repository root, `Version` is
`2.0.3-beta` and `Authors`/`Company` are `Mitarkov`.

```powershell
dotnet build AnimeshitEquipManager.sln -c Release -p:DeployLive=false
# or with an explicit game folder:
dotnet build AnimeshitEquipManager.sln -c Release -p:GameDir=D:\EFT -p:DeployLive=false
```

- The server project also builds `bundled\Animeshit` and `bundled\Animeshit_Trader` when the
  ignored `bundled\` folder exists (nothing happens on a clean checkout without it).
- `-p:DeployLive=false` skips copying into the live game folder (use while SPT.Server is
  running); staging under the repository root is still written.
- `-p:CopyBundledAssets=false` skips the ~625 MB Animeshit bundles for quick iteration.
- Do not hardcode version or author in source/project files: both come from
  `Directory.Build.props`.

Build outputs are staged directly under the repository root (mirroring the game folder):

```text
BepInEx\plugins\AnimeshitEquipManager\AnimeshitEquipManager.dll
BepInEx\plugins\AnimeshitEquipManager\lang\{en,chs}.json
SPT_Runtime\user\mods\AnimeshitEquipManager.Server\AnimeshitEquipManager.Server.dll
SPT_Runtime\user\mods\AnimeshitEquipManager.Server\README.md
SPT_Runtime\user\mods\AnimeshitEquipManager.Server\wwwroot\css\app.css
SPT_Runtime\user\mods\Animeshit\Animeshit.dll + db\ + bundles\ + bundles.json
SPT_Runtime\user\mods\Animeshit_Trader\Animeshit_TraderJson.dll + data\
```

Zip the repository-root `BepInEx` and `SPT_Runtime` folders as-is and extract over the game
root.

## Install

Extract the archive over the game root. Server-side usage, web panel, preset packs, cards and
routes are documented in
[`src/AnimeshitEquipManager.Server/README.md`](src/AnimeshitEquipManager.Server/README.md).

## Branches

- `main`: frozen final release for SPT 4.1.6 (`v1.4.0`, tag `spt-4.1.6-final`). Protected:
  no direct pushes, force pushes or deletions; changes arrive through pull requests only.
- `debug`: SPT 5.0 test branch. All active SPT 5.0 development and test builds happen here
  (current test version: `v2.0.3-beta`).

## License

MIT — see [LICENSE](LICENSE).
