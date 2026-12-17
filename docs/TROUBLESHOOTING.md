# Troubleshooting – OFMT

**Last updated:** 2026-12-16  
Every message in OFMT should state **what happened** and **what you can do**. This page explains the most common cases.

---

## 1. Build, startup and Windows smoke test

| Message / problem | What happened | What to do |
|---|---|---|
| `dotnet was not found on PATH` | The script cannot find the .NET SDK. | Install the .NET 10 SDK from https://dotnet.microsoft.com/download, open a new terminal and check `dotnet --version` (must show `10.x`). |
| `dotnet build failed with exit code …` | The solution could not be built. | Open `artifacts\windows-smoke\build.log`; look for the first line with `error`. Often the Windows SDK/WindowsAppSDK is missing or NuGet packages could not be loaded (check internet/proxy). |
| `ofmt.dll not found` | The build did not produce a CLI output directory. | Run without `-SkipBuild` or run `dotnet build src\Ofmt.Cli\Ofmt.Cli.csproj -c Release`. |
| `ofmt.exe was not found` | The app output is missing or is in another subfolder. | Check the build log; start the app with `dotnet run --project src\Ofmt.App\Ofmt.App.csproj -c Release`. |
| `No settings file yet` | First start or the file was deleted. | Start the app, fill in **SETTINGS → PATHS & TOOLS**, press **SAVE SETTINGS**. The file is at `%LOCALAPPDATA%\OFMT\settings.json`. |
| `found … but it could not be parsed` | `settings.json` is corrupted. | Open **SETTINGS** in the app and press **SAVE SETTINGS** (rewrites the file), or back up and delete the file. |
| App does not start / window is empty | Usually WebView2 or the Windows App Runtime is missing. | Install the Microsoft Edge WebView2 Evergreen Runtime; check Windows Update; read the build log. |
| `items cook --dry-run` returns an error | The Unreal path or `.uproject` is missing. | Set and save UNREAL EDITOR (file or engine folder) and UNREAL PROJECT in **SETTINGS → PATHS & TOOLS**. This is normal before setup and only a warning in the smoke test. |

---

## 2. UAsset Workbench – opening and saving

| Message / problem | What happened | What to do |
|---|---|---|
| `empty` / `0 bytes` | The file is empty. | Export the file again from FModel or choose another file; empty files are not treated as assets. |
| `Could not read … very small` / `Raw data` | The file is too small or not a valid UAsset (wrong engine version, truncated, renamed). | Check the engine version (14.60 → `UE 4.26`), export the file again, check the extension/source. |
| `unrealistic name count` / `unrealistic import count` / `unrealistic export count` | The package header claims an implausible count for such a small file (corrupt or truncated). | Export the file again from FModel or copy the original; do not force it open. The check runs before UAssetAPI so memory cannot overflow. |
| `name map entry … unrealistic length` / `extends past the end` / `invalid UTF-8 or UTF-16 text` | The NameMap is corrupt (wrong length, truncated entry or broken characters). | Export the file again; check that `.uasset` and `.uexp` belong together. |
| `nested deeper than 128 levels` | The property tree is pathologically deeply nested. | Check the asset in UAssetGUI/JSON; it is probably corrupt or extremely unusual. |
| `table offset … lies outside` / `negative … count` | A header offset points outside the file or a count is negative. | The file is truncated/corrupt: export it again. |
| `escapes the target folder` / `absolute or contains a drive/stream prefix` | A relative batch/import path would escape the target folder (`..`, drive, absolute path). | Use a simple relative file name; choose a batch target folder separate from the source folder. Nothing was written outside the target folder. |
| `.umap` is rejected | The workbench does not parse or write levels. | Keep `.umap` in UAssetGUI/Unreal. Open only `.uasset`/`.uexp`; do not simply rename a `.umap` to `.uasset`. |
| `.uexp` without `.uasset` | The header file of a split export is missing. | Always open the `.uasset` from the same folder; the matching `.uexp` is loaded automatically. |
| `only .uasset or .uexp files are supported` | Another file extension was chosen. | Choose a matching `.uasset`/`.uexp`. |
| Names longer than 1024 characters | NameMap/FName limit of UAssetAPI. | Use a shorter name. |
| Save fails / read-back fails | UAssetAPI could not read the written copy back identically. | The target is not overwritten; check a different engine version/mappings, compare the problem asset with `asset tree`/JSON and edit it externally in UAssetGUI if needed. |
| Umlauts/text corrupted after editing | A text property with a special history (FormatText etc.) is read-only. | Leave such rows grey (or use `HIDE READ-ONLY`); edit through JSON export/import or UAssetGUI. |

Basic rule: **SAVE COPY AS .UASSET** always writes a new file and never overwrites the source. Originals and split partners remain untouched.

---

## 3. Types, map overrides, replace, clipboard

| Message / problem | What happened | What to do |
|---|---|---|
| `Map struct type override '…' is not valid` | An override has no `=` or a field is empty. | Use the format `MapPropertyName=KeyStruct:ValueStruct`, for example `Tracks=MovieSceneTrackIdentifier:MovieSceneTrackIdentifier`, `Ids=:LinearColor`. One entry per line; `#`/`//` are comments. |
| Map is shown empty/raw | Without a schema UAssetAPI does not know the map's struct types. | Set a map override for the property (app: **EDIT MAP TYPE OVERRIDES…**, CLI: `--map-overrides`) and reopen the asset. |
| `RawStruct` bytes cause missing following properties | For a *known* struct type with the wrong byte length (for example `Guid` with 4 bytes), UAssetAPI falls back to the raw export while reading and skips/loses following properties. | Use only unknown struct types (`SmokeRawStruct`/`RawPayloadStruct` etc.) or exactly the expected byte length. When in doubt, export JSON first and verify the copy with read-back. |
| `SoftObjectPathList` change is gone after saving | UAssetAPI saves a shared SoftObjectPathList only for UE5 packages. In UE4 assets, list editing is valid in memory only. | In UE4 assets, edit the SoftObjectPath value directly in the property (the app does this); use shared lists for UE5 assets. |
| Replace: `old and new name are the same` / empty / too long | Invalid input. | Enter different, non-empty names up to 1024 characters. |
| Replace replaces less than expected | Only `FName` occurrences are replaced, not `FString` texts. | Edit `FString` contents (for example a text property) directly in the value editor or use JSON. |
| `Clipboard … not valid` / JSON error | The clipboard contains no valid workbench entry JSON (or it was modified externally). | Run **COPY ENTRY** in the workbench again and paste without changes. |
| `The root of a DataTable export holds rows (structs)` | A normal property was supposed to be pasted into the root of a DataTable. | Copy a DataTable row (for the root) or select a row/struct/array/map as the target. |
| `… expects a map entry` / type conflict | Map entry and normal property do not match. | Select the matching map property for the entry; select a normal target structure for the field. Nothing was changed. |
| Undo/redo not available | No change yet or no history (max. 20 steps, per asset, reset after save/reopen). | Make a change first; keep the 20-step limit in mind. |
| `The undo delta path … no longer exists` | A delta snapshot no longer matches the tree (for example when external steps changed the structure). | Nothing was left half-restored; save the asset as a copy and reopen it. If the sequence is reproducible, note the steps. |
| CSV/JSON import: `missing column(s)` / `column(s) that are not in the DataTable` | The imported table is incomplete or contains new columns without permission. | Edit the complete exported CSV/JSON; allow new columns with `--add-columns` or "Add missing columns". The asset remained unchanged. |
| CSV/JSON import: `row(s) that are not in the DataTable` | New rows were supplied without permission. | Enable `--create-rows` or "Create missing rows", or remove the rows. The asset remained unchanged. |
| `invalid cell(s)` / `duplicate row` / `duplicate column` / `invalid value` | Validation found duplicate rows, duplicate/empty columns or wrong types (for example text in a float, wrong hex, invalid path/delegate). | Follow the message with row/column; `asset validate-table` or **VALIDATE DATATABLE** shows all problems. Import only after fixing them. |
| Diff shows no change although something was edited | The open asset is compared with its in-memory state; filters or **Only changed** can hide entries. | Clear the filter, turn off **Only changed**, compare with the same file or a saved copy. |
| Batch replace: file `NoMatch` / `Failed` | `NoMatch`: the old name did not occur in the file (skipped). `Failed`: the file is unreadable/not a valid asset or the target path conflicts. | For `Failed`, read the per-file message (path, reason); check the source folder, choose a separate target folder and do not write into existing files without `--overwrite`. Other files were still processed. |
| `replace-references-folder`: target folder equals source folder / path escape | The batch never writes back into the source and never outside the target folder. | Choose a separate, new target folder (`--out`). |

---

## 4. Patching `.usmap`

| Message / problem | What happened | What to do |
|---|---|---|
| `concrete engine version` | The engine version is missing/`UNKNOWN`. | Specify a concrete version, for example `--engine 4.26` or `4.27`. |
| `already exists` / `--overwrite` missing | The target file exists and must not be overwritten. | Choose another `--out` path or set `--overwrite` (for in-place also add `--in-place`). |
| `--out` missing | In-place patch without explicit permission. | Specify `--out <copy.usmap>` or deliberately use `--in-place` (with `--overwrite`); this creates `<file>.bak` (on further runs `.bak.1`, `.bak.2`, …; existing backups are not overwritten). |
| `could not be read` / too short | The file is not a valid `.usmap` or is corrupt. | Check the original; use an output copy; the `.bak` or `.bak.N` for in-place sits next to it. |
| `.usmap` extension expected | Another file was chosen. | Choose a matching `.usmap`. |
| Patched mappings are not accepted in the client | Version/format does not match the asset or the mapping file is incomplete. | Check read-back with `asset usmap-info`; patch only copies; keep original mappings as a backup. Real 14.60 mappings are untested here. |
| `usmap-check`: not compatible / `Compatible false` | The `.usmap` versions do not match the asset's package header (or an unversioned asset without a concrete UE4 version in the mappings). | Use matching mappings or first patch unversioned mappings with `asset patch-usmap --engine 4.26`; the message names the mapping and asset versions. Exit code `2`. |
| `usmap-compare`: differences in names/enums/schemas | The two mappings come from different engine versions or builds. | Check versions (`--json`); the output lists `+`/`-`/`~` per entry and separate version differences. |

---

## 5. DataTables, Item Studio, cooking and deployment

| Message / problem | What happened | What to do |
|---|---|---|
| Large table feels slow | Many rows/columns in the tree. | Leave `EXPAND TREE WHEN AN ASSET OPENS` on `Default`, use filters, enable `HIDE READ-ONLY`. Measured up to 5,000 rows × 13 columns; value changes use delta undo snapshots, structural changes use full snapshots. |
| DataTable link fails | Table/row/handle is missing or the original was chosen as the target. | Check the table and row; choose a new output target for the linked copy. |
| `Unreal Editor executable … was not found` | No editor configured or the path is wrong. | Set **SETTINGS → PATHS & TOOLS → UNREAL EDITOR** to the file or engine folder. |
| `No Unreal project (.uproject) is configured` | Project is missing. | Set **UNREAL PROJECT**. |
| `The Unreal project has no Content folder` | Project folder without `Content`. | Import assets into Unreal or check the project. |
| `Unreal cook failed with exit code …` / timeout | Unreal cook error or time limit. | Open `cook.log` (path is in the message); increase the timeout with `--timeout`. |
| `no cooked Content folder was found` | Cook ended with 0 but without `Saved/Cooked/.../Content`. | Check the project name/platform, open the log. |
| `retoc was not found` | IoStore chosen, but `retoc.exe` is missing. | Set **RETOC.EXE** or choose a classic container. |
| Item not visible in the test build | Package not in the Paks folder, wrong name/container or conflict. | Is `*_P.pak` directly in the `Paks` folder? Does the name end in `_P`? Is an older file with the same name present (it is not overwritten)? Does the container match? Check log/manifest. Remove the new file to reset the test build. |
| Deploy refuses | The target file already exists. | Nothing is overwritten; back up/rename the existing file or use another mod name. |

---

## 6. Where are logs and reports?

- Windows smoke test: `artifacts\windows-smoke\` (`report.txt`, `smoke-report.json`, `build.log`, `selftest.log`, `selftest.json`, `tools.log`, `cook-dry-run.log`).
- Settings: `%LOCALAPPDATA%\OFMT\settings.json`.
- Cook/staging: `<CookStagingRoot>\<name>_<timestamp>\Logs\cook.log` and `manifest.json` (default `CookStagingRoot`: `%LOCALAPPDATA%\OFMT\cook`).
- Mod builds/backups: `<WorkspaceRoot>` (default `%LOCALAPPDATA%\OFMT\weapon_mods`).


---

## Raw Assets / Cooking and retoc

| Message / problem | What happened | What to do |
|---|---|---|
| `Unreal Editor executable … was not found` in the Raw tab | Editor path is missing or wrong (the Raw tab deliberately does not auto-detect external tools) | Set **UNREAL EDITOR** on the left under "Engine, Blender & path settings" and press **SAVE PATHS**. |
| `The Unreal project has no Content folder` | The `.uproject` folder contains no `Content` | Open the project once in Unreal or create the folder. |
| `Blender PSK conversion failed` | No Blender path or the PSK add-on is missing | Set **BLENDER.EXE**; install the PSK add-on in Blender or export the mesh as FBX first. |
| Import step fails (`Unreal Python import failed`) | Python plugin not enabled, unknown enum value, property read-back differs or the file cannot be imported | Enable **Python Editor Script Plugin** and **Editor Scripting Utilities** in `.uproject`; read `Prepared/../Logs/import.log`; the message names the property that was not applied (for example `compression_settings`, `lod_group`, `loading_behavior`). |
| `PSA animation files are not supported` | `.psa` file in the raw folder | Remove `.psa`; OFMT does not yet create AnimSequence/AnimMontage assets. Convert animations with UFMT or import them as FBX if needed. |
| `Two raw files map to the same Unreal package` | Two raw files with the same name in different subfolders | Rename one file (for example `T_Rock_A.png` / `T_Rock_B.png`) and cook again. |
| `Editor properties were not applied` / `Mesh import options failed` | The UE version does not support a chosen property or enum value | Check the message in the import log, reset the property to the default (for example loading behaviour `INHERITED`, collision `Default`) or check the UE version. |
| `Cooking finished, but no cooked .uasset was found for …` | Import did not land under `/Game/OFMTCooked/...` or the cook did not pick up the asset | Check the import script and cook log; verify the path in the generated script and the project content. |
| `Raw asset … has no cooked files … Re-cook it` | Cooked asset was deleted from `<Staging>/RawAssetLibrary` | Cook again in **Raw Assets / Cooking**, then **REFRESH RAW LIBRARY** in Item Studio. |
| `Saving resizes/rewrites` fails (`Width must be a whole number`) | Invalid number in the editor field | Enter an integer or a decimal number with a dot (for example `1.5`). |
| Waveform missing for sound | Only PCM WAV is analysed | Use WAV; other formats (OGG/MP3/FLAC) can still be played/replaced, but show no waveform/duration. |
| Preview/playback shows nothing | The file was moved or the format is not supported by the Windows media stack | Reload the file; check the format (WAV/MP3/OGG). |
| IoStore or `to-zen`/`to-legacy` reports `retoc was not found` | `retoc.exe` not found; classic `.pak` is native | Set **RETOC.EXE** or install it (`https://github.com/trumank/retoc/releases`); for classic `.pak`, use **PACK/UNPACK** without retoc. |
