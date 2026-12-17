# OFMT – Universal Asset Conversion Pipeline

**Status:** Draft, no implementation  
**Date:** December 12, 2026  
**Scope:** This document describes the planned character and conversion pipeline. It does not change any product code or any Phase 3 file.  
**Working title:** Phase 4 – Universal Character Import

---

## 0. Summary

OFMT should accept a complete asset export folder provided by the user and use it to generate, as automatically as possible, a complete, reopenable character project:

```text
Select a folder or drag it in
  → scan recursively
  → record files, formats and metadata
  → derive relationships and dependencies
  → group character parts, skeleton, materials, textures and animations
  → make uncertainties visible
  → validate and convert
  → write CharacterProject
  → display in Three.js/WebView2
  → optionally export to an Unreal project
```

This is general-purpose asset processing software. It is **not** Fortnite client modification software, not a cosmetic ID resolver, and not a tool for decrypting or extracting protected game files.

### 0.1 Verified technical findings

These findings come from the existing code and from temporary synthetic samples. The samples are not in the repository and do not use game data.

| Finding | Result | Consequence |
|---|---|---|
| AssimpNetter 6.0.6 import formats | 71 formats, including FBX, GLB, glTF, OBJ; **no PSK, PSA or DDS** | PSK/PSA need a dedicated or external path. DDS belongs in the texture pipeline, not the mesh pipeline. |
| Assimp with `Triangulate` on synthetic FBX | 1 mesh, 2 bones, 24 vertex weights, 1 animation, 19 ticks at 24 fps, 3 animation channels | Assimp can provide skeleton and animation data when the data is not removed beforehand. |
| Assimp with `Triangulate \| PreTransformVertices` on the same FBX | 0 bones, 0 weights, 0 animations | Today's `AssimpMeshImporter` removes exactly the data needed for characters. |
| Assimp on synthetic GLB | 1 mesh, 2 bones, 25 weights, 1 animation | GLB is technically plausible as a canonical intermediate format. |
| Assimp GLB export and re-import | Bones and animation preserved; material count in the test changed from 1 to 2 | Every conversion needs an independent check; a successful export alone is not enough. |
| Assimp FBX export and re-import | Bones and animation preserved in the synthetic test | Assimp FBX is possible as an intermediate format, but UE compatibility is **not** proven by it. |
| Magick.NET 15.1.2 | DDS was written and read back as a 16×8 image | DDS can be decoded to PNG for preview. Compressed DDS variants and cubemaps need dedicated tests. |
| Three.js r170 in the local vendor tree | `GLTFLoader` and `FBXLoader` present; `viewport.js` passes only `gltf.scene` for glTF and ignores `gltf.animations` | The existing viewport shows static meshes. For characters it needs a new, additive character viewer with `AnimationMixer`, `SkeletonHelper` and timeline. |
| Blender 5.2 LTS | present; the existing export imports only meshes and exports `object_types={"MESH"}` | The existing Blender path is static. A new armature-aware export is needed for skeletons and animations. |
| UE 4.23 | not installed on this machine | No engine import is claimed. The UE export remains blocked until installation and a real import test. |
| UFMT reference | requires body and head, fixed part types, PSK/PSA, `_D/_M/_N/_S` textures and Fortnite base skeletons | UFMT is a reference for the export contract, not an architecture to adopt and not an asset source. |

### 0.2 Recommendation

1. **First build an honest, testable core:** scanner, dependency graph, character model and project format.
2. **Implement FBX and glTF/GLB as the first complete character paths**, including skeleton, weights, animations and materials.
3. **Reuse OBJ/MTL and the existing texture paths** for static assets.
4. **Read DDS** via Magick.NET and convert it to PNG for preview/UE; always keep the original file.
5. **Enable PSK/PSA only after a dedicated test with licensed fixtures.** Two options:
   - a dedicated defensive reader based on the public chunk specification;
   - an external Blender importer installed by the user, without bundling GPL code.
6. **Use Blender** as an isolated external component for armature-aware FBX export and as an independent verification instance, not as the sole source of truth.
7. **Plan the Unreal export** as a separate, version-bound adapter. Without an installed engine and a real import test, it explicitly remains "not available".

---

## 1. Scope and legal boundaries

### 1.1 Product scope

The pipeline processes only files that the user created themselves or for which they hold a sufficient license. Typical permitted sources are:

- their own Blender/Maya/3ds Max/Substance exports;
- licensed asset packs with FBX, glTF, OBJ, PSK/PSA or texture files;
- their own character projects with material definitions, skeleton metadata and animations;
- free or commercial assets whose license permits further processing.

For each project, the application documents the origin and the license specified by the user. It does not make an automatic license decision. Before import, the user explicitly confirms that they hold the required rights. Without this confirmation, only a scan/report is possible; conversion and project release remain locked.

### 1.2 Explicitly out of scope

- No circumvention of encryption, signing, pak protection or access controls.
- No reading, decrypting, extracting or converting protected Fortnite client files.
- No UAssetAPI/cooked asset/pak/AssetRegistry path for reading game data.
- No automatic downloading of Fortnite assets, cosmetic IDs, icons or skins.
- No bundled Epic/Fortnite assets, skeletons, templates or blueprints.
- No Fortnite-specific base skeleton paths or character templates.
- No execution of scripts from the import folder.
- No claim that an FBX can be imported into Unreal before a real import test with the target version has succeeded.

### 1.3 Blocked formats and paths

The following files are detected but **not parsed** and are listed as blocked in the report:

- `.uasset`, `.uexp`, `.ubulk`, `.pak`, `.sig`, `.utoc`, `.ucas`;
- encrypted or otherwise protected containers;
- files from known game installation directories, especially `FortniteGame/Content/Paks`, `Fortnite/Binaries` and comparable layouts;
- executable files and scripts disguised as assets.

A blocked path is not an "unknown asset" but a clearly documented rejection reason. The existing protection logic in `AssetPathGuard` is retained; the new pipeline adds stricter format and path checks.

---

## 2. Answers to the nine research questions

### 2.1 Which file formats can the software actually process?

**Today, i.e. in Phase 3:**

- Meshes: FBX, OBJ, glTF, GLB – static only.
- Textures: PNG, TGA, JPG, JPEG.
- No skeletons, no animations, no morph targets, no DDS, no PSK, no PSA, no material definitions as a separate asset class.

**After the planned Phase 4:**

| Format | Read | Write | Timing | Note |
|---|---|---|---|---|
| FBX | yes, scene import with bones and animations | yes, armature-aware | 4.2/4.4 | Assimp sample successful; check UE compatibility separately |
| glTF 2.0 | yes, including skins and animations | yes, canonical GLB | 4.2 | Core spec supports skins, animations, morph targets and PBR |
| GLB | yes | yes | 4.2 | Preferred internal preview format |
| OBJ + MTL | yes | yes | existing | static; no skeletons/animations |
| PNG | yes | yes | existing | preview and UE texture |
| TGA | yes | yes, to PNG | existing | original preserved |
| JPG/JPEG | yes | yes, to PNG | existing | original preserved |
| DDS | yes, default DDS verified; BC/cubemap test-gated | yes, as PNG | 4.4 | original preserved; test each compression variant separately |
| PSK | planned | no as primary target | 4.5, gated | dedicated reader or external Blender add-on |
| PSA | planned | no as primary target | 4.5, gated | animations; check skeleton compatibility |
| JSON | yes, schema/size-limited | yes | 4.1 | material, physics, skeleton metadata |
| XML | yes, DTD/entities disabled | yes, reports only | 4.1 | metadata, no script execution |
| unknown | detect and document | no | 4.1 | never silently discard |
| `.uasset`, `.pak`, etc. | detect as blocked only | no | 4.1 | no parser, no bypass path |

Important: The table describes the **planned** feature set. "Planned" is not an implementation claim. Each row gets its own fixture test in Phase 4.

### 2.2 How does UFMT process its character files?

UFMT is a Fortnite-specific reference and is not adopted. The relevant chain is:

1. **Folder layout:** `Meshes/<PartType>/*.psk`, `Textures/`, `Physics/<PartType>/*.json`, lobby animations as `.psa`.
2. **Fixed parts:** `SkinFolderScanner` looks for, among others, `Body`, `Head`, `Faceacc`, `Hat`, `Charm`. Body and head are mandatory; without both, UFMT aborts.
3. **PSK/PSA:** dedicated, simple chunk readers; PSK provides points, faces, materials, bones and weights; PSA provides animation information and keys.
4. **Materials:** `MaterialTextureAssigner` assigns textures based on suffixes `_D`, `_M`, `_N`, `_S` and name/fallback heuristics. This is a Fortnite-specific heuristic, not general PBR reconstruction.
5. **Blender:** PSK/PSA import via a Blender add-on, then FBX conversion; sometimes BetterFBX.
6. **Unreal:** Python import with fixed Fortnite base skeletons and target paths; `FbxImportUI.import_as_skeletal`, `FBXIT_SKELETAL_MESH`, optionally `FBXIT_ANIMATION`.
7. **Additional data:** physics JSON, material JSON, icons, templates, AssetRegistry and pak creation.

Not suitable for OFMT:

- fixed part boundary and mandatory body/head;
- Fortnite skeletons and Fortnite pak paths;
- UAssetAPI and embedded cooked/raw assets;
- `_D/_M/_N/_S` as the only material logic;
- no robust general skeleton compatibility check.

UFMT serves only as an **export contract reference**: which components typically exist in a character export and which order makes sense for conversion and verification.

### 2.3 Which components from external export folders can be adopted?

| Component | Adopt | Handling |
|---|---|---|
| Meshes | yes | FBX/OBJ/glTF/GLB; PSK later; geometry, UVs, normals, material slots |
| Textures | yes | PNG/TGA/JPG/JPEG/DDS; originals unchanged |
| Material definitions | yes, if readable | MTL, glTF materials, FBX materials, JSON/XML metadata |
| Skeletons | yes, if included in the mesh/format | bones, hierarchy, bind pose, weights |
| Animations | yes, if included in the format | FBX/glTF/PSA; bone mapping and compatibility |
| Morph targets/shape keys | only if the importer provides them | otherwise explicitly "not supported", do not report as present |
| Physics metadata | yes, as metadata | JSON/XML; no physics simulation in Phase 4.1–4.4 |
| Icons | yes | as additional images, not as character meshes |
| LODs | yes | grouping and validation, do not count as separate character parts |
| Unknown files | yes, but do not process | copy/register, hashes and reason in the report |
| Blocked files | no | detect, reject, document only |

### 2.4 Which libraries are required?

**Already present and reusable:**

- **AssimpNetter 6.0.6** – scene import for FBX/glTF/GLB/OBJ; scene export for GLB and FBX. The sample shows that bones and animations are preserved without `PreTransformVertices`.
- **Magick.NET 15.1.2** – textures, DDS decoding, PNG output.
- **Three.js r170** – preview, GLTFLoader, FBXLoader, OrbitControls; AnimationMixer and SkeletonHelper exist in Three.js but are not yet used in the existing viewport.
- **Microsoft.Data.Sqlite** – existing SQLite infrastructure; new tables in an additive character database.
- **System.Text.Json / System.Xml.Linq** – metadata, manifests, reports; XML with DTDs and entities disabled.

**Optional, but not needed for the first MVP:**

- **SharpGLTF.Core (MIT)** – if the Assimp GLB writer does not represent materials or skinning reliably enough. It would be used behind the same `ICanonicalSceneWriter` interface, not as a parallel second path. Morph target writing is not automatically guaranteed by it and needs its own test.
- **Blender 5.2 LTS** – external processing and independent verification; not part of the runtime environment.
- **Blender add-on `io_scene_psk_psa`** – **GPL-3.0-or-later**, currently 9.1.3. It must not be bundled into OFMT without a license decision. Initially, only use of a user-installed external Blender instance is permitted. A dedicated PSK/PSA reader is the license-clean alternative but needs fixtures and format variant tests.

**Not required:**

- UAssetAPI, FModel, pak parsers, Fortnite APIs, cosmetic resolvers.
- A new skeleton/animation stack as long as Assimp provides the required data.
- A second Three.js engine; the existing vendor stack is reused.

### 2.5 How do material assignments work?

Not just by file name. The planned order:

1. **Explicit references** from the format: MTL `map_Kd`, glTF `textures`/`images`, FBX texture references, PSK material names, JSON/XML material paths.
2. **Material slot names** from the mesh with candidates for base color, normal, roughness, metallic, specular, opacity, emissive and AO.
3. **Texture channel analysis** with suffix and metadata hints: `_D`, `_BaseColor`, `_Albedo`, `_N`, `_Normal`, `_R`, `_Roughness`, `_M`, `_Metallic`, `_ORM`, `_AO`, `_S`, `_Specular`, `_E`, `_Emissive`, `_O`, `_Opacity`.
4. **Packed maps** only with an explicit hint or a recognized naming convention: ORM = R/AO, G/Roughness, B/Metallic; MRAO variants separately.
5. **Color space assignment:** base color, emissive and the specular color **texture** (RGB) are sRGB; normal, roughness, metallic, AO, specular strength and the specular color factor are linear. Specular color and specular strength are separate channels. This is not a pure name heuristic but a PBR rule.
6. **Confidence and review:** every assignment gets evidence and confidence. Name-only assignments are never confirmed automatically.
7. **User correction:** every automatic assignment can be overridden later; overrides are stored in CharacterProject and applied on reassembly.

The engine reconstructs a **portable PBR material**, not an exact copy of an Unreal shader graph. An Unreal material graph is created only through an explicitly configured master material path; without it, the material remains as a PBR manifest and texture set.

### 2.6 How can skeletal meshes be processed?

- Scene import **without** `PreTransformVertices`; instead `Triangulate` and controlled post-processing.
- Read bones, parent hierarchy, offset/bind matrices, vertex weights, material slots and LODs from the scene graph.
- Build a skeleton fingerprint from bone names, parent indices and quantized bind transforms.
- The validator checks cycles, duplicate names, missing parents, NaN values, weight sums, maximum influences, bind pose, material slots and LOD consistency.
- Compatible skeletons are merged only with explicit, traceable agreement. Incompatible skeletons are never merged silently.
- Retargeting is a separate, explicit user step with bone mapping; no automatic renaming.
- Morph targets are adopted only if the importer actually provides them; otherwise the report says "not supported".

### 2.7 How can animations be processed?

- Read FBX/glTF animations via Assimp: clip name, duration, ticks/sec, channels, keyframes and interpolation.
- PSA later via a dedicated reader or external Blender add-on.
- Check every animation channel against the target skeleton: missing bones are errors or warnings, never renamed automatically.
- Preview with Three.js `AnimationMixer`, timeline, scrubbing, frame selection, speed and `SkeletonHelper`.
- Export as armature-aware FBX or as GLB; then independently re-import and check duration/channels/bones.
- Facial animations, morph target animations and shape key curves are provided for in the data model but implemented only after a working body/skeleton path.

### 2.8 How should character assembly work?

1. Scan and classify all files.
2. Build skeleton clusters.
3. Assign meshes to clusters via skin references, material slots, folders and evidence.
4. Derive roles such as body, head, hair, accessory, custom – without a fixed upper limit and without mandatory body/head.
5. Group LODs, do not count them as additional parts.
6. Bind materials and textures to slots.
7. Assign animations only with a compatible skeleton.
8. Attach physics, icons and metadata via explicit references or traceable evidence.
9. Validate and create **candidates**. In case of ambiguity, do not guess; show a review.
10. Write a CharacterProject only after validation passes.

### 2.9 How must the existing OFMT architecture be extended?

Additively, without changing Phase 3 files:

- `Ofmt.Characters` – domain, scanner, graph, assembly, project, reports.
- `Ofmt.Scene` – scene IR, skeletal/animation import, skeleton validator, canonical scene writer.
- `Ofmt.Conversion` – batch engine, texture/FBX/GLB conversion, verification, Blender bridge, UE adapter.
- `Ofmt.App` – new character workspace UI and a separate character viewport; existing pages remain unchanged.
- `Ofmt.Cli` – new commands `scan`, `assemble`, `convert`, `report`; existing commands remain compatible.

Reused are `Core` models and utilities, `Assets` for hashing/thumbnails, `Mesh` for the static fast path, `Textures` for image checks, `Infrastructure` for process execution, logging and SQLite patterns, as well as the Three.js vendor and the WebView2 staging architecture.

---

## 3. Current state of the OFMT architecture

| Component | Today | Reuse | Limit for characters |
|---|---|---|---|
| `AssetCatalog` | SQLite tables for `assets`, `projects`, `project_roots`, `import_runs` | asset records, search, thumbnails, project assignment | no graph, skeleton, material or animation entities; unknown files are not cataloged |
| `AssetImportService` | hashing, duplicate detection, analysis, thumbnails | hash/dedupe/thumbnail patterns | `DiscoverFiles` filters by supported extensions; do not use it as folder truth for the new scanner |
| `AssetPathGuard` | FBX/OBJ/GLTF/GLB and PNG/TGA/JPG/JPEG; Fortnite protection | path normalization, protection check | no DDS, no material/skeleton/animation classes, no magic detection |
| `AssimpMeshImporter` | `Triangulate \| PreTransformVertices`; animations are discarded | fast path for static assets, bounds, material names | unsuitable for characters; a new scene importer is mandatory |
| `MeshInfo` | static summary: vertices, triangles, UVs, normals, materials, bounds | display and report for static assets | no bones, weights, bind pose, animations, morph targets |
| `CompositeMeshImporter` | OBJ + Assimp, static | OBJ/MTL fast path | no skeletal pipeline |
| `ViewportHost` / `viewport.js` | Three.js, OrbitControls, static OBJ/FBX/GLB/glTF preview; `gltf.animations` is ignored | WebView2, vendor, staging, lighting, picking basics | no AnimationMixer, no SkeletonHelper, no bones/timeline |
| `BlenderService` / `export_fbx.py` | Blender import of OBJ/FBX; export `MESH` only; subsequent FBX check | process execution, timeout, logs, re-import pattern | no armature, no animations, no PSK/PSA |
| `ThumbnailStore` | hash-based PNG thumbnails | character/material/part thumbnails | must be extended with preview scenes and material renderings |
| SQLite infrastructure | short-lived connections, WAL | same technique for the character catalog | no migration of Phase 3 tables in this step |
| Tests | 54 Phase 3 tests, static | test infrastructure, fixtures, build | no skeletal/animation coverage |

**Phase 3 remains unchanged.** The new modules reference the existing projects instead of copying them or changing their database.

---

## 4. Target architecture

### 4.1 Layers

```text
┌──────────────────────────────────────────────────────────────┐
│ Ofmt.App                                                     │
│ Asset Browser · Character Workspace · Review · Preview       │
└───────────────┬───────────────────────────────┬──────────────┘
                │                               │
┌───────────────▼──────────────┐   ┌────────────▼──────────────┐
│ Ofmt.Characters              │   │ Ofmt.Conversion           │
│ Scanner · Graph · Assembly   │   │ Batch · Writer · Verify   │
│ CharacterProject · Reports   │   │ Blender · UE Adapter      │
└───────────────┬──────────────┘   └────────────┬──────────────┘
                │                               │
┌───────────────▼───────────────────────────────▼──────────────┐
│ Ofmt.Scene                                                   │
│ SceneIR · Skeletal Import · Skeleton Validator · Animations  │
│ Material Reconstruction · Canonical GLB/FBX                  │
└───────────────┬──────────────────────────────────────────────┘
                │
┌───────────────▼──────────────────────────────────────────────┐
│ Existing: Core · Assets · Mesh · Textures · Infrastructure   │
└──────────────────────────────────────────────────────────────┘
```

### 4.2 New projects

| Project | Responsibility | References |
|---|---|---|
| `Ofmt.Characters` | file scan, format metadata, relationship graph, character candidates, assembly, project files, reports, **ImportCoordinator** | `Core`, `Assets`, `Scene` |
| `Ofmt.Scene` | `SceneIR`, Assimp scene import, skeleton/animation data, validation, material reconstruction, **sole owner of the canonical writer interfaces and implementations** | `Core`, `AssimpNetter`, `Magick.NET` |
| `Ofmt.Conversion` | batch jobs, progress, cancellation, texture conversion, verification, Blender/UE bridges; **calls the writers from `Scene` and does not implement them itself** | `Core`, `Scene`, `Infrastructure` |
| `Ofmt.App` (extension) | character workspace, review UI, dedicated character viewport | `Characters`, `Conversion` |
| `Ofmt.Cli` (extension) | headless scan/assembly/conversion for tests and automation | `Characters`, `Conversion` |

None of these extensions changes Phase 3 files. The existing asset browser remains the entry point; the new character action will be added later as an additive feature.

### 4.3 State model of an import

```text
Received
  → Scanned
  → Classified
  → Graphed
  → Grouped
  → Validated
      ├── Phase 4.2: SourceProjectReady (source + preview only, Converted empty)
      └── Phase 4.4+: Converted → Verified → ProjectReady

Error branches:

  ReviewRequired   (ambiguous or incomplete assignment)
  Blocked          (disallowed format/path)
  Failed           (parser, validation or conversion error)
  Canceled
```

Every transition is logged with timestamp, count, duration and error code. `SourceProjectReady` is a deliberately limited intermediate state for Phase 4.2: source and preview are usable, but there is no verified `Converted/`. A complete CharacterProject becomes visible only at `ProjectReady`; incomplete intermediate states remain as a scan session, but not as a finished CharacterProject.

#### Who owns the flow?

| Responsibility | Owner | Rule |
|---|---|---|
| Find files, check paths, hash, find duplicates | additive `FileInventoryService` in `Ofmt.Assets` | uses the existing `FileHasher` and `AssetPathGuard`; does not replace any Phase 3 file |
| Detect format, metadata and graph | `Ofmt.Characters` | scanner classifies; inventory provides only files and hashes |
| Import state machine and transaction | `CharacterImportCoordinator` in `Ofmt.Characters` | sole owner from `Received` to `ProjectReady`; no UI code sets states |
| Scene IR, validation, canonical writer | `Ofmt.Scene` | `ICanonicalSceneWriter` and implementations live exclusively here |
| Batch, conversion, verification | `Ofmt.Conversion` | creates jobs and calls `ICanonicalSceneWriter`; never writes a finished project directly |
| Write project files | `CharacterProjectStore` in `Ofmt.Characters` | only after validation passes; atomic finalization |
| Display | `Ofmt.App` | observes progress and review state; does not change domain state |

The coordinator owns the transaction. If a phase fails, it marks the scan session as `Failed` or `ReviewRequired` and removes a temporary project. `Converted/` is filled by the conversion engine only from Phase 4.4 onward; until then it stays empty.

---

## 5. Format strategy in detail

### 5.1 FBX

**Roles:** static meshes, skinned meshes, skeletons, animations, morph targets, embedded/external material and texture references.

**Reading:**

- Assimp `ImportFile` with `Triangulate`; **no** `PreTransformVertices`.
- Read scene graph, meshes, bones, offset matrices, animation stacks and materials.
- Read FBX units through the existing `FbxUnitReader` and store them in SceneIR.
- Take axes and forward/up from metadata; missing values become a warning.
- Extract embedded textures only if the parser provides the bytes losslessly; otherwise mark them as `not-extractable` instead of pretending they are present.
- Animation takes: record names, duration, ticks/sec and channels; validate missing target bones.

**Writing:**

- Primary: armature-aware FBX via a new Blender script path.
- Fallback: Assimp FBX export, only after a successful UE import check.
- No `object_types={"MESH"}` for characters; armature and mesh must be exported together.
- No silent reduction of bone count or weights.

**Risks:** FBX versions, units, axes, different animation takes, broken weights, material loss. Each of these properties needs a fixture.

### 5.2 glTF 2.0 / GLB

**Roles:** canonical preview format, skin/animation/morph transport, PBR materials.

**Reading:**

- Validate GLB header and JSON chunk; resolve external `.bin` and image paths only within the import root.
- Evaluate `skins`, `animations`, `meshes`, `materials`, `textures`, `images`, `nodes`, `scenes`.
- PBR: `baseColorTexture`, `metallicRoughnessTexture` (G=Roughness, B=Metallic), `normalTexture`, `occlusionTexture` (R=AO), `emissiveTexture`, `alphaMode`, `alphaCutoff`.
- Specular only via `KHR_materials_specular`: `specularTexture` is in the alpha channel (strength, linear); `specularColorTexture` is in RGB and is **sRGB**. Without this separation, specular color is incorrectly treated as linear.
- Adopt extensions only if the loader supports them; unknown required extensions block conversion with a clear message.
- Draco/KTX2/meshopt only with an explicitly available decoder; otherwise do not report them as supported.

**Writing:**

- GLB as the canonical exchange and preview format.
- Use the Assimp GLB writer first; if material duplicates or skin deviations fail verification, reimplement `ICanonicalSceneWriter` with SharpGLTF.Core (MIT).
- No unnecessary merging of meshes or material slots.
- After writing, always re-import independently.

### 5.3 OBJ + MTL

- The existing static path is retained.
- Read MTL references (`map_Kd`, `map_Bump`, `map_Ns`, `map_d`) as explicit material evidence.
- No skeletons, animations or morph targets.
- An OBJ character is a static character and is marked as such; animations are then unavailable.

### 5.4 PSK

- ActorX chunk format: `ACTRHEAD`, points, wedges, faces, materials, reference bones, influences.
- 64-byte names, little-endian, fixed-size material and bone records.
- Read defensively: chunk boundaries, counts, size overflows, maximum permitted values, no blind allocation.
- Support only variants that are tested. PSKX/extra-UV/normal variants require dedicated parsers and fixtures.
- No silent padding of missing bones or weights.

### 5.5 PSA

- `ANIMHEAD`, bone list, `AnimInfo`, `QuatAnimKey`.
- Check every animation against the assigned PSK skeleton.
- Derive the time base from `AnimRate`, `NumRawFrames` and key time; tolerate rounding errors but report them.
- A PSA without a matching PSK is a missing dependency, not a standalone character file.

### 5.6 Textures

- Read PNG/TGA/JPG/JPEG as before.
- Read DDS via Magick.NET; output as PNG for preview and UE.
- Never overwrite the original file, never recompress unnecessarily.
- So far only a simple DDS has been verified (16×8, Magick.NET write/read). BC1/BC3/BC5/BC7, DX10 headers, cubemaps, arrays and volume textures are **target/test cases, not yet enabled**. Each variant needs its own fixture; until then the status is `test-gated`, not `supported`. Cubemaps/arrays/volumes are detected and reported as "not supported", not incorrectly treated as 2D.
- Store alpha, resolution, color space and hashes in the manifest.
- No automatic upscaling, no silent downscaling.

### 5.7 JSON/XML

- JSON with size, depth and token limits; no uncontrolled deserialization of arbitrary types.
- XML with `DtdProcessing = Prohibit`, `XmlResolver = null`; no external entities.
- Schemas only for known profiles (material, physics, skeleton metadata); unknown keys are preserved as `extras`.
- Do not execute scripts, macros or URLs from metadata.

---

## 6. Domain model

The following model is a draft, not an already implemented API.

```csharp
enum AssetClass
{
    Mesh, Texture, Material, Skeleton, Animation,
    Physics, Icon, Metadata, Unknown, Blocked
}

enum PartRole
{
    Body, Head, Hair, FaceAccessory, UpperBody, LowerBody,
    Hands, Feet, Tail, Attachment, Custom, Unknown
}

enum RelationKind
{
    UsesTexture, UsesMaterial, UsesSkeleton, ContainsBone,
    AnimatesSkeleton, HasLod, HasPhysics, HasIcon, ReferencesFile
}

enum RelationState
{
    Confirmed, Probable, Ambiguous, Missing, Rejected
}

sealed record Evidence(
    string Kind,          // parser-reference, material-slot, skeleton-hash, folder-token, image-analysis, ...
    string Value,
    double Strength,      // 0..1, traceable
    string Source);       // file + JSON pointer/chunk/offset

sealed record AssetNode(
    string Id,
    string SourcePath,
    string? Sha256,              // null for a non-extractable embedded asset
    long SizeBytes,
    AssetClass Class,
    string? Format,
    bool IsEmbedded,
    string? ParentAssetId,
    string? Fragment,
    string? MaterializedPath,
    string ExtractionState,      // file, sidecar, extracted, not-extractable
    string? License,
    string Provenance,           // user-supplied, licensed, unknown
    IReadOnlyDictionary<string, string> Metadata,
    IReadOnlyList<Evidence> Evidence);

sealed record AssetRelation(
    string FromId,
    string ToId,
    RelationKind Kind,
    double Confidence,
    RelationState State,
    IReadOnlyList<Evidence> Evidence);

sealed record BoneInfo(
    int Index,
    string Name,
    int ParentIndex,
    Matrix4x4 BindWorld,
    Matrix4x4 Offset);

sealed record SkeletonInfo(
    string Id,
    IReadOnlyList<BoneInfo> Bones,
    string Fingerprint,
    string Unit,
    string AxisConvention);

sealed record AnimationClip(
    string Id,
    string Name,
    double DurationSeconds,
    double TicksPerSecond,
    int ChannelCount,
    int KeyframeCount,
    string? TargetSkeletonId,
    IReadOnlyList<string> Warnings);

sealed record MaterialChannel(
    string Name,          // BaseColor, Normal, Roughness, Metallic, SpecularStrength, SpecularColor, Opacity, Emissive, AO
    string? TextureId,
    Vector4? Factor,
    string ColorSpace,    // srgb or linear
    double Confidence,
    IReadOnlyList<Evidence> Evidence);

sealed record CharacterPart(
    string Id,
    PartRole Role,
    IReadOnlyList<string> MeshIds,
    string? SkeletonId,
    IReadOnlyList<string> MaterialIds,
    IReadOnlyList<string> LodMeshIds,
    double Confidence,
    RelationState State);

sealed record CharacterCandidate(
    string Id,
    string Name,
    IReadOnlyList<CharacterPart> Parts,
    string? SkeletonId,
    IReadOnlyList<string> AnimationIds,
    IReadOnlyList<string> PhysicsIds,
    IReadOnlyList<string> IconIds,
    double Confidence,
    IReadOnlyList<string> BlockingIssues);
```

IDs are derived from content and stable path segments, not from the order in the folder. A repeated scan of the same content should produce the same IDs as long as there is no structural change.

### 6.1 SceneIR – authoritative intermediate state

`SceneIR` is the central, low-loss representation between import and conversion. `MeshInfo` remains the static summary for the asset browser and is **not** extended into the character model. The SceneIR is stored as `Dependencies/scene-ir.json` and kept derivable from the canonical GLB.

```csharp
sealed record SceneDocument(
    string Id,
    string SourceAssetId,
    string Unit,
    string AxisConvention,
    IReadOnlyList<SceneNode> Nodes,
    IReadOnlyList<MeshData> Meshes,
    IReadOnlyList<SkeletonData> Skeletons,
    IReadOnlyList<MaterialData> Materials,
    IReadOnlyList<AnimationData> Animations,
    IReadOnlyList<PhysicsMetadata> Physics);

sealed record SceneNode(
    string Id, string Name, string? ParentId,
    Vector3 Translation, Quaternion Rotation, Vector3 Scale);

sealed record MeshData(
    string Id, string Name,
    IReadOnlyList<Vector3> Positions,
    IReadOnlyList<Vector3>? Normals,
    IReadOnlyList<Vector2>? TexCoords,
    IReadOnlyList<int> Indices,
    IReadOnlyList<SubMesh> SubMeshes,
    SkinData? Skin,
    IReadOnlyList<MorphTarget> MorphTargets,
    Bounds Bounds,
    LodInfo? Lod);

sealed record SubMesh(
    int IndexOffset, int IndexCount,
    int MaterialSlot, string MaterialSlotName);

sealed record SkinData(
    string SkeletonId,
    IReadOnlyList<VertexInfluences> Vertices);

sealed record VertexInfluences(
    int VertexIndex,
    IReadOnlyList<BoneWeight> Weights);

sealed record BoneWeight(int BoneIndex, float Weight);

sealed record SkeletonData(
    string Id, string Name,
    IReadOnlyList<BoneInfo> Bones,
    string Fingerprint, string TopologyHash);

sealed record MorphTarget(
    string Name,
    IReadOnlyList<Vector3> PositionDeltas,
    IReadOnlyList<Vector3>? NormalDeltas,
    IReadOnlyList<Vector3>? TangentDeltas);

sealed record LodInfo(int Level, string LogicalMeshName, string? ParentMeshId);

sealed record MaterialData(
    string Id, string Name,
    IReadOnlyList<MaterialChannel> Channels,
    string AlphaMode, double AlphaCutoff,
    IReadOnlyDictionary<string, string> Extras);

sealed record AnimationData(
    string Id, string Name, double DurationSeconds,
    double TicksPerSecond,
    IReadOnlyList<AnimationTrack> Tracks,
    IReadOnlyList<string> Warnings);

sealed record AnimationTrack(
    string TargetNode, string? TargetBone,
    string Interpolation,
    IReadOnlyList<Keyframe> Keys);

sealed record Keyframe(
    double TimeSeconds,
    Vector3? Translation,
    Quaternion? Rotation,
    Vector3? Scale,
    IReadOnlyList<float>? MorphWeights);

sealed record PhysicsMetadata(
    string Id, string SourceAssetId,
    string Kind,                 // body, collider, joint, cloth, metadata-only
    string? TargetBone,
    string SupportStatus,        // supported, metadata-only, unsupported
    IReadOnlyDictionary<string, string> Data,
    IReadOnlyList<string> Warnings);
```

Rules:

- Meshes are not merged unnecessarily; SubMeshes keep their material slot assignment.
- Skin weights remain per vertex; the target profile (4 or 8 influences) is applied and validated only during conversion.
- Animations store real tracks and keys, not just counts. `AnimationClip` from the domain model is the summary; `AnimationData` is the payload.
- Morph targets are created only if the importer provides real deltas.
- In Phase 4.1–4.4, physics remains **metadata**. There is no simulation and no invented physics asset creation.
- The SceneIR does not contain file paths as truth; assets are referenced by IDs.

### 6.2 Embedded sub-assets and materialization

Skeletons, materials, animations and textures can be embedded in an FBX/glTF/PSK file. They are modeled as logical `AssetNode`s even if they do not have their own file:

```text
embedded:<parentSha256>:<class>:<stableFragmentNameOrIndex>
```

Additional fields on `AssetNode`:

```csharp
bool IsEmbedded;
string? ParentAssetId;
string? Fragment;            // e.g. skeleton:0, animation:Idle, material:Body
string? MaterializedPath;    // path in the project if written as sidecar/file
string ExtractionState;      // sidecar, extracted, not-extractable
```

Materialization:

- The parent file remains unchanged in `Source/Meshes/`.
- An embedded skeleton gets a sidecar `Source/Skeletons/<id>.json` with bones, bind pose, fingerprint and `embeddedFrom`.
- An embedded material gets `Source/Materials/<id>.json` with channels, sources and `embeddedFrom`.
- An embedded animation gets `Source/Animations/<id>.json` with tracks/keys and `embeddedFrom`; the original animation also remains in the parent FBX/GLB.
- An embedded texture is extracted as a binary file only if the parser provides the bytes losslessly (`Source/Textures/embedded/<id>.<ext>`); otherwise it remains `not-extractable` and is reported as a missing dependency.
- **No** FBX/GLB binary parts are invented that the source parser does not provide.
- `Sha256` of a sidecar is the hash of the sidecar content, not of the parent file. The parent relationship is stored in `ParentAssetId` and `Fragment`.

The report counts files and logical assets separately: `files.*` comes from the inventory, `meshes.found`/`materials.found` etc. count logical assets including embedded sub-assets. `meshes.files` and `materials.embedded` make the difference visible.

---

## 7. Automatic Asset Scanner

### 7.1 Flow

1. **Intake:** folder or multi-selection; treat source folders as read-only; target project separately.
2. **Enumerate:** recursively, deterministically sorted; record files and directories with errors; do not silently omit hidden/systemic files, but record them with a reason.
3. **Probe:** magic bytes, header, extension and optionally a parser probe. The extension is only a hint.
4. **Hash:** SHA-256 and size; group exact duplicates.
5. **Metadata:** format-specific parsers; extract references and asset IDs.
6. **Classify:** AssetClass, format, role, support status.
7. **Graph:** nodes and edges with evidence; missing targets as `Missing`.
8. **Report:** every discovered path gets an entry; nothing disappears.

#### Shared inventory instead of a second scanner

File discovery, path validation, hashing and duplicate detection are encapsulated in an additive `FileInventoryService` in `Ofmt.Assets`. It uses the existing `FileHasher` and `AssetPathGuard`; existing Phase 3 files are not changed. The new character scanner consumes the inventory and adds only classification, metadata and graph. This avoids two independent hash/dedupe implementations.

### 7.2 File detection

Check at least:

| Format | Signature / detection |
|---|---|
| FBX | `Kaydara FBX Binary  \0` or ASCII header |
| glTF | JSON with `asset.version` |
| GLB | `glTF` magic, version, chunk lengths |
| OBJ | text structure with `v`, `f`, `mtllib` |
| MTL | text structure with `newmtl`, `map_*` |
| PNG | `89 50 4E 47 0D 0A 1A 0A` |
| JPEG | `FF D8 FF` |
| DDS | `DDS ` |
| TGA | no reliable magic; footer/header and parser probe |
| PSK | `ACTRHEAD` |
| PSA | `ANIMHEAD` |
| JSON | UTF-8/UTF-16 text with a valid root |
| XML | XML declaration/parse |
| ZIP | `PK\x03\x04` – in Phase 4.1 **not** unpacked automatically |
| UAsset/Pak | blocked; do not parse |

### 7.3 Metadata and references

- **FBX:** header version, units, axes, material names, texture paths, animation stacks, bones, morph targets (as far as Assimp provides them).
- **glTF/GLB:** buffer/image references, material slots, skins, animation names, node names, extensions, `extras`.
- **OBJ/MTL:** `mtllib`, `usemtl`, `map_*`, material parameters.
- **PSK:** material names, bone names, bone hierarchy, weights, reference pose.
- **PSA:** animation name, group, bone list, frame/time data.
- **Textures:** dimensions, alpha, format, color space hint, DDS compression format.
- **JSON/XML:** known keys only; unknown data remains as `extras`.

### 7.4 Duplicates

- Exact duplicates: same SHA-256 and same size.
- No deleting, no overwriting. One canonical node is determined; all paths remain in the graph and in the report.
- Similar but non-identical files (different compression, different metadata) are listed as "near duplicate" and not merged automatically.
- Textures with the same image content but different color reduction are not automatically considered identical.

### 7.5 Unknown and blocked files

Every unknown file gets:

- path, size, SHA-256;
- detected signature or "no signature";
- reason for non-support;
- optionally a preview hint (only if safely readable);
- status `Unknown`, never `Ignored`.

Blocked files additionally get the reason `protected-format`, `protected-path` or `unsafe-content`. They are not passed to conversion.

### 7.6 Limits and security

- Maximum recursion depth, file count and file size are configurable; defaults are documented.
- Do not follow symlinks, junctions and reparse points; record them as a warning.
- Support long Windows paths; check path normalization and root containment.
- Do not automatically unpack archives (ZIP bombs, zip slip). Archives are only "unknown" in Phase 4.1, optionally with a safe extractor later.
- Do not execute any file from the import folder.
- No network access during scanning.
- Cancellation at any file; no half-finished projects.

### 7.7 Dependency Graph

Stored as JSON in the project and optionally as a SQLite index:

```json
{
  "schemaVersion": "1.0",
  "nodes": [
    { "id": "mesh:...", "path": "Source/Meshes/Body.fbx", "class": "Mesh" },
    { "id": "tex:...", "path": "Source/Textures/Body_D.png", "class": "Texture" },
    { "id": "skel:...", "path": "Source/Meshes/Body.fbx#skeleton", "class": "Skeleton" }
  ],
  "edges": [
    {
      "from": "mesh:...",
      "to": "tex:...",
      "kind": "UsesTexture",
      "state": "Confirmed",
      "confidence": 0.97,
      "evidence": [
        { "kind": "parser-reference", "value": "materials[0].baseColorTexture", "strength": 0.98, "source": "Body.fbx" }
      ]
    }
  ]
}
```

Every edge is traceable. An edge without evidence is invalid; it is not written. Graph validation additionally checks for missing targets, cycles and duplicate edges and reports them as a review or error case.

---

## 8. Relationship inference and confidence

### 8.1 Evidence weights

| Evidence | Base weight | Note |
|---|---:|---|
| Explicit parser reference | 0.98 | e.g. glTF texture index, MTL path |
| Skeleton fingerprint | 0.95 | name/hierarchy/bind-pose hash |
| Exact material slot name | 0.88 | mesh slot to material name |
| Asset ID/metadata ID | 0.90 | only if actually present in the format |
| Unique folder/file name | 0.65 | never sufficient on its own |
| Folder neighborhood | 0.55 | supporting only |
| Image analysis (alpha, normal distribution) | 0.50 | supporting only |
| Fuzzy name similarity | 0.45 | suggestion only |

### 8.2 Combination

```text
base = max(evidence.strength × evidence.weight)
corroboration = min(0.12, 0.04 × (number of distinct strong evidence kinds - 1))
conflictPenalty = 0.20 × number of conflicting strong relations
score = clamp(base + corroboration - conflictPenalty, 0, 0.99)
```

Thresholds:

- **Confirmed:** `score >= 0.85` and no conflicts.
- **Probable:** `0.65 <= score < 0.85`; adopt automatically, but list as a review note in the report.
- **Ambiguous:** `0.45 <= score < 0.65`; review required.
- **Rejected:** `< 0.45`; do not adopt.

Additional hard rules:

- A relationship based solely on file names reaches at most 0.65 and is therefore never confirmed automatically.
- Two candidates within 0.08 are considered ambiguous.
- Skeleton compatibility is a gate, not a confidence: a high name score must not override an incompatible skeleton.
- Material/texture assignments with a conflict between an explicit reference and channel analysis are resolved in favor of the explicit reference and reported as a warning.

### 8.3 Example

`Body.fbx` contains a skeleton `Root/Hips/Spine`, a material slot `Body`, and references `Body_D.png`. `Body_N.png` also exists in the same folder:

- Mesh → skeleton: explicit skin reference + skeleton fingerprint = confirmed.
- Mesh → `Body_D.png`: material slot and parser reference = confirmed.
- Mesh → `Body_N.png`: folder/name proximity only = probable, review note.
- `Body_M.png` with no material reference and no channel hint = ambiguous; do not automatically assign it as metallic.

---

## 9. Character Detection and Assembly Engine

### 9.1 No fixed part boundary

A character consists of **at least one mesh**. If the mesh is skinned, a consistent skeleton is required. Body and head are recommended, but not mandatory. The number of parts is unlimited. Roles are hints, not a closed enumeration.

### 9.2 Skeleton clusters

1. Collect all skeletons from scene data and metadata.
2. Compute the fingerprint.
3. Equal fingerprints = one cluster.
4. Different names with the same topology = separate cluster with `topology-only`; explicit mapping required.
5. Different bind poses = separate cluster; never mix them silently.

### 9.3 Mesh assignment

Priority:

1. Skin reference in the mesh (bones/weights).
2. Skeleton fingerprint.
3. Explicit material/metadata reference.
4. Folder and name context.
5. Geometry/bounds proximity only as weak support.

A mesh without a skeleton can be a rigid attachment. It is marked as `unskinned` and attached to a character only if there is an explicit reference or strong, traceable evidence.

### 9.4 Roles

Roles are derived from several signals:

- folder names (`Body`, `Head`, `Hair`, `Accessory`, `Weapon`, ...);
- mesh/material names;
- position and bounds relative to the skeleton;
- slot names;
- optional user profiles.

The token list is configurable and can be extended across languages. An unknown part remains `Unknown` but is not discarded. There is no rule of "at most N parts".

### 9.5 LODs

LOD patterns:

- `_LOD0`, `_LOD1`, `.LOD1`, `_0`/`_1` only with unambiguous context;
- same logical base name;
- same skeleton and compatible material slots;
- overlapping bounds.

LODs are combined into one CharacterPart. LOD0 is the preview; further LODs remain in the project and in the report. An LOD must not appear as an additional body or as a separate character part. Conflicting LOD assignments are marked as ambiguous.

### 9.6 Assembly algorithm

```text
1. Load scan result and graph.
2. Build skeleton clusters.
3. Assign skinned meshes to clusters.
4. Keep unskinned meshes as candidates for attachments.
5. Infer roles; mark conflicts.
6. Build LOD groups.
7. Bind materials and textures to slots.
8. Check animations against clusters and assign them.
9. Attach physics/icons/metadata via explicit references.
10. Build character candidates; do not force a single character immediately.
11. Validate: geometry, skeleton, materials, dependencies.
12. Select the best candidate only if validation passes and confidence is sufficient.
13. Otherwise show the review state with alternatives and evidence.
```

### 9.7 Multiple characters in one folder

One export folder can contain multiple characters. The engine builds multiple candidates and shows them separately. It must not force all meshes into one character. The user can select a candidate or create all of them as separate projects.

### 9.8 Minimum criteria for a CharacterProject

- at least one mesh with valid geometry;
- for skinned meshes: valid skeleton and plausible weights;
- material slots present or explicitly documented as missing;
- no blocked files in the character set;
- no unresolved hard dependencies (a missing texture is a warning; a missing skeleton for a skinned mesh is an error);
- conversion and verification successful.

A project with warnings is allowed if the warnings are visible and core functionality is usable. A project with silent errors is not allowed.

---

## 10. Material reconstruction

### 10.1 Channels

| Channel | Sources | Color space | Packing |
|---|---|---|---|
| Base Color | explicit reference, `_D`/`_BaseColor`/`_Albedo`, material factor | sRGB | separate |
| Normal | `_N`/`_Normal`, glTF `normalTexture` | linear | RGB |
| Roughness | `_R`/`_Roughness`, glTF G channel | linear | ORM G |
| Metallic | `_M`/`_Metallic`, glTF B channel | linear | ORM B |
| Specular Strength | `_S`/`_Specular`, glTF `KHR_materials_specular.specularFactor`/`specularTexture` (A) | linear | separate/extension |
| Specular Color | `_SpecularColor`, glTF `specularColorFactor`/`specularColorTexture` (RGB) | **texture sRGB; factor linear** | separate/extension |
| Opacity | alpha channel, `_O`/`_Opacity`, `alphaMode` | sRGB for color components only | alpha |
| Emissive | `_E`/`_Emissive`, glTF `emissiveTexture` | sRGB | RGB + factor |
| AO | `_AO`/`_Occlusion`, glTF R channel | linear | ORM R |

### 10.2 Reconstruction steps

1. Read material definition and slots.
2. Bind explicit texture references.
3. Suggest missing channels via name/metadata hints.
4. Detect packed maps and unpack them only with solid evidence.
5. Set color space and alpha mode.
6. Report missing information as a warning; do not output a placeholder texture as a real asset.
7. Write portable PBR material.
8. Render a preview and allow user corrections.

#### Image analysis as supporting evidence

Channel analysis is not a replacement for material semantics. It provides only hints with a maximum weight of 0.50 and is never considered confirmed on its own:

- **Alpha:** share of pixels with alpha < 0.99, distribution and edge regions. An alpha channel in a base color texture does not automatically mean opacity; `alphaMode` and the material reference decide.
- **Normal map:** blue dominance and typical RGB distribution of a tangent-space normal map; R/G near 0.5, B mostly high. A flat or incorrectly encoded image is not adopted as a normal map.
- **Grayscale:** channel variance and correlation for roughness/metallic/AO candidates. A gray image is not automatically roughness without a slot/metadata hint.
- **Constant maps:** low variance and few distinct values; report as a factor candidate, do not invent a texture.
- **Packed maps:** channel distribution and explicit ORM/MRAO hints. R/G/B are separated only with solid evidence; the preview shows the suggestion, the overrides remain editable.
- **Color space:** is not guessed from pixel averages. The semantics of the channel (base color/emissive/specular color = sRGB; normal/roughness/metallic/AO/specular strength = linear) determine the treatment.

Thresholds are configurable and documented as evidence in the report. An image with striking statistics but no material reference remains a candidate for review, not an automatic assignment.

### 10.3 Portable PBR material

The internal material contains at minimum:

```json
{
  "name": "Body",
  "baseColor": { "texture": "tex:...", "factor": [1, 1, 1, 1], "colorSpace": "srgb" },
  "metallicRoughness": { "texture": "tex:...", "metallicFactor": 1.0, "roughnessFactor": 1.0 },
  "normal": { "texture": "tex:...", "scale": 1.0 },
  "occlusion": { "texture": "tex:...", "strength": 1.0 },
  "emissive": { "texture": "tex:...", "factor": [0, 0, 0] },
  "specular": {
    "strength": { "texture": "tex:...", "factor": 0.5, "colorSpace": "linear" },
    "color": { "texture": "tex:...", "factor": [1, 1, 1], "colorSpace": "srgb" }
  },
  "alphaMode": "OPAQUE",
  "alphaCutoff": 0.5,
  "extras": { "source": "Body.mtl", "confidence": 0.91 }
}
```

`colorSpace` in this example refers to the **texture**. Factors are stored linearly regardless; in glTF, `specularColorFactor` is also interpreted linearly.

### 10.4 User corrections

Overrides are stored separately from the sources, for example `Materials/overrides.json`:

```json
{
  "schemaVersion": "1.0",
  "overrides": [
    {
      "materialId": "mat:...",
      "channel": "Roughness",
      "textureId": "tex:...",
      "reason": "User correction",
      "updatedUtc": "2026-12-12T00:00:00Z"
    }
  ]
}
```

Overrides are applied on every reassembly. Sources and automatic assignments remain traceable; the user decision wins but is reported explicitly.

### 10.5 Preview

- PBR lighting with key/rim/fill and a neutral environment.
- Base color, normals, roughness/metallic, AO, emissive and alpha visible.
- Material list with channel status: automatic, probable, ambiguous, missing.
- Channel editor: choose texture, change factor, confirm color space/packing.
- No claim of "correct", only visible evidence and preview.

---

## 11. Skeletal mesh pipeline

### 11.1 Import

A new `AssimpSceneReader` replaces the static importer for characters:

```text
ImportFile(path, Triangulate)
  → Scene.Meshes
  → Mesh.Bones / Bone.VertexWeights / Bone.OffsetMatrix
  → Scene.RootNode / Node.Children
  → Scene.Animations
  → Mesh.MaterialIndex / Scene.Materials
```

`PreTransformVertices` is forbidden for characters because it removed bones, weights and animations in the test. `JoinIdenticalVertices` is not used by default because it can change topology and skin data.

### 11.2 Skeleton fingerprint

```text
canonicalBones = Bones
  .OrderBy(ParentIndex, then Index)
  .Select(b => new {
      name = NormalizeName(b.Name),
      parent = b.ParentIndex,
      bind = Quantize(b.BindWorld, 1e-4)
  })

fingerprint = SHA256(JsonSerializer.Serialize(canonicalBones))
```

Additionally store:

- bone count;
- root count;
- maximum depth;
- names of the roots;
- bind pose unit and axes;
- topology hash without names (`topologyHash`).

### 11.3 Skeleton Validator

Errors that block conversion:

- no bones on a skinned mesh;
- cycle in the hierarchy;
- parent index out of range;
- duplicate bone names;
- NaN/Infinity in bind pose or weights;
- weight sum per vertex outside tolerance;
- vertex references a bone index outside the skeleton;
- bone count exceeds the configured target profile;
- LODs use a different skeleton;
- bind pose is not invertible.

Warnings:

- bone without weights;
- weight sum slightly normalized;
- more than the target profile of influences, but below the hard limit;
- missing material slots;
- missing normals/UVs;
- skeleton without a root bone;
- bones with identical names in different branches.

Automatic fixes are allowed but always reported: normalize weights, remove zero weights, do not delete redundant bones. Anything that changes semantics needs a user decision.

### 11.4 Compatibility

Three levels:

1. **Exact:** same fingerprint.
2. **Named mapping:** same bone names and parent relationships, but different bind transforms within a tolerance.
3. **Topology only:** same hierarchy, different names; requires explicit mapping.
4. **Incompatible:** everything else.

Only levels 1 and 2 may be merged automatically. Level 3 is a review case. Level 4 is rejected. There is no "best effort" merge.

### 11.5 LODs

LOD meshes must use the same skeleton and compatible material slots. Deviations are reported as an error or warning, depending on impact. LODs are not counted as independent CharacterParts.

### 11.6 Morph targets and shape keys

The data model provides for morph targets and weights. The first implementation adopts them only if Assimp/glTF actually provides them. Otherwise:

- report: "Morph targets not detected in source format" or "not supported by importer";
- no invented list;
- no preview that fakes morphs.

---

## 12. Animation pipeline

### 12.1 Import

- FBX/glTF: `Scene.Animations`, channels, keyframes, duration, ticks/sec, interpolation.
- PSA: dedicated/external path; check bone names and time base against the PSK.
- Store clip name, group, source, target skeleton and hash.
- No animation is adopted as a character animation without a target skeleton.

### 12.2 Bone mapping and compatibility

- Every channel name must exist in the target skeleton.
- Missing bones: warning if only part is animated; error if root/hips or the majority is missing.
- Additional channels that do not belong to the skeleton are ignored and reported.
- There is no automatic retargeting. A later mapping tool is explicit and stores the mapping in the project.
- No silent renaming of bones.

### 12.3 Keyframe analysis

Record:

- duration in seconds;
- ticks/sec and source frame rate;
- number of channels and keys;
- interpolation (step/linear/cubic);
- animation curves and their target channels;
- root motion channel, if present;
- loop hint only if metadata supports it.

### 12.4 Preview

- `AnimationMixer` with clip selection.
- Play/pause, scrubbing, speed, loop.
- Timeline with time and frame.
- Bone selection via `SkeletonHelper`/raycaster.
- Morph weights once supported.
- No separate "animation window" that does not show the character.

### 12.5 Export and verification

- FBX with armature, mesh and action; or GLB with skin and animation.
- After export: re-import and compare bone count, clip duration, channel count and root transforms.
- Tolerances: time ±1 frame or ±0.5 %, transforms ±1e-4 in canonical units; configurable and reported.
- Deviations block release if they affect bones or duration; material deviations can be warnings.

### 12.6 Facial, morphs, shape keys

These data are provided for in the schema but implemented only after the body/skeleton MVP:

- facial bones and facial curves;
- morph target animations;
- shape key weights;
- material animations if the source format contains them.

Until then: unsupported data is reported, not simulated.

---

## 13. Conversion Engine

### 13.1 Canonical path

```text
Source
  → FormatReader
  → SceneIR
  → Validators
  → Material Reconstruction
  → Canonical GLB (preview/archive)
  → UE FBX (optional, armature-aware)
  → independent verification
  → CharacterProject/Converted
```

`SceneIR` is the single source of truth during conversion. GLB and FBX are output formats, not internal intermediate states that are reused unchecked.

### 13.2 Batch and states

```text
ConversionJob
  Queued → Running → Succeeded
                   → SucceededWithWarnings
                   → Failed
                   → Canceled
```

- One job per file or per character part.
- Progress: file, phase, bytes/elements, percentage.
- Cancellation: cooperative; running Blender processes are terminated together with their process tree.
- Error isolation: one failed texture must not make the entire character conversion invisible; the error is assigned to the part.
- Geometry validation: finite position values, valid index ranges, degenerate triangles, missing normals/UVs, bounds, material slot indices and LOD consistency. Critical geometry errors block release.
- No half-written output files: write to a temporary directory, move atomically after successful verification.

### 13.3 Units and coordinate systems

Canonical:

- meters;
- right-handed;
- Y-up;
- -Z forward (glTF/Three convention).

Sources:

- FBX: units from `FbxUnitReader`; axes from FBX metadata, otherwise warning.
- glTF: meters, Y-up, right-handed.
- OBJ: unitless; user specification or default 1 unit = 1 meter, with warning.
- PSK/PSA: Unreal units and Z-up; explicit conversion required.

Unreal target:

- centimeters;
- left-handed;
- Z-up;
- X forward.

The conversion includes scaling, axis swapping and handedness flip. It is not done merely by a global scale. After conversion, bounds, bone positions and root transforms are checked against expected values.

### 13.4 Textures

- Original unchanged.
- Preview/UE: PNG, sRGB or linear per channel.
- DDS: decode, preserve alpha, no unnecessary recompression.
- No automatic resizing; optional downscaling only as an explicit user option.
- Hashes and dimensions in the manifest.

### 13.5 Blender integration

- `--factory-startup`, `--disable-autoexec`, `--python-exit-code 1`, timeout, process tree kill.
- Only product-owned scripts from the installation directory.
- No scripts from the import folder.
- No BetterFBX and no GPL add-on in the default path.
- PSK/PSA only with a Blender extension separately installed by the user and a clear license notice; alternatively a dedicated reader.
- The Blender result is verified independently with Assimp/Three; logs alone are not proof.

### 13.6 Unreal export

The export creates a **package**, not a change to a protected game:

```text
Export/Unreal/
├── Meshes/Character.fbx
├── Animations/*.fbx
├── Textures/*.png
├── Materials/*.json
├── character-import.json
└── import_characters.py
```

Adapter rules:

- The target is a generic Unreal project chosen by the user.
- No Fortnite paths, no Fortnite skeletons, no Epic templates.
- Engine version is detected exactly; UE 4.23 and UE 5.x are separate adapters.
- Skeletal mesh: `FbxImportUI.import_as_skeletal = True`, `mesh_type_to_import = FBXIT_SKELETAL_MESH`; use the target skeleton only if bone compatibility is validated, otherwise create a new skeleton.
- Animation: `FBXIT_ANIMATION`, `import_mesh = False`, explicit target skeleton.
- Materials: import the PBR manifest and textures; material instances only via a user-configured master material path. Without a master material, no shader graph is invented.
- After import: verify asset paths, mesh/bone/animation counts and duration from the engine log/asset registry of the **target project**.
- UE 4.23 is currently not installed. Until installation, the status is `blocked`, not `supported`.

### 13.7 LOD and physics handoff

**LODs:**

- `LodInfo` in SceneIR and `lodMeshIds` in CharacterPart are the only assignment.
- LOD0 is the default preview; LOD1..N can be switched in the preview but are not counted as additional parts.
- Conversion writes LODs as separate meshes with stable names (`Character_LOD0`, `Character_LOD1`, ...), not as silently merged geometry.
- The UE adapter passes LODs only if the target engine clearly supports the import; otherwise they are exported as separate meshes plus manifest and the report states this explicitly.
- No LODs are generated automatically. Missing or conflicting LODs are warnings or errors, not invented levels.

**Physics:**

- Physics data from JSON/XML is read as `PhysicsMetadata` and classified: `body`, `collider`, `joint`, `cloth` or `metadata-only`.
- Known fields are preserved; unknown fields remain in `Data`/`extras`. In Phase 4.1–4.4 there is **no simulation** and no claim that a physics asset has been created.
- The UE export writes `Physics/physics.json` and optional references to bones/meshes. Later physics asset creation is a separate, engine-bound step.
- Missing target bones or unsupported physics types are reported as a warning; the data is not discarded.

---

## 14. Character Preview

### 14.1 Reuse

The existing viewport remains unchanged for static assets. For characters, a separate, additive character viewer is created in the same WebView2/Three.js stack:

- same Three.js version and vendor files;
- same WebView2 staging and CSP architecture;
- same basic lighting and OrbitControls;
- new file `character_viewport.js` and a separate HTML document so Phase 3 is not changed.

### 14.2 Features

- full character assembly with all parts;
- materials and textures;
- camera rotation, zoom, pan;
- wireframe per mesh or globally;
- bounding boxes per part;
- skeleton visualization with `SkeletonHelper`;
- bone selection via raycast and list;
- LOD switching;
- AnimationMixer, play/pause, scrubbing, speed, loop;
- timeline with time and frame;
- material override and channel display;
- statistics: vertices, triangles, bones, materials, textures, animation duration.

### 14.3 Message protocol

Example WebView messages:

```json
{ "type": "loadCharacter", "characterUrl": "file:///.../Preview/character.glb", "manifestUrl": "file:///.../Character.json" }
{ "type": "selectPart", "partId": "part:body" }
{ "type": "selectBone", "boneName": "Hips" }
{ "type": "playAnimation", "clip": "Idle", "time": 0.0 }
{ "type": "setLod", "partId": "part:body", "lod": 1 }
{ "type": "setMaterialChannel", "materialId": "mat:...", "channel": "Roughness", "textureId": "tex:..." }
```

Only local `file://`/blob URLs; no network sources. No execution of asset content.

### 14.4 Performance targets

These values are acceptance criteria, not already measured results:

- 20 parts, 150k triangles, 4k textures: initial display < 3 s on a typical desktop with integrated GPU;
- animation playback smooth at 60 fps, measured with the Three.js render loop;
- memory usage returns to baseline after closing a character;
- large textures are optionally reduced for preview, never overwritten in the original.

The values are measured on real hardware in Phase 4.7; without measurement they are not reported as achieved.

---

## 15. CharacterProject

### 15.1 Structure

```text
CharacterProject/
├── Character.json
├── Source/
│   ├── Meshes/
│   ├── Skeletons/
│   ├── Textures/
│   ├── Materials/
│   ├── Animations/
│   ├── Facial/
│   ├── Physics/
│   ├── Metadata/
│   └── Unknown/
├── Converted/
│   ├── Meshes/
│   ├── Textures/
│   ├── Materials/
│   ├── Animations/
│   └── Physics/          # manifests, no simulated physics
├── Preview/
├── Reports/
└── Dependencies/
```

`Source/Unknown/` is an addition to the given example. It is necessary so that unknown files are not discarded.

### 15.2 Sources unchanged

- On import, a **copy** is created in `Source/`; the original file remains untouched.
- Each copy gets its SHA-256 and a reference to the original path in `Character.json`.
- Each asset entry also carries `license`, `provenance` (`user-supplied`, `licensed`, `unknown`) and, for embedded assets, `embeddedFrom`. The project-wide license is only a default; mixed exports remain traceable per asset.
- Copies are not edited. User corrections live in `Materials/overrides.json` and in `Character.json`.
- Optionally, a "reference mode" can be offered for very large exports that stores only paths and hashes. In that case the project is not portable without the originals; the mode is stated in the manifest.

### 15.3 Manifest

```json
{
  "schemaVersion": "1.0",
  "projectId": "char_...",
  "name": "Character",
  "createdUtc": "2026-12-12T00:00:00Z",
  "sourceRoot": "D:/Exports/Character",
  "license": "user-supplied",
  "rightsAttested": true,
  "assets": [
    {
      "id": "mesh:...",
      "path": "Source/Meshes/Body.fbx",
      "originalPath": "D:/Exports/Character/Body.fbx",
      "sha256": "...",
      "class": "Mesh",
      "license": "user-supplied",
      "provenance": "user-supplied",
      "embeddedFrom": null
    }
  ],
  "skeleton": {
    "id": "skel:...",
    "boneCount": 0,
    "fingerprint": "...",
    "compatibility": "exact"
  },
  "parts": [
    {
      "id": "part:body",
      "role": "Body",
      "meshIds": ["mesh:..."],
      "materialIds": ["mat:..."],
      "lodMeshIds": [],
      "state": "Confirmed",
      "confidence": 0.0
    }
  ],
  "animations": [],
  "materials": [],
  "physics": [],
  "icons": [],
  "unknownFiles": [],
  "conversion": {
    "status": "pending",
    "canonicalGlb": null,
    "unrealFbx": null,
    "warnings": [],
    "errors": []
  },
  "reports": {
    "import": "Reports/import-report.json",
    "validation": "Reports/validation.json",
    "conversion": "Reports/conversion-report.json"
  }
}
```

The numbers in a real manifest come from the scan, not from a template. `boneCount: 0` and `confidence: 0.0` here are purely schema placeholders; in a real manifest they contain computed values or `null` with a status. The example shows only the structure.

### 15.4 Atomic creation

1. Create a temporary project directory next to the target.
2. Copy and hash sources.
3. Write converted files, preview and reports.
4. Validate and write the manifest.
5. Rename the directory atomically.
6. On cancellation/error, remove the temporary directory or clearly mark it as `*.partial`.

An existing project is not overwritten. New versions get a new ID or an explicit revision folder.

---

## 16. Import Report

The report is generated from real counter values:

```text
files.discovered     = inventory.files.Count
files.supported      = inventory.files.Count(f => f.Class != Unknown && f.Class != Blocked)
files.unknown        = inventory.files.Count(f => f.Class == Unknown)
files.blocked        = inventory.files.Count(f => f.Class == Blocked)

assets.logical       = nodes.Count                 // files + embedded sub-assets
meshes.files         = inventory.files.Count(f => f.Class == Mesh)
meshes.found         = nodes.Count(n => n.Class == Mesh)
meshes.embedded      = nodes.Count(n => n.Class == Mesh && n.IsEmbedded)
textures.found       = nodes.Count(n => n.Class == Texture)
materials.found      = nodes.Count(n => n.Class == Material)
materials.embedded   = nodes.Count(n => n.Class == Material && n.IsEmbedded)
skeletons.found      = nodes.Count(n => n.Class == Skeleton)
animations.found     = nodes.Count(n => n.Class == Animation)
physics.found        = nodes.Count(n => n.Class == Physics)

materials.autoAssigned = materials.Count(m => m.State == Confirmed)
materials.review       = materials.Count(m => m.State == Ambiguous)

skeleton.compatibility = validator.Result
conversion.completed   = jobs.Count(j => j.State == Succeeded)
conversion.warnings    = warnings.Count
conversion.failed      = jobs.Count(j => j.State == Failed)
```

File counters and logical asset counters are reported separately. LODs do not count as additional character parts. The report additionally contains:

- every unknown/blocked path with reason;
- every ambiguous relationship with alternatives;
- missing dependencies;
- skeleton fingerprint and compatibility level;
- conversion duration per job;
- verification result with tolerances;
- source/target hashes.

Example display (values are inserted at runtime, not hardcoded):

```text
ASSET IMPORT REPORT

Files discovered: {discovered}
Meshes found:     {meshes}
Textures found:   {textures}
Materials found:  {materials}
Skeletons found:  {skeletons}
Animations found: {animations}
Physics files:    {physics}
Unknown files:    {unknown}

Character Parts:
- Body: {bodyState}
- Head: {headState}
- Additional Parts: {additionalCount}

Materials:
- Automatically assigned: {autoAssigned}
- Manual review required: {reviewRequired}

Skeleton:
- Compatibility: {compatibility}

Conversion:
- Completed: {completed}
- Warnings: {warnings}
- Failed: {failed}
```

The report is available as JSON (machine-readable) and Markdown/HTML (human-readable). The UI report must not show any numbers that do not come from the same report object.

---

## 17. Integration into OFMT

### 17.1 UI entry point

The asset browser remains the starting point. Additively, in a later phase:

- action "Create character from folder";
- drag-and-drop a folder onto the character action;
- scan progress and cancellation;
- review view for ambiguous parts and materials;
- character workspace with parts, materials, animations and preview;
- "Open project" and "Export to Unreal";
- **inventory/unsupported view:** all discovered files with filter (supported, unknown, blocked), size, SHA-256, reason, copy status and report export. This view does not open asset contents and does not run scripts.

Phase 3 is not changed in this draft. The new interface comes on its own page/route so that existing browser, project and preview functionality remains unchanged.

### 17.2 Data storage

- **Project files are the truth:** `Character.json`, graph, reports, converted files.
- **SQLite is an index/cache:** `characters.db` with tables for scan sessions, character candidates, assets and relations. The database is disposable and is rebuilt from project files on open/start.
- There is **no two-way synchronization** between `characters.db` and the Phase 3 `AssetCatalog`. The key is `(sha256, size)`; the Phase 3 catalog remains unchanged. Thumbnails are reused through the existing `ThumbnailStore`.
- No migration of the Phase 3 `assets` table. In conflicts, project files win.
- `ThumbnailStore` is reused for character, material and part thumbnails; the hash is the key.

### 17.3 Processes and threads

- Scanner and parser asynchronous, with `CancellationToken`.
- CPU-intensive Assimp/image work in `Task.Run`, but with limited parallelism.
- Blender/UE as external processes with timeout and process tree kill.
- UI updates via the existing dispatcher/progress mechanism.
- No UI blocking on large folders.

### 17.4 Error handling

One error per file becomes a `ConversionIssue` with:

- code (`format.parse`, `skeleton.incompatible`, `texture.missing`, ...);
- severity;
- file/asset ID;
- technical detail text;
- user-readable recommendation.

The pipeline aborts only on structural errors (e.g. project not writable). Individual defective files lead to warnings/errors in the report, not to a silent overall failure.

---

## 18. Realistic implementation plan

The estimates apply to an experienced developer with access to the existing codebase. They are planning figures, not commitments.

### Phase 4.1 – Foundation, scanner, graph (2–3 weeks)

**Deliverables:**

- `Ofmt.Characters` with domain model;
- recursive scanner including unknown/blocked files;
- magic detection, hashes, duplicates;
- JSON/XML metadata;
- dependency graph and graph validation;
- import report;
- tests with synthetic folders and error cases.

**Exit criteria:**

- A folder with 100 mixed files is fully inventoried; no file is missing from the report.
- Unknown files are copied/registered, not discarded.
- Cancellation leaves no `ProjectReady`.
- No changes to Phase 3 files.

### Phase 4.2 – FBX/glTF skeletal and materials (5–6 weeks; first slice 1–2 weeks)

**First slice:** import a synthetic skinned FBX with two bones and one animation, validate it, display it in the character viewer and save it as a source-only project. Only then broaden to GLB/OBJ, materials and assembly.

**Deliverables:**

- `AssimpSceneReader` without `PreTransformVertices`;
- SceneIR, bones, weights, bind pose, material slots;
- skeleton fingerprint and validator;
- FBX/GLB/OBJ import;
- PBR material reconstruction;
- character detection and simple assembly;
- CharacterProject with `Source` and `Reports`; `Converted/` stays empty, `Preview/` contains only the source reference;
- character viewer with static and skinned preview from the source (read-only).

**Exit criteria:**

- Synthetic FBX/GLB with bones and animation is detected correctly.
- `PreTransformVertices` is not used in the character path.
- An incompatible skeleton blocks the merge.
- A complete project can be closed and reopened.

### Phase 4.3 – Animations, LODs, review (3–4 weeks)

**Deliverables:**

- animation import and validation;
- AnimationMixer, timeline, scrubbing, bone selection;
- LOD grouping;
- multiple character candidates;
- review UI for ambiguous parts/materials;
- overrides and reassembly.

**Exit criteria:**

- Animation is assigned only with a compatible skeleton.
- LODs do not appear as additional parts.
- Ambiguous cases become visible, not guessed.
- User correction survives reopening.

### Phase 4.4 – Conversion Engine and verification (2–3 weeks)

**Deliverables:**

- batch jobs, progress, cancellation, error reports;
- fills `Converted/` and `Preview/preview.glb`; Phase 4.2 remains source-only until then;
- GLB canonicalization;
- DDS → PNG;
- unit/axis conversion;
- armature-aware Blender FBX export;
- independent re-import check;
- conversion report.

**Exit criteria:**

- Every conversion is re-imported and checked.
- Material/bone/animation deviations are detected.
- Cancellation creates no half-written files.
- DDS original is preserved.

### Phase 4.5 – PSK/PSA, gated (2–4 weeks)

**Preconditions:**

- licensed, synthetic or user-provided PSK/PSA fixtures;
- decision: dedicated reader or external GPL Blender add-on;
- format variants documented;
- no GPL code adoption without a license decision.

**Deliverables:**

- PSK parser or external import path;
- PSA parser or external import path;
- skeleton/animation validation;
- tests for chunk boundaries, invalid counts and missing bones.

**Exit criteria:**

- A valid PSK/PSA pair is detected correctly.
- Corrupt/deviating files lead to clear errors, not crashes.
- Without a fixture and license decision, the feature stays disabled.

### Phase 4.6 – Unreal export (2–3 weeks, plus engine availability)

**Preconditions:**

- installed target engine;
- an empty, generic test project;
- confirmed engine version and Python API;
- no Fortnite relation.

**Deliverables:**

- FBX/texture/manifest package;
- import script;
- skeleton/animation import;
- optional material instances via master material;
- engine-side verification.

**Exit criteria:**

- Skeletal mesh, skeleton and at least one animation appear in the test project.
- Bone count, material slots and animation duration match the manifest.
- Without an engine, the status remains `blocked`.

### Phase 4.7 – Hardening, performance, documentation (2–3 weeks)

- large folders and long paths;
- memory/GPU measurements;
- cancellation/resume cases;
- error texts and diagnostic reports;
- user documentation and example projects with licensed/synthetic assets;
- regression tests for Phase 3.

**Total:** about 18–26 person-weeks up to and including UE export, depending on PSK/PSA and engine availability. Phases 4.5 and 4.6 are explicitly gated.

---

## 19. Test strategy

### 19.1 Fixtures

All test assets are generated synthetically or are explicitly licensed. No Fortnite files.

- cube + two bones + weights + one animation as FBX;
- the same as GLB;
- OBJ + MTL + PNG;
- DDS default fixture plus separate BC1/BC3/BC5/BC7 fixtures; each variant is enabled only after a successful test;
- JSON/XML metadata with missing references;
- PSK/PSA fixtures from a dedicated writer, only after format approval;
- intentionally corrupt files: truncated headers, invalid counts, cycle in the skeleton, NaN weights, missing texture.

### 19.2 Test levels

| Level | Checks |
|---|---|
| Unit | parser, magic, graph, confidence formula, fingerprint, validator |
| Integration | folder → scan → assembly → project; real files in a temp directory |
| Roundtrip | import → GLB/FBX → re-import; vertices, bones, materials, duration |
| Negative | incompatible skeletons, missing dependencies, corrupt files, cancellation |
| UI | folder selection, scan progress, review, preview, material override, reopen |
| Performance | 1k/10k files, 150k triangles, 4k textures, memory, cancellation |

### 19.3 Concrete regression tests

- `PreTransformVertices` must not appear in character import; a test checks the import options.
- Skeleton compatibility: exact, named mapping, topology-only, incompatible.
- LOD0–LOD3 produce one part, not four.
- Two body candidates produce a review case, not a silent merge.
- A missing texture is a warning; a missing skeleton on a skinned mesh is an error.
- A name-only relationship reaches at most 0.65.
- A GLB roundtrip with a material duplicate must be detected as a deviation.
- Project reopen after app restart preserves IDs, overrides and animations.
- Phase 3 tests remain 54/54 green; Phase 3 files remain unchanged.

### 19.4 Acceptance criteria for the first real end-to-end pass

A permitted folder provided by the user containing:

- a skinned FBX or GLB character,
- at least two materials,
- PNG/TGA textures,
- at least one animation,

must:

1. be fully scanned;
2. be detected as one character candidate;
3. validate skeleton and animation;
4. assign materials and textures;
5. be saved as a CharacterProject;
6. be displayed with animation in the character viewer;
7. remain usable unchanged after closing/reopening;
8. generate a report with real numbers;
9. be converted to GLB and optionally FBX and independently verified.

Additionally, a folder with unknown and blocked files must list all of them in the report without processing them.

---

## 20. Risks and countermeasures

| Risk | Impact | Countermeasure |
|---|---|---|
| Assimp skinning differs between formats | wrong weights/bones | independent roundtrip check, fixtures per format |
| FBX versions/axes/units | wrong size or orientation | read metadata, check bounds, document tolerances |
| Material loss during GLB export | wrong preview | check material counts and channel references; SharpGLTF writer if needed |
| PSK/PSA format variants | parser errors | dedicated defensive reader, chunk boundaries, fixtures; external option only with license clarification |
| GPL add-on | license risk | do not bundle; external installation; dedicated parser alternative |
| Blender/UE version | API break | version-bound adapters, real engine tests, clear `blocked` status |
| Name heuristics | wrong assignment | evidence, confidence, review; name-only never confirmed |
| Large textures/projects | memory/time | limits, preview downscale, batch, cancellation, measurements |
| Corrupt/untrusted files | crash/path traversal | size limits, magic, safe paths, no scripts, process isolation |
| Source loss | data loss | copy in `Source/`, hashes, atomic project creation, never modify originals |
| UE not installed | no engine claim | status `blocked`; release export only after a real import test |

---

## 21. Open decisions

These points are deliberately not decided in this draft:

1. **PSK/PSA:** dedicated reader or external GPL Blender add-on? Decide only after fixtures and license review.
2. **Canonical writer:** Assimp GLB first; SharpGLTF only with proven material/skin problems.
3. **UE target version:** UE 4.23 (existing probe path) or a current UE 5 version? Decide with an installed engine and test project.
4. **Source mode:** standard copy or reference mode for very large exports? Default is copy; reference mode optional.
5. **Morph/facial:** only after a stable body/skeleton path; scope and format support are measured separately then.
6. **Material instances in UE:** master material path required; without it, the PBR manifest remains the truth.
7. **Archive import:** ZIP/RAR are not automatically unpacked in Phase 4.1; later only with a safe extractor.

---

## 22. Sources and verified references

### 22.1 Local codebase

- `src/Ofmt.Mesh/AssimpMeshImporter.cs` – `PreTransformVertices`, static import options.
- `src/Ofmt.Core/Models/MeshInfo.cs` – static mesh model without bones/animations.
- `src/Ofmt.App/Viewport/viewport.js` – glTF loader passes `gltf.scene`, no animations; no `AnimationMixer`.
- `src/Ofmt.Infrastructure/Blender/export_fbx.py` – `object_types={"MESH"}`, static FBX export.
- `src/Ofmt.Assets/AssetPathGuard.cs` – currently supported extensions.
- `src/Ofmt.Assets/AssetImportService.cs` – hash/dedupe/thumbnail pipeline; filters unknown files.
- `UFMT/FnAssetsLogic/SkinFolderScanner.cs` – mandatory body/head requirement.
- `UFMT/MaterialTextureAssignment/MaterialTextureAssigner.cs` – `_D/_M/_N/_S` heuristic.
- `UFMT/Assets/PythonScripts/UE_Import_Skin.py` – `FbxImportUI`, `FBXIT_SKELETAL_MESH`, `FBXIT_ANIMATION`, Fortnite skeleton paths.

### 22.2 Temporary samples (not in the repository)

- AssimpNetter 6.0.6: 71 import formats; no PSK/PSA/DDS.
- Synthetic FBX with two bones and one animation:
  - `Triangulate`: 2 bones, 24 weights, 1 animation, 19 ticks at 24 fps, 3 channels.
  - `Triangulate | PreTransformVertices`: 0 bones, 0 weights, 0 animations.
- Synthetic GLB: 2 bones, 25 weights, 1 animation.
- Assimp GLB export/re-import: bones/animation preserved, material count 1 → 2.
- Assimp FBX export/re-import: bones/animation/material preserved.
- Magick.NET: DDS 16×8 written and read.

### 22.3 External references

- glTF 2.0 Specification, Khronos Group: skins, animations, morph targets, PBR metallic-roughness, occlusion, normal, emissive: <https://registry.khronos.org/glTF/specs/2.0/glTF-2.0.html>
- `KHR_materials_specular`: specular strength (alpha, linear) and specular color (RGB, sRGB): <https://github.com/KhronosGroup/glTF/tree/main/extensions/2.0/Khronos/KHR_materials_specular>
- PSK/PSA chunk format, Unreal Wiki: <https://wiki.beyondunreal.com/PSK_%26_PSA_file_formats>
- Blender extension "Unreal PSK/PSA", GPL-3.0-or-later, version 9.1.3: <https://extensions.blender.org/add-ons/io-scene-psk-psa/>
- Source code of the Blender extension, GPL-3.0: <https://github.com/DarklightGames/io_scene_psk_psa>
- SharpGLTF (MIT), optional canonical writer: <https://github.com/vpenades/SharpGLTF>
- AssimpNetter, version used 6.0.6.
- Magick.NET, version used 15.1.2.
- Three.js r170, local vendor under `src/Ofmt.App/Viewport/vendor/`.

---

## 23. Conclusion

The pipeline is technically feasible, but not as a small extension of the existing static importer. The decisive break is in the scene model:

- Today's mesh importer removes bones, weights and animations.
- Today's viewport ignores animations.
- Today's Blender export knows no armature.
- PSK/PSA are available neither in Assimp nor via the GPL add-on without a license question.
- UE 4.23 is not installed, so there is no engine proof.

The realistic order is therefore:

1. **Inventory and graph capture** (Phase 4.1).
2. **Actually process FBX/glTF skeletal data and materials** (Phase 4.2).
3. **Add animations, LODs and review** (Phase 4.3).
4. **Convert and verify independently** (Phase 4.4).
5. **PSK/PSA only with fixtures and license clarification** (Phase 4.5).
6. **Unreal export only with an installed engine and a real import test** (Phase 4.6).
7. **Harden, measure, document** (Phase 4.7).

Until then: no empty features, no simulated results, no silent skeleton merges and no claim of a successful Unreal import without an engine test.

