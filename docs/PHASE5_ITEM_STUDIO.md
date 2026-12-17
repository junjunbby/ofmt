# OFMT – Phase 5: Complete 14.60 item modding studio

**Date:** 2026-12-16 (Phase 5 base 2026-12-15; design and workflow update 2026-12-16)  
**Status:** **Design update of 2026-12-16 implemented:** the complete interface uses a calm premium black with grays and a white accent (central in `App.xaml`, mirror `Theme/StudioPalette.cs`), three clear columns, collapsed side options, empty states, "Next step" via `ItemWorkflowAdvisor`, automatic mode switching when clicking an EDIT property and build invalidation when inputs change (details in `docs/DESIGN_SYSTEM.md`). Item model, Item Studio services, CLI, asset catalog/import, WinUI Item Studio, PBR viewport, fixture generator and tests implemented. **Focus decision of 2026-12-15 implemented:** weapons and gameplay items (weapons, ammo, consumables, traps, utility, generic ItemDefinitions) get the full path; cosmetics remain readable in the model and are not expanded. The viewport card was expanded into a game card (name, icon, rarity with rarity color, ammo type, description, stats, tags).  
**Verified in this environment (2026-12-17, state of the OFMT rename):** `Ofmt.Cli` builds with 0 warnings/0 errors; `UAssetWorkbenchTests` 13/13, `Round7Tests` 12/12, `StudioDescriptionsTests` 5/5, `ThemeAndWorkflowTests` 15/15, `ItemStudioTests` 23/23, `UiSettingsTests` 5/5, `BrandingAndMigrationTests` 8/8 (details in section 6); overall suite (current state 2026-12-17) **349 passed / 0 failed / 5 skipped / 354 tests** (the 5 skipped `[AssimpFact]` tests run under Windows). The app C# files (`ViewModels`, `Controls/NumberText.cs`, `Theme/StudioPalette.cs`, `ViewportHost.cs`, `MainWindow.xaml.cs` including new UAsset handlers/dialogs) were checked with a pure C# compile run against generated XAML stubs (0 warnings/0 errors); `App.xaml` and `MainWindow.xaml` are well-formed XML, `MainWindow.xaml` contains no color literals, and `viewport.js` passes `node --check`. **retoc 0.1.5 and repak 0.2.3** were loaded in this Linux environment and run with the fixtures (classic pak verified with repak; IoStore build verified with retoc `to-zen`/`info`/`list`; deploy into a demo paks folder); the new preview set uses a real classic CLI build with 2 changes and deploy. The real viewport (three.js, `viewport.js`) was rendered with the synthetic fixture model in Chromium; 16 labeled preview PNGs in the black OFMT design are in `docs/screenshots/` (including UAsset Workbench views with number highlighting and UI settings; re-rendered with OFMT branding on 2026-12-17, renderer under `tools/screenshot-renderer/`; see `docs/screenshots/README.md`).  
**Not tested:** real Fortnite 14.60 build and real 14.60 assets, loading a built package in the game, real UAssetGUI/FModel/Blender calls (installed on the user's PC according to the answer, not present in this Linux environment), WinUI XAML compilation and click test of the real app (Linux: `XamlCompiler.exe`/MakePri not executable), WebView2 with two instances. The screenshots are **rendered previews, not the real app**.  
**Limits:** Local, legally owned files only. No Epic downloads, no keys, no decryption, no bypassing anti-cheat/online protection. No 14.60 build on this machine; according to the user, the 14.60 build source is **llamaqwerty's Archive**, otherwise **Fortnite Modding Hub** (the user must download it on their PC).

---

## 0. User decisions (2026-12-15)

These four answers are binding for further development and replace no earlier functionality; they sharpen the focus:

1. **Scope:** "Only weapons and gameplay items. Cosmetics (skins, pickaxes, gliders, back bling, dances) are not the focus. Keep them in the model, but do not expand them. Weapons and gameplay items (e.g. weapons, ammo, consumables, traps, utility) get the full functionality."
   - **Gameplay focus (full):** `Weapon`, `Ammo`, `Consumable`, `Trap`, `Utility`, `Item` (generic ItemDefinitions) – read, display, edit, replace, build, deploy, preview/game card, JSON, property tree, model export.
   - **Cosmetics (readable, not expanded):** `Pickaxe`, `Glider`, `BackBling`, `Dance`, `Emote`, `Character`, `Cosmetic`. Remain in the item model and stay readable (scan, properties, viewport, JSON export, build/replace functions remain technically available so existing tests and models stay valid); the interface starts in gameplay focus by default and the cosmetics list is not expanded.
   - **Other/Unsupported:** `Unknown`, `Unsupported` remain listed and **read-only**.
2. **Tools:** UAssetGUI, FModel, repak, Blender and most others are already installed on the user's PC. The user will obtain missing tools or we obtain them if there is an official download (retoc has an official download).
3. **14.60 build:** the source is **llamaqwerty's Archive**; otherwise the download at **Fortnite Modding Hub**. OFMT still does not download any game or build files.
4. **Viewport:** the weapon should appear as a **game card**, with stats and name. Plus everything else that makes the item visible in the game through the pak: **icon, rarity (with rarity color), ammo type, description**. The card was expanded accordingly; the same card applies to all item kinds (for gameplay items also max stack, use duration, category, consumable).

---

## 1. Concept: one item model, one view, one pipeline

Weapons are no longer a special case. `WeaponRecord`, `WeaponAssetReader`, `WeaponModBuilder`, `WeaponEditedAssetInspector` and the UI keep their historical names (public API and 22 existing tests remain valid), but process all item kinds through the same model:

| Item kind | Detection (excerpt) | Focus | Status |
|---|---|---|---|
| Weapon (WID) | `WID_*`, class containing `Weapon…ItemDefinition`, `WeaponStatHandle` | Gameplay | supported, full path including game card |
| Ammo | Class containing `Ammo…ItemDefinition` (e.g. `FortAmmoItemDefinition`), `Ammo_*`, `AthenaAmmo*` | Gameplay | supported, full path (asset + DataTable row) |
| Consumable | Class containing `Consumable`/`Healing` (e.g. `FortConsumableItemDefinition`), `Consumable_*`, `AthenaConsumable*` | Gameplay | supported, full path |
| Trap | Class containing `Trap` (e.g. `FortTrapItemDefinition`), `Trap_*`, `AthenaTrap*` | Gameplay | supported, full path |
| Utility | Class containing `Utility`/`Gadget`/`BuildingItem` (e.g. `FortUtilityItemDefinition`), `Utility_*`, `Gadget_*`, `AthenaUtility*`, `AthenaGadget*` | Gameplay | supported, full path |
| Item | `FortItemDefinition`, `AthenaItem_*`, any `DataTableRowHandle` | Gameplay | supported, full path |
| Pickaxe | `AthenaPickaxe*`, `Pickaxe_*`, class containing `Pickaxe` | Cosmetic | readable, in the model; not expanded |
| Glider | `AthenaGlider*`, `Glider_*`, class containing `Glider` | Cosmetic | readable, in the model; not expanded |
| Back Bling | `AthenaBackpack*`, `Backpack_*`, `BID_*`, class containing `Backpack`/`BackBling` | Cosmetic | readable, in the model; not expanded |
| Dance | `AthenaDance*`, `Dance_*`, class containing `Dance` | Cosmetic | readable, in the model; not expanded |
| Emote | `EID_*`, `AthenaEmote*`, `Emote_*`, class containing `Emote` | Cosmetic | readable, in the model; not expanded |
| Character / skin | `CID_*`, `AthenaCharacter*`, `Character_*`, class containing `Character`/`Hero` | Cosmetic | readable, in the model; not expanded |
| Cosmetic | `AthenaCosmetic*`, `Cosmetic_*`, classes with VictoryPose/LoadingScreen/MusicPack/Contrail/Spray/Toy/Banner | Cosmetic | readable, in the model; not expanded |
| Unsupported | Known item name patterns but unknown class (e.g. `FortMysteryDefinition`) | Other | listed, **read-only**; editing/replacing/building/JSON import rejected with a clear message, even if the file was renamed to a supported target name |

**Model extension for the focus:** `ItemKind` keeps the previous values 1–10 unchanged and adds `Ammo = 11`, `Consumable = 12`, `Trap = 13`, `Utility = 14`. `ItemFocus { Gameplay, Cosmetic, Other }` and `ItemFocusLabels.FocusFor(ItemKind)` map every item kind; `WeaponRecord.Focus`, `FocusLabel`, `IsGameplayItem`, `IsCosmeticItem` are computed properties (public API stays compatible). `ItemFocusLabels.FilterOptions`, `ItemKindLabels.FilterKinds` and `ItemKindLabels.Parse` are the single source for filter labels and order in UI and CLI. **Unknown classes stay read-only:** every file with an item name or item-like class (`…ItemDefinition`, `…Definition`, `…Item`) needs a known class from the whitelist (`FortItemDefinition`/`AthenaItemDefinition` as generic items, known weapon/gameplay/cosmetic classes); mere name prefixes like `WID_` or `Item_` or any arbitrary `…ItemDefinition` do not make an unknown class like `FortMysteryItemDefinition` editable. `FortShieldItemDefinition` is recognized as Consumable.

Item detection lives in `ItemClassifier`; all item kinds share:

- **one reader** (`WeaponAssetReader.Scan` with `ItemScanOptions`, progress, cancellation, parallelism, index cache, preview resolution),
- **one edit/build pipeline** (`WeaponModBuilder`, `WeaponEditedAssetInspector`, `WeaponModPlanner`),
- **one inventory/viewport data layer** (`ItemInventory`, `ItemViewportPayloadBuilder`),
- **one JSON layer** (`ItemJsonService`) and **one property tree** (`ItemPropertyTree`),
- **one interface** (Item Studio in the WinUI app, `items` CLI, shared asset catalog).

Generic items with `DataTableRowHandle` (e.g. `ItemData`, `GliderData`, `BackpackData`, `DanceData`, `EmoteData`, `CharacterData`) are automatically linked with their DataTable and row. The DataTable row appears with role `Stats` ("DataTable row") alongside the asset properties. If the table or row is missing, the item stays readable but is marked with a warning.

---

## 2. Tools

Each tool is searched for on the PC (`PATH`, environment variables `OFMT_*`, common install/download folders, optionally configured paths). If it is missing, there is a clear message with download URL and hint – **never** an invented result and **no** automatic download. OFMT does not download Epic files and reads only the user's files.

| Tool | Detection / use in OFMT | Fallback without the tool | Verified in this environment |
|---|---|---|---|
| **UAssetAPI** (in repo, MIT) | Reading/writing `.uasset/.uexp` (single + split), complete JSON (`SerializeJson`/`DeserializeJson`), recursive property snapshot | always present (in the project) | yes, with synthetic fixtures including JSON roundtrip |
| **UAssetGUI** | `StudioToolDetector` finds `UAssetGUI.exe`; `open-uassetgui`/UI button launches it with the selected file | Without UAssetGUI: edit directly in OFMT (property grid), JSON export/import or your own `.uasset` copy | Detection tested with test files; real launch not tested (no UAssetGUI here) |
| **FModel** | `StudioToolDetector` finds `FModel.exe`; `items fmodel [path]`/UI button launches FModel without a folder argument. The paks/build folder is selected manually in FModel, assets are exported there, and the export folder is then scanned in OFMT. | Own reader reads exported `.uasset` files; export itself remains the user's task | Detection/missing hint tested; real launch not tested |
| **repak** | `PakToolService` uses repak for `info`/`list` cross-checks and `unpack`; `PakPackService` uses repak when present; `items tools` finds `repak`/`repak.exe` | Built-in UAssetAPI `PakReader`/`PakBuilder` for reading, listing, unpacking, packing, verifying | **repak 0.2.3 (Linux) loaded in `/tmp/tools`, SHA256 verified; `items tools` reports FOUND; classic fixture build with repak cross-check OK**; missing hint tested without `/tmp/tools` |
| **retoc** | `RetocToolService`: `info`, `list`, `verify`, `to-legacy --version UE4_26`, `to-zen --version UE4_26`; IoStore build via `WeaponModBuilder` (`--container iostore`) | No fake IoStore: if retoc is missing, the IoStore path aborts with a download hint | **retoc 0.1.5 (Linux) loaded in `/tmp/tools`, SHA256 verified; `items tools` reports FOUND; fixture builds with `--container iostore` (Ammo, Utility, Rifle) create `.utoc/.ucas/.pak`; `retoc to-zen`/`info`/`list` exit 0**; real loading in 14.60 untested |
| **Blender** | `items export-model` and UI "EXPORT MODEL (BLENDER)" use the existing `PrototypePipeline`/Blender adapter: analyze model and export as FBX. Importing back into an item `.uasset` is not part of the adapter. | Without Blender: `.obj/.glb` can be viewed directly in the viewport; FBX export reports missing Blender with a hint | Blender is missing in this Linux environment; installed on the PC according to the user; model resolution/viewport data checked, Blender FBX export not run |

### 2.1 UAssetAPI/UAssetGUI functions

- **Reading**: versioned UE 4.26 assets, single and split export (`.uasset` + `.uexp`).
- **Show all properties**: `items properties <file.uasset>` and `ItemPropertyTree` render structs, arrays, maps, enums, text, names, tags and object/soft references recursively and readably. The property grid also shows raw value and readable value.
- **Direct editing (property grid / `--set`)**: Float, Int, Bool, Enum (Rarity/Tier) in asset and DataTable row, with validation and diff. Structs, arrays, maps, texts, names and references are read-only in the grid.
- **Change all properties (JSON path)**: `ItemJsonService.ExportJson` writes the complete asset structure; after editing arbitrary fields (structs/arrays/maps/text/references), `ImportJson` imports the whole asset back into `.uasset/.uexp` (split or single) and verifies it by reopening. This is a complete replacement, not a merge. Existing output files are overwritten only with `overwrite: true` or CLI `--overwrite`. The build path `--item-json` imports into a temp directory, validates, shows the diff, writes under the target name and verifies; on errors the temp directory is cleaned up.
- **Unsupported protection**: `WeaponEditedAssetInspector.RequireSupported` rejects unsupported targets, edited sources, replacement sources and JSON imports before every write; `ItemClassifier` checks unknown classes before stem heuristics so a renamed JSON file does not count as supported.
- **Export under a new name**: the builder renames exports in staging to the target name and places them under the target path; originals are never overwritten.
- **Open UAssetGUI**: `items open-uassetgui <file>` or UI buttons; if UAssetGUI is missing, the download hint appears and OFMT remains usable.

### 2.2 repak / retoc / package verification

- `items pak-info <pak>`, `items pak-list <pak>`, `items pak-extract <pak> <folder>`, `items pak-pack <folder> <pak>`, `items pak-verify <pak>`.
- `items retoc-info|list|verify <utoc>`, `items retoc-to-legacy <input> <outputFolder> [--filter x] [--keep-shaders]`, `items retoc-to-zen <staging> <out.utoc>`.
- Classic pak: V8B, Zlib, mount `../../../`; verification reads all entries byte by byte and additionally checks with repak when installed.

### 2.3 Tool situation and build source (2026-12-15)

- **Present on the user's PC according to the answer:** UAssetGUI, FModel, repak, Blender and most other tools. OFMT finds them in `PATH`, via `OFMT_UASSETGUI`, `OFMT_FMODEL`, `OFMT_REPAK`, `OFMT_RETOC`, `OFMT_BLENDER` or in the usual install folders; `items tools` shows FOUND/MISSING including download URL. If `retoc` is missing, the official download `https://github.com/trumank/retoc/releases` is named (Linux/Windows builds); `repak` officially `https://github.com/trumank/repak/releases`.
- **Set up in this Linux environment (temporary under `/tmp/tools` only, not in the repo):** `retoc 0.1.5` and `repak 0.2.3` (Linux x86_64, official GitHub releases, SHA256 verified). This ran fixture builds and verification. UAssetGUI, FModel and Blender are not present here and were not launched; the user's Windows binaries are not touched.
- **What the user must do:** run `items tools` (or `DETECT`) on the PC and put missing tools on `PATH` or set `OFMT_*`. For `retoc`/`repak`, extracting the official release is enough; **no login and no admin rights** are needed for the local tools. FModel needs the user's own paks/build folder selected once and the desired assets exported; OFMT only launches FModel.
- **14.60 build source:** **llamaqwerty's Archive**, otherwise **Fortnite Modding Hub**. The build (large download) must be obtained by the user on their PC; nothing is downloaded here and no build is bundled.

---

## 3. Workflow and speed

### 3.1 End-to-end workflow

1. **Load source**: one click on `SCAN FOLDER` (folder/build/exports) or `SCAN FILE` (`.uasset`, `.pak`), in the CLI `items scan <path> [--focus gameplay|cosmetic|all]`.
2. **Choose focus and item**: the interface starts with focus **"Weapons & gameplay"** (gameplay items: weapons, ammo, consumables, traps, utility, generic ItemDefinitions). The focus selector `FocusFilter` also offers "All items" and "Cosmetics (readable)". The inventory list shows icon/placeholder, name, kind, rarity, short info, DataTable row and ID/file; filters by search, item kind, rarity, ammo, "supported only", "with linked DataTable". The summary states visible/total items, gameplay, cosmetic, read-only, 3D and icon counts. In the CLI the default is `all`; `--focus gameplay` or `--focus cosmetic` filters.
3. **View**: selection loads the item immediately into the 3D viewport with **game card** (name, kind, rarity with rarity color, icon, ammo type, description, stat tiles, tags) and shows all properties including the DataTable row.
4. **Edit or replace (full path for weapons & gameplay items)**:
   - mode A: choose edited `.uasset` file(s) **or** export item JSON, edit externally and import;
   - mode B: select property in the grid, enter value, add change;
   - mode C: insert another supported item;
   - mode D: insert your own `.uasset`.
5. **Review diff**: old → new before every write, including DataTable row and file hash for external files.
6. **Build**: `BUILD MOD PACKAGE` (Ctrl+B) or `BUILD + DEPLOY (ONE CLICK)` (F9) with classic pak or IoStore; backup, split staging, roundtrip, package verification.
7. **Deploy**: `DEPLOY NEW *_P FILES` (Ctrl+D) copies only new files into the selected paks folder and never overwrites.

**Focus and cosmetics rule in the workflow:** weapons and gameplay items go through steps 1–7 in full (including replacing, DataTable row, IoStore/classic, JSON, model export). Cosmetics remain readable in the same model (steps 1–3, properties, JSON export; existing build/replace paths remain for compatibility and tests) but are not expanded and are hidden in the default focus. The replacement candidate list (`ReplacementCandidates`) shows only items of the same focus so a gameplay item is not accidentally replaced by a cosmetic. **No dead end in filtering:** if you select a cosmetic kind in the kind filter (e.g. Pickaxe), `AlignFocusToKind` automatically switches the focus to "Cosmetics (readable)"; for a gameplay kind to "Weapons & gameplay" and for "Unsupported" to "All items" so the selected kind never becomes invisible through a conflicting focus. `SelectItemById` automatically switches to "All items" if needed. Unsupported items stay read-only in every focus.

Keyboard shortcuts in Item Studio: **Ctrl+O** scan folder, **Esc** cancel scan, **Ctrl+B** build, **F9** build + deploy, **Ctrl+D** deploy, **Ctrl+S** export item JSON, **F5** reset viewport, **R** reset in the viewport.

### 3.2 Performance and stability

- **Parallelism**: `WeaponAssetReader.Scan` reads candidates in parallel (`MaxDegreeOfParallelism`, default at least 2).
- **Progress & cancellation**: `IProgress<ItemScanProgress>` reports `Completed/Total/CurrentFile`; UI shows a progress bar and `CANCEL` (Esc); the CLI prints intermediate status; `CancellationToken` cancels the scan and keeps previous results in the UI.
- **Index cache**: JSON cache per scan root under `%TEMP%\OFMT\item-index` (or `ItemScanOptions.CacheDirectory`, on Windows e.g. `%LOCALAPPDATA%\Temp`), key = file path + timestamp/size of asset/companions/linked DataTable, global preview signature (all preview files and `.preview.json` in the scan tree) and directory stamp. Entries with an unresolved DataTable handle are not taken from the cache but read again, so DataTables or previews added later are recognized. `DataTablesFound` is also derived from the items on cache hits. `--no-cache`/`--refresh` force a fresh scan.
- **Single-file scan**: `ItemScanOptions.ResolveNearbyDataTables` (active in `items scan`, `items viewport`, `items export-model` and Item Studio; legacy `weapons scan` stays unchanged) searches for the linked DataTable next to a single `.uasset` in the asset folder, in `DataTables`/`Tables`/`Weapons`/`Athena/Items` or up to four parent folders. This also makes stat changes on a single exported file work.
- **Preview resolution without re-parsing**: a preview index over all files in the scan folder maps icons/meshes by stem; sidecar `<stem>.preview.json` with `model`/`icon` relative or absolute; otherwise same folder or `Previews`, `Models`, `Icons`.
- **No UI blocking**: scans, tool detection, JSON import/export, model export and build run via `Task.Run`; the interface stays responsive.

---

## 4. Viewport and inventory

### 4.1 3D viewport (`src/Ofmt.App/Viewport`)

- **Real model**: OBJ (+MTL), FBX, GLB, glTF via the bundled three.js loaders; displays the actual mesh, not a file preview.
- **PBR rendering**: `MeshStandardMaterial` with ambient light from a studio environment map generated in code (`PMREMGenerator`), key/rim/fill light, `PCFSoftShadowMap`, shadow-catcher floor, tone mapping (ACES), grid; textures with correct color space, alpha test, `computeVertexNormals` if normals are missing.
- **Controls**: orbit (drag), zoom (mouse wheel), pan (right-drag), reset (button/F5/R), wireframe optional, grid optional, auto-rotate via the viewport API.
- **Game card (expanded on 2026-12-15):** the card appears like in the game: rarity color accent on the card edge and on the rarity row, icon, name, kind, rarity, ammo type chip (for weapons e.g. `AthenaAmmoDataRifles`; for other items from the property `AmmoType`/`AmmoData`/`Ammo`/`AmmoName`/`AmmoClass`, if present), description (asset property or DataTable column `Description`, localized placeholders are not displayed), stats as two-column tiles, tags, small model hint or read-only hint. For weapons: Rarity, Damage, Fire rate, Magazine, Reload, DPS (calc.), Ammo, Row. For gameplay items additionally Max stack (`MaxStackSize`), Use time (`UseDuration`), Category and Consumable (`bIsConsumable`) if present in asset/DataTable; effective values come preferably from the linked DataTable row. The card is designed compactly for the 360 px viewport height (fits without scrolling). The data model `ItemViewportPayload` was expanded backward-compatibly with `Description`, `AmmoType`, `RarityColor`, `Focus`, `FocusLabel`; `ViewportHost` passes these fields to `loadItem`, `renderItemCard` sets CSS variable `--rarity-accent`.
- **Honest no-model state**: if a model is missing, the viewport shows a clear message with the next step (FModel/Blender export or `<stem>.obj/.fbx/.glb/.gltf` or `<stem>.preview.json`), the icon stays visible; no geometry is invented.
- **Data contract**: `ItemViewportPayload` (model path/format, icon, HasModel/HasIcon, scale, CardStats, tags, hint) is built by `ItemViewportPayloadBuilder` and staged locally by `ViewportHost.LoadItemAsync` via a virtual https host address and passed to `window.ofmtViewport.loadItem`. The existing `loadAsset` path of the Asset Browser remains. Each ViewportHost uses its own runtime folder (`viewport-runtime` or `viewport-runtime-item`) so initializing the second viewport does not delete the staged files of the first.
- **Design update 2026-12-16:** the viewport uses neutral black tones/studio lights without blue or cyan; the rarity color appears only on the item card (edge + rarity row). The control bar (WIREFRAME/GRID/RESET) now sits in `MainWindow.xaml` at **top left** (`HorizontalAlignment=Left`, `VerticalAlignment=Top`) so it never overlaps the card on the right. Very long card values (> 16 characters, e.g. Ammo/Row) get class `long` in `viewport.js` and are displayed on one line with ellipsis instead of word breaks in `styles.css`. Motion can be reduced via `prefers-reduced-motion`.

### 4.2 Inventory and Item Studio

- **Inventory**: list with icon/placeholder, name, kind, rarity, short info, DataTable row, ID/file; focus selector (`FocusFilter`: "Weapons & gameplay" as default, "All items", "Cosmetics (readable)"), filters and search; overview with visible/total, gameplay, cosmetic, read-only, 3D and icon counts (`ItemInventorySummary.Gameplay/Cosmetics`). `ItemInventoryFilter.Focus` filters the same logic in CLI and UI.
- **Click in inventory** loads item card/viewport and properties; editing/replacing starts directly in the modes on the right.
- **Local tools** in the left area: status of all five tools, `DETECT`, `UASSETGUI`, `FMODEL`.
- **Properties**: search, filter (all/editable/item asset/DataTable row), raw value + readable value + EDIT/READ; editing happens on the right in mode B (the previous field below the list is gone).
- **Design and workflow update 2026-12-16:** the interface was switched to three clear columns (source/inventory · item/viewport/properties · edit/build/compare/build & deploy/last build/activity) with calm black, grays and a white accent (`docs/DESIGN_SYSTEM.md`). Top bar with segmented switch Library/Item Studio and separate status bars; rare options in expanders ("Source details & focus", "Filters & options", "Export & exchange", "Folders & deploy target", "Activity log"); every list has an empty state. At top right is the dynamic **Next step** (`ItemWorkflowAdvisor.Advise`, tested in `ThemeAndWorkflowTests`). Clicking an EDIT property fills `EditValue` with the current value and automatically switches to mode B in mode A without an edited source; `ADD CHANGE` clears the field and shows the diff. Every input that affects the package (item, mode, container, mod name, workspace, build folder, edited files, replacement, custom asset) calls `InvalidateBuildResult()` and discards the old build result so stale packages are never deployed; the paks folder is only the deploy target and leaves a finished package intact. **Build/deploy state:** `ItemBuildActions.Resolve` (in `ItemWorkflowAdvisor.cs`, tested in `ThemeAndWorkflowTests`) is the single owner of the button states. After a successful BUILD PACKAGE the primary action becomes "DEPLOY NEW FILES" and deploys the finished package without rebuilding (F9) as soon as a paks folder is selected; without a folder it stays disabled and Next step points to the folder. Building is locked while an undeployed or deployed package exists until an input changes; after a successful deploy all three buttons are disabled, the status dot is green (`StudioPalette.SuccessBrush`) and Next step shows "Deployed". Diff details shorten long raw SHA-256 values to 12 characters + ellipsis (`WeaponChange.DetailLine`); the full hashes remain in `OldRaw`/`NewRaw`. Tertiary text and placeholders use `#8E8E94` (contrast ≥ 4.5:1 on surface and window); `StudioPalette.cs` is compared against all color values in `App.xaml` by test.
- **JS/HTML/CSS** were checked with `node --check` or XML validation. The real WebView2 view of the WinUI app could not be launched here; the viewport (real `Viewport/` module with three.js) was rendered in Chromium with the fixture model instead (see 4.3). The viewport height in Item Studio was increased from 300 to 360 px so the compact game card is fully visible.

### 4.3 Screenshots (rendered preview, not the real app)

The WinUI app cannot start in this Linux environment (`XamlCompiler.exe`/MakePri not executable, no Windows/WebView2). Therefore **no real app screenshots** were created and none were invented. Instead, `docs/screenshots/` contains **16 labeled PNGs in the black OFMT design**, created with the reproducible renderer under `tools/screenshot-renderer/` (Playwright/Chromium) from:

- the real `src/Ofmt.App/Viewport/` code (three.js, `viewport.js`, `styles.css`, `index.html`) with the synthetic fixture model `WID_Assault_Auto_Athena_R_Ore_T03.obj` and the real viewport payload data (name, kind, rarity, rarity color `#3d8bff`, ammo type, description, 8 card stats). The synthetic fixture icon (checkerboard test pattern) is hidden in the preview; the real app shows real item icons.
- a static HTML/CSS reconstruction of the new interface based on `App.xaml`/`MainWindow.xaml` (colors, radii, cards, columns, controls, empty states, status bars) with real fixture scan data from the local demo folder (15 item files: 8 weapons/gameplay, 6 cosmetics readable, 1 read-only; focus "Weapons & gameplay" shows 8; the generator's default set with `--gameplay-extras` has 14 items, and a custom asset was added to the demo folder) and a real classic CLI build/deploy result (`AssaultRifle_Premium`, Rarity Rare → Epic, `Stats.DmgPB` 31 → 35, 2 verification roundtrips, 4 pak files byte-for-byte, 1 deployed `.pak` with 3,559 bytes). The previews show the state after deploy honestly: status dot green, all three build/deploy buttons disabled, "Next step: Deployed"; Compare in `05` contains the 15 changes that `PlanReplacementChanges` generates for Assault Rifle → Pump Shotgun (the first five in the visible excerpt).

**Every image visibly carries the label "RENDERED PREVIEW · NOT THE REAL APP"** (badge in the title bar of the full views, label bar at the top of the detail images, plus a diagonal watermark). Paths under `/tmp/...` and the synthetic assets are example data; an example tool status is no longer simulated.

| File | Content |
|---|---|
| `docs/screenshots/00-asset-library.png` | Full view 3040×1960 (2×): Asset Library with project card, library, recent imports, folder tree, search/filter, tiles, inspector and FILE card |
| `docs/screenshots/01-inventory.png` | Full view 3040×1960 (2×), Item Studio initial state (mode A): source, collapsed tools, inventory in gameplay focus, item header, viewport with game card, properties, EDIT & BUILD/Compare |
| `docs/screenshots/02-viewport-item-card.png` | Detail 1308×796: real viewport with model and game card; control bar at top left, card on the right (WEAPON, RARE, ammo type, name, description, 8 stats, model hint) |
| `docs/screenshots/03-properties.png` | Full view 3040×1960 (2×): mode B, filter "DataTable row", `DmgPB` selected, staged change 31 → 35, Compare, "Next step: Review the diff", Build & Deploy |
| `docs/screenshots/03b-properties-detail.png` | Detail 1308×910: property list (DataTable row) with value, raw value, role STAT TABLE and EDIT/READ |
| `docs/screenshots/04-build-deploy.png` | Full view 3040×1960 (2×), right column scrolled: BUILD & DEPLOY (AssaultRifle_Premium, classic, buttons disabled after deploy), LAST BUILD with paths and verification, start of deploy success, green status dot |
| `docs/screenshots/04b-build-deploy-detail.png` | Detail 904×4454: complete right column: "Deployed", Compare, BUILD & DEPLOY including folders and disabled buttons after deploy, LAST BUILD with verification, deploy success, ACTIVITY LOG |
| `docs/screenshots/05-replace.png` | Full view 3040×1960 (2×), approach C: "Pump Shotgun" as replacement, Compare with 15 changes (asset file, rarity, tier, stat table row, ammo type in the visible excerpt; shortened hashes), "Review the diff", start of Build & Deploy |
| `docs/screenshots/06-uasset-workbench.png`, `06b-uasset-workbench-json.png`, `06c-uasset-workbench-container.png`, `08-datatable-workflow.png` | UAsset Workbench previews (PROPERTIES with undo/redo/clipboard/HIDE READ-ONLY/map overrides, JSON, CONTAINER tree, DataTable workflow); state of round 7 |
| `docs/screenshots/07-ui-settings.png`, `09-paths-settings.png`, `10-cook-datatable.png` | Settings (including card `UASSET WORKBENCH`), `PATHS & TOOLS` with 13 path fields, Item Studio cards `DATATABLE`/`COOK ASSETS` |

Note: the screenshots show fixture/example data (synthetic assets, paths under `/tmp/...`), not the user's later real 14.60 file. `docs/screenshots/README.md` summarizes this; the design system is in `docs/DESIGN_SYSTEM.md`.

---

## 5. More project integration

### 5.1 Core/Assets/Catalog/Import

- `AssetKind.Item = 3`; `AssetPathGuard` supports `.uasset` and still protects real game installations (`Fortnite/Content/Paks`, `FortniteGame/Content/Paks`, `Binaries`, `Epic Games/Fortnite`) while allowing project/export trees under `FortniteGame/Content`.
- `AssetMetadata` extended with `ItemKind`, `ClassName`, `Rarity`, `ItemId`, `GamePath`, `DataTable`, `DataTableRow`, `ItemSupported`, `ModelPath`, `IconPath`, `IsItem`.
- `AssetImportService` imports item `.uasset` files through the same item reader, creates metadata and uses a PNG icon as catalog thumbnail. Folder detection skips DataTables/inapplicable `.uasset` files; a direct import of a DataTable is rejected with a clear message.
- Asset Browser: filter "Items", format "UASSET", item area in the inspector (kind, class, rarity, support, DataTable, game path, model, icon), button `OPEN IN ITEM STUDIO` and double-clicking an item opens it directly in Item Studio at the right place.
- Catalog search includes `metadata_json` (search by item kind/class/rarity).

### 5.2 CLI

All old `weapons` commands remain; `items` (alias `item`) is new:

```text
items tools [--json <file>]
items inspect <path>
items scan <fileOrFolder> [--focus gameplay|cosmetic|all] [--kind <kind>] [--search <text>]
           [--rarity <text>] [--only-supported] [--with-model] [--with-linked-data]
           [--detail <id>] [--cache <folder>] [--no-cache] [--refresh] [--json <file>]
items properties <file.uasset> [--json <file>]
items export-json <file.uasset> [--out <file.json>]
items import-json <file.json> [--out <file.uasset>] [--single] [--overwrite]
items viewport <source> [--item <id>] [--json <file>]
items build <source> [--item <id>] [--item-json <file.json>]
            [--set <[Role.]Property=Value> ...]
            [--replace-item <idOrFile> | --replace-custom <file.uasset>]
            [--edited-wid <file.uasset>] [--edited-table <file.uasset>]
            [--name <modName>] [--out <workspace>] [--container classic|iostore]
            [--build-folder <path>] [--paks <PaksFolder>]
items export-model <source> [--item <id>] [--out <folder>] [--blender <path>] [--scale <value>] [--no-textures]
items pak-info|list|extract|pack|verify ...
items retoc-info|list|verify|to-legacy|to-zen ...
items open-uassetgui <file.uasset>
items fmodel [path]
```

`items scan` now accepts `--focus gameplay|cosmetic|all` (default `all`; gameplay = weapons, ammo, consumables, traps, utility, generic items; cosmetic = the previous cosmetic kinds). The output also states the focus split. `weapons build` also accepts the aliases `--item`, `--replace-item` and `--item-json`. `items import-json` overwrites existing output files only with explicit `--overwrite`. `items fmodel [path]` launches FModel without a folder argument and only mentions the path as a selection hint; the paks folder is selected manually in FModel.

### 5.3 Fixtures

`tools/Ofmt.WeaponFixtureGenerator generate <folder> --items [--split] [--uassetgui-edits] [--gameplay-extras]` generates, in addition to the unchanged weapon fixtures: Pickaxe, Glider, Back Bling, Dance, Emote, Character, generic `FortItemDefinition`, an unsupported item (`FortMysteryDefinition`), the shared DataTable `AthenaItems` with seven rows, plus small OBJ models and PNG icons (sidecar, same-folder and icon-only cases, deliberately missing previews). **Without `--gameplay-extras`, the default set stays at 10 items** (existing tests unchanged). With `--gameplay-extras`, four gameplay items are added (`Ammo_Rifle_Default` / `FortAmmoItemDefinition`, `Consumable_Medkit_Default` / `FortConsumableItemDefinition`, `Trap_Floor_Default` / `FortTrapItemDefinition`, `Utility_LaunchPad_Default` / `FortUtilityItemDefinition`) with DataTable rows (MaxStackSize, UseDuration, bIsConsumable, Category, Description), icons and the same edit/build paths → 14 items (7 gameplay, 6 cosmetic, 1 other). The rifle fixture receives a `Description` property and a synthetic, rifle-like OBJ preview (stock, receiver, barrel, magazine, grip, sight) so the game card is complete in the fixture and preview. All files are synthetic test data, no game content.

---

### 5.4 Rename to OFMT (2026-12-16)

The program was fully renamed from "S9 Studio" to **OFMT** – only name and branding, no functionality:

- **Projects/assemblies:** `OFMT.slnx`; `src/Ofmt.{App,AppLogic,Assets,Cli,Core,Infrastructure,Mesh,Pipeline,Runtime,Textures,Weapons}`; `tests/Ofmt.Tests`; `tools/Ofmt.{TestAssetGenerator,WeaponFixtureGenerator}`; namespaces `Ofmt.*`; exception `OfmtException`; manifest `ofmt`.
- **Executables/CLI:** app and CLI are called `ofmt.exe` (CLI additionally `ofmt.dll`); CLI output and help refer to "OFMT"; subcommands (`weapons`, `items`, `asset`) remain unchanged.
- **Interface:** window title and page titles "OFMT — …", top bar monogram **O** with wordmark "OFMT", status bars "OFMT", empty states/error messages and viewport titles switched to OFMT.
- **Paths/protocols:** `%LOCALAPPDATA%\OFMT` (settings, logs `ofmt-YYYYMMDD.log`, catalog, thumbs, viewport runtime, exports, `weapon_mods`, tools); temp folders `ofmt-*`; schemas `ofmt.{weapon-mod,raw-asset,raw-cook,mod-install,descriptions,cook}/1`; raw sidecar `.ofmtraw.json`; default mod name `OFMT_<itemId>`; viewport bridge `window.ofmtViewport`; virtual page `ofmt.local`; Blender/tool environment variables `OFMT_*` with `ONYXSTUDIO_*` as fallback.
- **Legacy data migration:** `LegacyDataMigration.EnsureMigrated()` copies missing files on first start first from `%LOCALAPPDATA%\OnyxStudio` (previous name, including `settings.json` and extracted `Tools`), then from the older `%LOCALAPPDATA%\S9Studio` to `%LOCALAPPDATA%\OFMT` (settings, catalog, `weapon_mods`, exports, tools, etc.); existing new files are never overwritten, old folders stay untouched, `webview2`/`viewport-runtime` caches are not copied; the marker file `.migrated-from-legacy` in the new folder is written only after all copies succeed (failed copies are retried on the next start). Called on app start, CLI start and `AppSettings.Load()` (without an explicit path). Old `.onyxraw.json` sidecars are read and written as `.ofmtraw.json` on save.
- **Docs/previews:** all doc files, license notices, tutorials, tools and the screenshot README carry the new name. The 16 previews were re-rendered with OFMT branding on 2026-12-17; the renderer is under `tools/screenshot-renderer/`.
- **Deliberately old names (compatibility only, documented in [`LEGACY_COMPATIBILITY.md`](LEGACY_COMPATIBILITY.md)):** `OnyxStudio`/`S9Studio` and `ONYXSTUDIO_*` as migration/env fallback in `OfmtIdentity.cs`, `LegacyDataMigration.cs` and `BrandingAndMigrationTests.cs`; `.onyxraw.json` as read fallback in `RawAssetEditor.cs`. The no longer needed Blender protocol fallback `ONYXSTUDIO_STAGE` was removed from `BlenderService.cs`; `export_fbx.py` uses only `OFMT_STAGE`. Old identifiers may appear in the unchanged third-party libraries (`UAssetAPI/`, `UFMT/`); they are not part of the OFMT build.

## 6. Tests and evidence

| Check | Result |
|---|---|
| New `ThemeAndWorkflowTests` (2026-12-16) | **15 tests** – all passed (neutral palette/white accent/no old blue values including tertiary contrast ≥ 4.5:1, central templates/tokens/WinUI overrides, no color literals in `MainWindow.xaml`, palette use in ViewModels including `SuccessBrush`/`success: true`, 1:1 comparison `StudioPalette.cs` ↔ `App.xaml`, viewport neutrality, use-case controls/empty states, `ItemWorkflowAdvisor`, build/deploy state machine `ItemBuildActions` including deploy switch and lock after deploy, wiring of the primary button, ViewModel wiring, shortened hashes in diff details, collision-free viewport control bar/long stat values, central wiring of the number system in theme/XAML/dialogs/viewport, wiring of UI settings, DataTable creation/linking, descriptions and CLI parity) |
| New `UAssetWorkbenchTests` (2026-12-16) | **13 tests** – all passed (NumberHighlighter, NumberDiff, engine versions, opening single/split/`.uexp`/errors, 22 add kinds, editing all types including nested structs/arrays/sets/maps, duplicate/delete, DataTable rows/filters, tree/number marking including object package index and `IsNumericKind`, read-only special types with SoftObjectPath roundtrip, JSON/binary read-back/source protection, staging protection on failed overwrite, `CreateDataTable`/`AddTableColumn`/`LinkDataTableRow` roundtrip including empty table, duplicate/error cases and new handle) |
| New `UiSettingsTests` (2026-12-16) | **5 tests** – all passed (defaults, save/load roundtrip of all UI options including preservation of `BlenderPath`/`ExportRoot`, atomic save without temp leftovers, normalization/clamping including sidebar 220–360, broken JSON → defaults, `Clone` independence) |
| New `StudioDescriptionsTests` (2026-12-16) | **5 tests** – all passed (every known property/type/concept/header non-empty, DataTable/damage/item-link content, unknown → empty, case-insensitive, `FloatProperty`/`Struct · …`/`Row · …`, complete weapon catalog, header/item properties described in the fixture) |
| Filter `ThemeAndWorkflowTests` + `UAssetWorkbenchTests` + `UiSettingsTests` + `StudioDescriptionsTests` | **38 of 38 passed** |
| `dotnet build src/Ofmt.Weapons/Ofmt.Weapons.csproj -c Release` | 0 warnings, 0 errors |
| `dotnet build src/Ofmt.Cli/Ofmt.Cli.csproj -c Release` | 0 warnings, 0 errors |
| `dotnet build tests/Ofmt.Tests/Ofmt.Tests.csproj -c Release -p:EnableWindowsTargeting=true` | 0 warnings, 0 errors |
| New `ItemStudioTests` | **23 tests** – all passed (classification/scan/previews, strict unknown-class rejection also for `…ItemDefinition` classes, focus/kind label roundtrip, gameplay focus + focus filter + summary, gameplay items with icons/DataTable/game-card payload, gameplay build/replace including trap build and consumable JSON roundtrip, cache/progress/cancellation, cache invalidation when a DataTable is added later, inventory filters, viewport payload, JSON roundtrip + build, JSON overwrite protection, generic item build + unsupported rejection including renamed JSON source, replacing, single-file DataTable resolution, tool detection, pak service, retoc hint, property tree, asset import/catalog, PathGuard) |
| Existing `WeaponModdingTests` | 22 of 22 passed |
| Combined filter `ItemStudioTests` + `WeaponModdingTests` + `AssetCatalogTests` | **52 of 52 passed** |
| Entire test suite (`dotnet test … -c Release -p:EnableWindowsTargeting=true`, 2026-12-17) | **349 passed, 0 failed, 5 skipped (354 total)**. The 5 skipped tests are `[AssimpFact]` tests (`AssimpFbxImportTests` 2, `AssetImportTests` 2, `PipelineAnalysisTests` 1) because the native Assimp loader cannot be loaded under Linux (glibc 2.43 missing); they run under Windows. The two `ProcessRunnerTests` were fixed to be platform-independent. Details and new tests in `docs/COMPLETE_GUIDE.md`, `docs/LEGACY_COMPATIBILITY.md` and `BrandingAndMigrationTests.cs`. |
| App C# check (stub compilation without XAML compiler) | `ViewModels/*`, `ViewportHost.cs`, `MainWindow.xaml.cs`, `Theme/StudioPalette.cs`: 0 warnings, 0 errors (as of 2026-12-16) |
| `App.xaml` + `MainWindow.xaml` XML validation | both well-formed; `MainWindow.xaml` has no hex color literals, all `StaticResource` references present |
| `viewport.js` `node --check` | Syntax ok |
| Rendered preview (`docs/screenshots/`) | 12 PNGs created in the new black design with Chromium/Playwright; real viewport code (three.js) + fixture model rendered (card without overlap with the control bar, long stats on one line); real fixture scan data and real classic CLI build/deploy (2 changes, 1 deployed `.pak`, 3,559 bytes); new `07-ui-settings.png` (UI settings workspace) and `08-datatable-workflow.png` (DataTable help, `+ ROW`, `+ COLUMN`, `NEW DATATABLE`, `LINK DATATABLE ROW`); all images visibly labeled "RENDERED PREVIEW · NOT THE REAL APP"; no real app capture |

### Manual CLI runs with fixtures (all executed)

- `items tools` without extra paths → UAssetGUI/FModel/Blender missing, clear download hints, fallbacks named; **with `PATH=/tmp/tools:$PATH`** → `[FOUND] repak: /tmp/tools/repak` and `[FOUND] retoc: /tmp/tools/retoc`.
- `items scan <fixture-folder> --json` (default) → 10 items, 9 supported, 1 read-only, 5 with 3D model, 4 with icon, 2 DataTables (AthenaItems, AthenaRangedWeapons).
- `items scan <fixture-with-extras> --focus gameplay --detail Ammo_Rifle_Default` → 14 items, 7 gameplay, 6 cosmetic, 1 other; `Ammo_Rifle_Default` recognized as `FortAmmoItemDefinition`, DataTable row `AthenaItems · Ammo_Rifle_Default`, description "Rifle ammunition. Feeds automatic rifles and reserves." visible.
- `items viewport <fixture> --item WID_Assault_Auto_Athena_R_Ore_T03 --json` → `displayName=Assault Rifle`, `rarityColor=#3d8bff`, `ammoType=AthenaAmmoDataRifles`, `description=Automatic assault rifle with steady recoil and medium range.`, `focusLabel=Weapons & gameplay`, 8 card stats.
- `items build <fixture> --item Ammo_Rifle_Default --set Weapon.Rarity=Legendary --set Stats.MaxStackSize=250 --container classic` → 2 changes, item and DataTable roundtrip OK, classic pak (4 entries), **repak 0.2.3 cross-check OK** (`mount point ../../../`, `list` contains all 4 files), originals unchanged.
- `items build <fixture> --item Utility_LaunchPad_Default --set Weapon.Rarity=Legendary --container iostore` → **retoc 0.1.5 `to-zen --version UE4_26` exit 0**, `.utoc/.ucas/.pak` written, `retoc info` (2 chunks, 1 package) and `retoc list` OK; warning: loading in real 14.60 untested.
- `items build <fixture> --item WID_Assault_Auto_Athena_R_Ore_T03 --set Weapon.Rarity=Epic --set Stats.DmgPB=35 --name AssaultRifle_GameplayMod --container iostore --paks <demo-folder>` → 2 verified changes (Rarity + DmgPB), retoc `to-zen`/`info`/`list` exit 0, **3 files deployed into demo paks folder** (`.pak`, `.utoc`, `.ucas`), existing file not overwritten, originals unchanged. This IoStore run is documented here; the rendered preview (`04-build-deploy*.png`) instead shows the classic run `AssaultRifle_Premium` (`--container classic`, 1 deployed `.pak`, 3,559 bytes).
- `items viewport … --item AthenaPickaxe_Default` → model/icon/card data resolved.
- `items properties AthenaPickaxe_Default.uasset` → DataTableRowHandle, enum, text, name, int, bool, float readable.
- `items export-json …` → JSON (13,027 bytes), `items import-json` with changed DisplayName → `Delta Crate`, split files, readback ok.
- `items build … --item AthenaItem_Default --item-json …` → diff, staging, roundtrip, classic pak (2 entries), exit 0.
- `items build … --item AthenaPickaxe_Default --set Stats.MaxStackSize=4 --set Rarity=Legendary` → 2 changes, roundtrip item + DataTable, 4 pak entries, pak verification ok.
- `weapons scan <weapon-folder>` → still 2 weapons, 2 with DataTable row.
- `items retoc-info …` without retoc on `PATH` → exit 2 with download hint (test).

---

## 6.1 UAsset Workbench, tutorial docs and number system (2026-12-16)

### UAsset Workbench – UAssetGUI functions in OFMT

- **Backend:** `Ofmt.Weapons.Services.UAssetWorkbench` opens `.uasset`/`.uexp` (single + split), reads the header including custom versions, name map, imports, exports and builds a recursive property tree with stable edit paths (`Data[i]`, `Rows[i]`, `Fields[j]`, `Elements[j]`, `Entries[j]/Key|Value`). Editable are Float, Double, Int8/16/32/64, UInt16/32/64, Bool, Byte, Enum, Name, String, Text (None/Base), Object/SoftObject reference, GameplayTagContainer, Structs, Arrays, Sets and Maps – including nested; also SoftObjectPath (including old format), FieldPath, Delegate, MulticastDelegate, RawStruct (hex), AssetObject (path text), StringTableEntry text and SoftObject (including `SoftObjectPathList` in place). Adding: 27 property kinds, struct fields, array/set elements, map entries, DataTable rows (empty or as a copy of the selected row). `DuplicateNode` (deep clone), `DeleteNode`, filter over name/type/value/path, `HIDE READ-ONLY`, undo/redo (20 steps), replace all references (`FName`), map struct type overrides (`MapPropertyName=KeyStruct:ValueStruct`, global/per CLI), clipboard between assets (JSON), `.usmap` patcher with read-back and `.bak`/`.bak.N`, container tree. Engine selection Auto/UE 4.23–4.27/UE 5.0–5.7 (`UAssetEngineVersions`), optional `.usmap` mappings.
- **Files:** `GetJson`, `ExportJson` (source protection), `SaveBinary` (single/split, read-back verification, source protection for loaded source and companion files `.uexp/.ubulb/.uptnl/.json`), static `ImportJson` (read-back, overwrite flag). `SaveBinary` and `ImportJson` first write to a temporary staging directory, verify there by read-back and only then replace the target copies; if writing fails, an existing output remains unchanged.
- **Numeric handling central:** `UAssetWorkbench.IsNumericKind` classifies property kinds for tree and dialogs; object package indices are numbers (`IsNumeric=true`), read-only types stay gray.
- **Read-only (deliberate, stays with UAssetGUI or JSON):** format/transform text histories (`FormatText` etc.), StringTableEntry text is editable; unknown/raw property types and raw exports remain readable. `RawStruct` is editable as hex, but with a known struct type and wrong byte length UAssetAPI may lose subsequent properties. `SoftObjectPathList` is saved only in UE5 packages.
- **Deliberately not adopted:** `Execute script...`/`Edit script...` (C# scripts, no Roslyn, security), UAssetGUI CLI as a replacement for own scripts, and the UAssetGUI config folder (own settings model). `Recalculate Nodes` is omitted (the tree is rebuilt after every change). Container tree = UAsset package view (`CONTAINER` tab), not `.pak`/IoStore. Details and honest matrix: `docs/TUTORIAL_UASSETGUI_WORKFLOW.md` and `docs/UASSET_WORKBENCH_FEATURES.md`.
- **CLI (`asset|assets|uasset`):** `help`, `header <file>`, `tree <file>`, `types`, `engines`, `set`, `add-property`, `add-field`, `add-element`, `add-map-entry`, `add-row`, `duplicate`, `delete`, `replace-references`, `copy-node`, `paste-node`, `patch-usmap`, `usmap-info`, `export-json`, `import-json`; read commands accept `--engine`/`--mappings <file.usmap>`/`--map-overrides`/`--hide-readonly`, all mutations need `--out` (the source is never overwritten). Plus `selftest [--json <report>] [--keep]` and `scripts\windows-smoke.ps1`/`.cmd`. There is no separate `open` or `save` command: opening/reading runs through `header`/`tree`/`export-json`, saving through the mutating commands or `import-json`. Smoke test on `/tmp/ofmt-fixture-v2/.../EID_Dance_Default.uasset`: header/tree/set/JSON export/import/source protection successful, SHA-256 of the source unchanged.
- **App (WinUI):** top bar toggle `UASSET`, workspace `UAssetOverlay` with three columns (source/engine/mappings/file actions/type help · tabs `PROPERTIES`/`JSON`/`HEADER`/`NAMES`/`IMPORTS`/`EXPORTS`/`CONTAINER` with filter, expand/collapse/refresh, `UNDO`/`REDO`, `COPY ENTRY`/`PASTE ENTRY`, `HIDE READ-ONLY`, `+ PROPERTY`, `+ ROW`, `+ COLUMN`; settings card `UASSET WORKBENCH` · `SELECTED ROW` editor with `APPLY VALUE`, `ADD CHILD`, `DUPLICATE`, `DELETE`, last operation, activity log); own status bar `UAssetStatusBar`. Add dialogs for property, struct field, array/set element, map entry and DataTable row with type hints, number field switching and `NumberText` preview; delete confirmation with highlighted path/value information. Picker for `.uasset/.uexp`, `.usmap`, `.json` and Save As; dialogs for map overrides, replace all references and `.usmap` patch; `OPEN UASSETGUI` as fallback.
- **ViewModels/controls:** `UAssetWorkbenchViewModel`, `UAssetTreeRow`, `Controls/NumberText.cs`.

### Tutorial write-up

`docs/TUTORIAL_UASSETGUI_WORKFLOW.md` documents video metadata, the blocked transcript query (YouTube `LOGIN_REQUIRED`/bot check – no words invented), the verified links from the description (ByZNexus/Fortnite-Versions, dippyshere/fortnite-aes-archive, FModel, Discord; announced icon/model/sound/skin tutorials not available), the 11-step standard workflow separately marked as reconstructed (build → AES keys → FModel export → open UAssetGUI → verify → change WID → change DataTable → Save As → JSON optional → build/deploy pak → test in game) with tool/file/action/result and "OFMT can already do this / cannot do this yet" per step, plus the complete UAssetGUI feature matrix.

### Number system

- **Core:** `NumberHighlighter` (regex with lookbehind/lookahead; ignores versions, IDs, hashes, enum names) and `NumberDiff` (old before `→`, new after `→`, label numbers before the last `:` neutral; exact text concatenation).
- **Theme:** `NumberAccent` `#8AC7E8`, `NumberAccentSoft` `#0D161C`, `NumberAccentLine` `#3A6B85`, `NumberChanged` `#F2C879`, `NumberChangedOld` `#E58A8A`, `NumberReadOnly` `#8E8E94`; mirror in `StudioPalette.cs`; `NumberFieldStyle` (BasedOn `InputTextBoxStyle`, mono, SemiBold, right-aligned, clear border) and `Number*Brush` keys in `App.xaml`.
- **App:** `NumberText` control (`Editable`/`ReadOnly`/`Plain`/`Diff`/`Json`/`Error`) in Item Studio property grid, diff, UAsset tree, JSON, header/names/imports/exports, status lines and dialog previews; `Error` uses the danger brush for error status; Item Studio input automatically switches between text and number field (`EditValueIsNumeric`, `EditNumberValueBox`); workbench uses `AssetNumberValueBox`; add dialogs use `AssetDialogNumberBox` depending on kind/type.
- **Viewport:** `numberPattern` + `appendNumberText(...)` place numbers in stats, subtitles and descriptions as `<span class="num">`; CSS `--number-accent`, `.num` (mono, 700, tabular digits), `.item-stat-value` right-aligned; `value.classList.add('long')` remains.

## 6.2 Descriptions, DataTable creation, UI settings and questions (2026-12-16)

### Descriptions

- **Central:** `src/Ofmt.Weapons/Services/StudioDescriptions.cs` with `PropertyDescription`, `TypeDescription`, `ConceptDescription`, `HeaderDescription`, `DatatableFieldDescription` and the name lists; unknown names return `""` (no filler text). Covered are, among others, DataTable, Row, Column, RowName, Item-Link (`DataTableRowHandle`), Package, Import, Export, NameMap, Header, Custom Versions, Staging as well as item/weapon/DataTable properties (e.g. `DmgPB`: damage per pellet at close range, higher = faster kill; `RowName`, `RowStruct`, `WeaponStatHandle`, `ItemData`).
- **Models:** `WeaponProperty.Description` and `WeaponPropertyCatalog.DescriptionFor` use the central source; `UAssetHeaderField.Description` is filled while reading (custom version counters with a concrete explanation).
- **UI:** property tooltips + edit hint in Item Studio (`WeaponPropertyRow.TooltipText`, `EditPropertyHint`), info row in the item header about DataTable origin and damage (`SelectedHelpText`), `SelectedHint` in the workbench (property/type description), DataTable help row (`TableHelpText` with row/column count and field names), type help text below the kind selector in every add dialog, tooltips on `+ ROW`, `+ COLUMN`, `NEW DATATABLE`, `LINK DATATABLE ROW`, `SETTINGS` and `AUTO-ROTATE`. Obvious actions deliberately remain without text.
- **CLI:** `asset types` also prints the description of each addable kind.

### Creating, extending and linking DataTables

- **Backend (`UAssetWorkbench`):** `CreateDataTable(outputAssetPath, tableName?, rowStructName="FortItemRow", firstRowName?, splitExports=true, overwrite=false)` creates a new UE 4.26 DataTable asset (imports, `DataTableExport`, `RowStruct`, optionally a first empty row) via staging + read-back + commit; `AddTableColumn(exportIndex, name, kind, value?, structType?)` appends a column atomically to all rows (at least one row required, duplicate check); `LinkDataTableRow(exportIndex, tablePath, rowName, handleName?, packagePath?)` checks the row in the target table, updates/creates a `DataTableRowHandle` (`DataTable` + `RowName`) and adjusts the DataTable/package import (default package: folder of the existing import or `/Game/Athena/Items/<Table>`).
- **App:** `NEW DATATABLE (.UASSET)` in the UAsset workspace (dialog + save picker, opens the new file), `+ COLUMN` next to `+ ROW` for DataTable exports, `LINK DATATABLE ROW` in the `SELECTED ROW` area (existing/new handle, DataTable picker, RowName, optional package path), DataTable help row above the tree.
- **CLI:** `asset create-table`, `asset add-column`, `asset link-table` (including `--new-handle`; help and `asset types` updated).
- **Tests:** `CreateDataTable_AddsRowsAndColumns_AndRoundTripsThroughBinarySave`, `LinkDataTableRow_UpdatesExistingHandleAndCanCreateANewHandle` (roundtrip, duplicates, empty table, new handle, row validation, source protection).

### UI settings (interface only)

- **Model:** `UiSettings` in `AppSettings.cs` with `Theme` (fixed `Black`), `AccentColor` (Neutral/Ice/Gold/Mint/Rose), `FontSize` (Compact/Normal/Large, 0.9/1.0/1.15), `Density` (Compact/Normal/Comfortable, 0.82/1.0/1.16), `NumberHighlight`, `NumberColor` (Ice/Gold/Mint/Rose/White), `ViewportGrid`, `ViewportLighting` (Studio/Soft/Contrast), `ViewportAutoRotate`, `SidebarWidth` (220–360, default 264), `DefaultWorkspace`, `RememberLastWorkspace`, `LastWorkspace`; `Normalize()` clamps/replaces invalid values; `Load(path?)`/`Save(path?)` with atomic temp save; broken JSON falls back to defaults. Until round 6, paths were outside this form and are now in the same global `settings.json` and in the settings workspace (card `PATHS & TOOLS`).
- **App:** `SettingsOverlay` + top bar toggle `SETTINGS` (since round 6 mode `SETTINGS` with card `PATHS & TOOLS`; `CLOSE` asks when there are unsaved changes), `UiSettingsViewModel` (draft, labels, hints, `SAVE SETTINGS`, `RESET DEFAULTS`, status, path display), `UiAppearance` (accent colors via shared brushes, font/density scaling including fixed sizes with base value cache, `LayoutUpdated` re-scaling of new elements, number options), startup workspace (`RememberLastWorkspace ? LastWorkspace : DefaultWorkspace`; `--asset`/smoke take priority), `LastWorkspace` is always saved on workspace change since round 6, viewport options for both viewports (`SetGridAsync`, `SetLightingProfileAsync`, `SetAutoRotateAsync`), `ItemRotateToggle` in the item viewport bar, sidebar width via `BrowserSidebarColumn`.
- **Viewport/JS:** `setNumberOptions({highlight,color})`, `setLightingProfile(name)` (Studio/Soft/Contrast), `highlightNumbers` in `appendNumberText`; `ViewportHost.SetNumberOptionsAsync`/`SetLightingProfileAsync`.
- **Tests:** `UiSettingsTests` (5), `StudioDescriptionsTests` (5), extension of `ThemeAndWorkflowTests` (wiring settings/DataTable/descriptions/CLI), `UAssetWorkbenchTests` (2 new).

### Docs and previews

- `docs/DESIGN_SYSTEM.md`: sections 11 (description system), 12 (UI settings), 13 (DataTable workflow), 14 (maintenance/verification), number system expanded with configurability.
- `docs/TUTORIAL_UASSETGUI_WORKFLOW.md`: matrix expanded with `+ COLUMN`/`NEW DATATABLE`/`LINK DATATABLE ROW` and CLI, new section 2.4 (DataTable workflow + limits), number/limit sections updated.
- `docs/screenshots/`: all 12 images re-rendered (still labeled "RENDERED PREVIEW · NOT THE REAL APP"), new `07-ui-settings.png` and `08-datatable-workflow.png`; `README.md` updated.

---

## 6.3 Round 6: 13 answers, Unreal cooking, path settings, complete guide (2026-12-16)

### Answers to the 13 questions

1. **Descriptions from real assets:** `StudioDescriptionExtractor` reads real 14.60 assets (including linked DataTables) and writes `descriptions.json` (`Description`/`ShortDescription` per item, all field names). `StudioDescriptions` loads overrides from `%LOCALAPPDATA%\OFMT\descriptions.json` (or `OFMT_DESCRIPTIONS`) and uses them before the curated English texts; `RegisterItemDescription` takes over scan texts. Cooked assets contain no editor tooltips; field explanations remain fallback. CLI: `items descriptions <assetOrFolder> [--out …] [--install]`.
2. **Package path of new tables:** `/Game/Athena/Items/<Table>` (default in `ItemDataTableService`, dialog suggestion and CLI).
3. **No cooking/package for new tables:** `.uasset`/`.uexp` is enough; dialogs, messages and docs state this explicitly.
4. **DataTables directly in Item Studio:** `NEW DATATABLE` and `LINK DATATABLE ROW` in Item Studio, plus still in workbench and CLI (`items create-table`, `items link-table`, `asset create-table`).
5. **Standard schema:** `AthenaRangedWeapons` and seasonal `*RangedWeapons` use the full `FortRangedWeaponStats` schema with 164 columns, `AthenaMeleeWeapons` the `FortMeleeWeaponStats` schema with 78 columns; generic weapon tables (`<ItemId>_Stats`) the compact 13-column starter set, other items `FortItemRow` with 5 columns (`DataTableSchemas`). The table name takes priority and provides the canonical row struct; prefilled in workbench and Item Studio dialogs, can be disabled with `--no-schema`.
6. **Number color and diff colors:** number color applies to normal numbers; diff colors stay semantic (old red, new gold), explained in `NumberHint` and docs.
7. **Descriptions English only:** all curated texts and messages of the description helpers are English; no German.
8. **Fixed widths/heights scale:** `UiAppearance` scales `Width`/`Height`/`Min*`/`Max*` and absolute grid columns/rows with `SizeScale = Math.Max(FontScale, DensityScale)`; `BrowserSidebarColumn` stays excluded.
9. **Viewport switches write settings back:** grid/auto-rotate toggles of both viewports save `_settings.Ui.ViewportGrid`/`ViewportAutoRotate` globally, update the settings draft and both viewports.
10. **CLOSE asks:** with unsaved UI or path changes, a dialog with `DISCARD CHANGES` / `KEEP EDITING` appears (also when turning off the `SETTINGS` toggle).
11. **UI stays:** no further themes, only the existing black design.
12. **Settings global:** UI and all paths in `%LOCALAPPDATA%\OFMT\settings.json`.
13. **Always save LastWorkspace:** `RecordWorkspace` persists `LastWorkspace` even when remembering is off; `RememberLastWorkspace` only decides whether it is used at startup.

### Unreal cooking like UFMT

- **Reference:** UFMT (https://github.com/zyron999/Ultimate-Fortnite-Modding-Tool, MIT, Copyright (c) 2026 notzyron) starts `UnrealEditor-Cmd.exe` with `"<uproject>" -run=Cook -TargetPlatform=WindowsNoEditor -unversioned -iterate -NullRHI -NoWindow -Silent`. OFMT uses the same command line; `src/Ofmt.Weapons/Services/UnrealCookService.cs` is its own implementation. The unchanged UFMT legacy source tree is under `UFMT/` (not part of `OFMT.slnx` and not in the OFMT build); note in `docs/THIRD_PARTY_NOTICES.md`.
- **Service:** `UnrealCookService` checks editor/project/content, starts the process via `IUnrealCookProcessRunner` (default: `UnrealCookProcessRunner` with output streaming, timeout, cancellation, log), stages `<Project>/Saved/Cooked/WindowsNoEditor/<Project>/Content` to `<Staging>/FortniteGame/Content`, packs classic (`PakPackService`, optionally repak) or IoStore (`IoStorePackService`, retoc), writes `manifest.json` and `cook.log`, optionally deploys via `WeaponDeploymentService` into the paks folder. Error messages name the field under `Settings → PATHS & TOOLS`.
- **App:** card `COOK ASSETS (UNREAL ENGINE)` in Item Studio with `COOK & PACKAGE`, `COOK, PACK & DEPLOY`, progress, result, log path and error hint.
- **CLI:** `items cook [--project …] [--editor …] [--staging …] [--name …] [--container classic|iostore] [--paks …] [--deploy] [--timeout …] [--json …] [--dry-run] [--no-iterate] [--platform …]`.
- **Limit:** OFMT does not import assets into Unreal; the project must already have models/sounds/textures in `Content`. Real UE cook and loading in Fortnite 14.60 are untested; tested are the command line, error cases and the complete staging/pak/deploy flow with an injectable fake runner.

### Path settings

- **13 fields in `AppSettings`:** `UnrealEditorPath`, `UnrealProjectPath`, `GameBuildPath`, `PaksFolder`, `ExportRoot`, `CookStagingRoot`, `WorkspaceRoot`, `UAssetGuiPath`, `FModelPath`, `BlenderPath`, `RetocPath`, `RepakPath`, `MappingsPath`; `NormalizePaths()` trims quotes/spaces, empty values become `null` (auto-detection).
- **App:** `PathSettingsViewModel` with `PathFieldViewModel` (label, hint, value, existence status, `BROWSE…` file/folder picker, `DETECT TOOLS`, `CLEAR ALL`, `SAVE SETTINGS` blocks non-existent non-empty paths, `HasUnsavedChanges`). Card `PATHS & TOOLS` in the settings workspace.
- **Use:** CLI (`ItemCommands`, `WeaponCommands`, `AssetCommands`), Item Studio (`WeaponModdingViewModel`), workbench (`MappingsPath`), Asset Library (`ExportRoot`), cook service, pak/retoc tools use the saved paths; auto-detection remains a suggestion.

### Docs and previews

- New: `docs/COMPLETE_GUIDE.md` (complete guide from zero, English, with honest limits).
- Updated: `docs/DESIGN_SYSTEM.md`, `docs/PHASE5_ITEM_STUDIO.md`, `docs/TUTORIAL_UASSETGUI_WORKFLOW.md`, `docs/THIRD_PARTY_NOTICES.md`, `docs/screenshots/README.md`.
- Previews: 14 images re-rendered, new `09-paths-settings.png` and `10-cook-datatable.png` (still labeled as rendered preview; on 2026-12-17 all 16 PNGs were regenerated with OFMT branding).

---

## 7. Limits and what is untested

1. **No 14.60 build:** real 14.60 item assets (pickaxe/glider/backpack/dance/emote/CID/DataTables) were not read, written or loaded in the game. All statements about 14.60 compatibility are based on the UE 4.26 format and fixtures.
2. **Tools:** UAssetGUI, FModel and Blender are not present in this Linux environment; installed on the user's PC according to the answer, their launch/FBX export is not tested here. **retoc 0.1.5 and repak 0.2.3** exist only temporarily as Linux binaries under `/tmp/tools` (not in the repo, not on the user's PC); fixture builds (`classic` with repak verify, `iostore` with retoc) and deployment into a demo folder are tested with them, not loading in Fortnite 14.60. Windows detection for `.exe` is tested with test files.
3. **WinUI not built/run:** `XamlCompiler.exe`/MakePri cannot run on Linux. C# compilation with stubs, XML validation and manual XAML review were done; x:Bind types (including new path/cook/DataTable controls) compiled in the stub project but were not checked with the real XAML compiler. Real file pickers, ContentDialog confirmation and the visual layout of fixed-size scaling are untested. Unreal Editor and Fortnite 14.60 are not available here; the real cook run and real client test are untested. XAML compiler diagnostics (including `FocusFilter`/`FocusOptions`), WebView2 with two instances, layout and interaction must be checked on Windows.
4. **Viewport visually checked only as rendered preview:** PBR environment, shadows, material upgrade, compact game card (305 px), rarity color, icon, ammo type, description and stats were rendered and viewed with the real `Viewport/` code in Chromium (software WebGL) and the synthetic fixture model. That is **not** the WinUI app/WebView2 and not a real 14.60 model; real textures, WebView2 behavior and interaction in the Windows studio remain untested.
4a. **Screenshots:** all PNGs in `docs/screenshots/` are explicitly labeled rendered previews with fixture/example data (including `/tmp` paths), not real app captures.
5. **Importing single items:** on single import via `AssetImportService`, the DataTable in the same folder is not linked (metadata warns accordingly); the Item Studio scan of the folder resolves DataTable and row. An `items scan` on a single file searches for the DataTable only nearby (asset folder, `DataTables`/`Tables`/`Weapons`/`Athena/Items`, up to four parent folders); if it is farther away, scan the folder/build.
6. **Directly editable:** the Item Studio property grid edits Float/Int/Bool/Enum; the UAsset Workbench additionally edits structs, arrays, sets, maps, texts, names, enums, byte and references directly in the tree. Read-only there remain RawStruct, SoftObjectPath, FieldPath, Delegate/MulticastDelegate, StringTableEntry/Format text, unknown/raw types and raw exports (for those use UAssetGUI or JSON import/export). The workbench opens only `.uasset`/`.uexp` and rejects `.umap` with a clear message. JSON import replaces the whole asset (no merge).
7. **DataTable format:** DataTable rows are expected as struct properties; unknown structures are read as far as UAssetAPI represents them, but not validated field by field.
7a. **Blender:** the existing adapter is used for model analysis and FBX export; there is no import of a changed model back into an item `.uasset`.
8. **Replacing copies only the item asset:** dependencies (meshes, materials, additional tables) are not packed; a DataTable/row handle must exist in the target build. A class change may be unusable in game.
9. **FModel usage:** OFMT launches FModel but passes no folder argument (official FModel CLI behavior). Selecting the paks/build folder, exporting and scanning the export folder remains a manual step in FModel/OFMT. FModel is not remote-controlled.
10. **No batch edit, no undo:** one build processes one target item; backups are in the workspace, restoring is manual.
11. **IoStore/retoc:** depends on the installed retoc version (`UE4_26`); executed in this environment with retoc 0.1.5 on fixtures and checked with `info`/`list`, but not loaded in a real 14.60 client.
12. **Cosmetics:** cosmetics are hidden by default (focus "Weapons & gameplay") but remain readable via "Cosmetics (readable)"/"All items"; replacement candidates are limited to the same focus. Development focuses on gameplay items.
13. **DataTable description for weapons:** the game card reads `Description` from the asset property or the DataTable row. With pure weapon fixtures/exports without a description field, the description stays empty (no placeholder text).
14. **Real 14.60 field names of the game card:** the card reads `Description` and `AmmoType`/`AmmoData`/`Ammo`/`AmmoName`/`AmmoClass` as well as `MaxStackSize`, `UseDuration`, `bIsConsumable`, `Category` from the asset property or DataTable row. The fixtures use exactly these names. Whether a real 14.60 export stores description/ammo type in other properties or localized text is untested without a real export; in that case the field stays honestly empty and the mapping must be completed using a real 14.60 item.

15. **New DataTables in the real game:** creation, columns, rows and linking are tested on fixtures including read-back. Whether the 14.60 client accepts newly created tables/rows without further cooking/asset registry entry has not been verified against the game. `CreateDataTable` creates an empty row (columns afterwards via `+ COLUMN`); `LinkDataTableRow` changes only the item asset and requires an existing table with a matching row.
16. **UI settings in the real app:** saving/loading, normalization, scaling logic and viewport calls are tested via tests/stub; the actual layout behavior (font/density scaling, accent colors, viewport lighting, sidebar width) could not be visually checked without Windows/WinUI. Scaling covers text sizes, margins, paddings and stack/grid spacing, not fixed widths/heights (e.g. viewport height 360 or grid tiles).

---

## 8. What the user needs to provide next

For the real 14.60 test, the following is needed from the **user's own local build**:

1. **14.60 build path:** place your own 14.60 build from **llamaqwerty's Archive** (otherwise **Fortnite Modding Hub**) on the PC and name the path to the build or paks folder, e.g. `...\FortniteGame\Content\Paks`, so `items inspect` can determine classic vs. IoStore and the version hints. The download itself remains with the user (no build in the repo, no Epic downloads by OFMT).
2. **Exported original items – weapons & gameplay items first** in one folder (structure does not matter, names should be preserved), each `.uasset` + `.uexp` for split exports:
   - at least one weapon `WID_*.uasset` + the linked stat DataTable (e.g. `AthenaRangedWeapons.uasset`),
   - ammo, consumables, traps and utility (e.g. `FortAmmoItemDefinition`, `FortConsumableItemDefinition`, `FortTrapItemDefinition`, `FortUtilityItemDefinition`) with their DataTables/rows (e.g. `AthenaItems.uasset`, ammo/consumable tables) including `Description`, `MaxStackSize`, `UseDuration`, `bIsConsumable`, `Category`,
   - a generic `ItemDefinition` for cross-checking,
   - optionally cosmetics (pickaxe, glider, backpack, dance, emote, `CID_*`) for readability checking only; no further expansion.
3. **Previews:** `.obj/.fbx/.glb/.gltf` + textures and PNG icons exported from FModel/Blender; either `<stem>.obj/.png` next to the asset, in `Previews/`/`Models/`/`Icons/` or via `<stem>.preview.json` (`{"model":"…","icon":"…"}`). Without a model, the viewport shows the honest no-model state and the card stays visible.
4. **Optional:** copies edited in UAssetGUI (`.uasset` + `.uexp`, not originals), your own `.uasset`/JSON files for testing mode A/D.
5. **Paks target folder** for a deployment test (OFMT does not overwrite anything) and feedback on which container (classic `.pak` or IoStore `.utoc/.ucas`) the 14.60 client loads.
6. **Check tools on the PC:** `items tools` or `DETECT`; put UAssetGUI, FModel, repak, retoc and Blender on `PATH` or set them via `OFMT_*`. If `retoc` is missing, get the official release from `https://github.com/trumank/retoc/releases` (likewise `repak`: `https://github.com/trumank/repak/releases`). No login/admin is needed for local tools; point FModel at your own paks/build folder once and export the assets.
7. **Windows test of the app:** open Item Studio, scan a folder (default focus "Weapons & gameplay"), check weapon/gameplay item in the 3D viewport with game card (icon, rarity, ammo type, description, stats), change properties, review the diff, test Build + Deploy and load the result in the 14.60 test build. Also check the new black design (font sizes, contrast, expanders, viewport control bar at top left, 1520×980 window) and compare the screenshots against the rendered preview; the real app could not be started here.

---

## 9. Files (Phase 5)

| Area | Files |
|---|---|
| Item model | `src/Ofmt.Weapons/Models/ItemModels.cs` (`ItemKind`, `ItemKindLabels`, `ItemScanOptions/Progress`, `ItemInventoryFilter`, `ItemCardStat`, `ItemViewportPayload`), `WeaponModels.cs` (extended `WeaponRecord`, `WeaponFolderScanResult.Items`) |
| Core services | `Services/ItemClassifier.cs`, `ItemInventory.cs` (filter/summary/ViewportPayloadBuilder), `WeaponAssetReader.cs` (parallel scan, cache, previews, generic DataTable handles), `UAssetSession.cs` (`OpenItem`), `WeaponModBuilder.cs`/`WeaponEditedAssetInspector.cs` (item wording, unsupported rejection) |
| Tools | `Services/StudioTools.cs` (`StudioToolDetector`, `StudioToolLauncher` including UAssetGUI/FModel), `PakToolService.cs`, `RetocToolService.cs`, `ItemJsonService.cs` (JSON + property tree entry), `ItemPropertyTree.cs` |
| Catalog/import | `src/Ofmt.Core/Models/AssetModels.cs` (`AssetKind.Item`, item metadata), `src/Ofmt.Assets/AssetPathGuard.cs`, `AssetImportService.cs`, `AssetCatalog.cs`, `Ofmt.Assets.csproj` (reference to Weapons) |
| CLI | `src/Ofmt.Cli/ItemCommands.cs`, `WeaponCommands.cs` (`--item`, `--replace-item`, `--item-json`), `Program.cs` (`items`/`item`) |
| Fixtures | `tools/Ofmt.WeaponFixtureGenerator/ItemFixtureSet.cs` (including `--gameplay-extras`, rifle description, synthetic rifle OBJ), `Program.cs` |
| Tests | `tests/Ofmt.Tests/ItemStudioTests.cs` (23 tests), `ThemeAndWorkflowTests.cs` (15 tests: theme resources including tertiary contrast, no color literals, 1:1 comparison `StudioPalette.cs` ↔ `App.xaml`, viewport neutrality/control bar/long stats, number system wiring, use-case controls/empty states, `ItemWorkflowAdvisor`, `ItemBuildActions` state machine, primary build/deploy button, ViewModel wiring, hash shortening in diff details), `UAssetWorkbenchTests.cs` (13 tests: numbers/diff/engine/workbench/DataTable/read-only/staging/JSON/source protection), `BrandingAndMigrationTests.cs` (8 tests: OFMT branding, settings/tools migration from `OnyxStudio` and `S9Studio`, env fallback, sidecar compatibility) |
| UAsset Workbench (2026-12-16) | `src/Ofmt.Core/Text/NumberHighlighter.cs`, `NumberDiff.cs`, `src/Ofmt.Weapons/Models/UAssetWorkbenchModels.cs`, `Services/UAssetEngineVersions.cs`, `Services/UAssetWorkbench.cs`, `src/Ofmt.Cli/AssetCommands.cs`, `src/Ofmt.App/Controls/NumberText.cs`, `ViewModels/UAssetTreeRow.cs`, `ViewModels/UAssetWorkbenchViewModel.cs`, `MainWindow.xaml` (`UAssetOverlay`, `UAssetStatusBar`, `AssetToggle`, `NumberFieldStyle` usage), `MainWindow.xaml.cs` (workspace switching, pickers, dialogs, handlers), tests `tests/Ofmt.Tests/UAssetWorkbenchTests.cs` |
| Design/workflows (2026-12-16) | `App.xaml` (palette, brushes, typography, radii, WinUI accent/control overrides, templates, ContentDialog style), `Theme/StudioPalette.cs`, `Services/ItemWorkflowAdvisor.cs` (`src/Ofmt.Weapons`: `ItemWorkflowAdvisor` + `ItemBuildActions.Resolve`), `WeaponModdingViewModel.cs` (empty states, Next Step, property prefill + auto mode B, `InvalidateBuildResult`, build/deploy state, success status, `RunPrimaryActionAsync`), `WeaponModBuilder`/`WeaponModels.cs` (`WeaponChange.DetailLine` shortens long hashes) |
| WinUI | `MainWindow.xaml` (top bar with Library/Item Studio switch, three columns, expanders, empty states, separate status bars, viewport control bar at top left, focus selector `FocusFilter`, viewport height 360), `MainWindow.xaml.cs` (window size 1520×980, title bar colors from palette, workspace switching), `ViewModels/WeaponModdingViewModel.cs`, `WeaponItemRow.cs`, `WeaponPropertyRow.cs`, `StudioToolRow.cs`, `AssetTile.cs`/`AssetBrowserViewModel.cs`, `Services/ViewportHost.cs` (`LoadItemAsync` including Description/AmmoType/RarityColor/Focus), `Viewport/index.html`, `viewport.js` (long stat values as `long`), `styles.css` (black glass, neutral lights, game card with rarity accent only on the card, `.item-stat-value.long`, `prefers-reduced-motion`) |
| Descriptions (2026-12-16) | `src/Ofmt.Weapons/Services/StudioDescriptions.cs`, `WeaponPropertyCatalog.cs` (`KnownRawNames`, `DescriptionFor`), `Models/WeaponModels.cs` (`WeaponProperty.Description`), `Models/UAssetWorkbenchModels.cs` (`UAssetHeaderField.Description`), `ViewModels/WeaponPropertyRow.cs` (`TooltipText`), `ViewModels/WeaponModdingViewModel.cs` (`EditPropertyHint`, `SelectedHelpText`), `ViewModels/UAssetWorkbenchViewModel.cs` (`SelectedHint`, `TableHelpText`), `MainWindow.xaml.cs` (dialog hints), `AssetCommands.cs` (`asset types`) |
| DataTable creation (2026-12-16) | `Services/UAssetWorkbench.cs` (`CreateDataTable`, `AddTableColumn`, `LinkDataTableRow`), `ViewModels/UAssetWorkbenchViewModel.cs` (`AddTableColumn`, `LinkDataTableRow`, `CreateDataTableAsync`, `GetTableRowHandleNames`), `MainWindow.xaml`/`.xaml.cs` (`NEW DATATABLE`, `+ COLUMN`, `LINK DATATABLE ROW`, dialogs), `AssetCommands.cs` (`create-table`, `add-column`, `link-table`), tests `UAssetWorkbenchTests.cs` |
| UI settings (2026-12-16) | `src/Ofmt.Infrastructure/Settings/AppSettings.cs` (`UiSettings`, `Normalize`, `Clone`, `Load/Save(path?)`), `App/ViewModels/UiSettingsViewModel.cs`, `App/Theme/UiAppearance.cs`, `App/Theme/StudioPalette.cs` (mutable number accent), `App/Controls/NumberText.cs` (`ApplyDisplayOptions`, `HighlightNumbersEnabled`, `FontScale`), `App/Viewport/viewport.js` (`setNumberOptions`, `setLightingProfile`), `App/Services/ViewportHost.cs`, `MainWindow.xaml`/`.xaml.cs` (`SettingsOverlay`, `SettingsToggle`, `ItemRotateToggle`, startup workspace, `LastWorkspace`), tests `UiSettingsTests.cs`, `ThemeAndWorkflowTests.cs` |
| Docs/screenshots | `docs/PHASE5_ITEM_STUDIO.md` (this file), `docs/DESIGN_SYSTEM.md` (colors, typography, components, layout, workflows a–h, empty states, number system, description system, UI settings, DataTable workflow), `docs/TUTORIAL_UASSETGUI_WORKFLOW.md` (tutorial analysis + UAssetGUI feature matrix + DataTable workflow), `docs/screenshots/README.md`, `docs/screenshots/00-asset-library.png`, `01-inventory.png`, `02-viewport-item-card.png`, `03-properties.png`, `03b-properties-detail.png`, `04-build-deploy.png`, `04b-build-deploy-detail.png`, `05-replace.png`, `06-uasset-workbench.png`, `06b-uasset-workbench-json.png`, `07-ui-settings.png`, `08-datatable-workflow.png` (rendered preview, not real app) |
