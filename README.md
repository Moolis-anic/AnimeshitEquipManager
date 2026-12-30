# Animeshit Equip Manager

SPT mod monorepo. It contains two projects that are released together:

- **Client plugin** (`src/AnimeshitEquipManager`): BepInEx 6 (IL2CPP) plugin for SPT 5.0.x
  that controls equipment slot visibility per audience (Player / AI) and exposes the bot
  appearance entry in the settings page and via the `F7` hotkey.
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
├─ Directory.Build.props                # shared GameDir / RepoRoot / DistDir
├─ CHANGELOG.md                         # shared client + server changelog
└─ dist/                                # build staging (ignored): ready-to-extract game layout
```

## Requirements

- SPT 5.0.x game folder (verified against 5.0.1) with BepInEx 6 IL2CPP and the client's
  runtime dependencies (`SPTushonka.Common`).
- .NET 10 SDK (the workspace bundles one under `tools/dotnet-sdk`).
- For bot appearance: `GF2 Skin Pack` server mod installed in SPT.

## Build

`Directory.Build.props` defaults `GameDir` to `F:\Games\EscapeFromTarkov` and `DistDir` to
`<repo>/dist`. Override `GameDir` when the game is installed elsewhere:

```powershell
dotnet build AnimeshitEquipManager.sln -c Release -p:DeployLive=false
# or with an explicit game folder:
dotnet build AnimeshitEquipManager.sln -c Release -p:GameDir=D:\EFT -p:DeployLive=false
```

Build outputs:

- Client: `src/AnimeshitEquipManager/bin/Release/AnimeshitEquipManager.dll`, deployed to
  `$(GameDir)\BepInEx\plugins\AnimeshitEquipManager` and staged in `dist/BepInEx/plugins/...`.
- Server: `src/AnimeshitEquipManager.Server/bin/Release/AnimeshitEquipManager.Server.dll`,
  deployed live to `$(GameDir)\SPT_Runtime\user\mods\AnimeshitEquipManager.Server` (skip the
  live copy with `-p:DeployLive=false` while the server is running) and staged in
  `dist/SPT_Runtime/user/mods/AnimeshitEquipManager.Server/...`.

`dist/` is zipped as-is and extracted over the game root.

## Branches

- `main`: frozen final release for SPT 4.1.6 (`v1.4.0`, tag `spt-4.1.6-final`). Protected:
  no direct pushes, force pushes or deletions; changes arrive through pull requests only.
- `debug`: SPT 5.0 test branch. All active SPT 5.0 development and test builds happen here
  (current test version: `v2.0.3-alpha`).
