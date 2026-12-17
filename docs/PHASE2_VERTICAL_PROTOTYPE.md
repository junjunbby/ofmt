# OFMT – Phase 2: Vertical Prototype

> **Note (repo hygiene):** `artifacts/` is a local working and evidence folder and is not tracked in the Git repository (see `.gitignore`). The files mentioned below are recreated locally by the described runs; the two FBX fixtures needed for tests live under `assets/test/fbx/`.

**Version:** 1.0.0  
**Date:** 2026-12-12  
**Status:** Prototype runs; UE 4.23 import is blocked and not simulated. Phase 2.1 stabilizes units, FBX preview, UI tests and cancellation; see `docs/PHASE2_1_STABILIZATION.md`.  
**Basis:** Own test models under `assets/test`, no Fortnite content.  
**Source:** `docs/PHASE1_TECHNICAL_ASSESSMENT.md`, local workspace without `.git`.

> **Historical status:** This document describes the Phase 2 prototype. The Phase 2.1 fixes (units, FBX preview, UI tests, cancellation) are documented in `docs/PHASE2_1_STABILIZATION.md` and take precedence over the open items listed here.

---

## 0. Summary

The technical chain from import to verified FBX has demonstrably run for four own test models:

1. Select and import an OBJ.
2. Analyze format, geometry, materials and textures.
3. Check textures and export them as PNG.
4. Show the model in Three.js via WebView2.
5. Create FBX with Blender.
6. Re-import the FBX with Blender and verify the geometry.
7. Write report and manifest.

The WinUI 3 prototype starts, imports `cube_textured.obj`, shows the cube in the viewport and runs the complete sequence. The UI smoke test ends with:

`passed_with_blocked_ue423`

This means: analysis, viewport and FBX export succeeded; UE 4.23 import was **not** executed because no UE 4.23 installation exists on this computer. This status is not proof of an engine import.

**Main limitations:**

- **UE 4.23 is not installed.** There is no engine installation at the checked paths. The import was not simulated.
- **FBX units are normalized in Phase 2.1.** Assimp returns the raw geometry in FBX file units; `FbxUnitReader` reads `UnitScaleFactor` and calculates with `Meter = raw value × UnitScaleFactor / 100`. The Blender test FBX (factor 1, so centimeters) therefore appears as 2 × 2 × 2 m instead of 200 × 200 × 200. Without metadata, no automatic scaling is applied; a warning is emitted instead.
- **FBX has been displayed directly in the existing Three.js viewport since Phase 2.1.** The local `FBXLoader` uses the same render engine as OBJ/GLB/glTF; the display scale comes from `MetersPerUnit`.
- **The viewport toolbar was operated via raw UI automation in Phase 2.1.** Wireframe, bounds, grid, spin and reset were checked with state changes and screenshots; orbit and zoom were tested via the local WebView2 debug port.

---

## 1. Implemented Features

### 1.1 Architecture

| Project | Purpose |
|---|---|
| `Ofmt.Core` | Models, contracts, errors, bounding box conversion |
| `Ofmt.Mesh` | Own OBJ/MTL parser and Assimp import for FBX/GLB/glTF |
| `Ofmt.Textures` | Magick.NET: read PNG/TGA/JPG, check alpha, export PNG |
| `Ofmt.Infrastructure` | Blender process, UE 4.23 probe, JSON reports, logging |
| `Ofmt.Pipeline` | Analysis and export orchestration, geometry comparison |
| `Ofmt.Cli` | `probe`, `run`, `all` for reproducible runs |
| `Ofmt.App` | WinUI 3, WebView2/Three.js, import, export, diagnostics |
| `Ofmt.Tests` | xUnit tests for parsers, textures, reports, processes and pipeline |

The app is deliberately a vertical prototype. It has no ten modules, no database, no asset registry and no Fortnite client access.

### 1.2 Processing Chain

- File selection via `Browse model` and drag and drop.
- Supported formats: OBJ, FBX, GLB, glTF.
- OBJ/MTL are read with an own parser; this enables exact test numbers and precise error messages.
- AssimpNet 4.1.0 reads FBX/GLB/glTF metadata.
- Analysis captures vertex count, triangles, UV channels, normals, bounding box, material slots and texture paths.
- Textures are checked for existence, format, resolution, alpha and transparent pixels.
- PNG export and previews are generated.
- Blender imports the source model, exports FBX and re-imports the result for verification.
- Report, manifest and logs are written.

### 1.3 3D Viewport

The viewport lives locally under `src/Ofmt.App/Viewport` and is loaded through a single virtual host `https://ofmt.local`. There are no external scripts or CDNs.

Implemented:

- Orbit camera via Three.js `OrbitControls`.
- Zoom via mouse wheel.
- Model rotation and pan.
- Grid.
- Wireframe toggle.
- Bounding box helper.
- Automatic camera centering on the bounding box.
- Camera reset.
- Three background modes: `Studio`, `Graphite`, `Blue`.
- Automatic rotation (`SPIN`).
- Lighting: hemisphere, key, rim and fill light.
- Local model and texture staging copies so that no paths outside the viewport are loaded.
- Blocking of external navigation, downloads and new windows.

### 1.4 Texture Processing

- PNG, TGA and JPG are read by Magick.NET.
- Resolution, bit depth, file size and SHA-256 are recorded.
- Alpha channel and actually transparent pixels are checked separately.
- Export as PNG24/PNG32; preview at a maximum of 256 × 256 pixels.
- JPG produces a warning about the missing alpha channel.
- For very large textures (> 16 million pixels), transparency is conservatively reported as "present" without a full pixel scan.

### 1.5 Blender Integration

- Blender path is configurable (`OFMT_BLENDER`, `--blender`, UI selection).
- Auto-detection finds Blender 5.2 LTS on this computer.
- Process start with `--factory-startup`, `--disable-autoexec` and Python exit code.
- stdout/stderr are captured; relevant `OFMT_STAGE` lines are reported as progress.
- Timeouts: 30 s probe, 180 s export, 120 s verification.
- Cancel terminates the process tree (`Kill(entireProcessTree: true)`).
- Result is checked for existence and size; FBX is re-imported in Blender.
- Only Blender's built-in FBX exporter is used. No BetterFBX, no PSK/PSA.

### 1.6 User Interface

- Main window 1440 × 920, custom title area.
- Left: import, asset information, textures, export and cancel.
- Center: local Three.js viewport with toolbar.
- Right: pipeline status, report, environment and diagnostics.
- Bottom: status bar and progress.
- Pipeline rows update after import, analysis, viewport and export.
- UE 4.23 is shown as `BLOCKED`, not as successful.

---

## 2. Actually Tested Features

### 2.1 Environment

| Item | Result |
|---|---|
| OS | Windows 11, build 10.0.26200 |
| Architecture | x64 |
| .NET SDK | 10.0.401 |
| .NET Runtime | 10.0.12 |
| Blender | `C:\Program Files\Blender Foundation\Blender 5.2\blender.exe`, 5.2.0 LTS |
| WebView2 Runtime | 158.0.4370.61 |
| UE 4.23 | not installed |

The fresh probe run writes `artifacts/phase2/probe.json`. Checked UE paths:

- `C:\Program Files\Epic Games\UE_4.23`
- `C:\Program Files\Epic Games\UE_4.23.0`
- `C:\Program Files\Epic Games\UE_4.23.1`

`OFMT_UE423` and the Epic registry are checked as well. Paths containing `Fortnite` are excluded. The Fortnite client was not opened or modified.

### 2.2 Four Test Models

All models are own, deterministically generated test data from `tools/Ofmt.TestAssetGenerator`. No Fortnite assets were used.

| Model | Property |
|---|---|
| `cube_textured` | Simple static mesh, 1 material, diffuse + normal |
| `multi_material` | Two materials and two diffuse textures |
| `alpha_panel` | Flat mesh with transparent PNG |
| `complex_sphere` | 1,625 vertices, 3 materials, 3 textures |

### 2.3 CLI Run

The batch run `all` was executed for all four models. Results are under `artifacts/phase2/runs/*/reports/`.

Each run includes:

- import and analysis,
- texture check and PNG export,
- UE 4.23 probe,
- Blender FBX export,
- Blender re-import,
- report and manifest.

### 2.4 UI Smoke Test

The complete run was executed with the WinUI prototype:

```text
ofmt.exe --smoke-test assets/test/cube_textured/cube_textured.obj artifacts/phase2/smoke_final.json --hold-seconds 10
```

Result `artifacts/phase2/smoke_final.json`:

```json
{
  "status": "passed_with_blocked_ue423",
  "vertices": 24,
  "triangles": 12,
  "viewportVertices": 36,
  "viewportTriangles": 12,
  "viewportLoaded": true,
  "fbxCreated": true,
  "reportStatus": "CompletedWithWarnings",
  "unrealStatus": "blocked"
}
```

Screenshot: `artifacts/phase2/screenshots/full_ui_cube_final.png`.

The screenshot shows:

- imported cube with texture,
- grid and bounding box,
- pipeline rows `PASS` and `UE 4.23 BLOCKED`,
- report "Export complete with warnings",
- diagnostics without current errors.

### 2.5 Limits and Open Items

- **UE 4.23 import:** no installation present; re-checked on 2026-12-12.
- **FBX viewport:** verified in Phase 2.1 for a static FBX with textures; animations, skinning and skeletal meshes remain outside the prototype.
- **File picker dialog:** Clicking `Browse model` opens the native Windows picker. A complete file selection through this dialog was not automated to completion; the import path itself was verified via `--asset` and the UI smoke test. Open for Phase 3: picker automation or a testable import hook.
- **Export button:** triggered via UI automation in Phase 2.1; an FBX was created from the FBX source model and verified with Blender.
- **Orbit and zoom:** tested in Phase 2.1 via real WebView2 mouse events on the local debug port; screenshots `artifacts/phase21/controls/cdp_before.png`, `cdp_rotated.png`, `cdp_zoomed.png`.
- **Real Blender cancel from the UI:** tested in Phase 2.1 by clicking `Cancel job` during a real Blender export; the report ends with `canceled`, the UI with `WARN`/`Pipeline canceled`.
- **Animation, skinning, skeletal meshes:** not part of this prototype.
- **Memory usage and cold start time:** not profiled.

---

## 3. Test Results

### 3.1 Geometry and FBX

| Model | Source vertices | Source triangles | Materials | Textures | FBX check | FBX size | Duration |
|---|---:|---:|---:|---:|---|---:|---:|
| `cube_textured` | 24 | 12 | 1 | 2 | 24 / 12 / 1 | 20,300 B | 6,742 ms |
| `multi_material` | 48 | 24 | 2 | 2 | 48 / 24 / 2 | 21,740 B | 6,432 ms |
| `alpha_panel` | 4 | 2 | 1 | 1 | 4 / 2 / 1 | 19,516 B | 6,499 ms |
| `complex_sphere` | 1,625 | 2,944 | 3 | 3 | 1,623 / 2,944 / 3 | 92,092 B | 6,340 ms |

FBX check = Blender re-import: vertices / triangles / materials.

Bounding boxes:

- Cube: 2 × 2 × 2 units.
- Multi-material: 3.5 × 1 × 1 units.
- Alpha panel: source 2 × 2 × 0; FBX check 2 × 0 × 2 after Y-up→Z-up.
- Complex sphere: 3 × 3 × 3 units.

The only geometry difference is the sphere: 1,625 → 1,623 vertices. Two pole vertices are merged during the FBX roundtrip; the triangle count remains 2,944. This is warned as `fbx.vertex_split`.

### 3.2 Textures

| Check | Result |
|---|---|
| Read PNG | Passed |
| Read TGA | Passed |
| Read JPG | Passed |
| Alpha detection | `T_Alpha_D.png`: alpha and transparent pixels detected |
| PNG export | Passed; valid PNG signature |
| Preview | Passed |
| JPG warning | Passed; alpha loss is reported |

All four models received exported PNG copies and previews. The texture counts in the report are unique paths, not material slots: the alpha panel binds the same texture to diffuse and opacity and is therefore counted once.

### 3.3 Unit Tests

`dotnet test tests/Ofmt.Tests/Ofmt.Tests.csproj -c Release -p:Platform=x64`

**Phase 2 result: 21 of 21 passed, 0 failed, 833 ms.**  
**Phase 2.1 total: 35 of 35 passed, 0 failed, 756 ms.**

Covered:

- OBJ parser: exact numbers, quad triangulation, missing file, index error with line number.
- OBJ importer: materials, texture bindings, missing texture as warning, bounds.
- Textures: PNG/TGA/JPG, alpha, PNG export, JPG alpha warning.
- Bounding box: Y-up→Z-up, non-finite points, empty input.
- Report: bounds as object, enum as string, warning code.
- Pipeline: complete analysis of the cube with two texture exports.
- Assimp: FBX import of the Blender result; 36 Assimp vertices, 12 triangles; Phase 2.1 normalizes the centimeter units to meters.
- Process runner: timeout and cancel with process-tree kill.

### 3.4 Batch Total Time

Four models: **26,013 ms** (sum of the four reports). The batch is sequential; each model starts Blender twice.

---

## 4. Build Results

### 4.1 x64 Build

```text
dotnet build OFMT.slnx -c Release -p:Platform=x64
```

**Result:** successful, **0 warnings, 0 errors** (14.30 s).

The WinUI app build was also checked separately:

```text
dotnet build src/Ofmt.App/Ofmt.App.csproj -c Release -p:Platform=x64
```

**Result:** successful, **0 warnings, 0 errors**.

The test build is also x64 and has no compiler warnings.

### 4.2 Warning Categories

| Category | Count | Meaning |
|---|---:|---|
| Compiler warnings | 0 | none |
| MSBuild/NuGet warnings | 0 | none |
| Runtime/domain warnings | 1–2 per model | `ue423.blocked`, plus `fbx.vertex_split` for the sphere |
| UI/viewport errors in the current run | 0 | after the fixes documented below |

The domain warnings are intentional and are stored in the report. They are not build errors.

### 4.3 Fixed Build and Runtime Blockers

- `Window.Resources` is not valid for `Window` in WinUI 3 and made the XAML compiler fail without details. Resources now live in `App.xaml`.
- `ExtendsContentIntoTitleBar="True"` in XAML made the same compiler fail. The property is now set in code-behind.
- The Content Security Policy blocked the inline import map. `script-src` now allows local inline JavaScript; the viewport remains restricted to `ofmt.local`.
- Model and textures are copied into a shared local staging folder before loading. This removes cross-origin errors between two virtual hosts.
- `x:Bind` for pipeline status was `OneTime` by default; the status columns now use `Mode=OneWay`.
- Early toggle events during `InitializeComponent` are caught until the viewport is ready.

---

## 5. Known Bugs and Limits

1. **UE 4.23 is missing.** Engine import is not tested. See `docs/UE423_IMPORT.md`.
2. **FBX units.** Phase 2.1 normalizes the FBX `UnitScaleFactor` to meters; the Blender test FBX appears as 2 × 2 × 2 m. The Phase 2 observation of ±100 is therefore historical.
3. **FBX viewport.** Phase 2.1 shows FBX directly in the existing Three.js viewport; animations and skinning remain open.
4. **Textures in FBX.** The Blender exporter produces material names, but no embedded textures. The PNGs are stored separately in the `textures` folder. Whether UE 4.23 assigns them automatically on import is untested.
5. **Vertex counts depend on the format.** OBJ source 24, Three.js viewport 36 (split by normals/UV), Blender re-import 24, Assimp FBX 36. The triangle count remains 12 in all cases.
6. **Transparency for large textures.** Above 16 million pixels, no full scan is performed; the result is conservative.
7. **Texture channels.** The prototype processes diffuse, normal, specular and opacity. Roughness/metalness/ORM packing and UDIM are not implemented.
8. **No installer.** The app requires the WebView2 Runtime and Blender. Both are detected on this computer, but not bundled.
9. **No persistence.** Settings are stored locally; there is no project file, asset database or undo history yet.
10. **UI automation.** Phase 2.1 reaches the toolbar via raw UI automation and checks wireframe, bounds, grid, spin and reset; orbit/zoom run through the local WebView2 debug port. Complete native picker selection remains open.

---

## 6. Performance

Measured values:

| Operation | Measurement |
|---|---:|
| Batch, 4 models | 26,013 ms |
| One model, analysis + export | 6,340–6,742 ms |
| Blender export process | approx. 3.08–3.33 s |
| Blender verification process | not instrumented separately; total run 6.34–6.74 s |
| Viewport `ready` → `loaded` | 293 ms |
| UI total run (cube, status bar) | 5,704 ms (last run; earlier run 6,710 ms) |
| Unit tests | 833 ms |

Observation: Blender startup dominates the export. Each model starts two Blender processes (export and re-import). One optimization would be to combine export and verification in one Blender process or to use a persistent worker. This was not implemented because the separate re-import provides a more independent check.

Not measured: cold start of the app to the first frame, memory usage, behavior with very large textures or meshes, parallel batch.

---

## 7. Quality Loss During Conversions

| Conversion | Loss / risk | Status |
|---|---|---|
| OBJ → Blender → FBX | Two pole vertices of the sphere merge (1,625 → 1,623) | detected, warned, triangles unchanged |
| OBJ → Three.js | Vertex splitting by normals/UV (24 → 36) | no geometry loss; display only |
| Y-up → Z-up | Bounds are rotated; alpha panel 2×2×0 → 2×0×2 | expected coordinate system, no loss |
| PNG → PNG | no color change; alpha channel remains | verified |
| TGA → PNG | format change, alpha channel remains | verified |
| JPG → PNG | no alpha present; warning | verified |
| FBX → Assimp | 36 instead of 24 vertices; units normalized to meters since Phase 2.1 | vertex split remains expected; UE scale still open |
| Textures → FBX | no embedding; separate PNGs | open for UE import |

---

## 8. UE 4.23 Compatibility

**Status: not tested, blocked.**

No UE 4.23 installation is present. The probe run checked the three default paths and the registry. No Fortnite engine path was used because the task explicitly excludes Fortnite clients.

The pipeline status is therefore `CompletedWithWarnings`, not `Success`. The warning is:

`UE 4.23 is not installed in the checked locations. The FBX was not imported into an engine.`

The FBX export itself was verified with Blender. This is **not** a UE import. The expected checks for a later real test are in `docs/UE423_IMPORT.md`.

---

## 9. Open Technical Decisions

1. **UE test environment:** Which concrete UE 4.23 version (4.23.0, 4.23.1 or another 4.23 patch version) will be installed as the reference? Where is it located, and may it be started automatically?
2. **Units and axes:** Phase 2.1 defines meters/Y-up for OFMT and normalizes FBX via `UnitScaleFactor`; UE works in centimeters. The UE scale still remains an open engine check.
3. **FBX exporter:** Blender built-in remains the candidate. BetterFBX/PSK/PSA will only be checked once the UE import demonstrably has problems with the standard FBX.
4. **Textures in engine import:** Are PNGs imported separately and materials assigned in UE manually or via Python? Embedding in FBX is not planned with the current exporter.
5. **Viewport formats:** FBX has been shown directly via the local Three.js `FBXLoader` since Phase 2.1; no separate viewer.
6. **UAssetAPI:** Will UAssetAPI be used in Phase 3 for UE asset metadata and the registry? Phase 1 recommends it; it is not yet integrated in the prototype.
7. **Texture model:** Which channels and packings are needed for OFMT 1.0 (ORM, roughness, metalness, emissive, UDIM)?
8. **Persistence:** Project file, SQLite asset index and export presets are not decided yet.
9. **Distribution:** WebView2 Evergreen vs. fixed version, Blender bundling vs. installation, installer and update channel.
10. **Licensing:** The test assets are own material. Permanent license and provenance checks for user assets are not yet part of the prototype.

---

## 10. Recommendation for Phase 3

### 10.1 First: Close the UE 4.23 Blocker

Before any further UI expansion, a clean, licensed UE 4.23 installation must be available. Then:

1. Create an empty UE 4.23 test project.
2. Import the four FBX files from `artifacts/phase2/runs/*/mesh/`.
3. Check scale, triangles, material names and texture counts.
4. Document the results with `docs/UE423_IMPORT.md`.
5. Only then use the status "UE import passed".

### 10.2 Then: Harden the Export Path

- Test FBX units and axes with the non-symmetric alpha panel; the meter rule is implemented, the UE scale remains open.
- Document texture assignment for UE and, if needed, add a UE Python import script.
- Make the Blender worker persistent or combine export and re-import in one process.
- Error cases: missing texture, corrupted OBJ, Blender crash, timeout, cancel during export.

### 10.3 Then: Expand Mesh Studio

- Extend the viewport with a material inspector and texture channels; FBX preview has existed since Phase 2.1.
- Automate the toolbar further; the raw UI automation and WebView2 CDP base has existed since Phase 2.1.
- Measure large meshes and textures with clear budgets.
- Introduce export presets and a project file.
- Evaluate UAssetAPI for the UE asset registry and later material checks.

### 10.4 Release Criteria for Phase 3

Phase 3 is only successful when:

- UE 4.23 import demonstrably works with all four models,
- scale and materials in the engine result are correct,
- viewport functions are checked automatically,
- error cases are handled reproducibly,
- and the tests cover not only the own mock but the real engine and the real Blender process.

---

## Appendix A: Evidence

| Evidence | Path |
|---|---|
| Phase 1 report | `docs/PHASE1_TECHNICAL_ASSESSMENT.md` |
| Environment probe | `artifacts/phase2/probe.json` |
| Batch summary | `artifacts/phase2/runs/batch-summary.json` |
| Individual reports | `artifacts/phase2/runs/*/reports/pipeline-report.json` |
| Manifests | `artifacts/phase2/runs/*/reports/manifest.json` |
| FBX files | `artifacts/phase2/runs/*/mesh/*.fbx` |
| UI screenshot | `artifacts/phase2/screenshots/full_ui_cube_final.png` |
| UI smoke result | `artifacts/phase2/smoke_final.json` |
| Test project | `tests/Ofmt.Tests` |
| Third-party | `docs/THIRD_PARTY_NOTICES.md`, `docs/licenses/` |
| Phase 2.1 report | `docs/PHASE2_1_STABILIZATION.md` |
| Phase 2.1 evidence | `artifacts/phase21/` |

## Appendix B: Reproduction

```text
dotnet build OFMT.slnx -c Release -p:Platform=x64
dotnet test tests/Ofmt.Tests/Ofmt.Tests.csproj -c Release -p:Platform=x64
dotnet run --project src/Ofmt.Cli/Ofmt.Cli.csproj -c Release -- all assets/test
```

UI:

```text
src/Ofmt.App/bin/x64/Release/net10.0-windows10.0.19041.0/win-x64/ofmt.exe --asset assets/test/cube_textured/cube_textured.obj
```

The UI path may vary depending on the solution build; the separately built x64 app build is under `bin/x64/Release/...`.

## Appendix C: Scope Boundaries

- No Fortnite game content, no protected assets, no extraction.
- No modification of the Fortnite client, FnGameProj or anti-cheat.
- No encryption bypass.
- No claim of a UE import without a real UE 4.23 installation.
- Test material is exclusively own, generated material.
