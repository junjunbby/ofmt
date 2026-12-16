# ONYX STUDIO – Phase 1: Technische Bestandsaufnahme

**Version:** 1.0.0  
**Datum:** 12.12.2026  
**Status:** Phase 1 abgeschlossen (Analyse, kein Produktcode)  
**Grundlage:** Lokaler Snapshot `Ultimate-Fortnite-Modding-Tool-1.6.2`, UFMT-GitHub-Repository, Lizenzprüfung, Build-Test unter Windows 11. Zielplattformen: Windows 10 und Windows 11.

---

## 0. Kurzfassung

UFMT v1.6.2 ist ein spezialisiertes Fortnite-Backport-Werkzeug. Es importiert exportierte Fortnite-Assets in ältere Fortnite-Builds, erzeugt Fortnite-Cosmetic-Assets, injiziert eine `AssetRegistry.bin` und packt das Ergebnis als `.pak`. Genau dieser Zweck ist im ONYX-STUDIO-Brief ausdrücklich ausgeschlossen.

Die wichtigsten Befunde:

1. **UFMT ist keine geeignete Codebasis für ONYX STUDIO.** Die Anwendung hat keine der zehn geforderten Onyx-Studio-Seiten. Vorhanden sind nur „Skins“, „Emotes“ und eine einfache Einstellungsseite.
2. **Der Großteil des UFMT-Mehrwerts ist rechtlich und fachlich nicht wiederverwendbar.** Das Repository enthält Epic-/Fortnite-Assets, kommerzielle Fonts, Fortnite-Templates und Code, der auf unlizenzierten Drittquellen aufbaut. Die MIT-Lizenz von UFMT deckt diese Inhalte nicht ab.
3. **Rechtlich sauber wiederverwendbar ist vor allem UAssetAPI (MIT).** UAssetAPI ist eine allgemeine Bibliothek zum Lesen und Schreiben von Unreal-Assets. Sie unterstützt UE 4.23 und ist als NuGet-Paket verfügbar. Für ONYX STUDIO reicht zunächst der schreibgeschützte Einsatz für Metadaten.
4. **Der Build funktioniert, aber nicht mit dem Standardbefehl.** `dotnet build UFMT.sln -c Release` scheitert an der Plattformzuordnung (ARM64 gegen x64). `dotnet build UFMT/UFMT.csproj -c Release -p:Platform=x64` baut mit 0 Fehlern und 5.690 Warnungen. Die Anwendung wurde nicht gestartet.
5. **Standard-UE 4.23 wird von UFMT nicht unterstützt.** Die vier 4.23-Einträge sind modifizierte `FnGameProj`-Builds für Fortnite 8.51, 9.10 und 9.41. Ein normales UE-4.23-Projekt ist nicht auswählbar.
6. **Die empfohlene Architektur ist ein Neubau.** .NET 10 LTS, WinUI 3, eine schlanke Domänenschicht, SQLite für den Asset-Index, Assimp (Silk.NET.Assimp) für den Import, Magick.NET für Texturen, Three.js im WebView2 für den 3D-Viewport, Blender als externer FBX-Konverter und UE 4.23 als externer Import-Adapter.
7. **Der nächste Schritt ist ein vertikaler Prototyp, keine vollständige App.** Zuerst müssen der UE-4.23-Import, der Blender-FBX-Export und der 3D-Viewport technisch bewiesen werden. Erst danach werden die zehn Module ausgebaut.

**Gesamturteil:** UFMT liefert Anschauungsmaterial und einzelne allgemeine Bausteine. Es liefert keine Grundlage für die ONYX-STUDIO-Pipeline. Ein Neubau ist rechtlich sauberer und mit geringerem Risiko; die Geschwindigkeit ist nicht gemessen.

---

## 1. Auftrag, Vorgehen und Nachweise

### 1.1 Auftrag

Phase 1 verlangt eine technische Bestandsaufnahme von UFMT und eine klare Trennung zwischen:

- bereits funktionierenden Funktionen,
- teilweise funktionierenden Funktionen,
- veralteten Komponenten,
- fehlenden Funktionen,
- Funktionen, die neu entwickelt werden müssen.

Zusätzlich sind Lizenzbedingungen, Windows-10/11-Kompatibilität und die tatsächlichen Möglichkeiten einer UE-4.23-Integration zu prüfen. Es sollte in dieser Phase **kein** Produktcode entstehen.

### 1.2 Geprüfte Grundlagen

| Grundlage | Umfang |
|---|---|
| Lokaler Snapshot | `Ultimate-Fortnite-Modding-Tool-1.6.2` im Projektordner |
| Quellcode UFMT | 8.113 Zeilen C#/XAML in 36 C#-Dateien und 5 XAML-Dateien |
| UAssetAPI | 1.655 Dateien, 177 MB, davon 51 MB TestAssets; Projektbaum insgesamt 2.111 Dateien (ohne `bin`/`obj`) |
| Assets | 116 MB unter `UFMT/Assets`, 333 Dateien unter `UFMT/CookedUeAssets` und `UFMT/RawUeAssets` |
| GitHub | `zyron999/Ultimate-Fortnite-Modding-Tool`, MIT, C# 96,9 %, Python 3,1 %, 234 Commits, Release v1.6.2 vom 03.10.2026 |
| Build | .NET SDK 10.0.401, Windows 11 (10.0.26200), x64 |
| Lizenzen | Repository-LICENSE, UAssetAPI-LICENSE/NOTICE, GitHub-API-Metadaten, Herstellerseiten |

### 1.3 Versionsnachweis

Der lokale Ordner ist keine Arbeitskopie mit eigener Historie. Es gibt kein `.git`-Verzeichnis. Eine Stichprobe von sechs Schlüsseldateien ist byte-identisch mit dem Tag `v1.6.2` des Referenz-Repositories:

- `README.md`
- `LICENSE`
- `UFMT/UFMT.csproj`
- `UFMT/UI/MainWindow.xaml`
- `UFMT/UI/SkinsPage.xaml.cs`
- `UFMT/Assets/PythonScripts/UE_Import_Skin.py`

Die SHA-256-Werte stimmen überein. Damit ist die Analyse auf den offiziellen Stand v1.6.2 bezogen, nicht auf einen unbekannten Fork.

### 1.4 Grenzen dieser Phase

Folgendes wurde **nicht** ausgeführt und ist daher **nicht** als getestet zu bezeichnen:

- kein Start der UFMT-Anwendung,
- kein Fortnite-Client und kein Fortnite-Backport,
- keine UE-4.23-Installation und kein UE-Import,
- kein Blender-Lauf und keine PSK/PSA-Konvertierung,
- kein End-to-End-Export,
- keine Prüfung erzeugter `.pak`-Dateien.

Die Aussagen zu diesen Punkten beruhen auf Quellcode, README, Projektdateien und Lizenzdokumenten. Wo die README etwas behauptet, wird das als Behauptung gekennzeichnet, nicht als Testergebnis.

---

## 2. Was UFMT tatsächlich ist

### 2.1 Produktzweck

Die README beschreibt UFMT so:

> „A modding tool for importing the latest Fortnite assets to older Fortnite builds.“

Der Workflow ist:

1. Der Nutzer exportiert Fortnite-Assets mit einem externen Werkzeug als `.psk`, `.psa`, `.json`, `.png` und `.wav`.
2. UFMT konvertiert `.psk`/`.psa` mit Blender nach `.fbx`.
3. UFMT importiert Meshes, Texturen und Animationen über die Unreal-Editor-Python-Schnittstelle in ein Fortnite-Projekt.
4. UFMT erzeugt Fortnite-Cosmetic-Assets aus mitgelieferten `.uasset`-Templates.
5. UFMT baut eine `AssetRegistry.bin`, kopiert Cooked-Assets und packt alles als `.pak`.
6. Der Nutzer kopiert `.pak` und eine passende `.sig` in den `Paks`-Ordner eines Fortnite-Builds.

Das ist ein geschlossener Fortnite-Modding-Workflow. Es ist **kein** allgemeiner Asset-Converter und **kein** UE-Projektmanager.

### 2.2 Technischer Aufbau

| Schicht | Umsetzung |
|---|---|
| Sprache | C# 96,9 %, Python 3,1 % |
| UI | WinUI 3 / Windows App SDK 2.0.1 |
| Ziel-Framework | `net8.0-windows10.0.19041.0` |
| Architektur | Überwiegend Code-Behind; keine MVVM-Schicht, keine DI, keine Module |
| Asset-Parsing | UAssetAPI 1.1.1 (Projekt-Referenz), eigene PSK/PSA-Leser |
| 3D-Verarbeitung | Externes Blender 5.0 mit PSK/PSA-Add-on und BetterFBX |
| UE-Integration | `UE4Editor.exe -run=PythonScriptCommandlet -script=...` |
| Pak-Erzeugung | Eigener C#-Port von `panzi/u4pak`, Pak-Version 3 |
| Persistenz | `%LocalAppData%\UFMT\settings.json`, JSON-Dateien pro Cosmetic |
| Logging | Konsolenausgabe, zusätzlich `crash_log.txt` bei unbehandelten Ausnahmen |

Die zentrale UI-Datei `UFMT/UI/SkinsPage.xaml.cs` hat 1.479 Zeilen. `EmotesPage.xaml.cs` hat 740 Zeilen. `AssetRegistryHelper.cs` hat 1.210 Zeilen. Das sind monolithische Code-Behind-Dateien, keine unabhängig testbaren Module.

### 2.3 Datenfluss (Ist-Zustand)

```text
FModel-Exporte (.psk/.psa/.json/.png/.wav)
        |
        v
UFMT UI (SkinsPage / EmotesPage)
        |
        +--> PskReader / PsaReader (Materialnamen, Animationslänge)
        +--> Blender 5.0 + PSK/PSA-Add-on + BetterFBX
        |         -> .fbx
        +--> UE4Editor PythonScriptCommandlet
        |         -> importiert FBX/Texturen, kocht Assets
        +--> UAssetAPI
        |         -> bearbeitet Fortnite-Templates (.uasset/.uexp)
        +--> AssetRegistryHelper
        |         -> injiziert AssetRegistry.bin
        +--> u4Pak-Port
                  -> z_.pak
```

### 2.4 Vorhandene Seiten

| Seite | Status | Umfang |  |
|---|---|---| --- |
| Skins | vorhanden | Skin-Ordner, Material-/Texturzuordnung, Preview-Render, Export |  |
| Emotes | vorhanden | Emote-Ordner, Animationen, Sound, Icons, Export |  |
| Settings | vorhanden | Pfade zu Blender, UE, Projekt, Importpfade, UE-/FN-Version |  |
| Dashboard | fehlt | – |  |
| Asset Browser | fehlt | – |  |
| Mesh Studio | fehlt | – |  |
| Texture Studio | fehlt | – |  |
| Material Studio | fehlt | – |  |
| Animation Studio | fehlt | – |  |
| Project Manager | fehlt | – |  |
| Export Center | fehlt | – |  |
| Logs & Diagnostics | fehlt | – |  |

Die Hauptnavigation in `UFMT/UI/MainWindow.xaml` enthält nur zwei Einträge: „Skins“ und „Emotes“. „Settings“ ist der eingebaute Settings-Eintrag von `NavigationView`. Es gibt keine Seitenleiste mit zehn Modulen und keine Dashboard-Struktur.

---

## 3. Bestandsaufnahme der Funktionen

### 3.1 Im Code vorhanden und baubar

Diese Funktionen sind im Quellcode vollständig angelegt und der Build läuft. Ein Laufzeittest mit Fortnite, UE und Blender fand nicht statt.

| Funktion | Beleg | Einschränkung |
|---|---|---|
| Einstellungen speichern/laden | `Core/AppSettings.cs`, `UI/SettingsPage.xaml.cs` | Nur einfache Schlüssel-Wert-Ablage, keine Validierung, kein Schema |
| PSK-Materialnamen lesen | `Core/PskReader.cs` | Keine Größen-/Plausibilitätsprüfung, nur Fortnite-Materialnamen |
| PSA-Animationslänge lesen | `Core/PsaReader.cs` | Fester Offset 164, keine Prüfung des Chunk-Aufbaus |
| Blender für PSK/PSA starten | `Blender/FbxConverter.cs` | Benötigt Blender 5.0, PSK/PSA-Add-on und BetterFBX |
| Blender-Preview rendern | `Blender/BlenderPreviewRenderer.cs` | Kein Echtzeit-Viewport, sondern ein gerendertes PNG |
| UAssetAPI-Templates bearbeiten | `FnAssetsLogic/SkinAssetCreator.cs`, `EmoteAssetCreator.cs` | Fortnite-spezifische Import-Indizes, keine generische Asset-Erzeugung |
| Textur-R/B-Tausch | `MaterialTextureAssignment/TextureSwizzler.cs` | Nur Spezialfall für Fortnite-Specular; schreibt in einen `Swizzled`-Ordner |
| 1×1-Defaulttexturen | `MaterialTextureAssignment/DefaultTextureSetup.cs` | Erzeugt nur Platzhalter-PNGs; keine Formatkonvertierung |
| AssetRegistry injizieren | `AssetRegistry/AssetRegistryHelper.cs` | Fortnite-spezifisch, handgeschriebener Binärparser |
| Pak v3 packen | `u4Pak/u4Pak.cs` | Nur Pak-Version 3, synchron, kein Abbruch |
| UE-Python-Import starten | `UnrealEngine/UnrealProcessRunner.cs` | Fester Temp-Dateipfad, Argumente per String-Verkettung, kein Timeout |
| UE-Cook starten | `UnrealEngine/UnrealProcessRunner.cs` | Kein Fortschritt, kein Abbruch, keine Prozessbaumsteuerung |

### 3.2 Teilweise funktionsfähig oder stark bedingt

| Funktion | Bedingung | Risiko |
|---|---|---|
| Skin-Export | Fortnite-Build, modifiziertes UE-Projekt, exakte Ordnerstruktur, Blender + BetterFBX, gültige Templates | Viele harte Abhängigkeiten; kein generisches UE-Projekt |
| Emote-Export | Fortnite-Build, Fortnite-Skelett, FModel-JSONs, Sounddateien | Fortnite-spezifische Animations- und Soundlogik |
| Texturzuordnung | Dateinamen mit `_D`, `_M`, `_N`, `_S`, Fortnite-Präfixe wie `T_`, `F_Med_`, `M_Med_` | Reine Heuristik; bei abweichenden Namen falsch |
| Preview | Blender-Render mit Fortnite-Skelett und Kamera-Setup | Kein interaktives Drehen/Zoomen, keine Echtzeit |
| Versions-Fixes | Byte-Muster in `.uasset`/`.uexp` | Sehr fragil; bricht bei anderen Cook-Versionen |
| AssetRegistry | Fortnite-Template und genaue Asset-Pfade | Kein allgemeiner UE-Weg; für eigene Projekte unnötig |
| Pak-Erzeugung | Pak v3, Fortnite-Paks-Ordner | Für Fortnite-Client gedacht; im Brief ausgeschlossen |

### 3.3 Veraltet oder technisch fragil

1. **Byte-Patching von `.uasset`/`.uexp`**  
   `UnrealEngine/UeVersion.cs` sucht Byte-Muster und verschiebt Offsets, um Cook-Versionen anzugleichen. Das ist kein dokumentierter UE-Importweg. Es ist schwer testbar und bricht bei abweichenden Assets.

2. **Feste Import-Indizes in Fortnite-Templates**  
   `SkinAssetCreator` und `EmoteAssetCreator` greifen auf Positionen wie `Imports[2]`, `Imports[9]` oder `DiffusePathIndex = 4` zu. Jede Template-Änderung kann die Bedeutung verschieben.

3. **Handgeschriebener AssetRegistry-Binärparser**  
   `AssetRegistryHelper` parst und schreibt ein internes Format mit festen Offsets und einer eigenen String-Tabelle. Das ist kein stabiler, dokumentierter UE-Weg.

4. **PSK/PSA-Leser ohne Robustheit**  
   `PskReader` und `PsaReader` prüfen weder Chunk-Grenzen noch beschädigte Dateien. Für ONYX STUDIO sind eigene, getestete Parser oder etablierte Bibliotheken nötig.

5. **WAV-Längenberechnung mit festen Offsets**  
   `EmoteFolderScanner.GetSoundWavLength` liest feste Positionen im WAV-Header. WAV-Dateien mit zusätzlichen Chunks oder extensible Headern werden falsch behandelt.

6. **WinUI-3-Oberfläche ohne Designsystem**  
   `App.xaml` setzt nur `XamlControlsResources`. Es gibt kein `RequestedTheme="Dark"`, keine Farb-Tokens, keine Typografie-Skala und keine konsistente Abstandslogik. Einige Texte sind hart auf `LightGray`, `White`, `Gold` oder `SkyBlue` gesetzt. Bei hellem Systemtheme ist der Kontrast nicht gesichert.

7. **Monolithische Code-Behind-Dateien**  
   Die Skin-Seite enthält Ordnerprüfung, Materialzuordnung, Preview, UE-Import, Cook-Validierung, Asset-Erzeugung, AssetRegistry und Pak-Erzeugung in einer Datei. Das ist nicht unabhängig testbar.

8. **Kein Testprojekt für UFMT**  
   Im UFMT-Teil gibt es keine Unit-, Integrations- oder UI-Tests. UAssetAPI hat eigene MSTest-Tests, aber die UFMT-Pipeline wird davon nicht abgedeckt.

### 3.4 Fehlende Funktionen für ONYX STUDIO

| Onyx-Modul | Fehlende Kernfunktionen |
|---|---|
| Dashboard | Projektübersicht, letzte Assets, Job-Status, Schnellaktionen, Systemstatus |
| Asset Browser | Index, Ordnerbaum, Thumbnails, Suche, Filter, Sortierung, Metadaten, Favoriten, Mehrfachauswahl, Drag-and-drop, Importstatus |
| Mesh Studio | Echtzeit-3D-Viewport, Rotation/Zoom, Wireframe, Vertex-/Polygonzahlen, Bounding Box, Normalenprüfung, UV-Informationen, Skalierung, Rotation, Export, Batch |
| Texture Studio | Vorschau, Auflösung, Kanalinformationen, Formatkonvertierung, Größenoptimierung, Alpha-Erhalt, Batch, Mesh-Zuordnung |
| Material Studio | Materialbibliothek, Textur-Slots, PBR-Parameter, Emissive, Roughness, Metallic, Normal, Transparenz, Vorschau, dokumentierter UE-Export |
| Animation Studio | Animationsvorschau, Timeline, Dauer, Frames, Skelettinformationen, Export, Batch, Formatprüfung |
| Project Manager | Projekte erstellen/öffnen, Pfade, UE-Version, Asset-Verzeichnisse, Exportpfade, Status, Fehler, UEFN-Abgrenzung |
| Export Center | Mehrfachauswahl, FBX-/Textur-/Material-/Metadaten-Export, Ordnerstruktur, Profile, Batch, Fehlerprotokoll |
| Settings | Validierung, Pfaderkennung, Theme, Abhängigkeitsprüfung, Profile |
| Logs & Diagnostics | Datei-Logging, Rotation, Filter, Job-IDs, Exportberichte, Diagnose |

### 3.5 Konkrete Mängel im Detail

**Build und Plattform**

- `dotnet build UFMT.sln -c Release` scheitert mit `NETSDK1032`: `RuntimeIdentifier 'win-x64'` und `PlatformTarget 'arm64'` sind nicht kompatibel.
- Ursache: Die Solution enthält ARM64-Konfigurationen, und der Standardaufruf wählt eine ARM64-Plattform, während die RuntimeIdentifier auf `win-x64` stehen.
- Ein x64-Build funktioniert: `dotnet build UFMT/UFMT.csproj -c Release -p:Platform=x64` → 0 Fehler, 5.690 Warnungen, 25,06 Sekunden.
- Die Warnungen sind überwiegend XML-Dokumentationswarnungen in UAssetAPI und Assembly-Unification-Warnungen. Sie sind kein funktionaler Fehler, aber ein Qualitätsproblem.

**.NET-Version**

- Das Projekt zielt auf `net8.0-windows10.0.19041.0`.
- .NET 8 ist seit November 2026 außerhalb des Supports. Für ein neues Produkt im Dezember 2026 ist .NET 10 LTS die richtige Wahl.
- Der vorhandene Rechner hat .NET SDK 10.0.401 sowie Laufzeiten für .NET 8 und .NET 10. Der Build mit SDK 10 gegen `net8.0` funktioniert, ist aber keine tragfähige Release-Basis.

**Logging und Fehlerbehandlung**

- `Core/Log.cs` schreibt nur in die Konsole.
- `MainWindow` ruft `AllocConsole()` auf und öffnet damit ein separates Debug-Konsolenfenster. Das ist keine professionelle Logs-&-Diagnostics-Seite.
- `App.xaml.cs` schreibt bei unbehandelten Ausnahmen nach `%LocalAppData%\UFMT\crash_log.txt`. Es gibt keine Rotation, keine Struktur, keine Job-ID und keine Anzeige in der App.
- Viele `catch`-Blöcke loggen nur `ex.Message` und verlieren den Stacktrace.
- Es gibt `async void`-Eventhandler ohne umfassende Fehlergrenze.
- `UnrealProcessRunner` schreibt immer nach `%TEMP%\ue_import_data.json`. Zwei parallele Importe überschreiben sich.
- `UnrealProcessRunner` baut Argumente per String-Interpolation. Pfade mit Anführungszeichen oder Sonderzeichen können den Aufruf brechen. Für ONYX STUDIO ist `ProcessStartInfo.ArgumentList` Pflicht.

**Performance**

- `U4Pak.Pack` läuft synchron und schreibt Fortschritt auf die Konsole.
- `BlenderPreviewRenderer` startet Blender und wartet ohne Timeout; hängt Blender, hängt der Job.
- Es gibt keine Job-Queue und keine Abbruch-Tokens für Export-/Konvertierungsjobs. Vorhanden sind nur Debounce-Tokens für Pfadeingaben. Fortschrittsanzeige, Thumbnail-Cache und Virtualisierung für große Asset-Listen fehlen.
- Große Ordner werden vollständig synchron durchsucht.
- `AssetRegistryHelper` und die Template-Bearbeitung laden ganze Dateien in den Speicher; bei großen Sammlungen ist das nicht skalierbar.

**UI/UX**

- Kein durchgängiges Dark-Theme.
- Nur zwei Fachseiten; keine Dashboard- oder Modulstruktur.
- Keine Statusleiste, keine Job-Anzeige, keine Toasts, keine Fehlerdialoge.
- Die Skin-Seite ist ein langer `ScrollViewer` mit `StackPanel`; keine Inspector-Spalte, keine Werkzeugleiste, kein Viewport.
- Die Vorschau ist ein von Blender gerendertes Bild, kein interaktives 3D-Fenster.
- Die Navigation hat keine Icons für die zehn Onyx-Module und keine Tastaturkürzel.

**Projektverwaltung**

- Es gibt nur ein einziges UE-Projekt in den Einstellungen.
- Es gibt keine Prüfung, ob das `.uproject` zur gewählten Engine-Version passt.
- Es gibt keine Erkennung installierter UE-Versionen.
- Es gibt keine UEFN-Abgrenzung.
- Es gibt keine Projektanlage, keine Asset-Verzeichnisverwaltung und keine Exportpfad-Konfiguration pro Projekt.

**UE-4.23-Unterstützung**

- Die Versionsliste enthält `UE_4.22`, `UE_4.25`, `UE_4.26` und mehrere `FnGameProj`-Varianten.
- Ein normaler Eintrag `UE_4.23` fehlt.
- Die 4.23-Einträge heißen `UE_4.23_FnGameProj8.51`, `UE_4.23_FnGameProj9.10` und `UE_4.23_FnGameProj9.41`. Das sind modifizierte Fortnite-Engine-Builds, keine Standard-UE-4.23.
- Die Python-Skripte laden Fortnite-Klassen und -Pfade, zum Beispiel `/Game/CID_Template`, `/Game/Base/Head/Skeleton/Base_Head_Skeleton` und `/Game/Characters/Player/Male/Male_Avg_Base/Fortnite_M_Avg_Player_Skeleton`.
- `UnrealDependencySetup` kopiert Fortnite-Templates in das Projekt. Das ist für eigene UE-4.23-Projekte weder nötig noch zulässig.

---

## 4. Lizenz- und Rechtsprüfung

### 4.1 Lizenzmatrix

| Komponente | Lizenz | Wiederverwendung für ONYX STUDIO | Bedingungen |
|---|---|---|---|
| UFMT (Originalcode) | MIT, Copyright 2026 notzyron | Teilweise möglich | MIT-Hinweis mitführen; keine Rechte an Epic-Assets oder unlizenzierten Drittteilen |
| UAssetAPI | MIT, Copyright 2020–2026 atenfyr | Ja | LICENSE und NOTICE mitführen; Apache-2.0-Anteile beachten |
| UAssetAPI-TestAssets | Keine eigene Lizenz, überwiegend Fremdspiel-Assets | Nein | Nicht ausliefern; durch eigene Testassets ersetzen |
| UAssetAPI `AC7Decrypt`/`AC7Key.bin` | Spielspezifischer Decrypt-Helfer | Nein | Für ONYX STUDIO nicht erforderlich; nicht übernehmen |
| QueenIO | MIT | Ja, aber nicht nötig | Attribution; Code stammt aus einem anderen Spielkontext |
| AssetRegistryTool | Keine Lizenz hinterlegt | Nein | Ohne ausdrückliche Erlaubnis nicht verwenden |
| JsonAsAsset | MIT | Fachlich nein | Unterstützt UE 4.26/4.27/5.x, nicht 4.23; nicht nötig |
| panzi/u4pak | MIT | Rechtlich ja, fachlich nein | Attribution; Pak-Erzeugung für Fortnite ist ausgeschlossen |
| BetterFBX | Kommerzielle Komponente: GPL-Python + kostenpflichtige C++-Komponente | Nein, nicht bündeln | Nutzer müsste Lizenz erwerben; keine harte Abhängigkeit |
| io_scene_psk_psa | GPL-3.0-or-later | Nein, nicht bündeln | Bei Weitergabe GPL-Pflichten; PSK/PSA ist für ONYX STUDIO nicht erforderlich |
| Blender | GPL-3.0 | Nur als externes Werkzeug | Nicht einbetten, nicht mitliefern; Nutzer installiert Blender |
| Unreal Engine 4.23 | Epic-EULA | Nur als externes Ziel | Nicht mitliefern; Nutzer installiert UE |
| Burbank-Fonts | House Industries, kostenpflichtige Lizenz | Nein | Nicht nachweislich frei weiterverteilbar; durch OFL- oder Systemfont ersetzen |
| Fortnite-Templates und -Assets | Epic Games, urheberrechtlich geschützt | Nein | Nicht ausliefern, nicht als Testdaten verwenden |
| Windows App SDK / WinUI 3 | Microsoft-Lizenz | Ja | Lizenzbedingungen einhalten |
| .NET | MIT | Ja | – |

**Direkte und transitive Abhängigkeiten von UFMT:**

| Abhängigkeit | Version | Lizenz | Status für ONYX STUDIO |
|---|---|---|---|
| Microsoft.WindowsAppSDK | 2.0.1 | Microsoft Software License Terms | Ja, Bedingungen einhalten |
| Microsoft.Windows.SDK.BuildTools | 10.0.28000.1839 | Microsoft | Nur Build-Werkzeug; nicht mitliefern |
| Newtonsoft.Json | 13.0.3 | MIT | Ja, Copyright/NOTICE mitführen |
| System.Drawing.Common | 10.0.7 | MIT | Nur für das alte Icon; im Neubau durch WinUI-Ressourcen ersetzen |
| ZstdSharp.Port | 0.8.1 | MIT | Transitiv über UAssetAPI; NOTICE mitführen |
| PostSharp.Patterns.Diagnostics | 2026.0.7 | Kommerziell | Nur `DebugTracing`; nicht in Release übernehmen |
| repak | UAssetAPI-Build | MIT | In UAssetAPI-NOTICE; für ONYX STUDIO nicht nötig |
| dotmore | UAssetAPI-Build | MIT | In UAssetAPI-NOTICE; nicht direkt verwendet |
| ZstdNet | UAssetAPI-Build | BSD | In UAssetAPI-NOTICE; nicht direkt verwendet |
| zstd | UAssetAPI-Build | BSD | In UAssetAPI-NOTICE; nicht direkt verwendet |
| CUE4Parse | UAssetAPI-NOTICE | Apache-2.0 | Adaptierter Code; NOTICE mitführen, wenn UAssetAPI verwendet wird |
| UEAssetToolkitGenerator | UAssetAPI-NOTICE | Apache-2.0 | Adaptierter Code; NOTICE mitführen, wenn UAssetAPI verwendet wird |
| Microsoft.Web.WebView2 | neu in ONYX STUDIO | Microsoft | WebView2-Runtime prüfen; auf Windows 10 Evergreen installieren |
| CommunityToolkit.Mvvm | neu in ONYX STUDIO | MIT | Ja |
| Microsoft.Extensions.Hosting | neu in ONYX STUDIO | MIT | Ja |
| Serilog | neu in ONYX STUDIO | Apache-2.0 | Ja, NOTICE beachten |
| Microsoft.Data.Sqlite | neu in ONYX STUDIO | MIT | Ja |
| Silk.NET.Assimp | neu in ONYX STUDIO | MIT; Assimp BSD-3 | Ja, beide Lizenzen mitführen |
| Magick.NET-Q8-AnyCPU | neu in ONYX STUDIO | Apache-2.0 | Ja, NOTICE beachten |
| Three.js | neu in ONYX STUDIO | MIT | Ja, lokal bündeln |
| xUnit | neu in ONYX STUDIO | Apache-2.0 | Nur Tests |

### 4.2 Kritische Lizenzbefunde

**Befund 1: Die MIT-Lizenz von UFMT ist keine Freigabe für das gesamte Repository.**

Die Root-`LICENSE` ist eine MIT-Lizenz. Sie kann nur Rechte an Code übertragen, die der Lizenzgeber selbst besitzt. Sie erfasst nicht:

- Epic-/Fortnite-Assets,
- die Burbank-Fonts,
- die Fortnite-Templates in `CookedUeAssets` und `RawUeAssets`,
- die Fortnite-Lobbyanimationen,
- das Fortnite-Skelett in `proper_fn_skeleton.blend`,
- Code aus Quellen ohne Lizenz.

Die Dateien liegen im Repository, aber das macht sie nicht MIT-lizenziert.

**Befund 2: `AssetRegistryHelper.cs` ist als Ganzes nicht sauber wiederverwendbar.**

Der Dateikopf nennt QueenIO (MIT). Ein späterer Kommentar sagt:

> „Based on AssetRegistryInjector by Code-Vein-Tool-Hub, but with modifications to make it work“  
> `https://github.com/Code-Vein-Tool-Hub/AssetRegistryTool`

Für `AssetRegistryTool` ist laut GitHub-API keine Lizenz hinterlegt (`license: null`). Ohne ausdrückliche Erlaubnis darf dieser Code nicht weiterverwendet werden. ONYX STUDIO braucht diese Funktion für eigene UE-Projekte nicht, weil der Unreal-Editor die AssetRegistry selbst erzeugt. Der einfachste und sicherste Weg ist: **nicht übernehmen**.

**Befund 3: Die mitgelieferten Fortnite-Assets sind ein Ausschlusskriterium.**

`UFMT/Assets` ist 116 MB groß. Enthalten sind unter anderem:

- Fortnite-Rarity-/Series-Icons und Locker-Grafiken,
- die Fonts `burbankbigcondensed_black.otf` und `BurbankBigRegular-Black.otf`,
- Lobby-PSAs,
- `proper_fn_skeleton.blend`,
- vorgebaute `PhysicsImporter`-ZIPs,
- UI-Grafiken.

`UFMT/CookedUeAssets` und `UFMT/RawUeAssets` enthalten zusätzlich 333 Dateien mit Fortnite-`.uasset`-/`.uexp`-Templates und AssetRegistry-Binaries.

Diese Inhalte dürfen nicht in ONYX STUDIO wandern. Sie sind keine Beispiele für „eigene oder lizenzierte Inhalte“. Sie sind Epic-Inhalte.

**Befund 4: UAssetAPI ist nutzbar, aber nicht als Komplettpaket.**

UAssetAPI selbst ist MIT-lizenziert. Die Bibliothek enthält jedoch:

- `UAssetAPI.Tests/TestAssets` mit 51 MB und 176 `.uasset`/`.umap`-Dateien, überwiegend aus Fremdspielen,
- `Resources/AC7Key.bin` und `AC7Decrypt.cs` für einen spielspezifischen Decrypt-Fall,
- Pak- und native Repak-Bindings, die für ONYX STUDIO nicht gebraucht werden.

Für ONYX STUDIO gilt:

- UAssetAPI als NuGet-Paket referenzieren, nicht den gesamten Quellbaum forken.
- `LICENSE` und `NOTICE.md` mitführen.
- TestAssets, AC7-Material und nicht benötigte Pak-Bindings nicht ausliefern.
- Zunächst nur lesend für eigene `.uasset`-Metadaten verwenden.
- Kein Schreiben von `.uasset`-Dateien in v1.0, solange keine eigene 4.23-Testreihe existiert.

**Befund 5: Der UFMT-Workflow verletzt den Scope des Briefs.**

Die README beschreibt ausdrücklich:

- Fortnite-Assets in ältere Fortnite-Builds importieren,
- `.pak` erzeugen,
- `.pak` in den `Paks`-Ordner eines Fortnite-Builds kopieren,
- eine `.sig`-Datei kopieren und umbenennen,
- das Spiel starten.

Das ist eine Veränderung eines geschützten Fortnite-Clients. Der Brief verbietet genau das:

> „Keine Eingriffe in geschützte Fortnite-Clients, keine Umgehung von Verschlüsselung oder Anti-Cheat und keine unautorisierte Extraktion oder Wiederverwendung von Fortnite-Inhalten.“

ONYX STUDIO darf diese Pipeline daher weder übernehmen noch nachbauen. Das ist keine technische Einschränkung, sondern eine Produktgrenze.

**Befund 6: UFMT hat keine NOTICE-Datei für die adaptierten MIT-Komponenten.**

Die README nennt QueenIO, AssetRegistryTool, JsonAsAsset und u4pak. Das ist eine Danksagung, kein Lizenztext. Bei einer Wiederverwendung müssten die MIT-Texte und Copyright-Hinweise mitgeliefert werden. Für ONYX STUDIO werden diese Komponenten nicht übernommen. UAssetAPI bringt `LICENSE` und `NOTICE.md` mit; diese werden übernommen.

### 4.3 Was rechtmäßig wiederverwendet werden kann

**Ja, mit Bedingungen:**

1. **UAssetAPI (MIT)**  
   Als allgemeine Bibliothek für eigene UE-Assets. Lizenz und NOTICE mitführen. Nur die allgemeinen Asset-Klassen verwenden, keine spielspezifischen Keys oder TestAssets.

2. **Allgemeine Ideen und Schnittstellenmuster**  
   Zum Beispiel: Blender als separater Prozess starten, FBX erzeugen, UE per Python importieren. Diese Muster sind keine geschützte Codeübernahme. Der Code für ONYX STUDIO wird neu geschrieben.

3. **Der u4pak-Port (MIT)**  
   Rechtlich wiederverwendbar, aber fachlich nicht nötig. Für eigene UE-Projekte ist `UnrealPak` der richtige Weg. Für Fortnite-Pak-Injection ist er ausgeschlossen.

4. **QueenIO-Anteile (MIT)**  
   Rechtlich möglich, aber nur relevant für die AssetRegistry-Injection, die ONYX STUDIO nicht braucht. Nicht übernehmen.

**Nein:**

- Fortnite-Templates, Icons, Fonts, Lobbyanimationen, Skelett,
- `AssetRegistryHelper.cs` als Ganzes,
- BetterFBX als gebündelte Komponente,
- PSK/PSA-Add-on als gebündelte Komponente,
- UAssetAPI-TestAssets und AC7-Material,
- die Fortnite-spezifischen Python-Importskripte,
- die Fortnite-spezifischen `UeVersion`-/`FnVersion`-Tabellen,
- die UFMT-UI als Grundlage.

---

## 5. Technische Kompatibilität

### 5.1 Windows 11, .NET und WinUI 3

| Punkt | Befund |
|---|---|
| Windows 10/11 | Build getestet auf Windows 11 (10.0.26200); Windows 10 1809+ ist Ziel, aber nicht getestet |
| Ziel-Framework | `net8.0-windows10.0.19041.0`; Mindestversion Windows 10 1809 |
| UI-Framework | WinUI 3 / Windows App SDK 2.0.1 |
| Architektur | x64-Build erfolgreich; ARM64-Konfiguration im Solution-Standard fehlerhaft |
| Deployment | unpackaged, self-contained, Single-File; Release-EXE laut GitHub 359 MB |
| .NET-Support | .NET 8 ist seit November 2026 EOL; für ONYX STUDIO .NET 10 LTS verwenden |
| DPI | `PerMonitorV2` im Manifest vorhanden |
| Long Paths | nicht im Manifest aktiviert; für tiefe Exportpfade ergänzen |

**Fazit:** Windows 10 und Windows 11 sind technisch kein Hindernis. Der vorhandene Code baut unter Windows 11. Für ein neues Produkt ist .NET 8 jedoch keine zukunftsfähige Basis. Die Plattformkonfiguration muss im neuen Projekt von Anfang an sauber sein: eine Solution, eine primäre Plattform (x64), klare Publish-Profile. Auf Windows 10 muss die WebView2-Evergreen-Runtime vorhanden sein oder mitinstalliert werden.

### 5.2 Unreal Engine 4.23

**Was belegt ist:**

- UE 4.23 ist eine reale UE4-Version mit Python-Editor-Scripting.
- Die UE-4.23-Release-Notes nennen „Python Import/Export FBX“ als neue Funktion.
- UAssetAPI unterstützt UE 4.23 auf Dateiebene und hat 4.23-Testfälle.
- UE 4.23 importiert FBX, OBJ (statisch), PNG, TGA, JPG und WAV über den Editor.

**Was UFMT nicht leistet:**

- UFMT hat keinen Eintrag für ein normales UE-4.23-Projekt.
- Die 4.23-Pfade sind auf modifizierte `FnGameProj`-Builds und Fortnite-Klassen zugeschnitten.
- Die Python-Skripte importieren Fortnite-Skelette und Fortnite-Templates.
- Die Exportlogik erzeugt Fortnite-Cosmetics und eine Fortnite-`AssetRegistry.bin`, keine generischen UE-Assets.
- Die Byte-Patches in `UeVersion.cs` sind an konkrete Cook-Versionen gebunden.

**Was für ONYX STUDIO neu bewiesen werden muss:**

1. Ein FBX aus Blender lässt sich mit UE 4.23 über `AssetImportTask` und `FbxImportUI` importieren.
2. Die Eigenschaftsnamen und Enums (`FBXImportType`, `FbxSkeletalMeshImportData`, `FbxAnimSequenceImportData`) sind in 4.23 vorhanden und verhalten sich wie erwartet.
3. Statische Meshes, skeletal Meshes und Animationen erhalten die richtige Skalierung, Achse und Knochenzuordnung.
4. Texturen erhalten die richtigen Einstellungen (`TC_Default`, `TC_Normalmap`, `TC_Masks`, sRGB).
5. Der Import läuft ohne Fortnite-Klassen und ohne Epic-Templates.

**Wichtig:** Es gibt in dieser Umgebung keine UE-4.23-Installation. Diese Punkte sind in Phase 2 mit einem echten 4.23-Projekt zu testen. Bis dahin darf ONYX STUDIO keine „getestete UE-4.23-Integration“ behaupten.

**glTF/GLB:** Eine stabile, dokumentierte native glTF-Pipeline für UE 4.23 ist nicht belegt. ONYX STUDIO sollte glTF/GLB als **Eingabeformate** unterstützen, sie aber für den UE-Export nach FBX konvertieren. FBX ist der sichere, dokumentierte UE-4.23-Weg.

### 5.3 Blender und Dateiformate

| Format | Import in ONYX STUDIO | Export nach UE 4.23 | Bemerkung |
|---|---|---|---|
| FBX | ja, über Assimp/Three.js | ja, über Blender | Hauptformat für Meshes und Animationen |
| OBJ | ja | ja, statisch | Kein Skelett, keine Animation |
| glTF | ja | nein, nach FBX konvertieren | Für Vorschau und Archiv |
| GLB | ja | nein, nach FBX konvertieren | Für Vorschau und Archiv |
| PNG | ja | ja | Transparenz erhalten |
| TGA | ja | ja | 32-Bit-Alpha unterstützen |
| JPG | ja | ja | Kein Alpha |
| WAV | ja | ja | PCM, Kanäle und Samplerate prüfen |
| PSK/PSA | optional | nur über Blender-Add-on | Nicht Kern von ONYX STUDIO, GPL-/Add-on-Abhängigkeit |
| DDS | optional lesen | ja, wenn UE-kompatibel | Kanal-/Kompressionsprüfung nötig |

**Blender-Strategie:**

- Blender ist ein externes Werkzeug, kein Bestandteil der App.
- Keine Bündelung von Blender oder GPL-Add-ons.
- Keine harte Abhängigkeit von BetterFBX. Blender 4.2 LTS+ und 5.x mit dem integrierten FBX-Exporter testen.
- Der Nutzer kann BetterFBX optional selbst installieren; ONYX STUDIO erkennt es, verlangt es aber nicht.
- PSK/PSA nur als optionales Zusatzformat, nicht als Pflichtpfad.

**Skalierung und Achsen:** Blender, FBX und UE verwenden unterschiedliche Einheiten und Achsen. UFMT löst das mit `my_scale=0.01` im BetterFBX-Export. Für ONYX STUDIO muss die Skalierung pro Exportprofil getestet werden: 1 Blender-Meter = 100 UE-Zentimeter. Ein falscher Faktor ist ein häufiger Fehler und muss in der Vorschau und im Exportbericht geprüft werden.

### 5.4 UAssetAPI

| Punkt | Befund |
|---|---|
| Version | 1.1.1 |
| Lizenz | MIT, mit NOTICE für Apache-2.0-Anteile |
| Unterstützte Engine-Versionen | ca. 4.13 bis 5.7 |
| UE 4.23 | eigener Testfall im UAssetAPI-Testsatz |
| Schreiben | möglich, aber nicht für ONYX STUDIO v1.0 nötig |
| Risiko | niedrig, wenn nur lesend und mit eigenen Assets verwendet |

**Empfehlung:** UAssetAPI optional und schreibgeschützt einsetzen, um eigene `.uasset`-Dateien im Asset Browser zu inspizieren. Keine `.uasset`-Erzeugung und keine Binary-Injection in v1.0. Der Export erfolgt über FBX/Texturen/JSON und den UE-Editor.

### 5.5 Weitere technische Hindernisse

1. **Kein Echtzeit-Viewport in UFMT.** Die Vorschau ist ein Blender-Render. ONYX STUDIO braucht einen eigenen Viewport.
2. **Skinned Meshes und Animationen.** FBX-Skelette, Bone-Mapping, Root Motion und Retargeting sind komplexer als statische Meshes. Der Prototyp muss skeletal Meshes und eine einfache Animation enthalten.
3. **Materialexport.** UE-Materialgraphen lassen sich nicht zuverlässig als JSON serialisieren. Der sichere Weg ist ein dokumentiertes Material-JSON plus ein getesteter UE-4.23-Importskript für Material-Instanzen. Kein Versprechen eines vollautomatischen Materialgraph-Baus.
4. **Projekterstellung.** Ein `.uproject` allein ist noch kein vollständiges UE-Projekt. ONYX STUDIO kann eine Projektbeschreibung und Ordnerstruktur anlegen; die vollständige Generierung muss gegen UE 4.23 getestet werden. Bis dahin ist „Projekt registrieren/öffnen“ der sichere Weg.
5. **Lange Pfade, Unicode, Dateisperren.** Windows-Explorer, Antivirus und UE halten Dateien teilweise offen. Exporte brauchen Retry, klare Fehlermeldungen und einen Staging-Ordner.
6. **Kindprozesse.** Blender und UE müssen mit `ArgumentList`, Timeout, Log-Capture und `Kill(entireProcessTree: true)` gesteuert werden. UFMT macht das nicht.

---

## 6. Abgleich mit dem ONYX-STUDIO-Brief

### 6.1 Modulstatus

| Modul | UFMT-Basis | Bewertung |
|---|---|---|
| Dashboard | keine | 0 % |
| Asset Browser | keine | 0 % |
| Mesh Studio | nur PSK→FBX und Blender-Preview | ca. 10 % |
| Texture Studio | nur PNG-Kopieren und Fortnite-Zuordnung | ca. 5 % |
| Material Studio | nur Fortnite-Materialinstanzen aus Templates | ca. 15 %, nicht wiederverwendbar |
| Animation Studio | nur PSA-Länge und Blender-Konvertierung | ca. 10 % |
| Project Manager | nur Pfadfelder in Settings | ca. 10 % |
| Export Center | nur feste Fortnite-Pak-Pipeline | ca. 15 %, nicht wiederverwendbar |
| Settings | Pfadfelder, keine Validierung | ca. 40 % |
| Logs & Diagnostics | Konsole und Crash-Datei | ca. 10 % |

**Gesamtbild:** Es gibt keine Seite, die die Onyx-Anforderungen erfüllt. Die Prozentwerte sind grobe Anteile an Ideen oder Einzelroutinen, kein wiederverwendbarer Produktumfang.

### 6.2 Anforderungsabgleich

| Anforderung | Erfüllt durch UFMT? | Kommentar |
|---|---|---|
| Dark UI, professionelle Optik | nein | Kein Theme, keine Design-Tokens, nur zwei Fachseiten |
| Zehn Hauptseiten | nein | Nur Skins, Emotes, Settings |
| Asset-Thumbnails, Suche, Filter | nein | Kein Asset Browser |
| Mesh-Vorschau, Wireframe, BBox, Normalen, UV | nein | Nur Blender-PNG |
| Texturkonvertierung, Kanäle, Batch | nein | Nur R/B-Swizzle und 1×1-Defaults; keine Formatkonvertierung, Auflösungsoptimierung oder Batch-Verarbeitung |
| Materialparameter, Emissive, Roughness, Metallic | nein | Nur Fortnite-Texturslots und Skin-Boost-Farbe |
| Animations-Timeline, Frames, Skelett | nein | Nur PSA-Länge |
| Projektverwaltung, UE-Versionen, UEFN-Abgrenzung | nein | Nur ein Pfadfeld |
| Batch-Export, Profile, Berichte, Ordnerstruktur | nein | Feste Fortnite-Pipeline |
| Hintergrundjobs, Abbruch, Fortschritt | teilweise | Async/await vorhanden, aber keine Queue/Abbruch |
| Fehlerbehandlung, Logs | teilweise | Konsole, Crash-Datei; keine strukturierten Logs |
| Tests | nein | Keine UFMT-Tests |
| Dokumentation | teilweise | README für Fortnite-Workflow, keine Onyx-Dokumentation |

### 6.3 Was UFMT als Anschauungsmaterial liefert

UFMT zeigt, wie man:

- Blender als separaten Prozess startet,
- UE per Python-Commandlet anspricht,
- FBX/Texturen in ein UE-Projekt importiert,
- eine Vorschau als Bild erzeugt,
- Einstellungen in JSON speichert,
- eine einfache WinUI-3-Navigation baut.

Diese Muster sind nützlich, aber sie sind kein Produktcode für ONYX STUDIO. Sie werden neu und sauber implementiert.

---

## 7. Empfohlene Architektur

### 7.1 Grundentscheidung

**Empfehlung:** Neubau als modulare .NET-10-LTS-Anwendung mit WinUI 3, WebView2/Three.js-Viewport und klaren Adaptern für Blender und UE 4.23.

Warum WinUI 3 und nicht Avalonia?

- Der vorhandene Code ist bereits C#/WinUI 3; das Team kennt die Plattform.
- Windows 10 und Windows 11 sind das Ziel; Windows 11 ist die primäre Testplattform. Native Dateidialoge, Drag-and-drop und DPI-Verhalten sind wichtig. Auf Windows 10 wird die WebView2-Evergreen-Runtime geprüft.
- Ein professionelles Dark-UI ist mit WinUI 3 und einem eigenen Designsystem gut erreichbar.
- Der 3D-Viewport wird über WebView2/Three.js entkoppelt. Damit ist die UI nicht von einer Direct3D-Interop-Lösung abhängig.

**Fallback:** Wenn WebView2 bei großen Meshes oder im Offline-Betrieb nicht überzeugt, wird der Viewport in Phase 2 auf Avalonia + OpenGL oder WinUI 3 + Direct3D/SwapChainPanel umgestellt. Die Domänenschicht bleibt davon unberührt.

### 7.2 Technologieauswahl

| Aufgabe | Empfehlung | Lizenz | Begründung |
|---|---|---|---|
| Runtime | .NET 10 LTS | MIT | Support bis 2028, aktueller Stand |
| UI | WinUI 3 / Windows App SDK | Microsoft | Native Windows-App, Dark Theme, DPI |
| MVVM | CommunityToolkit.Mvvm | MIT | Schlank, testbar, keine Magie |
| DI/Host | Microsoft.Extensions.Hosting | MIT | Job-Queue, Logging, Konfiguration |
| Logging | Serilog + File Sink | Apache-2.0 | Strukturierte Logs, Rotation, Filter |
| Asset-Index | SQLite + Microsoft.Data.Sqlite | MIT | Große Sammlungen, Suche, Metadaten, FTS |
| Mesh-Import | Assimp über Silk.NET.Assimp | MIT/BSD-3 | FBX, OBJ, glTF, GLB; Metadaten und Validierung |
| 3D-Viewport | Three.js im WebView2 | MIT | FBX/OBJ/GLTF/GLB, Skelett, Animation, Wireframe, BBox |
| Texturen | Magick.NET-Q8-AnyCPU | Apache-2.0 | PNG/TGA/JPG/DDS, Alpha, Kanäle, Thumbnails |
| Materialien | Eigenes JSON-Schema `.onyxmat` | Eigen | Dokumentiert, versionierbar, UE-unabhängig |
| UAsset-Metadaten | UAssetAPI (nur lesen) | MIT | Eigene `.uasset`-Inspektion, optional |
| FBX-Export | Blender CLI (extern) | GPL-3.0 | Zuverlässiger FBX-Export ohne proprietäre SDK-Bindung |
| UE-Import | UE 4.23 Python (extern) | Epic-EULA | Dokumentierter Editor-Weg, keine Binary-Injection |
| Tests | xUnit | Apache-2.0 | Modultests, Golden Files, Integrationstests |

**Bildpipeline-Regel:** Magick.NET ist der einzige Eigentümer für Dekodieren, Konvertieren, Kanäle und Thumbnails. SkiaSharp wird nicht als zweite Pipeline eingeführt. Wenn eine gemessene UI-Anforderung es später verlangt, darf SkiaSharp nur die Anzeige von Thumbnails übernehmen; die Bildverarbeitung bleibt bei Magick.NET.

**Bewusst nicht:**

- keine Python-GUI,
- kein Electron,
- kein ImGui als Haupt-UI,
- kein ImageSharp (Lizenzmodell),
- kein BetterFBX als Pflicht,
- kein CUE4Parse/FModel,
- keine Fortnite-Pak- oder AES-Funktionen,
- keine `.uasset`-Injection in v1.0.

### 7.3 Projektstruktur

```text
OnyxStudio.slnx
src/
  OnyxStudio.App/                 WinUI 3 Shell, Views, ViewModels, Designsystem
  OnyxStudio.Core/                Domänenmodelle, Ergebnisse, Verträge
  OnyxStudio.Assets/              Asset-Index, Suche, Thumbnails, Metadaten
  OnyxStudio.Mesh/                Import, Analyse, Transformation, Batch
  OnyxStudio.Textures/            Dekodieren, Konvertieren, Kanäle, Optimieren
  OnyxStudio.Materials/           .onyxmat, Validierung, UE-Mapping
  OnyxStudio.Animations/          Clips, Timeline, Skelettinformationen
  OnyxStudio.Projects/            .uproject, UE-Versionen, Pfade, UEFN-Abgrenzung
  OnyxStudio.Export/              Profile, Ordnerstruktur, Manifest, Berichte
  OnyxStudio.Infrastructure/      Logging, Config, Jobs, Prozesse, Cache
  OnyxStudio.Viewport/            WebView2-Host und lokale Three.js-Assets
tests/
  OnyxStudio.Core.Tests/
  OnyxStudio.Assets.Tests/
  OnyxStudio.Mesh.Tests/
  OnyxStudio.Textures.Tests/
  OnyxStudio.Materials.Tests/
  OnyxStudio.Projects.Tests/
  OnyxStudio.Export.Tests/
assets/
  test/                         Eigene Testmodelle, Texturen, WAVs
docs/
  PHASE1_TECHNICAL_ASSESSMENT.md
  ARCHITECTURE.md
  UE423_IMPORT.md
```

**Regeln:**

- `OnyxStudio.Core` referenziert keine UI, keine WinUI-Typen und keine Prozess-APIs.
- Jedes Modul hat eine öffentliche Schnittstelle und eine interne Implementierung.
- Blender und UE sind Adapter hinter `IBlenderRunner` und `IUnrealImporter`.
- Die UI kennt nur ViewModels und Anwendungsdienste.
- Keine Datei über 400 Zeilen ohne triftigen Grund.
- Keine statischen Zustände für Einstellungen, Jobs oder Caches.

**Abhängigkeitsrichtung (verbindlich):**

| Projekt | Darf referenzieren | Darf nicht referenzieren |
|---|---|---|
| `OnyxStudio.App` | alle Fachmodule, `Infrastructure`, `Viewport` | nichts aus `Core`-Interna |
| `OnyxStudio.Assets`, `Mesh`, `Textures`, `Materials`, `Animations`, `Projects`, `Export` | `Core`, `Infrastructure.Contracts` | `App`, WinUI, konkrete Prozess-/Dateisystem-Adapter |
| `OnyxStudio.Infrastructure` | `Core` | `App`, ViewModels |
| `OnyxStudio.Viewport` | `Core`, `Infrastructure.Contracts` | `App`, Fachmodule |
| `OnyxStudio.Core` | nichts | alles andere |

Ein Architektur-Test prüft die Assembly-Referenzen. Damit kann `Core` nicht versehentlich WinUI, Blender oder UE-Typen aufnehmen.

### 7.4 Zentrale Schnittstellen

```csharp
public interface IAssetCatalog
{
    Task<AssetPage> QueryAsync(AssetQuery query, CancellationToken ct);
    Task<AssetMetadata> GetAsync(AssetId id, CancellationToken ct);
    Task ReindexAsync(IReadOnlyList<string> roots, IProgress<JobProgress> progress, CancellationToken ct);
}

public interface IMeshService
{
    Task<MeshInfo> InspectAsync(string path, CancellationToken ct);
    Task<MeshInfo> TransformAsync(string path, MeshTransform transform, CancellationToken ct);
    Task<ExportResult> ExportFbxAsync(MeshExportRequest request, CancellationToken ct);
}

public interface ITextureService
{
    Task<TextureInfo> InspectAsync(string path, CancellationToken ct);
    Task<TextureResult> ConvertAsync(TextureConvertRequest request, CancellationToken ct);
}

public interface IMaterialRepository
{
    Task<MaterialDocument> LoadAsync(string path, CancellationToken ct);
    Task SaveAsync(MaterialDocument material, CancellationToken ct);
    Task<MaterialValidation> ValidateAsync(MaterialDocument material, CancellationToken ct);
}

public interface IProjectService
{
    Task<ProjectInfo> OpenAsync(string uprojectPath, CancellationToken ct);
    Task<ProjectInfo> CreateAsync(ProjectCreateRequest request, CancellationToken ct);
    Task<ProjectHealth> CheckAsync(ProjectInfo project, CancellationToken ct);
}

public interface IExportEngine
{
    Task<ExportReport> ExportAsync(ExportRequest request, IProgress<JobProgress> progress, CancellationToken ct);
}

public interface IBlenderRunner
{
    Task<ProcessResult> RunAsync(BlenderRequest request, CancellationToken ct);
}

public interface IUnrealImporter
{
    Task<ImportReport> ImportAsync(UnrealImportRequest request, CancellationToken ct);
}
```

`Result<T>` oder `OperationResult` trägt Fehlercode, Benutzermeldung und technische Details. Erwartete Fehler werden nicht als Exception durch die UI geworfen.

### 7.5 Datenmodell

**Asset**

```text
Id, Path, FileName, Extension, Kind (Mesh/Texture/Material/Animation/Audio/Unknown)
SizeBytes, ModifiedUtc, ContentHash, Dimensions, TriangleCount, VertexCount
ImportStatus (Unknown/Ready/Missing/Invalid), Favorite, Tags, LastPreviewUtc
```

**Material `.onyxmat`**

```json
{
  "schemaVersion": 1,
  "name": "M_Example",
  "baseColor": { "texture": "T_Example_D.png", "color": [1, 1, 1, 1] },
  "normal": { "texture": "T_Example_N.png", "strength": 1.0 },
  "roughness": { "value": 0.5, "texture": null },
  "metallic": { "value": 0.0, "texture": null },
  "emissive": { "texture": null, "color": [0, 0, 0, 1], "strength": 0.0 },
  "opacity": { "value": 1.0, "texture": null, "mode": "Opaque" },
  "twoSided": false,
  "ue": { "parentMaterial": "/Game/Materials/M_Parent" }
}
```

**Export-Manifest**

```text
ExportId, CreatedUtc, ProfileName, ProjectPath, SourceAssets[], Outputs[]
Warnings[], Errors[], ToolVersions{ Blender, UE, OnyxStudio }, ContentHashes{}
```

### 7.6 Viewport

Der Viewport ist eine lokale WebView2-Seite mit gebündeltem Three.js. Kein CDN, keine Remote-Navigation, keine Telemetrie.

Funktionen:

- Orbit, Pan, Zoom,
- Grid und Achsen,
- Wireframe,
- Bounding Box,
- Normalen-Helfer,
- UV-Checker,
- Skelett-Helfer,
- Animation-Mixer mit Timeline,
- Kamera-Presets,
- Hintergrund und Lichtprofile.

Die C#-Seite übergibt nur lokale Dateipfade und Einstellungen. Die WebView2-Seite lädt die Datei über einen lokalen virtuellen Host. Bei WebView2-Fehler zeigt die App eine klare Meldung und eine statische Vorschau.

**Viewport-Vertrag (C# ↔ JavaScript):**

| Richtung | Nachricht | Inhalt |
|---|---|---|
| C# → JS | `loadAsset` | lokale URL, Asset-Art, optionale Kamera |
| C# → JS | `setWireframe` | boolean |
| C# → JS | `setBoundingBox` | boolean |
| C# → JS | `playClip` | Clip-Index, Zeit, Loop |
| C# → JS | `setCamera` | Preset oder Orbit-Parameter |
| C# → JS | `dispose` | Ressourcen freigeben |
| JS → C# | `ready` | Viewport initialisiert |
| JS → C# | `loaded` | Vertex-/Dreieckszahl, Bounding Box, Clip-Liste |
| JS → C# | `error` | Code, Benutzermeldung, technische Details |
| JS → C# | `selectionChanged` | optionales Unterobjekt |

Es werden nur lokale `https://onyxstudio.local/...`-URLs geladen. Navigation, Pop-ups, Downloads und Remote-Ressourcen sind blockiert. Die WebView2-Seite hat keinen Netzwerkzugriff.

### 7.7 Job- und Performance-Modell

- `Channel<JobRequest>` als Queue.
- Ein Worker für Blender/UE (maximale Parallelität 1), mehrere Worker für CPU-Jobs.
- Jeder Job hat `JobId`, `CancellationToken`, `IProgress<JobProgress>` und einen eigenen Temp-Ordner.
- Abbruch tötet den gesamten Kindprozessbaum und räumt den Temp-Ordner auf.
- Thumbnails werden in `%LocalAppData%\OnyxStudio\cache\thumbs` gespeichert.
- SQLite im WAL-Modus; Schreibzugriffe serialisiert.
- Asset-Listen sind virtualisiert; Metadaten werden seitenweise geladen.
- Große Dateien werden gestreamt, nicht vollständig in den Speicher geladen.
- Exporte laufen in einen Staging-Ordner und werden erst nach Erfolg atomar verschoben.
- Berichte werden auch bei Abbruch geschrieben.

### 7.8 Fehler- und Logging-Modell

- Serilog-Rolling-Datei: `%LocalAppData%\OnyxStudio\logs\onyxstudio-YYYYMMDD.log`, 14 Tage, 10 MB pro Datei.
- UI-Log-Ansicht mit Filter nach Level, Modul und JobId.
- Jeder Job hat eine CorrelationId; Blender-/UE-Ausgaben werden mit dieser ID geloggt.
- Benutzermeldungen sind kurz und konkret; technische Details stehen im Log und im Exportbericht.
- Keine `catch (Exception) { }`-Blöcke ohne Log und ohne Benutzermeldung.
- Kein `async void` außer UI-Eventhandlern mit vollständigem `try/catch`.

### 7.9 Sicherheit und Datenschutz

- Keine Netzwerkverbindung im Normalbetrieb.
- Keine Telemetrie, keine Cloud-Uploads.
- WebView2 nur mit lokalen Inhalten; Navigation und DevTools in Release deaktiviert.
- Kindprozesse mit `ArgumentList`, nicht mit verketteten Strings.
- Pfade validieren: keine `..`-Ausbrüche, keine reservierten Windows-Namen, keine ungültigen Zeichen.
- Exportziele prüfen: Schreibrechte, freier Speicher, gleiche Quelle/Ziel, Long-Path.
- Keine Admin-Rechte anfordern.
- Keine Fortnite-Client-Interaktion, keine Pak-/Sig-Manipulation, keine AES-Schlüssel.

---

## 8. Qualitäts-, Performance- und Testplan

### 8.1 Teststrategie

**Unit-Tests (schnell, kein UE/Blender):**

- Pfadnormalisierung und Dateinamen,
- Asset-Index und Suche,
- Material-JSON-Schema,
- Projektversion und UEFN-Erkennung,
- Export-Manifest und Ordnerstruktur,
- Textur-Metadaten und Alpha-Erhalt,
- Fehlercodes und Benutzermeldungen.

**Golden-File-Tests:**

- Exportbericht JSON,
- Manifest,
- konvertierte PNG/TGA-Hashes,
- Thumbnail-Größen.

**Integrationstests (optional, nur wenn Blender installiert):**

- OBJ → FBX,
- FBX → GLB für die Vorschau,
- Skalierung und Achsen,
- Animationsclip.

**Manuelle UE-4.23-Tests (Pflicht vor Release):**

- statisches Mesh importieren,
- skeletal Mesh importieren,
- Animation importieren,
- Texturen mit Alpha importieren,
- Material-Instanz erzeugen,
- Materialparameter setzen,
- Exportordner installieren,
- Fehler bei fehlendem Skelett und falscher Skalierung.

### 8.2 Fehlerfälle, die getestet werden müssen

- beschädigte FBX/OBJ/GLTF/GLB-Datei,
- fehlende Textur,
- falsche Skalierung,
- fehlerhafte Normalen,
- ungültiger Exportpfad,
- keine Schreibrechte,
- abgebrochene Konvertierung,
- großer Mesh (mindestens 1 Mio. Dreiecke),
- große Textur (8K),
- doppelte Asset-Namen,
- Unicode-Pfade,
- Pfad über 260 Zeichen,
- Blender fehlt,
- UE 4.23 fehlt,
- UE-Projekt ist UEFN statt 4.23,
- Abbruch während Blender/UE,
- Prozess hängt und muss beendet werden.

### 8.3 Performance-Ziele

- App-Start unter 3 Sekunden auf einem typischen Windows-11-Rechner.
- Asset-Index von 10.000 Dateien in unter 30 Sekunden, mit Fortschritt und Abbruch.
- Thumbnail-Erzeugung im Hintergrund; UI bleibt bedienbar.
- Keine UI-Blockade über 100 ms.
- Speicherverbrauch bei 1 Mio. Dreiecken und 20 Texturen im kontrollierten Rahmen; Prototyp messen, keine erfundenen Zahlen.
- Batch-Export mit maximal einem Blender- und einem UE-Prozess gleichzeitig.

### 8.4 Release-Kriterien für v1.0.0

Die Release-Kriterien aus dem Brief bleiben unverändert. Zusätzlich für ONYX STUDIO:

- Alle zehn Seiten sind funktional, nicht leer.
- Jede Seite hat einen getesteten Happy Path und mindestens einen Fehlerpfad.
- Der Export ist mit UE 4.23 end-to-end getestet.
- Der Exportbericht ist vollständig und verständlich.
- Keine Fortnite-Assets, keine Fonts ohne Lizenz, keine unlizenzierten Drittquellen.
- Lizenz- und NOTICE-Dateien sind vollständig.
- Ein frischer Build auf einem sauberen Windows-10- und Windows-11-Rechner funktioniert; die App startet und die Navigation funktioniert.
- Die Dokumentation beschreibt Installation, UE-4.23-Import, bekannte Grenzen und Fehlerbehebung.

---

## 9. Phasenplan und nächster Schritt

### 9.1 Anpassung des Phasenplans

Der Brief nennt elf Phasen. Für ONYX STUDIO ist die Reihenfolge sinnvoll, aber Phase 2 muss zuerst die drei größten Risiken beweisen:

1. UE-4.23-Import via Python,
2. Blender-FBX-Export mit korrekter Skalierung,
3. interaktiver 3D-Viewport mit eigenen Assets.

Erst danach lohnt sich der Ausbau aller Module. Sonst entstehen viele schöne Seiten ohne funktionierende Pipeline.

### 9.2 Phase 2 – Foundation und vertikaler Prototyp

**Ziel:** Eine startfähige App mit Designsystem, Logging, Job-Queue und einem vollständigen Vertical Slice.

**Aufgaben:**

1. `OnyxStudio.slnx` mit den Modulen aus Abschnitt 7.3 anlegen.
2. WinUI-3-Shell mit den zehn Navigationspunkten bauen. Jede Seite zeigt ihren echten Status; keine fake-fertigen Buttons.
3. Dark-Designsystem: Farb-Tokens, Typografie, Abstände, Fokusrahmen, Icons.
4. Serilog, Konfiguration, DI, Job-Queue und Fehlergrenze.
5. SQLite-Asset-Index mit einem eigenen Testordner.
6. Mesh-Import für OBJ und FBX; Metadaten, Bounding Box, Normalen- und UV-Status.
7. Three.js-Viewport mit Orbit, Zoom, Wireframe und Bounding Box.
8. FBX-Export über Blender mit einem eigenen Testmodell.
9. Export-Manifest und Bericht.
10. Tests für Index, Pfade, Manifest und Skalierung.

**Definition of Done für Phase 2:**

- Die App startet auf Windows 10 und Windows 11; die Startzeit ist gemessen.
- Die zehn Seiten sind erreichbar; die nicht implementierten Funktionen sind klar als „in Arbeit“ markiert, nicht als fertig.
- Ein eigenes OBJ/FBX wird importiert, angezeigt und als FBX exportiert.
- Der Exportbericht ist vollständig.
- Die Unit-Tests laufen grün.
- Ein UE-4.23-Spike ist dokumentiert: entweder erfolgreich oder mit klarer Fallback-Entscheidung.

### 9.3 Phasenübersicht (Kurzfassung)

| Phase | Ergebnis | Harte Abhängigkeit |
|---|---|---|
| 3 – Asset Browser | Index, Suche, Filter, Thumbnails, Favoriten, Drag-and-drop | SQLite, Magick.NET, Viewport |
| 4 – Mesh Studio | Viewport, Transformationen, Normalen/UV, statisch/skeletal, Batch | Assimp, Three.js, Blender |
| 5 – Texture Studio | Konvertierung, Kanäle, Alpha, Optimierung, Batch | Magick.NET |
| 6 – Material Studio | `.onyxmat`, PBR-Parameter, Vorschau, UE-Export | Viewport, UE-4.23-Spike |
| 7 – Animation Studio | FBX-Clips, Timeline, Skelett, Export | Assimp, Three.js, Blender |
| 8 – Project Manager | `.uproject`, UE-Version, UEFN-Abgrenzung, Status | keine |
| 9 – Export Center | Profile, Ordnerstruktur, Manifest, Berichte | Phase 3–7, UE-4.23-Spike |
| 10 – Polish | Performance, Logs, UI, Barrierefreiheit | alle Module |
| 11 – Release | Installer/MSIX, Signierung, SBOM, Doku | Phase 10 |

Die Detailanforderungen stehen im Brief. Sie werden pro Phase in einer eigenen Spezifikation präzisiert, nicht in diesem Phase-1-Bericht.

### 9.12 Konkreter nächster Schritt

**Nächster Schritt:** Phase 2 starten, aber nur mit dem Vertical Slice.

Die erste Aufgabe ist **nicht** „alle zehn Seiten bauen“. Die erste Aufgabe ist:

> Ein eigenes Testmodell (Würfel mit Textur und einfacher Animation) durch die gesamte Kette schicken: Import → Vorschau → FBX-Export → UE-4.23-Import → Bericht.

Wenn diese Kette funktioniert, ist die Architektur bewiesen. Wenn sie nicht funktioniert, wird die Architektur korrigiert, bevor UI und Module wachsen.

**Empfohlene erste Entscheidungspunkte:**

| Entscheidung | Test | Fallback |
|---|---|---|
| WinUI 3 + WebView2/Three.js | 1 Mio. Dreiecke, Orbit, Animation | Avalonia + OpenGL oder WinUI + Direct3D |
| Blender integrierter FBX-Exporter | Skalierung, Achsen, Skelett | Blender mit konfigurierbarem Add-on; BetterFBX optional |
| UE-4.23-Python-Import | statisch, skeletal, Animation, Texturen | Dokumentierte manuelle Importanleitung + Manifest |
| UAssetAPI 4.23 | eigene `.uasset` lesen | UAssetAPI aus v1.0 entfernen; nur Dateimetadaten |
| SQLite-Index | 10.000 Dateien | Dateisystem-Scan mit Cache |

---

## 10. Offene Punkte und was nicht geprüft wurde

### 10.1 Offene technische Punkte

1. UE-4.23-Python-API: konkrete Eigenschaftsnamen und Enums sind noch nicht gegen eine echte 4.23-Installation geprüft.
2. Blender-Versionen: 4.2 LTS, 4.5 LTS und 5.x sind noch nicht verglichen.
3. FBX-Skalierung und Achsen: nur aus UFMT-Code abgeleitet, nicht gemessen.
4. Three.js-Performance bei großen skelettalen Meshes: nicht gemessen.
5. Material-Instanz-Erzeugung in UE 4.23: nicht getestet.
6. Projektanlage in UE 4.23: nicht getestet.
7. UAssetAPI-Schreibpfad für 4.23: nicht getestet; für v1.0 nicht geplant.
8. Windows-Long-Path-Verhalten: nicht getestet.
9. Windows 10 und WebView2-Evergreen-Runtime: nicht getestet.
10. Installer/Signierung: nicht geplant, nur empfohlen.

### 10.2 Nicht geprüfte UFMT-Funktionen

- Fortnite-Skin-Export,
- Fortnite-Emote-Export,
- Blender-Preview,
- UE-Cook,
- AssetRegistry-Injection,
- Pak-Erzeugung,
- Verhalten mit beschädigten Assets.

Diese Funktionen wurden nur gelesen, nicht ausgeführt. Die README beschreibt sie, aber die README ist kein Testergebnis.

### 10.3 Rechtliche offene Punkte

- Die genaue Lizenz der gebündelten `PhysicsImporter`-ZIPs wurde nicht geprüft. Sie werden für ONYX STUDIO nicht benötigt.
- Die Herkunft einzelner Fortnite-Assets ist nicht dokumentiert. Sie werden nicht übernommen.
- Die Marken- und Font-Lizenzen von Burbank wurden nicht im Detail geprüft. Die Fonts werden nicht übernommen.
- Für den Release ist eine juristische Prüfung der eigenen Lizenz, der Drittlizenzen und der Markennutzung erforderlich.

---

## Anhang A: Nachweise

### A.1 Build

```text
dotnet build UFMT.sln -c Release
→ FEHLER NETSDK1032
  RuntimeIdentifier 'win-x64' und PlatformTarget 'arm64' sind nicht kompatibel.

dotnet build UFMT/UFMT.csproj -c Release -p:Platform=x64
→ 0 Fehler
→ 5.690 Warnungen
→ 25,06 Sekunden
→ UAssetAPI.dll und UFMT-Ausgabe erzeugt
```

### A.2 Umgebung

```text
Windows: 10.0.26200 (Windows 11)
.NET SDK: 10.0.401
.NET Runtimes: 8.0.31, 10.0.12
Projekt: C:\Users\junis\Downloads\Ultimate-Fortnite-Modding-Tool-1.6.2
```

### A.3 Dateigrößen

```text
UFMT/Assets:          116 MB
UFMT/CookedUeAssets:  2,7 MB
UFMT/RawUeAssets:     7,3 MB
UAssetAPI:            177 MB
UAssetAPI TestAssets: 51 MB
```

### A.4 Quellcode-Umfang

```text
UFMT C#/XAML: 8.113 Zeilen
UFMT C#-Dateien: 36
UFMT XAML-Dateien: 5
SkinsPage.xaml.cs: 1.479 Zeilen
EmotesPage.xaml.cs: 740 Zeilen
AssetRegistryHelper.cs: 1.210 Zeilen
UeVersion.cs: 448 Zeilen
```

### A.5 Versions-Hashes

Die folgenden Dateien sind byte-identisch mit `zyron999/Ultimate-Fortnite-Modding-Tool` Tag `v1.6.2`:

```text
README.md                               d0e31880d3ba8d279df5a8c1f7d16c1cfc567f0e91318a5fa0f5ff446a47c90a
LICENSE                                 97d16410345c9792273e5803ed83bd4db2ab7fea51c6c9b8c65a96bca898ccce
UFMT/UFMT.csproj                        be78076c54d875f1eefd54a06ca53952603a8ccff651269d92c45a03720bc943
UFMT/UI/MainWindow.xaml                 407cfdc59459e586f7236206f605a1a77aeac5089c382cc98c87009d83c46489
UFMT/UI/SkinsPage.xaml.cs               529b8457fdbb3b13e99565beb60672eca28832880839125e82aba30019bb9acf
UFMT/Assets/PythonScripts/UE_Import_Skin.py  9bd7020817226e130bf8ec368d76d345bdca525e70d1ec5ccb763e70258ad182
```

---

## Anhang B: Zentrale Dateien für die weitere Arbeit

| Datei | Bedeutung |
|---|---|
| `UFMT/UFMT.csproj` | Ziel-Framework, Pakete, Plattformen |
| `UFMT/UI/MainWindow.xaml` | aktuelle Navigation (nur Skins/Emotes) |
| `UFMT/UI/SkinsPage.xaml.cs` | Skin-Pipeline, Export, UE-Aufrufe |
| `UFMT/UI/EmotesPage.xaml.cs` | Emote-Pipeline |
| `UFMT/UnrealEngine/UeVersion.cs` | UE-/Fortnite-Versionen, Byte-Patches |
| `UFMT/FnAssetsLogic/FnVersions.cs` | Fortnite-Versionsparameter |
| `UFMT/UnrealEngine/UnrealProcessRunner.cs` | UE-Prozessaufruf, Temp-JSON |
| `UFMT/Blender/FbxConverter.cs` | PSK/PSA → FBX |
| `UFMT/Blender/BlenderPreviewRenderer.cs` | Blender-Preview |
| `UFMT/AssetRegistry/AssetRegistryHelper.cs` | AssetRegistry-Injection (nicht übernehmen) |
| `UFMT/u4Pak/u4Pak.cs` | Pak-v3-Port (nicht für Onyx nötig) |
| `UAssetAPI/UAssetAPI/UAssetAPI.csproj` | UAssetAPI 1.1.1, net8.0 |
| `UAssetAPI/UAssetAPI.Tests/AssetUnitTests.cs` | 4.23-Testfälle |
| `UAssetAPI/NOTICE.md` | Apache-2.0-Anteile |

---

## Anhang C: Quellen

- UFMT-Repository: `https://github.com/zyron999/Ultimate-Fortnite-Modding-Tool`
- UFMT-Release v1.6.2: `https://github.com/zyron999/Ultimate-Fortnite-Modding-Tool/releases/tag/v1.6.2`
- UAssetAPI: `https://github.com/atenfyr/UAssetAPI`
- UAssetAPI-Lizenz: `https://github.com/atenfyr/UAssetAPI/blob/master/LICENSE`
- QueenIO: `https://github.com/Code-Vein-Tool-Hub/QueenIO`
- AssetRegistryTool: `https://github.com/Code-Vein-Tool-Hub/AssetRegistryTool`
- JsonAsAsset: `https://github.com/JsonAsAsset/JsonAsAsset`
- u4pak: `https://github.com/panzi/u4pak`
- UE 4.23 Release Notes: `https://www.unrealengine.com/blog/unreal-engine-4-23-released`
- Blender PSK/PSA-Add-on: `https://extensions.blender.org/add-ons/io-scene-psk-psa/`
- BetterFBX: `https://blendermarket.com/products/better-fbx-importer--exporter`
- House Industries Font-Lizenz: `https://houseindustries.com/license/`
- ZstdSharp.Port (MIT): `https://www.nuget.org/packages/ZstdSharp.Port`
- .NET-Supportrichtlinie: `https://dotnet.microsoft.com/platform/support/policy/dotnet-core`

---

## Anhang D: Entscheidungsvorlage für Phase 2

**Frage 1:** Soll ONYX STUDIO auf WinUI 3 + WebView2/Three.js oder auf Avalonia + OpenGL setzen?

**Empfehlung:** WinUI 3 + WebView2/Three.js. Grund: vorhandene C#/WinUI-Erfahrung, natives Windows-Verhalten, schneller professioneller Viewport. Fallback nach dem Prototyp, falls Performance oder Offline-Verhalten nicht reichen.

**Frage 2:** Soll UAssetAPI in v1.0 enthalten sein?

**Empfehlung:** Nur optional und schreibgeschützt für eigene `.uasset`-Metadaten. Kein Schreiben, keine Templates, keine Fortnite-Assets.

**Frage 3:** Soll PSK/PSA unterstützt werden?

**Empfehlung:** Nicht in v1.0. Der Brief verlangt FBX/OBJ/GLTF/GLB/PNG/TGA/JPG/WAV. PSK/PSA bringt GPL-Add-on-Abhängigkeiten und Fortnite-Nähe, ohne für eigene UE-4.23-Projekte nötig zu sein.

**Frage 4:** Soll der Export automatisiert oder dokumentiert sein?

**Empfehlung:** Beides, in dieser Reihenfolge: zuerst ein getesteter, dokumentierter FBX-/Textur-/JSON-Export mit Importanleitung. Danach ein optionales UE-4.23-Python-Skript. Wenn die Automatisierung nicht zuverlässig ist, bleibt die Anleitung der offizielle Weg. Das entspricht dem Brief.

**Frage 5:** Was ist der erste sichtbare Meilenstein?

**Empfehlung:** Eine startfähige App mit Dark-UI, zehn Navigationspunkten, echtem Asset-Index und einem importierten, gedrehten, texturierten Testwürfel im Viewport. Keine leeren Menüs, keine fake-fertigen Buttons.
