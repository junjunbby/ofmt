# OFMT – Onyx Fortnite Modding Tool

[![CI (Windows)](https://github.com/junjunbby/ofmt/actions/workflows/ci.yml/badge.svg)](https://github.com/junjunbby/ofmt/actions/workflows/ci.yml)

OFMT is a local Windows modding workbench for **Fortnite 14.60** assets and Unreal Engine 4.26 cooking. It combines a WinUI 3 desktop app (`ofmt.exe`) with a command-line tool (`ofmt.exe` / `ofmt.dll`) for inspecting, editing, cooking, packaging and testing local asset copies.

> **Preview:** [`docs/screenshots/00-asset-library.png`](docs/screenshots/00-asset-library.png) is a rendered preview of the OFMT UI (not a real app screenshot). All preview PNGs carry OFMT branding and the label `RENDERED PREVIEW · NOT THE REAL APP`; the static renderer lives in [`tools/screenshot-renderer/`](tools/screenshot-renderer/README.md). See [`docs/screenshots/README.md`](docs/screenshots/README.md) for all views and how they were generated.

OFMT works only on local files that you provide. Original files are never overwritten in place. The repository contains **no Fortnite or Epic assets, no AES keys and no game files**.

## Features

- **Asset Library** – catalog local `.uasset`/`.uexp` files, meshes and textures; browse, search, preview and export.
- **Item Studio** – scan items and weapons, read and edit properties, compare diffs, create and link DataTables, cook with Unreal Engine 4.26, build mod packages (classic `.pak` or IoStore via `retoc`) and deploy them to a local test build.
- **UAsset Workbench** – read and write `.uasset`/`.uexp` files with tree, JSON, header, names, imports, exports and container views. Includes DataTable creation and editing, CSV/JSON table tools, validation, asset diff, batch reference replacement, clipboard copy/paste, undo/redo and `.usmap` patch/compare/check tools.
- **Raw Assets / Cooking** – edit raw textures, sounds and meshes, save import settings in `.ofmtraw.json` sidecars, run the Unreal Python import + cook + package pipeline, manage a cooked raw-asset library, and convert/pack IoStore and Legacy containers with `retoc`.
- **Mod Tools** – bundled `repak` and `retoc`, Locres viewer/editor, DataTable grid, texture conversion with normal flip, sound conversion with optional `vgmstream-cli`, asset/build diff, Blender PSK/PSA → FBX conversion, cook queue, JSON physics-asset generation, and Fortnite/Retrac installation detection with direct install/rollback.
- **Safe by default** – original assets are backed up; existing deploy targets are not overwritten; repair/migration and read-back checks report concrete blockers instead of faking results.

## Requirements

- **Windows 10/11 x64** for the WinUI app and WebView2 viewport.
- **.NET 10 SDK** – <https://dotnet.microsoft.com/download>
- **Microsoft Edge WebView2 Runtime** (usually installed with Windows 10/11).
- **Unreal Engine 4.26** for cooking Models/Sounds/Textures (Fortnite 14.60 is based on UE 4.26).
- Optional tools depending on your workflow: **FModel** (asset export), **UAssetGUI** (visual asset editing), **Blender** (FBX export/verification and PSK/PSA conversion), **retoc** and **repak** (largely bundled), and **vgmstream-cli** for extra sound formats. Paths can be set in **Settings → Paths & Tools** or through `OFMT_*` environment variables.

## Download

The [latest release](https://github.com/junjunbby/ofmt/releases) contains one file: **`ofmt.exe`**. It is a self-contained Windows x64 single-file build of the OFMT desktop app; no installer and no separate DLLs are needed. Run it directly; on first start, the app extracts its runtime to a temporary folder, and bundled tools (`repak`, `retoc`) are extracted on first use. The prebuilt executable does not require the .NET SDK.

Requirements for the prebuilt executable: Windows 10/11 x64 and the Microsoft Edge WebView2 Runtime.

## Build and Run

From the repository root (where `OFMT.slnx` lives):

```powershell
# Build the full solution (Windows)
dotnet build OFMT.slnx -c Release

# Run the desktop app
dotnet run --project src/Ofmt.App/Ofmt.App.csproj -c Release

# Run the CLI
dotnet src/Ofmt.Cli/bin/Release/net10.0-windows/ofmt.dll --help
```

The built app executable is `ofmt.exe` (for example under `src/Ofmt.App/bin/.../ofmt.exe`), and the CLI produces `ofmt.exe` / `ofmt.dll` under `src/Ofmt.Cli/bin/.../`.

On Windows, one command builds the solution, runs engine-independent CLI self-tests and checks paths:

```powershell
scripts\windows-smoke.cmd
```

### Tests

```powershell
dotnet test tests/Ofmt.Tests/Ofmt.Tests.csproj -c Release
```

On non-Windows hosts add `-p:EnableWindowsTargeting=true`. The test suite includes engine-independent checks for the UAsset workbench, raw cooking/retoc pipeline, item/weapon building, CLI self-tests and branding/settings migration. The process-runner tests start a native long-running process on both Windows and Linux. The five Assimp-based FBX/glTF/pipeline tests run fully on Windows; on machines where the bundled native Assimp library cannot be loaded (for example an older Linux glibc), they are reported as skipped with the concrete loader error instead of failing.

## CI, Builds and Releases

- `.github/workflows/ci.yml` runs on `windows-latest` for pushes to `main`, pull requests and manual dispatch: restore, build the complete solution (WinUI app, CLI, libraries, tests), run the xUnit suite, verify `ofmt.exe` and upload the app output as the `ofmt-win-x64` artifact together with the test results. No custom secrets are needed.
- `.github/workflows/release.yml` runs for version tags (`v*`) or manual dispatch with a tag: it restores and publishes the WinUI app as a self-contained single-file `win-x64` executable, verifies that the publish folder contains exactly one file (`ofmt.exe`), and attaches `ofmt.exe` to the GitHub release.
- Local Windows equivalent: `powershell -NoProfile -ExecutionPolicy Bypass -File scripts\build-release.ps1` publishes the same single-file executable to `release\ofmt.exe`.

## Settings, Data Folder and Legacy Migration

- Settings: `%LOCALAPPDATA%\OFMT\settings.json`
- Data root: `%LOCALAPPDATA%\OFMT\` (logs `ofmt-YYYYMMDD.log`, catalog, thumbnails, viewport runtime, exports, `weapon_mods`, extracted `Tools`, etc.)
- The UI and CLI share the same settings file.
- **Legacy compatibility (deliberately kept):** the one-time migration from `OnyxStudio`/`S9Studio`, the read-only `ONYXSTUDIO_*` environment fallback and the `.onyxraw.json` sidecar read fallback stay so existing installations keep their settings and assets. Details and removal conditions are in [`docs/LEGACY_COMPATIBILITY.md`](docs/LEGACY_COMPATIBILITY.md). The obsolete `ONYXSTUDIO_STAGE` Blender protocol fallback was removed because the shipped script only emits `OFMT_STAGE`.

On first start OFMT migrates local data automatically:

1. Missing files from `%LOCALAPPDATA%\OnyxStudio\` (previous name) are copied first, including `settings.json` and extracted `Tools`.
2. Missing files from the older `%LOCALAPPDATA%\S9Studio\` are copied next.
3. Existing files in `%LOCALAPPDATA%\OFMT\` are **never overwritten**; old folders stay untouched. Regenerable `webview2`/`viewport-runtime` caches are skipped.
4. The marker `.migrated-from-legacy` is written only after every copy succeeds; failed copies are retried on the next start.

Environment variables use the `OFMT_*` prefix (for example `OFMT_BLENDER`, `OFMT_UASSETGUI`, `OFMT_FMODEL`, `OFMT_REPAK`, `OFMT_RETOC`, `OFMT_UE423`, `OFMT_UE_ROOT`, `OFMT_UNREAL_EDITOR`, `OFMT_FORTNITE_PATH`, `OFMT_RETRAC_MODS`, `OFMT_DESCRIPTIONS`, `OFMT_VGMSTREAM`). The old `ONYXSTUDIO_*` variables and the generic `FORTNITE_PATH`, `RETRAC_MODS_PATH`, `UE4_ROOT`, `UNREAL_ENGINE_PATH` and `VGMSTREAM_PATH` variables are still read as fallbacks.

Existing raw-asset sidecars named `<file>.onyxraw.json` are still read and are rewritten as `<file>.ofmtraw.json` on save.

## Documentation

- **[Complete guide from zero (Fortnite 14.60)](docs/COMPLETE_GUIDE.md)** – installation, paths, 14.60 build, export, cooking, Item Studio, UAsset Workbench, DataTables, build/deploy and troubleshooting.
- **[Windows test checklist](docs/WINDOWS_TEST_CHECKLIST.md)** – automated script and manual checklist for the PC-only checks (points 1, 3, 4, 5).
- **[Legacy compatibility](docs/LEGACY_COMPATIBILITY.md)** – which old Onyx/S9 paths stay on purpose, why, and when they can be removed.
- **[14.60 technical assessment and research](docs/PHASE1_TECHNICAL_ASSESSMENT.md)**
- [Raw Assets / Cooking and retoc](docs/RAW_ASSETS_AND_RETOC.md)
- [UAsset Workbench features](docs/UASSET_WORKBENCH_FEATURES.md)
- [Weapon modding](docs/PHASE4_WEAPON_MODDING.md) and [Item Studio](docs/PHASE5_ITEM_STUDIO.md)
- [Custom items: CID/EID/HID/HS/CP, montages, sound cues and AssetRegistry.bin](docs/CUSTOM_ITEMS.md)
- [UAssetGUI parity and property types](docs/UASSETGUI_PARITY.md)
- [Troubleshooting](docs/TROUBLESHOOTING.md) and [Windows smoke test](docs/WINDOWS_SMOKE_TEST.md)
- [Design system](docs/DESIGN_SYSTEM.md)
- [Third-party notices](docs/THIRD_PARTY_NOTICES.md)

## Repository Layout

| Path | Purpose |
|---|---|
| `OFMT.slnx` | Main solution (11 `src/Ofmt.*` projects, tests and tools) |
| `src/Ofmt.App` | WinUI 3 desktop application |
| `src/Ofmt.Cli` | Command-line interface (`ofmt.exe` / `ofmt.dll`) |
| `src/Ofmt.Core` | Shared models, identity (`OFMT`, data-folder names, env fallback) |
| `src/Ofmt.Infrastructure` | Settings, legacy data migration, logging, Blender/Unreal probes |
| `src/Ofmt.Assets`, `src/Ofmt.Mesh`, `src/Ofmt.Textures`, `src/Ofmt.Pipeline` | Asset catalog, importers, texture services and prototype pipeline |
| `src/Ofmt.Weapons`, `src/Ofmt.Runtime`, `src/Ofmt.AppLogic` | Weapon/item modding, UAsset workbench, raw cooking, retoc, mod tools |
| `tests/Ofmt.Tests` | xUnit test suite (including branding/migration tests) |
| `tools/Ofmt.*` | Fixture and test-asset generators |
| `assets/test` | Generated synthetic test fixtures and two FBX export fixtures under `assets/test/fbx/` (no game assets) |
| `docs` | Guides, notices and rendered previews (`docs/screenshots/`, regenerated with OFMT branding) |
| `tools/screenshot-renderer` | Static HTML/CSS preview renderer for the docs screenshots |
| `UAssetAPI/UAssetAPI` | Required MIT-licensed UAssetAPI source (upstream test/benchmark/docs trees are not included) |
| `.github/workflows` | Windows CI and win-x64 release workflows |
| `scripts` | Windows smoke test and local release build script |

## License and Credits

- OFMT is licensed under the **MIT License**; see [`LICENSE`](LICENSE) (Copyright © 2026 notzyron).
- Third-party components and licenses are listed in [`docs/THIRD_PARTY_NOTICES.md`](docs/THIRD_PARTY_NOTICES.md). License texts are under `docs/licenses/`.
- `UAssetAPI/UAssetAPI` is included as source under the MIT License; upstream test assets and benchmark projects are not part of this repository.
- Ultimate Fortnite Modding Tool (UFMT, MIT) is only referenced for the documented Unreal cook command line; no UFMT source files or upstream assets are included in this repository.
- Unreal Engine, Fortnite, Blender, FModel, UAssetGUI, `vgmstream-cli` and Oodle are external tools and are not bundled or redistributed.
- Repository target: `junjunbby/ofmt`.
