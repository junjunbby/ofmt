# UE 4.23 – Importnachweis und Blocker

> **Hinweis (Repo-Hygiene):** `artifacts/` ist ein lokaler Arbeits- und Nachweisordner und wird nicht im Git-Repository geführt (siehe `.gitignore`). Die genannten Dateien entstehen bei den beschriebenen Läufen lokal neu; die zwei für Tests benötigten FBX-Fixtures liegen unter `assets/test/fbx/`.

**Stand:** 12.12.2026, erneut geprüft in Phase 2.1  
**Status:** blockiert; kein Engine-Import ausgeführt.  
**Gültig für:** OFMT Phase 2/2.1, Testprojekt `OfmtUE423Test`.

---

## 1. Ergebnis

Auf dem aktuellen Rechner ist **keine UE-4.23-Installation** vorhanden. Der Prototyp hat den Engine-Import deshalb nicht ausgeführt und nicht simuliert.

Der Pipeline-Status bleibt:

```text
CompletedWithWarnings
ue423.blocked: UE 4.23 is not installed in the checked locations.
The FBX was not imported into an engine.
```

Das ist ausdrücklich **kein** Nachweis, dass der FBX-Import in UE 4.23 funktioniert.

---

## 2. Nachweis des Hindernisses

Geprüft wurden:

- `C:\Program Files\Epic Games\UE_4.23`
- `C:\Program Files (x86)\Epic Games\UE_4.23`
- `C:\Program Files\Epic Games\UE_4.23.0`
- `C:\Program Files\Epic Games\UE_4.23.1`
- `D:\Epic Games\UE_4.23`
- `D:\Program Files\Epic Games\UE_4.23`
- die Umgebungsvariable `OFMT_UE423`
- die Epic-Registry `HKLM\Software\EpicGames\Unreal Engine\4.23` und `HKCU\Software\Epic Games\Unreal Engine\Builds`

Ergebnis: keine dieser Quellen liefert einen UE-4.23-Editor (`Engine\Binaries\Win64\UE4Editor.exe`, `UnrealEditor.exe` oder `UE4Editor-Cmd.exe`).

Vorhanden sind auf dem Rechner andere Epic-Produkte, unter anderem Fortnite und Rocket League. Diese sind **kein Ersatz**:

- Fortnite ist ein geschützter Client und für dieses Projekt ausgeschlossen.
- Ein modifiziertes `FnGameProj` ist nicht dasselbe wie eine Standard-UE-4.23-Installation.
- Der Auftrag verlangt einen Import in ein eigenes, normales UE-4.23-Testprojekt.
- Der Fortnite-Client wurde nicht geöffnet, verändert oder analysiert.

Der frische Probe-Lauf liegt in `artifacts/phase2/probe.json`; der erneute Phase-2.1-Befund ist in `artifacts/phase21/ue423_probe.txt` festgehalten. In der Registry ist nur der Fortnite-Build eingetragen; unter `C:\Program Files\Epic Games` liegen nur `Fortnite` und `rocketleague`. Beides wird nicht als UE-4.23-Testumgebung verwendet.

---

## 3. Voraussetzungen für den echten Test

1. Eine lizenzierte **Unreal Engine 4.23**-Installation (Epic-Konto und passende Lizenz vorausgesetzt).
2. Ein leeres C++- oder Blueprint-Projekt, zum Beispiel `OfmtUE423Test`.
3. Die vier FBX-Dateien aus `artifacts/phase2/runs/*/mesh/`.
4. Die zugehörigen PNGs aus `artifacts/phase2/runs/*/textures/`.
5. Ein Screenshot oder Log des Importergebnisses.
6. Keine Verwendung von Fortnite-Inhalten oder `FnGameProj`.

Empfohlene Engine-Version: eine konkrete 4.23-Patchversion festlegen und im Bericht nennen. Die Versionsnummer darf nicht nur „4.23“ heißen, weil Patchstände abweichen können.

---

## 4. Importverfahren

### 4.1 Projekt anlegen

1. UE 4.23 starten.
2. Neues Projekt `OfmtUE423Test` anlegen.
3. Kein Fortnite-Template und kein `FnGameProj` verwenden.
4. Projekt einmal öffnen und speichern.

### 4.2 FBX importieren

Für jedes Modell:

1. Im Content Browser einen Ordner `OfmtTest/<Modell>` anlegen.
2. `Import` wählen und die FBX-Datei importieren.
3. Im FBX-Importdialog prüfen:
   - `Import Mesh`
   - `Import Materials`
   - `Combine Meshes` zunächst **aus**, damit Material-Slots getrennt bleiben.
   - `Generate Lightmap UVs` zunächst **aus**, um keine zusätzlichen UV-Kanäle zu erzeugen.
   - `Transform Vertex to Absolute` und Achsen nach Sicht prüfen.
4. Import bestätigen.
5. Ergebnis doppelklicken und Static Mesh öffnen.

### 4.3 Erwartete Werte

| Modell | Dreiecke | Materialien | Erwartete Bounds |
|---|---:|---:|---|
| `cube_textured` | 12 | 1 | 2 × 2 × 2 m → in UE 200 × 200 × 200 UU |
| `multi_material` | 24 | 2 | 3,5 × 1 × 1 m → 350 × 100 × 100 UU |
| `alpha_panel` | 2 | 1 | 2 × 2 × 0 m → 200 × 200 × 0 UU |
| `complex_sphere` | 2.944 | 3 | 3 × 3 × 3 m → 300 × 300 × 300 UU |

Die UE-Einheit ist Zentimeter. Ob der Blender-FBX-Export diese Erwartung tatsächlich erfüllt, ist **ungeprüft**. Phase 2.1 liest den FBX-`UnitScaleFactor` und normalisiert die OFMT-Bounds auf Meter; der Blender-Re-Import des aus dem Test-FBX erzeugten FBX bestätigt 2 m. Der UE-Import bleibt trotzdem eine separate, offene Prüfung.

### 4.4 Texturen

Die PNGs liegen separat vor. Der aktuelle Blender-Exporter bettet sie nicht in das FBX ein.

1. PNGs in denselben UE-Ordner importieren.
2. Im importierten Material prüfen, ob Diffuse/Normal/Opacity automatisch zugeordnet wurden.
3. Falls nicht: Texturen manuell zuweisen und den Zustand dokumentieren.
4. Besonders prüfen:
   - `T_Alpha_D.png`: Transparenz und Alpha-Maske.
   - `T_Cube_N.png`: Normalmap-Farbraum (Non-Color).
   - `T_Cube_D.png`: sRGB.

### 4.5 Ergebnis prüfen

Für jedes Modell dokumentieren:

- Import erfolgreich: ja/nein.
- Static-Mesh-Dreiecke.
- Materialanzahl.
- Texturzuordnung.
- Bounding Box / Maßstab.
- Auffälligkeiten (verschobene Achsen, falsche Skalierung, fehlende Materialien).
- Screenshot des Static Mesh und des Material-Editors.

### 4.6 Bericht aktualisieren

Erst wenn alle vier Modelle geprüft sind:

1. Ergebnis in `docs/PHASE2_VERTICAL_PROTOTYPE.md` unter „UE-4.23-Kompatibilität“ ergänzen.
2. Den Pipeline-Status nicht künstlich auf `Success` setzen; die Engine-Prüfung bleibt ein separater Nachweis.
3. Fehlgeschlagene Modelle klar benennen.
4. Keine Screenshots oder Logs erfinden.

---

## 5. Bekannte Risiken

| Risiko | Auswirkung | Prüfung |
|---|---|---|
| FBX-Einheiten | UE importiert 100× zu groß/klein | Bounds im Static Mesh messen |
| Y-up/Z-up | Modell liegt auf der falschen Achse | Ansicht und Bounds prüfen |
| Materialnamen | UE legt andere Material-Slots an | Materialanzahl und Namen vergleichen |
| Texturpfade | Texturen fehlen im Material | PNGs separat importieren und zuweisen |
| FBX-Version | UE 4.23 akzeptiert den Blender-FBX-Standard nicht | Importdialog und Log prüfen |
| Re-Import | Blender und UE zählen Vertices unterschiedlich | nur Dreiecke und Bounds als harte Kriterien verwenden |

---

## 6. Was der Prototyp bereits leistet

- Er erkennt das Fehlen von UE 4.23 und schreibt eine Warnung.
- Er setzt den Status nicht auf „erfolgreich“.
- Er prüft ausschließlich UE-4.23-Pfade und schließt Fortnite-Pfade aus.
- Er erzeugt die FBX-Dateien und die zugehörigen Berichte.
- Er verifiziert die FBX-Dateien unabhängig mit Blender.

## 7. Was der Prototyp nicht leistet

- Kein Start von UE 4.23.
- Kein automatisierter Editor-Import.
- Keine UAsset-Prüfung.
- Keine Aussage über UE-Materialien oder Texturzuordnung.
- Keine Aussage über FnGameProj-Kompatibilität.

---

## 8. Freigabekriterium

Der UE-4.23-Test gilt erst als bestanden, wenn:

- eine echte UE-4.23-Installation verwendet wurde,
- alle vier FBX importiert wurden,
- Dreiecke und Materialien den Erwartungen entsprechen oder Abweichungen erklärt sind,
- der Maßstab dokumentiert ist,
- und ein nachvollziehbarer Screenshot/Log vorliegt.

Bis dahin bleibt der Status **blockiert**.
