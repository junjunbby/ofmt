# OFMT – Custom-Items: CID, EID, HID, HS, CP, Montagen & Sound Cues

OFMT bündelt **keine** Fortnite- oder Epic-Assets. Der Custom-Item-Weg arbeitet mit **eigenen Template-Assets**, die du aus einer legalen Quelle für deinen Zielbuild (für OFMT/14.60: UE 4.26) exportiert bzw. in UAssetGUI vorbereitet hast. OFMT prüft diese Templates, benennt Objekt- und Pfadreferenzen um, legt sie unter `FortniteGame/Content/...` ab, schreibt einen Pack-Report und erzeugt bzw. aktualisiert eine `AssetRegistry.bin`.

## 1. Was du anlegen musst

| Rolle | Präfix / Name | Typische UE-Klasse (14.60) | Standard-Content-Pfad | Wozu |
|---|---|---|---|---|
| **CID** | `CID_<Codename>` | `AthenaCharacterItemDefinition` | `/Game/Athena/Items/Cosmetics/Characters` | Outfit-/Character-Item-Definition |
| **EID** | `EID_<Codename>` | `AthenaDanceItemDefinition` | `/Game/Athena/Items/Cosmetics/Dances` | Emote-/Dance-Item-Definition |
| **HID** | `HID_<Codename>` | `FortHeroType` | `/Game/Athena/Items/Cosmetics/Characters/<Codename>` | Hero-/Charaktertyp, verweist auf Spezialisierung, Icons, Idle-Montage |
| **HS** | `HS_<Codename>` | `FortHeroSpecialization` | `/Game/Athena/Items/Cosmetics/Characters/<Codename>` | Hero-Spezialisierung, verweist auf Character Parts |
| **CP** | `CP_<Part>_<Codename>` (z. B. `CP_Body_<Codename>`, `CP_Head_<Codename>`) | `CustomCharacterPart` | `/Game/Athena/Items/Cosmetics/Characters/<Codename>/CharacterParts` | einzelnes Character-Part (Body, Head, FaceAcc, Hat, Charm …) |
| **Montage** | Standard `<Codename>_Montage` oder eigene `id` | `AnimMontage` | Charakter-Pack: `.../<Codename>/Animations`; reiner Emote-Pack: `/Game/Athena/Items/Cosmetics/Dances/<Codename>/Animations` | Lobby-/Emote-/Idle-Animation |
| **SoundCue** | Standard `<Codename>_SoundCue` oder eigene `id` | `SoundCue` | Charakter-Pack: `.../<Codename>/Sounds`; reiner Emote-Pack: `.../Dances/<Codename>/Sounds` | Sound-Cue zum Emote/Template |

Pro Asset brauchst du:

- eine gekochte `.uasset`-Datei (Pflicht) und optional die zugehörige `.uexp` (wird als Paar behandelt und mit neuem Namen abgelegt),
- optionale Begleitdateien `.ubulk` / `.uptnl` (werden mit umbenannt; `.ubulk` wird z. B. bei Mesh-/Bulk-Daten gebraucht),
- die zum Template passenden Inhalte/Eigenschaften (DisplayName, Description, Rarity, gültige Referenzen auf Meshes/Materialien/Animationen usw.). OFMT **erfindet keine** 14.60-Feldstrukturen; die Gameplay-Felder in den Templates müssen stimmen.

Empfohlen: speichere Templates versioniert bzw. lesbar (z. B. aus UAssetGUI) oder lege eine passende `.usmap`-Mappings-Datei daneben (`--mappings`). Dann kann OFMT Namen und Pfade automatisch umschreiben und das Ergebnis per Read-back prüfen.

## 2. Manifest (`ofmt.custom-items/1`)

Ein Manifest beschreibt einen Pack mit **einem Codename** und beliebig vielen Asset-Einträgen. Template-Pfade sind relativ zur Manifest-Datei (oder absolut). Unbekannte Rollen, ungültige Codenames/IDs, Pfad-Traversal (`..`), fehlende oder nicht lesbare Templates und Klassen, die nicht zur Rolle passen, werden vor jedem Schreibzugriff abgelehnt.

```json
{
  "format": "ofmt.custom-items/1",
  "codename": "MeinSkin",
  "displayName": "Mein Skin",
  "items": [
    {
      "role": "CID",
      "template": "templates/CID_Template.uasset"
    },
    {
      "role": "HID",
      "template": "templates/HID_Template.uasset",
      "dependsOn": ["HS_MeinSkin"]
    },
    {
      "role": "HS",
      "template": "templates/HS_Template.uasset",
      "templatePackagePath": "/Game/Templates/HS_Template",
      "dependsOn": ["CP_Body_MeinSkin", "CP_Head_MeinSkin"]
    },
    {
      "role": "CP",
      "part": "Body",
      "template": "templates/CP_Body_Template.uasset"
    },
    {
      "role": "CP",
      "part": "Head",
      "template": "templates/CP_Head_Template.uasset"
    },
    {
      "role": "Montage",
      "id": "MeinSkin_Lobby_Montage",
      "template": "templates/Montage_Template.uasset"
    },
    {
      "role": "SoundCue",
      "id": "MeinSkin_Cue",
      "template": "templates/SoundCue_Template.uasset"
    }
  ]
}
```

Für ein Emote-Pack reicht z. B.:

```json
{
  "format": "ofmt.custom-items/1",
  "codename": "MeinEmote",
  "items": [
    { "role": "EID", "template": "templates/EID_Template.uasset" },
    { "role": "Montage", "template": "templates/Montage_Template.uasset", "dependsOn": ["EID_MeinEmote"] },
    { "role": "SoundCue", "template": "templates/SoundCue_Template.uasset" }
  ]
}
```

### Felder im Detail

- **`codename`** (Pflicht): nur Buchstaben, Ziffern, `_`; max. 64 Zeichen. Keine Pfadtrenner oder `..`.
- **`role`**: `CID`, `EID`, `HID`, `HS`, `CP`, `Montage` (auch `AnimationMontage`) oder `SoundCue` (Groß-/Kleinschreibung egal).
- **`template`** (Pflicht): Pfad zur `.uasset`-Vorlage.
- **`id`** (optional): eigener Zielname. Bei CID/EID/HID/HS/CP gelten die Präfixe `CID_`, `EID_`, `HID_`, `HS_`, `CP_`. Ohne `id` wird aus Codename/Part abgeleitet. Montage/SoundCue brauchen bei mehreren Assets derselben Rolle eindeutige `id`-Werte.
- **`part`** (nur CP): z. B. `Body`, `Head`, `FaceAcc`, `Hat`, `Charm`. Erzeugt `CP_<Part>_<Codename>`, wenn keine `id` angegeben ist.
- **`contentPath`** (optional): überschreibt den Standardpfad, muss mit `/Game/` beginnen und darf nur Buchstaben, Ziffern, `_` und `/` enthalten (kein `..`).
- **`templatePackagePath`** (optional): der `/Game/...`-Paketpfad, den die Vorlage intern für sich selbst verwendet (z. B. `/Game/Templates/HS_Template`). OFMT ersetzt damit `<templatePackagePath>` → Ziel-Paketpfad und `<templatePackagePath>.<TemplateName>` → Ziel-Objektpfad. Das ist besonders wichtig, wenn eine Vorlage auf sich selbst oder andere Pack-Assets verweist.
- **`replacements`** (optional): weitere exakte Name-Map-Ersetzungen `{ "AlterName": "NeuerName" }` (entspricht „Replace all references in name map“ in UAssetGUI). Nützlich für Sonderfälle, in denen die Vorlage andere interne Namen nutzt.
- **`dependsOn`** (optional): Liste von Ziel-IDs/-Namen oder Objektpfaden anderer Einträge im selben Manifest. Jede Abhängigkeit muss im Manifest existieren; sie wird im Pack-Report als Objektpfad aufgeführt. Die eigentlichen Template-Referenzen (z. B. `Specializations`, `CharacterParts`, `AnimMontage`) müssen in der Vorlage liegen und über die automatischen Ersetzungen bzw. `replacements` umgeschrieben werden.
- **`tags`** (optional): zusätzliche `AssetRegistry`-Tags (`{ "Schlüssel": "Wert" }`) für den Eintrag. CID/EID erhalten automatisch `PrimaryAssetType`, `PrimaryAssetName` und `ItemType` (`AthenaCharacter` bzw. `AthenaDance`).

### Automatische Referenz-Ersetzungen

Beim Stagen einer lesbaren Vorlage (nicht Raw-Modus):

1. `<TemplateName>` → `<Zielname>` (Objektname/Exportname),
2. `<templatePackagePath>` → `<Ziel-Paketname>` und `<templatePackagePath>.<TemplateName>` → `<Ziel-Objektpfad>`,
3. Name-Map-Einträge der Vorlage, die mit `/Game/` beginnen und auf `/<TemplateName>` bzw. `.<TemplateName>` enden, werden auf Ziel-Paket/Objektpfad umgeschrieben,
4. Referenzen auf andere Templates desselben Manifests werden umgeschrieben, wenn deren `templatePackagePath` bekannt ist oder ihr Template-Dateiname eindeutig ist,
5. danach folgen deine `replacements`.

Nach dem Speichern wird das Ergebnis geöffnet und geprüft. Öffnet OFMT eine Vorlage im **Raw-Modus** (z. B. unversionierte 14.60-Datei ohne `.usmap`), wird sie nur unter dem neuen Dateinamen kopiert und mit einer Warnung gemeldet – interne Referenzen werden dann **nicht** verändert. Nutze in dem Fall eine versionierte/UAssetGUI-gespeicherte Vorlage, `--mappings <datei.usmap>` oder benenne die Vorlage vorher selbst in UAssetGUI um.

## 3. CLI-Ablauf

```powershell
# 1) Pack bauen (neue eigenständige AssetRegistry.bin)
ofmt items custom build mein-manifest.json --out pack --json pack-report.json

# Mit bestehender AssetRegistry.bin aktualisieren (Einträge bleiben erhalten)
ofmt items custom build mein-manifest.json --out pack --base-registry AssetRegistry.bin

# Ohne AssetRegistry.bin (nur Content + Manifest)
ofmt items custom build mein-manifest.json --out pack --no-registry

# Unversionierte Vorlagen mit Mappings lesen/patchen
ofmt items custom build mein-manifest.json --out pack --mappings 14.60.usmap
```

Optionen: `--out <ordner>` (Pflicht), `--base-registry <AssetRegistry.bin>`, `--no-registry`, `--mappings <datei.usmap>`, `--overwrite` (Zielordner darf bereits Dateien aus einem früheren Pack enthalten; Vorlagen werden nie überschrieben), `--json <report.json>`.

**Ausgabeordner:**

```text
pack/
  AssetRegistry.bin                         (sofern nicht --no-registry)
  custom-items.manifest.json                (generierter Report mit allen Pfaden, SHA-256, Warnungen)
  FortniteGame/Content/Athena/Items/Cosmetics/Characters/CID_MeinSkin.uasset
  FortniteGame/Content/Athena/Items/Cosmetics/Characters/MeinSkin/HID_MeinSkin.uasset
  FortniteGame/Content/Athena/Items/Cosmetics/Characters/MeinSkin/HID_MeinSkin.uexp
  ...
```

Bei bestehendem Zielordner bricht OFMT **vor** dem Schreiben ab, wenn bereits eine Zieldatei, `AssetRegistry.bin` oder `custom-items.manifest.json` existiert (außer `--overwrite`). Bei `--overwrite` werden die neuen Dateien überschrieben; nicht mehr im Manifest enthaltene Altdateien werden nicht automatisch gelöscht. Die Quell-Templates bleiben unverändert.

**Registry aus einem Content-Ordner bauen/aktualisieren:**

```powershell
ofmt items custom registry pack --out AssetRegistry.bin
ofmt items custom registry pack --out AssetRegistry.bin --base AssetRegistry.bin --overwrite
```

`items custom registry` findet `FortniteGame/Content` unter dem Ordner (oder nutzt den Ordner selbst als Content-Root), sammelt alle `.uasset`-Dateien und schreibt bzw. aktualisiert die Registry. Ohne `--overwrite` wird eine vorhandene Ausgabedatei nicht überschrieben. Mit `--base` werden bestehende Einträge beibehalten; gleiche Paketnamen (`PackageName`) werden aktualisiert statt doppelt angelegt.

**Weiter bis zum Paket:**

```powershell
# Classic-Pak (enthält FortniteGame/Content/..., AssetRegistry.bin und custom-items.manifest.json)
ofmt items pak-pack pack OFMT_CustomItems.pak
ofmt items pak-verify OFMT_CustomItems.pak

# IoStore, falls retoc installiert ist
ofmt items retoc-to-zen pack OFMT_CustomItems.utoc --version UE4_26
```

Hinweis: `pak-pack` packt den übergebenen Staging-Ordner mit relativen Pfaden. Wenn `custom-items.manifest.json` nicht in den Pak-Inhalt soll, kopiere vorher nur `FortniteGame/` und die gewünschte `AssetRegistry.bin` in einen leeren Staging-Ordner. Die Registry kann alternativ mit `--base` aus der echten Spiel-Registry aktualisiert werden, statt eine neue anzulegen (siehe unten).

## 4. AssetRegistry.bin

- **Format:** UE-4.26-AssetRegistry (Version 6): 16-Byte-Versions-GUID, Version, String-Tabellen-Offset, Eintragsanzahl, `FAssetData`-Einträge (ObjectPath, PackagePath, AssetClass, PackageName, AssetName, Tags, ChunkIDs, PackageTags), 8-Byte-Nullblock und String-Tabelle mit Hashes.
- **Mit `--base-registry` / `--base`:** Header (inkl. Version und GUID) sowie alle vorhandenen Einträge, Tags, ChunkIDs und PackageTags bleiben erhalten; neue Pakete werden angehängt, gleiche `PackageName`-Einträge ersetzt.
- **Ohne Basis:** OFMT schreibt eine eigenständige Version-6-Registry mit der UE-4.26-Registry-Versions-GUID. Die Datei wird nach dem Schreiben erneut binär geparst und über `AssetRegistrySearchService` geprüft (jedes neue Paket muss auffindbar sein).
- **Klassen:** Die Registry übernimmt die tatsächlich gelesene Exportklasse der Vorlage; im Raw-Modus fällt sie auf die rollentypische Klasse zurück (mit Warnung).
- **Tags:** CID erhält `PrimaryAssetType=AthenaCharacter`, `PrimaryAssetName=<Name>`, `ItemType=AthenaCharacter`; EID analog `AthenaDance`. Eigene Tags kommen aus `"tags"` im Manifest.
- **Grenze:** Die erzeugte Registry wurde in der Cloud mit OFMT-Reader, Suchservice und einer echten UE-4.26-Registry-Vorlage geprüft. Ob der Ziel-14.60-Client eine eigenständige Registry ohne `--base-registry` akzeptiert, lässt sich ohne echte Spiel-/Build-Dateien nicht zusichern; für maximale Kompatibilität nimm eine bestehende `AssetRegistry.bin` deines Builds als Basis oder lade die Assets zusätzlich über ein eigenes Paket/Loader-Setup.

## 5. Grenzen und ehrliche Hinweise

- OFMT liefert **keine** Spiel-Assets, Templates, Meshes, Texturen, Animationen oder Sounds mit. Alles, was du nicht selbst als Template einbringst, fehlt im Pack.
- OFMT **kocht/kompiliert nicht**. Vorlagen müssen gekochte `.uasset`-Dateien sein; eigene Meshes/Animationen musst du vorher im passenden UE-/UAssetGUI-Workflow erzeugen.
- Automatische Referenz-Ersetzungen arbeiten auf Name-Map-Einträgen. Felder, die keine Namen sind (z. B. Zahlen, Struct-Werte) oder abweichende interne Namen verwenden, musst du im Template setzen oder über `replacements` abdecken.
- Getestet ist der Ablauf mit synthetischen UE-4.26-Assets (alle sieben Rollen, `.uexp`-Paare, `.ubulk`, Referenz-Patching, Manifest, Registry-Erstellung/-Update). Ein echter 14.60-Client-Test mit realen Templates ist auf JunJuns Windows-PC mit dem Spielbuild nachzuholen; die Template-Struktur der echten 14.60-Assets (z. B. exakte Pfade in `HID`/`HS`/`CID`) muss dabei stimmen.
- OFMT verändert niemals deine Template-Quelldateien. Für Updates eines Packs nutze `--overwrite` oder einen neuen Ausgabeordner und hebe Sicherungen deiner Mods auf.
- Nutze nur Assets, die du legal besitzt und für Mods verwenden darfst; Epic-/Fortnite-Assets dürfen nicht weiterverteilt werden.
