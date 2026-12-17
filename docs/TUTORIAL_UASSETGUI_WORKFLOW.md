# Tutorial-Analyse und UAssetGUI-Workflow in OFMT

**Stand:** 16.12.2026  
**Video:** „How to Make Custom Weapons for OG Fortnite“ – ByZNexus (ByZNs), 14.12.2025  
**Quelle:** https://www.youtube.com/watch?v=byJg13-DAbc  
**Zweck:** Den Ablauf des Tutorials als Schritt-für-Schritt-Doku festhalten, jeden Schritt ehrlich als „OFMT kann das schon“ oder „kann das noch nicht“ markieren und die UAssetGUI-Funktionen in OFMT einordnen.

---

## 0. Quellenlage – was belegt ist und was nicht

### 0.1 Transkript/Untertitel: blockiert

Der Versuch, Untertitel bzw. das Transkript über die Videoseite zu laden, wurde von YouTube blockiert:

> `LOGIN_REQUIRED` – „Sign in to confirm you’re not a bot“

Es liegen daher **keine gesprochenen Worte und keine Zeitstempel** aus dem Video vor. Aus dem öffentlichen Seitenquelltext (`ytInitialData`) konnten Titel, Autor, Datum und die Beschreibung ausgelesen werden. Alles, was nicht in der Beschreibung steht, ist unten **als rekonstruierter Standard-Ablauf gekennzeichnet** und nicht als Aussage des Videos ausgegeben.

### 0.2 Belegt aus Titel und Beschreibung

| Angabe | Belegter Inhalt |
|---|---|
| Titel | How to Make Custom Weapons for OG Fortnite |
| Autor | ByZNexus (ByZNs) |
| Datum | 14.12.2025 |
| Fortnite-Builds | https://github.com/ByZNexus/Fortnite-Versions |
| AES-Keys | https://github.com/dippyshere/fortnite-aes-archive |
| FModel | https://github.com/4sval/FModel |
| Community | Discord: https://discord.gg/merQaGCcy5 |
| Angekündigte weitere Tutorials | Icon, Modell, Sounds und Skins – **noch nicht verfügbar/nicht Teil dieses Videos**; sie werden hier nicht erfunden oder vorweggenommen. |

**Nicht belegt:** konkrete Menüklicks, Reihenfolge im Video, genaue Beispielwaffen, exakte Property-Namen oder Reihenfolge von FModel-Schritten. Der folgende Ablauf ist deshalb in zwei Teile getrennt: den belegten Beschreibungs-Rahmen und den rekonstruierten Standard-Ablauf für Fortnite-Item-Modding mit FModel, UAssetGUI/UAssetAPI und Pak-Werkzeugen.

---

## 1. Rekonstruierter Standard-Ablauf (Schritt für Schritt)

**Kennzeichnung:** Jeder Schritt nennt Werkzeug, Datei, Aktion, Ergebnis und den Stand von OFMT. „OFMT kann das schon“ heißt: in OFMT vorhanden und getestet (soweit die Linux-Umgebung Tests erlaubt). „OFMT kann das noch nicht“ heißt: bleibt externes Werkzeug oder fehlt bewusst.

### Schritt 1 – Passende Fortnite-Version bereitstellen
- **Werkzeug:** Browser / GitHub.
- **Quelle:** Fortnite-Builds laut Beschreibung: `https://github.com/ByZNexus/Fortnite-Versions` (der Nutzer muss die Builds selbst herunterladen; OFMT lädt keine Spieldateien).
- **Datei:** Build-Ordner mit den `.pak`-Dateien (OG-/Chapter-2-Zeitstand passend zum Ziel, in der Regel UE 4.26).
- **Aktion:** Passende Version wählen und lokal entpacken/ablegen. Keine Epic-Downloads, keine Umgehung von Schutzmaßnahmen; nur rechtmäßig eigene/bereitgestellte Dateien verwenden.
- **Ergebnis:** Lokaler Build-Ordner als Eingabe für FModel.
- **OFMT:** **kann das noch nicht** – OFMT lädt keine Builds herunter. OFMT kann einen vorhandenen Build-Ordner bzw. exportierte Dateien lesen, pakken und deployen.

### Schritt 2 – AES-Keys einrichten
- **Werkzeug:** Browser / GitHub, FModel-Einstellungen.
- **Quelle:** AES-Keys laut Beschreibung: `https://github.com/dippyshere/fortnite-aes-archive`.
- **Datei:** Key-Datei bzw. Key-Eintrag für die gewählte Fortnite-Version.
- **Aktion:** Key in FModel unter Settings eintragen (bzw. die passende Key-Datei importieren), damit verschlüsselte Assets gelesen werden können.
- **Ergebnis:** FModel kann die Pak-Inhalte des Builds lesen.
- **OFMT:** **kann das noch nicht** – keine Key-Verwaltung, keine Entschlüsselung. OFMT arbeitet ausschließlich mit bereits lesbaren exportierten `.uasset/.uexp`-Dateien.

### Schritt 3 – Ziel-Assets mit FModel exportieren
- **Werkzeug:** FModel (`https://github.com/4sval/FModel`).
- **Datei:** Build-Paks öffnen, Engine-Version passend wählen (OG-Builds üblicherweise UE 4.26 / `GAME_UE4_26`), dann die gewünschten Item-Assets exportieren, zum Beispiel:
  - Waffen-Asset (WID) wie `WID_Assault_Auto_Athena_R_Ore_T03.uasset`,
  - verknüpfte DataTable mit den Item-/Waffenwerten, z. B. `AthenaItems.uasset` (Tabellenname kann je nach Version abweichen).
- **Aktion:** In FModel durch den Pak-Baum zu `FortniteGame/Content/Items/...` navigieren, Asset markieren, Export (Save/Export Raw Data bzw. Asset-Export) in einen lokalen Ordner. Darauf achten, dass `.uasset` und zugehörige `.uexp` gemeinsam exportiert werden (Split-Export).
- **Ergebnis:** Lokaler Exportordner mit `.uasset` (+ `.uexp`) für WID und DataTable.
- **OFMT:** **teilweise schon / teilweise noch nicht:**
  - **kann das schon:** Exportordner scannen, WID und DataTable erkennen, Items lesen und im Item Studio anzeigen (`SCAN FOLDER`, `items scan`).
  - **kann das noch nicht:** Builds entschlüsseln und Assets aus Pak/IoStore extrahieren – dafür bleibt FModel das externe Werkzeug. OFMT kann vorhandene `.pak`-Dateien lesen/auflisten/entpacken (`PakToolService`/repak) und packen/deployen, ersetzt aber nicht FModels Asset-Export.

### Schritt 4 – Asset in UAssetGUI öffnen
- **Werkzeug:** UAssetGUI (Open Source, MIT) bzw. OFMT UAsset Workbench.
- **Datei:** Exportierte `.uasset`, z. B. `WID_Assault_Auto_Athena_R_Ore_T03.uasset` (mit `.uexp` im selben Ordner).
- **Aktion in UAssetGUI:** `File → Open`, Datei wählen, im Dialog Engine-Version (`4.26`) bestätigen; bei unversionierten Assets ggf. `.usmap`-Mappings laden.
- **Aktion in OFMT:** Topbar → **UASSET**, `OPEN ASSET`, `.uasset` oder `.uexp` wählen; Engine-Version im Feld `ENGINE VERSION` (Auto oder explizit, z. B. `UE 4.26`); optional `.usmap` unter `.USMAP MAPPINGS`.
- **Ergebnis:** Asset ist geöffnet, Header/Exports/Properties sind lesbar.
- **OFMT:** **kann das schon** – Single- und Split-Assets, `.uexp`-Auflösung, Engine-Auto-Erkennung mit Fallback, `.usmap`, Header, NameMap, Imports, Exports.

### Schritt 5 – Struktur prüfen (Header, Exports, Properties)
- **Werkzeug:** UAssetGUI (Baumansicht) bzw. OFMT Workbench.
- **Datei:** geöffnetes Asset.
- **Aktion in UAssetGUI:** Baum aufklappen (`View → Expand All`), Export auswählen, Properties und Werte im Grid ansehen; ggf. `Edit → Find...`.
- **Aktion in OFMT:** Export oben im Dropdown wählen; Tabs `PROPERTIES`, `JSON`, `HEADER`, `NAMES`, `IMPORTS`, `EXPORTS`, `CONTAINER`; Filterfeld für Property-Name/Typ/Wert/Pfad; `EXPAND ALL` / `COLLAPSE ALL` / `REFRESH`; Anzeige-Optionen (`Default`/`All`/`Collapsed`, Expand/Collapse merken, `HIDE READ-ONLY`) unter **SETTINGS → UASSET WORKBENCH**.
- **Ergebnis:** Übersicht über alle Eigenschaften und Rohwerte.
- **OFMT:** **kann das schon** – rekursiver Property-Baum, Filter, Header-Felder inkl. Custom Versions, NameMap, Imports, Exports, JSON-Ansicht, Container-Baum (Package, NameMap, Imports, Exports, Soft Object Paths).

### Schritt 6 – Eigenschaften im WID-Asset ändern
- **Werkzeug:** UAssetGUI (DataGridView) bzw. OFMT Workbench.
- **Datei:** WID-Asset (z. B. `WID_Assault_Auto_Athena_R_Ore_T03.uasset`).
- **Aktion in UAssetGUI:** Export markieren, Property-Zeile auswählen, Wert in der Zelle ändern (z. B. Seltenheit/Rarity, Tier, Name, Zahlenwerte), mit Enter bestätigen. Strukturen, Arrays, Maps und Texte werden im Baum aufgeklappt und dort bearbeitet.
- **Aktion in OFMT:** Property-Zeile im Baum auswählen → rechts erscheint `SELECTED ROW` mit Pfad, Vorschau und Editor; Zahlen erscheinen im hervorgehobenen Zahlenfeld (`NumberFieldStyle`), Text in der normalen Eingabe; `APPLY VALUE`. Container-Zeilen bieten `ADD FIELD` / `ADD ITEM` / `ADD ENTRY`; `DUPLICATE` und `DELETE` legen Einträge an bzw. entfernen sie. `UNDO (Ctrl+Z)` / `REDO (Ctrl+Y)` nehmen bis zu 20 Schritte zurück bzw. stellen sie wieder her; `COPY ENTRY` / `PASTE ENTRY` kopieren Einträge zwischen Assets.
- **Beispiele für Typen:** Float, Double, Int8/16/32/64, UInt16/32/64, Bool, Byte, Enum, Name, String, Text, Object-/SoftObject-Referenz, Struct, Array, Set, Map, GameplayTagContainer – auch verschachtelt; dazu **SoftObjectPath, FieldPath, Delegate, MulticastDelegate, RawStruct** (27 hinzufügbare Typen).
- **Ergebnis:** Änderung ist im Speicher aktiv, `DirtyState` zeigt ungespeicherte Änderungen, der Baum wird neu aufgebaut.
- **OFMT:** **kann das schon** für alle genannten Typen. **Nur lesbar** (grau, über JSON-Import/Export oder extern in UAssetGUI änderbar): Format-/Transform-Text-Historien (`FormatText` usw.), StringTableEntry/Format-Text, unbekannte/rohe Property-Typen und Raw-Exports. **Einschränkung RawStruct:** Bei bekanntem Struct-Typ mit falscher Byte-Länge (z. B. `Guid` mit 4 Bytes) kann UAssetAPI Folge-Properties verlieren; nur die erwartete Länge oder unbekannte Struct-Typen verwenden. Details: `docs/UASSET_WORKBENCH_FEATURES.md`.

### Schritt 7 – Verknüpfte DataTable (Item-/Waffenwerte) ändern
- **Werkzeug:** UAssetGUI bzw. OFMT Workbench / Item Studio.
- **Datei:** verknüpfte DataTable, z. B. `AthenaItems.uasset` (Split mit `.uexp`).
- **Aktion in UAssetGUI:** DataTable-Asset öffnen, Export `DataTableExport` aufklappen, die Zeile des Items suchen (z. B. `WID_Assault_Auto_Athena_R_Ore_T03`), Felder wie Schaden (`DmgPB`, `DmgMid`, `DmgFar`), Feuerrate, Magazin, Nachladezeit oder Max-Stack bearbeiten. Neue Zeilen über `Copy`/`Paste`/`Delete` bzw. Einträge im Baum.
- **Aktion in OFMT:** DataTable-Asset in der Workbench öffnen, `DataTableExport` wählen, Zeile im Baum aufklappen und Zahlenfeld bearbeiten; `+ ROW` legt eine Zeile an (mit oder ohne Kopie der Felder der ausgewählten Zeile), `DUPLICATE` kopiert eine Zeile, `DELETE` entfernt sie. Alternativ im Item Studio über den geführten Weg (Modus B) oder CLI (`items build <quelle> --item <id> --set Stats.DmgPB=35 --set Weapon.Rarity=Legendary --out <workspace>` bzw. `asset set <datei> <exportIndex> <pfad> <wert> --out <kopie.uasset>`).
- **Ergebnis:** Waffen-/Itemwerte sind geändert und als Diff nachvollziehbar.
- **OFMT:** **kann das schon** – DataTable-Zeilen lesen, Zahlen/Enum/Strings ändern, Zeilen hinzufügen/kopieren/duplizieren/löschen, Filter, Diff im Item Studio, JSON-Weg.

### Schritt 8 – Als neue Datei speichern (Save As)
- **Werkzeug:** UAssetGUI (`File → Save As`) bzw. OFMT Workbench.
- **Datei:** neue `.uasset` (+ `.uexp`, falls Split) in einem eigenen Ausgabeordner, nie die Originaldatei überschreiben.
- **Aktion in UAssetGUI:** `File → Save As`, Zielordner wählen, speichern. Bei Split-Assets wird die `.uexp` mitgeschrieben.
- **Aktion in OFMT:** `SAVE COPY AS .UASSET`; Checkbox `Split output (.uasset + .uexp)` steuert Single- oder Split-Ausgabe. OFMT schreibt immer eine verifizierte Kopie (Read-back-Prüfung) und verweigert das Überschreiben der geladenen Quelle bzw. ihrer Companion-Dateien (`.uexp`, `.ubulb`, `.uptnl`, `.json`). Für die Ausgabe unter einem neuen Item-Namen im Paket dient der Build-Schritt von Item Studio. In der CLI gibt es keinen reinen Save-Befehl: jeder mutierende `asset`-Befehl (`set`, alle `add-*`, `duplicate`, `delete`) sowie `asset import-json` schreibt mit Pflicht-`--out` eine verifizierte Kopie (`--single`/`--split`, Überschreiben nur mit `--overwrite`).
- **Ergebnis:** Bearbeitete `.uasset`/`.uexp` liegt in einem Ausgabeordner.
- **OFMT:** **kann das schon** – verifiziertes Speichern als Kopie, Single/Split; **bewusst anders:** kein „Save“ zurück in die Originaldatei (Quellschutz).

### Schritt 9 – JSON-Weg (optional)
- **Werkzeug:** UAssetGUI (`Utils`/CLI `UAssetGUI tojson <source> <dest> <engine> [mappings]` und `fromjson <json> <dest> [mappings]`) bzw. OFMT Workbench / CLI.
- **Datei:** `.uasset` → `.json` → `.uasset`.
- **Aktion in OFMT:** `EXPORT JSON` schreibt die UAssetAPI-JSON-Datei; `IMPORT JSON` liest eine JSON-Datei und schreibt daraus eine verifizierte `.uasset` (+ `.uexp` bei Split); `COPY JSON` legt das JSON in die Zwischenablage; CLI `asset export-json` / `asset import-json`.
- **Ergebnis:** Austauschformat für Fälle, die der direkte Baum nicht abdeckt (z. B. RawStruct, Spezialtypen) und für Skripte.
- **OFMT:** **kann das schon** für Export/Import in der App und CLI; **bewusst nicht übernommen:** UAssetGUI-CLI als Kommandozeilen-Ersatz für fremde Skripte (OFMT hat eigene CLI-Befehle) und das Ausführen von C#-Skripten innerhalb der App (kein Roslyn-Scripting, Sicherheit).

### Schritt 10 – Paket bauen und in den Spielordner deployen
- **Werkzeug:** Pak-Werkzeug (z. B. `repak`/`retoc`) oder OFMT Build-Pipeline.
- **Datei:** bearbeitete `.uasset/.uexp` sowie die richtige Ordnerstruktur (`FortniteGame/Content/...`), Ausgabe `.pak`/`.utoc/.ucas` und Ziel-Paks-Ordner.
- **Aktion in OFMT:** im Item Studio Änderungen stagen → `BUILD PACKAGE` / `BUILD & DEPLOY` (klassisches `.pak` oder IoStore mit retoc), optional `DEPLOY NEW FILES` in den Paks-Ordner; Verifikation im `LAST BUILD`-Bereich. CLI: `items build ... --paks <ordner>`.
- **Ergebnis:** Mod-Pak bzw. IoStore-Dateien im Spiel-Paks-Ordner.
- **OFMT:** **kann das schon** – Classic- und IoStore-Build, Verifikation, Deployment; UAssetGUI selbst paket nicht, dafür braucht es immer ein externes Pak-Werkzeug.

### Schritt 11 – Im Spiel testen
- **Werkzeug:** Fortnite (OG-Build) auf dem Nutzer-PC.
- **Datei:** deploytes Pak im Paks-Ordner.
- **Aktion:** Spiel starten, Item/Waffe im Spiel bzw. in der Lobby prüfen, Werte und Darstellung kontrollieren; bei Fehlern zurück zu Schritt 6/7.
- **Ergebnis:** Bestätigung, dass die Änderung im Spiel sichtbar ist.
- **OFMT:** **kann das noch nicht** – OFMT startet kein Spiel und führt keinen In-Game-Test durch. Das bleibt ein manueller Schritt auf dem Nutzer-PC.

### 1.1 Ablauf als Kurzkette

```text
[1] Build holen (ByZNexus/Fortnite-Versions)            -> OFMT: noch nicht (extern)
[2] AES-Keys eintragen (dippyshere/fortnite-aes-archive) -> OFMT: noch nicht (extern)
[3] FModel: Assets exportieren (.uasset + .uexp)         -> OFMT: FModel extern, Scan/Reader schon
[4] UAssetGUI / OFMT Workbench: Asset öffnen               -> OFMT: schon
[5] Header/Exports/Properties prüfen                     -> OFMT: schon
[6] WID-Eigenschaften ändern                             -> OFMT: schon (Spezialtypen größtenteils editierbar, Rest read-only/JSON)
[7] DataTable-Zeile ändern / Zeile anlegen               -> OFMT: schon
[8] Save As (Kopie, nie Quelle überschreiben)            -> OFMT: schon (Quellschutz)
[9] JSON exportieren/importieren (optional)              -> OFMT: schon (App + CLI)
[10] Pak bauen und deployen (repak/retoc)                -> OFMT: schon (eigene Pipeline)
[11] Im Spiel testen                                     -> OFMT: noch nicht (manuell)
```

---

## 2. UAssetGUI-Funktionen und ihr Stand in OFMT

Grundlage: Menüs von UAssetGUI (MIT, `https://github.com/atenfyr/uassetgui`) im Quellcode geprüft (`File`, `Edit`, `View`, `Utils`, `Help`), Bibliothek UAssetAPI (MIT, `https://github.com/atenfyr/UAssetAPI`, im Repo eingebunden).

### 2.1 Übernommen (in OFMT eingebaut)

| UAssetGUI-Funktion | OFMT-Umsetzung | Status |
|---|---|---|
| `File → Open` (.uasset/.uexp, Single + Split) | UAsset Workbench `OPEN ASSET`, `asset header/tree <datei> [--engine …] [--mappings <datei.usmap>]`, Auto-Erkennung, `.uexp`-Auflösung, Engine-Version, `.usmap` | übernommen (nur `.uasset`/`.uexp`, siehe `.umap` in 2.2) |
| Header/NameMap/Imports/Exports anzeigen | Tabs `HEADER`, `NAMES`, `IMPORTS`, `EXPORTS`, `asset header` | übernommen |
| Property-Baum mit allen Typen (verschachtelt) | Rekursiver Baum `PROPERTIES`, Eigenschaften Float/Double/Int*/UInt*/Bool/Byte/Enum/Name/String/Text/Object/SoftObject/Struct/Array/Set/Map/GameplayTagContainer | übernommen |
| Werte ändern (DataGridView) | `SELECTED ROW`-Editor mit `APPLY VALUE`, Zahlenfeld hervorgehoben; `asset set` | übernommen (alle editierbaren Typen) |
| `Edit → Copy/Paste/Delete` (Einträge) | `COPY ENTRY`/`PASTE ENTRY` (Zwischenablage zwischen Assets als JSON), `DUPLICATE` (Deep-Clone) und `DELETE`, `ADD FIELD`/`ADD ITEM`/`ADD ENTRY`, DataTable `+ ROW`, `+ COLUMN`, `NEW DATATABLE`, `LINK DATATABLE ROW`; `asset copy-node/paste-node/duplicate/delete/add-property/add-field/add-element/add-map-entry/add-row/add-column/create-table/link-table` | übernommen (inkl. Cross-Asset-Zwischenablage) |
| `Edit → Find...` | Suchfeld filtert Property-Name, Typ, Wert, Pfad | übernommen |
| `View → Expand All / Collapse All / Refresh` | `EXPAND ALL`, `COLLAPSE ALL`, `REFRESH`, `HIDE READ-ONLY`, `asset tree --filter --hide-readonly`; Anzeige-Optionen in **SETTINGS → UASSET WORKBENCH** (`Default`/`All`/`Collapsed`, Expand/Collapse pro Asset merken) | übernommen |
| `Utils → Replace all references...` | **REPLACE REFERENCES…** in der Workbench, `asset replace-references <file> <old> <new> --out <kopie>`; ersetzt alle `FName`-Vorkommen im Asset (nicht `FString`-Texte) | übernommen |
| `Edit → Edit map struct type overrides...` / `Edit → Settings...` | **EDIT MAP TYPE OVERRIDES…** in der Workbench und global in **SETTINGS → UASSET WORKBENCH** (`MapStructTypeOverrides`), CLI `--map-overrides "Map=KeyStruct:ValueStruct"` oder `@datei`; Format `MapPropertyName=KeyStruct:ValueStruct` | übernommen (eigenes Settings-Modell) |
| Container-/Strukturübersicht | Tab `CONTAINER`: Package, NameMap, Imports, Exports, SoftObjectPathList | übernommen als UAsset-Container-Baum (nicht für `.pak`/IoStore-Container) |
| `File → Save As` | `SAVE COPY AS .UASSET` mit Single/Split, Read-back-Verifikation, Quellschutz; CLI: mutierende `asset`-Befehle (`set`, `add-*`, `duplicate`, `delete`, `rename-*`, `import-*`) schreiben mit Pflicht-`--out` eine verifizierte Kopie | übernommen (immer Kopie, nie In-place; kein separater Save-Befehl in der CLI) |
| DataTable als Tabelle bearbeiten | **DATA TABLE TOOLS**: CSV/JSON-Export/-Import, **VALIDATE DATATABLE**, Spalte umbenennen/löschen, Zeile umbenennen/duplizieren; CLI `asset export-csv/import-csv/export-table-json/import-table-json/validate-table/rename-column/delete-column/rename-row/duplicate-row` | übernommen (Validierung vor Import, Undo-fähig, Quellschutz) |
| Zwei Assets vergleichen | **DIFF**-Tab mit **COMPARE WITH…**, Filter und **Only changed**; CLI `asset diff ... --changed-only --filter` | übernommen (Header, Imports, Exports, Property-Baum) |
| Referenzen im Ordner ersetzen | **BATCH REPLACE REFERENCES IN FOLDER…**; CLI `asset replace-references-folder <ordner> <alt> <neu> --out <ziel>` | übernommen (getrennter Zielordner, Read-back pro Datei, Fehler pro Datei) |
| JSON-Export/-Import (`tojson`/`fromjson`-Prinzip) | `EXPORT JSON`, `IMPORT JSON`, `COPY JSON`, `asset export-json/import-json` inkl. Read-back und Quellschutz | übernommen (eigene CLI) |
| Engine-Version wählen | `ENGINE VERSION` Auto / UE 4.23–4.27 / UE 5.0–5.7, `asset engines` | übernommen |
| `.usmap`-Mappings | `MappingsPath` / `.USMAP MAPPINGS`, `--mappings <datei.usmap>` an den `asset`-Befehlen; **PATCH .USMAP…**, **COMPARE .USMAP…**, **CHECK .USMAP AGAINST ASSET** bzw. `asset patch-usmap`, `asset usmap-compare`, `asset usmap-check`, `asset usmap-info` | übernommen (Lesen, Version patchen mit Read-back und `.bak`/`.bak.N` bei In-place; zwei Mappings vergleichen; Mappings gegen Asset-Header prüfen) |
| Dump serializable properties / Property-Listen | `asset types`, `asset header/tree` | teilweise: `types` listet die unterstützten Property-Kinds, kein vollständiger C#-Property-Dump |
| UAssetGUI als externes Werkzeug | `OPEN UASSETGUI` im Item Studio und in der Workbench startet die installierte `UAssetGUI.exe` mit der Datei (wenn gefunden) | übernommen als Fallback |

### 2.2 Bewusst nicht übernommen (bleibt UAssetGUI oder extern)

| UAssetGUI-Funktion | Warum nicht / was OFMT stattdessen macht |
|---|---|
| `Utils → Execute script...` / `Edit script...` (C#-Skripte, `.csx`) | Bewusst nicht nachgebaut: kein Ausführen von beliebigem C#-Code in der App (Sicherheit, keine Roslyn-Abhängigkeit). Für Massenänderungen: JSON-Export → extern bearbeiten → JSON-Import oder OFMT-CLI. |
| `Help → Open config directory...` (UAssetGUI-Konfigordner) | OFMT hat ein eigenes Settings-Modell (`AppSettings` unter `%LOCALAPPDATA%\OFMT\settings.json`). |
| `File → Open containers...` (Pak-/Retoc-Container-Ansicht) | Der `CONTAINER`-Tab der Workbench zeigt nur die UAsset-Paketstruktur; für `.pak`/`.utoc`/.ucas gibt es die separate Pak-/IoStore-Pipeline (`items build/deploy`, `PakToolService`, repak/retoc). |
| `View → Recalculate Nodes` | Baum wird nach jeder Änderung automatisch neu aufgebaut (`RefreshView` → `UAssetRefreshCoordinator.ForViewRefresh()` → gemeinsamer `RefreshFromPlan`-Pfad). |
| Separierte DataGridView-Sondereditoren (Text-/Struct-/Array-Dialoge wie in UAssetGUI) | OFMT nutzt einen einheitlichen Baum + `SELECTED ROW`-Editor + Add-Dialoge; Spezialtypen siehe 2.3. |
| `.umap`-Packages öffnen/bearbeiten | Die UAsset Workbench akzeptiert nur `.uasset`/`.uexp` und lehnt `.umap` mit einer klaren Meldung ab; Map-Assets bleiben in UAssetGUI. |

### 2.3 Direkt editierbar und read-only (Stand Runde 8)

**Direkt editierbar** sind jetzt zusätzlich: `SoftObjectPath` (inkl. Altformat), `FieldPath`, `Delegate`, `MulticastDelegate`, `RawStruct` (Hex), `AssetObject` (Pfadtext) und `StringTableEntry`-Text (`TableId::Key`) sowie SoftObject (inkl. `SoftObjectPathList`-Aktualisierung in place). Insgesamt 27 hinzufügbare Property-Typen (`ADD FIELD` / `+ PROPERTY` / `asset types`).

**Nur lesbar** bleiben im Baum (grau): Format-/Transform-Text-Historien (`FormatText` usw.), unbekannte/rohe Property-Typen und Raw-Exports (Exporte ohne Property-Baum). Für Änderungen: JSON exportieren, ändern, JSON importieren (OFMT prüft durch erneutes Öffnen und Lesen) oder in UAssetGUI öffnen. `HIDE READ-ONLY` blendet diese Zeilen im Baum aus; sie bleiben in den Daten und in JSON erhalten. **RawStruct-Hinweis:** Bei bekanntem Struct-Typ mit falscher Byte-Länge (z. B. `Guid` mit 4 Bytes) kann UAssetAPI beim erneuten Lesen Folge-Properties verlieren – nur die erwartete Länge oder unbekannte Struct-Typen verwenden. **SoftObjectPathList:** Wird nur in UE5-Paketen gespeichert; in UE4-Assets nur in-memory gültig. Details: `docs/UASSET_WORKBENCH_FEATURES.md`.

### 2.4 DataTables anlegen und verknüpfen (16.12.2026)

Fehlende Tabellen oder Einträge müssen nicht mehr extern gebaut werden:

| Aufgabe | App (UAsset Workbench) | CLI | Backend |
|---|---|---|---|
| Neue DataTable-Datei | `NEW DATATABLE (.UASSET)` → Name, Row-Struct (Standard `FortItemRow`), erste Zeile (optional, Standard `New_Row`), Split; Save-Picker; Datei wird geöffnet | `asset create-table --out <neu.uasset> [--name …] [--row-struct …] [--first-row …] [--single|--split] [--overwrite]` | `UAssetWorkbench.CreateDataTable`: UE-4.26-Asset mit Imports, `DataTableExport`, `RowStruct`, optional leerer Zeile; Staging + Read-back + Commit |
| Neue Zeile | `+ ROW` (DataTable-Export) → Name, optional Felder der gewählten Zeile kopieren | `asset add-row <file> <exportIndex> <rowName> [--copy-from …] [--struct-type …] --out <kopie.uasset>` | `AddTableRow` |
| Neue Spalte (alle Zeilen) | `+ COLUMN` (DataTable-Export) → Name, Kind, Wert, Typ-Hinweis | `asset add-column <file> <exportIndex> <name> <kind> [--value …] [--struct-type …] --out <kopie.uasset>` | `AddTableColumn`: prüft Duplikate, erzeugt Property je Zeile, hängt atomar an alle Zeilen an |
| Einzelfeld | `ADD FIELD` an Zeile/Struct | `asset add-field …` | `AddStructField` |
| Item mit Zeile verknüpfen | `LINK DATATABLE ROW` im `SELECTED ROW`-Bereich → bestehenden/neuen Handle, DataTable-Datei, RowName, optional Package-Pfad | `asset link-table <file> <exportIndex> <table.uasset> <rowName> [--handle …] [--new-handle] [--package …] --out <kopie.uasset>` | `LinkDataTableRow`: prüft, dass die Zeile existiert; aktualisiert/erzeugt `DataTableRowHandle` (`DataTable` + `RowName`) und passt den Import an; `--new-handle` lehnt einen schon vergebenen Handle-Namen ab |

- **Hilfe in der App:** DataTable-Hilfezeile über dem Baum (Konzept, Zeilen-/Spaltenzahl, Feldnamen), Property-/Typbeschreibungen in `SelectedHint` und im Item-Studio-Edit-Hinweis, Tooltips an `+ ROW`, `+ COLUMN`, `NEW DATATABLE`, `LINK DATATABLE ROW`.
- **Grenzen:** Die neue Tabelle ist eine eigenständige UE-4.26-Datei; ob ein echter 14.60-Client sie ohne weiteres Cooking/Asset-Registry akzeptiert, ist nicht gegen das Spiel geprüft. `CreateDataTable` legt die erste Zeile mit den Schema-Spalten an (AthenaRangedWeapons/saisonale `*RangedWeapons`: 164 Spalten, `AthenaMeleeWeapons`: 78, generische Waffen: kompakte 13, andere Items: 5) bzw. ohne Spalten, wenn `--no-schema` gesetzt oder kein Zeilenname angegeben ist; weitere Felder kommen über `+ COLUMN`. `LinkDataTableRow` ändert nur das Item-Asset und verlangt, dass Tabelle und Zeile bereits als Datei existieren. Standard-Package beim Verknüpfen: Ordner des bestehenden Tabellen-Imports oder `/Game/Athena/Items/<Tabelle>`.

---

### 2.5 Item Studio, Pfade und Unreal-Cooking (16.12.2026)

- **Item Studio:** `NEW DATATABLE` legt für das ausgewählte Item eine Tabelle mit Standardschema an (bei `AthenaRangedWeapons`/saisonalen `*RangedWeapons` 164 Spalten `FortRangedWeaponStats`, bei `AthenaMeleeWeapons` 78 Spalten `FortMeleeWeaponStats`, generische Waffen 13 Spalten, `FortItemRow` mit 5 Spalten sonst) und speichert optional eine verknüpfte Item-Kopie unter `Linked\<ItemId>.uasset`; `LINK DATATABLE ROW` verknüpft das Item mit einer bestehenden Tabelle/Zeile. Package-Vorschlag: `/Game/Athena/Items/<Tabelle>`; neue Tabellen brauchen kein Cooking/Paket. Originale werden nie überschrieben, Read-back prüft Handle, RowName und DataTable-Import.
- **CLI:** `items create-table <item.uasset> --out <table.uasset> [--name …] [--row-struct …] [--row …] [--no-schema] [--no-link] [--link-out …]`, `items link-table <item.uasset> <table.uasset> <rowName> --out <linkedItem.uasset> [--handle …] [--package …] [--new-handle]`.
- **Beschreibungen:** `items descriptions <assetOrFolder> [--out <descriptions.json>] [--install]` zieht echte Texte/Feldnamen aus 14.60-Assets; echte Texte haben Vorrang vor den englischen Fallback-Texten.
- **Cooking:** Karte `COOK ASSETS (UNREAL ENGINE)` im Item Studio bzw. `items cook` startet `UnrealEditor-Cmd.exe "<uproject>" -run=Cook -TargetPlatform=WindowsNoEditor -unversioned -iterate -NullRHI -NoWindow -Silent` (wie UFMT), stagt das gekochte `Content`, packt Classic oder IoStore und deployt optional. Alle Engine-/Tool-Pfade stehen unter **SETTINGS → PATHS & TOOLS**. Vollständige Einrichtung: `docs/COMPLETE_GUIDE.md`.
- **Zahlen:** Die gewählte Zahlenfarbe gilt für normale Zahlen; Diff-Farben bleiben semantisch (alt rot, neu gold). Schrift-/Dichte-Skalierung erfasst auch feste Breiten/Höhen.

### 2.6 Runde 8: DataTables im großen Stil, Diff, Batch, Härtung und `.usmap`-Werkzeuge (16.12.2026)

| Aufgabe | App (UAsset Workbench) | CLI | Backend / Test |
|---|---|---|---|
| DataTable als CSV/JSON exportieren und importieren | **DATA TABLE TOOLS** → **EXPORT CSV** / **IMPORT CSV** / **EXPORT TABLE JSON** / **IMPORT TABLE JSON**; Importdialog mit „Add missing columns“/„Create missing rows“ | `asset export-csv`, `asset import-csv`, `asset export-table-json`, `asset import-table-json` (jeweils `--out`; Import mit `--add-columns`, `--create-rows`) | `UAssetDataTableTools`; `DataTableToolsTests` |
| DataTable validieren | **VALIDATE DATATABLE** zeigt Zusammenfassung und Probleme (doppelte Zeilen/Spalten, fehlende Spalten, falsche Typen) | `asset validate-table <file> <exportIndex> [--json]` (Exit 2 bei Fehlern) | `UAssetDataTableTools.Validate` |
| Spalten/Zeilen umbenennen, löschen, duplizieren | **RENAME COLUMN**, **DELETE COLUMN**, **RENAME ROW**, **DUPLICATE ROW** | `asset rename-column`, `delete-column`, `rename-row`, `duplicate-row` (`--new-name`) | Workbench-Wrapper setzen `IsDirty`; alle Aktionen sind Undo-Schritte |
| Zwei Assets vergleichen | **DIFF**-Tab, **COMPARE WITH…**, Textfilter, **Only changed**, **CLEAR** | `asset diff <links> <rechts> [--changed-only] [--filter <text>] [--json]` | `UAssetDiffService.Compare`; `DiffBatchTests` |
| Referenzen im ganzen Ordner ersetzen | **BATCH REPLACE REFERENCES IN FOLDER…** mit Quell-/Zielordner, rekursiv, überschreiben | `asset replace-references-folder <ordner> <alt> <neu> --out <ziel> [--recursive|--no-recursive] [--overwrite] [--json]` | `UAssetDiffService.ReplaceReferencesInFolder`; getrennter Zielordner, Read-back pro Datei, Fehler pro Datei |
| `.usmap` vergleichen und prüfen | **COMPARE .USMAP…**, **CHECK .USMAP AGAINST ASSET** | `asset usmap-compare <links> <rechts> [--json]`, `asset usmap-check <mappings> <asset> [--engine 4.26] [--json]` | `UsmapTools.Compare/CheckAsset`; `UsmapToolsTests` mit synthetischen Namen/Enums/Schemas |
| Härtung gegen kaputte/extreme Assets | Fehlermeldung im Status/Log; Öffnen wird sauber abgelehnt | gleiche Backend-Prüfungen | `UAssetOpenGuard`: Signatur/Größe, Header-Zähler/Offsets, NameMap-Längen/UTF-8, Tiefe ≤ 128, `EnsureChildUnderRoot`; `HardeningTests` inkl. 150er-Fuzz |
| UI-Logik testbar | ViewModel nutzt `Ofmt.AppLogic` | – | `UAssetExpansionMemory`, `UAssetUndoHistory<T>`, `UAssetSelectionLogic`, `UAssetTreeFilter`, `UAssetRefreshCoordinator`; ein Refresh-Pfad im ViewModel; `UiLogicTests` |
| Performance | Delta-Undo für Wertänderungen; Baum/Filter unverändert schnell | – | `PerformanceTests`: 1.000/5.000 Zeilen × 13 Spalten; `UndoDeltaTests` |
| Realistische Fixtures | – | – | `RealisticFixtureTests`: Map mit Struct-Key/Value, SoftObjectPath, FieldPath, Delegate/MulticastDelegate, RawStruct, StringTableEntry, AssetObject; Round-trip + Map-Override |

**Bedienfolge für CSV/JSON:** DataTable-Export auswählen → **EXPORT CSV** (oder JSON) → Datei extern bearbeiten → **IMPORT CSV** wählen; bei neuen Spalten/Zeilen die Dialog-Häkchen setzen. Schlägt die Validierung fehl, nennt der Dialog Zeile/Spalte und das Asset bleibt unverändert. Danach **SAVE COPY AS .UASSET**.

**Bedienfolge für Diff:** Asset öffnen (links) → **DIFF**-Tab → **COMPARE WITH…** → andere `.uasset`/`.uexp` wählen → Filter tippen bzw. **Only changed** setzen. Der Vergleich nutzt den aktuellen In-Memory-Stand inklusive ungespeicherter Änderungen.

**Bedienfolge für Batch-Replace:** Quelle und **getrennten** Zielordner wählen, alten/neuen Namen eingeben, rekursiv/überschreiben passend setzen. Dateien ohne Treffer werden übersprungen; jede geschriebene Datei wird per Read-back verifiziert; die Ergebnisliste nennt `Saved`/`NoMatch`/`Failed` je Datei.

## 3. Zahlen-Hervorhebung im Workflow

Die Zahlenerkennung ist zentral im Design-System verankert, nicht pro Ansicht kopiert:

- **Core:** `NumberHighlighter` (Tokenisierung mit Lookbehind/Lookahead, ignoriert Versionen wie `v14.60`, IDs/Hashes wie `WID_..._T03` und Enum-Namen) und `NumberDiff` (Zahlen vor `→` = alt, nach `→` = neu; Zahlen vor dem letzten `:` in Labels bleiben neutral).
- **App-Control:** `NumberText` (`Tone` = `Editable`, `ReadOnly`, `Plain`, `Diff`, `Json`, `Error`) rendert Zahlen in Cascadia Mono, fett, Eisblau (`#8AC7E8`); geänderte Zahlen alt rot (`#E58A8A`), neu gold (`#F2C879`); read-only grau (`#8E8E94`); `Error` nutzt den Gefahrenpinsel für Fehlerstatus.
- **Zahlenfelder:** `NumberFieldStyle` (BasedOn `InputTextBoxStyle`, vertiefte Fläche/Linie aus der gewählten Zahlenfarbe abgeleitet, Standard `#0D161C`/`#3A6B85`, Akzenttext, rechtsbündig, Mono, SemiBold) – im Item Studio, in der UAsset Workbench und in jedem Add-Dialog.
- **Verwendung:** Property-Grid, UAsset-Baum, JSON-Ansicht, Diff (Compare), Item-Karte (Viewport), Header/Names/Imports/Exports, Statuszeilen, Dialog-Vorschauen. Nicht editierbare Werte bleiben grau; nur echte Zahlen werden hervorgehoben.
- **Einstellbar (UI-Settings):** Hervorhebung an/aus, Zahlenfarbe (Ice/Gold/Mint/Rose/White) und Schriftgröße (Compact/Normal/Large); `NumberText.ApplyDisplayOptions` aktualisiert alle Instanzen, der Viewport erhält `setNumberOptions`. Bei ausgeschalteter Hervorhebung bleibt der Text normal, Diff-Farben/Split bleiben erhalten.

Details und Tokens stehen in `docs/DESIGN_SYSTEM.md` (Abschnitt „Zahlen-System“).

---

## 4. Offene Punkte / ehrliche Grenzen

- **Windows-Schnelltest:** `scripts\windows-smoke.ps1` / `.cmd` baut die Lösung, startet den CLI-Selbsttest, prüft Pfade und schreibt einen Bericht (`docs/WINDOWS_SMOKE_TEST.md`). Er ist in der Linux-Umgebung nur per Quell-/Testprüfung validiert, nicht unter echtem Windows-PowerShell ausgeführt.
- **C#-Skripte in UAssetGUI:** bewusst nicht nachgebaut (kein Roslyn, Sicherheit); siehe `docs/UASSET_WORKBENCH_FEATURES.md`.
- **Video-Transkript fehlt:** wegen YouTube-Bot-Blockade; die Schritte 4–10 sind der rekonstruierte Standard-Ablauf mit UAssetGUI/FModel, keine wortgetreue Wiedergabe des Videos. Sobald ein Transkript verfügbar ist, kann diese Doku gegen die tatsächlichen Videosequenzen abgeglichen werden.
- **Angekündigte Folgetutorials** (Icon, Modell, Sounds, Skins) sind nicht verfügbar und nicht Inhalt dieser Doku.
- **`.umap`-Dateien:** Die Workbench öffnet nur `.uasset`/`.uexp` und lehnt `.umap` bewusst ab; Map-Assets werden in UAssetGUI bearbeitet.
- **Keine echte Windows-Prüfung:** WinUI-App, WebView2, UAssetGUI-Start und Fortnite stehen in dieser Linux-Umgebung nicht zur Verfügung; geprüft sind Backend, CLI, App-Stub-Kompilierung, XML-Struktur, JS-Syntax und gerenderte Vorschauen.
- **Neue DataTables im echten Spiel:** Anlage, Spalten, Zeilen und Verknüpfung sind auf Fixtures inkl. Read-back getestet; ob der 14.60-Client neu erzeugte Tabellen/Zeilen ohne weiteres Cooking lädt, bleibt offen (siehe 2.4/2.5).
- **UI-Settings und Pfade in der echten App:** Speichern/Laden, Normalisierung, Pfadprüfung und Skalierungslogik sind per Tests/Stub geprüft; Datei-/Ordner-Picker, Close-Bestätigung und das tatsächliche Layoutverhalten (feste Größen-Skalierung, Akzentfarben, Viewport-Beleuchtung) konnten ohne Windows/WinUI nicht visuell geprüft werden.
- **Unreal-Cooking:** Kommandozeile, Fehlerfälle und Staging/Pak/Deploy sind mit Fake-Runner und CLI-Dry-Run getestet; ein echter `UnrealEditor-Cmd.exe`-Lauf und das Laden gekochter Assets in Fortnite 14.60 sind ungetestet (Linux-Umgebung ohne Unreal/Windows).
