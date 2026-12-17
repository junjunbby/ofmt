# OFMT – Phase 2: Vertical Prototype

> **Hinweis (Repo-Hygiene):** `artifacts/` ist ein lokaler Arbeits- und Nachweisordner und wird nicht im Git-Repository geführt (siehe `.gitignore`). Die genannten Dateien entstehen bei den beschriebenen Läufen lokal neu; die zwei für Tests benötigten FBX-Fixtures liegen unter `assets/test/fbx/`.

**Version:** 1.0.0  
**Datum:** 12.12.2026  
**Status:** Prototyp läuft; UE-4.23-Import ist blockiert und nicht simuliert. Phase 2.1 stabilisiert Einheiten, FBX-Vorschau, UI-Tests und Abbruch; siehe `docs/PHASE2_1_STABILIZATION.md`.  
**Grundlage:** Eigene Testmodelle unter `assets/test`, keine Fortnite-Inhalte.  
**Quelle:** `docs/PHASE1_TECHNICAL_ASSESSMENT.md`, lokaler Workspace ohne `.git`.

> **Historischer Stand:** Dieses Dokument beschreibt den Phase-2-Prototyp. Die Phase-2.1-Korrekturen (Einheiten, FBX-Vorschau, UI-Tests, Abbruch) sind in `docs/PHASE2_1_STABILIZATION.md` dokumentiert und haben Vorrang vor den hier genannten offenen Punkten.

---

## 0. Kurzfassung

Die technische Kette vom Import bis zum geprüften FBX ist für vier eigene Testmodelle nachweislich gelaufen:

1. OBJ auswählen und importieren.
2. Format, Geometrie, Materialien und Texturen analysieren.
3. Texturen prüfen und als PNG exportieren.
4. Modell in Three.js über WebView2 anzeigen.
5. FBX mit Blender erzeugen.
6. FBX mit Blender erneut importieren und Geometrie prüfen.
7. Bericht und Manifest schreiben.

Der WinUI-3-Prototyp startet, importiert `cube_textured.obj`, zeigt den Würfel im Viewport und führt den vollständigen Lauf aus. Der UI-Smoke-Test endet mit:

`passed_with_blocked_ue423`

Das bedeutet: Analyse, Viewport und FBX-Export sind erfolgreich; der UE-4.23-Import wurde **nicht** ausgeführt, weil auf diesem Rechner keine UE-4.23-Installation vorhanden ist. Dieser Status ist kein Engine-Import-Nachweis.

**Wichtigste Einschränkungen:**

- **UE 4.23 ist nicht installiert.** Es gibt keine Engine-Installation an den geprüften Pfaden. Der Import wurde nicht simuliert.
- **FBX-Einheiten sind in Phase 2.1 normalisiert.** Assimp liefert die Rohgeometrie in FBX-Dateieinheiten; `FbxUnitReader` liest `UnitScaleFactor` und rechnet mit `Meter = Rohwert × UnitScaleFactor / 100`. Das Blender-Test-FBX (Faktor 1, also Zentimeter) erscheint damit als 2 × 2 × 2 m statt als 200 × 200 × 200. Ohne Metadaten wird keine automatische Skalierung angewendet, sondern eine Warnung ausgegeben.
- **FBX wird seit Phase 2.1 direkt im bestehenden Three.js-Viewport angezeigt.** Der lokale `FBXLoader` nutzt dieselbe Render-Engine wie OBJ/GLB/glTF; die Anzeige-Skalierung kommt aus `MetersPerUnit`.
- **Die Viewport-Werkzeugleiste wurde in Phase 2.1 über die Raw-UI-Automation betätigt.** Wireframe, Bounds, Grid, Spin und Reset wurden mit Zustandswechseln und Screenshots geprüft; Orbit und Zoom wurden über den lokalen WebView2-Debug-Port getestet.

---

## 1. Implementierte Funktionen

### 1.1 Architektur

| Projekt | Aufgabe |
|---|---|
| `Ofmt.Core` | Modelle, Verträge, Fehler, Bounding-Box-Konvertierung |
| `Ofmt.Mesh` | Eigener OBJ/MTL-Parser und Assimp-Import für FBX/GLB/glTF |
| `Ofmt.Textures` | Magick.NET: PNG/TGA/JPG lesen, Alpha prüfen, PNG exportieren |
| `Ofmt.Infrastructure` | Blender-Prozess, UE-4.23-Probe, JSON-Berichte, Logging |
| `Ofmt.Pipeline` | Analyse- und Exportorchestrierung, Geometrievergleich |
| `Ofmt.Cli` | `probe`, `run`, `all` für reproduzierbare Läufe |
| `Ofmt.App` | WinUI 3, WebView2/Three.js, Import, Export, Diagnose |
| `Ofmt.Tests` | xUnit-Tests für Parser, Texturen, Berichte, Prozesse und Pipeline |

Die App ist bewusst ein vertikaler Prototyp. Es gibt keine zehn Module, keine Datenbank, kein Asset-Registry und keinen Fortnite-Client-Zugriff.

### 1.2 Verarbeitungskette

- Dateiauswahl über `Browse model` und Drag-and-drop.
- Unterstützte Formate: OBJ, FBX, GLB, glTF.
- OBJ/MTL werden mit einem eigenen Parser gelesen; dadurch sind exakte Testzahlen und präzise Fehlermeldungen möglich.
- AssimpNet 4.1.0 liest FBX/GLB/glTF-Metadaten.
- Analyse erfasst Vertexzahl, Dreiecke, UV-Kanäle, Normalen, Bounding Box, Material-Slots und Texturpfade.
- Texturen werden auf Existenz, Format, Auflösung, Alpha und transparente Pixel geprüft.
- PNG-Export und Vorschau werden erzeugt.
- Blender importiert das Quellmodell, exportiert FBX und importiert das Ergebnis erneut zur Kontrolle.
- Bericht, Manifest und Logs werden geschrieben.

### 1.3 3D-Viewport

Der Viewport liegt lokal unter `src/Ofmt.App/Viewport` und wird über einen einzigen virtuellen Host `https://ofmt.local` geladen. Es gibt keine externen Skripte oder CDNs.

Implementiert:

- Orbit-Kamera über Three.js `OrbitControls`.
- Zoom über Mausrad.
- Modellrotation und Pan.
- Grid.
- Wireframe-Umschaltung.
- Bounding-Box-Helfer.
- Automatische Kamera-Zentrierung auf die Bounding Box.
- Reset der Kamera.
- Drei Hintergrundmodi: `Studio`, `Graphite`, `Blue`.
- Automatisches Drehen (`SPIN`).
- Beleuchtung: Hemisphere-, Key-, Rim- und Fill-Licht.
- Lokale Modell- und Textur-Staging-Kopien, damit keine Pfade außerhalb des Viewports geladen werden.
- Blockierung externer Navigation, Downloads und neuer Fenster.

### 1.4 Texturverarbeitung

- PNG, TGA und JPG werden von Magick.NET gelesen.
- Auflösung, Bittiefe, Dateigröße und SHA-256 werden erfasst.
- Alpha-Kanal und tatsächlich transparente Pixel werden getrennt geprüft.
- Export als PNG24/PNG32; Vorschau auf maximal 256 × 256 Pixel.
- JPG erzeugt eine Warnung zum fehlenden Alpha-Kanal.
- Bei sehr großen Texturen (> 16 Mio. Pixel) wird die Transparenz konservativ als „vorhanden“ gemeldet, ohne vollständigen Pixelscan.

### 1.5 Blender-Integration

- Blender-Pfad ist konfigurierbar (`OFMT_BLENDER`, `--blender`, UI-Auswahl).
- Automatische Erkennung findet Blender 5.2 LTS auf diesem Rechner.
- Prozessstart mit `--factory-startup`, `--disable-autoexec` und Python-Exitcode.
- stdout/stderr werden erfasst; relevante `OFMT_STAGE`-Zeilen werden als Fortschritt gemeldet.
- Zeitlimits: 30 s Probe, 180 s Export, 120 s Verifikation.
- Abbruch beendet den Prozessbaum (`Kill(entireProcessTree: true)`).
- Ergebnis wird auf Existenz und Größe geprüft; FBX wird in Blender erneut importiert.
- Es wird ausschließlich der Blender-eigene FBX-Exporter verwendet. Kein BetterFBX, kein PSK/PSA.

### 1.6 Benutzeroberfläche

- Hauptfenster 1440 × 920, eigener Titelbereich.
- Links: Import, Asset-Informationen, Texturen, Export und Abbruch.
- Mitte: lokaler Three.js-Viewport mit Werkzeugleiste.
- Rechts: Pipeline-Status, Bericht, Umgebung und Diagnose.
- Unten: Statusleiste und Fortschritt.
- Pipeline-Zeilen aktualisieren sich nach Import, Analyse, Viewport und Export.
- UE 4.23 wird als `BLOCKED` angezeigt, nicht als erfolgreich.

---

## 2. Tatsächlich getestete Funktionen

### 2.1 Umgebung

| Punkt | Ergebnis |
|---|---|
| OS | Windows 11, Build 10.0.26200 |
| Architektur | x64 |
| .NET SDK | 10.0.401 |
| .NET Runtime | 10.0.12 |
| Blender | `C:\Program Files\Blender Foundation\Blender 5.2\blender.exe`, 5.2.0 LTS |
| WebView2 Runtime | 158.0.4370.61 |
| UE 4.23 | nicht installiert |

Der frische Probe-Lauf schreibt `artifacts/phase2/probe.json`. Geprüfte UE-Pfade:

- `C:\Program Files\Epic Games\UE_4.23`
- `C:\Program Files\Epic Games\UE_4.23.0`
- `C:\Program Files\Epic Games\UE_4.23.1`

Zusätzlich wird `OFMT_UE423` und die Epic-Registry geprüft. Pfade mit `Fortnite` werden ausgeschlossen. Der Fortnite-Client wurde nicht geöffnet oder verändert.

### 2.2 Vier Testmodelle

Alle Modelle sind eigene, deterministisch erzeugte Testdaten aus `tools/Ofmt.TestAssetGenerator`. Es wurden keine Fortnite-Assets verwendet.

| Modell | Eigenschaft |
|---|---|
| `cube_textured` | Einfaches Static Mesh, 1 Material, Diffuse + Normal |
| `multi_material` | Zwei Materialien und zwei Diffuse-Texturen |
| `alpha_panel` | Flaches Mesh mit transparentem PNG |
| `complex_sphere` | 1.625 Vertices, 3 Materialien, 3 Texturen |

### 2.3 CLI-Lauf

Der Batch-Lauf `all` wurde für alle vier Modelle ausgeführt. Ergebnisse liegen unter `artifacts/phase2/runs/*/reports/`.

Jeder Lauf umfasst:

- Import und Analyse,
- Texturprüfung und PNG-Export,
- UE-4.23-Probe,
- Blender-FBX-Export,
- Blender-Re-Import,
- Bericht und Manifest.

### 2.4 UI-Smoke-Test

Der vollständige Lauf wurde mit dem WinUI-Prototyp ausgeführt:

```text
ofmt.exe --smoke-test assets/test/cube_textured/cube_textured.obj artifacts/phase2/smoke_final.json --hold-seconds 10
```

Ergebnis `artifacts/phase2/smoke_final.json`:

```json
{
  "status": "passed_with_blocked_ue423",
  "vertices": 24,
  "triangles": 12,
  "viewportVertices": 36,
  "viewportTriangles": 12,
  "viewportLoaded": true,
  "fbxCreated": true,
  "reportStatus": "CompletedWithWarnings",
  "unrealStatus": "blocked"
}
```

Screenshot: `artifacts/phase2/screenshots/full_ui_cube_final.png`.

Der Screenshot zeigt:

- importierten Würfel mit Textur,
- Grid und Bounding Box,
- Pipeline-Zeilen `PASS` und `UE 4.23 BLOCKED`,
- Bericht „Export complete with warnings“,
- Diagnose ohne aktuelle Fehler.

### 2.5 Grenzen und offene Punkte

- **UE-4.23-Import:** keine Installation vorhanden; zuletzt am 12.12.2026 erneut geprüft.
- **FBX-Viewport:** In Phase 2.1 für ein statisches FBX mit Texturen geprüft; Animationen, Skinning und Skeletal-Meshes bleiben außerhalb des Prototyps.
- **Dateiauswahl-Dialog:** Der Klick auf `Browse model` öffnet den nativen Windows-Picker. Eine vollständige Dateiauswahl über diesen Dialog wurde nicht automatisiert abgeschlossen; der Importpfad selbst wurde über `--asset` und den UI-Smoke-Test geprüft. Offen für Phase 3: Picker-Automation oder ein testbarer Import-Hook.
- **Export-Schaltfläche:** In Phase 2.1 per UI-Automation ausgelöst; ein FBX wurde aus dem FBX-Quellmodell erzeugt und mit Blender verifiziert.
- **Orbit und Zoom:** In Phase 2.1 über echte WebView2-Mausereignisse am lokalen Debug-Port geprüft; Screenshots `artifacts/phase21/controls/cdp_before.png`, `cdp_rotated.png`, `cdp_zoomed.png`.
- **Echter Blender-Abbruch aus der UI:** In Phase 2.1 per Klick auf `Cancel job` während eines echten Blender-Exports geprüft; der Bericht endet mit `canceled`, die UI mit `WARN`/`Pipeline canceled`.
- **Animation, Skinning, Skeletal Meshes:** nicht Teil dieses Prototyps.
- **Speicherverbrauch und Dauerstartzeit:** nicht profiliert.

---

## 3. Testergebnisse

### 3.1 Geometrie und FBX

| Modell | Quelle Vertices | Quelle Dreiecke | Materialien | Texturen | FBX-Prüfung | FBX-Größe | Dauer |
|---|---:|---:|---:|---:|---|---:|---:|
| `cube_textured` | 24 | 12 | 1 | 2 | 24 / 12 / 1 | 20.300 B | 6.742 ms |
| `multi_material` | 48 | 24 | 2 | 2 | 48 / 24 / 2 | 21.740 B | 6.432 ms |
| `alpha_panel` | 4 | 2 | 1 | 1 | 4 / 2 / 1 | 19.516 B | 6.499 ms |
| `complex_sphere` | 1.625 | 2.944 | 3 | 3 | 1.623 / 2.944 / 3 | 92.092 B | 6.340 ms |

FBX-Prüfung = Blender-Re-Import: Vertices / Dreiecke / Materialien.

Bounding Boxes:

- Würfel: 2 × 2 × 2 Einheiten.
- Multi-Material: 3,5 × 1 × 1 Einheiten.
- Alpha-Panel: Quelle 2 × 2 × 0; FBX-Prüfung 2 × 0 × 2 nach Y-up→Z-up.
- Komplexe Kugel: 3 × 3 × 3 Einheiten.

Der einzige Geometrieunterschied ist die Kugel: 1.625 → 1.623 Vertices. Zwei Polvertices werden beim FBX-Roundtrip zusammengeführt; die Dreieckszahl bleibt 2.944. Das wird als `fbx.vertex_split` gewarnt.

### 3.2 Texturen

| Prüfung | Ergebnis |
|---|---|
| PNG lesen | bestanden |
| TGA lesen | bestanden |
| JPG lesen | bestanden |
| Alpha-Erkennung | `T_Alpha_D.png`: Alpha und transparente Pixel erkannt |
| PNG-Export | bestanden; gültige PNG-Signatur |
| Vorschau | bestanden |
| JPG-Warnung | bestanden; Alpha-Verlust wird gemeldet |

Alle vier Modelle erhielten exportierte PNG-Kopien und Vorschauen. Die Texturzahlen im Bericht sind eindeutige Pfade, nicht Material-Slots: Das Alpha-Panel bindet dieselbe Textur an Diffuse und Opacity und zählt deshalb einmal.

### 3.3 Unit-Tests

`dotnet test tests/Ofmt.Tests/Ofmt.Tests.csproj -c Release -p:Platform=x64`

**Phase-2-Ergebnis: 21 von 21 bestanden, 0 fehlgeschlagen, 833 ms.**  
**Phase-2.1-Gesamtstand: 35 von 35 bestanden, 0 fehlgeschlagen, 756 ms.**

Abgedeckt:

- OBJ-Parser: exakte Zahlen, Quad-Triangulierung, fehlende Datei, Indexfehler mit Zeilennummer.
- OBJ-Importer: Materialien, Texturbindungen, fehlende Textur als Warnung, Bounds.
- Texturen: PNG/TGA/JPG, Alpha, PNG-Export, JPG-Alpha-Warnung.
- Bounding Box: Y-up→Z-up, nicht-finite Punkte, leere Eingabe.
- Bericht: Bounds als Objekt, Enum als String, Warnungscode.
- Pipeline: vollständige Analyse des Würfels mit zwei Texturexports.
- Assimp: FBX-Import des Blender-Ergebnisses; 36 Assimp-Vertices, 12 Dreiecke; Phase 2.1 normalisiert die Zentimeter-Einheiten auf Meter.
- Prozess-Runner: Timeout und Abbruch mit Prozessbaum-Kill.

### 3.4 Batch-Gesamtzeit

Vier Modelle: **26.013 ms** (Summe der vier Berichte). Der Batch ist sequenziell; jedes Modell startet Blender zweimal.

---

## 4. Build-Ergebnisse

### 4.1 x64-Build

```text
dotnet build OFMT.slnx -c Release -p:Platform=x64
```

**Ergebnis:** erfolgreich, **0 Warnungen, 0 Fehler** (14,30 s).

Der WinUI-App-Build wurde zusätzlich separat geprüft:

```text
dotnet build src/Ofmt.App/Ofmt.App.csproj -c Release -p:Platform=x64
```

**Ergebnis:** erfolgreich, **0 Warnungen, 0 Fehler**.

Der Test-Build ist ebenfalls x64 und ohne Compilerwarnungen.

### 4.2 Warnungskategorien

| Kategorie | Anzahl | Bedeutung |
|---|---:|---|
| Compilerwarnungen | 0 | keine |
| MSBuild-/NuGet-Warnungen | 0 | keine |
| Laufzeit-/Fachwarnungen | 1–2 pro Modell | `ue423.blocked`, bei der Kugel zusätzlich `fbx.vertex_split` |
| UI-/Viewportfehler im aktuellen Lauf | 0 | nach den unten dokumentierten Korrekturen |

Die Fachwarnungen sind beabsichtigt und werden im Bericht gespeichert. Sie sind keine Buildfehler.

### 4.3 Behobene Build- und Laufzeitblocker

- `Window.Resources` ist in WinUI 3 für `Window` nicht gültig und ließ den XAML-Compiler ohne Details scheitern. Ressourcen liegen jetzt in `App.xaml`.
- `ExtendsContentIntoTitleBar="True"` im XAML ließ denselben Compiler scheitern. Die Eigenschaft wird jetzt im Code-behind gesetzt.
- Die Content-Security-Policy blockierte das Inline-Importmap. `script-src` erlaubt jetzt lokales Inline-JavaScript; der Viewport bleibt auf `ofmt.local` beschränkt.
- Modell und Texturen werden vor dem Laden in einen gemeinsamen lokalen Staging-Ordner kopiert. Dadurch entfallen Cross-Origin-Fehler zwischen zwei virtuellen Hosts.
- `x:Bind` für Pipeline-Status war standardmäßig `OneTime`; die Statusspalten verwenden jetzt `Mode=OneWay`.
- Frühe Toggle-Ereignisse während `InitializeComponent` werden abgefangen, bis der Viewport bereit ist.

---

## 5. Bekannte Fehler und Grenzen

1. **UE 4.23 fehlt.** Der Engine-Import ist nicht getestet. Siehe `docs/UE423_IMPORT.md`.
2. **FBX-Einheiten.** Phase 2.1 normalisiert den FBX-`UnitScaleFactor` auf Meter; das Blender-Test-FBX erscheint als 2 × 2 × 2 m. Die Phase-2-Beobachtung ±100 ist damit historisch.
3. **FBX-Viewport.** Phase 2.1 zeigt FBX direkt im bestehenden Three.js-Viewport; Animationen und Skinning bleiben offen.
4. **Texturen im FBX.** Der Blender-Exporter erzeugt Materialnamen, aber keine eingebetteten Texturen. Die PNGs liegen separat im `textures`-Ordner. Ob UE 4.23 sie beim Import automatisch zuordnet, ist ungetestet.
5. **Vertexzahlen sind formatabhängig.** OBJ-Quelle 24, Three.js-Viewport 36 (Split durch Normalen/UV), Blender-Re-Import 24, Assimp-FBX 36. Die Dreieckszahl bleibt in allen Fällen 12.
6. **Transparenz bei großen Texturen.** Über 16 Mio. Pixel wird nicht vollständig gescannt; das Ergebnis ist konservativ.
7. **Texturkanäle.** Der Prototyp verarbeitet Diffuse, Normal, Specular und Opacity. Roughness/Metalness/ORM-Packing und UDIM sind nicht implementiert.
8. **Kein Installer.** Die App benötigt die WebView2-Runtime und Blender. Beide werden auf diesem Rechner erkannt, aber nicht gebündelt.
9. **Keine Persistenz.** Einstellungen werden lokal gespeichert; es gibt noch keine Projektdatei, Asset-Datenbank oder Undo-Historie.
10. **UI-Automation.** Phase 2.1 erreicht die Werkzeugleiste über die Raw-UI-Automation und prüft Wireframe, Bounds, Grid, Spin und Reset; Orbit/Zoom laufen über den lokalen WebView2-Debug-Port. Die vollständige native Picker-Auswahl bleibt offen.

---

## 6. Performance

Gemessene Werte:

| Vorgang | Messwert |
|---|---:|
| Batch, 4 Modelle | 26.013 ms |
| Ein Modell, Analyse + Export | 6.340–6.742 ms |
| Blender-Exportprozess | ca. 3,08–3,33 s |
| Blender-Verifikationsprozess | nicht separat instrumentiert; Gesamtlauf 6,34–6,74 s |
| Viewport `ready` → `loaded` | 293 ms |
| UI-Gesamtlauf (Cube, Statusleiste) | 5.704 ms (letzter Lauf; früherer Lauf 6.710 ms) |
| Unit-Tests | 833 ms |

Beobachtung: Der Blender-Start dominiert den Export. Pro Modell werden zwei Blender-Prozesse gestartet (Export und Re-Import). Eine Optimierung wäre, Export und Verifikation in einem Blender-Prozess zu bündeln oder einen persistenten Worker zu verwenden. Das wurde nicht umgesetzt, weil der getrennte Re-Import eine unabhängigere Prüfung liefert.

Nicht gemessen: Kaltstart der App bis zum ersten Frame, Speicherverbrauch, Verhalten bei sehr großen Texturen oder Meshes, paralleler Batch.

---

## 7. Qualitätsverluste bei Konvertierungen

| Konvertierung | Verlust / Risiko | Status |
|---|---|---|
| OBJ → Blender → FBX | Zwei Polvertices der Kugel verschmelzen (1.625 → 1.623) | erkannt, gewarnt, Dreiecke unverändert |
| OBJ → Three.js | Vertex-Splitting durch Normalen/UV (24 → 36) | kein Geometrieverlust; nur Darstellung |
| Y-up → Z-up | Bounds werden rotiert; Alpha-Panel 2×2×0 → 2×0×2 | erwartetes Koordinatensystem, kein Verlust |
| PNG → PNG | keine Farbänderung; Alphakanal bleibt | geprüft |
| TGA → PNG | Formatwechsel, Alphakanal bleibt | geprüft |
| JPG → PNG | kein Alpha vorhanden; Warnung | geprüft |
| FBX → Assimp | 36 statt 24 Vertices; Einheiten werden seit Phase 2.1 auf Meter normalisiert | Vertex-Split bleibt erwartbar; UE-Maßstab weiterhin offen |
| Texturen → FBX | keine Einbettung; separate PNGs | offen für UE-Import |

---

## 8. UE-4.23-Kompatibilität

**Status: nicht getestet, blockiert.**

Es ist keine UE-4.23-Installation vorhanden. Der Probe-Lauf hat die drei Standardpfade und die Registry geprüft. Es wurde kein Fortnite-Engine-Pfad verwendet, weil der Auftrag Fortnite-Clients ausdrücklich ausschließt.

Der Pipeline-Status ist deshalb `CompletedWithWarnings`, nicht `Success`. Die Warnung lautet:

`UE 4.23 is not installed in the checked locations. The FBX was not imported into an engine.`

Der FBX-Export selbst wurde mit Blender verifiziert. Das ist **kein** UE-Import. Die erwarteten Prüfungen für einen späteren echten Test stehen in `docs/UE423_IMPORT.md`.

---

## 9. Noch offene technische Entscheidungen

1. **UE-Testumgebung:** Welche konkrete UE-4.23-Version (4.23.0, 4.23.1 oder eine andere 4.23-Patchversion) wird als Referenz installiert? Wo liegt sie, und darf sie automatisiert gestartet werden?
2. **Einheiten und Achsen:** Phase 2.1 definiert Meter/Y-up für OFMT und normalisiert FBX über `UnitScaleFactor`; UE arbeitet in Zentimetern. Der UE-Maßstab bleibt trotzdem eine offene Engine-Prüfung.
3. **FBX-Exporter:** Blender built-in bleibt der Kandidat. BetterFBX/PSK/PSA werden erst geprüft, wenn der UE-Import mit dem Standard-FBX nachweislich Probleme zeigt.
4. **Texturen im Engine-Import:** Werden PNGs separat importiert und Materialien in UE manuell oder per Python zugewiesen? Eine Einbettung in FBX ist mit dem aktuellen Exporter nicht vorgesehen.
5. **Viewport-Formate:** FBX wird seit Phase 2.1 direkt über den lokalen Three.js `FBXLoader` angezeigt; kein separater Viewer.
6. **UAssetAPI:** Wird UAssetAPI in Phase 3 für UE-Asset-Metadaten und die Registry eingesetzt? Phase 1 empfiehlt es; im Prototyp ist es noch nicht eingebunden.
7. **Texturmodell:** Welche Kanäle und Packings werden für OFMT 1.0 benötigt (ORM, Roughness, Metalness, Emissive, UDIM)?
8. **Persistenz:** Projektdatei, SQLite-Asset-Index und Export-Presets sind noch nicht entschieden.
9. **Verteilung:** WebView2 Evergreen vs. Fixed Version, Blender-Bundling vs. Installation, Installer und Update-Kanal.
10. **Lizenzierung:** Die Test-Assets sind eigenes Material. Die dauerhafte Lizenz- und Herkunftsprüfung für Nutzer-Assets ist noch nicht Teil des Prototyps.

---

## 10. Empfehlung für Phase 3

### 10.1 Zuerst: UE-4.23-Blocker schließen

Vor jedem weiteren UI-Ausbau muss eine saubere, lizenzierte UE-4.23-Installation bereitstehen. Dann:

1. Leeres UE-4.23-Testprojekt anlegen.
2. Die vier FBX aus `artifacts/phase2/runs/*/mesh/` importieren.
3. Maßstab, Dreiecke, Materialnamen und Texturzahlen prüfen.
4. Ergebnisse mit `docs/UE423_IMPORT.md` dokumentieren.
5. Erst danach den Status „UE-Import bestanden“ verwenden.

### 10.2 Danach: Exportpfad härten

- FBX-Einheiten und Achsen mit dem nicht-symmetrischen Alpha-Panel testen; die Meter-Regel ist umgesetzt, der UE-Maßstab bleibt offen.
- Texturzuordnung für UE dokumentieren und, falls nötig, ein UE-Python-Importskript ergänzen.
- Den Blender-Worker persisten oder Export und Re-Import in einem Prozess bündeln.
- Fehlerfälle: fehlende Textur, beschädigtes OBJ, Blender-Crash, Timeout, Abbruch während des Exports.

### 10.3 Dann: Mesh Studio ausbauen

- Viewport um Materialinspektor und Texturkanäle erweitern; FBX-Preview ist seit Phase 2.1 vorhanden.
- Werkzeugleiste weiter automatisieren; die Raw-UI-Automation- und WebView2-CDP-Grundlage ist seit Phase 2.1 vorhanden.
- Große Meshes und Texturen mit klaren Budgets messen.
- Export-Presets und eine Projektdatei einführen.
- UAssetAPI für UE-Asset-Registry und spätere Materialprüfung evaluieren.

### 10.4 Freigabekriterien für Phase 3

Phase 3 ist erst erfolgreich, wenn:

- der UE-4.23-Import mit allen vier Modellen nachweislich funktioniert,
- Maßstab und Materialien im Engine-Ergebnis stimmen,
- die Viewport-Funktionen automatisiert geprüft sind,
- Fehlerfälle reproduzierbar behandelt werden,
- und die Tests nicht nur den eigenen Mock, sondern die reale Engine und den realen Blender-Prozess abdecken.

---

## Anhang A: Nachweise

| Nachweis | Pfad |
|---|---|
| Phase-1-Bericht | `docs/PHASE1_TECHNICAL_ASSESSMENT.md` |
| Umgebungsprobe | `artifacts/phase2/probe.json` |
| Batch-Zusammenfassung | `artifacts/phase2/runs/batch-summary.json` |
| Einzelberichte | `artifacts/phase2/runs/*/reports/pipeline-report.json` |
| Manifeste | `artifacts/phase2/runs/*/reports/manifest.json` |
| FBX-Dateien | `artifacts/phase2/runs/*/mesh/*.fbx` |
| UI-Screenshot | `artifacts/phase2/screenshots/full_ui_cube_final.png` |
| UI-Smoke-Ergebnis | `artifacts/phase2/smoke_final.json` |
| Testprojekt | `tests/Ofmt.Tests` |
| Drittanbieter | `docs/THIRD_PARTY_NOTICES.md`, `docs/licenses/` |
| Phase-2.1-Bericht | `docs/PHASE2_1_STABILIZATION.md` |
| Phase-2.1-Nachweise | `artifacts/phase21/` |

## Anhang B: Reproduktion

```text
dotnet build OFMT.slnx -c Release -p:Platform=x64
dotnet test tests/Ofmt.Tests/Ofmt.Tests.csproj -c Release -p:Platform=x64
dotnet run --project src/Ofmt.Cli/Ofmt.Cli.csproj -c Release -- all assets/test
```

UI:

```text
src/Ofmt.App/bin/x64/Release/net10.0-windows10.0.19041.0/win-x64/ofmt.exe --asset assets/test/cube_textured/cube_textured.obj
```

Der UI-Pfad kann je nach Solution-Build variieren; der separat gebaute x64-App-Build liegt unter `bin/x64/Release/...`.

## Anhang C: Abgrenzung

- Keine Fortnite-Spielinhalte, keine geschützten Assets, keine Extraktion.
- Keine Änderung am Fortnite-Client, an FnGameProj oder an Anti-Cheat.
- Keine Verschlüsselungsumgehung.
- Keine Behauptung eines UE-Imports ohne echte UE-4.23-Installation.
- Testmaterial ist ausschließlich eigenes, generiertes Material.
