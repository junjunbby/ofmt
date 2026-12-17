# OFMT – "Premium Black" Design System

**Branding (2026-12-16):** Since the full rename, the program is called **OFMT** (**Onyx Fortnite Modding Tool**; assemblies/namespaces `Ofmt.*`, solution `OFMT.slnx`, app `ofmt.exe`, CLI `ofmt.exe`/`ofmt.dll`, data folder `%LOCALAPPDATA%\OFMT`). The brand in the top bar is a white **O** monogram on a black tile with the wordmark "OFMT"; the short form in texts is "OFMT".

**Last updated:** 2026-12-16  
**Scope:** the entire WinUI interface (`src/Ofmt.App`) and the embedded viewport (`src/Ofmt.App/Viewport`).  
**Goal:** a calm, clear, high-quality interface in deep black with grays and one white accent; no neon accents, no colorful panels, maximum clarity for workflows a–h. The only additional color family is the central **number system** (ice blue for editable numbers, gold/red for diffs, gray for read-only) plus the rarity color on the viewport game card.

## 1. Principles

1. **One UI accent + number system:** White (`#F5F5F7`) marks active states and primary actions. Blue/cyan does not appear in the chrome; apart from the status colors, there is only the central number system (ice blue `#8AC7E8`, diff gold `#F2C879`/diff red `#E58A8A`, read-only gray `#8E8E94`) and the rarity color on the item card in the viewport.
2. **Three clear spaces:** navigation/source on the left, content/viewport in the center, details/actions on the right. The Library, Item Studio and UAsset Workbench workspaces have separate status bars and a segmented switch in the top bar (`Library | Item Studio | UAsset`).
3. **Important first, rare things collapsed:** expanders for source options, "Filters & options", "Export & exchange", "Folders & deploy target", "Activity log", inspector details.
4. **Everything central:** colors, brushes, typography, radii and control templates live in `App.xaml`; `MainWindow.xaml` contains no color values. Dynamic status brushes come from `Theme/StudioPalette.cs` as a mirror of the same palette.
5. **Honest states:** every area has an empty state with a next step. "Next step" is computed from the current state (`ItemWorkflowAdvisor`), not a fixed placeholder text.

## 2. Colors

All values are in `src/Ofmt.App/App.xaml` (resources `*Color`, `*Brush`). `Theme/StudioPalette.cs` mirrors the dynamically used brushes.

| Role | Resource | Value | Use |
|---|---|---|---|
| Window | `WindowBackgroundColor` | `#050506` | App background, viewport, library tiles |
| Surface | `SurfaceColor` | `#101012` | Cards |
| Raised surface | `SurfaceRaisedColor` | `#161618` | Secondary buttons, next-step box, dialogs |
| Inset surface | `SurfaceInsetColor` | `#0A0A0C` | Inputs, badges, inset boxes, icon frames |
| Hover | `SurfaceHoverColor` | `#1C1C1F` | Button/row hover |
| Pressed | `SurfacePressedColor` | `#252529` | Button/row pressed |
| Selected | `SurfaceSelectedColor` | `#202024` | Selected row/tile, active tab, active mode button |
| Divider | `LineColor` | `#222226` | Card borders, separators, default borders |
| Strong line | `LineStrongColor` | `#34343A` | Focus/active selection, scrollbar thumb |
| Overlay line | `LineOverlayColor` | `#26FFFFFF` | Glass bars in the viewport |
| Primary text | `TextPrimaryColor` | `#F5F5F7` | Titles, values, active states |
| Secondary text | `TextSecondaryColor` | `#A6A6AC` | Body text, subtitles, hints |
| Tertiary text | `TextTertiaryColor` | `#8E8E94` | Labels, metadata, placeholders (contrast ≥ 4.5:1 on surface and window) |
| Disabled text | `TextDisabledColor` | `#47474D` | Inactive glyphs |
| Accent | `AccentColor` | `#F5F5F7` | Primary button, active toggles, progress, focus |
| Accent hover/pressed | `AccentHoverColor` / `AccentPressedColor` | `#FFFFFF` / `#D6D6DA` | Primary button states |
| On accent | `OnAccentColor` | `#0A0A0B` | Text on primary button/checkbox |
| Badge | `BadgeColor` | `#1A1A1D` | Status pills, badges |
| Glass | `GlassColor` | `#E6101012` | Viewport control bar, floating bars |
| Scrim | `ScrimColor` | `#CC050506` | No-selection overlay, drop overlay |
| Success | `SuccessColor` / soft `#132219` / line `#24402F` | `#86C99A` | Deploy success, "Found" |
| Warning | `WarningColor` / soft `#241D12` / line `#493A22` | `#D9B36C` | Read-only hints, missing tools, warning banners |
| Error | `DangerColor` / soft `#291617` / line `#533033` | `#E58A8A` | Error banners, error status |
| Progress | `ProgressTrackBrush` | `#222226` | ProgressBar track |
| Editable number | `NumberAccentColor` / `NumberAccentBrush` | `#8AC7E8` | Numbers in editable values, JSON, dialogs, item card |
| Number field | `NumberAccentSoftColor` / `NumberAccentLineColor` | `#0D161C` / `#3A6B85` | Surface and clear border of `NumberFieldStyle` |
| Changed number (new) | `NumberChangedColor` / `NumberChangedBrush` | `#F2C879` | Diff: new numbers after `→` |
| Changed number (old) | `NumberChangedOldColor` / `NumberChangedOldBrush` | `#E58A8A` | Diff: old numbers before `→` |
| Read-only number | `NumberReadOnlyColor` / `NumberReadOnlyBrush` | `#8E8E94` | Non-editable values, headers, names, imports, logs |

**Rarity colors:** only the viewport game card uses the item's rarity color (for example `#3d8bff` for Rare) — as a 2 px line on the top edge of the card (`::before`) and for the rarity row. The viewport and app chrome stay neutral.

**WinUI accent overrides:** `SystemAccentColor` and the `AccentFill*`/`TextOnAccent*` brushes are set to the white palette so the machine's system accent color does not bring blue into the app. TextBox, ComboBox, ListView, GridView, TreeView, ScrollBar and ContentDialog brushes are overridden as well.

**Test exceptions:** `ThemeAndWorkflowTests.Theme_UsesNeutralBlackPaletteWithWhiteAccent_AndNoBlueOrTealChrome` verifies that all brushes except the semantic Success/Warning/Danger families and the `Number` prefix are neutral (max. channel deviation 24) and that old blue/teal values no longer appear anywhere.

## 3. Typography

| Role | Font | Size | Weight | Use |
|---|---|---|---|---|
| Display | Segoe UI Variable Display | 22 | SemiBold, tighter | Page titles ("Library", "Asset Library") |
| Item title | Segoe UI Variable Display | 20 | SemiBold, tighter | Selected item |
| Card title | Segoe UI Variable Text | 15 | SemiBold | Project name, result headers |
| Body | Segoe UI Variable Text | 12 | Regular | Values, descriptions, rows |
| Subtitle | Segoe UI Variable Text | 12 | Regular, secondary | Hints, diff summary |
| Caption | Segoe UI Variable Text | 11 | Regular, secondary | Helper texts, field values |
| Muted / field label | Segoe UI Variable Text | 10 | Regular or SemiBold | Metadata, field labels |
| Section label | Segoe UI Variable Text | 10 | SemiBold, tracking 100 | "INVENTORY", "PROPERTIES", "EDIT & BUILD", etc. (uppercase) |
| Button/status | Segoe UI Variable Text | 10–11 | SemiBold | Actions, status bar |
| Badge | Segoe UI Variable Text | 8–9 | SemiBold/Bold, tracking | Type, role, access badges |
| Mono | Cascadia Mono | 9–10 | Regular | IDs, raw values, paths, verification, log |

Secondary text is generally secondary/tertiary; only titles, values and active states are primary white.

## 4. Shape, spacing, motion

- **Radii:** cards `18`, overlays/dialogs `16`, inset boxes/viewport control bar `14`, small surfaces/inner cards `12`, controls (buttons, inputs, toggles) `10`, badges/pills `999`.
- **Spacing:** workspace `24` left/right, `8` top, `16` bottom; column gap `20`; card gap `14` (Library/Studio left) or `16` (Studio center/right); card padding `14–20`; small gaps `6/8/10/12/14`.
- **Window:** default size `1520 × 980`; top bar `64`, status bar `36`, workspace fills the rest; viewport in Item Studio `360` high.
- **Shadows:** only in the viewport (card, subtle shadow) and in menus; cards separate through surface + 1 px line.
- **Motion:** short, gentle state changes in the WinUI templates; the viewport respects `prefers-reduced-motion`.

## 5. Components

| Component | Resource/file | Rules |
|---|---|---|
| Card | `CardStyle` | `SurfaceBrush`, `LineBrush`, radius 18, padding 18 (often overridden to 14–20) |
| Inset | `InsetBoxStyle` | `SurfaceInsetBrush`, radius 12, padding 12,10 |
| Banner | `BannerNeutralStyle`, `WarningBannerStyle`, `DangerBannerStyle`, `SuccessBannerStyle` | Only for real semantics; color + matching soft surface/line |
| Badge | `BadgeStyle` | Pill, badge surface, 1 px line; type/primary role/access |
| Primary button | `PrimaryButtonStyle` + `PrimaryButtonTemplate` | White surface, black text, hover/pressed through accent brushes, disabled 38% opacity |
| Secondary button | `SecondaryButtonStyle` + `SecondaryButtonTemplate` | Raised surface, line, hover/pressed through neutral surfaces |
| Quiet button | `QuietButtonStyle` | Transparent, secondary text; for helper actions (reset, remove, sidebar) |
| Tool toggle | `ToolButtonStyle` + `ToolToggleButtonTemplate` | Inset surface; checked = `SurfaceSelectedBrush` + `LineStrongBrush` + primary text |
| Navigation tab | `NavTabToggleStyle` | In segmented switch; checked = active surface/line |
| CheckBox | `CheckBoxStyle` + `CheckBoxTemplate` | 16 px box, radius 5, checked = white accent + black checkmark |
| Inputs | `InputTextBoxStyle`, `InputComboBoxStyle`, `InputAutoSuggestBoxStyle` | Surface `#141416`, 1 px line `#2A2A2F`, focus line `#B8B8BE`, radius 10 |
| Number field | `NumberFieldStyle` (BasedOn `InputTextBoxStyle`) | Surface `#0D161C`, line `#3A6B85`, text `#8AC7E8`, Cascadia Mono, SemiBold, right-aligned — used everywhere for number fields (Item Studio, UAsset Workbench, add dialogs) |
| Number text | `Controls/NumberText.cs` (`NumberText`) | Renders text through `NumberHighlighter`/`NumberDiff`; numbers mono/bold, colors by `Tone` (Editable, ReadOnly, Plain, Diff, Json, Error); see section 10 |
| Expander | `CleanExpanderStyle` | Header line with chevron only, no border; content only when needed |
| List rows | `ListRowContainerStyle` | Hover `#1A1A1D`, selected `#242429`, primary text |
| Tiles | `AssetTileContainerStyle` | 214×236 grid, card 202×224, inset surface, radius 16 |
| Dialogs | Implicit `ContentDialog` style + `ContentDialog*` brushes | Raised surface, strong line, primary text; no system blue actions |
| Scrollbars | `ScrollBarThumbFill` | Neutral gray `#3A3A41` |

All button/toggle/CheckBox templates are in `App.xaml`; the styles only reference them. No control in `MainWindow.xaml` defines its own colors.

## 6. Layout

```
┌─────────────────────────────────────────────────────────────────────┐
│ Top bar 64: brand + workspace name | [Item Modding | Raw Assets / Cooking] | LOCAL │
├───────────────┬───────────────────────────────────┬─────────────────┤
│ Left          │ Center                            │ Right           │
│ Navigation /  │ Content / Viewport /              │ Details /       │
│ Source        │ Properties                        │ Actions         │
├───────────────┴───────────────────────────────────┴─────────────────┤
│ Status bar 36: status · progress (only when needed) · version       │
└─────────────────────────────────────────────────────────────────────┘
```

- **Library:** `264 | * | 336` — left: workspace/project/library/recent imports/folders/import history; center: library header with search, kind, format and sort filters, sort direction, GRID/list + tile grid (or list); right: inspector with preview, actions and FILE card, plus collapsed detail cards below.
- **Item Studio:** `360 | * | 412` — left: item source (container summary, SCAN FOLDER/SCAN FILE, "Source details & focus"), local tools (collapsed), inventory (search, focus, "Filters & options", summary, list); center: item header (title, metadata, stats row, DataTable row, "Export & exchange"), viewport `360`, properties (search, role filter, list); right: EDIT & BUILD (Next step, approach A–D, mode-specific fields), COMPARE · OLD → NEW, BUILD & DEPLOY, LAST BUILD (after build), ACTIVITY LOG (collapsed).
- **UAsset Workbench:** `292 | * | 390` — left: source (OPEN/REOPEN, engine version, `.usmap`, map struct type overrides, overview, file actions including COPY/PASTE ENTRY, REPLACE REFERENCES, PATCH .USMAP, property type help), center: export dropdown + tabs (`PROPERTIES`, `JSON`, `HEADER`, `NAMES`, `IMPORTS`, `EXPORTS`, `CONTAINER`), toolbar with UNDO (Ctrl+Z), REDO (Ctrl+Y), COPY/PASTE ENTRY and HIDE READ-ONLY, filter/expand/collapse/refresh/+PROPERTY/+ROW/+COLUMN and tree or container list; right: `SELECTED ROW` (preview, value/number field, APPLY VALUE, ADD CHILD, DUPLICATE, DELETE), last operation and activity log. Settings card `UASSET WORKBENCH` for expand mode, remembering expand/collapse and hiding read-only rows.
- **Viewport:** model in the center, game card at top right, control bar (WIREFRAME/GRID/RESET) **at top left** so it never collides with the card; control hints at bottom center.
- **Raw Assets / Cooking:** `300 | * | 430` — left: raw sources, path settings (collapsed), raw file list and cooked raw library with ADD TO ITEM MOD; center: raw asset editor (preview/waveform/property cards, replace, save); right: cooking pipeline with step list, progress, log and RETOC ENGINE card. Own status bar.
- **Top bar:** two main tabs (**Item Modding** and **Raw Assets / Cooking**). In the Item Modding tab, the sub-navigation (**Library | Item Studio | UAsset**) sits as a floating bar directly below the top bar; it is hidden in the Raw tab and in Settings. "LOCAL FILES ONLY" stays on the right. All working actions sit in the three columns.

## 7. States, empty states and feedback

- **Empty states:** library empty ("Nothing here yet" + IMPORT FILES/FOLDER), inventory empty ("No item source loaded" or "No items match the current focus/filter" with a hint), no item selected (viewport overlay "No item selected" + explanation), no properties ("No properties to show" + search/filter hint), no diff ("No changes to compare yet." + explanation), no build (LAST BUILD hidden, DEPLOY NEW FILES disabled), deploy without paks folder (Next step asks for "Folders & deploy target"), read-only item ("Read-only item" + warning banner, editing/replacing/building disabled).
- **Next step:** `ItemWorkflowAdvisor.Advise(...)` returns a title + short text for: no item, read-only, deployed, package ready (with/without deploy folder), mode A without/with edited source, mode B without/with staged change, mode C without/with replacement, mode D without/with own asset, review. The box is at the top of EDIT & BUILD.
- **Status:** each workspace status bar shows a status dot + text on the left (`StatusBrush` from the palette: neutral white for work/hints, green `SuccessBrush` after successful deploy, red `DangerBrush` for errors; `WarningBrush`/warning lines appear in warning banners and in the log), progress only during scan/import, version on the right. The viewport has its own subtle hints.
- **Immediate feedback:** clicking an EDIT property fills the current value into `EditValue`, shows the hint "Current: …" and automatically switches to mode B when in mode A without an edited source. "ADD CHANGE" stages the change, clears the input field and updates Compare + Next step. Errors appear as plain text in the status, log and, if applicable, banner/dialog.
- **Build invalidation:** changing item, mode, container, mod name, workspace, build folder, edited files, replacement or custom asset discards the old build result (`InvalidateBuildResult` → "Previous build result cleared because an input changed. Build again before deploying."). The paks folder is only the deploy target: changing it leaves a finished package intact and enables DEPLOY NEW FILES. This ensures a stale package can never be deployed.
- **Build/deploy state:** `ItemBuildActions.Resolve` (in `src/Ofmt.Weapons/Services/ItemWorkflowAdvisor.cs`) is the single owner of the button states. Without a finished package, the primary action is "BUILD + DEPLOY" (F9) and is enabled only with a valid source; after a successful BUILD PACKAGE it becomes "DEPLOY NEW FILES" (deploys the finished package without rebuilding as soon as a paks folder is selected; without a paks folder it is disabled and "Next step" asks for the folder). BUILD PACKAGE and the primary action are locked while an undeployed or deployed package exists; only an input change discards the result and enables building again. After a successful deploy, all three buttons are disabled, the status dot is green and "Next step" shows "Deployed". A missing paks folder after a standalone BUILD PACKAGE is not an error but a neutral hint.
- **Deploy protection:** existing files are never overwritten; originals are never overwritten; every change is shown as a diff before writing, then verified through roundtrip and pak reader.

## 8. Workflows a–h

| # | Workflow | Path in the UI | Defaults / convenience | Feedback / edge cases |
|---|---|---|---|---|
| a | **Find a weapon and change stats** | Item Studio → search/focus "Weapons & gameplay" → select weapon → in PROPERTIES click e.g. `DmgPB` → change value → ADD CHANGE → review Compare → BUILD + DEPLOY | Gameplay focus; role filter "All properties"/"Editable only"/"DataTable row"; clicking an EDIT property pre-fills the value and switches to mode B automatically if no source has been edited yet | Next step changes to "Review the diff"; Compare shows old → new + raw value; build only after confirmed diff; status "Change staged …" / "Deployed …" |
| b | **Replace a weapon with another weapon** | Approach **C · Replace with scanned item** → candidate list (same focus, supported) → choose replacement → review Compare → build | Candidates automatically limited to the same focus; the first target remains the package of the target weapon | Compare shows asset file (file name, shortened hashes), rarity, tier, stat table row and other differences; Next step "Review the diff"; source asset is renamed to the target package name; DataTable row stays its own |
| c | **Insert your own asset** | Approach **D · Use my own .uasset** → CHOOSE .UASSET → review preview → build | File is validated with the same item reader and renamed to the target package name | Clear error message for invalid/unsupported assets, no build; Compare shows replacement diff; Next step "Choose your asset"/"Review the diff" |
| d | **UAssetGUI/JSON round trip** | Approach **A · UAssetGUI or JSON**: EXPORT JSON (Ctrl+S) or OPEN UASSETGUI → edit externally and save a copy → CHOOSE .UASSET / IMPORT JSON (optionally CHOOSE EDITED DATATABLE) → Compare → build | Export/import via the item header expander "Export & exchange"; optionally item only, DataTable only or both; originals stay untouched | Status of selected files, diff of old → new values, backups in the workspace, roundtrip verification; UAssetGUI edits assets only, OFMT builds the package |
| e | **Change a gameplay item (ammo, consumable, trap, utility)** | Focus "Weapons & gameplay" → select item → edit properties (e.g. Rarity, MaxStackSize, UseDuration, bIsConsumable) or DataTable row → diff → build/deploy | Same full path as weapons; card shows gameplay stats (Max stack, Use time, Category, Consumable); DataTable is scanned and built along | Same compare/build/verify chain; item card and properties refresh after reload; read-only only for unsupported classes |
| f | **Build + deploy classic and IoStore** | BUILD & DEPLOY: MOD NAME, CONTAINER (Classic `*_P.pak` V8B or IoStore `.utoc/.ucas` via retoc `UE4_26`), "Folders & deploy target" (workspace, optional build folder, paks folder) → BUILD PACKAGE or BUILD + DEPLOY (F9) | Classic is the default; after BUILD PACKAGE the primary action becomes "DEPLOY NEW FILES" and deploys without rebuilding as soon as the paks folder is selected; without a folder it stays disabled and "Next step" points to the folder; after deploy, building/deploying is locked until an input changes; "Folders & deploy target" is collapsed by default | Last Build shows header, workspace/output/primary/manifest/backup, verification, warnings, deploy success (files, bytes, SHA-256); status turns green; activity log records everything; deploy refuses existing files; IoStore requires retoc and is untested in the real 14.60 client |
| g | **View and compare only** | Select item (inventory, library → OPEN IN ITEM STUDIO) → read viewport/game card, item header, properties with search/filter; for preview diff choose mode B/C/D/A without building | No write operation when selecting/viewing only; "No changes to compare yet" stays honest as long as nothing is selected | Read-only items show "Read-only item" and disable editing/replacing/building; build buttons are disabled without a diff; JSON/model export remains available |
| h | **View an item in the viewport with its game card** | Select item from inventory → viewport loads model + card; control bar at top left (WIREFRAME/GRID/RESET), drag = orbit, wheel = zoom, right-drag = pan, R = reset | Card at top right with rarity accent, kind, rarity, ammo type, name, ID/class, description, two-column stats (long values such as Ammo/Row stay on one line), tags, model hint | If a model is missing: honest no-model state with guidance (FModel/Blender export or sidecar), card stays; file format errors appear as an error message; control bar does not collide with the card |

## 9. Viewport design

- Files: `Viewport/styles.css`, `Viewport/viewport.js`, `Viewport/index.html`; embedded via `ViewportHost` (WebView2) with staged files.
- Neutral studio lighting (key/rim/fill), dark floor/shadow catcher, subtle grid, `ACES` tone mapping; no blue/cyan lights or gradients.
- Card: dark glass (`rgba(16,16,18,0.84)`), blur, 20 px radius, shadow; rarity color only on the edge and rarity row; icon only for a real icon; without an icon the card stays compact.
- Control bar: glass pill at top left (fixed relative to the card), labels at 9 px, GRID active by default; footer with calm control hints.
- Reduced motion: `@media (prefers-reduced-motion: reduce)` turns transitions/animations off.

## 10. Number system (central)

Numbers are highlighted consistently across all surfaces – not per view, but through central detection, one control and one number field style:

- **Detection:** `src/Ofmt.Core/Text/NumberHighlighter.cs` tokenizes text with a regex using lookbehind/lookahead: standalone numbers including signs, decimal separators (`,`/`.`), thousands groups (`1,500`), exponents and `%`. Versions (`v14.60`), IDs/hashes (`WID_..._T03`, `785df...`) and enum names (`EFortItemTier::III`) are not recognized as numbers. `ExtractNumbers`, `ContainsNumber`, `Split` (returns exactly the original text).
- **Diff:** `src/Ofmt.Core/Text/NumberDiff.cs` splits diff lines into runs: numbers before `→` are old, after `→` are new; numbers in labels before the last `:` stay neutral. Concatenated runs always produce exactly the original line.
- **App control:** `src/Ofmt.App/Controls/NumberText.cs` (`Tone` = `Editable`, `ReadOnly`, `Plain`, `Diff`, `Json`, `Error`; `TextSize`, `TextAlignment`, `MaxLines`, `BaseMono`, `MutedBase`) uses the core detection and renders numbers in Cascadia Mono, bold (diff old SemiBold), with accent/diff/gray brushes from `StudioPalette`.
- **Color rules:** default: editable/JSON numbers ice blue `#8AC7E8`; changed numbers old `#E58A8A`, new `#F2C879`; read-only numbers gray `#8E8E94`; `Error` colors text/numbers with the danger brush (error status); text outside numbers stays normal (secondary/tertiary depending on context). UI settings let you configure highlighting on/off, number color (Ice/Gold/Mint/Rose/White) and font size (`NumberText.ApplyDisplayOptions`); with highlighting off, text stays normal while diff colors and split remain. **Round 6 decision:** the selected number color applies only to normal numbers; diff colors stay semantic (old red, new gold) so changes remain readable. The hint in the settings (`NumberHint`) states this explicitly.
- **Central type detection:** `UAssetWorkbench.IsNumericKind` (Weapons) decides for tree and dialogs which property kinds count as numbers; the object package index also counts as a number (`IsNumeric=true`).
- **Number fields:** `NumberFieldStyle` in `App.xaml` (right-aligned, mono, SemiBold, number color from the UI settings on a derived dark surface/line; default ice blue `#8AC7E8` on `#0D161C` with line `#3A6B85`) for all numeric inputs: Item Studio `EditNumberValueBox`, Workbench `AssetNumberValueBox` and all add dialogs (`AssetDialogNumberBox`). `UiAppearance.ApplyNumberBrushes` updates `NumberAccentBrush`/`NumberAccentSoftBrush`/`NumberAccentLineBrush` together with `StudioPalette`.
- **Usage:** Item Studio property grid (`DisplayValue`/`RawLine`), diff (`DisplayLine`/`DetailLine`), UAsset tree, JSON view (`Tone="Json"`), header/names/imports/exports, status lines, dialog previews (read-only context gray, inputs in the number field) and the item card in the viewport.
- **Viewport:** `Viewport/viewport.js` has the same regex (`numberPattern`) and `appendNumberText(...)`, which places numbers in stats, subtitles and descriptions DOM-safely in `<span class="num">`; `styles.css` defines `--number-accent: #8ac7e8`, `--number-changed`, `--number-changed-old`, `.num` (mono, 700, tabular digits) and right-aligned `.item-stat-value`.

## 11. Description system

Short, targeted explanations instead of filler text – centralized in `src/Ofmt.Weapons/Services/StudioDescriptions.cs`. **Order since round 6:** real texts/field names from 14.60 assets take priority; the curated English texts are only a fallback. All descriptions are English.

- **Real assets:** `StudioDescriptionExtractor.Extract(assetOrFolder)` uses `WeaponAssetReader` to read real assets (including linked DataTables) and collects `Description`/`ShortDescription` per item plus every field name that occurs. `WriteCatalog` writes/merges `descriptions.json`; `Install` stores it under `%LOCALAPPDATA%\OFMT\descriptions.json` (or `OFMT_DESCRIPTIONS`) and loads it immediately. `StudioDescriptions.ReloadOverrides` loads it at startup; `ApplyOverridesJson`/`ClearOverrides` replace it. `RegisterItemDescription` takes over descriptions from the Item Studio scan for the running session.
- **Limit:** cooked assets contain no editor tooltips; field explanations therefore remain curated. Unknown names still return `""` (no placeholder).
- **CLI:** `items descriptions <assetOrFolder> [--out <descriptions.json>] [--install]`.

Short, targeted explanations instead of filler text – centralized in `src/Ofmt.Weapons/Services/StudioDescriptions.cs`:

- **Properties:** `PropertyDescription(rawName)` for item/weapon/DataTable fields (e.g. `DmgPB`: "Damage per pellet at close range … higher values kill faster", `RowName`, `RowStruct`, `WeaponStatHandle`, `ItemData`). `WeaponProperty.Description` and `WeaponPropertyCatalog.DescriptionFor` use the same source; unknown names return `""`.
- **Types:** `TypeDescription(kind|type)` for property kinds and tree types (`FloatProperty` → `Float`, `Struct · …`, `Row · …`, `Array · …`, `Map · …`, `Set · …`); appears as helper text below the kind selector in every add dialog and in the CLI output of `asset types`.
- **Concepts:** `ConceptDescription(key)` for DataTable, Row, Column, RowName, Item-Link (`DataTableRowHandle`), Package, Import, Export, NameMap, Property, Struct, Enum, ObjectRef, SoftObject, JSON, Header, CustomVersions, Number, Staging, Raw.
- **Header:** `HeaderDescription(label)` for all header fields; custom version counters receive a generic, concrete explanation in the workbench header.
- **Where it appears:** Item Studio property rows as a tooltip (`WeaponPropertyRow.TooltipText`) and in the edit hint (`EditPropertyHint`); item header as an info row about DataTable origin and damage (`SelectedHelpText`); workbench `SelectedHint` (property + type description), DataTable help row (`TableHelpText` with row/column count and field names), dialog hints (DataTable, item link, RowName, package path) and tooltips on non-obvious buttons (`+ ROW`, `+ COLUMN`, `NEW DATATABLE`, `LINK DATATABLE ROW`, `SETTINGS`).
- **Deliberately without text:** obvious actions (OPEN, SAVE, CLOSE, EXPAND ALL, Copy) and well-known number fields without explanation keep no tooltip; unknown names get no placeholder.

## 12. Settings (interface and paths)

Dedicated workspace `SettingsOverlay` (top bar toggle `SETTINGS`, `ModeLabel = SETTINGS`, title "OFMT — Settings"), reachable from every workspace; `CLOSE` returns to the previous workspace. Both `UiSettings` **and** all paths are saved in `AppSettings` (`%LOCALAPPDATA%\OFMT\settings.json`), atomically via temp file; loading/saving normalizes all values. The interface stays unchanged (no additional themes).

| Group | Options (values) | Effect |
|---|---|---|
| Design | Theme `Black` (fixed), accent `Neutral` (default `#F5F5F7`), `Ice`, `Gold`, `Mint`, `Rose` | `UiAppearance.ApplyAccent` mutates the shared brushes (`AccentBrush`, `AccentHover/PressedBrush`, `OnAccentBrush`, WinUI accent overrides, `SystemAccentColor*`) in `App.xaml`; surfaces remain black. |
| Font & density | FontSize `Compact` (0.9) / `Normal` (1.0) / `Large` (1.15); Density `Compact` (0.82) / `Normal` (1.0) / `Comfortable` (1.16) | `UiAppearance.ApplyScales` scales text sizes (except `NumberText`), margins, paddings, stack/grid spacing as well as fixed `Width`/`Height`/`Min*`/`Max*` values and absolute `ColumnDefinition`/`RowDefinition` widths/heights with `SizeScale = Math.Max(FontScale, DensityScale)`; the sidebar column (`BrowserSidebarColumn`) is excluded via `UiAppearance.ExcludeColumn`. Base values are cached per element/track so switching and resetting are lossless. New elements are scaled afterwards via `LayoutUpdated` while scaling is active. |
| Numbers | Highlight on/off; color `Ice`/`Gold`/`Mint`/`Rose`/`White` | `NumberText.ApplyDisplayOptions` updates all instances (including dialogs and the preview in the settings) and `StudioPalette.SetNumberAccentColor`; the viewport receives `setNumberOptions({highlight,color})`. |
| Viewport | Grid on/off, lighting `Studio`/`Soft`/`Contrast`, auto-rotation on/off | At startup, after saving and when initializing both viewports: `SetGridAsync`, `SetLightingProfileAsync`, `SetAutoRotateAsync`; the toggles in the viewport bars are synchronized. **Round 6:** the grid/auto-rotate switches in both viewport bars write their value into `_settings.Ui.ViewportGrid`/`ViewportAutoRotate`, save globally, update the settings draft and both viewports (`SetViewportOptionAsync`). |
| Layout & startup | Library sidebar width 220–360 px (default 264), default workspace `Library`/`Item Studio`/`UAsset`, "Remember last open workspace" (default on) | `BrowserSidebarColumn.Width`; startup workspace = last workspace (if remembering) otherwise default; `--asset` and smoke modes take priority. **Round 6:** `LastWorkspace` is always saved on every workspace switch, even when remembering is off; the option only decides whether it is used at startup. |
| Paths & tools | 14 fields: Unreal Editor, Unreal Project, 14.60 Build Folder, Paks Folder, Export Folder, Cook/Staging Folder, Mod Workspace, UAssetGUI, FModel, Blender, retoc, repak, Mappings, Raw Assets Folder | `PathSettingsViewModel` with `PathFieldViewModel` (label, hint, value, existence status, `BROWSE…` file/folder picker, `DETECT TOOLS`, `CLEAR ALL`). Empty fields = auto-detection; non-existent non-empty paths block `SAVE SETTINGS` with the field name. All paths are saved in the same global `settings.json` and read by CLI, Item Studio, Workbench and cook service. |

- **Files:** `Infrastructure/Settings/AppSettings.cs` (`UiSettings`, path properties, `NormalizePaths`, `ContentEquals`, `Load/Save(path?)`, `Normalize`, `Clone`), `App/ViewModels/UiSettingsViewModel.cs` (draft, labels, hints, `HasUnsavedChanges`, `Save`, `ResetDefaults`, `ReloadFrom`), `App/ViewModels/PathSettingsViewModel.cs` (13 path fields, status, picker helpers, `Save`, `DetectTools`, `ResetDefaults`, `ReloadFromSettings`, `HasUnsavedChanges`), `App/Theme/UiAppearance.cs` (accent, scaling including fixed sizes, hex tables), `MainWindow.xaml` (`SettingsOverlay`, `SettingsToggle`, `ItemRotateToggle`, card `PATHS & TOOLS`), `MainWindow.xaml.cs` (workspace switching, startup workspace, persistence, viewport application, pickers, close confirmation).
- **Behavior:** changes in the form remain a draft until `SAVE SETTINGS` is pressed; `RESET DEFAULTS` resets the UI and path forms; `CLOSE`, turning off the `SETTINGS` toggle and switching to Library/Item Studio/UAsset ask via dialog (`DISCARD CHANGES` / `KEEP EDITING`) when there are unsaved UI or path changes. After saving, Item Studio adopts the global paths (including clearing back to default) and the workbench adopts the configured mappings file unless a manually selected path is set there. Write errors appear in red in the status line of the settings area.

## 13. DataTable workflow

Missing tables, rows, columns and item links can be created entirely in the app (and CLI):

1. **New DataTable file:** `NEW DATATABLE (.UASSET)` in the UAsset workspace (or `NEW DATATABLE` in Item Studio) → dialog with table name, row struct (default `FortItemRow` or `FortRangedWeaponStats` for weapons), first row, split option and **Prefill standard schema columns**; then save picker. `UAssetWorkbench.CreateDataTable` builds a UE 4.26 asset with imports (`Package`, `DataTable`, `ScriptStruct`), `DataTableExport`, `RowStruct` reference and optionally a first row with schema columns (`DataTableSchemas`: `AthenaRangedWeapons`/seasonal `*RangedWeapons` 164 columns `FortRangedWeaponStats`, `AthenaMeleeWeapons` 78 columns `FortMeleeWeaponStats`, generic weapons 13 columns, otherwise 5 columns `FortItemRow`), writes to staging, reads back and only then moves it to the target path. The new file is opened directly. New tables are plain `.uasset`/`.uexp` files under `/Game/Athena/Items/<Table>` and need no cooking/pak.
2. **New row:** `+ ROW` (DataTable export selected) → name, optionally copy fields from the selected row; `AddTableRow`.
3. **New column:** `+ COLUMN` (DataTable export) → name, kind, value, type hint; `AddTableColumn` checks name/duplicates, creates a fresh property for each row and appends it atomically to all rows (at least one row required).
4. **Single field:** `ADD FIELD` on a row/struct as before.
5. **Link to item:** `LINK DATATABLE ROW` in the `SELECTED ROW` area (on any export except DataTable) → choose an existing `DataTableRowHandle` or create a new handle, choose the DataTable file via picker, enter RowName, optionally a package path. `LinkDataTableRow` checks that the row exists in the target table, updates/creates the `DataTableRowHandle` struct (`DataTable` object reference + `RowName`) and adjusts the DataTable/package import (rename existing import or create a new import). Default package: folder of the existing table import or `/Game/Athena/Items/<Table>`.
6. **Help:** with a DataTable export selected, the tree card shows `TableHelpText` (concept, row/column count, first field names, next steps); `SelectedHint` adds property/type descriptions; `LINK DATATABLE ROW` explains `DataTableRowHandle` and RowName.
7. **CLI parity:** `asset create-table --out <new.uasset> [--name …] [--row-struct …] [--first-row …] [--single|--split] [--overwrite]`, `asset add-column <file> <exportIndex> <name> <kind> [--value …] [--struct-type …] --out <copy.uasset>`, `asset link-table <file> <exportIndex> <table.uasset> <rowName> [--handle …] [--new-handle] [--package …] --out <copy.uasset>`. `--new-handle` forces a new handle together with `--handle` and aborts if the name already exists; in the dialog, "Create a new handle" suggests an available default name.
8. **Item Studio (round 6):** `NEW DATATABLE` creates a table with the standard schema for the selected item and optionally saves a linked item copy under `Linked\<ItemId>.uasset` (`ItemDataTableService.CreateForItem`); `LINK DATATABLE ROW` links the item to an existing table/row (`ItemDataTableService.LinkItemToTable`). The original item is never overwritten; the app verifies handle, RowName and DataTable import by reading back. Package suggestion: `/Game/Athena/Items/<Table>`.
9. **CLI parity (round 6):** `items create-table <item.uasset> --out <table.uasset> [--name …] [--row-struct …] [--row …] [--no-schema] [--no-link] [--link-out …] [--single|--split] [--overwrite]`, `items link-table <item.uasset> <table.uasset> <rowName> --out <linkedItem.uasset> [--handle …] [--package …] [--new-handle] [--single|--split] [--overwrite]`.
10. **Limits:** new tables are standalone UE 4.26 files; whether a real 14.60 client accepts a newly created table/row without further cooking/asset registry entry has not been verified against the game. `LinkDataTableRow` changes only the item asset, never the target table; the target table must exist as a file and already contain the row. `CreateDataTable` without a schema creates no fields (the row starts empty; columns are added afterwards with `+ COLUMN`).

## 14. Maintenance and verification

- New colors/radii/styles belong exclusively in `App.xaml`; for dynamic brushes in C#, extend `Theme/StudioPalette.cs`.
- `tests/Ofmt.Tests/ThemeAndWorkflowTests.cs` checks: neutral palette + white accent + no old blue/teal values, central templates/tokens/WinUI overrides, no color literals in `MainWindow.xaml`, palette use in the ViewModels, viewport neutrality, existing use-case controls/empty states, `ItemWorkflowAdvisor`, ViewModel wiring, shortened hashes in diff details, the collision-free viewport control bar/long stat values as well as the central wiring of the number system (theme keys, `NumberFieldStyle`, `NumberText`, XAML handlers, dialogs, viewport `.num`).
- `tests/Ofmt.Tests/UAssetWorkbenchTests.cs` checks number detection, diff tokens, engine parser, property types, workbench workflows, JSON and source protection (13 tests, including `CreateDataTable`/`AddTableColumn`/`LinkDataTableRow` roundtrip).
- `tests/Ofmt.Tests/UiSettingsTests.cs` (5 tests) checks defaults, save/load roundtrip of all UI options including preservation of other `AppSettings` fields, atomic save without temp leftovers, normalization/clamping, broken JSON → defaults and `Clone` independence.
- `tests/Ofmt.Tests/StudioDescriptionsTests.cs` (5 tests) checks that every known property/type/concept/header has a non-empty text, DataTable/damage/item-link descriptions are factually correct, unknown names stay empty, lookups are case-insensitive, the weapon catalog is fully described and header/item properties in the fixture carry descriptions.
- `ThemeAndWorkflowTests.UiSettings_DataTableCreationAndDescriptions_AreWiredInTheAppAndCli` checks the wiring of settings controls, save/load, startup workspace, viewport options, DataTable buttons/dialogs, description hints and CLI parity.
- **Round 6:** `tests/Ofmt.Tests/Round6Tests.cs` (20 tests) checks the Unreal cook command line exactly in UFMT order, quoting, editor resolution, all error cases (missing editor/project/content, exit code, timeout, cancellation, missing/empty cook folder, start/deploy errors) with an injectable fake runner, successful staging/pak/deploy flow including log/manifest, warning without deploy, path roundtrip/normalization, `UiSettings.ContentEquals`, DataTable schema, `CreateDataTable` with columns, `ItemDataTableService.CreateForItem`/`LinkItemToTable` (including source protection), `StudioDescriptionExtractor` as well as override priority and `RegisterItemDescription`. `ThemeAndWorkflowTests.Round6_PathsCookingDataTablesAndSettingsAnswers_AreWiredInTheAppAndCli` checks the app/CLI wiring (path card, pickers, close confirmation, fixed-size scaling, viewport write-back including startup guard, `LastWorkspace`, Item Studio DataTable/cook, `UiAppearance`, CLI path fallbacks).
- Overall status (2026-12-17): **349 passed, 0 failed, 5 skipped (354 tests)**. The 5 skipped tests are `[AssimpFact]` tests because the native Assimp loader cannot be loaded under Linux (glibc 2.43 missing); they run under Windows. Newly covered: all 27 property types and roundtrip (`AllPropertyTypesTests`), description/ammo aliases (`WeaponPropertyNameTests`), custom item pack including AssetRegistry.bin (`CustomItemTests`), full weapon DataTables (`WeaponStatsCoverageTests`). `BrandingAndMigrationTests.cs` (8 tests) checks OFMT branding in app/CLI/manifest/solution/settings path, migration from `OnyxStudio` and the older `S9Studio` (settings, tools, workspaces, cache skip, retry), the `OFMT_*`/`ONYXSTUDIO_*` env fallback and old `.onyxraw.json` sidecars; for legacy paths see `docs/LEGACY_COMPATIBILITY.md`.
- **Branding test:** `tests/Ofmt.Tests/BrandingAndMigrationTests.cs` checks window title, top bar monogram, page titles, manifest, CLI output, settings path and legacy data migration; `ThemeAndWorkflowTests.cs` continues to check the interface texts without the old program name.
- Rendered previews: `docs/screenshots/README.md`; the images are explicitly previews, not real app screenshots.
- **Limit:** the WinUI XAML compiler and the real app (WebView2, Windows) could not run in this Linux environment; XAML was checked only as XML, C# compiled against stubs, and the viewport rendered separately in Chromium.
