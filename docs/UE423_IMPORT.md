# UE 4.23 – Import Evidence and Blockers

> **Note (repository hygiene):** `artifacts/` is a local working and evidence folder and is not tracked in the Git repository (see `.gitignore`). The files mentioned here are recreated locally by the described runs; the two FBX fixtures needed for tests are under `assets/test/fbx/`.

**Last updated:** 2026-12-12, rechecked in Phase 2.1  
**Status:** blocked; no engine import performed.  
**Valid for:** OFMT Phase 2/2.1, test project `OfmtUE423Test`.

---

## 1. Result

There is **no UE 4.23 installation** on the current machine. The prototype therefore did not perform or simulate the engine import.

The pipeline status remains:

```text
CompletedWithWarnings
ue423.blocked: UE 4.23 is not installed in the checked locations.
The FBX was not imported into an engine.
```

This is explicitly **not** evidence that FBX import works in UE 4.23.

---

## 2. Evidence of the blocker

The following locations were checked:

- `C:\Program Files\Epic Games\UE_4.23`
- `C:\Program Files (x86)\Epic Games\UE_4.23`
- `C:\Program Files\Epic Games\UE_4.23.0`
- `C:\Program Files\Epic Games\UE_4.23.1`
- `D:\Epic Games\UE_4.23`
- `D:\Program Files\Epic Games\UE_4.23`
- the `OFMT_UE423` environment variable
- the Epic registry keys `HKLM\Software\EpicGames\Unreal Engine\4.23` and `HKCU\Software\Epic Games\Unreal Engine\Builds`

Result: none of these sources provides a UE 4.23 editor (`Engine\Binaries\Win64\UE4Editor.exe`, `UnrealEditor.exe` or `UE4Editor-Cmd.exe`).

Other Epic products are installed on the machine, including Fortnite and Rocket League. These are **not a substitute**:

- Fortnite is a protected client and is excluded for this project.
- A modified `FnGameProj` is not the same as a standard UE 4.23 installation.
- The task requires an import into a separate, normal UE 4.23 test project.
- The Fortnite client was not opened, modified or analysed.

The fresh probe run is in `artifacts/phase2/probe.json`; the repeated Phase 2.1 finding is recorded in `artifacts/phase21/ue423_probe.txt`. The registry contains only the Fortnite build; under `C:\Program Files\Epic Games` there are only `Fortnite` and `rocketleague`. Neither is used as a UE 4.23 test environment.

---

## 3. Prerequisites for the real test

1. A licensed **Unreal Engine 4.23** installation (Epic account and suitable licence required).
2. An empty C++ or Blueprint project, for example `OfmtUE423Test`.
3. The four FBX files from `artifacts/phase2/runs/*/mesh/`.
4. The matching PNGs from `artifacts/phase2/runs/*/textures/`.
5. A screenshot or log of the import result.
6. No use of Fortnite content or `FnGameProj`.

Recommended engine version: choose a concrete 4.23 patch version and state it in the report. The version number must not be just "4.23" because patch levels can differ.

---

## 4. Import procedure

### 4.1 Create the project

1. Start UE 4.23.
2. Create a new project `OfmtUE423Test`.
3. Do not use a Fortnite template or `FnGameProj`.
4. Open and save the project once.

### 4.2 Import the FBX

For each model:

1. Create a folder `OfmtTest/<Model>` in the Content Browser.
2. Choose `Import` and import the FBX file.
3. In the FBX import dialog check:
   - `Import Mesh`
   - `Import Materials`
   - Leave `Combine Meshes` **off** at first so material slots stay separate.
   - Leave `Generate Lightmap UVs` **off** at first to avoid creating extra UV channels.
   - Check `Transform Vertex to Absolute` and the axes visually.
4. Confirm the import.
5. Double-click the result and open the Static Mesh.

### 4.3 Expected values

| Model | Triangles | Materials | Expected bounds |
|---|---:|---:|---|
| `cube_textured` | 12 | 1 | 2 × 2 × 2 m → in UE 200 × 200 × 200 UU |
| `multi_material` | 24 | 2 | 3.5 × 1 × 1 m → 350 × 100 × 100 UU |
| `alpha_panel` | 2 | 1 | 2 × 2 × 0 m → 200 × 200 × 0 UU |
| `complex_sphere` | 2,944 | 3 | 3 × 3 × 3 m → 300 × 300 × 300 UU |

The UE unit is centimetres. Whether the Blender FBX export actually meets this expectation is **unverified**. Phase 2.1 reads the FBX `UnitScaleFactor` and normalises the OFMT bounds to metres; Blender re-import of the FBX generated from the test FBX confirms 2 m. The UE import nevertheless remains a separate, open check.

### 4.4 Textures

The PNGs are available separately. The current Blender exporter does not embed them in the FBX.

1. Import the PNGs into the same UE folder.
2. In the imported material, check whether diffuse/normal/opacity were assigned automatically.
3. If not: assign the textures manually and document the state.
4. Check in particular:
   - `T_Alpha_D.png`: transparency and alpha mask.
   - `T_Cube_N.png`: normal map colour space (Non-Color).
   - `T_Cube_D.png`: sRGB.

### 4.5 Check the result

Document the following for each model:

- Import successful: yes/no.
- Static mesh triangles.
- Material count.
- Texture assignment.
- Bounding box / scale.
- Issues (shifted axes, wrong scaling, missing materials).
- Screenshot of the Static Mesh and the Material Editor.

### 4.6 Update the report

Only after all four models have been checked:

1. Add the result to `docs/PHASE2_VERTICAL_PROTOTYPE.md` under "UE 4.23 Compatibility".
2. Do not artificially set the pipeline status to `Success`; the engine check remains separate evidence.
3. Name failed models clearly.
4. Do not invent screenshots or logs.

---

## 5. Known risks

| Risk | Impact | Check |
|---|---|---|
| FBX units | UE imports 100× too large/small | Measure bounds in the Static Mesh |
| Y-up/Z-up | Model lies on the wrong axis | Check view and bounds |
| Material names | UE creates different material slots | Compare material count and names |
| Texture paths | Textures missing in the material | Import PNGs separately and assign them |
| FBX version | UE 4.23 does not accept the Blender FBX standard | Check import dialog and log |
| Re-import | Blender and UE count vertices differently | Use only triangles and bounds as hard criteria |

---

## 6. What the prototype already does

- It detects the absence of UE 4.23 and writes a warning.
- It does not set the status to "successful".
- It checks only UE 4.23 paths and excludes Fortnite paths.
- It creates the FBX files and the associated reports.
- It verifies the FBX files independently with Blender.

## 7. What the prototype does not do

- No start of UE 4.23.
- No automated editor import.
- No UAsset check.
- No statement about UE materials or texture assignment.
- No statement about FnGameProj compatibility.

---

## 8. Acceptance criterion

The UE 4.23 test counts as passed only when:

- a real UE 4.23 installation was used,
- all four FBX files were imported,
- triangles and materials match expectations or deviations are explained,
- the scale is documented,
- and a traceable screenshot/log exists.

Until then the status remains **blocked**.
