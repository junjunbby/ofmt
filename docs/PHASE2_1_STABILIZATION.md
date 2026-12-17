# OFMT – Phase 2.1: Stabilization & Verification

> **Note (repo hygiene):** `artifacts/` is a local working and evidence folder and is not tracked in the Git repository (see `.gitignore`). The files mentioned below are recreated locally by the described runs; the two FBX fixtures needed for tests live under `assets/test/fbx/`.

**Version:** 1.0.0  
**Date:** 2026-12-12  
**Status:** Stabilized prototype; UE 4.23 import remains blocked and **not simulated**.  
**Basis:** Phase 2 vertical prototype, own test assets, local workspace without `.git`.  
**No new module:** All changes are in the existing projects.

---

## 0. Summary

Phase 2.1 addressed the five known weak points:

| Weak point | Result |
|---|---|
| 100× bounds mismatch between Assimp and Blender | Fixed with an explicit FBX unit reader and meter normalization |
| No direct FBX preview | Fixed; local Three.js `FBXLoader` in the existing viewport |
| Viewport controls not tested | UI automation for wireframe/bounds/grid/spin/reset; orbit/zoom via WebView2 input |
| Export button not tested manually | Triggered via UI automation; FBX created and verified with Blender |
| No real UE 4.23 import | Re-checked; **no engine installed**, status remains blocked |

Also fixed:

- Canceling a real Blender export is now reported as `Canceled` instead of an error.
- FBX as a source can be exported again through Blender (OBJ/FBX/glTF import in the export script).
- The viewport texture counter counts material textures even when the image has not loaded yet.
- Geometry comparison converts the Y-up source for the Z-up Blender re-import.

No Fortnite content was used, no engine was installed, and no import results were invented.

---

## 1. Unified Coordinate and Unit System

### 1.1 Canonical System

OFMT uses internally:

- **Unit:** meters
- **Up axis:** Y
- **Handedness:** right-handed
- **Bounds:** world coordinates after import normalization

The source is converted only at the format boundary:

| Source | Handling |
|---|---|
| OBJ | Treated as meters; no automatic scaling |
| GLB/glTF | Treated as meters; no automatic scaling |
| FBX | Read `UnitScaleFactor` and normalize with the meter rule |
| Blender/FBX export | FBX file and Assimp are Y-up; Blender re-import is Z-up; comparison via Y-up→Z-up |
| Three.js viewport | Canonical meters; Y-up |

### 1.2 FBX Rule

```text
Meters = raw value × UnitScaleFactor / 100
```

`UnitScaleFactor` is the FBX value in centimeters per file unit:

- Factor `1` = centimeters → `0.01 m` per unit
- Factor `100` = meters → `1.0 m` per unit
- Missing metadata → `1.0 m` per unit **without automatic scaling**, with a warning

Blender's test cube has `UnitScaleFactor = 1.0` and raw bounds `±100`. It therefore becomes `±1 m` or `2 × 2 × 2 m`. Blender imports the same file as a 2 m cube as well.

### 1.3 New or Changed Types

- `Ofmt.Core.Models.UnitConversion`
  - `FbxMetersPerUnit`
  - `Scale(Vector3)`
  - `Scale(BoundingBox)`
- `Ofmt.Mesh.FbxUnitReader`
  - reads ASCII and binary FBX
  - returns `Found`, `UnitScaleFactor`, `MetersPerUnit`, `Warning`
- `MeshInfo.MetersPerUnit` (default `1.0`)
  - written to the JSON report
  - passed to the viewport as display scale
- `AssimpMeshImporter`
  - normalizes FBX bounds and sets `MetersPerUnit`
  - adds a traceable warning when normalizing or when metadata is missing

The bounds display in the UI now uses `m` instead of `units`.

---

## 2. FBX Preview in the Existing Viewport

**No second render engine** was added. The existing Three.js WebView2 viewport was extended:

- local `vendor/addons/loaders/FBXLoader.js` (Three.js r170)
- dependencies `fflate.module.js`, `NURBSCurve.js`, `NURBSUtils.js`
- import in `viewport.js`
- `loadFbx(payload)` with the same loading, error and progress path as OBJ/GLB/glTF
- applying `payload.scale` before bounds calculation and camera fit
- material mapping and texture counter via the existing Three.js materials
- FBX in `MeshFormatExtensions.CanPreviewInPrototypeViewport`
- FBX in the staged viewport files and in the virtual host

Verified with `artifacts/phase21/fbx_preview/cube_textured.fbx` (copy of the Blender test FBX, textures `T_Cube_D.png` and `T_Cube_N.png` in the same folder):

| Check | Result |
|---|---|
| Mesh geometry | 36 viewport vertices, 12 triangles |
| Material mapping | 1 material, visible diffuse/normal textures |
| Textures | 2 texture maps in the viewport |
| Scaling | Bounds `2 × 2 × 2 m` (not 200 m) |
| Rotation/pose | Cube stands upright; bounds and grid fit |
| Bounding box | `[-1, -1, -1]` to `[1, 1, 1]` in meters |

Screenshot: `artifacts/phase21/fbx_preview_ui.png`.  
Viewport measurement: `artifacts/phase21/controls/cdp_result.json`.

In addition, the non-symmetric `alpha_panel` FBX was run through analysis, Blender export and Blender re-import. The source remains Y-up with `2 × 2 × 0 m`; the Blender inspection is Z-up with `2 × 0 × 2 m`. The run ends without `fbx.bounds_mismatch` with `CompletedWithWarnings`; evidence: `artifacts/phase21/axis_probe2/reports/pipeline-report.json`. The live viewport also reports `2 × 2 × 0 m` (Y-up) for the same FBX, not `2 × 0 × 2`; evidence: `artifacts/phase21/controls/alpha_stats.json`.

**Limitation:** The FBXLoader is tested for static meshes and materials. Animations, skinning, bones and skeletal meshes are not part of this prototype. Textures must be in the FBX source folder or reachable from it; the viewport copies the asset folder, not arbitrary absolute texture paths.

---

## 3. UI Verification

### 3.1 Test Protocol

| Check | Method | Result | Evidence |
|---|---|---|---|
| `Browse model` | UI Automation Invoke | Native Windows `Open` picker opened; the test then terminates the `PickerHost` process | `artifacts/phase21/ui_import_result.json`, `tools/ui_import_test.ps1` |
| Model preview | Real FBX import via `--asset`, then UI | Cube visible, textures visible | `artifacts/phase21/fbx_preview_ui.png` |
| Rotation | WebView2/CDP mouse drag on canvas | Model visibly rotates | `artifacts/phase21/controls/cdp_rotated.png` |
| Zoom | WebView2/CDP mouse wheel | Model visibly gets smaller | `artifacts/phase21/controls/cdp_zoomed.png` |
| Wireframe | Raw UI automation toggle | `Off → On`; wireframe visible | `uia_wireframe_on.png`, `toggle_states.json` |
| Bounds | Raw UI automation toggle | `On → Off`; box disappears | `uia_bounds_grid_off.png` |
| Grid | Raw UI automation toggle | `On → Off`; grid disappears | `uia_bounds_grid_off.png` |
| Spin | Raw UI automation toggle | `Off → On`; model keeps rotating | `uia_spin_on.png` |
| Reset | Raw UI automation Invoke | Camera and bounds/grid back to initial state | `uia_reset_final.png` |
| Export button | Raw UI automation Invoke | Real Blender run, FBX created | `artifacts/phase21/ui_export_final2.json` |
| Progress | Screenshot during export | Status `RUN`, progress bar, "Running FBX export" | `artifacts/phase21/cancel/progress.png` |
| Error output | Broken OBJ without faces | Pipeline `FAIL`, diagnostic "The OBJ file has no faces." | `artifacts/phase21/broken_ui.png` |
| Cancel | Start export, `Cancel job` via UIA | Report `canceled`; UI `WARN`/`Pipeline canceled` | `artifacts/phase21/cancel/canceled.png` |

The toolbar is a WinUI overlay above WebView2. It is not visible in the normal UI Automation control view, but it is reachable through the **RawView** with the AutomationIds `WireframeToggle`, `BoundsToggle`, `GridToggle` and `RotateToggle`. The test uses this raw UI automation, not mouse coordinates.

### 3.2 Export Evidence

The real `EXPORT FBX` button was triggered with the FBX test cube:

```text
Status: completedWithWarnings
FBX: present
Blender: import FBX, export FBX, re-import successful
Triangles: 12
Source: FBX (not OBJ)
```

Result file: `artifacts/phase21/ui_export_final2.json`.  
The warnings are expected: UE 4.23 is blocked and the vertex split `36 → 24` is caused by UV/normal seams.

### 3.3 Cancel

The real `Cancel job` button was triggered during a running Blender export.

- The process runner terminates the process tree.
- `BlenderService` now throws `OperationCanceledException` on `Canceled`.
- `PrototypePipeline` sets `PipelineStatus.Canceled`.
- `MainViewModel.ApplyReport` shows `WARN` instead of `FAIL`, "Export canceled" and "Pipeline canceled".

The corresponding report ends with `"status": "canceled"` and `pipeline.canceled`; evidence: last run `20261212_172854_cube_textured_8bc11d/reports/pipeline-report.json`.

### 3.4 Not Fully Completed

- The native picker was opened, but file selection was not automated to completion. The import path itself is verified via `--asset` and the existing smoke test. Open item for Phase 3: picker automation or an explicit test hook.
- Background selection (`Studio`, `Graphite`, `Blue`) was not checked separately via screenshot; the underlying viewport function exists and is unchanged.
- No mouse coordinates were used on the user desktop because another window had the foreground. Viewport input ran through the local WebView2 debug port; this is real input into the running WebView2 page, but not a physical desktop mouse.

---

## 4. Fixed Bugs and Changes

### 4.1 Units

- `FbxUnitReader` added; ASCII and binary parser; `OriginalUnitScaleFactor` is not confused with the current file factor.
- `UnitConversion` added; one documented meter rule.
- `AssimpMeshImporter` normalizes FBX bounds and sets `MetersPerUnit`.
- `MeshInfo.MetersPerUnit` in report and viewport payload.
- Bounds display in meters.

### 4.2 FBX Preview

- Local FBXLoader and dependencies.
- FBX extension in the viewport host and in preview detection.
- `loadFbx` and display scaling.
- Texture counter fixed: counts map objects by UUID instead of only already loaded `image.src`.

### 4.3 Export and Cancel

- `export_fbx.py` detects the source extension and imports OBJ or FBX; other formats are clearly rejected. The untested glTF export branch was removed.
- `BlenderService` propagates a real cancel as `OperationCanceledException`.
- `PrototypePipeline` returns `Canceled`; UI shows a warning instead of an error.
- A canceled analysis no longer calls the UE probe with a canceled token; the cancel is returned as the result.
- Geometry comparison converts the Y-up source (including FBX) for the Z-up Blender re-import.

### 4.4 UI/Timing

No new null-reference error was reproduced. The existing guards remain active:

- Toggle events are caught via `_viewportReady`.
- WebView2 messages are processed via `TaskCompletionSource` and `ViewportProtocol`.
- Errors from the viewport are shown as a message and not passed on as an unhandled exception.
- The export button is disabled during a run; `Cancel job` is enabled.

The only timeout in the existing log (`16:45:04`, before the Phase 2.1 runs) is an old WebView2 initialization error. The new runs from `17:19` show no further exception, only `Viewport message: ready` and `loaded`.

---

## 5. Regression Tests

### 5.1 Existing Tests

The previous 21 tests remain. Phase 2.1 adds 14 tests; total:

```text
Passed: 35, Failed: 0, Skipped: 0
Duration: 756 ms
```

### 5.2 New Tests

| Test file | Coverage |
|---|---|
| `UnitConversionTests` | FBX factor 1/100/2.54, bounds scaling, real FBX factor, ASCII FBX |
| `ViewportProtocolTests` | `loaded` with bounds, `error`, missing type |
| `PipelineExportTests` | Export error → `Failed`, cancel → `Canceled` |
| `PipelineAnalysisTests` | Canceling analysis returns `pipeline.canceled` and no UE probe crash |
| `AssimpFbxImportTests` | Real Blender FBX: 36/12/1, bounds ±1 m, `MetersPerUnit = 0.01`; alpha panel stays Y-up (2 × 2 × 0) |

Existing tests for OBJ parser, bounding boxes, texture counting, reports and processes continue to run.

### 5.3 Builds

| Build | Result |
|---|---|
| `dotnet build OFMT.slnx -c Release -p:Platform=x64` | 0 warnings, 0 errors, 2.91 s |
| Separate x64 app build | 0 warnings, 0 errors |
| Tests | 35/35 passed |
| UI smoke test (OBJ) | `passed_with_blocked_ue423` |

The earlier app build failed once because a running `Ofmt.App` process locked the DLL. After terminating the process, the build was clean. This is a test procedure issue, not a code error.

---

## 6. Known Limitations

1. **UE 4.23 is not installed.** There is still no real engine import. See `docs/UE423_IMPORT.md`.
2. **Picker selection not automated.** The button opens the picker; the complete file selection was not completed via UIA.
3. **FBX preview is static.** No animation, no skinning, no bones.
4. **FBX textures** are resolved via the staged source folder; absolute paths outside the folder are not part of the test.
5. **Blender remains an external dependency.** Without Blender, no FBX export is possible.
6. **FBX without `UnitScaleFactor`** is treated as meters and warns; this is a deliberate, documented assumption.
7. **No engine/UAsset check.** The prototype creates and verifies FBX, but no UE assets.
8. **No animation/skeletal mesh support.**
9. **No final memory/performance measurement.**

---

## 7. UE 4.23 Status

Re-checked on 2026-12-12:

- Default paths for UE 4.23: not present
- `OFMT_UE423`: empty
- Epic registry: Fortnite build only
- `C:\Program Files\Epic Games`: only `Fortnite` and `rocketleague`
- no UE 4.23 editor executable found

Result: **blocked**. No import was executed or simulated.  
Reproducible instructions and expected check values: `docs/UE423_IMPORT.md`.  
Raw evidence: `artifacts/phase21/ue423_probe.txt`.

---

## 8. Recommendation for Phase 3

1. **Provide a real UE 4.23 environment** and import the four FBX files according to `docs/UE423_IMPORT.md`. Document the result with static mesh bounds, materials, textures and a screenshot.
2. **Make the import picker automatable** (test hook or UI automation ID) so the complete import path is reproducible without manual input.
3. **Make texture loading errors visible**: missing FBX textures should reach the viewport status and diagnostics, not just fail silently in the browser.
4. **Start asset registry and packaging** only after a stable UE import; Phase 2.1 is not an expansion phase.
5. **Animation/skinning** only as a separate, clearly scoped Phase 3 step.
6. **Add picker, background and file error cases** to the UI regression suite.
7. Reuse the unit rule in every new importer (for example PSK/GLTF) and cover it with bounds tests.

---

## Appendix: Evidence

| Evidence | Path |
|---|---|
| FBX preview screenshot | `artifacts/phase21/fbx_preview_ui.png` |
| Export result | `artifacts/phase21/ui_export_final2.json` |
| Progress | `artifacts/phase21/cancel/progress.png` |
| Cancel | `artifacts/phase21/cancel/canceled.png` |
| Error output | `artifacts/phase21/broken_ui.png` |
| Toolbar states | `artifacts/phase21/controls/toggle_states.json` |
| Orbit/zoom | `artifacts/phase21/controls/cdp_result.json` |
| UE 4.23 probe | `artifacts/phase21/ue423_probe.txt` |
| Non-symmetric axis test | `artifacts/phase21/axis_probe2/reports/pipeline-report.json` |
| Alpha viewport bounds | `artifacts/phase21/controls/alpha_stats.json` |
| UI smoke test | `artifacts/phase21/smoke_final.json` |
| Import button/picker | `artifacts/phase21/ui_import_result.json` |
| Build/test logs | `artifacts/phase21/build_final.log`, `artifacts/phase21/tests_final.log` |

The test scripts are under `tools/ui_import_test.ps1`, `tools/ui_export_test.ps1`, `tools/ui_viewport_toggles.ps1`, `tools/ui_cancel_test.ps1`, `tools/viewport_cdp_test.mjs` and `tools/viewport_stats.mjs`. They do not modify project files and are not part of the application.
