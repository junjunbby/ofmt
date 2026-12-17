# OFMT – UAssetGUI Parity and Property Types

**Last updated:** 2026-12-17  
**Reference:** Point 7 of the improvement list

## Property types

OFMT's `UAssetPropertyTypeCatalog` covers 27 property kinds. The test
`tests/Ofmt.Tests/AllPropertyTypesTests.cs` creates a real synthetic
DataTable row (UE 4.26, written via UAssetAPI) with **all 27 kinds**
and checks it through the real `UAssetWorkbench` reader/writer:

| Category | Covered kinds |
|---|---|
| Bool/numbers | `Bool`, `Byte` (raw byte and enum-in-byte), `Int`, `Int8`, `Int16`, `Int64`, `UInt16`, `UInt32`, `UInt64`, `Float`, `Double` |
| Text/name/enum | `Enum`, `Name`, `String`, `Text` (plain text and StringTableEntry) |
| References | `Object`, `SoftObject`, `SoftObjectPath` |
| Structures | `Struct` (nested), `RawStruct` |
| Containers | `Array`, `Set`, `Map` (name → int) |
| Other | `GameplayTagContainer`, `Delegate`, `MulticastDelegate`, `FieldPath` |

In addition, `RealisticFixtureTests` covers exotic cases: a map with a struct key
and struct value including `MapStructTypeOverride`, delegate/multicast/
FieldPath values, RawStruct bytes, StringTable text and the older
`AssetObject` (not in the 27-kind catalog, but still readable/editable).

### Verified properties

1. **Completeness:** The property types in the fixture match exactly the list in
   `UAssetPropertyTypeCatalog.AddPropertyKindList`.
2. **Byte-identical round-trip:** Opening and saving without changes through
   `UAssetWorkbench.SaveBinary` produces a byte-identical `.uasset`
   (`AllTypesFixture_UnchangedSaveIsByteIdentical`).
3. **Editing + read-back:** Every editable kind is changed through `SetValue`,
   saved, reopened and checked against the expected value
   (`AllTypesFixture_EditsEveryEditableKind_AndReopens`), including
   array/set elements, map values and nested struct fields.
4. **`PKG_FilterEditorOnly`:** The preflight in `UAssetOpenGuard` reads
   `PackageFlags` as `uint32` and skips `LocalizationId` only when
   `PKG_FilterEditorOnly` is not set — matching the UAssetAPI reader/writer.
   A dedicated test checks opening, byte-identical saving and read-back of such
   an asset.

## `Description` and `AmmoType` in real 14.60 weapons

**Finding:** No real 14.60 weapons from the game are available in this environment.
The existing drop-in fixture
`tests/Fixtures/real/WID_Pistol_HandCannon_Athena_SR_Ore_T03.uasset` is an
unversioned raw asset without `.usmap` mappings and therefore cannot be read as
a structured WID. The header notes from FNGameProj-14.60 documented in the repo
(`docs/PHASE4_WEAPON_MODDING.md`) mention `DisplayName` and `AmmoData` for the
WID; `Description`/`AmmoType` are not confirmed as 14.60 property names there.
A final check with real 14.60 exports therefore remains open on JunJun's Windows
PC.

**Behaviour in OFMT (handled cleanly):**

- `WeaponAssetReader` reads property names case-insensitively with a clear
  priority order:
  - Description: `Description`, then `ItemDescription`, `LongDescription`
  - Short description: `ShortDescription`, then `ShortDesc`
  - Ammo: `AmmoData`, then `AmmoType`, `AmmoName`, `AmmoClass`, `Ammo`
  - Display name: `DisplayName` (case-insensitive)
- An exact name always wins over an alias. `AmmoData`/`AmmoType` soft object
  paths are shortened to the readable asset name; simple names/enums (for
  example `Ammo:Heavy`) are preserved.
- Unknown variants whose name contains `Description` or `Ammo` (for example
  `DescriptionText`, `WeaponAmmoType`) are **not silently dropped**:
  `WeaponRecord.Warnings` receives a clear message with the name found and the
  supported alternatives. The item card fallback also uses `Description`,
  `ItemDescription`, `LongDescription` and `ShortDescription` (including linked
  DataTable columns).
- `WeaponStatEditor` reads all columns of the linked DataTable row dynamically;
  if `WeaponStatHandle` or the DataTable/row is missing, a clear error message
  appears instead of silent changes.

**Tests:** `tests/Ofmt.Tests/WeaponPropertyNameTests.cs` checks alias resolution
(`ItemDescription`, `ShortDesc`, `AmmoType`), case-insensitive exact names,
priority with multiple candidates, warnings for unknown variants and
`WeaponStatEditor.Load` with an alias WID.

**Next check step on Windows:** A real 14.60 weapon export (with `.usmap` or
matching mappings) can be checked through `weapons inspect`/`items`; if a warning
about `Description`/`Ammo` appears there, add the actual property name to the
alias list in `WeaponAssetReader.cs`.
