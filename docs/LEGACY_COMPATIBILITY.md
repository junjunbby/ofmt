# OFMT – Legacy Compatibility (Onyx Studio / S9 Studio)

**Last updated:** 2026-12-17

OFMT was previously called **Onyx Studio** and before that **S9 Studio**. Existing installations
must not lose their settings, tools or sidecars when switching to OFMT. Some old names are
therefore deliberately kept as clearly marked legacy paths. New features use only
`OFMT` / `OFMT_*` / `.ofmtraw.json`.

## Deliberately kept

| Legacy path | Location | Why it is still needed | Remove only when … |
|---|---|---|---|
| Data folder migration `%LOCALAPPDATA%\OnyxStudio` and `%LOCALAPPDATA%\S9Studio` | `src/Ofmt.Core/OfmtIdentity.cs`, `src/Ofmt.Infrastructure/Settings/LegacyDataMigration.cs`, tests in `BrandingAndMigrationTests.cs` | Existing users should migrate settings, catalog, `weapon_mods`, exports and `Tools` once without data loss. Existing files in `%LOCALAPPDATA%\OFMT` are never overwritten. | No installations with old data folders need to be supported anymore (for example after a clear major release with a note in the release notes). |
| Environment fallback `ONYXSTUDIO_*` | `OfmtIdentity.FindEnvironmentVariable` (reads `OFMT_*` first) | Existing scripts and setups with old variables keep working; `OFMT_*` always takes precedence. | All documented paths have moved to `OFMT_*` and a transition period has ended. |
| Sidecar read fallback `.onyxraw.json` | `src/Ofmt.Runtime/Cooking/RawAssetEditor.cs` (`LegacySidecarSuffix`) | Already saved import settings are not lost; saving writes `.ofmtraw.json`. | No old sidecars are in circulation anymore. |
| Product name "Onyx Fortnite Modding Tool" | `OfmtIdentity.ProductFullName`, UI/manifest/docs/screenshots | The long name is part of the OFMT brand ("OFMT – Onyx Fortnite Modding Tool") and not a leftover. | – (brand decision) |
| `UAssetAPI/UAssetAPI/` (versioned, project reference) as well as locally ignored `UFMT/` and UAssetAPI test and docs trees | Project references | `UAssetAPI/UAssetAPI` is needed for the build and is part of the repository; `UFMT/` and the unused UAssetAPI parts remain local only. Old identifiers inside them belong to the upstream projects. | – |

## Removed in Point 10

- **`ONYXSTUDIO_STAGE` fallback in `BlenderService.cs`:** The bundled
  `Blender/export_fbx.py` emits only `OFMT_STAGE ...`. The old protocol fallback was needed
  only for earlier script versions and has been removed. `ReportRelevantLine` now evaluates
  only `OFMT_STAGE `.
- Old Onyx/S9 files and folders are no longer part of the Git tree (rename commit
  `0e0eaca`, repository hygiene in Point 6). Legacy folders that still exist locally are only
  read, never modified or deleted.

## Legacy items no longer used

- The old Blender protocol fallback `ONYXSTUDIO_STAGE` has been removed.
- Screenshots/previews carry OFMT branding (Point 2); "ONYX FORTNITE MODDING TOOL" there is
  the intended long name, not a leftover.
