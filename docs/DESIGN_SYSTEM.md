# OFMT – Designsystem „Premium Schwarz“

**Branding (16.12.2026):** Das Programm heißt seit dem vollständigen Rename **OFMT** (**Onyx Fortnite Modding Tool**; Assemblies/Namespaces `Ofmt.*`, Solution `OFMT.slnx`, App `ofmt.exe`, CLI `ofmt.exe`/`ofmt.dll`, Datenordner `%LOCALAPPDATA%\OFMT`). Die Marke in der Topbar ist ein weißes **O**-Monogramm auf schwarzer Kachel mit Wortmarke „OFMT“; Kurzform in Texten ist „OFMT“.

**Stand:** 16.12.2026  
**Geltung:** gesamte WinUI-Oberfläche (`src/Ofmt.App`) und der eingebettete Viewport (`src/Ofmt.App/Viewport`).  
**Ziel:** ruhige, klare, hochwertige Oberfläche in tiefem Schwarz mit Graustufen und einem weißen Akzent; keine Neon-Akzente, keine bunten Panels, maximale Übersichtlichkeit für die Abläufe a–h. Einzige zusätzliche Farbfamilie ist das zentrale **Zahlen-System** (Eisblau für editierbare Zahlen, Gold/Rot für Diffs, Grau für read-only) sowie die Seltenheitsfarbe auf der Viewport-Spielkarte.

## 1. Prinzipien

1. **Ein UI-Akzent + Zahlensystem:** Weiß (`#F5F5F7`) markiert aktive Zustände und primäre Aktionen. Blau/Cyan kommt im Chrome nicht vor; außerhalb der Statusfarben gibt es nur das zentrale Zahlen-System (Eisblau `#8AC7E8`, Diff-Gold `#F2C879`/Diff-Rot `#E58A8A`, Read-only-Grau `#8E8E94`) und die Seltenheitsfarbe auf der Item-Karte im Viewport.
2. **Drei klare Räume:** links Navigation/Quelle, Mitte Inhalt/Viewport, rechts Details/Aktionen. Die Workspaces Library, Item Studio und UAsset Workbench haben getrennte Statusbars und einen Segment-Umschalter in der Topbar (`Library | Item Studio | UAsset`).
3. **Wichtiges zuerst, Seltenes eingeklappt:** Expander für Quelloptionen, „Filters & options“, „Export & exchange“, „Folders & deploy target“, „Activity log“, Inspector-Details.
4. **Alles zentral:** Farben, Pinsel, Typografie, Radien und Control-Templates leben in `App.xaml`; `MainWindow.xaml` enthält keine Farbwerte. Dynamische Statuspinsel kommen aus `Theme/StudioPalette.cs` als Spiegel derselben Palette.
5. **Ehrliche Zustände:** Jeder Bereich hat einen Leerzustand mit nächstem Schritt. „Nächster Schritt“ wird aus dem aktuellen Zustand berechnet (`ItemWorkflowAdvisor`), nicht als fester Platzhaltertext.

## 2. Farben

Alle Werte stehen in `src/Ofmt.App/App.xaml` (Ressourcen `*Color`, `*Brush`). `Theme/StudioPalette.cs` spiegelt die dynamisch verwendeten Pinsel.

| Rolle | Ressource | Wert | Verwendung |
|---|---|---|---|
| Fenster | `WindowBackgroundColor` | `#050506` | Hintergrund der App, Viewport, Bibliothekskacheln |
| Fläche | `SurfaceColor` | `#101012` | Karten |
| Erhöhte Fläche | `SurfaceRaisedColor` | `#161618` | Sekundärbuttons, Nächster-Schritt-Box, Dialoge |
| Vertiefte Fläche | `SurfaceInsetColor` | `#0A0A0C` | Eingaben, Badges, Inset-Boxen, Icon-Rahmen |
| Hover | `SurfaceHoverColor` | `#1C1C1F` | Button-/Zeilen-Hover |
| Gedrückt | `SurfacePressedColor` | `#252529` | Button-/Zeilen-Pressed |
| Ausgewählt | `SurfaceSelectedColor` | `#202024` | Ausgewählte Zeile/Kachel, aktiver Tab, aktive Modus-Schaltfläche |
| Trennlinie | `LineColor` | `#222226` | Kartenränder, Trenner, Standard-Borders |
| Starke Linie | `LineStrongColor` | `#34343A` | Fokus/aktive Auswahl, Scrollbar-Daumen |
| Overlay-Linie | `LineOverlayColor` | `#26FFFFFF` | Glasleisten im Viewport |
| Text primär | `TextPrimaryColor` | `#F5F5F7` | Titel, Werte, aktive Zustände |
| Text sekundär | `TextSecondaryColor` | `#A6A6AC` | Fließtext, Untertitel, Hilfen |
| Text tertiär | `TextTertiaryColor` | `#8E8E94` | Labels, Metadaten, Platzhalter (Kontrast ≥ 4,5:1 auf Fläche und Fenster) |
| Text deaktiviert | `TextDisabledColor` | `#47474D` | inaktive Glyphen |
| Akzent | `AccentColor` | `#F5F5F7` | Primärbutton, aktive Toggles, Fortschritt, Fokus |
| Akzent Hover/Pressed | `AccentHoverColor` / `AccentPressedColor` | `#FFFFFF` / `#D6D6DA` | Zustände des Primärbuttons |
| Auf Akzent | `OnAccentColor` | `#0A0A0B` | Text auf Primärbutton/Checkbox |
| Badge | `BadgeColor` | `#1A1A1D` | Status-Pills, Badges |
| Glas | `GlassColor` | `#E6101012` | Viewport-Steuerleiste, floating bars |
| Scrim | `ScrimColor` | `#CC050506` | Kein-Auswahl-Overlay, Drop-Overlay |
| Erfolg | `SuccessColor` / Soft `#132219` / Linie `#24402F` | `#86C99A` | Deploy-Erfolg, „Gefunden“ |
| Warnung | `WarningColor` / Soft `#241D12` / Linie `#493A22` | `#D9B36C` | Read-only-Hinweise, fehlende Werkzeuge, Warnbanner |
| Fehler | `DangerColor` / Soft `#291617` / Linie `#533033` | `#E58A8A` | Fehlerbanner, Fehlerstatus |
| Fortschritt | `ProgressTrackBrush` | `#222226` | Schiene der ProgressBar |
| Zahl editierbar | `NumberAccentColor` / `NumberAccentBrush` | `#8AC7E8` | Zahlen in editierbaren Werten, JSON, Dialogen, Item-Karte |
| Zahlenfeld | `NumberAccentSoftColor` / `NumberAccentLineColor` | `#0D161C` / `#3A6B85` | Fläche und klare Umrandung von `NumberFieldStyle` |
| Zahl geändert (neu) | `NumberChangedColor` / `NumberChangedBrush` | `#F2C879` | Diff: neue Zahlen nach `→` |
| Zahl geändert (alt) | `NumberChangedOldColor` / `NumberChangedOldBrush` | `#E58A8A` | Diff: alte Zahlen vor `→` |
| Zahl read-only | `NumberReadOnlyColor` / `NumberReadOnlyBrush` | `#8E8E94` | nicht änderbare Werte, Header, Namen, Imports, Logs |

**Seltenheitsfarben:** Nur die Viewport-Spiel-Karte nutzt die Seltenheitsfarbe des Items (z. B. `#3d8bff` für Rare) — als 2-px-Linie am oberen Kartenrand (`::before`) und für die Seltenheitszeile. Die Viewport- und App-Chrome bleibt neutral.

**WinUI-Accent-Overrides:** `SystemAccentColor` und die `AccentFill*`-/`TextOnAccent*`-Pinsel sind auf die weiße Palette gesetzt, damit die Systemakzentfarbe des Rechners kein Blau in die App bringt. Ebenso sind TextBox-, ComboBox-, ListView-, GridView-, TreeView-, ScrollBar- und ContentDialog-Pinsel überschrieben.

**Ausnahmen im Test:** `ThemeAndWorkflowTests.Theme_UsesNeutralBlackPaletteWithWhiteAccent_AndNoBlueOrTealChrome` prüft, dass alle Pinsel außer den semantischen Familien Success/Warning/Danger und dem Präfix `Number` neutral sind (max. Kanalabweichung 24) und dass alte Blau-/Türkis-Werte nirgends mehr vorkommen.

## 3. Typografie

| Rolle | Font | Größe | Gewicht | Einsatz |
|---|---|---|---|---|
| Display | Segoe UI Variable Display | 22 | SemiBold, enger | Seitentitel („Library“, „Asset Library“) |
| Item-Titel | Segoe UI Variable Display | 20 | SemiBold, enger | Ausgewähltes Item |
| Karten-Titel | Segoe UI Variable Text | 15 | SemiBold | Projektname, Ergebnis-Header |
| Fließtext | Segoe UI Variable Text | 12 | Regular | Werte, Beschreibungen, Zeilen |
| Untertitel | Segoe UI Variable Text | 12 | Regular, sekundär | Hinweise, Diff-Zusammenfassung |
| Caption | Segoe UI Variable Text | 11 | Regular, sekundär | Hilfstexte, Feldwerte |
| Muted / Feldlabel | Segoe UI Variable Text | 10 | Regular bzw. SemiBold | Metadaten, Feldlabels |
| Section-Label | Segoe UI Variable Text | 10 | SemiBold, Tracking 100 | „INVENTORY“, „PROPERTIES“, „EDIT & BUILD“ usw. (Großbuchstaben) |
| Button/Status | Segoe UI Variable Text | 10–11 | SemiBold | Aktionen, Statusbar |
| Badge | Segoe UI Variable Text | 8–9 | SemiBold/Bold, Tracking | Typ-, Rollen-, Zugriffs-Badges |
| Mono | Cascadia Mono | 9–10 | Regular | IDs, Rohwerte, Pfade, Verifikation, Log |

Zweittext ist grundsätzlich sekundär/tertiär; nur Titel, Werte und aktive Zustände sind primär weiß.

## 4. Form, Abstand, Bewegung

- **Radien:** Karten `18`, Overlays/Dialoge `16`, Inset-Boxen/Viewport-Steuerleiste `14`, kleine Flächen/Innenkarten `12`, Controls (Buttons, Eingaben, Toggles) `10`, Badges/Pills `999`.
- **Abstände:** Arbeitsbereich `24` links/rechts, `8` oben, `16` unten; Spaltenabstand `20`; Kartenabstand `14` (Library/Studio links) bzw. `16` (Studio Mitte/rechts); Karten-Padding `14–20`; kleine Abstände `6/8/10/12/14`.
- **Fenster:** Standardgröße `1520 × 980`; Topbar `64`, Statusbar `36`, Workspace füllt den Rest; Viewport im Item Studio `360` hoch.
- **Schatten:** nur im Viewport (Karte, dezenter Schatten) und in Menüs; Karten trennen über Fläche + 1-px-Linie.
- **Bewegung:** kurze, sanfte Zustandswechsel der WinUI-Templates; Viewport respektiert `prefers-reduced-motion`.

## 5. Komponenten

| Komponente | Ressource/Datei | Regeln |
|---|---|---|
| Karte | `CardStyle` | `SurfaceBrush`, `LineBrush`, Radius 18, Padding 18 (oft 14–20 überschrieben) |
| Inset | `InsetBoxStyle` | `SurfaceInsetBrush`, Radius 12, Padding 12,10 |
| Banner | `BannerNeutralStyle`, `WarningBannerStyle`, `DangerBannerStyle`, `SuccessBannerStyle` | nur bei echter Semantik; Farbe + passende weiche Fläche/Linie |
| Badge | `BadgeStyle` | Pill, Badge-Fläche, 1-px-Linie; Typ/Grundrolle/Zugriff |
| Primärbutton | `PrimaryButtonStyle` + `PrimaryButtonTemplate` | weiße Fläche, schwarzer Text, Hover/Pressed über Akzentpinsel, Disabled 38 % Deckkraft |
| Sekundärbutton | `SecondaryButtonStyle` + `SecondaryButtonTemplate` | erhöhte Fläche, Linie, Hover/Pressed über neutrale Flächen |
| Ruhiger Button | `QuietButtonStyle` | transparent, sekundärer Text; für Hilfsaktionen (Reset, Entfernen, Seitenleiste) |
| Tool-Toggle | `ToolButtonStyle` + `ToolToggleButtonTemplate` | vertiefte Fläche; Checked = `SurfaceSelectedBrush` + `LineStrongBrush` + Primärtext |
| Navigation-Tab | `NavTabToggleStyle` | im Segment-Umschalter; Checked = aktive Fläche/Linie |
| CheckBox | `CheckBoxStyle` + `CheckBoxTemplate` | 16-px-Box, Radius 5, Checked = weißer Akzent + schwarzes Häkchen |
| Eingaben | `InputTextBoxStyle`, `InputComboBoxStyle`, `InputAutoSuggestBoxStyle` | Fläche `#141416`, 1-px-Linie `#2A2A2F`, Fokuslinie `#B8B8BE`, Radius 10 |
| Zahlenfeld | `NumberFieldStyle` (BasedOn `InputTextBoxStyle`) | Fläche `#0D161C`, Linie `#3A6B85`, Text `#8AC7E8`, Cascadia Mono, SemiBold, rechtsbündig – überall für Zahlenfelder (Item Studio, UAsset-Workbench, Add-Dialoge) |
| Zahlentext | `Controls/NumberText.cs` (`NumberText`) | rendert Text über `NumberHighlighter`/`NumberDiff`; Zahlen mono/fett, Farben je `Tone` (Editable, ReadOnly, Plain, Diff, Json, Error); siehe Abschnitt 10 |
| Expander | `CleanExpanderStyle` | nur Kopfzeile mit Chevron, kein Rahmen; Inhalt erst bei Bedarf |
| Listenzeilen | `ListRowContainerStyle` | Hover `#1A1A1D`, Selected `#242429`, Primärtext |
| Kacheln | `AssetTileContainerStyle` | 214×236-Raster, Karte 202×224, Inset-Fläche, Radius 16 |
| Dialoge | impliziter `ContentDialog`-Stil + `ContentDialog*`-Pinsel | erhöhte Fläche, starke Linie, Primärtext; keine System-Blau-Aktionen |
| Scrollbars | `ScrollBarThumbFill` | neutrales Grau `#3A3A41` |

Alle Button-/Toggle-/CheckBox-Templates liegen in `App.xaml`; die Stile verweisen nur darauf. Kein Control in `MainWindow.xaml` definiert eigene Farben.

## 6. Layout

```
┌─────────────────────────────────────────────────────────────────────┐
│ Topbar 64: Marke + Workspace-Name | [Item Modding | Raw Assets / Cooking] | LOCAL │
├───────────────┬───────────────────────────────────┬─────────────────┤
│ Links         │ Mitte                             │ Rechts          │
│ Navigation /  │ Inhalt / Viewport /               │ Details /       │
│ Quelle        │ Eigenschaften                     │ Aktionen        │
├───────────────┴───────────────────────────────────┴─────────────────┤
│ Statusbar 36: Status · Fortschritt (nur bei Bedarf) · Version       │
└─────────────────────────────────────────────────────────────────────┘
```

- **Library:** `264 | * | 336` — links Workspace/Projekt/Bibliothek/letzte Importe/Ordner/Importverlauf; Mitte Bibliothekskopf mit Suche, Art-, Format-, Sortierfilter, Sortierrichtung, GRID/Liste + Kachelraster (oder Liste); rechts Inspector mit Vorschau, Aktionen und FILE-Karte, darunter eingeklappte Detailkarten.
- **Item Studio:** `360 | * | 412` — links Item-Quelle (Container-Kurzinfo, SCAN FOLDER/SCAN FILE, „Source details & focus“), lokale Werkzeuge (eingeklappt), Inventar (Suche, Fokus, „Filters & options“, Zusammenfassung, Liste); Mitte Item-Kopf (Titel, Metadaten, Stats-Zeile, DataTable-Zeile, „Export & exchange“), Viewport `360`, Eigenschaften (Suche, Rollenfilter, Liste); rechts EDIT & BUILD (Nächster Schritt, Ansatz A–D, modusspezifische Felder), COMPARE · OLD → NEW, BUILD & DEPLOY, LAST BUILD (nach Build), ACTIVITY LOG (eingeklappt).
- **UAsset Workbench:** `292 | * | 390` — links Quelle (OPEN/REOPEN, Engine-Version, `.usmap`, Map-Struct-Type-Overrides, Überblick, Dateiaktionen inkl. COPY/PASTE ENTRY, REPLACE REFERENCES, PATCH .USMAP, Property-Typen-Hilfe), Mitte Export-Dropdown + Tabs (`PROPERTIES`, `JSON`, `HEADER`, `NAMES`, `IMPORTS`, `EXPORTS`, `CONTAINER`), Toolbar mit UNDO (Ctrl+Z), REDO (Ctrl+Y), COPY/PASTE ENTRY und HIDE READ-ONLY, Filter/Expand/Collapse/Refresh/+PROPERTY/+ROW/+COLUMN und Baum bzw. Container-Liste, rechts `SELECTED ROW` (Vorschau, Wert-/Zahlenfeld, APPLY VALUE, ADD CHILD, DUPLICATE, DELETE), letzte Operation und Aktivitätslog. Settings-Karte `UASSET WORKBENCH` für Expand-Modus, Expand/Collapse merken und read-only ausblenden.
- **Viewport:** Modell in der Mitte, Spiel-Karte rechts oben, Steuerleiste (WIREFRAME/GRID/RESET) **oben links**, damit sie nie mit der Karte kollidiert; Bedienhinweise unten mittig.
- **Raw Assets / Cooking:** `300 | * | 430` — links Raw-Quellen, Pfad-Settings (eingeklappt), Rohdatei-Liste und gekochte Raw-Bibliothek mit ADD TO ITEM MOD; Mitte Raw-Asset-Editor (Vorschau/Wellenform/Property-Karten, Ersetzen, Speichern); rechts Cooking-Pipeline mit Schrittliste, Progress, Log und RETOC-ENGINE-Karte. Eigene Statusbar.
- **Topbar:** zwei Haupttabs (**Item Modding** und **Raw Assets / Cooking**). Im Item-Modding-Tab liegt die Unternavigation (**Library | Item Studio | UAsset**) als schwebende Leiste direkt unter der Topbar; sie wird im Raw-Tab und in Settings ausgeblendet. „LOCAL FILES ONLY“ bleibt rechts. Alle Arbeitsaktionen sitzen in den drei Spalten.

## 7. Zustände, Leerzustände und Feedback

- **Leerzustände:** Bibliothek leer („Nothing here yet“ + IMPORT FILES/FOLDER), Inventar leer („No item source loaded“ bzw. „No items match the current focus/filter“ mit Hinweis), kein Item ausgewählt (Overlay im Viewport „No item selected“ + Erklärung), keine Eigenschaften („No properties to show“ + Such-/Filterhinweis), kein Diff („No changes to compare yet.“ + Erklärung), kein Build (LAST BUILD ausgeblendet, DEPLOY NEW FILES deaktiviert), Deploy ohne Paks-Ordner (Nächster Schritt fordert „Folders & deploy target“), Read-only-Item („Read-only item“ + Warnbanner, Bearbeiten/Ersetzen/Bauen deaktiviert).
- **Nächster Schritt:** `ItemWorkflowAdvisor.Advise(...)` liefert Titel + kurzen Text für: kein Item, read-only, deployed, Paket fertig (mit/ohne Deploy-Ordner), Modus A ohne/mit bearbeiteter Quelle, Modus B ohne/mit gestagter Änderung, Modus C ohne/mit Ersetzung, Modus D ohne/mit eigenem Asset, Review. Die Box steht oben in EDIT & BUILD.
- **Status:** Jede Workspace-Statusbar zeigt links einen Statuspunkt + Text (`StatusBrush` aus Palette: neutral-Weiß für Arbeit/Hinweise, Grün `SuccessBrush` nach erfolgreichem Deploy, Rot `DangerBrush` bei Fehlern; `WarningBrush`-/Warnzeilen erscheinen in Warnbannern und im Log), Fortschritt nur während Scan/Import, rechts Version. Der Viewport hat eigene dezente Hinweise.
- **Sofort-Feedback:** Klick auf eine EDIT-Eigenschaft füllt den aktuellen Wert in `EditValue`, zeigt den Hinweis „Current: …“ und wechselt bei Modus A ohne bearbeitete Quelle automatisch auf Modus B. „ADD CHANGE“ stagt die Änderung, leert das Eingabefeld und aktualisiert Compare + Nächster Schritt. Fehler erscheinen als Klartext im Status, Log und ggf. Banner/Dialog.
- **Build-Invalidierung:** Ändern von Item, Modus, Container, Mod-Name, Workspace, Build-Ordner, bearbeiteten Dateien, Ersetzung oder eigenen Assets verwirft das alte Build-Ergebnis (`InvalidateBuildResult` → „Previous build result cleared because an input changed. Build again before deploying.“). Der Paks-Ordner ist nur das Deploy-Ziel: sein Wechsel lässt ein fertiges Paket bestehen und schaltet DEPLOY NEW FILES frei. So kann nie ein veraltetes Paket deployt werden.
- **Build/Deploy-Zustand:** `ItemBuildActions.Resolve` (in `src/Ofmt.Weapons/Services/ItemWorkflowAdvisor.cs`) ist der einzige Besitzer der Button-Zustände. Ohne fertiges Paket heißt die primäre Aktion „BUILD + DEPLOY“ (F9) und ist nur mit gültiger Quelle aktiv; nach erfolgreichem BUILD PACKAGE wird sie zu „DEPLOY NEW FILES“ (deployt das fertige Paket ohne Neubau, sobald ein Paks-Ordner gewählt ist; ohne Paks-Ordner ist sie deaktiviert und „Nächster Schritt“ fordert den Ordner). BUILD PACKAGE und die primäre Aktion sind gesperrt, solange ein un-deploytes oder deploytes Paket besteht; erst eine Eingabeänderung verwirft das Ergebnis und gibt Bauen wieder frei. Nach erfolgreichem Deploy sind alle drei Buttons deaktiviert, der Statuspunkt ist grün und „Nächster Schritt“ zeigt „Deployed“. Ein fehlender Paks-Ordner nach reiner BUILD PACKAGE ist kein Fehler, sondern ein neutraler Hinweis.
- **Deploy-Schutz:** Vorhandene Dateien werden nie überschrieben; Originale werden nie überschrieben; jede Änderung wird vor dem Schreiben als Diff gezeigt, danach per Roundtrip und Pak-Leser verifiziert.

## 8. Abläufe a–h

| # | Ablauf | Weg in der Oberfläche | Standardwerte / Komfort | Rückmeldung / Kanten |
|---|---|---|---|---|
| a | **Waffe finden und Stats ändern** | Item Studio → Suche/Fokus „Weapons & gameplay“ → Waffe wählen → in PROPERTIES z. B. `DmgPB` anklicken → Wert ändern → ADD CHANGE → Compare prüfen → BUILD + DEPLOY | Fokus Gameplay; Rollenfilter „All properties“/„Editable only“/„DataTable row“; Klick auf EDIT-Property füllt Wert vor und schaltet Modus B automatisch, falls noch keine Quelle bearbeitet ist | Nächster Schritt wechselt zu „Review the diff“; Compare zeigt alt → neu + Rohwert; Build erst nach bestätigtem Diff; Status „Change staged …“ / „Deployed …“ |
| b | **Waffe durch andere Waffe ersetzen** | Ansatz **C · Replace with scanned item** → Kandidatenliste (gleicher Fokus, unterstützt) → Ersatz wählen → Compare prüfen → bauen | Kandidaten automatisch auf denselben Fokus begrenzt; erstes Ziel bleibt das Paket der Ziel-Waffe | Compare zeigt Asset-Datei (Dateiname, gekürzte Hashes), Rarity, Tier, Stat-Table-Zeile und weitere Unterschiede; Nächster Schritt „Review the diff“; Quell-Asset wird auf Ziel-Paketnamen umbenannt; DataTable-Zeile bleibt die eigene |
| c | **Eigenes Asset einsetzen** | Ansatz **D · Use my own .uasset** → CHOOSE .UASSET → Vorschau prüfen → bauen | Datei wird mit demselben Item-Reader geprüft und auf den Ziel-Paketnamen umbenannt | Bei ungültigem/nicht unterstütztem Asset klare Fehlermeldung, kein Build; Compare zeigt Ersetzungs-Diff; Nächster Schritt „Choose your asset“/„Review the diff“ |
| d | **UAssetGUI/JSON hin und zurück** | Ansatz **A · UAssetGUI or JSON**: EXPORT JSON (Ctrl+S) bzw. OPEN UASSETGUI → extern bearbeiten und Kopie speichern → CHOOSE .UASSET / IMPORT JSON (optional CHOOSE EDITED DATATABLE) → Compare → bauen | Export/Import über das Item-Kopf-Expander „Export & exchange“; optional nur Item, nur DataTable oder beides; Originale bleiben unberührt | Status der gewählten Dateien, Diff alter → neuer Werte, Backups im Workspace, Roundtrip-Verifikation; UAssetGUI editiert nur Assets, OFMT baut das Paket |
| e | **Gameplay-Item ändern (Munition, Verbrauchsgut, Falle, Utility)** | Fokus „Weapons & gameplay“ → Item wählen → Eigenschaften (z. B. Rarity, MaxStackSize, UseDuration, bIsConsumable) oder DataTable-Zeile bearbeiten → Diff → bauen/deployen | Gleicher voller Weg wie Waffen; Karte zeigt Gameplay-Stats (Max stack, Use time, Category, Consumable); DataTable wird mitgescannt und mitgebaut | Gleiche Compare-/Build-/Verify-Kette; Item-Karte und Eigenschaften aktualisieren sich nach Neuladen; Read-only nur bei nicht unterstützten Klassen |
| f | **Classic und IoStore bauen + deployen** | BUILD & DEPLOY: MOD NAME, CONTAINER (Classic `*_P.pak` V8B oder IoStore `.utoc/.ucas` via retoc `UE4_26`), „Folders & deploy target“ (Workspace, optional Build-Ordner, Paks-Ordner) → BUILD PACKAGE oder BUILD + DEPLOY (F9) | Classic ist Standard; die primäre Aktion wird nach BUILD PACKAGE zu „DEPLOY NEW FILES“ und deployt ohne Neubau, sobald der Paks-Ordner gewählt ist; ohne Ordner bleibt sie deaktiviert und „Nächster Schritt“ führt zum Ordner; nach Deploy sind Bauen/Deployen gesperrt, bis eine Eingabe geändert wird; „Folders & deploy target“ ist standardmäßig eingeklappt | Last Build zeigt Header, Workspace/Output/Primary/Manifest/Backup, Verifikation, Warnungen, Deploy-Erfolg (Dateien, Bytes, SHA-256); Status wird grün; Aktivitätslog zeichnet alles auf; Deploy verweigert vorhandene Dateien; IoStore benötigt retoc und ist im echten 14.60-Client ungeprüft |
| g | **Nur ansehen und vergleichen** | Item wählen (Inventar, Bibliothek → OPEN IN ITEM STUDIO) → Viewport/Spiel-Karte, Item-Kopf, Eigenschaften mit Suche/Filter lesen; für Vorschau-Diff Modus B/C/D/A wählen, ohne zu bauen | Kein Schreibvorgang beim reinen Auswählen/Ansehen; „No changes to compare yet“ bleibt ehrlich, solange nichts gewählt ist | Read-only-Items zeigen „Read-only item“ und deaktivieren Bearbeiten/Ersetzen/Bauen; Build-Buttons sind ohne Diff deaktiviert; Export JSON/Modell bleibt möglich |
| h | **Item im Viewport mit Spiel-Karte ansehen** | Item aus Inventar wählen → Viewport lädt Modell + Karte; Steuerleiste oben links (WIREFRAME/GRID/RESET), Ziehen = Orbit, Rad = Zoom, Rechtsziehen = Pan, R = Reset | Karte rechts oben mit Rarity-Akzent, Art, Seltenheit, Munitionstyp, Name, ID/Klasse, Beschreibung, 2-spaltigen Stats (lange Werte wie Ammo/Row bleiben einzeilig), Tags, Modell-Hinweis | Fehlt ein Modell: ehrlicher Kein-Modell-Zustand mit Anleitung (FModel/Blender-Export oder Sidecar), Karte bleibt; Datei-Formatfehler als Fehlermeldung; Steuerleiste kollidiert nicht mit der Karte |

## 9. Viewport-Design

- Dateien: `Viewport/styles.css`, `Viewport/viewport.js`, `Viewport/index.html`; Einbettung über `ViewportHost` (WebView2) mit gestagten Dateien.
- Neutrale Studio-Beleuchtung (Key/Rim/Fill), dunkler Boden/Schattenfänger, dezentes Grid, `ACES`-Tone-Mapping; keine blauen/cyanen Lichter oder Verläufe.
- Karte: dunkles Glas (`rgba(16,16,18,0.84)`), Unschärfe, 20-px-Radius, Schatten; Rarity-Farbe nur an Kante und Seltenheitszeile; Icon nur bei echtem Icon; ohne Icon bleibt die Karte kompakt.
- Steuerleiste: Glas-Pill oben links (Fix gegenüber der Karte), Labels in 9 px, GRID standardmäßig aktiv; Footer mit ruhigen Bedienhinweisen.
- Reduzierte Bewegung: `@media (prefers-reduced-motion: reduce)` schaltet Übergänge/Animationen zurück.

## 10. Zahlen-System (zentral)

Zahlen sind auf allen Flächen einheitlich hervorgehoben – nicht pro Ansicht, sondern über eine zentrale Erkennung, ein Control und ein Zahlenfeld-Style:

- **Erkennung:** `src/Ofmt.Core/Text/NumberHighlighter.cs` tokenisiert Text per Regex mit Lookbehind/Lookahead: eigenständige Zahlen inkl. Vorzeichen, Dezimaltrennern (`,`/`.`), Tausendergruppen (`1,500`), Exponenten und `%`. Versionen (`v14.60`), IDs/Hashes (`WID_..._T03`, `785df...`) und Enum-Namen (`EFortItemTier::III`) werden nicht als Zahlen erkannt. `ExtractNumbers`, `ContainsNumber`, `Split` (liefert exakt den Originaltext zurück).
- **Diff:** `src/Ofmt.Core/Text/NumberDiff.cs` teilt Diff-Zeilen in Runs: Zahlen vor `→` sind alt, nach `→` neu; Zahlen in Labels vor dem letzten `:` bleiben neutral. Verkettete Runs ergeben immer exakt die Originalzeile.
- **App-Control:** `src/Ofmt.App/Controls/NumberText.cs` (`Tone` = `Editable`, `ReadOnly`, `Plain`, `Diff`, `Json`, `Error`; `TextSize`, `TextAlignment`, `MaxLines`, `BaseMono`, `MutedBase`) nutzt die Core-Erkennung und rendert Zahlen in Cascadia Mono, fett (Diff alt SemiBold), Akzent-/Diff-/Grau-Pinsel aus `StudioPalette`.
- **Farbregeln:** Standard: editierbare/JSON-Zahlen eisblau `#8AC7E8`; geänderte Zahlen alt `#E58A8A`, neu `#F2C879`; read-only Zahlen grau `#8E8E94`; `Error` färbt Text/Zahlen mit dem Gefahrenpinsel (Fehlerstatus); Text außerhalb von Zahlen bleibt normal (sekundär/tertiär je Kontext). Über UI-Settings sind Hervorhebung ein/aus, Zahlenfarbe (Ice/Gold/Mint/Rose/White) und Schriftgröße einstellbar (`NumberText.ApplyDisplayOptions`); bei ausgeschalteter Hervorhebung bleibt der Text normal, Diff-Farben und Split bleiben erhalten. **Entscheidung Runde 6:** Die gewählte Zahlenfarbe gilt nur für normale Zahlen; Diff-Farben bleiben semantisch (alt rot, neu gold), damit Änderungen lesbar bleiben. Der Hinweis in den Settings (`NumberHint`) sagt das ausdrücklich.
- **Zentrale Typ-Erkennung:** `UAssetWorkbench.IsNumericKind` (Weapons) entscheidet für Baum und Dialoge, welche Property-Kinds als Zahlen gelten; der Object-Package-Index zählt ebenfalls als Zahl (`IsNumeric=true`).
- **Zahlenfelder:** `NumberFieldStyle` in `App.xaml` (rechtsbündig, Mono, SemiBold, Zahlenfarbe der UI-Settings auf abgeleiteter dunkler Fläche/Linie; Standard Eisblau `#8AC7E8` auf `#0D161C` mit Linie `#3A6B85`) für alle numerischen Eingaben: Item-Studio-`EditNumberValueBox`, Workbench-`AssetNumberValueBox` und alle Add-Dialoge (`AssetDialogNumberBox`). `UiAppearance.ApplyNumberBrushes` aktualisiert `NumberAccentBrush`/`NumberAccentSoftBrush`/`NumberAccentLineBrush` zusammen mit `StudioPalette`.
- **Verwendung:** Item-Studio-Property-Grid (`DisplayValue`/`RawLine`), Diff (`DisplayLine`/`DetailLine`), UAsset-Baum, JSON-Ansicht (`Tone="Json"`), Header/Names/Imports/Exports, Statuszeilen, Dialog-Vorschauen (read-only Kontext grau, Eingaben im Zahlenfeld) und die Item-Karte im Viewport.
- **Viewport:** `Viewport/viewport.js` hat denselben Regex (`numberPattern`) und `appendNumberText(...)`, das Zahlen in Stats, Untertitel und Beschreibung DOM-sicher in `<span class="num">` legt; `styles.css` definiert `--number-accent: #8ac7e8`, `--number-changed`, `--number-changed-old`, `.num` (Mono, 700, tabellarische Ziffern) und rechtsbündige `.item-stat-value`.

## 11. Beschreibungs-System

Kurze, gezielte Erklärungen statt Fülltext – zentral in `src/Ofmt.Weapons/Services/StudioDescriptions.cs`. **Reihenfolge seit Runde 6:** echte Texte/Feldnamen aus 14.60-Assets haben Vorrang; die gepflegten englischen Texte sind nur Fallback. Alle Beschreibungen sind Englisch.

- **Echte Assets:** `StudioDescriptionExtractor.Extract(assetOrFolder)` liest mit `WeaponAssetReader` echte Assets (inkl. verknüpfter DataTables) und sammelt `Description`/`ShortDescription` pro Item sowie alle vorkommenden Feldnamen. `WriteCatalog` schreibt/merged `descriptions.json`; `Install` legt sie unter `%LOCALAPPDATA%\OFMT\descriptions.json` ab (oder `OFMT_DESCRIPTIONS`) und lädt sie sofort. `StudioDescriptions.ReloadOverrides` lädt beim Start; `ApplyOverridesJson`/`ClearOverrides` ersetzen sie. `RegisterItemDescription` übernimmt Beschreibungen aus dem Item-Studio-Scan für die laufende Sitzung.
- **Grenze:** Koch-Assets enthalten keine Editor-Tooltips; Feld-Erklärungen bleiben deshalb gepflegt. Unbekannte Namen liefern weiterhin `""` (kein Platzhalter).
- **CLI:** `items descriptions <assetOrFolder> [--out <descriptions.json>] [--install]`.

Kurze, gezielte Erklärungen statt Fülltext – zentral in `src/Ofmt.Weapons/Services/StudioDescriptions.cs`:

- **Properties:** `PropertyDescription(rawName)` für Item-/Waffen-/DataTable-Felder (z. B. `DmgPB`: „Damage per pellet at close range … higher values kill faster“, `RowName`, `RowStruct`, `WeaponStatHandle`, `ItemData`). `WeaponProperty.Description` und `WeaponPropertyCatalog.DescriptionFor` nutzen dieselbe Quelle; unbekannte Namen liefern `""`.
- **Typen:** `TypeDescription(kind|type)` für Property-Kinds und Baumtypen (`FloatProperty` → `Float`, `Struct · …`, `Row · …`, `Array · …`, `Map · …`, `Set · …`); erscheint als Hilfetext unter der Kind-Auswahl in jedem Add-Dialog und in der CLI-Ausgabe `asset types`.
- **Konzepte:** `ConceptDescription(key)` für DataTable, Row, Column, RowName, Item-Link (`DataTableRowHandle`), Package, Import, Export, NameMap, Property, Struct, Enum, ObjectRef, SoftObject, JSON, Header, CustomVersions, Number, Staging, Raw.
- **Header:** `HeaderDescription(label)` für alle Header-Felder; Custom-Version-Zähler erhalten eine generische, konkrete Erklärung im Workbench-Header.
- **Wo es erscheint:** Item-Studio-Property-Zeilen als Tooltip (`WeaponPropertyRow.TooltipText`) und im Edit-Hinweis (`EditPropertyHint`); Item-Kopf als Info-Zeile zu DataTable-Herkunft und Schaden (`SelectedHelpText`); Workbench-`SelectedHint` (Property- + Typbeschreibung), DataTable-Hilfezeile (`TableHelpText` mit Zeilen-/Spaltenzahl und Feldnamen), Dialog-Hilfen (DataTable, Item-Link, RowName, Package-Pfad) sowie Tooltips an unklaren Buttons (`+ ROW`, `+ COLUMN`, `NEW DATATABLE`, `LINK DATATABLE ROW`, `SETTINGS`).
- **Bewusst ohne Text:** offensichtliche Aktionen (OPEN, SAVE, CLOSE, EXPAND ALL, Kopieren) und bekannte Zahlenfelder ohne Erklärung bleiben ohne Tooltip; unbekannte Namen bekommen keinen Platzhalter.

## 12. Settings (Oberfläche und Pfade)

Eigener Workspace `SettingsOverlay` (Topbar-Toggle `SETTINGS`, `ModeLabel = SETTINGS`, Titel „OFMT — Settings“), erreichbar aus jedem Workspace; `CLOSE` kehrt in den vorherigen Workspace zurück. Gespeichert werden `UiSettings` **und** alle Pfade in `AppSettings` (`%LOCALAPPDATA%\OFMT\settings.json`), atomar über Temp-Datei; Laden/Speichern normalisiert alle Werte. Die Oberfläche bleibt unverändert (keine weiteren Themes).

| Gruppe | Optionen (Werte) | Wirkung |
|---|---|---|
| Design | Theme `Black` (fix), Akzent `Neutral` (Standard `#F5F5F7`), `Ice`, `Gold`, `Mint`, `Rose` | `UiAppearance.ApplyAccent` mutiert die geteilten Pinsel (`AccentBrush`, `AccentHover/PressedBrush`, `OnAccentBrush`, WinUI-Accent-Overrides, `SystemAccentColor*`) in `App.xaml`; Flächen bleiben schwarz. |
| Schrift & Dichte | FontSize `Compact` (0.9) / `Normal` (1.0) / `Large` (1.15); Density `Compact` (0.82) / `Normal` (1.0) / `Comfortable` (1.16) | `UiAppearance.ApplyScales` skaliert Textgrößen (außer `NumberText`), Margins, Paddings, Stack-/Grid-Abstände sowie feste `Width`/`Height`/`Min*`/`Max*`-Werte und absolute `ColumnDefinition`-/`RowDefinition`-Breiten/-Höhen mit `SizeScale = Math.Max(FontScale, DensityScale)`; die Sidebar-Spalte (`BrowserSidebarColumn`) ist über `UiAppearance.ExcludeColumn` ausgenommen. Basiswerte werden pro Element/Track gecacht, damit Wechsel und Zurücksetzen verlustfrei sind. Neue Elemente werden über `LayoutUpdated` nachskaliert, solange eine Skalierung aktiv ist. |
| Zahlen | Highlight an/aus; Farbe `Ice`/`Gold`/`Mint`/`Rose`/`White` | `NumberText.ApplyDisplayOptions` aktualisiert alle Instanzen (inkl. Dialoge und Vorschau in den Settings) und `StudioPalette.SetNumberAccentColor`; Viewport erhält `setNumberOptions({highlight,color})`. |
| Viewport | Grid an/aus, Lighting `Studio`/`Soft`/`Contrast`, Auto-Rotation an/aus | Beim Start, nach dem Speichern und beim Initialisieren beider Viewports: `SetGridAsync`, `SetLightingProfileAsync`, `SetAutoRotateAsync`; die Toggles in den Viewport-Leisten werden synchronisiert. **Runde 6:** Die Grid-/Auto-Rotate-Schalter in beiden Viewport-Leisten schreiben ihren Wert in `_settings.Ui.ViewportGrid`/`ViewportAutoRotate`, speichern global, aktualisieren den Settings-Entwurf und beide Viewports (`SetViewportOptionAsync`). |
| Layout & Start | Library-Sidebar-Breite 220–360 px (Standard 264), Default-Workspace `Library`/`Item Studio`/`UAsset`, „Remember last open workspace“ (Standard an) | `BrowserSidebarColumn.Width`; Start-Workspace = letzter Workspace (falls merken) sonst Default; `--asset` und Smoke-Modi haben Vorrang. **Runde 6:** `LastWorkspace` wird bei jedem Workspace-Wechsel immer gespeichert, auch bei ausgeschaltetem Merken; die Option entscheidet nur, ob er beim Start verwendet wird. |
| Pfade & Tools | 14 Felder: Unreal Editor, Unreal Project, 14.60 Build Folder, Paks Folder, Export Folder, Cook/Staging Folder, Mod Workspace, UAssetGUI, FModel, Blender, retoc, repak, Mappings, Raw Assets Folder | `PathSettingsViewModel` mit `PathFieldViewModel` (Label, Hint, Wert, Existenzstatus, `BROWSE…`-Datei-/Ordnerauswahl, `DETECT TOOLS`, `CLEAR ALL`). Leere Felder = Auto-Erkennung; nicht existierende nicht-leere Pfade blockieren `SAVE SETTINGS` mit Feldnamen. Alle Pfade werden in derselben globalen `settings.json` gespeichert und von CLI, Item Studio, Workbench und Cook-Service gelesen. |

- **Dateien:** `Infrastructure/Settings/AppSettings.cs` (`UiSettings`, Pfad-Properties, `NormalizePaths`, `ContentEquals`, `Load/Save(path?)`, `Normalize`, `Clone`), `App/ViewModels/UiSettingsViewModel.cs` (Entwurf, Labels, Hinweise, `HasUnsavedChanges`, `Save`, `ResetDefaults`, `ReloadFrom`), `App/ViewModels/PathSettingsViewModel.cs` (13 Pfadfelder, Status, Picker-Hilfen, `Save`, `DetectTools`, `ResetDefaults`, `ReloadFromSettings`, `HasUnsavedChanges`), `App/Theme/UiAppearance.cs` (Akzent, Skalierung inkl. fester Größen, Hex-Tabellen), `MainWindow.xaml` (`SettingsOverlay`, `SettingsToggle`, `ItemRotateToggle`, Karte `PATHS & TOOLS`), `MainWindow.xaml.cs` (Workspace-Umschaltung, Start-Workspace, Persistenz, Viewport-Anwendung, Picker, Close-Bestätigung).
- **Verhalten:** Änderungen im Formular bleiben Entwurf, bis `SAVE SETTINGS` gedrückt wird; `RESET DEFAULTS` setzt UI- und Pfadformular zurück; `CLOSE`, das Ausschalten des `SETTINGS`-Toggles und ein Wechsel zu Library/Item Studio/UAsset fragen bei ungespeicherten UI- oder Pfadänderungen per Dialog (`DISCARD CHANGES` / `KEEP EDITING`) nach. Nach dem Speichern übernimmt das Item Studio die globalen Pfade (inkl. Leeren auf Standard) und die Workbench das konfigurierte Mappings-File, sofern dort kein manuell gewählter Pfad steht. Fehler beim Schreiben erscheinen rot in der Statuszeile des Settings-Bereichs.

## 13. DataTable-Workflow

Fehlende Tabellen, Zeilen, Spalten und Item-Verknüpfungen lassen sich vollständig in der App (und CLI) anlegen:

1. **Neue DataTable-Datei:** `NEW DATATABLE (.UASSET)` im UAsset-Workspace (oder `NEW DATATABLE` im Item Studio) → Dialog mit Tabellenname, Row-Struct (Standard `FortItemRow` bzw. `FortRangedWeaponStats` für Waffen), erster Zeile, Split-Option und **Prefill standard schema columns**; danach Save-Picker. `UAssetWorkbench.CreateDataTable` baut ein UE-4.26-Asset mit Imports (`Package`, `DataTable`, `ScriptStruct`), `DataTableExport`, `RowStruct`-Referenz und optional einer ersten Zeile mit Schema-Spalten (`DataTableSchemas`: `AthenaRangedWeapons`/saisonale `*RangedWeapons` 164 Spalten `FortRangedWeaponStats`, `AthenaMeleeWeapons` 78 Spalten `FortMeleeWeaponStats`, generische Waffen 13 Spalten, sonst 5 Spalten `FortItemRow`), schreibt in Staging, liest zurück und verschiebt erst dann an den Zielpfad. Die neue Datei wird direkt geöffnet. Neue Tabellen sind einfache `.uasset`/`.uexp`-Dateien unter `/Game/Athena/Items/<Tabelle>` und brauchen kein Cooking/Paket.
2. **Neue Zeile:** `+ ROW` (DataTable-Export ausgewählt) → Name, optional Felder der gewählten Zeile kopieren; `AddTableRow`.
3. **Neue Spalte:** `+ COLUMN` (DataTable-Export) → Name, Kind, Wert, Typ-Hinweis; `AddTableColumn` prüft Name/Duplikate, erzeugt für jede Zeile eine frische Property und hängt sie atomar an alle Zeilen an (mindestens eine Zeile nötig).
4. **Einzelfeld:** `ADD FIELD` an einer Zeile/Struct wie bisher.
5. **Verknüpfung mit Item:** `LINK DATATABLE ROW` im `SELECTED ROW`-Bereich (bei jedem Export außer DataTable) → bestehenden `DataTableRowHandle` wählen oder neuen Handle anlegen, DataTable-Datei per Picker wählen, RowName eingeben, optional Package-Pfad. `LinkDataTableRow` prüft, dass die Zeile in der Zieltabelle existiert, aktualisiert/erzeugt den `DataTableRowHandle`-Struct (`DataTable`-Objekt-Referenz + `RowName`) und passt den DataTable-/Package-Import an (vorhandenen Import umbenennen oder neuen Import anlegen). Standard-Package: Ordner des bestehenden Tabellen-Imports bzw. `/Game/Athena/Items/<Tabelle>`.
6. **Hilfe:** Bei ausgewähltem DataTable-Export zeigt die Baumkarte `TableHelpText` (Konzept, Zeilen-/Spaltenzahl, erste Feldnamen, nächste Schritte); `SelectedHint` ergänzt Property-/Typbeschreibungen; `LINK DATATABLE ROW` erklärt `DataTableRowHandle` und RowName.
7. **CLI-Parität:** `asset create-table --out <neu.uasset> [--name …] [--row-struct …] [--first-row …] [--single|--split] [--overwrite]`, `asset add-column <file> <exportIndex> <name> <kind> [--value …] [--struct-type …] --out <kopie.uasset>`, `asset link-table <file> <exportIndex> <table.uasset> <rowName> [--handle …] [--new-handle] [--package …] --out <kopie.uasset>`. `--new-handle` erzwingt mit `--handle` einen neuen Handle und bricht ab, wenn der Name schon existiert; im Dialog wird bei „Create a new handle“ ein freier Standardname vorgeschlagen.
8. **Item Studio (Runde 6):** `NEW DATATABLE` legt für das ausgewählte Item eine Tabelle mit Standardschema an und speichert optional eine verknüpfte Item-Kopie unter `Linked\<ItemId>.uasset` (`ItemDataTableService.CreateForItem`); `LINK DATATABLE ROW` verknüpft das Item mit einer bestehenden Tabelle/Zeile (`ItemDataTableService.LinkItemToTable`). Das Original-Item wird nie überschrieben; die App prüft per Read-back Handle, RowName und DataTable-Import. Package-Vorschlag: `/Game/Athena/Items/<Tabelle>`.
9. **CLI-Parität (Runde 6):** `items create-table <item.uasset> --out <table.uasset> [--name …] [--row-struct …] [--row …] [--no-schema] [--no-link] [--link-out …] [--single|--split] [--overwrite]`, `items link-table <item.uasset> <table.uasset> <rowName> --out <linkedItem.uasset> [--handle …] [--package …] [--new-handle] [--single|--split] [--overwrite]`.
10. **Grenzen:** Neue Tabellen sind eigenständige UE-4.26-Dateien; ob ein echter 14.60-Client eine neu angelegte Tabelle/Zeile ohne weiteres Cooking/Asset-Registry-Eintrag akzeptiert, ist nicht gegen das Spiel geprüft. `LinkDataTableRow` ändert nur das Item-Asset, nie die Zieltabelle; die Zieltabelle muss als Datei existieren und die Zeile bereits enthalten. `CreateDataTable` ohne Schema legt keine Felder an (Zeile startet leer; Spalten danach per `+ COLUMN`).

## 14. Pflege und Prüfung

- Neue Farben/Radien/Styles gehören ausschließlich in `App.xaml`; für dynamische Pinsel in C# `Theme/StudioPalette.cs` erweitern.
- `tests/Ofmt.Tests/ThemeAndWorkflowTests.cs` prüft: neutrale Palette + weißer Akzent + keine alten Blau-/Türkis-Werte, zentrale Templates/Tokens/WinUI-Overrides, keine Farb-Literale in `MainWindow.xaml`, Palette-Nutzung in den ViewModels, Viewport-Neutralität, vorhandene Usecase-Controls/Leerzustände, `ItemWorkflowAdvisor`, ViewModel-Verdrahtung, gekürzte Hashes in Diff-Details, die kollisionsfreie Viewport-Steuerleiste/lange Statwerte sowie die zentrale Verdrahtung des Zahlen-Systems (Theme-Keys, `NumberFieldStyle`, `NumberText`, XAML-Handler, Dialoge, Viewport `.num`).
- `tests/Ofmt.Tests/UAssetWorkbenchTests.cs` prüft Zahlen-Erkennung, Diff-Tokens, Engine-Parser, Property-Typen, Workbench-Abläufe, JSON und Quellschutz (13 Tests, inkl. `CreateDataTable`/`AddTableColumn`/`LinkDataTableRow`-Roundtrip).
- `tests/Ofmt.Tests/UiSettingsTests.cs` (5 Tests) prüft Defaults, Save/Load-Roundtrip aller UI-Optionen inkl. Erhalt anderer `AppSettings`-Felder, atomaren Save ohne Temp-Reste, Normalisierung/Clamping, kaputtes JSON → Defaults und `Clone`-Unabhängigkeit.
- `tests/Ofmt.Tests/StudioDescriptionsTests.cs` (5 Tests) prüft, dass jede bekannte Property/Typ/Konzept/Header einen nichtleeren Text hat, DataTable-/Damage-/Item-Link-Beschreibungen inhaltlich stimmen, unbekannte Namen leer bleiben, Lookups case-insensitiv sind, der Waffen-Katalog vollständig beschrieben ist und Header-/Item-Properties im Fixture Beschreibungen tragen.
- `ThemeAndWorkflowTests.UiSettings_DataTableCreationAndDescriptions_AreWiredInTheAppAndCli` prüft die Verdrahtung von Settings-Controls, Speichern/Laden, Start-Workspace, Viewport-Optionen, DataTable-Buttons/Dialogen, Beschreibungs-Hinweisen und CLI-Parität.
- **Runde 6:** `tests/Ofmt.Tests/Round6Tests.cs` (20 Tests) prüft Unreal-Cook-Kommandozeile exakt in UFMT-Reihenfolge, Quoting, Editor-Auflösung, alle Fehlerfälle (fehlender Editor/Projekt/Content, Exit-Code, Timeout, Abbruch, fehlender/leerer Cook-Ordner, Start-/Deploy-Fehler) mit injizierbarem Fake-Runner, erfolgreichen Staging/Pak/Deploy-Ablauf inkl. Log/Manifest, Warnung ohne Deploy, Pfad-Roundtrip/Normalisierung, `UiSettings.ContentEquals`, DataTable-Schema, `CreateDataTable` mit Spalten, `ItemDataTableService.CreateForItem`/`LinkItemToTable` (inkl. Quellschutz), `StudioDescriptionExtractor` sowie Override-Vorrang und `RegisterItemDescription`. `ThemeAndWorkflowTests.Round6_PathsCookingDataTablesAndSettingsAnswers_AreWiredInTheAppAndCli` prüft die App-/CLI-Verdrahtung (Pfadkarte, Picker, Close-Bestätigung, feste Größen-Skalierung, Viewport-Rückschreibung inkl. Start-Guard, `LastWorkspace`, Item-Studio-DataTable/Cook, `UiAppearance`, CLI-Pfadfallbacks).
- Gesamtstand (17.12.2026): **349 bestanden, 0 fehlgeschlagen, 5 übersprungen (354 Tests)**. Die 5 übersprungenen Tests sind `[AssimpFact]`-Tests, weil der native Assimp-Loader unter Linux nicht ladbar ist (glibc 2.43 fehlt); unter Windows laufen sie mit. Neu abgedeckt: alle 27 Property-Typen und Round-trip (`AllPropertyTypesTests`), Description-/Ammo-Aliase (`WeaponPropertyNameTests`), Custom-Item-Pack inkl. AssetRegistry.bin (`CustomItemTests`), vollständige Waffen-DataTables (`WeaponStatsCoverageTests`). `BrandingAndMigrationTests.cs` (8 Tests) prüft OFMT-Branding in App/CLI/Manifest/Solution/Settings-Pfad, die Übernahme aus `OnyxStudio` und dem älteren `S9Studio` (Settings, Tools, Workspaces, Cache-Skip, Retry), den `OFMT_*`/`ONYXSTUDIO_*`-Env-Fallback und alte `.onyxraw.json`-Sidecars; Legacy-Pfade siehe `docs/LEGACY_COMPATIBILITY.md`.
- **Branding-Test:** `tests/Ofmt.Tests/BrandingAndMigrationTests.cs` prüft Fenstertitel, Topbar-Monogramm, Seitentitel, Manifest, CLI-Ausgabe, Settings-Pfad und die Altdaten-Übernahme; `ThemeAndWorkflowTests.cs` prüft weiterhin die Oberflächentexte ohne den alten Programmnamen.
- Gerenderte Vorschauen: `docs/screenshots/README.md`; die Bilder sind ausdrücklich Vorschauen, keine echten App-Screenshots.
- **Grenze:** Der WinUI-XAML-Compiler und die echte App (WebView2, Windows) konnten in dieser Linux-Umgebung nicht ausgeführt werden; XAML ist nur als XML geprüft, C# gegen Stubs kompiliert, der Viewport separat in Chromium gerendert.
