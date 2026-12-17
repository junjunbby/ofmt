# OFMT – Phase 4: Reading and replacing weapon assets

**Date:** 2026-12-15  
**Status:** Core library, CLI, WinUI overlay, fixture generator and 22 new tests implemented. Solution build: 0 warnings, 0 errors. Tests: **76 of 76 passed** (54 existing + 22 new).  
**Tested with:** synthetic UE 4.26 fixtures (WID + DataTable, single and split exports, UAssetGUI-edited fixtures, classic `.pak` and IoStore via `retoc`). The "UAssetGUI-edited" fixtures are test files created with UAssetAPI; the UAssetGUI application itself was not run.  
**Not tested:** a real Fortnite 14.60 build, real 14.60 WID/DataTable files, loading the packages in the game, and the WinUI interface by clicking/screenshot. No 14.60 build is on the machine (checked again on 2026-12-15, see section 2.2).  
**Limits:** Local, legally owned files only. No downloads from Epic or the Hub engine, no decryption, no bypassing anti-cheat or online protection, no changes to Phase 3 or the design in `docs/UNIVERSAL_ASSET_CONVERSION_DESIGN.md`. The attached Hub configs and `ObjectPivotPoint.uasset` are pure reference; OFMT neither copies nor changes them.

---

## 1. Summary

OFMT can read weapon assets from a local build provided by the user, show raw values and readable values, change properties and replace existing assets. **The primary path for replacing existing weapons is the UAssetGUI path:** edit assets in UAssetGUI, save them as separate `.uasset`/`.uexp` files, and OFMT validates, diffs, backs up, packages and deploys them. Alternatively, OFMT edits properties directly through UAssetAPI (the same library UAssetGUI is built on).

| Path | Function | Status |
|---|---|---|
| A (primary path) | **UAssetGUI-edited assets**: use a WID and/or DataTable (`AthenaRangedWeapons`) edited in UAssetGUI as separate files | tested with fixtures: both files, table only, WID only, export renaming (WID and DataTable), other DataTable rows, split/single and mixed mode, roundtrip, pak, IoStore |
| B | Edit properties directly in OFMT (e.g. `DmgMid`, `ClipSize`, `FiringRate`, `Rarity`, `MinLevel`) | tested with fixtures, roundtrip passed |
| C | Put another existing weapon asset in place of the target weapon | tested with fixtures |
| D | Insert your own `.uasset` | tested with fixtures; non-weapon assets are rejected |
| Package | Classic `*_P.pak` (V8B, Zlib, mount `../../../`) | built with fixtures, read with `PakReader` and `repak info/list` |
| Package | IoStore `*_P.utoc/.ucas/.pak` via `retoc to-zen --version UE4_26` | built with fixtures, checked with `retoc info/list`; untested in game |

Safety rules are implemented: originals and unchanged sources are never overwritten, a backup is created before every change, every change is shown as an old → new diff before writing, errors are reported clearly, and deployment refuses to overwrite existing files.

---

## 2. 14.60: engine path, Hub answers, container type and local situation

### 2.1 What is confirmed

- According to community modding projects (FNGameProj-14.60 as a fork of the 14.30 project), Fortnite 14.60 runs on **Unreal Engine 4.26**; 14.30/13.40 are also associated with 4.26.
- The real 14.60 headers from FNGameProj-14.60 confirm the fields `FDataTableRowHandle WeaponStatHandle`, `EFortRarity Rarity`, `EFortItemTier Tier`, `AmmoData`, `DisplayName`, `MinLevel`, `MaxLevel`, `HitNotifyDuration` in the WID as well as `DmgPB`, `DmgMid`, `DmgLong`, `DmgMaxRange`, `FiringRate`, `ClipSize`, `ReloadTime`, `MaxSpareAmmo`, `BulletsPerCartridge`, `Spread` in the weapon stats.
- In UE 4.26, `Use IOStore` is **off** by default; classic `.pak` mods are confirmed for Fortnite 14.30. A web result about a 14.60 mod lists `*_P.pak/.sig/.ucas/.utoc` and could point to IoStore. That is **not resolved**.
- The Hub configs attached by the user show the following for the 14.x community project:
  - `DefaultEngine.ini`, section `[/Script/UnrealEd.ProjectPackagingSettings]` (line 22): `StagingDirectory=(Path="F:/Utoc Output")`, `UsePakFile=True`, `bUseIoStore=True`, `bGenerateChunks=True`, `bForceOneChunkPerFile=True`, `PakFileCompressionFormats=Oodle`, `DefaultChunkID=300` (line 86).
  - `WindowsGame.ini` (platform override): `UsePakFile=True`, `bUseIoStore=True`, `bGenerateChunks=True`, `bForceOneChunkPerFile=False`, `DefaultChunkID=300`, four `PrimaryAssetTypesToScan` entries with `ChunkId=300` (AthenaCharacter, AthenaDance, FortPlaylistAthena, Level) and `bShouldAcquireMissingChunksOnLoad=True`.
  - `DefaultGame.ini`: the same four `PrimaryAssetTypesToScan` entries with `ChunkId=300` and `bShouldAcquireMissingChunksOnLoad=True` (line 367).
  - `DefaultInstallBundle.ini`: launcher/install bundle tags (`Startup`, `StartupOptional`, …) with `FileRegex` patterns for `chunk0`…`chunk13`, `pakchunkearly` and `pak|sig|ucas|utoc`. This describes the engine project's chunk delivery, not the weapon mod path.
  - `WindowsEngine.ini`: runtime/renderer settings (audio, RHI, replay, `DefaultProviderName=LauncherChunkInstaller`); no pak or chunk ID specification for mods.

**Assessment:** the configs are 14.x **project** configs from the Hub and prove that its engine/cook path uses IoStore (`bUseIoStore=True`) and chunking (`300`). They are **not evidence** of which containers the 14.60 client actually loads or whether a 14.40 engine compiles with 14.60 content. That remains open until a real 14.60 build is available.

### 2.2 Local situation (checked again on 2026-12-15)

- **No 14.60 build, no `WID_*.uasset`/`AthenaRangedWeapons.uasset` from 14.60** on the machine. There is no `AthenaRangedWeapons.uasset` under `Downloads`; the only WID is `Downloads/Ventex24.20Modding/.../WID_Shotgun_Standard_Athena_Ventex.uasset` (24.20, cross-check in section 3.4).
- `Downloads/Fortnite` is a **UEFN 28.30 build** (engine 5.4, build from 2024-02-23, `FortniteGame/Content/Paks/UEFNFortniteGame-WindowsUEFN.pak/.utoc/.ucas`), not a 14.60 build.
- From the Hub guide, `Downloads` now also contains `ObjectPivotPoint.uasset` (111,555 bytes) and `Config.rar` (the attached configs come from it). Neither was copied into the project or an engine.
- The exports under `Downloads/1adf.../Output/Exports` contain only 2 `.uasset` files (no weapons, no `AthenaRangedWeapons`).

### 2.3 Hub guide for 14.40 and later: what fits 14.60 and what does not

The Hub answer describes an **engine/cook workflow** ("for 14.40 and later versions including engine fixes"):

1. Get and compile the 14.40 engine build from `FortniteModdingHub/UnrealEngine`.
2. Place `ObjectPivotPoint.uasset` in `Engine\Content\Functions\Engine_MaterialFunctions02\WorldPositionOffset`.
3. Compile `14.30.uproject`.
4. Fix compile errors: replace `UCameraShake` with `UCameraShakeBase`.
5. Copy `rail_api64.dll` to `Saved\StagedBuilds\WindowsNoEditor\FortniteGame\Binaries\ThirdParty\Tencent\Win64\`.
6. Package normally.
7. Use the supplied `.ini` files; replace chunk ID `300` in the Asset Manager or in the `.ini` files with the desired chunk number.

| Hub item | For 14.60 / our path |
|---|---|
| 14.40 engine fork, compiling `.uproject`, `UCameraShakeBase` fix | Only needed if you **cook/package** your own content with the community engine. Described by the Hub for 14.40+, so also intended for 14.60; **not** tested by us (no engine loaded, no 14.60 build). **Not needed** for replacing existing WID/DataTable with UAssetGUI/OFMT. |
| `ObjectPivotPoint.uasset` | Only an engine material function for the cook/compile path. **Not part of the weapon module**; not needed to read or change WID/DataTable or build `_P` packages. The file stays with the user; OFMT neither reads nor copies it. |
| `rail_api64.dll` | Only for the Hub project's staged engine/client flow. **Not part of the weapon module**; OFMT does not copy or download any binaries/DLLs. |
| Chunk configs (`bGenerateChunks`, `bForceOneChunkPerFile`, `DefaultChunkID=300`, `ChunkId=300`, `bShouldAcquireMissingChunksOnLoad`) | Only relevant for Unreal cooking/staging with chunk paks. **OFMT needs no chunk IDs** (see section 5.3) and neither reads nor writes these `.ini` files. Replace "300" only if you use the engine path later – not for OFMT builds. |
| "Package normally" / chunks | The Hub user said weapon assets are edited with **UAssetGUI** and then packaged. UAssetGUI itself **does not package `.pak` files**; it provides the edited asset. OFMT handles packaging (classic or IoStore), without an engine and without chunk config. |
| `bUseIoStore=True` in the Hub configs | Strong indication that the 14.x engine project path stages IoStore containers (`StagingDirectory=F:/Utoc Output`). Not proof for the 14.60 client; check with `weapons inspect` against the real build before building. |

### 2.4 How the container type is determined on the real build

Before building, inspect the local build or the paks folder:

```text
ofmt.exe weapons inspect "<path to build or FortniteGame\Content\Paks>"
```

The output shows:

- number of `.uasset`, `.pak`, `.utoc`, `.ucas` files,
- `UsesIoStore` (at least one `.utoc`/`.ucas` present),
- `HasClassicPak`,
- version hints found (`Build.version`, `.uproject`, path name containing `14.60`),
- tools found: `retoc` and `repak`,
- resolved paks folder (`FortniteGame\Content\Paks`).

Package selection rule:

- Only `.pak` (no `.utoc/.ucas`): use **classic `*_P.pak`**.
- `.utoc/.ucas` present and build loads IoStore: choose **IoStore output**. A classic `_P.pak` may be ignored in a pure IoStore build; OFMT warns when a build folder containing `.utoc/.ucas` is given as `--build-folder`/build folder and you build classic.
- Both containers present: clarify with the user which one 14.60 actually loads; do not guess.

### 2.5 No keys, no decryption

- Encrypted or signed `.pak` files are not read; no AES keys are used or obtained.
- IoStore containers are not unpacked. To edit real 14.60 assets, WID and DataTable files must exist as exported `.uasset`/`.uexp` (for example exported from your own build with FModel/retoc).
- OFMT works exclusively on local files and changes neither anti-cheat nor online systems.

---

## 3. What is read and displayed

### 3.1 Supported sources

- A single WID `.uasset` (single file or split with `.uexp`; for split files, the `.uexp` must sit next to the `.uasset`).
- A folder with exported assets (recursive), typically `WID_*.uasset` plus `AthenaRangedWeapons.uasset`.
- A classic unencrypted `.pak` or a folder containing such paks when no loose WID files are present. OFMT then tries to read matching `.uasset/.uexp` entries (WID_, Weapon, RangedWeapons, MeleeWeapons) into a temp cache.
- Not supported: encrypted paks, IoStore unpacking, `.utoc` scans without export.

### 3.2 WID and linked DataTable

In Fortnite, stats such as damage, fire rate, magazine and reload time are **not** in the WID itself. The WID contains `WeaponStatHandle` (DataTable import + `RowName`). The reader:

1. reads the WID (`FortWeaponRangedItemDefinition`, `FortWeaponMeleeItemDefinition` or other `FortWeapon*ItemDefinition`),
2. resolves `WeaponStatHandle` to table and row,
3. finds the DataTable (e.g. `AthenaRangedWeapons.uasset`) in the same scan,
4. shows the row's stats as additional properties with role `Stat table`.

If the DataTable is missing, the weapon is still shown, but the stats are missing with a clear warning; stat changes and the UAssetGUI path for the DataTable are then blocked. If the row is missing in the table, there is also a warning.

### 3.2.1 Full weapon stats: AthenaRangedWeapons, AthenaMeleeWeapons and seasonal *RangedWeapons

OFMT reads and writes weapon DataTables **dynamically from the respective row struct**: the stat editor (`WeaponStatEditor.Load`/`SaveOverride`) and the DataTable grid editor (`DataTableGridEditor.Open`/`SetCell`/`Save`) take every column actually present in the row – regardless of whether it is in the schema, was renamed, or was added in a later 14.x table. There is no 13-column limit in display or saving. Every row is listed in full on load; changes are written through the UAssetAPI workbench path and read again after saving (read-back check). The grid editor takes the canonical value from the asset (e.g. enum full name, normalized number, object index) so that UI and save verification match.

**Table detection (`DataTableSchemas.ForTableName` / `Resolve`):** `AthenaRangedWeapons` and all seasonal variants with `RangedWeapons`/`RangedWeapon` in the name (e.g. `AthenaRangedWeapons_SX`, `AthenaRangedWeapons_S16`, `SeasonalRangedWeapons`; path and `.uasset` extension are ignored) use the full ranged schema; `AthenaMeleeWeapons` and `*MeleeWeapons*` use the melee schema. `AthenaMeleeWeapons` is checked before ranged detection.

**Schemas for new tables** (`DataTableSchemas.RangedWeapon`, `MeleeWeapon`, `SeasonalRangedWeapon`):

- **Ranged (`FortRangedWeaponStats`, 164 columns):** 68 base fields (`FFortBaseWeaponStats`) + 96 ranged fields (`FFortRangedWeaponStats`). Valid for `AthenaRangedWeapons` and seasonal `*RangedWeapons`.
- **Melee (`FortMeleeWeaponStats`, 78 columns):** the same 68 base fields + 10 melee fields (`FFortMeleeWeaponStats`).
- **Seasonal:** same columns and row struct as `AthenaRangedWeapons` (`SeasonalRangedWeapon` is an alias for `RangedWeapon`).
- **Non-scalar columns:** `NamedWeightRow`, `DmgScaleTableRow`, `EnvDmgScaleTableRow`, `ImpactDmgScaleTableRow`, `SurfaceRatioRowName`, `DurabilityRowName` (`Name`), `ReloadType` (`Enum`, `EFortWeaponReloadType`) as well as `DmgScaleTable`, `EnvDmgScaleTable`, `ImpactDmgScaleTable` (`Object`, CurveTable), `Durability` (`Object`, DataTable) and `ChargeDamageMultiplierCurve` (`Object`, CurveFloat). When creating a new table, these are prefilled with their real type (`CreateDataTable`/`CreateSchemaProperty`), not with a Float/Name substitute.
- **Compatibility:** `DataTableSchemas.Weapon` / `ForItem(ItemKind.Weapon)` remains the compact 13-column starter set for generic new tables (`<ItemId>_Stats`), now with `Durability` as `Object`/`DataTable` like in the real struct. As soon as the table name is an Athena/seasonal weapon table (or `ForRowStruct` is called with a matching table name or `FortMeleeWeaponStats`), `ForTableName`/`Resolve` return the full schema. The table name takes priority; a conflicting explicit row struct is replaced on creation by the canonical schema row struct so columns and `RowStruct` never diverge. Item Studio, the generic DataTable dialog and the CLI use this resolution; `ItemDataTableService.CreateForItem` creates all schema columns including enum/object columns.

**Column lists (source: 4.26.0-14456520+++Fortnite+Release-14.30 SDK dump, same season/UE 4.26 as 14.60; no 14.60 build available):**

Shared base `FFortBaseWeaponStats` (68, in this order):
  `BaseLevel`, `NamedWeightRow`, `DmgPB`, `DmgMid`, `DmgLong`, `DmgMaxRange`
  `EnvDmgPB`, `EnvDmgMid`, `EnvDmgLong`, `EnvDmgMaxRange`, `ImpactDmgPB`, `ImpactDmgMid`
  `ImpactDmgLong`, `ImpactDmgMaxRange`, `bForceControl`, `RngPB`, `RngMid`, `RngLong`
  `RngMax`, `DmgScaleTable`, `DmgScaleTableRow`, `DmgScale`, `EnvDmgScaleTable`, `EnvDmgScaleTableRow`
  `EnvDmgScale`, `ImpactDmgScaleTable`, `ImpactDmgScaleTableRow`, `ImpactDmgScale`, `SurfaceRatioRowName`, `DamageZone_Light`
  `DamageZone_Normal`, `DamageZone_Critical`, `DamageZone_Vulnerability`, `KnockbackMagnitude`, `MidRangeKnockbackMagnitude`, `LongRangeKnockbackMagnitude`
  `KnockbackZAngle`, `StunTime`, `StunScale`, `Durability`, `DurabilityRowName`, `DurabilityScale`
  `DurabilityPerUse`, `FullChargeDurabilityPerUse`, `DiceCritChance`, `DiceCritDamageMultiplier`, `ReloadTime`, `ReloadScale`
  `ReloadType`, `bAllowReloadInterrupt`, `bReloadInterruptIsImmediate`, `NumIndividualBulletsToReload`, `ClipSize`, `ClipScale`
  `InitialClips`, `CartridgePerFire`, `AmmoCostPerFire`, `MaxAmmoCostPerFire`, `MinChargeTime`, `MaxChargeTime`
  `ChargeDownTime`, `bAutoDischarge`, `MaxChargeTimeUntilDischarge`, `MinChargeDamageMultiplier`, `MaxChargeDamageMultiplier`, `ChargeDamageMultiplierCurve`
  `EquipAnimRate`, `QuickBarSlotCooldownDuration`

Ranged additionally `FFortRangedWeaponStats` (96):
  `Spread`, `SpreadDownsights`, `StandingStillSpreadMultiplier`, `AthenaCrouchingSpreadMultiplier`, `AthenaJumpingFallingSpreadMultiplier`, `AthenaSprintingSpreadMultiplier`
  `MinSpeedForSpreadMultiplier`, `MaxSpeedForSpreadMultiplier`, `SpreadDownsightsAdditionalCooldownTime`, `HeatX1`, `HeatY1`, `HeatX2`
  `HeatY2`, `HeatX3`, `HeatY3`, `HeatXScale`, `HeatYScale`, `CoolX1`
  `CoolY1`, `CoolX2`, `CoolY2`, `CoolX3`, `CoolY3`, `CoolXScale`
  `CoolYScale`, `PerfectAimCooldown`, `BulletsPerCartridge`, `FiringRate`, `ROFScale`, `BurstFiringRate`
  `FiringRateDownsightsMultiplier`, `AutofireRange`, `AutofireAcquisitionDelay`, `AutofireDBNOAcquisitionDelay`, `AutofireAcquisitionRechargeTime`, `AutofireReleaseTime`
  `AutofireCooldown`, `RecoilVert`, `RecoilVertScale`, `RecoilVertScaleGamepad`, `VertRecoilDownChance`, `RecoilHoriz`
  `RecoilHorizScale`, `RecoilHorizScaleGamepad`, `RecoilInterpSpeed`, `RecoilRecoveryInterpSpeed`, `RecoilRecoveryDelay`, `RecoilRecoveryFraction`
  `RecoilDownsightsMultiplier`, `AthenaRecoilMagnitudeMin`, `AthenaRecoilMagnitudeMax`, `AthenaRecoilMagnitudeScale`, `AthenaRecoilAngleMin`, `AthenaRecoilAngleMax`
  `AthenaRecoilRollMagnitudeMin`, `AthenaRecoilRollMagnitudeMax`, `AthenaRecoilInterpSpeed`, `AthenaRecoilRecoveryInterpSpeed`, `AthenaRecoilDownsightsMultiplier`, `AthenaRecoilHipFireMultiplier`
  `AthenaAimAssistRange`, `ADSTransitionInTime`, `ADSTransitionOutTime`, `MaxSpareAmmo`, `BulletsPerTracer`, `AIDelayBeforeFiringMin`
  `AIDelayBeforeFiringMax`, `AIFireDurationMin`, `AIFireDurationMax`, `AIMinSpreadDuration`, `AIMaxSpreadDuration`, `AIDurationSpreadMultiplier`
  `AIAdditionalSpreadForTargetMovingLaterally`, `AIAthenaHearFiringNoiseRange`, `EQSDensity`, `MinApproachRange`, `MinActualRange`, `MinPreferredRange`
  `MinPreferredRangeEQS`, `MaxPreferredRangeEQS`, `MaxPreferredRange`, `MaxActualRange`, `MaxApproachRange`, `RangeToAutomaticallyAddEnemyPawnGoals`
  `SweepRadius`, `AutoReloadDelayOverride`, `OverheatingMaxValue`, `OverheatHeatingValue`, `FullChargeOverheatHeatingValue`, `OverheatingCoolingValue`
  `HeatingCooldownDelay`, `OverheatedCooldownDelay`, `bCoolOverheatWhileCharging`, `FortHomingTurnSpeedMin`, `FortHomingTurnSpeedMax`, `FortHomingTimeUntilMaxTurnSpeed`

Melee additionally `FFortMeleeWeaponStats` (10):
  `RangeVSEnemies`, `ConeYawAngle`, `ConePitchAngle`, `SwingPlaySpeed`, `SwingTime`, `BuildingConeAngle`
  `BuildingConeAnglePitch`, `RangeVSBuildings2D`, `RangeVSBuildingsZ`, `RangeVSWeakSpots`

**Assessment of the source:** the 14.30 dump is the closest available UE 4.26 reference for 14.60; the fields confirmed from real 14.60 headers in `docs/PHASE4_WEAPON_MODDING.md` section 2.1 (`DmgPB`, `DmgMid`, `DmgLong`, `DmgMaxRange`, `FiringRate`, `ClipSize`, `ReloadTime`, `MaxSpareAmmo`, `BulletsPerCartridge`, `Spread`) are included. Whether a real 14.60 export contains more, fewer or differently named columns is untested without 14.60 files. That is exactly why the editor is dynamic: existing columns are shown and editable even without a schema (test with additional columns `OfmtCustomDynamicFloat` and `OfmtCustomDynamicEnum` in `tests/Ofmt.Tests/WeaponStatsCoverageTests.cs`), including unknown scalar, enum, object and reference columns. The schema defaults are safe starting values for new synthetic tables and do not replace real 14.60 values.

### 3.3 Display

Per weapon:

- ID/file name/class, display name (resolved text or file stem when the FText contains only a localized key),
- rarity (`Rarity`), item tier, ammo (`AmmoData`), stat table and row,
- damage close/mid/long, fire rate, magazine, reload time, max spare ammo, pellets,
- calculated DPS (display only): `(DmgMid ?? DmgPB ?? DmgLong) × FiringRate × (BulletsPerCartridge ?? CartridgePerFire ?? 1)`.

Property list (searchable and filterable by "All", "Editable only", "WID", "Stat table"):

- **Raw value** and **readable value** side by side, e.g. `DmgMid`: raw `25.07`, readable `25.07 damage`; `FiringRate`: `5.5 shots/s`; `ReloadTime`: `2.3 s`; `ClipSize`: `30 rounds`; `Rarity`: `EFortRarity::Rare` → `Rare`; `AmmoData`: `/Game/.../AthenaAmmoDataRifles.AthenaAmmoDataRifles` → `AthenaAmmoDataRifles`; `WeaponStatHandle` → `table AthenaRangedWeapons · row ...`.
- Non-editable properties are marked `READ`, editable ones `EDIT`.
- All existing WID and row properties are included; unknown names appear with raw value and type.

The UI shows a list (name/ID, file, key values, row), a detail area, a property list with search/filter, and an activity log in the style of the Asset Browser.

### 3.4 Real 24.20 cross-check (not 14.60)

`WID_Shotgun_Standard_Athena_Ventex.uasset` (5,483 bytes, modern UE 5 asset) was read with the reader: class `FortWeaponRangedItemDefinition`, display name "Ventex Pump Shotgun", `Rarity=EFortRarity::Transcendent`, `AmmoData=AthenaAmmoDataShells`, `WeaponStatHandle` → `AthenaRangedWeapons` / `Shotgun_Standard_Athena_VR_Ore_T03`; the DataTable was not present in the folder and was reported as missing. This proves the reader can read real WID files outside the fixtures; it does **not** prove 14.60 compatibility.

---

## 4. Editing and replacing

### 4.1 Path A (primary path): UAssetGUI-edited assets

This path is preselected in the UI as **mode A** and available in the CLI via `--edited-wid` / `--edited-table`. It is intended for users who already edit weapon assets in **UAssetGUI**.

**Who does what:**

| Step | UAssetGUI (user, external) | OFMT |
|---|---|---|
| 1. Obtain original assets | — | Scan of the local export folder with `WID_*.uasset` + `AthenaRangedWeapons.uasset` (+ `.uexp`); target weapon and linked row are recognized. Export itself (e.g. FModel/retoc) is done by the user outside OFMT. |
| 2. Edit asset | Open the WID (`WID_*.uasset`) and/or stat table (`AthenaRangedWeapons.uasset`) in UAssetGUI and change values. | — |
| 3. Save a valid asset | Save in UAssetGUI as a **separate copy**: `.uasset` and – for split exports – the matching `.uexp` in the same folder. Do not overwrite originals. | — |
| 4. Select files | — | UI: "CHOOSE EDITED WID (.uasset)" and/or "CHOOSE EDITED DATATABLE (.uasset)". CLI: `--edited-wid <file>` and/or `--edited-table <file>`. |
| 5. Validation | — | WID must be a weapon item definition; DataTable must contain the target row (`RowName`); file must not be the original itself or have identical content; `.uexp` is read automatically. Errors state the reason and "Nothing was written". |
| 6. Diff old → new | — | Before writing: all changed WID properties and/or all changed properties of the target row **and all other DataTable rows** (changed, added, removed; raw value + readable value), file hash line for WID/DataTable, class, export notes. |
| 7. Backup | — | Copy of originals (WID and/or DataTable including companion files) under `Backup/FortniteGame/Content/...`; copy of edited source files under `Backup/UAssetGUI/Weapon/` or `Backup/UAssetGUI/DataTable/`. |
| 8. Write valid asset | — | Internal export names are renamed to the target name if needed (WID → target ID; DataTable → table name from `WeaponStatHandle`). Write only to `Staging/FortniteGame/Content/...` as split `.uasset` + `.uexp`. |
| 9. Verify roundtrip | — | Staging files are reopened: export name and class must match; WID properties or **all DataTable rows** are compared with the edited source files via a recursive snapshot (structs, arrays, maps, text, references, scalars); row count and target row must match. |
| 10. Build package & deploy | UAssetGUI does **not** package. | Classic `*_P.pak` or IoStore (`retoc`), verification with `PakReader`/`repak` or `retoc info/list`; deployment copies only new files into the paks folder. |

**Important:**

- Edited WID and edited DataTable can be used **individually or together**. Table only: staging/pak contain only `AthenaRangedWeapons.uasset/.uexp`. WID only: staging/pak contain only the target WID (the stat row then comes from the user's build).
- For an edited DataTable, the **original table with the target row** must be loaded in the scan (it provides target path, `RowName`, diff base and backup). Without it: clear error message, no workspace.
- If the edited WID points to a different `WeaponStatHandle` than the target, OFMT warns; the WID keeps its own handle. If the DataTable is also edited, it was validated, diffed and verified against the **original target row** (not against the WID's new row); OFMT points this out as well.
- The whole edited DataTable is packaged. Changes to other rows (e.g. Shotgun) therefore appear in the diff before writing and are verified for all rows in the roundtrip.
- If the edited WID or table is not present as a `.uexp` companion although it is a split export, OFMT reports the parse error with a hint to place the matching `.uexp` next to it.
- Builder, CLI preview and app use the same validation and diff logic (`WeaponEditedAssetInspector`); path, original, content equality and row checks therefore produce the same rules and messages everywhere.
- **Asset hash:** For identity and unchanged checks with split exports, not only the `.uasset` shell is hashed, but `.uasset` + existing `.uexp` (as well as `.ubulk`/`.uptnl`). Reason: with UE4 split exports, the `.uasset` shell can be identical while all changed values live in the `.uexp`. A pure header comparison would wrongly reject changes as "identical" or miss them.
- The diff shows all read properties of the WID and all DataTable rows. Complex WID properties (structs, arrays, texts, references) are shown in the diff through the summary produced by the reader; changes inside them may appear only as a file hash line (`AssetFile`). The full structure is secured in the roundtrip via recursive snapshot and through pak verification, not explained property by property.

**CLI examples:**

```text
ofmt.exe weapons build "<OriginalExportFolder>" --weapon WID_Assault_Auto_Athena_R_Ore_T03 ^
  --edited-wid "<UAssetGUI>\WID_Assault_Auto_Athena_R_Ore_T03.uasset" ^
  --edited-table "<UAssetGUI>\AthenaRangedWeapons.uasset" ^
  --name MyGuiMod --out "<Workspace>" --paks "<PaksFolder>"

ofmt.exe weapons build "<OriginalExportFolder>" --weapon <targetId> ^
  --edited-table "<UAssetGUI>\AthenaRangedWeapons.uasset" --name MyStats --out "<Workspace>"
```

The CLI prints the diff **before** writing ("Diff (old → new, preview before writing)"), then builds, verifies and optionally deploys with `--paks`.

**Limits of the UAssetGUI path:**

- OFMT does not launch UAssetGUI automatically and does not change any `.uasset` into a UAssetGUI format beyond standard UAssetAPI files; the user edits and saves in UAssetGUI themselves.
- No batch import and no automatic editing of UAssetGUI JSON exports; each build processes one target weapon with optionally one WID and one DataTable file.
- Complex properties (references, structs, arrays, texts) are visible in the diff through the reader summary or file hash; targeted editing in the UAssetGUI path is UAssetGUI's job. Roundtrip verification compares the complete property snapshots.
- The edited DataTable must contain the target row; a completely different table with a different `RowStruct` is not rebuilt.
- 14.60 compatibility of the files remains untested until a real 14.60 build and real assets are available.

### 4.2 Path B: edit properties directly in OFMT

Editable are scalar properties of the WID and the linked stat row:

- `Float`: e.g. `DmgPB`, `DmgMid`, `DmgLong`, `FiringRate`, `ReloadTime`, `Spread`, `HitNotifyDuration`
- `Int`: e.g. `ClipSize`, `MaxSpareAmmo`, `MinLevel`, `MaxLevel`, `BulletsPerCartridge`
- `Bool`: e.g. `bIsDroppable`
- `Enum`: `Rarity` (`EFortRarity`) and `Tier` (`EFortItemTier`)

Not editable: references, texts, names, structs, arrays (e.g. `WeaponStatHandle`, `DisplayName`, `AmmoData`, `WeaponActorClass`).

Checks before writing:

- property exists and is editable,
- numeric values are finite and within the allowed range (e.g. damage 0–100,000, fire rate 0–1,000, magazine 0–100,000, reload time 0–600 s),
- enum values are normalized (`Mythic` → `EFortRarity::Mythic`); unknown values are rejected,
- unchanged values are rejected,
- duplicate changes to the same property are rejected.

Build procedure:

1. Old → new diff is shown in UI/CLI.
2. Changes are revalidated against current values.
3. Backup of changed originals (`.uasset` plus existing `.uexp/.ubulk/.uptnl`) under `Backup/FortniteGame/Content/...`.
4. Write only to `Staging/FortniteGame/Content/...`, always as split export `.uasset` + `.uexp` (UAssetAPI `UseSeparateBulkDataFiles = true`).
5. Roundtrip check: staging files are reopened with UAssetAPI; every changed property must have the new value, export name and row must match.
6. Build and verify package.
7. Check bundle hash (`.uasset` + `.uexp`/companions) of all originals again; abort on deviation.

### 4.3 Path C: insert another existing weapon asset

- Source is another scanned WID or directly a WID `.uasset` path.
- The source is validated with the same reader (must be a weapon item definition).
- The main export of the source is renamed to the target weapon's package name (e.g. `WID_Shotgun_...` → `WID_Assault_...`) so it replaces the target package.
- The source keeps its own properties and its own `WeaponStatHandle`; the linked stat row must exist in the target build. Class mismatch (e.g. melee instead of ranged) produces a warning because gameplay behavior is untested.
- Staging contains only the target package (`.uasset/.uexp`), not the source under its old name.
- Backup: target original and source original (the source is never changed).
- Roundtrip check: export name = target ID, class = source class, all top-level properties of the source unchanged (recursive snapshot including nested structs, arrays, maps, texts and references).

### 4.4 Path D: insert your own `.uasset`

- File picker `.uasset`; validation with the same reader (non-weapons such as DataTables are rejected with a clear message).
- A file identical to the target, with the same content, or the target itself is rejected.
- Then same as path C: rename export, split staging, verification, backup, diff.
- Your own WID keeps its `WeaponStatHandle`; if it points to a row that does not exist in the target build, the weapon may load without stats (not tested in game).

### 4.5 Diff and manifest

Every build writes:

- `changes.diff.txt`: old → new per change with role, raw value and readable value,
- `manifest.json` (`schema: ofmt.weapon-mod/1`): target, mode, source (`source` when replacing), `editedAssets` (`weapon`/`dataTable` with path and bundle SHA-256 in UAssetGUI mode), changes, backups with SHA-256, staging files, output files with SHA-256, verification lines, warnings, external tools used, workspace/output paths.

---

## 5. Mod packages

### 5.1 Classic `.pak`

- File name: `<ModName>_P.pak`; `_P` is appended only once (`My Mod _P` → `My_Mod_P.pak`, special characters → `_`).
- Version `V8B` (UE 4.26/classic), Zlib compression, mount point `../../../`.
- Internal paths: `FortniteGame/Content/...`, e.g. `FortniteGame/Content/Athena/Items/Weapons/WID_...uasset` and `.uexp`.
- Built with the built-in `PakBuilder`/`PakWriter` (repak binding in UAssetAPI).
- Verification: built-in `PakReader` reads version, mount point, entry list and compares all files byte by byte. If `repak` is installed, also `repak info` and `repak list`.
- No encryption, no signing (`.sig`).
- Published in the workspace output folder; deployment copies the file into the selected paks folder.

### 5.2 IoStore (retoc)

- Requirement: `retoc` is installed (on this machine `retoc 0.1.5` under `%USERPROFILE%\.cargo\bin\retoc.exe`). If `retoc` is missing, the IoStore build aborts with a clear message; the classic pak path remains available.
- Staging is always split (`.uasset` + `.uexp`) and lies under `Staging/FortniteGame/Content/...` so `retoc` can derive the package path from the folder structure.
- Command: `retoc to-zen --version UE4_26 <Staging> <Output>/<ModName>_P.utoc`.
- Result: `<ModName>_P.utoc`, `<ModName>_P.ucas` and a small `<ModName>_P.pak` (container metadata from retoc). All three files belong to the deployment.
- Verification: `retoc to-zen` exit code 0, non-empty files, `retoc info` (version, mount `../../../`, packages/chunks) and `retoc list` must succeed.
- **Limits:** the IoStore package was built only with synthetic UE 4.26 fixtures (including UAssetGUI-edited split fixtures) and read with `retoc info/list`. Loading it in a real Fortnite 14.60 build is **not tested**. The IoStore path contains no keys/signatures and no encryption handling; it works only if the build loads unencrypted mods from the paks folder.

### 5.3 Chunk IDs and Hub configs (reference only)

- The Hub configs control the Unreal editor's cook and staging pipeline: `bUseIoStore=True`, `bGenerateChunks=True`, `bForceOneChunkPerFile=True/False`, `DefaultChunkID=300`, `ChunkId=300` in `PrimaryAssetTypesToScan`, `bShouldAcquireMissingChunksOnLoad=True`. There, `300` is a placeholder that the Hub says to replace for your own chunk paks (or in the Asset Manager).
- OFMT uses **no chunk IDs**:
  - Classic pak: a single `*_P.pak` with flat entries under `FortniteGame/Content/...`; no `pakchunkN` split, no chunk manifest.
  - IoStore: `retoc to-zen` packs all staging files into one `.utoc/.ucas` container; no chunk numbers from `.ini` files are adopted here either.
- Therefore `DefaultEngine.ini`, `DefaultGame.ini`, `DefaultInstallBundle.ini`, `WindowsEngine.ini` and `WindowsGame.ini` are **not** adopted into the weapon module, not read and not changed. `ObjectPivotPoint.uasset` and `rail_api64.dll` also belong only to the engine/cook path from section 2.3.
- The Hub configs remain documented as reference for the later engine path; "300" is replaced only when the user actually cooks/packages with the community engine.

### 5.4 Placement in the build

- `weapons build ... --paks <PaksFolder>` or the UI "DEPLOY NEW *_P FILES" copies the package files into the specified paks folder (typically `FortniteGame\Content\Paks`; `weapons inspect` shows/determines the path, `--build-folder` provides container hints).
- Deployment refuses existing target files (original or earlier mod), copies via temporary files, checks SHA-256 and on errors removes only the files newly created in this call. Existing build files are never changed or deleted.
- The tool does not start the game and does not verify whether the build accepts the package; the user must do that in a local test build.

---

## 6. Operation

### 6.1 UI

- At the top of the toolbar: switch **WEAPONS** (hides the Phase 3 workspace and shows the weapon overlay; Phase 3 remains unchanged and reachable).
- Left: "SCAN FOLDER" / "SCAN FILE" (`.uasset`), container/version info, hints, search, rarity/ammo filters, "Only weapons with linked stat table", weapon list.
- Center: detail header (name, ID, file, class, key figures, stat table/row, warnings) and property list with search and role filter (raw value + readable value + EDIT/READ).
- Right:
  - **Mode A (default) "UAssetGUI-edited assets (recommended)"**: explanation, "CHOOSE EDITED WID (.uasset)", "CHOOSE EDITED DATATABLE (.uasset)", status messages; diff preview before writing.
  - Mode B "Edit properties in OFMT": select property, enter value, "ADD CHANGE"; diff preview.
  - Mode C "Replace with existing weapon": choose another scanned weapon; diff preview.
  - Mode D "Insert custom .uasset": choose and validate your own `.uasset`; diff preview.
  - "BUILD & DEPLOY": mod name, workspace, container (Classic/IoStore), optional build folder, paks folder, "BUILD MOD PACKAGE", "DEPLOY NEW *_P FILES"; result with paths, verification, warnings, deployment and activity log.
- Note: the overlay was only built in this run (XAML/x:Bind compiled), **not** clicked through UI automation or visually checked. The core logic behind it is covered by tests and CLI runs.

### 6.2 CLI

```text
ofmt.exe weapons inspect <buildOrPaksFolder>
ofmt.exe weapons scan <folderOrFile> [--detail <weaponId>] [--json <file>]
ofmt.exe weapons build <source> --weapon <targetId> --edited-wid <editedWid.uasset> [--edited-table <editedTable.uasset>] --name MyGuiMod --out <workspace> [--container classic|iostore] [--build-folder <path>] [--paks <PaksFolder>]
ofmt.exe weapons build <source> --weapon <targetId> --set Stats.DmgMid=99.5 --set Weapon.Rarity=Legendary --name MyMod --out <workspace>
ofmt.exe weapons build <source> --weapon <targetId> --replace-weapon <otherIdOrPath> --name Swap --out <workspace>
ofmt.exe weapons build <source> --weapon <targetId> --replace-custom <customWid.uasset> --name Custom --out <workspace>
```

- `--edited-wid` and/or `--edited-table` are the UAssetGUI path; both can be combined. They cannot be mixed with `--set`, `--replace-weapon` or `--replace-custom`.
- `--set` without a role prefix searches for the property (e.g. `DmgMid=99.5`); use `Weapon.X` or `Stats.X` on ambiguity.
- `--paks` deploys directly after a successful build; without `--paks`, the package stays in the workspace. If the paks folder does not exist, only deployment aborts with a clear message; the build in the workspace is kept.
- `--container` controls classic (`classic`/`pak`) or IoStore (`iostore`/`zen`). Default is classic.
- Exit code 0 = success, 1 = usage error, 2 = error (e.g. validation, parse, retoc, deploy conflict). The CLI prints the diff before writing and uses UTF-8 for output.

---

## 7. Architecture and files

| Component | Purpose |
|---|---|
| `src/Ofmt.Weapons/Models` | `WeaponRecord`, `WeaponProperty`, filters, changes, request/result, container info; `WeaponReplaceMode.UAssetGuiEdited`; `EditedWeaponPath`/`EditedDataTablePath` |
| `Services/WeaponContainerInspector.cs` | Container detection (`.uasset/.pak/.utoc/.ucas`), version hints, paks folder resolution |
| `Services/WeaponAssetReader.cs` | WID/DataTable scan, `WeaponStatHandle` resolution, raw/display values, stats summary, direct DataTable row reader (`ReadDataTableRowProperties`), bundle SHA-256 (`.uasset` + `.uexp/.ubulk/.uptnl`), optional reading of unencrypted classic paks |
| `Services/UAssetSession.cs` | UAssetAPI loading (versioned; `VER_UE4_26` fallback), understandable parse errors including `.uexp` hint, export/row lookup, import path resolution |
| `Services/WeaponPropertyCatalog.cs` | Labels, units, allowed ranges, enum options |
| `Services/WeaponQuery.cs` | Search and filters for the weapon list |
| `Services/WeaponModPlanner.cs` | Change validation, diff generation (editing, replacing, UAssetGUI-edited WID/DataTable) |
| `Services/WeaponModBuilder.cs` | Validation before every write, backup (including `Backup/UAssetGUI/Weapon` and `Backup/UAssetGUI/DataTable`), split staging with export renaming, roundtrip check, manifest, diff file, bundle hash check of originals |
| `Services/PakPackService.cs` | Build and verify classic `_P.pak`, optional `repak` check |
| `Services/IoStorePackService.cs` | `retoc to-zen` with `UE4_26`, `retoc info/list` check |
| `Services/WeaponDeploymentService.cs` | Copy-new-only into paks folder, overwrite protection, rollback of files created by this call |
| `Services/ExternalToolLocator.cs` | Locate `repak`/`retoc` and run commands with timeout |
| `src/Ofmt.Cli/WeaponCommands.cs` | `weapons inspect|scan|build`, `--edited-wid`, `--edited-table`, diff preview before writing |
| `src/Ofmt.App/ViewModels/WeaponModdingViewModel.cs` | Overlay state, mode A (UAssetGUI, default) to D, validation of edited files, diff preview, build/deploy |
| `src/Ofmt.App/ViewModels/WeaponItemRow.cs`, `WeaponPropertyRow.cs` | UI rows |
| `src/Ofmt.App/MainWindow.xaml`, `MainWindow.xaml.cs` | Phase 3 view unchanged; `WEAPONS` switch, overlay `WeaponOverlay`, pickers for edited WID/DataTable |
| `tools/Ofmt.WeaponFixtureGenerator` | Generates synthetic UE 4.26 WID + DataTable (single/split), custom WID and UAssetGUI-edited fixtures (`generate <out> [--split] [--uassetgui-edits]`) |

Workspace layout per build (default `%LOCALAPPDATA%\OFMT\weapon_mods` in the UI or `--out` in the CLI):

```text
<ModName>_<Timestamp>/
  Staging/FortniteGame/Content/...        newly written .uasset + .uexp
  Backup/FortniteGame/Content/...         copy of originals
  Backup/UAssetGUI/Weapon|DataTable/...   copy of edited source files (mode A only)
  Backup/Source/...                       copy of replacement source (paths C/D only)
  Output/<ModName>_P.pak | .utoc/.ucas/.pak
  manifest.json
  changes.diff.txt
```

---

## 8. Tests and evidence

### 8.0 Build and overall tests

| Check | Result |
|---|---|
| `dotnet build OFMT.slnx -c Release -p:Platform=x64` | 0 warnings, 0 errors |
| `dotnet test tests/Ofmt.Tests/Ofmt.Tests.csproj -c Release -p:Platform=x64` | **76 of 76 passed**, 0 failed |
| Existing tests (Phase 2/3) | 54 of 54 still pass |
| New weapon tests | 22 of 22 passed (including IoStore fully executed with `retoc`) |

For the solution build, `IgnoreExitCode="true"` was added to the Git-commit target in `UAssetAPI/UAssetAPI/UAssetAPI.csproj` so the missing Git repository no longer produces an MSB3073 warning; UAssetAPI behavior remains unchanged.

### 8.1 New tests (`tests/Ofmt.Tests/WeaponModdingTests.cs`)

22 tests, all passed. The 18 tests from the first Phase 4 run (reading, display, editing, replacing, backup, pak, deployment, container, IoStore) still pass unchanged; added are:

| Test | Checks |
|---|---|
| `Build_UAssetGuiEdited_ReplacesWidAndDataTable_WithDiffBackupRoundtripAndPakReadback` | Split originals + split UAssetGUI files: WID + DataTable together; pre-write diff (file hash, rarity, tier, DisplayName, MinLevel, HitNotifyDuration, target stat row and changed shotgun row `Shotgun_Standard_Athena_VR_Ore_T03.DmgMid` 60 → 75); build result = plan; 8 backup files (originals + source copies under `Backup/UAssetGUI/...`); originals and sources byte-identical; split staging; roundtrip scan reads all new values; verification (WID and DataTable, all rows); shotgun value verified in staging and after read-back from pak; warning (14.60 untested); pak 4 entries, V8B, mount `../../../` |
| `Build_UAssetGuiEdited_OnlyDataTableOrOnlyWeapon_StagesOnlyThatAsset` | Edited DataTable only: diff only stats including other row, staging/pak only `AthenaRangedWeapons.uasset/.uexp`, backup 2 files, target row verified in staging (DmgMid 42.5, ClipSize 35). Edited WID only: diff only weapon, staging only target WID, stat table not linked in staging; WID with a different internal export name is renamed to the target ID and verified in staging |
| `Build_UAssetGuiEdited_RenamedTableExport_AndSnapshotDetectNestedChanges` | Mixed mode: single original + split DataTable with a different file name and export name `EditedAthenaRangedWeapons`; staging export name is renamed to `AthenaRangedWeapons` and verified; both rows (target and shotgun) correct in staging. Also: the recursive snapshot detects changes to nested struct fields (`WeaponStatHandle.RowName`), text fields (`DisplayName.CultureInvariantString`) and array elements |
| `Build_UAssetGuiEdited_RejectsUnchangedWrongTypeAndMissingRow_WithoutWriting` | 10 error cases: no file, the original WID itself, content-identical WID copy, DataTable as WID, identical path for WID/table, the original table itself, content-identical table copy, table without target row, WID as DataTable, edited DataTable without a loaded original table; each with a clear message and **no** workspace folder |

Note: the IoStore test returns on machines without `retoc` without building; on this machine `retoc` is present and the test ran in full. The UAssetGUI split test covers the previously found bug where `.uasset` shells can be identical in split exports and the comparison must therefore include `.uexp`. The "UAssetGUI-edited" files are fixtures created with UAssetAPI; a run with the actual UAssetGUI application is still pending.

### 8.2 Manual CLI runs (fixtures)

- `weapons inspect`, `weapons scan --json/--detail` and `weapons build` for editing, replacing (existing/custom), IoStore and deployment were run.
- **UAssetGUI path (new, re-run after the audit changes):** fixture folder created with `--split --uassetgui-edits`. Both edited files (WID + DataTable): 17 diff lines before writing (including `Shotgun_Standard_Athena_VR_Ore_T03.DmgMid` 60 → 75), roundtrip WID (9 top-level properties via recursive snapshot) + DataTable (all 2 rows with 13 target properties via recursive snapshot), 8 backup files, `PakReader`/`repak` (4 entries, V8B, Zlib, `../../../`), deployment into new paks folder succeeded (exit 0, "17 verified change(s)"). DataTable only: 11 changes, staging/pak only table files. WID only + IoStore: 6 changes, `retoc to-zen --version UE4_26`, `retoc info/list` ok, `.utoc/.ucas/.pak` created.
- **Error cases UAssetGUI path:** no file (exit 1), missing target row (exit 2), content-identical split copy (exit 2), original as edited file (exit 2), missing `.uexp` (exit 2 with hint about `.uexp`); no workspace on validation errors. A non-existent paks folder during deployment aborts only at deploy with a clear message (exit 2); the built package in the workspace is kept.
- Classic editing (path B): 4 changes, roundtrip WID + DataTable, `PakReader` (V8B, `../../../`, 4 files) and `repak info/list` ok; deployment copied to paks, SHA-256 matches.
- Replace existing (path C): 15 diff lines, export renaming, 2 files in pak, `repak` ok, source unchanged.
- Custom (path D): 15 diff lines, custom WID renamed, 2 files in pak, `repak` ok.
- Error cases (paths B–D): invalid value, read-only property, non-weapon asset, deploy conflict → exit code 2, clear message, no new workspace folder on validation errors.
- Cross-check real 24.20 WID: read, DataTable missing from folder → warning, no 14.60 proof.
- Local 14.60 search: no 14.60 files, no `AthenaRangedWeapons.uasset`; `Downloads/Fortnite` is UEFN 28.30 (UE 5.4); `ObjectPivotPoint.uasset` (111,555 bytes) and `Config.rar` present, unchanged.

---

## 9. Limits and open points

1. **No 14.60 build:** 14.60 compatibility of parsing, writing, DataTable format and pak loading is untested. The scanner does not check an engine version on the asset; it reads versioned assets through UAssetAPI and only displays version hints when `Build.version`/`.uproject` are present.
2. **No 14.60 container proof:** whether the 14.60 client loads IoStore or classic paks is open. The Hub configs indicate IoStore in its engine project but are not client proof. Both output paths exist; the choice must be checked against the real build.
3. **Hub engine/chunks not part of the module:** engine fork, `ObjectPivotPoint.uasset`, `UCameraShakeBase` fix, `rail_api64.dll` and chunk configs (`300`) are not applied, not changed and not needed. The 14.60 user can use the engine path separately; whether it works on 14.60 is untested.
4. **UAssetGUI is external:** UAssetGUI is not bundled or controlled. OFMT reads the `.uasset`/`.uexp` files saved by UAssetGUI through UAssetAPI (the same library) and packages them. An automatic UAssetGUI launch or JSON batch import is missing. Interoperability is tested with fixtures created by UAssetAPI, **not** with a real UAssetGUI installation or its output files.
5. **Encryption/signing:** no AES keys, no `.sig` generation, no unpacking of encrypted paks or IoStore containers.
6. **Unversioned assets / .usmap:** UAssetAPI needs matching mappings for unversioned assets. OFMT does not pass a `.usmap`; 14.60 cooked assets are expected to be versioned. If parsing fails, there is a clear error message (including a `.uexp` hint when the companion is missing).
7. **Split exports:** a `.uasset` from a split export needs the matching `.uexp` in the same folder. OFMT always writes staging as split `.uasset/.uexp`. The bundle is hashed so identical `.uasset` shells with different `.uexp` files are recognized correctly.
8. **Standard properties only:** directly editable are WID + one DataTable row; no nested gameplay effects, actor classes or meshes. Complex properties are read/displayed but not edited directly. In the UAssetGUI path, the whole DataTable is adopted; all rows appear in the diff and the complete property snapshots are compared in the roundtrip. Parts not parsed by the reader may appear in the diff only through the file hash line.
9. **DataTable must be present:** without `AthenaRangedWeapons.uasset` (or a matching table), stats are missing and the UAssetGUI path for the DataTable is blocked. The edited DataTable must contain the original target row; if an edited WID additionally points to another row, OFMT warns and still verifies/diffs the table against the target row.
10. **Replacing copies only the WID:** dependencies of the custom/source weapon (meshes, ammo assets, other tables) are not packed. Its own `WeaponStatHandle` must point to a row present in the target build. A class change may be unusable in game.
11. **Unknown DataTable/stat structure:** the reader reads every actual row column dynamically; stat and DataTable grid editors show and edit all existing columns (including AthenaRangedWeapons, AthenaMeleeWeapons and seasonal *RangedWeapons). The full schemas (164 ranged/78 melee columns) come from the UE 4.26 14.30 SDK dump; a comparison against real 14.60 tables is still pending. Additional or different 14.60 columns appear automatically in the editor but are not prefilled by a schema.
12. **Packages are not tested in game:** no launch of Fortnite, no loading in the build, no anti-cheat/online test. The package is structurally verified, nothing more.
13. **IoStore only with `retoc`:** external tool, not bundled; output depends on the `retoc` version. On this machine `retoc 0.1.5` was used.
14. **Unencrypted classic paks:** the direct pak scan reads only unencrypted paks and only asset extensions; large build paks are not recommended as a content source (exported `.uasset/.uexp` are better).
15. **UI not interactively tested:** the overlay (including new mode A) compiles; a click/screenshot test in WinUI was not performed. The ViewModel logic is not covered by UI automation.
16. **No batch edit, no undo, no restore button:** UAssetGUI mode processes one target weapon per build; backups are in the workspace, restoring is done manually by the user.
17. **`repak` optional:** if `repak` is missing, the built-in `PakReader` check remains. On this machine `repak 0.2.3` was present.

---

## 10. What is needed from the user

As of 2026-12-15, real 14.60 files are missing. For a real test, OFMT needs the following from the **user's own local 14.60 build**:

1. **Path to the local 14.60 build** (or to `FortniteGame\Content\Paks`) for `weapons inspect <path>` so the container type (classic vs. IoStore) can be determined. Please provide the output or select the build folder in the app.
2. **Exported original assets**, preferably in one folder retaining their existing structure:
   - at least one `WID_*.uasset` (plus `.uexp` if split),
   - the linked DataTable, typically `AthenaRangedWeapons.uasset` (plus `.uexp` if split),
   - optionally another WID for path C or your own WID for path D.
   Export from your own build (e.g. FModel/retoc); no files are downloaded from Epic. The DataTable must not be missing, otherwise neither stats nor the DataTable part of the UAssetGUI path can be tested.
3. **For the UAssetGUI path:** the files edited in UAssetGUI as **separate copies** (`.uasset` + `.uexp` if applicable) – do not overwrite originals.
4. **Paks target folder** and approval for a local test; OFMT does not overwrite anything.
5. **Feedback from the local test:** does 14.60 load the `_P` package (classic or IoStore), do the changed values appear, and are WID/DataTable assets recognized correctly? This lets the untested points be checked and documented specifically.

---

## 11. Tools and licenses (new in Phase 4)

- **UAssetAPI 1.1.1** (MIT, source in the repository under `UAssetAPI/`): reading/writing `.uasset`/`.uexp`, embedded `repak` binding for classic paks. Added to `docs/THIRD_PARTY_NOTICES.md`.
- **UAssetGUI** (external, not bundled): graphical tool based on UAssetAPI for the user; OFMT does not launch or embed it.
- **repak** (external, optional, 0.2.3 on this machine): independent verification of classic paks; not bundled, not required.
- **retoc / retoc-cli** (external, optional, 0.1.5 on this machine): IoStore packing; not bundled, not included in the repository.
- **Fixture generator** (`tools/Ofmt.WeaponFixtureGenerator`): generates synthetic test files (including `--uassetgui-edits`), no game content.
- **FNGameProj-14.60**: used only as source/header reference for field names; no assets or projects adopted or bundled.
- **Hub references:** `ObjectPivotPoint.uasset`, `Config.rar` and the attached `.ini` files (DefaultEngine, DefaultGame, DefaultInstallBundle, WindowsEngine, WindowsGame) are user/reference material for the engine path and not part of the weapon module.
