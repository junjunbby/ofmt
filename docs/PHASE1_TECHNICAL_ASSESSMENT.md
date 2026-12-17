# OFMT – Phase 1: Technical Assessment

**Version:** 1.0.0  
**Date:** 2026-12-12  
**Status:** Phase 1 completed (analysis, no product code)  
**Basis:** Local snapshot `Ultimate-Fortnite-Modding-Tool-1.6.2`, UFMT GitHub repository, license review, build test on Windows 11. Target platforms: Windows 10 and Windows 11.

---

## 0. Executive Summary

UFMT v1.6.2 is a specialized Fortnite backport tool. It imports exported Fortnite assets into older Fortnite builds, creates Fortnite cosmetic assets, injects an `AssetRegistry.bin`, and packages the result as a `.pak`. This exact purpose is explicitly excluded in the OFMT brief.

Key findings:

1. **UFMT is not a suitable codebase for OFMT.** The application has none of the ten required OFMT pages. Only "Skins", "Emotes" and a simple settings page exist.
2. **Most of UFMT's value cannot be reused legally or technically.** The repository contains Epic/Fortnite assets, commercial fonts, Fortnite templates and code built on unlicensed third-party sources. UFMT's MIT license does not cover this content.
3. **The main legally clean reusable component is UAssetAPI (MIT).** UAssetAPI is a general-purpose library for reading and writing Unreal assets. It supports UE 4.23 and is available as a NuGet package. For OFMT, read-only use for metadata is sufficient at first.
4. **The build works, but not with the default command.** `dotnet build UFMT.sln -c Release` fails because of platform mapping (ARM64 versus x64). `dotnet build UFMT/UFMT.csproj -c Release -p:Platform=x64` builds with 0 errors and 5,690 warnings. The application was not started.
5. **Standard UE 4.23 is not supported by UFMT.** The four 4.23 entries are modified `FnGameProj` builds for Fortnite 8.51, 9.10 and 9.41. A normal UE 4.23 project cannot be selected.
6. **The recommended architecture is a new build.** .NET 10 LTS, WinUI 3, a lean domain layer, SQLite for the asset index, Assimp (Silk.NET.Assimp) for import, Magick.NET for textures, Three.js in WebView2 for the 3D viewport, Blender as an external FBX converter and UE 4.23 as an external import adapter.
7. **The next step is a vertical prototype, not a complete app.** First, the UE 4.23 import, the Blender FBX export and the 3D viewport must be proven technically. Only then are the ten modules built out.

**Overall verdict:** UFMT provides reference material and a few general building blocks. It does not provide a foundation for the OFMT pipeline. A new build is legally cleaner and carries lower risk; speed was not measured.

---

## 1. Scope, Approach and Evidence

### 1.1 Scope

Phase 1 requires a technical assessment of UFMT and a clear separation between:

- features that already work,
- features that partially work,
- outdated components,
- missing features,
- features that must be developed from scratch.

In addition, license terms, Windows 10/11 compatibility and the actual possibilities of a UE 4.23 integration must be reviewed. **No** product code was to be created in this phase.

### 1.2 Reviewed Inputs

| Input | Scope |
|---|---|
| Local snapshot | `Ultimate-Fortnite-Modding-Tool-1.6.2` in the project folder |
| UFMT source code | 8,113 lines of C#/XAML in 36 C# files and 5 XAML files |
| UAssetAPI | 1,655 files, 177 MB, of which 51 MB are test assets; project tree 2,111 files in total (excluding `bin`/`obj`) |
| Assets | 116 MB under `UFMT/Assets`, 333 files under `UFMT/CookedUeAssets` and `UFMT/RawUeAssets` |
| GitHub | `zyron999/Ultimate-Fortnite-Modding-Tool`, MIT, C# 96.9 %, Python 3.1 %, 234 commits, release v1.6.2 from 2026-10-03 |
| Build | .NET SDK 10.0.401, Windows 11 (10.0.26200), x64 |
| Licenses | Repository LICENSE, UAssetAPI LICENSE/NOTICE, GitHub API metadata, vendor pages |

### 1.3 Version Verification

The local folder is not a working copy with its own history. There is no `.git` directory. A sample of six key files is byte-identical to tag `v1.6.2` of the reference repository:

- `README.md`
- `LICENSE`
- `UFMT/UFMT.csproj`
- `UFMT/UI/MainWindow.xaml`
- `UFMT/UI/SkinsPage.xaml.cs`
- `UFMT/Assets/PythonScripts/UE_Import_Skin.py`

The SHA-256 values match. The analysis therefore refers to the official v1.6.2 state, not to an unknown fork.

### 1.4 Limits of This Phase

The following was **not** performed and must therefore **not** be described as tested:

- no start of the UFMT application,
- no Fortnite client and no Fortnite backport,
- no UE 4.23 installation and no UE import,
- no Blender run and no PSK/PSA conversion,
- no end-to-end export,
- no verification of generated `.pak` files.

Statements on these points are based on source code, README, project files and license documents. Where the README makes a claim, it is marked as a claim, not as a test result.

---

## 2. What UFMT Actually Is

### 2.1 Product Purpose

The README describes UFMT as follows:

> "A modding tool for importing the latest Fortnite assets to older Fortnite builds."

The workflow is:

1. The user exports Fortnite assets with an external tool as `.psk`, `.psa`, `.json`, `.png` and `.wav`.
2. UFMT converts `.psk`/`.psa` to `.fbx` with Blender.
3. UFMT imports meshes, textures and animations into a Fortnite project through the Unreal Editor Python interface.
4. UFMT creates Fortnite cosmetic assets from bundled `.uasset` templates.
5. UFMT builds an `AssetRegistry.bin`, copies cooked assets and packages everything as a `.pak`.
6. The user copies the `.pak` and a matching `.sig` into the `Paks` folder of a Fortnite build.

This is a closed Fortnite modding workflow. It is **not** a general asset converter and **not** a UE project manager.

### 2.2 Technical Structure

| Layer | Implementation |
|---|---|
| Language | C# 96.9 %, Python 3.1 % |
| UI | WinUI 3 / Windows App SDK 2.0.1 |
| Target framework | `net8.0-windows10.0.19041.0` |
| Architecture | Mostly code-behind; no MVVM layer, no DI, no modules |
| Asset parsing | UAssetAPI 1.1.1 (project reference), custom PSK/PSA readers |
| 3D processing | External Blender 5.0 with PSK/PSA add-on and BetterFBX |
| UE integration | `UE4Editor.exe -run=PythonScriptCommandlet -script=...` |
| Package creation | Custom C# port of `panzi/u4pak`, package version 3 |
| Persistence | `%LocalAppData%\UFMT\settings.json`, JSON files per cosmetic |
| Logging | Console output, plus `crash_log.txt` for unhandled exceptions |

The central UI file `UFMT/UI/SkinsPage.xaml.cs` has 1,479 lines. `EmotesPage.xaml.cs` has 740 lines. `AssetRegistryHelper.cs` has 1,210 lines. These are monolithic code-behind files, not independently testable modules.

### 2.3 Data Flow (Current State)

```text
FModel exports (.psk/.psa/.json/.png/.wav)
        |
        v
UFMT UI (SkinsPage / EmotesPage)
        |
        +--> PskReader / PsaReader (material names, animation length)
        +--> Blender 5.0 + PSK/PSA add-on + BetterFBX
        |         -> .fbx
        +--> UE4Editor PythonScriptCommandlet
        |         -> imports FBX/textures, cooks assets
        +--> UAssetAPI
        |         -> edits Fortnite templates (.uasset/.uexp)
        +--> AssetRegistryHelper
        |         -> injects AssetRegistry.bin
        +--> u4Pak port
                  -> z_.pak
```

### 2.4 Existing Pages

| Page | Status | Scope |  |
|---|---|---| --- |
| Skins | present | Skin folders, material/texture assignment, preview render, export |  |
| Emotes | present | Emote folders, animations, sound, icons, export |  |
| Settings | present | Paths to Blender, UE, project, import paths, UE/FN version |  |
| Dashboard | missing | – |  |
| Asset Browser | missing | – |  |
| Mesh Studio | missing | – |  |
| Texture Studio | missing | – |  |
| Material Studio | missing | – |  |
| Animation Studio | missing | – |  |
| Project Manager | missing | – |  |
| Export Center | missing | – |  |
| Logs & Diagnostics | missing | – |  |

The main navigation in `UFMT/UI/MainWindow.xaml` contains only two entries: "Skins" and "Emotes". "Settings" is the built-in settings entry of `NavigationView`. There is no sidebar with ten modules and no dashboard structure.

---

## 3. Feature Inventory

### 3.1 Present in Code and Buildable

These features are fully implemented in the source code and the build succeeds. No runtime test with Fortnite, UE and Blender took place.

| Feature | Evidence | Limitation |
|---|---|---|
| Save/load settings | `Core/AppSettings.cs`, `UI/SettingsPage.xaml.cs` | Only simple key-value storage, no validation, no schema |
| Read PSK material names | `Core/PskReader.cs` | No size/plausibility checks, only Fortnite material names |
| Read PSA animation length | `Core/PsaReader.cs` | Fixed offset 164, no validation of the chunk structure |
| Start Blender for PSK/PSA | `Blender/FbxConverter.cs` | Requires Blender 5.0, PSK/PSA add-on and BetterFBX |
| Render Blender preview | `Blender/BlenderPreviewRenderer.cs` | Not a real-time viewport, but a rendered PNG |
| Edit UAssetAPI templates | `FnAssetsLogic/SkinAssetCreator.cs`, `EmoteAssetCreator.cs` | Fortnite-specific import indices, no generic asset creation |
| Texture R/B swap | `MaterialTextureAssignment/TextureSwizzler.cs` | Only a special case for Fortnite specular; writes to a `Swizzled` folder |
| 1×1 default textures | `MaterialTextureAssignment/DefaultTextureSetup.cs` | Creates only placeholder PNGs; no format conversion |
| Inject AssetRegistry | `AssetRegistry/AssetRegistryHelper.cs` | Fortnite-specific, hand-written binary parser |
| Pack pak v3 | `u4Pak/u4Pak.cs` | Only package version 3, synchronous, no cancellation |
| Start UE Python import | `UnrealEngine/UnrealProcessRunner.cs` | Fixed temp file path, arguments via string concatenation, no timeout |
| Start UE cook | `UnrealEngine/UnrealProcessRunner.cs` | No progress, no cancellation, no process tree control |

### 3.2 Partially Functional or Heavily Conditional

| Feature | Condition | Risk |
|---|---|---|
| Skin export | Fortnite build, modified UE project, exact folder structure, Blender + BetterFBX, valid templates | Many hard dependencies; no generic UE project |
| Emote export | Fortnite build, Fortnite skeleton, FModel JSONs, sound files | Fortnite-specific animation and sound logic |
| Texture assignment | File names with `_D`, `_M`, `_N`, `_S`, Fortnite prefixes such as `T_`, `F_Med_`, `M_Med_` | Pure heuristics; wrong when names differ |
| Preview | Blender render with Fortnite skeleton and camera setup | No interactive rotation/zooming, no real time |
| Version fixes | Byte patterns in `.uasset`/`.uexp` | Very fragile; breaks with other cook versions |
| AssetRegistry | Fortnite template and exact asset paths | No general UE path; unnecessary for custom projects |
| Package creation | Pak v3, Fortnite Paks folder | Intended for the Fortnite client; excluded in the brief |

### 3.3 Outdated or Technically Fragile

1. **Byte patching of `.uasset`/`.uexp`**  
   `UnrealEngine/UeVersion.cs` searches for byte patterns and shifts offsets to match cook versions. This is not a documented UE import path. It is hard to test and breaks with differing assets.

2. **Fixed import indices in Fortnite templates**  
   `SkinAssetCreator` and `EmoteAssetCreator` access positions such as `Imports[2]`, `Imports[9]` or `DiffusePathIndex = 4`. Any template change can shift the meaning.

3. **Hand-written AssetRegistry binary parser**  
   `AssetRegistryHelper` parses and writes an internal format with fixed offsets and its own string table. This is not a stable, documented UE path.

4. **PSK/PSA readers without robustness**  
   `PskReader` and `PsaReader` check neither chunk boundaries nor damaged files. OFMT needs its own tested parsers or established libraries.

5. **WAV length calculation with fixed offsets**  
   `EmoteFolderScanner.GetSoundWavLength` reads fixed positions in the WAV header. WAV files with additional chunks or extensible headers are handled incorrectly.

6. **WinUI 3 interface without a design system**  
   `App.xaml` only sets `XamlControlsResources`. There is no `RequestedTheme="Dark"`, no color tokens, no typography scale and no consistent spacing logic. Some texts are hard-coded to `LightGray`, `White`, `Gold` or `SkyBlue`. Contrast is not guaranteed with a light system theme.

7. **Monolithic code-behind files**  
   The skin page contains folder validation, material assignment, preview, UE import, cook validation, asset creation, AssetRegistry and package creation in one file. It is not independently testable.

8. **No test project for UFMT**  
   The UFMT part has no unit, integration or UI tests. UAssetAPI has its own MSTest tests, but they do not cover the UFMT pipeline.

### 3.4 Missing Features for OFMT

| OFMT module | Missing core features |
|---|---|
| Dashboard | Project overview, recent assets, job status, quick actions, system status |
| Asset Browser | Index, folder tree, thumbnails, search, filters, sorting, metadata, favorites, multi-selection, drag-and-drop, import status |
| Mesh Studio | Real-time 3D viewport, rotation/zoom, wireframe, vertex/polygon counts, bounding box, normal check, UV information, scaling, rotation, export, batch |
| Texture Studio | Preview, resolution, channel information, format conversion, size optimization, alpha preservation, batch, mesh assignment |
| Material Studio | Material library, texture slots, PBR parameters, emissive, roughness, metallic, normal, transparency, preview, documented UE export |
| Animation Studio | Animation preview, timeline, duration, frames, skeleton information, export, batch, format validation |
| Project Manager | Create/open projects, paths, UE version, asset directories, export paths, status, errors, UEFN separation |
| Export Center | Multi-selection, FBX/texture/material/metadata export, folder structure, profiles, batch, error log |
| Settings | Validation, path detection, theme, dependency check, profiles |
| Logs & Diagnostics | File logging, rotation, filters, job IDs, export reports, diagnostics |

### 3.5 Specific Deficiencies in Detail

**Build and platform**

- `dotnet build UFMT.sln -c Release` fails with `NETSDK1032`: `RuntimeIdentifier 'win-x64'` and `PlatformTarget 'arm64'` are not compatible.
- Cause: The solution contains ARM64 configurations, and the default invocation selects an ARM64 platform while the RuntimeIdentifier is set to `win-x64`.
- An x64 build works: `dotnet build UFMT/UFMT.csproj -c Release -p:Platform=x64` → 0 errors, 5,690 warnings, 25.06 seconds.
- The warnings are mostly XML documentation warnings in UAssetAPI and assembly unification warnings. They are not a functional error, but a quality issue.

**.NET version**

- The project targets `net8.0-windows10.0.19041.0`.
- .NET 8 has been out of support since November 2026. For a new product in December 2026, .NET 10 LTS is the right choice.
- The existing machine has .NET SDK 10.0.401 as well as runtimes for .NET 8 and .NET 10. Building with SDK 10 against `net8.0` works, but is not a viable release basis.

**Logging and error handling**

- `Core/Log.cs` writes only to the console.
- `MainWindow` calls `AllocConsole()` and thereby opens a separate debug console window. This is not a professional Logs & Diagnostics page.
- `App.xaml.cs` writes unhandled exceptions to `%LocalAppData%\UFMT\crash_log.txt`. There is no rotation, no structure, no job ID and no display in the app.
- Many `catch` blocks log only `ex.Message` and lose the stack trace.
- There are `async void` event handlers without a comprehensive error boundary.
- `UnrealProcessRunner` always writes to `%TEMP%\ue_import_data.json`. Two parallel imports overwrite each other.
- `UnrealProcessRunner` builds arguments via string interpolation. Paths with quotes or special characters can break the call. For OFMT, `ProcessStartInfo.ArgumentList` is mandatory.

**Performance**

- `U4Pak.Pack` runs synchronously and writes progress to the console.
- `BlenderPreviewRenderer` starts Blender and waits without a timeout; if Blender hangs, the job hangs.
- There is no job queue and no cancellation tokens for export/conversion jobs. Only debounce tokens for path inputs exist. Progress display, thumbnail cache and virtualization for large asset lists are missing.
- Large folders are scanned completely synchronously.
- `AssetRegistryHelper` and template editing load entire files into memory; this does not scale for large collections.

**UI/UX**

- No consistent dark theme.
- Only two domain pages; no dashboard or module structure.
- No status bar, no job display, no toasts, no error dialogs.
- The skin page is a long `ScrollViewer` with a `StackPanel`; no inspector column, no toolbar, no viewport.
- The preview is an image rendered by Blender, not an interactive 3D window.
- The navigation has no icons for the ten OFMT modules and no keyboard shortcuts.

**Project management**

- There is only a single UE project in the settings.
- There is no check whether the `.uproject` matches the selected engine version.
- There is no detection of installed UE versions.
- There is no UEFN separation.
- There is no project creation, no asset directory management and no per-project export path configuration.

**UE 4.23 support**

- The version list contains `UE_4.22`, `UE_4.25`, `UE_4.26` and several `FnGameProj` variants.
- A normal `UE_4.23` entry is missing.
- The 4.23 entries are named `UE_4.23_FnGameProj8.51`, `UE_4.23_FnGameProj9.10` and `UE_4.23_FnGameProj9.41`. These are modified Fortnite engine builds, not standard UE 4.23.
- The Python scripts load Fortnite classes and paths, for example `/Game/CID_Template`, `/Game/Base/Head/Skeleton/Base_Head_Skeleton` and `/Game/Characters/Player/Male/Male_Avg_Base/Fortnite_M_Avg_Player_Skeleton`.
- `UnrealDependencySetup` copies Fortnite templates into the project. This is neither necessary nor permitted for custom UE 4.23 projects.

---

## 4. License and Legal Review

### 4.1 License Matrix

| Component | License | Reuse for OFMT | Conditions |
|---|---|---|---|
| UFMT (original code) | MIT, Copyright 2026 notzyron | Partially possible | Include MIT notice; no rights to Epic assets or unlicensed third-party parts |
| UAssetAPI | MIT, Copyright 2020–2026 atenfyr | Yes | Include LICENSE and NOTICE; observe Apache-2.0 parts |
| UAssetAPI test assets | No own license, mostly third-party game assets | No | Do not distribute; replace with own test assets |
| UAssetAPI `AC7Decrypt`/`AC7Key.bin` | Game-specific decrypt helper | No | Not required for OFMT; do not include |
| QueenIO | MIT | Yes, but not needed | Attribution; code comes from another game context |
| AssetRegistryTool | No license provided | No | Do not use without explicit permission |
| JsonAsAsset | MIT | Technically no | Supports UE 4.26/4.27/5.x, not 4.23; not needed |
| panzi/u4pak | MIT | Legally yes, technically no | Attribution; package creation for Fortnite is excluded |
| BetterFBX | Commercial component: GPL Python + paid C++ component | No, do not bundle | User would have to buy a license; no hard dependency |
| io_scene_psk_psa | GPL-3.0-or-later | No, do not bundle | GPL obligations when redistributing; PSK/PSA is not required for OFMT |
| Blender | GPL-3.0 | Only as an external tool | Do not embed, do not bundle; user installs Blender |
| Unreal Engine 4.23 | Epic EULA | Only as an external target | Do not bundle; user installs UE |
| Burbank fonts | House Industries, paid license | No | Not verifiably redistributable for free; replace with OFL or system font |
| Fortnite templates and assets | Epic Games, copyrighted | No | Do not distribute, do not use as test data |
| Windows App SDK / WinUI 3 | Microsoft license | Yes | Comply with license terms |
| .NET | MIT | Yes | – |

**Direct and transitive dependencies of UFMT:**

| Dependency | Version | License | Status for OFMT |
|---|---|---|---|
| Microsoft.WindowsAppSDK | 2.0.1 | Microsoft Software License Terms | Yes, comply with terms |
| Microsoft.Windows.SDK.BuildTools | 10.0.28000.1839 | Microsoft | Build tool only; do not bundle |
| Newtonsoft.Json | 13.0.3 | MIT | Yes, include copyright/NOTICE |
| System.Drawing.Common | 10.0.7 | MIT | Only for the old icon; replace with WinUI resources in the new build |
| ZstdSharp.Port | 0.8.1 | MIT | Transitive via UAssetAPI; include NOTICE |
| PostSharp.Patterns.Diagnostics | 2026.0.7 | Commercial | Only `DebugTracing`; do not include in release |
| repak | UAssetAPI build | MIT | In UAssetAPI NOTICE; not needed for OFMT |
| dotmore | UAssetAPI build | MIT | In UAssetAPI NOTICE; not used directly |
| ZstdNet | UAssetAPI build | BSD | In UAssetAPI NOTICE; not used directly |
| zstd | UAssetAPI build | BSD | In UAssetAPI NOTICE; not used directly |
| CUE4Parse | UAssetAPI NOTICE | Apache-2.0 | Adapted code; include NOTICE when using UAssetAPI |
| UEAssetToolkitGenerator | UAssetAPI NOTICE | Apache-2.0 | Adapted code; include NOTICE when using UAssetAPI |
| Microsoft.Web.WebView2 | new in OFMT | Microsoft | Check WebView2 runtime; install Evergreen on Windows 10 |
| CommunityToolkit.Mvvm | new in OFMT | MIT | Yes |
| Microsoft.Extensions.Hosting | new in OFMT | MIT | Yes |
| Serilog | new in OFMT | Apache-2.0 | Yes, observe NOTICE |
| Microsoft.Data.Sqlite | new in OFMT | MIT | Yes |
| Silk.NET.Assimp | new in OFMT | MIT; Assimp BSD-3 | Yes, include both licenses |
| Magick.NET-Q8-AnyCPU | new in OFMT | Apache-2.0 | Yes, observe NOTICE |
| Three.js | new in OFMT | MIT | Yes, bundle locally |
| xUnit | new in OFMT | Apache-2.0 | Tests only |

### 4.2 Critical License Findings

**Finding 1: UFMT's MIT license is not a release for the entire repository.**

The root `LICENSE` is an MIT license. It can only grant rights to code that the licensor owns. It does not cover:

- Epic/Fortnite assets,
- the Burbank fonts,
- the Fortnite templates in `CookedUeAssets` and `RawUeAssets`,
- the Fortnite lobby animations,
- the Fortnite skeleton in `proper_fn_skeleton.blend`,
- code from sources without a license.

The files are in the repository, but that does not make them MIT-licensed.

**Finding 2: `AssetRegistryHelper.cs` as a whole cannot be cleanly reused.**

The file header names QueenIO (MIT). A later comment says:

> "Based on AssetRegistryInjector by Code-Vein-Tool-Hub, but with modifications to make it work"  
> `https://github.com/Code-Vein-Tool-Hub/AssetRegistryTool`

According to the GitHub API, no license is provided for `AssetRegistryTool` (`license: null`). This code must not be reused without explicit permission. OFMT does not need this feature for custom UE projects because the Unreal Editor creates the AssetRegistry itself. The simplest and safest path is: **do not include it**.

**Finding 3: The bundled Fortnite assets are a disqualifying factor.**

`UFMT/Assets` is 116 MB. It contains, among other things:

- Fortnite rarity/series icons and locker graphics,
- the fonts `burbankbigcondensed_black.otf` and `BurbankBigRegular-Black.otf`,
- lobby PSAs,
- `proper_fn_skeleton.blend`,
- prebuilt `PhysicsImporter` ZIPs,
- UI graphics.

`UFMT/CookedUeAssets` and `UFMT/RawUeAssets` additionally contain 333 files with Fortnite `.uasset`/`.uexp` templates and AssetRegistry binaries.

This content must not move into OFMT. It is not an example of "own or licensed content". It is Epic content.

**Finding 4: UAssetAPI is usable, but not as a complete package.**

UAssetAPI itself is MIT-licensed. However, the library contains:

- `UAssetAPI.Tests/TestAssets` with 51 MB and 176 `.uasset`/`.umap` files, mostly from third-party games,
- `Resources/AC7Key.bin` and `AC7Decrypt.cs` for a game-specific decryption case,
- pak and native repak bindings that are not needed for OFMT.

For OFMT:

- Reference UAssetAPI as a NuGet package, do not fork the entire source tree.
- Include `LICENSE` and `NOTICE.md`.
- Do not distribute test assets, AC7 material or unneeded pak bindings.
- At first, use it only read-only for own `.uasset` metadata.
- Do not write `.uasset` files in v1.0 as long as no own 4.23 test suite exists.

**Finding 5: The UFMT workflow violates the scope of the brief.**

The README explicitly describes:

- importing Fortnite assets into older Fortnite builds,
- creating `.pak` files,
- copying `.pak` files into the `Paks` folder of a Fortnite build,
- copying and renaming a `.sig` file,
- starting the game.

This modifies a protected Fortnite client. The brief explicitly forbids exactly that:

> "No interference with protected Fortnite clients, no bypassing of encryption or anti-cheat, and no unauthorized extraction or reuse of Fortnite content."

OFMT must therefore neither adopt nor recreate this pipeline. This is not a technical limitation, but a product boundary.

**Finding 6: UFMT has no NOTICE file for the adapted MIT components.**

The README names QueenIO, AssetRegistryTool, JsonAsAsset and u4pak. That is an acknowledgment, not a license text. On reuse, the MIT texts and copyright notices would have to be included. These components are not adopted for OFMT. UAssetAPI includes `LICENSE` and `NOTICE.md`; these are adopted.

### 4.3 What Can Be Legally Reused

**Yes, with conditions:**

1. **UAssetAPI (MIT)**  
   As a general library for custom UE assets. Include license and NOTICE. Use only the general asset classes, no game-specific keys or test assets.

2. **General ideas and interface patterns**  
   For example: starting Blender as a separate process, generating FBX, importing into UE via Python. These patterns are not protected code reuse. The code for OFMT is written from scratch.

3. **The u4pak port (MIT)**  
   Legally reusable, but technically not needed. For custom UE projects, `UnrealPak` is the right path. It is excluded for Fortnite pak injection.

4. **QueenIO parts (MIT)**  
   Legally possible, but only relevant for AssetRegistry injection, which OFMT does not need. Do not include.

**No:**

- Fortnite templates, icons, fonts, lobby animations, skeleton,
- `AssetRegistryHelper.cs` as a whole,
- BetterFBX as a bundled component,
- PSK/PSA add-on as a bundled component,
- UAssetAPI test assets and AC7 material,
- the Fortnite-specific Python import scripts,
- the Fortnite-specific `UeVersion`/`FnVersion` tables,
- the UFMT UI as a foundation.

---

## 5. Technical Compatibility

### 5.1 Windows 11, .NET and WinUI 3

| Point | Finding |
|---|---|
| Windows 10/11 | Build tested on Windows 11 (10.0.26200); Windows 10 1809+ is the target, but not tested |
| Target framework | `net8.0-windows10.0.19041.0`; minimum version Windows 10 1809 |
| UI framework | WinUI 3 / Windows App SDK 2.0.1 |
| Architecture | x64 build successful; ARM64 configuration in the solution default is faulty |
| Deployment | unpackaged, self-contained, single-file; release EXE according to GitHub 359 MB |
| .NET support | .NET 8 has been EOL since November 2026; use .NET 10 LTS for OFMT |
| DPI | `PerMonitorV2` present in the manifest |
| Long paths | not enabled in the manifest; add for deep export paths |

**Conclusion:** Windows 10 and Windows 11 are not a technical obstacle. The existing code builds on Windows 11. For a new product, however, .NET 8 is not a future-proof basis. The platform configuration must be clean from the start in the new project: one solution, one primary platform (x64), clear publish profiles. On Windows 10, the WebView2 Evergreen runtime must be present or installed with the app.

### 5.2 Unreal Engine 4.23

**What is proven:**

- UE 4.23 is a real UE4 version with Python editor scripting.
- The UE 4.23 release notes list "Python Import/Export FBX" as a new feature.
- UAssetAPI supports UE 4.23 at file level and has 4.23 test cases.
- UE 4.23 imports FBX, OBJ (static), PNG, TGA, JPG and WAV through the editor.

**What UFMT does not provide:**

- UFMT has no entry for a normal UE 4.23 project.
- The 4.23 paths are tailored to modified `FnGameProj` builds and Fortnite classes.
- The Python scripts import Fortnite skeletons and Fortnite templates.
- The export logic creates Fortnite cosmetics and a Fortnite `AssetRegistry.bin`, not generic UE assets.
- The byte patches in `UeVersion.cs` are tied to specific cook versions.

**What must be proven anew for OFMT:**

1. An FBX from Blender can be imported with UE 4.23 via `AssetImportTask` and `FbxImportUI`.
2. The property names and enums (`FBXImportType`, `FbxSkeletalMeshImportData`, `FbxAnimSequenceImportData`) exist in 4.23 and behave as expected.
3. Static meshes, skeletal meshes and animations get the right scale, axis and bone mapping.
4. Textures get the right settings (`TC_Default`, `TC_Normalmap`, `TC_Masks`, sRGB).
5. The import runs without Fortnite classes and without Epic templates.

**Important:** There is no UE 4.23 installation in this environment. These points must be tested in Phase 2 with a real 4.23 project. Until then, OFMT must not claim a "tested UE 4.23 integration".

**glTF/GLB:** A stable, documented native glTF pipeline for UE 4.23 is not proven. OFMT should support glTF/GLB as **input formats**, but convert them to FBX for UE export. FBX is the safe, documented UE 4.23 path.

### 5.3 Blender and File Formats

| Format | Import into OFMT | Export to UE 4.23 | Note |
|---|---|---|---|
| FBX | yes, via Assimp/Three.js | yes, via Blender | Main format for meshes and animations |
| OBJ | yes | yes, static | No skeleton, no animation |
| glTF | yes | no, convert to FBX | For preview and archive |
| GLB | yes | no, convert to FBX | For preview and archive |
| PNG | yes | yes | Preserve transparency |
| TGA | yes | yes | Support 32-bit alpha |
| JPG | yes | yes | No alpha |
| WAV | yes | yes | Check PCM, channels and sample rate |
| PSK/PSA | optional | only via Blender add-on | Not core to OFMT, GPL/add-on dependency |
| DDS | optional read | yes, if UE-compatible | Channel/compression check required |

**Blender strategy:**

- Blender is an external tool, not part of the app.
- Do not bundle Blender or GPL add-ons.
- No hard dependency on BetterFBX. Test Blender 4.2 LTS+ and 5.x with the integrated FBX exporter.
- The user can optionally install BetterFBX themselves; OFMT detects it but does not require it.
- PSK/PSA only as an optional additional format, not as a mandatory path.

**Scale and axes:** Blender, FBX and UE use different units and axes. UFMT solves this with `my_scale=0.01` in the BetterFBX export. For OFMT, scaling must be tested per export profile: 1 Blender meter = 100 UE centimeters. A wrong factor is a common error and must be checked in the preview and in the export report.

### 5.4 UAssetAPI

| Point | Finding |
|---|---|
| Version | 1.1.1 |
| License | MIT, with NOTICE for Apache-2.0 parts |
| Supported engine versions | approx. 4.13 to 5.7 |
| UE 4.23 | dedicated test case in the UAssetAPI test suite |
| Writing | possible, but not needed for OFMT v1.0 |
| Risk | low when used read-only and with own assets |

**Recommendation:** Use UAssetAPI optionally and read-only to inspect own `.uasset` files in the Asset Browser. No `.uasset` creation and no binary injection in v1.0. Export happens via FBX/textures/JSON and the UE editor.

### 5.5 Additional Technical Obstacles

1. **No real-time viewport in UFMT.** The preview is a Blender render. OFMT needs its own viewport.
2. **Skinned meshes and animations.** FBX skeletons, bone mapping, root motion and retargeting are more complex than static meshes. The prototype must include skeletal meshes and a simple animation.
3. **Material export.** UE material graphs cannot be reliably serialized as JSON. The safe path is a documented material JSON plus a tested UE 4.23 import script for material instances. Do not promise fully automatic material graph construction.
4. **Project creation.** A `.uproject` alone is not a complete UE project. OFMT can create a project description and folder structure; full generation must be tested against UE 4.23. Until then, "register/open project" is the safe path.
5. **Long paths, Unicode, file locks.** Windows Explorer, antivirus and UE sometimes keep files open. Exports need retries, clear error messages and a staging folder.
6. **Child processes.** Blender and UE must be controlled with `ArgumentList`, timeout, log capture and `Kill(entireProcessTree: true)`. UFMT does not do this.

---

## 6. Comparison with the OFMT Brief

### 6.1 Module Status

| Module | UFMT basis | Rating |
|---|---|---|
| Dashboard | none | 0 % |
| Asset Browser | none | 0 % |
| Mesh Studio | only PSK→FBX and Blender preview | approx. 10 % |
| Texture Studio | only PNG copying and Fortnite assignment | approx. 5 % |
| Material Studio | only Fortnite material instances from templates | approx. 15 %, not reusable |
| Animation Studio | only PSA length and Blender conversion | approx. 10 % |
| Project Manager | only path fields in Settings | approx. 10 % |
| Export Center | only fixed Fortnite pak pipeline | approx. 15 %, not reusable |
| Settings | path fields, no validation | approx. 40 % |
| Logs & Diagnostics | console and crash file | approx. 10 % |

**Overall picture:** There is no page that meets the OFMT requirements. The percentages are rough shares of ideas or individual routines, not reusable product scope.

### 6.2 Requirements Comparison

| Requirement | Met by UFMT? | Comment |
|---|---|---|
| Dark UI, professional look | no | No theme, no design tokens, only two domain pages |
| Ten main pages | no | Only Skins, Emotes, Settings |
| Asset thumbnails, search, filters | no | No Asset Browser |
| Mesh preview, wireframe, BBox, normals, UV | no | Only Blender PNG |
| Texture conversion, channels, batch | no | Only R/B swizzle and 1×1 defaults; no format conversion, resolution optimization or batch processing |
| Material parameters, emissive, roughness, metallic | no | Only Fortnite texture slots and skin boost color |
| Animation timeline, frames, skeleton | no | Only PSA length |
| Project management, UE versions, UEFN separation | no | Only one path field |
| Batch export, profiles, reports, folder structure | no | Fixed Fortnite pipeline |
| Background jobs, cancellation, progress | partially | Async/await present, but no queue/cancellation |
| Error handling, logs | partially | Console, crash file; no structured logs |
| Tests | no | No UFMT tests |
| Documentation | partially | README for Fortnite workflow, no OFMT documentation |

### 6.3 What UFMT Provides as Reference Material

UFMT shows how to:

- start Blender as a separate process,
- call UE via a Python commandlet,
- import FBX/textures into a UE project,
- generate a preview as an image,
- save settings in JSON,
- build a simple WinUI 3 navigation.

These patterns are useful, but they are not product code for OFMT. They are implemented anew and cleanly.

---

## 7. Recommended Architecture

### 7.1 Core Decision

**Recommendation:** A new build as a modular .NET 10 LTS application with WinUI 3, a WebView2/Three.js viewport and clear adapters for Blender and UE 4.23.

Why WinUI 3 and not Avalonia?

- The existing code is already C#/WinUI 3; the team knows the platform.
- Windows 10 and Windows 11 are the target; Windows 11 is the primary test platform. Native file dialogs, drag-and-drop and DPI behavior matter. On Windows 10, the WebView2 Evergreen runtime is checked.
- A professional dark UI is well achievable with WinUI 3 and a custom design system.
- The 3D viewport is decoupled via WebView2/Three.js. This keeps the UI independent of a Direct3D interop solution.

**Fallback:** If WebView2 does not perform well with large meshes or in offline operation, the viewport will be switched in Phase 2 to Avalonia + OpenGL or WinUI 3 + Direct3D/SwapChainPanel. The domain layer is unaffected.

### 7.2 Technology Selection

| Task | Recommendation | License | Rationale |
|---|---|---|---|
| Runtime | .NET 10 LTS | MIT | Support until 2028, current state |
| UI | WinUI 3 / Windows App SDK | Microsoft | Native Windows app, dark theme, DPI |
| MVVM | CommunityToolkit.Mvvm | MIT | Lean, testable, no magic |
| DI/host | Microsoft.Extensions.Hosting | MIT | Job queue, logging, configuration |
| Logging | Serilog + file sink | Apache-2.0 | Structured logs, rotation, filters |
| Asset index | SQLite + Microsoft.Data.Sqlite | MIT | Large collections, search, metadata, FTS |
| Mesh import | Assimp via Silk.NET.Assimp | MIT/BSD-3 | FBX, OBJ, glTF, GLB; metadata and validation |
| 3D viewport | Three.js in WebView2 | MIT | FBX/OBJ/GLTF/GLB, skeleton, animation, wireframe, BBox |
| Textures | Magick.NET-Q8-AnyCPU | Apache-2.0 | PNG/TGA/JPG/DDS, alpha, channels, thumbnails |
| Materials | Custom JSON schema `.ofmtmat` | Own | Documented, versionable, UE-independent |
| UAsset metadata | UAssetAPI (read-only) | MIT | Own `.uasset` inspection, optional |
| FBX export | Blender CLI (external) | GPL-3.0 | Reliable FBX export without proprietary SDK binding |
| UE import | UE 4.23 Python (external) | Epic EULA | Documented editor path, no binary injection |
| Tests | xUnit | Apache-2.0 | Module tests, golden files, integration tests |

**Image pipeline rule:** Magick.NET is the sole owner of decoding, conversion, channels and thumbnails. SkiaSharp is not introduced as a second pipeline. If a measured UI requirement later demands it, SkiaSharp may only handle thumbnail display; image processing remains with Magick.NET.

**Deliberately not:**

- no Python GUI,
- no Electron,
- no ImGui as the main UI,
- no ImageSharp (license model),
- no mandatory BetterFBX,
- no CUE4Parse/FModel,
- no Fortnite pak or AES features,
- no `.uasset` injection in v1.0.

### 7.3 Project Structure

```text
OFMT.slnx
src/
  Ofmt.App/                 WinUI 3 shell, views, view models, design system
  Ofmt.Core/                Domain models, results, contracts
  Ofmt.Assets/              Asset index, search, thumbnails, metadata
  Ofmt.Mesh/                Import, analysis, transformation, batch
  Ofmt.Textures/            Decode, convert, channels, optimize
  Ofmt.Materials/           .ofmtmat, validation, UE mapping
  Ofmt.Animations/          Clips, timeline, skeleton information
  Ofmt.Projects/            .uproject, UE versions, paths, UEFN separation
  Ofmt.Export/              Profiles, folder structure, manifest, reports
  Ofmt.Infrastructure/      Logging, config, jobs, processes, cache
  Ofmt.Viewport/            WebView2 host and local Three.js assets
tests/
  Ofmt.Core.Tests/
  Ofmt.Assets.Tests/
  Ofmt.Mesh.Tests/
  Ofmt.Textures.Tests/
  Ofmt.Materials.Tests/
  Ofmt.Projects.Tests/
  Ofmt.Export.Tests/
assets/
  test/                         Own test models, textures, WAVs
docs/
  PHASE1_TECHNICAL_ASSESSMENT.md
  ARCHITECTURE.md
  UE423_IMPORT.md
```

**Rules:**

- `Ofmt.Core` references no UI, no WinUI types and no process APIs.
- Each module has a public interface and an internal implementation.
- Blender and UE are adapters behind `IBlenderRunner` and `IUnrealImporter`.
- The UI knows only view models and application services.
- No file over 400 lines without a good reason.
- No static state for settings, jobs or caches.

**Dependency direction (mandatory):**

| Project | May reference | Must not reference |
|---|---|---|
| `Ofmt.App` | all domain modules, `Infrastructure`, `Viewport` | nothing from `Core` internals |
| `Ofmt.Assets`, `Mesh`, `Textures`, `Materials`, `Animations`, `Projects`, `Export` | `Core`, `Infrastructure.Contracts` | `App`, WinUI, concrete process/file system adapters |
| `Ofmt.Infrastructure` | `Core` | `App`, view models |
| `Ofmt.Viewport` | `Core`, `Infrastructure.Contracts` | `App`, domain modules |
| `Ofmt.Core` | nothing | everything else |

An architecture test checks the assembly references. This prevents `Core` from accidentally taking on WinUI, Blender or UE types.

### 7.4 Core Interfaces

```csharp
public interface IAssetCatalog
{
    Task<AssetPage> QueryAsync(AssetQuery query, CancellationToken ct);
    Task<AssetMetadata> GetAsync(AssetId id, CancellationToken ct);
    Task ReindexAsync(IReadOnlyList<string> roots, IProgress<JobProgress> progress, CancellationToken ct);
}

public interface IMeshService
{
    Task<MeshInfo> InspectAsync(string path, CancellationToken ct);
    Task<MeshInfo> TransformAsync(string path, MeshTransform transform, CancellationToken ct);
    Task<ExportResult> ExportFbxAsync(MeshExportRequest request, CancellationToken ct);
}

public interface ITextureService
{
    Task<TextureInfo> InspectAsync(string path, CancellationToken ct);
    Task<TextureResult> ConvertAsync(TextureConvertRequest request, CancellationToken ct);
}

public interface IMaterialRepository
{
    Task<MaterialDocument> LoadAsync(string path, CancellationToken ct);
    Task SaveAsync(MaterialDocument material, CancellationToken ct);
    Task<MaterialValidation> ValidateAsync(MaterialDocument material, CancellationToken ct);
}

public interface IProjectService
{
    Task<ProjectInfo> OpenAsync(string uprojectPath, CancellationToken ct);
    Task<ProjectInfo> CreateAsync(ProjectCreateRequest request, CancellationToken ct);
    Task<ProjectHealth> CheckAsync(ProjectInfo project, CancellationToken ct);
}

public interface IExportEngine
{
    Task<ExportReport> ExportAsync(ExportRequest request, IProgress<JobProgress> progress, CancellationToken ct);
}

public interface IBlenderRunner
{
    Task<ProcessResult> RunAsync(BlenderRequest request, CancellationToken ct);
}

public interface IUnrealImporter
{
    Task<ImportReport> ImportAsync(UnrealImportRequest request, CancellationToken ct);
}
```

`Result<T>` or `OperationResult` carries the error code, user message and technical details. Expected errors are not thrown through the UI as exceptions.

### 7.5 Data Model

**Asset**

```text
Id, Path, FileName, Extension, Kind (Mesh/Texture/Material/Animation/Audio/Unknown)
SizeBytes, ModifiedUtc, ContentHash, Dimensions, TriangleCount, VertexCount
ImportStatus (Unknown/Ready/Missing/Invalid), Favorite, Tags, LastPreviewUtc
```

**Material `.ofmtmat`**

```json
{
  "schemaVersion": 1,
  "name": "M_Example",
  "baseColor": { "texture": "T_Example_D.png", "color": [1, 1, 1, 1] },
  "normal": { "texture": "T_Example_N.png", "strength": 1.0 },
  "roughness": { "value": 0.5, "texture": null },
  "metallic": { "value": 0.0, "texture": null },
  "emissive": { "texture": null, "color": [0, 0, 0, 1], "strength": 0.0 },
  "opacity": { "value": 1.0, "texture": null, "mode": "Opaque" },
  "twoSided": false,
  "ue": { "parentMaterial": "/Game/Materials/M_Parent" }
}
```

**Export manifest**

```text
ExportId, CreatedUtc, ProfileName, ProjectPath, SourceAssets[], Outputs[]
Warnings[], Errors[], ToolVersions{ Blender, UE, Ofmt }, ContentHashes{}
```

### 7.6 Viewport

The viewport is a local WebView2 page with bundled Three.js. No CDN, no remote navigation, no telemetry.

Features:

- orbit, pan, zoom,
- grid and axes,
- wireframe,
- bounding box,
- normal helper,
- UV checker,
- skeleton helper,
- animation mixer with timeline,
- camera presets,
- background and light profiles.

The C# side passes only local file paths and settings. The WebView2 page loads the file via a local virtual host. On WebView2 failure, the app shows a clear message and a static preview.

**Viewport contract (C# ↔ JavaScript):**

| Direction | Message | Content |
|---|---|---|
| C# → JS | `loadAsset` | local URL, asset kind, optional camera |
| C# → JS | `setWireframe` | boolean |
| C# → JS | `setBoundingBox` | boolean |
| C# → JS | `playClip` | clip index, time, loop |
| C# → JS | `setCamera` | preset or orbit parameters |
| C# → JS | `dispose` | release resources |
| JS → C# | `ready` | viewport initialized |
| JS → C# | `loaded` | vertex/triangle count, bounding box, clip list |
| JS → C# | `error` | code, user message, technical details |
| JS → C# | `selectionChanged` | optional sub-object |

Only local `https://ofmt.local/...` URLs are loaded. Navigation, pop-ups, downloads and remote resources are blocked. The WebView2 page has no network access.

### 7.7 Job and Performance Model

- `Channel<JobRequest>` as queue.
- One worker for Blender/UE (maximum parallelism 1), multiple workers for CPU jobs.
- Each job has `JobId`, `CancellationToken`, `IProgress<JobProgress>` and its own temp folder.
- Cancellation kills the entire child process tree and cleans up the temp folder.
- Thumbnails are stored in `%LocalAppData%\OFMT\cache\thumbs`.
- SQLite in WAL mode; write access serialized.
- Asset lists are virtualized; metadata is loaded page by page.
- Large files are streamed, not loaded fully into memory.
- Exports run into a staging folder and are moved atomically only after success.
- Reports are written even on cancellation.

### 7.8 Error and Logging Model

- Serilog rolling file: `%LocalAppData%\OFMT\logs\ofmt-YYYYMMDD.log`, 14 days, 10 MB per file.
- UI log view with filters by level, module and JobId.
- Each job has a CorrelationId; Blender/UE output is logged with this ID.
- User messages are short and concrete; technical details are in the log and export report.
- No `catch (Exception) { }` blocks without logging and without a user message.
- No `async void` except UI event handlers with a complete `try/catch`.

### 7.9 Security and Privacy

- No network connection in normal operation.
- No telemetry, no cloud uploads.
- WebView2 with local content only; navigation and DevTools disabled in release.
- Child processes with `ArgumentList`, not concatenated strings.
- Validate paths: no `..` escapes, no reserved Windows names, no invalid characters.
- Check export targets: write permissions, free space, same source/target, long path.
- Do not request admin rights.
- No Fortnite client interaction, no pak/sig manipulation, no AES keys.

---

## 8. Quality, Performance and Test Plan

### 8.1 Test Strategy

**Unit tests (fast, no UE/Blender):**

- path normalization and file names,
- asset index and search,
- material JSON schema,
- project version and UEFN detection,
- export manifest and folder structure,
- texture metadata and alpha preservation,
- error codes and user messages.

**Golden-file tests:**

- export report JSON,
- manifest,
- converted PNG/TGA hashes,
- thumbnail sizes.

**Integration tests (optional, only when Blender is installed):**

- OBJ → FBX,
- FBX → GLB for preview,
- scaling and axes,
- animation clip.

**Manual UE 4.23 tests (mandatory before release):**

- import static mesh,
- import skeletal mesh,
- import animation,
- import textures with alpha,
- create material instance,
- set material parameters,
- install export folder,
- errors for missing skeleton and wrong scaling.

### 8.2 Failure Cases That Must Be Tested

- damaged FBX/OBJ/GLTF/GLB file,
- missing texture,
- wrong scaling,
- faulty normals,
- invalid export path,
- no write permissions,
- canceled conversion,
- large mesh (at least 1 million triangles),
- large texture (8K),
- duplicate asset names,
- Unicode paths,
- path over 260 characters,
- Blender missing,
- UE 4.23 missing,
- UE project is UEFN instead of 4.23,
- cancellation during Blender/UE,
- process hangs and must be terminated.

### 8.3 Performance Targets

- App start under 3 seconds on a typical Windows 11 machine.
- Asset index of 10,000 files in under 30 seconds, with progress and cancellation.
- Thumbnail generation in the background; UI remains responsive.
- No UI blocking over 100 ms.
- Memory usage with 1 million triangles and 20 textures within a controlled range; measure the prototype, no invented numbers.
- Batch export with at most one Blender and one UE process at a time.

### 8.4 Release Criteria for v1.0.0

The release criteria from the brief remain unchanged. In addition for OFMT:

- All ten pages are functional, not empty.
- Each page has a tested happy path and at least one error path.
- Export is tested end-to-end with UE 4.23.
- The export report is complete and understandable.
- No Fortnite assets, no unlicensed fonts, no unlicensed third-party sources.
- License and NOTICE files are complete.
- A fresh build works on a clean Windows 10 and Windows 11 machine; the app starts and navigation works.
- The documentation describes installation, UE 4.23 import, known limits and troubleshooting.

---

## 9. Phase Plan and Next Step

### 9.1 Adjustment of the Phase Plan

The brief names eleven phases. The order makes sense for OFMT, but Phase 2 must first prove the three biggest risks:

1. UE 4.23 import via Python,
2. Blender FBX export with correct scaling,
3. interactive 3D viewport with own assets.

Only after that is it worth building out all modules. Otherwise many nice pages appear without a working pipeline.

### 9.2 Phase 2 – Foundation and Vertical Prototype

**Goal:** A launchable app with a design system, logging, job queue and a complete vertical slice.

**Tasks:**

1. Create `OFMT.slnx` with the modules from section 7.3.
2. Build the WinUI 3 shell with the ten navigation items. Each page shows its real status; no fake-ready buttons.
3. Dark design system: color tokens, typography, spacing, focus outlines, icons.
4. Serilog, configuration, DI, job queue and error boundary.
5. SQLite asset index with an own test folder.
6. Mesh import for OBJ and FBX; metadata, bounding box, normal and UV status.
7. Three.js viewport with orbit, zoom, wireframe and bounding box.
8. FBX export via Blender with an own test model.
9. Export manifest and report.
10. Tests for index, paths, manifest and scaling.

**Definition of Done for Phase 2:**

- The app starts on Windows 10 and Windows 11; startup time is measured.
- The ten pages are reachable; unimplemented features are clearly marked as "in progress", not as finished.
- An own OBJ/FBX is imported, displayed and exported as FBX.
- The export report is complete.
- The unit tests pass.
- A UE 4.23 spike is documented: either successful or with a clear fallback decision.

### 9.3 Phase Overview (Summary)

| Phase | Result | Hard dependency |
|---|---|---|
| 3 – Asset Browser | Index, search, filters, thumbnails, favorites, drag-and-drop | SQLite, Magick.NET, viewport |
| 4 – Mesh Studio | Viewport, transformations, normals/UV, static/skeletal, batch | Assimp, Three.js, Blender |
| 5 – Texture Studio | Conversion, channels, alpha, optimization, batch | Magick.NET |
| 6 – Material Studio | `.ofmtmat`, PBR parameters, preview, UE export | Viewport, UE 4.23 spike |
| 7 – Animation Studio | FBX clips, timeline, skeleton, export | Assimp, Three.js, Blender |
| 8 – Project Manager | `.uproject`, UE version, UEFN separation, status | none |
| 9 – Export Center | Profiles, folder structure, manifest, reports | Phases 3–7, UE 4.23 spike |
| 10 – Polish | Performance, logs, UI, accessibility | all modules |
| 11 – Release | Installer/MSIX, signing, SBOM, docs | Phase 10 |

The detailed requirements are in the brief. They are refined per phase in a separate specification, not in this Phase 1 report.

### 9.12 Concrete Next Step

**Next step:** Start Phase 2, but only with the vertical slice.

The first task is **not** "build all ten pages". The first task is:

> Send an own test model (cube with texture and simple animation) through the entire chain: import → preview → FBX export → UE 4.23 import → report.

If this chain works, the architecture is proven. If it does not work, the architecture is corrected before the UI and modules grow.

**Recommended first decision points:**

| Decision | Test | Fallback |
|---|---|---|
| WinUI 3 + WebView2/Three.js | 1 million triangles, orbit, animation | Avalonia + OpenGL or WinUI + Direct3D |
| Blender integrated FBX exporter | scaling, axes, skeleton | Blender with configurable add-on; BetterFBX optional |
| UE 4.23 Python import | static, skeletal, animation, textures | Documented manual import guide + manifest |
| UAssetAPI 4.23 | read own `.uasset` | Remove UAssetAPI from v1.0; file metadata only |
| SQLite index | 10,000 files | File system scan with cache |

---

## 10. Open Items and What Was Not Tested

### 10.1 Open Technical Items

1. UE 4.23 Python API: concrete property names and enums have not yet been checked against a real 4.23 installation.
2. Blender versions: 4.2 LTS, 4.5 LTS and 5.x have not yet been compared.
3. FBX scaling and axes: derived only from UFMT code, not measured.
4. Three.js performance with large skeletal meshes: not measured.
5. Material instance creation in UE 4.23: not tested.
6. Project creation in UE 4.23: not tested.
7. UAssetAPI write path for 4.23: not tested; not planned for v1.0.
8. Windows long path behavior: not tested.
9. Windows 10 and WebView2 Evergreen runtime: not tested.
10. Installer/signing: not planned, only recommended.

### 10.2 Untested UFMT Features

- Fortnite skin export,
- Fortnite emote export,
- Blender preview,
- UE cook,
- AssetRegistry injection,
- package creation,
- behavior with damaged assets.

These features were only read, not executed. The README describes them, but the README is not a test result.

### 10.3 Open Legal Items

- The exact license of the bundled `PhysicsImporter` ZIPs was not checked. They are not needed for OFMT.
- The origin of individual Fortnite assets is not documented. They are not adopted.
- The trademark and font licenses of Burbank were not checked in detail. The fonts are not adopted.
- A legal review of the own license, third-party licenses and trademark use is required for release.

---

## Appendix A: Evidence

### A.1 Build

```text
dotnet build UFMT.sln -c Release
→ ERROR NETSDK1032
  RuntimeIdentifier 'win-x64' and PlatformTarget 'arm64' are not compatible.

dotnet build UFMT/UFMT.csproj -c Release -p:Platform=x64
→ 0 errors
→ 5,690 warnings
→ 25.06 seconds
→ UAssetAPI.dll and UFMT output generated
```

### A.2 Environment

```text
Windows: 10.0.26200 (Windows 11)
.NET SDK: 10.0.401
.NET Runtimes: 8.0.31, 10.0.12
Project: C:\Users\junis\Downloads\Ultimate-Fortnite-Modding-Tool-1.6.2
```

### A.3 File Sizes

```text
UFMT/Assets:          116 MB
UFMT/CookedUeAssets:  2.7 MB
UFMT/RawUeAssets:     7.3 MB
UAssetAPI:            177 MB
UAssetAPI TestAssets: 51 MB
```

### A.4 Source Code Scope

```text
UFMT C#/XAML: 8,113 lines
UFMT C# files: 36
UFMT XAML files: 5
SkinsPage.xaml.cs: 1,479 lines
EmotesPage.xaml.cs: 740 lines
AssetRegistryHelper.cs: 1,210 lines
UeVersion.cs: 448 lines
```

### A.5 Version Hashes

The following files are byte-identical to `zyron999/Ultimate-Fortnite-Modding-Tool` tag `v1.6.2`:

```text
README.md                               d0e31880d3ba8d279df5a8c1f7d16c1cfc567f0e91318a5fa0f5ff446a47c90a
LICENSE                                 97d16410345c9792273e5803ed83bd4db2ab7fea51c6c9b8c65a96bca898ccce
UFMT/UFMT.csproj                        be78076c54d875f1eefd54a06ca53952603a8ccff651269d92c45a03720bc943
UFMT/UI/MainWindow.xaml                 407cfdc59459e586f7236206f605a1a77aeac5089c382cc98c87009d83c46489
UFMT/UI/SkinsPage.xaml.cs               529b8457fdbb3b13e99565beb60672eca28832880839125e82aba30019bb9acf
UFMT/Assets/PythonScripts/UE_Import_Skin.py  9bd7020817226e130bf8ec368d76d345bdca525e70d1ec5ccb763e70258ad182
```

---

## Appendix B: Key Files for Further Work

| File | Meaning |
|---|---|
| `UFMT/UFMT.csproj` | Target framework, packages, platforms |
| `UFMT/UI/MainWindow.xaml` | Current navigation (only Skins/Emotes) |
| `UFMT/UI/SkinsPage.xaml.cs` | Skin pipeline, export, UE calls |
| `UFMT/UI/EmotesPage.xaml.cs` | Emote pipeline |
| `UFMT/UnrealEngine/UeVersion.cs` | UE/Fortnite versions, byte patches |
| `UFMT/FnAssetsLogic/FnVersions.cs` | Fortnite version parameters |
| `UFMT/UnrealEngine/UnrealProcessRunner.cs` | UE process invocation, temp JSON |
| `UFMT/Blender/FbxConverter.cs` | PSK/PSA → FBX |
| `UFMT/Blender/BlenderPreviewRenderer.cs` | Blender preview |
| `UFMT/AssetRegistry/AssetRegistryHelper.cs` | AssetRegistry injection (do not adopt) |
| `UFMT/u4Pak/u4Pak.cs` | Pak v3 port (not needed for OFMT) |
| `UAssetAPI/UAssetAPI/UAssetAPI.csproj` | UAssetAPI 1.1.1, net8.0 |
| `UAssetAPI/UAssetAPI.Tests/AssetUnitTests.cs` | 4.23 test cases |
| `UAssetAPI/NOTICE.md` | Apache-2.0 parts |

---

## Appendix C: Sources

- UFMT repository: `https://github.com/zyron999/Ultimate-Fortnite-Modding-Tool`
- UFMT release v1.6.2: `https://github.com/zyron999/Ultimate-Fortnite-Modding-Tool/releases/tag/v1.6.2`
- UAssetAPI: `https://github.com/atenfyr/UAssetAPI`
- UAssetAPI license: `https://github.com/atenfyr/UAssetAPI/blob/master/LICENSE`
- QueenIO: `https://github.com/Code-Vein-Tool-Hub/QueenIO`
- AssetRegistryTool: `https://github.com/Code-Vein-Tool-Hub/AssetRegistryTool`
- JsonAsAsset: `https://github.com/JsonAsAsset/JsonAsAsset`
- u4pak: `https://github.com/panzi/u4pak`
- UE 4.23 release notes: `https://www.unrealengine.com/blog/unreal-engine-4-23-released`
- Blender PSK/PSA add-on: `https://extensions.blender.org/add-ons/io-scene-psk-psa/`
- BetterFBX: `https://blendermarket.com/products/better-fbx-importer--exporter`
- House Industries font license: `https://houseindustries.com/license/`
- ZstdSharp.Port (MIT): `https://www.nuget.org/packages/ZstdSharp.Port`
- .NET support policy: `https://dotnet.microsoft.com/platform/support/policy/dotnet-core`

---

## Appendix D: Decision Template for Phase 2

**Question 1:** Should OFMT use WinUI 3 + WebView2/Three.js or Avalonia + OpenGL?

**Recommendation:** WinUI 3 + WebView2/Three.js. Reason: existing C#/WinUI experience, native Windows behavior, fast professional viewport. Fall back after the prototype if performance or offline behavior is insufficient.

**Question 2:** Should UAssetAPI be included in v1.0?

**Recommendation:** Only optional and read-only for own `.uasset` metadata. No writing, no templates, no Fortnite assets.

**Question 3:** Should PSK/PSA be supported?

**Recommendation:** Not in v1.0. The brief requires FBX/OBJ/GLTF/GLB/PNG/TGA/JPG/WAV. PSK/PSA brings GPL add-on dependencies and Fortnite proximity without being necessary for custom UE 4.23 projects.

**Question 4:** Should export be automated or documented?

**Recommendation:** Both, in this order: first a tested, documented FBX/texture/JSON export with import guide. Then an optional UE 4.23 Python script. If automation is not reliable, the guide remains the official path. This matches the brief.

**Question 5:** What is the first visible milestone?

**Recommendation:** A launchable app with a dark UI, ten navigation items, a real asset index and an imported, rotated, textured test cube in the viewport. No empty menus, no fake-ready buttons.
