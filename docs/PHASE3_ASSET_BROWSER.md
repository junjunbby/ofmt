# OFMT – Phase 3: Professional Asset Browser

> **Hinweis (Repo-Hygiene):** `artifacts/` ist ein lokaler Arbeits- und Nachweisordner und wird nicht im Git-Repository geführt (siehe `.gitignore`). Die genannten Dateien entstehen bei den beschriebenen Läufen lokal neu; die zwei für Tests benötigten FBX-Fixtures liegen unter `assets/test/fbx/`.

**Version:** 0.3.0  
**Datum:** 12.12.2026  
**Status:** Asset Browser implementiert, gebaut und mit Unit-, Integrations- und UI-Tests geprüft.  
**Grundlage:** Phase 1, Phase 2 und Phase 2.1; eigene Testassets unter `assets/test`; keine Fortnite-Inhalte.  
**Wichtig:** UE 4.23 ist weiterhin nicht installiert. Es wurde kein Engine-Import ausgeführt oder simuliert.

---

## 0. Kurzfassung

Phase 3 ergänzt OFMT um einen lokalen Asset Browser für Static Meshes und Texturen. Der Browser verwaltet eigene Dateien in einer SQLite-Datenbank, erzeugt einheitliche Vorschaubilder, durchsucht und filtert die Sammlung und zeigt Modelle im vorhandenen Three.js-Viewport.

Nachgewiesen:

| Prüfung | Ergebnis |
|---|---|
| Solution-Build | 0 Warnungen, 0 Fehler |
| Unit-/Integrationstests | **54 von 54 bestanden**, 0 fehlgeschlagen, 1 s |
| Bestehende Tests aus Phase 2.1 | 35 von 35 weiterhin bestanden |
| Nativer Windows-Dateidialog | geöffnet, 2 Dateien ausgewählt, importiert, erneut importiert und als Duplikat erkannt |
| UI-Suche/Filter/Sortierung | erfolgreich |
| Favoriten und Favoritenansicht | erfolgreich; Entfernen des Favoriten leert die Ansicht |
| Projektverwaltung | Projektordner gewählt, Projekt geöffnet, Asset zugewiesen, Projektordner entfernt, Projekt geschlossen |
| Interaktive 3D-Vorschau | OBJ, FBX, glTF und GLB einzeln geöffnet und geschlossen |
| Thumbnails | 11 von 11 Assets im Smoke-Lauf |
| Datenbank-Neustart | Katalog nach erneutem Öffnen unverändert |
| UE 4.23 | nicht installiert; kein Engine-Import |

Es wurden keine Platzhalter, keine simulierten Importergebnisse und keine geschützten Fortnite-Dateien verwendet.

---

## 1. Neue Funktionen

### 1.1 Oberfläche

Der Asset Browser ersetzt die bisherige Prototyp-Ansicht. Das Fenster ist in drei Bereiche geteilt:

| Bereich | Inhalt |
|---|---|
| Links | Projektstatus, Projekt öffnen/schließen, Asset-Ordner hinzufügen/entfernen, Bibliothek (Alle, Projekt-Assets, Favoriten, Letzte Importe), letzte Importe, Ordnerbaum, Importhistorie |
| Mitte | Asset-Kacheln oder Listenansicht, Vorschaubilder, Dateiname, Typ, Format, Größe, Sortierung, „Load more“, Importfortschritt und Abbruch |
| Rechts | Asset-Inspector mit Thumbnail, Pfad, Format, Typ, Größe, Importdatum, Status, Projekt, SHA-256, Mesh-/Texturdaten, Materialien, Texturen, Quelle/Lizenz, Warnungen, Fehler, letzter Export und Aktivitätsprotokoll |
| Oben | Suche, Typfilter, Formatfilter, Sortierung, Sortierrichtung, Grid/List-Umschalter, Import, Ordnerimport |

Das Design verwendet ein dunkles Farbschema mit klaren Abständen, einer Akzentfarbe für Aktionen und zurückhaltenden Animationen. Die Asset-Kacheln haben einen einheitlichen Rahmen, eine feste Vorschaufläche und eine Typkennzeichnung.

### 1.2 Import

Der Import unterstützt:

- nativen Windows-Dateidialog mit Mehrfachauswahl,
- Drag-and-drop von Dateien und Ordnern,
- Ordnerimport mit rekursiver Suche,
- Importfortschritt pro Datei und Phase,
- Abbruch eines laufenden Imports,
- Fehleranzeige pro Datei,
- Importhistorie in der Datenbank und in der linken Spalte.

Der Import arbeitet asynchron. Die Oberfläche bleibt während Hashing, Analyse und Thumbnail-Erzeugung bedienbar. Die Import-Schaltflächen sind erst aktiv, wenn der Katalog vollständig initialisiert ist. Dadurch kann ein Klick nicht mehr vor dem Anlegen des Datenbankschemas laufen.

Auch die rekursive Ordnerermittlung läuft über `Task.Run` und beachtet das Abbruch-Token. Ein großer Ordner blockiert den UI-Thread daher nicht, und ein Abbruch während der Ermittlung wird nicht erst nach dem vollständigen Scan wirksam.

### 1.3 Katalog und Persistenz

Der Katalog liegt in einer lokalen SQLite-Datenbank. Jedes Asset erhält:

- eindeutige ID,
- Dateiname,
- Originalpfad,
- Format,
- Dateigröße,
- SHA-256-Hash,
- Importdatum,
- Asset-Typ,
- Metadaten als JSON,
- Thumbnail-Pfad,
- Importstatus,
- Projektzuordnung,
- Favoritenmarkierung,
- Quelle und Lizenz,
- Fehlertext und Änderungsdatum.

Die Datenbank übersteht Neustarts. Ein bereits importiertes Asset wird über SHA-256 und Größe erkannt und nicht erneut indexiert. Ein zusätzlicher Unique-Index schützt auch bei parallelen Aufrufen vor doppelten Inhalten.

### 1.4 Thumbnails

- Einheitliche Größe: **512 × 512 Pixel**.
- Neutraler Hintergrund: **`#151A22`**.
- Mesh-Thumbnails werden über den vorhandenen Three.js-Viewport gerendert.
- Textur-Thumbnails werden mit Magick.NET erzeugt und mittig auf die 512er-Fläche gesetzt.
- Der Cache ist inhaltsadressiert: Der Dateiname ist der SHA-256-Hash des Quellassets.
- Thumbnails werden atomar geschrieben (temporäre Datei, danach Move).
- Ein fehlendes oder nicht ladbares Thumbnail wird als Warnung gespeichert und verhindert den Import nicht.

### 1.5 3D-Vorschau

Die vorhandene Three.js-/WebView2-Renderstrecke wird weiterverwendet. Unterstützt werden:

- Static Meshes,
- Materialien,
- Texturen,
- Rotation und Zoom,
- Grid,
- Wireframe,
- Bounding Box,
- Kamera-Reset,
- automatisches Drehen.

Skeletal Meshes, Skinning und Animationen bleiben außerhalb des Umfangs.

### 1.6 Suche, Filter, Sortierung, Favoriten

- Suche nach Dateiname.
- Filter nach Asset-Typ (Mesh/Textur).
- Filter nach Format (FBX, OBJ, GLTF, GLB, PNG, TGA, JPG).
- Sortierung nach Name, Größe und Importdatum.
- Auf- und absteigende Sortierrichtung.
- Favoritenmarkierung und Favoritenansicht.
- Ansicht „Letzte Importe“.
- Paging mit 120 Einträgen pro Seite und „Load more“.

### 1.7 Projektverwaltung

- Projekt öffnen und schließen; der native Windows-Ordnerdialog wird tatsächlich verwendet.
- Projektordner als Asset-Wurzel hinzufügen und den ausgewählten Ordner wieder entfernen.
- Projekt-Assets über `project_id` anzeigen; der Zähler steht in der Bibliothek.
- Importe bei geöffnetem Projekt werden dem Projekt zugeordnet.
- „Alle Assets“ bleibt katalogweit, damit unzugeordnete Assets sichtbar bleiben und einem Projekt zugewiesen werden können.
- Ein ausgewähltes Asset dem geöffneten Projekt zuweisen.
- Zuletzt geöffnetes Projekt wird beim Start wieder geöffnet.
- Ordnerbaum wird lazy geladen; `FolderNode.ToString()` liefert den Ordnernamen für UI Automation und Accessibility.
- Geschützte Fortnite-Installationsverzeichnisse werden nicht automatisch durchsucht und beim Import abgewiesen.

### 1.8 Weitere Verwaltungsfunktionen

- Favorit setzen/entfernen.
- Quelldatei im Explorer anzeigen.
- Asset aus dem Katalog entfernen; die Quelldatei bleibt erhalten.
- FBX-Export über die bestehende Pipeline.
- Exportordner öffnen.
- Aktivitätsprotokoll und Importfehler pro Asset.

---

## 2. Architektur

### 2.1 Projekte und Verantwortlichkeiten

| Projekt | Aufgabe |
|---|---|
| `Ofmt.Core` | Domänenmodelle `AssetRecord`, `AssetKind`, `AssetStatus`, `AssetQuery`, `AssetPage`, `ProjectRecord`, `ProjectRoot`, `ImportRun`, `AssetMetadata`, Importoptionen und -fortschritt |
| `Ofmt.Assets` | SQLite-Katalog, Importdienst, Thumbnail-Cache, Textur-Thumbnails, Pfad- und Formatschutz |
| `Ofmt.Mesh` | Mesh-Import über den eigenen OBJ-Parser und AssimpNetter für FBX/glTF/GLB |
| `Ofmt.Textures` | Texturprüfung und PNG-Export über Magick.NET |
| `Ofmt.App` | WinUI-3-Oberfläche, ViewModel, nativer Picker, Drag-and-drop, Viewport und Inspector |
| `Ofmt.Tests` | Unit- und Integrationstests für Katalog, Import, Thumbnails, Persistenz und große Sammlungen |

Neue zentrale Typen:

- `AssetCatalog`: Schema, Queries, Favoriten, Projekte, Importläufe.
- `AssetImportService`: Hashing, Duplikaterkennung, Analyse, Thumbnails, Abbruch.
- `ThumbnailStore`: inhaltsadressierter Cache.
- `TextureThumbnailGenerator`: Magick-512-Thumbnail.
- `AssetPathGuard`: unterstützte Endungen und Fortnite-Schutz.
- `IMeshThumbnailRenderer`: Vertrag zwischen Importdienst und Viewport.
- `AssetBrowserViewModel`: UI-Zustand, Filter, Auswahl, Import, Export, Log.
- `AssetTile`: Darstellung und Inspector-Werte eines Assets.
- `FolderNode`: lazy Ordnerbaum.

### 2.2 Datenfluss

```text
Nativer Picker / Drag-and-drop / Ordner
        |
        v
AssetImportService
  - Pfad prüfen
  - SHA-256 berechnen
  - Duplikat prüfen
  - Mesh oder Textur analysieren
  - Thumbnail erzeugen
        |
        +--> ThumbnailStore (SHA-256.png)
        |
        v
AssetCatalog (SQLite, WAL)
        |
        v
AssetBrowserViewModel
  - Query, Filter, Sortierung, Paging
  - Auswahl und Inspector
  - Vorschau über ViewportHost
```

### 2.3 Threading und Zustand

- Datenbankzugriffe und Dateiarbeit laufen asynchron.
- Der Import läuft in einem cancellable Task; die UI bleibt responsiv.
- Fortschritt wird über `IProgress<AssetImportProgress>` an den UI-Thread gemeldet.
- Mesh-Thumbnails werden über den WebView2-Viewport gerendert; der Aufruf ist gegen parallele Renderjobs serialisiert.
- `IsBusy` verhindert parallele Importe und deaktiviert Import-, Projekt- und Assign-Aktionen.
- `IsInitialized`/`CanImport` verhindern Importe vor dem Anlegen des Schemas.
- Die Ordner-Discovery läuft in `Task.Run` und wird über das Import-Abbruch-Token beendet.
- Der Viewport wird erst nach erfolgreicher Initialisierung für Vorschauen und Thumbnails verwendet.

---

## 3. Datenbankstruktur

Die Datenbank verwendet SQLite im WAL-Modus. Jede Operation öffnet eine kurze Verbindung; dadurch bleiben Lesen und Schreiben auch während eines Imports möglich.

### 3.1 Tabellen

#### `meta`

| Spalte | Typ | Bedeutung |
|---|---|---|
| `key` | TEXT PK | Metaschlüssel |
| `value` | TEXT | Wert; aktuell `schema_version = 1` |

#### `projects`

| Spalte | Typ | Bedeutung |
|---|---|---|
| `id` | TEXT PK | Projekt-ID |
| `name` | TEXT | Anzeigename |
| `path` | TEXT | Projektordner |
| `created_utc` | TEXT | Erstellzeitpunkt |
| `last_opened_utc` | TEXT | Zuletzt geöffnet |

Unique-Index: `ux_projects_path` auf `path COLLATE NOCASE`.

#### `project_roots`

| Spalte | Typ | Bedeutung |
|---|---|---|
| `id` | TEXT PK | Wurzel-ID |
| `project_id` | TEXT FK | Zugehöriges Projekt |
| `path` | TEXT | Asset-Ordner |
| `added_utc` | TEXT | Hinzugefügt am |

Unique-Index: `ux_project_roots` auf `(project_id, path COLLATE NOCASE)`.

#### `assets`

| Spalte | Typ | Bedeutung |
|---|---|---|
| `id` | TEXT PK | Eindeutige Asset-ID |
| `file_name` | TEXT | Dateiname |
| `original_path` | TEXT | Ursprünglicher Pfad |
| `format` | TEXT | Endung ohne Punkt, klein geschrieben |
| `size_bytes` | INTEGER | Dateigröße |
| `sha256` | TEXT | SHA-256 des Inhalts |
| `imported_utc` | TEXT | Importzeitpunkt |
| `kind` | INTEGER | `0` unbekannt, `1` Mesh, `2` Textur |
| `thumbnail_path` | TEXT | Absoluter Pfad zum PNG |
| `status` | INTEGER | Ready, Missing, Invalid, Importing, Canceled |
| `project_id` | TEXT | Optionale Projektzuordnung |
| `favorite` | INTEGER | `0`/`1` |
| `metadata_json` | TEXT | Mesh- oder Texturmetadaten |
| `license` | TEXT | Lizenzangabe |
| `source` | TEXT | Herkunft |
| `error` | TEXT | Fehlertext |
| `modified_utc` | TEXT | Änderungszeitpunkt der Quelle |

Indizes:

- `ux_assets_content` unique auf `(sha256, size_bytes)` – verhindert Duplikate.
- `ix_assets_name` auf `file_name COLLATE NOCASE` – Namenssuche.
- `ix_assets_imported` auf `imported_utc DESC` – letzte Importe.
- `ix_assets_kind` – Typfilter.
- `ix_assets_format` – Formatfilter.
- `ix_assets_project` – Projektfilter.
- `ix_assets_favorite` – Favoriten.

#### `import_runs`

| Spalte | Typ | Bedeutung |
|---|---|---|
| `id` | TEXT PK | Lauf-ID |
| `started_utc` | TEXT | Start |
| `finished_utc` | TEXT | Ende |
| `status` | TEXT | `running`, `completed`, `completed_with_errors`, `canceled` |
| `total` | INTEGER | Anzahl Quellen |
| `imported` | INTEGER | Importiert |
| `duplicates` | INTEGER | Duplikate |
| `failed` | INTEGER | Fehlgeschlagen |
| `canceled` | INTEGER | Abgebrochen |
| `source` | TEXT | Picker, Ordner oder Einzelpfad |
| `message` | TEXT | Abschlussmeldung |

Index: `ix_import_runs_started` auf `started_utc DESC`.

### 3.2 Abfragen

`AssetQuery` kombiniert:

- `Search` auf `file_name` (case-insensitive),
- `Kind`,
- `Format`,
- `ProjectId` (nur in der Ansicht „Projekt-Assets“),
- `PathPrefix` für Ordnerfilter,
- `FavoritesOnly`,
- `RecentOnly`,
- `Sort` (`Name`, `Size`, `Imported`) und `Descending`,
- `Offset` und `Limit`.

Die Abfrage wird parametrisiert aufgebaut. `Limit` wird auf 1–2000 begrenzt; die UI verwendet 120 pro Seite. Die Gesamtzahl wird separat gezählt, damit „Load more“ und Trefferzahlen korrekt bleiben. „Alle Assets“, „Favoriten“ und „Letzte Importe“ sind katalogweit; nur „Projekt-Assets“ setzt `ProjectId`.

### 3.3 Persistenz und Duplikate

- Die Datenbank wird beim ersten Start angelegt (`CREATE TABLE IF NOT EXISTS`).
- Der Import berechnet zuerst den SHA-256-Hash.
- Ein vorhandener Datensatz mit gleichem Hash und gleicher Größe wird als Duplikat gemeldet; Analyse und Thumbnail werden übersprungen.
- Der Unique-Index `(sha256, size_bytes)` ist die zweite Schutzschicht.
- Importläufe werden auch bei Abbruch oder Fehlern abgeschlossen und gespeichert.
- Ein Neustart öffnet denselben Katalog und dieselben Thumbnails wieder.

---

## 4. Unterstützte Dateiformate

| Endung | Typ | Import | Interaktive Vorschau | Thumbnail |
|---|---|---|---|---|
| `.fbx` | Mesh | AssimpNetter 6.0.6 | Three.js `FBXLoader` | WebView2/Three.js |
| `.obj` | Mesh | eigener OBJ/MTL-Parser | Three.js `OBJLoader` | WebView2/Three.js |
| `.gltf` | Mesh | AssimpNetter 6.0.6 (glTF 2.0) | Three.js `GLTFLoader` | WebView2/Three.js |
| `.glb` | Mesh | AssimpNetter 6.0.6 (glTF 2.0) | Three.js `GLTFLoader` | WebView2/Three.js |
| `.png` | Textur | Magick.NET | Inspector/Thumbnail | Magick.NET, 512 × 512 |
| `.tga` | Textur | Magick.NET | Inspector/Thumbnail | Magick.NET, 512 × 512 |
| `.jpg` / `.jpeg` | Textur | Magick.NET | Inspector/Thumbnail | Magick.NET, 512 × 512 |

Hinweise:

- `.gltf` mit externen `.bin`- und Texturdateien funktioniert, wenn die relativen Pfade im selben Ordner liegen.
- `.glb` ist selbstenthaltend und wird direkt geladen.
- FBX-Texturen müssen im Quellordner oder von dort erreichbar liegen.
- Nicht unterstützte Endungen werden beim Ordnerimport ignoriert und beim Einzelimport nicht angenommen.

### 4.1 Nachweis der Formate

| Nachweis | Datei |
|---|---|
| Import OBJ + PNG + TGA + JPG | `tests/Ofmt.Tests/AssetImportTests.cs` |
| Import glTF 2.0 + GLB | `tests/Ofmt.Tests/AssetImportTests.cs` |
| Import FBX | `tests/Ofmt.Tests/AssetImportTests.cs`, `AssimpFbxImportTests.cs` |
| Interaktive Vorschau OBJ/FBX/glTF/GLB | `artifacts/phase3/ui_preview/result.json` |
| Thumbnails für alle Formate | `artifacts/phase3/smoke/result.json` |

Der Preview-Test hat nacheinander `cube_textured.obj`, `cube_textured.fbx`, `triangle.gltf`, `triangle.glb` und `alpha_panel.obj` geöffnet. Für jedes Asset wurde die Vorschau sichtbar und anschließend wieder geschlossen:

```text
OBJ          previewOpened = true
FBX          previewOpened = true
GLTF         previewOpened = true
GLB          previewOpened = true
OBJ (alpha)  previewOpened = true
```

---

## 5. Importtests

### 5.1 Nativer Windows-Dateidialog

Der vollständige native Dialog wurde nicht simuliert. Der Test `tools/ui_asset_picker_test.ps1` startet die echte App, öffnet den echten `FileOpenPicker` und arbeitet mit dem nativen `Open`-Dialog:

1. Import-Schaltfläche per UI Automation auslösen.
2. Warten, bis das native Fenster `Open` (Klasse `#32770`) erscheint.
3. Die beiden Dateipfade in das echte Dateinamenfeld schreiben.
4. Den echten `Open`-Button betätigen.
5. Warten, bis der Import abgeschlossen ist.
6. Denselben Import erneut starten und die Duplikaterkennung prüfen.

Ergebnis `artifacts/phase3/ui_picker/result.json`:

```text
appStarted           = true
pickerOpened         = true
filesSelected        = 2
importSummary        = "2 imported  ·  0 duplicates  ·  0 failed"
assetTilesFound      = cube_textured.obj, sample.png
duplicateSummary     = "0 imported  ·  2 duplicates  ·  0 failed"
error                = null
```

Der Dialog ist ein echter Windows-Dialog. Die Auswahl wird über die Win32-Nachrichten `WM_SETTEXT` und `BM_CLICK` an das Dialogfenster gesendet, nicht über eine nachgebaute Dateiliste. Das ist eine echte UI-Automation des nativen Dialogs.

Screenshot: `artifacts/phase3/ui_picker/before_open.png` zeigt den Dialog mit beiden Pfaden; `artifacts/phase3/ui_picker/final.png` zeigt die zwei importierten Assets und die Duplikathistorie.

### 5.2 Mehrfachimport und Duplikate

- Zwei Dateien wurden in einem Dialog ausgewählt und gemeinsam importiert.
- Beide erschienen als Kacheln mit korrektem Typ (Mesh/Textur), Format und Thumbnail.
- Ein zweiter Import derselben zwei Dateien erzeugte **0 importierte** und **2 Duplikate**.
- Der Katalog blieb bei zwei Assets; die Importhistorie zeigt beide Läufe.

### 5.3 Ordnerimport

- Die Ordner-Schaltfläche öffnet den nativen Windows-Ordnerdialog; der UI-Test hat das Öffnen und Abbrechen geprüft.
- Die Projekt-Schaltfläche verwendet denselben nativen Ordnerdialog; der Projekt-UI-Test hat einen echten Pfad ausgewählt und das Projekt geöffnet (Abschnitt 5.6).
- Die rekursive Ordnerlogik wird durch `ImportsSupportedFilesFromFolderRecursively` getestet: OBJ, PNG und TGA in einem Ordner und einem Unterordner werden importiert; eine `.txt`-Datei wird ignoriert.
- Geschützte Fortnite-Pfade werden vom `AssetPathGuard` abgewiesen.

### 5.4 Weitere Importfälle

| Fall | Test | Ergebnis |
|---|---|---|
| OBJ, PNG, TGA, JPG | `ImportsObjAndAllTextureFormatsWithThumbnails` | 4 importiert, 4 Thumbnails |
| glTF 2.0 und GLB | `ImportsGltfAndGlb` | 2 importiert, 3 Vertices/1 Dreieck je Asset |
| FBX | `ImportsFbxWhenArtifactExists` | importiert, Dreiecke > 0 |
| Doppelter Import | `DuplicateImportIsSkipped` | 1 Duplikat, 1 Datensatz |
| Fehlende Textur | `MissingTextureIsRecordedAsWarning` | Asset importiert, Warnung gespeichert |
| Beschädigte OBJ | `BrokenFileIsIndexedAsInvalid` | Status `Invalid`, Fehlertext gespeichert |
| Abbruch | `CanceledImportStopsAndKeepsFinishedAssets` | `WasCanceled`, fertige Assets bleiben |
| Neustart | `CatalogSurvivesRestartAfterImport` | Asset und Thumbnail nach Reopen vorhanden |
| Ordner rekursiv | `ImportsSupportedFilesFromFolderRecursively` | 3 importiert, 0 Fehler |
| 5.000 Datensätze | `LargeCollectionSearchStaysFast` | Suche < 1.000 ms, Paging 100/5.000 |
| Projektzuordnung und Root-Entfernung | `ProjectRootsAndAssetAssignmentPersist` | Projekt-ID und Root-Entfernung persistent |

### 5.5 UI-Smoke für Suche, Filter, Sortierung und Vorschau

`tools/ui_asset_browser_test.ps1` prüft die echte Oberfläche mit dem Katalog aus dem Picker-Test:

| Schritt | Ergebnis |
|---|---|
| Startzustand | `sample.png`, `cube_textured.obj` |
| Suche `cube` | nur `cube_textured.obj` |
| Suche leeren | beide Assets wieder sichtbar |
| „Alle Assets“ nach aktiver Suche | beide Assets wieder sichtbar, Filter zurückgesetzt |
| Typfilter `Meshes` | nur `cube_textured.obj` |
| Formatfilter `OBJ` | nur `cube_textured.obj` |
| Sortierung `Name A–Z` aufsteigend | `cube_textured.obj` vor `sample.png` |
| Grid/List-Umschalter | Listenansicht zeigt beide Assets |
| Favorit setzen | Favoritenanzahl 1 |
| Favoritenansicht | nur `cube_textured.obj` |
| Favorit in der Favoritenansicht entfernen | Zähler 0, Kachel verschwindet sofort |
| 3D-Vorschau | geöffnet, Wireframe/Bounds/Grid/Spin geschaltet, zurück zur Bibliothek |
| Ordnerdialog | geöffnet und abgebrochen |

Ergebnis: `artifacts/phase3/ui_browser/result.json`, Screenshot: `artifacts/phase3/ui_browser/final.png`.

### 5.6 UI-Smoke für Projektverwaltung

`tools/ui_project_test.ps1` verwendet den echten nativen Ordnerdialog und prüft die Projektfunktionen ohne Simulation:

| Schritt | Ergebnis |
|---|---|
| Projektordner im nativen Dialog wählen | Pfad `artifacts/phase3/project_ui` ausgewählt, Dialog geschlossen |
| Projekt geöffnet | `project_ui`, Projekt-Assets 0, alle 2 Katalogassets weiterhin sichtbar |
| Asset zuweisen | `ASSIGNED TO PROJECT`, Projekt-Assets 1 |
| Ansicht „Projekt-Assets“ | nur `cube_textured.obj` |
| Zurück zu „Alle Assets“ | beide Assets sichtbar |
| Projektordner entfernen | Ordnerbaum leer, Projekt bleibt offen |
| Projekt schließen | `No project open`, Projekt-Assets 0 |

Ergebnis: `artifacts/phase3/ui_project/result.json`, Zwischenstand: `artifacts/phase3/ui_project/assigned.png`, Endstand: `artifacts/phase3/ui_project/final.png`.

### 5.7 Import-Race und Initialisierung

Beim ersten UI-Lauf konnte ein Import gestartet werden, bevor das Schema angelegt war. Die Datenbank meldete `no such table: import_runs`. Ursache war die Reihenfolge von Viewport-Initialisierung und Katalog-Initialisierung.

Behoben durch:

- `IsInitialized` im ViewModel,
- `CanImport` als Bindungsquelle für Import- und Ordner-Schaltflächen,
- zusätzliche Guard-Prüfung in `ImportPathsAsync` und `ImportFolderAsync`,
- Warten des UI-Tests, bis die Import-Schaltfläche aktiv ist.

Der Fehler ist damit nicht mehr reproduzierbar; die UI-Tests laufen mit aktivierter Schaltfläche und importieren ohne Datenbankfehler.

---

## 6. Thumbnail-Tests

### 6.1 Einheitlichkeit

- Alle Thumbnails sind **512 × 512 PNG**.
- Hintergrund ist der neutrale Wert **`#151A22`**.
- Texturen werden proportional skaliert und mittig auf die Fläche gesetzt; es wird nicht verzerrt.
- Mesh-Thumbnails verwenden dieselbe Three.js-Szene, dieselbe Beleuchtung und dieselbe Kamera-Fit-Logik wie die Vorschau.
- Der Rahmen ist in der UI für Mesh und Textur identisch.

### 6.2 Caching

`ThumbnailStore` speichert unter:

```text
<thumbs>/<erste zwei Zeichen des SHA-256>/<sha256>.png
```

Eigenschaften:

- Der Cache-Schlüssel ist der Inhaltshash, nicht der Dateiname.
- Gleicher Inhalt erzeugt immer denselben Pfad.
- Schreibt zunächst eine temporäre Datei und verschiebt sie danach atomar.
- Validiert, dass der Schlüssel ein 64-stelliger Hex-String ist.
- Ein vorhandenes Thumbnail wird beim erneuten Import nicht neu gerendert, weil das Duplikat vorher erkannt wird.

### 6.3 Tests

| Test | Prüfung |
|---|---|
| `TextureThumbnailIsUniform512Png` | echtes PNG, 512 × 512, neutraler Hintergrund |
| `ThumbnailStoreIsContentAddressed` | gleicher Hash → gleicher Pfad; Datei vorhanden |
| `ThumbnailStoreRejectsInvalidHash` | ungültiger Hash wird abgewiesen |
| Smoke-Lauf | 11 Assets, 11 Thumbnails, 5 Meshes, 6 Texturen |
| UI-Picker-Test | Mesh- und Textur-Thumbnail in den Kacheln sichtbar |
| UI-Preview-Test | alle Mesh-Formate öffnen die Vorschau |

### 6.4 Fehlerverhalten

- Wenn die Mesh-Thumbnail-Erzeugung fehlschlägt, wird das Asset trotzdem importiert und eine Warnung gespeichert.
- Wenn die Textur-Thumbnail-Erzeugung fehlschlägt, gilt dasselbe.
- Ein fehlendes Thumbnail führt nicht zu einem ungültigen Asset.
- Der Inspector zeigt bei fehlendem Thumbnail einen Platzhalter.

### 6.5 Behobener Pfadfehler

Die erste UI-Version zeigte im Inspector Platzhalter, obwohl Thumbnail-Dateien existierten. Ursache waren relative Thumbnail-Pfade, die als URI nicht auflösbar waren. `ThumbnailStore.Root` und `AssetCatalog.DatabasePath` werden jetzt mit `Path.GetFullPath` absolut gespeichert. Danach zeigten Kacheln und Inspector die Bilder korrekt.

---

## 7. Performance

### 7.1 Messwerte

| Vorgang | Messwert | Umgebung |
|---|---:|---|
| Smoke-Import, 11 Assets inkl. Thumbnails | **996 ms** | Release, x64, lokale Dateien |
| Unit-/Integrationstests, 54 Tests | **1 s** | Release, x64 |
| Solution-Build | **13,43 s** | Release, x64 |
| Picker-UI-Test, 2 Dateien + Duplikat | ca. **11 s** | inkl. App-Start, Picker, Warten |
| Browser-UI-Test, Suche bis Vorschau | ca. **23 s** | inkl. App-Start und Preview |
| Projekt-UI-Test | ca. **13 s** | inkl. nativem Ordnerdialog und Zuweisung |
| Preview-UI-Test, 5 Assets | ca. **9 s** | 4 Formate + Alpha-Panel |
| Große Sammlung, 5.000 Datensätze | Suche **< 1.000 ms** (Testgrenze) | SQLite, lokale Datei |

Die 5.000-Datensatz-Prüfung ist ein Test mit einer harten Obergrenze, keine vollständige Profilmessung. Der Test besteht; die tatsächliche Dauer wird nicht separat ausgegeben.

### 7.2 Maßnahmen

- **Asynchrone Verarbeitung:** Hashing, Analyse, Thumbnail-Erzeugung und Ordner-Discovery blockieren den UI-Thread nicht.
- **Datenbankindizes:** Name, Importdatum, Typ, Format, Projekt und Favoriten sind indiziert.
- **Staging-Aufräumen:** `ViewportHost.PruneImportFolders()` behält nur die letzten 8 temporären Importordner.
- **WAL:** Lesen bleibt während des Imports möglich.
- **Paging:** 120 Assets pro Seite; die UI lädt weitere Seiten auf Anforderung.
- **Thumbnail-Cache:** Inhaltshash verhindert doppelte Renderarbeit.
- **Duplikaterkennung vor Analyse:** Ein Duplikat wird vor dem Mesh-Import und vor dem Thumbnail erkannt.
- **Abbruch:** Der Import kann zwischen Dateien und während der Analyse abgebrochen werden; fertige Assets bleiben im Katalog.
- **Speicher:** Keine vollständigen Sammlungen werden im Speicher gehalten; die UI arbeitet mit Seiten. Eine Speicherprofilerstellung wurde nicht durchgeführt.
- **Import-Gate:** Die Oberfläche verhindert Importe vor abgeschlossener Initialisierung.

### 7.3 Grenzen der Messung

Nicht gemessen wurden:

- Kaltstart der App bis zum ersten Frame,
- Speicherverbrauch bei sehr großen Meshes oder Texturen,
- Scroll-Performance bei mehreren zehntausend Assets,
- parallele Importe,
- Netzwerk- oder Wechseldatenträger.

---

## 8. Fehler

### 8.1 Behobene Fehler

| Fehler | Ursache | Behebung | Nachweis |
|---|---|---|---|
| `no such table: import_runs` | Import konnte vor dem Anlegen des Schemas starten | `IsInitialized`/`CanImport`, Guard in Importmethoden, deaktivierte Buttons | UI-Picker-Test, Datenbankfehler nicht mehr reproduzierbar |
| Thumbnails im Inspector leer | relative Pfade wurden als URI verwendet | absolute Pfade in `ThumbnailStore` und `AssetCatalog` | `artifacts/phase3/ui_picker/final.png` |
| glTF 2.0/`.gltf` nicht importierbar | AssimpNet 4.1.0 unterstützte nur GLB/glTF 1.0 | Wechsel zu AssimpNetter 6.0.6 | `ImportsGltfAndGlb` |
| NU1903 / CVE-2025-6965 | verwundbare native SQLite-Version | explizite Referenz `SQLitePCLRaw.lib.e_sqlite3` 2.1.14 | Build 0 Warnungen |
| Nativer Dialog im Test nicht gefunden | Dialog hing im UIA-Baum unter der App, nicht unter `PickerHost` | Suche im App-Baum, `#32770` und Titel `Open` | Picker-Test |
| Nicht-ASCII-Regex im Test | PowerShell-Encoding interpretierte `·` falsch | Trenner mit `.*` überbrückt | Picker-Test |
| Kachel hieß `Ofmt.App.ViewModels.AssetTile` | kein `ToString`-Override | `AssetTile.ToString()` liefert den Dateinamen | UI-Test und Accessibility |
| Ordnerimport-Test fehlte | Ordnerlogik war nur indirekt geprüft | `ImportsSupportedFilesFromFolderRecursively` | 54 Tests |
| Favoritenansicht behielt die Kachel nach dem Entfernen | Ansicht wurde nach dem Toggle nicht neu geladen | `ToggleFavoriteAsync` lädt die Favoritenansicht neu | UI-Browser-Test |
| Projektansicht versteckte unzugeordnete Assets | jede Abfrage filterte auf `CurrentProject` | „Alle Assets“ katalogweit, eigene Ansicht „Projekt-Assets“ | Projekt-UI-Test |
| Projekt-Buttons blieben deaktiviert | `IsBusy` meldete `CanManageProject` nicht | zusätzliche Property-Benachrichtigung | Projekt-UI-Test |
| Ordnerbaum zeigte den Klassennamen | `FolderNode` hatte kein `ToString` | `FolderNode.ToString()` liefert den Ordnernamen | Projekt-UI-Test |
| `UpdateAsync` warf einen fehlenden Parameter | `@id` wurde doppelt hinzugefügt | doppelte Zuweisung entfernt | `ProjectRootsAndAssetAssignmentPersist` |
| Filter blieben nach Ansichtswechsel aktiv | UI- und VM-Zustand liefen auseinander | `ResetFilterControls` und VM-Reset | UI-Browser-Test |
| Thumbnail-Capture behielt Wireframe | Capture erbte den Vorschau-Zustand | Wireframe während Capture aus, danach wiederhergestellt | Code-Review; nicht separat visuell geprüft |
| Import-Staging wuchs unbegrenzt | alte temporäre Ordner wurden nicht entfernt | `PruneImportFolders()` behält 8 | Code-Review |

### 8.2 Fehlerverhalten im Betrieb

- Ein beschädigtes Mesh wird als `Invalid` mit Fehlertext gespeichert, nicht stillschweigend verworfen.
- Eine fehlende Textur erzeugt eine Warnung im Metadaten-JSON und in der Warnungsanzeige.
- Ein fehlendes Thumbnail erzeugt eine Warnung; das Asset bleibt nutzbar.
- Ein abgebrochener Import beendet den Lauf mit Status `canceled`; fertige Assets bleiben.
- Ein fehlender Quellpfad wird im Inspector und auf der Kachel als Status `Missing` sichtbar; der Datenbankstatus bleibt unverändert.
- Ein Import außerhalb des Katalogs kann nicht mehr vor der Initialisierung laufen.
- Das Entfernen eines Projektordners löscht keine Assets; es entfernt nur die Ordnerwurzel.
- Das Schließen eines Projekts behält Katalog, Projektzuordnungen und Favoriten.
- Fehler werden im Aktivitätsprotokoll und in der Logdatei unter `%LOCALAPPDATA%\OFMT\logs\` gespeichert.

---

## 9. Bekannte Einschränkungen

1. **UE 4.23 ist nicht installiert.** Es gibt weiterhin keinen Engine-Import. Der Status ist `not installed`; es wurde nichts simuliert.
2. **Skeletal Meshes und Animationen** sind nicht Teil von Phase 3. Der Viewport lädt statische Meshes.
3. **glTF mit absoluten Buffer-URIs** kann im Three.js-Viewport scheitern, obwohl der Import über AssimpNetter funktioniert. Relative Pfade im Quellordner sind getestet.
4. **FBX-Texturen** müssen im Quellordner oder von dort erreichbar liegen; der Viewport kopiert nicht beliebige absolute Pfade.
5. **Mesh-Thumbnails benötigen WebView2.** Ohne WebView2-Runtime bleibt die Mesh-Vorschau und das Mesh-Thumbnail aus; Textur-Thumbnails funktionieren weiterhin über Magick.NET.
6. **Thumbnail-Auflösung ist fest 512 × 512.** Es gibt keine Benutzeroption für andere Größen oder transparente Hintergründe.
7. **Kein HDR/EXR/UDIM** und kein PBR-Kanal-Editor. Unterstützt werden PNG, TGA und JPG.
8. **Kein Undo/Trash.** „Remove“ entfernt den Katalogeintrag; die Quelldatei bleibt, es gibt aber keine Wiederherstellungsfunktion.
9. **Der Ordnerimport-Dialog wurde im UI-Test nur geöffnet und abgebrochen.** Die rekursive Ordnerlogik ist durch einen Unit-Test abgedeckt; der Projekt-Ordnerdialog wurde dagegen vollständig mit echter Pfadauswahl getestet.
10. **Der native Dateidialog wird über Win32-Nachrichten automatisiert.** Es ist der echte Dialog, aber keine physische Mausbewegung. Das ist für reproduzierbare Tests beabsichtigt.
11. **Keine automatische Überwachung von Projektordnern.** Änderungen an Quelldateien werden nicht automatisch neu indexiert; ein erneuter Import ist nötig.
12. **Geschützte Fortnite-Verzeichnisse werden abgewiesen.** Es gibt keine automatische Suche in Fortnite-Installationen, keine Extraktion und keine Engine-Änderung.
13. **Keine Multi-Prozess-/Multi-User-Synchronisation.** Der Katalog ist für eine lokale App vorgesehen.
14. **Kein Installer und keine Signierung.** WebView2 und Blender bleiben externe Voraussetzungen.
15. **Lizenz- und Quellenfelder sind Metadaten.** Es gibt keine automatische Lizenzprüfung oder Rechteverwaltung.
16. **Die 5.000-Datensatz-Prüfung misst Suche und Paging, nicht die komplette UI-Scroll-Performance.**
17. **Der UI-Test nutzt den Katalog aus dem Picker-Test.** Ein isolierter UI-Test mit eigener Fixture wäre für CI wünschenswert.
18. **Die Namenssuche verwendet `LIKE '%…%'` und keinen FTS5-Index.** Bei 5.000 Datensätzen bleibt sie unter der Testgrenze; für 100.000+ Assets wäre ein Volltextindex die nächste Stufe.
19. **Projekt-Assets werden über `project_id` zugeordnet, nicht über eine Projektdatei.** Ein Projekt ist aktuell eine Sammlung von Ordnern und Zuordnungen.

---

## 10. Empfehlung für Phase 4

### 10.1 Zuerst: UE-4.23-Blocker schließen

Der Engine-Import ist weiterhin der größte offene Punkt. Vor weiteren Produktmodulen sollte eine lizenzierte UE-4.23-Installation bereitstehen und der Import mit den vorhandenen FBX-Dateien nach `docs/UE423_IMPORT.md` geprüft werden. Erst danach darf „UE-Import bestanden“ dokumentiert werden.

### 10.2 Danach: Mesh Studio ausbauen

- Skeletal Meshes, Bones und Animationen als klar abgegrenztes Modul.
- Material- und Texturkanal-Editor (Diffuse, Normal, Roughness, Metalness, Emissive, ORM).
- UDIM- und HDR/EXR-Unterstützung prüfen.
- Größere Meshes mit Vertex-/Dreiecksbudgets und Speichermessung.
- Thumbnail-Optionen: Hintergrund, Kamera, Auflösung, transparent.

### 10.3 Asset Browser härten

- Sammlungen/Tags und Suche über Metadaten.
- Undo/Trash und Wiederherstellung entfernter Katalogeinträge.
- Quelldateien überwachen und „Reimport/Refresh“ anbieten.
- Import-Presets, Batch-Import und Watch-Ordner.
- Virtuelles Grid für sehr große Sammlungen und echte Scroll-Messung.
- Kontextmenü für Reimport, Pfad kopieren, Quelle öffnen und Lizenz bearbeiten.
- Projekt-Explorer mit echten Projektdateien statt nur Ordnern.

### 10.4 Qualität und Verteilung

- UI-Tests in CI mit isolierten Fixtures und reproduzierbarem App-Start.
- Speicher- und Performance-Profiling für 10.000+ Assets.
- Installer, Code-Signierung und feste WebView2-Version.
- Datenschutz- und Lizenzprüfung für Nutzer-Assets.
- Fehlerberichte und Absturzprotokolle aus der App.

### 10.5 Freigabekriterien für Phase 4

Phase 4 sollte erst beginnen, wenn:

- der Asset Browser mit einer frischen Datenbank und einem echten nativen Picker-Import stabil läuft,
- alle 54 bestehenden Tests weiterhin bestehen,
- die UI-Smoke-Tests für Suche, Filter, Favoriten und Vorschau reproduzierbar sind,
- und der UE-4.23-Status entweder echt bestanden oder weiterhin klar als blockiert dokumentiert ist.

---

## Anhang A: Nachweise

| Nachweis | Pfad |
|---|---|
| Nativer Picker-Test | `artifacts/phase3/ui_picker/result.json` |
| Picker-Dialog vor dem Öffnen | `artifacts/phase3/ui_picker/before_open.png` |
| Picker-Ergebnis | `artifacts/phase3/ui_picker/final.png` |
| UI-Suche/Filter/Favoriten/Preview | `artifacts/phase3/ui_browser/result.json` |
| UI-Browser-Screenshot | `artifacts/phase3/ui_browser/final.png` |
| Projektverwaltung | `artifacts/phase3/ui_project/result.json` |
| Projekt-Zuweisung | `artifacts/phase3/ui_project/assigned.png` |
| Projekt-Screenshot | `artifacts/phase3/ui_project/final.png` |
| Interaktive Formate OBJ/FBX/glTF/GLB | `artifacts/phase3/ui_preview/result.json` |
| Preview-Screenshot | `artifacts/phase3/ui_preview/final.png` |
| Import-/Thumbnail-Smoke | `artifacts/phase3/smoke/result.json` |
| Build-Log | `artifacts/phase3/build_final.log` |
| Test-Log | `artifacts/phase3/tests_final.log` |
| Testskript Picker | `tools/ui_asset_picker_test.ps1` |
| Testskript Browser | `tools/ui_asset_browser_test.ps1` |
| Testskript Projekt | `tools/ui_project_test.ps1` |
| Testskript Preview-Formate | `tools/ui_preview_formats_test.ps1` |
| Testfixtures | `artifacts/phase3/smoke_assets`, `assets/test` |

## Anhang B: Reproduktion

```text
dotnet build OFMT.slnx -c Release -p:Platform=x64
dotnet test tests/Ofmt.Tests/Ofmt.Tests.csproj -c Release -p:Platform=x64
```

UI-Tests:

```text
powershell.exe -NoProfile -ExecutionPolicy Bypass -File tools/ui_asset_picker_test.ps1
powershell.exe -NoProfile -ExecutionPolicy Bypass -File tools/ui_asset_browser_test.ps1
powershell.exe -NoProfile -ExecutionPolicy Bypass -File tools/ui_project_test.ps1
powershell.exe -NoProfile -ExecutionPolicy Bypass -File tools/ui_preview_formats_test.ps1
```

Der Browser- und der Projekt-Test setzen den Katalog aus dem Picker-Test voraus. Der Projekt-Test legt `artifacts/phase3/project_ui` an. Der Preview-Test setzt den Smoke-Katalog unter `artifacts/phase3/smoke/catalog.db` voraus.

## Anhang C: Abgrenzung

- Keine Fortnite-Spielinhalte, keine Extraktion und keine Änderung am Fortnite-Client.
- Keine automatische Suche in geschützten Fortnite-Installationsverzeichnissen.
- Kein Engine-Import ohne echte UE-4.23-Installation.
- Keine Behauptung von Ergebnissen, die nicht ausgeführt wurden.
- Testmaterial ist eigenes, generiertes Material unter `assets/test`.
- Der Asset Browser ist ein lokales Werkzeug; es gibt keine Cloud- oder Multi-User-Funktion.
