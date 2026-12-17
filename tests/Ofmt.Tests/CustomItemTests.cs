using System.Reflection;
using System.Text;
using System.Text.Json;
using Ofmt.Weapons.Models;
using Ofmt.Weapons.Services;
using UAssetAPI;
using UAssetAPI.ExportTypes;
using UAssetAPI.PropertyTypes.Objects;
using UAssetAPI.PropertyTypes.Structs;
using UAssetAPI.UnrealTypes;

namespace Ofmt.Tests;

public sealed class CustomItemTests
{
    private sealed class TempWorkspace : IDisposable
    {
        public TempWorkspace()
        {
            Root = TestPaths.NewOutput("custom-items");
            Directory.CreateDirectory(Root);
        }

        public string Root { get; }

        public void Dispose()
        {
            try
            {
                if (Directory.Exists(Root))
                {
                    Directory.Delete(Root, recursive: true);
                }
            }
            catch (IOException)
            {
            }
            catch (UnauthorizedAccessException)
            {
            }
        }
    }

    private static readonly Dictionary<string, string> RoleClasses = new(StringComparer.Ordinal)
    {
        ["CID"] = "AthenaCharacterItemDefinition",
        ["EID"] = "AthenaDanceItemDefinition",
        ["HID"] = "FortHeroType",
        ["HS"] = "FortHeroSpecialization",
        ["CP"] = "CustomCharacterPart",
        ["Montage"] = "AnimMontage",
        ["SoundCue"] = "SoundCue",
    };

    private static string TemplatePath(TempWorkspace ws, string fileName) =>
        Path.Combine(ws.Root, "templates", fileName);

    private static string WriteTemplate(
        TempWorkspace ws,
        string fileName,
        string? className = null,
        string? exportName = null,
        bool splitExports = false,
        string? softReference = null)
    {
        var path = TemplatePath(ws, fileName);
        var stem = Path.GetFileNameWithoutExtension(fileName);
        var cls = className ?? GuessClass(fileName);
        var asset = NewAsset(splitExports);
        AddImport(asset, "/Script/CoreUObject", "Package", null, "/Script/Engine");
        AddImport(asset, "/Script/CoreUObject", "Class", FPackageIndex.FromImport(0), cls);
        var export = new NormalExport
        {
            Asset = asset,
            Extras = Array.Empty<byte>(),
            ObjectName = new FName(asset, exportName ?? stem),
            ClassIndex = FPackageIndex.FromImport(1),
            OuterIndex = FPackageIndex.FromRawIndex(0),
            Data = [],
        };
        var preload = new List<string> { "None", cls, exportName ?? stem };
        if (softReference is not null)
        {
            asset.AddNameReference(new FString(softReference));
            var softPath = new FName(asset, softReference);
            export.Data.Add(new SoftObjectPropertyData(new FName(asset, "TemplateReference"))
            {
                Value = new FSoftObjectPath(null, softPath, new FString(string.Empty)),
            });
            preload.Add("TemplateReference");
            preload.Add("SoftObjectProperty");
            preload.Add(softReference);
        }

        asset.Exports = [export];
        foreach (var name in preload)
        {
            asset.AddNameReference(new FString(name));
        }

        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        if (File.Exists(path))
        {
            File.Delete(path);
        }

        var uexp = Path.ChangeExtension(path, ".uexp");
        if (File.Exists(uexp))
        {
            File.Delete(uexp);
        }

        asset.Write(path);
        return path;
    }

    private static string GuessClass(string fileName)
    {
        var upper = fileName.ToUpperInvariant();
        if (upper.StartsWith("CID_")) return RoleClasses["CID"];
        if (upper.StartsWith("EID_")) return RoleClasses["EID"];
        if (upper.StartsWith("HID_")) return RoleClasses["HID"];
        if (upper.StartsWith("HS_")) return RoleClasses["HS"];
        if (upper.StartsWith("CP_")) return RoleClasses["CP"];
        if (upper.StartsWith("MONTAGE")) return RoleClasses["Montage"];
        if (upper.StartsWith("SOUNDCUE")) return RoleClasses["SoundCue"];
        return "DataTable";
    }

    private static UAsset NewAsset(bool splitExports)
    {
        var asset = new UAsset(EngineVersion.VER_UE4_26)
        {
            LegacyFileVersion = -7,
            PackageFlags = EPackageFlags.PKG_Cooked | EPackageFlags.PKG_FilterEditorOnly,
        };
        asset.ClearNameIndexList();
        var flags = BindingFlags.NonPublic | BindingFlags.Instance;
        typeof(UAsset).GetField("AdditionalPackagesToCook", flags)?.SetValue(asset, new List<FString>());
        typeof(UAsset).GetField("doWeHaveAssetRegistryData", flags)?.SetValue(asset, false);
        typeof(UAsset).GetField("doWeHaveWorldTileInfo", flags)?.SetValue(asset, false);
        asset.AdditionalFiles = Array.Empty<byte>();
        asset.Generations = [new FGenerationInfo(0, 0)];
        asset.ChunkIDs = Array.Empty<int>();
        asset.Imports = [];
        asset.UseSeparateBulkDataFiles = splitExports;
        return asset;
    }

    private static Import AddImport(UAsset asset, string classPackage, string className, FPackageIndex? outer, string name)
    {
        var import = new Import(classPackage, className, outer ?? FPackageIndex.FromRawIndex(0), name, false, asset);
        asset.Imports.Add(import);
        return import;
    }

    private static string WriteManifest(TempWorkspace ws, string fileName, object manifest)
    {
        var path = Path.Combine(ws.Root, fileName);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, JsonSerializer.Serialize(manifest, CustomItemManifestJson.Options), new UTF8Encoding(false));
        return path;
    }

    private static void WriteRawManifest(TempWorkspace ws, string fileName, string json) =>
        File.WriteAllText(Path.Combine(ws.Root, fileName), json, new UTF8Encoding(false));

    private static string? TagValue(RegistryAssetRecord record, string key) =>
        record.Tags.FirstOrDefault(pair => string.Equals(pair.Key, key, StringComparison.Ordinal)).Value;

    private static void AssertNoFiles(string directory)
    {
        if (Directory.Exists(directory))
        {
            Assert.Empty(Directory.EnumerateFileSystemEntries(directory, "*", SearchOption.AllDirectories));
        }
    }

    [Fact]
    public void Build_StagesAllRolesMontageAndSoundCue_WithPatchedReferencesManifestAndRegistry()
    {
        using var ws = new TempWorkspace();
        var cid = WriteTemplate(ws, "CID_Template.uasset");
        var eid = WriteTemplate(ws, "EID_Template.uasset");
        var hid = WriteTemplate(
            ws,
            "HID_Template.uasset",
            splitExports: true,
            softReference: "/Game/Templates/HS_Template.HS_Template");
        var hs = WriteTemplate(
            ws,
            "HS_Template.uasset",
            splitExports: true,
            softReference: "/Game/Templates/HS_Template.HS_Template");
        var cpBody = WriteTemplate(ws, "CP_Body_Template.uasset");
        var cpHead = WriteTemplate(ws, "CP_Head_Template.uasset", splitExports: true);
        var montage = WriteTemplate(ws, "Montage_Template.uasset");
        var soundCue = WriteTemplate(ws, "SoundCue_Template.uasset");
        File.WriteAllBytes(Path.ChangeExtension(cpBody, ".ubulk"), [1, 2, 3, 4, 5]);

        var templateBytes = new Dictionary<string, byte[]>(StringComparer.OrdinalIgnoreCase);
        foreach (var template in new[] { cid, eid, hid, hs, cpBody, cpHead, montage, soundCue })
        {
            templateBytes[template] = File.ReadAllBytes(template);
            var uexp = Path.ChangeExtension(template, ".uexp");
            if (File.Exists(uexp))
            {
                templateBytes[uexp] = File.ReadAllBytes(uexp);
            }
        }

        var manifestPath = WriteManifest(ws, "manifest-full.json", new
        {
            format = CustomItemRoles.ManifestFormat,
            codename = "DemoSkin",
            displayName = "Demo Skin",
            items = new object[]
            {
                new { role = "CID", template = "templates/CID_Template.uasset" },
                new { role = "EID", template = "templates/EID_Template.uasset" },
                new { role = "HID", template = "templates/HID_Template.uasset", dependsOn = new[] { "HS_DemoSkin" } },
                new
                {
                    role = "HS",
                    template = "templates/HS_Template.uasset",
                    templatePackagePath = "/Game/Templates/HS_Template",
                },
                new { role = "CP", part = "Body", template = "templates/CP_Body_Template.uasset" },
                new { role = "CP", part = "Head", template = "templates/CP_Head_Template.uasset" },
                new { role = "Montage", id = "DemoSkin_Lobby_Montage", template = "templates/Montage_Template.uasset" },
                new
                {
                    role = "SoundCue",
                    id = "DemoSkin_Cue",
                    template = "templates/SoundCue_Template.uasset",
                    dependsOn = new[] { "DemoSkin_Lobby_Montage" },
                },
            },
        });
        var outDir = Path.Combine(ws.Root, "pack");

        var result = CustomItemPackService.Build(manifestPath, outDir);

        Assert.Equal(Path.GetFullPath(outDir), result.OutputDirectory);
        Assert.Equal(Path.Combine(Path.GetFullPath(outDir), "FortniteGame", "Content"), result.ContentDirectory);
        Assert.Equal(8, result.Assets.Count);
        Assert.Equal(["CID", "EID", "HID", "HS", "CP", "CP", "Montage", "SoundCue"], result.Assets.Select(asset => asset.Role));
        Assert.All(result.Assets, asset => Assert.True(asset.ReferencesPatched, $"Expected references to be patched for {asset.AssetName}."));
        Assert.Empty(result.Warnings);

        var byName = result.Assets.ToDictionary(asset => asset.AssetName, StringComparer.Ordinal);
        Assert.Equal("CID_DemoSkin", byName["CID_DemoSkin"].AssetName);
        Assert.Equal("/Game/Athena/Items/Cosmetics/Characters/CID_DemoSkin.CID_DemoSkin", byName["CID_DemoSkin"].ObjectPath);
        Assert.Equal("AthenaCharacterItemDefinition", byName["CID_DemoSkin"].ClassName);
        Assert.Equal("/Game/Athena/Items/Cosmetics/Dances/EID_DemoSkin.EID_DemoSkin", byName["EID_DemoSkin"].ObjectPath);
        Assert.Equal("AthenaDanceItemDefinition", byName["EID_DemoSkin"].ClassName);
        Assert.Equal("/Game/Athena/Items/Cosmetics/Characters/DemoSkin/HID_DemoSkin.HID_DemoSkin", byName["HID_DemoSkin"].ObjectPath);
        Assert.Equal("FortHeroType", byName["HID_DemoSkin"].ClassName);
        Assert.Equal("/Game/Athena/Items/Cosmetics/Characters/DemoSkin/HS_DemoSkin.HS_DemoSkin", byName["HS_DemoSkin"].ObjectPath);
        Assert.Equal("FortHeroSpecialization", byName["HS_DemoSkin"].ClassName);
        Assert.Equal("/Game/Athena/Items/Cosmetics/Characters/DemoSkin/CharacterParts/CP_Body_DemoSkin.CP_Body_DemoSkin", byName["CP_Body_DemoSkin"].ObjectPath);
        Assert.Equal("/Game/Athena/Items/Cosmetics/Characters/DemoSkin/CharacterParts/CP_Head_DemoSkin.CP_Head_DemoSkin", byName["CP_Head_DemoSkin"].ObjectPath);
        Assert.Equal("CustomCharacterPart", byName["CP_Head_DemoSkin"].ClassName);
        Assert.Equal("/Game/Athena/Items/Cosmetics/Characters/DemoSkin/Animations/DemoSkin_Lobby_Montage.DemoSkin_Lobby_Montage", byName["DemoSkin_Lobby_Montage"].ObjectPath);
        Assert.Equal("AnimMontage", byName["DemoSkin_Lobby_Montage"].ClassName);
        Assert.Equal("/Game/Athena/Items/Cosmetics/Characters/DemoSkin/Sounds/DemoSkin_Cue.DemoSkin_Cue", byName["DemoSkin_Cue"].ObjectPath);
        Assert.Equal("SoundCue", byName["DemoSkin_Cue"].ClassName);
        Assert.Contains(byName["HS_DemoSkin"].ObjectPath, byName["HID_DemoSkin"].DependsOn);
        Assert.Equal([byName["DemoSkin_Lobby_Montage"].ObjectPath], byName["DemoSkin_Cue"].DependsOn);

        string OutputFile(string relative) => Path.Combine(outDir, relative.Replace('/', Path.DirectorySeparatorChar));
        Assert.True(File.Exists(OutputFile("FortniteGame/Content/Athena/Items/Cosmetics/Characters/CID_DemoSkin.uasset")));
        Assert.False(File.Exists(OutputFile("FortniteGame/Content/Athena/Items/Cosmetics/Characters/CID_DemoSkin.uexp")));
        Assert.True(File.Exists(OutputFile("FortniteGame/Content/Athena/Items/Cosmetics/Characters/DemoSkin/HID_DemoSkin.uasset")));
        Assert.True(File.Exists(OutputFile("FortniteGame/Content/Athena/Items/Cosmetics/Characters/DemoSkin/HID_DemoSkin.uexp")));
        Assert.True(File.Exists(OutputFile("FortniteGame/Content/Athena/Items/Cosmetics/Characters/DemoSkin/CharacterParts/CP_Head_DemoSkin.uexp")));
        Assert.True(File.Exists(OutputFile("FortniteGame/Content/Athena/Items/Cosmetics/Characters/DemoSkin/CharacterParts/CP_Body_DemoSkin.ubulk")));
        Assert.Equal([1, 2, 3, 4, 5], File.ReadAllBytes(OutputFile("FortniteGame/Content/Athena/Items/Cosmetics/Characters/DemoSkin/CharacterParts/CP_Body_DemoSkin.ubulk")));

        // Templates and their companions are never modified.
        foreach (var pair in templateBytes)
        {
            Assert.Equal(pair.Value, File.ReadAllBytes(pair.Key));
        }

        var cidWorkbench = UAssetWorkbench.Open(OutputFile("FortniteGame/Content/Athena/Items/Cosmetics/Characters/CID_DemoSkin.uasset"));
        Assert.Equal("CID_DemoSkin", cidWorkbench.ReadExports().Single().ObjectName);
        Assert.Contains(cidWorkbench.ReadNameMap(), entry => entry.Value == "CID_DemoSkin");

        var hsWorkbench = UAssetWorkbench.Open(OutputFile("FortniteGame/Content/Athena/Items/Cosmetics/Characters/DemoSkin/HS_DemoSkin.uasset"));
        Assert.Equal("HS_DemoSkin", hsWorkbench.ReadExports().Single().ObjectName);
        var hsReference = hsWorkbench.BuildExportTree(0).Single(node => node.Name == "TemplateReference");
        Assert.Contains(byName["HS_DemoSkin"].ObjectPath, hsReference.Value);
        Assert.DoesNotContain("/Game/Templates/", hsWorkbench.ReadNameMap().Select(entry => entry.Value).ToArray());

        var hidWorkbench = UAssetWorkbench.Open(OutputFile("FortniteGame/Content/Athena/Items/Cosmetics/Characters/DemoSkin/HID_DemoSkin.uasset"));
        var hidReference = hidWorkbench.BuildExportTree(0).Single(node => node.Name == "TemplateReference");
        Assert.Contains(byName["HS_DemoSkin"].ObjectPath, hidReference.Value);
        Assert.DoesNotContain("Templates/HS_Template", hidWorkbench.ReadNameMap().Select(entry => entry.Value).ToArray());

        Assert.True(File.Exists(result.ManifestPath));
        using (var manifest = JsonDocument.Parse(File.ReadAllText(result.ManifestPath)))
        {
            var root = manifest.RootElement;
            Assert.Equal(CustomItemRoles.ManifestFormat, root.GetProperty("format").GetString());
            Assert.Equal("DemoSkin", root.GetProperty("codename").GetString());
            Assert.Equal(8, root.GetProperty("assets").GetArrayLength());
            Assert.True(root.GetProperty("registry").GetProperty("included").GetBoolean());
            Assert.Equal(8, root.GetProperty("registry").GetProperty("totalEntries").GetInt32());
            var names = root.GetProperty("assets").EnumerateArray().Select(asset => asset.GetProperty("assetName").GetString()).ToList();
            Assert.Contains("CID_DemoSkin", names);
            Assert.Contains("DemoSkin_Cue", names);
        }

        Assert.NotNull(result.RegistryPath);
        Assert.True(File.Exists(result.RegistryPath));
        Assert.Equal(8, result.RegistryEntryCount);
        Assert.Equal(8, result.RegistryAddedCount);
        Assert.Equal(0, result.RegistryUpdatedCount);

        var records = AssetRegistryBinaryService.Read(result.RegistryPath!);
        Assert.Equal(8, records.Count);
        var cidRecord = records.Single(record => record.AssetName == "CID_DemoSkin");
        Assert.Equal("AthenaCharacterItemDefinition", cidRecord.AssetClass);
        Assert.Equal("/Game/Athena/Items/Cosmetics/Characters/CID_DemoSkin.CID_DemoSkin", cidRecord.ObjectPath);
        Assert.Equal("/Game/Athena/Items/Cosmetics/Characters", cidRecord.PackageFolderPath);
        Assert.Equal("AthenaCharacter", TagValue(cidRecord, "PrimaryAssetType"));
        Assert.Equal("CID_DemoSkin", TagValue(cidRecord, "PrimaryAssetName"));
        Assert.Equal("AthenaCharacter", TagValue(cidRecord, "ItemType"));
        var eidRecord = records.Single(record => record.AssetName == "EID_DemoSkin");
        Assert.Equal("AthenaDance", TagValue(eidRecord, "PrimaryAssetType"));
        Assert.Equal("AthenaDanceItemDefinition", eidRecord.AssetClass);
        Assert.Contains(records, record => record.AssetName == "DemoSkin_Cue" && record.AssetClass == "SoundCue");

        var search = AssetRegistrySearchService.Load(result.RegistryPath!);
        var indexed = search.Select(entry => entry.PackagePath).ToHashSet(StringComparer.OrdinalIgnoreCase);
        foreach (var asset in result.Assets)
        {
            Assert.Contains(asset.PackageName, indexed);
        }

        Assert.Contains(result.Verification, line => line.Contains("Binary read-back passed", StringComparison.Ordinal));
        Assert.Contains(result.Verification, line => line.Contains("AssetRegistrySearchService finds all 8", StringComparison.Ordinal));
    }

    [Fact]
    public void Build_WithBaseRegistry_PreservesExistingEntriesAndUpdatesMatchingPackage()
    {
        using var ws = new TempWorkspace();
        WriteTemplate(ws, "CID_Template.uasset");
        WriteTemplate(ws, "CP_Body_Template.uasset");

        var basePath = Path.Combine(ws.Root, "base-registry", "AssetRegistry.bin");
        var keep = AssetRegistryBinaryService.CreateAssetRecord(
            "/Game/Existing",
            "KeepMe",
            "DataTable",
            [new KeyValuePair<string, string>("OriginalTag", "Wert")],
            chunkIds: [7],
            packageTags: 123);
        var oldCid = AssetRegistryBinaryService.CreateAssetRecord(
            "/Game/Athena/Items/Cosmetics/Characters",
            "CID_DemoSkin",
            "OldClass",
            [new KeyValuePair<string, string>("Legacy", "1")]);
        AssetRegistryBinaryService.Update(basePath, null, [keep, oldCid], overwrite: false);
        var baseBytes = File.ReadAllBytes(basePath);

        var manifestPath = WriteManifest(ws, "manifest-base.json", new
        {
            codename = "DemoSkin",
            items = new object[]
            {
                new { role = "CID", template = "templates/CID_Template.uasset" },
                new { role = "CP", part = "Body", template = "templates/CP_Body_Template.uasset" },
            },
        });
        var outDir = Path.Combine(ws.Root, "pack-with-base");

        var result = CustomItemPackService.Build(manifestPath, outDir, baseRegistryPath: basePath);

        Assert.Equal(baseBytes, File.ReadAllBytes(basePath));
        Assert.Equal(baseBytes.Take(16), File.ReadAllBytes(result.RegistryPath!).Take(16));
        Assert.Equal(3, result.RegistryEntryCount);
        Assert.Equal(1, result.RegistryAddedCount);
        Assert.Equal(1, result.RegistryUpdatedCount);
        Assert.Equal(2, result.Assets.Count);

        var records = AssetRegistryBinaryService.Read(result.RegistryPath!);
        Assert.Equal(3, records.Count);
        var preserved = records.Single(record => record.AssetName == "KeepMe");
        Assert.Equal("DataTable", preserved.AssetClass);
        Assert.Equal("Wert", TagValue(preserved, "OriginalTag"));
        Assert.Equal([7u], preserved.ChunkIds);
        Assert.Equal(123u, preserved.PackageTags);
        var updated = records.Single(record => record.AssetName == "CID_DemoSkin");
        Assert.Equal("AthenaCharacterItemDefinition", updated.AssetClass);
        Assert.Null(TagValue(updated, "Legacy"));
        Assert.Equal("AthenaCharacter", TagValue(updated, "PrimaryAssetType"));
        Assert.Equal("CustomCharacterPart", records.Single(record => record.AssetName == "CP_Body_DemoSkin").AssetClass);

        var indexed = AssetRegistrySearchService.Load(result.RegistryPath!).Select(entry => entry.PackagePath)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        Assert.Contains("/Game/Existing/KeepMe", indexed);
        Assert.Contains("/Game/Athena/Items/Cosmetics/Characters/CID_DemoSkin", indexed);
        Assert.Contains("/Game/Athena/Items/Cosmetics/Characters/DemoSkin/CharacterParts/CP_Body_DemoSkin", indexed);
    }

    [Fact]
    public void Build_EmoteOnlyManifest_UsesDanceDefaults_AndNoRegistrySkipsAssetRegistry()
    {
        using var ws = new TempWorkspace();
        WriteTemplate(ws, "EID_Template.uasset");
        WriteTemplate(ws, "Montage_Template.uasset");
        WriteTemplate(ws, "SoundCue_Template.uasset");
        var manifestPath = WriteManifest(ws, "manifest-emote.json", new
        {
            codename = "DemoEmote",
            items = new object[]
            {
                new { role = "EID", template = "templates/EID_Template.uasset" },
                new { role = "Montage", template = "templates/Montage_Template.uasset" },
                new { role = "SoundCue", template = "templates/SoundCue_Template.uasset" },
            },
        });
        var outDir = Path.Combine(ws.Root, "pack-emote");

        var result = CustomItemPackService.Build(manifestPath, outDir, writeRegistry: false);

        Assert.Null(result.RegistryPath);
        Assert.False(File.Exists(Path.Combine(outDir, "AssetRegistry.bin")));
        Assert.Equal(0, result.RegistryEntryCount);
        Assert.Equal(3, result.Assets.Count);
        var assets = result.Assets.ToDictionary(asset => asset.Role, StringComparer.Ordinal);
        Assert.Equal("/Game/Athena/Items/Cosmetics/Dances/EID_DemoEmote.EID_DemoEmote", assets["EID"].ObjectPath);
        Assert.Equal("/Game/Athena/Items/Cosmetics/Dances/DemoEmote/Animations/DemoEmote_Montage.DemoEmote_Montage", assets["Montage"].ObjectPath);
        Assert.Equal("/Game/Athena/Items/Cosmetics/Dances/DemoEmote/Sounds/DemoEmote_SoundCue.DemoEmote_SoundCue", assets["SoundCue"].ObjectPath);
        Assert.Contains(result.Verification, line => line.Contains("AssetRegistry.bin was skipped", StringComparison.Ordinal));
        using var manifest = JsonDocument.Parse(File.ReadAllText(result.ManifestPath));
        Assert.False(manifest.RootElement.GetProperty("registry").GetProperty("included").GetBoolean());
    }

    [Fact]
    public void Build_UnmatchedUserReplacement_WarnsAndCopiesTemplateUnchanged()
    {
        using var ws = new TempWorkspace();
        var template = WriteTemplate(ws, "CID_DemoSkin.uasset", exportName: "CID_DemoSkin");
        var templateBytes = File.ReadAllBytes(template);
        var manifestPath = WriteManifest(ws, "manifest-no-match.json", new
        {
            codename = "DemoSkin",
            items = new object[]
            {
                new
                {
                    role = "CID",
                    template = "templates/CID_DemoSkin.uasset",
                    replacements = new Dictionary<string, string> { ["NoSuchName"] = "Replacement" },
                },
            },
        });
        var outDir = Path.Combine(ws.Root, "pack-no-match");

        var result = CustomItemPackService.Build(manifestPath, outDir, writeRegistry: false);

        var asset = Assert.Single(result.Assets);
        Assert.False(asset.ReferencesPatched);
        Assert.Contains(asset.Warnings, warning => warning.Contains("found no matching name reference", StringComparison.Ordinal));
        Assert.Equal(templateBytes, File.ReadAllBytes(template));
        Assert.Equal(templateBytes, File.ReadAllBytes(Path.Combine(outDir, "FortniteGame", "Content", "Athena", "Items", "Cosmetics", "Characters", "CID_DemoSkin.uasset")));
    }

    [Fact]
    public void Build_ValidationErrors_RejectBadManifestsTemplatesAndPaths_WithoutWritingOutput()
    {
        using var ws = new TempWorkspace();
        var validTemplate = WriteTemplate(ws, "CID_Template.uasset");
        var wrongClassTemplate = WriteTemplate(ws, "CidWrong.uasset", className: "SoundCue", exportName: "CidWrong");
        var textTemplate = Path.Combine(ws.Root, "templates", "not-a-template.txt");
        File.WriteAllText(textTemplate, "hello");
        var corruptTemplate = Path.Combine(ws.Root, "templates", "corrupt.uasset");
        File.WriteAllBytes(corruptTemplate, Encoding.UTF8.GetBytes("this is not a uasset file"));
        var manifestDir = Path.Combine(ws.Root, "manifests");
        Directory.CreateDirectory(manifestDir);
        string RelFromManifest(string path) => Path.GetRelativePath(manifestDir, path).Replace('\\', '/');
        var templateRelative = RelFromManifest(validTemplate);
        var wrongClassRelative = RelFromManifest(wrongClassTemplate);
        var textRelative = RelFromManifest(textTemplate);
        var corruptRelative = RelFromManifest(corruptTemplate);

        string Manifest(string fileName, object payload)
        {
            var path = Path.Combine(manifestDir, fileName);
            File.WriteAllText(path, JsonSerializer.Serialize(payload, CustomItemManifestJson.Options));
            return path;
        }

        var counter = 0;
        void AssertFails<TException>(string fileName, object payload, string expectedFragment)
            where TException : Exception
        {
            var manifestPath = Manifest(fileName, payload);
            var outDir = Path.Combine(ws.Root, $"out-{++counter}");
            var exception = Assert.Throws<TException>(() => CustomItemPackService.Build(manifestPath, outDir));
            Assert.True(exception.Message.Contains(expectedFragment, StringComparison.OrdinalIgnoreCase), $"{fileName}: {exception.Message}");
            AssertNoFiles(outDir);
        }

        AssertFails<FileNotFoundException>("missing.json", new
        {
            codename = "Demo",
            items = new[] { new { role = "CID", template = "templates/Missing.uasset" } },
        }, "not found");

        AssertFails<InvalidDataException>("bad-extension.json", new
        {
            codename = "Demo",
            items = new[] { new { role = "CID", template = textRelative } },
        }, ".uasset");

        AssertFails<InvalidDataException>("corrupt.json", new
        {
            codename = "Demo",
            items = new[] { new { role = "CID", template = corruptRelative } },
        }, "could not be read");

        AssertFails<InvalidDataException>("wrong-class.json", new
        {
            codename = "Demo",
            items = new[] { new { role = "CID", template = wrongClassRelative } },
        }, "does not match role CID");

        AssertFails<InvalidDataException>("bad-format.json", new
        {
            format = "ofmt.custom-items/999",
            codename = "Demo",
            items = new[] { new { role = "CID", template = templateRelative } },
        }, "Unsupported custom item manifest format");

        AssertFails<InvalidDataException>("bad-codename.json", new
        {
            codename = "../Escape",
            items = new[] { new { role = "CID", template = templateRelative } },
        }, "Invalid codename");

        AssertFails<InvalidDataException>("traversal-path.json", new
        {
            codename = "Demo",
            items = new[] { new { role = "CID", template = templateRelative, contentPath = "/Game/../Outside" } },
        }, "Invalid contentPath");

        AssertFails<InvalidDataException>("wrong-prefix.json", new
        {
            codename = "Demo",
            items = new[] { new { role = "CID", template = templateRelative, id = "HS_Demo" } },
        }, "must start with 'CID_'");

        AssertFails<InvalidDataException>("cp-without-part.json", new
        {
            codename = "Demo",
            items = new[] { new { role = "CP", template = templateRelative } },
        }, "need a 'part'");

        AssertFails<InvalidDataException>("unknown-role.json", new
        {
            codename = "Demo",
            items = new[] { new { role = "Mystery", template = templateRelative } },
        }, "Unknown custom item role");

        AssertFails<InvalidDataException>("duplicate.json", new
        {
            codename = "Demo",
            items = new[]
            {
                new { role = "CID", template = templateRelative },
                new { role = "CID", template = templateRelative },
            },
        }, "defined more than once");

        AssertFails<InvalidDataException>("missing-dependency.json", new
        {
            codename = "Demo",
            items = new[] { new { role = "CID", template = templateRelative, dependsOn = new[] { "HS_Demo" } } },
        }, "depends on");

        AssertFails<InvalidDataException>("template-package-mismatch.json", new
        {
            codename = "Demo",
            items = new[]
            {
                new
                {
                    role = "HS",
                    template = templateRelative,
                    templatePackagePath = "/Game/Templates/OtherTemplate",
                },
            },
        }, "templatePackagePath");

        var badJson = Path.Combine(manifestDir, "invalid-json.json");
        File.WriteAllText(badJson, "{ not valid json");
        var badJsonOut = Path.Combine(ws.Root, "out-invalid-json");
        Assert.Contains("not valid JSON", Assert.Throws<InvalidDataException>(() => CustomItemPackService.Build(badJson, badJsonOut)).Message);
        AssertNoFiles(badJsonOut);

        var emptyItems = Manifest("empty-items.json", new { codename = "Demo", items = Array.Empty<object>() });
        Assert.Contains("contains no items", Assert.Throws<InvalidDataException>(() => CustomItemPackService.Build(emptyItems, Path.Combine(ws.Root, "out-empty"))).Message);

        // Role validation rejects an HS template passed as CID, even though both are valid assets.
        var hsTemplate = WriteTemplate(ws, "HS_Template.uasset");
        var wrongRole = Manifest("wrong-role.json", new
        {
            codename = "Demo",
            items = new[] { new { role = "CID", template = RelFromManifest(hsTemplate) } },
        });
        var wrongRoleOut = Path.Combine(ws.Root, "out-wrong-role");
        Assert.Contains("does not match role CID", Assert.Throws<InvalidDataException>(() => CustomItemPackService.Build(wrongRole, wrongRoleOut)).Message);
        AssertNoFiles(wrongRoleOut);
    }

    [Fact]
    public void Build_OutputCollision_RequiresOverwriteAndLeavesExistingFilesUntouched()
    {
        using var ws = new TempWorkspace();
        var template = WriteTemplate(ws, "CID_Template.uasset");
        var templateBytes = File.ReadAllBytes(template);
        var manifestPath = WriteManifest(ws, "manifest-overwrite.json", new
        {
            codename = "Demo",
            items = new[] { new { role = "CID", template = "templates/CID_Template.uasset" } },
        });
        var outDir = Path.Combine(ws.Root, "pack-collision");

        var first = CustomItemPackService.Build(manifestPath, outDir);
        var target = Path.Combine(outDir, "FortniteGame", "Content", "Athena", "Items", "Cosmetics", "Characters", "CID_Demo.uasset");
        var manifestTarget = Path.Combine(outDir, "custom-items.manifest.json");
        var registryTarget = Path.Combine(outDir, "AssetRegistry.bin");
        var firstAssetBytes = File.ReadAllBytes(target);
        var firstManifestBytes = File.ReadAllBytes(manifestTarget);
        var firstRegistryBytes = File.ReadAllBytes(registryTarget);
        File.WriteAllText(Path.Combine(outDir, "unrelated.txt"), "keep");

        var collision = Assert.Throws<InvalidOperationException>(() => CustomItemPackService.Build(manifestPath, outDir));
        Assert.Contains("Output already contains", collision.Message);
        Assert.Equal(firstAssetBytes, File.ReadAllBytes(target));
        Assert.Equal(firstManifestBytes, File.ReadAllBytes(manifestTarget));
        Assert.Equal(firstRegistryBytes, File.ReadAllBytes(registryTarget));
        Assert.Equal("keep", File.ReadAllText(Path.Combine(outDir, "unrelated.txt")));
        Assert.Equal(templateBytes, File.ReadAllBytes(template));

        var second = CustomItemPackService.Build(manifestPath, outDir, overwrite: true);
        Assert.Equal(1, second.RegistryEntryCount);
        Assert.Equal("keep", File.ReadAllText(Path.Combine(outDir, "unrelated.txt")));
        Assert.Equal(templateBytes, File.ReadAllBytes(template));
        Assert.True(File.Exists(target));
    }

    [Fact]
    public void RegistryFromFolder_ScansContentRoot_UpdatesInPlaceAndRejectsBadInputs()
    {
        using var ws = new TempWorkspace();
        var contentRoot = Path.Combine(ws.Root, "pack-root", "FortniteGame", "Content");
        var characters = Path.Combine(contentRoot, "Athena", "Items", "Cosmetics", "Characters");
        var dances = Path.Combine(contentRoot, "Athena", "Items", "Cosmetics", "Dances");
        WriteTemplateAt(Path.Combine(characters, "CID_Scan.uasset"), "AthenaCharacterItemDefinition");
        WriteTemplateAt(Path.Combine(dances, "EID_Scan.uasset"), "AthenaDanceItemDefinition", splitExports: true);
        WriteTemplateAt(Path.Combine(characters, "CP_Scan_Body.uasset"), "CustomCharacterPart");
        var registry = Path.Combine(ws.Root, "registry", "AssetRegistry.bin");

        var first = CustomItemPackService.BuildRegistryFromFolder(Path.Combine(ws.Root, "pack-root"), registry);

        Assert.Equal(3, first.ScannedAssetCount);
        Assert.Equal(3, first.AddedEntries);
        Assert.Equal(0, first.UpdatedEntries);
        Assert.Equal(3, first.TotalEntries);
        Assert.Equal(contentRoot, first.ContentRoot);
        var records = AssetRegistryBinaryService.Read(registry);
        Assert.Equal(3, records.Count);
        var cid = records.Single(record => record.AssetName == "CID_Scan");
        Assert.Equal("/Game/Athena/Items/Cosmetics/Characters/CID_Scan", cid.PackageName);
        Assert.Equal("AthenaCharacterItemDefinition", cid.AssetClass);
        Assert.Equal("AthenaCharacter", TagValue(cid, "PrimaryAssetType"));
        Assert.Equal("AthenaDanceItemDefinition", records.Single(record => record.AssetName == "EID_Scan").AssetClass);
        var search = AssetRegistrySearchService.Load(registry).Select(entry => entry.PackagePath).ToHashSet(StringComparer.OrdinalIgnoreCase);
        Assert.Contains("/Game/Athena/Items/Cosmetics/Characters/CID_Scan", search);
        Assert.Contains("/Game/Athena/Items/Cosmetics/Dances/EID_Scan", search);
        Assert.Contains("/Game/Athena/Items/Cosmetics/Characters/CP_Scan_Body", search);

        WriteTemplateAt(Path.Combine(dances, "EID_ScanTwo.uasset"), "AthenaDanceItemDefinition");
        var second = CustomItemPackService.BuildRegistryFromFolder(
            contentRoot,
            registry,
            baseRegistryPath: registry,
            overwrite: true);

        Assert.Equal(4, second.ScannedAssetCount);
        Assert.Equal(1, second.AddedEntries);
        Assert.Equal(3, second.UpdatedEntries);
        Assert.Equal(4, second.TotalEntries);
        var updatedRecords = AssetRegistryBinaryService.Read(registry);
        Assert.Equal(4, updatedRecords.Count);
        Assert.Contains(updatedRecords, record => record.AssetName == "EID_ScanTwo");

        var registryBeforeCollision = File.ReadAllBytes(registry);
        Assert.Throws<InvalidOperationException>(() => CustomItemPackService.BuildRegistryFromFolder(contentRoot, registry));
        Assert.Equal(registryBeforeCollision, File.ReadAllBytes(registry));

        var emptyDir = Path.Combine(ws.Root, "empty-content");
        Directory.CreateDirectory(emptyDir);
        Assert.Contains(
            "No .uasset files",
            Assert.Throws<InvalidOperationException>(() =>
                CustomItemPackService.BuildRegistryFromFolder(emptyDir, Path.Combine(ws.Root, "empty-registry.bin"))).Message);

        var corruptDir = Path.Combine(ws.Root, "corrupt-content");
        Directory.CreateDirectory(corruptDir);
        File.WriteAllBytes(Path.Combine(corruptDir, "Broken.uasset"), Encoding.UTF8.GetBytes("broken"));
        Assert.Throws<InvalidDataException>(() =>
            CustomItemPackService.BuildRegistryFromFolder(corruptDir, Path.Combine(ws.Root, "corrupt-registry.bin")));
    }

    [Fact]
    public void AssetRegistryBinaryService_HandlesUnicodeAndPreservesHeaderVersion_AndRejectsMalformedFiles()
    {
        using var ws = new TempWorkspace();
        var registry = Path.Combine(ws.Root, "unicode", "AssetRegistry.bin");
        var record = AssetRegistryBinaryService.CreateAssetRecord(
            "/Game/Athena/Items/Cosmetics/Characters",
            "CID_Unicode",
            "AthenaCharacterItemDefinition",
            [
                new KeyValuePair<string, string>("PrimaryAssetName", "CID_Unicode"),
                new KeyValuePair<string, string>("Größe", "Groß – ★"),
            ]);
        AssetRegistryBinaryService.Update(registry, null, [record], overwrite: false);

        var readBack = Assert.Single(AssetRegistryBinaryService.Read(registry));
        Assert.Equal(record.ObjectPath, readBack.ObjectPath);
        Assert.Equal("Groß – ★", TagValue(readBack, "Größe"));
        Assert.Equal("CID_Unicode", TagValue(readBack, "PrimaryAssetName"));
        var search = AssetRegistrySearchService.Load(registry);
        Assert.Contains(search, entry => entry.PackagePath == "/Game/Athena/Items/Cosmetics/Characters/CID_Unicode");

        // A modified base header version is preserved by an update.
        var basePath = Path.Combine(ws.Root, "versioned", "AssetRegistry.bin");
        Directory.CreateDirectory(Path.GetDirectoryName(basePath)!);
        var bytes = File.ReadAllBytes(registry);
        bytes[16] = 7;
        File.WriteAllBytes(basePath, bytes);
        var extra = AssetRegistryBinaryService.CreateAssetRecord("/Game/Extra", "Second", "DataTable");
        var updated = AssetRegistryBinaryService.Update(
            Path.Combine(ws.Root, "versioned", "out.bin"),
            basePath,
            [extra],
            overwrite: false);
        Assert.Equal("preserved-base-v7", updated.HeaderVariant);
        var updatedBytes = File.ReadAllBytes(updated.OutputPath);
        Assert.Equal(7u, BitConverter.ToUInt32(updatedBytes, 16));
        Assert.Equal(bytes.Take(16), updatedBytes.Take(16));
        Assert.Equal(2, updated.TotalEntries);

        var emptyPath = Path.Combine(ws.Root, "malformed-empty.bin");
        File.WriteAllBytes(emptyPath, []);
        Assert.Throws<InvalidDataException>(() => AssetRegistryBinaryService.Read(emptyPath));

        var truncatedPath = Path.Combine(ws.Root, "malformed-truncated.bin");
        File.WriteAllBytes(truncatedPath, new byte[20]);
        Assert.Throws<InvalidDataException>(() => AssetRegistryBinaryService.Read(truncatedPath));

        var badOffsetPath = Path.Combine(ws.Root, "malformed-offset.bin");
        var badHeader = new byte[32];
        Array.Copy(bytes, badHeader, 16);
        BitConverter.GetBytes(6u).CopyTo(badHeader, 16);
        BitConverter.GetBytes(999_999L).CopyTo(badHeader, 20);
        BitConverter.GetBytes(1u).CopyTo(badHeader, 28);
        File.WriteAllBytes(badOffsetPath, badHeader);
        Assert.Throws<InvalidDataException>(() => AssetRegistryBinaryService.Read(badOffsetPath));

        var corruptPath = Path.Combine(ws.Root, "malformed-index.bin");
        var corrupt = File.ReadAllBytes(registry);
        // First entry starts at 0x20 with a string-table index; point it far outside the table.
        BitConverter.GetBytes(0xFFFFu).CopyTo(corrupt, 32);
        File.WriteAllBytes(corruptPath, corrupt);
        Assert.Throws<InvalidDataException>(() => AssetRegistryBinaryService.Read(corruptPath));

        Assert.Throws<FileNotFoundException>(() => AssetRegistryBinaryService.Read(Path.Combine(ws.Root, "does-not-exist.bin")));
    }

    private static void WriteTemplateAt(string path, string className, bool splitExports = false)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var stem = Path.GetFileNameWithoutExtension(path);
        var asset = NewAsset(splitExports);
        AddImport(asset, "/Script/CoreUObject", "Package", null, "/Script/Engine");
        AddImport(asset, "/Script/CoreUObject", "Class", FPackageIndex.FromImport(0), className);
        var export = new NormalExport
        {
            Asset = asset,
            Extras = Array.Empty<byte>(),
            ObjectName = new FName(asset, stem),
            ClassIndex = FPackageIndex.FromImport(1),
            OuterIndex = FPackageIndex.FromRawIndex(0),
            Data = [],
        };
        asset.Exports = [export];
        foreach (var name in new[] { "None", className, stem })
        {
            asset.AddNameReference(new FString(name));
        }

        if (File.Exists(path))
        {
            File.Delete(path);
        }

        var uexp = Path.ChangeExtension(path, ".uexp");
        if (File.Exists(uexp))
        {
            File.Delete(uexp);
        }

        asset.Write(path);
    }
}
