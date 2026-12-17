# Windows-Test-Checkliste (Punkte 1, 3, 4, 5)

**Stand:** 17.12.2026  
**Zweck:** Die PC-abhängigen Punkte auf JunJuns Windows-Rechner strukturiert abhaken. Das
Skript prüft die mechanischen Schritte; die manuellen Haken brauchen echte WinUI-App, echte
Werkzeuge (Blender, Unreal 4.26, retoc/repak) und echte 14.60-Assets.

## 1. Automatisch: Skript ausführen

Im Repo-Ordner (dort, wo `OFMT.slnx` liegt):

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File scripts\windows-test-checklist.ps1
```

Das Skript braucht **.NET 10 SDK** und läuft ohne Unreal, Fortnite und Admin-Rechte.

| Schritt | Prüft | Log |
|---|---|---|
| Host / .NET | Windows, PowerShell, `dotnet --version` (10.x) | Konsole |
| Build | `dotnet build OFMT.slnx -c Release -p:EnableWindowsTargeting=true` inkl. WinUI-App | `build.log` |
| Tests | `dotnet test tests\Ofmt.Tests\Ofmt.Tests.csproj -c Release --no-build -p:EnableWindowsTargeting=true` (auf Windows müssen alle Tests laufen, auch die 5 Assimp-Tests) | `tests.log` |
| CLI-Selbsttest | `ofmt.dll selftest --json ...` | `selftest.log` / `selftest.json` |
| Smoke-Test | `scripts\windows-smoke.ps1 -SkipBuild` (Pfade, Werkzeugerkennung, Cook-Trockenlauf) | `smoke\smoke-report.json` |
| App-EXE | `src\Ofmt.App\bin\Release\net10.0-windows10.0.19041.0\win-x64\ofmt.exe` vorhanden | `report.md` |
| Optional Release | `scripts\build-release.ps1` (Archiv + SHA256 in `release\`) | `release-build.log` |

Optionen: `-SkipBuild`, `-SkipTests`, `-RunReleaseBuild`, `-Configuration Release`,
`-ReportDirectory artifacts\windows-test-checklist`. Bericht: `report.md` im Reportordner.
Exit-Code `0` = alle automatischen Prüfungen bestanden, `1` = mindestens ein Fehler.

> Hinweis: Auf Linux ist nur der Quelltext/Syntax geprüft; das Skript wurde nicht auf echtem
> Windows ausgeführt. Die vorhandene `scripts\windows-smoke.ps1` bleibt unverändert nutzbar.

## 2. Manuell: Punkte abhaken

### Punkt 1 – Windows-Build, Start und Grundfunktionen

- [ ] `dotnet build OFMT.slnx -c Release -p:EnableWindowsTargeting=true` endet mit 0 Fehlern; WinUI-XAML kompiliert.
- [ ] `ofmt.exe` startet ohne Absturz; Fenstertitel/Topbar zeigen OFMT, das O-Logo und den Langnamen „Onyx Fortnite Modding Tool“.
- [ ] `ofmt.dll selftest --json ...` meldet alle Checks grün; `scripts\windows-smoke.cmd` endet mit Exit-Code 0 (Warnungen zu fehlenden Pfaden sind ok).
- [ ] Settings speichern, App neu starten: Pfade und UI-Optionen sind erhalten (`%LOCALAPPDATA%\OFMT\settings.json`).
- [ ] Falls vorhanden: alte `OnyxStudio`-/`S9Studio`-Daten werden einmalig übernommen, nichts in `%LOCALAPPDATA%\OFMT` wird überschrieben; alte `.onyxraw.json`-Sidecars werden gelesen und als `.ofmtraw.json` gespeichert.

### Punkt 3 – Echte WinUI-Oberfläche und Workflows

- [ ] **Settings:** alle Reiter/Bereiche öffnen, Pfade per Browse setzen, `SAVE SETTINGS`, Neustart.
- [ ] **UAsset Workbench:** echte `.uasset` öffnen, Baum/JSON/Header/NameMap/Imports/Exports anzeigen, Wert ändern, Undo/Redo, Filter, Read-only ausblenden, Kopie speichern und wieder öffnen.
- [ ] **DataTable-Editor:** Tabelle anzeigen, Zelle bearbeiten, Zeile/Spalte hinzufügen, CSV/JSON-Export und Import, Validierung, Diff.
- [ ] **Stat-Editor:** Waffe öffnen, Werte ändern, Presets/One-Click-Install prüfen; `AthenaRangedWeapons`/`AthenaMeleeWeapons` und saisonale `*RangedWeapons`-Tabellen zeigen alle Spalten (Punkt 11) und lassen Werte editieren/speichern.
- [ ] **Item Studio:** Folder scannen, Änderung hinzufügen, Compare/Diff, DataTable anlegen/verknüpfen, Save/Read-back.
- [ ] **Custom Items (Punkt 8):** Manifest mit CID/EID/HID/HS/CP, Montage und SoundCue anlegen, `items custom build` und `items custom registry` ausführen; Pack-Struktur und `AssetRegistry.bin` prüfen (`docs/CUSTOM_ITEMS.md`).
- [ ] **UI-Details:** keine abgeschnittenen Texte/überlappenden Buttons bei 100 % und 150 % Skalierung; Zahlenhervorhebung, Diff-Farben und Leerzustände sichtbar.

### Punkt 4 – Echte Werkzeuge: Blender, Unreal 4.26, repak/retoc

- [ ] **Blender:** Pfad in Settings setzen; FBX-Import/-Export und PSK/PSA → FBX mit echtem Blender testen; Fortschritt zeigt `OFMT_STAGE`-Meldungen.
- [ ] **Unreal 4.26:** `items cook --dry-run` zeigt die Kommandozeile; echtes Kochen von Modell/Textur/Sound in ein Testprojekt; Steps wechseln auf SUCCEEDED, Log lesbar.
- [ ] **repak/retoc:** Classic-PACK/UNPACK und (mit installiertem `retoc.exe`) IoStore-PACK/TO ZEN/TO LEGACY/UNPACK gegen ein Testprojekt; kein `_legacy_tmp`-Rest.
- [ ] **Deploy:** ein Test-Item in einen lokalen 14.60-Testbuild deployen, Backup/Rollback prüfen; Original-Pakete dürfen nicht überschrieben werden.

### Punkt 5 – Echte 14.60-Assets und Client-Test

- [ ] Echte 14.60-Waffe in OFMT öffnen: alle Property-Typen lesbar; unverändert speichern ergibt bytegleiche Datei.
- [ ] Prüfen, unter welchen Property-Namen `Description` und `AmmoType`/`AmmoData` in der echten 14.60-Datei liegen; Abweichungen in `docs/UASSETGUI_PARITY.md` notieren (Aliase fangen bekannte Varianten ab).
- [ ] Echte `AthenaRangedWeapons`/`AthenaMeleeWeapons`-DataTable öffnen: Spaltenzahl gegen `DataTableSchemas` prüfen (164 Ranged / 78 Melee); fehlende/abweichende Spalten mit Tabellenname notieren.
- [ ] Custom-Item-Pack mit echten 14.60-Template-Dateien bauen, `AssetRegistry.bin` aktualisieren, im lokalen Testclient laden und Item/Icon/Beschreibung/Montage/Sound prüfen.
- [ ] `docs/WINDOWS_SMOKE_TEST.md` Abschnitt 2 (Klick-Anleitung) einmal komplett durchgehen; alle Abweichungen mit Screenshot/Log notieren.

## 3. Ergebnis notieren

- Automatische Ergebnisse: `artifacts\windows-test-checklist\report.md` plus Logs daneben.
- Manuelle Punkte: Checkboxen oben abhaken und Abweichungen mit Punktnummer, Datei/Log und Screenshot notieren.
- Bekannte, noch offene Punkte nach dem Lauf: echte 14.60-Spalten-/Property-Namen, echter Client-/Cook-Test, WinUI-Optik bei verschiedenen Skalierungen.
