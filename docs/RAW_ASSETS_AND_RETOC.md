# Onyx Studio – Raw Assets / Cooking, Editor und retoc

Diese Runde bündelt Onyx Studio in zwei Haupttabs und ergänzt den Koch- und Roh-Asset-Workflow nach UFMT-Vorbild.

## 1. Zwei Haupttabs

| Tab | Inhalt |
|---|---|
| **Item Modding** | Library, Item Studio und UAsset Workbench als Unternavigation. Alle bisherigen Item-Modding-Werkzeuge, DataTables, Properties, Batch-/Diff-Funktionen und Build/Deploy bleiben erhalten. Im **BUILD & DEPLOY**-Bereich gibt es zusätzlich die Karte **COOKED RAW ASSETS (MERGE INTO THIS ITEM MOD)**. |
| **Raw Assets / Cooking** | Roh-Assets bearbeiten (Texturen, Sounds, Meshes), UFMT-artige Cooking-Pipeline mit sichtbaren Schritten/Log/Abbruch, retoc-Panel und gekochte Raw-Bibliothek mit **ADD TO ITEM MOD**. |

Der zuletzt geöffnete Workspace wird weiter gespeichert (`Ui.LastWorkspace`); `RawCooking` ist ein eigener Workspace und wird auch als Standard-Workspace angeboten. Die Unternavigation im Item-Modding-Tab bleibt als schwebende Leiste unter der Topbar sichtbar.

## 2. Raw-Asset-Editor

Unterstützte Rohquellen (Ordner **RAW ASSETS FOLDER**, gleiche Liste wie im Dateidialog):

- **Texturen:** `.png`, `.tga`, `.jpg`, `.jpeg`, `.bmp`
- **Sounds:** `.wav`, `.ogg`, `.mp3`, `.flac` (Wellenform/Dauer wird für PCM-WAV gelesen)
- **Meshes:** `.fbx`, `.obj`, `.psk`, `.gltf`, `.glb` (Vertex-/Dreiecks-/Material-/Bounds-Statistik für OBJ)

Andere Dateien werden ignoriert. `.psa`-Animationsdateien werden beim Cooken mit klarer Meldung abgelehnt: Onyx erzeugt noch keine AnimSequence-/AnimMontage-Assets.

Jede Datei bekommt beim Speichern einen Sidecar `<datei>.onyxraw.json` mit dem Schema `onyxstudio.raw-asset/1`. Dort stehen die Importeinstellungen, die der generierte Python-Import während des Cookings über die echten UE4.26-Python-Properties setzt und anschließend per Readback prüft:

- **Textur:** Breite, Höhe, Dateiformat (PNG/TGA/JPG), Kompression (`compression_settings`, Tokens `TC_*`), Filter (`filter`, `TF_*`), Mip-Generierung (`mip_gen_settings`, `TMGS_*`), Texture-Gruppe (`lod_group`, `TEXTUREGROUP_*`), `srgb`, `lod_bias`, `never_stream`. **SAVE RAW ASSET** skaliert das Bild über ImageMagick, schreibt es im gewählten Format, legt eine Vorschau an und speichert den Sidecar. **CHOOSE REPLACEMENT…** ersetzt das Bild beim Speichern.
- **Sound:** Wellenform (128 Peaks als Textdarstellung), Dauer, Samplerate, Kanäle, Bittiefe; Lautstärke (`volume`), Pitch (`pitch`), Looping (`looping`), Ladeverhalten (`loading_behavior`, echte UE-Enum-Werte `INHERITED`, `RETAIN_ON_LOAD`, `PRIME_ON_LOAD`, `LOAD_ON_DEMAND`, `FORCE_INLINE`). Abspielen über den eingebetteten Player (PLAY/STOP). Ersetzen kopiert die neue Datei und sichert das Original als `<datei>.onyxraw.bak`. Eine eigene Sound-Kompressionsart gibt es nicht: UE4.26 setzt sie nicht als simples Asset-Property im Python-Import, deshalb wird sie nicht als Editorfeld angeboten.
- **Mesh:** Import-Scale (`import_uniform_scale`), Combine-Meshes (`combine_meshes`), Materialien importieren (`import_materials`), Kollision (`collision_trace_flag`: `SimpleAndComplex`, `UseSimpleAsComplex`, `UseComplexAsSimple`) und Lightmap-UVs (`generate_lightmap_u_vs`); bei OBJ zusätzlich Vertices, Dreiecke, Materialien und Bounds. **PSK** wird per Blender als FBX konvertiert und als skeletal Mesh importiert (benötigt das PSK-Add-on in Blender; im echten UE-Cook ungeprüft).

**Speicherverhalten:** Texturen werden beim Speichern immer neu geschrieben, weil Größe/Format angewendet werden. Ändert sich die Endung (z. B. PNG → TGA), wird die alte Datei samt altem Sidecar entfernt und das Original als `<datei>.onyxraw.bak` gesichert. Sounds und Meshes werden bei reinen Eigenschaftsänderungen nicht angefasst; bei Ersetzung wird das Original als `.onyxraw.bak` gesichert und bei geänderter Endung unter der neuen Endung gespeichert. Die Vorschau liegt unter `%LOCALAPPDATA%\OnyxStudio\previews`.

## 3. Cooking-Pipeline (UFMT-Vorbild)

Schritte in der Oberfläche und im Fortschritt:

1. **Validate paths & raw assets** – prüft Editor, Projekt, `Content`-Ordner, Blender (nur bei `.psk`), den Raw-Ordner, doppelte Asset-Namen und lehnt `.psa` mit klarer Meldung ab.
2. **Prepare staging & import script** – kopiert Rohdateien und Sidecars nach `<Staging>/RawCook/<Name>_<Zeit>/Prepared/Imports`, schreibt `onyx_import_plan.json`.
3. **Blender PSK → FBX** – ruft `blender.exe --background --python onyx_blender_convert.py -- <quelle> <ziel.fbx>` auf (benötigt das PSK-Blender-Add-on wie UFMT). Ohne PSK wird der Schritt übersprungen.
4. **Unreal Python import into project** – startet `UnrealEditor-Cmd.exe "<Projekt.uproject>" -run=PythonScriptCommandlet -script="<Prepared>/onyx_import_assets.py" -NullRHI -NoWindow -Silent`. Das Skript importiert alle Assets nach `/Game/OnyxCooked/{Textures|Sounds|Meshes}` und setzt die Sidecar-Eigenschaften. Enum-Tokens werden unabhängig von Groß-/Kleinschreibung gegen die echten UE-Enum-Namen aufgelöst. Schlägt eine Property fehl oder weicht der Readback ab, bricht der Import mit einer klaren Fehlermeldung ab (keine stillen Warnungen). Das Projekt muss das **Python Editor Script Plugin** aktiviert haben.
5. **Unreal cook & package** – nutzt den bestehenden `UnrealCookService` (`-run=Cook -TargetPlatform=WindowsNoEditor -unversioned -iterate -NullRHI -NoWindow -Silent`), stagt das gekochte Content und packt Classic-`.pak` oder IoStore.
6. **Collect cooked assets into library** – kopiert nur die gekochten Paketdateien der importierten Raw-Assets (`.uasset`, `.uexp`, ggf. `.ubulk`/`.uptnl`) nach `<Staging>/RawAssetLibrary/packages/<Id>/...` und aktualisiert `raw-library.json`.

**Abbrechen:** CANCEL bricht den laufenden Prozess ab; der aktuelle Schritt wird als `CANCELED` markiert, bereits vorbereitete Dateien bleiben im Staging-Ordner. Fehler markieren den betroffenen Schritt als `FAILED` und nennen Logzeilen.

**Wichtig:** Das Cook-Ergebnis wird nicht automatisch ins Spiel kopiert. Deploy passiert nur mit **Deploy package to Paks folder after cooking** bzw. `--deploy` oder später über den Item-Mod-Deploy.

### CLI

```powershell
raw info <datei> [--json <datei>]        # Metadaten, Wellenform, Sidecar-Eigenschaften
raw list <ordner>
raw cook <rawOrdner> [--editor <exe>] [--project <.uproject>] [--blender <exe>]
         [--staging <dir>] [--paks <ordner>] [--name <modName>] [--container classic|iostore]
         [--platform WindowsNoEditor] [--deploy] [--timeout <min>] [--json <datei>]
raw library [--staging <dir>]
```

## 4. Fertiges Raw-Asset in einen Item-Mod einsetzen

1. Im Tab **Raw Assets / Cooking** links in **COOKED RAW LIBRARY** ein Asset wählen und **ADD TO ITEM MOD** drücken (oder in **Item Modding → Item Studio → BUILD & DEPLOY** unter **COOKED RAW ASSETS** das Asset wählen und **INSERT** drücken).
2. Der Wechsel zu Item Studio erfolgt automatisch; die Statuszeile und der Aktivitätslog melden klar, was hinzugefügt wurde (`RAW ASSET INSERTED: …`). Die Karte listet alle eingesetzten Assets mit **REMOVE**.
3. **BUILD PACKAGE** (oder Build & Deploy) baut den Mod wie bisher. `WeaponModBuilder` kopiert die gekochten Paketdateien nach `Staging/FortniteGame/Content/OnyxCooked/...`, nimmt sie ins `manifest.json` unter `insertedRawAssets` (mit SHA-256) auf, ergänzt eine Änderungszeile `[Raw asset]` und packt sie ins `.pak`/IoStore-Paket. Fehlt eine Datei, bricht der Build vor dem Schreiben eines Pakets mit klarer Meldung ab.

**Grenze:** Onyx Studio schreibt die Referenzen des Ziel-Items nicht automatisch um. Das eingesetzte Asset liegt als eigenes Paket unter `/Game/OnyxCooked/...` im Mod und muss im editierten Item, in einer DataTable oder über ein Custom-Asset referenziert werden. Die Verifikation im echten 14.60-Client steht aus.

## 5. retoc im Programm

`OnyxStudio.Runtime.Retoc.RetocEngine` vereinheitlicht Container-Funktionen hinter einer API mit Fortschritt (`RetocProgress`) und Ergebnistyp (`RetocOperationResult`). **retoc selbst ist ein externes Tool und wird nicht mit Onyx ausgeliefert**; für IoStore/Zen muss `retoc.exe` vorhanden sein:

| Funktion | Ausführung |
|---|---|
| Classic `.pak` packen | **Nativ** über eingebauten `PakBuilder` (`PakPackService.CreateClassicPak`), inkl. Prüfung mit eingebautem `PakReader`. Kein retoc nötig. |
| Classic `.pak` entpacken | **Nativ** über eingebauten `PakReader` (`PakToolService.ExtractPak`). Kein retoc nötig. |
| Classic `.pak` prüfen/auflisten | **Nativ** (`PakToolService.ReadPak`/`ListPak`). |
| `to-legacy` | `.pak` wird nativ entpackt; IoStore (`.utoc`/Paks-Ordner) über retoc `to-legacy`, danach Extraktion der Legacy-Paks mit dem eingebauten Reader. |
| `to-zen` | Über retoc `to-zen --version <version>`. |
| IoStore packen (`pack --container iostore`) | Über retoc `to-zen` + retoc-Prüfung (`IoStorePackService`). |
| IoStore entpacken (`unpack <datei.utoc>`) | retoc `to-legacy` + native Extraktion. |
| IoStore inspizieren | retoc `info`. |

Fehlt `retoc.exe` (konfiguriert über **RETOC.EXE**, `--retoc` oder PATH), schlägt nur der IoStore-/Zen-Teil mit klarer Meldung inklusive Download-Link (`https://github.com/trumank/retoc/releases`) und Hinweis auf das native Classic-`.pak` fehl. Classic-`.pak` funktioniert ohne retoc. Ein `--version`-Wert wird an `to-zen`/`to-legacy` und an das IoStore-Packen weitergegeben. Beim IoStore-Entpacken wird das temporäre Legacy-Verzeichnis nach der Extraktion wieder gelöscht.

### CLI

```powershell
retoc info <datei.pak|datei.utoc>
retoc pack <stagingOrdner> <ausgabeOrdner> [--name <basis>] [--container classic|iostore] [--version UE4_26]
retoc unpack <datei.pak|datei.utoc> <ausgabeOrdner> [--version UE4_26]
retoc to-legacy <eingabeOrdnerOderUtoc> <ausgabeOrdner> [--version UE4_26] [--filter <x>] [--shaders]
retoc to-zen <stagingOrdner> <ausgabe.utoc> [--version UE4_26]
```

Die bisherigen Befehle `items retoc …` bleiben erhalten. In der App liegen die vier Operationen **PACK / UNPACK / TO LEGACY / TO ZEN** als Karte **RETOC ENGINE** im Raw-Assets-Tab; Status und Log werden live aktualisiert.

## 6. Testbarkeit und Architektur

- `src/OnyxStudio.Runtime/Cooking`: `RawAssetEditor`, `RawAssetCookPipeline`, `RawImportScriptBuilder`, `RawCookedLibraryStore` (Ziel `net10.0`, ohne WinUI/Unreal-Abhängigkeit).
- `src/OnyxStudio.Runtime/Retoc/RetocEngine.cs`: native Classic-Pak-Pfade + retoc-Integration für IoStore/Zen (externes `retoc.exe`).
- `src/OnyxStudio.AppLogic`: `WorkspaceTabs` (Zwei-Tab-Zuordnung) und `RawAssetUi` (Editor-Optionen, Wellenform-Text, Retoc-Ausgabepfad-Auflösung).
- `OnyxStudio.Weapons`: `WeaponModRequest.RawAssets` / `RawAssetInsertion`, Staging und Manifest-Erweiterung in `WeaponModBuilder`.
- `OnyxStudio.App`: `RawCookingViewModel` und die Oberfläche in `MainWindow.xaml`/`.xaml.cs`; Item-Studio-ViewModel hält `CookedRawAssets`/`InsertedRawAssets`.
- Tests: `tests/OnyxStudio.Tests/RawCookingAndRetocTests.cs` (19 Tests) deckt Editor-Roundtrips (Textur, JPG/TGA-Formaterkennung, Sound, Mesh), Import-Skript mit echten UE-Property-Namen, Pipeline-Schritte mit Fake-Runnern, Blender-Pfad, Validierungsfehler inkl. PSA-Ablehnung, Abbruch, Raw-Asset-Einsetzen in Staging/Manifest/Pak, fehlende Dateien, Retoc-Ausgabepfad, IoStore-Versionsargument und Retoc nativ/fehlendes retoc ab.
