# OFMT – Komplettanleitung von Null an

Diese Anleitung führt Schritt für Schritt durch die komplette Einrichtung und Nutzung von OFMT: Programme installieren, Pfade setzen, 14.60-Build bereitlegen, Assets exportieren, Models/Sounds in Unreal kochen, Items und Waffen bearbeiten, DataTables anlegen und verknüpfen, bauen, deployen und im Testbuild prüfen.

**Wichtig und ehrlich:** Die Schritte für Windows, WinUI, Unreal Engine und den echten Fortnite-14.60-Client konnten in der Linux-Entwicklungsumgebung nicht ausgeführt werden. Getestet sind Backend, CLI, Fixtures, App-Stub-Kompilierung, XAML-Struktur und gerenderte Vorschauen. Wo ein Schritt nur auf Windows/Unreal funktioniert, steht das ausdrücklich dabei. Nichts hier ist erfunden; alle Befehle und Pfade entsprechen dem Code in diesem Repository.

---

## 1. Was OFMT macht

OFMT ist ein lokales Modding-Studio für Fortnite-14.60-Assets:

- **Asset Library:** lokale `.uasset`/`.uexp`-Dateien und Modelle/Texturen durchsuchen, katalogisieren, exportieren.
- **Item Studio:** Items und Waffen scannen, Eigenschaften lesen und ändern, Zahlen vergleichen, Pakete bauen und in einen lokalen Testbuild deployen.
- **UAsset Workbench:** `.uasset`/`.uexp` direkt lesen und schreiben (Properties, DataTables, Zeilen, Spalten, JSON, Header, Names, Imports, Exports), inklusive DataTable-Anlage und Item-Verknüpfung.
- **Unreal-Cooking:** ein eigenes Unreal-Projekt mit `UnrealEditor-Cmd.exe -run=Cook` kochen, das gekochte `Content` stagen, als Classic-`.pak` oder IoStore-Container packen und optional in den Paks-Ordner deployen.
- **Settings:** Oberfläche, alle Pfade und Werkzeugorte global in `%LOCALAPPDATA%\OFMT\settings.json`.

OFMT arbeitet nur mit lokalen Dateien, die du selbst bereitstellst. Originale werden nie überschrieben. Es enthält keine Fortnite- oder Epic-Assets, keine AES-Keys und keine Spieldateien.

---

## 2. Voraussetzungen installieren

### 2.1 Pflicht

| Was | Wofür | Hinweis |
|---|---|---|
| Windows 10/11 x64 | OFMT-App (WinUI 3) und Unreal | Die App ist eine Windows-Desktop-App. |
| .NET 10 SDK | Bauen und Starten von App/CLI | https://dotnet.microsoft.com/download |
| Microsoft Edge WebView2 Runtime | 3D-Viewport in der App | Meist schon installiert; sonst Evergreen Runtime von Microsoft. |
| Unreal Engine 4.26 (Editor) | Kochen von Models, Sounds, Texturen | Fortnite 14.60 basiert auf UE 4.26. `UnrealEditor-Cmd.exe` muss vorhanden sein. |
| Lokaler Fortnite-14.60-Testbuild | Deploy-Ziel und Prüfung | Nur ein eigener lokaler Testbuild; keine fremden Installationen verändern. |

### 2.2 Werkzeuge (je nach Aufgabe)

| Werkzeug | Wofür | Pflicht? |
|---|---|---|
| FModel | Assets aus dem 14.60-Build exportieren (`.uasset`, `.uexp`, Modelle, Texturen) | Für den Export aus dem Build |
| UAssetGUI | Assets visuell bearbeiten, Gegenprüfung | Optional, empfohlen |
| Blender | FBX-Export und Modellprüfung | Für Modell-Export/Prüfung |
| retoc | IoStore-Container (`.utoc`/`.ucas`) bauen und Legacy ↔ Zen konvertieren | Für IoStore/Zen; Classic-`.pak` ist nativ |
| repak | Unabhängige Gegenprüfung klassischer `.pak`-Dateien | Optional; der eingebaute PakReader prüft immer |
| UAssetAPI | Ist im Repository unter `UAssetAPI/` enthalten | Bereits dabei |

Die automatische Erkennung sucht Werkzeuge auf `PATH` und in üblichen Ordnern. Du kannst jeden Ort in den Einstellungen fest eintragen; eingetragene Pfade haben Vorrang.

### 2.3 Werkzeuge installieren und einrichten (was du wo machst)

Die Oberflächen der Fremdwerkzeuge können je nach Version leicht anders aussehen; die genannten Schritte beschreiben die übliche Einrichtung.

1. **.NET 10 SDK:** Installer von https://dotnet.microsoft.com/download herunterladen und installieren. Danach in einer neuen PowerShell prüfen: `dotnet --version` muss eine 10.x-Version zeigen.
2. **Microsoft Edge WebView2 Runtime:** Falls der 3D-Viewport leer bleibt, die Evergreen Runtime von Microsoft installieren (auf Windows 10/11 meist vorhanden).
3. **Unreal Engine 4.26:** Epic Games Launcher öffnen → **Unreal Engine** → **Library** → **+** → Version **4.26** wählen → **Install**. Als Installationsordner z. B. `C:\Program Files\Epic Games\UE_4.26` verwenden. Prüfe danach im Explorer, dass `Engine\Binaries\Win64\` existiert. Bei UE 4.26 heißt der Cook-Befehl meist `UE4Editor-Cmd.exe`, bei neueren Engines `UnrealEditor-Cmd.exe`; OFMT akzeptiert beide Dateien und auch den Engine-Ordner.
4. **FModel:** Von https://fmodel.app/ (oder den Releases unter https://github.com/4sval/FModel/releases) herunterladen, entpacken und `FModel.exe` starten. In FModel unter **Settings/Directory** den Paks-Ordner deines 14.60-Builds eintragen, unter **Settings/Encryption** deinen eigenen AES-Key für 14.60 hinzufügen und FModel neu starten. Danach die Paks öffnen. Trage `FModel.exe` in OFMT unter **FMODEL.EXE** ein.
5. **UAssetGUI:** Releases von https://github.com/atenfyr/UAssetGUI/releases herunterladen, entpacken und `UAssetGUI.exe` bereitlegen. Trage sie unter **UASSETGUI.EXE** ein (optional, empfohlen).
6. **Blender:** Von https://www.blender.org/download/ herunterladen und installieren. Die Datei `blender.exe` liegt üblicherweise unter `C:\Program Files\Blender Foundation\Blender <Version>\blender.exe`. Trage sie unter **BLENDER.EXE** ein.
7. **retoc (IoStore/Zen):** `retoc` 0.1.5 ist in OFMT eingebettet und wird beim ersten Gebrauch automatisch mit SHA-256-Prüfung in den `Tools`-Ordner neben der `.exe` entpackt (Fallback `%LOCALAPPDATA%\OFMT\Tools`). Lizenzen liegen daneben. Ein manuell gesetzter Pfad unter **RETOC.EXE** bleibt Fallback/Override.
8. **repak:** `repak` 0.2.3 ist ebenfalls eingebettet und wird genauso automatisch entpackt und für die Pak-Gegenprüfung verwendet; **REPAK.EXE** ist nur noch ein optionaler Override. UnrealPak, Blender, UE-Python, vgmstream-cli und `oo2core_9_win64.dll` werden nicht gebündelt, sondern automatisch gesucht (mit Einrichtungshinweis/Download-Link).
9. **Prüfung in OFMT:** Nach jedem Eintrag in **SETTINGS → PATHS & TOOLS** **BROWSE…** benutzen (Datei bzw. Ordner auswählen). Rechts neben dem Feld muss **File found** bzw. **Folder found** erscheinen. Danach **SAVE SETTINGS** drücken; erst dann sind die Pfade global gespeichert.

---

## 3. OFMT bauen und starten

Im Repository-Ordner (dort, wo `OFMT.slnx` liegt):

```powershell
dotnet build OFMT.slnx -c Release
```

Nur die CLI bauen:

```powershell
dotnet build src/Ofmt.Cli/Ofmt.Cli.csproj -c Release
```

Windows-Schnelltest (baut die Lösung, startet die CLI-Selbsttests, prüft Pfade, schreibt einen Bericht; Details in `docs\WINDOWS_SMOKE_TEST.md`):
```powershell
scripts\windows-smoke.cmd
# oder: powershell -NoProfile -ExecutionPolicy Bypass -File scripts\windows-smoke.ps1
```

App starten (Windows):
```powershell
dotnet run --project src/Ofmt.App/Ofmt.App.csproj -c Release
```

CLI starten:

```powershell
dotnet src/Ofmt.Cli/bin/Release/net10.0-windows/ofmt.dll --help
```

Beim ersten Start legt OFMT `%LOCALAPPDATA%\OFMT\` an. Altdaten werden einmalig automatisch übernommen (`LegacyDataMigration.EnsureMigrated()`): zuerst aus `%LOCALAPPDATA%\OnyxStudio\` (bisheriger Name, inklusive `settings.json` und extrahierter `Tools`), danach aus dem älteren `%LOCALAPPDATA%\S9Studio\`. Fehlende Dateien werden kopiert (Settings, Katalog, `weapon_mods`, Exporte, Tools usw.); vorhandene Dateien in `%LOCALAPPDATA%\OFMT\` werden **nie überschrieben**, die alten Ordner bleiben unangetastet, und `webview2`- bzw. `viewport-runtime`-Caches werden übersprungen. Die Marker-Datei `.migrated-from-legacy` wird erst nach vollständigem Erfolg geschrieben; fehlgeschlagene Kopien werden beim nächsten Start erneut versucht. Alte Raw-Sidecars `.onyxraw.json` werden weiter gelesen und beim Speichern als `.ofmtraw.json` geschrieben. Dies ist bewusste Legacy-Kompatibilität; Details und Entfernungsbedingungen stehen in [`LEGACY_COMPATIBILITY.md`](LEGACY_COMPATIBILITY.md). Der alte Blender-Protokoll-Fallback `ONYXSTUDIO_STAGE` wurde entfernt (das mitgelieferte `export_fbx.py` sendet nur `OFMT_STAGE`).

Umgebungsvariablen: OFMT liest primär `OFMT_*` (z. B. `OFMT_BLENDER`, `OFMT_UASSETGUI`, `OFMT_FMODEL`, `OFMT_REPAK`, `OFMT_RETOC`, `OFMT_UE423`, `OFMT_UE_ROOT`, `OFMT_UNREAL_EDITOR`, `OFMT_FORTNITE_PATH`, `OFMT_RETRAC_MODS`, `OFMT_DESCRIPTIONS`, `OFMT_VGMSTREAM`). Die alten `ONYXSTUDIO_*`-Variablen (und die generischen Variablen `FORTNITE_PATH`, `RETRAC_MODS_PATH`, `UE4_ROOT`, `UNREAL_ENGINE_PATH`, `VGMSTREAM_PATH`) bleiben als Fallback lesbar.

---

## 4. Alle Pfade in den Einstellungen setzen

Öffne in der App oben rechts **SETTINGS**. Der Bereich **PATHS & TOOLS** enthält alle 14 Pfade (neu: **RAW ASSETS FOLDER** für Rohquellen). Jedes Feld hat:

- eine **BROWSE…**-Schaltfläche (Datei- oder Ordnerauswahl),
- eine Statusanzeige (**File found**, **Folder found**, **File not found**, **Folder not found** oder **Not set · auto-detect / optional**),
- einen Hinweis, wofür der Pfad gebraucht wird.

Leere Felder bedeuten: automatische Erkennung als Vorschlag. Gefüllte Felder haben Vorrang. **SAVE SETTINGS** speichert UI- und Pfadänderungen zusammen in `%LOCALAPPDATA%\OFMT\settings.json`. Nicht existierende, nicht-leere Pfade werden beim Speichern abgelehnt; die Meldung nennt das betroffene Feld. **DETECT TOOLS** füllt leere Felder mit gefundenen Werkzeugpfaden als Vorschlag (nichts wird gespeichert, bis du **SAVE SETTINGS** drückst). **CLEAR ALL** leert die Pfadfelder im Formular. **CLOSE** und ein Wechsel zu Library, Item Studio oder UAsset fragen bei ungespeicherten Änderungen mit **DISCARD CHANGES / KEEP EDITING** nach. Nach dem Speichern übernimmt das Item Studio die gespeicherten Pfade (geleerte Felder fallen auf den Standard zurück), und die Workbench setzt ihr Mappings-File auf den gespeicherten Wert, solange dort kein eigener Pfad eingetragen ist.

| Feld in PATHS & TOOLS | Einstellung in `settings.json` | Was eintragen | Wofür |
|---|---|---|---|
| UNREAL EDITOR (UNREALEDITOR-CMD.EXE) | `UnrealEditorPath` | `...\Engine\Binaries\Win64\UnrealEditor-Cmd.exe` oder der Engine-Ordner (z. B. `C:\Program Files\Epic Games\UE_4.26`) | Kochen |
| UNREAL PROJECT (.UPROJECT) | `UnrealProjectPath` | Deine `.uproject`-Datei | Kochen |
| 14.60 BUILD FOLDER | `GameBuildPath` | Ordner deines lokalen 14.60-Testbuilds | Build-/Container-Prüfung |
| PAKS FOLDER (DEPLOY TARGET) | `PaksFolder` | `...\FortniteGame\Content\Paks` deines Testbuilds | Deploy |
| EXPORT FOLDER | `ExportRoot` | Zielordner für exportierte Modelle/FBX | Asset Library Export |
| COOK / STAGING FOLDER | `CookStagingRoot` | Arbeitsordner für Cook-Logs, Staging und Pakete; leer = `%LOCALAPPDATA%\OFMT\cook` | Kochen/Packen |
| MOD WORKSPACE (BACKUPS & BUILDS) | `WorkspaceRoot` | Arbeitsordner für Item-Mod-Backups und Builds; leer = `%LOCALAPPDATA%\OFMT\weapon_mods` | Item Studio |
| UASSETGUI.EXE | `UAssetGuiPath` | `UAssetGUI.exe` | In UAssetGUI öffnen |
| FMODEL.EXE | `FModelPath` | `FModel.exe` | FModel öffnen |
| BLENDER.EXE | `BlenderPath` | `blender.exe` | FBX-Export/Prüfung |
| RETOC.EXE | `RetocPath` | `retoc.exe` | IoStore-Ausgabe (Override; sonst eingebettetes retoc 0.1.5) |
| REPAK.EXE | `RepakPath` | `repak.exe` | Pak-Gegenprüfung (Override; sonst eingebettetes repak 0.2.3) |
| MAPPINGS (.USMAP, OPTIONAL) | `MappingsPath` | Standard-`.usmap` für die UAsset Workbench | Workbench-Mappings |
| RAW ASSETS FOLDER | `RawAssetsFolder` | Ordner für Rohdateien (Texturen, Sounds, Meshes); leer = `<CookStaging>\RawAssets` | Raw-Assets-Tab |

Zusätzlich merkt sich OFMT den zuletzt geöffneten Workspace immer (`Ui.LastWorkspace`), auch wenn **Remember last open workspace** ausgeschaltet ist. Die Option entscheidet nur, ob dieser Workspace beim Start verwendet wird; sonst gilt der Standard-Workspace.

---

## 5. 14.60-Build und Assets bereitlegen

1. **Lokalen Testbuild bereitlegen:** Lege eine eigene Kopie deines Fortnite-14.60-Testbuilds an, die du gefahrlos verändern und wiederherstellen kannst. Prüfe im Explorer, dass es den Ordner `FortniteGame\Content\Paks` mit den `.pak`-Dateien gibt (z. B. `D:\Fortnite\14.60\FortniteGame\Content\Paks`). Trage in OFMT unter **14.60 BUILD FOLDER** den übergeordneten Build-Ordner (`D:\Fortnite\14.60`) und unter **PAKS FOLDER (DEPLOY TARGET)** den Paks-Ordner (`D:\Fortnite\14.60\FortniteGame\Content\Paks`) ein; beide müssen **Folder found** zeigen, dann **SAVE SETTINGS**.
2. **FModel öffnen:** Starte FModel mit dem eingerichteten Paks-Ordner und AES-Key (Schritt 2.3). Öffne die Paks des 14.60-Builds.
3. **Assets exportieren:** Navigiere in FModel zu `FortniteGame/Content/Athena/Items/...` und exportiere die gewünschten Assets (Rechtsklick → **Save** bzw. Export; die Bezeichnung kann je nach FModel-Version variieren), zum Beispiel:
   - `Athena/Items/Weapons/WID_....uasset` (dazu die passende `.uexp`),
   - die zugehörige DataTable, z. B. `Athena/Items/Weapons/AthenaRangedWeapons.uasset`,
   - Modelle (`.obj`/`.fbx`) und Texturen (`.png`) für die Vorschau.
4. **Exportordner anlegen:** Lege die exportierten Dateien in einen eigenen Arbeitsordner, z. B. `D:\OFMT\Export\14.60\...`. Die Struktur unter `FortniteGame\Content\...` ist praktisch, weil die App DataTables in der Nähe findet. Diesen Ordner kannst du unter **EXPORT FOLDER** eintragen (Ziel für FBX-Exporte aus der Asset Library).
5. **In OFMT scannen:** Öffne die **Asset Library** oder das **Item Studio** und drücke **SCAN FOLDER** (bzw. **SCAN FILE** für eine einzelne `.uasset`). Wähle den Exportordner. **Was passieren muss:** Die Statuszeile meldet geladene Items (z. B. „Loaded … item(s)“), die Inventarliste füllt sich und ein ausgewähltes Item zeigt Eigenschaften und – falls vorhanden – DataTable-Zeile, Modell, Icon und echte Beschreibung. Erscheinen 0 Items, prüfe die Ordnerstruktur und ob `.uasset`/`.uexp` zusammen vorliegen. Die App liest die Dateien nur; Originale bleiben unverändert.

### 5.1 Beschreibungen aus echten Assets ziehen

OFMT nutzt zuerst echte Texte aus deinen 14.60-Assets und nur als Fallback die gepflegten englischen Texte. Alle Beschreibungen sind Englisch.

```powershell
dotnet src/Ofmt.Cli/bin/Release/net10.0-windows/ofmt.dll items descriptions "D:\OFMT\Export\14.60" --install
```

Das liest `Description`/`ShortDescription` und die Feldnamen aus den Assets und schreibt `%LOCALAPPDATA%\OFMT\descriptions.json` (oder mit `--out <datei>` an einen anderen Ort). Beim nächsten Start (oder sofort nach `--install`) haben echte Asset-Texte Vorrang. Editor-Tooltips sind in gekochten Assets nicht enthalten; die kurzen Felderklärungen bleiben deshalb gepflegt. Mit `--out` schreibst du nur den Katalog, mit `--install` aktivierst du ihn.

---

## 6. Models, Sounds und Texturen kochen (wie UFMT)

OFMT hat zwei Haupttabs: **Item Modding** (Library, Item Studio, UAsset Workbench als Unternavigation) und **Raw Assets / Cooking** (Roh-Asset-Editor, Cooking-Pipeline, retoc, gekochte Raw-Bibliothek). Alles Bisherige bleibt im Item-Modding-Tab erreichbar.

Den vollständigen neuen Workflow beschreibt `docs\RAW_ASSETS_AND_RETOC.md`: Texturen/Sounds/Meshes bearbeiten, kochen, mit einem Klick in einen Item-Mod einsetzen und Container nativ (Classic `.pak`) bzw. über retoc (IoStore/Zen) nutzen.

OFMT startet Unreal genau wie das Referenzwerkzeug UFMT über die Kommandozeile:

```text
"<UnrealEditor-Cmd.exe>" "<Pfad\DeinProjekt.uproject>" -run=Cook -TargetPlatform=WindowsNoEditor -unversioned -iterate -NullRHI -NoWindow -Silent
```

Je nach Engine-Version heißt die Datei `UnrealEditor-Cmd.exe` (UE 5) oder `UE4Editor-Cmd.exe` (UE 4.26). OFMT löst beide Namen auf, wenn du den Engine-Ordner einträgst, und akzeptiert auch die Datei direkt. Die Argumente danach sind identisch.

**Wichtig:** Der bisherige Cook in **Item Studio** kocht das Projekt so, wie es in `Content` vorbereitet ist. Der neue Tab **Raw Assets / Cooking** importiert Rohdateien (Texturen, Sounds, Meshes) vorher über einen generierten Unreal-PythonScriptCommandlet in `/Game/OFMTCooked/...` und kocht danach dasselbe Projekt. Dafür müssen im `.uproject` das **Python Editor Script Plugin** und die **Editor Scripting Utilities** aktiviert sein; PSK braucht Blender mit PSK-Add-on, `.psa` wird abgelehnt.

### 6.1 Unreal-Projekt vorbereiten

1. Erstelle oder öffne ein Unreal-Engine-4.26-Projekt (passend zu Fortnite 14.60), z. B. `C:\OFMT\MyProject\MyProject.uproject`.
2. Importiere deine Modelle, Sounds und Texturen in Unreal Editor in die passenden Ordner unter `Content` (z. B. `/Game/Athena/Items/...`). Speichere das Projekt.
3. Prüfe, dass der Ordner `C:\OFMT\MyProject\Content` existiert und Dateien enthält.
4. Trage in **SETTINGS → PATHS & TOOLS** ein:
   - **UNREAL EDITOR:** `C:\Program Files\Epic Games\UE_4.26\Engine\Binaries\Win64\UE4Editor-Cmd.exe` (bei UE 4.26; bei neueren Engines `UnrealEditor-Cmd.exe`) oder einfach den Engine-Ordner,
   - **UNREAL PROJECT:** `C:\OFMT\MyProject\MyProject.uproject`,
   - **COOK / STAGING FOLDER:** deinen Arbeitsordner (oder leer lassen),
   - **PAKS FOLDER (DEPLOY TARGET):** den Paks-Ordner deines Testbuilds (für Deploy).
5. Drücke **SAVE SETTINGS**.

### 6.2 Kochen in der App

Im **Item Studio** gibt es die Karte **COOK ASSETS (UNREAL ENGINE)**:

- **COOK & PACKAGE:** kocht das Projekt, stagt das gekochte `Content` nach `<Staging>/FortniteGame/Content`, packt ein Classic-`*_P.pak` (bzw. IoStore, wenn als Container gewählt) und legt Log und Manifest ab.
- **COOK, PACK & DEPLOY:** dasselbe und kopiert die neuen Paketdateien anschließend in den Paks-Ordner. Vorhandene Dateien werden nie überschrieben.

Während des Laufs zeigen Fortschrittsbalken und Text den Schritt (Validating, Starting, Cooking, Staging, Packaging, Deploying, Done). Danach erscheinen Ergebnis, Paketpfad und Logpfad; die Aktivitätsliste enthält die Verifikationszeilen. Fehlt die Engine, das Projekt, der `Content`-Ordner oder der Paks-Ordner, nennt die Fehlermeldung genau, was fehlt und in welchem Feld unter **Settings → PATHS & TOOLS** du es einträgst.

### 6.3 Kochen per CLI

```powershell
# Erst nur die Kommandozeile anzeigen (startet kein Unreal):
dotnet src/Ofmt.Cli/bin/Release/net10.0-windows/ofmt.dll items cook --dry-run

# Kochen und packen (Pfade aus den Settings oder als Optionen):
dotnet src/Ofmt.Cli/bin/Release/net10.0-windows/ofmt.dll items cook --name MyCook

# Kochen, packen und in den Paks-Ordner deployen:
dotnet src/Ofmt.Cli/bin/Release/net10.0-windows/ofmt.dll items cook --name MyCook --deploy

# Alle Optionen:
items cook [--project <file.uproject>] [--editor <UnrealEditor-Cmd.exe>] [--staging <dir>]
           [--name <modName>] [--container classic|iostore] [--paks <folder>] [--deploy]
           [--timeout <minutes>] [--json <file>] [--dry-run] [--no-iterate] [--platform <name>]
```

Ablauf und Ergebnisse:

- Das gekochte `Content` liegt nach dem Lauf unter `<Projektordner>\Saved\Cooked\WindowsNoEditor\<Projektname>\Content`.
- OFMT kopiert es nach `<Staging>\FortniteGame\Content`.
- Das Paket heißt `<name>_P.pak` (Classic) bzw. `<name>_P.utoc`/`.ucas` (IoStore, benötigt `retoc`).
- Log: `<Staging>\<name>_<Zeitstempel>\Logs\cook.log`; Manifest: `manifest.json` im selben Arbeitsordner.
- Exit-Code ungleich 0, Timeout, Abbruch, fehlender oder leerer Cook-Ordner ergeben klare Fehlermeldungen mit Logpfad.
- `--json <datei>` schreibt das Ergebnis zusätzlich als JSON.

**Grenze:** Ob ein mit deiner UE-4.26-Installation gekochtes Asset in einem echten Fortnite-14.60-Client lädt, ist nicht in dieser Umgebung geprüft. Nutze nur einen lokalen Testbuild und prüfe dort.

### 6.4 Raw Assets / Cooking: Editor, Einsetzen und retoc

1. Tab **RAW ASSETS / COOKING** wählen. Links unter **RAW ASSETS FOLDER** einen Ordner wählen (oder **ADD FILES**) und **LOAD FOLDER** drücken.
2. Ein Asset in **RAW ASSET FILES** auswählen:
   - **Textur:** Vorschau, Breite/Höhe, Dateiformat, Kompression (`TC_*`), Filter (`TF_*`), Mip-Generierung, Texture-Gruppe, sRGB, LOD-Bias, Never-Stream; **CHOOSE REPLACEMENT…** und **SAVE RAW ASSET**.
   - **Sound:** Wellenform, Dauer, PLAY/STOP, Lautstärke, Pitch, Looping, Ladeverhalten (`INHERITED`, `RETAIN_ON_LOAD`, `PRIME_ON_LOAD`, `LOAD_ON_DEMAND`, `FORCE_INLINE`), Ersetzen.
   - **Mesh:** Statistik, Import-Scale, Kollision (`SimpleAndComplex`, `UseSimpleAsComplex`, `UseComplexAsSimple`), Combine/Import-Materialien, Lightmap-UVs; PSK wird per Blender als skeletal Mesh konvertiert.
3. Rechts unter **COOKING PIPELINE (UFMT-STYLE)** Namen und Container wählen und **COOK RAW ASSETS** drücken. Die Schritte Validate → Prepare → Blender (nur PSK) → Unreal Python Import → Unreal Cook & Package → Collect werden mit Status, Details, Fortschritt und Log angezeigt; **CANCEL** bricht ab. Fehlerhafte Editor-Properties lassen den Python-Import mit klarer Meldung scheitern.
4. Nach Erfolg erscheint das Asset links unter **COOKED RAW LIBRARY**. **ADD TO ITEM MOD** wechselt zu Item Studio und trägt es in **COOKED RAW ASSETS (MERGE INTO THIS ITEM MOD)** ein. Alternativ dort **INSERT** drücken. **BUILD PACKAGE** packt das Roh-Asset unter `OFMTCooked/...` mit ins Paket und schreibt es ins Manifest (`insertedRawAssets`). Die Statuszeile meldet die Übernahme; **REMOVE** nimmt es wieder heraus. Die Item-Referenzen selbst müssen im editierten Item, in einer DataTable oder per Custom-Asset auf `/Game/OFMTCooked/...` zeigen.
5. Rechts unter **RETOC ENGINE**: **PACK** (Classic `.pak` nativ ohne retoc; IoStore über retoc), **UNPACK** (Classic nativ; `.utoc` über retoc `to-legacy` + native Extraktion), **TO LEGACY**, **TO ZEN**; Fortschritt/Meldungen stehen in Status und Log. Fehlt retoc bei IoStore/Zen, nennt die Meldung Download-Link und Classic-`.pak` als native Alternative. Alle Pfade lassen sich links unter „Engine, Blender & path settings“ bearbeiten und mit **SAVE PATHS** speichern.

CLI: `raw info|list|cook|library` und `retoc info|pack|unpack|to-legacy|to-zen` (Details: `docs\RAW_ASSETS_AND_RETOC.md`).

---

## 7. Items und Waffen bearbeiten

### 7.1 In der App (Item Studio)

1. Öffne **Item Studio** und scanne deinen Exportordner (**SCAN FOLDER**).
2. Wähle links ein Item aus der Inventarliste. Die Kopfzeile zeigt Name, ID, Seltenheit, Stats, Modell/Icon und die Beschreibung aus dem echten Asset (falls vorhanden).
3. Wähle rechts einen Ansatz:
   - **Edit properties:** Eigenschaft in der Mitte wählen (z. B. `DmgPB`, `Rarity`, `Tier`), neuen Wert eintragen, **ADD CHANGE**.
   - **Replace item:** anderes unterstütztes Item als Ersatz wählen.
   - **Import JSON:** Item-JSON exportieren, bearbeiten, wieder importieren.
4. **COMPARE · OLD → NEW** zeigt jede Änderung: alte Zahl rot, neue Zahl gold. Zahlen außerhalb von Diffs folgen deiner Zahlenfarbe; Diff-Farben bleiben bewusst semantisch (alt rot, neu gold).
5. **BUILD + DEPLOY** (oder **BUILD PACKAGE** / **DEPLOY NEW FILES**) baut das Paket, verifiziert es und deployt es in den Paks-Ordner. Originale werden gesichert und nie überschrieben.

### 7.2 Zahlen ändern (Beispiel)

- **DmgPB** = Schaden pro Kugel auf kurze Distanz (Float).
- **DmgMid** / **DmgLong** = Schaden auf mittlere/weite Distanz.
- **FiringRate** = Feuerrate, **ClipSize** = Magazingröße, **ReloadTime** = Nachladezeit, **MaxSpareAmmo** = Reserve-Munition.
- **Spread** / **SpreadDownsights** = Streuung, **CartridgePerFire** / **BulletsPerCartridge** = Patronen/Geschosse pro Schuss, **Durability** = Haltbarkeit.

In der UAsset Workbench kannst du dieselben Werte direkt im DataTable-Baum ändern: Zeile → Feld → Wert im Zahlenfeld → **APPLY VALUE**. In UAssetGUI geht es ebenso; OFMT kann die bearbeitete Datei anschließend einlesen und bauen.

### 7.3 In der UAsset Workbench

- Öffne eine `.uasset` (und passende `.uexp`) über **OPEN ASSET**. `.umap` wird mit klarer Meldung abgelehnt; die Workbench parst und schreibt keine Levels.
- Tabs: **PROPERTIES**, **JSON**, **DIFF**, **HEADER**, **NAMES**, **IMPORTS**, **EXPORTS**, **CONTAINER** (Package, NameMap, Imports, Exports, Soft Object Paths).
- DataTable-Baum: Zeilen und Felder auswählen, Werte ändern, **+ ROW**, **+ COLUMN**, **ADD FIELD**, **DUPLICATE**, **DELETE**; Filter über Namen/Typen/Werte/Pfade.
- **DATA TABLE TOOLS** (bei gewähltem DataTable-Export): **EXPORT CSV**, **IMPORT CSV**, **EXPORT TABLE JSON**, **IMPORT TABLE JSON**, **VALIDATE DATATABLE**, **RENAME COLUMN**, **DELETE COLUMN**, **RENAME ROW**, **DUPLICATE ROW**. Importe validieren zuerst (doppelte Zeilen, fehlende Spalten, falsche Typen) und ändern bei Fehlern nichts; `--add-columns`/`--create-rows` bzw. die Dialog-Häkchen erlauben neue Spalten/Zeilen.
- **DIFF-Tab:** **COMPARE WITH…** vergleicht das geöffnete Asset mit einer anderen `.uasset`/`.uexp` (Header, Imports, Exports, kompletter Property-Baum). Textfilter und **Only changed** blenden gleiche Werte aus; **CLEAR** leert den Vergleich.
- **BATCH REPLACE REFERENCES IN FOLDER…**: ersetzt alle `FName`-Vorkommen in allen Assets eines Ordners (rekursiv optional) und schreibt nur Dateien mit Treffern in einen getrennten Zielordner; Read-back pro Datei, Fehler pro Datei gesammelt.
- **UNDO (Ctrl+Z)** / **REDO (Ctrl+Y)**: bis zu 20 Schritte pro geöffnetem Asset. Wertänderungen nutzen Delta-Snapshots (nur die geänderte Property), strukturelle Änderungen vollständige Snapshots. **HIDE READ-ONLY** blendet nur-lesbare Zeilen im Baum aus.
- **COPY ENTRY / PASTE ENTRY**: Einträge, Felder, Map-Einträge und DataTable-Zeilen zwischen Assets über die Zwischenablage kopieren/einfügen (JSON-Format).
- **REPLACE REFERENCES…**: alle `FName`-Vorkommen im Asset umbenennen (nicht `FString`-Texte). **EDIT MAP TYPE OVERRIDES…**: Map-Struct-Typen im Format `MapPropertyName=KeyStruct:ValueStruct` setzen (global in Settings oder pro CLI-Aufruf).
- **PATCH .USMAP…**, **COMPARE .USMAP…**, **CHECK .USMAP AGAINST ASSET**: `.usmap` auf eine UE4-Version patchen (Kopie oder In-place mit `.bak`-Sicherung und Read-back-Prüfung), zwei Mappings vergleichen (Versionen, Namen, Enums, Schemas) oder prüfen, ob Mappings zum Header eines Assets passen.
- **Härtung:** Abgeschnittene/kaputte Assets, unrealistische Header-Zähler, defekte NameMaps, ungültiges UTF-8, überlange Namen, zu tiefe Bäume und Pfad-Ausbrüche werden vor dem Einlesen mit klarer Meldung abgelehnt.
- Typen: 27 hinzufügbare Kinds inkl. **SoftObjectPath**, **FieldPath**, **Delegate**, **MulticastDelegate**, **RawStruct** (Hex) und StringTableEntry-Text. Nur lesbar bleiben Format-/Transform-Text-Historien, unbekannte/rohe Property-Typen und Raw-Exports (JSON- oder UAssetGUI-Weg). **RawStruct-Hinweis:** Bei bekanntem Struct-Typ mit falscher Byte-Länge (z. B. `Guid` mit 4 Bytes) kann UAssetAPI Folge-Properties verlieren; nur die erwartete Länge oder unbekannte Struct-Typen verwenden.
- **SETTINGS → UASSET WORKBENCH**: `EXPAND TREE WHEN AN ASSET OPENS` (`Default`/`All`/`Collapsed`), `Remember expand/collapse per asset (this session)`, `Hide read-only rows in the property tree`.
- **SAVE COPY AS .UASSET** schreibt immer eine neue Datei; die Quelle bleibt unverändert. JSON-Export/Import bleibt als Austauschweg erhalten.
- C#-Skripte (UAssetGUI) sind bewusst nicht nachgebaut (kein Roslyn, Sicherheit); Details und ehrliche Grenzen: `docs\UASSET_WORKBENCH_FEATURES.md`.

---

## 8. DataTables anlegen und verknüpfen

Neue DataTables sind normale `.uasset`/`.uexp`-Dateien unter `/Game/Athena/Items/<Tabelle>`. Sie brauchen **kein Cooking und kein Paket** (Antwort auf Frage 3). Das Standard-Schema ist vorbefüllt:

- **`AthenaRangedWeapons` und saisonale `*RangedWeapons`:** vollständiges Ranged-Schema `FortRangedWeaponStats` mit 164 Spalten (68 Basisfelder + 96 Ranged-Felder, inkl. Name-, Enum- und Object-Spalten wie `ReloadType` und `DmgScaleTable`).
- **`AthenaMeleeWeapons` / `*MeleeWeapons`:** vollständiges Melee-Schema `FortMeleeWeaponStats` mit 78 Spalten (68 Basisfelder + 10 Melee-Felder).
- **Generische Waffen-Tabellen (`<ItemId>_Stats`):** kompakter 13-Spalten-Startsatz `FortRangedWeaponStats` (`DmgPB` 25, `DmgMid` 24, `DmgLong` 22, `DmgMaxRange` 20, `FiringRate` 5.5, `ClipSize` 30, `ReloadTime` 2.2, `MaxSpareAmmo` 150, `Spread` 2, `SpreadDownsights` 1, `CartridgePerFire` 1, `BulletsPerCartridge` 1, `Durability` als Object/DataTable).
- **Andere Items:** `FortItemRow` mit `MaxStackSize` 1, `UseDuration` 0, `bIsConsumable` false, `Category` Item, `Description` leer.
- Bei bekannten Waffentabellen richtet sich der Row-Struct immer nach dem Schema; ein abweichendes Standardfeld wird beim Anlegen ersetzt.

### 8.1 Im Item Studio

1. Item auswählen.
2. **NEW DATATABLE:** Dialog mit Tabellenname (Vorschlag `<ItemId>_Stats` bzw. `_Data`), Row-Struct (`FortRangedWeaponStats` bzw. `FortItemRow`), Zeilenname (Vorschlag = Item-ID), Häkchen **Prefill standard schema columns** und **Also link this item to the new row**. Nach **CHOOSE FILE AND CREATE** wählst du den Speicherort. Die App legt die Tabelle an, verifiziert sie durch erneutes Öffnen und speichert – wenn gewählt – eine verknüpfte Item-Kopie unter `Linked\<ItemId>.uasset` neben der Tabelle. Das Original-Item wird nie überschrieben.
3. **LINK DATATABLE ROW:** bestehende Tabelle wählen, Zeilenname, Handle-Name (Vorschlag `WeaponStatHandle` bzw. `ItemData`), Package-Pfad (Vorschlag `/Game/Athena/Items`) und optional **Create a new handle even if one already exists**. Die App speichert eine verknüpfte Kopie und prüft per Read-back, dass Handle, RowName und DataTable-Import stimmen.

### 8.2 In der UAsset Workbench

- **NEW DATATABLE (.UASSET):** Tabelle mit erstem Row-Namen anlegen; bekannte Row-Structs bekommen das Standardschema, wenn **Prefill standard schema columns** gesetzt ist.
- **+ ROW** legt eine Zeile an, **+ COLUMN** fügt eine Spalte zu allen Zeilen hinzu, **ADD FIELD** ergänzt ein Feld in der ausgewählten Zeile.
- **LINK DATATABLE ROW** verknüpft ein Item mit einer bestehenden Tabelle/Zeile (Handle, RowName, Package-Pfad).

### 8.3 Per CLI

```powershell
# Neue Tabelle mit Standardschema anlegen und Item verknüpfen:
dotnet src/Ofmt.Cli/bin/Release/net10.0-windows/ofmt.dll items create-table "D:\OFMT\Export\WID_Assault.uasset" --out "D:\OFMT\Export\NewStats.uasset" --name NewStats --row New_Row

# Ohne Schema / ohne Verknüpfung:
... items create-table <item.uasset> --out <table.uasset> --no-schema --no-link

# Item an bestehende Tabelle/Zeile verknüpfen:
... items link-table <item.uasset> <table.uasset> <rowName> --out <linkedItem.uasset> --handle WeaponStatHandle --package /Game/Athena/Items

# DataTable in der Workbench:
... asset create-table --out <new.uasset> --name <Table> --row-struct FortRangedWeaponStats --first-row <rowName>

# DataTable als CSV/JSON exportieren, prüfen, bearbeiten und importieren:
... asset export-csv <table.uasset> 0 --out table.csv
... asset validate-table <table.uasset> 0
... asset import-csv <table.uasset> 0 table.csv --out <copy.uasset> --add-columns --create-rows
... asset export-table-json <table.uasset> 0 --out table.json
... asset import-table-json <table.uasset> 0 table.json --out <copy.uasset>
... asset rename-column <table.uasset> 0 DmgPB DamageBase --out <copy.uasset>
... asset delete-column <table.uasset> 0 Notes --out <copy.uasset>
... asset rename-row <table.uasset> 0 Row_01 Row_Main --out <copy.uasset>
... asset duplicate-row <table.uasset> 0 Row_01 --new-name Row_Copy --out <copy.uasset>

# Vergleich, Batch-Replace und .usmap-Prüfung:
... asset diff <left.uasset> <right.uasset> --changed-only --filter Dmg
... asset replace-references-folder <folder> OldName NewName --out <outputFolder> [--no-recursive] [--overwrite]
... asset usmap-compare <left.usmap> <right.usmap>
... asset usmap-check <mappings.usmap> <asset.uasset> --engine 4.26
```

**Grenze:** Anlage, Schema, Verknüpfung und Read-back sind auf Fixtures getestet. Ob der echte 14.60-Client neu erzeugte Tabellen ohne weiteres Cooking lädt, ist nicht geprüft; teste es in deinem lokalen Testbuild.

---

## 9. Bauen, deployen und im Testbuild prüfen

1. Trage **PAKS FOLDER (DEPLOY TARGET)** auf `...\FortniteGame\Content\Paks` deines lokalen Testbuilds ein und speichere.
2. Wähle im Item Studio Container und Mod-Name (z. B. `AssaultRifle_Premium`; `_P` wird automatisch angehängt).
3. **BUILD + DEPLOY** (oder **BUILD PACKAGE**, dann **DEPLOY NEW FILES**). Classic erzeugt `*_P.pak` (V8B, Zlib, Mount `../../../`), IoStore erzeugt `*_P.utoc`/`.ucas` über `retoc`.
4. Die App prüft das Paket (eingebauter PakReader, bei Classic zusätzlich `repak`, falls installiert), sichert geänderte Originale im Workspace und verweigert das Überschreiben vorhandener Dateien im Paks-Ordner.
5. Starte deinen lokalen 14.60-Testbuild und prüfe das Item im Inventar/Locker: Modell, Icon, Name, Beschreibung, Seltenheit und Werte (z. B. Schaden im Vergleich zum Original).
6. Wenn das Item nicht erscheint: Prüfe, ob die `*_P.pak` direkt im `Paks`-Ordner liegt, ob der Name mit `_P` endet, ob eine ältere Datei gleichen Namens vorhanden ist (wird nicht überschrieben), ob der Container zum Build passt und ob das Log/Manifest Fehler zeigt. Entferne die neue Datei wieder, um den Testbuild auf den Ausgangszustand zurückzusetzen.

### 9.1 Mod Tools (Runde B): Werte, Stats, Presets, Install/Rollback

Im Item-Studio-Unterbereich **MOD TOOLS** (vierter Schalter neben Items, Waffen, UAsset) liegen die neuen Werkzeuge:

- **Vollständiger Property-Editor (UAsset Workbench):** Alle Export-Gruppen und Property-Typen werden als Baum gezeigt, inklusive unbekannter Typen als editierbarer Hex-Wert. Bekannte Werte zeigen Bezeichnung und Einheit (z. B. `Damage`, `FireRate`, `Magazin`). Der Filter sucht in Name, Typ, Wert, Bezeichnung und Einheit. Vor dem Speichern zeigt die linke Karte die ausstehenden Änderungen (`PendingChangesSummary`). Jedes `SetValue` prüft den Wert per Read-back und macht bei Fehlern die Änderung rückgängig; die Meldung nennt Asset, Property und Wert.
- **Round-trip-Schutz:** Ein unverändertes Asset wird beim Speichern bytegleich kopiert (Baseline aller Companion-Dateien `.uasset/.uexp/.ubulk/.uptnl`) und danach mit `UAssetRoundTripGuard.VerifyStaged` geprüft. Jede Abweichung blockiert das Speichern mit Diff-Meldung. Bei geändertem Layout (split ↔ single) wird normal geschrieben.
- **usmap:** Unter **MAPPINGS (.USMAP)** bzw. im Mod-Tools-Feld lässt sich eine `.usmap` wählen; ohne Mappings bleibt der bisherige lesbare Modus aktiv.
- **Stat-Editor:** Wählt man ein WID-`.uasset`, liest OFMT `WeaponStatHandle` und löst die passende DataTable-Zeile auf (auch unversioniert mit usmap). Die Werte erscheinen als Tabelle und werden als editierbare Werte angeboten. **SAVE TABLE OVERRIDE** schreibt eine neue DataTable-Kopie (nie das Original) und prüft sie per Read-back. Fehlt Handle, Tabelle oder Zeile, kommt eine klare Meldung.
- **Presets:** `OP weapon` (Schaden, Feuerrate, Magazin, Reload, Streuung), `Infinite ammo` (Magazin, Reserve, Reload) und `Change rarity` (Seltenheit, Parameter z. B. `Legendary`). **APPLY PRESET / PREVIEW DIFF** zeigt die Änderungen vor dem Schreiben.
- **Massen-Bearbeitung:** Mehrere WID-Pfade (eine Zeile pro Pfad) mit einem Preset: **PREVIEW BATCH PRESET** zeigt die Änderungen je Asset, **BUILD + INSTALL BATCH** baut pro Asset ein eigenes Paket (`<ModName>_<WeaponId>`, `_P` und Ladereihenfolge automatisch) und installiert es, wenn ein Paks-Ordner gesetzt ist.
- **AssetRegistry-Suche und Referenz-Picker:** `AssetRegistry.bin` (Datei oder Paks-Ordner) wird direkt gelesen, ohne Pakete zu entpacken. Die Suche filtert nach Text; der Picker bietet Mesh, Material, Textur, Sound und Weapon. Ein Eintrag lässt sich als Referenz in eine Ziel-Property tauschen (**SWAP REFERENCE**, mit Read-back; das Original bleibt unangetastet).
- **Ein-Klick:** **ONE-CLICK BUILD + INSTALL** lädt das Item, wendet Preset/Änderungen an, baut das Paket mit `_P`, optionaler Ladereihenfolge (`pakchunk<n>_<Name>_P`) und installiert es. OFMT nimmt eine vorhandene `.sig` aus dem Paks-Ordner, benennt sie passend um, legt ein Backup an und schreibt ein Manifest. **UNINSTALL / ROLLBACK** entfernt die installierten Dateien und stellt Backups wieder her (Hash-Schutz, falls Dateien nachträglich geändert wurden).
- **Preflight vor dem Packen:** Mod-Name mit `_P`, kein leerer Mod, Staging-Layout `FortniteGame/Content/...`, Engine-Version (4.26), Mappings lesbar, gestagte Assets lesbar und Referenzen vorhanden. Bei einem Fehler wird nichts gepackt.
- **Packer:** Standard ist der eingebaute Classic-Packer (V8B, Zlib, Mount `../../../`), optional mit `repak`-Gegenprüfung. Ist unter **SETTINGS → PATHS & TOOLS** ein `UnrealPak.exe` (UE 4.26) gesetzt, wird stattdessen UnrealPak benutzt und das Ergebnis mit dem eingebauten PakReader gelesen. Ist kein Pfad gesetzt, bleibt der eingebaute Packer aktiv.
- **CLI:** `mod help` zeigt `stat show/set`, `preset list/apply`, `batch` (mit `--build`), `registry`, `refs`, `preflight`, `install`, `uninstall` und `oneclick`. `weapons build` kennt zusätzlich `--load-order` und `--unrealpak`.

Nicht in der App/CLI enthalten (bewusst offen): Locres-Editor, eigener DDS-Textur-Editor mit Normal-Flip und 3D-Vorschau. Der Raw-Asset-Editor unterstützt weiterhin PNG/TGA/JPG/BMP sowie Sound-Vorschau für PCM-WAV.

---

## 10. CLI-Überblick

```text
items scan <fileOrFolder> [--json <file>]
items inspect <file.uasset>
items viewport <fileOrFolder> [--item <id>] [--json <file>]
items build <fileOrFolder> [--item <id>] [--item-json <file.json>]
            [--set <[Role.]Property=Value> ...] [--replace-item <idOrFile> | --replace-custom <file.uasset>]
            [--edited-wid <file.uasset>] [--edited-table <file.uasset>]
            [--name <modName>] [--out <workspaceDir>] [--container classic|iostore]
            [--build-folder <path>] [--paks <PaksFolder>]
items export-model <file.uasset|folder|model> [--item <id>] [--out <dir>]
items descriptions <assetOrFolder> [--out <descriptions.json>] [--install]
items create-table <item.uasset> --out <table.uasset> [--name <Table>] [--row-struct <Struct>]
                   [--row <rowName>] [--no-schema] [--no-link] [--link-out <itemCopy.uasset>]
                   [--single|--split] [--overwrite]
items link-table <item.uasset> <table.uasset> <rowName> --out <linkedItem.uasset>
                 [--handle <name>] [--package <folderOrPackage>] [--new-handle]
                 [--single|--split] [--overwrite]
items cook [--project <file.uproject>] [--editor <UnrealEditor-Cmd.exe>] [--staging <dir>]
           [--name <modName>] [--container classic|iostore] [--paks <folder>] [--deploy]
           [--timeout <minutes>] [--json <file>] [--dry-run] [--no-iterate] [--platform <name>]
items pak-info|pak-list|pak-extract|pak-pack|pak-verify ...
items retoc-info|retoc-list|retoc-verify|retoc-to-legacy|retoc-to-zen ...
retoc info|pack|unpack|to-legacy|to-zen ...          (native Classic-.pak-Engine + retoc-Integration für IoStore/Zen)
raw info|list|cook|library ...                       (Raw-Assets-Editor, Cooking-Pipeline, gekochte Bibliothek)
items open-uassetgui <file.uasset>
items fmodel [path]
asset create-table --out <new.uasset> [--name <TableName>] [--row-struct <Struct>] [--first-row <rowName>] [--no-schema] [--single|--split] [--overwrite]
asset tree|set|replace-references|copy-node|paste-node|patch-usmap|usmap-info ...   (Workbench; Details: asset help)
asset export-csv|import-csv|export-table-json|import-table-json|validate-table|rename-column|delete-column|rename-row|duplicate-row ...
asset diff|replace-references-folder|usmap-compare|usmap-check ...   (Diff, Batch und .usmap-Werkzeuge)
selftest [--json <report.json>] [--keep]
asset ...   (Asset Library, Workbench, DataTable- und Typbefehle; --map-overrides global, --hide-readonly bei tree)
```

Alle Pfadoptionen fallen auf die globalen Einstellungen zurück. Fehlt ein Pfad, nennt die CLI das betroffene Feld unter **Settings → PATHS & TOOLS**.

---

## 11. Fehlerbehebung

| Meldung / Problem | Ursache | Lösung |
|---|---|---|
| `Unreal Editor executable (UnrealEditor-Cmd.exe) was not found` | Kein Editor eingetragen oder Pfad falsch | **SETTINGS → PATHS & TOOLS → UNREAL EDITOR** setzen (Datei oder Engine-Ordner) |
| `No Unreal project (.uproject) is configured` | Projekt fehlt | **UNREAL PROJECT** auf die `.uproject` setzen |
| `The Unreal project has no Content folder` | Projektordner enthält kein `Content` | Assets in Unreal Editor importieren oder Projekt prüfen |
| `Unreal cook failed with exit code …` | Unreal-Cook-Fehler | `cook.log` öffnen; letzte Ausgabezeilen stehen in der Meldung |
| `Unreal cook timed out` | Cook dauerte länger als das Limit | Log prüfen oder `--timeout` erhöhen |
| `no cooked Content folder was found` | Cook endete mit 0, aber kein `Saved/Cooked/.../Content` | Projektname/Plattform prüfen, Log öffnen |
| `Choose a Paks folder in Settings → PATHS & TOOLS → PAKS FOLDER` | Deploy ohne Paks-Ordner | **PAKS FOLDER** setzen oder `--paks` angeben |
| `Not saved: path not found for …` | Eingetragener Pfad existiert nicht | Pfad korrigieren oder Feld leeren (Auto-Erkennung) |
| `retoc was not found` | IoStore/Zen gewählt, aber `retoc.exe` fehlt | **RETOC.EXE** setzen oder Classic-`.pak` wählen (nativ, ohne retoc) |
| `Unreal imported no object` / Import-Schritt schlägt fehl | Python-Plugin fehlt oder Quelldatei nicht importierbar | Python Editor Script Plugin + Editor Scripting Utilities im `.uproject` aktivieren; import.log prüfen |
| `Cooking finished, but no cooked .uasset was found` | Asset landete nicht unter `/Game/OFMTCooked` oder Cook hat es nicht erfasst | Import-Log und Cook-Log prüfen; Projekt-Content und Pfad `/Game/OFMTCooked` kontrollieren |
| `Raw asset … is no longer in the raw library` | Roh-Asset wurde aus der Bibliothek gelöscht/verschoben | In **Raw Assets / Cooking** neu kochen und in Item Studio erneut einsetzen |
| DataTable-Link schlägt fehl | Tabelle/Zeile/Handle fehlt oder Originalpfad gewählt | Tabelle und Zeile prüfen; neues Ausgabeziel für die verknüpfte Kopie wählen |
| Item im Testbuild nicht sichtbar | Paket nicht im Paks-Ordner, falscher Name/Container oder Konflikt | Siehe Abschnitt 9, Schritt 6 |

---

## 12. Was geprüft ist und was nicht

**Geprüft (Linux-Entwicklungsumgebung):**

- Build von CLI und App-Stub (WinUI-Referenzen, XAML-Struktur, Code-Behind-Kompilierung); XAML-XML-Wohlgeformtheit.
- Neue Runde: `RawCookingAndRetocTests` (19 Tests) für Textur-/Sound-/Mesh-Editor inkl. JPG/TGA-Formaterkennung, Import-Skript mit echten UE-Property-Namen, Cooking-Schritte mit Fake-Runnern inkl. Blender, Validierung inkl. PSA-Ablehnung, Abbruch, Raw-Asset-Einsetzen in Staging/Manifest/Pak, fehlende Dateien, native Classic-`.pak`-Retoc-Pfade, Retoc-Ausgabepfad und IoStore-Version, IoStore-Fehler ohne retoc, Zwei-Tab-Zuordnung und XAML-/Code-Behind-Verdrahtung.
- Unit- und Integrationstests für Cooking-Kommandozeile, Fehlerfälle mit injizierbarem Prozess-Runner, Staging/Pak/Deploy mit Fake-Cook-Ausgabe, Pfad-Settings, DataTable-Schema/Anlage/Verknüpfung, Beschreibungs-Extraktion, UI-Settings-Logik, UAsset-Workbench (Editieren, Speichern, DataTables, JSON, neue Typen, Replace all references, Map-Overrides, Zwischenablage, Undo/Redo, Container-Baum, `.usmap`-Patcher, freundliche Fehler, große Tabelle 120×3) und Quell-Asserts für die App-Verdrahtung.
- **Gesamtsuite (17.12.2026):** **349 bestanden, 0 fehlgeschlagen, 5 übersprungen (354 Tests)**. Die 5 übersprungenen `[AssimpFact]`-Tests brauchen den nativen Assimp-Loader (unter Linux nicht ladbar, unter Windows aktiv). Neu: `AllPropertyTypesTests` (4), `WeaponPropertyNameTests` (4), `CustomItemTests` (8), `WeaponStatsCoverageTests` (6, inkl. AthenaRangedWeapons/AthenaMeleeWeapons und saisonaler *RangedWeapons mit 164/78 Spalten) sowie die plattformunabhängigen `ProcessRunnerTests`.
- **Windows-Test-Checkliste:** `docs/WINDOWS_TEST_CHECKLIST.md` + `scripts/windows-test-checklist.ps1` für die PC-Punkte 1, 3, 4, 5; Legacy-Pfade in `docs/LEGACY_COMPATIBILITY.md`.
- Runde-8-Tests: `DataTableToolsTests` (CSV/JSON, Validierung, Spalten/Zeilen), `DiffBatchTests` (Diff, changed-only, Batch-Replace), `UiLogicTests` (Expansion, Undo-Historie, Auswahl/Clipboard-Ziel, Filter, Refresh-Pläne), `HardeningTests` (kaputte/abgeschnittene Assets, Zähler, UTF-8, Tiefe, Pfad-Ausbruch, Fuzz), `PerformanceTests` (1.000/5.000 Zeilen × 13 Spalten), `PropertyTypeCatalogTests`, `RealisticFixtureTests` (Map/Struct/SoftObjectPath/FieldPath/Delegate/RawStruct/StringTableEntry/AssetObject), `UsmapToolsTests` (synthetische Mappings, Vergleich, Asset-Prüfung), `UndoDeltaTests`.
- Marken-/Migrations-Tests: `BrandingAndMigrationTests` prüft OFMT-Branding in App, CLI, Manifest, Solution und Settings-Pfad, die Übernahme aus `OnyxStudio` und dem älteren `S9Studio` (Settings, Tools, Workspaces, kein Überschreiben, Cache-Skip, Marker/Retry), den `OFMT_*`/`ONYXSTUDIO_*`-Env-Fallback und das Lesen/Umbenennen alter `.onyxraw.json`-Sidecars.
- CLI-Läufe mit Fixtures: `selftest` (16/16, inkl. CSV/JSON-Import/-Export, Validierung, Diff, Batch-Replace, `.usmap`-Vergleich/-Prüfung und Guard-Fehlerfälle), `items cook --dry-run`, `items descriptions`, `items create-table`, `items link-table`, `items build`, `asset`-Befehle.
- Gerenderte OFMT-Vorschauen unter `docs/screenshots/` (keine echten App-Screenshots; Renderer unter `tools/screenshot-renderer/`).
- Windows-Schnelltest `scripts\windows-smoke.ps1`/`.cmd`: nur per Quell-/Testprüfung validiert (nicht unter echtem Windows ausgeführt).

**Nicht geprüft (braucht Windows/Unreal/Fortnite):**

- Echte WinUI-App, Dateiauswahl-Dialoge, echtes Windows-Clipboard, Tastaturereignisse, WebView2-Viewport, visuelle Darstellung der neuen Toolbar/Container-Ansicht und der Skalierung.
- Echter Lauf von `UnrealEditor-Cmd.exe -run=Cook` und echtes Laden gekochter/gespeicherter Assets in Fortnite 14.60.
- Echter Deploy in einen 14.60-Testbuild und Verhalten neu erzeugter DataTables im echten Client.
- Echte 14.60-Assets und echte große `.usmap`-Dateien des Nutzers (nur synthetische Fixtures und eine minimale `.usmap` getestet).
- UAssetAPI-Verhalten bei bekanntem Struct-Typ mit falscher RawStruct-Byte-Länge und bei UE5-`SoftObjectPathList` (dokumentierte Einschränkungen).
- Windows-Schnelltest unter echter Windows-PowerShell (nur Syntax/Quell-Asserts geprüft).

Details und Grenzen der Workbench: `docs\UASSET_WORKBENCH_FEATURES.md`; Windows-Test: `docs\WINDOWS_SMOKE_TEST.md`; Fehlerhilfe: `docs\TROUBLESHOOTING.md`.

---

## 13. Runde C: eingebettete Tools und Research-Features

### 13.1 Eingebettete Werkzeuge und Setup

- **repak 0.2.3** und **retoc 0.1.5** (Windows x64) liegen als gzip-komprimierte Embedded Resources in `src/Ofmt.Weapons/EmbeddedTools/`. Beim ersten Bedarf extrahiert OFMT sie mit SHA-256-Prüfung nach `Tools` neben der Executable (Fallback `%LOCALAPPDATA%\OFMT\Tools`) und legt die Lizenztexte (`repak-LICENSE-MIT.txt`, `repak-LICENSE-APACHE.txt`, `retoc-LICENSE-MIT.txt`) daneben. Manuell gesetzter Pfad, Env-Variable oder PATH bleibt zuerst.
- **Nicht gebündelt:** UnrealPak, Blender, UE-Python, vgmstream-cli und `oo2core_9_win64.dll`. OFMT sucht sie automatisch (Game-/UE-Installation, `OFMT_UE_ROOT`/`UE4_ROOT`, `OFMT_FORTNITE_PATH`/`FORTNITE_PATH`, `OFMT_BLENDER`, `PATH`, Programmordner) und nennt sonst klare Einrichtungshinweise inklusive Download-Link. Alte `ONYXSTUDIO_*`-Variablen werden als Fallback gelesen.
- **UAssetAPI** ist als Quellcode fest eingebaut; die neuen Dienste basieren darauf (keine optionalen externen DLLs).
- CLI: `mod tools list`, `mod tools extract [--dir <Ordner>]`, `mod tools locate`, `mod tools setup`.

### 13.2 AssetRegistry.bin und .fbkp

- `mod registry <AssetRegistry.bin|Ordner|.fbkp> [--query <text>] [--max <n>]` sucht weiterhin direkt im Registry-Binärscan.
- `.fbkp`-Dateien (FModel-Pfadlisten, LZ4-Frame-komprimiert oder unkomprimiert) sowie JSON-/Text-Pfadlisten werden gelesen; FModel-Pfade `FortniteGame/Content/...` werden auf `/Game/...` normalisiert.

### 13.3 Locres bearbeiten

- `mod locres show <datei.locres> [--query <text>] [--max <n>]` liest Locres v0–v3 (Legacy, Compact, Optimized CRC32/CityHash64), zeigt Namespace::Key = Text.
- `mod locres set <datei.locres> --key <Namespace::Key|Key> --value <text> --out <datei.locres> [--overwrite]` schreibt eine geprüfte Kopie (Read-back-Vergleich), Schlüssel und Hashes bleiben erhalten; das Original bleibt unangetastet.

### 13.4 DataTable-Grid

- `mod table show <table.uasset> [--row <name>] [--usmap <datei>]` zeigt Spalten und Zeilen.
- `mod table set <table.uasset> --row <name> --col <spalte> --value <text> --out <table.uasset> [--single|--split] [--overwrite]` ändert eine Zelle über `UAssetWorkbench.SetValue` und prüft die Kopie per Read-back.

### 13.5 Textur-Editor und Normal-Flip

- `mod texture info <datei>` und `mod texture <in> <out> [--normal-flip] [--overwrite]`: PNG/TGA/JPG/BMP/DDS rein und raus; `--normal-flip` negiert den grünen Kanal (DirectX ↔ OpenGL). Der Raw-Asset-Editor unterstützt jetzt auch `.dds`.

### 13.6 Sound

- Der Raw-Asset-Editor spielt WAV/OGG/MP3/FLAC ab und ersetzt Sounds mit Backup (`.ofmtraw.bak`).
- `mod sound formats` listet Formate; `mod sound <in> <out.wav> [--vgmstream <pfad>]` kopiert WAV oder dekodiert WEM/ADPCM/FSB/BIKA/XMA/AT9 über ein optional gefundenes `vgmstream-cli` (nicht gebündelt) nach WAV.

### 13.7 Diff zwischen Assets oder Builds

- `mod diff <links> <rechts> [--ext .uasset] [--changed-only] [--filter <text>] [--usmap <datei>] [--json <datei>]`: zwei Dateien werden property-genau über `UAssetDiffService` verglichen, zwei Ordner per Größe + SHA-256 (Added/Removed/Changed).

### 13.8 Blender PSK/PSA → FBX und Cook-Queue

- `mod blender <mesh.psk> <out.fbx> [--psa <anim.psa>] [--blender <blender.exe>]`: Blender-CLI-Skript importiert PSK und optional PSA, exportiert Armature/Mesh mit Skinning und gebackener Animation als FBX. Das Skript probiert beide gängigen PSK/PSA-Addon-Operatoren (`import_scene.psk/psa` und `psk/psa.import_file`).
- Die Raw-Cook-Pipeline akzeptiert PSA-Dateien, wenn eine gleichnamige PSK-Datei existiert (gemeinsamer FBX-Export); verwaiste PSA-Dateien werden weiterhin mit klarer Meldung abgelehnt.
- `mod cookqueue <rawFolder> --out <workspace> --project <uproject> --editor <UnrealEditor-Cmd.exe> [--blender <blender.exe>] [--paks <PaksFolder>] [--name <modName>] [--container classic|iostore] [--deploy]`: kocht jedes Asset in einem eigenen Staging-Lauf; ein Fehler stoppt die Queue nicht.

### 13.9 Physik-Assets aus JSON (JsonAsAsset-Idee)

- `mod physics <physics.json> --out <ordner> [--editor <UnrealEditor-Cmd.exe> --project <uproject>]`: JSON mit `name`, `packagePath`, `skeletalMesh`, `bodies` (Bone, Masse, Radius, Länge) und `constraints` (Bone1/Bone2, Limits) wird validiert und als Unreal-Python-Skript (`PhysicsAssetFactory`) erzeugt; mit Editor + Projekt wird es sofort ausgeführt.
- Hinweis: Das Skript legt das PhysicsAsset an und loggt die Body-/Constraint-Spezifikation; die vollständige Body-Anlage über UE-Python ist je nach UE-Version eingeschränkt und bleibt im Unreal Editor zu prüfen.

### 13.10 Fortnite-/Retrac-Ordner und direkte Installation

- `mod fortnite detect [--root <FortniteGame-Ordner|Paks-Ordner>]` erkennt Installation (`OFMT_FORTNITE_PATH`/`FORTNITE_PATH`, Epic-Standardordner, `C:\Fortnite`, LocalAppData), Paks-Ordner, Executable, Oodle-DLL und Retrac-Mods-Ordner (`OFMT_FORTNITE_PATH`/`FORTNITE_PATH`, `OFMT_RETRAC_MODS`/`RETRAC_MODS_PATH`, `Retrac\Mods`, `Paks\Retrac`, `%LOCALAPPDATA%\Retrac\Mods`).
- `mod fortnite install <baseName> <pak-Dateien...> [--retrac] [--root <pfad>] [--sig <datei>] [--backup-root <ordner>] [--no-overwrite]` installiert direkt in Paks oder Retrac-Mods mit Konfliktprüfung, Backup und Manifest.
- `mod fortnite uninstall <baseName> [--retrac] [--root <pfad>] [--backup-root <ordner>] [--force]` entfernt die Mod und stellt Backups wieder her.
- In der App (Mod Tools → Research Tools) gibt es Buttons **DETECT FORTNITE**, **USE PAKS FOLDER**, **USE RETRAC MODS**, die den Installationsordner direkt in das Paks-Feld übernehmen.

### 13.11 3D-Vorschau

- Die bestehende Modell-Vorschau/Inspektion bleibt unverändert. Eine neue 3D-Vorschau für statische Meshes wurde bewusst nicht zusätzlich gebaut (Risiko/Nutzen in dieser Runde).

### 13.12 UI und Tests

- Mod Tools enthält eine neue Karte **RESEARCH TOOLS** mit eingebetteten Tools, Locres-Suche/Edit, DataTable-Grid, Textur-Editor/Normal-Flip, Diff, Fortnite/Retrac-Erkennung, Blender PSK/PSA-Konvertierung und Physik-JSON.
- Neue Testklasse `RoundCTests`: eingebettete Binaries/Lizenzen + SHA-256, Tool-Auto-Erkennung, Locres v0–v3 Roundtrip/Edit/Read-back, `.fbkp` (plain/LZ4/JSON), DataTable-Grid-Zelledit, Textur PNG↔DDS + Normal-Flip, Sound-WAV/Replace/vgmstream-Hinweis, Build-/Asset-Diff, Blender-CLI mit PSA und Fake-Runner, Cook-Queue mit Teilfehler, Physik-JSON, Fortnite-Erkennung + Install/Rollback in Paks und Retrac.
