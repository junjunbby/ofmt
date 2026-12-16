# Fehlerbehebung – Onyx Studio

**Stand:** 16.12.2026  
Jede Meldung in Onyx Studio soll **was passiert ist** und **was du tun kannst** nennen. Diese Seite ordnet die häufigsten Fälle ein.

---

## 1. Build, Start und Windows-Schnelltest

| Meldung / Problem | Was passiert ist | Was tun |
|---|---|---|
| `dotnet was not found on PATH` | Das Skript findet das .NET SDK nicht. | .NET 10 SDK von https://dotnet.microsoft.com/download installieren, ein neues Terminal öffnen und `dotnet --version` prüfen (muss `10.x` zeigen). |
| `dotnet build failed with exit code …` | Die Lösung ließ sich nicht bauen. | `artifacts\windows-smoke\build.log` öffnen; die erste Zeile mit `error` suchen. Häufig fehlt das Windows-SDK/WindowsAppSDK oder NuGet-Pakete konnten nicht geladen werden (Internet/Proxy prüfen). |
| `OnyxStudio.Cli.dll not found` | Der Build hat kein CLI-Ausgabeverzeichnis erzeugt. | Ohne `-SkipBuild` laufen lassen oder `dotnet build src\OnyxStudio.Cli\OnyxStudio.Cli.csproj -c Release` ausführen. |
| `OnyxStudio.App.exe was not found` | Die App-Ausgabe fehlt oder liegt in einem anderen Unterordner. | Build-Log prüfen; die App mit `dotnet run --project src\OnyxStudio.App\OnyxStudio.App.csproj -c Release` starten. |
| `No settings file yet` | Erster Start oder Datei gelöscht. | App starten, **SETTINGS → PATHS & TOOLS** ausfüllen, **SAVE SETTINGS** drücken. Die Datei liegt unter `%LOCALAPPDATA%\OnyxStudio\settings.json`. |
| `found … but it could not be parsed` | `settings.json` ist beschädigt. | In der App **SETTINGS** öffnen und **SAVE SETTINGS** drücken (schreibt die Datei neu) oder die Datei nach Sicherung löschen. |
| App startet nicht / Fenster leer | Meist fehlt WebView2 oder die Windows-App-Runtime. | Microsoft Edge WebView2 Evergreen Runtime installieren; Windows-Update prüfen; Build-Log lesen. |
| `items cook --dry-run` gibt Fehler | Unreal-Pfad oder `.uproject` fehlt. | In **SETTINGS → PATHS & TOOLS** UNREAL EDITOR (Datei oder Engine-Ordner) und UNREAL PROJECT setzen und speichern. Das ist vor der Einrichtung normal und im Schnelltest nur eine Warnung. |

---

## 2. UAsset Workbench – Öffnen und Speichern

| Meldung / Problem | Was passiert ist | Was tun |
|---|---|---|
| `empty` / `0 bytes` | Die Datei ist leer. | Datei erneut aus FModel exportieren oder eine andere Datei wählen; leere Dateien werden nicht als Asset behandelt. |
| `Could not read … very small` / `Raw data` | Die Datei ist zu klein oder kein gültiges UAsset (falsche Engine-Version, abgeschnitten, umbenannt). | Engine-Version prüfen (14.60 → `UE 4.26`), Datei erneut exportieren, Endung/Quelle prüfen. |
| `unrealistic name count` / `unrealistic import count` / `unrealistic export count` | Der Paket-Header nennt eine unplausible Zahl für eine so kleine Datei (beschädigt oder abgeschnitten). | Datei erneut aus FModel exportieren oder Original kopieren; nicht mit Gewalt öffnen. Die Prüfung läuft vor UAssetAPI, damit kein Speicher überläuft. |
| `name map entry … unrealistic length` / `extends past the end` / `invalid UTF-8 or UTF-16 text` | Die NameMap ist beschädigt (falsche Länge, abgeschnittener Eintrag oder kaputte Zeichen). | Datei erneut exportieren; prüfen, ob `.uasset` und `.uexp` zusammenpassen. |
| `nested deeper than 128 levels` | Der Property-Baum ist pathologisch tief verschachtelt. | Asset in UAssetGUI/JSON prüfen; wahrscheinlich beschädigt oder extrem ungewöhnlich. |
| `table offset … lies outside` / `negative … count` | Header-Offset zeigt aus der Datei heraus bzw. Zähler ist negativ. | Datei ist abgeschnitten/korrupt: neu exportieren. |
| `escapes the target folder` / `absolute or contains a drive/stream prefix` | Ein relativer Batch-/Importpfad würde den Zielordner verlassen (`..`, Laufwerk, absoluter Pfad). | Einfachen relativen Dateinamen verwenden; Batch-Zielordner getrennt vom Quellordner wählen. Nichts wurde außerhalb des Zielordners geschrieben. |
| `.umap` wird abgelehnt | Die Workbench parst und schreibt keine Levels. | `.umap` bleibt in UAssetGUI/Unreal. Nur `.uasset`/`.uexp` öffnen; eine `.umap` nicht einfach in `.uasset` umbenennen. |
| `.uexp` ohne `.uasset` | Zu einem Split-Export fehlt die Kopfdatei. | Immer das `.uasset` aus demselben Ordner öffnen; die passende `.uexp` wird automatisch geladen. |
| `only .uasset or .uexp files are supported` | Andere Dateiendung gewählt. | Passende `.uasset`/`.uexp` wählen. |
| Namen über 1024 Zeichen | NameMap-/FName-Grenze von UAssetAPI. | Kürzeren Namen verwenden. |
| Speichern schlägt fehl / Read-back schlägt fehl | UAssetAPI konnte die geschriebene Kopie nicht identisch einlesen. | Das Ziel ist nicht überschrieben; andere Engine-Version/Mappings prüfen, Problem-Asset mit `asset tree`/JSON vergleichen und ggf. extern in UAssetGUI bearbeiten. |
| Umlaute/Text kaputt nach Bearbeitung | Text-Property mit spezieller History (FormatText usw.) ist nur lesbar. | Solche Zeilen grau lassen (oder `HIDE READ-ONLY` nutzen); Bearbeitung über JSON-Export/Import oder UAssetGUI. |

Grundsatz: **SAVE COPY AS .UASSET** schreibt immer eine neue Datei und überschreibt die Quelle nicht. Originale und Split-Partner bleiben unberührt.

---

## 3. Typen, Map-Overrides, Replace, Clipboard

| Meldung / Problem | Was passiert ist | Was tun |
|---|---|---|
| `Map struct type override '…' is not valid` | Ein Override hat kein `=` oder ein Feld ist leer. | Format `MapPropertyName=KeyStruct:ValueStruct` verwenden, z. B. `Tracks=MovieSceneTrackIdentifier:MovieSceneTrackIdentifier`, `Ids=:LinearColor`. Pro Zeile ein Eintrag; `#`/`//` sind Kommentare. |
| Map wird leer/roh angezeigt | Ohne Schema kennt UAssetAPI die Struct-Typen der Map nicht. | Map-Override für die Property setzen (App: **EDIT MAP TYPE OVERRIDES…**, CLI: `--map-overrides`) und Asset neu öffnen. |
| `RawStruct`-Bytes führen zu fehlenden Folge-Properties | Bei einem *bekannten* Struct-Typ mit falscher Byte-Länge (z. B. `Guid` mit 4 Bytes) gerät UAssetAPI beim Lesen in den RawExport-Fallback und überspringt/verliert Folge-Properties. | Nur unbekannte Struct-Typen (`SmokeRawStruct`/`RawPayloadStruct` usw.) oder exakt die erwartete Byte-Länge verwenden. Im Zweifel vorher JSON exportieren und die Kopie mit Read-back prüfen. |
| `SoftObjectPathList`-Änderung nach Speichern weg | UAssetAPI speichert eine gemeinsame SoftObjectPathList nur für UE5-Pakete. In UE4-Assets ist die Listenbearbeitung nur in-memory gültig. | Bei UE4-Assets den SoftObjectPath-Wert direkt in der Property bearbeiten (die App tut das); gemeinsame Listen für UE5-Assets nutzen. |
| Replace: `old and new name are the same` / leer / zu lang | Ungültige Eingabe. | Unterschiedliche, nicht leere Namen bis 1024 Zeichen eingeben. |
| Replace ersetzt weniger als erwartet | Es werden nur `FName`-Vorkommen ersetzt, keine `FString`-Texte. | `FString`-Inhalte (z. B. Text-Property) direkt im Wert-Editor ändern bzw. JSON nutzen. |
| `Clipboard … not valid` / JSON-Fehler | Die Zwischenablage enthält kein gültiges Workbench-Entry-JSON (oder wurde extern verändert). | In der Workbench **COPY ENTRY** erneut ausführen und ohne Änderungen einfügen. |
| `The root of a DataTable export holds rows (structs)` | Eine normale Property sollte in die Wurzel einer DataTable geklebt werden. | Eine DataTable-Zeile kopieren (für die Wurzel) oder als Ziel eine Zeile/ein Struct/Array/Map auswählen. |
| `… expects a map entry` / Typkonflikt | Map-Eintrag und normale Property passen nicht zusammen. | Zum Eintrag die passende Map-Property auswählen; zum Feld eine normale Zielstruktur wählen. Nichts wurde verändert. |
| Undo/Redo nicht verfügbar | Noch keine Änderung bzw. keine Historie (max. 20 Schritte, pro Asset, nach Save/Reopen neu). | Erst eine Änderung machen; Grenze von 20 Schritten beachten. |
| `The undo delta path … no longer exists` | Ein Delta-Snapshot passt nicht mehr zum Baum (z. B. wenn externe Schritte die Struktur geändert haben). | Nichts wurde halb wiederhergestellt; das Asset als Kopie speichern und neu öffnen. Bei reproduzierbarem Ablauf bitte Schritte notieren. |
| CSV/JSON-Import: `missing column(s)` / `column(s) that are not in the DataTable` | Die importierte Tabelle ist unvollständig oder enthält neue Spalten ohne Erlaubnis. | Die vollständige exportierte CSV/JSON bearbeiten; neue Spalten mit `--add-columns` bzw. „Add missing columns“ zulassen. Das Asset blieb unverändert. |
| CSV/JSON-Import: `row(s) that are not in the DataTable` | Neue Zeilen wurden ohne Erlaubnis mitgeliefert. | `--create-rows` bzw. „Create missing rows“ aktivieren oder die Zeilen entfernen. Das Asset blieb unverändert. |
| `invalid cell(s)` / `duplicate row` / `duplicate column` / `invalid value` | Validierung hat doppelte Zeilen, doppelte/leere Spalten oder falsche Typen gefunden (z. B. Text in Float, falsches Hex, ungültiger Pfad/Delegate). | Meldung mit Zeile/Spalte befolgen; `asset validate-table` bzw. **VALIDATE DATATABLE** zeigt alle Probleme. Erst nach Korrektur importieren. |
| Diff zeigt keine Änderung, obwohl editiert wurde | Das geöffnete Asset wird mit seinem In-Memory-Stand verglichen; Filter oder **Only changed** kann Einträge ausblenden. | Filter leeren, **Only changed** ausschalten, mit derselben Datei bzw. gespeicherter Kopie vergleichen. |
| Batch-Replace: Datei `NoMatch` / `Failed` | `NoMatch`: alter Name kam in der Datei nicht vor (übersprungen). `Failed`: Datei nicht lesbar/ kein gültiges Asset oder Zielpfad-Konflikt. | Bei `Failed` Meldung pro Datei lesen (Pfad, Grund); Quellordner prüfen, Zielordner getrennt wählen und ohne `--overwrite` nicht in vorhandene Dateien schreiben. Andere Dateien wurden trotzdem verarbeitet. |
| `replace-references-folder`: Zielordner gleich Quellordner / Pfad-Ausbruch | Batch schreibt nie zurück in die Quelle und nie außerhalb des Zielordners. | Getrennten, neuen Zielordner (`--out`) wählen. |

---

## 4. `.usmap` patchen

| Meldung / Problem | Was passiert ist | Was tun |
|---|---|---|
| `concrete engine version` | Engine-Version fehlt/`UNKNOWN`. | Konkrete Version angeben, z. B. `--engine 4.26` oder `4.27`. |
| `already exists` / `--overwrite` fehlt | Zieldatei ist vorhanden und darf nicht überschrieben werden. | Anderen `--out`-Pfad wählen oder `--overwrite` setzen (bei In-place zusätzlich `--in-place`). |
| `--out` fehlt | In-place-Patch ohne ausdrückliche Erlaubnis. | `--out <kopie.usmap>` angeben oder bewusst `--in-place` (mit `--overwrite`) verwenden; dabei entsteht `<datei>.bak` (bei weiteren Läufen `.bak.1`, `.bak.2`, …; vorhandene Sicherungen werden nicht überschrieben). |
| `could not be read` / zu kurz | Die Datei ist keine gültige `.usmap` oder beschädigt. | Original prüfen; Ausgabekopie verwenden; `.bak` bzw. `.bak.N` bei In-place liegt daneben. |
| `.usmap`-Endung erwartet | Andere Datei gewählt. | Passende `.usmap` wählen. |
| Gepatchte Mappings werden im Client nicht akzeptiert | Version/Format passt nicht zum Asset oder die Mapping-Datei ist unvollständig. | Read-back mit `asset usmap-info` prüfen; nur Kopien patchen; Original-Mappings als Backup behalten. Echte 14.60-Mappings sind hier ungetestet. |
| `usmap-check`: nicht kompatibel / `Compatible false` | Die Versionen der `.usmap` passen nicht zum Paket-Header des Assets (oder unversioniertes Asset ohne konkrete UE4-Version in den Mappings). | Passende Mappings verwenden oder unversionierte Mappings zuerst mit `asset patch-usmap --engine 4.26` patchen; Meldung nennt Mapping- und Asset-Version. Exit-Code `2`. |
| `usmap-compare`: Unterschiede bei Namen/Enums/Schemas | Die beiden Mappings stammen aus verschiedenen Engine-Versionen oder Builds. | Versionen (`--json`) prüfen; die Ausgabe listet `+`/`-`/`~` je Eintrag und getrennte Versionsunterschiede. |

---

## 5. DataTables, Item Studio, Cooking und Deployment

| Meldung / Problem | Was passiert ist | Was tun |
|---|---|---|
| Große Tabelle wirkt langsam | Viele Zeilen/Spalten im Baum. | `EXPAND TREE WHEN AN ASSET OPENS` auf `Default` lassen, Filter nutzen, `HIDE READ-ONLY` aktivieren. Gemessen bis 5.000 Zeilen × 13 Spalten; Wertänderungen nutzen Delta-Undo-Snapshots, strukturelle Änderungen vollständige Snapshots. |
| DataTable-Link schlägt fehl | Tabelle/Zeile/Handle fehlt oder das Original wurde als Ziel gewählt. | Tabelle und Zeile prüfen; neues Ausgabeziel für die verknüpfte Kopie wählen. |
| `Unreal Editor executable … was not found` | Kein Editor eingetragen oder Pfad falsch. | **SETTINGS → PATHS & TOOLS → UNREAL EDITOR** auf Datei oder Engine-Ordner setzen. |
| `No Unreal project (.uproject) is configured` | Projekt fehlt. | **UNREAL PROJECT** setzen. |
| `The Unreal project has no Content folder` | Projektordner ohne `Content`. | Assets in Unreal importieren oder Projekt prüfen. |
| `Unreal cook failed with exit code …` / Timeout | Unreal-Cook-Fehler oder Zeitlimit. | `cook.log` öffnen (Pfad steht in der Meldung); Timeout mit `--timeout` erhöhen. |
| `no cooked Content folder was found` | Cook endete mit 0, aber ohne `Saved/Cooked/.../Content`. | Projektname/Plattform prüfen, Log öffnen. |
| `retoc was not found` | IoStore gewählt, aber `retoc.exe` fehlt. | **RETOC.EXE** setzen oder Classic-Container wählen. |
| Item im Testbuild nicht sichtbar | Paket nicht im Paks-Ordner, falscher Name/Container oder Konflikt. | `*_P.pak` direkt im `Paks`-Ordner? Name endet auf `_P`? Ältere Datei gleichen Namens vorhanden (wird nicht überschrieben)? Container passend? Log/Manifest prüfen. Neue Datei entfernen, um den Testbuild zurückzusetzen. |
| Deploy verweigert | Zieldatei existiert bereits. | Nichts wird überschrieben; vorhandene Datei sichern/umbenennen oder anderen Mod-Namen verwenden. |

---

## 6. Wo stehen Logs und Berichte?

- Windows-Schnelltest: `artifacts\windows-smoke\` (`report.txt`, `smoke-report.json`, `build.log`, `selftest.log`, `selftest.json`, `tools.log`, `cook-dry-run.log`).
- Einstellungen: `%LOCALAPPDATA%\OnyxStudio\settings.json`.
- Cook/Staging: `<CookStagingRoot>\<name>_<Zeitstempel>\Logs\cook.log` und `manifest.json` (Standard `CookStagingRoot`: `%LOCALAPPDATA%\OnyxStudio\cook`).
- Mod-Builds/Backups: `<WorkspaceRoot>` (Standard `%LOCALAPPDATA%\OnyxStudio\weapon_mods`).


---

## Raw Assets / Cooking und retoc

| Meldung / Problem | Was passiert ist | Was tun |
|---|---|---|
| `Unreal Editor executable … was not found` im Raw-Tab | Editor-Pfad fehlt oder falsch (Raw-Tab nutzt bewusst keine automatische Fremderkennung) | Links unter „Engine, Blender & path settings“ **UNREAL EDITOR** setzen und **SAVE PATHS** drücken. |
| `The Unreal project has no Content folder` | `.uproject`-Ordner enthält kein `Content` | Projekt einmal in Unreal öffnen oder Ordner anlegen. |
| `Blender PSK conversion failed` | Kein Blender-Pfad oder PSK-Add-on fehlt | **BLENDER.EXE** setzen; PSK-Add-on in Blender installieren oder Mesh vorher als FBX exportieren. |
| Import-Schritt schlägt fehl (`Unreal Python import failed`) | Python-Plugin nicht aktiv, Enum-Wert unbekannt, Property-Readback weicht ab oder Datei nicht importierbar | Im `.uproject` **Python Editor Script Plugin** und **Editor Scripting Utilities** aktivieren; `Prepared/../Logs/import.log` lesen; die Meldung nennt die nicht angewendete Property (z. B. `compression_settings`, `lod_group`, `loading_behavior`). |
| `PSA animation files are not supported` | `.psa`-Datei im Raw-Ordner | `.psa` entfernen; Onyx erzeugt noch keine AnimSequence/AnimMontage-Assets. Animationen ggf. mit UFMT konvertieren oder als FBX importieren. |
| `Two raw files map to the same Unreal package` | Zwei Rohdateien mit gleichem Namen in verschiedenen Unterordnern | Eine Datei umbenennen (z. B. `T_Rock_A.png` / `T_Rock_B.png`) und neu kochen. |
| `Editor properties were not applied` / `Mesh import options failed` | UE-Version unterstützt eine gewählte Property oder einen Enum-Wert nicht | Meldung im Import-Log prüfen, Property auf Standard setzen (z. B. Ladeverhalten `INHERITED`, Kollision `Default`) oder UE-Version prüfen. |
| `Cooking finished, but no cooked .uasset was found for …` | Import landete nicht unter `/Game/OnyxCooked/...` oder Cook hat das Asset nicht erfasst | Import-Skript und Cook-Log prüfen; Pfad im generierten Skript und Projekt-Content kontrollieren. |
| `Raw asset … has no cooked files … Re-cook it` | Gekochtes Asset wurde aus `<Staging>/RawAssetLibrary` gelöscht | In **Raw Assets / Cooking** neu kochen, dann in Item Studio **REFRESH RAW LIBRARY**. |
| `Saving resizes/rewrites` schlägt fehl (`Width must be a whole number`) | Ungültige Zahl im Editorfeld | Ganzzahl bzw. Dezimalzahl mit Punkt eingeben (z. B. `1.5`). |
| Wellenform fehlt bei Sound | Nur PCM-WAV wird analysiert | WAV verwenden; andere Formate (OGG/MP3/FLAC) lassen sich trotzdem abspielen/ersetzen, zeigen aber keine Wellenform/Dauer. |
| Vorschau/Abspielen zeigt nichts | Datei wurde verschoben oder Format wird vom Windows-Media-Stack nicht unterstützt | Datei erneut laden; Format prüfen (WAV/MP3/OGG). |
| IoStore oder `to-zen`/`to-legacy` meldet `retoc was not found` | `retoc.exe` nicht gefunden; Classic-`.pak` ist nativ | **RETOC.EXE** setzen oder installieren (`https://github.com/trumank/retoc/releases`); für Classic-`.pak` **PACK/UNPACK** ohne retoc nutzen. |
