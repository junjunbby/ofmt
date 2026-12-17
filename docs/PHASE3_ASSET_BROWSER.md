# OFMT – Phase 3: Professional Asset Browser

> **Note (repo hygiene):** `artifacts/` is a local working and evidence folder and is not tracked in the Git repository (see `.gitignore`). The files mentioned below are recreated locally by the described runs; the two FBX fixtures needed for tests live under `assets/test/fbx/`.

**Version:** 0.3.0  
**Date:** 2026-12-12  
**Status:** Asset Browser implemented, built and verified with unit, integration and UI tests.  
**Basis:** Phase 1, Phase 2 and Phase 2.1; own test assets under `assets/test`; no Fortnite content.  
**Important:** UE 4.23 is still not installed. No engine import was executed or simulated.

---

## 0. Summary

Phase 3 extends OFMT with a local Asset Browser for static meshes and textures. The browser manages local files in a SQLite database, generates uniform preview images, searches and filters the collection, and displays models in the existing Three.js viewport.

Demonstrated:

| Check | Result |
|---|---|
| Solution build | 0 warnings, 0 errors |
| Unit/integration tests | **54 of 54 passed**, 0 failed, 1 s |
| Existing Phase 2.1 tests | 35 of 35 still pass |
| Native Windows file dialog | Opened, 2 files selected, imported, re-imported and detected as duplicate |
| UI search/filter/sort | Successful |
| Favorites and favorites view | Successful; removing the favorite empties the view |
| Project management | Project folder chosen, project opened, asset assigned, project folder removed, project closed |
| Interactive 3D preview | OBJ, FBX, glTF and GLB opened and closed individually |
| Thumbnails | 11 of 11 assets in the smoke run |
| Database restart | Catalog unchanged after reopening |
| UE 4.23 | Not installed; no engine import |

No placeholders, simulated import results or protected Fortnite files were used.

---

## 1. New Features

### 1.1 UI

The Asset Browser replaces the previous prototype view. The window is split into three areas:

| Area | Content |
|---|---|
| Left | Project status, open/close project, add/remove asset folders, library (All, Project assets, Favorites, Recent imports), recent imports, folder tree, import history |
| Center | Asset tiles or list view, preview images, file name, type, format, size, sorting, "Load more", import progress and cancel |
| Right | Asset inspector with thumbnail, path, format, type, size, import date, status, project, SHA-256, mesh/texture data, materials, textures, source/license, warnings, errors, last export and activity log |
| Top | Search, type filter, format filter, sort, sort direction, grid/list toggle, import, folder import |

The design uses a dark color scheme with clear spacing, an accent color for actions and restrained animations. Asset tiles have a uniform frame, a fixed preview area and a type badge.

### 1.2 Import

Import supports:

- native Windows file dialog with multi-select,
- drag and drop of files and folders,
- folder import with recursive search,
- import progress per file and phase,
- canceling a running import,
- error display per file,
- import history in the database and in the left column.

Import works asynchronously. The UI remains usable during hashing, analysis and thumbnail generation. The import buttons are only active once the catalog is fully initialized. This prevents a click from running before the database schema is created.

Recursive folder discovery also runs via `Task.Run` and respects the cancellation token. A large folder therefore does not block the UI thread, and a cancel during discovery takes effect without waiting for the complete scan.

### 1.3 Catalog and Persistence

The catalog is stored in a local SQLite database. Each asset receives:

- unique ID,
- file name,
- original path,
- format,
- file size,
- SHA-256 hash,
- import date,
- asset type,
- metadata as JSON,
- thumbnail path,
- import status,
- project assignment,
- favorite flag,
- source and license,
- error text and modification date.

The database survives restarts. An already imported asset is detected via SHA-256 and size and is not indexed again. An additional unique index protects against duplicate content even with parallel calls.

### 1.4 Thumbnails

- Uniform size: **512 × 512 pixels**.
- Neutral background: **`#151A22`**.
- Mesh thumbnails are rendered through the existing Three.js viewport.
- Texture thumbnails are generated with Magick.NET and centered on the 512 area.
- The cache is content-addressed: the file name is the SHA-256 hash of the source asset.
- Thumbnails are written atomically (temporary file, then move).
- A missing or unloadable thumbnail is stored as a warning and does not prevent import.

### 1.5 3D Preview

The existing Three.js/WebView2 render path continues to be used. Supported:

- static meshes,
- materials,
- textures,
- rotation and zoom,
- grid,
- wireframe,
- bounding box,
- camera reset,
- automatic rotation.

Skeletal meshes, skinning and animations remain out of scope.

### 1.6 Search, Filter, Sort, Favorites

- Search by file name.
- Filter by asset type (mesh/texture).
- Filter by format (FBX, OBJ, GLTF, GLB, PNG, TGA, JPG).
- Sort by name, size and import date.
- Ascending and descending sort direction.
- Favorite flag and favorites view.
- "Recent imports" view.
- Paging with 120 entries per page and "Load more".

### 1.7 Project Management

- Open and close projects; the native Windows folder dialog is actually used.
- Add a project folder as an asset root and remove the selected folder again.
- Show project assets via `project_id`; the count is in the library.
- Imports with an open project are assigned to the project.
- "All assets" remains catalog-wide so unassigned assets stay visible and can be assigned to a project.
- Assign a selected asset to the open project.
- The last opened project is reopened on startup.
- The folder tree is loaded lazily; `FolderNode.ToString()` returns the folder name for UI Automation and accessibility.
- Protected Fortnite installation directories are not scanned automatically and are rejected on import.

### 1.8 Additional Management Functions

- Set/remove favorite.
- Show source file in Explorer.
- Remove asset from the catalog; the source file is retained.
- FBX export via the existing pipeline.
- Open export folder.
- Activity log and import errors per asset.

---

## 2. Architecture

### 2.1 Projects and Responsibilities

| Project | Purpose |
|---|---|
| `Ofmt.Core` | Domain models `AssetRecord`, `AssetKind`, `AssetStatus`, `AssetQuery`, `AssetPage`, `ProjectRecord`, `ProjectRoot`, `ImportRun`, `AssetMetadata`, import options and progress |
| `Ofmt.Assets` | SQLite catalog, import service, thumbnail cache, texture thumbnails, path and format guard |
| `Ofmt.Mesh` | Mesh import via the own OBJ parser and AssimpNetter for FBX/glTF/GLB |
| `Ofmt.Textures` | Texture checks and PNG export via Magick.NET |
| `Ofmt.App` | WinUI 3 UI, view model, native picker, drag and drop, viewport and inspector |
| `Ofmt.Tests` | Unit and integration tests for catalog, import, thumbnails, persistence and large collections |

New central types:

- `AssetCatalog`: schema, queries, favorites, projects, import runs.
- `AssetImportService`: hashing, duplicate detection, analysis, thumbnails, cancel.
- `ThumbnailStore`: content-addressed cache.
- `TextureThumbnailGenerator`: Magick 512 thumbnail.
- `AssetPathGuard`: supported extensions and Fortnite protection.
- `IMeshThumbnailRenderer`: contract between import service and viewport.
- `AssetBrowserViewModel`: UI state, filters, selection, import, export, log.
- `AssetTile`: display and inspector values for an asset.
- `FolderNode`: lazy folder tree.

### 2.2 Data Flow

```text
Native picker / drag and drop / folder
        |
        v
AssetImportService
  - validate path
  - compute SHA-256
  - check duplicate
  - analyze mesh or texture
  - generate thumbnail
        |
        +--> ThumbnailStore (SHA-256.png)
        |
        v
AssetCatalog (SQLite, WAL)
        |
        v
AssetBrowserViewModel
  - query, filter, sorting, paging
  - selection and inspector
  - preview via ViewportHost
```

### 2.3 Threading and State

- Database access and file work run asynchronously.
- Import runs in a cancellable task; the UI stays responsive.
- Progress is reported to the UI thread via `IProgress<AssetImportProgress>`.
- Mesh thumbnails are rendered via the WebView2 viewport; calls are serialized against parallel render jobs.
- `IsBusy` prevents parallel imports and disables import, project and assign actions.
- `IsInitialized`/`CanImport` prevent imports before the schema is created.
- Folder discovery runs in `Task.Run` and is stopped via the import cancellation token.
- The viewport is only used for previews and thumbnails after successful initialization.

---

## 3. Database Structure

The database uses SQLite in WAL mode. Each operation opens a short-lived connection; this keeps reads and writes possible even during an import.

### 3.1 Tables

#### `meta`

| Column | Type | Meaning |
|---|---|---|
| `key` | TEXT PK | Meta key |
| `value` | TEXT | Value; currently `schema_version = 1` |

#### `projects`

| Column | Type | Meaning |
|---|---|---|
| `id` | TEXT PK | Project ID |
| `name` | TEXT | Display name |
| `path` | TEXT | Project folder |
| `created_utc` | TEXT | Creation time |
| `last_opened_utc` | TEXT | Last opened |

Unique index: `ux_projects_path` on `path COLLATE NOCASE`.

#### `project_roots`

| Column | Type | Meaning |
|---|---|---|
| `id` | TEXT PK | Root ID |
| `project_id` | TEXT FK | Owning project |
| `path` | TEXT | Asset folder |
| `added_utc` | TEXT | Added on |

Unique index: `ux_project_roots` on `(project_id, path COLLATE NOCASE)`.

#### `assets`


| Column | Type | Meaning |
|---|---|---|
| `id` | TEXT PK | Unique asset ID |
| `file_name` | TEXT | File name |
| `original_path` | TEXT | Original path |
| `format` | TEXT | Extension without dot, lowercase |
| `size_bytes` | INTEGER | File size |
| `sha256` | TEXT | SHA-256 of the content |
| `imported_utc` | TEXT | Import time |
| `kind` | INTEGER | `0` unknown, `1` mesh, `2` texture |
| `thumbnail_path` | TEXT | Absolute path to the PNG |
| `status` | INTEGER | Ready, Missing, Invalid, Importing, Canceled |
| `project_id` | TEXT | Optional project assignment |
| `favorite` | INTEGER | `0`/`1` |
| `metadata_json` | TEXT | Mesh or texture metadata |
| `license` | TEXT | License statement |
| `source` | TEXT | Origin |
| `error` | TEXT | Error text |
| `modified_utc` | TEXT | Source modification time |

Indexes:

- `ux_assets_content` unique on `(sha256, size_bytes)` – prevents duplicates.
- `ix_assets_name` on `file_name COLLATE NOCASE` – name search.
- `ix_assets_imported` on `imported_utc DESC` – recent imports.
- `ix_assets_kind` – type filter.
- `ix_assets_format` – format filter.
- `ix_assets_project` – project filter.
- `ix_assets_favorite` – favorites.

#### `import_runs`

| Column | Type | Meaning |
|---|---|---|
| `id` | TEXT PK | Run ID |
| `started_utc` | TEXT | Start |
| `finished_utc` | TEXT | End |
| `status` | TEXT | `running`, `completed`, `completed_with_errors`, `canceled` |
| `total` | INTEGER | Number of sources |
| `imported` | INTEGER | Imported |
| `duplicates` | INTEGER | Duplicates |
| `failed` | INTEGER | Failed |
| `canceled` | INTEGER | Canceled |
| `source` | TEXT | Picker, folder or single path |
| `message` | TEXT | Completion message |

Index: `ix_import_runs_started` on `started_utc DESC`.

### 3.2 Queries

`AssetQuery` combines:

- `Search` on `file_name` (case-insensitive),
- `Kind`,
- `Format`,
- `ProjectId` (only in the "Project assets" view),
- `PathPrefix` for folder filters,
- `FavoritesOnly`,
- `RecentOnly`,
- `Sort` (`Name`, `Size`, `Imported`) and `Descending`,
- `Offset` and `Limit`.

The query is built with parameters. `Limit` is capped at 1–2000; the UI uses 120 per page. The total count is counted separately so "Load more" and result counts stay correct. "All assets", "Favorites" and "Recent imports" are catalog-wide; only "Project assets" sets `ProjectId`.

### 3.3 Persistence and Duplicates

- The database is created on first start (`CREATE TABLE IF NOT EXISTS`).
- Import first computes the SHA-256 hash.
- An existing record with the same hash and size is reported as duplicate; analysis and thumbnail are skipped.
- The unique index `(sha256, size_bytes)` is the second layer of protection.
- Import runs are completed and stored even on cancel or errors.
- A restart reopens the same catalog and the same thumbnails.

---

## 4. Supported File Formats

| Extension | Type | Import | Interactive preview | Thumbnail |
|---|---|---|---|---|
| `.fbx` | Mesh | AssimpNetter 6.0.6 | Three.js `FBXLoader` | WebView2/Three.js |
| `.obj` | Mesh | Own OBJ/MTL parser | Three.js `OBJLoader` | WebView2/Three.js |
| `.gltf` | Mesh | AssimpNetter 6.0.6 (glTF 2.0) | Three.js `GLTFLoader` | WebView2/Three.js |
| `.glb` | Mesh | AssimpNetter 6.0.6 (glTF 2.0) | Three.js `GLTFLoader` | WebView2/Three.js |
| `.png` | Texture | Magick.NET | Inspector/thumbnail | Magick.NET, 512 × 512 |
| `.tga` | Texture | Magick.NET | Inspector/thumbnail | Magick.NET, 512 × 512 |
| `.jpg` / `.jpeg` | Texture | Magick.NET | Inspector/thumbnail | Magick.NET, 512 × 512 |

Notes:

- `.gltf` with external `.bin` and texture files works when the relative paths are in the same folder.
- `.glb` is self-contained and loaded directly.
- FBX textures must be in the source folder or reachable from it.
- Unsupported extensions are ignored during folder import and rejected during single import.

### 4.1 Format Evidence

| Evidence | File |
|---|---|
| Import OBJ + PNG + TGA + JPG | `tests/Ofmt.Tests/AssetImportTests.cs` |
| Import glTF 2.0 + GLB | `tests/Ofmt.Tests/AssetImportTests.cs` |
| Import FBX | `tests/Ofmt.Tests/AssetImportTests.cs`, `AssimpFbxImportTests.cs` |
| Interactive preview OBJ/FBX/glTF/GLB | `artifacts/phase3/ui_preview/result.json` |
| Thumbnails for all formats | `artifacts/phase3/smoke/result.json` |

The preview test opened `cube_textured.obj`, `cube_textured.fbx`, `triangle.gltf`, `triangle.glb` and `alpha_panel.obj` in sequence. For each asset, the preview became visible and was then closed again:

```text
OBJ          previewOpened = true
FBX          previewOpened = true
GLTF         previewOpened = true
GLB          previewOpened = true
OBJ (alpha)  previewOpened = true
```

---

## 5. Import Tests

### 5.1 Native Windows File Dialog

The complete native dialog was not simulated. The test `tools/ui_asset_picker_test.ps1` starts the real app, opens the real `FileOpenPicker` and works with the native `Open` dialog:

1. Trigger the import button via UI Automation.
2. Wait until the native `Open` window (class `#32770`) appears.
3. Write the two file paths into the real file name field.
4. Click the real `Open` button.
5. Wait until the import completes.
6. Start the same import again and check duplicate detection.

Result `artifacts/phase3/ui_picker/result.json`:

```text
appStarted           = true
pickerOpened         = true
filesSelected        = 2
importSummary        = "2 imported  ·  0 duplicates  ·  0 failed"
assetTilesFound      = cube_textured.obj, sample.png
duplicateSummary     = "0 imported  ·  2 duplicates  ·  0 failed"
error                = null
```

The dialog is a real Windows dialog. Selection is sent to the dialog window via the Win32 messages `WM_SETTEXT` and `BM_CLICK`, not through a rebuilt file list. This is real UI automation of the native dialog.

Screenshot: `artifacts/phase3/ui_picker/before_open.png` shows the dialog with both paths; `artifacts/phase3/ui_picker/final.png` shows the two imported assets and the duplicate history.

### 5.2 Multi-Import and Duplicates

- Two files were selected in one dialog and imported together.
- Both appeared as tiles with the correct type (mesh/texture), format and thumbnail.
- A second import of the same two files produced **0 imported** and **2 duplicates**.
- The catalog remained at two assets; the import history shows both runs.

### 5.3 Folder Import

- The folder button opens the native Windows folder dialog; the UI test checked opening and canceling.
- The project button uses the same native folder dialog; the project UI test selected a real path and opened the project (section 5.6).
- The recursive folder logic is tested by `ImportsSupportedFilesFromFolderRecursively`: OBJ, PNG and TGA in a folder and a subfolder are imported; a `.txt` file is ignored.
- Protected Fortnite paths are rejected by `AssetPathGuard`.

### 5.4 Other Import Cases

| Case | Test | Result |
|---|---|---|
| OBJ, PNG, TGA, JPG | `ImportsObjAndAllTextureFormatsWithThumbnails` | 4 imported, 4 thumbnails |
| glTF 2.0 and GLB | `ImportsGltfAndGlb` | 2 imported, 3 vertices/1 triangle per asset |
| FBX | `ImportsFbxWhenArtifactExists` | Imported, triangles > 0 |
| Duplicate import | `DuplicateImportIsSkipped` | 1 duplicate, 1 record |
| Missing texture | `MissingTextureIsRecordedAsWarning` | Asset imported, warning stored |
| Corrupted OBJ | `BrokenFileIsIndexedAsInvalid` | Status `Invalid`, error text stored |
| Cancel | `CanceledImportStopsAndKeepsFinishedAssets` | `WasCanceled`, finished assets remain |
| Restart | `CatalogSurvivesRestartAfterImport` | Asset and thumbnail present after reopen |
| Recursive folder | `ImportsSupportedFilesFromFolderRecursively` | 3 imported, 0 errors |
| 5,000 records | `LargeCollectionSearchStaysFast` | Search < 1,000 ms, paging 100/5,000 |
| Project assignment and root removal | `ProjectRootsAndAssetAssignmentPersist` | Project ID and root removal persistent |

### 5.5 UI Smoke for Search, Filter, Sort and Preview

`tools/ui_asset_browser_test.ps1` checks the real UI with the catalog from the picker test:

| Step | Result |
|---|---|
| Initial state | `sample.png`, `cube_textured.obj` |
| Search `cube` | Only `cube_textured.obj` |
| Clear search | Both assets visible again |
| "All assets" after active search | Both assets visible again, filters reset |
| Type filter `Meshes` | Only `cube_textured.obj` |
| Format filter `OBJ` | Only `cube_textured.obj` |
| Sort `Name A–Z` ascending | `cube_textured.obj` before `sample.png` |
| Grid/list toggle | List view shows both assets |
| Set favorite | Favorite count 1 |
| Favorites view | Only `cube_textured.obj` |
| Remove favorite in favorites view | Count 0, tile disappears immediately |
| 3D preview | Opened, toggled wireframe/bounds/grid/spin, returned to library |
| Folder dialog | Opened and canceled |

Result: `artifacts/phase3/ui_browser/result.json`, screenshot: `artifacts/phase3/ui_browser/final.png`.

### 5.6 UI Smoke for Project Management

`tools/ui_project_test.ps1` uses the real native folder dialog and checks the project features without simulation:

| Step | Result |
|---|---|
| Choose project folder in native dialog | Path `artifacts/phase3/project_ui` selected, dialog closed |
| Project opened | `project_ui`, project assets 0, all 2 catalog assets still visible |
| Assign asset | `ASSIGNED TO PROJECT`, project assets 1 |
| "Project assets" view | Only `cube_textured.obj` |
| Back to "All assets" | Both assets visible |
| Remove project folder | Folder tree empty, project remains open |
| Close project | `No project open`, project assets 0 |

Result: `artifacts/phase3/ui_project/result.json`, intermediate state: `artifacts/phase3/ui_project/assigned.png`, final state: `artifacts/phase3/ui_project/final.png`.

### 5.7 Import Race and Initialization

In the first UI run, an import could start before the schema was created. The database reported `no such table: import_runs`. The cause was the order of viewport initialization and catalog initialization.

Fixed by:

- `IsInitialized` in the view model,
- `CanImport` as the binding source for import and folder buttons,
- additional guard check in `ImportPathsAsync` and `ImportFolderAsync`,
- waiting in the UI test until the import button is active.

The error is no longer reproducible; the UI tests run with the button enabled and import without database errors.

---

## 6. Thumbnail Tests

### 6.1 Uniformity

- All thumbnails are **512 × 512 PNG**.
- The background is the neutral value **`#151A22`**.
- Textures are scaled proportionally and centered on the area; no distortion.
- Mesh thumbnails use the same Three.js scene, lighting and camera-fit logic as the preview.
- The frame is identical in the UI for mesh and texture.

### 6.2 Caching

`ThumbnailStore` stores under:

```text
<thumbs>/<first two characters of SHA-256>/<sha256>.png
```

Properties:

- The cache key is the content hash, not the file name.
- The same content always creates the same path.
- It first writes a temporary file and then moves it atomically.
- It validates that the key is a 64-character hex string.
- An existing thumbnail is not rendered again on re-import because the duplicate is detected first.

### 6.3 Tests

| Test | Check |
|---|---|
| `TextureThumbnailIsUniform512Png` | Real PNG, 512 × 512, neutral background |
| `ThumbnailStoreIsContentAddressed` | Same hash → same path; file present |
| `ThumbnailStoreRejectsInvalidHash` | Invalid hash is rejected |
| Smoke run | 11 assets, 11 thumbnails, 5 meshes, 6 textures |
| UI picker test | Mesh and texture thumbnail visible in the tiles |
| UI preview test | All mesh formats open the preview |

### 6.4 Error Behavior

- If mesh thumbnail generation fails, the asset is still imported and a warning is stored.
- The same applies if texture thumbnail generation fails.
- A missing thumbnail does not make the asset invalid.
- The inspector shows a placeholder when the thumbnail is missing.

### 6.5 Fixed Path Bug

The first UI version showed placeholders in the inspector even though thumbnail files existed. The cause was relative thumbnail paths that could not be resolved as a URI. `ThumbnailStore.Root` and `AssetCatalog.DatabasePath` are now stored as absolute paths with `Path.GetFullPath`. After that, tiles and inspector displayed the images correctly.

---

## 7. Performance

### 7.1 Measurements

| Operation | Measurement | Environment |
|---|---:|---|
| Smoke import, 11 assets incl. thumbnails | **996 ms** | Release, x64, local files |
| Unit/integration tests, 54 tests | **1 s** | Release, x64 |
| Solution build | **13.43 s** | Release, x64 |
| Picker UI test, 2 files + duplicate | approx. **11 s** | incl. app start, picker, waits |
| Browser UI test, search through preview | approx. **23 s** | incl. app start and preview |
| Project UI test | approx. **13 s** | incl. native folder dialog and assignment |
| Preview UI test, 5 assets | approx. **9 s** | 4 formats + alpha panel |
| Large collection, 5,000 records | Search **< 1,000 ms** (test limit) | SQLite, local file |

The 5,000-record check is a test with a hard upper bound, not a complete profiling measurement. The test passes; the actual duration is not reported separately.

### 7.2 Measures

- **Asynchronous processing:** hashing, analysis, thumbnail generation and folder discovery do not block the UI thread.
- **Database indexes:** name, import date, type, format, project and favorites are indexed.
- **Staging cleanup:** `ViewportHost.PruneImportFolders()` keeps only the last 8 temporary import folders.
- **WAL:** reading remains possible during import.
- **Paging:** 120 assets per page; the UI loads further pages on demand.
- **Thumbnail cache:** content hash prevents duplicate render work.
- **Duplicate detection before analysis:** a duplicate is detected before mesh import and before the thumbnail.
- **Cancel:** import can be canceled between files and during analysis; finished assets remain in the catalog.
- **Memory:** complete collections are not kept in memory; the UI works with pages. Memory profiling was not performed.
- **Import gate:** the UI prevents imports before initialization completes.

### 7.3 Measurement Limits

Not measured:

- cold start of the app to the first frame,
- memory usage with very large meshes or textures,
- scroll performance with tens of thousands of assets,
- parallel imports,
- network or removable drives.

---

## 8. Bugs

### 8.1 Fixed Bugs

| Bug | Cause | Fix | Evidence |
|---|---|---|---|
| `no such table: import_runs` | Import could start before the schema was created | `IsInitialized`/`CanImport`, guard in import methods, disabled buttons | UI picker test, database error no longer reproducible |
| Thumbnails empty in inspector | Relative paths were used as URI | Absolute paths in `ThumbnailStore` and `AssetCatalog` | `artifacts/phase3/ui_picker/final.png` |
| glTF 2.0/`.gltf` not importable | AssimpNet 4.1.0 only supported GLB/glTF 1.0 | Switch to AssimpNetter 6.0.6 | `ImportsGltfAndGlb` |
| NU1903 / CVE-2025-6965 | Vulnerable native SQLite version | Explicit reference `SQLitePCLRaw.lib.e_sqlite3` 2.1.14 | Build 0 warnings |
| Native dialog not found in test | Dialog was in the UIA tree under the app, not under `PickerHost` | Search in the app tree, `#32770` and title `Open` | Picker test |
| Non-ASCII regex in test | PowerShell encoding interpreted `·` incorrectly | Bridged separator with `.*` | Picker test |
| Tile was named `Ofmt.App.ViewModels.AssetTile` | No `ToString` override | `AssetTile.ToString()` returns the file name | UI test and accessibility |
| Folder import test missing | Folder logic was only checked indirectly | `ImportsSupportedFilesFromFolderRecursively` | 54 tests |
| Favorites view kept the tile after removal | View was not reloaded after the toggle | `ToggleFavoriteAsync` reloads the favorites view | UI browser test |
| Project view hid unassigned assets | Every query filtered on `CurrentProject` | "All assets" catalog-wide, own "Project assets" view | Project UI test |
| Project buttons stayed disabled | `IsBusy` did not report `CanManageProject` | Additional property notification | Project UI test |
| Folder tree showed the class name | `FolderNode` had no `ToString` | `FolderNode.ToString()` returns the folder name | Project UI test |
| `UpdateAsync` threw a missing parameter | `@id` was added twice | Removed duplicate assignment | `ProjectRootsAndAssetAssignmentPersist` |
| Filters stayed active after view change | UI and VM state got out of sync | `ResetFilterControls` and VM reset | UI browser test |
| Thumbnail capture kept wireframe | Capture inherited the preview state | Wireframe off during capture, then restored | Code review; not separately checked visually |
| Import staging grew without limit | Old temporary folders were not removed | `PruneImportFolders()` keeps 8 | Code review |

### 8.2 Error Behavior in Operation

- A corrupted mesh is stored as `Invalid` with error text, not silently discarded.
- A missing texture creates a warning in the metadata JSON and in the warning display.
- A missing thumbnail creates a warning; the asset remains usable.
- A canceled import ends the run with status `canceled`; finished assets remain.
- A missing source path is shown in the inspector and on the tile as status `Missing`; the database status remains unchanged.
- An import cannot run before initialization outside the catalog anymore.
- Removing a project folder does not delete assets; it only removes the folder root.
- Closing a project keeps the catalog, project assignments and favorites.
- Errors are stored in the activity log and in the log file under `%LOCALAPPDATA%\OFMT\logs\`.

---

## 9. Known Limitations

1. **UE 4.23 is not installed.** There is still no engine import. The status is `not installed`; nothing was simulated.
2. **Skeletal meshes and animations** are not part of Phase 3. The viewport loads static meshes.
3. **glTF with absolute buffer URIs** may fail in the Three.js viewport even though import via AssimpNetter works. Relative paths in the source folder are tested.
4. **FBX textures** must be in the source folder or reachable from it; the viewport does not copy arbitrary absolute paths.
5. **Mesh thumbnails require WebView2.** Without the WebView2 Runtime, mesh preview and mesh thumbnails are unavailable; texture thumbnails continue to work via Magick.NET.
6. **Thumbnail resolution is fixed at 512 × 512.** There is no user option for other sizes or transparent backgrounds.
7. **No HDR/EXR/UDIM** and no PBR channel editor. PNG, TGA and JPG are supported.
8. **No undo/trash.** "Remove" removes the catalog entry; the source file remains, but there is no restore function.
9. **The folder import dialog was only opened and canceled in the UI test.** The recursive folder logic is covered by a unit test; the project folder dialog, by contrast, was tested completely with real path selection.
10. **The native file dialog is automated via Win32 messages.** It is the real dialog, but not a physical mouse movement. This is intentional for reproducible tests.
11. **No automatic monitoring of project folders.** Changes to source files are not re-indexed automatically; a new import is required.
12. **Protected Fortnite directories are rejected.** There is no automatic search in Fortnite installations, no extraction and no engine modification.
13. **No multi-process/multi-user synchronization.** The catalog is intended for a local app.
14. **No installer and no signing.** WebView2 and Blender remain external prerequisites.
15. **License and source fields are metadata.** There is no automatic license check or rights management.
16. **The 5,000-record check measures search and paging, not complete UI scroll performance.**
17. **The UI test uses the catalog from the picker test.** An isolated UI test with its own fixture would be desirable for CI.
18. **Name search uses `LIKE '%…%'` and no FTS5 index.** With 5,000 records it stays under the test limit; for 100,000+ assets, a full-text index would be the next step.
19. **Project assets are assigned via `project_id`, not via a project file.** A project is currently a collection of folders and assignments.

---

## 10. Recommendation for Phase 4

### 10.1 First: Close the UE 4.23 Blocker

Engine import is still the largest open item. Before further product modules, a licensed UE 4.23 installation should be available and import should be checked with the existing FBX files according to `docs/UE423_IMPORT.md`. Only then may "UE import passed" be documented.

### 10.2 Then: Expand Mesh Studio

- Skeletal meshes, bones and animations as a clearly scoped module.
- Material and texture channel editor (diffuse, normal, roughness, metalness, emissive, ORM).
- Check UDIM and HDR/EXR support.
- Larger meshes with vertex/triangle budgets and memory measurement.
- Thumbnail options: background, camera, resolution, transparent.

### 10.3 Harden the Asset Browser

- Collections/tags and search across metadata.
- Undo/trash and restore of removed catalog entries.
- Monitor source files and offer "Reimport/Refresh".
- Import presets, batch import and watched folders.
- Virtual grid for very large collections and real scroll measurement.
- Context menu for reimport, copy path, open source and edit license.
- Project explorer with real project files instead of only folders.

### 10.4 Quality and Distribution

- UI tests in CI with isolated fixtures and reproducible app start.
- Memory and performance profiling for 10,000+ assets.
- Installer, code signing and fixed WebView2 version.
- Privacy and license check for user assets.
- Error reports and crash logs from the app.

### 10.5 Release Criteria for Phase 4

Phase 4 should only begin when:

- the Asset Browser runs stably with a fresh database and a real native picker import,
- all 54 existing tests still pass,
- the UI smoke tests for search, filters, favorites and preview are reproducible,
- and the UE 4.23 status is either really passed or still clearly documented as blocked.

---

## Appendix A: Evidence

| Evidence | Path |
|---|---|
| Native picker test | `artifacts/phase3/ui_picker/result.json` |
| Picker dialog before opening | `artifacts/phase3/ui_picker/before_open.png` |
| Picker result | `artifacts/phase3/ui_picker/final.png` |
| UI search/filter/favorites/preview | `artifacts/phase3/ui_browser/result.json` |
| UI browser screenshot | `artifacts/phase3/ui_browser/final.png` |
| Project management | `artifacts/phase3/ui_project/result.json` |
| Project assignment | `artifacts/phase3/ui_project/assigned.png` |
| Project screenshot | `artifacts/phase3/ui_project/final.png` |
| Interactive formats OBJ/FBX/glTF/GLB | `artifacts/phase3/ui_preview/result.json` |
| Preview screenshot | `artifacts/phase3/ui_preview/final.png` |
| Import/thumbnail smoke | `artifacts/phase3/smoke/result.json` |
| Build log | `artifacts/phase3/build_final.log` |
| Test log | `artifacts/phase3/tests_final.log` |
| Picker test script | `tools/ui_asset_picker_test.ps1` |
| Browser test script | `tools/ui_asset_browser_test.ps1` |
| Project test script | `tools/ui_project_test.ps1` |
| Preview formats test script | `tools/ui_preview_formats_test.ps1` |
| Test fixtures | `artifacts/phase3/smoke_assets`, `assets/test` |

## Appendix B: Reproduction

```text
dotnet build OFMT.slnx -c Release -p:Platform=x64
dotnet test tests/Ofmt.Tests/Ofmt.Tests.csproj -c Release -p:Platform=x64
```

UI tests:

```text
powershell.exe -NoProfile -ExecutionPolicy Bypass -File tools/ui_asset_picker_test.ps1
powershell.exe -NoProfile -ExecutionPolicy Bypass -File tools/ui_asset_browser_test.ps1
powershell.exe -NoProfile -ExecutionPolicy Bypass -File tools/ui_project_test.ps1
powershell.exe -NoProfile -ExecutionPolicy Bypass -File tools/ui_preview_formats_test.ps1
```

The browser and project tests require the catalog from the picker test. The project test creates `artifacts/phase3/project_ui`. The preview test requires the smoke catalog under `artifacts/phase3/smoke/catalog.db`.

## Appendix C: Scope Boundaries

- No Fortnite game content, no extraction and no modification of the Fortnite client.
- No automatic search in protected Fortnite installation directories.
- No engine import without a real UE 4.23 installation.
- No claims about results that were not executed.
- Test material is own, generated material under `assets/test`.
- The Asset Browser is a local tool; there is no cloud or multi-user feature.
