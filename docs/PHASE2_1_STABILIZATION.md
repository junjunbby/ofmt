# OFMT – Phase 2.1: Stabilization & Verification

> **Hinweis (Repo-Hygiene):** `artifacts/` ist ein lokaler Arbeits- und Nachweisordner und wird nicht im Git-Repository geführt (siehe `.gitignore`). Die genannten Dateien entstehen bei den beschriebenen Läufen lokal neu; die zwei für Tests benötigten FBX-Fixtures liegen unter `assets/test/fbx/`.

**Version:** 1.0.0  
**Datum:** 12.12.2026  
**Status:** Stabilisierter Prototyp; UE-4.23-Import weiterhin blockiert und **nicht simuliert**.  
**Grundlage:** Phase-2-Vertical-Prototype, eigene Testassets, lokaler Workspace ohne `.git`.  
**Kein neues Modul:** Alle Änderungen liegen in den bestehenden Projekten.

---

## 0. Kurzfassung

Phase 2.1 hat die fünf bekannten Schwachstellen bearbeitet:

| Schwachstelle | Ergebnis |
|---|---|
| 100×-Bounds zwischen Assimp und Blender | behoben durch expliziten FBX-Einheitenleser und Meter-Normalisierung |
| keine direkte FBX-Vorschau | behoben; lokaler Three.js `FBXLoader` im bestehenden Viewport |
| Viewport-Bedienelemente nicht getestet | UI-Automation für Wireframe/Bounds/Grid/Spin/Reset; Orbit/Zoom über WebView2-Eingabe |
| Export-Button nicht manuell getestet | per UI-Automation ausgelöst; FBX mit Blender erzeugt und verifiziert |
| kein echter UE-4.23-Import | erneut geprüft; **keine Engine vorhanden**, Status bleibt blockiert |

Zusätzlich behoben:

- Abbruch eines echten Blender-Exports wird jetzt als `Canceled` statt als Fehler geführt.
- FBX als Quelle kann über Blender wieder exportiert werden (OBJ/FBX/glTF-Import im Exportskript).
- Texturzähler im Viewport zählt Material-Texturen auch dann, wenn das Bild noch nicht geladen ist.
- Geometrievergleich konvertiert die Y-up-Quelle für den Z-up-Blender-Re-Import.

Es wurden keine Fortnite-Inhalte verwendet, keine Engine installiert und keine Importergebnisse erfunden.

---

## 1. Einheitliches Koordinaten- und Einheitensystem

### 1.1 Kanonisches System

OFMT verwendet intern:

- **Einheit:** Meter
- **Up-Achse:** Y
- **Händigkeit:** rechtshändig
- **Bounds:** Weltkoordinaten nach Import-Normalisierung

Die Quelle wird nur an der Formatgrenze konvertiert:

| Quelle | Behandlung |
|---|---|
| OBJ | als Meter übernommen; keine automatische Skalierung |
| GLB/glTF | als Meter übernommen; keine automatische Skalierung |
| FBX | `UnitScaleFactor` lesen und mit Meter-Regel normalisieren |
| Blender/FBX-Export | FBX-Datei und Assimp sind Y-up; Blender-Re-Import ist Z-up; Vergleich über Y-up→Z-up |
| Three.js-Viewport | kanonische Meter; Y-up |

### 1.2 FBX-Regel

```text
Meter = Rohwert × UnitScaleFactor / 100
```

`UnitScaleFactor` ist der FBX-Wert in Zentimetern pro Dateieinheit:

- Faktor `1` = Zentimeter → `0.01 m` pro Einheit
- Faktor `100` = Meter → `1.0 m` pro Einheit
- fehlende Metadaten → `1.0 m` pro Einheit **ohne automatische Skalierung**, mit Warnung

Der Testwürfel von Blender hat `UnitScaleFactor = 1.0` und Roh-Bounds `±100`. Er wird damit zu `±1 m` beziehungsweise `2 × 2 × 2 m`. Blender importiert dieselbe Datei ebenfalls als 2-m-Würfel.

### 1.3 Neue beziehungsweise geänderte Typen

- `Ofmt.Core.Models.UnitConversion`
  - `FbxMetersPerUnit`
  - `Scale(Vector3)`
  - `Scale(BoundingBox)`
- `Ofmt.Mesh.FbxUnitReader`
  - liest ASCII- und binäres FBX
  - liefert `Found`, `UnitScaleFactor`, `MetersPerUnit`, `Warning`
- `MeshInfo.MetersPerUnit` (Default `1.0`)
  - wird im JSON-Bericht ausgegeben
  - wird an den Viewport als Anzeige-Skalierung übergeben
- `AssimpMeshImporter`
  - normalisiert FBX-Bounds und setzt `MetersPerUnit`
  - ergänzt eine nachvollziehbare Warnung bei Normalisierung oder fehlenden Metadaten

Die Bounds-Anzeige in der UI verwendet jetzt `m` statt `units`.

---

## 2. FBX-Vorschau im bestehenden Viewport

Es wurde **keine zweite Render-Engine** angelegt. Der vorhandene Three.js-WebView2-Viewport wurde erweitert:

- lokaler `vendor/addons/loaders/FBXLoader.js` (Three.js r170)
- Abhängigkeiten `fflate.module.js`, `NURBSCurve.js`, `NURBSUtils.js`
- Import in `viewport.js`
- `loadFbx(payload)` mit demselben Lade-, Fehler- und Fortschrittspfad wie OBJ/GLB/glTF
- Anwendung von `payload.scale` vor Bounds-Berechnung und Kamera-Fit
- Materialzuordnung und Texturzähler über die vorhandenen Three.js-Materialien
- FBX in `MeshFormatExtensions.CanPreviewInPrototypeViewport`
- FBX in den gestagten Viewport-Dateien und im virtuellen Host

Geprüft mit `artifacts/phase21/fbx_preview/cube_textured.fbx` (Kopie des Blender-Test-FBX, Texturen `T_Cube_D.png` und `T_Cube_N.png` im selben Ordner):

| Prüfpunkt | Ergebnis |
|---|---|
| Mesh-Geometrie | 36 Viewport-Vertices, 12 Dreiecke |
| Materialzuordnung | 1 Material, sichtbare Diffuse-/Normal-Texturen |
| Texturen | 2 Texture-Maps im Viewport |
| Skalierung | Bounds `2 × 2 × 2 m` (nicht 200 m) |
| Rotation/Lage | Würfel steht aufrecht; Bounds und Grid passen |
| Bounding Box | `[-1, -1, -1]` bis `[1, 1, 1]` in Metern |

Screenshot: `artifacts/phase21/fbx_preview_ui.png`.  
Viewport-Messung: `artifacts/phase21/controls/cdp_result.json`.

Zusätzlich wurde das nicht-symmetrische `alpha_panel`-FBX durch Analyse, Blender-Export und Blender-Re-Import geführt. Die Quelle bleibt Y-up mit `2 × 2 × 0 m`; die Blender-Inspektion ist Z-up mit `2 × 0 × 2 m`. Der Lauf endet ohne `fbx.bounds_mismatch` mit `CompletedWithWarnings`; Beleg: `artifacts/phase21/axis_probe2/reports/pipeline-report.json`. Auch der Live-Viewport meldet für dasselbe FBX `2 × 2 × 0 m` (Y-up), nicht `2 × 0 × 2`; Beleg: `artifacts/phase21/controls/alpha_stats.json`.

**Einschränkung:** Der FBXLoader wird für statische Meshes und Materialien geprüft. Animationen, Skinning, Bones und Skeletal-Meshes sind nicht Teil dieses Prototyps. Texturen müssen im Quellordner des FBX liegen oder von dort erreichbar sein; der Viewport kopiert den Asset-Ordner, nicht beliebige absolute Texturpfade.

---

## 3. UI-Verifikation

### 3.1 Testprotokoll

| Prüfung | Methode | Ergebnis | Nachweis |
|---|---|---|---|
| `Browse model` | UI Automation Invoke | nativer Windows-`Open`-Picker wurde geöffnet; der Test beendet den `PickerHost`-Prozess danach | `artifacts/phase21/ui_import_result.json`, `tools/ui_import_test.ps1` |
| Modellvorschau | echter FBX-Import über `--asset`, danach UI | Würfel sichtbar, Texturen sichtbar | `artifacts/phase21/fbx_preview_ui.png` |
| Rotation | WebView2/CDP-Mausdrag auf Canvas | Modell dreht sich sichtbar | `artifacts/phase21/controls/cdp_rotated.png` |
| Zoom | WebView2/CDP-Mausrad | Modell wird sichtbar kleiner | `artifacts/phase21/controls/cdp_zoomed.png` |
| Wireframe | Raw-UI-Automation Toggle | `Off → On`; Drahtgitter sichtbar | `uia_wireframe_on.png`, `toggle_states.json` |
| Bounds | Raw-UI-Automation Toggle | `On → Off`; Box verschwindet | `uia_bounds_grid_off.png` |
| Grid | Raw-UI-Automation Toggle | `On → Off`; Grid verschwindet | `uia_bounds_grid_off.png` |
| Spin | Raw-UI-Automation Toggle | `Off → On`; Modell dreht weiter | `uia_spin_on.png` |
| Reset | Raw-UI-Automation Invoke | Kamera und Bounds/Grid wieder initial | `uia_reset_final.png` |
| Export-Button | Raw-UI-Automation Invoke | echter Blender-Lauf, FBX erzeugt | `artifacts/phase21/ui_export_final2.json` |
| Fortschritt | Screenshot während Export | Status `RUN`, Fortschrittsbalken, „Running FBX export“ | `artifacts/phase21/cancel/progress.png` |
| Fehlerausgabe | defekte OBJ ohne Faces | Pipeline `FAIL`, Diagnose „The OBJ file has no faces.“ | `artifacts/phase21/broken_ui.png` |
| Abbruch | Export starten, `Cancel job` per UIA | Bericht `canceled`; UI `WARN`/`Pipeline canceled` | `artifacts/phase21/cancel/canceled.png` |

Die Werkzeugleiste liegt als WinUI-Overlay über WebView2. Sie ist in der normalen UI-Automation-Control-View nicht sichtbar, aber über die **RawView** mit den AutomationIds `WireframeToggle`, `BoundsToggle`, `GridToggle` und `RotateToggle` erreichbar. Der Test verwendet diese Raw-UI-Automation, nicht Mauskoordinaten.

### 3.2 Exportnachweis

Der echte `EXPORT FBX`-Button wurde mit dem FBX-Testwürfel ausgelöst:

```text
Status: completedWithWarnings
FBX: vorhanden
Blender: Import FBX, Export FBX, Re-Import erfolgreich
Dreiecke: 12
Quelle: FBX (nicht OBJ)
```

Ergebnisdatei: `artifacts/phase21/ui_export_final2.json`.  
Die Warnungen sind erwartbar: UE 4.23 blockiert und der Vertex-Split `36 → 24` durch UV-/Normal-Seams.

### 3.3 Abbruch

Der echte Button `Cancel job` wurde während eines laufenden Blender-Exports ausgelöst.

- Der Prozess-Runner beendet den Prozessbaum.
- `BlenderService` wirft bei `Canceled` jetzt `OperationCanceledException`.
- `PrototypePipeline` setzt `PipelineStatus.Canceled`.
- `MainViewModel.ApplyReport` zeigt `WARN` statt `FAIL`, „Export canceled“ und „Pipeline canceled“.

Der zugehörige Bericht endet mit `"status": "canceled"` und `pipeline.canceled`; Beleg: letzter Lauf `20261212_172854_cube_textured_8bc11d/reports/pipeline-report.json`.

### 3.4 Nicht vollständig abgeschlossen

- Die Dateiauswahl im nativen Picker wurde geöffnet, aber nicht bis zur Dateiauswahl automatisiert. Der Importpfad selbst ist über `--asset` und den bestehenden Smoke-Test verifiziert. Offener Punkt für Phase 3: Picker-Automation oder ein expliziter Testhook.
- Hintergrundauswahl (`Studio`, `Graphite`, `Blue`) wurde nicht separat per Screenshot geprüft; die zugrunde liegende Viewport-Funktion ist vorhanden und unverändert.
- Es wurden keine Mauskoordinaten auf dem Benutzerdesktop verwendet, weil ein anderes Fenster den Vordergrund besaß. Die Viewport-Eingabe lief über den lokalen WebView2-Debug-Port; das ist eine echte Eingabe in die laufende WebView2-Seite, aber keine physische Desktop-Maus.

---

## 4. Behobene Fehler und Änderungen

### 4.1 Einheiten

- `FbxUnitReader` neu; ASCII- und Binärparser; `OriginalUnitScaleFactor` wird nicht mit dem aktuellen Dateifaktor verwechselt.
- `UnitConversion` neu; eine dokumentierte Meter-Regel.
- `AssimpMeshImporter` normalisiert FBX-Bounds und setzt `MetersPerUnit`.
- `MeshInfo.MetersPerUnit` in Bericht und Viewport-Payload.
- Bounds-Anzeige in Metern.

### 4.2 FBX-Vorschau

- lokaler FBXLoader und Abhängigkeiten.
- FBX-Endung im Viewport-Host und in der Vorschau-Erkennung.
- `loadFbx` und Anzeige-Skalierung.
- Texturzähler korrigiert: zählt Map-Objekte per UUID statt nur bereits geladene `image.src`.

### 4.3 Export und Abbruch

- `export_fbx.py` erkennt die Quellendung und importiert OBJ oder FBX; andere Formate werden klar abgelehnt. Der ungetestete glTF-Exportzweig wurde entfernt.
- `BlenderService` propagiert echten Abbruch als `OperationCanceledException`.
- `PrototypePipeline` liefert `Canceled`; UI zeigt Warnung statt Fehler.
- Eine abgebrochene Analyse ruft die UE-Probe nicht mehr mit einem abgebrochenen Token auf; der Abbruch wird als Ergebnis zurückgegeben.
- Geometrievergleich konvertiert die Y-up-Quelle (auch FBX) für den Z-up-Blender-Re-Import.

### 4.4 UI/Timing

Es wurde kein neuer Null-Reference-Fehler reproduziert. Die vorhandenen Guards bleiben aktiv:

- Toggle-Ereignisse werden über `_viewportReady` abgefangen.
- WebView2-Nachrichten werden über `TaskCompletionSource` und `ViewportProtocol` verarbeitet.
- Fehler aus dem Viewport werden als Meldung angezeigt und nicht als unbehandelte Ausnahme weitergereicht.
- Der Export-Button ist während eines Laufs deaktiviert; `Cancel job` wird aktiviert.

Der einzige Timeout im vorhandenen Log (`16:45:04`, vor den Phase-2.1-Läufen) ist ein alter WebView2-Initialisierungsfehler. Die neuen Läufe ab `17:19` zeigen keine weitere Exception, nur `Viewport message: ready` und `loaded`.

---

## 5. Regressionstests

### 5.1 Bestehende Tests

Die bisherigen 21 Tests bleiben bestehen. Phase 2.1 ergänzt 14 Tests; Gesamtstand:

```text
Passed: 35, Failed: 0, Skipped: 0
Dauer: 756 ms
```

### 5.2 Neue Tests

| Testdatei | Abdeckung |
|---|---|
| `UnitConversionTests` | FBX-Faktor 1/100/2.54, Bounds-Skalierung, echter FBX-Faktor, ASCII-FBX |
| `ViewportProtocolTests` | `loaded` mit Bounds, `error`, fehlender Typ |
| `PipelineExportTests` | Exportfehler → `Failed`, Abbruch → `Canceled` |
| `PipelineAnalysisTests` | Abbruch der Analyse liefert `pipeline.canceled` und keinen UE-Probe-Absturz |
| `AssimpFbxImportTests` | echter Blender-FBX: 36/12/1, Bounds ±1 m, `MetersPerUnit = 0.01`; Alpha-Panel bleibt Y-up (2 × 2 × 0) |

Bestehende Tests für OBJ-Parser, Bounding Boxes, Texturzählung, Berichte und Prozesse laufen weiter.

### 5.3 Builds

| Build | Ergebnis |
|---|---|
| `dotnet build OFMT.slnx -c Release -p:Platform=x64` | 0 Warnungen, 0 Fehler, 2,91 s |
| separater x64-App-Build | 0 Warnungen, 0 Fehler |
| Tests | 35/35 bestanden |
| UI-Smoke-Test (OBJ) | `passed_with_blocked_ue423` |

Der frühere App-Build schlug einmal fehl, weil ein laufender `Ofmt.App`-Prozess die DLL sperrte. Nach dem Beenden des Prozesses war der Build sauber. Das ist ein Testablaufproblem, kein Codefehler.

---

## 6. Bekannte Einschränkungen

1. **UE 4.23 ist nicht installiert.** Es gibt weiterhin keinen echten Engine-Import. Siehe `docs/UE423_IMPORT.md`.
2. **Picker-Auswahl nicht automatisiert.** Der Button öffnet den Picker; die vollständige Dateiauswahl wurde nicht per UIA abgeschlossen.
3. **FBX-Vorschau ist statisch.** Keine Animation, kein Skinning, keine Bones.
4. **FBX-Texturen** werden über den gestagten Quellordner aufgelöst; absolute Pfade außerhalb des Ordners sind nicht Teil des Tests.
5. **Blender bleibt externe Abhängigkeit.** Ohne Blender ist kein FBX-Export möglich.
6. **FBX ohne `UnitScaleFactor`** wird als Meter behandelt und warnt; das ist eine bewusste, dokumentierte Annahme.
7. **Keine Engine-/UAsset-Prüfung.** Der Prototyp erzeugt und verifiziert FBX, aber keine UE-Assets.
8. **Keine Animation/Skeletal-Mesh-Unterstützung.**
9. **Keine abschließende Speicher-/Performance-Messung.**

---

## 7. UE-4.23-Status

Erneut geprüft am 12.12.2026:

- Standardpfade für UE 4.23: nicht vorhanden
- `OFMT_UE423`: leer
- Epic-Registry: nur Fortnite-Build
- `C:\Program Files\Epic Games`: nur `Fortnite` und `rocketleague`
- keine UE-4.23-Editor-Executable gefunden

Ergebnis: **blockiert**. Es wurde kein Import ausgeführt oder simuliert.  
Reproduzierbare Anleitung und erwartete Prüfwerte: `docs/UE423_IMPORT.md`.  
Rohbeleg: `artifacts/phase21/ue423_probe.txt`.

---

## 8. Empfehlung für Phase 3

1. **Echte UE-4.23-Umgebung bereitstellen** und die vier FBX-Dateien nach `docs/UE423_IMPORT.md` importieren. Ergebnis mit Static-Mesh-Bounds, Materialien, Texturen und Screenshot dokumentieren.
2. **Import-Picker automatisierbar machen** (Testhook oder UI-Automation-ID), damit der vollständige Importweg ohne manuellen Eingriff reproduzierbar ist.
3. **Texturlade-Fehler sichtbar machen**: fehlende FBX-Texturen sollen den Viewport-Status und die Diagnose erreichen, nicht nur still im Browser scheitern.
4. **Asset-Registry und Paketierung** erst nach stabilem UE-Import beginnen; Phase 2.1 ist keine Erweiterungsphase.
5. **Animation/Skinning** nur als separater, klar abgegrenzter Phase-3-Schritt.
6. **Picker-, Hintergrund- und Dateifehlerfälle** in die UI-Regression aufnehmen.
7. Die Einheitenregel bei jedem neuen Importer (z. B. PSK/GLTF) wiederverwenden und mit Bounds-Tests absichern.

---

## Anhang: Nachweise

| Nachweis | Pfad |
|---|---|
| FBX-Vorschau-Screenshot | `artifacts/phase21/fbx_preview_ui.png` |
| Export-Ergebnis | `artifacts/phase21/ui_export_final2.json` |
| Fortschritt | `artifacts/phase21/cancel/progress.png` |
| Abbruch | `artifacts/phase21/cancel/canceled.png` |
| Fehlerausgabe | `artifacts/phase21/broken_ui.png` |
| Toolbar-Zustände | `artifacts/phase21/controls/toggle_states.json` |
| Orbit/Zoom | `artifacts/phase21/controls/cdp_result.json` |
| UE-4.23-Probe | `artifacts/phase21/ue423_probe.txt` |
| Nicht-symmetrischer Achsentest | `artifacts/phase21/axis_probe2/reports/pipeline-report.json` |
| Alpha-Viewport-Bounds | `artifacts/phase21/controls/alpha_stats.json` |
| UI-Smoke-Test | `artifacts/phase21/smoke_final.json` |
| Import-Button/Picker | `artifacts/phase21/ui_import_result.json` |
| Build-/Test-Logs | `artifacts/phase21/build_final.log`, `artifacts/phase21/tests_final.log` |

Die Testskripte liegen unter `tools/ui_import_test.ps1`, `tools/ui_export_test.ps1`, `tools/ui_viewport_toggles.ps1`, `tools/ui_cancel_test.ps1`, `tools/viewport_cdp_test.mjs` und `tools/viewport_stats.mjs`. Sie verändern keine Projektdateien und sind nicht Teil der Anwendung.
