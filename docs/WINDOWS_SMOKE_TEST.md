# Windows-Schnelltest (`scripts\windows-smoke`)

**Stand:** 16.12.2026  
**Zweck:** Auf dem Windows-PC in einem Lauf prüfen, ob die Lösung baut, die CLI startet, die engine-unabhängigen Selbsttests bestehen und die wichtigsten Pfade stimmen. Danach steht eine kurze Klick-Anleitung für die App.

Der Test braucht **kein Unreal Engine, kein Fortnite und keine Admin-Rechte**. Unreal/Fortnite werden nur für den optionalen Cook-Trockenlauf berührt; fehlt die Konfiguration, ist das eine Warnung, kein Fehler.

---

## 1. Ausführen

Im Repository-Ordner (dort, wo `OnyxStudio.slnx` liegt):

```powershell
# Variante 1: Doppelklick im Explorer oder in einer PowerShell/cmd:
scripts\windows-smoke.cmd

# Variante 2: direkt mit Windows PowerShell:
powershell -NoProfile -ExecutionPolicy Bypass -File scripts\windows-smoke.ps1

# Variante 3: mit Optionen:
powershell -NoProfile -ExecutionPolicy Bypass -File scripts\windows-smoke.ps1 -Configuration Release
powershell -NoProfile -ExecutionPolicy Bypass -File scripts\windows-smoke.ps1 -SkipBuild
powershell -NoProfile -ExecutionPolicy Bypass -File scripts\windows-smoke.ps1 -KeepArtifacts -ReportDirectory artifacts\windows-smoke
```

Voraussetzungen: **.NET 10 SDK** (`dotnet --version` zeigt `10.x`), Windows 10/11 x64. Für die App zusätzlich die WebView2 Runtime (auf Windows 10/11 meist vorhanden).

### Optionen

| Option | Bedeutung |
|---|---|
| `-Configuration Release` | Build-Konfiguration (Standard `Release`). |
| `-SkipBuild` | Kein `dotnet build`; nur vorhandene Build-Ausgaben prüfen. |
| `-ReportDirectory <ordner>` | Ziel für Bericht und Logs (Standard `artifacts\windows-smoke`). |
| `-KeepArtifacts` | Temporäre Selbsttest-Dateien behalten (`selftest --keep`). |

### Ablauf des Skripts

1. **Pflichtdateien und `dotnet`:** prüft `OnyxStudio.slnx`, `OnyxStudio.App.csproj`, `OnyxStudio.Cli.csproj` und die .NET-Version (10.x erwartet, sonst Warnung/Fehler mit Download-Hinweis).
2. **Build:** `dotnet build OnyxStudio.slnx -c Release -p:EnableWindowsTargeting=true`; vollständiges Log in `build.log`. Fehler → Abbruch mit Verweis auf Log und `docs\TROUBLESHOOTING.md`.
3. **Build-Ausgaben:** sucht `OnyxStudio.Cli.dll` und `OnyxStudio.App.exe` unter `src\...\bin\<Configuration>`.
4. **Settings-Datei:** liest `%LOCALAPPDATA%\OnyxStudio\settings.json` (falls vorhanden), meldet gesetzte Pfade und die Zahl der Map-Struct-Type-Overrides; fehlt sie, gibt es einen Hinweis (Warnung) auf `SETTINGS → PATHS & TOOLS`.
5. **CLI-Start:** `OnyxStudio.Cli.dll --help`.
6. **CLI-Selbsttest:** `OnyxStudio.Cli.dll selftest --json <report>\selftest.json` – 16 engine-unabhängige Checks (Engine-Versionen, Settings/Overrides, DataTable-Anlage, Undo/Redo, Replace all references, Clipboard, neue Property-Typen, Save/Read-back, Cross-Asset-Paste, `.usmap`-Patch, In-place-Backup, freundliche Fehlermeldungen, CSV/JSON-Export+Validierung, DataTable-Massenänderungen/Import, Asset-Diff, Batch-Replace, `.usmap`-Vergleich/-Prüfung, Guard-Ablehnung abgeschnittener Dateien).
7. **Werkzeugerkennung:** `items tools` (Warnung, wenn die CLI mit Fehler endet).
8. **Cook-Trockenlauf:** `items cook --dry-run` – zeigt die Unreal-Kommandozeile, startet aber kein Unreal. Fehlt Unreal/.uproject, ist das eine Warnung mit Hinweis auf die Pfadeinstellungen.
9. **Bericht:** schreibt `report.txt` und `smoke-report.json` in den Reportordner.

### Exit-Codes

| Code | Bedeutung |
|---|---|
| `0` | Kein Fehler (möglicherweise Warnungen, z. B. Settings/Pfade noch nicht gesetzt). |
| `1` | Mindestens ein Fehler (Build, CLI-Start, Selbsttest). Logs und `report.txt` lesen. |

Unter Windows PowerShell 5.1 ist der Bericht ASCII/UTF-8 geschrieben; die Logs liegen im selben Ordner (`build.log`, `selftest.log`, `selftest.json`, `tools.log`, `cook-dry-run.log`, `cli-help.log`).

---

## 2. Was danach in der App zu klicken ist

Starte die App (z. B. `src\OnyxStudio.App\bin\Release\net10.0-windows10.0.19041.0\win-x64\OnyxStudio.App.exe` oder `dotnet run --project src\OnyxStudio.App\OnyxStudio.App.csproj -c Release`).

### A. Settings prüfen

1. Oben rechts **SETTINGS** öffnen.
2. **PATHS & TOOLS:** Pfade kontrollieren (UNREAL EDITOR, UNREAL PROJECT, PAKS FOLDER, Export-/Workspace-Ordner, optional UASSETGUI/FModel/Blender/retoc/repak, MAPPINGS). Mit **BROWSE…** prüfen, ob „File found“/„Folder found“ erscheint. Dann **SAVE SETTINGS**.
3. Im Bereich **UASSET WORKBENCH**:
   - **EXPAND TREE WHEN AN ASSET OPENS:** `Default` (empfohlen), `All` oder `Collapsed` wählen.
   - **Remember expand/collapse per asset (this session):** an lassen, wenn die App das Auf-/Zuklappen pro Asset merken soll.
   - **Hide read-only rows in the property tree:** aus lassen für den ersten Blick, danach testweise einschalten.
   - **SAVE SETTINGS** drücken und die App einmal neu starten, um zu prüfen, dass die Optionen erhalten bleiben.

### B. UAsset Workbench – Basistest

1. Topbar **UASSET** wählen.
2. **OPEN ASSET** → eine `.uasset` (oder das `.uasset` eines Split-Paars) wählen, z. B. ein Fixture aus `assets/` bzw. deinen FModel-Export. Engine-Version `UE 4.26` prüfen; bei unversionierten Assets unter `.USMAP MAPPINGS` die `.usmap` wählen.
3. Im Baum eine Zeile aufklappen, ein Feld mit Zahlenwert auswählen, Wert ändern, **APPLY VALUE**.
4. **UNDO (Ctrl+Z)** und **REDO (Ctrl+Y)** klicken – der alte/neue Wert muss zurückkommen.
5. Filtertext in das Suchfeld tippen (z. B. `Dmg`); Trefferzweige müssen sich öffnen, Filter leeren.
6. **HIDE READ-ONLY** in der Toolbar an/aus klicken; nur-lesbare Zeilen (z. B. Format-Text) verschwinden bzw. erscheinen wieder.
7. **SAVE COPY AS .UASSET** → neue Datei speichern; die Quelle bleibt unverändert. Die Kopie mit **OPEN ASSET** erneut öffnen und den Wert prüfen.

### C. UAsset Workbench – neue Funktionen

1. **CONTAINER-Tab:** in der Tab-Leiste **CONTAINER** anklicken; Package-Kopf, NameMap (`#0 …`), Imports (`-#1 …`), Exports (`+0 …`) und ggf. Soft Object Paths prüfen. Zurück zu **PROPERTIES**.
2. **Map-Struct-Type-Overrides:** links **EDIT MAP TYPE OVERRIDES…** öffnen, z. B. `Tracks=MovieSceneTrackIdentifier:MovieSceneTrackIdentifier` eintragen, speichern. Danach in **SETTINGS → UASSET WORKBENCH** bzw. `settings.json` prüfen, dass der Eintrag gespeichert ist (links zeigt die Zusammenfassung „Map overrides: …“). Für den Test ohne Map-Property genügt das Speichern und Wiederöffnen des Dialogs.
3. **Replace all references:** links **REPLACE REFERENCES…** öffnen, einen Namen aus dem Asset (z. B. einen Row- oder Feldnamen) und einen neuen Namen eingeben, bestätigen. Die Meldung nennt die Zahl der ersetzten Stellen; mit **UNDO** lässt sich das zurücknehmen. Mit **SAVE COPY AS .UASSET** speichern und die Kopie neu öffnen.
4. **Zwischenablage zwischen Assets:** ein Asset mit DataTable öffnen, eine Zeile oder ein Feld auswählen, **COPY ENTRY** klicken. Zweites Asset öffnen, eine Zeile bzw. ein Struct als Ziel auswählen, **PASTE ENTRY** klicken. Danach **SAVE COPY AS .UASSET** und die Kopie prüfen.
5. **`.usmap` patchen:** **PATCH .USMAP…** öffnen, eine `.usmap` wählen, Ziel-Engine (z. B. `4.26`), Ausgabekopie wählen (oder In-place mit Bestätigung; Sicherung `.bak` wird angelegt), patchen. Danach mit `asset usmap-info <datei>` bzw. erneutem Öffnen prüfen, dass die Version passt.

### D. UAsset Workbench – Runde-8-Funktionen

1. **DataTable CSV/JSON:** DataTable-Export wählen, **DATA TABLE TOOLS → EXPORT CSV** wählen; die Datei öffnen und einen Wert ändern. **IMPORT CSV** wählen, die Datei importieren; danach Wert im Baum prüfen, **UNDO** testen und **SAVE COPY AS .UASSET**.
2. **Validierung:** **VALIDATE DATATABLE** klicken; die Zusammenfassung muss ohne Fehler erscheinen. Optional eine CSV mit doppeltem RowName oder Text in einer Float-Spalte importieren und prüfen, dass eine klare Meldung erscheint und nichts verändert wurde.
3. **Spalten/Zeilen:** **RENAME COLUMN**, **DELETE COLUMN**, **RENAME ROW** und **DUPLICATE ROW** je einmal mit gültigen Namen testen; jede Änderung muss mit **UNDO** zurücknehmbar sein.
4. **Diff:** **DIFF**-Tab öffnen, **COMPARE WITH…** wählen und eine zweite `.uasset`/`.uexp` wählen. Filter tippen und **Only changed** an/aus klicken; **CLEAR** muss die Liste leeren.
5. **Batch-Replace:** **BATCH REPLACE REFERENCES IN FOLDER…** mit einem Quellordner (Fixture-Kopien), getrenntem Zielordner und einem vorhandenen/neuen Namen testen; Ergebnisdialog und geschriebene Dateien prüfen.
6. **`.usmap`-Werkzeuge:** **COMPARE .USMAP…** mit zwei Mappings (oder zweimal derselben Datei: keine Unterschiede) testen; **CHECK .USMAP AGAINST ASSET** mit passenden und unpassenden Mappings prüfen (klare Meldung, kein Absturz).
7. **Robustheit:** Eine abgeschnittene Kopie einer `.uasset` öffnen; **OPEN ASSET** muss eine klare Meldung zeigen (Datei zu klein/Header unplausibel) und darf nicht abstürzen.

### E2. Raw Assets / Cooking, Editor, Einsetzen und retoc

1. Tab **RAW ASSETS / COOKING** öffnen; die Topbar zeigt genau zwei Haupttabs (**Item Modding**, **Raw Assets / Cooking**), Item Studio zeigt darunter die Unternavigation Library/Item Studio/UAsset.
2. **RAW ASSETS FOLDER** auf einen Ordner mit einer PNG, einer WAV und einer OBJ/FBX setzen, **LOAD FOLDER** drücken.
3. Textur wählen: Vorschau muss erscheinen; Breite/Höhe/Kompression/Filter/Mip ändern, **SAVE RAW ASSET** → Datei und `.onyxraw.json` im Ordner prüfen. Eine JPG- und eine TGA-Datei öffnen und ohne Formatwechsel speichern: Endung und Sidecar-Format müssen erhalten bleiben. Sound wählen: Wellenform/Dauer sichtbar, **PLAY/STOP** testen, Looping und Ladeverhalten setzen, speichern. Mesh wählen: OBJ-Statistik prüfen, Import-Scale/Kollision setzen, speichern.
4. Pfade zu Unreal Editor, `.uproject` und ggf. Blender eintragen und **SAVE PATHS** drücken. **COOK RAW ASSETS** starten: Schritte müssen nacheinander auf RUNNING/SUCCEEDED wechseln, Logzeilen erscheinen, unten links ein Eintrag unter **COOKED RAW LIBRARY**; einmal mit **CANCEL** abbrechen und prüfen, dass der Schritt CANCELED zeigt.
5. **ADD TO ITEM MOD** drücken: Die App muss zu Item Studio wechseln und unter **COOKED RAW ASSETS (MERGE INTO THIS ITEM MOD)** das Asset mit klarer Statusmeldung listen. Ein Item bauen: Staging enthält `FortniteGame/Content/OnyxCooked/...`; `manifest.json` enthält `insertedRawAssets`; das `.pak` lässt sich mit `items pak-list` prüfen.
6. **RETOC ENGINE** im Raw-Tab: einen Ordner mit `FortniteGame/Content/...` als Input, Ausgabeordner wählen, **PACK** (Classic) → `.pak` entsteht; **UNPACK** auf diese `.pak` → Dateien stimmen überein. **TO ZEN** mit leerem Ausgabefeld muss den Pfad `<Staging>/RetocOut/<Name>.utoc` verwenden (ohne retoc klare Fehlermeldung). Mit installiertem `retoc.exe`: TO ZEN/TO LEGACY/PACK IoStore gegen ein Testprojekt prüfen und danach den temporären `_legacy_tmp`-Ordner kontrollieren (darf nicht übrig bleiben). Ohne `retoc.exe`: IoStore-PACK/TO ZEN muss die klare Meldung mit Download-Link zeigen; Classic-PACK/UNPACK muss weiter funktionieren.

### E. Optional: Item Studio und Cook

1. **ITEM STUDIO** öffnen, **SCAN FOLDER** auf einen Fixture- oder Exportordner, ein Item auswählen, eine Eigenschaft ändern, **ADD CHANGE**, Compare prüfen.
2. **BUILD PACKAGE** (ohne Deploy) bauen und die Verifikation im Ergebnis prüfen.
3. Erst wenn Unreal 4.26 und dein `.uproject` in den Settings stehen: in der CLI `items cook --dry-run` erneut laufen lassen (dann muss die Kommandozeile erscheinen) und in der App **COOK ASSETS** testen. Deploy erst in einen lokalen 14.60-Testbuild.

Wenn ein Schritt eine Fehlermeldung zeigt: `docs\TROUBLESHOOTING.md` und den Text der Meldung lesen; dort stehen Ursache und nächster Schritt.

---

## 3. Grenzen

- Das Skript selbst wurde in der Linux-Entwicklungsumgebung nur per Quell-/Syntaxprüfung und Test-Asserts geprüft, **nicht** unter echtem Windows-PowerShell ausgeführt.
- Der Cook-Trockenlauf braucht keinen Unreal-Start; das echte Kochen und das Laden im 14.60-Client sind weiter ungetestet.
- `selftest` nutzt synthetische Fixtures und minimale/synthetische `.usmap`-Dateien, keine echten 14.60-Assets.
- Die neuen Dialoge, der DIFF-Tab, die DataTable-Tools-Karte und die `.usmap`-Dialoge sind in der Linux-Umgebung nur per App-Stub-Kompilierung, XAML-Strukturprüfung und Vorschau-Mockup geprüft – nicht in der echten WinUI-App.
