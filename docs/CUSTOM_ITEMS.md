# OFMT – Custom Items: CID, EID, HID, HS, CP, Montages & Sound Cues

OFMT bundles **no** Fortnite or Epic assets. The custom item path works with **your own template assets** that you exported from a legal source for your target build (for OFMT/14.60: UE 4.26) or prepared in UAssetGUI. OFMT validates these templates, renames object and path references, places them under `FortniteGame/Content/...`, writes a pack report, and creates or updates an `AssetRegistry.bin`.

## 1. What you need to create

| Role | Prefix / name | Typical UE class (14.60) | Default content path | Purpose |
|---|---|---|---|---|
| **CID** | `CID_<Codename>` | `AthenaCharacterItemDefinition` | `/Game/Athena/Items/Cosmetics/Characters` | Outfit/character item definition |
| **EID** | `EID_<Codename>` | `AthenaDanceItemDefinition` | `/Game/Athena/Items/Cosmetics/Dances` | Emote/dance item definition |
| **HID** | `HID_<Codename>` | `FortHeroType` | `/Game/Athena/Items/Cosmetics/Characters/<Codename>` | Hero/character type; references specialization, icons, idle montage |
| **HS** | `HS_<Codename>` | `FortHeroSpecialization` | `/Game/Athena/Items/Cosmetics/Characters/<Codename>` | Hero specialization; references character parts |
| **CP** | `CP_<Part>_<Codename>` (for example `CP_Body_<Codename>`, `CP_Head_<Codename>`) | `CustomCharacterPart` | `/Game/Athena/Items/Cosmetics/Characters/<Codename>/CharacterParts` | Single character part (Body, Head, FaceAcc, Hat, Charm, …) |
| **Montage** | Default `<Codename>_Montage` or your own `id` | `AnimMontage` | Character pack: `.../<Codename>/Animations`; emote-only pack: `/Game/Athena/Items/Cosmetics/Dances/<Codename>/Animations` | Lobby/emote/idle animation |
| **SoundCue** | Default `<Codename>_SoundCue` or your own `id` | `SoundCue` | Character pack: `.../<Codename>/Sounds`; emote-only pack: `.../Dances/<Codename>/Sounds` | Sound cue for the emote/template |

For each asset you need:

- a cooked `.uasset` file (required) and optionally the matching `.uexp` (handled as a pair and stored under the new name),
- optional companion files `.ubulk` / `.uptnl` (renamed along with the asset; `.ubulk` is needed for mesh/bulk data, for example),
- content/properties that match the template (DisplayName, Description, Rarity, valid references to meshes/materials/animations, etc.). OFMT **does not invent** 14.60 field structures; the gameplay fields in the templates must be correct.

Recommended: store templates versioned or readable (for example from UAssetGUI), or place a matching `.usmap` mappings file next to them (`--mappings`). Then OFMT can rewrite names and paths automatically and verify the result by reading it back.

## 2. Manifest (`ofmt.custom-items/1`)

A manifest describes a pack with **one codename** and any number of asset entries. Template paths are relative to the manifest file (or absolute). Unknown roles, invalid codenames/IDs, path traversal (`..`), missing or unreadable templates, and classes that do not match the role are rejected before any write operation.

```json
{
  "format": "ofmt.custom-items/1",
  "codename": "MySkin",
  "displayName": "My Skin",
  "items": [
    {
      "role": "CID",
      "template": "templates/CID_Template.uasset"
    },
    {
      "role": "HID",
      "template": "templates/HID_Template.uasset",
      "dependsOn": ["HS_MySkin"]
    },
    {
      "role": "HS",
      "template": "templates/HS_Template.uasset",
      "templatePackagePath": "/Game/Templates/HS_Template",
      "dependsOn": ["CP_Body_MySkin", "CP_Head_MySkin"]
    },
    {
      "role": "CP",
      "part": "Body",
      "template": "templates/CP_Body_Template.uasset"
    },
    {
      "role": "CP",
      "part": "Head",
      "template": "templates/CP_Head_Template.uasset"
    },
    {
      "role": "Montage",
      "id": "MySkin_Lobby_Montage",
      "template": "templates/Montage_Template.uasset"
    },
    {
      "role": "SoundCue",
      "id": "MySkin_Cue",
      "template": "templates/SoundCue_Template.uasset"
    }
  ]
}
```

For an emote pack, this is enough, for example:

```json
{
  "format": "ofmt.custom-items/1",
  "codename": "MyEmote",
  "items": [
    { "role": "EID", "template": "templates/EID_Template.uasset" },
    { "role": "Montage", "template": "templates/Montage_Template.uasset", "dependsOn": ["EID_MyEmote"] },
    { "role": "SoundCue", "template": "templates/SoundCue_Template.uasset" }
  ]
}
```

### Fields in detail

- **`codename`** (required): letters, digits, `_` only; max. 64 characters. No path separators or `..`.
- **`role`**: `CID`, `EID`, `HID`, `HS`, `CP`, `Montage` (also `AnimationMontage`) or `SoundCue` (case-insensitive).
- **`template`** (required): path to the `.uasset` template.
- **`id`** (optional): custom target name. For CID/EID/HID/HS/CP the prefixes `CID_`, `EID_`, `HID_`, `HS_`, `CP_` apply. Without `id`, the name is derived from the codename/part. Montage/SoundCue need unique `id` values when there are several assets of the same role.
- **`part`** (CP only): for example `Body`, `Head`, `FaceAcc`, `Hat`, `Charm`. Creates `CP_<Part>_<Codename>` when no `id` is given.
- **`contentPath`** (optional): overrides the default path; must start with `/Game/` and may contain only letters, digits, `_` and `/` (no `..`).
- **`templatePackagePath`** (optional): the `/Game/...` package path that the template uses internally for itself (for example `/Game/Templates/HS_Template`). OFMT uses it to replace `<templatePackagePath>` → target package path and `<templatePackagePath>.<TemplateName>` → target object path. This is especially important when a template references itself or other pack assets.
- **`replacements`** (optional): additional exact name-map replacements `{ "OldName": "NewName" }` (equivalent to "Replace all references in name map" in UAssetGUI). Useful for special cases where the template uses other internal names.
- **`dependsOn`** (optional): list of target IDs/names or object paths of other entries in the same manifest. Every dependency must exist in the manifest; it is listed as an object path in the pack report. The actual template references (for example `Specializations`, `CharacterParts`, `AnimMontage`) must be in the template and rewritten through the automatic replacements or `replacements`.
- **`tags`** (optional): additional `AssetRegistry` tags (`{ "Key": "Value" }`) for the entry. CID/EID automatically receive `PrimaryAssetType`, `PrimaryAssetName` and `ItemType` (`AthenaCharacter` or `AthenaDance`).

### Automatic reference replacements

When staging a readable template (not raw mode):

1. `<TemplateName>` → `<TargetName>` (object name/export name),
2. `<templatePackagePath>` → `<target package name>` and `<templatePackagePath>.<TemplateName>` → `<target object path>`,
3. name-map entries of the template that start with `/Game/` and end with `/<TemplateName>` or `.<TemplateName>` are rewritten to the target package/object path,
4. references to other templates of the same manifest are rewritten when their `templatePackagePath` is known or their template file name is unique,
5. your `replacements` follow after that.

After saving, the result is opened and checked. If OFMT opens a template in **raw mode** (for example an unversioned 14.60 file without `.usmap`), it is only copied under the new file name and reported with a warning – internal references are then **not** changed. In that case, use a versioned/UAssetGUI-saved template, `--mappings <file.usmap>`, or rename the template in UAssetGUI yourself beforehand.

## 3. CLI workflow

```powershell
# 1) Build pack (new standalone AssetRegistry.bin)
ofmt items custom build my-manifest.json --out pack --json pack-report.json

# Update with an existing AssetRegistry.bin (entries are preserved)
ofmt items custom build my-manifest.json --out pack --base-registry AssetRegistry.bin

# Without AssetRegistry.bin (content + manifest only)
ofmt items custom build my-manifest.json --out pack --no-registry

# Read/patch unversioned templates with mappings
ofmt items custom build my-manifest.json --out pack --mappings 14.60.usmap
```

Options: `--out <folder>` (required), `--base-registry <AssetRegistry.bin>`, `--no-registry`, `--mappings <file.usmap>`, `--overwrite` (target folder may already contain files from an earlier pack; templates are never overwritten), `--json <report.json>`.

**Output folder:**

```text
pack/
  AssetRegistry.bin                         (unless --no-registry)
  custom-items.manifest.json                (generated report with all paths, SHA-256, warnings)
  FortniteGame/Content/Athena/Items/Cosmetics/Characters/CID_MySkin.uasset
  FortniteGame/Content/Athena/Items/Cosmetics/Characters/MySkin/HID_MySkin.uasset
  FortniteGame/Content/Athena/Items/Cosmetics/Characters/MySkin/HID_MySkin.uexp
  ...
```

If the target folder already exists, OFMT aborts **before** writing when a target file, `AssetRegistry.bin` or `custom-items.manifest.json` already exists (unless `--overwrite` is set). With `--overwrite`, the new files are overwritten; old files no longer present in the manifest are not deleted automatically. Source templates remain unchanged.

**Build/update the registry from a content folder:**

```powershell
ofmt items custom registry pack --out AssetRegistry.bin
ofmt items custom registry pack --out AssetRegistry.bin --base AssetRegistry.bin --overwrite
```

`items custom registry` finds `FortniteGame/Content` under the folder (or uses the folder itself as content root), collects all `.uasset` files, and writes or updates the registry. Without `--overwrite`, an existing output file is not overwritten. With `--base`, existing entries are preserved; matching package names (`PackageName`) are updated instead of duplicated.

**Onward to the package:**

```powershell
# Classic pak (contains FortniteGame/Content/..., AssetRegistry.bin and custom-items.manifest.json)
ofmt items pak-pack pack OFMT_CustomItems.pak
ofmt items pak-verify OFMT_CustomItems.pak

# IoStore, if retoc is installed
ofmt items retoc-to-zen pack OFMT_CustomItems.utoc --version UE4_26
```

Note: `pak-pack` packs the given staging folder with relative paths. If `custom-items.manifest.json` should not be inside the pak content, first copy only `FortniteGame/` and the desired `AssetRegistry.bin` into an empty staging folder. Alternatively, the registry can be updated with `--base` from the real game registry instead of creating a new one (see below).

## 4. AssetRegistry.bin

- **Format:** UE 4.26 AssetRegistry (version 6): 16-byte version GUID, version, string table offset, entry count, `FAssetData` entries (ObjectPath, PackagePath, AssetClass, PackageName, AssetName, Tags, ChunkIDs, PackageTags), 8-byte null block, and string table with hashes.
- **With `--base-registry` / `--base`:** the header (including version and GUID) and all existing entries, tags, ChunkIDs and PackageTags are preserved; new packages are appended, matching `PackageName` entries are replaced.
- **Without a base:** OFMT writes a standalone version 6 registry with the UE 4.26 registry version GUID. After writing, the file is parsed again as binary and checked through `AssetRegistrySearchService` (every new package must be findable).
- **Classes:** the registry uses the actually read export class of the template; in raw mode it falls back to the class typical for the role (with a warning).
- **Tags:** CID receives `PrimaryAssetType=AthenaCharacter`, `PrimaryAssetName=<Name>`, `ItemType=AthenaCharacter`; EID uses `AthenaDance` analogously. Custom tags come from `"tags"` in the manifest.
- **Limit:** the generated registry was verified in the cloud with the OFMT reader, search service and a real UE 4.26 registry template. Whether the target 14.60 client accepts a standalone registry without `--base-registry` cannot be guaranteed without real game/build files; for maximum compatibility, use an existing `AssetRegistry.bin` from your build as the base or additionally load the assets through your own pak/loader setup.

## 5. Limits and honest notes

- OFMT ships **no** game assets, templates, meshes, textures, animations or sounds. Everything you do not provide yourself as a template is missing from the pack.
- OFMT **does not cook/compile**. Templates must be cooked `.uasset` files; custom meshes/animations must be created beforehand in a suitable UE/UAssetGUI workflow.
- Automatic reference replacements work on name-map entries. Fields that are not names (for example numbers, struct values) or that use different internal names must be set in the template or covered through `replacements`.
- The workflow is tested with synthetic UE 4.26 assets (all seven roles, `.uexp` pairs, `.ubulk`, reference patching, manifest, registry creation/update). A real 14.60 client test with real templates still has to be done on JunJun's Windows PC with the game build; the template structure of the real 14.60 assets (for example exact paths in `HID`/`HS`/`CID`) must be correct for that.
- OFMT never alters your template source files. To update a pack, use `--overwrite` or a new output folder and keep backups of your mods.
- Use only assets that you legally own and may use for mods; Epic/Fortnite assets must not be redistributed.
