# OFMT – Legacy-Kompatibilität (Onyx Studio / S9 Studio)

**Stand:** 17.12.2026

OFMT hieß früher **Onyx Studio** und davor **S9 Studio**. Bestehende Installationen sollen
beim Wechsel zu OFMT ihre Einstellungen, Werkzeuge und Sidecars nicht verlieren. Deshalb sind
einige alte Namen bewusst als klar markierter Legacy-Pfad geblieben. Neue Funktionen verwenden
ausschließlich `OFMT` / `OFMT_*` / `.ofmtraw.json`.

## Bewusst beibehalten

| Legacy-Pfad | Ort | Warum noch nötig | Entfernen erst, wenn … |
|---|---|---|---|
| Datenordner-Migration `%LOCALAPPDATA%\OnyxStudio` und `%LOCALAPPDATA%\S9Studio` | `src/Ofmt.Core/OfmtIdentity.cs`, `src/Ofmt.Infrastructure/Settings/LegacyDataMigration.cs`, Tests in `BrandingAndMigrationTests.cs` | Bestehende Nutzer sollen Settings, Katalog, `weapon_mods`, Exporte und `Tools` einmalig ohne Datenverlust übernehmen. Vorhandene Dateien in `%LOCALAPPDATA%\OFMT` werden nie überschrieben. | Keine Installationen mit alten Datenordnern mehr unterstützt werden müssen (z. B. nach einem klaren Major-Wechsel mit Hinweis in den Release Notes). |
| Env-Fallback `ONYXSTUDIO_*` | `OfmtIdentity.FindEnvironmentVariable` (liest `OFMT_*` zuerst) | Bestehende Skripte/Setups mit alten Variablen funktionieren weiter; `OFMT_*` hat immer Vorrang. | Alle dokumentierten Wege auf `OFMT_*` umgestellt sind und eine Übergangsfrist abgelaufen ist. |
| Sidecar-Lesefallback `.onyxraw.json` | `src/Ofmt.Runtime/Cooking/RawAssetEditor.cs` (`LegacySidecarSuffix`) | Bereits gespeicherte Importeinstellungen gehen nicht verloren; beim Speichern entsteht `.ofmtraw.json`. | Keine alten Sidecars mehr im Umlauf sind. |
| Produktname „Onyx Fortnite Modding Tool“ | `OfmtIdentity.ProductFullName`, UI/Manifest/Doku/Screenshots | Der Langname ist Teil der Marke OFMT („OFMT – Onyx Fortnite Modding Tool“) und kein Altrest. | – (Markenentscheidung) |
| `UAssetAPI/UAssetAPI/` (versioniert, Projektverweis) sowie lokal ignorierte `UFMT/`-/UAssetAPI-Test- und Doku-Bäume | Projektverweise | `UAssetAPI/UAssetAPI` wird für den Build gebraucht und ist Teil des Repos; `UFMT/` und die ungenutzten UAssetAPI-Teile bleiben nur lokal. Alte Bezeichner darin gehören zu den Upstream-Projekten. | – |

## In Punkt 10 entfernt

- **`ONYXSTUDIO_STAGE`-Fallback in `BlenderService.cs`:** Das mitgelieferte
  `Blender/export_fbx.py` sendet ausschließlich `OFMT_STAGE ...`. Der alte Protokoll-Fallback
  wurde nur für frühere Skriptstände gebraucht und ist entfallen. `ReportRelevantLine` wertet
  jetzt nur noch `OFMT_STAGE ` aus.
- Alte Onyx-/S9-Dateien und -Ordner sind nicht mehr Teil des Git-Baums (Rename-Commit
  `0e0eaca`, Repo-Hygiene in Punkt 6). Lokal vorhandene Altordner werden nur noch gelesen,
  nie verändert oder gelöscht.

## Nicht mehr verwendete Altlasten

- Der alte Blender-Protokoll-Fallback `ONYXSTUDIO_STAGE` ist entfernt.
- Screenshots/Vorschauen tragen OFMT-Branding (Punkt 2); „ONYX FORTNITE MODDING TOOL“ ist dort
  der beabsichtigte Langname, kein Altrest.
