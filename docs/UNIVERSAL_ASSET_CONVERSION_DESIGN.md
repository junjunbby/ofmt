# Onyx Studio – Universelle Asset-Conversion-Pipeline

**Status:** Entwurf, keine Implementierung  
**Stand:** 12. Dezember 2026  
**Geltung:** Dieses Dokument beschreibt die geplante Character- und Conversion-Pipeline. Es ändert keinen Produktcode und keine Datei aus Phase 3.  
**Arbeitstitel:** Phase 4 – Universal Character Import

---

## 0. Kurzfassung

Onyx Studio soll einen vollständigen, vom Benutzer bereitgestellten Asset-Exportordner annehmen und daraus möglichst automatisch ein vollständiges, wiederöffnbares Character-Projekt erzeugen:

```text
Ordner auswählen oder hineinziehen
  → rekursiv scannen
  → Dateien, Formate und Metadaten erfassen
  → Beziehungen und Abhängigkeiten ableiten
  → Character-Teile, Skelett, Materialien, Texturen und Animationen gruppieren
  → Unsicherheiten sichtbar machen
  → validieren und konvertieren
  → CharacterProject schreiben
  → in Three.js/WebView2 anzeigen
  → optional in ein Unreal-Projekt exportieren
```

Das ist eine allgemeine Asset-Verarbeitungssoftware. Sie ist **keine** Fortnite-Client-Modifikationssoftware, kein Cosmetic-ID-Resolver und kein Werkzeug zum Entschlüsseln oder Extrahieren geschützter Spieldateien.

### 0.1 Geprüfte technische Befunde

Diese Befunde stammen aus dem vorhandenen Code und aus temporären, synthetischen Proben. Die Proben liegen nicht im Repository und verwenden keine Spieldaten.

| Befund | Ergebnis | Konsequenz |
|---|---|---|
| AssimpNetter 6.0.6 Importformate | 71 Formate, darunter FBX, GLB, glTF, OBJ; **kein PSK, PSA oder DDS** | PSK/PSA brauchen einen eigenen oder externen Pfad. DDS gehört in die Textur-, nicht in die Mesh-Pipeline. |
| Assimp mit `Triangulate` auf synthetischem FBX | 1 Mesh, 2 Bones, 24 Vertex-Gewichte, 1 Animation, 19 Ticks bei 24 fps, 3 Animationskanäle | Assimp kann Skelett- und Animationsdaten liefern, wenn die Daten nicht vorher entfernt werden. |
| Assimp mit `Triangulate \| PreTransformVertices` auf demselben FBX | 0 Bones, 0 Gewichte, 0 Animationen | Der heutige `AssimpMeshImporter` löscht genau die Daten, die für Characters nötig sind. |
| Assimp auf synthetischem GLB | 1 Mesh, 2 Bones, 25 Gewichte, 1 Animation | GLB ist als kanonisches Zwischenformat technisch plausibel. |
| Assimp-GLB-Export und erneuter Import | Bones und Animation erhalten; Materialanzahl im Test von 1 auf 2 verändert | Jede Konvertierung braucht eine unabhängige Prüfung; ein erfolgreicher Export allein genügt nicht. |
| Assimp-FBX-Export und erneuter Import | Bones und Animation im synthetischen Test erhalten | Assimp-FBX ist als Zwischenformat möglich, aber die UE-Kompatibilität ist damit noch **nicht** bewiesen. |
| Magick.NET 15.1.2 | DDS wurde als 16×8-Bild geschrieben und wieder gelesen | DDS kann für die Vorschau nach PNG dekodiert werden. Komprimierte DDS-Varianten und Cubemaps brauchen eigene Tests. |
| Three.js r170 im lokalen Vendor | `GLTFLoader` und `FBXLoader` vorhanden; `viewport.js` übergibt bei glTF nur `gltf.scene` und ignoriert `gltf.animations` | Der bestehende Viewport zeigt statische Meshes. Für Characters braucht er einen neuen, additiven Character-Viewer mit `AnimationMixer`, `SkeletonHelper` und Timeline. |
| Blender 5.2 LTS | vorhanden; der bestehende Export importiert nur Mesh und exportiert `object_types={"MESH"}` | Der bestehende Blender-Pfad ist statisch. Für Skelett und Animationen ist ein neuer, armaturbewusster Export nötig. |
| UE 4.23 | auf diesem Rechner nicht installiert | Es wird kein Engine-Import behauptet. Der UE-Export bleibt bis zur Installation und zu einem echten Importtest blockiert. |
| UFMT-Referenz | verlangt Body und Head, feste Teiletypen, PSK/PSA, `_D/_M/_N/_S`-Texturen und Fortnite-Basisskelette | UFMT ist eine Referenz für den Exportvertrag, keine zu übernehmende Architektur und keine Assetquelle. |

### 0.2 Empfehlung

1. **Zuerst einen ehrlichen, testbaren Kern bauen:** Scanner, Dependency Graph, Character-Modell und Projektformat.
2. **FBX und glTF/GLB als erste vollständige Character-Pfade** implementieren, inklusive Skelett, Gewichten, Animationen und Materialien.
3. **OBJ/MTL und die vorhandenen Texturpfade** für statische Assets weiterverwenden.
4. **DDS** über Magick.NET lesen und für Vorschau/UE nach PNG wandeln; Originaldatei immer erhalten.
5. **PSK/PSA** erst nach einem eigenen Test mit lizenzierten Fixtures freischalten. Zwei Optionen:
   - eigener, defensiver Reader auf Basis der öffentlichen Chunk-Spezifikation;
   - externer, vom Benutzer installierter Blender-Importeur, ohne GPL-Code zu bündeln.
6. **Blender** als isolierte externe Komponente für armaturbewussten FBX-Export und als unabhängige Prüfinstanz einsetzen, nicht als einzige Wahrheitsquelle.
7. **Unreal-Export** als separaten, versionsgebundenen Adapter planen. Ohne installierte Engine und ohne echten Importtest bleibt er ausdrücklich „nicht verfügbar“.

---

## 1. Geltungsbereich und rechtliche Grenzen

### 1.1 Produktumfang

Die Pipeline verarbeitet ausschließlich Dateien, die der Benutzer selbst erstellt hat oder für die er eine ausreichende Lizenz besitzt. Typische zulässige Quellen sind:

- eigene Blender-/Maya-/3ds-Max-/Substance-Exporte;
- lizenzierte Asset-Packs mit FBX-, glTF-, OBJ-, PSK-/PSA- oder Texturdateien;
- eigene Character-Projekte mit Materialdefinitionen, Skelett-Metadaten und Animationen;
- freie oder kommerzielle Assets, deren Lizenz die Weiterverarbeitung erlaubt.

Die Anwendung dokumentiert für jedes Projekt die Herkunft und die vom Benutzer angegebene Lizenz. Sie trifft keine automatische Lizenzentscheidung. Vor dem Import bestätigt der Benutzer ausdrücklich, dass er die erforderlichen Rechte besitzt. Ohne diese Bestätigung ist nur ein Scan/Report möglich; Konvertierung und Projektfreigabe bleiben gesperrt.

### 1.2 Ausdrücklich nicht im Umfang

- Kein Umgehen von Verschlüsselung, Signierung, Pak-Schutz oder Zugriffskontrollen.
- Kein Lesen, Entschlüsseln, Extrahieren oder Konvertieren von geschützten Fortnite-Client-Dateien.
- Kein UAssetAPI-/Cooked-Asset-/Pak-/AssetRegistry-Pfad zum Auslesen von Spieldaten.
- Kein automatisches Herunterladen von Fortnite-Assets, Cosmetic-IDs, Icons oder Skins.
- Keine mitgelieferten Epic-/Fortnite-Assets, Skelette, Templates oder Blueprints.
- Keine Fortnite-spezifischen Basis-Skelettpfade oder Character-Templates.
- Keine Ausführung von Skripten aus dem Importordner.
- Keine Behauptung, ein FBX sei in Unreal importierbar, bevor ein echter Importtest mit der Zielversion erfolgreich war.

### 1.3 Blockierte Formate und Pfade

Folgende Dateien werden erkannt, aber **nicht geparst** und im Bericht als blockiert geführt:

- `.uasset`, `.uexp`, `.ubulk`, `.pak`, `.sig`, `.utoc`, `.ucas`;
- verschlüsselte oder anderweitig geschützte Behälter;
- Dateien aus bekannten Spieleinstallationsverzeichnissen, insbesondere `FortniteGame/Content/Paks`, `Fortnite/Binaries` und vergleichbaren Layouts;
- ausführbare Dateien und Skripte, die als Asset getarnt sind.

Ein blockierter Pfad ist kein „unbekanntes Asset“, sondern ein klar dokumentierter Ablehnungsgrund. Die bestehende Schutzlogik in `AssetPathGuard` bleibt erhalten; die neue Pipeline ergänzt eine strengere Format- und Pfadprüfung.

---

## 2. Antworten auf die neun Untersuchungsfragen

### 2.1 Welche Dateiformate kann die Software tatsächlich verarbeiten?

**Heute, also in Phase 3:**

- Meshes: FBX, OBJ, glTF, GLB – ausschließlich statisch.
- Texturen: PNG, TGA, JPG, JPEG.
- Keine Skelette, keine Animationen, keine Morph Targets, kein DDS, kein PSK, kein PSA, keine Materialdefinitionen als eigene Asset-Klasse.

**Nach der geplanten Phase 4:**

| Format | Lesen | Schreiben | Zeitpunkt | Bemerkung |
|---|---|---|---|---|
| FBX | ja, Scene-Import mit Bones und Animationen | ja, armaturbewusst | 4.2/4.4 | Assimp-Probe erfolgreich; UE-Kompatibilität separat prüfen |
| glTF 2.0 | ja, inklusive Skins und Animationen | ja, kanonisches GLB | 4.2 | Kern-Spec unterstützt Skins, Animationen, Morph Targets und PBR |
| GLB | ja | ja | 4.2 | Bevorzugtes internes Vorschauformat |
| OBJ + MTL | ja | ja | vorhanden | statisch; keine Skelette/Animationen |
| PNG | ja | ja | vorhanden | Vorschau und UE-Textur |
| TGA | ja | ja, nach PNG | vorhanden | Original erhalten |
| JPG/JPEG | ja | ja, nach PNG | vorhanden | Original erhalten |
| DDS | ja, Default-DDS verifiziert; BC/Cubemap test-gated | ja, als PNG | 4.4 | Original erhalten; jede Kompressionsvariante separat testen |
| PSK | geplant | nein als Primärziel | 4.5, gated | eigener Reader oder externer Blender-Addon |
| PSA | geplant | nein als Primärziel | 4.5, gated | Animationen; Skeleton-Kompatibilität prüfen |
| JSON | ja, schema-/größenbegrenzt | ja | 4.1 | Material-, Physik-, Skeleton-Metadaten |
| XML | ja, DTD/Entities deaktiviert | ja, nur Berichte | 4.1 | Metadaten, keine Skriptausführung |
| unbekannt | erkennen und dokumentieren | nein | 4.1 | niemals stillschweigend verwerfen |
| `.uasset`, `.pak` usw. | nur als blockiert erkennen | nein | 4.1 | kein Parser, kein Umgehungspfad |

Wichtig: Die Tabelle beschreibt den **geplanten** Funktionsumfang. „Geplant“ ist keine Implementierungsbehauptung. Jede Zeile erhält in Phase 4 einen eigenen Fixture-Test.

### 2.2 Wie verarbeitet UFMT seine Character-Dateien?

UFMT ist eine Fortnite-spezifische Referenz und wird nicht übernommen. Die relevante Kette ist:

1. **Ordnerlayout:** `Meshes/<PartType>/*.psk`, `Textures/`, `Physics/<PartType>/*.json`, Lobby-Animationen als `.psa`.
2. **Feste Teile:** `SkinFolderScanner` sucht unter anderem `Body`, `Head`, `Faceacc`, `Hat`, `Charm`. Body und Head sind Pflicht; ohne beide bricht UFMT ab.
3. **PSK/PSA:** eigene, einfache Chunk-Leser; PSK liefert Punkte, Faces, Materialien, Bones und Gewichte; PSA liefert Animationsinformationen und Keys.
4. **Materialien:** `MaterialTextureAssigner` ordnet Texturen anhand von Suffixen `_D`, `_M`, `_N`, `_S` und Namens-/Fallback-Heuristiken zu. Das ist eine Fortnite-spezifische Heuristik, keine allgemeine PBR-Rekonstruktion.
5. **Blender:** PSK/PSA-Import über ein Blender-Addon, danach FBX-Konvertierung; teils BetterFBX.
6. **Unreal:** Python-Import mit festen Fortnite-Basisskeletten und Zielpfaden; `FbxImportUI.import_as_skeletal`, `FBXIT_SKELETAL_MESH`, optional `FBXIT_ANIMATION`.
7. **Zusatzdaten:** Physik-JSON, Material-JSON, Icons, Templates, AssetRegistry und Pak-Erzeugung.

Für Onyx nicht geeignet:

- feste Teilegrenze und Pflicht-Body/Head;
- Fortnite-Skelette und Fortnite-Paketpfade;
- UAssetAPI und eingebettete Cooked-/Raw-Assets;
- `_D/_M/_N/_S` als einzige Materiallogik;
- keine belastbare allgemeine Skeleton-Kompatibilitätsprüfung.

UFMT dient nur als **Exportvertrags-Referenz**: Welche Bestandteile typischerweise in einem Character-Export liegen und welche Reihenfolge bei Konvertierung und Prüfung sinnvoll ist.

### 2.3 Welche Bestandteile aus externen Exportordnern können übernommen werden?

| Bestandteil | Übernahme | Behandlung |
|---|---|---|
| Meshes | ja | FBX/OBJ/glTF/GLB; PSK später; Geometrie, UVs, Normalen, Material-Slots |
| Texturen | ja | PNG/TGA/JPG/JPEG/DDS; Originale unverändert |
| Materialdefinitionen | ja, soweit lesbar | MTL, glTF-Materialien, FBX-Materialien, JSON/XML-Metadaten |
| Skelette | ja, soweit im Mesh/Format enthalten | Bones, Hierarchie, Bind Pose, Gewichte |
| Animationen | ja, soweit im Format enthalten | FBX/glTF/PSA; Bone-Mapping und Kompatibilität |
| Morph Targets/Shape Keys | nur wenn der Importer sie liefert | sonst explizit „nicht unterstützt“, nicht als vorhanden melden |
| Physik-Metadaten | ja, als Metadaten | JSON/XML; keine Physiksimulation in Phase 4.1–4.4 |
| Icons | ja | als zusätzliche Bilder, nicht als Character-Mesh |
| LODs | ja | Gruppierung und Validierung, nicht als separate Character-Teile zählen |
| unbekannte Dateien | ja, aber nicht verarbeiten | kopieren/registrieren, Hashes und Grund im Bericht |
| blockierte Dateien | nein | nur erkennen, ablehnen, dokumentieren |

### 2.4 Welche Bibliotheken sind erforderlich?

**Bereits vorhanden und wiederverwendbar:**

- **AssimpNetter 6.0.6** – Scene-Import für FBX/glTF/GLB/OBJ; Scene-Export für GLB und FBX. Die Probe zeigt, dass Bones und Animationen ohne `PreTransformVertices` erhalten bleiben.
- **Magick.NET 15.1.2** – Texturen, DDS-Dekodierung, PNG-Ausgabe.
- **Three.js r170** – Vorschau, GLTFLoader, FBXLoader, OrbitControls; AnimationMixer und SkeletonHelper sind in Three.js vorhanden, aber im bestehenden Viewport noch nicht genutzt.
- **Microsoft.Data.Sqlite** – vorhandene SQLite-Infrastruktur; neue Tabellen in einer additiven Character-Datenbank.
- **System.Text.Json / System.Xml.Linq** – Metadaten, Manifeste, Berichte; XML mit deaktivierten DTDs und Entities.

**Optional, aber nicht für den ersten MVP nötig:**

- **SharpGLTF.Core (MIT)** – falls der Assimp-GLB-Writer Materialien oder Skinning nicht zuverlässig genug abbildet. Er würde hinter derselben `ICanonicalSceneWriter`-Schnittstelle eingesetzt, nicht als paralleler zweiter Pfad. Morph-Target-Schreiben ist damit nicht automatisch garantiert und braucht einen eigenen Test.
- **Blender 5.2 LTS** – externe Verarbeitung und unabhängige Prüfung; kein Bestandteil der Laufzeitumgebung.
- **Blender-Addon `io_scene_psk_psa`** – **GPL-3.0-or-later**, derzeit 9.1.3. Es darf nicht ohne Lizenzentscheidung in Onyx gebündelt werden. Zulässig ist zunächst nur die Nutzung einer vom Benutzer installierten, externen Blender-Instanz. Ein eigener PSK/PSA-Reader ist die lizenzsaubere Alternative, braucht aber Fixtures und Formatvarianten-Tests.

**Nicht erforderlich:**

- UAssetAPI, FModel, Pak-Parser, Fortnite-APIs, Cosmetic-Resolver.
- Ein neuer Skeleton-/Animations-Stack, solange Assimp die benötigten Daten liefert.
- Eine zweite Three.js-Engine; der bestehende Vendor-Stack wird wiederverwendet.

### 2.5 Wie funktionieren Materialzuordnungen?

Nicht nur über Dateinamen. Die geplante Reihenfolge:

1. **Explizite Referenzen** aus dem Format: MTL `map_Kd`, glTF-`textures`/`images`, FBX-Texturreferenzen, PSK-Materialnamen, JSON/XML-Materialpfade.
2. **Material-Slot-Namen** aus dem Mesh mit Kandidaten für Base Color, Normal, Roughness, Metallic, Specular, Opacity, Emissive und AO.
3. **Textur-Kanalanalyse** mit Suffix- und Metadatenhinweisen: `_D`, `_BaseColor`, `_Albedo`, `_N`, `_Normal`, `_R`, `_Roughness`, `_M`, `_Metallic`, `_ORM`, `_AO`, `_S`, `_Specular`, `_E`, `_Emissive`, `_O`, `_Opacity`.
4. **Gepackte Maps** nur bei explizitem Hinweis oder erkannter Namenskonvention: ORM = R/AO, G/Roughness, B/Metallic; MRAO-Varianten separat.
5. **Farbraumzuordnung:** Base Color, Emissive und die Specular-Color-**Textur** (RGB) sind sRGB; Normal, Roughness, Metallic, AO, Specular-Strength und der Specular-Color-Faktor sind linear. Specular-Color und Specular-Strength sind getrennte Kanäle. Das ist keine reine Namensheuristik, sondern eine PBR-Regel.
6. **Konfidenz und Review:** Jede Zuordnung erhält Evidenz und Konfidenz. Namensalleinige Zuordnungen werden nie automatisch bestätigt.
7. **Benutzerkorrektur:** Jede automatische Zuordnung ist später überschreibbar; Overrides werden im CharacterProject gespeichert und bei erneuter Assemblierung angewandt.

Die Engine rekonstruiert ein **portables PBR-Material**, keine exakte Unreal-Shader-Graph-Kopie. Ein Unreal-Materialgraph wird nur über einen explizit konfigurierten Master-Material-Pfad erzeugt; ohne diesen bleibt das Material als PBR-Manifest und Textursatz erhalten.

### 2.6 Wie können Skeletal Meshes verarbeitet werden?

- Scene-Import **ohne** `PreTransformVertices`; stattdessen `Triangulate` und eine kontrollierte Nachbearbeitung.
- Bones, Parent-Hierarchie, Offset-/Bind-Matrizen, Vertex-Gewichte, Material-Slots und LODs aus dem Scene-Graph lesen.
- Skelett-Fingerprint aus Bone-Namen, Parent-Indizes und quantisierten Bind-Transforms bilden.
- Validator prüft Zyklen, doppelte Namen, fehlende Parents, NaN-Werte, Gewichtssummen, maximale Influences, Bind Pose, Material-Slots und LOD-Konsistenz.
- Kompatible Skelette werden nur bei expliziter, nachvollziehbarer Übereinstimmung zusammengeführt. Inkompatible Skelette werden nie stillschweigend gemerged.
- Retargeting ist ein eigener, expliziter Benutzerschritt mit Bone-Mapping; keine automatische Umbenennung.
- Morph Targets werden nur übernommen, wenn der Importer sie tatsächlich liefert; sonst lautet der Bericht „nicht unterstützt“.

### 2.7 Wie können Animationen verarbeitet werden?

- FBX/glTF-Animationen über Assimp einlesen: Clipname, Dauer, Ticks/sec, Kanäle, Keyframes und Interpolation.
- PSA später über eigenen Reader oder externen Blender-Addon.
- Jeden Animationskanal gegen das Ziel-Skelett prüfen: fehlende Bones sind Fehler oder Warnungen, niemals automatisch umbenennen.
- Vorschau mit Three.js `AnimationMixer`, Timeline, Scrubbing, Frame-Auswahl, Geschwindigkeit und `SkeletonHelper`.
- Export als armaturbewusstes FBX oder als GLB; anschließend unabhängig re-importieren und Dauer/Kanäle/Bones prüfen.
- Facial Animations, Morph-Target-Animationen und Shape-Key-Kurven werden im Datenmodell vorgesehen, aber erst nach einem funktionierenden Körper-/Skelett-Pfad implementiert.

### 2.8 Wie soll Character Assembly funktionieren?

1. Alle Dateien scannen und klassifizieren.
2. Skeleton-Cluster bilden.
3. Meshes über Skin-Referenzen, Material-Slots, Ordner und Evidenz den Clustern zuordnen.
4. Rollen wie Body, Head, Hair, Accessory, Custom ableiten – ohne feste Obergrenze und ohne Pflicht-Body/Head.
5. LODs gruppieren, nicht als zusätzliche Teile zählen.
6. Materialien und Texturen an die Slots binden.
7. Animationen nur bei kompatiblem Skelett zuordnen.
8. Physik, Icons und Metadaten über explizite Referenzen oder nachvollziehbare Evidenz anhängen.
9. Validieren und **Kandidaten** erzeugen. Bei Mehrdeutigkeit wird nicht geraten, sondern ein Review angezeigt.
10. Erst nach bestandener Validierung ein CharacterProject schreiben.

### 2.9 Wie muss die vorhandene Onyx-Architektur erweitert werden?

Additiv, ohne Phase-3-Dateien zu ändern:

- `OnyxStudio.Characters` – Domain, Scanner, Graph, Assembly, Projekt, Berichte.
- `OnyxStudio.Scene` – Scene-IR, Skeletal-/Animationsimport, Skeleton-Validator, kanonischer Scene-Writer.
- `OnyxStudio.Conversion` – Batch-Engine, Textur-/FBX-/GLB-Konvertierung, Verifikation, Blender-Bridge, UE-Adapter.
- `OnyxStudio.App` – neue Character-Workspace-UI und ein separater Character-Viewport; bestehende Seiten bleiben unverändert.
- `OnyxStudio.Cli` – neue Befehle `scan`, `assemble`, `convert`, `report`; bestehende Befehle bleiben kompatibel.

Wiederverwendet werden `Core`-Modelle und Utilities, `Assets` für Hashing/Thumbnails, `Mesh` für den statischen Schnellpfad, `Textures` für Bildprüfung, `Infrastructure` für Prozessausführung, Logging und SQLite-Muster sowie der Three.js-Vendor und die WebView2-Staging-Architektur.

---

## 3. Ist-Zustand der Onyx-Architektur

| Komponente | Heute | Wiederverwendung | Grenze für Characters |
|---|---|---|---|
| `AssetCatalog` | SQLite-Tabellen für `assets`, `projects`, `project_roots`, `import_runs` | Asset-Datensätze, Suche, Thumbnails, Projektzuordnung | Keine Graph-, Skeleton-, Material- oder Animationsentitäten; unbekannte Dateien werden nicht katalogisiert |
| `AssetImportService` | Hashen, Duplikaterkennung, Analyse, Thumbnails | Hash-/Dedupe-/Thumbnail-Muster | `DiscoverFiles` filtert auf unterstützte Endungen; für den neuen Scanner nicht als Ordnerwahrheit verwenden |
| `AssetPathGuard` | FBX/OBJ/GLTF/GLB und PNG/TGA/JPG/JPEG; Fortnite-Schutz | Pfadnormalisierung, Schutzprüfung | Kein DDS, keine Material-/Skelett-/Animationsklassen, keine Magic-Erkennung |
| `AssimpMeshImporter` | `Triangulate \| PreTransformVertices`; Animationen werden verworfen | Schnellpfad für statische Assets, Bounds, Materialnamen | Für Characters ungeeignet; ein neuer Scene-Importer ist Pflicht |
| `MeshInfo` | Statische Zusammenfassung: Vertices, Triangles, UVs, Normalen, Materialien, Bounds | Anzeige und Bericht für statische Assets | Keine Bones, Gewichte, Bind Pose, Animationen, Morph Targets |
| `CompositeMeshImporter` | OBJ + Assimp, statisch | OBJ/MTL-Schnellpfad | Keine Skeletal-Pipeline |
| `ViewportHost` / `viewport.js` | Three.js, OrbitControls, statische OBJ/FBX/GLB/glTF-Vorschau; `gltf.animations` wird ignoriert | WebView2, Vendor, Staging, Beleuchtung, Picking-Grundlagen | Kein AnimationMixer, kein SkeletonHelper, keine Bones/Timeline |
| `BlenderService` / `export_fbx.py` | Blender-Import von OBJ/FBX; Export nur `MESH`; anschließende FBX-Prüfung | Prozessausführung, Timeout, Logs, Re-Import-Muster | Keine Armatur, keine Animationen, keine PSK/PSA |
| `ThumbnailStore` | Hashbasierte PNG-Thumbnails | Character-/Material-/Teil-Thumbnails | Muss um Preview-Szenen und Material-Renderings ergänzt werden |
| SQLite-Infrastruktur | kurze Verbindungen, WAL | gleiche Technik für Character-Katalog | Keine Migration der Phase-3-Tabellen in diesem Schritt |
| Tests | 54 Phase-3-Tests, statisch | Testinfrastruktur, Fixtures, Build | Keine Skeletal-/Animationsabdeckung |

**Phase 3 bleibt unverändert.** Die neuen Module referenzieren die vorhandenen Projekte, statt sie zu kopieren oder ihre Datenbank zu verändern.

---

## 4. Zielarchitektur

### 4.1 Schichten

```text
┌──────────────────────────────────────────────────────────────┐
│ OnyxStudio.App                                                 │
│ Asset Browser · Character Workspace · Review · Preview       │
└───────────────┬───────────────────────────────┬──────────────┘
                │                               │
┌───────────────▼──────────────┐   ┌────────────▼──────────────┐
│ OnyxStudio.Characters          │   │ OnyxStudio.Conversion       │
│ Scanner · Graph · Assembly   │   │ Batch · Writer · Verify   │
│ CharacterProject · Reports   │   │ Blender · UE Adapter      │
└───────────────┬──────────────┘   └────────────┬──────────────┘
                │                               │
┌───────────────▼───────────────────────────────▼──────────────┐
│ OnyxStudio.Scene                                               │
│ SceneIR · Skeletal Import · Skeleton Validator · Animations   │
│ Material Reconstruction · Canonical GLB/FBX                   │
└───────────────┬──────────────────────────────────────────────┘
                │
┌───────────────▼──────────────────────────────────────────────┐
│ Vorhanden: Core · Assets · Mesh · Textures · Infrastructure   │
└──────────────────────────────────────────────────────────────┘
```

### 4.2 Neue Projekte

| Projekt | Verantwortung | Referenzen |
|---|---|---|
| `OnyxStudio.Characters` | Datei-Scan, Format-Metadaten, Beziehungsgraph, Character-Kandidaten, Assembly, Projektdateien, Berichte, **ImportCoordinator** | `Core`, `Assets`, `Scene` |
| `OnyxStudio.Scene` | `SceneIR`, Assimp-Scene-Import, Skeleton-/Animationsdaten, Validierung, Materialrekonstruktion, **alleiniger Eigentümer der kanonischen Writer-Schnittstellen und -Implementierungen** | `Core`, `AssimpNetter`, `Magick.NET` |
| `OnyxStudio.Conversion` | Batch-Jobs, Fortschritt, Abbruch, Texturkonvertierung, Verifikation, Blender-/UE-Bridges; **ruft die Writer aus `Scene` auf und implementiert sie nicht selbst** | `Core`, `Scene`, `Infrastructure` |
| `OnyxStudio.App` (Erweiterung) | Character-Workspace, Review-Oberfläche, eigener Character-Viewport | `Characters`, `Conversion` |
| `OnyxStudio.Cli` (Erweiterung) | Headless-Scan/Assembly/Conversion für Tests und Automatisierung | `Characters`, `Conversion` |

Keine dieser Erweiterungen ändert Phase-3-Dateien. Der bestehende Asset Browser bleibt der Einstiegspunkt; die neue Character-Aktion wird später additiv ergänzt.

### 4.3 Zustandsmodell eines Imports

```text
Received
  → Scanned
  → Classified
  → Graphed
  → Grouped
  → Validated
      ├── Phase 4.2: SourceProjectReady (nur Quelle + Vorschau, Converted leer)
      └── Phase 4.4+: Converted → Verified → ProjectReady

Fehlerzweige:
  ReviewRequired   (mehrdeutige oder unvollständige Zuordnung)
  Blocked          (unzulässiges Format/Pfad)
  Failed           (Parser-, Validierungs- oder Konvertierungsfehler)
  Canceled
```

Jeder Übergang wird mit Zeitstempel, Anzahl, Dauer und Fehlercode protokolliert. `SourceProjectReady` ist ein bewusst begrenzter Zwischenstand für Phase 4.2: Quelle und Vorschau sind nutzbar, aber es gibt kein verifiziertes `Converted/`. Ein vollständiges CharacterProject wird erst bei `ProjectReady` sichtbar; unvollständige Zwischenstände bleiben als Scan-Session erhalten, aber nicht als fertiges CharacterProject.

#### Wer besitzt den Ablauf?

| Verantwortung | Eigentümer | Regel |
|---|---|---|
| Dateien finden, Pfade prüfen, hashen, Duplikate | additiver `FileInventoryService` in `OnyxStudio.Assets` | nutzt vorhandenen `FileHasher` und `AssetPathGuard`; ersetzt keine Phase-3-Datei |
| Format erkennen, Metadaten und Graph | `OnyxStudio.Characters` | Scanner klassifiziert; Inventar liefert nur Dateien und Hashes |
| Import-Zustandsmaschine und Transaktion | `CharacterImportCoordinator` in `OnyxStudio.Characters` | einziger Eigentümer von `Received` bis `ProjectReady`; kein UI-Code setzt Zustände |
| Scene-IR, Validierung, kanonischer Writer | `OnyxStudio.Scene` | `ICanonicalSceneWriter` und Implementierungen liegen ausschließlich hier |
| Batch, Konvertierung, Verifikation | `OnyxStudio.Conversion` | erzeugt Jobs und ruft `ICanonicalSceneWriter`; schreibt nie direkt ein fertiges Projekt |
| Projektdateien schreiben | `CharacterProjectStore` in `OnyxStudio.Characters` | nur nach bestandener Validierung; atomare Finalisierung |
| Anzeige | `OnyxStudio.App` | beobachtet Fortschritt und Review-Zustand; keine fachliche Zustandsänderung |

Der Coordinator besitzt die Transaktion. Schlägt eine Phase fehl, markiert er die Scan-Session als `Failed` oder `ReviewRequired` und entfernt ein temporäres Projekt. `Converted/` wird erst ab Phase 4.4 von der Conversion-Engine gefüllt; bis dahin bleibt es leer.

---

## 5. Formatstrategie im Detail

### 5.1 FBX

**Rollen:** statische Meshes, skinned Meshes, Skelette, Animationen, Morph Targets, eingebettete/externe Material- und Texturreferenzen.

**Lesen:**

- Assimp `ImportFile` mit `Triangulate`; **kein** `PreTransformVertices`.
- Scene-Graph, Meshes, Bones, Offset-Matrizen, Animationsstacks und Materialien auslesen.
- FBX-Einheiten über den vorhandenen `FbxUnitReader` lesen und im SceneIR speichern.
- Achsen und Forward/Up aus Metadaten übernehmen; fehlende Angaben als Warnung.
- Eingebettete Texturen nur extrahieren, wenn der Parser die Bytes verlustfrei liefert; sonst als `not-extractable` markieren, nicht als vorhanden vortäuschen.
- Animationstakes: Namen, Dauer, Ticks/sec und Kanäle erfassen; fehlende Ziel-Bones validieren.

**Schreiben:**

- Primär: armaturbewusstes FBX über einen neuen Blender-Skriptpfad.
- Fallback: Assimp-FBX-Export, nur nach erfolgreicher UE-Importprüfung.
- Kein `object_types={"MESH"}` für Characters; Armature und Mesh müssen gemeinsam exportiert werden.
- Keine stillschweigende Reduktion der Bone-Anzahl oder Gewichte.

**Risiken:** FBX-Versionen, Einheiten, Achsen, unterschiedliche Animationstakes, fehlerhafte Gewichte, Materialverluste. Jede dieser Eigenschaften braucht ein Fixture.

### 5.2 glTF 2.0 / GLB

**Rollen:** kanonisches Vorschauformat, Skin-/Animations-/Morph-Transport, PBR-Materialien.

**Lesen:**

- GLB-Header und JSON-Chunk validieren; externe `.bin`- und Bildpfade ausschließlich innerhalb des Import-Roots auflösen.
- `skins`, `animations`, `meshes`, `materials`, `textures`, `images`, `nodes`, `scenes` auswerten.
- PBR: `baseColorTexture`, `metallicRoughnessTexture` (G=Roughness, B=Metallic), `normalTexture`, `occlusionTexture` (R=AO), `emissiveTexture`, `alphaMode`, `alphaCutoff`.
- Specular nur über `KHR_materials_specular`: `specularTexture` liegt im Alpha-Kanal (Stärke, linear); `specularColorTexture` liegt in RGB und ist **sRGB**. Ohne diese Trennung wird Specular-Color fälschlich linear behandelt.
- Erweiterungen nur übernehmen, wenn der Loader sie unterstützt; unbekannte required extensions blockieren die Konvertierung mit klarer Meldung.
- Draco/KTX2/meshopt nur mit explizit vorhandenem Decoder; sonst nicht als unterstützt melden.

**Schreiben:**

- GLB als kanonisches Austausch- und Vorschauformat.
- Assimp-GLB-Writer zuerst verwenden; wenn Materialduplikate oder Skin-Abweichungen die Prüfung nicht bestehen, `ICanonicalSceneWriter` mit SharpGLTF.Core (MIT) neu implementieren.
- Kein unnötiges Zusammenführen von Meshes oder Material-Slots.
- Nach dem Schreiben immer unabhängig re-importieren.

### 5.3 OBJ + MTL

- Bestehender statischer Pfad bleibt erhalten.
- MTL-Referenzen (`map_Kd`, `map_Bump`, `map_Ns`, `map_d`) als explizite Materialevidenz lesen.
- Keine Skelette, Animationen oder Morph Targets.
- Ein OBJ-Character ist ein statischer Character und wird als solcher markiert; Animationen sind dann nicht verfügbar.

### 5.4 PSK

- ActorX-Chunkformat: `ACTRHEAD`, Punkte, Wedges, Faces, Materialien, Referenz-Bones, Influences.
- 64-Byte-Namen, Little-Endian, Material- und Bone-Records mit fester Größe.
- Defensiv lesen: Chunk-Grenzen, Counts, Größenüberläufe, maximal erlaubte Werte, keine Blind-Allokation.
- Nur Varianten unterstützen, die getestet sind. PSKX/Extra-UV-/Normal-Varianten benötigen eigene Parser und Fixtures.
- Kein stilles Auffüllen fehlender Bones oder Gewichte.

### 5.5 PSA

- `ANIMHEAD`, Bone-Liste, `AnimInfo`, `QuatAnimKey`.
- Jede Animation gegen das zugeordnete PSK-Skelett prüfen.
- Zeitbasis aus `AnimRate`, `NumRawFrames` und Key-Zeit ableiten; Rundungsfehler tolerieren, aber im Bericht ausweisen.
- PSA ohne passendes PSK ist eine fehlende Abhängigkeit, keine eigenständige Character-Datei.

### 5.6 Texturen

- PNG/TGA/JPG/JPEG wie vorhanden lesen.
- DDS über Magick.NET lesen; für Vorschau und UE als PNG ausgeben.
- Originaldatei nie überschreiben, nie unnötig neu komprimieren.
- Verifiziert ist bisher nur ein einfaches DDS (16×8, Magick.NET schreiben/lesen). BC1/BC3/BC5/BC7, DX10-Header, Cubemaps, Arrays und Volume Textures sind **Ziel-/Testfälle, noch nicht freigegeben**. Jede Variante braucht ein eigenes Fixture; bis dahin lautet der Status `test-gated`, nicht `supported`. Cubemaps/Arrays/Volumes werden erkannt und als „nicht unterstützt“ gemeldet, nicht falsch als 2D behandelt.
- Alpha, Auflösung, Farbraum und Hashes im Manifest speichern.
- Keine automatische Hochskalierung, kein stilles Downscaling.

### 5.7 JSON/XML

- JSON mit Größen-, Tiefen- und Tokenlimits; keine unkontrollierte Deserialisierung beliebiger Typen.
- XML mit `DtdProcessing = Prohibit`, `XmlResolver = null`; keine External Entities.
- Schemas nur für bekannte Profile (Material, Physik, Skeleton-Metadaten); unbekannte Schlüssel bleiben als `extras` erhalten.
- Keine Skripte, keine Makros, keine URLs aus Metadaten ausführen.

---

## 6. Domänenmodell

Das folgende Modell ist ein Entwurf, keine bereits implementierte API.

```csharp
enum AssetClass
{
    Mesh, Texture, Material, Skeleton, Animation,
    Physics, Icon, Metadata, Unknown, Blocked
}

enum PartRole
{
    Body, Head, Hair, FaceAccessory, UpperBody, LowerBody,
    Hands, Feet, Tail, Attachment, Custom, Unknown
}

enum RelationKind
{
    UsesTexture, UsesMaterial, UsesSkeleton, ContainsBone,
    AnimatesSkeleton, HasLod, HasPhysics, HasIcon, ReferencesFile
}

enum RelationState
{
    Confirmed, Probable, Ambiguous, Missing, Rejected
}

sealed record Evidence(
    string Kind,          // parser-reference, material-slot, skeleton-hash, folder-token, image-analysis, ...
    string Value,
    double Strength,      // 0..1, nachvollziehbar
    string Source);       // Datei + JSON-Pointer/Chunk/Offset

sealed record AssetNode(
    string Id,
    string SourcePath,
    string? Sha256,              // null bei nicht extrahierbarem Embedded-Asset
    long SizeBytes,
    AssetClass Class,
    string? Format,
    bool IsEmbedded,
    string? ParentAssetId,
    string? Fragment,
    string? MaterializedPath,
    string ExtractionState,      // file, sidecar, extracted, not-extractable
    string? License,
    string Provenance,           // user-supplied, licensed, unknown
    IReadOnlyDictionary<string, string> Metadata,
    IReadOnlyList<Evidence> Evidence);

sealed record AssetRelation(
    string FromId,
    string ToId,
    RelationKind Kind,
    double Confidence,
    RelationState State,
    IReadOnlyList<Evidence> Evidence);

sealed record BoneInfo(
    int Index,
    string Name,
    int ParentIndex,
    Matrix4x4 BindWorld,
    Matrix4x4 Offset);

sealed record SkeletonInfo(
    string Id,
    IReadOnlyList<BoneInfo> Bones,
    string Fingerprint,
    string Unit,
    string AxisConvention);

sealed record AnimationClip(
    string Id,
    string Name,
    double DurationSeconds,
    double TicksPerSecond,
    int ChannelCount,
    int KeyframeCount,
    string? TargetSkeletonId,
    IReadOnlyList<string> Warnings);

sealed record MaterialChannel(
    string Name,          // BaseColor, Normal, Roughness, Metallic, SpecularStrength, SpecularColor, Opacity, Emissive, AO
    string? TextureId,
    Vector4? Factor,
    string ColorSpace,    // srgb oder linear
    double Confidence,
    IReadOnlyList<Evidence> Evidence);

sealed record CharacterPart(
    string Id,
    PartRole Role,
    IReadOnlyList<string> MeshIds,
    string? SkeletonId,
    IReadOnlyList<string> MaterialIds,
    IReadOnlyList<string> LodMeshIds,
    double Confidence,
    RelationState State);

sealed record CharacterCandidate(
    string Id,
    string Name,
    IReadOnlyList<CharacterPart> Parts,
    string? SkeletonId,
    IReadOnlyList<string> AnimationIds,
    IReadOnlyList<string> PhysicsIds,
    IReadOnlyList<string> IconIds,
    double Confidence,
    IReadOnlyList<string> BlockingIssues);
```

IDs werden aus Inhalt und stabilen Pfadanteilen abgeleitet, nicht aus der Reihenfolge im Ordner. Ein erneuter Scan desselben Inhalts soll dieselben IDs erzeugen, solange keine strukturelle Änderung vorliegt.

### 6.1 SceneIR – verbindlicher Zwischenstand

`SceneIR` ist die zentrale, verlustarme Repräsentation zwischen Import und Konvertierung. `MeshInfo` bleibt die statische Zusammenfassung für den Asset Browser und wird **nicht** zum Character-Modell erweitert. Das SceneIR wird als `Dependencies/scene-ir.json` gespeichert und aus dem kanonischen GLB ableitbar gehalten.

```csharp
sealed record SceneDocument(
    string Id,
    string SourceAssetId,
    string Unit,
    string AxisConvention,
    IReadOnlyList<SceneNode> Nodes,
    IReadOnlyList<MeshData> Meshes,
    IReadOnlyList<SkeletonData> Skeletons,
    IReadOnlyList<MaterialData> Materials,
    IReadOnlyList<AnimationData> Animations,
    IReadOnlyList<PhysicsMetadata> Physics);

sealed record SceneNode(
    string Id, string Name, string? ParentId,
    Vector3 Translation, Quaternion Rotation, Vector3 Scale);

sealed record MeshData(
    string Id, string Name,
    IReadOnlyList<Vector3> Positions,
    IReadOnlyList<Vector3>? Normals,
    IReadOnlyList<Vector2>? TexCoords,
    IReadOnlyList<int> Indices,
    IReadOnlyList<SubMesh> SubMeshes,
    SkinData? Skin,
    IReadOnlyList<MorphTarget> MorphTargets,
    Bounds Bounds,
    LodInfo? Lod);

sealed record SubMesh(
    int IndexOffset, int IndexCount,
    int MaterialSlot, string MaterialSlotName);

sealed record SkinData(
    string SkeletonId,
    IReadOnlyList<VertexInfluences> Vertices);

sealed record VertexInfluences(
    int VertexIndex,
    IReadOnlyList<BoneWeight> Weights);

sealed record BoneWeight(int BoneIndex, float Weight);

sealed record SkeletonData(
    string Id, string Name,
    IReadOnlyList<BoneInfo> Bones,
    string Fingerprint, string TopologyHash);

sealed record MorphTarget(
    string Name,
    IReadOnlyList<Vector3> PositionDeltas,
    IReadOnlyList<Vector3>? NormalDeltas,
    IReadOnlyList<Vector3>? TangentDeltas);

sealed record LodInfo(int Level, string LogicalMeshName, string? ParentMeshId);

sealed record MaterialData(
    string Id, string Name,
    IReadOnlyList<MaterialChannel> Channels,
    string AlphaMode, double AlphaCutoff,
    IReadOnlyDictionary<string, string> Extras);

sealed record AnimationData(
    string Id, string Name, double DurationSeconds,
    double TicksPerSecond,
    IReadOnlyList<AnimationTrack> Tracks,
    IReadOnlyList<string> Warnings);

sealed record AnimationTrack(
    string TargetNode, string? TargetBone,
    string Interpolation,
    IReadOnlyList<Keyframe> Keys);

sealed record Keyframe(
    double TimeSeconds,
    Vector3? Translation,
    Quaternion? Rotation,
    Vector3? Scale,
    IReadOnlyList<float>? MorphWeights);

sealed record PhysicsMetadata(
    string Id, string SourceAssetId,
    string Kind,                 // body, collider, joint, cloth, metadata-only
    string? TargetBone,
    string SupportStatus,        // supported, metadata-only, unsupported
    IReadOnlyDictionary<string, string> Data,
    IReadOnlyList<string> Warnings);
```

Regeln:

- Meshes werden nicht unnötig zusammengeführt; SubMeshes erhalten ihre Material-Slot-Zuordnung.
- Skin-Gewichte bleiben pro Vertex erhalten; das Zielprofil (4 oder 8 Influences) wird erst bei der Konvertierung angewandt und validiert.
- Animationen speichern echte Tracks und Keys, nicht nur Zähler. `AnimationClip` aus dem Domänenmodell ist die Zusammenfassung; `AnimationData` ist die Nutzlast.
- Morph Targets werden nur angelegt, wenn der Importer echte Deltas liefert.
- Physik bleibt in Phase 4.1–4.4 **Metadaten**. Es gibt keine Simulation und keine erfundene Physik-Asset-Erzeugung.
- Das SceneIR enthält keine Dateipfade als Wahrheit; Assets werden über IDs referenziert.

### 6.2 Eingebettete Sub-Assets und Materialisierung

Skelette, Materialien, Animationen und Texturen können in einer FBX-/glTF-/PSK-Datei eingebettet sein. Sie werden als logische `AssetNode`s modelliert, auch wenn sie keine eigene Datei haben:

```text
embedded:<parentSha256>:<class>:<stableFragmentNameOrIndex>
```

Zusätzliche Felder am `AssetNode`:

```csharp
bool IsEmbedded;
string? ParentAssetId;
string? Fragment;            // z. B. skeleton:0, animation:Idle, material:Body
string? MaterializedPath;    // Pfad im Projekt, falls als Sidecar/Datei geschrieben
string ExtractionState;      // sidecar, extracted, not-extractable
```

Materialisierung:

- Die übergeordnete Datei bleibt unverändert in `Source/Meshes/`.
- Ein eingebettetes Skelett erhält einen Sidecar `Source/Skeletons/<id>.json` mit Bones, Bind Pose, Fingerprint und `embeddedFrom`.
- Ein eingebettetes Material erhält `Source/Materials/<id>.json` mit Kanälen, Quellen und `embeddedFrom`.
- Eine eingebettete Animation erhält `Source/Animations/<id>.json` mit Tracks/Keys und `embeddedFrom`; die Originalanimation bleibt zusätzlich in der Eltern-FBX/GLB.
- Eine eingebettete Textur wird nur dann als Binärdatei extrahiert, wenn der Parser die Bytes verlustfrei liefert (`Source/Textures/embedded/<id>.<ext>`); sonst bleibt sie `not-extractable` und wird als fehlende Abhängigkeit gemeldet.
- Es werden **keine** FBX-/GLB-Binärteile erfunden, die der Quellparser nicht liefert.
- `Sha256` eines Sidecars ist der Hash des Sidecar-Inhalts, nicht der Eltern-Datei. Die Elternbeziehung steht in `ParentAssetId` und `Fragment`.

Der Bericht zählt Dateien und logische Assets getrennt: `files.*` kommt aus dem Inventar, `meshes.found`/`materials.found` usw. zählen logische Assets inklusive eingebetteter Sub-Assets. `meshes.files` und `materials.embedded` machen die Differenz sichtbar.

---

## 7. Automatic Asset Scanner

### 7.1 Ablauf

1. **Intake:** Ordner oder Mehrfachauswahl; Quellordner read-only behandeln; Zielprojekt separat.
2. **Enumerate:** rekursiv, deterministisch sortiert; Dateien und Verzeichnisse mit Fehlern erfassen; versteckte/systemische Dateien nicht stillschweigend auslassen, sondern mit Grund führen.
3. **Probe:** Magic Bytes, Header, Endung und optional Parser-Sonde. Die Endung ist nur ein Hinweis.
4. **Hash:** SHA-256 und Größe; exakte Duplikate gruppieren.
5. **Metadata:** formatspezifische Parser; Referenzen und Asset-IDs extrahieren.
6. **Classify:** AssetClass, Format, Rolle, Unterstützungsstatus.
7. **Graph:** Knoten und Kanten mit Evidenz; fehlende Ziele als `Missing`.
8. **Report:** jeder gefundene Pfad erhält einen Eintrag; nichts verschwindet.

#### Gemeinsame Inventarisierung statt zweitem Scanner

Die Dateisuche, Pfadprüfung, Hash- und Duplikaterkennung werden in einem additiven `FileInventoryService` in `OnyxStudio.Assets` gekapselt. Er nutzt den vorhandenen `FileHasher` und `AssetPathGuard`; bestehende Phase-3-Dateien werden nicht verändert. Der neue Character-Scanner konsumiert das Inventar und ergänzt nur Klassifikation, Metadaten und Graph. Damit entstehen keine zwei unabhängigen Hash-/Dedupe-Implementierungen.

### 7.2 Dateierkennung

Mindestens prüfen:

| Format | Signatur / Erkennung |
|---|---|
| FBX | `Kaydara FBX Binary  \0` oder ASCII-Header |
| glTF | JSON mit `asset.version` |
| GLB | `glTF`-Magic, Version, Chunk-Längen |
| OBJ | Textstruktur mit `v`, `f`, `mtllib` |
| MTL | Textstruktur mit `newmtl`, `map_*` |
| PNG | `89 50 4E 47 0D 0A 1A 0A` |
| JPEG | `FF D8 FF` |
| DDS | `DDS ` |
| TGA | kein zuverlässiger Magic; Footer/Header und Parser-Sonde |
| PSK | `ACTRHEAD` |
| PSA | `ANIMHEAD` |
| JSON | UTF-8/UTF-16-Text mit gültigem Root |
| XML | XML-Deklaration/Parse |
| ZIP | `PK\x03\x04` – in Phase 4.1 **nicht** automatisch entpacken |
| UAsset/Pak | blockiert; nicht parsen |

### 7.3 Metadaten und Referenzen

- **FBX:** Header-Version, Einheiten, Achsen, Materialnamen, Texturpfade, Animationsstacks, Bones, Morph Targets (soweit Assimp sie liefert).
- **glTF/GLB:** Buffer-/Bildreferenzen, Material-Slots, Skins, Animationsnamen, Node-Namen, Extensions, `extras`.
- **OBJ/MTL:** `mtllib`, `usemtl`, `map_*`, Materialparameter.
- **PSK:** Materialnamen, Bone-Namen, Bone-Hierarchie, Gewichte, Referenzpose.
- **PSA:** Animationsname, Gruppe, Bone-Liste, Frame-/Zeitdaten.
- **Texturen:** Dimension, Alpha, Format, Farbraumhinweis, DDS-Kompressionsformat.
- **JSON/XML:** nur bekannte Schlüssel; unbekannte Daten bleiben als `extras`.

### 7.4 Duplikate

- Exakte Duplikate: gleicher SHA-256 und gleiche Größe.
- Kein Löschen, kein Überschreiben. Ein kanonischer Knoten wird bestimmt; alle Pfade bleiben im Graph und im Bericht.
- Ähnliche, aber nicht identische Dateien (andere Kompression, andere Metadaten) werden als „near duplicate“ geführt, nicht automatisch zusammengeführt.
- Texturen mit gleichem Bildinhalt, aber unterschiedlicher Farbreduktion, gelten nicht automatisch als identisch.

### 7.5 Unbekannte und blockierte Dateien

Jede unbekannte Datei erhält:

- Pfad, Größe, SHA-256;
- erkannte Signatur oder „keine Signatur“;
- Grund der Nichtunterstützung;
- optional einen Vorschau-Hinweis (nur wenn sicher lesbar);
- Status `Unknown`, nie `Ignored`.

Blockierte Dateien erhalten zusätzlich den Grund `protected-format`, `protected-path` oder `unsafe-content`. Sie werden nicht in die Konvertierung gegeben.

### 7.6 Grenzen und Sicherheit

- Maximale Rekursionstiefe, Dateianzahl und Dateigröße konfigurierbar; Standardwerte werden dokumentiert.
- Symlinks, Junctions und Reparse Points nicht verfolgen; als Warnung erfassen.
- Lange Windows-Pfade unterstützen; Pfadnormalisierung und Root-Enthaltsamkeit prüfen.
- Keine Archive automatisch entpacken (ZIP-Bomben, Zip-Slip). Archive sind in Phase 4.1 nur „unknown“, später optional mit sicherem Extractor.
- Keine Datei aus dem Importordner ausführen.
- Keine Netzwerkzugriffe beim Scannen.
- Abbruch an jeder Datei; keine halben Projekte.

### 7.7 Dependency Graph

Gespeichert als JSON im Projekt und optional als SQLite-Index:

```json
{
  "schemaVersion": "1.0",
  "nodes": [
    { "id": "mesh:...", "path": "Source/Meshes/Body.fbx", "class": "Mesh" },
    { "id": "tex:...", "path": "Source/Textures/Body_D.png", "class": "Texture" },
    { "id": "skel:...", "path": "Source/Meshes/Body.fbx#skeleton", "class": "Skeleton" }
  ],
  "edges": [
    {
      "from": "mesh:...",
      "to": "tex:...",
      "kind": "UsesTexture",
      "state": "Confirmed",
      "confidence": 0.97,
      "evidence": [
        { "kind": "parser-reference", "value": "materials[0].baseColorTexture", "strength": 0.98, "source": "Body.fbx" }
      ]
    }
  ]
}
```

Jede Kante ist nachvollziehbar. Eine Kante ohne Evidenz ist ungültig; sie wird nicht geschrieben. Die Graph-Validierung prüft zusätzlich fehlende Ziele, Zyklen und doppelte Kanten und meldet sie als Review- oder Fehlerfall.

---

## 8. Beziehungsinferenz und Konfidenz

### 8.1 Evidenzgewichte

| Evidenz | Basisgewicht | Anmerkung |
|---|---:|---|
| Explizite Parser-Referenz | 0.98 | z. B. glTF-Texture-Index, MTL-Pfad |
| Skeleton-Fingerprint | 0.95 | Names-/Hierarchie-/Bind-Pose-Hash |
| Material-Slot-Name exakt | 0.88 | Mesh-Slot zu Materialname |
| Asset-ID/Metadaten-ID | 0.90 | nur wenn wirklich im Format vorhanden |
| Eindeutiger Ordner-/Dateiname | 0.65 | allein nie ausreichend |
| Nachbarschaft im Ordner | 0.55 | nur unterstützend |
| Bildanalyse (Alpha, Normalenverteilung) | 0.50 | nur unterstützend |
| Fuzzy-Namensähnlichkeit | 0.45 | nur Vorschlag |

### 8.2 Kombination

```text
base = max(evidence.strength × evidence.weight)
corroboration = min(0.12, 0.04 × (number of distinct strong evidence kinds - 1))
conflictPenalty = 0.20 × number of conflicting strong relations
score = clamp(base + corroboration - conflictPenalty, 0, 0.99)
```

Schwellen:

- **Confirmed:** `score >= 0.85` und keine Konflikte.
- **Probable:** `0.65 <= score < 0.85`; automatisch übernehmen, aber im Bericht als Prüfhinweis führen.
- **Ambiguous:** `0.45 <= score < 0.65`; Review erforderlich.
- **Rejected:** `< 0.45`; nicht übernehmen.

Zusätzliche harte Regeln:

- Eine Beziehung, die ausschließlich auf Dateinamen beruht, erreicht höchstens 0.65 und ist damit nie automatisch bestätigt.
- Zwei Kandidaten innerhalb von 0.08 gelten als mehrdeutig.
- Skelett-Kompatibilität ist ein Gate, keine Konfidenz: Ein hoher Namensscore darf ein inkompatibles Skelett nicht überschreiben.
- Material-/Textur-Zuordnungen mit Widerspruch zwischen expliziter Referenz und Kanalanalyse werden zugunsten der expliziten Referenz aufgelöst und als Warnung geführt.

### 8.3 Beispiel

`Body.fbx` enthält ein Skelett `Root/Hips/Spine`, eine Material-Slot `Body`, und referenziert `Body_D.png`. Zusätzlich liegt `Body_N.png` im selben Ordner:

- Mesh → Skelett: expliziter Skin-Referenz + Skeleton-Fingerprint = bestätigt.
- Mesh → `Body_D.png`: Material-Slot und Parser-Referenz = bestätigt.
- Mesh → `Body_N.png`: nur Ordner-/Namensnähe = wahrscheinlich, Review-Hinweis.
- `Body_M.png` ohne Materialreferenz und ohne Kanalhinweis = mehrdeutig; nicht automatisch als Metallic zuweisen.

---

## 9. Character Detection und Assembly Engine

### 9.1 Keine feste Teilegrenze

Ein Character besteht aus **mindestens einem Mesh**. Ist das Mesh skinned, ist ein konsistentes Skelett erforderlich. Body und Head sind empfohlen, aber keine Pflicht. Die Anzahl der Teile ist unbegrenzt. Rollen sind Hinweise, keine geschlossene Aufzählung.

### 9.2 Skeleton-Cluster

1. Alle Skelette aus Scene-Daten und Metadaten sammeln.
2. Fingerprint berechnen.
3. Gleiche Fingerprints = ein Cluster.
4. Abweichende Namen bei gleicher Topologie = eigener Cluster mit `topology-only`; explizites Mapping nötig.
5. Unterschiedliche Bind Poses = eigener Cluster; niemals stillschweigend mischen.

### 9.3 Mesh-Zuordnung

Priorität:

1. Skin-Referenz im Mesh (Bones/Weights).
2. Skeleton-Fingerprint.
3. Explizite Material-/Metadatenreferenz.
4. Ordner- und Namenskontext.
5. Geometrie-/Bounds-Nähe nur als schwache Unterstützung.

Ein Mesh ohne Skelett kann ein starres Anbauteil sein. Es wird als `unskinned` markiert und einem Character nur angehängt, wenn eine explizite Referenz oder eine starke, nachvollziehbare Evidenz besteht.

### 9.4 Rollen

Rollen werden aus mehreren Signalen abgeleitet:

- Ordnernamen (`Body`, `Head`, `Hair`, `Accessory`, `Weapon`, ...);
- Mesh-/Materialnamen;
- Position und Bounds relativ zum Skelett;
- Slot-Namen;
- optionale Benutzerprofile.

Die Tokenliste ist konfigurierbar und mehrsprachig erweiterbar. Ein unbekannter Teil bleibt `Unknown`, wird aber nicht verworfen. Es gibt keine Regel „höchstens N Teile“.

### 9.5 LODs

LOD-Muster:

- `_LOD0`, `_LOD1`, `.LOD1`, `_0`/`_1` nur bei eindeutigem Kontext;
- gleicher logischer Basisname;
- gleiches Skelett und kompatible Material-Slots;
- überlappende Bounds.

LODs werden zu einem CharacterPart zusammengefasst. LOD0 ist die Vorschau; weitere LODs bleiben im Projekt und im Bericht. Ein LOD darf nicht als zusätzlicher Body oder als separates Character-Teil erscheinen. Widersprüchliche LOD-Zuordnungen werden als mehrdeutig markiert.

### 9.6 Assembly-Algorithmus

```text
1. Scan-Ergebnis und Graph laden.
2. Skeleton-Cluster bilden.
3. Skinned Meshes den Clustern zuordnen.
4. Unskinned Meshes als Kandidaten für Anbauteile führen.
5. Rollen inferieren; Konflikte markieren.
6. LOD-Gruppen bilden.
7. Materialien und Texturen an Slots binden.
8. Animationen gegen Cluster prüfen und zuordnen.
9. Physik/Icons/Metadaten über explizite Referenzen anhängen.
10. Character-Kandidaten bilden, nicht sofort einen einzigen Character erzwingen.
11. Validieren: Geometrie, Skelett, Materialien, Abhängigkeiten.
12. Besten Kandidaten nur bei bestandener Validierung und ausreichender Konfidenz auswählen.
13. Sonst Review-Zustand mit Alternativen und Evidenz anzeigen.
```

### 9.7 Mehrere Characters in einem Ordner

Ein Exportordner kann mehrere Characters enthalten. Die Engine bildet mehrere Kandidaten und zeigt sie getrennt an. Sie darf nicht alle Meshes in einen Character zwingen. Der Benutzer kann einen Kandidaten auswählen oder alle als separate Projekte erzeugen.

### 9.8 Mindestkriterien für ein CharacterProject

- mindestens ein Mesh mit gültiger Geometrie;
- bei skinned Mesh: gültiges Skelett und plausible Gewichte;
- Material-Slots vorhanden oder explizit als fehlend dokumentiert;
- keine blockierten Dateien im Character-Satz;
- keine ungelösten harten Abhängigkeiten (fehlende Textur ist eine Warnung, fehlendes Skelett bei skinned Mesh ein Fehler);
- Konvertierung und Verifikation erfolgreich.

Ein Projekt mit Warnungen ist erlaubt, wenn die Warnungen sichtbar und die Kernfunktionen nutzbar sind. Ein Projekt mit stillen Fehlern ist nicht erlaubt.

---

## 10. Materialrekonstruktion

### 10.1 Kanäle

| Kanal | Quellen | Farbraum | Packing |
|---|---|---|---|
| Base Color | explizite Referenz, `_D`/`_BaseColor`/`_Albedo`, Materialfactor | sRGB | eigenständig |
| Normal | `_N`/`_Normal`, glTF `normalTexture` | linear | RGB |
| Roughness | `_R`/`_Roughness`, glTF G-Kanal | linear | ORM G |
| Metallic | `_M`/`_Metallic`, glTF B-Kanal | linear | ORM B |
| Specular Strength | `_S`/`_Specular`, glTF `KHR_materials_specular.specularFactor`/`specularTexture` (A) | linear | eigenständig/Extension |
| Specular Color | `_SpecularColor`, glTF `specularColorFactor`/`specularColorTexture` (RGB) | **Textur sRGB; Faktor linear** | eigenständig/Extension |
| Opacity | Alpha-Kanal, `_O`/`_Opacity`, `alphaMode` | sRGB nur für Farbanteile | Alpha |
| Emissive | `_E`/`_Emissive`, glTF `emissiveTexture` | sRGB | RGB + Factor |
| AO | `_AO`/`_Occlusion`, glTF R-Kanal | linear | ORM R |

### 10.2 Rekonstruktionsschritte

1. Materialdefinition und Slots lesen.
2. Explizite Texturreferenzen binden.
3. Fehlende Kanäle über Namens-/Metadatenhinweise vorschlagen.
4. Gepackte Maps erkennen und nur bei belastbarer Evidenz entpacken.
5. Farbraum und Alpha-Modus setzen.
6. Fehlende Informationen als Warnung melden; keine Platzhaltertextur als echtes Asset ausgeben.
7. Portables PBR-Material schreiben.
8. Vorschau rendern und Benutzerkorrekturen ermöglichen.

#### Bildanalyse als unterstützende Evidenz

Die Kanalanalyse ist kein Ersatz für Material-Semantik. Sie liefert nur Hinweise mit maximal 0.50 Gewicht und wird nie allein als bestätigt gewertet:

- **Alpha:** Anteil der Pixel mit Alpha < 0.99, Verteilung und Randbereiche. Ein Alpha-Kanal in einer Base-Color-Textur bedeutet nicht automatisch Opacity; `alphaMode` und Materialreferenz entscheiden.
- **Normalmap:** Blau-Dominanz und typische RGB-Verteilung einer Tangent-Space-Normalmap; R/G nahe 0.5, B überwiegend hoch. Ein flaches oder falsch kodiertes Bild wird nicht als Normalmap übernommen.
- **Graustufen:** Kanalvarianz und Korrelation für Roughness/Metallic/AO-Kandidaten. Ein graues Bild ist ohne Slot-/Metadatenhinweis nicht automatisch Roughness.
- **Konstante Maps:** geringe Varianz und wenige eindeutige Werte; als Faktor-Kandidat melden, nicht als Textur erfinden.
- **Gepackte Maps:** Kanalverteilung und explizite ORM-/MRAO-Hinweise. R/G/B werden nur bei belastbarer Evidenz getrennt; die Vorschau zeigt den Vorschlag, die Overrides bleiben editierbar.
- **Farbraum:** wird nicht aus Pixelmittelwerten geraten. Die Semantik des Kanals (Base Color/Emissive/Specular-Color = sRGB; Normal/Roughness/Metallic/AO/Specular-Strength = linear) bestimmt die Behandlung.

Schwellenwerte sind konfigurierbar und werden im Bericht als Evidenz dokumentiert. Ein Bild mit auffälliger Statistik, aber ohne Materialbezug, bleibt ein Kandidat für den Review, keine automatische Zuordnung.

### 10.3 Portables PBR-Material

Das interne Material enthält mindestens:

```json
{
  "name": "Body",
  "baseColor": { "texture": "tex:...", "factor": [1, 1, 1, 1], "colorSpace": "srgb" },
  "metallicRoughness": { "texture": "tex:...", "metallicFactor": 1.0, "roughnessFactor": 1.0 },
  "normal": { "texture": "tex:...", "scale": 1.0 },
  "occlusion": { "texture": "tex:...", "strength": 1.0 },
  "emissive": { "texture": "tex:...", "factor": [0, 0, 0] },
  "specular": {
    "strength": { "texture": "tex:...", "factor": 0.5, "colorSpace": "linear" },
    "color": { "texture": "tex:...", "factor": [1, 1, 1], "colorSpace": "srgb" }
  },
  "alphaMode": "OPAQUE",
  "alphaCutoff": 0.5,
  "extras": { "source": "Body.mtl", "confidence": 0.91 }
}
```

`colorSpace` in diesem Beispiel bezeichnet die **Textur**. Faktoren werden unabhängig davon linear gespeichert; bei glTF wird `specularColorFactor` ebenfalls linear interpretiert.

### 10.4 Benutzerkorrekturen

Überschreibungen liegen getrennt von den Quellen, zum Beispiel `Materials/overrides.json`:

```json
{
  "schemaVersion": "1.0",
  "overrides": [
    {
      "materialId": "mat:...",
      "channel": "Roughness",
      "textureId": "tex:...",
      "reason": "User correction",
      "updatedUtc": "2026-12-12T00:00:00Z"
    }
  ]
}
```

Die Overrides werden bei jedem erneuten Assembly angewandt. Quellen und automatische Zuordnungen bleiben nachvollziehbar; die Benutzerentscheidung gewinnt, wird aber im Bericht ausgewiesen.

### 10.5 Vorschau

- PBR-Beleuchtung mit Key/Rim/Fill und neutraler Umgebung.
- Base Color, Normalen, Roughness/Metallic, AO, Emissive und Alpha sichtbar.
- Materialliste mit Kanalstatus: automatisch, wahrscheinlich, mehrdeutig, fehlend.
- Kanal-Editor: Textur wählen, Faktor ändern, Farbraum/Packing bestätigen.
- Keine Behauptung „korrekt“, nur sichtbare Evidenz und Vorschau.

---

## 11. Skeletal-Mesh-Pipeline

### 11.1 Import

Ein neuer `AssimpSceneReader` ersetzt für Characters den statischen Importer:

```text
ImportFile(path, Triangulate)
  → Scene.Meshes
  → Mesh.Bones / Bone.VertexWeights / Bone.OffsetMatrix
  → Scene.RootNode / Node.Children
  → Scene.Animations
  → Mesh.MaterialIndex / Scene.Materials
```

`PreTransformVertices` ist für Characters verboten, weil es im Test Bones, Gewichte und Animationen entfernt hat. `JoinIdenticalVertices` wird nicht standardmäßig verwendet, weil es Topologie und Skin-Daten verändern kann.

### 11.2 Skeleton-Fingerprint

```text
canonicalBones = Bones
  .OrderBy(ParentIndex, then Index)
  .Select(b => new {
      name = NormalizeName(b.Name),
      parent = b.ParentIndex,
      bind = Quantize(b.BindWorld, 1e-4)
  })

fingerprint = SHA256(JsonSerializer.Serialize(canonicalBones))
```

Zusätzlich speichern:

- Bone-Anzahl;
- Root-Anzahl;
- maximale Tiefe;
- Namen der Roots;
- Bind-Pose-Einheit und Achsen;
- Hash der Topologie ohne Namen (`topologyHash`).

### 11.3 Skeleton Validator

Fehler, die die Konvertierung blockieren:

- keine Bones bei skinned Mesh;
- Zyklus in der Hierarchie;
- Parent-Index außerhalb des Bereichs;
- doppelte Bone-Namen;
- NaN/Infinity in Bind Pose oder Gewichten;
- Gewichtssumme pro Vertex außerhalb der Toleranz;
- Vertex referenziert Bone-Index außerhalb des Skeletts;
- Bone-Anzahl überschreitet das konfigurierte Zielprofil;
- LODs verwenden ein anderes Skelett;
- Bind Pose nicht invertierbar.

Warnungen:

- Bone ohne Gewichte;
- Gewichtssumme leicht normalisiert;
- mehr als das Zielprofil an Einflüssen, aber unter dem harten Limit;
- fehlende Material-Slots;
- fehlende Normalen/UVs;
- Skeleton ohne Root-Bone;
- Bones mit identischen Namen in unterschiedlichen Zweigen.

Automatische Korrekturen sind erlaubt, aber immer berichtet: Gewichte normalisieren, Null-Gewichte entfernen, redundante Bones nicht löschen. Alles, was die Semantik ändert, braucht eine Benutzerentscheidung.

### 11.4 Kompatibilität

Drei Stufen:

1. **Exact:** gleicher Fingerprint.
2. **Named mapping:** gleiche Bone-Namen und Parent-Beziehungen, aber andere Bind-Transforms innerhalb einer Toleranz.
3. **Topology only:** gleiche Hierarchie, andere Namen; erfordert explizites Mapping.
4. **Incompatible:** alles andere.

Nur Stufe 1 und 2 dürfen automatisch zusammengeführt werden. Stufe 3 ist ein Review-Fall. Stufe 4 wird abgelehnt. Es gibt keinen „best effort“-Merge.

### 11.5 LODs

LOD-Meshes müssen dasselbe Skelett und kompatible Material-Slots verwenden. Abweichungen werden als Fehler oder Warnung gemeldet, je nach Auswirkung. LODs werden nicht als eigenständige CharacterParts gezählt.

### 11.6 Morph Targets und Shape Keys

Das Datenmodell sieht Morph-Ziele und Gewichte vor. Die erste Implementierung übernimmt sie nur, wenn Assimp/glTF sie tatsächlich liefert. Andernfalls:

- Bericht: „Morph Targets im Quellformat nicht erkannt“ oder „vom Importer nicht unterstützt“;
- keine erfundene Liste;
- keine Vorschau, die Morphs vortäuscht.

---

## 12. Animationspipeline

### 12.1 Import

- FBX/glTF: `Scene.Animations`, Kanäle, Keyframes, Dauer, Ticks/sec, Interpolation.
- PSA: eigener/externer Pfad; Bone-Namen und Zeitbasis gegen das PSK prüfen.
- Clipname, Gruppe, Quelle, Ziel-Skelett und Hash speichern.
- Keine Animation wird ohne Ziel-Skelett als Character-Animation übernommen.

### 12.2 Bone-Mapping und Kompatibilität

- Jeder Kanalname muss im Ziel-Skelett existieren.
- Fehlende Bones: Warnung, wenn nur ein Teil animiert wird; Fehler, wenn Root/Hips oder die Mehrheit fehlt.
- Zusätzliche Kanäle, die nicht zum Skelett gehören, werden ignoriert und berichtet.
- Automatisches Retargeting gibt es nicht. Ein späteres Mapping-Tool ist explizit und speichert die Zuordnung im Projekt.
- Keine stillschweigende Umbenennung von Bones.

### 12.3 Keyframe-Analyse

Erfassen:

- Dauer in Sekunden;
- Ticks/sec und Quell-Framerate;
- Anzahl Kanäle und Keys;
- Interpolation (Step/Linear/Cubic);
- Animation Curves und deren Zielkanäle;
- Root-Motion-Kanal, falls vorhanden;
- Loop-Hinweis, nur wenn Metadaten ihn belegen.

### 12.4 Vorschau

- `AnimationMixer` mit Clip-Auswahl.
- Play/Pause, Scrubbing, Geschwindigkeit, Loop.
- Timeline mit Zeit und Frame.
- Bone-Auswahl über `SkeletonHelper`/Raycaster.
- Morph-Gewichte, sobald unterstützt.
- Kein separates „Animationsfenster“, das den Character nicht zeigt.

### 12.5 Export und Prüfung

- FBX mit Armatur, Mesh und Action; oder GLB mit Skin und Animation.
- Nach dem Export: erneut importieren, Bone-Anzahl, Clip-Dauer, Kanalanzahl und Root-Transforms vergleichen.
- Toleranzen: Zeit ±1 Frame oder ±0.5 %, Transforms ±1e-4 in kanonischen Einheiten; konfigurierbar und im Bericht ausgewiesen.
- Abweichungen blockieren die Freigabe, wenn sie Bones oder Dauer betreffen; Materialabweichungen können Warnungen sein.

### 12.6 Facial, Morphs, Shape Keys

Diese Daten werden im Schema vorgesehen, aber erst nach dem Körper-/Skelett-MVP implementiert:

- Facial Bones und Facial Curves;
- Morph-Target-Animationen;
- Shape-Key-Gewichte;
- Material-Animationen, falls das Quellformat sie enthält.

Bis dahin gilt: nicht unterstützte Daten werden berichtet, nicht simuliert.

---

## 13. Conversion Engine

### 13.1 Kanonischer Pfad

```text
Quelle
  → FormatReader
  → SceneIR
  → Validatoren
  → Material Reconstruction
  → Canonical GLB (Vorschau/Archiv)
  → UE FBX (optional, armaturbewusst)
  → unabhängige Verifikation
  → CharacterProject/Converted
```

`SceneIR` ist die einzige Wahrheit während der Konvertierung. GLB und FBX sind Ausgabeformate, keine internen Zwischenstände, die ungeprüft weiterverwendet werden.

### 13.2 Batch und Zustände

```text
ConversionJob
  Queued → Running → Succeeded
                   → SucceededWithWarnings
                   → Failed
                   → Canceled
```

- Ein Job pro Datei oder pro Character-Teil.
- Fortschritt: Datei, Phase, Bytes/Elemente, Prozent.
- Abbruch: kooperativ; laufende Blender-Prozesse werden mit Prozessbaum beendet.
- Fehlerisolierung: eine fehlgeschlagene Textur darf nicht die gesamte Character-Konvertierung unsichtbar machen; der Fehler wird dem Teil zugeordnet.
- Geometrieprüfung: endliche Positionswerte, gültige Indexbereiche, degenerierte Dreiecke, fehlende Normalen/UVs, Bounds, Material-Slot-Indizes und LOD-Konsistenz. Kritische Geometriefehler blockieren die Freigabe.
- Keine halben Ausgabedateien: in temporäres Verzeichnis schreiben, nach erfolgreicher Prüfung atomar verschieben.

### 13.3 Einheiten und Koordinatensysteme

Kanonisch:

- Meter;
- rechtshändig;
- Y-up;
- -Z forward (glTF/Three-Konvention).

Quellen:

- FBX: Einheiten aus `FbxUnitReader`; Achsen aus FBX-Metadaten, sonst Warnung.
- glTF: Meter, Y-up, rechtshändig.
- OBJ: einheitenlos; Benutzerangabe oder Default 1 Einheit = 1 Meter, mit Warnung.
- PSK/PSA: Unreal-Einheiten und Z-up; explizite Konvertierung nötig.

Ziel Unreal:

- Zentimeter;
- linkshändig;
- Z-up;
- X forward.

Die Konvertierung umfasst Skalierung, Achsentausch und Handedness-Flip. Sie wird nicht nur über eine globale Skalierung erledigt. Nach der Konvertierung werden Bounds, Bone-Positionen und Root-Transforms gegen erwartete Werte geprüft.

### 13.4 Texturen

- Original unverändert.
- Vorschau/UE: PNG, sRGB oder linear je Kanal.
- DDS: dekodieren, Alpha erhalten, keine unnötige Neukompression.
- Keine automatische Größenänderung; optionales Downscaling nur als explizite Benutzeroption.
- Hashes und Dimensionen im Manifest.

### 13.5 Blender-Integration

- `--factory-startup`, `--disable-autoexec`, `--python-exit-code 1`, Timeout, Prozessbaum-Kill.
- Nur produktseigene Skripte aus dem Installationsverzeichnis.
- Keine Skripte aus dem Importordner.
- Kein BetterFBX und kein GPL-Addon im Standardpfad.
- PSK/PSA nur mit einer vom Benutzer separat installierten Blender-Erweiterung und klarer Lizenzanzeige; alternativ eigener Reader.
- Blender-Ergebnis wird mit Assimp/Three unabhängig geprüft; Logs allein gelten nicht als Beweis.

### 13.6 Unreal-Export

Der Export erzeugt ein **Paket**, keine Änderung an einem geschützten Spiel:

```text
Export/Unreal/
├── Meshes/Character.fbx
├── Animations/*.fbx
├── Textures/*.png
├── Materials/*.json
├── character-import.json
└── import_characters.py
```

Adapter-Regeln:

- Ziel ist ein vom Benutzer gewähltes, generisches Unreal-Projekt.
- Keine Fortnite-Pfade, keine Fortnite-Skelette, keine Epic-Templates.
- Engine-Version wird exakt erkannt; UE 4.23 und UE 5.x sind getrennte Adapter.
- Skeletal Mesh: `FbxImportUI.import_as_skeletal = True`, `mesh_type_to_import = FBXIT_SKELETAL_MESH`; Ziel-Skeleton nur verwenden, wenn die Bone-Kompatibilität validiert ist, sonst ein neues Skeleton erzeugen.
- Animation: `FBXIT_ANIMATION`, `import_mesh = False`, Ziel-Skeleton explizit.
- Materialien: PBR-Manifest und Texturen importieren; Material-Instanzen nur über einen vom Benutzer konfigurierten Master-Material-Pfad. Ohne Master-Material wird kein Shader-Graph erfunden.
- Nach dem Import: Asset-Pfade, Mesh-/Bone-/Animationszahlen und Dauer aus dem Engine-Log/Asset-Registry des **Zielprojekts** prüfen.
- UE 4.23 ist derzeit nicht installiert. Bis zur Installation lautet der Status `blocked`, nicht `supported`.

### 13.7 LOD- und Physik-Übergabe

**LODs:**

- `LodInfo` im SceneIR und `lodMeshIds` im CharacterPart sind die einzige Zuordnung.
- LOD0 ist die Standardvorschau; LOD1..N werden im Preview umschaltbar, aber nicht als zusätzliche Parts gezählt.
- Die Konvertierung schreibt LODs als getrennte Meshes mit stabilen Namen (`Character_LOD0`, `Character_LOD1`, ...), nicht als stillschweigend zusammengeführte Geometrie.
- Der UE-Adapter übergibt LODs nur, wenn die Ziel-Engine den Import eindeutig unterstützt; sonst werden sie als separate Meshes plus Manifest exportiert und der Bericht sagt das ausdrücklich.
- Es werden keine LODs automatisch generiert. Fehlende oder widersprüchliche LODs sind Warnungen bzw. Fehler, keine erfundenen Stufen.

**Physik:**

- Physikdaten aus JSON/XML werden als `PhysicsMetadata` gelesen und klassifiziert: `body`, `collider`, `joint`, `cloth` oder `metadata-only`.
- Bekannte Felder werden erhalten; unbekannte Felder bleiben in `Data`/`extras`. Es gibt in Phase 4.1–4.4 **keine Simulation** und keine Behauptung, ein Physik-Asset sei erzeugt worden.
- Der UE-Export schreibt `Physics/physics.json` und optionale Referenzen auf Bones/Meshes. Eine spätere Physik-Asset-Erzeugung ist ein eigener, enginegebundener Schritt.
- Fehlende Ziel-Bones oder nicht unterstützte Physiktypen werden als Warnung gemeldet; die Daten werden nicht verworfen.

---

## 14. Character Preview

### 14.1 Wiederverwendung

Der bestehende Viewport bleibt für statische Assets unverändert. Für Characters wird ein separater, additiver Character-Viewer im selben WebView2-/Three.js-Stack erstellt:

- gleiche Three.js-Version und Vendor-Dateien;
- gleiche WebView2-Staging- und CSP-Architektur;
- gleiche Grundbeleuchtung und OrbitControls;
- neue Datei `character_viewport.js` und ein eigenes HTML-Dokument, damit Phase 3 nicht verändert wird.

### 14.2 Funktionen

- vollständige Character-Assemblierung mit allen Parts;
- Materialien und Texturen;
- Kamera-Rotation, Zoom, Pan;
- Wireframe pro Mesh oder global;
- Bounding Boxes pro Part;
- Skeleton-Visualisierung mit `SkeletonHelper`;
- Bone-Auswahl per Raycast und Liste;
- LOD-Umschaltung;
- AnimationMixer, Play/Pause, Scrubbing, Geschwindigkeit, Loop;
- Timeline mit Zeit und Frame;
- Material-Override und Kanalanzeige;
- Statistik: Vertices, Triangles, Bones, Materialien, Texturen, Animationsdauer.

### 14.3 Nachrichtenprotokoll

Beispielhafte WebView-Nachrichten:

```json
{ "type": "loadCharacter", "characterUrl": "file:///.../Preview/character.glb", "manifestUrl": "file:///.../Character.json" }
{ "type": "selectPart", "partId": "part:body" }
{ "type": "selectBone", "boneName": "Hips" }
{ "type": "playAnimation", "clip": "Idle", "time": 0.0 }
{ "type": "setLod", "partId": "part:body", "lod": 1 }
{ "type": "setMaterialChannel", "materialId": "mat:...", "channel": "Roughness", "textureId": "tex:..." }
```

Nur lokale `file://`-/Blob-URLs; keine Netzwerkquellen. Keine Ausführung von Asset-Inhalten.

### 14.4 Performance-Ziele

Diese Werte sind Abnahmekriterien, keine bereits gemessenen Ergebnisse:

- 20 Parts, 150k Triangles, 4k-Texturen: Initialanzeige < 3 s auf einem typischen Desktop mit integrierter GPU;
- Animationswiedergabe flüssig bei 60 fps, gemessen mit der Three.js-Renderloop;
- Speicherverbrauch nach dem Schließen eines Characters wieder auf Ausgangsniveau;
- große Texturen werden für die Vorschau optional reduziert, nie im Original überschrieben.

Die Werte werden in Phase 4.7 auf realer Hardware gemessen; ohne Messung werden sie nicht als erreicht gemeldet.

---

## 15. CharacterProject

### 15.1 Struktur

```text
CharacterProject/
├── Character.json
├── Source/
│   ├── Meshes/
│   ├── Skeletons/
│   ├── Textures/
│   ├── Materials/
│   ├── Animations/
│   ├── Facial/
│   ├── Physics/
│   ├── Metadata/
│   └── Unknown/
├── Converted/
│   ├── Meshes/
│   ├── Textures/
│   ├── Materials/
│   ├── Animations/
│   └── Physics/          # Manifeste, keine simulierte Physik
├── Preview/
├── Reports/
└── Dependencies/
```

`Source/Unknown/` ist eine Ergänzung zum vorgegebenen Beispiel. Sie ist nötig, damit unbekannte Dateien nicht verworfen werden.

### 15.2 Quellen unverändert

- Beim Import wird eine **Kopie** in `Source/` angelegt; die Originaldatei bleibt unangetastet.
- Jede Kopie erhält ihren SHA-256 und einen Verweis auf den ursprünglichen Pfad in `Character.json`.
- Jeder Asset-Eintrag trägt zusätzlich `license`, `provenance` (`user-supplied`, `licensed`, `unknown`) und bei eingebetteten Assets `embeddedFrom`. Die projektweite Lizenz ist nur ein Default; gemischte Exporte bleiben pro Asset nachvollziehbar.
- Kopien werden nicht bearbeitet. Benutzerkorrekturen liegen in `Materials/overrides.json` und in `Character.json`.
- Optional kann für sehr große Exporte ein „reference mode“ angeboten werden, der nur Pfade und Hashes speichert. Dann ist das Projekt nicht ohne die Originale portabel; der Modus wird im Manifest ausgewiesen.

### 15.3 Manifest

```json
{
  "schemaVersion": "1.0",
  "projectId": "char_...",
  "name": "Character",
  "createdUtc": "2026-12-12T00:00:00Z",
  "sourceRoot": "D:/Exports/Character",
  "license": "user-supplied",
  "rightsAttested": true,
  "assets": [
    {
      "id": "mesh:...",
      "path": "Source/Meshes/Body.fbx",
      "originalPath": "D:/Exports/Character/Body.fbx",
      "sha256": "...",
      "class": "Mesh",
      "license": "user-supplied",
      "provenance": "user-supplied",
      "embeddedFrom": null
    }
  ],
  "skeleton": {
    "id": "skel:...",
    "boneCount": 0,
    "fingerprint": "...",
    "compatibility": "exact"
  },
  "parts": [
    {
      "id": "part:body",
      "role": "Body",
      "meshIds": ["mesh:..."],
      "materialIds": ["mat:..."],
      "lodMeshIds": [],
      "state": "Confirmed",
      "confidence": 0.0
    }
  ],
  "animations": [],
  "materials": [],
  "physics": [],
  "icons": [],
  "unknownFiles": [],
  "conversion": {
    "status": "pending",
    "canonicalGlb": null,
    "unrealFbx": null,
    "warnings": [],
    "errors": []
  },
  "reports": {
    "import": "Reports/import-report.json",
    "validation": "Reports/validation.json",
    "conversion": "Reports/conversion-report.json"
  }
}
```

Die Zahlen im echten Manifest stammen aus dem Scan, nicht aus einer Vorlage. `boneCount: 0` und `confidence: 0.0` sind hier reine Schema-Platzhalter; im echten Manifest stehen berechnete Werte oder `null` mit Status. Das Beispiel zeigt nur die Struktur.

### 15.4 Atomare Erzeugung

1. Temporäres Projektverzeichnis neben dem Ziel anlegen.
2. Quellen kopieren und hashen.
3. Konvertate, Vorschau und Berichte schreiben.
4. Validieren und Manifest schreiben.
5. Verzeichnis atomar umbenennen.
6. Bei Abbruch/Fehler temporäres Verzeichnis entfernen oder als `*.partial` klar markieren.

Ein vorhandenes Projekt wird nicht überschrieben. Neue Versionen erhalten eine neue ID oder einen expliziten Revisionsordner.

---

## 16. Import Report

Der Bericht wird aus echten Zählerwerten erzeugt:

```text
files.discovered     = inventory.files.Count
files.supported      = inventory.files.Count(f => f.Class != Unknown && f.Class != Blocked)
files.unknown        = inventory.files.Count(f => f.Class == Unknown)
files.blocked        = inventory.files.Count(f => f.Class == Blocked)

assets.logical       = nodes.Count                 // Dateien + eingebettete Sub-Assets
meshes.files         = inventory.files.Count(f => f.Class == Mesh)
meshes.found         = nodes.Count(n => n.Class == Mesh)
meshes.embedded      = nodes.Count(n => n.Class == Mesh && n.IsEmbedded)
textures.found       = nodes.Count(n => n.Class == Texture)
materials.found      = nodes.Count(n => n.Class == Material)
materials.embedded   = nodes.Count(n => n.Class == Material && n.IsEmbedded)
skeletons.found      = nodes.Count(n => n.Class == Skeleton)
animations.found     = nodes.Count(n => n.Class == Animation)
physics.found        = nodes.Count(n => n.Class == Physics)

materials.autoAssigned = materials.Count(m => m.State == Confirmed)
materials.review       = materials.Count(m => m.State == Ambiguous)

skeleton.compatibility = validator.Result
conversion.completed   = jobs.Count(j => j.State == Succeeded)
conversion.warnings    = warnings.Count
conversion.failed      = jobs.Count(j => j.State == Failed)
```

Datei-Zähler und logische Asset-Zähler werden getrennt ausgewiesen. LODs zählen nicht als zusätzliche Character-Parts. Der Bericht enthält zusätzlich:

- jeden unbekannten/blockierten Pfad mit Grund;
- jede mehrdeutige Beziehung mit Alternativen;
- fehlende Abhängigkeiten;
- Skeleton-Fingerprint und Kompatibilitätsstufe;
- Konvertierungsdauer pro Job;
- Verifikationsergebnis mit Toleranzen;
- Quell-/Ziel-Hashes.

Beispielhafte Darstellung (Werte werden zur Laufzeit eingesetzt, nicht hartkodiert):

```text
ASSET IMPORT REPORT

Files discovered: {discovered}
Meshes found:     {meshes}
Textures found:   {textures}
Materials found:  {materials}
Skeletons found:  {skeletons}
Animations found: {animations}
Physics files:    {physics}
Unknown files:    {unknown}

Character Parts:
- Body: {bodyState}
- Head: {headState}
- Additional Parts: {additionalCount}

Materials:
- Automatically assigned: {autoAssigned}
- Manual review required: {reviewRequired}

Skeleton:
- Compatibility: {compatibility}

Conversion:
- Completed: {completed}
- Warnings: {warnings}
- Failed: {failed}
```

Der Bericht ist JSON (maschinenlesbar) und Markdown/HTML (menschenlesbar) verfügbar. Der UI-Bericht darf keine Zahlen anzeigen, die nicht aus demselben Report-Objekt stammen.

---

## 17. Integration in Onyx Studio

### 17.1 UI-Einstieg

Der Asset Browser bleibt der Ausgangspunkt. Additiv, in einer späteren Phase:

- Aktion „Character aus Ordner erstellen“;
- Drag-and-drop eines Ordners auf die Character-Aktion;
- Scan-Fortschritt und Abbruch;
- Review-Ansicht für mehrdeutige Teile und Materialien;
- Character-Workspace mit Parts, Materialien, Animationen und Preview;
- „Projekt öffnen“ und „Unreal exportieren“;
- **Inventar-/Nicht-unterstützt-Ansicht:** alle gefundenen Dateien mit Filter (unterstützt, unbekannt, blockiert), Größe, SHA-256, Grund, Kopierstatus und Export des Berichts. Diese Ansicht öffnet keine Asset-Inhalte und führt keine Skripte aus.

Phase 3 wird in diesem Entwurf nicht geändert. Die neue Oberfläche kommt in einer eigenen Seite/Route, damit bestehende Browser-, Projekt- und Preview-Funktionen unverändert bleiben.

### 17.2 Datenhaltung

- **Projektdateien sind die Wahrheit:** `Character.json`, Graph, Berichte, Konvertate.
- **SQLite ist ein Index/Cache:** `characters.db` mit Tabellen für Scan-Sessions, Character-Kandidaten, Assets und Relationen. Die Datenbank ist wegwerfbar und wird beim Öffnen/Start aus den Projektdateien neu aufgebaut.
- Es gibt **keine Zwei-Wege-Synchronisation** zwischen `characters.db` und dem Phase-3-`AssetCatalog`. Der Schlüssel ist `(sha256, size)`; der Phase-3-Katalog bleibt unverändert. Thumbnails werden über den vorhandenen `ThumbnailStore` wiederverwendet.
- Keine Migration der Phase-3-`assets`-Tabelle. Bei Konflikten gewinnen die Projektdateien.
- `ThumbnailStore` wird für Character-, Material- und Teil-Thumbnails wiederverwendet; der Hash ist der Schlüssel.

### 17.3 Prozesse und Threads

- Scanner und Parser asynchron, mit `CancellationToken`.
- CPU-intensive Assimp-/Bildarbeit in `Task.Run`, aber begrenzte Parallelität.
- Blender/UE als externe Prozesse mit Timeout und Prozessbaum-Kill.
- UI-Updates über den bestehenden Dispatcher/Progress-Mechanismus.
- Keine UI-Blockade bei großen Ordnern.

### 17.4 Fehlerbehandlung

Ein Fehler pro Datei wird zu einem `ConversionIssue` mit:

- Code (`format.parse`, `skeleton.incompatible`, `texture.missing`, ...);
- Schweregrad;
- Datei/Asset-ID;
- technischer Details-Text;
- benutzerlesbarer Empfehlung.

Die Pipeline bricht nur bei strukturellen Fehlern ab (z. B. Projekt nicht schreibbar). Einzelne defekte Dateien führen zu Warnungen/Fehlern im Bericht, nicht zu einem stillen Gesamtausfall.

---

## 18. Realistischer Implementierungsplan

Die Schätzungen gelten für eine erfahrene Entwicklerin/einen erfahrenen Entwickler mit Zugriff auf die vorhandene Codebasis. Sie sind Planungsgrößen, keine Zusagen.

### Phase 4.1 – Fundament, Scanner, Graph (2–3 Wochen)

**Lieferung:**

- `OnyxStudio.Characters` mit Domänenmodell;
- rekursiver Scanner inklusive unbekannter/blockierter Dateien;
- Magic-Erkennung, Hashes, Duplikate;
- JSON/XML-Metadaten;
- Dependency Graph und Graph-Validierung;
- Import-Report;
- Tests mit synthetischen Ordnern und Fehlerfällen.

**Exit-Kriterien:**

- Ein Ordner mit 100 gemischten Dateien wird vollständig inventarisiert; keine Datei fehlt im Report.
- Unbekannte Dateien werden kopiert/registriert, nicht verworfen.
- Abbruch hinterlässt kein `ProjectReady`.
- Keine Änderung an Phase-3-Dateien.

### Phase 4.2 – FBX/glTF-Skeletal und Materialien (5–6 Wochen; erster Slice 1–2 Wochen)

**Erster Slice:** ein synthetisches, skinned FBX mit zwei Bones und einer Animation importieren, validieren, im Character-Viewer anzeigen und als Source-only-Projekt speichern. Erst danach GLB/OBJ, Materialien und Assembly verbreitern.

**Lieferung:**

- `AssimpSceneReader` ohne `PreTransformVertices`;
- SceneIR, Bones, Gewichte, Bind Pose, Material-Slots;
- Skeleton-Fingerprint und Validator;
- FBX/GLB/OBJ-Import;
- PBR-Materialrekonstruktion;
- Character-Detection und einfache Assembly;
- CharacterProject mit `Source` und `Reports`; `Converted/` bleibt leer, `Preview/` enthält nur den Quellverweis;
- Character-Viewer mit statischer und skinned Vorschau aus der Quelle (read-only).

**Exit-Kriterien:**

- Synthetisches FBX/GLB mit Bones und Animation wird korrekt erkannt.
- `PreTransformVertices` wird im Character-Pfad nicht verwendet.
- Ein inkompatibles Skelett blockiert den Merge.
- Ein vollständiges Projekt lässt sich schließen und wieder öffnen.

### Phase 4.3 – Animationen, LODs, Review (3–4 Wochen)

**Lieferung:**

- Animationsimport und -validierung;
- AnimationMixer, Timeline, Scrubbing, Bone-Auswahl;
- LOD-Gruppierung;
- mehrere Character-Kandidaten;
- Review-UI für mehrdeutige Teile/Materialien;
- Overrides und erneutes Assembly.

**Exit-Kriterien:**

- Animation wird nur bei kompatiblem Skelett zugeordnet.
- LODs erscheinen nicht als zusätzliche Parts.
- Mehrdeutige Fälle werden sichtbar, nicht geraten.
- Benutzerkorrektur überlebt ein erneutes Öffnen.

### Phase 4.4 – Conversion Engine und Verifikation (2–3 Wochen)

**Lieferung:**

- Batch-Jobs, Fortschritt, Abbruch, Fehlerberichte;
- füllt `Converted/` und `Preview/preview.glb`; Phase 4.2 bleibt bis dahin Source-only;
- GLB-Kanonisierung;
- DDS → PNG;
- Einheiten-/Achsenkonvertierung;
- armaturbewusster Blender-FBX-Export;
- unabhängige Re-Import-Prüfung;
- Konvertierungsbericht.

**Exit-Kriterien:**

- Jede Konvertierung wird re-importiert und geprüft.
- Material-/Bone-/Animationsabweichungen werden erkannt.
- Abbruch erzeugt keine halben Dateien.
- DDS-Original bleibt erhalten.

### Phase 4.5 – PSK/PSA, gated (2–4 Wochen)

**Vorbedingungen:**

- lizenzierte, synthetische oder vom Benutzer bereitgestellte PSK/PSA-Fixtures;
- Entscheidung: eigener Reader oder externer GPL-Blender-Addon;
- Formatvarianten dokumentiert;
- keine GPL-Codeübernahme ohne Lizenzentscheidung.

**Lieferung:**

- PSK-Parser oder externer Importpfad;
- PSA-Parser oder externer Importpfad;
- Skeleton-/Animationsvalidierung;
- Tests für Chunk-Grenzen, fehlerhafte Counts und fehlende Bones.

**Exit-Kriterien:**

- Ein gültiges PSK/PSA-Paar wird korrekt erkannt.
- Beschädigte/abweichende Dateien führen zu klaren Fehlern, nicht zu Abstürzen.
- Ohne Fixture und Lizenzentscheidung bleibt das Feature deaktiviert.

### Phase 4.6 – Unreal-Export (2–3 Wochen, plus Engine-Verfügbarkeit)

**Vorbedingungen:**

- installierte Ziel-Engine;
- ein leeres, generisches Testprojekt;
- bestätigte Engine-Version und Python-API;
- kein Fortnite-Bezug.

**Lieferung:**

- FBX-/Textur-/Manifest-Paket;
- Import-Skript;
- Skeleton-/Animationsimport;
- optionale Material-Instanzen über Master-Material;
- Engine-seitige Verifikation.

**Exit-Kriterien:**

- Skeletal Mesh, Skeleton und mindestens eine Animation erscheinen im Testprojekt.
- Bone-Anzahl, Material-Slots und Animationsdauer stimmen mit dem Manifest überein.
- Ohne Engine lautet der Status weiterhin `blocked`.

### Phase 4.7 – Härtung, Performance, Dokumentation (2–3 Wochen)

- große Ordner und lange Pfade;
- Speicher-/GPU-Messungen;
- Abbruch-/Wiederaufnahmefälle;
- Fehlertexte und Diagnoseberichte;
- Bedienungsdokumentation und Beispielprojekte mit lizenzierten/synthetischen Assets;
- Regressionstests für Phase 3.

**Gesamt:** etwa 18–26 Personenwochen bis einschließlich UE-Export, abhängig von PSK/PSA und Engine-Verfügbarkeit. Phase 4.5 und 4.6 sind ausdrücklich gated.

---

## 19. Teststrategie

### 19.1 Fixtures

Alle Testassets werden synthetisch erzeugt oder sind ausdrücklich lizenziert. Keine Fortnite-Dateien.

- Würfel + zwei Bones + Gewichte + eine Animation als FBX;
- dasselbe als GLB;
- OBJ + MTL + PNG;
- DDS-Default-Fixture sowie separate BC1/BC3/BC5/BC7-Fixtures; jede Variante wird erst nach erfolgreichem Test freigegeben;
- JSON-/XML-Metadaten mit fehlenden Referenzen;
- PSK/PSA-Fixtures aus einem eigenen Writer, erst nach Formatfreigabe;
- absichtlich beschädigte Dateien: abgeschnittene Header, falsche Counts, Zyklus im Skelett, NaN-Gewichte, fehlende Textur.

### 19.2 Testebenen

| Ebene | Prüft |
|---|---|
| Unit | Parser, Magic, Graph, Konfidenzformel, Fingerprint, Validator |
| Integration | Ordner → Scan → Assembly → Projekt; echte Dateien im Temp-Verzeichnis |
| Roundtrip | Import → GLB/FBX → Re-Import; Vertices, Bones, Materialien, Dauer |
| Negativ | inkompatible Skelette, fehlende Abhängigkeiten, beschädigte Dateien, Abbruch |
| UI | Ordnerauswahl, Scan-Fortschritt, Review, Preview, Material-Override, Reopen |
| Performance | 1k/10k Dateien, 150k Triangles, 4k-Texturen, Speicher, Abbruch |

### 19.3 Konkrete Regressionstests

- `PreTransformVertices` darf im Character-Import nicht vorkommen; ein Test prüft die Importoptionen.
- Skeleton-Kompatibilität: exakt, named mapping, topology-only, inkompatibel.
- LOD0–LOD3 ergeben einen Part, nicht vier.
- Zwei Body-Kandidaten ergeben einen Review-Fall, keinen stillen Merge.
- Fehlende Textur ist eine Warnung; fehlendes Skelett bei skinned Mesh ein Fehler.
- Namensalleinige Beziehung erreicht höchstens 0.65.
- GLB-Roundtrip mit Materialduplikat muss als Abweichung erkannt werden.
- Projekt-Reopen nach App-Neustart erhält IDs, Overrides und Animationen.
- Phase-3-Tests bleiben 54/54 grün; Phase-3-Dateien bleiben unverändert.

### 19.4 Akzeptanzkriterien für den ersten echten Durchstich

Ein vom Benutzer bereitgestellter, zulässiger Ordner mit:

- einem skinned FBX- oder GLB-Character,
- mindestens zwei Materialien,
- PNG/TGA-Texturen,
- mindestens einer Animation,

muss:

1. vollständig gescannt werden;
2. als ein Character-Kandidat erkannt werden;
3. Skelett und Animation validieren;
4. Materialien und Texturen zuordnen;
5. als CharacterProject gespeichert werden;
6. im Character-Viewer mit Animation dargestellt werden;
7. nach Schließen/Wiederöffnen unverändert nutzbar sein;
8. einen Report mit echten Zahlen erzeugen;
9. als GLB und optional FBX konvertiert und unabhängig geprüft werden.

Zusätzlich muss ein Ordner mit unbekannten und blockierten Dateien diese vollständig im Report führen, ohne sie zu verarbeiten.

---

## 20. Risiken und Gegenmaßnahmen

| Risiko | Wirkung | Gegenmaßnahme |
|---|---|---|
| Assimp-Skinning weicht zwischen Formaten ab | falsche Gewichte/Bones | unabhängige Roundtrip-Prüfung, Fixtures pro Format |
| FBX-Versionen/Achsen/Einheiten | falsche Größe oder Orientierung | Metadaten lesen, Bounds prüfen, Toleranzen dokumentieren |
| Materialverluste beim GLB-Export | falsche Vorschau | Materialzähler und Kanalreferenzen prüfen; ggf. SharpGLTF-Writer |
| PSK/PSA-Formatvarianten | Parserfehler | eigener defensiver Reader, Chunk-Grenzen, Fixtures; externe Option nur mit Lizenzklärung |
| GPL-Addon | Lizenzrisiko | nicht bündeln; externe Installation; eigene Parser-Alternative |
| Blender-/UE-Version | API-Bruch | versionsgebundene Adapter, echte Engine-Tests, klarer `blocked`-Status |
| Namensheuristiken | falsche Zuordnung | Evidenz, Konfidenz, Review; Namensallein nie bestätigt |
| Große Texturen/Projekte | Speicher/Zeit | Limits, Vorschau-Downscale, Batch, Abbruch, Messungen |
| Beschädigte/untrusted Dateien | Crash/Path-Traversal | Größenlimits, Magic, sichere Pfade, keine Skripte, Prozessisolierung |
| Quellverlust | Datenverlust | Kopie in `Source/`, Hashes, atomare Projekterzeugung, Original nie ändern |
| UE nicht installiert | keine Engine-Behauptung | Status `blocked`; Export erst nach echtem Importtest freigeben |

---

## 21. Offene Entscheidungen

Diese Punkte sind bewusst nicht in diesem Entwurf entschieden:

1. **PSK/PSA:** eigener Reader oder externer GPL-Blender-Addon? Entscheidung erst nach Fixtures und Lizenzprüfung.
2. **Kanonischer Writer:** Assimp-GLB zuerst; SharpGLTF nur bei nachgewiesenen Material-/Skin-Problemen.
3. **UE-Zielversion:** UE 4.23 (vorhandener Probe-Pfad) oder eine aktuelle UE-5-Version? Entscheidung mit installierter Engine und Testprojekt.
4. **Source-Modus:** Standardkopie oder Referenzmodus für sehr große Exporte? Standard ist Kopie; Referenzmodus optional.
5. **Morph/Facial:** erst nach stabilem Körper-/Skelett-Pfad; Umfang und Formatunterstützung werden dann separat gemessen.
6. **Material-Instanzen in UE:** Master-Material-Pfad erforderlich; ohne ihn bleibt das PBR-Manifest die Wahrheit.
7. **Archivimport:** ZIP/RAR werden in Phase 4.1 nicht automatisch entpackt; später nur mit sicherem Extractor.

---

## 22. Quellen und geprüfte Referenzen

### 22.1 Lokale Codebasis

- `src/OnyxStudio.Mesh/AssimpMeshImporter.cs` – `PreTransformVertices`, statische Importoptionen.
- `src/OnyxStudio.Core/Models/MeshInfo.cs` – statisches Mesh-Modell ohne Bones/Animationen.
- `src/OnyxStudio.App/Viewport/viewport.js` – glTF-Loader übergibt `gltf.scene`, keine Animationen; kein `AnimationMixer`.
- `src/OnyxStudio.Infrastructure/Blender/export_fbx.py` – `object_types={"MESH"}`, statischer FBX-Export.
- `src/OnyxStudio.Assets/AssetPathGuard.cs` – aktuell unterstützte Endungen.
- `src/OnyxStudio.Assets/AssetImportService.cs` – Hash/Dedupe/Thumbnail-Pipeline; filtert unbekannte Dateien.
- `UFMT/FnAssetsLogic/SkinFolderScanner.cs` – feste Body-/Head-Pflicht.
- `UFMT/MaterialTextureAssignment/MaterialTextureAssigner.cs` – `_D/_M/_N/_S`-Heuristik.
- `UFMT/Assets/PythonScripts/UE_Import_Skin.py` – `FbxImportUI`, `FBXIT_SKELETAL_MESH`, `FBXIT_ANIMATION`, Fortnite-Skelettpfade.

### 22.2 Temporäre Proben (nicht im Repository)

- AssimpNetter 6.0.6: 71 Importformate; kein PSK/PSA/DDS.
- Synthetisches FBX mit zwei Bones und einer Animation:
  - `Triangulate`: 2 Bones, 24 Gewichte, 1 Animation, 19 Ticks bei 24 fps, 3 Kanäle.
  - `Triangulate | PreTransformVertices`: 0 Bones, 0 Gewichte, 0 Animationen.
- Synthetisches GLB: 2 Bones, 25 Gewichte, 1 Animation.
- Assimp-GLB-Export/Re-Import: Bones/Animation erhalten, Materialanzahl 1 → 2.
- Assimp-FBX-Export/Re-Import: Bones/Animation/Material erhalten.
- Magick.NET: DDS 16×8 geschrieben und gelesen.

### 22.3 Externe Referenzen

- glTF 2.0 Specification, Khronos Group: Skins, Animationen, Morph Targets, PBR-Metallic-Roughness, Occlusion, Normal, Emissive: <https://registry.khronos.org/glTF/specs/2.0/glTF-2.0.html>
- `KHR_materials_specular`: Specular-Strength (Alpha, linear) und Specular-Color (RGB, sRGB): <https://github.com/KhronosGroup/glTF/tree/main/extensions/2.0/Khronos/KHR_materials_specular>
- PSK-/PSA-Chunkformat, Unreal Wiki: <https://wiki.beyondunreal.com/PSK_%26_PSA_file_formats>
- Blender-Erweiterung „Unreal PSK/PSA“, GPL-3.0-or-later, Version 9.1.3: <https://extensions.blender.org/add-ons/io-scene-psk-psa/>
- Quellcode der Blender-Erweiterung, GPL-3.0: <https://github.com/DarklightGames/io_scene_psk_psa>
- SharpGLTF (MIT), optionaler kanonischer Writer: <https://github.com/vpenades/SharpGLTF>
- AssimpNetter, eingesetzte Version 6.0.6.
- Magick.NET, eingesetzte Version 15.1.2.
- Three.js r170, lokaler Vendor unter `src/OnyxStudio.App/Viewport/vendor/`.

---

## 23. Schlussfolgerung

Die Pipeline ist technisch machbar, aber nicht als kleine Erweiterung des bestehenden statischen Importers. Der entscheidende Bruch liegt im Scene-Modell:

- Der heutige Mesh-Importer entfernt Bones, Gewichte und Animationen.
- Der heutige Viewport ignoriert Animationen.
- Der heutige Blender-Export kennt keine Armatur.
- PSK/PSA sind weder in Assimp noch ohne Lizenzfrage über das GPL-Addon verfügbar.
- UE 4.23 ist nicht installiert, also gibt es keinen Engine-Beweis.

Deshalb ist die realistische Reihenfolge:

1. **Inventarisieren und graphisch erfassen** (Phase 4.1).
2. **FBX/glTF-Skeletal und Materialien wirklich verarbeiten** (Phase 4.2).
3. **Animationen, LODs und Review ergänzen** (Phase 4.3).
4. **Konvertieren und unabhängig prüfen** (Phase 4.4).
5. **PSK/PSA nur mit Fixtures und Lizenzklärung** (Phase 4.5).
6. **Unreal-Export nur mit installierter Engine und echtem Importtest** (Phase 4.6).
7. **Härten, messen, dokumentieren** (Phase 4.7).

Bis dahin gilt: keine leeren Features, keine simulierten Ergebnisse, keine stillen Skelett-Merges und keine Behauptung eines erfolgreichen Unreal-Imports ohne Engine-Test.
