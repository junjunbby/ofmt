# Tutorial Analysis and UAssetGUI Workflow in OFMT

**Last updated:** 2026-12-16  
**Video:** "How to Make Custom Weapons for OG Fortnite" – ByZNexus (ByZNs), 2025-12-14  
**Source:** https://www.youtube.com/watch?v=byJg13-DAbc  
**Purpose:** Record the tutorial flow as step-by-step documentation, honestly mark each step as "OFMT can already do this" or "OFMT cannot do this yet", and place the UAssetGUI features within OFMT.

---

## 0. Sources – what is proven and what is not

### 0.1 Transcript/subtitles: blocked

The attempt to load subtitles or the transcript through the video page was blocked by YouTube:

> `LOGIN_REQUIRED` – "Sign in to confirm you're not a bot"

There are therefore **no spoken words and no timestamps** from the video. Title, author, date and description could be read from the public page source (`ytInitialData`). Everything not in the description is marked below **as a reconstructed standard flow** and is not presented as a statement from the video.

### 0.2 Proven from title and description

| Item | Proven content |
|---|---|
| Title | How to Make Custom Weapons for OG Fortnite |
| Author | ByZNexus (ByZNs) |
| Date | 2025-12-14 |
| Fortnite builds | https://github.com/ByZNexus/Fortnite-Versions |
| AES keys | https://github.com/dippyshere/fortnite-aes-archive |
| FModel | https://github.com/4sval/FModel |
| Community | Discord: https://discord.gg/merQaGCcy5 |
| Announced follow-up tutorials | Icon, model, sounds and skins – **not yet available/not part of this video**; they are not invented or anticipated here. |

**Not proven:** concrete menu clicks, order in the video, exact example weapons, exact property names or order of FModel steps. The following flow is therefore split into two parts: the proven description framework and the reconstructed standard flow for Fortnite item modding with FModel, UAssetGUI/UAssetAPI and pak tools.

---

## 1. Reconstructed standard flow (step by step)

**Label:** Each step names the tool, file, action, result and OFMT status. "OFMT can already do this" means: present in OFMT and tested (as far as the Linux environment allows tests). "OFMT cannot do this yet" means: remains an external tool or is deliberately missing.

### Step 1 – Provide a matching Fortnite version
- **Tool:** browser / GitHub.
- **Source:** Fortnite builds from the description: `https://github.com/ByZNexus/Fortnite-Versions` (the user must download the builds themselves; OFMT does not download game files).
- **File:** build folder with the `.pak` files (OG/Chapter 2 state matching the target, usually UE 4.26).
- **Action:** choose the matching version and unpack/store it locally. No Epic downloads, no circumvention of protection measures; use only files you lawfully own or that are provided.
- **Result:** local build folder as input for FModel.
- **OFMT:** **cannot do this yet** – OFMT does not download builds. OFMT can read, package and deploy an existing build folder or exported files.

### Step 2 – Set up AES keys
- **Tool:** browser / GitHub, FModel settings.
- **Source:** AES keys from the description: `https://github.com/dippyshere/fortnite-aes-archive`.
- **File:** key file or key entry for the chosen Fortnite version.
- **Action:** enter the key in FModel under Settings (or import the matching key file) so encrypted assets can be read.
- **Result:** FModel can read the pak contents of the build.
- **OFMT:** **cannot do this yet** – no key management, no decryption. OFMT works exclusively with already readable exported `.uasset/.uexp` files.

### Step 3 – Export target assets with FModel
- **Tool:** FModel (`https://github.com/4sval/FModel`).
- **File:** open build paks, choose the matching engine version (OG builds usually UE 4.26 / `GAME_UE4_26`), then export the desired item assets, for example:
  - weapon asset (WID) such as `WID_Assault_Auto_Athena_R_Ore_T03.uasset`,
  - linked DataTable with the item/weapon values, e.g. `AthenaItems.uasset` (table name may differ by version).
- **Action:** in FModel navigate through the pak tree to `FortniteGame/Content/Items/...`, select the asset, export (Save/Export Raw Data or asset export) to a local folder. Make sure the `.uasset` and matching `.uexp` are exported together (split export).
- **Result:** local export folder with `.uasset` (+ `.uexp`) for the WID and DataTable.
- **OFMT:** **partly yes / partly not yet:**
  - **can already:** scan the export folder, detect WID and DataTable, read items and display them in Item Studio (`SCAN FOLDER`, `items scan`).
  - **cannot do this yet:** decrypt builds and extract assets from pak/IoStore – FModel remains the external tool for that. OFMT can read/list/unpack existing `.pak` files (`PakToolService`/repak) and pack/deploy, but does not replace FModel's asset export.

### Step 4 – Open the asset in UAssetGUI
- **Tool:** UAssetGUI (open source, MIT) or OFMT UAsset Workbench.
- **File:** exported `.uasset`, for example `WID_Assault_Auto_Athena_R_Ore_T03.uasset` (with `.uexp` in the same folder).
- **Action in UAssetGUI:** `File → Open`, choose the file, confirm the engine version (`4.26`) in the dialog; for unversioned assets optionally load `.usmap` mappings.
- **Action in OFMT:** top bar → **UASSET**, `OPEN ASSET`, choose `.uasset` or `.uexp`; engine version in the `ENGINE VERSION` field (auto or explicit, for example `UE 4.26`); optionally `.usmap` under `.USMAP MAPPINGS`.
- **Result:** asset is open, header/exports/properties are readable.
- **OFMT:** **can already do this** – single and split assets, `.uexp` resolution, engine auto-detection with fallback, `.usmap`, header, NameMap, imports, exports.

### Step 5 – Inspect the structure (header, exports, properties)
- **Tool:** UAssetGUI (tree view) or OFMT Workbench.
- **File:** open asset.
- **Action in UAssetGUI:** expand the tree (`View → Expand All`), select an export, view properties and values in the grid; optionally `Edit → Find...`.
- **Action in OFMT:** select the export in the dropdown at the top; tabs `PROPERTIES`, `JSON`, `HEADER`, `NAMES`, `IMPORTS`, `EXPORTS`, `CONTAINER`; filter field for property name/type/value/path; `EXPAND ALL` / `COLLAPSE ALL` / `REFRESH`; display options (`Default`/`All`/`Collapsed`, remember expand/collapse, `HIDE READ-ONLY`) under **SETTINGS → UASSET WORKBENCH**.
- **Result:** overview of all properties and raw values.
- **OFMT:** **can already do this** – recursive property tree, filter, header fields including custom versions, NameMap, imports, exports, JSON view, container tree (package, NameMap, imports, exports, soft object paths).

### Step 6 – Change properties in the WID asset
- **Tool:** UAssetGUI (DataGridView) or OFMT Workbench.
- **File:** WID asset (for example `WID_Assault_Auto_Athena_R_Ore_T03.uasset`).
- **Action in UAssetGUI:** select the export, select the property row, change the value in the cell (for example rarity, tier, name, numeric values), confirm with Enter. Structures, arrays, maps and texts are expanded in the tree and edited there.
- **Action in OFMT:** select the property row in the tree → `SELECTED ROW` appears on the right with path, preview and editor; numbers appear in the highlighted number field (`NumberFieldStyle`), text in the normal input; `APPLY VALUE`. Container rows offer `ADD FIELD` / `ADD ITEM` / `ADD ENTRY`; `DUPLICATE` and `DELETE` create or remove entries. `UNDO (Ctrl+Z)` / `REDO (Ctrl+Y)` undo or restore up to 20 steps; `COPY ENTRY` / `PASTE ENTRY` copy entries between assets.
- **Example types:** Float, Double, Int8/16/32/64, UInt16/32/64, Bool, Byte, Enum, Name, String, Text, Object/SoftObject reference, Struct, Array, Set, Map, GameplayTagContainer – also nested; plus **SoftObjectPath, FieldPath, Delegate, MulticastDelegate, RawStruct** (27 addable types).
- **Result:** change is active in memory, `DirtyState` shows unsaved changes, the tree is rebuilt.
- **OFMT:** **can already do this** for all types listed. **Read-only** (grey, editable through JSON import/export or externally in UAssetGUI): format/transform text histories (`FormatText` etc.), StringTableEntry/format text, unknown/raw property types and raw exports. **RawStruct limitation:** for a known struct type with the wrong byte length (for example `Guid` with 4 bytes), UAssetAPI may lose following properties; use only the expected length or unknown struct types. Details: `docs/UASSET_WORKBENCH_FEATURES.md`.

### Step 7 – Change the linked DataTable (item/weapon values)
- **Tool:** UAssetGUI or OFMT Workbench / Item Studio.
- **File:** linked DataTable, for example `AthenaItems.uasset` (split with `.uexp`).
- **Action in UAssetGUI:** open the DataTable asset, expand the `DataTableExport`, find the item's row (for example `WID_Assault_Auto_Athena_R_Ore_T03`), edit fields such as damage (`DmgPB`, `DmgMid`, `DmgFar`), fire rate, magazine, reload time or max stack. Add new rows via `Copy`/`Paste`/`Delete` or entries in the tree.
- **Action in OFMT:** open the DataTable asset in the workbench, choose `DataTableExport`, expand the row in the tree and edit the number field; `+ ROW` creates a row (with or without copying the fields of the selected row), `DUPLICATE` copies a row, `DELETE` removes it. Alternatively in Item Studio through the guided flow (mode B) or CLI (`items build <source> --item <id> --set Stats.DmgPB=35 --set Weapon.Rarity=Legendary --out <workspace>` or `asset set <file> <exportIndex> <path> <value> --out <copy.uasset>`).
- **Result:** weapon/item values are changed and traceable as a diff.
- **OFMT:** **can already do this** – read DataTable rows, edit numbers/enums/strings, add/copy/duplicate/delete rows, filter, diff in Item Studio, JSON path.

### Step 8 – Save as a new file (Save As)
- **Tool:** UAssetGUI (`File → Save As`) or OFMT Workbench.
- **File:** new `.uasset` (+ `.uexp` if split) in a separate output folder, never overwrite the original file.
- **Action in UAssetGUI:** `File → Save As`, choose the target folder, save. For split assets the `.uexp` is written too.
- **Action in OFMT:** `SAVE COPY AS .UASSET`; checkbox `Split output (.uasset + .uexp)` controls single or split output. OFMT always writes a verified copy (read-back check) and refuses to overwrite the loaded source or its companion files (`.uexp`, `.ubulb`, `.uptnl`, `.json`). For output under a new item name in the package, use the build step in Item Studio. In the CLI there is no pure save command: every mutating `asset` command (`set`, all `add-*`, `duplicate`, `delete`) and `asset import-json` writes a verified copy with a required `--out` (`--single`/`--split`, overwrite only with `--overwrite`).
- **Result:** edited `.uasset`/`.uexp` is in an output folder.
- **OFMT:** **can already do this** – verified save as copy, single/split; **deliberately different:** no "Save" back into the original file (source protection).

### Step 9 – JSON path (optional)
- **Tool:** UAssetGUI (`Utils`/CLI `UAssetGUI tojson <source> <dest> <engine> [mappings]` and `fromjson <json> <dest> [mappings]`) or OFMT Workbench / CLI.
- **File:** `.uasset` → `.json` → `.uasset`.
- **Action in OFMT:** `EXPORT JSON` writes the UAssetAPI JSON file; `IMPORT JSON` reads a JSON file and writes a verified `.uasset` from it (+ `.uexp` for split); `COPY JSON` puts the JSON into the clipboard; CLI `asset export-json` / `asset import-json`.
- **Result:** exchange format for cases the direct tree does not cover (for example RawStruct, special types) and for scripts.
- **OFMT:** **can already do this** for export/import in the app and CLI; **deliberately not adopted:** UAssetGUI CLI as a command-line replacement for external scripts (OFMT has its own CLI commands) and executing C# scripts inside the app (no Roslyn scripting, security).

### Step 10 – Build the package and deploy it to the game folder
- **Tool:** pak tool (for example `repak`/`retoc`) or OFMT build pipeline.
- **File:** edited `.uasset/.uexp` plus the correct folder structure (`FortniteGame/Content/...`), output `.pak`/`.utoc/.ucas` and target Paks folder.
- **Action in OFMT:** stage changes in Item Studio → `BUILD PACKAGE` / `BUILD & DEPLOY` (classic `.pak` or IoStore with retoc), optionally `DEPLOY NEW FILES` into the Paks folder; verification in the `LAST BUILD` area. CLI: `items build ... --paks <folder>`.
- **Result:** mod package or IoStore files in the game Paks folder.
- **OFMT:** **can already do this** – classic and IoStore build, verification, deployment; UAssetGUI itself does not package, that always needs an external pak tool.

### Step 11 – Test in the game
- **Tool:** Fortnite (OG build) on the user's PC.
- **File:** deployed pak in the Paks folder.
- **Action:** start the game, check the item/weapon in the game or lobby, verify values and appearance; on problems return to step 6/7.
- **Result:** confirmation that the change is visible in the game.
- **OFMT:** **cannot do this yet** – OFMT does not start a game or run an in-game test. That remains a manual step on the user's PC.

### 1.1 Flow as a short chain

```text
[1] Get build (ByZNexus/Fortnite-Versions)              -> OFMT: not yet (external)
[2] Enter AES keys (dippyshere/fortnite-aes-archive)     -> OFMT: not yet (external)
[3] FModel: export assets (.uasset + .uexp)              -> OFMT: FModel external, scan/reader already
[4] UAssetGUI / OFMT Workbench: open asset               -> OFMT: already
[5] Check header/exports/properties                       -> OFMT: already
[6] Edit WID properties                                   -> OFMT: already (special types mostly editable, rest read-only/JSON)
[7] Edit DataTable row / create row                       -> OFMT: already
[8] Save As (copy, never overwrite source)                -> OFMT: already (source protection)
[9] Export/import JSON (optional)                         -> OFMT: already (app + CLI)
[10] Build and deploy package (repak/retoc)               -> OFMT: already (own pipeline)
[11] Test in the game                                     -> OFMT: not yet (manual)
```

---

## 2. UAssetGUI features and their status in OFMT

Basis: UAssetGUI menus (MIT, `https://github.com/atenfyr/uassetgui`) checked in the source code (`File`, `Edit`, `View`, `Utils`, `Help`), library UAssetAPI (MIT, `https://github.com/atenfyr/UAssetAPI`, included in the repo).

### 2.1 Adopted (built into OFMT)

| UAssetGUI feature | OFMT implementation | Status |
|---|---|---|
| `File → Open` (.uasset/.uexp, single + split) | UAsset Workbench `OPEN ASSET`, `asset header/tree <file> [--engine …] [--mappings <file.usmap>]`, auto-detection, `.uexp` resolution, engine version, `.usmap` | adopted (only `.uasset`/`.uexp`, see `.umap` in 2.2) |
| Show header/NameMap/imports/exports | Tabs `HEADER`, `NAMES`, `IMPORTS`, `EXPORTS`, `asset header` | adopted |
| Property tree with all types (nested) | Recursive tree `PROPERTIES`, properties Float/Double/Int*/UInt*/Bool/Byte/Enum/Name/String/Text/Object/SoftObject/Struct/Array/Set/Map/GameplayTagContainer | adopted |
| Edit values (DataGridView) | `SELECTED ROW` editor with `APPLY VALUE`, highlighted number field; `asset set` | adopted (all editable types) |
| `Edit → Copy/Paste/Delete` (entries) | `COPY ENTRY`/`PASTE ENTRY` (clipboard between assets as JSON), `DUPLICATE` (deep clone) and `DELETE`, `ADD FIELD`/`ADD ITEM`/`ADD ENTRY`, DataTable `+ ROW`, `+ COLUMN`, `NEW DATATABLE`, `LINK DATATABLE ROW`; `asset copy-node/paste-node/duplicate/delete/add-property/add-field/add-element/add-map-entry/add-row/add-column/create-table/link-table` | adopted (including cross-asset clipboard) |
| `Edit → Find...` | Search field filters property name, type, value, path | adopted |
| `View → Expand All / Collapse All / Refresh` | `EXPAND ALL`, `COLLAPSE ALL`, `REFRESH`, `HIDE READ-ONLY`, `asset tree --filter --hide-readonly`; display options in **SETTINGS → UASSET WORKBENCH** (`Default`/`All`/`Collapsed`, remember expand/collapse per asset) | adopted |
| `Utils → Replace all references...` | **REPLACE REFERENCES…** in the workbench, `asset replace-references <file> <old> <new> --out <copy>`; replaces all `FName` occurrences in the asset (not `FString` texts) | adopted |
| `Edit → Edit map struct type overrides...` / `Edit → Settings...` | **EDIT MAP TYPE OVERRIDES…** in the workbench and globally in **SETTINGS → UASSET WORKBENCH** (`MapStructTypeOverrides`), CLI `--map-overrides "Map=KeyStruct:ValueStruct"` or `@file`; format `MapPropertyName=KeyStruct:ValueStruct` | adopted (own settings model) |
| Container/structure overview | Tab `CONTAINER`: package, NameMap, imports, exports, SoftObjectPathList | adopted as UAsset container tree (not for `.pak`/IoStore containers) |
| `File → Save As` | `SAVE COPY AS .UASSET` with single/split, read-back verification, source protection; CLI: mutating `asset` commands (`set`, `add-*`, `duplicate`, `delete`, `rename-*`, `import-*`) write a verified copy with required `--out` | adopted (always a copy, never in-place; no separate save command in the CLI) |
| Edit DataTable as a table | **DATA TABLE TOOLS**: CSV/JSON export/import, **VALIDATE DATATABLE**, rename/delete column, rename/duplicate row; CLI `asset export-csv/import-csv/export-table-json/import-table-json/validate-table/rename-column/delete-column/rename-row/duplicate-row` | adopted (validation before import, undoable, source protection) |
| Compare two assets | **DIFF** tab with **COMPARE WITH…**, filter and **Only changed**; CLI `asset diff ... --changed-only --filter` | adopted (header, imports, exports, property tree) |
| Replace references in a folder | **BATCH REPLACE REFERENCES IN FOLDER…**; CLI `asset replace-references-folder <folder> <old> <new> --out <target>` | adopted (separate target folder, read-back per file, errors per file) |
| JSON export/import (`tojson`/`fromjson` principle) | `EXPORT JSON`, `IMPORT JSON`, `COPY JSON`, `asset export-json/import-json` including read-back and source protection | adopted (own CLI) |
| Choose engine version | `ENGINE VERSION` auto / UE 4.23–4.27 / UE 5.0–5.7, `asset engines` | adopted |
| `.usmap` mappings | `MappingsPath` / `.USMAP MAPPINGS`, `--mappings <file.usmap>` on the `asset` commands; **PATCH .USMAP…**, **COMPARE .USMAP…**, **CHECK .USMAP AGAINST ASSET** or `asset patch-usmap`, `asset usmap-compare`, `asset usmap-check`, `asset usmap-info` | adopted (reading, patching the version with read-back and `.bak`/`.bak.N` for in-place; comparing two mappings; checking mappings against the asset header) |
| Dump serializable properties / property lists | `asset types`, `asset header/tree` | partial: `types` lists the supported property kinds, not a full C# property dump |
| UAssetGUI as external tool | `OPEN UASSETGUI` in Item Studio and the workbench starts the installed `UAssetGUI.exe` with the file (if found) | adopted as fallback |

### 2.2 Deliberately not adopted (remains UAssetGUI or external)

| UAssetGUI feature | Why not / what OFMT does instead |
|---|---|
| `Utils → Execute script...` / `Edit script...` (C# scripts, `.csx`) | Deliberately not replicated: no execution of arbitrary C# code in the app (security, no Roslyn dependency). For bulk changes: JSON export → edit externally → JSON import, or the OFMT CLI. |
| `Help → Open config directory...` (UAssetGUI config folder) | OFMT has its own settings model (`AppSettings` under `%LOCALAPPDATA%\OFMT\settings.json`). |
| `File → Open containers...` (pak/retoc container view) | The workbench's `CONTAINER` tab shows only the UAsset package structure; for `.pak`/`.utoc`/.ucas there is the separate pak/IoStore pipeline (`items build/deploy`, `PakToolService`, repak/retoc). |
| `View → Recalculate Nodes` | The tree is rebuilt automatically after every change (`RefreshView` → `UAssetRefreshCoordinator.ForViewRefresh()` → shared `RefreshFromPlan` path). |
| Separate DataGridView special editors (text/struct/array dialogs as in UAssetGUI) | OFMT uses one unified tree + `SELECTED ROW` editor + add dialogs; special types see 2.3. |
| Open/edit `.umap` packages | The UAsset Workbench accepts only `.uasset`/`.uexp` and rejects `.umap` with a clear message; map assets remain in UAssetGUI. |

### 2.3 Directly editable and read-only (state Round 8)

**Directly editable** now additionally: `SoftObjectPath` (including old format), `FieldPath`, `Delegate`, `MulticastDelegate`, `RawStruct` (hex), `AssetObject` (path text) and `StringTableEntry` text (`TableId::Key`) as well as SoftObject (including in-place `SoftObjectPathList` update). A total of 27 addable property types (`ADD FIELD` / `+ PROPERTY` / `asset types`).

**Still read-only** in the tree (grey): format/transform text histories (`FormatText` etc.), unknown/raw property types and raw exports (exports without a property tree). To change them: export JSON, edit, import JSON (OFMT verifies by reopening and reading) or open in UAssetGUI. `HIDE READ-ONLY` hides these rows in the tree; they remain preserved in the data and in JSON. **RawStruct note:** for a known struct type with the wrong byte length (for example `Guid` with 4 bytes), UAssetAPI can lose following properties on re-read – use only the expected length or unknown struct types. **SoftObjectPathList:** saved only in UE5 packages; in UE4 assets valid in memory only. Details: `docs/UASSET_WORKBENCH_FEATURES.md`.

### 2.4 Creating and linking DataTables (2026-12-16)

Missing tables or entries no longer need to be built externally:

| Task | App (UAsset Workbench) | CLI | Backend |
|---|---|---|---|
| New DataTable file | `NEW DATATABLE (.UASSET)` → name, row struct (default `FortItemRow`), first row (optional, default `New_Row`), split; save picker; file is opened | `asset create-table --out <new.uasset> [--name …] [--row-struct …] [--first-row …] [--single|--split] [--overwrite]` | `UAssetWorkbench.CreateDataTable`: UE 4.26 asset with imports, `DataTableExport`, `RowStruct`, optional empty row; staging + read-back + commit |
| New row | `+ ROW` (DataTable export) → name, optionally copy fields of the selected row | `asset add-row <file> <exportIndex> <rowName> [--copy-from …] [--struct-type …] --out <copy.uasset>` | `AddTableRow` |
| New column (all rows) | `+ COLUMN` (DataTable export) → name, kind, value, type hint | `asset add-column <file> <exportIndex> <name> <kind> [--value …] [--struct-type …] --out <copy.uasset>` | `AddTableColumn`: checks duplicates, creates a property per row, appends atomically to all rows |
| Single field | `ADD FIELD` on row/struct | `asset add-field …` | `AddStructField` |
| Link item with row | `LINK DATATABLE ROW` in the `SELECTED ROW` area → existing/new handle, DataTable file, RowName, optional package path | `asset link-table <file> <exportIndex> <table.uasset> <rowName> [--handle …] [--new-handle] [--package …] --out <copy.uasset>` | `LinkDataTableRow`: verifies that the row exists; updates/creates `DataTableRowHandle` (`DataTable` + `RowName`) and adjusts the import; `--new-handle` rejects an already assigned handle name |

- **Help in the app:** DataTable help line above the tree (concept, row/column count, field names), property/type descriptions in `SelectedHint` and in the Item Studio edit hint, tooltips on `+ ROW`, `+ COLUMN`, `NEW DATATABLE`, `LINK DATATABLE ROW`.
- **Limits:** The new table is a standalone UE 4.26 file; whether a real 14.60 client accepts it without further cooking/asset registry is not tested against the game. `CreateDataTable` creates the first row with the schema columns (AthenaRangedWeapons/seasonal `*RangedWeapons`: 164 columns, `AthenaMeleeWeapons`: 78, generic weapons: compact 13, other items: 5) or without columns if `--no-schema` is set or no row name is given; further fields are added via `+ COLUMN`. `LinkDataTableRow` changes only the item asset and requires that table and row already exist as a file. Default package when linking: folder of the existing table import or `/Game/Athena/Items/<Table>`.

---

### 2.5 Item Studio, paths and Unreal cooking (2026-12-16)

- **Item Studio:** `NEW DATATABLE` creates a table with the standard schema for the selected item (for `AthenaRangedWeapons`/seasonal `*RangedWeapons` 164 columns `FortRangedWeaponStats`, for `AthenaMeleeWeapons` 78 columns `FortMeleeWeaponStats`, generic weapons 13 columns, `FortItemRow` with 5 columns otherwise) and optionally saves a linked item copy under `Linked\<ItemId>.uasset`; `LINK DATATABLE ROW` links the item to an existing table/row. Package suggestion: `/Game/Athena/Items/<Table>`; new tables need no cooking/package. Originals are never overwritten; read-back checks the handle, RowName and DataTable import.
- **CLI:** `items create-table <item.uasset> --out <table.uasset> [--name …] [--row-struct …] [--row …] [--no-schema] [--no-link] [--link-out …]`, `items link-table <item.uasset> <table.uasset> <rowName> --out <linkedItem.uasset> [--handle …] [--package …] [--new-handle]`.
- **Descriptions:** `items descriptions <assetOrFolder> [--out <descriptions.json>] [--install]` extracts real texts/field names from 14.60 assets; real texts take precedence over the English fallback texts.
- **Cooking:** card `COOK ASSETS (UNREAL ENGINE)` in Item Studio or `items cook` starts `UnrealEditor-Cmd.exe "<uproject>" -run=Cook -TargetPlatform=WindowsNoEditor -unversioned -iterate -NullRHI -NoWindow -Silent` (like UFMT), stages the cooked `Content`, packs classic or IoStore and optionally deploys. All engine/tool paths are under **SETTINGS → PATHS & TOOLS**. Full setup: `docs/COMPLETE_GUIDE.md`.
- **Numbers:** The chosen number colour applies to normal numbers; diff colours stay semantic (old red, new gold). Font/density scaling also affects fixed widths/heights.

### 2.6 Round 8: DataTables at scale, diff, batch, hardening and `.usmap` tools (2026-12-16)

| Task | App (UAsset Workbench) | CLI | Backend / test |
|---|---|---|---|
| Export and import DataTable as CSV/JSON | **DATA TABLE TOOLS** → **EXPORT CSV** / **IMPORT CSV** / **EXPORT TABLE JSON** / **IMPORT TABLE JSON**; import dialog with "Add missing columns"/"Create missing rows" | `asset export-csv`, `asset import-csv`, `asset export-table-json`, `asset import-table-json` (each with `--out`; import with `--add-columns`, `--create-rows`) | `UAssetDataTableTools`; `DataTableToolsTests` |
| Validate DataTable | **VALIDATE DATATABLE** shows summary and problems (duplicate rows/columns, missing columns, wrong types) | `asset validate-table <file> <exportIndex> [--json]` (exit 2 on errors) | `UAssetDataTableTools.Validate` |
| Rename, delete, duplicate columns/rows | **RENAME COLUMN**, **DELETE COLUMN**, **RENAME ROW**, **DUPLICATE ROW** | `asset rename-column`, `delete-column`, `rename-row`, `duplicate-row` (`--new-name`) | Workbench wrappers set `IsDirty`; all actions are undo steps |
| Compare two assets | **DIFF** tab, **COMPARE WITH…**, text filter, **Only changed**, **CLEAR** | `asset diff <left> <right> [--changed-only] [--filter <text>] [--json]` | `UAssetDiffService.Compare`; `DiffBatchTests` |
| Replace references across a whole folder | **BATCH REPLACE REFERENCES IN FOLDER…** with source/target folder, recursive, overwrite | `asset replace-references-folder <folder> <old> <new> --out <target> [--recursive|--no-recursive] [--overwrite] [--json]` | `UAssetDiffService.ReplaceReferencesInFolder`; separate target folder, read-back per file, errors per file |
| Compare and check `.usmap` | **COMPARE .USMAP…**, **CHECK .USMAP AGAINST ASSET** | `asset usmap-compare <left> <right> [--json]`, `asset usmap-check <mappings> <asset> [--engine 4.26] [--json]` | `UsmapTools.Compare/CheckAsset`; `UsmapToolsTests` with synthetic names/enums/schemas |
| Hardening against corrupt/extreme assets | Error message in status/log; opening is rejected cleanly | same backend checks | `UAssetOpenGuard`: signature/size, header counters/offsets, NameMap lengths/UTF-8, depth ≤ 128, `EnsureChildUnderRoot`; `HardeningTests` including 150x fuzz |
| Testable UI logic | ViewModel uses `Ofmt.AppLogic` | – | `UAssetExpansionMemory`, `UAssetUndoHistory<T>`, `UAssetSelectionLogic`, `UAssetTreeFilter`, `UAssetRefreshCoordinator`; one refresh path in the view model; `UiLogicTests` |
| Performance | Delta undo for value changes; tree/filter remain fast | – | `PerformanceTests`: 1,000/5,000 rows × 13 columns; `UndoDeltaTests` |
| Realistic fixtures | – | – | `RealisticFixtureTests`: map with struct key/value, SoftObjectPath, FieldPath, Delegate/MulticastDelegate, RawStruct, StringTableEntry, AssetObject; round-trip + map override |

**How to use CSV/JSON:** select the DataTable export → **EXPORT CSV** (or JSON) → edit the file externally → choose **IMPORT CSV**; for new columns/rows set the dialog checkboxes. If validation fails, the dialog names row/column and the asset remains unchanged. Then **SAVE COPY AS .UASSET**.

**How to use diff:** open asset (left) → **DIFF** tab → **COMPARE WITH…** → choose the other `.uasset`/`.uexp` → type a filter or set **Only changed**. The comparison uses the current in-memory state including unsaved changes.

**How to use batch replace:** choose the source and a **separate** target folder, enter old/new name, set recursive/overwrite as appropriate. Files without matches are skipped; every written file is verified by read-back; the result list names `Saved`/`NoMatch`/`Failed` per file.

## 3. Number highlighting in the workflow

Number detection is anchored centrally in the design system, not copied per view:

- **Core:** `NumberHighlighter` (tokenisation with lookbehind/lookahead, ignores versions like `v14.60`, IDs/hashes like `WID_..._T03` and enum names) and `NumberDiff` (numbers before `→` = old, after `→` = new; numbers before the last `:` in labels stay neutral).
- **App control:** `NumberText` (`Tone` = `Editable`, `ReadOnly`, `Plain`, `Diff`, `Json`, `Error`) renders numbers in Cascadia Mono, bold, ice blue (`#8AC7E8`); changed numbers old red (`#E58A8A`), new gold (`#F2C879`); read-only grey (`#8E8E94`); `Error` uses the danger brush for error status.
- **Number fields:** `NumberFieldStyle` (BasedOn `InputTextBoxStyle`, deeper surface/line derived from the selected number colour, default `#0D161C`/`#3A6B85`, accent text, right-aligned, mono, SemiBold) – in Item Studio, in the UAsset Workbench and in every add dialog.
- **Usage:** property grid, UAsset tree, JSON view, diff (compare), item card (viewport), header/names/imports/exports, status lines, dialog previews. Non-editable values stay grey; only real numbers are highlighted.
- **Configurable (UI settings):** highlighting on/off, number colour (Ice/Gold/Mint/Rose/White) and font size (Compact/Normal/Large); `NumberText.ApplyDisplayOptions` updates all instances, the viewport receives `setNumberOptions`. With highlighting off, the text stays normal; diff colours/split are preserved.

Details and tokens are in `docs/DESIGN_SYSTEM.md` (section "Number System").

---

## 4. Open points / honest limits

- **Windows smoke test:** `scripts\windows-smoke.ps1` / `.cmd` builds the solution, starts the CLI self-test, checks paths and writes a report (`docs/WINDOWS_SMOKE_TEST.md`). It was validated in the Linux environment only through source/test checks, not run under real Windows PowerShell.
- **C# scripts in UAssetGUI:** deliberately not replicated (no Roslyn, security); see `docs/UASSET_WORKBENCH_FEATURES.md`.
- **Video transcript missing:** because of the YouTube bot block; steps 4–10 are the reconstructed standard flow with UAssetGUI/FModel, not a verbatim reproduction of the video. Once a transcript is available, this documentation can be checked against the actual video sequences.
- **Announced follow-up tutorials** (icon, model, sounds, skins) are not available and not part of this documentation.
- **`.umap` files:** the workbench opens only `.uasset`/`.uexp` and deliberately rejects `.umap`; map assets are edited in UAssetGUI.
- **No real Windows check:** WinUI app, WebView2, UAssetGUI launch and Fortnite are not available in this Linux environment; tested are backend, CLI, app stub compilation, XML structure, JS syntax and rendered previews.
- **New DataTables in the real game:** creation, columns, rows and linking are tested on fixtures including read-back; whether the 14.60 client loads newly created tables/rows without further cooking remains open (see 2.4/2.5).
- **UI settings and paths in the real app:** saving/loading, normalisation, path checking and scaling logic are tested via tests/stub; file/folder pickers, close confirmation and the actual layout behaviour (fixed size scaling, accent colours, viewport lighting) could not be visually checked without Windows/WinUI.
- **Unreal cooking:** command line, error cases and staging/package/deploy are tested with fake runners and CLI dry-run; a real `UnrealEditor-Cmd.exe` run and loading cooked assets in Fortnite 14.60 are untested (Linux environment without Unreal/Windows).
