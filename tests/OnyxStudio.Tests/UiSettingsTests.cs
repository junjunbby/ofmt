using OnyxStudio.Infrastructure.Settings;

namespace OnyxStudio.Tests;

public sealed class UiSettingsTests
{
    [Fact]
    public void Defaults_AreNeutralBlackWithNormalTypeAndDensity()
    {
        var settings = new UiSettings();

        Assert.Equal("Black", settings.Theme);
        Assert.Equal("Neutral", settings.AccentColor);
        Assert.Equal("Normal", settings.FontSize);
        Assert.Equal("Normal", settings.Density);
        Assert.True(settings.NumberHighlight);
        Assert.Equal("Ice", settings.NumberColor);
        Assert.True(settings.ViewportGrid);
        Assert.Equal("Studio", settings.ViewportLighting);
        Assert.False(settings.ViewportAutoRotate);
        Assert.Equal(264, settings.SidebarWidth);
        Assert.Equal("Library", settings.DefaultWorkspace);
        Assert.True(settings.RememberLastWorkspace);
        Assert.Equal("Library", settings.LastWorkspace);
        Assert.Equal(1.0, settings.FontScale);
        Assert.Equal(1.0, settings.DensityScale);
    }

    [Fact]
    public void SaveAndLoad_RoundTripsEveryUiOption_AndKeepsOtherSettings()
    {
        var directory = TestPaths.NewOutput("ui-settings");
        var path = Path.Combine(directory, "settings.json");
        var settings = new AppSettings
        {
            BlenderPath = @"C:\Tools\blender.exe",
            ExportRoot = @"D:\Exports",
            Ui = new UiSettings
            {
                Theme = "Black",
                AccentColor = "Gold",
                FontSize = "Large",
                Density = "Comfortable",
                NumberHighlight = false,
                NumberColor = "Rose",
                ViewportGrid = false,
                ViewportLighting = "Contrast",
                ViewportAutoRotate = true,
                SidebarWidth = 320,
                DefaultWorkspace = "UAsset",
                RememberLastWorkspace = false,
                LastWorkspace = "ItemStudio",
            },
        };

        settings.Save(path);
        var loaded = AppSettings.Load(path);

        Assert.Equal(@"C:\Tools\blender.exe", loaded.BlenderPath);
        Assert.Equal(@"D:\Exports", loaded.ExportRoot);
        Assert.Equal("Black", loaded.Ui.Theme);
        Assert.Equal("Gold", loaded.Ui.AccentColor);
        Assert.Equal("Large", loaded.Ui.FontSize);
        Assert.Equal("Comfortable", loaded.Ui.Density);
        Assert.False(loaded.Ui.NumberHighlight);
        Assert.Equal("Rose", loaded.Ui.NumberColor);
        Assert.False(loaded.Ui.ViewportGrid);
        Assert.Equal("Contrast", loaded.Ui.ViewportLighting);
        Assert.True(loaded.Ui.ViewportAutoRotate);
        Assert.Equal(320, loaded.Ui.SidebarWidth);
        Assert.Equal("UAsset", loaded.Ui.DefaultWorkspace);
        Assert.False(loaded.Ui.RememberLastWorkspace);
        Assert.Equal("ItemStudio", loaded.Ui.LastWorkspace);
        Assert.Equal(1.15, loaded.Ui.FontScale);
        Assert.Equal(1.16, loaded.Ui.DensityScale);
        Assert.Empty(Directory.EnumerateFiles(directory, "*.tmp-*"));
    }

    [Fact]
    public void Normalize_ClampsSidebarWidth_AndFallsBackForUnknownChoices()
    {
        var settings = new UiSettings
        {
            Theme = "Neon",
            AccentColor = "gold",
            FontSize = "Huge",
            Density = "tiny",
            NumberColor = "Purple",
            ViewportLighting = "Disco",
            DefaultWorkspace = "itemstudio",
            LastWorkspace = "nope",
            SidebarWidth = 9999,
        };

        settings.Normalize();

        Assert.Equal("Black", settings.Theme);
        Assert.Equal("Gold", settings.AccentColor);
        Assert.Equal("Normal", settings.FontSize);
        Assert.Equal("Normal", settings.Density);
        Assert.Equal("Ice", settings.NumberColor);
        Assert.Equal("Studio", settings.ViewportLighting);
        Assert.Equal("ItemStudio", settings.DefaultWorkspace);
        Assert.Equal("Library", settings.LastWorkspace);
        Assert.Equal(360, settings.SidebarWidth);

        settings.SidebarWidth = 10;
        settings.Normalize();
        Assert.Equal(220, settings.SidebarWidth);

        settings.SidebarWidth = 0;
        settings.Normalize();
        Assert.Equal(264, settings.SidebarWidth);
    }

    [Fact]
    public void Load_WithMissingOrBrokenFile_ReturnsDefaults()
    {
        var directory = TestPaths.NewOutput("ui-settings-broken");
        var missing = Path.Combine(directory, "missing.json");
        var defaults = AppSettings.Load(missing);
        Assert.Equal("Neutral", defaults.Ui.AccentColor);
        Assert.Equal(264, defaults.Ui.SidebarWidth);

        var broken = Path.Combine(directory, "broken.json");
        File.WriteAllText(broken, "{ not valid json");
        var loaded = AppSettings.Load(broken);
        Assert.Equal("Black", loaded.Ui.Theme);
        Assert.Equal("Normal", loaded.Ui.FontSize);
        Assert.True(loaded.Ui.NumberHighlight);
        Assert.Equal("Library", loaded.Ui.DefaultWorkspace);
    }

    [Fact]
    public void Clone_IsIndependent_AndScaleLookupsMatchChoices()
    {
        var original = new UiSettings { AccentColor = "Mint", FontSize = "Compact", Density = "Compact" };
        var copy = original.Clone();
        copy.AccentColor = "Rose";
        copy.SidebarWidth = 300;

        Assert.Equal("Mint", original.AccentColor);
        Assert.Equal(264, original.SidebarWidth);
        Assert.Equal("Rose", copy.AccentColor);
        Assert.Equal(300, copy.SidebarWidth);
        Assert.Equal(0.9, copy.FontScale);
        Assert.Equal(0.82, copy.DensityScale);
    }
}
