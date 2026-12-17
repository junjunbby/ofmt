using Ofmt.Core;
using Ofmt.Infrastructure.Settings;
using Ofmt.Runtime.Cooking;

namespace Ofmt.Tests;

public sealed class BrandingAndMigrationTests
{
    [Fact]
    public void Branding_UsesOfmtNameInAppCliAndSettingsPath()
    {
        var root = TestPaths.Root;
        var appRoot = Path.Combine(root, "src", "Ofmt.App");
        var window = File.ReadAllText(Path.Combine(appRoot, "MainWindow.xaml"));
        Assert.Contains("Title=\"OFMT\"", window);
        Assert.Contains("Text=\"OFMT\"", window);
        Assert.Contains("Text=\"O\" FontSize=\"13\" FontWeight=\"Bold\"", window);
        Assert.DoesNotContain("S9", window);

        var codeBehind = File.ReadAllText(Path.Combine(appRoot, "MainWindow.xaml.cs"));
        Assert.Contains("Title = \"OFMT — Asset Library\"", codeBehind);
        Assert.Contains("Title = \"OFMT — Item Studio\"", codeBehind);
        Assert.Contains("Title = \"OFMT — UAsset Workbench\"", codeBehind);
        Assert.Contains("Title = \"OFMT — Settings\"", codeBehind);
        Assert.DoesNotContain("S9", codeBehind);

        var viewport = File.ReadAllText(Path.Combine(appRoot, "Viewport", "index.html"));
        Assert.Contains("<title>OFMT Viewport</title>", viewport);

        var app = File.ReadAllText(Path.Combine(appRoot, "App.xaml.cs"));
        Assert.Contains("using Ofmt.Infrastructure.Settings;", app);
        Assert.Contains("LegacyDataMigration.EnsureMigrated();", app);
        Assert.Contains("OfmtIdentity.LocalDataRoot", app);

        var manifest = File.ReadAllText(Path.Combine(appRoot, "app.manifest"));
        Assert.Contains("name=\"ofmt\"", manifest);

        var appProject = File.ReadAllText(Path.Combine(appRoot, "Ofmt.App.csproj"));
        Assert.Contains("<AssemblyName>ofmt</AssemblyName>", appProject);

        var cliRoot = Path.Combine(root, "src", "Ofmt.Cli");
        var cli = File.ReadAllText(Path.Combine(cliRoot, "Program.cs"));
        Assert.Contains("Ofmt.Infrastructure.Settings.LegacyDataMigration.EnsureMigrated();", cli);
        Assert.Contains("OFMT Phase 2 CLI", cli);
        Assert.DoesNotContain("S9", cli);

        var cliProject = File.ReadAllText(Path.Combine(cliRoot, "Ofmt.Cli.csproj"));
        Assert.Contains("<AssemblyName>ofmt</AssemblyName>", cliProject);

        Assert.True(File.Exists(Path.Combine(root, "OFMT.slnx")));
        Assert.False(File.Exists(Path.Combine(root, "OnyxStudio.slnx")));
        var solution = File.ReadAllText(Path.Combine(root, "OFMT.slnx"));
        Assert.Contains("src/Ofmt.Cli/Ofmt.Cli.csproj", solution);
        Assert.Contains("tests/Ofmt.Tests/Ofmt.Tests.csproj", solution);

        Assert.Equal("OFMT", OfmtIdentity.ProductName);
        Assert.Equal("Onyx Fortnite Modding Tool", OfmtIdentity.ProductFullName);
        Assert.Equal("OFMT", Path.GetFileName(OfmtIdentity.LocalDataRoot));
        Assert.EndsWith(Path.Combine("OFMT", "settings.json"), AppSettings.SettingsPath);
        Assert.EndsWith(Path.Combine("OnyxStudio", "settings.json"), Path.Combine(LegacyDataMigration.LegacyRoot, "settings.json"));
        Assert.EndsWith(Path.Combine("S9Studio", "settings.json"), Path.Combine(LegacyDataMigration.OlderLegacyRoot, "settings.json"));
    }

    [Fact]
    public void EnvironmentVariables_PreferOfmt_AndFallBackToLegacyPrefix()
    {
        const string suffix = "BRANDING_MIGRATION_TEST_VALUE";
        var currentName = "OFMT_" + suffix;
        var legacyName = "ONYXSTUDIO_" + suffix;
        var oldCurrent = Environment.GetEnvironmentVariable(currentName);
        var oldLegacy = Environment.GetEnvironmentVariable(legacyName);
        try
        {
            Environment.SetEnvironmentVariable(currentName, null);
            Environment.SetEnvironmentVariable(legacyName, "legacy-value");
            Assert.Equal("legacy-value", OfmtIdentity.GetEnvironmentVariable(suffix));
            var foundLegacy = OfmtIdentity.FindEnvironmentVariable(suffix);
            Assert.NotNull(foundLegacy);
            Assert.Equal(legacyName, foundLegacy.Value.Name);
            Assert.Equal("legacy-value", foundLegacy.Value.Value);

            Environment.SetEnvironmentVariable(currentName, "current-value");
            Assert.Equal("current-value", OfmtIdentity.GetEnvironmentVariable(suffix));
            var foundCurrent = OfmtIdentity.FindEnvironmentVariable(suffix);
            Assert.NotNull(foundCurrent);
            Assert.Equal(currentName, foundCurrent.Value.Name);
            Assert.Equal("current-value", foundCurrent.Value.Value);

            Environment.SetEnvironmentVariable(currentName, string.Empty);
            Assert.Equal("legacy-value", OfmtIdentity.GetEnvironmentVariable(suffix));

            Environment.SetEnvironmentVariable(legacyName, null);
            Assert.Null(OfmtIdentity.GetEnvironmentVariable(suffix));
        }
        finally
        {
            Environment.SetEnvironmentVariable(currentName, oldCurrent);
            Environment.SetEnvironmentVariable(legacyName, oldLegacy);
        }
    }

    [Fact]
    public void LegacyDataMigration_CopiesSettingsAndWorkspaces_WithoutOverwritingNewDataOrCaches()
    {
        var root = TestPaths.NewOutput("legacy-migration");
        var legacy = Path.Combine(root, "S9Studio");
        var current = Path.Combine(root, "OFMT");
        Directory.CreateDirectory(Path.Combine(legacy, "weapon_mods", "RifleMod"));
        Directory.CreateDirectory(Path.Combine(legacy, "webview2", "EBWebView"));
        Directory.CreateDirectory(current);
        File.WriteAllText(Path.Combine(legacy, "settings.json"), "{\"ui\":{\"accentColor\":\"Gold\"}}");
        File.WriteAllText(Path.Combine(legacy, "weapon_mods", "RifleMod", "manifest.json"), "{\"schema\":\"ofmt.weapon-mod/1\"}");
        File.WriteAllText(Path.Combine(legacy, "webview2", "EBWebView", "cache.bin"), "cache");
        File.WriteAllText(Path.Combine(current, "settings.json"), "{\"ui\":{\"accentColor\":\"Rose\"}}");

        var copied = LegacyDataMigration.EnsureMigrated(legacy, current);

        Assert.True(copied);
        Assert.True(File.Exists(Path.Combine(current, LegacyDataMigration.MarkerFileName)));
        Assert.Equal("{\"ui\":{\"accentColor\":\"Rose\"}}", File.ReadAllText(Path.Combine(current, "settings.json")));
        Assert.Equal(
            "{\"schema\":\"ofmt.weapon-mod/1\"}",
            File.ReadAllText(Path.Combine(current, "weapon_mods", "RifleMod", "manifest.json")));
        Assert.False(File.Exists(Path.Combine(current, "webview2", "EBWebView", "cache.bin")));
        Assert.True(File.Exists(Path.Combine(legacy, "settings.json")));
        Assert.False(LegacyDataMigration.EnsureMigrated(legacy, current));
    }

    [Fact]
    public void LegacyDataMigration_AdoptsOldS9SettingsIntoEmptyNewFolder()
    {
        var root = TestPaths.NewOutput("legacy-settings");
        var legacy = Path.Combine(root, "S9Studio");
        var current = Path.Combine(root, "OFMT");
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
    public void LegacyDataMigration_AdoptsOnyxStudioSettingsAndExtractedTools()
    {
        var root = TestPaths.NewOutput("legacy-onyxstudio");
        var legacy = Path.Combine(root, "OnyxStudio");
        var current = Path.Combine(root, "OFMT");
        Directory.CreateDirectory(Path.Combine(legacy, "Tools"));
        var oldSettings = new AppSettings
        {
            BlenderPath = @"C:\Tools\blender.exe",
            Ui = new UiSettings { AccentColor = "Mint", FontSize = "Large", LastWorkspace = "UAsset" },
        };
        oldSettings.Save(Path.Combine(legacy, "settings.json"));
        File.WriteAllText(Path.Combine(legacy, "Tools", "repak.exe"), "legacy-repak");
        File.WriteAllText(Path.Combine(legacy, "Tools", "retoc.exe"), "legacy-retoc");
        File.WriteAllText(Path.Combine(legacy, "Tools", "retoc-LICENSE-MIT.txt"), "license");

        Assert.True(LegacyDataMigration.EnsureMigrated(legacy, current));
        var loaded = AppSettings.Load(Path.Combine(current, "settings.json"));

        Assert.Equal(@"C:\Tools\blender.exe", loaded.BlenderPath);
        Assert.Equal("Mint", loaded.Ui.AccentColor);
        Assert.Equal("Large", loaded.Ui.FontSize);
        Assert.Equal("UAsset", loaded.Ui.LastWorkspace);
        Assert.Equal("legacy-repak", File.ReadAllText(Path.Combine(current, "Tools", "repak.exe")));
        Assert.Equal("legacy-retoc", File.ReadAllText(Path.Combine(current, "Tools", "retoc.exe")));
        Assert.Equal("license", File.ReadAllText(Path.Combine(current, "Tools", "retoc-LICENSE-MIT.txt")));
        Assert.True(File.Exists(Path.Combine(current, LegacyDataMigration.MarkerFileName)));
        Assert.True(File.Exists(Path.Combine(legacy, "Tools", "repak.exe")));
    }

    [Fact]
    public void LegacyDataMigration_MergesOnyxStudioAndS9Studio_WithoutOverwriting()
    {
        var root = TestPaths.NewOutput("legacy-merge");
        var onyx = Path.Combine(root, "OnyxStudio");
        var s9 = Path.Combine(root, "S9Studio");
        var current = Path.Combine(root, "OFMT");
        Directory.CreateDirectory(Path.Combine(onyx, "Tools"));
        Directory.CreateDirectory(Path.Combine(onyx, "webview2"));
        Directory.CreateDirectory(Path.Combine(onyx, "viewport-runtime-item"));
        Directory.CreateDirectory(Path.Combine(s9, "weapon_mods", "OldMod"));
        Directory.CreateDirectory(Path.Combine(s9, "viewport-runtime"));
        File.WriteAllText(Path.Combine(onyx, "settings.json"), "{\"ui\":{\"accentColor\":\"Gold\"}}");
        File.WriteAllText(Path.Combine(onyx, "Tools", "repak.exe"), "repak");
        File.WriteAllText(Path.Combine(onyx, "Tools", "retoc-LICENSE-MIT.txt"), "license");
        File.WriteAllText(Path.Combine(onyx, "webview2", "cache.bin"), "cache");
        File.WriteAllText(Path.Combine(onyx, "viewport-runtime-item", "cache.bin"), "item-cache");
        File.WriteAllText(Path.Combine(s9, "settings.json"), "{\"ui\":{\"accentColor\":\"Rose\"}}");
        File.WriteAllText(Path.Combine(s9, "weapon_mods", "OldMod", "manifest.json"), "{\"schema\":\"ofmt.weapon-mod/1\"}");
        File.WriteAllText(Path.Combine(s9, "viewport-runtime", "runtime.bin"), "runtime");

        var copied = LegacyDataMigration.EnsureMigrated([onyx, s9], current);

        Assert.True(copied);
        Assert.True(File.Exists(Path.Combine(current, LegacyDataMigration.MarkerFileName)));
        Assert.Equal("{\"ui\":{\"accentColor\":\"Gold\"}}", File.ReadAllText(Path.Combine(current, "settings.json")));
        Assert.Equal("repak", File.ReadAllText(Path.Combine(current, "Tools", "repak.exe")));
        Assert.Equal("license", File.ReadAllText(Path.Combine(current, "Tools", "retoc-LICENSE-MIT.txt")));
        Assert.Equal(
            "{\"schema\":\"ofmt.weapon-mod/1\"}",
            File.ReadAllText(Path.Combine(current, "weapon_mods", "OldMod", "manifest.json")));
        Assert.False(File.Exists(Path.Combine(current, "webview2", "cache.bin")));
        Assert.False(File.Exists(Path.Combine(current, "viewport-runtime-item", "cache.bin")));
        Assert.False(File.Exists(Path.Combine(current, "viewport-runtime", "runtime.bin")));
        Assert.False(LegacyDataMigration.EnsureMigrated([onyx, s9], current));
        Assert.Equal(2, LegacyDataMigration.LegacyFolderNames.Count);
        Assert.Equal("OnyxStudio", LegacyDataMigration.LegacyFolderNames[0]);
        Assert.Equal("S9Studio", LegacyDataMigration.LegacyFolderNames[1]);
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

    [Fact]
    public void LegacyRawSidecar_IsStillReadable_AndRewrittenUnderNewName()
    {
        var root = TestPaths.NewOutput("legacy-sidecar");
        var raw = Path.Combine(root, "legacy.bin");
        File.WriteAllText(raw, "raw");
        File.WriteAllText(raw + RawAssetEditor.LegacySidecarSuffix, """
            {
              "schema": "onyxstudio.raw-asset/1",
              "assetName": "Legacy",
              "kind": "Other",
              "contentPath": "/Game/OFMTCooked/Other/Legacy",
              "properties": { "textureFormat": "TGA" }
            }
            """);

        Assert.False(RawAssetEditor.IsSupportedAssetFile(raw + RawAssetEditor.LegacySidecarSuffix));
        var properties = RawAssetEditor.ReadSidecar(raw);
        Assert.Equal("TGA", properties.TextureFormat);

        var editor = new RawAssetEditor(Path.Combine(root, "previews"));
        var document = editor.Open(raw);
        Assert.Equal("TGA", document.Properties.TextureFormat);
        Assert.False(File.Exists(raw + RawAssetEditor.SidecarSuffix));

        var saved = editor.Save(document, document.Properties);
        Assert.Equal("TGA", saved.Properties.TextureFormat);
        Assert.True(File.Exists(raw + RawAssetEditor.SidecarSuffix));
        Assert.False(File.Exists(raw + RawAssetEditor.LegacySidecarSuffix));
        var json = File.ReadAllText(raw + RawAssetEditor.SidecarSuffix);
        Assert.Contains(RawAssetEditor.SidecarSchema, json);
        Assert.DoesNotContain("onyxstudio.raw-asset/1", json);
    }
}
