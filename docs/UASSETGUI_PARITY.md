# OFMT – UAssetGUI-Parität und Property-Typen

**Stand:** 17.12.2026  
**Bezug:** Punkt 7 der Verbesserungsliste

## Property-Typen

OFMTs `UAssetPropertyTypeCatalog` umfasst 27 Property-Kinds. Der Test
`tests/Ofmt.Tests/AllPropertyTypesTests.cs` legt eine echte synthetische
DataTable-Zeile (UE 4.26, über UAssetAPI geschrieben) mit **allen 27 Kinds** an
und prüft sie über den echten `UAssetWorkbench`-Reader/Writer:

| Kategorie | Abgedeckte Kinds |
|---|---|
| Bool/Zahlen | `Bool`, `Byte` (Rohbyte und Enum-in-Byte), `Int`, `Int8`, `Int16`, `Int64`, `UInt16`, `UInt32`, `UInt64`, `Float`, `Double` |
| Text/Name/Enum | `Enum`, `Name`, `String`, `Text` (Plain-Text und StringTableEntry) |
| Referenzen | `Object`, `SoftObject`, `SoftObjectPath` |
| Strukturen | `Struct` (verschachtelt), `RawStruct` |
| Container | `Array`, `Set`, `Map` (Name → Int) |
| Sonstige | `GameplayTagContainer`, `Delegate`, `MulticastDelegate`, `FieldPath` |

Zusätzlich deckt `RealisticFixtureTests` exotische Fälle ab: Map mit Struct-Key
und Struct-Value inklusive `MapStructTypeOverride`, Delegate-/Multicast-/
FieldPath-Werte, RawStruct-Bytes, StringTable-Text und das ältere
`AssetObject` (nicht im 27er-Katalog, aber weiterhin les-/änderbar).

### Geprüfte Eigenschaften

1. **Vollständigkeit:** Die im Fixture vorkommenden Property-Typen entsprechen
   exakt der Liste in `UAssetPropertyTypeCatalog.AddPropertyKindList`.
2. **Bytegleicher Round-trip:** Unverändertes Öffnen und Speichern über
   `UAssetWorkbench.SaveBinary` erzeugt eine bytegleich identische `.uasset`
   (`AllTypesFixture_UnchangedSaveIsByteIdentical`).
3. **Bearbeiten + Read-back:** Jeder editierbare Kind wird über `SetValue`
   geändert, gespeichert, neu geöffnet und mit dem erwarteten Wert geprüft
   (`AllTypesFixture_EditsEveryEditableKind_AndReopens`), inklusive
   Array-/Set-Elementen, Map-Value und verschachtelten Struct-Feldern.
4. **`PKG_FilterEditorOnly`:** Der Preflight in `UAssetOpenGuard` liest
   `PackageFlags` als `uint32` und überspringt `LocalizationId` nur, wenn
   `PKG_FilterEditorOnly` nicht gesetzt ist – passend zu UAssetAPI-Reader/Writer.
   Ein eigener Test prüft Öffnen, bytegleiches Speichern und Read-back eines
   solchen Assets.

## `Description` und `AmmoType` bei echten 14.60-Waffen

**Befund:** In dieser Umgebung liegen keine echten 14.60-Waffen aus dem Spiel
vor. Die vorhandene Drop-in-Fixture
`tests/Fixtures/real/WID_Pistol_HandCannon_Athena_SR_Ore_T03.uasset` ist ein
unversioniertes Raw-Asset ohne `.usmap`-Mappings und damit nicht als
strukturierte WID lesbar. Die im Repo dokumentierten Header-Notizen aus
FNGameProj-14.60 (`docs/PHASE4_WEAPON_MODDING.md`) nennen für die WID
`DisplayName` und `AmmoData`; `Description`/`AmmoType` sind dort nicht als
bestätigte 14.60-Property-Namen belegt. Eine abschließende Prüfung mit echten
14.60-Exporten bleibt daher auf JunJuns Windows-PC offen.

**Verhalten in OFMT (sauber abgefangen):**

- `WeaponAssetReader` liest Property-Namen case-insensitiv und mit klarer
  Priorität:
  - Beschreibung: `Description`, danach `ItemDescription`, `LongDescription`
  - Kurzbeschreibung: `ShortDescription`, danach `ShortDesc`
  - Munition: `AmmoData`, danach `AmmoType`, `AmmoName`, `AmmoClass`, `Ammo`
  - Anzeigename: `DisplayName` (case-insensitiv)
- Ein exakter Name gewinnt immer gegen einen Alias. `AmmoData`/`AmmoType`-
  SoftObject-Pfade werden auf den lesbaren Asset-Namen verkürzt; einfache
  Namen/Enums (z. B. `Ammo:Heavy`) bleiben erhalten.
- Unbekannte Varianten, deren Name `Description` oder `Ammo` enthält (z. B.
  `DescriptionText`, `WeaponAmmoType`), werden **nicht still verworfen**:
  `WeaponRecord.Warnings` erhält eine klare Meldung mit dem gefundenen Namen und
  den unterstützten Alternativen. Der Item-Karten-Fallback nutzt ebenfalls
  `Description`, `ItemDescription`, `LongDescription` und `ShortDescription`
  (inklusive verknüpfter DataTable-Spalten).
- `WeaponStatEditor` liest alle Spalten der verknüpften DataTable-Zeile
  dynamisch; fehlt `WeaponStatHandle` oder die DataTable/Zeile, kommt eine
  klare Fehlermeldung statt stiller Änderungen.

**Tests:** `tests/Ofmt.Tests/WeaponPropertyNameTests.cs` prüft Alias-Auflösung
(`ItemDescription`, `ShortDesc`, `AmmoType`), case-insensitive exakte Namen,
Priorität bei mehreren Kandidaten, Warnungen bei unbekannten Varianten und
`WeaponStatEditor.Load` mit einem Alias-WID.

**Nächster Prüfschritt auf Windows:** Ein echtes 14.60-Waffen-Export (mit
`.usmap`/passenden Mappings) kann über `weapons inspect`/`items` geprüft werden;
erscheint dort eine Warnung zu `Description`/`Ammo`, den tatsächlichen
Property-Namen an die Alias-Liste in `WeaponAssetReader.cs` anfügen.
