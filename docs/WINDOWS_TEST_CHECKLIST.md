# Windows Test Checklist (Points 1, 3, 4, 5)

**Last updated:** 2026-12-17  
**Purpose:** Work through the PC-only points on JunJun's Windows machine in a structured way.
The script checks the mechanical steps; the manual checks need the real WinUI app, real
tools (Blender, Unreal 4.26, retoc/repak) and real 14.60 assets.

## 1. Automatic: run the script

In the repository folder (where `OFMT.slnx` lives):

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File scripts\windows-test-checklist.ps1
```

The script needs the **.NET 10 SDK** and runs without Unreal, Fortnite and admin rights.

| Step | Checks | Log |
|---|---|---|
| Host / .NET | Windows, PowerShell, `dotnet --version` (10.x) | Console |
| Build | `dotnet build OFMT.slnx -c Release -p:EnableWindowsTargeting=true` including the WinUI app | `build.log` |
| Tests | `dotnet test tests\Ofmt.Tests\Ofmt.Tests.csproj -c Release --no-build -p:EnableWindowsTargeting=true` (on Windows all tests must run, including the 5 Assimp tests) | `tests.log` |
| CLI self-test | `ofmt.dll selftest --json ...` | `selftest.log` / `selftest.json` |
| Smoke test | `scripts\windows-smoke.ps1 -SkipBuild` (paths, tool detection, cook dry-run) | `smoke\smoke-report.json` |
| App EXE | `src\Ofmt.App\bin\Release\net10.0-windows10.0.19041.0\win-x64\ofmt.exe` exists | `report.md` |
| Optional release | `scripts\build-release.ps1` (single-file `ofmt.exe` in `release\`) | `release-build.log` |

Options: `-SkipBuild`, `-SkipTests`, `-RunReleaseBuild`, `-Configuration Release`,
`-ReportDirectory artifacts\windows-test-checklist`. Report: `report.md` in the report folder.
Exit code `0` = all automated checks passed, `1` = at least one error.

> Note: On Linux only the source/syntax was checked; the script has not been run on real
> Windows. The existing `scripts\windows-smoke.ps1` remains usable unchanged.

## 2. Manual: work through the points

### Point 1 – Windows build, startup and basic features

- [ ] `dotnet build OFMT.slnx -c Release -p:EnableWindowsTargeting=true` ends with 0 errors; WinUI XAML compiles.
- [ ] `ofmt.exe` starts without crashing; window title/top bar show OFMT, the O logo and the long name "Onyx Fortnite Modding Tool".
- [ ] `ofmt.dll selftest --json ...` reports all checks green; `scripts\windows-smoke.cmd` exits with code 0 (warnings about missing paths are okay).
- [ ] Save settings and restart the app: paths and UI options are preserved (`%LOCALAPPDATA%\OFMT\settings.json`).
- [ ] If present: old `OnyxStudio`/`S9Studio` data is migrated once, nothing in `%LOCALAPPDATA%\OFMT` is overwritten; old `.onyxraw.json` sidecars are read and saved as `.ofmtraw.json`.

### Point 3 – Real WinUI interface and workflows

- [ ] **Settings:** open every tab/section, set paths via Browse, `SAVE SETTINGS`, restart.
- [ ] **UAsset Workbench:** open a real `.uasset`, view tree/JSON/header/NameMap/imports/exports, edit a value, undo/redo, filter, hide read-only rows, save a copy and reopen it.
- [ ] **DataTable editor:** view a table, edit a cell, add a row/column, CSV/JSON export and import, validation, diff.
- [ ] **Stat editor:** open a weapon, edit values, check presets/one-click install; `AthenaRangedWeapons`/`AthenaMeleeWeapons` and seasonal `*RangedWeapons` tables show all columns (Point 11) and allow values to be edited/saved.
- [ ] **Item Studio:** scan a folder, add a change, compare/diff, create/link a DataTable, save/read-back.
- [ ] **Custom Items (Point 8):** create a manifest with CID/EID/HID/HS/CP, a montage and a sound cue, run `items custom build` and `items custom registry`; check the pack structure and `AssetRegistry.bin` (`docs/CUSTOM_ITEMS.md`).
- [ ] **UI details:** no truncated text or overlapping buttons at 100% and 150% scaling; number highlighting, diff colours and empty states are visible.

### Point 4 – Real tools: Blender, Unreal 4.26, repak/retoc

- [ ] **Blender:** set the path in Settings; test FBX import/export and PSK/PSA → FBX with real Blender; progress shows `OFMT_STAGE` messages.
- [ ] **Unreal 4.26:** `items cook --dry-run` shows the command line; real cooking of a model/texture/sound into a test project; steps change to SUCCEEDED, the log is readable.
- [ ] **repak/retoc:** classic PACK/UNPACK and (with `retoc.exe` installed) IoStore PACK/TO ZEN/TO LEGACY/UNPACK against a test project; no leftover `_legacy_tmp`.
- [ ] **Deploy:** deploy a test item to a local 14.60 test build, check backup/rollback; original packages must not be overwritten.

### Point 5 – Real 14.60 assets and client test

- [ ] Open a real 14.60 weapon in OFMT: all property types are readable; saving without changes produces a byte-identical file.
- [ ] Check which property names hold `Description` and `AmmoType`/`AmmoData` in the real 14.60 file; record differences in `docs/UASSETGUI_PARITY.md` (aliases catch known variants).
- [ ] Open a real `AthenaRangedWeapons`/`AthenaMeleeWeapons` DataTable: compare the column count with `DataTableSchemas` (164 ranged / 78 melee); record missing or differing columns together with the table name.
- [ ] Build a custom item pack with real 14.60 template files, update `AssetRegistry.bin`, load it in the local test client and check the item/icon/description/montage/sound.
- [ ] Walk through `docs/WINDOWS_SMOKE_TEST.md` section 2 (click guide) once from start to finish; record all differences with a screenshot/log.

## 3. Record the result

- Automated results: `artifacts\windows-test-checklist\report.md` plus the logs next to it.
- Manual points: tick the checkboxes above and record differences with the point number, file/log and screenshot.
- Known points still open after the run: real 14.60 column/property names, real client/cook test, WinUI appearance at different scaling levels.
