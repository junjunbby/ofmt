# OFMT – Phase 5: Komplettes 14.60-Item-Modding-Studio

**Datum:** 16.12.2026 (Phase-5-Basis 15.12.2026; Design- und Ablauf-Update 16.12.2026)  
**Status:** **Design-Update 16.12.2026 umgesetzt:** Die komplette Oberfläche nutzt ein ruhiges Premium-Schwarz mit Graustufen und weißem Akzent (zentral in `App.xaml`, Spiegel `Theme/StudioPalette.cs`), drei klare Spalten, eingeklappte Nebenoptionen, Leerzustände, „Nächster Schritt“ über `ItemWorkflowAdvisor`, automatischen Moduswechsel beim Klick auf eine EDIT-Eigenschaft und Build-Invalidierung bei geänderten Eingaben (Details in `docs/DESIGN_SYSTEM.md`). Item-Modell, Item-Studio-Services, CLI, Asset-Katalog/Import, WinUI-Item-Studio, PBR-Viewport, Fixture-Generator und Tests implementiert. **Fokus-Entscheidung vom 15.12.2026 umgesetzt:** Waffen und Gameplay-Items (Waffen, Munition, Verbrauchsgüter, Fallen, Utility, generische ItemDefinitions) haben den vollen Weg; Kosmetik bleibt im Modell lesbar und wird nicht ausgebaut. Die Viewport-Karte ist zur Spiel-Karte ausgebaut (Name, Icon, Seltenheit mit Rarity-Farbe, Munitionstyp, Beschreibung, Stats, Tags).  
**Geprüft in dieser Umgebung (17.12.2026, Stand OFMT-Rename):** `Ofmt.Cli` baut mit 0 Warnungen/0 Fehlern; `UAssetWorkbenchTests` 13/13, `Round7Tests` 12/12, `StudioDescriptionsTests` 5/5, `ThemeAndWorkflowTests` 15/15, `ItemStudioTests` 23/23, `UiSettingsTests` 5/5, `BrandingAndMigrationTests` 8/8 (Details in Abschnitt 6); Gesamtsuite (aktueller Stand 17.12.2026) **349 bestanden / 0 Fehler / 5 übersprungen / 354 Tests** (die 5 übersprungenen `[AssimpFact]`-Tests laufen unter Windows mit). Die App-C#-Dateien (`ViewModels`, `Controls/NumberText.cs`, `Theme/StudioPalette.cs`, `ViewportHost.cs`, `MainWindow.xaml.cs` inkl. neuer UAsset-Handler/Dialoge) wurden mit einem reinen C#-Kompilierlauf gegen generierte XAML-Stubs geprüft (0 Warnungen/0 Fehler); `App.xaml` und `MainWindow.xaml` sind wohlgeformtes XML, `MainWindow.xaml` enthält keine Farb-Literale, und `viewport.js` besteht `node --check`. **retoc 0.1.5 und repak 0.2.3** wurden in dieser Linux-Umgebung geladen und mit den Fixtures ausgeführt (klassisches Pak mit repak verifiziert; IoStore-Build mit retoc `to-zen`/`info`/`list` verifiziert; Deploy in einen Demo-Paks-Ordner); das neue Vorschau-Set nutzt einen echten Classic-CLI-Build mit 2 Änderungen und Deploy. Der echte Viewport (three.js, `viewport.js`) wurde mit dem synthetischen Fixture-Modell in Chromium gerendert; 16 gekennzeichnete Vorschau-PNGs im schwarzen OFMT-Design liegen in `docs/screenshots/` (inkl. UAsset-Workbench-Ansichten mit Zahlenhervorhebung und UI-Settings; am 17.12.2026 mit OFMT-Branding neu gerendert, Renderer unter `tools/screenshot-renderer/`; siehe `docs/screenshots/README.md`).  
**Nicht geprüft:** echter Fortnite-14.60-Build und echte 14.60-Assets, Laden eines gebauten Pakets im Spiel, echte UAssetGUI-/FModel-/Blender-Aufrufe (auf dem Nutzer-PC laut Antwort installiert, in dieser Linux-Umgebung nicht vorhanden), WinUI-XAML-Kompilierung und Klicktest der echten App (Linux: `XamlCompiler.exe`/MakePri nicht ausführbar), WebView2 mit zwei Instanzen. Die Screenshots sind **gerenderte Vorschau, nicht die echte App**.  
**Grenzen:** Nur lokale, rechtmäßig eigene Dateien. Keine Epic-Downloads, keine Schlüssel, keine Entschlüsselung, keine Umgehung von Anti-Cheat/Online-Schutz. Kein 14.60-Build auf diesem Rechner; 14.60-Build-Quelle laut Nutzer: **llamaqwerty's Archive**, sonst **Fortnite Modding Hub** (muss der Nutzer auf seinem PC herunterladen).

---

## 0. Nutzerentscheidungen (15.12.2026)

Diese vier Antworten sind verbindlich für den weiteren Ausbau und ersetzen keine früheren Funktionen, sondern schärfen den Fokus:

1. **Umfang:** „Nur Waffen und Gameplay-Items. Kosmetik (Skins, Spitzhacken, Gleiter, Back Bling, Tänze) ist nicht der Fokus. Behalte sie im Modell, aber baue sie nicht weiter aus. Waffen und Gameplay-Items (z. B. Waffen, Munition, Verbrauchsgüter, Fallen, Utility) bekommen die volle Funktionalität.“
   - **Gameplay-Fokus (voll):** `Weapon`, `Ammo`, `Consumable`, `Trap`, `Utility`, `Item` (generische ItemDefinitions) – lesen, anzeigen, ändern, ersetzen, bauen, deployen, Vorschau/Spiel-Karte, JSON, Property-Baum, Modell-Export.
   - **Kosmetik (lesbar, kein Ausbau):** `Pickaxe`, `Glider`, `BackBling`, `Dance`, `Emote`, `Character`, `Cosmetic`. Bleibt im Item-Modell und ist weiter lesbar (Scan, Eigenschaften, Viewport, JSON-Export, Build/Replace-Funktionen bleiben technisch erhalten, damit bestehende Tests und Modelle gültig bleiben); die Oberfläche startet standardmäßig im Gameplay-Fokus und die Kosmetik-Liste wird nicht erweitert.
   - **Other/Unsupported:** `Unknown`, `Unsupported` bleiben gelistet und **read-only**.
2. **Werkzeuge:** UAssetGUI, FModel, repak, Blender und die meisten anderen sind auf dem Nutzer-PC bereits installiert. Fehlende Werkzeuge holt der Nutzer nach oder wir besorgen sie, wenn es einen offiziellen Download gibt (retoc hat einen offiziellen Download).
3. **14.60-Build:** Quelle ist **llamaqwerty's Archive**; sonst der Download beim **Fortnite Modding Hub**. OFMT lädt weiterhin keine Spiel- oder Build-Dateien herunter.
4. **Viewport:** Die Waffe soll als **Spiel-Karte** erscheinen, mit Stats und Namen. Dazu alles Weitere, was das Item durch das Pak im Spiel sichtbar macht: **Icon, Seltenheit (mit Rarity-Farbe), Munitionstyp, Beschreibung**. Die Karte ist entsprechend erweitert; dieselbe Karte gilt für alle Item-Arten (bei Gameplay-Items zusätzlich Max-Stack, Nutzungsdauer, Kategorie, Verbrauchsgut).

---

## 1. Konzept: ein Item-Modell, eine Ansicht, eine Pipeline

Waffen sind kein Sonderfall mehr. `WeaponRecord`, `WeaponAssetReader`, `WeaponModBuilder`, `WeaponEditedAssetInspector` und die UI tragen weiter ihre historischen Namen (öffentliche API und 22 bestehende Tests bleiben gültig), verarbeiten aber alle Item-Arten über dasselbe Modell:

| Item-Art | Erkennung (Auszug) | Fokus | Status |
|---|---|---|---|
| Weapon (WID) | `WID_*`, Klasse mit `Weapon…ItemDefinition`, `WeaponStatHandle` | Gameplay | unterstützt, voller Weg inkl. Spiel-Karte |
| Ammo | Klasse mit `Ammo…ItemDefinition` (z. B. `FortAmmoItemDefinition`), `Ammo_*`, `AthenaAmmo*` | Gameplay | unterstützt, voller Weg (Asset + DataTable-Zeile) |
| Consumable | Klasse mit `Consumable`/`Healing` (z. B. `FortConsumableItemDefinition`), `Consumable_*`, `AthenaConsumable*` | Gameplay | unterstützt, voller Weg |
| Trap | Klasse mit `Trap` (z. B. `FortTrapItemDefinition`), `Trap_*`, `AthenaTrap*` | Gameplay | unterstützt, voller Weg |
| Utility | Klasse mit `Utility`/`Gadget`/`BuildingItem` (z. B. `FortUtilityItemDefinition`), `Utility_*`, `Gadget_*`, `AthenaUtility*`, `AthenaGadget*` | Gameplay | unterstützt, voller Weg |
| Item | `FortItemDefinition`, `AthenaItem_*`, beliebiger `DataTableRowHandle` | Gameplay | unterstützt, voller Weg |
| Pickaxe | `AthenaPickaxe*`, `Pickaxe_*`, Klasse mit `Pickaxe` | Cosmetic | lesbar, im Modell; kein Ausbau |
| Glider | `AthenaGlider*`, `Glider_*`, Klasse mit `Glider` | Cosmetic | lesbar, im Modell; kein Ausbau |
| Back Bling | `AthenaBackpack*`, `Backpack_*`, `BID_*`, Klasse mit `Backpack`/`BackBling` | Cosmetic | lesbar, im Modell; kein Ausbau |
| Dance | `AthenaDance*`, `Dance_*`, Klasse mit `Dance` | Cosmetic | lesbar, im Modell; kein Ausbau |
| Emote | `EID_*`, `AthenaEmote*`, `Emote_*`, Klasse mit `Emote` | Cosmetic | lesbar, im Modell; kein Ausbau |
| Character / Skin | `CID_*`, `AthenaCharacter*`, `Character_*`, Klasse mit `Character`/`Hero` | Cosmetic | lesbar, im Modell; kein Ausbau |
| Cosmetic | `AthenaCosmetic*`, `Cosmetic_*`, Klassen mit VictoryPose/LoadingScreen/MusicPack/Contrail/Spray/Toy/Banner | Cosmetic | lesbar, im Modell; kein Ausbau |
| Unsupported | bekannte Item-Namensmuster, aber unbekannte Klasse (z. B. `FortMysteryDefinition`) | Other | gelistet, **read-only**; Bearbeiten/Ersetzen/Bauen/JSON-Import wird mit klarer Meldung abgelehnt, auch wenn die Datei auf einen unterstützten Zielnamen umbenannt wurde |

**Modell-Erweiterung für den Fokus:** `ItemKind` behält die bisherigen Werte 1–10 unverändert und ergänzt `Ammo = 11`, `Consumable = 12`, `Trap = 13`, `Utility = 14`. `ItemFocus { Gameplay, Cosmetic, Other }` und `ItemFocusLabels.FocusFor(ItemKind)` ordnen jede Item-Art zu; `WeaponRecord.Focus`, `FocusLabel`, `IsGameplayItem`, `IsCosmeticItem` sind berechnete Eigenschaften (öffentliche API bleibt kompatibel). `ItemFocusLabels.FilterOptions`, `ItemKindLabels.FilterKinds` und `ItemKindLabels.Parse` sind die einzige Quelle für Filter-Labels und -Reihenfolge in UI und CLI. **Unbekannte Klassen bleiben read-only:** Jede Datei mit Item-Namen oder item-artiger Klasse (`…ItemDefinition`, `…Definition`, `…Item`) braucht eine bekannte Klasse aus der Whitelist (`FortItemDefinition`/`AthenaItemDefinition` als generische Items, bekannte Waffen-/Gameplay-/Kosmetik-Klassen); bloße Namenspräfixe wie `WID_` oder `Item_` oder ein beliebiges `…ItemDefinition` machen eine unbekannte Klasse wie `FortMysteryItemDefinition` nicht editierbar. `FortShieldItemDefinition` wird als Consumable erkannt.

Die Item-Erkennung steckt in `ItemClassifier`; alle Item-Arten teilen sich:

- **einen Reader** (`WeaponAssetReader.Scan` mit `ItemScanOptions`, Fortschritt, Abbruch, Parallelität, Index-Cache, Preview-Auflösung),
- **eine Bearbeitungs-/Build-Pipeline** (`WeaponModBuilder`, `WeaponEditedAssetInspector`, `WeaponModPlanner`),
- **eine Inventar-/Viewport-Datenschicht** (`ItemInventory`, `ItemViewportPayloadBuilder`),
- **eine JSON-Schicht** (`ItemJsonService`) und **einen Eigenschaftsbaum** (`ItemPropertyTree`),
- **eine Oberfläche** (Item Studio in der WinUI-App, `items`-CLI, gemeinsamer Asset-Katalog).

Generische Items mit `DataTableRowHandle` (z. B. `ItemData`, `GliderData`, `BackpackData`, `DanceData`, `EmoteData`, `CharacterData`) werden automatisch mit ihrer DataTable und Zeile verknüpft. Die DataTable-Zeile erscheint als Rolle `Stats` („DataTable row“) neben den Asset-Properties. Fehlt die Tabelle oder Zeile, bleibt das Item lesbar, wird aber mit Warnung markiert.

---

## 2. Werkzeuge

Jedes Werkzeug wird auf dem PC gesucht (`PATH`, Umgebungsvariablen `OFMT_*`, übliche Installations-/Downloads-Ordner, optional konfigurierte Pfade). Fehlt es, gibt es eine klare Meldung mit Download-URL und Hinweis – **nie** ein erfundenes Ergebnis und **keinen** automatischen Download. OFMT lädt keine Epic-Dateien und liest nur Dateien des Nutzers.

| Werkzeug | Erkennung / Nutzung in OFMT | Fallback ohne Werkzeug | In dieser Umgebung geprüft |
|---|---|---|---|
| **UAssetAPI** (im Repo, MIT) | Lesen/Schreiben von `.uasset/.uexp` (Single + Split), vollständiges JSON (`SerializeJson`/`DeserializeJson`), rekursiver Property-Snapshot | immer vorhanden (im Projekt) | ja, mit synthetischen Fixtures inkl. JSON-Roundtrip |
| **UAssetGUI** | `StudioToolDetector` findet `UAssetGUI.exe`; `open-uassetgui`/UI-Button startet es mit der gewählten Datei | Ohne UAssetGUI: Bearbeiten direkt in OFMT (Property-Grid), JSON-Export/Import oder eigene `.uasset`-Kopie | Erkennung mit Testdateien; echter Start nicht geprüft (kein UAssetGUI hier) |
| **FModel** | `StudioToolDetector` findet `FModel.exe`; `items fmodel [pfad]`/UI-Button startet FModel ohne Ordnerargument. Der Paks-/Build-Ordner wird in FModel manuell gewählt, die Assets werden dort exportiert und der Exportordner anschließend in OFMT gescannt. | Eigener Reader liest exportierte `.uasset`-Dateien; Export selbst bleibt Sache des Nutzers | Erkennung/Missing-Hinweis getestet; echter Start nicht geprüft |
| **repak** | `PakToolService` nutzt repak für `info`/`list`-Quervergleich und `unpack`; `PakPackService` nutzt repak, wenn vorhanden; `items tools` findet `repak`/`repak.exe` | Eingebauter UAssetAPI-`PakReader`/`PakBuilder` für lesen, auflisten, entpacken, packen, verifizieren | **repak 0.2.3 (Linux) in `/tmp/tools` geladen, SHA256 geprüft; `items tools` meldet FOUND; klassischer Fixture-Build mit repak-Quervergleich OK**; ohne `/tmp/tools` Missing-Hinweis getestet |
| **retoc** | `RetocToolService`: `info`, `list`, `verify`, `to-legacy --version UE4_26`, `to-zen --version UE4_26`; IoStore-Build über `WeaponModBuilder` (`--container iostore`) | Kein Fake-IoStore: fehlt retoc, bricht der IoStore-Weg mit Download-Hinweis ab | **retoc 0.1.5 (Linux) in `/tmp/tools` geladen, SHA256 geprüft; `items tools` meldet FOUND; Fixture-Builds mit `--container iostore` (Ammo, Utility, Rifle) erzeugen `.utoc/.ucas/.pak`; `retoc to-zen`/`info`/`list` exit 0**; echtes Laden in 14.60 ungetestet |
| **Blender** | `items export-model` und UI „EXPORT MODEL (BLENDER)“ nutzen die bestehende `PrototypePipeline`/Blender-Adapter: Modell analysieren und als FBX exportieren. Ein Import zurück in ein Item-`.uasset` ist nicht Teil des Adapters. | Ohne Blender: `.obj/.glb` kann direkt im Viewport betrachtet werden; FBX-Export meldet fehlendes Blender mit Hinweis | Blender fehlt in dieser Linux-Umgebung; laut Nutzer auf dem PC installiert; Modell-Auflösung/Viewport-Daten geprüft, Blender-FBX-Export nicht ausgeführt |

### 2.1 UAssetAPI/UAssetGUI-Funktionen

- **Lesen**: versionierte UE-4.26-Assets, Single- und Split-Export (`.uasset` + `.uexp`).
- **Alle Eigenschaften zeigen**: `items properties <file.uasset>` und `ItemPropertyTree` stellen Structs, Arrays, Maps, Enums, Text, Namen, Tags und Objekt-/Soft-Referenzen rekursiv lesbar dar. Die Property-Grid zeigt zusätzlich Rohwert und lesbaren Wert.
- **Direkt bearbeiten (Property-Grid / `--set`)**: Float, Int, Bool, Enum (Rarity/Tier) in Asset und DataTable-Zeile, mit Validierung und Diff. Structs, Arrays, Maps, Texte, Namen und Referenzen sind im Grid read-only.
- **Alle Eigenschaften ändern (JSON-Weg)**: `ItemJsonService.ExportJson` schreibt die komplette Asset-Struktur; nach Änderung beliebiger Felder (Structs/Arrays/Maps/Text/Referenzen) importiert `ImportJson` das ganze Asset zurück in `.uasset/.uexp` (Split oder Single) und prüft es durch erneutes Öffnen. Das ist ein vollständiger Ersatz, kein Merge. Bestehende Ausgabedateien werden nur mit `overwrite: true` bzw. CLI `--overwrite` überschrieben. Der Build-Weg `--item-json` importiert in ein Temp-Verzeichnis, validiert, zeigt Diff, schreibt unter dem Zielnamen und verifiziert; bei Fehlern wird das Temp-Verzeichnis aufgeräumt.
- **Unsupported-Schutz**: `WeaponEditedAssetInspector.RequireSupported` lehnt nicht unterstützte Ziele, bearbeitete Quellen, Ersetzungsquellen und JSON-Importe vor jedem Schreiben ab; `ItemClassifier` prüft unbekannte Klassen vor Stem-Heuristiken, damit eine umbenannte JSON-Datei nicht als unterstützt gilt.
- **Export unter neuem Namen**: der Builder benennt Exporte im Staging auf den Zielnamen um und legt sie unter dem Zielpfad ab; Originale werden nie überschrieben.
- **UAssetGUI öffnen**: `items open-uassetgui <datei>` bzw. UI-Buttons; fehlt UAssetGUI, erscheint der Download-Hinweis, und OFMT bleibt nutzbar.

### 2.2 repak / retoc / Paketprüfung

- `items pak-info <pak>`, `items pak-list <pak>`, `items pak-extract <pak> <ordner>`, `items pak-pack <ordner> <pak>`, `items pak-verify <pak>`.
- `items retoc-info|list|verify <utoc>`, `items retoc-to-legacy <eingabe> <ausgabeordner> [--filter x] [--keep-shaders]`, `items retoc-to-zen <staging> <out.utoc>`.
- Klassisches Pak: V8B, Zlib, Mount `../../../`; Verifikation liest alle Einträge byteweise und prüft zusätzlich mit repak, wenn installiert.

### 2.3 Werkzeug-Lage und Build-Quelle (15.12.2026)

- **Auf dem Nutzer-PC laut Antwort vorhanden:** UAssetGUI, FModel, repak, Blender und die meisten übrigen Werkzeuge. OFMT findet sie in `PATH`, über `OFMT_UASSETGUI`, `OFMT_FMODEL`, `OFMT_REPAK`, `OFMT_RETOC`, `OFMT_BLENDER` oder in den üblichen Installationsordnern; `items tools` zeigt FOUND/MISSING samt Download-URL. Fehlt `retoc`, ist der offizielle Download `https://github.com/trumank/retoc/releases` genannt (Linux/Windows-Builds); `repak` offiziell `https://github.com/trumank/repak/releases`.
- **In dieser Linux-Umgebung eingerichtet (nur temporär unter `/tmp/tools`, nicht im Repo):** `retoc 0.1.5` und `repak 0.2.3` (Linux x86_64, offizielle GitHub-Releases, SHA256 geprüft). Damit wurden Fixture-Builds und Verifikation ausgeführt. UAssetGUI, FModel und Blender sind hier nicht vorhanden und wurden nicht gestartet; die Windows-Binaries des Nutzers werden nicht angefasst.
- **Was der Nutzer tun muss:** Auf dem PC `items tools` (oder `DETECT`) ausführen und fehlende Werkzeuge in `PATH` legen bzw. `OFMT_*` setzen. Für `retoc`/`repak` reicht das Entpacken des offiziellen Releases; **kein Login und keine Admin-Rechte** für die lokalen Werkzeuge nötig. FModel braucht einmalig die Auswahl des eigenen Paks-/Build-Ordners und den Export der gewünschten Assets; OFMT startet FModel nur.
- **14.60-Build-Quelle:** **llamaqwerty's Archive**, sonst **Fortnite Modding Hub**. Der Build (großer Download) muss vom Nutzer auf seinem PC bezogen werden; hier wird nichts heruntergeladen und kein Build mitgeliefert.

---

## 3. Ablauf und Geschwindigkeit

### 3.1 Durchgehender Ablauf

1. **Quelle laden**: ein Klick auf `SCAN FOLDER` (Ordner/Build/Exporte) oder `SCAN FILE` (`.uasset`, `.pak`), in der CLI `items scan <pfad> [--focus gameplay|cosmetic|all]`.
2. **Fokus und Item wählen**: Die Oberfläche startet mit dem Fokus **„Weapons & gameplay“** (Gameplay-Items: Waffen, Munition, Verbrauchsgüter, Fallen, Utility, generische ItemDefinitions). Die Fokus-Auswahl `FocusFilter` bietet zusätzlich „All items“ und „Cosmetics (readable)“. Die Inventarliste zeigt Icon/Platzhalter, Name, Typ, Seltenheit, Kurzinfo, DataTable-Zeile und ID/Datei; Filter nach Suche, Item-Art, Seltenheit, Munition, „nur unterstützt“, „mit verknüpfter DataTable“. Die Zusammenfassung nennt sichtbare/gesamte Items, Gameplay-, Kosmetik-, Read-only-, 3D- und Icon-Zahlen. In der CLI ist der Standard `all`; `--focus gameplay` bzw. `--focus cosmetic` filtert.
3. **Sehen**: Auswahl lädt das Item sofort in den 3D-Viewport mit **Spiel-Karte** (Name, Art, Seltenheit mit Rarity-Farbe, Icon, Munitionstyp, Beschreibung, Stats-Kacheln, Tags) und zeigt alle Eigenschaften samt DataTable-Zeile.
4. **Ändern oder ersetzen (voller Weg für Waffen & Gameplay-Items)**:
   - Modus A: bearbeitete `.uasset`-Datei(en) wählen **oder** Item-JSON exportieren, extern bearbeiten und importieren;
   - Modus B: Eigenschaft im Grid wählen, Wert eingeben, Änderung hinzufügen;
   - Modus C: anderes unterstütztes Item einsetzen;
   - Modus D: eigenes `.uasset` einsetzen.
5. **Diff ansehen**: alt → neu vor jedem Schreiben, inklusive DataTable-Zeile und Datei-Hash bei externen Dateien.
6. **Bauen**: `BUILD MOD PACKAGE` (Ctrl+B) oder `BUILD + DEPLOY (ONE CLICK)` (F9) mit Classic-Pak oder IoStore; Backup, Split-Staging, Roundtrip, Paket-Verifikation.
7. **Deployen**: `DEPLOY NEW *_P FILES` (Ctrl+D) kopiert nur neue Dateien in den gewählten Paks-Ordner, überschreibt nie.

**Fokus- und Kosmetikregel im Ablauf:** Waffen und Gameplay-Items durchlaufen die Schritte 1–7 vollständig (inkl. Ersetzen, DataTable-Zeile, IoStore/Classic, JSON, Modell-Export). Kosmetik bleibt im selben Modell lesbar (Schritte 1–3, Eigenschaften, JSON-Export; die vorhandenen Build-/Replace-Wege bleiben für Kompatibilität und Tests bestehen), wird aber nicht weiter ausgebaut und ist im Standardfokus ausgeblendet. Die Ersetzungs-Kandidatenliste (`ReplacementCandidates`) zeigt nur Items desselben Fokus, damit ein Gameplay-Item nicht versehentlich durch Kosmetik ersetzt wird. **Keine Sackgasse im Filter:** Wählt man im Art-Filter eine Kosmetik-Art (z. B. Pickaxe), schaltet `AlignFocusToKind` den Fokus automatisch auf „Cosmetics (readable)“; bei einer Gameplay-Art auf „Weapons & gameplay“ und bei „Unsupported“ auf „All items“, damit die gewählte Art nie durch einen widersprüchlichen Fokus unsichtbar bleibt. `SelectItemById` schaltet bei Bedarf automatisch auf „All items“. Unsupported Items bleiben in jedem Fokus read-only.

Tastenkürzel im Item Studio: **Ctrl+O** Scan Folder, **Esc** Scan abbrechen, **Ctrl+B** Build, **F9** Build + Deploy, **Ctrl+D** Deploy, **Ctrl+S** Item-JSON exportieren, **F5** Viewport zurücksetzen, **R** im Viewport zurücksetzen.

### 3.2 Performance und Stabilität

- **Parallelität**: `WeaponAssetReader.Scan` liest Kandidaten parallel (`MaxDegreeOfParallelism`, Standard mindestens 2).
- **Fortschritt & Abbruch**: `IProgress<ItemScanProgress>` meldet `Completed/Total/CurrentFile`; UI zeigt Fortschrittsbalken und `CANCEL` (Esc); die CLI gibt Zwischenstände aus; `CancellationToken` bricht den Scan ab und behält in der UI die vorherigen Ergebnisse.
- **Index-Cache**: JSON-Cache pro Scan-Wurzel unter `%TEMP%\OFMT\item-index` (bzw. `ItemScanOptions.CacheDirectory`, auf Windows z. B. `%LOCALAPPDATA%\Temp`), Schlüssel = Dateipfad + Zeitstempel/Größe von Asset/Companions/verknüpfter DataTable, globaler Preview-Signatur (alle Preview-Dateien und `.preview.json` im Scan-Baum) und Verzeichnis-Stempel. Einträge mit noch nicht aufgelöstem DataTable-Handle werden nicht aus dem Cache übernommen, sondern neu gelesen; so werden später hinzugefügte DataTables oder Previews erkannt. `DataTablesFound` wird auch bei Cache-Treffern aus den Items abgeleitet. `--no-cache`/`--refresh` erzwingen einen Neuscan.
- **Single-File-Scan**: `ItemScanOptions.ResolveNearbyDataTables` (aktiv in `items scan`, `items viewport`, `items export-model` und im Item Studio; Legacy-`weapons scan` bleibt unverändert) sucht die verknüpfte DataTable bei einem einzelnen `.uasset` im Asset-Ordner, in `DataTables`/`Tables`/`Weapons`/`Athena/Items` oder bis zu vier Elternordnern. So funktionieren auch Stat-Änderungen an einer einzelnen exportierten Datei.
- **Preview-Auflösung ohne erneutes Parsen**: ein Preview-Index über alle Dateien im Scan-Ordner ordnet Icons/Meshes nach Stamm zu; Sidecar `<stem>.preview.json` mit `model`/`icon` relativ oder absolut; sonst gleicher Ordner bzw. `Previews`, `Models`, `Icons`.
- **Keine UI-Blockade**: Scans, Tool-Erkennung, JSON-Import/Export, Modell-Export und Build laufen über `Task.Run`; die Oberfläche bleibt bedienbar.

---

## 4. Viewport und Inventar

### 4.1 3D-Viewport (`src/Ofmt.App/Viewport`)

- **Echtes Modell**: OBJ (+MTL), FBX, GLB, glTF über die gebündelten three.js-Loader; Anzeige des tatsächlichen Meshes, keine Dateivorschau.
- **PBR-Darstellung**: `MeshStandardMaterial` mit Umgebungslicht aus einer im Code erzeugten Studio-Umgebungskarte (`PMREMGenerator`), Key-/Rim-/Fill-Licht, `PCFSoftShadowMap`, Schattenfänger-Boden, Tone Mapping (ACES), Grid; Texturen mit korrektem Color-Space, Alpha-Test, `computeVertexNormals` falls Normale fehlt.
- **Bedienung**: Orbit (Ziehen), Zoom (Mausrad), Pan (Rechtsziehen), Reset (Button/F5/R), Wireframe optional, Grid optional, Auto-Rotate über die Viewport-API.
- **Spiel-Karte (15.12.2026 ausgebaut):** Die Karte erscheint wie im Spiel: Rarity-Farbakzent am Kartenrand und an der Seltenheitszeile, Icon, Name, Art, Seltenheit, Munitionstyp-Chip (bei Waffen z. B. `AthenaAmmoDataRifles`; bei anderen Items aus der Eigenschaft `AmmoType`/`AmmoData`/`Ammo`/`AmmoName`/`AmmoClass`, falls vorhanden), Beschreibung (Asset-Property bzw. DataTable-Spalte `Description`, lokalisierte Platzhalter werden nicht angezeigt), Stats als zweispaltige Kacheln, Tags, kleiner Modell-Hinweis bzw. Read-only-Hinweis. Bei Waffen: Rarity, Damage, Fire rate, Magazine, Reload, DPS (calc.), Ammo, Row. Bei Gameplay-Items zusätzlich Max stack (`MaxStackSize`), Use time (`UseDuration`), Category und Consumable (`bIsConsumable`), sofern in Asset/DataTable vorhanden; effektive Werte kommen bevorzugt aus der verknüpften DataTable-Zeile. Die Karte ist für die 360-px-Viewporthöhe kompakt gestaltet (passt ohne Scrollen). Das Datenmodell `ItemViewportPayload` wurde abwärtskompatibel um `Description`, `AmmoType`, `RarityColor`, `Focus`, `FocusLabel` erweitert; `ViewportHost` gibt diese Felder an `loadItem` weiter, `renderItemCard` setzt CSS-Variable `--rarity-accent`.
- **Ehrlicher Kein-Modell-Zustand**: Fehlt ein Modell, zeigt der Viewport eine klare Meldung mit nächstem Schritt (FModel/Blender-Export oder `<stem>.obj/.fbx/.glb/.gltf` bzw. `<stem>.preview.json`), das Icon bleibt sichtbar; es wird keine Geometrie erfunden.
- **Datenvertrag**: `ItemViewportPayload` (Modellpfad/-format, Icon, HasModel/HasIcon, Skalierung, CardStats, Tags, Hint) wird von `ItemViewportPayloadBuilder` gebaut und von `ViewportHost.LoadItemAsync` per virtueller https-Host-Adresse lokal gestaget und an `window.ofmtViewport.loadItem` übergeben. Der bestehende `loadAsset`-Weg des Asset Browsers bleibt erhalten. Jeder ViewportHost nutzt einen eigenen Runtime-Ordner (`viewport-runtime` bzw. `viewport-runtime-item`), damit das Initialisieren des zweiten Viewports die gestagten Dateien des ersten nicht löscht.
- **Design-Update 16.12.2026:** Der Viewport nutzt neutrale Schwarztöne/Studio-Lichter ohne Blau oder Cyan; die Rarity-Farbe erscheint nur an der Item-Karte (Kante + Seltenheitszeile). Die Steuerleiste (WIREFRAME/GRID/RESET) sitzt in `MainWindow.xaml` jetzt **oben links** (`HorizontalAlignment=Left`, `VerticalAlignment=Top`), damit sie die Karte rechts nie überlagert. Sehr lange Kartenwerte (> 16 Zeichen, z. B. Ammo/Row) bekommen in `viewport.js` die Klasse `long` und werden in `styles.css` einzeilig mit Ellipsis statt mit Wortbruch dargestellt. Bewegung ist über `prefers-reduced-motion` reduzierbar.

### 4.2 Inventar und Item Studio

- **Inventar**: Liste mit Icon/Platzhalter, Name, Typ, Seltenheit, Kurzinfo, DataTable-Zeile, ID/Datei; Fokus-Auswahl (`FocusFilter`: „Weapons & gameplay“ als Standard, „All items“, „Cosmetics (readable)“), Filter und Suche; Übersicht mit sichtbar/gesamt, Gameplay-, Kosmetik-, Read-only-, 3D- und Icon-Zahlen (`ItemInventorySummary.Gameplay/Cosmetics`). `ItemInventoryFilter.Focus` filtert dieselbe Logik in CLI und UI.
- **Klick im Inventar** lädt Item-Karte/Viewport und Eigenschaften; Ändern/Ersetzen starten direkt in den Modi rechts.
- **Lokale Werkzeuge** im linken Bereich: Status aller fünf Werkzeuge, `DETECT`, `UASSETGUI`, `FMODEL`.
- **Eigenschaften**: Suche, Filter (alle/editierbar/Item-Asset/DataTable-Zeile), Rohwert + lesbarer Wert + EDIT/READ; die Bearbeitung erfolgt rechts in Modus B (das frühere Feld unter der Liste ist weg).
- **Design- und Ablauf-Update 16.12.2026:** Die Oberfläche ist auf drei klare Spalten (Quelle/Inventar · Item/Viewport/Eigenschaften · Edit/Build/Compare/Build & Deploy/Last Build/Aktivität) mit ruhigem Schwarz, Graustufen und weißem Akzent umgestellt (`docs/DESIGN_SYSTEM.md`). Topbar mit Segment-Umschalter Library/Item Studio und getrennten Statusbars; seltene Optionen in Expandern („Source details & focus“, „Filters & options“, „Export & exchange“, „Folders & deploy target“, „Activity log“); jede Liste hat einen Leerzustand. Rechts oben steht der dynamische **Nächste Schritt** (`ItemWorkflowAdvisor.Advise`, getestet in `ThemeAndWorkflowTests`). Ein Klick auf eine EDIT-Eigenschaft füllt `EditValue` mit dem aktuellen Wert und schaltet bei Modus A ohne bearbeitete Quelle automatisch auf Modus B; `ADD CHANGE` leert das Feld und zeigt den Diff. Jede Eingabe, die das Paket beeinflusst (Item, Modus, Container, Mod-Name, Workspace, Build-Ordner, bearbeitete Dateien, Ersetzung, eigenes Asset), ruft `InvalidateBuildResult()` auf und verwirft das alte Build-Ergebnis, damit nie veraltet deployt wird; der Paks-Ordner ist nur das Deploy-Ziel und lässt ein fertiges Paket bestehen. **Build/Deploy-Zustand:** `ItemBuildActions.Resolve` (in `ItemWorkflowAdvisor.cs`, getestet in `ThemeAndWorkflowTests`) ist der einzige Besitzer der Button-Zustände. Nach erfolgreichem BUILD PACKAGE wird die primäre Aktion zu „DEPLOY NEW FILES“ und deployt das fertige Paket ohne Neubau (F9), sobald ein Paks-Ordner gewählt ist; ohne Ordner bleibt sie deaktiviert und der Nächste Schritt führt zum Ordner. Bauen ist gesperrt, solange ein un-deploytes oder deploytes Paket besteht, bis eine Eingabe geändert wird; nach erfolgreichem Deploy sind alle drei Buttons deaktiviert, der Statuspunkt ist grün (`StudioPalette.SuccessBrush`) und der Nächste Schritt zeigt „Deployed“. Diff-Details kürzen lange SHA-256-Rohwerte auf 12 Zeichen + Ellipsis (`WeaponChange.DetailLine`), die vollständigen Hashes bleiben in `OldRaw`/`NewRaw`. Tertiärtext und Platzhalter nutzen `#8E8E94` (Kontrast ≥ 4,5:1 auf Fläche und Fenster); `StudioPalette.cs` wird per Test gegen alle Farbwerte in `App.xaml` abgeglichen.
- **JS/HTML/CSS** wurden mit `node --check` bzw. XML-Prüfung kontrolliert. Die echte WebView2-Ansicht der WinUI-App konnte hier nicht gestartet werden; der Viewport (echtes `Viewport/`-Modul mit three.js) wurde stattdessen in Chromium mit dem Fixture-Modell gerendert (siehe 4.3). Die Viewporthöhe im Item-Studio wurde von 300 auf 360 px erhöht, damit die kompakte Spiel-Karte vollständig sichtbar ist.

### 4.3 Screenshots (gerenderte Vorschau, nicht die echte App)

Die WinUI-App ist in dieser Linux-Umgebung nicht startbar (`XamlCompiler.exe`/MakePri nicht ausführbar, kein Windows/WebView2). Deshalb wurden **keine echten App-Screenshots** erzeugt und keine erfunden. Stattdessen liegen in `docs/screenshots/` **16 gekennzeichnete PNGs im schwarzen OFMT-Design**, erstellt mit dem reproduzierbaren Renderer unter `tools/screenshot-renderer/` (Playwright/Chromium) aus:

- dem echten `src/Ofmt.App/Viewport/`-Code (three.js, `viewport.js`, `styles.css`, `index.html`) mit dem synthetischen Fixture-Modell `WID_Assault_Auto_Athena_R_Ore_T03.obj` und den echten Viewport-Payload-Daten (Name, Typ, Seltenheit, Rarity-Farbe `#3d8bff`, Munitionstyp, Beschreibung, 8 Karten-Stats). Das synthetische Fixture-Icon (Schachbrett-Testmuster) wird in der Vorschau ausgeblendet; die echte App zeigt echte Item-Icons.
- einem statischen HTML/CSS-Nachbau der neuen Oberfläche anhand von `App.xaml`/`MainWindow.xaml` (Farben, Radien, Karten, Spalten, Bedienelemente, Leerzustände, Statusbars) mit echten Fixture-Scan-Daten aus dem lokalen Demo-Ordner (15 Item-Dateien: 8 Waffen/Gameplay, 6 Kosmetik lesbar, 1 read-only; Fokus „Weapons & gameplay“ zeigt 8; der Generator-Standardsatz mit `--gameplay-extras` hat 14 Items, im Demo-Ordner kam ein Custom-Asset hinzu) und einem echten Classic-CLI-Build-/Deploy-Ergebnis (`AssaultRifle_Premium`, Rarity Rare → Epic, `Stats.DmgPB` 31 → 35, 2 Verifikations-Roundtrips, 4 Pak-Dateien byte-for-byte, 1 deployte `.pak` mit 3.559 Bytes). Die Vorschauen zeigen den Zustand nach dem Deploy ehrlich: Statuspunkt grün, alle drei Build/Deploy-Buttons deaktiviert, „Nächster Schritt: Deployed“; Compare in `05` enthält die 15 Änderungen, die `PlanReplacementChanges` für Assault Rifle → Pump Shotgun erzeugt (im sichtbaren Ausschnitt die ersten fünf).

**Jedes Bild trägt sichtbar die Kennzeichnung „GERENDERTE VORSCHAU · NICHT DIE ECHTE APP“** (Badge im Titelbalken der Gesamtansichten, Kennzeichnungsleiste oben in den Detailbildern, zusätzlich diagonales Wasserzeichen). Pfade unter `/tmp/...` und die synthetischen Assets sind Beispieldaten; ein Beispiel-Toolstatus wird nicht mehr vorgetäuscht.

| Datei | Inhalt |
|---|---|
| `docs/screenshots/00-asset-library.png` | Gesamtansicht 3040×1960 (2×): Asset Library mit Projektkarte, Bibliothek, letzten Importen, Ordnerbaum, Suche/Filter, Kacheln, Inspector und FILE-Karte |
| `docs/screenshots/01-inventar.png` | Gesamtansicht 3040×1960 (2×), Item Studio Ausgangszustand (Modus A): Quelle, eingeklappte Werkzeuge, Inventar im Gameplay-Fokus, Item-Kopf, Viewport mit Spiel-Karte, Eigenschaften, EDIT & BUILD/Compare |
| `docs/screenshots/02-viewport-item-karte.png` | Detail 1308×796: echter Viewport mit Modell und Spiel-Karte; Steuerleiste oben links, Karte rechts (WEAPON, RARE, Munitionstyp, Name, Beschreibung, 8 Stats, Modell-Hinweis) |
| `docs/screenshots/03-eigenschaften.png` | Gesamtansicht 3040×1960 (2×): Modus B, Filter „DataTable row“, `DmgPB` ausgewählt, gestagte Änderung 31 → 35, Compare, „Nächster Schritt: Review the diff“, Build & Deploy |
| `docs/screenshots/03b-eigenschaften-detail.png` | Detail 1308×910: Eigenschaftsliste (DataTable-Zeile) mit Wert, Rohwert, Rolle STAT TABLE und EDIT/READ |
| `docs/screenshots/04-build-deploy.png` | Gesamtansicht 3040×1960 (2×), rechte Spalte gescrollt: BUILD & DEPLOY (AssaultRifle_Premium, Classic, Buttons nach Deploy deaktiviert), LAST BUILD mit Pfaden und Verifikation, Beginn des Deploy-Erfolgs, grüner Statuspunkt |
| `docs/screenshots/04b-build-deploy-detail.png` | Detail 904×4454: rechte Spalte vollständig: „Deployed“, Compare, BUILD & DEPLOY inkl. Ordner und deaktivierten Buttons nach Deploy, LAST BUILD mit Verifikation, Deploy-Erfolg, ACTIVITY LOG |
| `docs/screenshots/05-ersetzen.png` | Gesamtansicht 3040×1960 (2×), Ansatz C: „Pump Shotgun“ als Ersatz, Compare mit 15 Änderungen (Asset-Datei, Rarity, Tier, Stat-Table-Zeile, Ammo-Typ im sichtbaren Ausschnitt; gekürzte Hashes), „Review the diff“, Beginn Build & Deploy |
| `docs/screenshots/06-uasset-workbench.png`, `06b-uasset-workbench-json.png`, `06c-uasset-workbench-container.png`, `08-datatable-workflow.png` | UAsset-Workbench-Vorschauen (PROPERTIES mit Undo/Redo/Clipboard/HIDE READ-ONLY/Map-Overrides, JSON, CONTAINER-Baum, DataTable-Workflow); Stand Runde 7 |
| `docs/screenshots/07-ui-settings.png`, `09-paths-settings.png`, `10-cook-datatable.png` | Settings (inkl. Karte `UASSET WORKBENCH`), `PATHS & TOOLS` mit 13 Pfadfeldern, Item-Studio-Karten `DATATABLE`/`COOK ASSETS` |

Hinweis: Die Screenshots zeigen Fixture-/Beispieldaten (synthetische Assets, Pfade unter `/tmp/...`), nicht die spätere echte 14.60-Datei des Nutzers. `docs/screenshots/README.md` fasst dies zusammen; das Designsystem steht in `docs/DESIGN_SYSTEM.md`.

---

## 5. Weitere Projekt-Integration

### 5.1 Core/Assets/Katalog/Import

- `AssetKind.Item = 3`; `AssetPathGuard` unterstützt `.uasset`, schützt weiterhin echte Spielinstallationen (`Fortnite/Content/Paks`, `FortniteGame/Content/Paks`, `Binaries`, `Epic Games/Fortnite`), erlaubt aber Projekt-/Exportbäume unter `FortniteGame/Content`.
- `AssetMetadata` erweitert um `ItemKind`, `ClassName`, `Rarity`, `ItemId`, `GamePath`, `DataTable`, `DataTableRow`, `ItemSupported`, `ModelPath`, `IconPath`, `IsItem`.
- `AssetImportService` importiert Item-`.uasset` über denselben Item-Reader, legt Metadaten an und nutzt ein PNG-Icon als Katalog-Thumbnail. In der Ordner-Erkennung werden DataTables/unpassende `.uasset` übersprungen; ein direkter Import einer DataTable wird mit klarer Meldung abgelehnt.
- Asset Browser: Filter „Items“, Format „UASSET“, Item-Bereich im Inspector (Art, Klasse, Seltenheit, Support, DataTable, Game-Pfad, Modell, Icon), Button `OPEN IN ITEM STUDIO` und Doppelklick auf ein Item öffnet es direkt im Item Studio an der richtigen Stelle.
- Katalogsuche schließt `metadata_json` ein (Suche nach Item-Art/Klasse/Seltenheit).

### 5.2 CLI

Alle alten `weapons`-Befehle bleiben erhalten; neu ist `items` (Alias `item`):

```text
items tools [--json <datei>]
items inspect <pfad>
items scan <dateiOderOrdner> [--focus gameplay|cosmetic|all] [--kind <art>] [--search <text>]
           [--rarity <text>] [--only-supported] [--with-model] [--with-linked-data]
           [--detail <id>] [--cache <ordner>] [--no-cache] [--refresh] [--json <datei>]
items properties <datei.uasset> [--json <datei>]
items export-json <datei.uasset> [--out <datei.json>]
items import-json <datei.json> [--out <datei.uasset>] [--single] [--overwrite]
items viewport <quelle> [--item <id>] [--json <datei>]
items build <quelle> [--item <id>] [--item-json <datei.json>]
            [--set <[Role.]Property=Value> ...]
            [--replace-item <idOderDatei> | --replace-custom <datei.uasset>]
            [--edited-wid <datei.uasset>] [--edited-table <datei.uasset>]
            [--name <modName>] [--out <workspace>] [--container classic|iostore]
            [--build-folder <pfad>] [--paks <PaksOrdner>]
items export-model <quelle> [--item <id>] [--out <ordner>] [--blender <pfad>] [--scale <wert>] [--no-textures]
items pak-info|list|extract|pack|verify ...
items retoc-info|list|verify|to-legacy|to-zen ...
items open-uassetgui <datei.uasset>
items fmodel [pfad]
```

`items scan` akzeptiert neu `--focus gameplay|cosmetic|all` (Standard `all`; Gameplay = Weapons, Ammo, Consumables, Traps, Utility, generische Items; Cosmetic = die bisherigen Kosmetik-Arten). Die Ausgabe nennt zusätzlich die Fokus-Aufteilung. `weapons build` akzeptiert zusätzlich die Aliasse `--item`, `--replace-item` und `--item-json`. `items import-json` überschreibt bestehende Ausgabedateien nur mit ausdrücklichem `--overwrite`. `items fmodel [pfad]` startet FModel ohne Ordnerargument und nennt den Pfad nur als Auswahlhinweis; der Paks-Ordner wird in FModel manuell gewählt.

### 5.3 Fixtures

`tools/Ofmt.WeaponFixtureGenerator generate <ordner> --items [--split] [--uassetgui-edits] [--gameplay-extras]` erzeugt zusätzlich zu den unveränderten Waffen-Fixtures: Pickaxe, Glider, Back Bling, Dance, Emote, Character, generisches `FortItemDefinition`, ein nicht unterstütztes Item (`FortMysteryDefinition`), die gemeinsame DataTable `AthenaItems` mit sieben Zeilen sowie kleine OBJ-Modelle und PNG-Icons (Sidecar-, gleicher-Ordner- und Icon-only-Fälle, bewusst fehlende Previews). **Ohne `--gameplay-extras` bleibt der Standardsatz bei 10 Items** (bestehende Tests unverändert). Mit `--gameplay-extras` kommen vier Gameplay-Items dazu (`Ammo_Rifle_Default` / `FortAmmoItemDefinition`, `Consumable_Medkit_Default` / `FortConsumableItemDefinition`, `Trap_Floor_Default` / `FortTrapItemDefinition`, `Utility_LaunchPad_Default` / `FortUtilityItemDefinition`) mit DataTable-Zeilen (MaxStackSize, UseDuration, bIsConsumable, Category, Description), Icons und denselben Edit-/Build-Wegen → 14 Items (7 Gameplay, 6 Kosmetik, 1 Other). Das Rifle-Fixture erhält eine `Description`-Property und ein synthetisches, gewehrahnliches OBJ-Preview (Stock, Receiver, Barrel, Magazin, Griff, Visier), damit die Spiel-Karte in Fixture und Vorschau vollständig ist. Alle Dateien sind synthetische Testdaten, keine Spielinhalte.

---

### 5.4 Umbenennung auf OFMT (16.12.2026)

Das Programm wurde vollständig von „S9 Studio“ auf **OFMT** umbenannt – nur Name und Branding, keine Funktion:

- **Projekte/Assemblies:** `OFMT.slnx`; `src/Ofmt.{App,AppLogic,Assets,Cli,Core,Infrastructure,Mesh,Pipeline,Runtime,Textures,Weapons}`; `tests/Ofmt.Tests`; `tools/Ofmt.{TestAssetGenerator,WeaponFixtureGenerator}`; Namespaces `Ofmt.*`; Exception `OfmtException`; Manifest `ofmt`.
- **Executables/CLI:** App und CLI heißen `ofmt.exe` (CLI zusätzlich `ofmt.dll`); CLI-Ausgaben und Hilfe sprechen von „OFMT“; Unterbefehle (`weapons`, `items`, `asset`) bleiben unverändert.
- **Oberfläche:** Fenstertitel und Seitentitel „OFMT — …“, Topbar-Monogramm **O** mit Wortmarke „OFMT“, Statusbars „OFMT“, Leerzustände/Fehlermeldungen und Viewport-Titel auf OFMT umgestellt.
- **Pfade/Protokolle:** `%LOCALAPPDATA%\OFMT` (Settings, Logs `ofmt-YYYYMMDD.log`, Katalog, Thumbs, Viewport-Runtime, Exporte, `weapon_mods`, Tools); Temp-Ordner `ofmt-*`; Schemas `ofmt.{weapon-mod,raw-asset,raw-cook,mod-install,descriptions,cook}/1`; Raw-Sidecar `.ofmtraw.json`; Mod-Namensvorgabe `OFMT_<itemId>`; Viewport-Brücke `window.ofmtViewport`; virtuelle Seite `ofmt.local`; Blender-/Tool-Umgebungsvariablen `OFMT_*` mit `ONYXSTUDIO_*` als Fallback.
- **Altdaten-Übernahme:** `LegacyDataMigration.EnsureMigrated()` übernimmt beim ersten Start fehlende Dateien zuerst aus `%LOCALAPPDATA%\OnyxStudio` (bisheriger Name, inklusive `settings.json` und extrahierter `Tools`), danach aus dem älteren `%LOCALAPPDATA%\S9Studio` nach `%LOCALAPPDATA%\OFMT` (Settings, Katalog, `weapon_mods`, Exporte, Tools usw.); vorhandene neue Dateien werden nie überschrieben, alte Ordner bleiben unangetastet, `webview2`-/`viewport-runtime`-Caches werden nicht kopiert; die Marker-Datei `.migrated-from-legacy` im neuen Ordner wird erst geschrieben, wenn alle Kopien geklappt haben (fehlgeschlagene Kopien werden beim nächsten Start erneut versucht). Aufruf in App-Start, CLI-Start und `AppSettings.Load()` (ohne expliziten Pfad). Alte `.onyxraw.json`-Sidecars werden gelesen und beim Speichern als `.ofmtraw.json` geschrieben.
- **Doku/Vorschauen:** Alle Doku-Dateien, Lizenzhinweise, Tutorials, Werkzeuge und das Screenshot-README tragen den neuen Namen. Die 16 Vorschauen wurden am 17.12.2026 mit OFMT-Branding neu gerendert; der Renderer liegt unter `tools/screenshot-renderer/`.
- **Bewusst alte Namen (nur Kompatibilität, dokumentiert in [`LEGACY_COMPATIBILITY.md`](LEGACY_COMPATIBILITY.md)):** `OnyxStudio`/`S9Studio` und `ONYXSTUDIO_*` als Migrations-/Env-Fallback in `OfmtIdentity.cs`, `LegacyDataMigration.cs` und `BrandingAndMigrationTests.cs`; `.onyxraw.json` als Lesefallback in `RawAssetEditor.cs`. Der nicht mehr benötigte Blender-Protokoll-Fallback `ONYXSTUDIO_STAGE` wurde in `BlenderService.cs` entfernt; `export_fbx.py` verwendet ausschließlich `OFMT_STAGE`. In den unveränderten Fremdbibliotheken (`UAssetAPI/`, `UFMT/`) können alte Bezeichner vorkommen; sie sind nicht Teil des OFMT-Builds.

## 6. Tests und Nachweise

| Prüfung | Ergebnis |
|---|---|
| Neue `ThemeAndWorkflowTests` (16.12.2026) | **15 Tests** – alle bestanden (neutrale Palette/weißer Akzent/keine Alt-Blau-Werte inkl. Tertiärkontrast ≥ 4,5:1, zentrale Templates/Tokens/WinUI-Overrides, keine Farb-Literale in `MainWindow.xaml`, Palette-Nutzung in ViewModels inkl. `SuccessBrush`/`success: true`, 1:1-Abgleich `StudioPalette.cs` ↔ `App.xaml`, Viewport-Neutralität, Usecase-Controls/Leerzustände, `ItemWorkflowAdvisor`, Build/Deploy-Zustandsmaschine `ItemBuildActions` inkl. Deploy-Umschaltung und Sperre nach Deploy, Verdrahtung des primären Buttons, ViewModel-Verdrahtung, gekürzte Hashes in Diff-Details, kollisionsfreie Viewport-Steuerleiste/lange Statwerte, zentrale Verdrahtung des Zahlen-Systems in Theme/XAML/Dialogen/Viewport, Verdrahtung von UI-Settings, DataTable-Anlage/-Verknüpfung, Beschreibungen und CLI-Parität) |
| Neue `UAssetWorkbenchTests` (16.12.2026) | **13 Tests** – alle bestanden (NumberHighlighter, NumberDiff, Engine-Versionen, Öffnen Single/Split/`.uexp`/Fehler, 22 Add-Kinds, Editieren aller Typen inkl. verschachtelter Structs/Arrays/Sets/Maps, Duplicate/Delete, DataTable-Zeilen/Filter, Baum-/Zahlen-Markierung inkl. Object-Package-Index und `IsNumericKind`, Read-only-Spezialtypen mit SoftObjectPath-Roundtrip, JSON/Binary-Read-back/Quellschutz, Staging-Schutz bei fehlgeschlagenem Überschreiben, `CreateDataTable`/`AddTableColumn`/`LinkDataTableRow`-Roundtrip inkl. leerer Tabelle, Duplikat-/Fehlerfällen und neuem Handle) |
| Neue `UiSettingsTests` (16.12.2026) | **5 Tests** – alle bestanden (Defaults, Save/Load-Roundtrip aller UI-Optionen inkl. Erhalt von `BlenderPath`/`ExportRoot`, atomarer Save ohne Temp-Reste, Normalisierung/Clamping inkl. Sidebar 220–360, kaputtes JSON → Defaults, `Clone`-Unabhängigkeit) |
| Neue `StudioDescriptionsTests` (16.12.2026) | **5 Tests** – alle bestanden (jede bekannte Property/Typ/Konzept/Header nichtleer, DataTable-/Damage-/Item-Link-Inhalte, unbekannt → leer, case-insensitiv, `FloatProperty`/`Struct · …`/`Row · …`, vollständiger Waffen-Katalog, Header-/Item-Properties im Fixture beschrieben) |
| Filter `ThemeAndWorkflowTests` + `UAssetWorkbenchTests` + `UiSettingsTests` + `StudioDescriptionsTests` | **38 von 38 bestanden** |
| `dotnet build src/Ofmt.Weapons/Ofmt.Weapons.csproj -c Release` | 0 Warnungen, 0 Fehler |
| `dotnet build src/Ofmt.Cli/Ofmt.Cli.csproj -c Release` | 0 Warnungen, 0 Fehler |
| `dotnet build tests/Ofmt.Tests/Ofmt.Tests.csproj -c Release -p:EnableWindowsTargeting=true` | 0 Warnungen, 0 Fehler |
| Neue `ItemStudioTests` | **23 Tests** – alle bestanden (Klassifikation/Scan/Previews, strikte Unbekannt-Klassen-Ablehnung auch für `…ItemDefinition`-Klassen, Fokus-/Art-Label-Roundtrip, Gameplay-Fokus + Focus-Filter + Summary, Gameplay-Items mit Icons/DataTable/Spiel-Karten-Payload, Gameplay-Build/Replace inkl. Trap-Build und Consumable-JSON-Roundtrip, Cache/Fortschritt/Abbruch, Cache-Invalidierung bei nachgereichter DataTable, Inventarfilter, Viewport-Payload, JSON-Roundtrip + Build, JSON-Überschreibschutz, generischer Item-Build + Unsupported-Ablehnung inkl. umbenannter JSON-Quelle, Ersetzen, Single-File-DataTable-Auflösung, Werkzeug-Erkennung, Pak-Service, retoc-Hinweis, Property-Baum, Asset-Import/Katalog, PathGuard) |
| Bestehende `WeaponModdingTests` | 22 von 22 bestanden |
| Kombinierter Filter `ItemStudioTests` + `WeaponModdingTests` + `AssetCatalogTests` | **52 von 52 bestanden** |
| Gesamte Testsuite (`dotnet test … -c Release -p:EnableWindowsTargeting=true`, 17.12.2026) | **349 bestanden, 0 fehlgeschlagen, 5 übersprungen (354 gesamt)**. Die 5 übersprungenen Tests sind `[AssimpFact]`-Tests (`AssimpFbxImportTests` 2, `AssetImportTests` 2, `PipelineAnalysisTests` 1), weil der native Assimp-Loader unter Linux nicht ladbar ist (glibc 2.43 fehlt); unter Windows laufen sie mit. Die beiden `ProcessRunnerTests` wurden plattformunabhängig gefixt. Details und neue Tests in `docs/COMPLETE_GUIDE.md`, `docs/LEGACY_COMPATIBILITY.md` und `BrandingAndMigrationTests.cs`. |
| App-C#-Prüfung (Stub-Kompilierung ohne XAML-Compiler) | `ViewModels/*`, `ViewportHost.cs`, `MainWindow.xaml.cs`, `Theme/StudioPalette.cs`: 0 Warnungen, 0 Fehler (Stand 16.12.2026) |
| `App.xaml` + `MainWindow.xaml` XML-Prüfung | beide wohlgeformt; `MainWindow.xaml` ohne Hex-Farb-Literale, alle `StaticResource`-Verweise vorhanden |
| `viewport.js` `node --check` | Syntax ok |
| Gerenderte Vorschau (`docs/screenshots/`) | 12 PNGs im neuen schwarzen Design mit Chromium/Playwright erzeugt; echter Viewport-Code (three.js) + Fixture-Modell gerendert (Karte ohne Überlappung mit der Steuerleiste, lange Stats einzeilig); echte Fixture-Scan-Daten und echter Classic-CLI-Build/Deploy (2 Änderungen, 1 deployte `.pak`, 3.559 Bytes); neu `07-ui-settings.png` (UI-Settings-Workspace) und `08-datatable-workflow.png` (DataTable-Hilfe, `+ ROW`, `+ COLUMN`, `NEW DATATABLE`, `LINK DATATABLE ROW`); alle Bilder sichtbar als „GERENDERTE VORSCHAU · NICHT DIE ECHTE APP“ gekennzeichnet; keine echte App-Aufnahme |

### Manuelle CLI-Läufe mit Fixtures (alle ausgeführt)

- `items tools` ohne Zusatzpfade → UAssetGUI/FModel/Blender fehlen, klare Download-Hinweise, Fallbacks genannt; **mit `PATH=/tmp/tools:$PATH`** → `[FOUND] repak: /tmp/tools/repak` und `[FOUND] retoc: /tmp/tools/retoc`.
- `items scan <fixture-Ordner> --json` (Standard) → 10 Items, 9 unterstützt, 1 read-only, 5 mit 3D-Modell, 4 mit Icon, 2 DataTables (AthenaItems, AthenaRangedWeapons).
- `items scan <fixture-mit-extras> --focus gameplay --detail Ammo_Rifle_Default` → 14 Items, 7 Gameplay, 6 Kosmetik, 1 Other; `Ammo_Rifle_Default` als `FortAmmoItemDefinition` erkannt, DataTable-Zeile `AthenaItems · Ammo_Rifle_Default`, Beschreibung „Rifle ammunition. Feeds automatic rifles and reserves.“ sichtbar.
- `items viewport <fixture> --item WID_Assault_Auto_Athena_R_Ore_T03 --json` → `displayName=Assault Rifle`, `rarityColor=#3d8bff`, `ammoType=AthenaAmmoDataRifles`, `description=Automatic assault rifle with steady recoil and medium range.`, `focusLabel=Weapons & gameplay`, 8 Card-Stats.
- `items build <fixture> --item Ammo_Rifle_Default --set Weapon.Rarity=Legendary --set Stats.MaxStackSize=250 --container classic` → 2 Änderungen, Item- und DataTable-Roundtrip OK, klassisches Pak (4 Einträge), **repak 0.2.3 Quervergleich OK** (`mount point ../../../`, `list` enthält alle 4 Dateien), Originale unverändert.
- `items build <fixture> --item Utility_LaunchPad_Default --set Weapon.Rarity=Legendary --container iostore` → **retoc 0.1.5 `to-zen --version UE4_26` exit 0**, `.utoc/.ucas/.pak` geschrieben, `retoc info` (2 Chunks, 1 Paket) und `retoc list` OK; Warnung: Laden in echtem 14.60 ungeprüft.
- `items build <fixture> --item WID_Assault_Auto_Athena_R_Ore_T03 --set Weapon.Rarity=Epic --set Stats.DmgPB=35 --name AssaultRifle_GameplayMod --container iostore --paks <demo-ordner>` → 2 verifizierte Änderungen (Rarity + DmgPB), retoc `to-zen`/`info`/`list` exit 0, **3 Dateien in Demo-Paks-Ordner deployed** (`.pak`, `.utoc`, `.ucas`), bestehende Datei nicht überschrieben, Originale unverändert. Dieser IoStore-Lauf ist hier dokumentiert; die gerenderte Vorschau (`04-build-deploy*.png`) zeigt dagegen den Classic-Lauf `AssaultRifle_Premium` (`--container classic`, 1 deployte `.pak`, 3.559 Bytes).
- `items viewport … --item AthenaPickaxe_Default` → Modell/Icon/Card-Daten aufgelöst.
- `items properties AthenaPickaxe_Default.uasset` → DataTableRowHandle, Enum, Text, Name, Int, Bool, Float lesbar.
- `items export-json …` → JSON (13.027 Bytes), `items import-json` mit geändertem DisplayName → `Delta Crate`, Split-Dateien, Readback ok.
- `items build … --item AthenaItem_Default --item-json …` → Diff, Staging, Roundtrip, klassisches Pak (2 Einträge), Exit 0.
- `items build … --item AthenaPickaxe_Default --set Stats.MaxStackSize=4 --set Rarity=Legendary` → 2 Änderungen, Roundtrip Item + DataTable, 4 Pak-Einträge, Pak-Verifikation ok.
- `weapons scan <Waffen-Ordner>` → weiterhin 2 Waffen, 2 mit DataTable-Zeile.
- `items retoc-info …` ohne retoc im `PATH` → Exit 2 mit Download-Hinweis (Test).

---

## 6.1 UAsset Workbench, Tutorial-Doku und Zahlen-System (16.12.2026)

### UAsset Workbench – UAssetGUI-Funktionen in OFMT

- **Backend:** `Ofmt.Weapons.Services.UAssetWorkbench` öffnet `.uasset`/`.uexp` (Single + Split), liest Header inkl. Custom Versions, NameMap, Imports, Exports und baut einen rekursiven Property-Baum mit stabilen Bearbeitungspfaden (`Data[i]`, `Rows[i]`, `Fields[j]`, `Elements[j]`, `Entries[j]/Key|Value`). Editiert werden Float, Double, Int8/16/32/64, UInt16/32/64, Bool, Byte, Enum, Name, String, Text (None/Base), Object-/SoftObject-Referenz, GameplayTagContainer, Structs, Arrays, Sets und Maps – auch verschachtelt; dazu SoftObjectPath (inkl. Altformat), FieldPath, Delegate, MulticastDelegate, RawStruct (Hex), AssetObject (Pfadtext), StringTableEntry-Text und SoftObject (inkl. `SoftObjectPathList` in place). Hinzufügen: 27 Property-Kinds, Struct-Felder, Array-/Set-Elemente, Map-Einträge, DataTable-Zeilen (leer oder als Kopie der gewählten Zeile). `DuplicateNode` (Deep-Clone), `DeleteNode`, Filter über Name/Typ/Wert/Pfad, `HIDE READ-ONLY`, Undo/Redo (20 Schritte), Replace all references (`FName`), Map-Struct-Type-Overrides (`MapPropertyName=KeyStruct:ValueStruct`, global/per CLI), Zwischenablage zwischen Assets (JSON), `.usmap`-Patcher mit Read-back und `.bak`/`.bak.N`, Container-Baum. Engine-Auswahl Auto/UE 4.23–4.27/UE 5.0–5.7 (`UAssetEngineVersions`), optionale `.usmap`-Mappings.
- **Dateien:** `GetJson`, `ExportJson` (Quellschutz), `SaveBinary` (Single/Split, Read-back-Verifikation, Quellschutz für geladene Quelle und Companion-Dateien `.uexp/.ubulb/.uptnl/.json`), statisch `ImportJson` (Read-back, Overwrite-Flag). `SaveBinary` und `ImportJson` schreiben zuerst in ein temporäres Staging-Verzeichnis, prüfen dort per Read-back und ersetzen erst nach Erfolg die Zielkopien; schlägt das Schreiben fehl, bleibt eine vorhandene Ausgabe unverändert.
- **Numerik zentral:** `UAssetWorkbench.IsNumericKind` klassifiziert Property-Kinds für Baum und Dialoge; Object-Package-Indizes sind Zahlen (`IsNumeric=true`), Read-only-Typen bleiben grau.
- **Read-only (bewusst, bleibt UAssetGUI oder JSON):** Format-/Transform-Text-Historien (`FormatText` usw.), StringTableEntry-Text ist editierbar; unbekannte/rohe Property-Typen und Raw-Exports bleiben lesbar. `RawStruct` ist als Hex editierbar, aber bei bekanntem Struct-Typ mit falscher Byte-Länge kann UAssetAPI Folge-Properties verlieren. `SoftObjectPathList` wird nur in UE5-Paketen gespeichert.
- **Bewusst nicht übernommen:** `Execute script...`/`Edit script...` (C#-Skripte, kein Roslyn, Sicherheit), UAssetGUI-CLI als Ersatz für eigene Skripte und UAssetGUI-Konfigordner (eigenes Settings-Modell). `Recalculate Nodes` entfällt (Baum wird nach jeder Änderung neu aufgebaut). Container-Baum = UAsset-Paketansicht (`CONTAINER`-Tab), nicht `.pak`/IoStore. Details und ehrliche Matrix: `docs/TUTORIAL_UASSETGUI_WORKFLOW.md` und `docs/UASSET_WORKBENCH_FEATURES.md`.
- **CLI (`asset|assets|uasset`):** `help`, `header <datei>`, `tree <datei>`, `types`, `engines`, `set`, `add-property`, `add-field`, `add-element`, `add-map-entry`, `add-row`, `duplicate`, `delete`, `replace-references`, `copy-node`, `paste-node`, `patch-usmap`, `usmap-info`, `export-json`, `import-json`; Lesebefehle akzeptieren `--engine`/`--mappings <datei.usmap>`/`--map-overrides`/`--hide-readonly`, alle Mutationen brauchen `--out` (Quelle wird nie überschrieben). Dazu `selftest [--json <report>] [--keep]` und `scripts\windows-smoke.ps1`/`.cmd`. Einen separaten `open`- oder `save`-Befehl gibt es nicht: Öffnen/Lesen läuft über `header`/`tree`/`export-json`, Speichern über die mutierenden Befehle bzw. `import-json`. Smoke-Test auf `/tmp/ofmt-fixture-v2/.../EID_Dance_Default.uasset`: Header/Tree/Set/JSON-Export/Import/Quellschutz erfolgreich, SHA-256 der Quelle unverändert.
- **App (WinUI):** Topbar-Toggle `UASSET`, Workspace `UAssetOverlay` mit drei Spalten (Quelle/Engine/Mappings/Dateiaktionen/Typen-Hilfe · Tabs `PROPERTIES`/`JSON`/`HEADER`/`NAMES`/`IMPORTS`/`EXPORTS`/`CONTAINER` mit Filter, Expand/Collapse/Refresh, `UNDO`/`REDO`, `COPY ENTRY`/`PASTE ENTRY`, `HIDE READ-ONLY`, `+ PROPERTY`, `+ ROW`, `+ COLUMN`; Settings-Karte `UASSET WORKBENCH` · `SELECTED ROW`-Editor mit `APPLY VALUE`, `ADD CHILD`, `DUPLICATE`, `DELETE`, letzte Operation, Aktivitätslog); eigene Statusbar `UAssetStatusBar`. Add-Dialoge für Property, Struct-Feld, Array-/Set-Element, Map-Eintrag und DataTable-Zeile mit Typ-Hinweisen, Zahlenfeld-Umschaltung und `NumberText`-Vorschau; Löschbestätigung mit hervorgehobenen Pfad-/Wertinformationen. Picker für `.uasset/.uexp`, `.usmap`, `.json` und Save-As; Dialoge für Map-Overrides, Replace all references und `.usmap`-Patch; `OPEN UASSETGUI` als Fallback.
- **ViewModels/Controls:** `UAssetWorkbenchViewModel`, `UAssetTreeRow`, `Controls/NumberText.cs`.

### Tutorial-Ausarbeitung

`docs/TUTORIAL_UASSETGUI_WORKFLOW.md` dokumentiert Video-Metadaten, die blockierte Transkript-Abfrage (YouTube `LOGIN_REQUIRED`/Bot-Check – keine Worte erfunden), die belegten Links aus der Beschreibung (ByZNexus/Fortnite-Versions, dippyshere/fortnite-aes-archive, FModel, Discord; angekündigte Icon-/Modell-/Sound-/Skin-Tutorials nicht verfügbar), den getrennt als rekonstruiert markierten 11-Schritt-Standardablauf (Build → AES-Keys → FModel-Export → UAssetGUI öffnen → prüfen → WID ändern → DataTable ändern → Save As → JSON optional → Pak bauen/deployen → im Spiel testen) mit Werkzeug/Datei/Aktion/Ergebnis und „OFMT kann das schon / kann das noch nicht“ je Schritt sowie die vollständige UAssetGUI-Feature-Matrix.

### Zahlen-System

- **Core:** `NumberHighlighter` (Regex mit Lookbehind/Lookahead; ignoriert Versionen, IDs, Hashes, Enum-Namen) und `NumberDiff` (alt vor `→`, neu nach `→`, Label-Zahlen vor dem letzten `:` neutral; exakte Textverkettung).
- **Theme:** `NumberAccent` `#8AC7E8`, `NumberAccentSoft` `#0D161C`, `NumberAccentLine` `#3A6B85`, `NumberChanged` `#F2C879`, `NumberChangedOld` `#E58A8A`, `NumberReadOnly` `#8E8E94`; Mirror in `StudioPalette.cs`; `NumberFieldStyle` (BasedOn `InputTextBoxStyle`, Mono, SemiBold, rechtsbündig, klare Umrandung) und `Number*Brush`-Keys in `App.xaml`.
- **App:** `NumberText`-Control (`Editable`/`ReadOnly`/`Plain`/`Diff`/`Json`/`Error`) in Item-Studio-Property-Grid, Diff, UAsset-Baum, JSON, Header/Names/Imports/Exports, Statuszeilen und Dialog-Vorschauen; `Error` nutzt den Gefahrenpinsel für Fehlerstatus; Item-Studio-Eingabe wechselt automatisch zwischen Text- und Zahlenfeld (`EditValueIsNumeric`, `EditNumberValueBox`); Workbench nutzt `AssetNumberValueBox`; Add-Dialoge nutzen `AssetDialogNumberBox` je nach Kind/Typ.
- **Viewport:** `numberPattern` + `appendNumberText(...)` legen Zahlen in Stats, Untertitel und Beschreibung als `<span class="num">` an; CSS `--number-accent`, `.num` (Mono, 700, tabellarische Ziffern), `.item-stat-value` rechtsbündig; `value.classList.add('long')` bleibt erhalten.

## 6.2 Beschreibungen, DataTable-Anlage, UI-Settings und Fragen (16.12.2026)

### Beschreibungen

- **Zentral:** `src/Ofmt.Weapons/Services/StudioDescriptions.cs` mit `PropertyDescription`, `TypeDescription`, `ConceptDescription`, `HeaderDescription`, `DatatableFieldDescription` und den Namenslisten; unbekannte Namen liefern `""` (kein Fülltext). Abgedeckt sind u. a. DataTable, Row, Column, RowName, Item-Link (`DataTableRowHandle`), Package, Import, Export, NameMap, Header, Custom Versions, Staging sowie Item-/Waffen-/DataTable-Properties (z. B. `DmgPB`: Schaden pro Pellet auf kurze Distanz, höher = schnellerer Kill; `RowName`, `RowStruct`, `WeaponStatHandle`, `ItemData`).
- **Modelle:** `WeaponProperty.Description` und `WeaponPropertyCatalog.DescriptionFor` nutzen die zentrale Quelle; `UAssetHeaderField.Description` wird beim Lesen befüllt (Custom-Version-Zähler mit konkreter Erklärung).
- **UI:** Property-Tooltips + Edit-Hinweis im Item Studio (`WeaponPropertyRow.TooltipText`, `EditPropertyHint`), Info-Zeile im Item-Kopf zu DataTable-Herkunft und Schaden (`SelectedHelpText`), `SelectedHint` im Workbench (Property-/Typbeschreibung), DataTable-Hilfezeile (`TableHelpText` mit Zeilen-/Spaltenzahl und Feldnamen), Typ-Hilfetext unter der Kind-Auswahl in jedem Add-Dialog, Tooltips an `+ ROW`, `+ COLUMN`, `NEW DATATABLE`, `LINK DATATABLE ROW`, `SETTINGS` und `AUTO-ROTATE`. Offensichtliche Aktionen bleiben bewusst ohne Text.
- **CLI:** `asset types` druckt zusätzlich die Beschreibung jedes addbaren Kinds.

### DataTables anlegen, erweitern und verknüpfen

- **Backend (`UAssetWorkbench`):** `CreateDataTable(outputAssetPath, tableName?, rowStructName="FortItemRow", firstRowName?, splitExports=true, overwrite=false)` erzeugt ein neues UE-4.26-DataTable-Asset (Imports, `DataTableExport`, `RowStruct`, optional erste leere Zeile) über Staging + Read-back + Commit; `AddTableColumn(exportIndex, name, kind, value?, structType?)` hängt eine Spalte atomar an alle Zeilen an (mindestens eine Zeile nötig, Duplikatprüfung); `LinkDataTableRow(exportIndex, tablePath, rowName, handleName?, packagePath?)` prüft die Zeile in der Zieltabelle, aktualisiert/erzeugt einen `DataTableRowHandle` (`DataTable` + `RowName`) und passt den DataTable-/Package-Import an (Standard-Package: Ordner des bestehenden Imports bzw. `/Game/Athena/Items/<Tabelle>`).
- **App:** `NEW DATATABLE (.UASSET)` im UAsset-Workspace (Dialog + Save-Picker, öffnet die neue Datei), `+ COLUMN` neben `+ ROW` bei DataTable-Exporten, `LINK DATATABLE ROW` im `SELECTED ROW`-Bereich (bestehender/neuer Handle, DataTable-Picker, RowName, optionaler Package-Pfad), DataTable-Hilfezeile über dem Baum.
- **CLI:** `asset create-table`, `asset add-column`, `asset link-table` (inkl. `--new-handle`; Hilfe und `asset types` aktualisiert).
- **Tests:** `CreateDataTable_AddsRowsAndColumns_AndRoundTripsThroughBinarySave`, `LinkDataTableRow_UpdatesExistingHandleAndCanCreateANewHandle` (Roundtrip, Duplikate, leere Tabelle, neuer Handle, Zeilenprüfung, Quellschutz).

### UI-Settings (nur Oberfläche)

- **Modell:** `UiSettings` in `AppSettings.cs` mit `Theme` (fix `Black`), `AccentColor` (Neutral/Ice/Gold/Mint/Rose), `FontSize` (Compact/Normal/Large, 0.9/1.0/1.15), `Density` (Compact/Normal/Comfortable, 0.82/1.0/1.16), `NumberHighlight`, `NumberColor` (Ice/Gold/Mint/Rose/White), `ViewportGrid`, `ViewportLighting` (Studio/Soft/Contrast), `ViewportAutoRotate`, `SidebarWidth` (220–360, Standard 264), `DefaultWorkspace`, `RememberLastWorkspace`, `LastWorkspace`; `Normalize()` klemmt/ersetzt ungültige Werte; `Load(path?)`/`Save(path?)` mit atomarem Temp-Save; kaputtes JSON fällt auf Defaults zurück. Pfade lagen bis Runde 6 außerhalb dieses Formulars und sind jetzt in derselben globalen `settings.json` und im Settings-Workspace (Karte `PATHS & TOOLS`).
- **App:** `SettingsOverlay` + Topbar-Toggle `SETTINGS` (seit Runde 6 Modus `SETTINGS` mit Karte `PATHS & TOOLS`; `CLOSE` fragt bei ungespeicherten Änderungen nach), `UiSettingsViewModel` (Entwurf, Labels, Hinweise, `SAVE SETTINGS`, `RESET DEFAULTS`, Status, Pfadanzeige), `UiAppearance` (Akzentfarben über geteilte Pinsel, Schrift-/Dichte-Skalierung inkl. fester Größen mit Basiswert-Cache, `LayoutUpdated`-Nachskalierung neuer Elemente, Zahlen-Optionen), Start-Workspace (`RememberLastWorkspace ? LastWorkspace : DefaultWorkspace`; `--asset`/Smoke haben Vorrang), `LastWorkspace` wird seit Runde 6 immer beim Workspace-Wechsel gespeichert, Viewport-Optionen für beide Viewports (`SetGridAsync`, `SetLightingProfileAsync`, `SetAutoRotateAsync`), `ItemRotateToggle` in der Item-Viewport-Leiste, Sidebar-Breite über `BrowserSidebarColumn`.
- **Viewport/JS:** `setNumberOptions({highlight,color})`, `setLightingProfile(name)` (Studio/Soft/Contrast), `highlightNumbers` in `appendNumberText`; `ViewportHost.SetNumberOptionsAsync`/`SetLightingProfileAsync`.
- **Tests:** `UiSettingsTests` (5), `StudioDescriptionsTests` (5), Erweiterung `ThemeAndWorkflowTests` (Verdrahtung Settings/DataTable/Beschreibungen/CLI), `UAssetWorkbenchTests` (2 neue).

### Doku und Vorschauen

- `docs/DESIGN_SYSTEM.md`: Abschnitte 11 (Beschreibungs-System), 12 (UI-Settings), 13 (DataTable-Workflow), 14 (Pflege/Prüfung), Zahlen-System um Einstellbarkeit ergänzt.
- `docs/TUTORIAL_UASSETGUI_WORKFLOW.md`: Matrix um `+ COLUMN`/`NEW DATATABLE`/`LINK DATATABLE ROW` und CLI erweitert, neuer Abschnitt 2.4 (DataTable-Workflow + Grenzen), Zahlen-/Grenzen-Abschnitte aktualisiert.
- `docs/screenshots/`: alle 12 Bilder neu gerendert (weiter als „GERENDERTE VORSCHAU · NICHT DIE ECHTE APP“ gekennzeichnet), neu `07-ui-settings.png` und `08-datatable-workflow.png`; `README.md` aktualisiert.

---

## 6.3 Runde 6: 13 Antworten, Unreal-Cooking, Pfad-Settings, Komplettanleitung (16.12.2026)

### Antworten auf die 13 Fragen

1. **Beschreibungen aus echten Assets:** `StudioDescriptionExtractor` liest echte 14.60-Assets (inkl. verknüpfter DataTables) und schreibt `descriptions.json` (`Description`/`ShortDescription` pro Item, alle Feldnamen). `StudioDescriptions` lädt Overrides aus `%LOCALAPPDATA%\OFMT\descriptions.json` (oder `OFMT_DESCRIPTIONS`) und nutzt sie vor den gepflegten englischen Texten; `RegisterItemDescription` übernimmt Scan-Texte. Koch-Assets enthalten keine Editor-Tooltips; Felderklärungen bleiben Fallback. CLI: `items descriptions <assetOrFolder> [--out …] [--install]`.
2. **Package-Pfad neuer Tabellen:** `/Game/Athena/Items/<Tabelle>` (Standard in `ItemDataTableService`, Dialog-Vorschlag und CLI).
3. **Kein Cooking/Paket für neue Tabellen:** `.uasset`/`.uexp` reicht; Dialoge, Meldungen und Doku sagen das ausdrücklich.
4. **DataTables direkt im Item Studio:** `NEW DATATABLE` und `LINK DATATABLE ROW` im Item Studio, zusätzlich weiter in Workbench und CLI (`items create-table`, `items link-table`, `asset create-table`).
5. **Standard-Schema:** `AthenaRangedWeapons` und saisonale `*RangedWeapons` nutzen das volle `FortRangedWeaponStats`-Schema mit 164 Spalten, `AthenaMeleeWeapons` das `FortMeleeWeaponStats`-Schema mit 78 Spalten; generische Waffen-Tabellen (`<ItemId>_Stats`) den kompakten 13-Spalten-Startsatz, andere Items `FortItemRow` mit 5 Spalten (`DataTableSchemas`). Tabellenname hat Vorrang und liefert den kanonischen Row-Struct; in Workbench- und Item-Studio-Dialog vorbefüllt, per `--no-schema` abschaltbar.
6. **Zahlenfarbe und Diff-Farben:** Zahlenfarbe gilt für normale Zahlen; Diff-Farben bleiben semantisch (alt rot, neu gold), in `NumberHint` und Doku erklärt.
7. **Beschreibungen nur Englisch:** alle kuratierten Texte und Meldungen der Beschreibungs-Hilfen sind Englisch; kein Deutsch.
8. **Feste Breiten/Höhen skalieren:** `UiAppearance` skaliert `Width`/`Height`/`Min*`/`Max*` und absolute Grid-Spalten/-Zeilen mit `SizeScale = Math.Max(FontScale, DensityScale)`; `BrowserSidebarColumn` bleibt ausgenommen.
9. **Viewport-Schalter schreiben Settings zurück:** Grid-/Auto-Rotate-Toggles beider Viewports speichern `_settings.Ui.ViewportGrid`/`ViewportAutoRotate` global, aktualisieren Settings-Entwurf und beide Viewports.
10. **CLOSE fragt nach:** bei ungespeicherten UI- oder Pfadänderungen erscheint ein Dialog mit `DISCARD CHANGES` / `KEEP EDITING` (auch beim Ausschalten des `SETTINGS`-Toggles).
11. **UI bleibt:** keine weiteren Themes, nur das bestehende schwarze Design.
12. **Settings global:** UI und alle Pfade in `%LOCALAPPDATA%\OFMT\settings.json`.
13. **LastWorkspace immer speichern:** `RecordWorkspace` persistiert `LastWorkspace` auch bei ausgeschaltetem Merken; `RememberLastWorkspace` entscheidet nur über die Startnutzung.

### Unreal-Cooking wie UFMT

- **Referenz:** UFMT (https://github.com/zyron999/Ultimate-Fortnite-Modding-Tool, MIT, Copyright (c) 2026 notzyron) startet `UnrealEditor-Cmd.exe` mit `"<uproject>" -run=Cook -TargetPlatform=WindowsNoEditor -unversioned -iterate -NullRHI -NoWindow -Silent`. OFMT nutzt dieselbe Kommandozeile; `src/Ofmt.Weapons/Services/UnrealCookService.cs` ist eine eigene Implementierung. Der unveränderte UFMT-Legacy-Quellbaum liegt unter `UFMT/` (nicht Teil von `OFMT.slnx` und nicht im OFMT-Build); Hinweis in `docs/THIRD_PARTY_NOTICES.md`.
- **Service:** `UnrealCookService` prüft Editor/Projekt/Content, startet den Prozess über `IUnrealCookProcessRunner` (Standard: `UnrealCookProcessRunner` mit Output-Streaming, Timeout, Abbruch, Log), stagt `<Projekt>/Saved/Cooked/WindowsNoEditor/<Projekt>/Content` nach `<Staging>/FortniteGame/Content`, packt Classic (`PakPackService`, optional repak) oder IoStore (`IoStorePackService`, retoc), schreibt `manifest.json` und `cook.log`, deployt optional über `WeaponDeploymentService` in den Paks-Ordner. Fehlermeldungen nennen das Feld unter `Settings → PATHS & TOOLS`.
- **App:** Karte `COOK ASSETS (UNREAL ENGINE)` im Item Studio mit `COOK & PACKAGE`, `COOK, PACK & DEPLOY`, Fortschritt, Ergebnis, Logpfad und Fehlerhinweis.
- **CLI:** `items cook [--project …] [--editor …] [--staging …] [--name …] [--container classic|iostore] [--paks …] [--deploy] [--timeout …] [--json …] [--dry-run] [--no-iterate] [--platform …]`.
- **Grenze:** OFMT importiert keine Assets in Unreal; das Projekt muss Models/Sounds/Texturen bereits in `Content` haben. Echter UE-Cook und Laden in Fortnite 14.60 sind nicht geprüft; getestet sind Kommandozeile, Fehlerfälle und der komplette Staging/Pak/Deploy-Ablauf mit injizierbarem Fake-Runner.

### Pfad-Settings

- **13 Felder in `AppSettings`:** `UnrealEditorPath`, `UnrealProjectPath`, `GameBuildPath`, `PaksFolder`, `ExportRoot`, `CookStagingRoot`, `WorkspaceRoot`, `UAssetGuiPath`, `FModelPath`, `BlenderPath`, `RetocPath`, `RepakPath`, `MappingsPath`; `NormalizePaths()` trimmt Anführungszeichen/Leerzeichen, leere Werte werden `null` (Auto-Erkennung).
- **App:** `PathSettingsViewModel` mit `PathFieldViewModel` (Label, Hint, Wert, Existenzstatus, `BROWSE…`-Datei-/Ordnerauswahl, `DETECT TOOLS`, `CLEAR ALL`, `SAVE SETTINGS` blockiert nicht existierende nicht-leere Pfade, `HasUnsavedChanges`). Karte `PATHS & TOOLS` im Settings-Workspace.
- **Nutzung:** CLI (`ItemCommands`, `WeaponCommands`, `AssetCommands`), Item Studio (`WeaponModdingViewModel`), Workbench (`MappingsPath`), Asset Library (`ExportRoot`), Cook-Service, Pak-/Retoc-Tools nutzen die gespeicherten Pfade; Auto-Erkennung bleibt Vorschlag.

### Doku und Vorschauen

- Neu: `docs/COMPLETE_GUIDE.md` (Komplettanleitung von Null an, deutsch, mit ehrlichen Grenzen).
- Aktualisiert: `docs/DESIGN_SYSTEM.md`, `docs/PHASE5_ITEM_STUDIO.md`, `docs/TUTORIAL_UASSETGUI_WORKFLOW.md`, `docs/THIRD_PARTY_NOTICES.md`, `docs/screenshots/README.md`.
- Vorschauen: 14 Bilder neu gerendert, neu `09-paths-settings.png` und `10-cook-datatable.png` (weiter als gerenderte Vorschau gekennzeichnet; am 17.12.2026 alle 16 PNGs mit OFMT-Branding neu erzeugt).

---

## 7. Grenzen und was ungetestet ist

1. **Kein 14.60-Build:** echte 14.60-Item-Assets (Pickaxe/Glider/Backpack/Dance/Emote/CID/DataTables) wurden nicht gelesen, geschrieben oder im Spiel geladen. Alle Aussagen zur 14.60-Kompatibilität beruhen auf dem UE-4.26-Format und Fixtures.
2. **Werkzeuge:** UAssetGUI, FModel und Blender sind in dieser Linux-Umgebung nicht vorhanden; auf dem Nutzer-PC laut Antwort installiert, ihr Start/FBX-Export ist hier nicht geprüft. **retoc 0.1.5 und repak 0.2.3** liegen nur temporär als Linux-Binaries unter `/tmp/tools` (nicht im Repo, nicht auf dem Nutzer-PC); damit sind Fixture-Builds (`classic` mit repak-Verify, `iostore` mit retoc) und Deploy in einen Demo-Ordner geprüft, nicht das Laden in Fortnite 14.60. Die Windows-Erkennung für `.exe` ist per Testdateien geprüft.
3. **WinUI nicht gebaut/ausgeführt:** `XamlCompiler.exe`/MakePri sind auf Linux nicht ausführbar. C#-Kompilierung mit Stubs, XML-Prüfung und manuelle XAML-Review sind erfolgt; x:Bind-Typen (inkl. neuer Pfad-/Cook-/DataTable-Controls) sind im Stub-Projekt kompiliert, aber nicht mit dem echten XAML-Compiler geprüft. Echte Datei-Picker, ContentDialog-Bestätigung und das visuelle Layout der festen Größen-Skalierung sind ungetestet. Unreal Editor und Fortnite 14.60 stehen hier nicht zur Verfügung; der echte Cook-Lauf und der echte Client-Test sind ungetestet. XAML-Compiler-Diagnosen (inkl. `FocusFilter`/`FocusOptions`), WebView2 mit zwei Instanzen, Layout und Interaktion müssen auf Windows geprüft werden.
4. **Viewport nur als gerenderte Vorschau visuell geprüft:** PBR-Umgebung, Schatten, Material-Upgrade, kompakte Spiel-Karte (305 px), Seltenheitsfarbe, Icon, Munitionstyp, Beschreibung und Stats wurden mit dem echten `Viewport/`-Code in Chromium (Software-WebGL) und dem synthetischen Fixture-Modell gerendert und angesehen. Das ist **nicht** die WinUI-App/WebView2 und kein echtes 14.60-Modell; echte Texturen, WebView2-Verhalten und Interaktion im Windows-Studio bleiben ungeprüft.
4a. **Screenshots:** Alle PNGs in `docs/screenshots/` sind ausdrücklich gekennzeichnete gerenderte Vorschauen mit Fixture-/Beispieldaten (inkl. `/tmp`-Pfaden), keine echten App-Aufnahmen.
5. **Import einzelner Items:** Beim Einzelimport über `AssetImportService` wird die DataTable im selben Ordner nicht mitgelinkt (Metadaten warnen entsprechend); der Item-Studio-Scan des Ordners löst DataTable und Zeile auf. Ein `items scan` auf eine einzelne Datei sucht die DataTable nur in der Nähe (Asset-Ordner, `DataTables`/`Tables`/`Weapons`/`Athena/Items`, bis zu vier Elternordner); liegt sie weiter entfernt, den Ordner/Build scannen.
6. **Direkt editierbar:** Das Item-Studio-Property-Grid bearbeitet Float/Int/Bool/Enum; die UAsset Workbench bearbeitet zusätzlich Structs, Arrays, Sets, Maps, Texte, Namen, Enums, Byte und Referenzen direkt im Baum. Read-only bleiben dort RawStruct, SoftObjectPath, FieldPath, Delegate/MulticastDelegate, StringTableEntry/Format-Text, unbekannte/rohe Typen und Raw-Exports (dafür UAssetGUI oder JSON-Import/Export). Die Workbench öffnet nur `.uasset`/`.uexp` und lehnt `.umap` mit klarer Meldung ab. JSON-Import ersetzt das ganze Asset (kein Merge).
7. **DataTable-Format:** Erwartet werden DataTable-Zeilen als Struct-Properties; unbekannte Strukturen werden gelesen, soweit UAssetAPI sie darstellt, aber nicht feldweise validiert.
7a. **Blender:** Der bestehende Adapter wird für Modellanalyse und FBX-Export genutzt; es gibt keinen Import eines geänderten Modells zurück in ein Item-`.uasset`.
8. **Ersetzen kopiert nur das Item-Asset:** Abhängigkeiten (Meshes, Materials, zusätzliche Tabellen) werden nicht mitgepackt; ein DataTable/Row-Handle muss im Ziel-Build existieren. Klassenwechsel kann im Spiel unbrauchbar sein.
9. **FModel-Nutzung:** OFMT startet FModel, übergibt aber kein Ordnerargument (offizielles FModel-CLI-Verhalten). Paks-/Build-Ordner wählen, exportieren und den Exportordner scannen bleibt ein manueller Schritt in FModel/OFMT. FModel wird nicht fernbedient.
10. **Kein Batch-Edit, kein Undo:** Ein Build verarbeitet ein Ziel-Item; Backups liegen im Workspace, Wiederherstellen ist manuell.
11. **IoStore/retoc:** Abhängig von der installierten retoc-Version (`UE4_26`); in dieser Umgebung mit retoc 0.1.5 auf Fixtures ausgeführt und mit `info`/`list` geprüft, aber nicht in einem echten 14.60-Client geladen.
12. **Kosmetik:** Kosmetik ist standardmäßig ausgeblendet (Fokus „Weapons & gameplay“), bleibt aber über „Cosmetics (readable)“/„All items“ lesbar; Ersetzungs-Kandidaten sind auf denselben Fokus beschränkt. Der Ausbau konzentriert sich auf Gameplay-Items.
13. **DataTable-Beschreibung bei Waffen:** Die Spiel-Karte liest `Description` aus der Asset-Property oder der DataTable-Zeile. Bei reinen Waffen-Fixtures/Exporten ohne Beschreibungsfeld bleibt die Beschreibung leer (kein Platzhaltertext).
14. **Reale 14.60-Feldnamen der Spiel-Karte:** Die Karte liest `Description` und `AmmoType`/`AmmoData`/`Ammo`/`AmmoName`/`AmmoClass` sowie `MaxStackSize`, `UseDuration`, `bIsConsumable`, `Category` aus Asset-Property oder DataTable-Zeile. Die Fixtures nutzen genau diese Namen. Ob ein echter 14.60-Export Beschreibung/Munitionstyp in anderen Properties oder lokalisiertem Text ablegt, ist ohne echten Export ungeprüft; dann bleibt das Feld ehrlich leer und die Zuordnung muss anhand eines echten 14.60-Items ergänzt werden.

15. **Neue DataTables im echten Spiel:** Anlage, Spalten, Zeilen und Verknüpfung sind auf Fixtures inkl. Read-back getestet. Ob der 14.60-Client neu erzeugte Tabellen/Zeilen ohne weiteres Cooking/Asset-Registry-Eintrag akzeptiert, ist nicht gegen das Spiel geprüft. `CreateDataTable` legt eine leere Zeile an (Spalten danach per `+ COLUMN`); `LinkDataTableRow` ändert nur das Item-Asset und setzt eine existierende Tabelle mit passender Zeile voraus.
16. **UI-Settings in der echten App:** Speichern/Laden, Normalisierung, Skalierungslogik und Viewport-Aufrufe sind per Tests/Stub geprüft; das tatsächliche Layoutverhalten (Schrift-/Dichte-Skalierung, Akzentfarben, Viewport-Beleuchtung, Sidebar-Breite) konnte ohne Windows/WinUI nicht visuell geprüft werden. Die Skalierung erfasst Textgrößen, Margins, Paddings und Stack-/Grid-Abstände, keine festen Breiten/Höhen (z. B. Viewport-Höhe 360 oder Grid-Kacheln).

---

## 8. Was der Nutzer als Nächstes liefern muss

Für den echten 14.60-Test wird Folgendes aus dem **eigenen lokalen Build** gebraucht:

1. **14.60-Build-Pfad:** den eigenen 14.60-Build von **llamaqwerty's Archive** (sonst **Fortnite Modding Hub**) auf dem PC bereitlegen und den Pfad zum Build bzw. Paks-Ordner nennen, z. B. `...\FortniteGame\Content\Paks`, damit `items inspect` Classic vs. IoStore und die Versionshinweise feststellt. Der Download selbst bleibt beim Nutzer (kein Build im Repo, keine Epic-Downloads durch OFMT).
2. **Exportierte Item-Originale – zuerst Waffen & Gameplay-Items** in einem Ordner (Struktur ist egal, Namen sollten erhalten bleiben), jeweils `.uasset` + `.uexp` bei Split:
   - mindestens eine Waffe `WID_*.uasset` + die verknüpfte Stat-DataTable (z. B. `AthenaRangedWeapons.uasset`),
   - Munition, Verbrauchsgüter, Fallen und Utility (z. B. `FortAmmoItemDefinition`, `FortConsumableItemDefinition`, `FortTrapItemDefinition`, `FortUtilityItemDefinition`) samt ihren DataTables/Zeilen (z. B. `AthenaItems.uasset`, Ammo-/Consumable-Tabellen) mit `Description`, `MaxStackSize`, `UseDuration`, `bIsConsumable`, `Category`,
   - ein generisches `ItemDefinition` zum Gegentesten,
   - optional Kosmetik (Pickaxe, Glider, Backpack, Dance, Emote, `CID_*`) nur zur Lesbarkeitsprüfung; kein weiterer Ausbau.
3. **Previews:** aus FModel/Blender exportierte `.obj/.fbx/.glb/.gltf` + Texturen und PNG-Icons; entweder `<stem>.obj/.png` neben dem Asset, in `Previews/`/`Models/`/`Icons/` oder per `<stem>.preview.json` (`{"model":"…","icon":"…"}`). Ohne Modell zeigt der Viewport den ehrlichen Kein-Modell-Zustand, die Karte bleibt sichtbar.
4. **Optional:** in UAssetGUI bearbeitete Kopien (`.uasset` + `.uexp`, nicht Originale), eigene `.uasset`/JSON-Dateien zum Testen von Modus A/D.
5. **Paks-Zielordner** für einen Deployment-Test (OFMT überschreibt nichts) und Rückmeldung, welcher Container (Classic `.pak` oder IoStore `.utoc/.ucas`) vom 14.60-Client geladen wird.
6. **Werkzeuge auf dem PC prüfen:** `items tools` bzw. `DETECT`; UAssetGUI, FModel, repak, retoc und Blender in `PATH` oder über `OFMT_*` setzen. Fehlt `retoc`, offizielles Release von `https://github.com/trumank/retoc/releases` nachholen (ebenso `repak`: `https://github.com/trumank/repak/releases`). Kein Login/Admin für lokale Werkzeuge nötig; FModel einmalig auf den eigenen Paks-/Build-Ordner zeigen lassen und die Assets exportieren.
7. **Windows-Test der App:** Item Studio öffnen, Ordner scannen (Standardfokus „Weapons & gameplay“), Waffe/Gameplay-Item im 3D-Viewport mit Spiel-Karte prüfen (Icon, Seltenheit, Munitionstyp, Beschreibung, Stats), Eigenschaften ändern, Diff prüfen, Build + Deploy testen und das Ergebnis im 14.60-Testbuild laden. Dabei auch das neue schwarze Design prüfen (Schriftgrößen, Kontrast, Expander, Viewport-Steuerleiste oben links, 1520×980-Fenster) und die Screenshots gegen die gerenderte Vorschau abgleichen; die echte App konnte hier nicht gestartet werden.

---

## 9. Dateien (Phase 5)

| Bereich | Dateien |
|---|---|
| Item-Modell | `src/Ofmt.Weapons/Models/ItemModels.cs` (`ItemKind`, `ItemKindLabels`, `ItemScanOptions/Progress`, `ItemInventoryFilter`, `ItemCardStat`, `ItemViewportPayload`), `WeaponModels.cs` (erweitertes `WeaponRecord`, `WeaponFolderScanResult.Items`) |
| Kern-Services | `Services/ItemClassifier.cs`, `ItemInventory.cs` (Filter/Summary/ViewportPayloadBuilder), `WeaponAssetReader.cs` (paralleler Scan, Cache, Previews, generische DataTable-Handles), `UAssetSession.cs` (`OpenItem`), `WeaponModBuilder.cs`/`WeaponEditedAssetInspector.cs` (Item-Wortlaut, Unsupported-Ablehnung) |
| Werkzeuge | `Services/StudioTools.cs` (`StudioToolDetector`, `StudioToolLauncher` inkl. UAssetGUI/FModel), `PakToolService.cs`, `RetocToolService.cs`, `ItemJsonService.cs` (JSON + Property-Tree-Einstieg), `ItemPropertyTree.cs` |
| Katalog/Import | `src/Ofmt.Core/Models/AssetModels.cs` (`AssetKind.Item`, Item-Metadaten), `src/Ofmt.Assets/AssetPathGuard.cs`, `AssetImportService.cs`, `AssetCatalog.cs`, `Ofmt.Assets.csproj` (Referenz auf Weapons) |
| CLI | `src/Ofmt.Cli/ItemCommands.cs`, `WeaponCommands.cs` (`--item`, `--replace-item`, `--item-json`), `Program.cs` (`items`/`item`) |
| Fixtures | `tools/Ofmt.WeaponFixtureGenerator/ItemFixtureSet.cs` (inkl. `--gameplay-extras`, Rifle-Beschreibung, synthetisches Gewehr-OBJ), `Program.cs` |
| Tests | `tests/Ofmt.Tests/ItemStudioTests.cs` (23 Tests), `ThemeAndWorkflowTests.cs` (15 Tests: Theme-Ressourcen inkl. Tertiärkontrast, keine Farb-Literale, 1:1-Abgleich `StudioPalette.cs` ↔ `App.xaml`, Viewport-Neutralität/Steuerleiste/lange Stats, Zahlen-System-Verdrahtung, Usecase-Controls/Leerzustände, `ItemWorkflowAdvisor`, `ItemBuildActions`-Zustandsmaschine, primärer Build/Deploy-Button, ViewModel-Verdrahtung, Hash-Kürzung in Diff-Details), `UAssetWorkbenchTests.cs` (13 Tests: Numbers/Diff/Engine/Workbench/DataTable/Read-only/Staging/JSON/Quellschutz), `BrandingAndMigrationTests.cs` (8 Tests: OFMT-Branding, Settings-/Tools-Migration aus `OnyxStudio` und `S9Studio`, Env-Fallback, Sidecar-Kompatibilität) |
| UAsset Workbench (16.12.2026) | `src/Ofmt.Core/Text/NumberHighlighter.cs`, `NumberDiff.cs`, `src/Ofmt.Weapons/Models/UAssetWorkbenchModels.cs`, `Services/UAssetEngineVersions.cs`, `Services/UAssetWorkbench.cs`, `src/Ofmt.Cli/AssetCommands.cs`, `src/Ofmt.App/Controls/NumberText.cs`, `ViewModels/UAssetTreeRow.cs`, `ViewModels/UAssetWorkbenchViewModel.cs`, `MainWindow.xaml` (`UAssetOverlay`, `UAssetStatusBar`, `AssetToggle`, `NumberFieldStyle`-Nutzung), `MainWindow.xaml.cs` (Workspace-Umschaltung, Picker, Dialoge, Handler), Tests `tests/Ofmt.Tests/UAssetWorkbenchTests.cs` |
| Design/Abläufe (16.12.2026) | `App.xaml` (Palette, Pinsel, Typografie, Radien, WinUI-Accent-/Control-Overrides, Templates, ContentDialog-Stil), `Theme/StudioPalette.cs`, `Services/ItemWorkflowAdvisor.cs` (`src/Ofmt.Weapons`: `ItemWorkflowAdvisor` + `ItemBuildActions.Resolve`), `WeaponModdingViewModel.cs` (Leerzustände, Next Step, Property-Prefill + Auto-Modus B, `InvalidateBuildResult`, Build/Deploy-Zustand, Erfolgsstatus, `RunPrimaryActionAsync`), `WeaponModBuilder`/`WeaponModels.cs` (`WeaponChange.DetailLine` kürzt lange Hashes) |
| WinUI | `MainWindow.xaml` (Topbar mit Library/Item-Studio-Umschalter, drei Spalten, Expander, Leerzustände, getrennte Statusbars, Viewport-Steuerleiste oben links, Fokus-Auswahl `FocusFilter`, Viewporthöhe 360), `MainWindow.xaml.cs` (Fenstergröße 1520×980, Titlebar-Farben aus Palette, Workspace-Umschaltung), `ViewModels/WeaponModdingViewModel.cs`, `WeaponItemRow.cs`, `WeaponPropertyRow.cs`, `StudioToolRow.cs`, `AssetTile.cs`/`AssetBrowserViewModel.cs`, `Services/ViewportHost.cs` (`LoadItemAsync` inkl. Description/AmmoType/RarityColor/Focus), `Viewport/index.html`, `viewport.js` (lange Statwerte als `long`), `styles.css` (schwarzes Glas, neutrale Lichter, Spiel-Karte mit Rarity-Akzent nur an der Karte, `.item-stat-value.long`, `prefers-reduced-motion`) |
| Beschreibungen (16.12.2026) | `src/Ofmt.Weapons/Services/StudioDescriptions.cs`, `WeaponPropertyCatalog.cs` (`KnownRawNames`, `DescriptionFor`), `Models/WeaponModels.cs` (`WeaponProperty.Description`), `Models/UAssetWorkbenchModels.cs` (`UAssetHeaderField.Description`), `ViewModels/WeaponPropertyRow.cs` (`TooltipText`), `ViewModels/WeaponModdingViewModel.cs` (`EditPropertyHint`, `SelectedHelpText`), `ViewModels/UAssetWorkbenchViewModel.cs` (`SelectedHint`, `TableHelpText`), `MainWindow.xaml.cs` (Dialog-Hilfen), `AssetCommands.cs` (`asset types`) |
| DataTable-Anlage (16.12.2026) | `Services/UAssetWorkbench.cs` (`CreateDataTable`, `AddTableColumn`, `LinkDataTableRow`), `ViewModels/UAssetWorkbenchViewModel.cs` (`AddTableColumn`, `LinkDataTableRow`, `CreateDataTableAsync`, `GetTableRowHandleNames`), `MainWindow.xaml`/`.xaml.cs` (`NEW DATATABLE`, `+ COLUMN`, `LINK DATATABLE ROW`, Dialoge), `AssetCommands.cs` (`create-table`, `add-column`, `link-table`), Tests `UAssetWorkbenchTests.cs` |
| UI-Settings (16.12.2026) | `src/Ofmt.Infrastructure/Settings/AppSettings.cs` (`UiSettings`, `Normalize`, `Clone`, `Load/Save(path?)`), `App/ViewModels/UiSettingsViewModel.cs`, `App/Theme/UiAppearance.cs`, `App/Theme/StudioPalette.cs` (mutabler Zahlenakzent), `App/Controls/NumberText.cs` (`ApplyDisplayOptions`, `HighlightNumbersEnabled`, `FontScale`), `App/Viewport/viewport.js` (`setNumberOptions`, `setLightingProfile`), `App/Services/ViewportHost.cs`, `MainWindow.xaml`/`.xaml.cs` (`SettingsOverlay`, `SettingsToggle`, `ItemRotateToggle`, Start-Workspace, `LastWorkspace`), Tests `UiSettingsTests.cs`, `ThemeAndWorkflowTests.cs` |
| Doku/Screenshots | `docs/PHASE5_ITEM_STUDIO.md` (diese Datei), `docs/DESIGN_SYSTEM.md` (Farben, Typografie, Komponenten, Layout, Abläufe a–h, Leerzustände, Zahlen-System, Beschreibungs-System, UI-Settings, DataTable-Workflow), `docs/TUTORIAL_UASSETGUI_WORKFLOW.md` (Tutorial-Analyse + UAssetGUI-Feature-Matrix + DataTable-Workflow), `docs/screenshots/README.md`, `docs/screenshots/00-asset-library.png`, `01-inventar.png`, `02-viewport-item-karte.png`, `03-eigenschaften.png`, `03b-eigenschaften-detail.png`, `04-build-deploy.png`, `04b-build-deploy-detail.png`, `05-ersetzen.png`, `06-uasset-workbench.png`, `06b-uasset-workbench-json.png`, `07-ui-settings.png`, `08-datatable-workflow.png` (gerenderte Vorschau, nicht echte App) |
