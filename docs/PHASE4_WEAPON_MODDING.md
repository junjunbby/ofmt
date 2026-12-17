# OFMT – Phase 4: Waffen-Assets lesen und ersetzen

**Datum:** 15.12.2026  
**Status:** Kernbibliothek, CLI, WinUI-Overlay, Fixture-Generator und 22 neue Tests implementiert. Solution-Build: 0 Warnungen, 0 Fehler. Tests: **76 von 76 bestanden** (54 bestehende + 22 neue).  
**Getestet mit:** synthetischen UE-4.26-Fixtures (WID + DataTable, Single- und Split-Export, UAssetGUI-edited Fixtures, klassisches `.pak` und IoStore via `retoc`). Die „UAssetGUI-edited“-Fixtures sind mit UAssetAPI erzeugte Testdateien; die UAssetGUI-Anwendung selbst wurde nicht ausgeführt.  
**Nicht getestet:** ein echter Fortnite-14.60-Build, echte 14.60-WID-/DataTable-Dateien, das Laden der Pakete im Spiel und die WinUI-Oberfläche per Klick/Screenshot. Auf dem Rechner liegt kein 14.60-Build (erneut geprüft am 15.12.2026, siehe Abschnitt 2.2).  
**Grenzen:** Nur lokale, rechtmäßig eigene Dateien. Keine Downloads von Epic oder der Hub-Engine, keine Entschlüsselung, keine Umgehung von Anti-Cheat oder Online-Schutz, keine Änderung an Phase 3 oder am Design `docs/UNIVERSAL_ASSET_CONVERSION_DESIGN.md`. Die angehängten Hub-Configs und `ObjectPivotPoint.uasset` sind reine Referenz; OFMT kopiert oder verändert sie nicht.

---

## 1. Kurzfassung

OFMT kann Waffen-Assets aus einem lokalen, vom Nutzer bereitgestellten Build lesen, Rohwerte und lesbare Werte anzeigen, Eigenschaften ändern und vorhandene Assets ersetzen. **Hauptweg für das Ersetzen vorhandener Waffen ist der UAssetGUI-Weg:** Assets in UAssetGUI bearbeiten, als separate `.uasset`/`.uexp`-Dateien speichern, und OFMT prüft, diffed, sichert, paketiert und deployt. Alternativ bearbeitet OFMT die Eigenschaften direkt über UAssetAPI (dieselbe Bibliothek, auf der UAssetGUI aufbaut).

| Weg | Funktion | Status |
|---|---|---|
| A (Hauptweg) | **UAssetGUI-edited assets**: in UAssetGUI bearbeitete WID und/oder DataTable (`AthenaRangedWeapons`) als separate Dateien einsetzen | mit Fixtures getestet: beide Dateien, nur Tabelle, nur WID, Export-Umbenennung (WID und DataTable), andere DataTable-Zeilen, Split/Single und Mischbetrieb, Roundtrip, Pak, IoStore |
| B | Eigenschaften direkt in OFMT ändern (z. B. `DmgMid`, `ClipSize`, `FiringRate`, `Rarity`, `MinLevel`) | mit Fixtures getestet, Roundtrip bestanden |
| C | Anderes vorhandenes Waffen-Asset an die Stelle der Zielwaffe setzen | mit Fixtures getestet |
| D | Eigenes `.uasset` einsetzen | mit Fixtures getestet; Nicht-Waffen-Assets werden abgewiesen |
| Paket | Klassisches `*_P.pak` (V8B, Zlib, Mount `../../../`) | mit Fixtures gebaut, mit `PakReader` und `repak info/list` gelesen |
| Paket | IoStore `*_P.utoc/.ucas/.pak` über `retoc to-zen --version UE4_26` | mit Fixtures gebaut, mit `retoc info/list` geprüft; im Spiel ungetestet |

Sicherheitsregeln sind umgesetzt: Originale und unveränderte Quellen werden nie überschrieben, vor jeder Änderung wird ein Backup angelegt, jede Änderung wird vor dem Schreiben als Diff alt → neu angezeigt, Fehler werden klar gemeldet, und Deployment verweigert das Überschreiben vorhandener Dateien.

---

## 2. 14.60: Engine-Weg, Hub-Antworten, Container-Typ und lokale Lage

### 2.1 Was belegt ist

- Fortnite 14.60 läuft laut Community-Modding-Projekten (FNGameProj-14.60 als Fork des 14.30-Projekts) auf **Unreal Engine 4.26**; 14.30/13.40 werden ebenfalls 4.26 zugeordnet.
- Die echten 14.60-Header aus FNGameProj-14.60 bestätigen die Felder `FDataTableRowHandle WeaponStatHandle`, `EFortRarity Rarity`, `EFortItemTier Tier`, `AmmoData`, `DisplayName`, `MinLevel`, `MaxLevel`, `HitNotifyDuration` in der WID sowie `DmgPB`, `DmgMid`, `DmgLong`, `DmgMaxRange`, `FiringRate`, `ClipSize`, `ReloadTime`, `MaxSpareAmmo`, `BulletsPerCartridge`, `Spread` in den Waffen-Stats.
- Bei UE 4.26 ist `Use IOStore` standardmäßig **aus**; klassische `.pak`-Mods sind für Fortnite 14.30 belegt. Ein Web-Fund zu einem 14.60-Mod listet `*_P.pak/.sig/.ucas/.utoc` und könnte auf IoStore hindeuten. Das ist **nicht geklärt**.
- Die vom Nutzer angehängten Hub-Configs zeigen für das 14.x-Community-Projekt:
  - `DefaultEngine.ini`, Abschnitt `[/Script/UnrealEd.ProjectPackagingSettings]` (Zeile 22): `StagingDirectory=(Path="F:/Utoc Output")`, `UsePakFile=True`, `bUseIoStore=True`, `bGenerateChunks=True`, `bForceOneChunkPerFile=True`, `PakFileCompressionFormats=Oodle`, `DefaultChunkID=300` (Zeile 86).
  - `WindowsGame.ini` (Plattform-Override): `UsePakFile=True`, `bUseIoStore=True`, `bGenerateChunks=True`, `bForceOneChunkPerFile=False`, `DefaultChunkID=300`, vier `PrimaryAssetTypesToScan`-Einträge mit `ChunkId=300` (AthenaCharacter, AthenaDance, FortPlaylistAthena, Level) und `bShouldAcquireMissingChunksOnLoad=True`.
  - `DefaultGame.ini`: dieselben vier `PrimaryAssetTypesToScan`-Einträge mit `ChunkId=300` sowie `bShouldAcquireMissingChunksOnLoad=True` (Zeile 367).
  - `DefaultInstallBundle.ini`: Launcher-/Install-Bundle-Tags (`Startup`, `StartupOptional`, …) mit `FileRegex`-Mustern für `chunk0`…`chunk13`, `pakchunkearly` und `pak|sig|ucas|utoc`. Das beschreibt die Chunk-Auslieferung des Engine-Projekts, nicht den Waffen-Mod-Weg.
  - `WindowsEngine.ini`: Laufzeit-/Renderer-Einstellungen (Audio, RHI, Replay, `DefaultProviderName=LauncherChunkInstaller`); keine Paket- oder Chunk-ID-Vorgabe für Mods.

**Einordnung:** Die Configs sind 14.x-**Projekt**-Configs aus dem Hub und belegen, dass der dortige Engine-/Koch-Weg IoStore (`bUseIoStore=True`) und Chunking (`300`) verwendet. Sie sind **kein Nachweis** dafür, welche Container der 14.60-Client tatsächlich lädt oder ob eine 14.40-Engine mit 14.60-Inhalten kompiliert. Das bleibt bis zum echten 14.60-Build offen.

### 2.2 Lokale Lage (erneut geprüft am 15.12.2026)

- **Kein 14.60-Build, keine `WID_*.uasset`/`AthenaRangedWeapons.uasset` aus 14.60** auf dem Rechner. Unter `Downloads` existiert keine `AthenaRangedWeapons.uasset`; die einzige WID ist `Downloads/Ventex24.20Modding/.../WID_Shotgun_Standard_Athena_Ventex.uasset` (24.20, Gegenprobe in Abschnitt 3.4).
- `Downloads/Fortnite` ist ein **UEFN-28.30-Build** (Engine 5.4, Build vom 23.02.2024, `FortniteGame/Content/Paks/UEFNFortniteGame-WindowsUEFN.pak/.utoc/.ucas`), kein 14.60-Build.
- Neu von der Hub-Anleitung liegen in `Downloads`: `ObjectPivotPoint.uasset` (111.555 Bytes) und `Config.rar` (die angehängten Configs stammen daraus). Beide wurden nicht ins Projekt oder in eine Engine kopiert.
- Die Exporte unter `Downloads/1adf.../Output/Exports` enthalten nur 2 `.uasset` (keine Waffen, keine `AthenaRangedWeapons`).

### 2.3 Hub-Anleitung für 14.40 und später: was zu 14.60 passt und was nicht

Die Hub-Antwort beschreibt einen **Engine-/Koch-Ablauf** („für 14.40 und spätere Versionen inklusive Engine-Fixes“):

1. 14.40-Engine-Build von `FortniteModdingHub/UnrealEngine` holen und kompilieren.
2. `ObjectPivotPoint.uasset` nach `Engine\Content\Functions\Engine_MaterialFunctions02\WorldPositionOffset` legen.
3. `14.30.uproject` kompilieren.
4. Compile-Fehler beheben: `UCameraShake` durch `UCameraShakeBase` ersetzen.
5. `rail_api64.dll` nach `Saved\StagedBuilds\WindowsNoEditor\FortniteGame\Binaries\ThirdParty\Tencent\Win64\` kopieren.
6. Normal paketieren.
7. Mitgelieferte `.ini`-Dateien nutzen; Chunk-ID `300` im Asset Manager oder in den `.ini`-Dateien durch die gewünschte Chunk-Nummer ersetzen.

| Hub-Punkt | Für 14.60 / unseren Weg |
|---|---|
| Engine-Fork 14.40, `.uproject` kompilieren, `UCameraShakeBase`-Fix | Nur nötig, wenn man eigene Inhalte mit der Community-Engine **kocht/paketiert**. Vom Hub für 14.40+ beschrieben, also auch für 14.60 gemeint; von uns **nicht** geprüft (keine Engine geladen, kein 14.60-Build). Für das Ersetzen vorhandener WID/DataTable mit UAssetGUI/OFMT **nicht nötig**. |
| `ObjectPivotPoint.uasset` | Nur eine Engine-Materialfunktion für den Koch-/Kompilierweg. **Nicht Teil des Waffen-Moduls**; nicht benötigt, um WID/DataTable zu lesen, zu ändern oder `_P`-Pakete zu bauen. Datei liegt beim Nutzer, wird von OFMT weder gelesen noch kopiert. |
| `rail_api64.dll` | Nur für den gestagten Engine-/Client-Ablauf des Hub-Projekts. **Nicht Teil des Waffen-Moduls**; OFMT kopiert keine Binärdateien/DLLs und lädt keine herunter. |
| Chunk-Configs (`bGenerateChunks`, `bForceOneChunkPerFile`, `DefaultChunkID=300`, `ChunkId=300`, `bShouldAcquireMissingChunksOnLoad`) | Nur für Unreal-Kochen/Staging mit Chunk-Paks relevant. **OFMT braucht keine Chunk-IDs** (siehe Abschnitt 5.3) und liest oder schreibt diese `.ini`-Dateien nicht. „300“ nur ersetzen, wenn man später den Engine-Weg nutzt – nicht für OFMT-Builds. |
| „Normal paketieren“ / Chunks | Der Hub-Nutzer sagte, Waffen-Assets werden mit **UAssetGUI** bearbeitet und dann paketiert. UAssetGUI selbst **paketiert keine `.pak`-Dateien**; es liefert das bearbeitete Asset. Das Paketieren übernimmt OFMT (klassisch oder IoStore), ohne Engine und ohne Chunk-Config. |
| `bUseIoStore=True` in den Hub-Configs | Starker Hinweis, dass der 14.x-Engine-Projektweg IoStore-Container staged (`StagingDirectory=F:/Utoc Output`). Kein Nachweis für den 14.60-Client; vor dem Build mit `weapons inspect` am echten Build prüfen. |

### 2.4 Wie der Container-Typ am echten Build festgestellt wird

Vor dem Bauen den lokalen Build bzw. den Paks-Ordner prüfen:

```text
ofmt.exe weapons inspect "<Pfad zum Build oder zu FortniteGame\Content\Paks>"
```

Die Ausgabe zeigt:

- Anzahl `.uasset`, `.pak`, `.utoc`, `.ucas`,
- `UsesIoStore` (mindestens eine `.utoc`/`.ucas` vorhanden),
- `HasClassicPak`,
- gefundene Versionshinweise (`Build.version`, `.uproject`, Pfadname mit `14.60`),
- gefundene Werkzeuge `retoc` und `repak`,
- aufgelösten Paks-Ordner (`FortniteGame\Content\Paks`).

Regel für die Paketwahl:

- Nur `.pak` (keine `.utoc/.ucas`): **klassisches `*_P.pak`** verwenden.
- `.utoc/.ucas` vorhanden und Build lädt IoStore: **IoStore-Ausgabe** wählen. Eine klassische `_P.pak` kann in einem reinen IoStore-Build ignoriert werden; OFMT warnt, wenn ein Build-Ordner mit `.utoc/.ucas` als `--build-folder`/Build-Ordner angegeben wird und klassisch gebaut wird.
- Beide Container vorhanden: mit dem Nutzer abklären, welcher von 14.60 tatsächlich geladen wird; nicht raten.

### 2.5 Keine Schlüssel, keine Entschlüsselung

- Verschlüsselte oder signierte `.pak`-Dateien werden nicht gelesen; es werden keine AES-Schlüssel verwendet oder beschafft.
- IoStore-Container werden nicht entpackt. Um echte 14.60-Assets zu bearbeiten, müssen WID- und DataTable-Dateien als exportierte `.uasset`/`.uexp` vorliegen (z. B. mit FModel/retoc aus dem eigenen Build exportiert).
- OFMT arbeitet ausschließlich auf lokalen Dateien und verändert weder Anti-Cheat noch Online-Systeme.

---

## 3. Was gelesen und angezeigt wird

### 3.1 Unterstützte Quellen

- Einzelne WID-`.uasset` (Single-File oder Split mit `.uexp`; bei Split muss die `.uexp` neben der `.uasset` liegen).
- Ein Ordner mit exportierten Assets (rekursiv), typischerweise `WID_*.uasset` plus `AthenaRangedWeapons.uasset`.
- Ein klassisches, unverschlüsseltes `.pak` oder ein Ordner mit solchen Paks, wenn keine losen WID-Dateien vorliegen. OFMT versucht dann, passende `.uasset/.uexp`-Einträge (WID_, Weapon, RangedWeapons, MeleeWeapons) in einen Temp-Cache zu lesen.
- Nicht unterstützt: verschlüsselte Paks, IoStore-Entpacken, `.utoc`-Scans ohne Export.

### 3.2 WID und verknüpfte DataTable

Statistiken wie Schaden, Feuerrate, Magazin und Nachladezeit stehen in Fortnite **nicht** in der WID selbst. Die WID enthält `WeaponStatHandle` (DataTable-Import + `RowName`). Der Reader:

1. liest die WID (`FortWeaponRangedItemDefinition`, `FortWeaponMeleeItemDefinition` oder andere `FortWeapon*ItemDefinition`),
2. löst `WeaponStatHandle` auf Tabelle und Zeile auf,
3. sucht die DataTable (z. B. `AthenaRangedWeapons.uasset`) im selben Scan,
4. zeigt die Stats der Zeile als weitere Eigenschaften mit Rolle `Stat table`.

Fehlt die DataTable, wird die Waffe trotzdem angezeigt, die Stats fehlen aber mit klarer Warnung; Stat-Änderungen und der UAssetGUI-Weg für die DataTable sind dann gesperrt. Fehlt die Zeile in der Tabelle, gibt es ebenfalls eine Warnung.

### 3.2.1 Vollständige Waffenwerte: AthenaRangedWeapons, AthenaMeleeWeapons und saisonale *RangedWeapons

OFMT liest und schreibt Waffen-DataTables **dynamisch aus der jeweiligen Zeilenstruktur**: Der Stat-Editor (`WeaponStatEditor.Load`/`SaveOverride`) und der DataTable-Grid-Editor (`DataTableGridEditor.Open`/`SetCell`/`Save`) übernehmen jede tatsächlich in der Zeile vorhandene Spalte – unabhängig davon, ob sie im Schema steht, umbenannt ist oder erst in einer späteren 14.x-Tabelle dazukam. Es gibt keine 13-Spalten-Beschränkung in der Anzeige oder beim Speichern. Jede Zeile wird beim Laden vollständig aufgelistet; Änderungen werden über den UAssetAPI-Workbench-Pfad geschrieben und nach dem Speichern erneut gelesen (Read-back-Prüfung). Der Grid-Editor übernimmt dabei den kanonischen Wert aus dem Asset (z. B. Enum-Vollname, normalisierte Zahl, Objekt-Index), damit UI und Speicherprüfung identisch sind.

**Tabellenerkennung (`DataTableSchemas.ForTableName` / `Resolve`):** `AthenaRangedWeapons` und alle saisonalen Varianten mit `RangedWeapons`/`RangedWeapon` im Namen (z. B. `AthenaRangedWeapons_SX`, `AthenaRangedWeapons_S16`, `SeasonalRangedWeapons`; Pfad und `.uasset`-Endung werden ignoriert) nutzen das vollständige Ranged-Schema; `AthenaMeleeWeapons` und `*MeleeWeapons*` das Melee-Schema. `AthenaMeleeWeapons` wird vor der Ranged-Erkennung geprüft.

**Schemas für neue Tabellen** (`DataTableSchemas.RangedWeapon`, `MeleeWeapon`, `SeasonalRangedWeapon`):

- **Ranged (`FortRangedWeaponStats`, 164 Spalten):** 68 Basisfelder (`FFortBaseWeaponStats`) + 96 Ranged-Felder (`FFortRangedWeaponStats`). Gültig für `AthenaRangedWeapons` und saisonale `*RangedWeapons`.
- **Melee (`FortMeleeWeaponStats`, 78 Spalten):** dieselben 68 Basisfelder + 10 Melee-Felder (`FFortMeleeWeaponStats`).
- **Saisonal:** gleiche Spalten und Row-Struct wie `AthenaRangedWeapons` (`SeasonalRangedWeapon` ist ein Alias auf `RangedWeapon`).
- **Nicht-skalare Spalten:** `NamedWeightRow`, `DmgScaleTableRow`, `EnvDmgScaleTableRow`, `ImpactDmgScaleTableRow`, `SurfaceRatioRowName`, `DurabilityRowName` (`Name`), `ReloadType` (`Enum`, `EFortWeaponReloadType`) sowie `DmgScaleTable`, `EnvDmgScaleTable`, `ImpactDmgScaleTable` (`Object`, CurveTable), `Durability` (`Object`, DataTable) und `ChargeDamageMultiplierCurve` (`Object`, CurveFloat). Diese werden beim Anlegen einer neuen Tabelle mit ihrem echten Typ vorbefüllt (`CreateDataTable`/`CreateSchemaProperty`), nicht als Float/Name-Ersatz.
- **Kompatibilität:** `DataTableSchemas.Weapon` / `ForItem(ItemKind.Weapon)` bleibt der kompakte 13-Spalten-Startsatz für generische neue Tabellen (`<ItemId>_Stats`), jetzt mit `Durability` als `Object`/`DataTable` wie in der echten Struktur. Sobald der Tabellenname eine Athena-/saisonale Waffentabelle ist (oder `ForRowStruct` mit passendem Tabellennamen bzw. `FortMeleeWeaponStats` aufgerufen wird), liefern `ForTableName`/`Resolve` das vollständige Schema. Der Tabellenname hat Vorrang; ein widersprüchlicher expliziter Row-Struct wird beim Anlegen durch den kanonischen Schema-Row-Struct ersetzt, damit Spalten und `RowStruct` nie auseinanderlaufen. Das Item-Studio, der generische DataTable-Dialog und die CLI nutzen diese Auflösung; `ItemDataTableService.CreateForItem` legt alle Schema-Spalten inklusive Enum-/Object-Spalten an.

**Spaltenlisten (Quelle: 4.26.0-14456520+++Fortnite+Release-14.30-SDK-Dump, gleiche Season/UE-4.26 wie 14.60; kein 14.60-Build vorhanden):**

Gemeinsame Basis `FFortBaseWeaponStats` (68, in dieser Reihenfolge):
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

Ranged zusätzlich `FFortRangedWeaponStats` (96):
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

Melee zusätzlich `FFortMeleeWeaponStats` (10):
  `RangeVSEnemies`, `ConeYawAngle`, `ConePitchAngle`, `SwingPlaySpeed`, `SwingTime`, `BuildingConeAngle`
  `BuildingConeAnglePitch`, `RangeVSBuildings2D`, `RangeVSBuildingsZ`, `RangeVSWeakSpots`

**Einordnung der Quelle:** Der 14.30-Dump ist die nächstliegende verfügbare UE-4.26-Referenz für 14.60; die in `docs/PHASE4_WEAPON_MODDING.md` Abschnitt 2.1 genannten, aus echten 14.60-Headern bestätigten Felder (`DmgPB`, `DmgMid`, `DmgLong`, `DmgMaxRange`, `FiringRate`, `ClipSize`, `ReloadTime`, `MaxSpareAmmo`, `BulletsPerCartridge`, `Spread`) sind enthalten. Ob ein echter 14.60-Export weitere, weniger oder anders benannte Spalten enthält, ist ohne 14.60-Dateien ungeprüft. Genau dafür ist der Editor dynamisch: Vorhandene Spalten werden auch ohne Schema angezeigt und bearbeitet (Test mit zusätzlichen Spalten `OfmtCustomDynamicFloat` und `OfmtCustomDynamicEnum` in `tests/Ofmt.Tests/WeaponStatsCoverageTests.cs`), einschließlich unbekannter Skalar-, Enum-, Object- und Referenzspalten. Die Schema-Defaults sind sichere Startwerte für neue synthetische Tabellen und ersetzen keine echten 14.60-Werte.

### 3.3 Anzeige

Pro Waffe:

- ID/Dateiname/Klasse, Anzeigename (aufgelöster Text oder Dateistamm, wenn der FText nur einen lokalisierten Schlüssel enthält),
- Seltenheit (`Rarity`), Item-Tier, Munition (`AmmoData`), Stat-Tabelle und Zeile,
- Schaden nah/mittel/fern, Feuerrate, Magazin, Nachladezeit, max. Reservemunition, Pellets,
- berechneter DPS (nur Anzeige): `(DmgMid ?? DmgPB ?? DmgLong) × FiringRate × (BulletsPerCartridge ?? CartridgePerFire ?? 1)`.

Eigenschaftsliste (durchsuchbar und filterbar nach „Alle“, „Nur bearbeitbare“, „WID“, „Stat table“):

- **Rohwert** und **lesbarer Wert** nebeneinander, z. B. `DmgMid`: Rohwert `25.07`, lesbar `25.07 damage`; `FiringRate`: `5.5 shots/s`; `ReloadTime`: `2.3 s`; `ClipSize`: `30 rounds`; `Rarity`: `EFortRarity::Rare` → `Rare`; `AmmoData`: `/Game/.../AthenaAmmoDataRifles.AthenaAmmoDataRifles` → `AthenaAmmoDataRifles`; `WeaponStatHandle` → `table AthenaRangedWeapons · row ...`.
- Nicht editierbare Eigenschaften sind mit `READ`, editierbare mit `EDIT` markiert.
- Alle vorhandenen WID- und Zeilen-Eigenschaften werden aufgenommen, unbekannte Namen mit Rohwert und Typ.

Die UI zeigt Liste (Name/ID, Datei, Kernwerte, Zeile), Detailbereich, Eigenschaftsliste mit Suche/Filter und ein Aktivitätsprotokoll im Stil des Asset Browsers.

### 3.4 Echte 24.20-Gegenprobe (nicht 14.60)

`WID_Shotgun_Standard_Athena_Ventex.uasset` (5.483 Bytes, modernes UE-5-Asset) wurde mit dem Reader gelesen: Klasse `FortWeaponRangedItemDefinition`, Anzeigename „Ventex Pump Shotgun“, `Rarity=EFortRarity::Transcendent`, `AmmoData=AthenaAmmoDataShells`, `WeaponStatHandle` → `AthenaRangedWeapons` / `Shotgun_Standard_Athena_VR_Ore_T03`; die DataTable war im Ordner nicht vorhanden und wurde als fehlend gemeldet. Das belegt, dass der Reader außerhalb der Fixtures echte WID-Dateien lesen kann; es belegt **nicht** 14.60-Kompatibilität.

---

## 4. Ändern und Ersetzen

### 4.1 Weg A (Hauptweg): UAssetGUI-edited assets

Dieser Weg ist in der UI als **Modus A** vorausgewählt und in der CLI über `--edited-wid` / `--edited-table` verfügbar. Er ist für Nutzer gedacht, die Waffen-Assets bereits in **UAssetGUI** bearbeiten.

**Wer macht was:**

| Schritt | UAssetGUI (Nutzer, extern) | OFMT |
|---|---|---|
| 1. Original-Assets besorgen | — | Scan des lokalen Export-Ordners mit `WID_*.uasset` + `AthenaRangedWeapons.uasset` (+ `.uexp`); Zielwaffe und verknüpfte Zeile werden erkannt. Export selbst (z. B. FModel/retoc) macht der Nutzer außerhalb von OFMT. |
| 2. Asset bearbeiten | WID (`WID_*.uasset`) und/oder Stat-Tabelle (`AthenaRangedWeapons.uasset`) in UAssetGUI öffnen, Werte ändern. | — |
| 3. Gültiges Asset speichern | In UAssetGUI als **eigene Kopie** speichern: `.uasset` und – falls Split – die zugehörige `.uexp` im selben Ordner. Originale nicht überschreiben. | — |
| 4. Dateien auswählen | — | UI: „CHOOSE EDITED WID (.uasset)“ und/oder „CHOOSE EDITED DATATABLE (.uasset)“. CLI: `--edited-wid <datei>` und/oder `--edited-table <datei>`. |
| 5. Validierung | — | WID muss eine Waffen-Item-Definition sein; DataTable muss die Ziel-Zeile (`RowName`) enthalten; Datei darf nicht das Original selbst oder inhaltsgleich sein; `.uexp` wird automatisch mitgelesen. Fehler nennen Grund und „Nothing was written“. |
| 6. Diff alt → neu | — | Vor dem Schreiben: alle geänderten WID-Eigenschaften und/oder alle geänderten Properties der Ziel-Zeile **und aller anderen DataTable-Zeilen** (geändert, hinzugefügt, entfernt; Rohwert + lesbarer Wert), Datei-Hash-Zeile für WID/DataTable, Klasse, Export-Hinweise. |
| 7. Backup | — | Kopie der Originale (WID und/oder DataTable inkl. Companion-Dateien) unter `Backup/FortniteGame/Content/...`; Kopie der bearbeiteten Quelldateien unter `Backup/UAssetGUI/Weapon/` bzw. `Backup/UAssetGUI/DataTable/`. |
| 8. Gültiges Asset schreiben | — | Interne Exportnamen werden bei Bedarf auf den Zielnamen umbenannt (WID → Ziel-ID; DataTable → Tabellenname aus `WeaponStatHandle`). Schreiben nur nach `Staging/FortniteGame/Content/...` als Split `.uasset` + `.uexp`. |
| 9. Roundtrip prüfen | — | Staging-Dateien werden neu geöffnet: Exportname und Klasse müssen passen; WID-Properties bzw. **alle DataTable-Zeilen** werden über einen rekursiven Snapshot (Structs, Arrays, Maps, Text, Referenzen, Skalare) mit den bearbeiteten Quelldateien verglichen; Zeilenzahl und Ziel-Zeile müssen stimmen. |
| 10. Paket bauen & deployen | UAssetGUI paketiert **nicht**. | Klassisches `*_P.pak` oder IoStore (`retoc`), Verifikation mit `PakReader`/`repak` bzw. `retoc info/list`; Deployment kopiert nur neue Dateien in den Paks-Ordner. |

**Wichtig:**

- Bearbeitete WID und bearbeitete DataTable können **einzeln oder zusammen** eingesetzt werden. Nur Tabelle: Staging/Pak enthalten nur `AthenaRangedWeapons.uasset/.uexp`. Nur WID: Staging/Pak enthalten nur die Ziel-WID (die Stat-Zeile kommt dann aus dem Build des Nutzers).
- Für eine bearbeitete DataTable muss die **Original-Tabelle mit Ziel-Zeile** im Scan geladen sein (sie liefert Zielpfad, `RowName`, Diff-Basis und Backup). Ohne sie: klare Fehlermeldung, kein Workspace.
- Wenn die bearbeitete WID auf ein anderes `WeaponStatHandle` zeigt als das Ziel, warnt OFMT; die WID behält ihr eigenes Handle. Ist zusätzlich die DataTable bearbeitet, wurde sie gegen die **ursprüngliche Ziel-Zeile** validiert, gediffed und geprüft (nicht gegen die neue Zeile der WID); auch darauf weist OFMT hin.
- Die ganze bearbeitete DataTable wird gepackt. Änderungen an anderen Zeilen (z. B. Shotgun) erscheinen deshalb vor dem Schreiben im Diff und werden im Roundtrip für alle Zeilen geprüft.
- Wenn die bearbeitete WID oder Tabelle nicht als `.uexp`-Begleiter vorliegt, obwohl sie ein Split-Export ist, meldet OFMT den Parse-Fehler mit dem Hinweis, die passende `.uexp` daneben zu legen.
- Builder, CLI-Vorschau und App nutzen dieselbe Validierungs- und Diff-Logik (`WeaponEditedAssetInspector`); Pfad-, Original-, Inhaltsgleichheits- und Zeilenprüfungen liefern dadurch überall dieselben Regeln und Meldungen.
- **Asset-Hash:** Für Identitäts- und Unverändert-Prüfungen wird bei Split-Exporten nicht nur die `.uasset`-Hülle gehasht, sondern `.uasset` + vorhandene `.uexp` (sowie `.ubulk`/`.uptnl`). Grund: Bei UE4-Split-Exporten kann die `.uasset`-Hülle identisch sein, während alle geänderten Werte in der `.uexp` stehen. Ein reiner Header-Vergleich würde Änderungen fälschlich als „identisch“ ablehnen oder übersehen.
- Der Diff zeigt alle ausgelesenen Eigenschaften der WID und alle DataTable-Zeilen. Komplexe WID-Properties (Structs, Arrays, Texte, Referenzen) werden im Diff über die vom Reader erzeugte Zusammenfassung dargestellt; Änderungen darin erscheinen ggf. nur als Datei-Hash-Zeile (`AssetFile`). Die vollständige Struktur wird im Roundtrip per rekursivem Snapshot und über die Pak-Prüfung abgesichert, nicht Property-für-Property erklärt.

**CLI-Beispiele:**

```text
ofmt.exe weapons build "<OriginalExportOrdner>" --weapon WID_Assault_Auto_Athena_R_Ore_T03 ^
  --edited-wid "<UAssetGUI>\WID_Assault_Auto_Athena_R_Ore_T03.uasset" ^
  --edited-table "<UAssetGUI>\AthenaRangedWeapons.uasset" ^
  --name MyGuiMod --out "<Workspace>" --paks "<PaksOrdner>"

ofmt.exe weapons build "<OriginalExportOrdner>" --weapon <zielId> ^
  --edited-table "<UAssetGUI>\AthenaRangedWeapons.uasset" --name MyStats --out "<Workspace>"
```

Die CLI gibt den Diff **vor** dem Schreiben aus („Diff (old → new, preview before writing)“), baut danach, verifiziert und deployt optional mit `--paks`.

**Grenzen des UAssetGUI-Wegs:**

- OFMT ruft UAssetGUI nicht automatisch auf und ändert keine `.uasset`-Datei in einem UAssetGUI-Format jenseits der Standard-UAssetAPI-Dateien; der Nutzer bearbeitet und speichert in UAssetGUI selbst.
- Kein Batch-Import und kein automatisches Bearbeiten von UAssetGUI-JSON-Exporten; pro Build wird eine Zielwaffe mit optional einer WID- und einer DataTable-Datei verarbeitet.
- Komplexe Eigenschaften (Referenzen, Structs, Arrays, Texte) werden im Diff über die Reader-Zusammenfassung bzw. Datei-Hash sichtbar; gezieltes Editieren im UAssetGUI-Weg ist Sache von UAssetGUI. Die Roundtrip-Prüfung vergleicht die vollständigen Property-Snapshots.
- Die bearbeitete DataTable muss die Ziel-Zeile enthalten; eine ganz andere Tabelle mit anderem `RowStruct` wird nicht umgebaut.
- 14.60-Kompatibilität der Dateien bleibt ungetestet, bis ein echter 14.60-Build und echte Assets vorliegen.

### 4.2 Weg B: Eigenschaften direkt in OFMT ändern

Bearbeitbar sind skalare Eigenschaften der WID und der verknüpften Stat-Zeile:

- `Float`: z. B. `DmgPB`, `DmgMid`, `DmgLong`, `FiringRate`, `ReloadTime`, `Spread`, `HitNotifyDuration`
- `Int`: z. B. `ClipSize`, `MaxSpareAmmo`, `MinLevel`, `MaxLevel`, `BulletsPerCartridge`
- `Bool`: z. B. `bIsDroppable`
- `Enum`: `Rarity` (`EFortRarity`) und `Tier` (`EFortItemTier`)

Nicht bearbeitbar: Referenzen, Texte, Namen, Structs, Arrays (z. B. `WeaponStatHandle`, `DisplayName`, `AmmoData`, `WeaponActorClass`).

Prüfungen vor dem Schreiben:

- Eigenschaft existiert und ist bearbeitbar,
- Zahlenwerte sind endlich und liegen im erlaubten Bereich (z. B. Schaden 0–100.000, Feuerrate 0–1.000, Magazin 0–100.000, Nachladezeit 0–600 s),
- Enum-Werte werden normalisiert (`Mythic` → `EFortRarity::Mythic`); unbekannte Werte werden abgewiesen,
- unveränderte Werte werden abgewiesen,
- doppelte Änderungen derselben Eigenschaft werden abgewiesen.

Ablauf beim Bauen:

1. Diff alt → neu wird in UI/CLI angezeigt.
2. Änderungen werden gegen die aktuellen Werte neu validiert.
3. Backup der geänderten Originale (`.uasset` plus vorhandene `.uexp/.ubulk/.uptnl`) unter `Backup/FortniteGame/Content/...`.
4. Schreiben nur in `Staging/FortniteGame/Content/...`, immer als Split-Export `.uasset` + `.uexp` (UAssetAPI `UseSeparateBulkDataFiles = true`).
5. Roundtrip-Prüfung: Staging-Dateien werden neu mit UAssetAPI geöffnet; jede geänderte Eigenschaft muss den neuen Wert haben, Exportname und Zeile müssen stimmen.
6. Paket bauen und verifizieren.
7. Bundle-Hash (`.uasset` + `.uexp`/Companions) aller Originale erneut prüfen; bei Abweichung Abbruch.

### 4.3 Weg C: Anderes vorhandenes Waffen-Asset einsetzen

- Quelle ist eine andere gescannte WID oder direkt ein WID-`.uasset`-Pfad.
- Die Quelle wird mit demselben Reader validiert (muss eine Waffen-Item-Definition sein).
- Der Haupt-Export der Quelle wird auf den Paketnamen der Zielwaffe umbenannt (z. B. `WID_Shotgun_...` → `WID_Assault_...`), damit sie das Zielpaket ersetzt.
- Die Quelle behält ihre eigenen Eigenschaften und ihren eigenen `WeaponStatHandle`; die verknüpfte Stat-Zeile muss im Ziel-Build existieren. Class-Mismatch (z. B. Melee statt Ranged) erzeugt eine Warnung, weil das Spielverhalten ungeprüft ist.
- Staging enthält nur das Zielpaket (`.uasset/.uexp`), nicht die Quelle unter ihrem alten Namen.
- Backup: Ziel-Original und Quell-Original (Quelle wird nie verändert).
- Roundtrip-Prüfung: Exportname = Ziel-ID, Klasse = Quellklasse, alle Top-Level-Eigenschaften der Quelle unverändert (rekursiver Snapshot inkl. verschachtelter Structs, Arrays, Maps, Texte und Referenzen).

### 4.4 Weg D: Eigenes `.uasset` einsetzen

- Datei-Auswahl `.uasset`; Prüfung mit demselben Reader (Nicht-Waffen wie DataTables werden mit klarer Meldung abgewiesen).
- Identische Datei wie das Ziel, gleicher Inhalt oder das Ziel selbst werden abgewiesen.
- Danach wie Weg C: Export umbenennen, Split-Staging, Verifikation, Backup, Diff.
- Die eigene WID behält ihren `WeaponStatHandle`; zeigt sie auf eine Zeile, die im Ziel-Build nicht existiert, lädt die Waffe ggf. ohne Stats (nicht im Spiel getestet).

### 4.5 Diff und Manifest

Jeder Build schreibt:

- `changes.diff.txt`: alt → neu je Änderung mit Rolle, Rohwert und lesbarem Wert,
- `manifest.json` (`schema: ofmt.weapon-mod/1`): Ziel, Modus, Quelle (`source` bei Ersetzen), `editedAssets` (`weapon`/`dataTable` mit Pfad und Bundle-SHA-256 im UAssetGUI-Modus), Änderungen, Backups mit SHA-256, Staging-Dateien, Ausgabedateien mit SHA-256, Verifikationszeilen, Warnungen, verwendete externe Werkzeuge, Workspace-/Output-Pfade.

---

## 5. Mod-Pakete

### 5.1 Klassisches `.pak`

- Dateiname: `<ModName>_P.pak`; `_P` wird nur einmal angehängt (`My Mod _P` → `My_Mod_P.pak`, Sonderzeichen → `_`).
- Version `V8B` (UE 4.26/klassisch), Kompression Zlib, Mount-Punkt `../../../`.
- Interne Pfade: `FortniteGame/Content/...`, z. B. `FortniteGame/Content/Athena/Items/Weapons/WID_...uasset` und `.uexp`.
- Bau mit eingebautem `PakBuilder`/`PakWriter` (repak-Bindung in UAssetAPI).
- Verifikation: eingebauter `PakReader` liest Version, Mount-Punkt, Eintragsliste und vergleicht alle Dateien byteweise. Wenn `repak` installiert ist, zusätzlich `repak info` und `repak list`.
- Keine Verschlüsselung, keine Signierung (`.sig`).
- Veröffentlicht im Output-Ordner des Workspaces; Deployment kopiert die Datei in den gewählten Paks-Ordner.

### 5.2 IoStore (retoc)

- Voraussetzung: `retoc` ist installiert (auf diesem Rechner `retoc 0.1.5` unter `%USERPROFILE%\.cargo\bin\retoc.exe`). Fehlt `retoc`, bricht der IoStore-Build mit klarer Meldung ab; klassischer Pak-Weg bleibt verfügbar.
- Staging ist immer gesplittet (`.uasset` + `.uexp`) und liegt unter `Staging/FortniteGame/Content/...`, damit `retoc` den Paketpfad aus der Ordnerstruktur ableiten kann.
- Befehl: `retoc to-zen --version UE4_26 <Staging> <Output>/<ModName>_P.utoc`.
- Ergebnis: `<ModName>_P.utoc`, `<ModName>_P.ucas` und eine kleine `<ModName>_P.pak` (Container-Metadaten von retoc). Alle drei Dateien gehören zum Deployment.
- Verifikation: `retoc to-zen` Exit-Code 0, nichtleere Dateien, `retoc info` (Version, Mount `../../../`, Packages/Chunks) und `retoc list` müssen erfolgreich sein.
- **Grenzen:** Das IoStore-Paket wurde nur mit synthetischen UE-4.26-Fixtures (auch UAssetGUI-edited Split-Fixtures) gebaut und mit `retoc info/list` gelesen. Ein Laden in einem echten Fortnite-14.60-Build ist **nicht getestet**. Der IoStore-Weg enthält keine Schlüssel/Signaturen und keine Anpassung an Verschlüsselung; er funktioniert nur, wenn der Build unverschlüsselte Mods aus dem Paks-Ordner lädt.

### 5.3 Chunk-IDs und Hub-Configs (nur Referenz)

- Die Hub-Configs steuern Unreal-Editors Koch- und Staging-Pipeline: `bUseIoStore=True`, `bGenerateChunks=True`, `bForceOneChunkPerFile=True/False`, `DefaultChunkID=300`, `ChunkId=300` in `PrimaryAssetTypesToScan`, `bShouldAcquireMissingChunksOnLoad=True`. Die `300` ist dort ein Platzhalter, der laut Hub für eigene Chunk-Pakete ersetzt wird (oder im Asset Manager).
- OFMT verwendet **keine Chunk-IDs**:
  - Klassisches Pak: eine einzelne `*_P.pak` mit flachen Einträgen unter `FortniteGame/Content/...`; keine `pakchunkN`-Aufteilung, kein Chunk-Manifest.
  - IoStore: `retoc to-zen` packt alle Staging-Dateien in einen `.utoc/.ucas`-Container; auch hier werden keine Chunk-Nummern aus `.ini`-Dateien übernommen.
- Deshalb werden `DefaultEngine.ini`, `DefaultGame.ini`, `DefaultInstallBundle.ini`, `WindowsEngine.ini` und `WindowsGame.ini` **nicht** ins Waffen-Modul übernommen, nicht gelesen und nicht verändert. `ObjectPivotPoint.uasset` und `rail_api64.dll` gehören ebenfalls nur zum Engine-/Koch-Weg aus Abschnitt 2.3.
- Die Hub-Configs bleiben als Referenz für den späteren Engine-Weg dokumentiert; „300“ wird nur dann ersetzt, wenn der Nutzer tatsächlich mit der Community-Engine kocht/paketiert.

### 5.4 Ablage im Build

- `weapons build ... --paks <PaksFolder>` bzw. UI „DEPLOY NEW *_P FILES“ kopiert die Paketdateien in den angegebenen Paks-Ordner (typisch `FortniteGame\Content\Paks`; `weapons inspect` zeigt/ermittelt den Pfad, `--build-folder` liefert Container-Hinweise).
- Deployment verweigert vorhandene Zieldateien (Original oder früherer Mod), kopiert über temporäre Dateien, prüft SHA-256 und entfernt bei Fehlern nur die in diesem Aufruf neu angelegten Dateien. Vorhandene Build-Dateien werden nie geändert oder gelöscht.
- Das Tool startet das Spiel nicht und prüft nicht, ob der Build das Paket akzeptiert; das muss der Nutzer in einem lokalen Test-Build tun.

---

## 6. Bedienung

### 6.1 UI

- Oben in der Toolbar: Schalter **WEAPONS** (blendet das Phase-3-Workspace aus und das Weapon-Overlay ein; Phase 3 bleibt unverändert und erreichbar).
- Links: „SCAN FOLDER“ / „SCAN FILE“ (`.uasset`), Container-/Versionsinfo, Hinweise, Suche, Seltenheits-/Munitionsfilter, „Only weapons with linked stat table“, Waffenliste.
- Mitte: Detailkopf (Name, ID, Datei, Klasse, Kennzahlen, Stat-Tabelle/Zeile, Warnungen) und Eigenschaftsliste mit Suche und Rollenfilter (Rohwert + lesbarer Wert + EDIT/READ).
- Rechts:
  - **Modus A (Standard) „UAssetGUI-edited assets (recommended)“**: Erklärung, „CHOOSE EDITED WID (.uasset)“, „CHOOSE EDITED DATATABLE (.uasset)“, Statusmeldungen; Diff-Vorschau vor dem Schreiben.
  - Modus B „Edit properties in OFMT“: Eigenschaft wählen, Wert eingeben, „ADD CHANGE“; Diff-Vorschau.
  - Modus C „Replace with existing weapon“: andere gescannte Waffe wählen; Diff-Vorschau.
  - Modus D „Insert custom .uasset“: eigene `.uasset` wählen und prüfen lassen; Diff-Vorschau.
  - „BUILD & DEPLOY“: Mod-Name, Workspace, Container (Classic/IoStore), optional Build-Ordner, Paks-Ordner, „BUILD MOD PACKAGE“, „DEPLOY NEW *_P FILES“; Ergebnis mit Pfaden, Verifikation, Warnungen, Deployment und Aktivitätsprotokoll.
- Hinweis: Das Overlay wurde in diesem Lauf nur gebaut (XAML/x:Bind kompiliert), **nicht** per UI-Automation angeklickt oder visuell geprüft. Die Kernlogik dahinter ist durch Tests und CLI-Läufe abgedeckt.

### 6.2 CLI

```text
ofmt.exe weapons inspect <buildOderPaksOrdner>
ofmt.exe weapons scan <ordnerOderDatei> [--detail <weaponId>] [--json <datei>]
ofmt.exe weapons build <quelle> --weapon <zielId> --edited-wid <bearbeiteteWid.uasset> [--edited-table <bearbeiteteTabelle.uasset>] --name MyGuiMod --out <workspace> [--container classic|iostore] [--build-folder <pfad>] [--paks <PaksFolder>]
ofmt.exe weapons build <quelle> --weapon <zielId> --set Stats.DmgMid=99.5 --set Weapon.Rarity=Legendary --name MyMod --out <workspace>
ofmt.exe weapons build <quelle> --weapon <zielId> --replace-weapon <andereIdOderPfad> --name Swap --out <workspace>
ofmt.exe weapons build <quelle> --weapon <zielId> --replace-custom <eigeneWid.uasset> --name Custom --out <workspace>
```

- `--edited-wid` und/oder `--edited-table` sind der UAssetGUI-Weg; beide können kombiniert werden. Sie lassen sich nicht mit `--set`, `--replace-weapon` oder `--replace-custom` mischen.
- `--set` ohne Rollenpräfix sucht die Eigenschaft (z. B. `DmgMid=99.5`); bei Mehrdeutigkeit `Weapon.X` oder `Stats.X` verwenden.
- `--paks` deployt direkt nach erfolgreichem Build; ohne `--paks` bleibt das Paket im Workspace. Bei nicht vorhandenem Paks-Ordner bricht erst das Deployment mit klarer Meldung ab; der Build im Workspace bleibt erhalten.
- `--container` steuert klassisch (`classic`/`pak`) oder IoStore (`iostore`/`zen`). Standard ist klassisch.
- Exit-Code 0 = Erfolg, 1 = Nutzungsfehler, 2 = Fehler (z. B. Validierung, Parse, retoc, Deploy-Konflikt). Die CLI gibt den Diff vor dem Schreiben aus und nutzt UTF-8 für die Ausgabe.

---

## 7. Architektur und Dateien

| Komponente | Aufgabe |
|---|---|
| `src/Ofmt.Weapons/Models` | `WeaponRecord`, `WeaponProperty`, Filter, Changes, Request/Result, Container-Info; `WeaponReplaceMode.UAssetGuiEdited`; `EditedWeaponPath`/`EditedDataTablePath` |
| `Services/WeaponContainerInspector.cs` | Container-Erkennung (`.uasset/.pak/.utoc/.ucas`), Versionshinweise, Paks-Ordnerauflösung |
| `Services/WeaponAssetReader.cs` | WID-/DataTable-Scan, `WeaponStatHandle`-Auflösung, Roh-/Anzeigewerte, Stats-Zusammenfassung, direkter DataTable-Zeilenleser (`ReadDataTableRowProperties`), Bundle-SHA-256 (`.uasset` + `.uexp/.ubulk/.uptnl`), optionales Lesen unverschlüsselter klassischer Paks |
| `Services/UAssetSession.cs` | UAssetAPI-Laden (versioniert; `VER_UE4_26`-Fallback), verständliche Parse-Fehler inkl. `.uexp`-Hinweis, Export-/Zeilenfindung, Importpfad-Auflösung |
| `Services/WeaponPropertyCatalog.cs` | Labels, Einheiten, Erlaubte Bereiche, Enum-Optionen |
| `Services/WeaponQuery.cs` | Suche und Filter für Waffenliste |
| `Services/WeaponModPlanner.cs` | Änderungsvalidierung, Diff-Erzeugung (Bearbeiten, Ersetzen, UAssetGUI-edited WID/DataTable) |
| `Services/WeaponModBuilder.cs` | Validierung vor jedem Schreiben, Backup (inkl. `Backup/UAssetGUI/Weapon` und `Backup/UAssetGUI/DataTable`), Split-Staging mit Export-Umbenennung, Roundtrip-Prüfung, Manifest, Diff-Datei, Bundle-Hash-Prüfung der Originale |
| `Services/PakPackService.cs` | klassisches `_P.pak` bauen und verifizieren, optionale `repak`-Prüfung |
| `Services/IoStorePackService.cs` | `retoc to-zen` mit `UE4_26`, `retoc info/list`-Prüfung |
| `Services/WeaponDeploymentService.cs` | neues Kopieren in Paks-Ordner, Überschreibschutz, Rollback eigener Dateien |
| `Services/ExternalToolLocator.cs` | `repak`/`retoc` suchen und Befehle mit Timeout ausführen |
| `src/Ofmt.Cli/WeaponCommands.cs` | `weapons inspect|scan|build`, `--edited-wid`, `--edited-table`, Diff-Vorschau vor dem Schreiben |
| `src/Ofmt.App/ViewModels/WeaponModdingViewModel.cs` | Overlay-Zustand, Modus A (UAssetGUI, Standard) bis D, Prüfung der bearbeiteten Dateien, Diff-Vorschau, Build/Deploy |
| `src/Ofmt.App/ViewModels/WeaponItemRow.cs`, `WeaponPropertyRow.cs` | UI-Zeilen |
| `src/Ofmt.App/MainWindow.xaml`, `MainWindow.xaml.cs` | Phase-3-Ansicht unverändert; `WEAPONS`-Schalter, Overlay `WeaponOverlay`, Picker für bearbeitete WID/DataTable |
| `tools/Ofmt.WeaponFixtureGenerator` | erzeugt synthetische UE-4.26-WID + DataTable (Single/Split), Custom-WID und UAssetGUI-edited Fixtures (`generate <out> [--split] [--uassetgui-edits]`) |

Workspace-Aufbau je Build (Standard `%LOCALAPPDATA%\OFMT\weapon_mods` in der UI bzw. `--out` in der CLI):

```text
<ModName>_<Zeitstempel>/
  Staging/FortniteGame/Content/...        neu geschriebene .uasset + .uexp
  Backup/FortniteGame/Content/...          Kopie der Originale
  Backup/UAssetGUI/Weapon|DataTable/...    Kopie der bearbeiteten Quelldateien (nur Modus A)
  Backup/Source/...                        Kopie der Ersetzungsquelle (nur Wege C/D)
  Output/<ModName>_P.pak | .utoc/.ucas/.pak
  manifest.json
  changes.diff.txt
```

---

## 8. Tests und Nachweise

### 8.0 Build und Gesamttests

| Prüfung | Ergebnis |
|---|---|
| `dotnet build OFMT.slnx -c Release -p:Platform=x64` | 0 Warnungen, 0 Fehler |
| `dotnet test tests/Ofmt.Tests/Ofmt.Tests.csproj -c Release -p:Platform=x64` | **76 von 76 bestanden**, 0 fehlgeschlagen |
| Bestehende Tests (Phase 2/3) | 54 von 54 weiterhin bestanden |
| Neue Waffen-Tests | 22 von 22 bestanden (davon IoStore mit `retoc` vollständig ausgeführt) |

Für den Solution-Build wurde in `UAssetAPI/UAssetAPI/UAssetAPI.csproj` beim Git-Commit-Target `IgnoreExitCode="true"` ergänzt, damit das nicht vorhandene Git-Repository keine MSB3073-Warnung mehr erzeugt; das Verhalten von UAssetAPI bleibt unverändert.

### 8.1 Neue Tests (`tests/Ofmt.Tests/WeaponModdingTests.cs`)

22 Tests, alle bestanden. Die 18 Tests aus dem ersten Phase-4-Lauf (Lesen, Anzeigen, Bearbeiten, Ersetzen, Backup, Pak, Deployment, Container, IoStore) bestehen unverändert weiter; hinzugekommen sind:

| Test | Prüft |
|---|---|
| `Build_UAssetGuiEdited_ReplacesWidAndDataTable_WithDiffBackupRoundtripAndPakReadback` | Split-Originale + Split-UAssetGUI-Dateien: WID + DataTable gemeinsam; Vorher-Diff (Datei-Hash, Rarity, Tier, DisplayName, MinLevel, HitNotifyDuration, Ziel-Stat-Zeile und geänderte Shotgun-Zeile `Shotgun_Standard_Athena_VR_Ore_T03.DmgMid` 60 → 75); Build-Ergebnis = Plan; 8 Backup-Dateien (Originale + Quellkopien unter `Backup/UAssetGUI/...`); Originale und Quellen bytegleich; Split-Staging; Roundtrip-Scan liest alle neuen Werte; Verifikation (WID und DataTable, alle Zeilen); Shotgun-Wert im Staging und nach dem Rücklesen aus dem Paket geprüft; Warnung (14.60 ungetestet); Pak 4 Einträge, V8B, Mount `../../../` |
| `Build_UAssetGuiEdited_OnlyDataTableOrOnlyWeapon_StagesOnlyThatAsset` | Nur bearbeitete DataTable: Diff nur Stats inkl. anderer Zeile, Staging/Pak nur `AthenaRangedWeapons.uasset/.uexp`, Backup 2 Dateien, Ziel-Zeile im Staging verifiziert (DmgMid 42.5, ClipSize 35). Nur bearbeitete WID: Diff nur Waffe, Staging nur Ziel-WID, Stat-Tabelle im Staging nicht verlinkt; WID mit abweichendem internem Exportnamen wird auf die Ziel-ID umbenannt und im Staging geprüft |
| `Build_UAssetGuiEdited_RenamedTableExport_AndSnapshotDetectNestedChanges` | Mischbetrieb: Single-Original + Split-DataTable mit abweichendem Dateinamen und Exportnamen `EditedAthenaRangedWeapons`; Staging-Exportname wird auf `AthenaRangedWeapons` umbenannt und geprüft; beide Zeilen (Ziel und Shotgun) im Staging korrekt. Außerdem: der rekursive Snapshot erkennt Änderungen an verschachtelten Struct-Feldern (`WeaponStatHandle.RowName`), Textfeldern (`DisplayName.CultureInvariantString`) und Array-Elementen |
| `Build_UAssetGuiEdited_RejectsUnchangedWrongTypeAndMissingRow_WithoutWriting` | 10 Fehlerfälle: keine Datei, Original-WID selbst, inhaltsgleiche WID-Kopie, DataTable als WID, identischer Pfad für WID/Tabelle, Original-Tabelle selbst, inhaltsgleiche Tabellenkopie, Tabelle ohne Ziel-Zeile, WID als DataTable, bearbeitete DataTable ohne geladene Original-Tabelle; jeweils klare Meldung und **kein** Workspace-Ordner |

Hinweis: Der IoStore-Test kehrt auf Maschinen ohne `retoc` zurück, ohne zu bauen; auf diesem Rechner ist `retoc` vorhanden und der Test lief vollständig durch. Der UAssetGUI-Split-Test deckt den zuvor gefundenen Fehler ab, dass `.uasset`-Hüllen bei Split-Exporten identisch sein können und der Vergleich deshalb `.uexp` einbeziehen muss. Die „UAssetGUI-edited“-Dateien sind mit UAssetAPI erzeugte Fixtures; ein Lauf mit der echten UAssetGUI-Anwendung steht aus.

### 8.2 Manuelle CLI-Läufe (Fixtures)

- `weapons inspect`, `weapons scan --json/--detail` sowie `weapons build` für Bearbeiten, Ersetzen (bestehend/Custom), IoStore und Deployment wurden ausgeführt.
- **UAssetGUI-Weg (neu, erneut nach den Audit-Änderungen):** Fixture-Ordner mit `--split --uassetgui-edits` erzeugt. Beide bearbeiteten Dateien (WID + DataTable): 17 Diff-Zeilen vor dem Schreiben (inkl. `Shotgun_Standard_Athena_VR_Ore_T03.DmgMid` 60 → 75), Roundtrip WID (9 Top-Level-Properties per rekursivem Snapshot) + DataTable (alle 2 Zeilen mit 13 Ziel-Properties per rekursivem Snapshot), 8 Backup-Dateien, `PakReader`/`repak` (4 Einträge, V8B, Zlib, `../../../`), Deployment in neuen Paks-Ordner erfolgreich (Exit 0, „17 verified change(s)“). Nur DataTable: 11 Änderungen, Staging/Pak nur Tabellendateien. Nur WID + IoStore: 6 Änderungen, `retoc to-zen --version UE4_26`, `retoc info/list` ok, `.utoc/.ucas/.pak` erzeugt.
- **Fehlerfälle UAssetGUI-Weg:** keine Datei (Exit 1), fehlende Ziel-Zeile (Exit 2), inhaltsgleiche Split-Kopie (Exit 2), Original als bearbeitete Datei (Exit 2), fehlende `.uexp` (Exit 2 mit Hinweis auf `.uexp`); kein Workspace bei Validierungsfehlern. Ein nicht vorhandener Paks-Ordner beim Deployment bricht erst beim Deploy mit klarer Meldung ab (Exit 2), das gebaute Paket im Workspace bleibt erhalten.
- Klassisches Bearbeiten (Weg B): 4 Änderungen, Roundtrip WID + DataTable, `PakReader` (V8B, `../../../`, 4 Dateien) und `repak info/list` ok; Deployment nach Paks kopiert, SHA-256 stimmt.
- Ersetzen bestehend (Weg C): 15 Diff-Zeilen, Export-Umbenennung, 2 Dateien im Pak, `repak` ok, Quelle unverändert.
- Custom (Weg D): 15 Diff-Zeilen, Custom-WID umbenannt, 2 Dateien im Pak, `repak` ok.
- Fehlerfälle (Weg B-D): ungültiger Wert, Read-only-Eigenschaft, Nicht-Waffen-Asset, Deploy-Konflikt → Exit-Code 2, klare Meldung, kein neuer Workspace-Ordner bei Validierungsfehlern.
- Gegenprobe echte 24.20-WID: gelesen, DataTable fehlte im Ordner → Warnung, kein 14.60-Nachweis.
- Lokale 14.60-Suche: keine 14.60-Dateien, keine `AthenaRangedWeapons.uasset`; `Downloads/Fortnite` ist UEFN 28.30 (UE 5.4); `ObjectPivotPoint.uasset` (111.555 Bytes) und `Config.rar` vorhanden, nicht verändert.

---

## 9. Grenzen und offene Punkte

1. **Kein 14.60-Build:** 14.60-Kompatibilität von Parsing, Schreiben, DataTable-Format und Pak-Laden ist ungetestet. Der Scanner prüft keine Engine-Version am Asset; er liest versionierte Assets über UAssetAPI und zeigt Versionshinweise nur an, wenn `Build.version`/`.uproject` vorliegen.
2. **Kein 14.60-Container-Nachweis:** Ob der 14.60-Client IoStore oder klassische Paks lädt, ist offen. Die Hub-Configs sprechen für IoStore im dortigen Engine-Projekt, sind aber kein Client-Nachweis. Beide Ausgabewege sind vorhanden; die Wahl muss am echten Build geprüft werden.
3. **Hub-Engine/Chunks nicht Teil des Moduls:** Engine-Fork, `ObjectPivotPoint.uasset`, `UCameraShakeBase`-Fix, `rail_api64.dll` und die Chunk-Configs (`300`) werden nicht angewendet, nicht verändert und nicht gebraucht. Der 14.60-Nutzer kann den Engine-Weg getrennt davon nutzen; dessen Funktionieren auf 14.60 ist ungeprüft.
4. **UAssetGUI ist extern:** UAssetGUI wird nicht mitgeliefert und nicht gesteuert. OFMT liest die von UAssetGUI gespeicherten `.uasset`/`.uexp`-Dateien über UAssetAPI (dieselbe Bibliothek) und paketiert sie. Ein automatischer UAssetGUI-Aufruf oder JSON-Batch-Import fehlt. Die Interoperabilität ist mit UAssetAPI-erzeugten Fixtures getestet, **nicht** mit einer echten UAssetGUI-Installation oder deren Ausgabedateien.
5. **Verschlüsselung/Signierung:** Keine AES-Schlüssel, keine `.sig`-Erzeugung, kein Entpacken verschlüsselter Paks oder IoStore-Container.
6. **Unversionierte Assets / .usmap:** UAssetAPI braucht für unversionierte Assets passende Mappings. OFMT übergibt keine `.usmap`; 14.60-Cooked-Assets werden als versioniert erwartet. Schlägt das Parsing fehl, gibt es eine klare Fehlermeldung (inkl. `.uexp`-Hinweis bei fehlendem Companion).
7. **Split-Exporte:** Eine `.uasset` aus einem Split-Export braucht die passende `.uexp` im selben Ordner. OFMT schreibt Staging immer als Split `.uasset/.uexp`. Gehasht wird das Bundle, damit gleiche `.uasset`-Hüllen mit unterschiedlicher `.uexp` korrekt erkannt werden.
8. **Nur Standard-Properties:** Direkt bearbeitbar sind WID + eine DataTable-Zeile; keine verschachtelten Gameplay-Effekte, Actor-Klassen oder Meshes. Komplexe Properties werden gelesen/angezeigt, aber nicht direkt bearbeitet. Im UAssetGUI-Weg wird die ganze DataTable übernommen; alle Zeilen erscheinen im Diff und die vollständigen Property-Snapshots werden im Roundtrip verglichen. Nicht vom Reader ausgeparste Bestandteile können im Diff nur über die Datei-Hash-Zeile erscheinen.
9. **DataTable muss vorliegen:** Ohne `AthenaRangedWeapons.uasset` (oder passende Tabelle) fehlen Stats, und der UAssetGUI-Weg für die DataTable ist gesperrt. Die bearbeitete DataTable muss die ursprüngliche Ziel-Zeile enthalten; zeigt eine bearbeitete WID zusätzlich auf eine andere Zeile, warnt OFMT und prüft/diffed die Tabelle weiterhin gegen die Ziel-Zeile.
10. **Ersetzen kopiert nur die WID:** Abhängigkeiten der Custom-/Quellwaffe (Meshes, Ammo-Assets, andere Tabellen) werden nicht mitgepackt. Der eigene `WeaponStatHandle` muss auf eine im Ziel-Build vorhandene Zeile zeigen. Klassenwechsel kann im Spiel unbrauchbar sein.
11. **Unbekannte DataTable-/Stat-Struktur:** Der Reader liest jede tatsächliche Zeilenspalte dynamisch; Stat- und DataTable-Grid-Editor zeigen und bearbeiten alle vorhandenen Spalten (inkl. AthenaRangedWeapons, AthenaMeleeWeapons und saisonaler *RangedWeapons). Die vollständigen Schemas (164 Ranged-/78 Melee-Spalten) stammen aus dem UE-4.26-14.30-SDK-Dump; ein Abgleich mit echten 14.60-Tabellen steht aus. Zusätzliche oder abweichende 14.60-Spalten erscheinen im Editor automatisch, werden aber nicht durch ein Schema vorbefüllt.
12. **Pakete sind nicht im Spiel getestet:** Kein Start von Fortnite, kein Laden im Build, kein Anti-Cheat-/Online-Test. Das Paket ist strukturell verifiziert, mehr nicht.
13. **IoStore nur mit `retoc`:** externes Werkzeug, nicht mitgeliefert; Ausgabe hängt von der `retoc`-Version ab. Auf diesem Rechner wurde `retoc 0.1.5` verwendet.
14. **Unverschlüsselte klassische Paks:** Der direkte Pak-Scan liest nur unverschlüsselte Paks und nur Asset-Endungen; große Build-Paks werden nicht als Content-Quelle empfohlen (besser exportierte `.uasset/.uexp`).
15. **UI nicht interaktiv geprüft:** Das Overlay (inkl. neuem Modus A) kompiliert; ein Klick-/Screenshot-Test in WinUI wurde nicht durchgeführt. Die ViewModel-Logik ist nicht durch UI-Automation abgedeckt.
16. **Kein Batch-Edit, kein Undo, kein Restore-Knopf:** UAssetGUI-Modus verarbeitet eine Zielwaffe pro Build; Backups liegen im Workspace, Wiederherstellen erfolgt manuell durch den Nutzer.
17. **`repak` optional:** Fehlt `repak`, bleibt die eingebaute `PakReader`-Prüfung. Auf diesem Rechner war `repak 0.2.3` vorhanden.

---

## 10. Was vom Nutzer gebraucht wird

Stand 15.12.2026 fehlen echte 14.60-Dateien. Für den echten Test braucht OFMT aus dem **eigenen lokalen 14.60-Build**:

1. **Pfad zum lokalen 14.60-Build** (oder zu `FortniteGame\Content\Paks`) für `weapons inspect <Pfad>`, damit der Container-Typ (klassisch vs. IoStore) festgestellt wird. Bitte die Ausgabe bereitstellen oder den Build-Ordner in der App wählen.
2. **Exportierte Original-Assets**, am besten in einem Ordner mit ihrer bisherigen Struktur:
   - mindestens eine `WID_*.uasset` (plus `.uexp`, falls Split),
   - die verknüpfte DataTable, typischerweise `AthenaRangedWeapons.uasset` (plus `.uexp`, falls Split),
   - optional eine weitere WID für Weg C oder eine eigene WID für Weg D.
   Export aus dem eigenen Build (z. B. FModel/retoc); keine Dateien von Epic werden heruntergeladen. Die DataTable darf nicht fehlen, sonst sind weder Stats noch der DataTable-Teil des UAssetGUI-Wegs prüfbar.
3. **Für den UAssetGUI-Weg:** die in UAssetGUI bearbeiteten Dateien als **separate Kopien** (`.uasset` + ggf. `.uexp`) – nicht die Originale überschreiben.
4. **Angabe des Paks-Zielordners** und Freigabe für einen lokalen Test; OFMT überschreibt nichts.
5. **Rückmeldung aus dem lokalen Test:** Lädt 14.60 das `_P`-Paket (klassisch oder IoStore), erscheinen die geänderten Werte, und werden WID-/DataTable-Assets korrekt erkannt? Damit können die ungetesteten Punkte gezielt geprüft und dokumentiert werden.

---

## 11. Werkzeuge und Lizenzen (neu in Phase 4)

- **UAssetAPI 1.1.1** (MIT, Quellcode im Repository unter `UAssetAPI/`): Lesen/Schreiben von `.uasset`/`.uexp`, eingebettete `repak`-Bindung für klassische Paks. In `docs/THIRD_PARTY_NOTICES.md` ergänzt.
- **UAssetGUI** (extern, nicht mitgeliefert): grafisches Werkzeug auf UAssetAPI-Basis für den Nutzer; OFMT verwendet es nicht automatisch und bettet es nicht ein.
- **repak** (extern, optional, 0.2.3 auf diesem Rechner): unabhängige Prüfung klassischer Paks; nicht mitgeliefert, nicht benötigt.
- **retoc / retoc-cli** (extern, optional, 0.1.5 auf diesem Rechner): IoStore-Packen; nicht mitgeliefert, nicht im Repository enthalten.
- **Fixture-Generator** (`tools/Ofmt.WeaponFixtureGenerator`): erzeugt synthetische Testdateien (inkl. `--uassetgui-edits`), keine Spielinhalte.
- **FNGameProj-14.60**: nur als Quellcode-/Header-Referenz für Feldnamen genutzt; keine Assets oder Projekte übernommen oder mitgeliefert.
- **Hub-Referenzen:** `ObjectPivotPoint.uasset`, `Config.rar` und die angehängten `.ini`-Dateien (DefaultEngine, DefaultGame, DefaultInstallBundle, WindowsEngine, WindowsGame) sind Nutzer-/Referenzmaterial für den Engine-Weg und nicht Teil des Waffen-Moduls.
