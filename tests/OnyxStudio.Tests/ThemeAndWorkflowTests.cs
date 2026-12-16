using System.Globalization;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using OnyxStudio.Weapons.Models;
using OnyxStudio.Weapons.Services;

namespace OnyxStudio.Tests;

public sealed class ThemeAndWorkflowTests
{
    private static readonly XNamespace Presentation = "http://schemas.microsoft.com/winfx/2006/xaml/presentation";
    private static readonly XNamespace Xaml = "http://schemas.microsoft.com/winfx/2006/xaml";

    private static string AppPath => Path.Combine(TestPaths.Root, "src", "OnyxStudio.App");

    [Fact]
    public void Theme_UsesNeutralBlackPaletteWithWhiteAccent_AndNoBlueOrTealChrome()
    {
        var document = XDocument.Load(Path.Combine(AppPath, "App.xaml"));
        var keyed = document.Descendants()
            .Where(element => element.Attribute(Xaml + "Key") is not null)
            .GroupBy(element => element.Attribute(Xaml + "Key")!.Value)
            .ToDictionary(group => group.Key, group => group.First());

        Assert.Equal("#F5F5F7", keyed["AccentColor"].Value);
        Assert.Equal("#050506", keyed["WindowBackgroundColor"].Value);
        Assert.Equal("#101012", keyed["SurfaceColor"].Value);
        Assert.Equal("#161618", keyed["SurfaceRaisedColor"].Value);
        Assert.Equal("#0A0A0C", keyed["SurfaceInsetColor"].Value);
        Assert.Equal("#F5F5F7", keyed["TextPrimaryColor"].Value);
        Assert.Equal("#A6A6AC", keyed["TextSecondaryColor"].Value);
        Assert.Equal("#8E8E94", keyed["TextTertiaryColor"].Value);
        Assert.Equal("#0A0A0B", keyed["OnAccentColor"].Value);

        // Small tertiary labels and placeholders need at least 4.5:1 on surface and window black.
        var tertiary = ParseHex("#8E8E94");
        Assert.True(ContrastRatio(tertiary, ParseHex("#101012")) >= 4.5, "Tertiary text contrast on surface must be >= 4.5:1.");
        Assert.True(ContrastRatio(tertiary, ParseHex("#050506")) >= 4.5, "Tertiary text contrast on window must be >= 4.5:1.");

        // Every colour except the semantic families and the dedicated number system must be neutral (R≈G≈B).
        foreach (var pair in keyed)
        {
            var hex = pair.Value.Name.LocalName == "Color"
                ? pair.Value.Value
                : pair.Value.Name.LocalName == "SolidColorBrush" && pair.Value.Attribute("Color")?.Value.StartsWith("#", StringComparison.Ordinal) == true
                    ? pair.Value.Attribute("Color")!.Value
                    : null;
            if (hex is null)
            {
                continue;
            }

            var (r, g, b) = ParseHex(hex);
            var spread = Math.Max(r, Math.Max(g, b)) - Math.Min(r, Math.Min(g, b));
            var isSemantic = pair.Key.StartsWith("Success", StringComparison.Ordinal) ||
                             pair.Key.StartsWith("Warning", StringComparison.Ordinal) ||
                             pair.Key.StartsWith("Danger", StringComparison.Ordinal) ||
                             pair.Key.StartsWith("Number", StringComparison.Ordinal);
            if (!isSemantic)
            {
                Assert.True(spread <= 24, $"{pair.Key} ({hex}) is not a neutral black/grey/white tone (spread {spread}).");
            }
        }

        // The old blue/teal accents must not survive anywhere in the app chrome or viewport source.
        var chrome = File.ReadAllText(Path.Combine(AppPath, "App.xaml")) +
                     File.ReadAllText(Path.Combine(AppPath, "MainWindow.xaml")) +
                     File.ReadAllText(Path.Combine(AppPath, "Viewport", "styles.css")) +
                     File.ReadAllText(Path.Combine(AppPath, "Viewport", "viewport.js"));
        foreach (var legacy in new[] { "37D6C4", "37d6c4", "4C7DFF", "4c7dff", "9FC2FF", "9fc2ff", "334155", "0B0E13", "0b0e13", "0D131C", "0d131c" })
        {
            Assert.DoesNotContain(legacy, chrome, StringComparison.Ordinal);
        }
    }

    [Fact]
    public void Theme_DefinesSharedTemplatesTokensAndAccentOverrides()
    {
        var document = XDocument.Load(Path.Combine(AppPath, "App.xaml"));
        var keys = document.Descendants()
            .Select(element => element.Attribute(Xaml + "Key")?.Value)
            .Where(key => key is not null)
            .Cast<string>()
            .ToHashSet();

        foreach (var required in new[]
                 {
                     "WindowBackgroundBrush", "SurfaceBrush", "SurfaceRaisedBrush", "SurfaceInsetBrush",
                     "SurfaceHoverBrush", "SurfacePressedBrush", "SurfaceSelectedBrush", "LineBrush", "LineStrongBrush",
                     "TextPrimaryBrush", "TextSecondaryBrush", "TextTertiaryBrush", "AccentBrush", "OnAccentBrush",
                     "SuccessBrush", "WarningBrush", "DangerBrush", "GlassBrush", "ScrimBrush",
                     "NumberAccentBrush", "NumberAccentSoftBrush", "NumberAccentLineBrush",
                     "NumberChangedBrush", "NumberChangedOldBrush", "NumberReadOnlyBrush",
                     "PageTitleStyle", "ItemTitleStyle", "CardTitleStyle", "SectionLabelStyle", "CaptionStyle",
                     "MutedCaptionStyle", "MonoTextStyle", "EmptyTitleStyle", "EmptyBodyStyle",
                     "CardStyle", "InsetBoxStyle", "BannerNeutralStyle", "WarningBannerStyle", "DangerBannerStyle",
                     "SuccessBannerStyle", "ViewportControlBarStyle", "FloatingBarStyle", "BadgeStyle",
                     "PrimaryButtonStyle", "SecondaryButtonStyle", "QuietButtonStyle", "SidebarNavButtonStyle",
                     "ToolButtonStyle", "NavTabToggleStyle", "CheckBoxStyle",
                     "InputTextBoxStyle", "InputComboBoxStyle", "InputAutoSuggestBoxStyle", "NumberFieldStyle",
                     "AssetTileContainerStyle", "ListRowContainerStyle", "CleanExpanderStyle",
                     "InspectorLabelStyle", "InspectorValueStyle",
                     "PrimaryButtonTemplate", "SecondaryButtonTemplate", "ToolToggleButtonTemplate", "CheckBoxTemplate",
                     "ControlCornerRadius", "CardCornerRadius", "SystemAccentColor",
                     "AccentFillColorDefaultBrush", "TextOnAccentFillColorPrimaryBrush",
                     "TextControlBackground", "ComboBoxBackground", "ListViewItemBackgroundSelected",
                     "ContentDialogBackground"
                 })
        {
            Assert.Contains(required, keys);
        }

        Assert.Contains(document.Descendants(), element =>
            element.Name.LocalName == "Style" &&
            element.Attribute("TargetType")?.Value == "ContentDialog" &&
            element.Attribute(Xaml + "Key") is null);

        // Styles must come from the shared templates/tokens, not from per-view colour copies.
        AssertStyleUsesTemplate(document, "PrimaryButtonStyle", "PrimaryButtonTemplate");
        AssertStyleUsesTemplate(document, "SecondaryButtonStyle", "SecondaryButtonTemplate");
        AssertStyleUsesTemplate(document, "QuietButtonStyle", "SecondaryButtonTemplate");
        AssertStyleUsesTemplate(document, "ToolButtonStyle", "ToolToggleButtonTemplate");
        AssertStyleUsesTemplate(document, "CheckBoxStyle", "CheckBoxTemplate");
        AssertStyleSetter(document, "CardStyle", "CornerRadius", "18");
        AssertStyleSetter(document, "PrimaryButtonStyle", "Foreground", "{StaticResource OnAccentBrush}");
        AssertStyleSetter(document, "SidebarNavButtonStyle", "FontWeight", "Normal");
    }

    [Fact]
    public void MainWindow_HasNoHardcodedColours_AndEveryThemeReferenceResolves()
    {
        var appText = File.ReadAllText(Path.Combine(AppPath, "App.xaml"));
        var windowText = File.ReadAllText(Path.Combine(AppPath, "MainWindow.xaml"));
        Assert.DoesNotMatch(new Regex("#[0-9A-Fa-f]{3,8}"), windowText);

        var appKeys = Regex.Matches(appText, "x:Key=\"([^\"]+)\"")
            .Select(match => match.Groups[1].Value)
            .ToHashSet();
        var referenced = Regex.Matches(windowText + appText, "\\{StaticResource ([^}]+)\\}")
            .Select(match => match.Groups[1].Value)
            .Distinct()
            .ToList();
        var missing = referenced.Where(key => !appKeys.Contains(key)).ToList();
        Assert.Empty(missing);

        var events = Regex.Matches(
                windowText,
                "\\b(?:Click|TextChanged|SelectionChanged|Checked|Unchecked|ItemClick|DoubleTapped|ItemInvoked|Expanding|DragOver|DragLeave|Drop)=\"([A-Za-z0-9_]+)\"")
            .Select(match => match.Groups[1].Value)
            .Distinct()
            .ToList();
        var codeBehind = File.ReadAllText(Path.Combine(AppPath, "MainWindow.xaml.cs"));
        var missingHandlers = events
            .Where(handler => !Regex.IsMatch(codeBehind, $@"\b{Regex.Escape(handler)}\s*\("))
            .ToList();
        Assert.Empty(missingHandlers);

        var names = Regex.Matches(windowText, "x:Name=\"([^\"]+)\"")
            .Select(match => match.Groups[1].Value)
            .ToHashSet();
        foreach (var control in new[]
                 {
                     "RootGrid", "TitleBarDragArea", "ModeLabel", "LibraryToggle", "WeaponsToggle",
                     "BrowserWorkspace", "WeaponOverlay", "BrowserStatusBar", "ItemStatusBar",
                     "ViewportWebView", "ItemViewportWebView", "BrowserPanel", "PreviewOverlay",
                     "SearchBox", "WeaponSearchBox", "PropertySearchBox", "EditValueBox", "EditNumberValueBox",
                     "AssetToggle", "UAssetOverlay", "UAssetStatusBar", "AssetTabTree", "AssetTabJson",
                     "AssetTabHeader", "AssetTabNames", "AssetTabImports", "AssetTabExports", "AssetSearchBox",
                     "WireframeToggle", "BoundsToggle", "GridToggle", "RotateToggle",
                     "ItemWireframeToggle", "ItemGridToggle", "ItemRotateToggle", "EmptyState", "DropOverlay", "FolderTree",
                     "SettingsToggle", "SettingsOverlay", "BrowserSidebarColumn"
                 })
        {
            Assert.Contains(control, names);
        }
    }

    [Fact]
    public void AppCode_UsesSharedPalette_InsteadOfScatteredColourLiterals()
    {
        var palettePath = Path.Combine(AppPath, "Theme", "StudioPalette.cs");
        var palette = File.ReadAllText(palettePath);
        Assert.Contains("0xF5, 0xF5, 0xF7", palette);
        Assert.Contains("0x86, 0xC9, 0x9A", palette);
        Assert.Contains("0xD9, 0xB3, 0x6C", palette);
        Assert.Contains("0xE5, 0x8A, 0x8A", palette);

        var sources = Directory.EnumerateFiles(AppPath, "*.cs", SearchOption.AllDirectories)
            .Where(path => !path.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}") &&
                           !path.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}") &&
                           !string.Equals(Path.GetFullPath(path), Path.GetFullPath(palettePath), StringComparison.OrdinalIgnoreCase))
            .ToList();
        Assert.NotEmpty(sources);
        foreach (var path in sources)
        {
            var text = File.ReadAllText(path);
            Assert.DoesNotContain("Color.FromArgb(255, 55, 214, 196)", text, StringComparison.Ordinal);
            Assert.DoesNotContain("Color.FromArgb(255, 246, 189, 96)", text, StringComparison.Ordinal);
            Assert.DoesNotContain("Color.FromArgb(255, 61, 213, 152)", text, StringComparison.Ordinal);
            Assert.DoesNotContain("Color.FromArgb(255, 37, 214, 196)", text, StringComparison.Ordinal);
            Assert.DoesNotContain("new SolidColorBrush(Windows.UI.Color.FromArgb", text, StringComparison.Ordinal);
        }

        var toolRow = File.ReadAllText(Path.Combine(AppPath, "ViewModels", "StudioToolRow.cs"));
        var propertyRow = File.ReadAllText(Path.Combine(AppPath, "ViewModels", "WeaponPropertyRow.cs"));
        var itemViewModel = File.ReadAllText(Path.Combine(AppPath, "ViewModels", "WeaponModdingViewModel.cs"));
        Assert.Contains("StudioPalette", toolRow);
        Assert.Contains("StudioPalette", propertyRow);
        Assert.Contains("StudioPalette.DangerBrush()", itemViewModel);
        Assert.Contains("StudioPalette.PrimaryBrush()", itemViewModel);
        Assert.Contains("StudioPalette.SuccessBrush()", itemViewModel);
        Assert.Contains("success: true", itemViewModel);
    }

    [Fact]
    public void StudioPaletteCodeMirror_MatchesEveryColourInAppXaml()
    {
        var palette = File.ReadAllText(Path.Combine(AppPath, "Theme", "StudioPalette.cs"));
        var matches = Regex.Matches(
            palette,
            @"public static readonly Color (\w+) = Color\.FromArgb\(255, 0x([0-9A-F]{2}), 0x([0-9A-F]{2}), 0x([0-9A-F]{2})\);");
        Assert.True(matches.Count >= 8, "StudioPalette.cs must define the shared colours as Color.FromArgb constants.");

        var document = XDocument.Load(Path.Combine(AppPath, "App.xaml"));
        var colours = document.Descendants()
            .Where(element => element.Name.LocalName == "Color" && element.Attribute(Xaml + "Key") is not null)
            .GroupBy(element => element.Attribute(Xaml + "Key")!.Value)
            .ToDictionary(group => group.Key, group => group.First().Value.Trim());

        foreach (Match match in matches)
        {
            var key = $"{match.Groups[1].Value}Color";
            var expected = $"#{match.Groups[2].Value}{match.Groups[3].Value}{match.Groups[4].Value}";
            Assert.True(colours.ContainsKey(key), $"App.xaml is missing the colour key {key} mirrored by StudioPalette.cs.");
            Assert.Equal(expected, colours[key]);
        }
    }

    [Fact]
    public void BuildActions_TurnPrimaryIntoDeployAfterBuild_AndLockAfterDeploy()
    {
        var idle = ItemBuildActions.Resolve(isBusy: false, isDeployed: false, hasResult: false, hasDeployFolder: false, hasBuildSource: true);
        Assert.True(idle.CanBuild);
        Assert.False(idle.CanDeploy);
        Assert.False(idle.IsPackageReady);
        Assert.True(idle.CanPrimaryAction);
        Assert.Equal(ItemBuildActions.BuildAndDeployLabel, idle.PrimaryActionLabel);

        // After BUILD PACKAGE the pending change list is empty, so the old CanBuild logic disabled
        // the primary button even though a deployable package exists. The primary action must deploy.
        var builtWithoutFolder = ItemBuildActions.Resolve(isBusy: false, isDeployed: false, hasResult: true, hasDeployFolder: false, hasBuildSource: false);
        Assert.False(builtWithoutFolder.CanBuild);
        Assert.True(builtWithoutFolder.IsPackageReady);
        Assert.False(builtWithoutFolder.CanDeploy);
        Assert.False(builtWithoutFolder.CanPrimaryAction);
        Assert.Equal(ItemBuildActions.DeployNewFilesLabel, builtWithoutFolder.PrimaryActionLabel);

        var builtWithFolder = ItemBuildActions.Resolve(isBusy: false, isDeployed: false, hasResult: true, hasDeployFolder: true, hasBuildSource: false);
        Assert.False(builtWithFolder.CanBuild);
        Assert.True(builtWithFolder.IsPackageReady);
        Assert.True(builtWithFolder.CanDeploy);
        Assert.True(builtWithFolder.CanPrimaryAction);
        Assert.Equal(ItemBuildActions.DeployNewFilesLabel, builtWithFolder.PrimaryActionLabel);

        var busy = ItemBuildActions.Resolve(isBusy: true, isDeployed: false, hasResult: true, hasDeployFolder: true, hasBuildSource: true);
        Assert.False(busy.CanBuild);
        Assert.False(busy.CanDeploy);
        Assert.False(busy.CanPrimaryAction);

        var deployed = ItemBuildActions.Resolve(isBusy: false, isDeployed: true, hasResult: true, hasDeployFolder: true, hasBuildSource: true);
        Assert.False(deployed.CanBuild);
        Assert.False(deployed.CanDeploy);
        Assert.False(deployed.IsPackageReady);
        Assert.False(deployed.CanPrimaryAction);
        Assert.Equal(ItemBuildActions.BuildAndDeployLabel, deployed.PrimaryActionLabel);

        // Changing an input calls InvalidateBuildResult (result null, not deployed) and unlocks building again.
        var afterInvalidation = ItemBuildActions.Resolve(isBusy: false, isDeployed: false, hasResult: false, hasDeployFolder: true, hasBuildSource: true);
        Assert.True(afterInvalidation.CanBuild);
        Assert.True(afterInvalidation.CanPrimaryAction);

        var noSource = ItemBuildActions.Resolve(isBusy: false, isDeployed: false, hasResult: false, hasDeployFolder: true, hasBuildSource: false);
        Assert.False(noSource.CanBuild);
        Assert.False(noSource.CanPrimaryAction);
    }

    [Fact]
    public void ItemWindow_PrimaryBuildDeployButton_UsesBuildStateAndRoutesToPrimaryAction()
    {
        var window = File.ReadAllText(Path.Combine(AppPath, "MainWindow.xaml"));
        var codeBehind = File.ReadAllText(Path.Combine(AppPath, "MainWindow.xaml.cs"));
        var viewModel = File.ReadAllText(Path.Combine(AppPath, "ViewModels", "WeaponModdingViewModel.cs"));

        Assert.Contains("Content=\"{Binding PrimaryActionLabel, Mode=OneWay}\"", window);
        Assert.Contains("IsEnabled=\"{Binding CanPrimaryAction, Mode=OneWay}\"", window);
        Assert.Contains("AutomationProperties.AutomationId=\"WeaponBuildDeployButton\"", window);
        Assert.Contains("IsEnabled=\"{Binding CanDeploy, Mode=OneWay}\"", window);
        Assert.Contains("await WeaponViewModel.RunPrimaryActionAsync();", codeBehind);
        Assert.Contains("ItemBuildActions.Resolve(", viewModel);
        Assert.Contains("public async Task RunPrimaryActionAsync()", viewModel);
        Assert.Contains("public string PrimaryActionLabel => BuildState.PrimaryActionLabel;", viewModel);
        Assert.Contains("RaiseBuildState();", viewModel);
        // Paks folder is only the deploy target and must not discard a finished package.
        var paksSetter = viewModel[viewModel.IndexOf("public string PaksFolderPath", StringComparison.Ordinal)..viewModel.IndexOf("public string EditPropertyName", StringComparison.Ordinal)];
        Assert.DoesNotContain("InvalidateBuildResult", paksSetter);
        Assert.Contains("RaiseBuildState();", paksSetter);
    }

    [Fact]
    public void Viewport_MatchesBlackTheme_AndKeepsRarityColourOnTheGameCardOnly()
    {
        var css = File.ReadAllText(Path.Combine(AppPath, "Viewport", "styles.css"));
        var js = File.ReadAllText(Path.Combine(AppPath, "Viewport", "viewport.js"));

        Assert.Contains("--bg: #050506;", css);
        Assert.Contains("--ink: #f5f5f7;", css);
        Assert.Contains("--accent: #f5f5f7;", css);
        Assert.DoesNotContain("--cyan", css, StringComparison.Ordinal);
        Assert.DoesNotContain("color-mix(in srgb, var(--rarity-accent", css, StringComparison.Ordinal);
        Assert.True(
            Regex.Matches(css, "var\\(--rarity-accent").Count <= 3,
            "Rarity colour should only appear on the item card accent and rarity label.");
        Assert.Contains("prefers-reduced-motion", css);
        Assert.Contains("0x050506", js);
        Assert.Contains("0xf5f5f7", js);
        Assert.Contains("renderItemCard", js);
        Assert.Contains("--rarity-accent", js);
    }

    [Fact]
    public void Workflows_ExposeEveryUsecase_WithGuidedNextStepAndEmptyStates()
    {
        var text = File.ReadAllText(Path.Combine(AppPath, "MainWindow.xaml"));
        var document = XDocument.Load(Path.Combine(AppPath, "MainWindow.xaml"));

        // All existing automation ids stay available for keyboard, automation and smoke tests.
        foreach (var automationId in new[]
                 {
                     "SearchBox", "KindFilter", "FormatFilter", "SortPicker", "SortDirectionToggle", "ViewToggle",
                     "AssetToggle", "AssetOpenButton", "AssetSaveAsButton", "AssetExportJsonButton", "AssetImportJsonButton",
                     "AssetEngineCombo", "AssetExportCombo", "AssetTabTree", "AssetTabJson", "AssetTabHeader",
                     "AssetTreeList", "AssetSearchBox", "AssetAddPropertyButton", "AssetAddRowButton", "AssetValueBox",
                     "AssetNumberValueBox", "AssetApplyValueButton", "AssetDuplicateButton", "AssetDeleteButton",
                     "AssetExpandAllButton", "AssetCollapseAllButton",
                     "ImportButton", "ImportFolderButton", "LibraryToggle", "WeaponsToggle",
                     "OpenProjectButton", "CloseProjectButton", "AddProjectFolderButton", "RemoveProjectFolderButton",
                     "ShowAllButton", "ShowProjectButton", "ShowFavoritesButton", "ShowRecentButton",
                     "FolderTree", "ProjectNameText", "ProjectPathText", "AssetGrid", "AssetList",
                     "PreviewButton", "ExportButton", "OpenItemStudioButton", "FavoriteButton", "RevealButton", "RemoveButton",
                     "AssignProjectButton", "BackToLibraryButton", "CancelImportButton",
                     "WireframeToggle", "BoundsToggle", "GridToggle", "RotateToggle",
                     "WeaponsScanFolderButton", "WeaponsScanFileButton", "WeaponsCancelScanButton",
                     "WeaponSearchBox", "ItemFocusFilter", "ItemKindFilter", "WeaponRarityFilter", "WeaponAmmoFilter",
                     "WeaponOnlyWithStats", "ItemOnlySupported", "WeaponList", "WeaponSelectedTitle", "WeaponStatusText",
                     "ItemToolsDetectButton", "ItemOpenUAssetGuiButton", "ItemLaunchFModelButton", "ItemToolsList",
                     "ItemExportJsonButton", "ItemImportJsonButton", "ItemExportModelButton",
                     "ItemWireframeToggle", "ItemGridToggle", "ItemResetViewButton",
                     "WeaponPropertySearchBox", "WeaponPropertyFilter", "WeaponPropertyList",
                     "WeaponModeCombo", "WeaponEditedWidPathBox", "WeaponChooseEditedWidButton", "WeaponImportEditedJsonButton",
                     "ItemModeOpenUAssetGuiButton", "WeaponEditedTablePathBox", "WeaponChooseEditedTableButton",
                     "WeaponEditValueBox", "WeaponAddChangeButton", "WeaponReplacementCombo", "WeaponChooseCustomButton",
                     "WeaponCustomPathBox", "WeaponDiffList", "WeaponModNameBox", "WeaponWorkspaceBox", "WeaponContainerCombo",
                     "WeaponBuildFolderBox", "WeaponPaksFolderBox", "WeaponBuildButton", "WeaponBuildDeployButton", "WeaponDeployButton"
                 })
        {
            Assert.Contains($"AutomationProperties.AutomationId=\"{automationId}\"", text);
        }

        // Guided next step, empty states and compare/result visibility must be bound.
        foreach (var binding in new[]
                 {
                     "NextStepTitle", "NextStepText", "InventoryListVisibility", "InventoryEmptyVisibility",
                     "InventoryEmptyTitle", "InventoryEmptyText", "NoSelectionVisibility",
                     "PropertiesListVisibility", "PropertiesEmptyVisibility", "PropertiesEmptyText",
                     "DiffEntriesVisibility", "NoDiffVisibility", "HasResultVisibility",
                     "UAssetGuiModeVisibility", "EditModeVisibility", "ExistingModeVisibility", "CustomModeVisibility",
                     "CanBuild", "CanDeploy", "ScanProgressVisibility", "BrowserVisibility", "PreviewVisibility"
                 })
        {
            Assert.Contains($"Binding {binding}", text);
        }

        foreach (var emptyText in new[]
                 {
                     "Nothing here yet",
                     "No item selected",
                     "No properties to show",
                     "No changes to compare yet."
                 })
        {
            Assert.Contains(emptyText, text);
        }

        // Try the workflow in order: choose approach, act, compare, build/deploy.
        var modeIndex = text.IndexOf("ModeIndex, Mode=TwoWay", StringComparison.Ordinal);
        var compare = text.IndexOf("COMPARE · OLD → NEW", StringComparison.Ordinal);
        var build = text.IndexOf("BUILD &amp; DEPLOY", StringComparison.Ordinal);
        var lastBuild = text.IndexOf("LAST BUILD", StringComparison.Ordinal);
        Assert.True(modeIndex > 0 && modeIndex < compare && compare < build && build < lastBuild);

        // Three-column workspaces: left navigation/source, centre content, right details/actions.
        Assert.Equal(3, document.Descendants(Presentation + "Grid")
            .Single(element => element.Attribute(XName.Get("Name", "http://schemas.microsoft.com/winfx/2006/xaml"))?.Value == "BrowserWorkspace")
            .Descendants(Presentation + "ColumnDefinition").Count(column => column.Parent?.Parent?.Attribute(XName.Get("Name", "http://schemas.microsoft.com/winfx/2006/xaml"))?.Value == "BrowserWorkspace"));
        Assert.Equal(3, document.Descendants(Presentation + "Grid")
            .Single(element => element.Attribute(XName.Get("Name", "http://schemas.microsoft.com/winfx/2006/xaml"))?.Value == "WeaponOverlay")
            .Descendants(Presentation + "ColumnDefinition").Count(column => column.Parent?.Parent?.Attribute(XName.Get("Name", "http://schemas.microsoft.com/winfx/2006/xaml"))?.Value == "WeaponOverlay"));
        Assert.Equal(3, document.Descendants(Presentation + "Grid")
            .Single(element => element.Attribute(XName.Get("Name", "http://schemas.microsoft.com/winfx/2006/xaml"))?.Value == "UAssetOverlay")
            .Descendants(Presentation + "ColumnDefinition").Count(column => column.Parent?.Parent?.Attribute(XName.Get("Name", "http://schemas.microsoft.com/winfx/2006/xaml"))?.Value == "UAssetOverlay"));

        // MainWindow.xaml.cs switches both workspaces and both status bars together.
        var codeBehind = File.ReadAllText(Path.Combine(AppPath, "MainWindow.xaml.cs"));
        Assert.Contains("BrowserStatusBar.Visibility = Visibility.Visible", codeBehind);
        Assert.Contains("ItemStatusBar.Visibility = Visibility.Visible", codeBehind);
        Assert.Contains("ItemStatusBar.Visibility = Visibility.Collapsed", codeBehind);
        Assert.Contains("LibraryToggle_Click", codeBehind);
    }

    [Fact]
    public void WorkflowAdvisor_CoversViewCompareEditReplaceCustomBuildAndDeployStates()
    {
        var noSelection = ItemWorkflowAdvisor.Advise(false, false, false, false, false, 0, false, false, false, false);
        Assert.Equal(ItemWorkflowAdvisor.NoSelectionTitle, noSelection.Title);

        var readOnly = ItemWorkflowAdvisor.Advise(true, false, false, false, false, 0, false, false, false, false);
        Assert.Equal(ItemWorkflowAdvisor.ReadOnlyTitle, readOnly.Title);
        Assert.Contains("read-only", readOnly.Text, StringComparison.OrdinalIgnoreCase);

        var modeAEmpty = ItemWorkflowAdvisor.Advise(true, true, false, false, false, 0, false, false, false, false);
        Assert.Equal("Choose edited files", modeAEmpty.Title);
        Assert.Contains("UAssetGUI", modeAEmpty.Text);

        var modeAReady = ItemWorkflowAdvisor.Advise(true, true, false, false, false, 0, true, false, false, false);
        Assert.Equal(ItemWorkflowAdvisor.ReviewTitle, modeAReady.Title);

        var modeBEmpty = ItemWorkflowAdvisor.Advise(true, true, false, false, false, 1, false, false, false, false);
        Assert.Equal("Edit a property", modeBEmpty.Title);
        Assert.Contains("prefilled", modeBEmpty.Text);

        var modeBReady = ItemWorkflowAdvisor.Advise(true, true, false, false, false, 1, false, true, false, false);
        Assert.Equal(ItemWorkflowAdvisor.ReviewTitle, modeBReady.Title);

        var modeCEmpty = ItemWorkflowAdvisor.Advise(true, true, false, false, false, 2, false, false, false, false);
        Assert.Equal("Choose a replacement", modeCEmpty.Title);
        var modeCReady = ItemWorkflowAdvisor.Advise(true, true, false, false, false, 2, false, false, true, false);
        Assert.Equal(ItemWorkflowAdvisor.ReviewTitle, modeCReady.Title);

        var modeDEmpty = ItemWorkflowAdvisor.Advise(true, true, false, false, false, 3, false, false, false, false);
        Assert.Equal("Choose your asset", modeDEmpty.Title);
        var modeDReady = ItemWorkflowAdvisor.Advise(true, true, false, false, false, 3, false, false, false, true);
        Assert.Equal(ItemWorkflowAdvisor.ReviewTitle, modeDReady.Title);

        var builtWithoutPaks = ItemWorkflowAdvisor.Advise(true, true, false, true, false, 1, false, false, false, false);
        Assert.Equal(ItemWorkflowAdvisor.PackageReadyTitle, builtWithoutPaks.Title);
        Assert.Contains("Paks folder", builtWithoutPaks.Text);

        var builtWithPaks = ItemWorkflowAdvisor.Advise(true, true, false, true, true, 1, false, false, false, false);
        Assert.Equal(ItemWorkflowAdvisor.PackageReadyTitle, builtWithPaks.Title);
        Assert.Contains("Deploy", builtWithPaks.Text);

        var deployed = ItemWorkflowAdvisor.Advise(true, true, true, true, true, 1, false, false, false, false);
        Assert.Equal(ItemWorkflowAdvisor.DeployedTitle, deployed.Title);
        Assert.Contains("test build", deployed.Text);
    }

    [Fact]
    public void ItemViewModel_WiresGuidedWorkflowPrefillAndBuildInvalidation()
    {
        var source = File.ReadAllText(Path.Combine(AppPath, "ViewModels", "WeaponModdingViewModel.cs"));
        Assert.Contains("ItemWorkflowAdvisor.Advise(", source);
        Assert.Contains("RefreshNextStep();", source);
        Assert.Contains("RefreshEmptyStates();", source);
        Assert.Contains("RefreshPropertyEmptyState();", source);
        Assert.Contains("RefreshDiffEmptyState();", source);
        Assert.Contains("NoSelectionVisibility", source);
        Assert.Contains("private void InvalidateBuildResult()", source);
        Assert.Contains("ApplyResult(null);", source);
        Assert.Contains("Previous build result cleared because an input changed", source);
        Assert.True(Regex.Matches(source, @"InvalidateBuildResult\(\);").Count >= 10,
            "Build results must be invalidated when the item, mode, container or edit inputs change.");
        Assert.Contains("_selectedProperty.Property.Kind == WeaponPropertyKind.Enum", source);
        Assert.Contains("ModeIndex = 1;", source);
        Assert.Contains("No property selected", source);
    }

    [Fact]
    public void Diff_DetailLine_ShortensLongHashesButKeepsNormalRawValues()
    {
        var hashChange = new WeaponChange(
            WeaponRoles.Weapon, "AssetFile", "Asset file",
            new string('a', 64), new string('b', 64),
            "target.uasset", "source.uasset");
        Assert.Equal("Asset file (AssetFile): target.uasset → source.uasset", hashChange.DisplayLine);
        Assert.Equal("raw aaaaaaaaaaaa… → bbbbbbbbbbbb…", hashChange.DetailLine);
        Assert.Equal(new string('a', 64), hashChange.OldRaw);
        Assert.Equal(new string('b', 64), hashChange.NewRaw);

        var valueChange = new WeaponChange(
            WeaponRoles.Stats, "DmgMid", "Damage (mid range)", "25.07", "99.5", "25.07 damage", "99.5 damage");
        Assert.Equal("raw 25.07 → 99.5", valueChange.DetailLine);
    }

    [Fact]
    public void NumberSystem_IsCentralInThemeControlsXamlDialogsAndViewport()
    {
        var appText = File.ReadAllText(Path.Combine(AppPath, "App.xaml"));
        var app = XDocument.Load(Path.Combine(AppPath, "App.xaml"));
        var keyed = app.Descendants()
            .Where(element => element.Attribute(Xaml + "Key") is not null)
            .GroupBy(element => element.Attribute(Xaml + "Key")!.Value)
            .ToDictionary(group => group.Key, group => group.First());
        Assert.Equal("#8AC7E8", keyed["NumberAccentColor"].Value);
        Assert.Equal("#0D161C", keyed["NumberAccentSoftColor"].Value);
        Assert.Equal("#3A6B85", keyed["NumberAccentLineColor"].Value);
        Assert.Equal("#F2C879", keyed["NumberChangedColor"].Value);
        Assert.Equal("#E58A8A", keyed["NumberChangedOldColor"].Value);
        Assert.Equal("#8E8E94", keyed["NumberReadOnlyColor"].Value);

        var numberStyle = app.Descendants(Presentation + "Style")
            .Single(element => element.Attribute(Xaml + "Key")?.Value == "NumberFieldStyle");
        Assert.Equal("{StaticResource InputTextBoxStyle}", numberStyle.Attribute("BasedOn")?.Value);
        var setters = numberStyle.Elements(Presentation + "Setter")
            .ToDictionary(element => element.Attribute("Property")!.Value, element => element.Attribute("Value")?.Value);
        Assert.Equal("{StaticResource NumberAccentSoftBrush}", setters["Background"]);
        Assert.Equal("{StaticResource NumberAccentLineBrush}", setters["BorderBrush"]);
        Assert.Equal("{StaticResource NumberAccentBrush}", setters["Foreground"]);
        Assert.Equal("Right", setters["TextAlignment"]);
        Assert.Equal("{StaticResource MonoFontFamily}", setters["FontFamily"]);

        var window = File.ReadAllText(Path.Combine(AppPath, "MainWindow.xaml"));
        Assert.Contains("xmlns:ui=\"using:OnyxStudio.App.Controls\"", window);
        Assert.True(Regex.Matches(window, "<ui:NumberText ").Count >= 10, "Numbers must be rendered through the shared NumberText control on every surface.");
        Assert.Contains("Tone=\"{x:Bind ValueTone}\"", window);
        Assert.Contains("Text=\"{x:Bind RawLine}\" Tone=\"ReadOnly\"", window);
        Assert.Contains("Tone=\"Diff\"", window);
        Assert.Contains("Tone=\"Json\"", window);
        Assert.Contains("Style=\"{StaticResource NumberFieldStyle}\"", window);
        Assert.Contains("x:Name=\"EditNumberValueBox\"", window);
        Assert.Contains("x:Name=\"AssetNumberValueBox\"", window);
        Assert.Contains("x:Name=\"UAssetOverlay\"", window);
        Assert.Contains("x:Name=\"UAssetStatusBar\"", window);
        Assert.Contains("x:Name=\"AssetToggle\"", window);

        var codeBehind = File.ReadAllText(Path.Combine(AppPath, "MainWindow.xaml.cs"));
        foreach (var handler in new[]
                 {
                     "AssetToggle_Click", "ShowAssetWorkspaceAsync", "AssetOpen_Click", "AssetReopen_Click", "AssetSearchBox_TextChanged",
                     "AssetTabTree_Click", "AssetTabJson_Click", "AssetTabHeader_Click", "AssetTabNames_Click", "AssetTabImports_Click", "AssetTabExports_Click",
                     "AssetRowToggle_Click", "AssetRowAdd_Click", "AssetExpandAll_Click", "AssetCollapseAll_Click", "AssetRefresh_Click",
                     "AssetAddProperty_Click", "AssetAddRow_Click", "AssetApplyValue_Click", "AssetAddChild_Click", "AssetDuplicate_Click", "AssetDelete_Click",
                     "AssetSaveAs_Click", "AssetExportJson_Click", "AssetImportJson_Click", "AssetCopyJson_Click", "AssetOpenInUAssetGui_Click",
                     "ShowAssetAddPropertyDialogAsync", "ShowAssetAddFieldDialogAsync", "ShowAssetAddElementDialogAsync",
                     "ShowAssetAddMapEntryDialogAsync", "ShowAssetAddRowDialogAsync", "AssetDialogNumberBox", "AssetDialogPreview"
                 })
        {
            Assert.Contains(handler + "(", codeBehind);
        }

        Assert.Contains("WeaponViewModel.EditValueIsNumeric ? EditNumberValueBox.Text : EditValueBox.Text", codeBehind);
        var workbenchVm = File.ReadAllText(Path.Combine(AppPath, "ViewModels", "UAssetWorkbenchViewModel.cs"));
        Assert.Contains("Raise(nameof(CanAddRow));", workbenchVm);
        Assert.Contains("Raise(nameof(AddRowVisibility));", workbenchVm);
        Assert.Contains("UAssetWorkbench.IsNumericKind(", codeBehind);
        Assert.Contains("BuildAssetKindDialogBody(", codeBehind);

        var palette = File.ReadAllText(Path.Combine(AppPath, "Theme", "StudioPalette.cs"));
        Assert.Contains("NumberAccent = Color.FromArgb(255, 0x8A, 0xC7, 0xE8)", palette);
        Assert.Contains("NumberChanged = Color.FromArgb(255, 0xF2, 0xC8, 0x79)", palette);
        Assert.Contains("NumberChangedOld = Color.FromArgb(255, 0xE5, 0x8A, 0x8A)", palette);
        Assert.Contains("NumberReadOnly = Color.FromArgb(255, 0x8E, 0x8E, 0x94)", palette);
        Assert.Contains("NumberAccentBrush", appText);
        Assert.Contains("NumberFieldStyle", appText);

        var numberText = File.ReadAllText(Path.Combine(AppPath, "Controls", "NumberText.cs"));
        Assert.Contains("NumberHighlighter.Split", numberText);
        Assert.Contains("NumberDiff.Split", numberText);
        Assert.Contains("NumberAccentBrush()", numberText);
        Assert.Contains("NumberChangedBrush()", numberText);
        Assert.Contains("NumberChangedOldBrush()", numberText);
        Assert.Contains("NumberReadOnlyBrush()", numberText);

        var css = File.ReadAllText(Path.Combine(AppPath, "Viewport", "styles.css"));
        var js = File.ReadAllText(Path.Combine(AppPath, "Viewport", "viewport.js"));
        Assert.Contains("--number-accent: #8ac7e8;", css);
        Assert.Contains("--number-changed: #f2c879;", css);
        Assert.Contains("--number-changed-old: #e58a8a;", css);
        Assert.Contains(".num {", css);
        Assert.Contains("color: var(--number-accent);", css);
        var statBlock = css[css.IndexOf(".item-stat-value {", StringComparison.Ordinal)..css.IndexOf(".item-stat-value.long", StringComparison.Ordinal)];
        Assert.Contains("text-align: right;", statBlock);
        Assert.Contains("const numberPattern = /(?<![\\p{L}\\p{N}_.])", js);
        Assert.Contains("span.className = 'num';", js);
        Assert.Contains("appendNumberText(itemSubtitleElement", js);
        Assert.Contains("appendNumberText(itemDescriptionElement", js);
        Assert.Contains("appendNumberText(value, valueText);", js);
        Assert.Contains("value.classList.add('long')", js);
    }

    [Fact]
    public void Viewport_ControlsStayClearOfItemCard_AndLongStatValuesStayOnOneLine()
    {
        var window = File.ReadAllText(Path.Combine(AppPath, "MainWindow.xaml"));
        Assert.Matches(new Regex("HorizontalAlignment=\"Left\" VerticalAlignment=\"Top\" Margin=\"12\"\\s+Style=\"\\{StaticResource ViewportControlBarStyle\\}\""), window);

        var css = File.ReadAllText(Path.Combine(AppPath, "Viewport", "styles.css"));
        var js = File.ReadAllText(Path.Combine(AppPath, "Viewport", "viewport.js"));
        Assert.Contains(".item-stat-value.long", css);
        Assert.Contains("value.classList.add('long')", js);
    }

    private static void AssertStyleUsesTemplate(XDocument document, string styleKey, string templateKey)
    {
        var style = document.Descendants(Presentation + "Style")
            .Single(element => element.Attribute(Xaml + "Key")?.Value == styleKey);
        var template = style.Elements(Presentation + "Setter")
            .Single(element => element.Attribute("Property")?.Value == "Template")
            .Attribute("Value")?.Value;
        Assert.Equal($"{{StaticResource {templateKey}}}", template);
    }

    private static void AssertStyleSetter(XDocument document, string styleKey, string property, string value)
    {
        var style = document.Descendants(Presentation + "Style")
            .Single(element => element.Attribute(Xaml + "Key")?.Value == styleKey);
        var setter = style.Elements(Presentation + "Setter")
            .SingleOrDefault(element => element.Attribute("Property")?.Value == property);
        Assert.NotNull(setter);
        Assert.Equal(value, setter!.Attribute("Value")?.Value);
    }

    private static double ContrastRatio((int R, int G, int B) a, (int R, int G, int B) b)
    {
        var la = RelativeLuminance(a);
        var lb = RelativeLuminance(b);
        return (Math.Max(la, lb) + 0.05) / (Math.Min(la, lb) + 0.05);
    }

    private static double RelativeLuminance((int R, int G, int B) colour)
    {
        static double Channel(int value)
        {
            var s = value / 255.0;
            return s <= 0.04045 ? s / 12.92 : Math.Pow((s + 0.055) / 1.055, 2.4);
        }

        return 0.2126 * Channel(colour.R) + 0.7152 * Channel(colour.G) + 0.0722 * Channel(colour.B);
    }

    private static (int R, int G, int B) ParseHex(string hex)
    {
        var value = hex.TrimStart('#');
        if (value.Length == 8)
        {
            value = value[2..];
        }
        else if (value.Length == 4)
        {
            value = string.Concat(value[1], value[1], value[2], value[2], value[3], value[3]);
        }
        else if (value.Length == 3)
        {
            value = string.Concat(value[0], value[0], value[1], value[1], value[2], value[2]);
        }

        Assert.Equal(6, value.Length);
        return (
            int.Parse(value[..2], NumberStyles.HexNumber, CultureInfo.InvariantCulture),
            int.Parse(value.Substring(2, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture),
            int.Parse(value.Substring(4, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture));
    }

    [Fact]
    public void UiSettings_DataTableCreationAndDescriptions_AreWiredInTheAppAndCli()
    {
        var window = File.ReadAllText(Path.Combine(AppPath, "MainWindow.xaml"));
        var codeBehind = File.ReadAllText(Path.Combine(AppPath, "MainWindow.xaml.cs"));
        var settingsVm = File.ReadAllText(Path.Combine(AppPath, "ViewModels", "UiSettingsViewModel.cs"));
        var appearance = File.ReadAllText(Path.Combine(AppPath, "Theme", "UiAppearance.cs"));
        var numberText = File.ReadAllText(Path.Combine(AppPath, "Controls", "NumberText.cs"));
        var viewportJs = File.ReadAllText(Path.Combine(AppPath, "Viewport", "viewport.js"));
        var workbenchVm = File.ReadAllText(Path.Combine(AppPath, "ViewModels", "UAssetWorkbenchViewModel.cs"));
        var itemVm = File.ReadAllText(Path.Combine(AppPath, "ViewModels", "WeaponModdingViewModel.cs"));
        var cli = File.ReadAllText(Path.Combine(TestPaths.Root, "src", "OnyxStudio.Cli", "AssetCommands.cs"));

        // UI settings workspace: every option exists as a bound control and is saved/loaded through UiSettings.
        foreach (var key in new[]
                 {
                     "SettingsThemeCombo", "SettingsAccentCombo", "SettingsFontSizeCombo", "SettingsDensityCombo",
                     "SettingsNumberHighlightCheck", "SettingsNumberColorCombo", "SettingsViewportGridCheck",
                     "SettingsLightingCombo", "SettingsViewportAutoRotateCheck", "SettingsSidebarWidthSlider",
                     "SettingsDefaultWorkspaceCombo", "SettingsRememberWorkspaceCheck", "SettingsSaveButton",
                     "SettingsResetButton", "SettingsStatusText",
                 })
        {
            Assert.Contains(key, window);
        }

        Assert.Contains("SelectedItem=\"{Binding AccentColor, Mode=TwoWay}\"", window);
        Assert.Contains("Value=\"{Binding SidebarWidth, Mode=TwoWay}\"", window);
        Assert.Contains("IsChecked=\"{Binding ViewportAutoRotate, Mode=TwoWay}\"", window);
        Assert.Contains("DataContext=\"{x:Bind SettingsViewModel, Mode=OneWay}\"", window);
        Assert.Contains("Click=\"SettingsToggle_Click\"", window);
        Assert.DoesNotContain("BlenderPath", settingsVm);
        Assert.DoesNotContain("MappingsPath", settingsVm);
        Assert.DoesNotContain("ExportRoot", settingsVm);
        Assert.Contains("_settings.Save();", settingsVm);
        Assert.Contains("AppSettings.ResolvePath(null)", settingsVm);
        Assert.Contains("UiAppearance.Apply(RootGrid, _settings.Ui)", codeBehind);
        Assert.Contains("ApplyAccent(settings.AccentColor)", appearance);
        Assert.Contains("NumberText.ApplyDisplayOptions(settings.NumberHighlight, settings.FontScale", appearance);
        Assert.Contains("ApplyNumberBrushes", appearance);
        Assert.Contains("NumberAccentSoftBrush", appearance);
        Assert.Contains("NumberAccentLineBrush", appearance);
        Assert.Contains("ApplyDisplayOptions", numberText);
        Assert.Contains("setLightingProfile", viewportJs);
        Assert.Contains("setNumberOptions", viewportJs);
        Assert.Contains("setNumberOptions", File.ReadAllText(Path.Combine(AppPath, "Services", "ViewportHost.cs")));

        // Startup workspace + viewport options + sidebar width are applied from settings.
        Assert.Contains("_settings.Ui.RememberLastWorkspace", codeBehind);
        Assert.Contains("_settings.Ui.LastWorkspace", codeBehind);
        Assert.Contains("_settings.Ui.DefaultWorkspace", codeBehind);
        Assert.Contains("OpenWorkspaceAsync(startupWorkspace)", codeBehind);
        Assert.Contains("ApplySidebarWidth()", codeBehind);
        Assert.Contains("BrowserSidebarColumn.Width = new GridLength(_settings.Ui.SidebarWidth)", codeBehind);
        Assert.Contains("ApplyViewportOptionsAsync()", codeBehind);
        Assert.Contains("SetLightingProfileAsync(ui.ViewportLighting)", codeBehind);
        Assert.Contains("SetAutoRotateAsync(ui.ViewportAutoRotate)", codeBehind);
        Assert.Contains("_viewport.SetGridAsync(ui.ViewportGrid)", codeBehind);
        Assert.Contains("_itemViewport.SetGridAsync(ui.ViewportGrid)", codeBehind);
        Assert.Contains("_viewport.SetNumberOptionsAsync(ui.NumberHighlight, UiAppearance.NumberColorHex(ui.NumberColor))", codeBehind);
        Assert.Contains("_itemViewport.SetNumberOptionsAsync(ui.NumberHighlight, UiAppearance.NumberColorHex(ui.NumberColor))", codeBehind);
        Assert.Contains("UiAppearance.ApplyNumberBrushes()", codeBehind);
        Assert.Contains("UiAppearance.Apply(RootGrid, _settings.Ui)", codeBehind);
        Assert.Contains("Raise(nameof(ViewportHint))", settingsVm);
        Assert.Contains("forceNewHandle: createNew", codeBehind);
        Assert.Contains("_settings.Ui = previous;", settingsVm);
        Assert.Contains("_settings.Ui.LastWorkspace = workspace;", codeBehind);
        Assert.Contains("NumberDiffSide.None", numberText);
        Assert.Contains("emphasize: NumberText.HighlightNumbersEnabled", numberText);

        // DataTable creation/link workflow in the workbench and its dialogs.
        foreach (var key in new[]
                 {
                     "AssetNewTableButton", "AssetAddColumnButton", "AssetLinkTableButton", "TableHelpText",
                     "AssetNewTable_Click", "AssetAddColumn_Click", "AssetLinkTable_Click",
                 })
        {
            Assert.Contains(key, window);
        }

        Assert.Contains("ShowAssetNewTableDialogAsync", codeBehind);
        Assert.Contains("ShowAssetAddColumnDialogAsync", codeBehind);
        Assert.Contains("ShowAssetLinkTableDialogAsync", codeBehind);
        Assert.Contains("UAssetWorkbench.CreateDataTable(", workbenchVm);
        Assert.Contains("_workbench.AddTableColumn(", workbenchVm);
        Assert.Contains("_workbench.LinkDataTableRow(", workbenchVm);
        Assert.Contains("GetDataTableShape", workbenchVm);
        Assert.Contains("UAssetValueKinds.Row", workbenchVm);
        Assert.Contains("string.Equals(_selectedExport?.Kind, \"NormalExport\"", workbenchVm);
        Assert.Contains("GetTableRowHandleNames()", workbenchVm);
        Assert.Contains("StudioDescriptions.ConceptDescription(\"datatable\")", workbenchVm);
        Assert.Contains("StudioDescriptions.PropertyDescription(SelectedRow.Name)", workbenchVm);
        Assert.Contains("StudioDescriptions.TypeDescription(", codeBehind);
        Assert.Contains("StudioDescriptions.ConceptDescription(\"itemlink\")", codeBehind);
        Assert.Contains("_selectedProperty.Property.Description", itemVm);
        Assert.Contains("_selectedWeapon is null", itemVm);
        Assert.Contains("StudioDescriptions.PropertyDescription(\"DmgPB\")", itemVm);
        Assert.Contains("StudioDescriptions.PropertyDescription(RawName)", File.ReadAllText(Path.Combine(TestPaths.Root, "src", "OnyxStudio.Weapons", "Models", "WeaponModels.cs")));
        Assert.Contains("SelectedHelpText", itemVm);
        Assert.Contains("ToolTipService.ToolTip=\"{x:Bind TooltipText}\"", window);

        // CLI keeps parity with the app workflow.
        Assert.Contains("\"create-table\" => CreateTable(rest)", cli);
        Assert.Contains("\"add-column\" => AddColumn(rest)", cli);
        Assert.Contains("\"link-table\" => LinkTable(rest)", cli);
        Assert.Contains("UAssetWorkbench.CreateDataTable(", cli);
        Assert.Contains("workbench.LinkDataTableRow(", cli);
        Assert.Contains("parsed.Flags.Contains(\"new-handle\")", cli);
        Assert.Contains("workbench.AddTableColumn(", cli);
        Assert.Contains("StudioDescriptions.TypeDescription(kind)", cli);
    }

    [Fact]
    public void Round6_PathsCookingDataTablesAndSettingsAnswers_AreWiredInTheAppAndCli()
    {
        var window = File.ReadAllText(Path.Combine(AppPath, "MainWindow.xaml"));
        var codeBehind = File.ReadAllText(Path.Combine(AppPath, "MainWindow.xaml.cs"));
        var settingsVm = File.ReadAllText(Path.Combine(AppPath, "ViewModels", "UiSettingsViewModel.cs"));
        var pathVm = File.ReadAllText(Path.Combine(AppPath, "ViewModels", "PathSettingsViewModel.cs"));
        var appearance = File.ReadAllText(Path.Combine(AppPath, "Theme", "UiAppearance.cs"));
        var itemVm = File.ReadAllText(Path.Combine(AppPath, "ViewModels", "WeaponModdingViewModel.cs"));
        var workbenchVm = File.ReadAllText(Path.Combine(AppPath, "ViewModels", "UAssetWorkbenchViewModel.cs"));
        var cookService = File.ReadAllText(Path.Combine(TestPaths.Root, "src", "OnyxStudio.Weapons", "Services", "UnrealCookService.cs"));
        var tableService = File.ReadAllText(Path.Combine(TestPaths.Root, "src", "OnyxStudio.Weapons", "Services", "ItemDataTableService.cs"));
        var schemas = File.ReadAllText(Path.Combine(TestPaths.Root, "src", "OnyxStudio.Weapons", "Services", "DataTableSchemas.cs"));
        var cli = File.ReadAllText(Path.Combine(TestPaths.Root, "src", "OnyxStudio.Cli", "ItemCommands.cs"));
        var assetCli = File.ReadAllText(Path.Combine(TestPaths.Root, "src", "OnyxStudio.Cli", "AssetCommands.cs"));
        var weaponCli = File.ReadAllText(Path.Combine(TestPaths.Root, "src", "OnyxStudio.Cli", "WeaponCommands.cs"));

        // Settings overlay: paths & tools card, pickers, detection, save/reset and close confirmation.
        foreach (var key in new[]
                 {
                     "PATHS &amp; TOOLS", "SettingsPathFields", "PathBrowse_Click", "PathsDetect_Click", "PathsClear_Click",
                     "SettingsDetectToolsButton", "SettingsClearPathsButton", "SettingsCloseButton",
                     "DataContext=\"{x:Bind PathsViewModel, Mode=OneWay}\"", "DETECT TOOLS", "CLEAR ALL",
                 })
        {
            Assert.Contains(key, window);
        }

        Assert.Contains("PathsViewModel = new PathSettingsViewModel(_settings)", codeBehind);
        Assert.Contains("ConfirmDiscardSettingsAsync", codeBehind);
        Assert.Contains("TryCloseSettingsAsync", codeBehind);
        Assert.Contains("SettingsViewModel.HasUnsavedChanges", codeBehind);
        Assert.Contains("PathsViewModel.HasUnsavedChanges", codeBehind);
        Assert.Contains("DISCARD CHANGES", codeBehind);
        Assert.Contains("KEEP EDITING", codeBehind);
        Assert.Contains("SettingsViewModel.Save()", codeBehind);
        Assert.Contains("PathsViewModel.Save()", codeBehind);
        Assert.Contains("WeaponViewModel.ApplySettings()", codeBehind);
        Assert.Contains("PathsViewModel.ReloadFromSettings()", codeBehind);
        Assert.Contains("PathsViewModel.DetectTools()", codeBehind);
        Assert.Contains("PathsViewModel.ResetDefaults()", codeBehind);
        Assert.Contains("FileOpenPicker", codeBehind);
        Assert.Contains("PickFolderAsync()", codeBehind);

        foreach (var key in new[]
                 {
                     "UnrealEditorPath", "UnrealProjectPath", "GameBuildPath", "PaksFolder", "ExportRoot", "CookStagingRoot",
                     "WorkspaceRoot", "UAssetGuiPath", "FModelPath", "BlenderPath", "RetocPath", "RepakPath", "MappingsPath",
                     "File found", "Folder not found", "Not saved: path not found", "HasUnsavedChanges", "DetectTools",
                 })
        {
            Assert.Contains(key, pathVm);
        }

        Assert.Contains("HasUnsavedChanges => !_draft.ContentEquals(_settings.Ui)", settingsVm);
        Assert.Contains("Diff colours stay semantic", settingsVm);
        Assert.Contains("fixed widths/heights scale", settingsVm);

        // Fixed widths/heights and absolute grid tracks follow the larger of type and density scale.
        Assert.Contains("SizeScale => Math.Max(FontScale, DensityScale)", appearance);
        Assert.Contains("ScaleFixedSize", appearance);
        Assert.Contains("ApplyFixedSize", appearance);
        Assert.Contains("BaseColumnWidths", appearance);
        Assert.Contains("BaseRowHeights", appearance);
        Assert.Contains("ExcludeColumn", appearance);
        Assert.Contains("UiAppearance.ExcludeColumn(BrowserSidebarColumn)", codeBehind);

        // Viewport toggles write back to the global settings and both viewports.
        Assert.Contains("SetViewportOptionAsync", codeBehind);
        Assert.Contains("_settings.Ui.ViewportGrid = value", codeBehind);
        Assert.Contains("_settings.Ui.ViewportAutoRotate = value", codeBehind);
        Assert.Contains("SyncViewportToggles();", codeBehind);
        Assert.Contains("SettingsViewModel.ReloadFrom(_settings.Ui)", codeBehind);
        Assert.Contains("if (!_uiSettingsApplied || _applyingUiSettings)", codeBehind);
        Assert.Contains("ConfirmLeaveSettingsAsync", codeBehind);
        Assert.Contains("UAssetViewModel.MappingsPath = newMappings", codeBehind);

        // LastWorkspace is always persisted; RememberLastWorkspace only controls startup use.
        var recordStart = codeBehind.IndexOf("private void RecordWorkspace", StringComparison.Ordinal);
        Assert.True(recordStart >= 0);
        var recordEnd = codeBehind.IndexOf("private ", recordStart + 20, StringComparison.Ordinal);
        var recordWorkspace = recordEnd > recordStart ? codeBehind[recordStart..recordEnd] : codeBehind[recordStart..];
        Assert.Contains("_settings.Ui.LastWorkspace = workspace;", recordWorkspace);
        Assert.Contains("_settings.Save();", recordWorkspace);
        Assert.DoesNotContain("RememberLastWorkspace", recordWorkspace);

        // Item Studio: real descriptions, DataTable creation/link and Unreal cooking.
        foreach (var key in new[]
                 {
                     "WeaponSelectedDescription", "WeaponNewDataTableButton", "WeaponLinkDataTableButton",
                     "WeaponCookButton", "WeaponCookDeployButton", "COOK ASSETS (UNREAL ENGINE)",
                     "WeaponsNewDataTable_Click", "WeaponsLinkDataTable_Click", "WeaponsCook_Click", "WeaponsCookDeploy_Click",
                     "New tables are plain .uasset/.uexp files", "no cooking or pak is needed",
                 })
        {
            Assert.Contains(key, window);
        }

        Assert.Contains("ShowItemNewDataTableDialogAsync", codeBehind);
        Assert.Contains("ShowItemLinkTableDialogAsync", codeBehind);
        Assert.Contains("WeaponViewModel.CookAsync(deploy: false)", codeBehind);
        Assert.Contains("WeaponViewModel.CookAsync(deploy: true)", codeBehind);
        Assert.Contains("DataTableSchemas.ForRowStruct", codeBehind);
        Assert.Contains("DataTableSchemas.ForRowStruct(structBox.Text)", codeBehind);
        Assert.Contains("CookAsync(bool deploy)", itemVm);
        Assert.Contains("UnrealCookService", itemVm);
        Assert.Contains("CreateDataTableForSelectedAsync", itemVm);
        Assert.Contains("LinkSelectedToTableAsync", itemVm);
        Assert.Contains("SelectedItemDescription", itemVm);
        Assert.Contains("RegisterItemDescription", itemVm);
        Assert.Contains("BuildToolOptions", itemVm);
        Assert.Contains("RepakPath = _settings.RepakPath", itemVm);
        Assert.Contains("RetocPath = _settings.RetocPath", itemVm);
        Assert.Contains("Choose a Paks folder in Settings → PATHS & TOOLS → PAKS FOLDER", itemVm);
        Assert.Contains("PAKS FOLDER", pathVm);
        Assert.Contains("IReadOnlyList<DataTableColumnTemplate>? columns = null", workbenchVm);
        Assert.Contains("OutputDirectory: _settings.ExportRoot", File.ReadAllText(Path.Combine(AppPath, "ViewModels", "AssetBrowserViewModel.cs")));
        Assert.Contains("settings.WorkspaceRoot", weaponCli);
        Assert.Contains("settings.GameBuildPath", weaponCli);
        Assert.Contains("settings.PaksFolder", weaponCli);

        Assert.Contains("DefaultPackageFolder = \"/Game/Athena/Items\"", tableService);
        Assert.Contains("no cooking or pak is needed", tableService);
        Assert.Contains("never overwritten", tableService);
        Assert.Contains("FortRangedWeaponStats", schemas);
        Assert.Contains("FortItemRow", schemas);
        Assert.Contains("DmgPB", schemas);
        Assert.Contains("MaxStackSize", schemas);

        foreach (var key in new[]
                 {
                     "-run=Cook", "-TargetPlatform=", "-unversioned", "-iterate", "-NullRHI", "-NoWindow", "-Silent",
                     "Settings → PATHS & TOOLS", "UNREAL EDITOR", "UNREAL PROJECT", "set Paks folder in Settings → PATHS & TOOLS",
                     "unreal.cook_output_missing", "unreal.cook_output_empty", "unreal.cook_timeout", "unreal.deploy_failed",
                 })
        {
            Assert.Contains(key, cookService);
        }

        // CLI parity for descriptions, DataTables and cooking.
        foreach (var key in new[]
                 {
                     "\"descriptions\" => Descriptions(rest)", "\"create-table\" => CreateItemTable(rest)",
                     "\"link-table\" => LinkItemTable(rest)", "\"cook\" => await Cook(rest)",
                     "--dry-run", "UnrealCookService", "ItemDataTableService.CreateForItem", "ItemDataTableService.LinkItemToTable",
                 })
        {
            Assert.Contains(key, cli);
        }

        Assert.Contains("DataTableSchemas.ForRowStruct", assetCli);
        Assert.Contains("no-schema", assetCli);
    }
}
