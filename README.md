# Animeshit Equip Manager

**Version:** 2.0.3-alpha · **Author:** Mitarkov · **Target:** SPT 5.0.x (verified on 5.0.1)

SPT mod monorepo containing two projects that are released together:

- **Client plugin** (`src/AnimeshitEquipManager`): BepInEx 6 (IL2CPP) plugin that controls
  equipment slot visibility per audience (Player / AI), adds the two-level appearance submenu
  to the equipment right-click menu, and exposes the Bot Appearance switch plus the `F7`
  hotkey that opens the web control panel.
- **Server mod** (`src/AnimeshitEquipManager.Server`): SPT 5.0 server companion that serves
  the bot appearance web control panel (`/animeshitequipmanager`), stores per-card presets
  from the GF2 Skin Pack and applies them when bots are generated.

## Repository layout

```text
.
├─ src/
│  ├─ AnimeshitEquipManager/            # client BepInEx plugin
│  └─ AnimeshitEquipManager.Server/     # server mod (Razor web panel)
├─ AnimeshitEquipManager.sln            # solution with both projects
├─ Directory.Build.props                # shared paths + package metadata (version, author)
├─ Directory.Build.targets              # generated BuildInfo.Version from $(Version)
├─ CHANGELOG.md                         # shared client + server changelog
├─ LICENSE                              # MIT
└─ dist/                                # build staging (ignored): ready-to-extract game layout
```

## Requirements

- SPT 5.0.x game folder (verified against 5.0.1) with BepInEx 6 IL2CPP.
- Client runtime dependency: `SPTushonka.Common` in `BepInEx\plugins\sptushonka`.
- Server mod requirement for bot appearance: `GF2 Skin Pack` server mod installed in SPT.
- .NET 10 SDK (the workspace bundles one under `tools/dotnet-sdk`).

## Build

All shared settings live in `Directory.Build.props`: `GameDir` defaults to
`F:\Games\EscapeFromTarkov`, `DistDir` defaults to `<repo>/dist`, `Version` is `2.0.3-alpha`
and `Authors`/`Company` are `Mitarkov`.

```powershell
dotnet build AnimeshitEquipManager.sln -c Release -p:DeployLive=false
# or with an explicit game folder:
dotnet build AnimeshitEquipManager.sln -c Release -p:GameDir=D:\EFT -p:DeployLive=false
```

- `-p:DeployLive=false` skips copying the server DLL into the live
  `SPT_Runtime\user\mods\AnimeshitEquipManager.Server` folder (use while the server is running).
- Do not hardcode version or author in source/project files: both come from
  `Directory.Build.props` (`BuildInfo.Version`, assembly metadata, server `ModMetadata`).

Build outputs:

- Client: `src/AnimeshitEquipManager/bin/<Configuration>/AnimeshitEquipManager.dll`,
  deployed to `$(GameDir)\BepInEx\plugins\AnimeshitEquipManager` and staged in
  `dist/BepInEx/plugins/AnimeshitEquipManager/`.
- Server: `src/AnimeshitEquipManager.Server/bin/<Configuration>/AnimeshitEquipManager.Server.dll`,
  staged in `dist/SPT_Runtime/user/mods/AnimeshitEquipManager.Server/` (with `README.md` and
  `wwwroot/`).

`dist/` is zipped as-is and extracted over the game root.

## Install

Extract the `dist/` archive over the game root. The resulting layout is:

```text
BepInEx\plugins\AnimeshitEquipManager\AnimeshitEquipManager.dll
BepInEx\plugins\AnimeshitEquipManager\lang\{en,chs}.json
SPT_Runtime\user\mods\AnimeshitEquipManager.Server\AnimeshitEquipManager.Server.dll
SPT_Runtime\user\mods\AnimeshitEquipManager.Server\README.md
SPT_Runtime\user\mods\AnimeshitEquipManager.Server\wwwroot\css\app.css
```

Server-side usage, web panel, preset cards and routes are documented in
[`src/AnimeshitEquipManager.Server/README.md`](src/AnimeshitEquipManager.Server/README.md).

## Branches

- `main`: frozen final release for SPT 4.1.6 (`v1.4.0`, tag `spt-4.1.6-final`). Protected:
  no direct pushes, force pushes or deletions; changes arrive through pull requests only.
- `debug`: SPT 5.0 test branch. All active SPT 5.0 development and test builds happen here
  (current test version: `v2.0.3-alpha`).

## License

MIT — see [LICENSE](LICENSE).
