# UAsset Workbench – Funktionen, Typen und Grenzen

**Stand:** 16.12.2026  
**Gilt für:** OFMT App (Tab **UASSET**), CLI (`asset …`) und den engine-unabhängigen Selbsttest (`selftest`).

Dieses Dokument beschreibt, was die UAsset Workbench kann, welche UAssetGUI-Funktionen nachgezogen wurden und wo bewusst Grenzen bleiben. Alles Genannte ist ohne Windows-Build, echte Engine und echte Fortnite-Assets getestet (Linux: Unit-/Integrationstests, CLI-Selbsttest, App-Stub-Kompilierung, Quell-Asserts). Was nur auf Windows/Unreal/14.60 endgültig geprüft werden kann, steht am Ende.

---

## 1. Überblick

Die Workbench liest und schreibt `.uasset`/`.uexp`-Dateien über UAssetAPI. Sie arbeitet immer auf Kopien: **SAVE COPY AS .UASSET** überschreibt die Quelle nie. Unterstützt werden:

- Single- und Split-Assets (`.uasset` + `.uexp`), optional mit `.usmap`-Mappings und Engine-Version (Auto oder explizit, z. B. UE 4.26).
- Property-Baum mit Filter, **EXPAND ALL / COLLAPSE ALL**, **UNDO / REDO**, **COPY ENTRY / PASTE ENTRY**, **HIDE READ-ONLY**.
- Tabs: **PROPERTIES**, **JSON**, **DIFF**, **HEADER**, **NAMES**, **IMPORTS**, **EXPORTS**, **CONTAINER**.
- DataTables: Zeilen und Spalten lesen, Werte ändern, **+ ROW**, **+ COLUMN**, **ADD FIELD**, **DUPLICATE**, **DELETE**, **LINK DATATABLE ROW**, **NEW DATATABLE (.UASSET)**; zusätzlich **CSV/JSON-Export und -Import**, **VALIDATE DATATABLE**, **RENAME COLUMN**, **DELETE COLUMN**, **RENAME ROW**, **DUPLICATE ROW**.
- Asset-Vergleich (**DIFF**-Tab, optional nur geänderte Werte + Textfilter) und **Batch-Replace** über einen ganzen Ordner.
- `.usmap`-Werkzeuge: patchen, zwei Mappings vergleichen, Mappings gegen ein Asset prüfen.
- JSON-Export/Import, Header-Felder, NameMap, Imports, Exports.
- Die UAssetGUI-nahen Funktionen aus Abschnitt 2 und 3.

`.umap`-Dateien werden **weiterhin abgelehnt**: Die Workbench parst und schreibt keine Levels. Die Meldung nennt den Grund und den nächsten Schritt (Asset als `.uasset` exportieren bzw. Level extern in UAssetGUI/Unreal bearbeiten). `.umap` wird nicht als `.uasset` umbenannt oder „durchgereicht“.

---

## 2. UAssetGUI-Funktionen in OFMT

### 2.1 Replace all references

**App:** Schaltfläche **REPLACE REFERENCES…** im Bereich Dateiaktionen (links).  
**CLI:** `asset replace-references <file> <oldName> <newName> --out <copy.uasset> [...]`

Ersetzt **alle `FName`-Einträge** im geladenen Asset, nicht nur die sichtbaren Property-Werte: Namen in Row-Namen, Feldnamen, Enum-/Struct-Werten, Referenzen, NameMap usw. Die Suche ist exakt (Groß-/Kleinschreibung zählt) und arbeitet über eine eigene Reflexion (`CollectFNames`), weil `UAPUtils.FindAllInstances` in UAssetAPI für solche Typen `NotSupportedException` wirft. Getter-Fehler und Zyklen werden abgefangen.

- Vor dem Lauf zeigt die App eine Zusammenfassung; danach nennt die Meldung die Zahl der ersetzten Stellen.
- Leere Namen, gleicher alter/neuer Name und Namen über 1024 Zeichen werden mit klarer Meldung abgelehnt.
- Der Vorgang ist ein Undo-Schritt; ein Save schreibt wie immer eine geprüfte Kopie.
- Grenze: Ersetzt werden `FName`-Vorkommen im Asset. Reine `FString`-Texte (z. B. Text-Property-Inhalte) werden nicht umgeschrieben; dafür gibt es den normalen Wert-Editor bzw. JSON.

### 2.2 Map-Struct-Type-Overrides

**App:** **EDIT MAP TYPE OVERRIDES…** links unter `.USMAP MAPPINGS`, zusätzlich in **SETTINGS** als globale Einträge (`MapStructTypeOverrides`).  
**CLI:** `--map-overrides "MapProp=KeyStruct:ValueStruct;Other=:ValueStruct"` oder `--map-overrides @datei.txt` (eine Zeile `MapProp=KeyStruct:ValueStruct`, `#`/`//`-Kommentare erlaubt). CLI-Optionen haben Vorrang vor den Settings.

Map-Properties mit Structs brauchen bei Assets ohne Schema manchmal einen Hinweis, welcher Struct-Typ in Key und Value steckt. Das Format ist `MapPropertyName=KeyStruct:ValueStruct`; ein leerer Teil bedeutet „Standard/kein Override“ (z. B. `Ids=:LinearColor` oder `Flags=Guid:`). Die Overrides werden vor `UAsset.Read` gesetzt, damit UAssetAPI die Map von Anfang an richtig liest. Formatfehler nennen das erwartete Muster und das betroffene Feld.

Die Einträge werden in `%LOCALAPPDATA%\OFMT\settings.json` gespeichert (Schlüssel normalisiert, z. B. `Ids = " : LinearColor "` → `:LinearColor`).

### 2.3 Zwischenablage zwischen Assets

**App:** **COPY ENTRY** und **PASTE ENTRY** in der Toolbar über dem Baum; das Format ist JSON und liegt in der Windows-Zwischenablage (Text).  
**CLI:** `asset copy-node <file> <exportIndex> <path> --clipboard-out <entry.json>` und `asset paste-node <file> <exportIndex> [targetPath] --clipboard <entry.json> --out <copy.uasset>`.

Kopierbar sind normale Properties (inkl. Structs/Arrays/Maps), Map-Einträge und DataTable-Zeilen. Eingefügt wird in eine passende Zielstruktur: ein Struct/Row/Container oder in das Export-Root. Beim Einfügen werden Namen aus dem Quell-Asset in die NameMap des Ziels übernommen (`AdoptImportedNames`), doppelte Namen werden eindeutig gemacht. Ein DataTable-Root nimmt nur Zeilen (Structs) an; eine normale Property dorthin zu kleben ergibt eine klare Meldung. Unbekanntes/kaputtes JSON, ein fehlendes Ziel oder ein Typkonflikt (z. B. Map-Eintrag in ein normales Feld) werden abgefangen, ohne das Ziel zu verändern.

Grenze: Es werden keine Exports als Ganzes kopiert, nur Einträge/Properties/Zeilen innerhalb der Workbench-Datenmodelle. Ein Cross-Asset-Paste ist getestet (DataTable-Felder, Map-Einträge, Zeilen) und schreibt verifizierte Kopien.

### 2.4 `.usmap` patchen

**App:** **PATCH .USMAP…** im Bereich Dateiaktionen.  
**CLI:** `asset patch-usmap <source.usmap> --engine 4.26 [--out <copy.usmap>] [--in-place] [--overwrite]` und `asset usmap-info <file.usmap>`.

Der Patcher ändert die UE4-Objektversion in einer `.usmap` (z. B. auf 4.26) und prüft das Ergebnis durch erneutes Einlesen (`Usmap.FileVersionUE4` muss der erwarteten Version entsprechen). Ablauf:

1. Quell-`.usmap` wird gelesen (`usmap-info` zeigt Format, Version, Namen/Enums/Schemas).
2. Ohne `--out` ist ein **In-place**-Patch nur mit `--in-place` erlaubt; ohne `--overwrite` wird eine vorhandene Zieldatei nicht überschrieben. Bei In-place wird vorher eine Sicherung `<datei>.bak` angelegt; existiert die schon, heißt sie `<datei>.bak.1`, `.bak.2` usw. Vorhandene Sicherungen werden nie überschrieben.
3. Geschrieben wird zuerst in eine Staging-Datei, dann eingelesen und geprüft; erst danach wird die Zieldatei ersetzt.
4. Unbekannte Engine-Version (`UNKNOWN`), fehlende Datei, falsche Endung, zu kurze/kaputte Dateien und nicht lesbare Mappings ergeben klare Fehlermeldungen. Die Zuordnung Engine-Version → UE4-Objektversion kommt aus `UE4VersionToObjectVersion` (4.26 → 519, 4.27 → 522).

Getestet mit einer minimalen gültigen `.usmap` (v0, keine Einträge): Kopie, In-place mit `.bak` und zweitem In-place-Lauf (`.bak.1`, `.bak` bleibt das Original), Overwrite-Guard, Read-back und Fehlerfälle. **Nicht geprüft:** Patchen einer echten großen Fortnite-`.usmap` und deren Verwendung mit unversionierten 14.60-Assets.

### 2.5 Anzeige-Optionen, Expand/Collapse merken, Container-Baum

**Settings → UASSET WORKBENCH** (gespeichert in `settings.json`):

| Option | Werte | Wirkung |
|---|---|---|
| `UAssetExpandOnOpen` | `Default` (Standard), `All`, `Collapsed` | Wie der Baum beim Öffnen aufgeklappt wird. `Default` zeigt die obersten Zeilen (empfohlen bei großen Tabellen); `All` klappt alles auf; `Collapsed` zeigt nur Wurzeln. Während eines Filters werden Trefferzweige immer aufgeklappt. |
| `UAssetRememberExpansion` | `true`/`false` (Standard `true`) | Merkt sich manuelles Auf-/Zuklappen pro Asset für die laufende Sitzung (EXPAND ALL/COLLAPSE ALL und Zeilen-Toggles). |
| `UAssetHideReadOnly` | `true`/`false` (Standard `false`) | Blendet nur-lesbare Zeilen im Property-Baum aus. Die Daten bleiben im Asset, in JSON und im CONTAINER-Tab sichtbar. Auch als CheckBox **HIDE READ-ONLY** in der Workbench-Toolbar. |

**CONTAINER-Tab:** zeigt die Paketstruktur als Baum/Liste: Package-Kopf, NameMap (`#0 …`), Imports (`-#1 …`), Exports (`+0 …`) und – falls vorhanden – die SoftObjectPathList. Die Liste ist auch per CLI sichtbar (`asset header`/`asset tree` bzw. CONTAINER in der App). Sie ist eine lesende Übersicht; bearbeitet wird in PROPERTIES/NAMES/IMPORTS/EXPORTS.

### 2.6 C#-Skripte

UAssetGUI kann C#-Skripte über Roslyn ausführen. OFMT hat das **nicht** nachgebaut: Eine Roslyn-Abhängigkeit und das Ausführen beliebigen fremden Codes im App-Prozess wären ein Sicherheits- und Wartungsrisiko und passen nicht zum lokalen, eng geführten Workbench-Modell. Für Automatisierung gibt es die eigene CLI (`asset …`) und JSON-Export/Import. Das ist eine bewusste Entscheidung, kein fehlender Platzhalter.

### 2.7 `.umap`

Bleibt abgelehnt (siehe Abschnitt 1). Es gibt keinen stillen Fallback und keine Umbenennungs-Automatik.

### 2.8 DataTables im großen Stil: CSV/JSON, Validierung, Spalten und Zeilen

**App:** Karte **DATA TABLE TOOLS** in der Workbench (sichtbar, wenn ein `DataTableExport` gewählt ist): **EXPORT CSV**, **IMPORT CSV**, **EXPORT TABLE JSON**, **IMPORT TABLE JSON**, **VALIDATE DATATABLE**, **RENAME COLUMN**, **DELETE COLUMN**, **RENAME ROW**, **DUPLICATE ROW**.  
**CLI:** `asset export-csv`, `asset import-csv`, `asset export-table-json`, `asset import-table-json`, `asset validate-table`, `asset rename-column`, `asset delete-column`, `asset rename-row`, `asset duplicate-row` (jeweils mit `--out <kopie.uasset>` und den üblichen Engine-/Mappings-Optionen; Details: `asset help`).

- **CSV:** erste Spalte `RowName`, danach alle Spalten der Tabelle. Werte werden als Text exportiert/importiert (Strings mit Anführungszeichen, Kommas, Zeilenumbrüche korrekt escaped).  
- **JSON:** `{ rowStruct, columns: [{ name, kind, type, structType }], rows: [{ name, values: { spalte: text } }] }`.  
- **Import:** wird zuerst vollständig validiert; bei Fehlern bleibt die Tabelle unverändert. Bestehende Spalten müssen vollständig vorhanden sein; neue Spalten nur mit `--add-columns` (App: „Add missing columns“), neue Zeilen nur mit `--create-rows` (App: „Create missing rows“). Ein Import ist ein Undo-Schritt und schreibt wie immer nur eine neue Kopie.
- **Validierung:** prüft doppelte Zeilennamen, doppelte/leere Spaltennamen, fehlende Spalten in Zeilen, Typfehler (z. B. `abc` in einer Float-Spalte, ungültige Hex-/Pfad-/Delegate-Werte) und meldet jedes Problem mit Zeile/Spalte und nächstem Schritt. `asset validate-table` liefert Exit-Code `2`, wenn Fehler gefunden wurden.
- **Spalten/Zeilen:** `RENAME COLUMN` benennt eine Spalte in allen Zeilen um, `DELETE COLUMN` entfernt sie aus allen Zeilen (mindestens eine Spalte bleibt erhalten), `RENAME ROW` prüft auf doppelte Namen, `DUPLICATE ROW` erzeugt eine tiefe Kopie mit eindeutigem Namen (oder `--new-name`). Alle vier Aktionen sind Undo-Schritte.

### 2.9 Asset-Vergleich und Batch-Replace über einen Ordner

**App:** **COMPARE WITH…** öffnet den **DIFF**-Tab (Filterfeld, CheckBox **Only changed**, Liste mit `ADDED`/`REMOVED`/`CHANGED`/`UNCHANGED`, Pfad, linkem und rechtem Wert). **CLEAR** leert den Vergleich. **BATCH REPLACE REFERENCES IN FOLDER…** öffnet einen Dialog für Quell-/Zielordner, alten/neuen Namen sowie rekursiv/überschreiben.  
**CLI:** `asset diff <links> <rechts> [--changed-only] [--filter <text>] [--json]` und `asset replace-references-folder <ordner> <alt> <neu> --out <ordner> [--recursive|--no-recursive] [--overwrite] [--single|--split] [--json]`.

- **Diff:** vergleicht Header-Versionen, Imports, Exports und den vollständigen Property-Baum beider Assets (inkl. Struct-Feldern, Array-/Set-Elementen, Map-Einträgen und DataTable-Zeilen). Gleiche Werte erscheinen als `UNCHANGED` und lassen sich mit **Only changed** ausblenden; der Textfilter durchsucht Pfad, Typ, Werte und Zusammenfassung. Der aktuelle In-Memory-Stand des geöffneten Assets wird verglichen (ungespeicherte Änderungen zählen mit).
- **Batch-Replace:** öffnet jedes `.uasset`/`.uexp`-Paar im Quellordner (rekursiv oder nur direkt), ersetzt alle `FName`-Vorkommen wie bei *Replace all references* und schreibt nur Dateien mit Treffern in den **getrennten** Zielordner (gleiche relative Struktur). Ohne Treffer wird die Datei übersprungen (`NoMatch`). Jede Zieldatei wird per Read-back verifiziert; Fehler werden pro Datei gesammelt (`Failed`), andere Dateien laufen weiter. Quellordner und Zielordner dürfen nicht identisch sein; Pfad-Ausbrüche (`..`, absolute Pfade) werden abgelehnt. Exit-Code der CLI ist `2`, wenn mindestens eine Datei fehlschlug.

### 2.10 `.usmap`-Werkzeuge

**App:** **COMPARE .USMAP…** und **CHECK .USMAP AGAINST ASSET** im Bereich `.USMAP MAPPINGS`.  
**CLI:** `asset usmap-compare <links.usmap> <rechts.usmap> [--json]` und `asset usmap-check <mappings.usmap> <asset.uasset|.uexp> [--engine 4.26] [--json]`.

- **Vergleich:** liest beide Mappings über UAssetAPI und vergleicht Versionen (Format, UE4-/UE5-Objektversion) sowie Namen, Enums und Schemas. Ausgabe nennt `+` hinzugefügt, `-` entfernt, `~` geändert; Unterschiede in Versionen werden separat gelistet.
- **Prüfung Mappings ↔ Asset:** vergleicht die Versionen der `.usmap` mit dem Paket-Header des Assets. Versionierte Assets werden direkt gegen die Header-Versionen geprüft; unversionierte Assets brauchen konkrete Versionen in den Mappings (z. B. mit `patch-usmap` gesetzt). Mit `--engine 4.26` wird zusätzlich die erwartete Zielversion geprüft. Ergebnis: `Compatible` ja/nein plus konkrete Hinweise; die CLI endet bei Unverträglichkeit mit Exit-Code `2`.
- **Tests:** synthetische `.usmap`-Dateien mit Namen, Enums und Schemas (v0 und gepatcht) prüfen Vergleich, Versionen und Assets mit versioniertem/unversioniertem Header.

### 2.11 Architektur: kleinere Dienste und testbare UI-Logik

Der Workbench-Kern (`UAssetWorkbench`) delegiert reine Aufgaben an eigene Dienste:

- `UAssetPropertyTypeCatalog`: zentrale Typ-Tabelle (27 Kinds, Aliase, PropertyType-Namen, numerisch ja/nein, Struct-Pflicht, Schema-Unterstützung, Standardwerte, Beschreibungen). Workbench, CLI und UI lesen aus dieser Tabelle statt aus Kopien.
- `UAssetClipboardCodec`: Clipboard-JSON und Map-Override-Parsing/-Formatierung/-Anwendung.
- `UAssetDataTableTools`, `UAssetDiffService`, `UsmapTools`, `UAssetOpenGuard`: DataTable-Massenbearbeitung, Diff/Batch, `.usmap`-Analyse und Sicherheitsprüfungen.
- `Ofmt.AppLogic`: plattformunabhängige, testbare UI-Logik (`UAssetExpansionMemory`, `UAssetUndoHistory<T>`, `UAssetSelectionLogic`, `UAssetTreeFilter`, `UAssetRefreshCoordinator`). Das ViewModel enthält nur noch WinUI-Bindings und ruft diese Klassen auf; alle Aktualisierungen laufen über einen gemeinsamen Refresh-Pfad (`RefreshFromPlan` mit den Plänen aus `UAssetRefreshCoordinator`).

---

## 3. Bearbeitbare Typen

Alle bisherigen Kerntypen (Bool, Byte, Int8/16/32/64, UInt16/32/64, Float, Double, Enum, Name, String, Text, Object, Struct, Array, Set, Map, GameplayTagContainer) sind bearbeitbar. In Runde 7 kamen fünf Typen hinzu; **27 Typen** stehen jetzt in **ADD FIELD / + PROPERTY** zur Auswahl:

| Typ | Bearbeitung | Hinweis |
|---|---|---|
| **SoftObjectPath** | Textfeld: Pfad `/Game/…/Asset.Asset` (optional `:SubPfad`); Altformat (vor UE 4.15) wird unterstützt. | Bei gesetzter `SoftObjectPathList` wird der gemeinsame Listeneintrag in place aktualisiert. **Einschränkung UAssetAPI:** Eine gefüllte `SoftObjectPathList` wird nur in UE5-Paketen (Header ab `ADD_SOFTOBJECTPATH_LIST`) gespeichert; in UE4-Paketen ist das Bearbeiten der gemeinsamen Liste daher nur in-memory gültig, und ein Save mit gefüllter Liste würde Indizes schreiben, die UE4 nicht wieder als Liste liest. Die App setzt die Liste nicht künstlich; für UE4-Assets wird der Wert direkt in der Property gespeichert. |
| **FieldPath** | Text (Pfadangabe) | Wird über UAssetAPI `FieldPathPropertyData` geschrieben und per Read-back geprüft. |
| **Delegate** | Text (Objektpfad/Name) | `DelegatePropertyData`; einfacher Delegate. |
| **MulticastDelegate** | Text (Objektpfad/Name) | `MulticastDelegatePropertyData`; Änderungen an der Liste erfolgen über UAssetAPI. |
| **RawStruct** | Hex-Textfeld (Bytes) | `RawStruct` steht für Structs ohne bekannten Schematyp; die Bytes werden als Hex gelesen/geschrieben. **Wichtig:** Bei einem *bekannten* Struct-Typ (z. B. `Guid`), aber falscher Byte-Länge, kann UAssetAPI beim erneuten Lesen die Folge-Properties verlieren (RawExport-Fallback). Deshalb: nur die von UAssetAPI erwartete Byte-Länge verwenden; unbekannte Struct-Typen funktionieren. Die App zeigt einen Hinweis im Baum; Tests nutzen einen unbekannten Struct-Typ (`SmokeRawStruct`/`RawPayloadStruct`). |
| **AssetObject** | Textfeld (Pfad) | Legacy-`AssetObjectProperty`: Asset-Pfadtext bearbeiten. |

Zusätzlich bearbeitbar: **StringTableEntry-Text** (`TableId::Key`), **SoftObject** (inkl. Aktualisierung der `SoftObjectPathList` in place), Text-Properties mit normaler History.

**Weiter nur lesbar** (bewusst, weil UAssetAPI dort kein sicheres Schreiben anbietet oder das Format zu speziell ist):

- **Format-/Transform-Text-Historien** (`FormatText`, `StringTable`, `Transform` usw.): UAssetAPI schreibt sie nicht zuverlässig zurück; sie bleiben im Baum sichtbar (grau), werden beim Speichern unverändert erhalten und können über JSON bearbeitet werden.
- **Unbekannte/rohe Property-Typen** und **Raw-Exports** (Exporte, die UAssetAPI nicht als Property-Baum darstellen kann): lesbar, per JSON oder externem Werkzeug bearbeitbar.
- **Nicht unterstützte Structs**: bleiben als RawStruct lesbar; siehe Längenhinweis oben.

`HIDE READ-ONLY` blendet diese Zeilen auf Wunsch aus. `ReadOnlyKindsLine` in der App fasst zusammen, was gerade nur lesbar ist.

---

## 4. Robustheit, Bedienung, Performance

- **Härtung beim Öffnen (`UAssetOpenGuard`):** Vor `UAssetAPI.Read` werden Dateigröße/Signatur, Header-Zähler (Name-/Import-/Export-Tabellen, negative oder unplausible Werte, Offsets außerhalb der Datei) und die NameMap-Einträge (Länge, UTF-8/UTF-16-Gültigkeit, Hash-Bereich) geprüft. Abgeschnittene Dateien, defekte NameMaps, unrealistische Zähler, Namen über 1024 Zeichen, ungültiges UTF-8, zu tiefe Bäume (>128 Ebenen) und Pfad-Ausbrüche (`EnsureChildUnderRoot`) werden mit klarer Meldung abgelehnt, bevor UAssetAPI abstürzen oder Speicher anfordern kann. Deterministische Fuzz-/Property-Tests (`HardeningTests`) mutieren gültige Assets 150-fach und prüfen, dass Öffnen entweder klappt oder sauber mit `InvalidDataException`/`InvalidOperationException` endet.
- **Fehlermeldungen** nennen immer Ursache und nächsten Schritt: leere Datei (0 Bytes), zu kleine/kaputte Datei, fehlender Pfad, falsche Endung, `.uexp` ohne passende `.uasset`, `.umap`, ungültige Namen (leer, >1024 Zeichen), kaputtes Clipboard-JSON, ungültige Map-Overrides, Usmap-Fehler, Überschreibschutz, CSV-/JSON-Importfehler, Pfad-Ausbruch bei Batch-Import/-Export.
- **Undo/Redo:** bis zu **20 Schritte** pro geöffnetem Asset. Einfache Wertänderungen an Feldern, Array-Elementen und Top-Level-Properties speichern als **Delta-Snapshot** nur die eine Property (schnell und klein bei großen Tabellen); alle anderen Mutationen (Zeile/Spalte hinzufügen, löschen, duplizieren, Replace, Paste, Import) nutzen den vollständigen JSON-Snapshot. Toolbar **UNDO (Ctrl+Z)** / **REDO (Ctrl+Y)**; Öffnen oder Reopen beginnt eine neue Historie; Speichern behält die Historie.
- **Suche/Filter:** Filter über Namen, Typen, Werte und Pfade; Trefferzweige werden automatisch aufgeklappt. Der Filter ist auch in der CLI (`asset tree … --filter`) und im Selbsttest verfügbar.
- **Tastenkürzel:** Ctrl+Z / Ctrl+Y für Undo/Redo in der Workbench.
- **Performance (gemessen auf der Linux-VM, Release, `PerformanceTests`):** synthetische DataTable mit **1.000 und 5.000 Zeilen × 13 Spalten**: Shape 0/20 ms, Baum 11/144 ms, Baum mit Filter 16/251 ms, CSV-Export/-Parse/-Validierung 20/1/5 ms bzw. 128/20/64 ms, JSON-Export/-Parse 10/5 ms bzw. 83/62 ms, Save/Reopen 61/23 ms bzw. 419/139 ms. Der frühere Engpass waren vollständige Undo-Snapshots (33 ms/3,77 Mio. Zeichen bei 1.000 Zeilen; 1.295 ms/18,82 Mio. Zeichen bei 5.000 Zeilen; Restore 446/2.265 ms). Für Zellwert-Änderungen ersetzt der Delta-Snapshot den Großteil davon durch wenige hundert Zeichen; vollständige Snapshots bleiben für strukturelle Änderungen. Zusätzlich existiert der Runde-7-Regressionstest mit 120 Zeilen × 3 Spalten.
- **Weitere Randfälle:** Umgang mit Namen über 1024 Zeichen, doppelte/zuviele Einträge, Zyklen in der Reflexion, Getter-Fehler, ungültige Overrides/Clipboard-Daten, fehlende Verzeichnisse, FName-Basen mit `_Nummer`-Suffix (`Row_1000` → Basisname + Nummer) beim JSON-/Undo-Round-trip.
- **Settings-Validierung:** Unbekannte `UAssetExpandOnOpen`-Werte fallen auf `Default` zurück; Overrides werden getrimmt/normalisiert.
- **Realistische Fixtures:** `RealisticFixtureFactory`/`RealisticFixtureTests` bauen eine UE-4.26-DataTable mit Map-Property (Struct-Key + Struct-Value über Map-Override), SoftObjectPath, FieldPath, Delegate, MulticastDelegate, RawStruct, StringTableEntry-Text und AssetObject; geprüft werden Baum, Bearbeiten, Save/Reopen und JSON-Round-trip.

---

## 5. CLI-Kurzreferenz (Auszug)

```powershell
# Baum mit Filter, ohne read-only Zeilen:
dotnet src/Ofmt.Cli/bin/Release/net10.0-windows/ofmt.dll asset tree <datei.uasset> --export 0 --filter Dmg --hide-readonly

# Alle Referenzen ersetzen:
... asset replace-references <quelle.uasset> OldName NewName --out <kopie.uasset>

# Zwischenablage:
... asset copy-node <quelle.uasset> 0 "Rows[0]/Fields[0]" --clipboard-out entry.json
... asset paste-node <ziel.uasset> 0 "Rows[0]" --clipboard entry.json --out <kopie.uasset>

# Map-Overrides (global in Settings oder pro Aufruf):
... asset tree <datei.uasset> --map-overrides "Tracks=MovieSceneTrackIdentifier:MovieSceneTrackIdentifier"

# DataTable CSV/JSON und Massenbearbeitung:
... asset export-csv <tabelle.uasset> 0 --out table.csv
... asset import-csv <tabelle.uasset> 0 table.csv --out <kopie.uasset> --add-columns --create-rows
... asset export-table-json <tabelle.uasset> 0 --out table.json
... asset import-table-json <tabelle.uasset> 0 table.json --out <kopie.uasset>
... asset validate-table <tabelle.uasset> 0 [--json]
... asset rename-column <tabelle.uasset> 0 DmgPB DamageBase --out <kopie.uasset>
... asset delete-column <tabelle.uasset> 0 Notes --out <kopie.uasset>
... asset rename-row <tabelle.uasset> 0 Row_01 Row_Main --out <kopie.uasset>
... asset duplicate-row <tabelle.uasset> 0 Row_01 --new-name Row_Copy --out <kopie.uasset>

# Asset-Vergleich und Batch-Replace über einen Ordner:
... asset diff <links.uasset> <rechts.uasset> [--changed-only] [--filter Dmg] [--json]
... asset replace-references-folder <quellordner> OldName NewName --out <zielordner> [--no-recursive] [--overwrite]

# .usmap:
... asset usmap-info <datei.usmap>
... asset usmap-compare <links.usmap> <rechts.usmap> [--json]
... asset usmap-check <mappings.usmap> <asset.uasset> [--engine 4.26] [--json]
... asset patch-usmap <quelle.usmap> --engine 4.26 --out <kopie.usmap>
... asset patch-usmap <quelle.usmap> --engine 4.27 --in-place --overwrite

# Engine-unabhängiger Selbsttest:
... selftest [--json <report.json>] [--keep]
```

`asset types` listet alle 27 hinzufügbaren Typen; `asset engines` die Engine-Versionen. `--map-overrides` gilt für alle lesenden/schreibenden `asset`-Befehle und hat Vorrang vor den Settings.

---

## 6. Was getestet ist und was nicht

**Getestet (Linux):**

- `Ofmt.Tests` (aktueller Stand 17.12.2026): **348 bestanden, 0 Fehler, 5 übersprungen (353 gesamt)**. Die 5 übersprungenen Tests sind `[AssimpFact]`-Tests (`AssimpFbxImportTests` 2, `AssetImportTests` 2, `PipelineAnalysisTests` 1), weil der native Assimp-Loader unter Linux nicht ladbar ist (glibc 2.43 fehlt); unter Windows laufen sie mit. Die früheren `ProcessRunnerTests`-Fehler sind plattformunabhängig gefixt. Alle Workbench-, Runde-7-, Runde-8- sowie die neuen Property-, Custom-Item- und DataTable-Tests bestehen.
- Neue Runde-8-Testklassen: `DataTableToolsTests` (7), `DiffBatchTests` (4), `UiLogicTests` (34), `HardeningTests` (11 inkl. deterministischem 150er-Fuzz), `PerformanceTests` (2: 1.000/5.000 Zeilen × 13 Spalten), `RealisticFixtureTests` (4), `PropertyTypeCatalogTests` (6), `UsmapToolsTests` (7), `UndoDeltaTests` (2), `Round8Tests` (Quell-/Doku-/Preview-Verdrahtung); bestehende `Round7Tests` (12) unverändert grün.
- CLI-Selbsttest `selftest`: **16/16** Checks (Engine-Versionen, Settings/Overrides, DataTable-Anlage, Undo/Redo, Replace, Clipboard-Copy, neue Typen, Save/Read-back, Cross-Asset-Paste, CSV/JSON-Export+Validierung, DataTable-Massenänderungen/Import, Diff+Batch-Replace, `.usmap`-Vergleich/-Prüfung, Usmap-Patch, In-place-Backup, Fehlermeldungen inkl. Guard-Ablehnung abgeschnittener Dateien).
- CLI-Release-Build und App-Stub-Kompilierung (WinUI-Referenzen, XAML-Namen, Code-Behind, AppLogic-Referenz) ohne Fehler; XAML-XML-Wohlgeformtheit geprüft.
- Vorschauen in `docs/screenshots/` (**16 PNGs**, gerenderte Mockups, keine echten App-Screenshots), am 17.12.2026 mit OFMT-Branding neu gerendert inkl. `06d-uasset-workbench-diff.png` sowie aktualisiertem DataTable-Tools-Bereich, DIFF-Tab und `.usmap`-/Batch-Schaltflächen.

**Nicht geprüft (braucht Windows/echte Engine/echte Assets):**

- Echte WinUI-App, echte Dateidialoge, echtes Windows-Clipboard, Tastaturereignisse und Darstellung der neuen Toolbar/Container-Ansicht.
- Echte Fortnite-14.60-Assets (nur synthetische Fixtures).
- Echte große `.usmap`-Dateien und unversionierte 14.60-Assets mit Overrides.
- Verhalten von UAssetAPI bei bekannten Struct-Typen mit falscher RawStruct-Byte-Länge (dokumentierte Einschränkung) und bei UE5-`SoftObjectPathList`.
- Verhalten der gepatchten/gespeicherten Assets im echten Fortnite-Client (dafür `docs/WINDOWS_SMOKE_TEST.md` und `docs/COMPLETE_GUIDE.md` Abschnitt 12 beachten).

Siehe auch: `docs/TUTORIAL_UASSETGUI_WORKFLOW.md`, `docs/WINDOWS_SMOKE_TEST.md`, `docs/TROUBLESHOOTING.md`.
