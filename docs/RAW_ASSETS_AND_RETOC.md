# OFMT – Raw Assets / Cooking, Editor and retoc

This round groups OFMT into two main tabs and adds the cooking and raw-asset workflow modelled after UFMT.

## 1. Two main tabs

| Tab | Contents |
|---|---|
| **Item Modding** | Library, Item Studio and UAsset Workbench as sub-navigation. All existing item modding tools, DataTables, properties, batch/diff features and build/deploy are preserved. The **BUILD & DEPLOY** area additionally has the **COOKED RAW ASSETS (MERGE INTO THIS ITEM MOD)** card. |
| **Raw Assets / Cooking** | Edit raw assets (textures, sounds, meshes), a UFMT-style cooking pipeline with visible steps/log/cancel, a retoc panel and the cooked raw library with **ADD TO ITEM MOD**. |

The last opened workspace is still saved (`Ui.LastWorkspace`); `RawCooking` is a separate workspace and is also offered as a default workspace. The sub-navigation in the Item Modding tab remains visible as a floating bar below the top bar.

## 2. Raw asset editor

Supported raw sources (folder **RAW ASSETS FOLDER**, same list as in the file dialog):

- **Textures:** `.png`, `.tga`, `.jpg`, `.jpeg`, `.bmp`
- **Sounds:** `.wav`, `.ogg`, `.mp3`, `.flac` (waveform/duration is read for PCM WAV)
- **Meshes:** `.fbx`, `.obj`, `.psk`, `.gltf`, `.glb` (vertex/triangle/material/bounds statistics for OBJ)

Other files are ignored. `.psa` animation files are rejected during cooking with a clear message: OFMT does not yet create AnimSequence/AnimMontage assets.

When saving, each file gets a sidecar `<file>.ofmtraw.json` with the schema `ofmt.raw-asset/1`. It stores the import settings that the generated Python import sets through the real UE4.26 Python properties during cooking and then verifies via read-back:

- **Texture:** width, height, file format (PNG/TGA/JPG), compression (`compression_settings`, tokens `TC_*`), filter (`filter`, `TF_*`), mip generation (`mip_gen_settings`, `TMGS_*`), texture group (`lod_group`, `TEXTUREGROUP_*`), `srgb`, `lod_bias`, `never_stream`. **SAVE RAW ASSET** scales the image via ImageMagick, writes it in the chosen format, creates a preview and saves the sidecar. **CHOOSE REPLACEMENT…** replaces the image on save.
- **Sound:** waveform (128 peaks as text), duration, sample rate, channels, bit depth; volume (`volume`), pitch (`pitch`), looping (`looping`), loading behaviour (`loading_behavior`, real UE enum values `INHERITED`, `RETAIN_ON_LOAD`, `PRIME_ON_LOAD`, `LOAD_ON_DEMAND`, `FORCE_INLINE`). Playback through the embedded player (PLAY/STOP). Replacing copies the new file and backs up the original as `<file>.ofmtraw.bak`. There is no separate sound compression type: UE4.26 does not set it as a simple asset property in the Python import, so it is not offered as an editor field.
- **Mesh:** import scale (`import_uniform_scale`), combine meshes (`combine_meshes`), import materials (`import_materials`), collision (`collision_trace_flag`: `SimpleAndComplex`, `UseSimpleAsComplex`, `UseComplexAsSimple`) and lightmap UVs (`generate_lightmap_u_vs`); for OBJ additionally vertices, triangles, materials and bounds. **PSK** is converted to FBX via Blender and imported as a skeletal mesh (requires the PSK add-on in Blender; not verified in a real UE cook).

**Save behaviour:** Textures are always rewritten on save because size/format are applied. If the extension changes (for example PNG → TGA), the old file and old sidecar are removed and the original is backed up as `<file>.ofmtraw.bak`. Sounds and meshes are not touched for pure property changes; on replacement the original is backed up as `.ofmtraw.bak` and, if the extension changes, saved under the new extension. The preview is stored under `%LOCALAPPDATA%\OFMT\previews`.

## 3. Cooking pipeline (UFMT model)

Steps in the UI and progress display:

1. **Validate paths & raw assets** – checks editor, project, `Content` folder, Blender (only for `.psk`), the raw folder, duplicate asset names and rejects `.psa` with a clear message.
2. **Prepare staging & import script** – copies raw files and sidecars to `<Staging>/RawCook/<Name>_<Time>/Prepared/Imports`, writes `ofmt_import_plan.json`.
3. **Blender PSK → FBX** – invokes `blender.exe --background --python ofmt_blender_convert.py -- <source> <target.fbx>` (requires the PSK Blender add-on like UFMT). Skipped without PSK.
4. **Unreal Python import into project** – starts `UnrealEditor-Cmd.exe "<Project.uproject>" -run=PythonScriptCommandlet -script="<Prepared>/ofmt_import_assets.py" -NullRHI -NoWindow -Silent`. The script imports all assets to `/Game/OFMTCooked/{Textures|Sounds|Meshes}` and sets the sidecar properties. Enum tokens are resolved case-insensitively against the real UE enum names. If a property fails or the read-back differs, the import stops with a clear error message (no silent warnings). The project must have the **Python Editor Script Plugin** enabled.
5. **Unreal cook & package** – uses the existing `UnrealCookService` (`-run=Cook -TargetPlatform=WindowsNoEditor -unversioned -iterate -NullRHI -NoWindow -Silent`), stages the cooked content and packs a classic `.pak` or IoStore.
6. **Collect cooked assets into library** – copies only the cooked package files of the imported raw assets (`.uasset`, `.uexp`, and `.ubulk`/`.uptnl` if present) to `<Staging>/RawAssetLibrary/packages/<Id>/...` and updates `raw-library.json`.

**Cancel:** CANCEL aborts the running process; the current step is marked `CANCELED`, files already prepared remain in the staging folder. Errors mark the affected step as `FAILED` and name log lines.

**Important:** The cook result is not copied into the game automatically. Deploy happens only with **Deploy package to Paks folder after cooking** or `--deploy`, or later through item mod deploy.

### CLI

```powershell
raw info <file> [--json <file>]        # metadata, waveform, sidecar properties
raw list <folder>
raw cook <rawFolder> [--editor <exe>] [--project <.uproject>] [--blender <exe>]
         [--staging <dir>] [--paks <folder>] [--name <modName>] [--container classic|iostore]
         [--platform WindowsNoEditor] [--deploy] [--timeout <min>] [--json <file>]
raw library [--staging <dir>]
```

## 4. Inserting a finished raw asset into an item mod

1. In the **Raw Assets / Cooking** tab, choose an asset in **COOKED RAW LIBRARY** on the left and press **ADD TO ITEM MOD** (or choose the asset under **COOKED RAW ASSETS** in **Item Modding → Item Studio → BUILD & DEPLOY** and press **INSERT**).
2. The app switches to Item Studio automatically; the status line and activity log clearly report what was added (`RAW ASSET INSERTED: …`). The card lists all inserted assets with **REMOVE**.
3. **BUILD PACKAGE** (or Build & Deploy) builds the mod as before. `WeaponModBuilder` copies the cooked package files to `Staging/FortniteGame/Content/OFMTCooked/...`, adds them to `manifest.json` under `insertedRawAssets` (with SHA-256), appends a change line `[Raw asset]` and packs them into the `.pak`/IoStore package. If a file is missing, the build stops with a clear message before writing a package.

**Limit:** OFMT does not automatically rewrite the target item's references. The inserted asset sits in the mod as its own package under `/Game/OFMTCooked/...` and must be referenced in the edited item, in a DataTable or through a custom asset. Verification in the real 14.60 client is still pending.

## 5. retoc in the application

`Ofmt.Runtime.Retoc.RetocEngine` unifies container functions behind one API with progress (`RetocProgress`) and result type (`RetocOperationResult`). **retoc itself is an external tool and is not shipped with OFMT**; for IoStore/Zen, `retoc.exe` must be present:

| Function | Execution |
|---|---|
| Pack classic `.pak` | **Native** through the built-in `PakBuilder` (`PakPackService.CreateClassicPak`), including verification with the built-in `PakReader`. No retoc needed. |
| Unpack classic `.pak` | **Native** through the built-in `PakReader` (`PakToolService.ExtractPak`). No retoc needed. |
| Verify/list classic `.pak` | **Native** (`PakToolService.ReadPak`/`ListPak`). |
| `to-legacy` | `.pak` is unpacked natively; IoStore (`.utoc`/Paks folder) through retoc `to-legacy`, then extraction of the legacy paks with the built-in reader. |
| `to-zen` | Through retoc `to-zen --version <version>`. |
| Pack IoStore (`pack --container iostore`) | Through retoc `to-zen` + retoc verification (`IoStorePackService`). |
| Unpack IoStore (`unpack <file.utoc>`) | retoc `to-legacy` + native extraction. |
| Inspect IoStore | retoc `info`. |

If `retoc.exe` is missing (configured through **RETOC.EXE**, `--retoc` or PATH), only the IoStore/Zen part fails with a clear message including the download link (`https://github.com/trumank/retoc/releases`) and a note about the native classic `.pak`. Classic `.pak` works without retoc. A `--version` value is passed to `to-zen`/`to-legacy` and to IoStore packing. During IoStore unpacking, the temporary legacy directory is deleted again after extraction.

### CLI

```powershell
retoc info <file.pak|file.utoc>
retoc pack <stagingFolder> <outputFolder> [--name <base>] [--container classic|iostore] [--version UE4_26]
retoc unpack <file.pak|file.utoc> <outputFolder> [--version UE4_26]
retoc to-legacy <inputFolderOrUtoc> <outputFolder> [--version UE4_26] [--filter <x>] [--shaders]
retoc to-zen <stagingFolder> <output.utoc> [--version UE4_26]
```

The existing `items retoc …` commands remain. In the app, the four operations **PACK / UNPACK / TO LEGACY / TO ZEN** are available as the **RETOC ENGINE** card in the Raw Assets tab; status and log update live.

## 6. Testability and architecture

- `src/Ofmt.Runtime/Cooking`: `RawAssetEditor`, `RawAssetCookPipeline`, `RawImportScriptBuilder`, `RawCookedLibraryStore` (target `net10.0`, no WinUI/Unreal dependency).
- `src/Ofmt.Runtime/Retoc/RetocEngine.cs`: native classic pak paths + retoc integration for IoStore/Zen (external `retoc.exe`).
- `src/Ofmt.AppLogic`: `WorkspaceTabs` (two-tab mapping) and `RawAssetUi` (editor options, waveform text, retoc output path resolution).
- `Ofmt.Weapons`: `WeaponModRequest.RawAssets` / `RawAssetInsertion`, staging and manifest extension in `WeaponModBuilder`.
- `Ofmt.App`: `RawCookingViewModel` and the UI in `MainWindow.xaml`/`.xaml.cs`; the Item Studio view model holds `CookedRawAssets`/`InsertedRawAssets`.
- Tests: `tests/Ofmt.Tests/RawCookingAndRetocTests.cs` (19 tests) covers editor round-trips (texture, JPG/TGA format detection, sound, mesh), the import script with real UE property names, pipeline steps with fake runners, the Blender path, validation errors including PSA rejection, cancellation, inserting raw assets into staging/manifest/pak, missing files, retoc output path, IoStore version argument and retoc native/missing retoc.
