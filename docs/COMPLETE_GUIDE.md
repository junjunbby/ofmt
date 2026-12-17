# OFMT – Complete Guide from Zero

This guide walks you step by step through the complete setup and use of OFMT: installing the programs, setting paths, preparing the 14.60 build, exporting assets, cooking models/sounds in Unreal, editing items and weapons, creating and linking DataTables, building, deploying and checking the result in the test build.

**Important and honest:** The steps for Windows, WinUI, Unreal Engine and the real Fortnite 14.60 client could not be performed in the Linux development environment. What has been tested is the backend, CLI, fixtures, app-stub compilation, XAML structure and rendered previews. Where a step only works on Windows/Unreal, this is stated explicitly. Nothing here is made up; all commands and paths match the code in this repository.

---

## 1. What OFMT does

OFMT is a local modding studio for Fortnite 14.60 assets:

- **Asset Library:** browse, catalog and export local `.uasset`/`.uexp` files, models and textures.
- **Item Studio:** scan items and weapons, read and change properties, compare numbers, build packages and deploy them to a local test build.
- **UAsset Workbench:** read and write `.uasset`/`.uexp` directly (properties, DataTables, rows, columns, JSON, header, names, imports, exports), including DataTable creation and item linking.
- **Unreal cooking:** cook your own Unreal project with `UnrealEditor-Cmd.exe -run=Cook`, stage the cooked `Content`, pack it as a classic `.pak` or IoStore container and optionally deploy it to the Paks folder.
- **Settings:** interface, all paths and tool locations stored globally in `%LOCALAPPDATA%\OFMT\settings.json`.

OFMT works only with local files that you provide yourself. Originals are never overwritten. It contains no Fortnite or Epic assets, no AES keys and no game files.

---

## 2. Installing the prerequisites

### 2.1 Required

| What | For | Note |
|---|---|---|
| Windows 10/11 x64 | OFMT app (WinUI 3) and Unreal | The app is a Windows desktop app. |
| .NET 10 SDK | Building and running app/CLI | https://dotnet.microsoft.com/download |
| Microsoft Edge WebView2 Runtime | 3D viewport in the app | Usually already installed; otherwise download the Evergreen Runtime from Microsoft. |
| Unreal Engine 4.26 (Editor) | Cooking models, sounds, textures | Fortnite 14.60 is based on UE 4.26. `UnrealEditor-Cmd.exe` must be present. |
| Local Fortnite 14.60 test build | Deploy target and verification | Only your own local test build; do not modify other installations. |

### 2.2 Tools (depending on the task)

| Tool | For | Required? |
|---|---|---|
| FModel | Exporting assets from the 14.60 build (`.uasset`, `.uexp`, models, textures) | For exporting from the build |
| UAssetGUI | Visual asset editing, cross-checking | Optional, recommended |
| Blender | FBX export and model verification | For model export/verification |
| retoc | Building IoStore containers (`.utoc`/`.ucas`) and converting Legacy ↔ Zen | For IoStore/Zen; classic `.pak` is native |
| repak | Independent verification of classic `.pak` files | Optional; the built-in PakReader always verifies |
| UAssetAPI | Included in the repository under `UAssetAPI/` | Already included |

Automatic detection searches for tools on `PATH` and in common folders. You can set any location explicitly in the settings; configured paths take precedence.

### 2.3 Installing and setting up the tools (what to do where)

The user interfaces of third-party tools may differ slightly between versions; the steps below describe the usual setup.

1. **.NET 10 SDK:** Download and install the installer from https://dotnet.microsoft.com/download. Then check in a new PowerShell window: `dotnet --version` must show a 10.x version.
2. **Microsoft Edge WebView2 Runtime:** If the 3D viewport stays empty, install the Evergreen Runtime from Microsoft (usually present on Windows 10/11).
3. **Unreal Engine 4.26:** Open the Epic Games Launcher → **Unreal Engine** → **Library** → **+** → select version **4.26** → **Install**. Use e.g. `C:\Program Files\Epic Games\UE_4.26` as the install folder. Then check in Explorer that `Engine\Binaries\Win64\` exists. In UE 4.26 the cook command is usually `UE4Editor-Cmd.exe`, in newer engines `UnrealEditor-Cmd.exe`; OFMT accepts both files and also the engine folder.
4. **FModel:** Download from https://fmodel.app/ (or the releases at https://github.com/4sval/FModel/releases), extract it and start `FModel.exe`. In FModel, enter the Paks folder of your 14.60 build under **Settings/Directory**, add your own AES key for 14.60 under **Settings/Encryption** and restart FModel. Then open the Paks. Enter `FModel.exe` in OFMT under **FMODEL.EXE**.
5. **UAssetGUI:** Download the releases from https://github.com/atenfyr/UAssetGUI/releases, extract them and keep `UAssetGUI.exe` ready. Enter it under **UASSETGUI.EXE** (optional, recommended).
6. **Blender:** Download and install from https://www.blender.org/download/. The file `blender.exe` is usually under `C:\Program Files\Blender Foundation\Blender <Version>\blender.exe`. Enter it under **BLENDER.EXE**.
7. **retoc (IoStore/Zen):** `retoc` 0.1.5 is embedded in OFMT and is automatically extracted to the `Tools` folder next to the `.exe` on first use, with SHA-256 verification (fallback `%LOCALAPPDATA%\OFMT\Tools`). Licences are placed alongside it. A manually set path under **RETOC.EXE** remains a fallback/override.
8. **repak:** `repak` 0.2.3 is also embedded and is extracted automatically in the same way for package verification; **REPAK.EXE** is only an optional override. UnrealPak, Blender, UE Python, vgmstream-cli and `oo2core_9_win64.dll` are not bundled; they are detected automatically (with setup hint/download link).
9. **Check in OFMT:** After each entry in **SETTINGS → PATHS & TOOLS**, use **BROWSE…** (select file or folder). To the right of the field, **File found** or **Folder found** must appear. Then press **SAVE SETTINGS**; only then are the paths saved globally.

---

## 3. Building and starting OFMT

In the repository folder (where `OFMT.slnx` lives):

```powershell
dotnet build OFMT.slnx -c Release
```

Build only the CLI:

```powershell
dotnet build src/Ofmt.Cli/Ofmt.Cli.csproj -c Release
```

Windows quick test (builds the solution, runs the CLI self-tests, checks paths, writes a report; details in `docs\WINDOWS_SMOKE_TEST.md`):
```powershell
scripts\windows-smoke.cmd
# or: powershell -NoProfile -ExecutionPolicy Bypass -File scripts\windows-smoke.ps1
```

Start the app (Windows):
```powershell
dotnet run --project src/Ofmt.App/Ofmt.App.csproj -c Release
```

Start the CLI:

```powershell
dotnet src/Ofmt.Cli/bin/Release/net10.0-windows/ofmt.dll --help
```

On first start OFMT creates `%LOCALAPPDATA%\OFMT\`. Legacy data is migrated automatically once (`LegacyDataMigration.EnsureMigrated()`): first from `%LOCALAPPDATA%\OnyxStudio\` (previous name, including `settings.json` and extracted `Tools`), then from the older `%LOCALAPPDATA%\S9Studio\`. Missing files are copied (settings, catalog, `weapon_mods`, exports, tools, etc.); existing files in `%LOCALAPPDATA%\OFMT\` are **never overwritten**, the old folders stay untouched, and `webview2` and `viewport-runtime` caches are skipped. The marker file `.migrated-from-legacy` is written only after complete success; failed copies are retried on the next start. Old raw sidecars `.onyxraw.json` are still read and written as `.ofmtraw.json` on save. This is deliberate legacy compatibility; details and removal conditions are in [`LEGACY_COMPATIBILITY.md`](LEGACY_COMPATIBILITY.md). The old Blender protocol fallback `ONYXSTUDIO_STAGE` was removed (the bundled `export_fbx.py` only sends `OFMT_STAGE`).

Environment variables: OFMT primarily reads `OFMT_*` (e.g. `OFMT_BLENDER`, `OFMT_UASSETGUI`, `OFMT_FMODEL`, `OFMT_REPAK`, `OFMT_RETOC`, `OFMT_UE423`, `OFMT_UE_ROOT`, `OFMT_UNREAL_EDITOR`, `OFMT_FORTNITE_PATH`, `OFMT_RETRAC_MODS`, `OFMT_DESCRIPTIONS`, `OFMT_VGMSTREAM`). The old `ONYXSTUDIO_*` variables (and the generic variables `FORTNITE_PATH`, `RETRAC_MODS_PATH`, `UE4_ROOT`, `UNREAL_ENGINE_PATH`, `VGMSTREAM_PATH`) are still read as fallbacks.

---

## 4. Setting all paths in the settings

Open **SETTINGS** in the top right of the app. The **PATHS & TOOLS** section contains all 14 paths (new: **RAW ASSETS FOLDER** for raw sources). Each field has:

- a **BROWSE…** button (file or folder selection),
- a status display (**File found**, **Folder found**, **File not found**, **Folder not found** or **Not set · auto-detect / optional**),
- a note explaining what the path is used for.

Empty fields mean: automatic detection as a suggestion. Filled fields take precedence. **SAVE SETTINGS** stores UI and path changes together in `%LOCALAPPDATA%\OFMT\settings.json`. Non-existent, non-empty paths are rejected on save; the message names the affected field. **DETECT TOOLS** fills empty fields with found tool paths as suggestions (nothing is saved until you press **SAVE SETTINGS**). **CLEAR ALL** clears the path fields in the form. **CLOSE** and switching to Library, Item Studio or UAsset ask about unsaved changes with **DISCARD CHANGES / KEEP EDITING**. After saving, Item Studio adopts the saved paths (cleared fields fall back to the default), and the workbench sets its mappings file to the saved value as long as no own path is entered there.

| Field in PATHS & TOOLS | Setting in `settings.json` | What to enter | For |
|---|---|---|---|
| UNREAL EDITOR (UNREALEDITOR-CMD.EXE) | `UnrealEditorPath` | `...\Engine\Binaries\Win64\UnrealEditor-Cmd.exe` or the engine folder (e.g. `C:\Program Files\Epic Games\UE_4.26`) | Cooking |
| UNREAL PROJECT (.UPROJECT) | `UnrealProjectPath` | Your `.uproject` file | Cooking |
| 14.60 BUILD FOLDER | `GameBuildPath` | Folder of your local 14.60 test build | Build/container verification |
| PAKS FOLDER (DEPLOY TARGET) | `PaksFolder` | `...\FortniteGame\Content\Paks` of your test build | Deploy |
| EXPORT FOLDER | `ExportRoot` | Destination folder for exported models/FBX | Asset Library export |
| COOK / STAGING FOLDER | `CookStagingRoot` | Working folder for cook logs, staging and packages; empty = `%LOCALAPPDATA%\OFMT\cook` | Cooking/packing |
| MOD WORKSPACE (BACKUPS & BUILDS) | `WorkspaceRoot` | Working folder for item mod backups and builds; empty = `%LOCALAPPDATA%\OFMT\weapon_mods` | Item Studio |
| UASSETGUI.EXE | `UAssetGuiPath` | `UAssetGUI.exe` | Open in UAssetGUI |
| FMODEL.EXE | `FModelPath` | `FModel.exe` | Open FModel |
| BLENDER.EXE | `BlenderPath` | `blender.exe` | FBX export/verification |
| RETOC.EXE | `RetocPath` | `retoc.exe` | IoStore output (override; otherwise embedded retoc 0.1.5) |
| REPAK.EXE | `RepakPath` | `repak.exe` | Package verification (override; otherwise embedded repak 0.2.3) |
| MAPPINGS (.USMAP, OPTIONAL) | `MappingsPath` | Default `.usmap` for the UAsset Workbench | Workbench mappings |
| RAW ASSETS FOLDER | `RawAssetsFolder` | Folder for raw files (textures, sounds, meshes); empty = `<CookStaging>\RawAssets` | Raw Assets tab |

In addition, OFMT always remembers the last opened workspace (`Ui.LastWorkspace`), even when **Remember last open workspace** is disabled. The option only decides whether that workspace is used on startup; otherwise the default workspace applies.

---

## 5. Preparing the 14.60 build and assets

1. **Prepare a local test build:** Make your own copy of your Fortnite 14.60 test build that you can safely modify and restore. Check in Explorer that it has the `FortniteGame\Content\Paks` folder with the `.pak` files (e.g. `D:\Fortnite\14.60\FortniteGame\Content\Paks`). In OFMT, enter the parent build folder (`D:\Fortnite\14.60`) under **14.60 BUILD FOLDER** and the Paks folder (`D:\Fortnite\14.60\FortniteGame\Content\Paks`) under **PAKS FOLDER (DEPLOY TARGET)**; both must show **Folder found**, then click **SAVE SETTINGS**.
2. **Open FModel:** Start FModel with the configured Paks folder and AES key (step 2.3). Open the Paks of the 14.60 build.
3. **Export assets:** In FModel, navigate to `FortniteGame/Content/Athena/Items/...` and export the assets you want (right-click → **Save** or export; the label may vary between FModel versions), for example:
   - `Athena/Items/Weapons/WID_....uasset` (along with the matching `.uexp`),
   - the associated DataTable, e.g. `Athena/Items/Weapons/AthenaRangedWeapons.uasset`,
   - models (`.obj`/`.fbx`) and textures (`.png`) for the preview.
4. **Create an export folder:** Put the exported files in a dedicated working folder, e.g. `D:\OFMT\Export\14.60\...`. The structure under `FortniteGame\Content\...` is useful because the app finds DataTables nearby. You can enter this folder under **EXPORT FOLDER** (destination for FBX exports from the Asset Library).
5. **Scan in OFMT:** Open the **Asset Library** or the **Item Studio** and press **SCAN FOLDER** (or **SCAN FILE** for a single `.uasset`). Choose the export folder. **What must happen:** the status line reports loaded items (e.g. "Loaded … item(s)"), the inventory list fills up and a selected item shows properties and – if present – the DataTable row, model, icon and real description. If 0 items appear, check the folder structure and whether `.uasset`/`.uexp` are present together. The app only reads the files; originals stay unchanged.

### 5.1 Pulling descriptions from real assets

OFMT uses real text from your 14.60 assets first and only falls back to the curated English texts. All descriptions are in English.

```powershell
dotnet src/Ofmt.Cli/bin/Release/net10.0-windows/ofmt.dll items descriptions "D:\OFMT\Export\14.60" --install
```

This reads `Description`/`ShortDescription` and the field names from the assets and writes `%LOCALAPPDATA%\OFMT\descriptions.json` (or to another location with `--out <file>`). On the next start (or immediately after `--install`), real asset texts take precedence. Editor tooltips are not included in cooked assets; the short field explanations therefore remain curated. With `--out` you only write the catalog, with `--install` you activate it.

---

## 6. Cooking models, sounds and textures (like UFMT)

OFMT has two main tabs: **Item Modding** (Library, Item Studio, UAsset Workbench as sub-navigation) and **Raw Assets / Cooking** (raw asset editor, cooking pipeline, retoc, cooked raw library). Everything described so far remains reachable in the Item Modding tab.

The complete new workflow is described in `docs\RAW_ASSETS_AND_RETOC.md`: edit textures/sounds/meshes, cook them, insert them into an item mod with one click, and use containers natively (classic `.pak`) or via retoc (IoStore/Zen).

OFMT starts Unreal via the command line in exactly the same way as the reference tool UFMT:

```text
"<UnrealEditor-Cmd.exe>" "<Path\YourProject.uproject>" -run=Cook -TargetPlatform=WindowsNoEditor -unversioned -iterate -NullRHI -NoWindow -Silent
```

Depending on the engine version, the file is called `UnrealEditor-Cmd.exe` (UE 5) or `UE4Editor-Cmd.exe` (UE 4.26). OFMT resolves both names when you enter the engine folder and also accepts the file directly. The arguments after it are identical.

**Important:** The existing cook in **Item Studio** cooks the project as prepared in `Content`. The new **Raw Assets / Cooking** tab first imports raw files (textures, sounds, meshes) into `/Game/OFMTCooked/...` via a generated Unreal PythonScriptCommandlet and then cooks the same project. For this, the **Python Editor Script Plugin** and **Editor Scripting Utilities** must be enabled in the `.uproject`; PSK requires Blender with the PSK add-on, `.psa` is rejected.

### 6.1 Preparing the Unreal project

1. Create or open an Unreal Engine 4.26 project (matching Fortnite 14.60), e.g. `C:\OFMT\MyProject\MyProject.uproject`.
2. Import your models, sounds and textures into Unreal Editor into the appropriate folders under `Content` (e.g. `/Game/Athena/Items/...`). Save the project.
3. Check that the folder `C:\OFMT\MyProject\Content` exists and contains files.
4. In **SETTINGS → PATHS & TOOLS**, enter:
   - **UNREAL EDITOR:** `C:\Program Files\Epic Games\UE_4.26\Engine\Binaries\Win64\UE4Editor-Cmd.exe` (for UE 4.26; for newer engines `UnrealEditor-Cmd.exe`) or simply the engine folder,
   - **UNREAL PROJECT:** `C:\OFMT\MyProject\MyProject.uproject`,
   - **COOK / STAGING FOLDER:** your working folder (or leave it empty),
   - **PAKS FOLDER (DEPLOY TARGET):** the Paks folder of your test build (for deploy).
5. Press **SAVE SETTINGS**.

### 6.2 Cooking in the app

In **Item Studio** there is the card **COOK ASSETS (UNREAL ENGINE)**:

- **COOK & PACKAGE:** cooks the project, stages the cooked `Content` to `<Staging>/FortniteGame/Content`, packs a classic `*_P.pak` (or IoStore if selected as container) and stores the log and manifest.
- **COOK, PACK & DEPLOY:** the same, then copies the new package files into the Paks folder. Existing files are never overwritten.

During the run, the progress bar and text show the current step (Validating, Starting, Cooking, Staging, Packaging, Deploying, Done). Afterwards the result, package path and log path are shown; the activity list contains the verification lines. If the engine, project, `Content` folder or Paks folder is missing, the error message states exactly what is missing and in which field of **Settings → PATHS & TOOLS** to enter it.

### 6.3 Cooking via CLI

```powershell
# First display only the command line (does not start Unreal):
dotnet src/Ofmt.Cli/bin/Release/net10.0-windows/ofmt.dll items cook --dry-run

# Cook and pack (paths from settings or as options):
dotnet src/Ofmt.Cli/bin/Release/net10.0-windows/ofmt.dll items cook --name MyCook

# Cook, pack and deploy to the Paks folder:
dotnet src/Ofmt.Cli/bin/Release/net10.0-windows/ofmt.dll items cook --name MyCook --deploy

# All options:
items cook [--project <file.uproject>] [--editor <UnrealEditor-Cmd.exe>] [--staging <dir>]
           [--name <modName>] [--container classic|iostore] [--paks <folder>] [--deploy]
           [--timeout <minutes>] [--json <file>] [--dry-run] [--no-iterate] [--platform <name>]
```

Process and results:

- After the run, the cooked `Content` is located at `<ProjectFolder>\Saved\Cooked\WindowsNoEditor\<ProjectName>\Content`.
- OFMT copies it to `<Staging>\FortniteGame\Content`.
- The package is named `<name>_P.pak` (classic) or `<name>_P.utoc`/`.ucas` (IoStore, requires `retoc`).
- Log: `<Staging>\<name>_<timestamp>\Logs\cook.log`; manifest: `manifest.json` in the same working folder.
- A non-zero exit code, timeout, cancel, or missing/empty cook folder produces clear error messages with the log path.
- `--json <file>` additionally writes the result as JSON.

**Limitation:** Whether an asset cooked with your UE 4.26 installation loads in a real Fortnite 14.60 client has not been tested in this environment. Use only a local test build and verify there.

### 6.4 Raw Assets / Cooking: editor, insertion and retoc

1. Select the **RAW ASSETS / COOKING** tab. On the left under **RAW ASSETS FOLDER**, choose a folder (or use **ADD FILES**) and press **LOAD FOLDER**.
2. Select an asset in **RAW ASSET FILES**:
   - **Texture:** preview, width/height, file format, compression (`TC_*`), filter (`TF_*`), mip generation, texture group, sRGB, LOD bias, never stream; **CHOOSE REPLACEMENT…** and **SAVE RAW ASSET**.
   - **Sound:** waveform, duration, PLAY/STOP, volume, pitch, looping, load behaviour (`INHERITED`, `RETAIN_ON_LOAD`, `PRIME_ON_LOAD`, `LOAD_ON_DEMAND`, `FORCE_INLINE`), replace.
   - **Mesh:** statistics, import scale, collision (`SimpleAndComplex`, `UseSimpleAsComplex`, `UseComplexAsSimple`), combine/import materials, lightmap UVs; PSK is converted to a skeletal mesh via Blender.
3. On the right under **COOKING PIPELINE (UFMT-STYLE)**, choose a name and container and press **COOK RAW ASSETS**. The steps Validate → Prepare → Blender (PSK only) → Unreal Python Import → Unreal Cook & Package → Collect are shown with status, details, progress and log; **CANCEL** aborts. Invalid editor properties make the Python import fail with a clear message.
4. On success, the asset appears on the left under **COOKED RAW LIBRARY**. **ADD TO ITEM MOD** switches to Item Studio and enters it in **COOKED RAW ASSETS (MERGE INTO THIS ITEM MOD)**. Alternatively, press **INSERT** there. **BUILD PACKAGE** packs the raw asset under `OFMTCooked/...` into the package and writes it into the manifest (`insertedRawAssets`). The status line reports the takeover; **REMOVE** takes it out again. The item references themselves must point to `/Game/OFMTCooked/...` in the edited item, in a DataTable or via a custom asset.
5. On the right under **RETOC ENGINE**: **PACK** (classic `.pak` natively without retoc; IoStore via retoc), **UNPACK** (classic natively; `.utoc` via retoc `to-legacy` + native extraction), **TO LEGACY**, **TO ZEN**; progress/messages are shown in the status and log. If retoc is missing for IoStore/Zen, the message names the download link and classic `.pak` as the native alternative. All paths can be edited on the left under "Engine, Blender & path settings" and saved with **SAVE PATHS**.

CLI: `raw info|list|cook|library` and `retoc info|pack|unpack|to-legacy|to-zen` (details: `docs\RAW_ASSETS_AND_RETOC.md`).

---

## 7. Editing items and weapons

### 7.1 In the app (Item Studio)

1. Open **Item Studio** and scan your export folder (**SCAN FOLDER**).
2. Select an item from the inventory list on the left. The header shows name, ID, rarity, stats, model/icon and the description from the real asset (if present).
3. Choose an approach on the right:
   - **Edit properties:** select a property in the centre (e.g. `DmgPB`, `Rarity`, `Tier`), enter a new value, **ADD CHANGE**.
   - **Replace item:** choose another supported item as replacement.
   - **Import JSON:** export the item JSON, edit it, import it again.
4. **COMPARE · OLD → NEW** shows every change: old number red, new number gold. Numbers outside diffs follow your number colour; diff colours deliberately remain semantic (old red, new gold).
5. **BUILD + DEPLOY** (or **BUILD PACKAGE** / **DEPLOY NEW FILES**) builds the package, verifies it and deploys it to the Paks folder. Originals are backed up and never overwritten.

### 7.2 Changing numbers (example)

- **DmgPB** = damage per bullet at close range (float).
- **DmgMid** / **DmgLong** = damage at medium/long range.
- **FiringRate** = fire rate, **ClipSize** = magazine size, **ReloadTime** = reload time, **MaxSpareAmmo** = reserve ammunition.
- **Spread** / **SpreadDownsights** = spread, **CartridgePerFire** / **BulletsPerCartridge** = cartridges/projectiles per shot, **Durability** = durability.

In the UAsset Workbench you can change the same values directly in the DataTable tree: row → field → value in the number field → **APPLY VALUE**. UAssetGUI works the same way; OFMT can then read the edited file and build it.

### 7.3 In the UAsset Workbench

- Open a `.uasset` (and matching `.uexp`) via **OPEN ASSET**. `.umap` is rejected with a clear message; the workbench does not parse or write levels.
- Tabs: **PROPERTIES**, **JSON**, **DIFF**, **HEADER**, **NAMES**, **IMPORTS**, **EXPORTS**, **CONTAINER** (package, NameMap, imports, exports, soft object paths).
- DataTable tree: select rows and fields, change values, **+ ROW**, **+ COLUMN**, **ADD FIELD**, **DUPLICATE**, **DELETE**; filter by names/types/values/paths.
- **DATA TABLE TOOLS** (with a DataTable export selected): **EXPORT CSV**, **IMPORT CSV**, **EXPORT TABLE JSON**, **IMPORT TABLE JSON**, **VALIDATE DATATABLE**, **RENAME COLUMN**, **DELETE COLUMN**, **RENAME ROW**, **DUPLICATE ROW**. Imports validate first (duplicate rows, missing columns, wrong types) and change nothing on error; `--add-columns`/`--create-rows` or the dialog checkboxes allow new columns/rows.
- **DIFF tab:** **COMPARE WITH…** compares the open asset with another `.uasset`/`.uexp` (header, imports, exports, complete property tree). Text filter and **Only changed** hide identical values; **CLEAR** clears the comparison.
- **BATCH REPLACE REFERENCES IN FOLDER…**: replaces all `FName` occurrences in all assets of a folder (recursive optional) and writes only files with matches into a separate destination folder; read-back per file, errors collected per file.
- **UNDO (Ctrl+Z)** / **REDO (Ctrl+Y)**: up to 20 steps per open asset. Value changes use delta snapshots (only the changed property), structural changes use full snapshots. **HIDE READ-ONLY** hides read-only rows in the tree.
- **COPY ENTRY / PASTE ENTRY**: copy/paste entries, fields, map entries and DataTable rows between assets via the clipboard (JSON format).
- **REPLACE REFERENCES…**: rename all `FName` occurrences in the asset (not `FString` texts). **EDIT MAP TYPE OVERRIDES…**: set map struct types in the format `MapPropertyName=KeyStruct:ValueStruct` (globally in settings or per CLI call).
- **PATCH .USMAP…**, **COMPARE .USMAP…**, **CHECK .USMAP AGAINST ASSET**: patch a `.usmap` to a UE4 version (copy or in-place with `.bak` backup and read-back verification), compare two mappings (versions, names, enums, schemas) or check whether mappings match an asset header.
- **Hardening:** truncated/broken assets, unrealistic header counts, broken NameMaps, invalid UTF-8, overly long names, overly deep trees and path escapes are rejected before loading with a clear message.
- Types: 27 addable kinds including **SoftObjectPath**, **FieldPath**, **Delegate**, **MulticastDelegate**, **RawStruct** (hex) and StringTableEntry text. Read-only remain format/transform text histories, unknown/raw property types and raw exports (JSON or UAssetGUI route). **RawStruct note:** with a known struct type and wrong byte length (e.g. `Guid` with 4 bytes), UAssetAPI may lose subsequent properties; only use the expected length or unknown struct types.
- **SETTINGS → UASSET WORKBENCH**: `EXPAND TREE WHEN AN ASSET OPENS` (`Default`/`All`/`Collapsed`), `Remember expand/collapse per asset (this session)`, `Hide read-only rows in the property tree`.
- **SAVE COPY AS .UASSET** always writes a new file; the source stays unchanged. JSON export/import remains available as an exchange route.
- C# scripts (UAssetGUI) are deliberately not reimplemented (no Roslyn, security); details and honest limits: `docs\UASSET_WORKBENCH_FEATURES.md`.

---

## 8. Creating and linking DataTables

New DataTables are ordinary `.uasset`/`.uexp` files under `/Game/Athena/Items/<Table>`. They require **no cooking and no package** (answer to question 3). The standard schema is prefilled:

- **`AthenaRangedWeapons` and seasonal `*RangedWeapons`:** complete ranged schema `FortRangedWeaponStats` with 164 columns (68 base fields + 96 ranged fields, including name, enum and object columns such as `ReloadType` and `DmgScaleTable`).
- **`AthenaMeleeWeapons` / `*MeleeWeapons`:** complete melee schema `FortMeleeWeaponStats` with 78 columns (68 base fields + 10 melee fields).
- **Generic weapon tables (`<ItemId>_Stats`):** compact 13-column starter set `FortRangedWeaponStats` (`DmgPB` 25, `DmgMid` 24, `DmgLong` 22, `DmgMaxRange` 20, `FiringRate` 5.5, `ClipSize` 30, `ReloadTime` 2.2, `MaxSpareAmmo` 150, `Spread` 2, `SpreadDownsights` 1, `CartridgePerFire` 1, `BulletsPerCartridge` 1, `Durability` as Object/DataTable).
- **Other items:** `FortItemRow` with `MaxStackSize` 1, `UseDuration` 0, `bIsConsumable` false, `Category` Item, `Description` empty.
- For known weapon tables, the row struct always follows the schema; a conflicting default field is replaced on creation.

### 8.1 In Item Studio

1. Select an item.
2. **NEW DATATABLE:** dialog with table name (suggested `<ItemId>_Stats` or `_Data`), row struct (`FortRangedWeaponStats` or `FortItemRow`), row name (suggested = item ID), checkboxes **Prefill standard schema columns** and **Also link this item to the new row**. After **CHOOSE FILE AND CREATE**, choose the save location. The app creates the table, verifies it by reopening it and – if selected – saves a linked item copy under `Linked\<ItemId>.uasset` next to the table. The original item is never overwritten.
3. **LINK DATATABLE ROW:** choose an existing table, row name, handle name (suggested `WeaponStatHandle` or `ItemData`), package path (suggested `/Game/Athena/Items`) and optionally **Create a new handle even if one already exists**. The app saves a linked copy and verifies by read-back that handle, RowName and DataTable import are correct.

### 8.2 In the UAsset Workbench

- **NEW DATATABLE (.UASSET):** create a table with a first row name; known row structs get the standard schema when **Prefill standard schema columns** is set.
- **+ ROW** creates a row, **+ COLUMN** adds a column to all rows, **ADD FIELD** adds a field to the selected row.
- **LINK DATATABLE ROW** links an item to an existing table/row (handle, RowName, package path).

### 8.3 Via CLI

```powershell
# Create a new table with the standard schema and link the item:
dotnet src/Ofmt.Cli/bin/Release/net10.0-windows/ofmt.dll items create-table "D:\OFMT\Export\WID_Assault.uasset" --out "D:\OFMT\Export\NewStats.uasset" --name NewStats --row New_Row

# Without schema / without link:
... items create-table <item.uasset> --out <table.uasset> --no-schema --no-link

# Link an item to an existing table/row:
... items link-table <item.uasset> <table.uasset> <rowName> --out <linkedItem.uasset> --handle WeaponStatHandle --package /Game/Athena/Items

# DataTable in the workbench:
... asset create-table --out <new.uasset> --name <Table> --row-struct FortRangedWeaponStats --first-row <rowName>

# Export, validate, edit and import a DataTable as CSV/JSON:
... asset export-csv <table.uasset> 0 --out table.csv
... asset validate-table <table.uasset> 0
... asset import-csv <table.uasset> 0 table.csv --out <copy.uasset> --add-columns --create-rows
... asset export-table-json <table.uasset> 0 --out table.json
... asset import-table-json <table.uasset> 0 table.json --out <copy.uasset>
... asset rename-column <table.uasset> 0 DmgPB DamageBase --out <copy.uasset>
... asset delete-column <table.uasset> 0 Notes --out <copy.uasset>
... asset rename-row <table.uasset> 0 Row_01 Row_Main --out <copy.uasset>
... asset duplicate-row <table.uasset> 0 Row_01 --new-name Row_Copy --out <copy.uasset>

# Comparison, batch replace and .usmap check:
... asset diff <left.uasset> <right.uasset> --changed-only --filter Dmg
... asset replace-references-folder <folder> OldName NewName --out <outputFolder> [--no-recursive] [--overwrite]
... asset usmap-compare <left.usmap> <right.usmap>
... asset usmap-check <mappings.usmap> <asset.uasset> --engine 4.26
```

**Limitation:** Creation, schema, linking and read-back are tested on fixtures. Whether the real 14.60 client loads newly created tables without further cooking has not been verified; test it in your local test build.

---

## 9. Building, deploying and checking in the test build

1. Set **PAKS FOLDER (DEPLOY TARGET)** to `...\FortniteGame\Content\Paks` of your local test build and save.
2. In Item Studio, choose the container and mod name (e.g. `AssaultRifle_Premium`; `_P` is appended automatically).
3. **BUILD + DEPLOY** (or **BUILD PACKAGE**, then **DEPLOY NEW FILES**). Classic creates `*_P.pak` (V8B, Zlib, mount `../../../`), IoStore creates `*_P.utoc`/`.ucas` via `retoc`.
4. The app verifies the package (built-in PakReader, plus `repak` for classic if installed), backs up changed originals in the workspace and refuses to overwrite existing files in the Paks folder.
5. Start your local 14.60 test build and check the item in the inventory/locker: model, icon, name, description, rarity and stats (e.g. damage compared with the original).
6. If the item does not appear: check whether the `*_P.pak` is directly in the `Paks` folder, whether the name ends with `_P`, whether an older file with the same name exists (it is not overwritten), whether the container matches the build, and whether the log/manifest shows errors. Remove the new file again to reset the test build to its initial state.

### 9.1 Mod Tools (Round B): values, stats, presets, install/rollback

In the Item Studio sub-area **MOD TOOLS** (fourth toggle next to items, weapons, UAsset) you will find the new tools:

- **Full property editor (UAsset Workbench):** All export groups and property types are shown as a tree, including unknown types as editable hex values. Known values show a label and unit (e.g. `Damage`, `FireRate`, `Magazine`). The filter searches name, type, value, label and unit. Before saving, the left card shows the pending changes (`PendingChangesSummary`). Every `SetValue` verifies the value by read-back and reverts the change on error; the message names asset, property and value.
- **Round-trip protection:** An unchanged asset is copied byte-identically on save (baseline of all companion files `.uasset/.uexp/.ubulk/.uptnl`) and then verified with `UAssetRoundTripGuard.VerifyStaged`. Every difference blocks saving with a diff message. With a changed layout (split ↔ single), it is written normally.
- **usmap:** A `.usmap` can be selected under **MAPPINGS (.USMAP)** or in the Mod Tools field; without mappings, the previous readable mode remains active.
- **Stat editor:** When a WID `.uasset` is selected, OFMT reads `WeaponStatHandle` and resolves the matching DataTable row (also unversioned with usmap). The values appear as a table and are offered as editable values. **SAVE TABLE OVERRIDE** writes a new DataTable copy (never the original) and verifies it by read-back. If handle, table or row is missing, a clear message appears.
- **Presets:** `OP weapon` (damage, fire rate, magazine, reload, spread), `Infinite ammo` (magazine, reserve, reload) and `Change rarity` (rarity, parameter e.g. `Legendary`). **APPLY PRESET / PREVIEW DIFF** shows the changes before writing.
- **Batch editing:** Multiple WID paths (one line per path) with one preset: **PREVIEW BATCH PRESET** shows the changes per asset, **BUILD + INSTALL BATCH** builds a separate package per asset (`<ModName>_<WeaponId>`, `_P` and load order automatic) and installs it when a Paks folder is set.
- **AssetRegistry search and reference picker:** `AssetRegistry.bin` (file or Paks folder) is read directly without unpacking packages. The search filters by text; the picker offers mesh, material, texture, sound and weapon. An entry can be swapped into a target property as a reference (**SWAP REFERENCE**, with read-back; the original stays untouched).
- **One-click:** **ONE-CLICK BUILD + INSTALL** loads the item, applies the preset/changes, builds the package with `_P`, optional load order (`pakchunk<n>_<Name>_P`) and installs it. OFMT takes an existing `.sig` from the Paks folder, renames it to match, creates a backup and writes a manifest. **UNINSTALL / ROLLBACK** removes the installed files and restores backups (hash protection if files were modified later).
- **Preflight before packing:** Mod name with `_P`, non-empty mod, staging layout `FortniteGame/Content/...`, engine version (4.26), readable mappings, readable staged assets and references present. On error nothing is packed.
- **Packer:** The default is the built-in classic packer (V8B, Zlib, mount `../../../`), optionally with `repak` verification. If `UnrealPak.exe` (UE 4.26) is set under **SETTINGS → PATHS & TOOLS**, UnrealPak is used instead and the result is read with the built-in PakReader. If no path is set, the built-in packer remains active.
- **CLI:** `mod help` shows `stat show/set`, `preset list/apply`, `batch` (with `--build`), `registry`, `refs`, `preflight`, `install`, `uninstall` and `oneclick`. `weapons build` also supports `--load-order` and `--unrealpak`.

Not included in the app/CLI (deliberately left out): Locres editor, dedicated DDS texture editor with normal flip and 3D preview. The raw asset editor still supports PNG/TGA/JPG/BMP as well as sound preview for PCM WAV.

---

## 10. CLI overview

```text
items scan <fileOrFolder> [--json <file>]
items inspect <file.uasset>
items viewport <fileOrFolder> [--item <id>] [--json <file>]
items build <fileOrFolder> [--item <id>] [--item-json <file.json>]
            [--set <[Role.]Property=Value> ...] [--replace-item <idOrFile> | --replace-custom <file.uasset>]
            [--edited-wid <file.uasset>] [--edited-table <file.uasset>]
            [--name <modName>] [--out <workspaceDir>] [--container classic|iostore]
            [--build-folder <path>] [--paks <PaksFolder>]
items export-model <file.uasset|folder|model> [--item <id>] [--out <dir>]
items descriptions <assetOrFolder> [--out <descriptions.json>] [--install]
items create-table <item.uasset> --out <table.uasset> [--name <Table>] [--row-struct <Struct>]
                   [--row <rowName>] [--no-schema] [--no-link] [--link-out <itemCopy.uasset>]
                   [--single|--split] [--overwrite]
items link-table <item.uasset> <table.uasset> <rowName> --out <linkedItem.uasset>
                 [--handle <name>] [--package <folderOrPackage>] [--new-handle]
                 [--single|--split] [--overwrite]
items cook [--project <file.uproject>] [--editor <UnrealEditor-Cmd.exe>] [--staging <dir>]
           [--name <modName>] [--container classic|iostore] [--paks <folder>] [--deploy]
           [--timeout <minutes>] [--json <file>] [--dry-run] [--no-iterate] [--platform <name>]
items pak-info|pak-list|pak-extract|pak-pack|pak-verify ...
items retoc-info|retoc-list|retoc-verify|retoc-to-legacy|retoc-to-zen ...
retoc info|pack|unpack|to-legacy|to-zen ...          (native classic .pak engine + retoc integration for IoStore/Zen)
raw info|list|cook|library ...                       (raw asset editor, cooking pipeline, cooked library)
items open-uassetgui <file.uasset>
items fmodel [path]
asset create-table --out <new.uasset> [--name <TableName>] [--row-struct <Struct>] [--first-row <rowName>] [--no-schema] [--single|--split] [--overwrite]
asset tree|set|replace-references|copy-node|paste-node|patch-usmap|usmap-info ...   (workbench; details: asset help)
asset export-csv|import-csv|export-table-json|import-table-json|validate-table|rename-column|delete-column|rename-row|duplicate-row ...
asset diff|replace-references-folder|usmap-compare|usmap-check ...   (diff, batch and .usmap tools)
selftest [--json <report.json>] [--keep]
asset ...   (Asset Library, workbench, DataTable and type commands; --map-overrides global, --hide-readonly for tree)
```

All path options fall back to the global settings. If a path is missing, the CLI names the affected field under **Settings → PATHS & TOOLS**.

---

## 11. Troubleshooting

| Message / problem | Cause | Solution |
|---|---|---|
| `Unreal Editor executable (UnrealEditor-Cmd.exe) was not found` | No editor configured or wrong path | Set **SETTINGS → PATHS & TOOLS → UNREAL EDITOR** (file or engine folder) |
| `No Unreal project (.uproject) is configured` | Project missing | Set **UNREAL PROJECT** to the `.uproject` |
| `The Unreal project has no Content folder` | Project folder has no `Content` | Import assets in Unreal Editor or check the project |
| `Unreal cook failed with exit code …` | Unreal cook error | Open `cook.log`; the last output lines are included in the message |
| `Unreal cook timed out` | Cook took longer than the limit | Check the log or increase `--timeout` |
| `no cooked Content folder was found` | Cook ended with 0, but no `Saved/Cooked/.../Content` | Check project name/platform, open the log |
| `Choose a Paks folder in Settings → PATHS & TOOLS → PAKS FOLDER` | Deploy without Paks folder | Set **PAKS FOLDER** or pass `--paks` |
| `Not saved: path not found for …` | Entered path does not exist | Correct the path or clear the field (auto-detect) |
| `retoc was not found` | IoStore/Zen selected, but `retoc.exe` missing | Set **RETOC.EXE** or choose classic `.pak` (native, without retoc) |
| `Unreal imported no object` / import step fails | Python plugin missing or source file cannot be imported | Enable Python Editor Script Plugin + Editor Scripting Utilities in the `.uproject`; check import.log |
| `Cooking finished, but no cooked .uasset was found` | Asset did not land under `/Game/OFMTCooked` or the cook did not pick it up | Check import log and cook log; verify project Content and path `/Game/OFMTCooked` |
| `Raw asset … is no longer in the raw library` | Raw asset was deleted/moved from the library | Cook again in **Raw Assets / Cooking** and insert it again in Item Studio |
| DataTable link fails | Table/row/handle missing or original path selected | Check table and row; choose a new output destination for the linked copy |
| Item not visible in the test build | Package not in the Paks folder, wrong name/container or conflict | See section 9, step 6 |

---

## 12. What is tested and what is not

**Tested (Linux development environment):**

- Build of CLI and app stub (WinUI references, XAML structure, code-behind compilation); XAML XML well-formedness.
- New round: `RawCookingAndRetocTests` (19 tests) for texture/sound/mesh editor including JPG/TGA format detection, import script with real UE property names, cooking steps with fake runners including Blender, validation including PSA rejection, cancellation, raw asset insertion into staging/manifest/package, missing files, native classic `.pak`/retoc paths, retoc output path and IoStore version, IoStore errors without retoc, two-tab mapping and XAML/code-behind wiring.
- Unit and integration tests for cooking command line, error cases with injectable process runner, staging/pack/deploy with fake cook output, path settings, DataTable schema/creation/linking, description extraction, UI settings logic, UAsset workbench (editing, saving, DataTables, JSON, new types, replace all references, map overrides, clipboard, undo/redo, container tree, `.usmap` patcher, friendly errors, large table 120×3) and source asserts for app wiring.
- **Full suite (2026-12-17):** **349 passed, 0 failed, 5 skipped (354 tests)**. The 5 skipped `[AssimpFact]` tests need the native Assimp loader (not loadable on Linux, active on Windows). New: `AllPropertyTypesTests` (4), `WeaponPropertyNameTests` (4), `CustomItemTests` (8), `WeaponStatsCoverageTests` (6, including AthenaRangedWeapons/AthenaMeleeWeapons and seasonal *RangedWeapons with 164/78 columns) as well as the platform-independent `ProcessRunnerTests`.
- **Windows test checklist:** `docs/WINDOWS_TEST_CHECKLIST.md` + `scripts/windows-test-checklist.ps1` for PC items 1, 3, 4, 5; legacy paths in `docs/LEGACY_COMPATIBILITY.md`.
- Round 8 tests: `DataTableToolsTests` (CSV/JSON, validation, columns/rows), `DiffBatchTests` (diff, changed-only, batch replace), `UiLogicTests` (expansion, undo history, selection/clipboard target, filter, refresh plans), `HardeningTests` (broken/truncated assets, counters, UTF-8, depth, path escape, fuzz), `PerformanceTests` (1,000/5,000 rows × 13 columns), `PropertyTypeCatalogTests`, `RealisticFixtureTests` (Map/Struct/SoftObjectPath/FieldPath/Delegate/RawStruct/StringTableEntry/AssetObject), `UsmapToolsTests` (synthetic mappings, comparison, asset check), `UndoDeltaTests`.
- Branding/migration tests: `BrandingAndMigrationTests` checks OFMT branding in app, CLI, manifest, solution and settings path, migration from `OnyxStudio` and the older `S9Studio` (settings, tools, workspaces, no overwriting, cache skip, marker/retry), the `OFMT_*`/`ONYXSTUDIO_*` env fallback and reading/renaming old `.onyxraw.json` sidecars.
- CLI runs with fixtures: `selftest` (16/16, including CSV/JSON import/export, validation, diff, batch replace, `.usmap` compare/check and guard error cases), `items cook --dry-run`, `items descriptions`, `items create-table`, `items link-table`, `items build`, `asset` commands.
- Rendered OFMT previews under `docs/screenshots/` (not real app screenshots; renderer under `tools/screenshot-renderer/`).
- Windows quick test `scripts\windows-smoke.ps1`/`.cmd`: validated by source/test only (not run on real Windows).

**Not tested (needs Windows/Unreal/Fortnite):**

- Real WinUI app, file selection dialogs, real Windows clipboard, keyboard events, WebView2 viewport, visual appearance of the new toolbar/container view and scaling.
- Real run of `UnrealEditor-Cmd.exe -run=Cook` and real loading of cooked/saved assets in Fortnite 14.60.
- Real deploy into a 14.60 test build and behaviour of newly created DataTables in the real client.
- Real 14.60 assets and real large `.usmap` files from the user (only synthetic fixtures and a minimal `.usmap` tested).
- UAssetAPI behaviour with a known struct type and wrong RawStruct byte length and with UE5 `SoftObjectPathList` (documented limitations).
- Windows quick test under real Windows PowerShell (only syntax/source asserts checked).

Details and limits of the workbench: `docs\UASSET_WORKBENCH_FEATURES.md`; Windows test: `docs\WINDOWS_SMOKE_TEST.md`; troubleshooting: `docs\TROUBLESHOOTING.md`.

---

## 13. Round C: embedded tools and research features

### 13.1 Embedded tools and setup

- **repak 0.2.3** and **retoc 0.1.5** (Windows x64) are stored as gzip-compressed embedded resources in `src/Ofmt.Weapons/EmbeddedTools/`. On first use OFMT extracts them with SHA-256 verification to `Tools` next to the executable (fallback `%LOCALAPPDATA%\OFMT\Tools`) and places the licence texts (`repak-LICENSE-MIT.txt`, `repak-LICENSE-APACHE.txt`, `retoc-LICENSE-MIT.txt`) alongside them. A manually set path, environment variable or PATH still takes priority.
- **Not bundled:** UnrealPak, Blender, UE Python, vgmstream-cli and `oo2core_9_win64.dll`. OFMT locates them automatically (game/UE installation, `OFMT_UE_ROOT`/`UE4_ROOT`, `OFMT_FORTNITE_PATH`/`FORTNITE_PATH`, `OFMT_BLENDER`, `PATH`, program folders) and otherwise provides clear setup hints including a download link. Old `ONYXSTUDIO_*` variables are read as fallbacks.
- **UAssetAPI** is built in as source code; the new services are based on it (no optional external DLLs).
- CLI: `mod tools list`, `mod tools extract [--dir <folder>]`, `mod tools locate`, `mod tools setup`.

### 13.2 AssetRegistry.bin and .fbkp

- `mod registry <AssetRegistry.bin|folder|.fbkp> [--query <text>] [--max <n>]` continues to search directly in the registry binary scan.
- `.fbkp` files (FModel path lists, LZ4 frame-compressed or uncompressed) as well as JSON/text path lists are read; FModel paths `FortniteGame/Content/...` are normalized to `/Game/...`.

### 13.3 Editing Locres

- `mod locres show <file.locres> [--query <text>] [--max <n>]` reads Locres v0–v3 (Legacy, Compact, Optimized CRC32/CityHash64), showing Namespace::Key = Text.
- `mod locres set <file.locres> --key <Namespace::Key|Key> --value <text> --out <file.locres> [--overwrite]` writes a verified copy (read-back comparison), keys and hashes are preserved; the original stays untouched.

### 13.4 DataTable grid

- `mod table show <table.uasset> [--row <name>] [--usmap <file>]` shows columns and rows.
- `mod table set <table.uasset> --row <name> --col <column> --value <text> --out <table.uasset> [--single|--split] [--overwrite]` changes a cell via `UAssetWorkbench.SetValue` and verifies the copy by read-back.

### 13.5 Texture editor and normal flip

- `mod texture info <file>` and `mod texture <in> <out> [--normal-flip] [--overwrite]`: PNG/TGA/JPG/BMP/DDS in and out; `--normal-flip` inverts the green channel (DirectX ↔ OpenGL). The raw asset editor now also supports `.dds`.

### 13.6 Sound

- The raw asset editor plays WAV/OGG/MP3/FLAC and replaces sounds with a backup (`.ofmtraw.bak`).
- `mod sound formats` lists formats; `mod sound <in> <out.wav> [--vgmstream <path>]` copies WAV or decodes WEM/ADPCM/FSB/BIKA/XMA/AT9 to WAV via an optionally detected `vgmstream-cli` (not bundled).

### 13.7 Diff between assets or builds

- `mod diff <left> <right> [--ext .uasset] [--changed-only] [--filter <text>] [--usmap <file>] [--json <file>]`: two files are compared property-accurately via `UAssetDiffService`, two folders by size + SHA-256 (Added/Removed/Changed).

### 13.8 Blender PSK/PSA → FBX and cook queue

- `mod blender <mesh.psk> <out.fbx> [--psa <anim.psa>] [--blender <blender.exe>]`: Blender CLI script imports PSK and optionally PSA, exports armature/mesh with skinning and baked animation as FBX. The script tries both common PSK/PSA add-on operators (`import_scene.psk/psa` and `psk/psa.import_file`).
- The raw cook pipeline accepts PSA files when a PSK file with the same name exists (shared FBX export); orphaned PSA files are still rejected with a clear message.
- `mod cookqueue <rawFolder> --out <workspace> --project <uproject> --editor <UnrealEditor-Cmd.exe> [--blender <blender.exe>] [--paks <PaksFolder>] [--name <modName>] [--container classic|iostore] [--deploy]`: cooks each asset in its own staging run; one failure does not stop the queue.

### 13.9 Physics assets from JSON (JsonAsAsset idea)

- `mod physics <physics.json> --out <folder> [--editor <UnrealEditor-Cmd.exe> --project <uproject>]`: JSON with `name`, `packagePath`, `skeletalMesh`, `bodies` (bone, mass, radius, length) and `constraints` (Bone1/Bone2, limits) is validated and generated as an Unreal Python script (`PhysicsAssetFactory`); with editor + project it is executed immediately.
- Note: The script creates the PhysicsAsset and logs the body/constraint specification; complete body creation via UE Python is limited depending on the UE version and must be checked in Unreal Editor.

### 13.10 Fortnite/Retrac folders and direct installation

- `mod fortnite detect [--root <FortniteGame-folder|Paks-folder>]` detects the installation (`OFMT_FORTNITE_PATH`/`FORTNITE_PATH`, Epic default folders, `C:\Fortnite`, LocalAppData), Paks folder, executable, Oodle DLL and Retrac mods folder (`OFMT_FORTNITE_PATH`/`FORTNITE_PATH`, `OFMT_RETRAC_MODS`/`RETRAC_MODS_PATH`, `Retrac\Mods`, `Paks\Retrac`, `%LOCALAPPDATA%\Retrac\Mods`).
- `mod fortnite install <baseName> <pak-files...> [--retrac] [--root <path>] [--sig <file>] [--backup-root <folder>] [--no-overwrite]` installs directly into Paks or Retrac mods with conflict check, backup and manifest.
- `mod fortnite uninstall <baseName> [--retrac] [--root <path>] [--backup-root <folder>] [--force]` removes the mod and restores backups.
- In the app (Mod Tools → Research Tools) there are buttons **DETECT FORTNITE**, **USE PAKS FOLDER**, **USE RETRAC MODS**, which copy the installation folder directly into the Paks field.

### 13.11 3D preview

- The existing model preview/inspection remains unchanged. A new 3D preview for static meshes was deliberately not built in addition (risk/benefit in this round).

### 13.12 UI and tests

- Mod Tools contains a new **RESEARCH TOOLS** card with embedded tools, Locres search/edit, DataTable grid, texture editor/normal flip, diff, Fortnite/Retrac detection, Blender PSK/PSA conversion and physics JSON.
- New test class `RoundCTests`: embedded binaries/licences + SHA-256, tool auto-detection, Locres v0–v3 roundtrip/edit/read-back, `.fbkp` (plain/LZ4/JSON), DataTable grid cell edit, texture PNG↔DDS + normal flip, sound WAV/replace/vgmstream hint, build/asset diff, Blender CLI with PSA and fake runner, cook queue with partial failure, physics JSON, Fortnite detection + install/rollback in Paks and Retrac.
