# UAsset Workbench – Features, Types and Limits

**Last updated:** 2026-12-16  
**Applies to:** OFMT app (tab **UASSET**), CLI (`asset …`) and the engine-independent self-test (`selftest`).

This document describes what the UAsset Workbench can do, which UAssetGUI features were added and where limits remain by design. Everything listed was tested without a Windows build, real engine or real Fortnite assets (Linux: unit/integration tests, CLI self-test, app stub compilation, source asserts). What can only be verified finally on Windows/Unreal/14.60 is listed at the end.

---

## 1. Overview

The workbench reads and writes `.uasset`/`.uexp` files through UAssetAPI. It always works on copies: **SAVE COPY AS .UASSET** never overwrites the source. Supported:

- Single and split assets (`.uasset` + `.uexp`), optionally with `.usmap` mappings and engine version (auto or explicit, for example UE 4.26).
- Property tree with filter, **EXPAND ALL / COLLAPSE ALL**, **UNDO / REDO**, **COPY ENTRY / PASTE ENTRY**, **HIDE READ-ONLY**.
- Tabs: **PROPERTIES**, **JSON**, **DIFF**, **HEADER**, **NAMES**, **IMPORTS**, **EXPORTS**, **CONTAINER**.
- DataTables: read rows and columns, edit values, **+ ROW**, **+ COLUMN**, **ADD FIELD**, **DUPLICATE**, **DELETE**, **LINK DATATABLE ROW**, **NEW DATATABLE (.UASSET)**; additionally **CSV/JSON export and import**, **VALIDATE DATATABLE**, **RENAME COLUMN**, **DELETE COLUMN**, **RENAME ROW**, **DUPLICATE ROW**.
- Asset comparison (**DIFF** tab, optionally only changed values plus text filter) and **batch replace** across a whole folder.
- `.usmap` tools: patch, compare two mappings, check mappings against an asset.
- JSON export/import, header fields, NameMap, imports, exports.
- The UAssetGUI-related features in sections 2 and 3.

`.umap` files **remain rejected**: the workbench does not parse or write levels. The message states the reason and the next step (export the asset as `.uasset` or edit the level externally in UAssetGUI/Unreal). `.umap` is not renamed to `.uasset` or "passed through".

---

## 2. UAssetGUI features in OFMT

### 2.1 Replace all references

**App:** Button **REPLACE REFERENCES…** in the file actions area (left).  
**CLI:** `asset replace-references <file> <oldName> <newName> --out <copy.uasset> [...]`

Replaces **all `FName` entries** in the loaded asset, not just visible property values: names in row names, field names, enum/struct values, references, NameMap and so on. The search is exact (case-sensitive) and uses its own reflection (`CollectFNames`) because `UAPUtils.FindAllInstances` in UAssetAPI throws `NotSupportedException` for such types. Getter errors and cycles are caught.

- Before the run the app shows a summary; afterwards the message states how many occurrences were replaced.
- Empty names, the same old/new name and names longer than 1024 characters are rejected with a clear message.
- The operation is one undo step; saving always writes a verified copy.
- Limit: `FName` occurrences in the asset are replaced. Pure `FString` texts (for example text property contents) are not rewritten; use the normal value editor or JSON for those.

### 2.2 Map struct type overrides

**App:** **EDIT MAP TYPE OVERRIDES…** on the left under `.USMAP MAPPINGS`, additionally in **SETTINGS** as global entries (`MapStructTypeOverrides`).  
**CLI:** `--map-overrides "MapProp=KeyStruct:ValueStruct;Other=:ValueStruct"` or `--map-overrides @file.txt` (one line `MapProp=KeyStruct:ValueStruct`, `#`/`//` comments allowed). CLI options take precedence over Settings.

Map properties with structs sometimes need a hint about which struct type is in the key and value when the asset has no schema. The format is `MapPropertyName=KeyStruct:ValueStruct`; an empty part means "default/no override" (for example `Ids=:LinearColor` or `Flags=Guid:`). The overrides are set before `UAsset.Read` so UAssetAPI reads the map correctly from the start. Format errors name the expected pattern and the affected field.

The entries are saved in `%LOCALAPPDATA%\OFMT\settings.json` (keys normalised, for example `Ids = " : LinearColor "` → `:LinearColor`).

### 2.3 Clipboard between assets

**App:** **COPY ENTRY** and **PASTE ENTRY** in the toolbar above the tree; the format is JSON in the Windows clipboard (text).  
**CLI:** `asset copy-node <file> <exportIndex> <path> --clipboard-out <entry.json>` and `asset paste-node <file> <exportIndex> [targetPath] --clipboard <entry.json> --out <copy.uasset>`.

Copyable items are normal properties (including structs/arrays/maps), map entries and DataTable rows. They are pasted into a matching target structure: a struct/row/container or the export root. On paste, names from the source asset are adopted into the target's NameMap (`AdoptImportedNames`), and duplicate names are made unique. A DataTable root accepts only rows (structs); pasting a normal property there produces a clear message. Unknown/corrupt JSON, a missing target or a type conflict (for example a map entry into a normal field) are caught without changing the target.

Limit: Exports are not copied as a whole, only entries/properties/rows within the workbench data models. Cross-asset paste is tested (DataTable fields, map entries, rows) and writes verified copies.

### 2.4 Patching `.usmap`

**App:** **PATCH .USMAP…** in the file actions area.  
**CLI:** `asset patch-usmap <source.usmap> --engine 4.26 [--out <copy.usmap>] [--in-place] [--overwrite]` and `asset usmap-info <file.usmap>`.

The patcher changes the UE4 object version in a `.usmap` (for example to 4.26) and verifies the result by reading it again (`Usmap.FileVersionUE4` must match the expected version). Flow:

1. The source `.usmap` is read (`usmap-info` shows format, version, names/enums/schemas).
2. Without `--out`, an **in-place** patch is allowed only with `--in-place`; without `--overwrite` an existing target file is not overwritten. For in-place, a backup `<file>.bak` is created first; if it already exists, it is named `<file>.bak.1`, `.bak.2` and so on. Existing backups are never overwritten.
3. Data is first written to a staging file, then read back and checked; only then is the target file replaced.
4. Unknown engine version (`UNKNOWN`), missing file, wrong extension, too short/corrupt files and unreadable mappings produce clear error messages. The engine version → UE4 object version mapping comes from `UE4VersionToObjectVersion` (4.26 → 519, 4.27 → 522).

Tested with a minimal valid `.usmap` (v0, no entries): copy, in-place with `.bak` and a second in-place run (`.bak.1`, `.bak` keeps the original), overwrite guard, read-back and error cases. **Not tested:** patching a real large Fortnite `.usmap` and using it with unversioned 14.60 assets.

### 2.5 Display options, remember expand/collapse, container tree

**Settings → UASSET WORKBENCH** (saved in `settings.json`):

| Option | Values | Effect |
|---|---|---|
| `UAssetExpandOnOpen` | `Default` (default), `All`, `Collapsed` | How the tree is expanded on open. `Default` shows the top rows (recommended for large tables); `All` expands everything; `Collapsed` shows only roots. While a filter is active, matching branches are always expanded. |
| `UAssetRememberExpansion` | `true`/`false` (default `true`) | Remembers manual expand/collapse per asset for the current session (EXPAND ALL/COLLAPSE ALL and row toggles). |
| `UAssetHideReadOnly` | `true`/`false` (default `false`) | Hides read-only rows in the property tree. The data stays visible in the asset, in JSON and in the CONTAINER tab. Also available as the **HIDE READ-ONLY** checkbox in the workbench toolbar. |

**CONTAINER tab:** shows the package structure as a tree/list: package header, NameMap (`#0 …`), imports (`-#1 …`), exports (`+0 …`) and — if present — the SoftObjectPathList. The list is also visible via CLI (`asset header`/`asset tree` or CONTAINER in the app). It is a read-only overview; editing happens in PROPERTIES/NAMES/IMPORTS/EXPORTS.

### 2.6 C# scripts

UAssetGUI can run C# scripts through Roslyn. OFMT has **not** replicated this: a Roslyn dependency and executing arbitrary foreign code inside the app process would be a security and maintenance risk and does not fit the local, tightly scoped workbench model. For automation there is the dedicated CLI (`asset …`) and JSON export/import. This is a deliberate decision, not a missing placeholder.

### 2.7 `.umap`

Remains rejected (see section 1). There is no silent fallback and no rename automation.

### 2.8 DataTables at scale: CSV/JSON, validation, columns and rows

**App:** **DATA TABLE TOOLS** card in the workbench (visible when a `DataTableExport` is selected): **EXPORT CSV**, **IMPORT CSV**, **EXPORT TABLE JSON**, **IMPORT TABLE JSON**, **VALIDATE DATATABLE**, **RENAME COLUMN**, **DELETE COLUMN**, **RENAME ROW**, **DUPLICATE ROW**.  
**CLI:** `asset export-csv`, `asset import-csv`, `asset export-table-json`, `asset import-table-json`, `asset validate-table`, `asset rename-column`, `asset delete-column`, `asset rename-row`, `asset duplicate-row` (each with `--out <copy.uasset>` and the usual engine/mappings options; details: `asset help`).

- **CSV:** first column `RowName`, then all table columns. Values are exported/imported as text (strings with quotes, commas and line breaks correctly escaped).  
- **JSON:** `{ rowStruct, columns: [{ name, kind, type, structType }], rows: [{ name, values: { column: text } }] }`.  
- **Import:** validated completely first; on errors the table remains unchanged. All existing columns must be present; new columns only with `--add-columns` (app: "Add missing columns"), new rows only with `--create-rows` (app: "Create missing rows"). An import is one undo step and, as always, writes only a new copy.
- **Validation:** checks duplicate row names, duplicate/empty column names, missing columns in rows, type errors (for example `abc` in a float column, invalid hex/path/delegate values) and reports every problem with row/column and next step. `asset validate-table` returns exit code `2` when errors are found.
- **Columns/rows:** `RENAME COLUMN` renames a column in all rows, `DELETE COLUMN` removes it from all rows (at least one column remains), `RENAME ROW` checks for duplicate names, `DUPLICATE ROW` creates a deep copy with a unique name (or `--new-name`). All four actions are undo steps.

### 2.9 Asset comparison and batch replace across a folder

**App:** **COMPARE WITH…** opens the **DIFF** tab (filter field, **Only changed** checkbox, list with `ADDED`/`REMOVED`/`CHANGED`/`UNCHANGED`, path, left and right value). **CLEAR** empties the comparison. **BATCH REPLACE REFERENCES IN FOLDER…** opens a dialog for source/target folder, old/new name and recursive/overwrite options.  
**CLI:** `asset diff <left> <right> [--changed-only] [--filter <text>] [--json]` and `asset replace-references-folder <folder> <old> <new> --out <folder> [--recursive|--no-recursive] [--overwrite] [--single|--split] [--json]`.

- **Diff:** compares header versions, imports, exports and the full property tree of both assets (including struct fields, array/set elements, map entries and DataTable rows). Equal values appear as `UNCHANGED` and can be hidden with **Only changed**; the text filter searches path, type, values and summary. The current in-memory state of the open asset is compared (unsaved changes count).
- **Batch replace:** opens each `.uasset`/`.uexp` pair in the source folder (recursively or only directly), replaces all `FName` occurrences as in *Replace all references* and writes only files with matches to the **separate** target folder (same relative structure). Files without matches are skipped (`NoMatch`). Every target file is verified by read-back; errors are collected per file (`Failed`), and other files continue. Source and target folders must not be identical; path escapes (`..`, absolute paths) are rejected. The CLI exit code is `2` if at least one file failed.

### 2.10 `.usmap` tools

**App:** **COMPARE .USMAP…** and **CHECK .USMAP AGAINST ASSET** in the `.USMAP MAPPINGS` area.  
**CLI:** `asset usmap-compare <left.usmap> <right.usmap> [--json]` and `asset usmap-check <mappings.usmap> <asset.uasset|.uexp> [--engine 4.26] [--json]`.

- **Compare:** reads both mappings through UAssetAPI and compares versions (format, UE4/UE5 object version) as well as names, enums and schemas. Output uses `+` added, `-` removed, `~` changed; version differences are listed separately.
- **Check mappings ↔ asset:** compares the `.usmap` versions with the asset's package header. Versioned assets are checked directly against the header versions; unversioned assets need concrete versions in the mappings (for example set with `patch-usmap`). With `--engine 4.26` the expected target version is also checked. Result: `Compatible` yes/no plus concrete hints; the CLI exits with code `2` if incompatible.
- **Tests:** synthetic `.usmap` files with names, enums and schemas (v0 and patched) check comparison, versions and assets with versioned/unversioned headers.

### 2.11 Architecture: smaller services and testable UI logic

The workbench core (`UAssetWorkbench`) delegates pure tasks to dedicated services:

- `UAssetPropertyTypeCatalog`: central type table (27 kinds, aliases, property type names, numeric yes/no, struct requirement, schema support, default values, descriptions). Workbench, CLI and UI read from this table instead of copies.
- `UAssetClipboardCodec`: clipboard JSON and map override parsing/formatting/application.
- `UAssetDataTableTools`, `UAssetDiffService`, `UsmapTools`, `UAssetOpenGuard`: DataTable bulk editing, diff/batch, `.usmap` analysis and safety checks.
- `Ofmt.AppLogic`: platform-independent, testable UI logic (`UAssetExpansionMemory`, `UAssetUndoHistory<T>`, `UAssetSelectionLogic`, `UAssetTreeFilter`, `UAssetRefreshCoordinator`). The view model now contains only WinUI bindings and calls these classes; all updates go through one shared refresh path (`RefreshFromPlan` with the plans from `UAssetRefreshCoordinator`).

---

## 3. Editable types

All previous core types (Bool, Byte, Int8/16/32/64, UInt16/32/64, Float, Double, Enum, Name, String, Text, Object, Struct, Array, Set, Map, GameplayTagContainer) are editable. Round 7 added five types; **27 types** are now available in **ADD FIELD / + PROPERTY**:

| Type | Editing | Note |
|---|---|---|
| **SoftObjectPath** | Text field: path `/Game/…/Asset.Asset` (optional `:SubPath`); old format (before UE 4.15) is supported. | If a `SoftObjectPathList` is set, the shared list entry is updated in place. **UAssetAPI limitation:** a populated `SoftObjectPathList` is saved only in UE5 packages (header from `ADD_SOFTOBJECTPATH_LIST`); in UE4 packages, editing the shared list is therefore valid in memory only, and saving with a populated list would write indices that UE4 does not read back as a list. The app does not fabricate the list; for UE4 assets the value is stored directly in the property. |
| **FieldPath** | Text (path specification) | Written through UAssetAPI `FieldPathPropertyData` and checked by read-back. |
| **Delegate** | Text (object path/name) | `DelegatePropertyData`; simple delegate. |
| **MulticastDelegate** | Text (object path/name) | `MulticastDelegatePropertyData`; list changes go through UAssetAPI. |
| **RawStruct** | Hex text field (bytes) | `RawStruct` stands for structs without a known schema type; bytes are read/written as hex. **Important:** for a *known* struct type (for example `Guid`) with the wrong byte length, UAssetAPI can lose following properties on re-read (RawExport fallback). Therefore use only the byte length expected by UAssetAPI; unknown struct types work. The app shows a hint in the tree; tests use an unknown struct type (`SmokeRawStruct`/`RawPayloadStruct`). |
| **AssetObject** | Text field (path) | Legacy `AssetObjectProperty`: edit the asset path text. |

Also editable: **StringTableEntry text** (`TableId::Key`), **SoftObject** (including updating `SoftObjectPathList` in place), text properties with normal history.

**Still read-only** (deliberately, because UAssetAPI offers no safe writing there or the format is too special):

- **Format/transform text histories** (`FormatText`, `StringTable`, `Transform` etc.): UAssetAPI does not write them back reliably; they remain visible in the tree (grey), are preserved unchanged on save and can be edited through JSON.
- **Unknown/raw property types** and **raw exports** (exports UAssetAPI cannot represent as a property tree): readable, editable through JSON or an external tool.
- **Unsupported structs:** remain readable as RawStruct; see the length note above.

`HIDE READ-ONLY` hides these rows on request. `ReadOnlyKindsLine` in the app summarises what is currently read-only.

---

## 4. Robustness, usability, performance

- **Hardening on open (`UAssetOpenGuard`):** Before `UAssetAPI.Read`, file size/signature, header counters (name/import/export tables, negative or implausible values, offsets outside the file) and NameMap entries (length, UTF-8/UTF-16 validity, hash range) are checked. Truncated files, broken NameMaps, unrealistic counters, names over 1024 characters, invalid UTF-8, trees that are too deep (>128 levels) and path escapes (`EnsureChildUnderRoot`) are rejected with a clear message before UAssetAPI can crash or request memory. Deterministic fuzz/property tests (`HardeningTests`) mutate valid assets 150 times and check that opening either succeeds or ends cleanly with `InvalidDataException`/`InvalidOperationException`.
- **Error messages** always state the cause and next step: empty file (0 bytes), too small/corrupt file, missing path, wrong extension, `.uexp` without matching `.uasset`, `.umap`, invalid names (empty, >1024 characters), corrupt clipboard JSON, invalid map overrides, usmap errors, overwrite protection, CSV/JSON import errors, path escape during batch import/export.
- **Undo/redo:** up to **20 steps** per open asset. Simple value changes to fields, array elements and top-level properties store only that one property as a **delta snapshot** (fast and small for large tables); all other mutations (add/delete/duplicate row or column, replace, paste, import) use the full JSON snapshot. Toolbar **UNDO (Ctrl+Z)** / **REDO (Ctrl+Y)**; opening or reopening starts a new history; saving keeps the history.
- **Search/filter:** filters across names, types, values and paths; matching branches expand automatically. The filter is also available in the CLI (`asset tree … --filter`) and in the self-test.
- **Shortcuts:** Ctrl+Z / Ctrl+Y for undo/redo in the workbench.
- **Performance (measured on the Linux VM, Release, `PerformanceTests`):** synthetic DataTable with **1,000 and 5,000 rows × 13 columns**: shape 0/20 ms, tree 11/144 ms, filtered tree 16/251 ms, CSV export/parse/validation 20/1/5 ms and 128/20/64 ms, JSON export/parse 10/5 ms and 83/62 ms, save/reopen 61/23 ms and 419/139 ms. The former bottleneck was full undo snapshots (33 ms/3.77 million characters at 1,000 rows; 1,295 ms/18.82 million characters at 5,000 rows; restore 446/2,265 ms). For cell value changes, the delta snapshot replaces most of that with a few hundred characters; full snapshots remain for structural changes. There is also a Round 7 regression test with 120 rows × 3 columns.
- **Further edge cases:** handling names over 1024 characters, duplicate/too many entries, cycles in reflection, getter errors, invalid overrides/clipboard data, missing directories, FName bases with `_Number` suffix (`Row_1000` → base name + number) during JSON/undo round-trip.
- **Settings validation:** Unknown `UAssetExpandOnOpen` values fall back to `Default`; overrides are trimmed/normalised.
- **Realistic fixtures:** `RealisticFixtureFactory`/`RealisticFixtureTests` build a UE 4.26 DataTable with a map property (struct key + struct value via map override), SoftObjectPath, FieldPath, Delegate, MulticastDelegate, RawStruct, StringTableEntry text and AssetObject; tested are tree, editing, save/reopen and JSON round-trip.

---

## 5. CLI quick reference (excerpt)

```powershell
# Tree with filter, without read-only rows:
dotnet src/Ofmt.Cli/bin/Release/net10.0-windows/ofmt.dll asset tree <file.uasset> --export 0 --filter Dmg --hide-readonly

# Replace all references:
... asset replace-references <source.uasset> OldName NewName --out <copy.uasset>

# Clipboard:
... asset copy-node <source.uasset> 0 "Rows[0]/Fields[0]" --clipboard-out entry.json
... asset paste-node <target.uasset> 0 "Rows[0]" --clipboard entry.json --out <copy.uasset>

# Map overrides (global in Settings or per invocation):
... asset tree <file.uasset> --map-overrides "Tracks=MovieSceneTrackIdentifier:MovieSceneTrackIdentifier"

# DataTable CSV/JSON and bulk editing:
... asset export-csv <table.uasset> 0 --out table.csv
... asset import-csv <table.uasset> 0 table.csv --out <copy.uasset> --add-columns --create-rows
... asset export-table-json <table.uasset> 0 --out table.json
... asset import-table-json <table.uasset> 0 table.json --out <copy.uasset>
... asset validate-table <table.uasset> 0 [--json]
... asset rename-column <table.uasset> 0 DmgPB DamageBase --out <copy.uasset>
... asset delete-column <table.uasset> 0 Notes --out <copy.uasset>
... asset rename-row <table.uasset> 0 Row_01 Row_Main --out <copy.uasset>
... asset duplicate-row <table.uasset> 0 Row_01 --new-name Row_Copy --out <copy.uasset>

# Asset comparison and batch replace across a folder:
... asset diff <left.uasset> <right.uasset> [--changed-only] [--filter Dmg] [--json]
... asset replace-references-folder <sourceFolder> OldName NewName --out <targetFolder> [--no-recursive] [--overwrite]

# .usmap:
... asset usmap-info <file.usmap>
... asset usmap-compare <left.usmap> <right.usmap> [--json]
... asset usmap-check <mappings.usmap> <asset.uasset> [--engine 4.26] [--json]
... asset patch-usmap <source.usmap> --engine 4.26 --out <copy.usmap>
... asset patch-usmap <source.usmap> --engine 4.27 --in-place --overwrite

# Engine-independent self-test:
... selftest [--json <report.json>] [--keep]
```

`asset types` lists all 27 types that can be added; `asset engines` lists the engine versions. `--map-overrides` applies to all reading/writing `asset` commands and takes precedence over Settings.

---

## 6. What is tested and what is not

**Tested (Linux):**

- `Ofmt.Tests` (current state 2026-12-17): **349 passed, 0 failed, 5 skipped (354 total)**. The 5 skipped tests are `[AssimpFact]` tests (`AssimpFbxImportTests` 2, `AssetImportTests` 2, `PipelineAnalysisTests` 1) because the native Assimp loader cannot be loaded under Linux (glibc 2.43 missing); they run on Windows. The earlier `ProcessRunnerTests` failures are fixed platform-independently. All workbench, Round 7, Round 8 and the new property, custom item and DataTable tests pass.
- New Round 8 test classes: `DataTableToolsTests` (7), `DiffBatchTests` (4), `UiLogicTests` (34), `HardeningTests` (11 including deterministic 150x fuzz), `PerformanceTests` (2: 1,000/5,000 rows × 13 columns), `RealisticFixtureTests` (4), `PropertyTypeCatalogTests` (6), `UsmapToolsTests` (7), `UndoDeltaTests` (2), `Round8Tests` (source/docs/preview wiring); existing `Round7Tests` (12) remain green.
- CLI self-test `selftest`: **16/16** checks (engine versions, settings/overrides, DataTable creation, undo/redo, replace, clipboard copy, new types, save/read-back, cross-asset paste, CSV/JSON export+validation, DataTable bulk changes/import, diff+batch replace, `.usmap` compare/check, usmap patch, in-place backup, error messages including guard rejection of truncated files).
- CLI release build and app stub compilation (WinUI references, XAML names, code-behind, AppLogic reference) without errors; XAML XML well-formedness checked.
- Previews in `docs/screenshots/` (**16 PNGs**, rendered mockups, not real app screenshots), re-rendered on 2026-12-17 with OFMT branding including `06d-uasset-workbench-diff.png` and the updated DataTable tools area, DIFF tab and `.usmap`/batch buttons.

**Not tested (needs Windows/real engine/real assets):**

- Real WinUI app, real file dialogs, real Windows clipboard, keyboard events and rendering of the new toolbar/container view.
- Real Fortnite 14.60 assets (only synthetic fixtures).
- Real large `.usmap` files and unversioned 14.60 assets with overrides.
- Behaviour of UAssetAPI with known struct types and wrong RawStruct byte length (documented limitation) and with UE5 `SoftObjectPathList`.
- Behaviour of patched/saved assets in the real Fortnite client (see `docs/WINDOWS_SMOKE_TEST.md` and `docs/COMPLETE_GUIDE.md` section 12).

See also: `docs/TUTORIAL_UASSETGUI_WORKFLOW.md`, `docs/WINDOWS_SMOKE_TEST.md`, `docs/TROUBLESHOOTING.md`.
