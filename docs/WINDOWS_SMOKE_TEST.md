# Windows Smoke Test (`scripts\windows-smoke`)

**Last updated:** 2026-12-16  
**Purpose:** Check in one run on the Windows PC that the solution builds, the CLI starts, the engine-independent self-tests pass and the most important paths are correct. After that, a short click guide for the app follows.

The test needs **no Unreal Engine, no Fortnite and no admin rights**. Unreal/Fortnite are touched only for the optional cook dry-run; if the configuration is missing, that is a warning, not an error.

---

## 1. Run it

In the repository folder (where `OFMT.slnx` lives):

```powershell
# Option 1: double-click in Explorer or run in PowerShell/cmd:
scripts\windows-smoke.cmd

# Option 2: directly with Windows PowerShell:
powershell -NoProfile -ExecutionPolicy Bypass -File scripts\windows-smoke.ps1

# Option 3: with options:
powershell -NoProfile -ExecutionPolicy Bypass -File scripts\windows-smoke.ps1 -Configuration Release
powershell -NoProfile -ExecutionPolicy Bypass -File scripts\windows-smoke.ps1 -SkipBuild
powershell -NoProfile -ExecutionPolicy Bypass -File scripts\windows-smoke.ps1 -KeepArtifacts -ReportDirectory artifacts\windows-smoke
```

Requirements: **.NET 10 SDK** (`dotnet --version` shows `10.x`), Windows 10/11 x64. For the app additionally the WebView2 Runtime (usually present on Windows 10/11).

### Options

| Option | Meaning |
|---|---|
| `-Configuration Release` | Build configuration (default `Release`). |
| `-SkipBuild` | No `dotnet build`; only check existing build outputs. |
| `-ReportDirectory <folder>` | Target for report and logs (default `artifacts\windows-smoke`). |
| `-KeepArtifacts` | Keep temporary self-test files (`selftest --keep`). |

### Script flow

1. **Required files and `dotnet`:** checks `OFMT.slnx`, `Ofmt.App.csproj`, `Ofmt.Cli.csproj` and the .NET version (10.x expected, otherwise warning/error with download hint).
2. **Build:** `dotnet build OFMT.slnx -c Release -p:EnableWindowsTargeting=true`; full log in `build.log`. Error → abort with a reference to the log and `docs\TROUBLESHOOTING.md`.
3. **Build outputs:** looks for `ofmt.dll` and `ofmt.exe` under `src\...\bin\<Configuration>`.
4. **Settings file:** reads `%LOCALAPPDATA%\OFMT\settings.json` (if present), reports configured paths and the number of map struct type overrides; if it is missing, there is a hint (warning) about `SETTINGS → PATHS & TOOLS`.
5. **CLI start:** `ofmt.dll --help`.
6. **CLI self-test:** `ofmt.dll selftest --json <report>\selftest.json` – 16 engine-independent checks (engine versions, settings/overrides, DataTable creation, undo/redo, replace all references, clipboard, new property types, save/read-back, cross-asset paste, `.usmap` patch, in-place backup, friendly error messages, CSV/JSON export+validation, DataTable bulk changes/import, asset diff, batch replace, `.usmap` compare/check, guard rejection of truncated files).
7. **Tool detection:** `items tools` (warning if the CLI exits with an error).
8. **Cook dry-run:** `items cook --dry-run` – shows the Unreal command line but does not start Unreal. If Unreal/.uproject is missing, that is a warning with a hint about the path settings.
9. **Report:** writes `report.txt` and `smoke-report.json` to the report folder.

### Exit codes

| Code | Meaning |
|---|---|
| `0` | No errors (possibly warnings, for example settings/paths not set yet). |
| `1` | At least one error (build, CLI start, self-test). Read logs and `report.txt`. |

Under Windows PowerShell 5.1 the report is written as ASCII/UTF-8; the logs are in the same folder (`build.log`, `selftest.log`, `selftest.json`, `tools.log`, `cook-dry-run.log`, `cli-help.log`).

---

## 2. What to click in the app afterwards

Start the app (for example `src\Ofmt.App\bin\Release\net10.0-windows10.0.19041.0\win-x64\ofmt.exe` or `dotnet run --project src\Ofmt.App\Ofmt.App.csproj -c Release`).

### A. Check Settings

1. Open **SETTINGS** in the top right.
2. **PATHS & TOOLS:** check the paths (UNREAL EDITOR, UNREAL PROJECT, PAKS FOLDER, export/workspace folders, optional UASSETGUI/FModel/Blender/retoc/repak, MAPPINGS). Use **BROWSE…** to check that "File found"/"Folder found" appears. Then **SAVE SETTINGS**.
3. In the **UASSET WORKBENCH** section:
   - **EXPAND TREE WHEN AN ASSET OPENS:** choose `Default` (recommended), `All` or `Collapsed`.
   - **Remember expand/collapse per asset (this session):** leave on if the app should remember expand/collapse per asset.
   - **Hide read-only rows in the property tree:** leave off for the first look, then switch on for a test.
   - Press **SAVE SETTINGS** and restart the app once to check that the options are preserved.

### B. UAsset Workbench – basic test

1. Choose **UASSET** in the top bar.
2. **OPEN ASSET** → choose a `.uasset` (or the `.uasset` of a split pair), for example a fixture from `assets/` or your FModel export. Check the engine version `UE 4.26`; for unversioned assets choose the `.usmap` under `.USMAP MAPPINGS`.
3. Expand a row in the tree, select a field with a numeric value, change the value, **APPLY VALUE**.
4. Click **UNDO (Ctrl+Z)** and **REDO (Ctrl+Y)** – the old/new value must come back.
5. Type filter text into the search field (for example `Dmg`); matching branches must open, then clear the filter.
6. Toggle **HIDE READ-ONLY** in the toolbar on/off; read-only rows (for example format text) disappear and reappear.
7. **SAVE COPY AS .UASSET** → save a new file; the source stays unchanged. Reopen the copy with **OPEN ASSET** and check the value.

### C. UAsset Workbench – new features

1. **CONTAINER tab:** click **CONTAINER** in the tab bar; check the package header, NameMap (`#0 …`), imports (`-#1 …`), exports (`+0 …`) and soft object paths if present. Return to **PROPERTIES**.
2. **Map struct type overrides:** open **EDIT MAP TYPE OVERRIDES…** on the left, enter for example `Tracks=MovieSceneTrackIdentifier:MovieSceneTrackIdentifier`, save. Then check in **SETTINGS → UASSET WORKBENCH** or `settings.json` that the entry was saved (the left side shows the summary "Map overrides: …"). For a test without a map property, saving and reopening the dialog is enough.
3. **Replace all references:** open **REPLACE REFERENCES…** on the left, enter a name from the asset (for example a row or field name) and a new name, confirm. The message states how many occurrences were replaced; **UNDO** reverts it. Save with **SAVE COPY AS .UASSET** and reopen the copy.
4. **Clipboard between assets:** open an asset with a DataTable, select a row or field, click **COPY ENTRY**. Open the second asset, select a row or struct as the target, click **PASTE ENTRY**. Then **SAVE COPY AS .UASSET** and check the copy.
5. **Patch `.usmap`:** open **PATCH .USMAP…**, choose a `.usmap`, the target engine (for example `4.26`), an output copy (or in-place with confirmation; a `.bak` backup is created), and patch. Then check with `asset usmap-info <file>` or by reopening that the version matches.

### D. UAsset Workbench – Round 8 features

1. **DataTable CSV/JSON:** select a DataTable export, choose **DATA TABLE TOOLS → EXPORT CSV**; open the file and change a value. Choose **IMPORT CSV**, import the file; then check the value in the tree, test **UNDO** and **SAVE COPY AS .UASSET**.
2. **Validation:** click **VALIDATE DATATABLE**; the summary must appear without errors. Optionally import a CSV with a duplicate RowName or text in a float column and check that a clear message appears and nothing was changed.
3. **Columns/rows:** test **RENAME COLUMN**, **DELETE COLUMN**, **RENAME ROW** and **DUPLICATE ROW** once each with valid names; every change must be reversible with **UNDO**.
4. **Diff:** open the **DIFF** tab, choose **COMPARE WITH…** and select a second `.uasset`/`.uexp`. Type a filter and toggle **Only changed** on/off; **CLEAR** must empty the list.
5. **Batch replace:** test **BATCH REPLACE REFERENCES IN FOLDER…** with a source folder (fixture copies), a separate target folder and an existing/new name; check the result dialog and the written files.
6. **`.usmap` tools:** test **COMPARE .USMAP…** with two mappings (or the same file twice: no differences); test **CHECK .USMAP AGAINST ASSET** with matching and non-matching mappings (clear message, no crash).
7. **Robustness:** open a truncated copy of a `.uasset`; **OPEN ASSET** must show a clear message (file too small/header implausible) and must not crash.

### E2. Raw Assets / Cooking, editor, insertion and retoc

1. Open the **RAW ASSETS / COOKING** tab; the top bar shows exactly two main tabs (**Item Modding**, **Raw Assets / Cooking**), and Item Studio shows the Library/Item Studio/UAsset sub-navigation below it.
2. Set **RAW ASSETS FOLDER** to a folder with a PNG, a WAV and an OBJ/FBX and press **LOAD FOLDER**.
3. Select a texture: a preview must appear; change width/height/compression/filter/mip, **SAVE RAW ASSET** → check the file and `.ofmtraw.json` in the folder. Open a JPG and a TGA file and save without changing the format: extension and sidecar format must be preserved. Select a sound: waveform/duration visible, test **PLAY/STOP**, set looping and loading behaviour, save. Select a mesh: check OBJ statistics, set import scale/collision, save.
4. Enter paths to Unreal Editor, `.uproject` and optionally Blender and press **SAVE PATHS**. Start **COOK RAW ASSETS**: steps must change to RUNNING/SUCCEEDED one after another, log lines appear, and an entry appears under **COOKED RAW LIBRARY** at the bottom left; cancel once with **CANCEL** and check that the step shows CANCELED.
5. Press **ADD TO ITEM MOD**: the app must switch to Item Studio and list the asset under **COOKED RAW ASSETS (MERGE INTO THIS ITEM MOD)** with a clear status message. Build an item: staging contains `FortniteGame/Content/OFMTCooked/...`; `manifest.json` contains `insertedRawAssets`; the `.pak` can be checked with `items pak-list`.
6. **RETOC ENGINE** in the Raw tab: choose a folder with `FortniteGame/Content/...` as input and an output folder, **PACK** (classic) → `.pak` is created; **UNPACK** that `.pak` → files match. **TO ZEN** with an empty output field must use the path `<Staging>/RetocOut/<Name>.utoc` (clear error message without retoc). With `retoc.exe` installed: test TO ZEN/TO LEGACY/PACK IoStore against a test project and then check the temporary `_legacy_tmp` folder (must not remain). Without `retoc.exe`: IoStore PACK/TO ZEN must show the clear message with download link; classic PACK/UNPACK must keep working.

### E. Optional: Item Studio and cook

1. Open **ITEM STUDIO**, **SCAN FOLDER** on a fixture or export folder, select an item, change a property, **ADD CHANGE**, check Compare.
2. Build **BUILD PACKAGE** (without deploy) and check the verification in the result.
3. Only after Unreal 4.26 and your `.uproject` are set in Settings: run `items cook --dry-run` again in the CLI (then the command line must appear) and test **COOK ASSETS** in the app. Deploy only to a local 14.60 test build.

If a step shows an error message: read `docs\TROUBLESHOOTING.md` and the message text; it gives the cause and next step.

---

## 3. Limits

- The script itself was checked in the Linux development environment only through source/syntax checks and test asserts, **not** run under real Windows PowerShell.
- The cook dry-run needs no Unreal start; real cooking and loading in the 14.60 client are still untested.
- `selftest` uses synthetic fixtures and minimal/synthetic `.usmap` files, not real 14.60 assets.
- The new dialogs, the DIFF tab, the DataTable tools card and the `.usmap` dialogs were checked in the Linux environment only through app stub compilation, XAML structure checks and preview mockups – not in the real WinUI app.
