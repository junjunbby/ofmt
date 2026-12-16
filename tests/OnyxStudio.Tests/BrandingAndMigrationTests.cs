using OnyxStudio.Infrastructure.Settings;

namespace OnyxStudio.Tests;

public sealed class BrandingAndMigrationTests
{
    [Fact]
    public void Branding_UsesOnyxStudioNameInAppCliAndSettingsPath()
    {
        var appRoot = Path.Combine(TestPaths.Root, "src", "OnyxStudio.App");
        var window = File.ReadAllText(Path.Combine(appRoot, "MainWindow.xaml"));
        Assert.Contains("Title=\"Onyx Studio\"", window);
        Assert.Contains("Text=\"Onyx Studio\"", window);
        Assert.Contains("Text=\"O\" FontSize=\"13\" FontWeight=\"Bold\"", window);
        Assert.Contains("ONYX STUDIO", window);
        Assert.DoesNotContain("S9", window);

        var codeBehind = File.ReadAllText(Path.Combine(appRoot, "MainWindow.xaml.cs"));
        Assert.Contains("Title = \"Onyx Studio — Asset Library\"", codeBehind);
        Assert.Contains("Title = \"Onyx Studio — Item Studio\"", codeBehind);
        Assert.Contains("Title = \"Onyx Studio — UAsset Workbench\"", codeBehind);
        Assert.Contains("Title = \"Onyx Studio — Settings\"", codeBehind);
        Assert.DoesNotContain("S9", codeBehind);

        var app = File.ReadAllText(Path.Combine(appRoot, "App.xaml.cs"));
        Assert.Contains("using OnyxStudio.Infrastructure.Settings;", app);
        Assert.Contains("LegacyDataMigration.EnsureMigrated();", app);
        Assert.Contains("\"OnyxStudio\",", app);

        var manifest = File.ReadAllText(Path.Combine(appRoot, "app.manifest"));
        Assert.Contains("name=\"OnyxStudio.App\"", manifest);

        var cli = File.ReadAllText(Path.Combine(TestPaths.Root, "src", "OnyxStudio.Cli", "Program.cs"));
        Assert.Contains("OnyxStudio.Infrastructure.Settings.LegacyDataMigration.EnsureMigrated();", cli);
        Assert.Contains("Onyx Studio Phase 2 CLI", cli);
        Assert.DoesNotContain("S9", cli);

        Assert.EndsWith(Path.Combine("OnyxStudio", "settings.json"), AppSettings.SettingsPath);
        Assert.EndsWith(Path.Combine("S9Studio", "settings.json"), Path.Combine(LegacyDataMigration.LegacyRoot, "settings.json"));
    }

    [Fact]
    public void LegacyDataMigration_CopiesSettingsAndWorkspaces_WithoutOverwritingNewDataOrCaches()
    {
        var root = TestPaths.NewOutput("legacy-migration");
        var legacy = Path.Combine(root, "S9Studio");
        var current = Path.Combine(root, "OnyxStudio");
        Directory.CreateDirectory(Path.Combine(legacy, "weapon_mods", "RifleMod"));
        Directory.CreateDirectory(Path.Combine(legacy, "webview2", "EBWebView"));
        Directory.CreateDirectory(current);
        File.WriteAllText(Path.Combine(legacy, "settings.json"), "{\"ui\":{\"accentColor\":\"Gold\"}}");
        File.WriteAllText(Path.Combine(legacy, "weapon_mods", "RifleMod", "manifest.json"), "{\"schema\":\"onyxstudio.weapon-mod/1\"}");
        File.WriteAllText(Path.Combine(legacy, "webview2", "EBWebView", "cache.bin"), "cache");
        File.WriteAllText(Path.Combine(current, "settings.json"), "{\"ui\":{\"accentColor\":\"Rose\"}}");

        var copied = LegacyDataMigration.EnsureMigrated(legacy, current);

        Assert.True(copied);
        Assert.True(File.Exists(Path.Combine(current, LegacyDataMigration.MarkerFileName)));
        Assert.Equal("{\"ui\":{\"accentColor\":\"Rose\"}}", File.ReadAllText(Path.Combine(current, "settings.json")));
        Assert.Equal(
            "{\"schema\":\"onyxstudio.weapon-mod/1\"}",
            File.ReadAllText(Path.Combine(current, "weapon_mods", "RifleMod", "manifest.json")));
        Assert.False(File.Exists(Path.Combine(current, "webview2", "EBWebView", "cache.bin")));
        Assert.True(File.Exists(Path.Combine(legacy, "settings.json")));
        Assert.False(LegacyDataMigration.EnsureMigrated(legacy, current));
    }

    [Fact]
    public void LegacyDataMigration_AdoptsOldSettingsIntoEmptyNewFolder()
    {
        var root = TestPaths.NewOutput("legacy-settings");
        var legacy = Path.Combine(root, "S9Studio");
        var current = Path.Combine(root, "OnyxStudio");
        Directory.CreateDirectory(legacy);
        var oldSettings = new AppSettings
        {
            BlenderPath = @"C:\Tools\blender.exe",
            Ui = new UiSettings { AccentColor = "Mint", FontSize = "Large", LastWorkspace = "UAsset" },
        };
        oldSettings.Save(Path.Combine(legacy, "settings.json"));

        Assert.True(LegacyDataMigration.EnsureMigrated(legacy, current));
        var loaded = AppSettings.Load(Path.Combine(current, "settings.json"));

        Assert.Equal(@"C:\Tools\blender.exe", loaded.BlenderPath);
        Assert.Equal("Mint", loaded.Ui.AccentColor);
        Assert.Equal("Large", loaded.Ui.FontSize);
        Assert.Equal("UAsset", loaded.Ui.LastWorkspace);
        Assert.False(LegacyDataMigration.EnsureMigrated(Path.Combine(root, "missing"), current));
    }

    [Fact]
    public void LegacyDataMigration_RetriesAfterAFailedCopy_AndRejectsNestedRoots()
    {
        var root = TestPaths.NewOutput("legacy-retry");
        var legacy = Path.Combine(root, "old");
        var current = Path.Combine(root, "new");
        Directory.CreateDirectory(Path.Combine(legacy, "weapon_mods"));
        Directory.CreateDirectory(Path.Combine(current, "weapon_mods", "blocked.txt"));
        File.WriteAllText(Path.Combine(legacy, "settings.json"), "{\"ui\":{\"accentColor\":\"Gold\"}}");
        File.WriteAllText(Path.Combine(legacy, "weapon_mods", "blocked.txt"), "workspace");

        Assert.True(LegacyDataMigration.EnsureMigrated(legacy, current));
        Assert.False(File.Exists(Path.Combine(current, LegacyDataMigration.MarkerFileName)));
        Assert.False(File.Exists(Path.Combine(current, "weapon_mods", "blocked.txt")));
        Assert.True(File.Exists(Path.Combine(current, "settings.json")));

        Directory.Delete(Path.Combine(current, "weapon_mods", "blocked.txt"));
        Assert.True(LegacyDataMigration.EnsureMigrated(legacy, current));
        Assert.Equal("workspace", File.ReadAllText(Path.Combine(current, "weapon_mods", "blocked.txt")));
        Assert.True(File.Exists(Path.Combine(current, LegacyDataMigration.MarkerFileName)));
        Assert.False(LegacyDataMigration.EnsureMigrated(legacy, current));

        File.Delete(Path.Combine(current, LegacyDataMigration.MarkerFileName));
        File.Delete(Path.Combine(current, "settings.json"));
        Assert.False(LegacyDataMigration.EnsureMigrated(legacy, Path.Combine(legacy, "nested")));
        Assert.False(LegacyDataMigration.EnsureMigrated(Path.Combine(current, "nested"), current));
    }
}
