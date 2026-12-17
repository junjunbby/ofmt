using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using OnyxStudio.Weapons.Models;
using OnyxStudio.Weapons.Services;
using UAssetAPI;
using UAssetAPI.ExportTypes;
using UAssetAPI.PropertyTypes.Objects;
using UAssetAPI.PropertyTypes.Structs;
using UAssetAPI.UnrealTypes;
using UAssetAPI.Unversioned;

namespace OnyxStudio.Tests;

public sealed class RealFixtureFactAttribute : FactAttribute
{
    public RealFixtureFactAttribute(string fileName)
    {
        var directory = Path.Combine(TestPaths.Root, "tests", "Fixtures", "real");
        if (!File.Exists(Path.Combine(directory, fileName)))
        {
            Skip = $"Optional drop-in fixture '{fileName}' is not in tests/Fixtures/real; skipped. The drop-in theory runs it automatically once the file is present.";
        }
    }
}

public sealed class RoundDTests
{
    private static string RealFixtureDirectory => Path.Combine(TestPaths.Root, "tests", "Fixtures", "real");
    private static string RealZenFixturePath => Path.Combine(RealFixtureDirectory, "WID_Pistol_HandCannon_Athena_SR_Ore_T03.uasset");

    public static IEnumerable<object[]> RealFixtureFiles()
    {
        if (!Directory.Exists(RealFixtureDirectory)) yield break;
        foreach (var file in Directory.EnumerateFiles(RealFixtureDirectory, "*.uasset").OrderBy(path => path, StringComparer.OrdinalIgnoreCase))
        {
            yield return [Path.GetFileName(file)];
        }
    }

    private static IEnumerable<UAssetTreeNode> Flatten(IEnumerable<UAssetTreeNode> nodes)
    {
        foreach (var node in nodes)
        {
            yield return node;
            foreach (var child in Flatten(node.Children))
            {
                yield return child;
            }
        }
    }

    private static IEnumerable<ItemPropertyNode> Flatten(IEnumerable<ItemPropertyNode> nodes)
    {
        foreach (var node in nodes)
        {
            yield return node;
            foreach (var child in Flatten(node.Children))
            {
                yield return child;
            }
        }
    }

    private static string AllTreeText(UAssetWorkbench workbench)
    {
        var text = new StringBuilder();
        for (var exportIndex = 0; exportIndex < workbench.ExportCount; exportIndex++)
        {
            foreach (var node in Flatten(workbench.BuildExportTree(exportIndex)))
            {
                text.Append(node.Path).Append('|')
                    .Append(node.Name).Append('|')
                    .Append(node.Type).Append('|')
                    .Append(node.Value).Append('\n');
            }
        }
        return text.ToString();
    }

    private sealed class TempDirectory : IDisposable
    {
        public TempDirectory()
        {
            Root = TestPaths.NewOutput("roundd");
            Directory.CreateDirectory(Root);
        }

        public string Root { get; }

        public void Dispose()
        {
            try
            {
                if (Directory.Exists(Root)) Directory.Delete(Root, recursive: true);
            }
            catch (IOException)
            {
            }
            catch (UnauthorizedAccessException)
            {
            }
        }
    }

    [Fact]
    public void RealZenFixture_OpensListsPropertiesAndRoundTripsByteIdentical()
    {
        Assert.True(File.Exists(RealZenFixturePath), "Missing real fixture: " + RealZenFixturePath);
        var sourceBytes = File.ReadAllBytes(RealZenFixturePath);
        Assert.Equal(4612, sourceBytes.Length);
        Assert.Equal(new byte[] { 0x00, 0x00, 0x00, 0x00, 0xB1, 0x0B, 0x00, 0x00, 0x36, 0x00, 0x00, 0x00 }, sourceBytes[..12]);

        var workbench = UAssetWorkbench.Open(RealZenFixturePath);
        Assert.True(workbench.IsZenIoStore);
        Assert.True(workbench.IsZenRawMode);
        Assert.Contains("Zen-IoStore-Asset erkannt", workbench.ContainerFormat);
        Assert.Equal(55, workbench.NameCount);
        Assert.Equal(1, workbench.ExportCount);

        var header = workbench.ReadHeaderFields();
        Assert.Contains(header, field => field.Label == "Name map entries" && field.Value == "55");
        Assert.Contains(header, field => field.Label == "Package name (summary)" && field.Value == "/Game/Athena/Items/Weapons/WID_Pistol_HandCannon_Athena_SR_Ore_T03");
        Assert.Contains(header, field => field.Label == "Raw mode note" && field.Value.Contains(".usmap"));

        var tree = workbench.BuildExportTree(0);
        var flat = Flatten(tree).ToList();
        var rawNode = flat.First(node => node.Type == "RawExport");
        Assert.False(rawNode.Editable);
        Assert.Contains("Raw binary export", rawNode.Hint);
        Assert.NotEmpty(rawNode.Children);

        var hexParent = flat.First(node => node.Path == "Raw/HexPreview");
        Assert.Equal("Hex dump", hexParent.Type);
        Assert.NotEmpty(hexParent.Children);
        Assert.StartsWith("0000: ", hexParent.Children[0].Value);
        Assert.Equal("Hex bytes", hexParent.Children[0].Type);
        Assert.Matches("^0000: [0-9A-F]{2} ", hexParent.Children[0].Value);

        var headerNode = flat.First(node => node.Type == "FUnversionedHeader");
        Assert.Null(ZenPackage.InspectUnversionedHeader(workbench.ZenPackage!.ExportBlobs[0]).Error);
        Assert.Equal(11, ZenPackage.InspectUnversionedHeader(workbench.ZenPackage!.ExportBlobs[0]).FragmentCount);
        Assert.Equal(19, ZenPackage.InspectUnversionedHeader(workbench.ZenPackage!.ExportBlobs[0]).PresentSchemaIndices.Count);
        Assert.Equal(22, ZenPackage.InspectUnversionedHeader(workbench.ZenPackage!.ExportBlobs[0]).ValuesOffset);
        Assert.Contains("19 schema propert", headerNode.Value);
        Assert.Contains("values at offset 22", headerNode.Value);

        var treeText = AllTreeText(workbench);
        Assert.Contains("DamageSource", treeText);
        Assert.Contains("AlwaysCountForCollectionQuestItem", treeText);
        Assert.Contains("HandCannonLegendary", treeText);
        Assert.Contains("Gameplay.DamageSource.Weapon", treeText);
        Assert.Contains("Item.Trait.AlwaysCountForCollectionQuest", treeText);
        Assert.Contains("Item.Weapon.Ranged.Pistol.HandCannon", treeText);
        Assert.Contains("Hand Cannon", treeText);
        Assert.Contains("Name references", treeText);
        Assert.Contains("Embedded strings", treeText);
        Assert.Contains("Hex dump", treeText);

        // The Properties/Item Studio path must expose the same raw tree instead of refusing the asset.
        var rawPropertyTree = ItemJsonService.ReadPropertyTree(RealZenFixturePath);
        var rawPropertyFlat = Flatten(rawPropertyTree).ToList();
        Assert.Contains(rawPropertyFlat, node => node.Type == "RawExport" && !node.Editable);
        Assert.Contains(rawPropertyFlat, node => node.Type == "FUnversionedHeader");
        Assert.Contains(rawPropertyFlat, node => node.Type == "Hex dump" && node.Children.Count > 0);
        var rawPropertyText = string.Join('\n', rawPropertyFlat.Select(node => $"{node.Name}|{node.Type}|{node.DisplayValue}|{node.RawValue}"));
        Assert.Contains("DamageSource", rawPropertyText);
        Assert.Contains("AlwaysCountForCollectionQuestItem", rawPropertyText);
        Assert.Contains("HandCannonLegendary", rawPropertyText);

        // Filtering finds the game-play tags and raw names through the raw fallback tree.
        var filtered = workbench.BuildExportTree(0, "AlwaysCountForCollectionQuest");
        Assert.NotEmpty(Flatten(filtered));
        var filteredNames = workbench.BuildExportTree(0, "HandCannonLegendary");
        Assert.NotEmpty(Flatten(filteredNames));

        using var temp = new TempDirectory();
        var savedPath = Path.Combine(temp.Root, "WID Copy.uasset");
        var result = workbench.SaveBinary(savedPath, splitExports: false);
        Assert.Contains("Zen-IoStore", result.Summary);
        Assert.Equal(sourceBytes, File.ReadAllBytes(savedPath));

        // The binary writer itself must reproduce the original package byte for byte.
        var zen = workbench.ZenPackage!;
        var rebuilt = zen.Rebuild(zen.Names, zen.ExportBlobs);
        Assert.Equal(sourceBytes, rebuilt);
    }

    [Theory]
    [MemberData(nameof(RealFixtureFiles))]
    public void DropInRealFixtures_AllOpenAndRoundTripByteIdentical(string fileName)
    {
        var path = Path.Combine(RealFixtureDirectory, fileName);
        Assert.True(File.Exists(path), "Real fixture disappeared: " + path);
        var baseline = UAssetRoundTripGuard.Capture(path);
        var workbench = UAssetWorkbench.Open(path);
        Assert.NotEmpty(workbench.ReadNameMap());
        Assert.True(workbench.ExportCount > 0, "No exports were found in " + fileName);

        for (var exportIndex = 0; exportIndex < workbench.ExportCount; exportIndex++)
        {
            Assert.NotEmpty(workbench.BuildExportTree(exportIndex));
        }

        using var temp = new TempDirectory();
        var savedPath = Path.Combine(temp.Root, "DropInCopy.uasset");
        workbench.SaveBinary(savedPath, splitExports: baseline.ContainsKey(".uexp"));
        var saved = UAssetRoundTripGuard.Capture(savedPath);
        Assert.Equal(baseline.Count, saved.Count);
        foreach (var (extension, expected) in baseline)
        {
            Assert.True(saved.ContainsKey(extension), $"Saved drop-in copy is missing {extension} for {fileName}.");
            Assert.Equal(expected, saved[extension]);
        }
    }

    [RealFixtureFact("ObjectPivotPoint.uasset")]
    public void LegacyDropInFixture_ObjectPivotPoint_IsSkippedWhenMissingOrRoundTripsWhenPresent()
    {
        var path = Path.Combine(RealFixtureDirectory, "ObjectPivotPoint.uasset");
        var source = File.ReadAllBytes(path);
        Assert.Equal(111555, source.Length);
        Assert.Equal("f4c2213a6bd1aaf89d6c797f01841e7465d2a91ec4defbf41a9fcc6369f30351", Convert.ToHexString(SHA256.HashData(source)).ToLowerInvariant());
        Assert.True(source.Length >= 4 && source[0] == 0xC1 && source[1] == 0x83 && source[2] == 0x2A && source[3] == 0x9E);
        var baseline = UAssetRoundTripGuard.Capture(path);
        Assert.Single(baseline);
        Assert.True(baseline.ContainsKey(".uasset"));
        var workbench = UAssetWorkbench.Open(path);
        Assert.False(workbench.IsZenIoStore);
        Assert.False(workbench.IsRawMode);
        Assert.False(workbench.IsLegacyRawMode);
        Assert.Equal(EngineVersion.VER_UE4_26, workbench.DetectedEngineVersion);
        Assert.Equal(46, workbench.NameCount);
        Assert.Equal(9, workbench.ImportCount);
        Assert.Equal(8, workbench.ExportCount);

        var header = workbench.ReadHeaderFields();
        Assert.Contains(header, field => field.Label == "Detected engine" && field.Value == "UE 4.26");
        Assert.Contains(header, field => field.Label == "Legacy file version" && field.Value == "-7");
        Assert.Contains(header, field => field.Label == "Object version UE4" && field.Value == "521");
        Assert.Contains(header, field => field.Label == "Has unversioned properties" && field.Value == "False");
        Assert.Contains(header, field => field.Label == "Name map entries" && field.Value == "46");
        Assert.Contains(header, field => field.Label == "Imports" && field.Value == "9");
        Assert.Contains(header, field => field.Label == "Exports" && field.Value == "8");
        Assert.Contains(header, field => field.Label == "SHA-256" && field.Value == "f4c2213a6bd1aaf89d6c797f01841e7465d2a91ec4defbf41a9fcc6369f30351");

        var names = workbench.ReadNameMap();
        Assert.Equal(46, names.Count);
        foreach (var expectedName in new[]
                 {
                     "ObjectPivotPoint", "MaterialFunction", "MaterialExpressionEditorX", "MaterialExpressionConstant3Vector",
                     "MaterialExpressionFunctionOutput", "MaterialExpressionTransformPosition", "SceneThumbnailInfoWithPrimitive",
                     "TRANSFORMPOSSOURCE_World", "Mesh Particle Pivot Location",
                     "/Engine/Functions/Engine_MaterialFunctions02/WorldPositionOffset/ObjectPivotPoint",
                 })
        {
            Assert.Contains(names, entry => entry.Value == expectedName);
        }

        var imports = workbench.ReadImports();
        Assert.Equal(9, imports.Count);
        Assert.Contains(imports, import => import.ClassName == "Class" && import.ObjectName == "MaterialFunction");
        Assert.Contains(imports, import => import.ObjectName == "SceneThumbnailInfoWithPrimitive" && import.PackageName == "/Script/UnrealEd");
        Assert.Contains(imports, import => import.ClassName == "Package" && import.ObjectName == "/Script/Engine");

        var exports = workbench.ReadExports();
        Assert.Equal(8, exports.Count);
        var function = exports.Single(entry => entry.ObjectName == "ObjectPivotPoint");
        Assert.Equal("MaterialFunction", function.ClassName);
        Assert.Equal(4, function.PropertyCount);
        var meta = exports.Single(entry => entry.ObjectName == "PackageMetaData");
        Assert.Equal("MetaData", meta.ClassName);
        Assert.Equal(0, meta.PropertyCount);
        Assert.Equal("MetaDataExport", meta.Kind);
        var thumbnail = exports.Single(entry => entry.ObjectName == "SceneThumbnailInfoWithPrimitive_0");
        Assert.Equal("SceneThumbnailInfoWithPrimitive", thumbnail.ClassName);
        Assert.Equal(0, thumbnail.PropertyCount);
        Assert.Equal("NormalExport", thumbnail.Kind);

        for (var exportIndex = 0; exportIndex < workbench.ExportCount; exportIndex++)
        {
            Assert.NotEmpty(workbench.BuildExportTree(exportIndex));
        }

        var export0 = Flatten(workbench.BuildExportTree(0)).ToList();
        Assert.Contains(export0, node => node.Name == "MaterialExpressionEditorX" && node.Type == "Int" && node.Value == "-128");
        Assert.Contains(export0, node => node.Name == "MaterialExpressionEditorY" && node.Type == "Int" && node.Value == "432");
        Assert.Contains(export0, node => node.Name == "Function" && node.Value.Contains("ObjectPivotPoint", StringComparison.Ordinal));

        var export2 = Flatten(workbench.BuildExportTree(2)).ToList();
        Assert.Contains(export2, node => node.Name == "OutputName" && node.Type == "Name" && node.Value == "Mesh Particle Pivot Location");
        Assert.Contains(export2, node => node.Name == "Description" && node.Value == "Returns the object's pivot point in world space. This only works with the vertex shader.");
        Assert.Contains(export2, node => node.Name == "bLastPreviewed" && node.Type == "Bool" && node.Value == "true");

        var export3 = Flatten(workbench.BuildExportTree(3)).ToList();
        Assert.Contains(export3, node => node.Name == "TransformType" && node.Type.Contains("EMaterialPositionTransformSource", StringComparison.Ordinal)
            && node.Value.Contains("TRANSFORMPOSSOURCE_World", StringComparison.Ordinal));

        var export5 = Flatten(workbench.BuildExportTree(5)).ToList();
        var expressions = export5.Single(node => node.Name == "FunctionExpressions");
        Assert.Equal("Array · ObjectProperty", expressions.Type);
        Assert.Equal("5 element(s)", expressions.Value);
        Assert.Contains(expressions.Children, node => node.Name == "0" && node.Value.Contains("MaterialExpressionFunctionOutput_0", StringComparison.Ordinal));
        Assert.Contains(export5, node => node.Name == "CombinedOutputTypes" && node.Type == "UInt32" && node.Value == "15");
        Assert.Contains(export5, node => node.Name == "ThumbnailInfo" && node.Value.Contains("SceneThumbnailInfoWithPrimitive_0", StringComparison.Ordinal));

        // Propertyless exports (MetaDataExport and NormalExport) must stay visible instead of showing an empty tree.
        var metaPlaceholder = Assert.Single(workbench.BuildExportTree(6));
        Assert.Equal("Export", metaPlaceholder.Path);
        Assert.Equal("PackageMetaData", metaPlaceholder.Name);
        Assert.Equal("MetaData", metaPlaceholder.Type);
        Assert.StartsWith("0 properties", metaPlaceholder.Value, StringComparison.Ordinal);
        Assert.False(metaPlaceholder.Editable);
        var thumbnailPlaceholder = Assert.Single(workbench.BuildExportTree(7));
        Assert.Equal("Export", thumbnailPlaceholder.Path);
        Assert.Equal("SceneThumbnailInfoWithPrimitive_0", thumbnailPlaceholder.Name);
        Assert.Equal("SceneThumbnailInfoWithPrimitive", thumbnailPlaceholder.Type);
        Assert.StartsWith("0 properties", thumbnailPlaceholder.Value, StringComparison.Ordinal);
        Assert.False(thumbnailPlaceholder.Editable);

        var treeText = AllTreeText(workbench);
        Assert.Contains("MaterialExpressionEditorX", treeText);
        Assert.Contains("Mesh Particle Pivot Location", treeText);
        Assert.Contains("TRANSFORMPOSSOURCE_World", treeText);
        Assert.Contains("FunctionExpressions", treeText);
        Assert.Contains("CombinedOutputTypes", treeText);
        Assert.Contains("0 properties", treeText);
        Assert.DoesNotContain("RawExport", treeText);

        // The CLI/Item Studio property-tree path reads typed versioned properties for legacy assets.
        var propertyTree = ItemJsonService.ReadPropertyTree(path);
        var propertyFlat = Flatten(propertyTree).ToList();
        Assert.Contains(propertyFlat, node => node.Name == "MaterialExpressionEditorX" && node.DisplayValue == "-128");
        Assert.Contains(propertyFlat, node => node.Name == "Function" && node.DisplayValue.Contains("ObjectPivotPoint", StringComparison.Ordinal));
        Assert.DoesNotContain(propertyFlat, node => node.Type == "RawExport");

        using var temp = new TempDirectory();
        var savedPath = Path.Combine(temp.Root, "ObjectPivotPointCopy.uasset");
        var result = workbench.SaveBinary(savedPath, splitExports: baseline.ContainsKey(".uexp"));
        Assert.Contains("Saved", result.Summary);
        Assert.Contains("Legacy", result.Summary);
        var saved = UAssetRoundTripGuard.Capture(savedPath);
        Assert.Equal(baseline.Count, saved.Count);
        foreach (var (extension, expected) in baseline)
        {
            Assert.True(saved.ContainsKey(extension), $"Saved ObjectPivotPoint copy is missing {extension}.");
            Assert.Equal(expected, saved[extension]);
        }
        Assert.Equal(source, File.ReadAllBytes(savedPath));
    }

    [Fact]
    public void SyntheticLegacyUe426Fixture_HasMagicVersionedPropertiesAndByteExactRoundTrip()
    {
        using var temp = new TempDirectory();
        var path = RealisticFixtureFactory.CreateRichTableFixture(temp.Root, "LegacySynthetic.uasset");
        var source = File.ReadAllBytes(path);
        Assert.True(source.Length > 64);
        Assert.Equal(new byte[] { 0xC1, 0x83, 0x2A, 0x9E }, source[..4]);

        var workbench = UAssetWorkbench.Open(path, EngineVersion.VER_UE4_26, null, RealisticFixtureFactory.MapOverrides);
        Assert.False(workbench.IsZenIoStore);
        Assert.False(workbench.IsZenRawMode);
        Assert.Equal(EngineVersion.VER_UE4_26, workbench.DetectedEngineVersion);
        var asset = workbench.Asset;
        Assert.False(asset.HasUnversionedProperties);
        Assert.True((int)asset.ObjectVersion >= 500, "Expected UE4.26 object version, got " + asset.ObjectVersion);
        Assert.Contains(workbench.ReadHeaderFields(), field => field.Label == "Has unversioned properties" && field.Value == "False");
        Assert.Contains(workbench.ReadHeaderFields(), field => field.Label == "Legacy file version");
        Assert.Equal(1, workbench.ExportCount);

        var tableExport = asset.Exports.OfType<DataTableExport>().Single();
        Assert.Single(tableExport.Table.Data);
        var row = tableExport.Table.Data[0];
        Assert.Equal(RealisticFixtureFactory.RowName, row.Name.ToString());
        Assert.Contains(row.Value, property => property is StructPropertyData { Name: not null } s && s.Name.ToString() == "Stats");
        Assert.Contains(row.Value, property => property is MapPropertyData { Name: not null } m && m.Name.ToString() == "OnyxTracks");
        Assert.Contains(row.Value, property => property is SoftObjectPathPropertyData { Name: not null } s && s.Name.ToString() == "SoftTarget");
        Assert.Contains(row.Value, property => property is TextPropertyData { Name: not null } t && t.Name.ToString() == "TableLabel");
        var treeText = AllTreeText(workbench);
        Assert.Contains("Damage", treeText);
        Assert.Contains("25.5", treeText);
        Assert.Contains("SoftTarget", treeText);
        Assert.Contains("TableLabel", treeText);

        using var outDir = new TempDirectory();
        var savedPath = Path.Combine(outDir.Root, "LegacyRoundTrip.uasset");
        var result = workbench.SaveBinary(savedPath, splitExports: false);
        Assert.Contains("Legacy", workbench.ContainerFormat);
        var saved = File.ReadAllBytes(savedPath);
        Assert.Equal(new byte[] { 0xC1, 0x83, 0x2A, 0x9E }, saved[..4]);
        Assert.Equal(source, saved);
        Assert.Contains("Saved", result.Summary);

        var reopened = UAssetWorkbench.Open(savedPath, EngineVersion.VER_UE4_26, null, RealisticFixtureFactory.MapOverrides);
        Assert.Equal("25.5", Flatten(reopened.BuildExportTree(0)).First(node => node.Name == "Damage").Value);
        Assert.Contains("Text", Flatten(reopened.BuildExportTree(0)).First(node => node.Name == "TableLabel").Type);
    }

    [Fact]
    public void TruncatedAndCorruptRealZenFiles_FailCleanlyWithoutCrashOrHang()
    {
        var source = File.ReadAllBytes(RealZenFixturePath);
        using var temp = new TempDirectory();
        foreach (var length in new[] { 1, 16, 33, 64, 128, 512, 1024, 2400, 2992, 2993, 3500, 4611 })
        {
            var cut = Path.Combine(temp.Root, $"truncated-{length}.uasset");
            File.WriteAllBytes(cut, source[..length]);
            var exception = Record.Exception(() => UAssetWorkbench.Open(cut));
            Assert.NotNull(exception);
            Assert.True(exception is InvalidDataException or InvalidOperationException or FileNotFoundException,
                $"Truncated Zen fixture ({length} bytes) threw {exception.GetType().Name}: {exception.Message}");
            Assert.Contains("uasset", exception.Message, StringComparison.OrdinalIgnoreCase);
        }

        // Flip bytes in the Zen header area: opening must either succeed or fail with an
        // actionable InvalidDataException, never an index/overflow crash.
        foreach (var offset in new[] { 4, 8, 20, 24, 52, 625, 2464, 2672, 2993, 4550 })
        {
            var mutated = (byte[])source.Clone();
            mutated[offset] ^= 0x5A;
            var path = Path.Combine(temp.Root, $"mutated-{offset}.uasset");
            File.WriteAllBytes(path, mutated);
            var exception = Record.Exception(() =>
            {
                var workbench = UAssetWorkbench.Open(path);
                for (var i = 0; i < workbench.ExportCount; i++) workbench.BuildExportTree(i);
            });
            if (exception is not null)
            {
                Assert.True(exception is InvalidDataException or InvalidOperationException,
                    $"Mutated Zen offset {offset} threw {exception.GetType().Name}: {exception.Message}");
            }
        }
    }

    [Fact]
    public void RawUnversionedHeaderInspection_HandlesTruncatedBlocksAndReadableFallbacks()
    {
        // No end fragment.
        var truncated = ZenPackage.InspectUnversionedHeader([0x10, 0x04, 0x02, 0x02]);
        Assert.NotNull(truncated.Error);
        Assert.Contains("no end fragment", truncated.Error);

        // Zero mask that points past the export end.
        // Fragment: skip 0, value 2, has zero mask, is last -> 0x80 | (2 << 9) | 0x100 = 0x4C0? 0x100+0x400+0x80 = 0x580.
        var zeroMask = ZenPackage.InspectUnversionedHeader([0x80, 0x05]);
        Assert.NotNull(zeroMask.Error);
        Assert.Contains("zero mask", zeroMask.Error);
        Assert.Equal([0, 1], zeroMask.PresentSchemaIndices);

        var empty = ZenPackage.InspectUnversionedHeader([]);
        Assert.NotNull(empty.Error);

        var blob = File.ReadAllBytes(RealZenFixturePath);
        var zenPacket = ZenPackage.TryParse(blob, out var parseError);
        Assert.NotNull(zenPacket);
        Assert.Null(parseError);
        var export = zenPacket!.ExportBlobs[0];
        var info = ZenPackage.InspectUnversionedHeader(export);
        Assert.Null(info.Error);
        Assert.Equal(19, info.PresentSchemaIndices.Count);
        Assert.Contains(16, info.PresentSchemaIndices);
        Assert.Equal(info.PresentSchemaIndices.Count, info.PresentSchemaIndices.Distinct().Count());

        var refs = ZenPackage.FindRawNameReferences(export, zenPacket.Names);
        Assert.Contains(refs, r => r.Name == "Gameplay.DamageSource.Weapon");
        Assert.Contains(refs, r => r.Name == "Item.Trait.AlwaysCountForCollectionQuest");
        Assert.Contains(refs, r => r.Name == "Item.Weapon.Ranged.Pistol.HandCannon");
        Assert.Contains(refs, r => r.Name == "Legendary");

        var strings = ZenPackage.ExtractRawStrings(export);
        Assert.Contains(strings, s => s.Text.Contains("Hand Cannon", StringComparison.Ordinal));
    }

    private static void WriteLegacyUnversionedUsmap(string path)
    {
        var names = new[] { "UnversionedLegacyItemDefinition", "Value", "Label" };
        int IndexOf(string name) => Array.IndexOf(names, name);
        using var payload = new MemoryStream();
        using (var writer = new BinaryWriter(payload, Encoding.ASCII, leaveOpen: true))
        {
            writer.Write(names.Length);
            foreach (var name in names)
            {
                var bytes = Encoding.ASCII.GetBytes(name);
                writer.Write((byte)bytes.Length);
                writer.Write(bytes);
            }

            writer.Write(0); // enums
            writer.Write(1); // schemas
            writer.Write(IndexOf("UnversionedLegacyItemDefinition"));
            writer.Write(-1); // no super
            writer.Write((ushort)2);
            writer.Write((ushort)2);
            foreach (var (propertyName, propertyType) in new[] { ("Value", EPropertyType.IntProperty), ("Label", EPropertyType.StrProperty) })
            {
                writer.Write((ushort)Array.IndexOf(new[] { "Value", "Label" }, propertyName));
                writer.Write((byte)1);
                writer.Write(IndexOf(propertyName));
                writer.Write((byte)propertyType);
            }
        }

        var bytesPayload = payload.ToArray();
        using var stream = File.Create(path);
        using var header = new BinaryWriter(stream, Encoding.ASCII, leaveOpen: true);
        header.Write((ushort)0x30C4);
        header.Write((byte)UsmapVersion.Initial);
        header.Write((byte)ECompressionMethod.None);
        header.Write((uint)bytesPayload.Length);
        header.Write((uint)bytesPayload.Length);
        header.Write(bytesPayload);
    }

    private static string CreateLegacyUnversionedFixture(string directory)
    {
        Directory.CreateDirectory(directory);
        var usmapPath = Path.Combine(directory, "legacy-unversioned.usmap");
        WriteLegacyUnversionedUsmap(usmapPath);
        var mappings = new Usmap(usmapPath);
        var asset = new UAsset(EngineVersion.VER_UE4_26, mappings)
        {
            LegacyFileVersion = -7,
            PackageFlags = EPackageFlags.PKG_UnversionedProperties | EPackageFlags.PKG_Cooked,
            FolderName = new FString("/Game/Test/UnversionedLegacy"),
            Info = "synthetic legacy unversioned fixture",
        };
        asset.ClearNameIndexList();
        var flags = System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance;
        typeof(UAsset).GetField("AdditionalPackagesToCook", flags)?.SetValue(asset, new List<FString>());
        typeof(UAsset).GetField("doWeHaveAssetRegistryData", flags)?.SetValue(asset, false);
        typeof(UAsset).GetField("doWeHaveWorldTileInfo", flags)?.SetValue(asset, false);
        asset.AdditionalFiles = Array.Empty<byte>();
        asset.Generations = [new FGenerationInfo(0, 0)];
        asset.ChunkIDs = Array.Empty<int>();
        asset.UseSeparateBulkDataFiles = false;
        foreach (var name in new[] { "UnversionedLegacyItemDefinition", "Value", "Label", "TestUnversionedExport", "/Game/Test/UnversionedLegacy", "None" })
        {
            asset.AddNameReference(new FString(name), true, true);
        }

        var classImport = new Import("None", "Class", FPackageIndex.FromRawIndex(0), "UnversionedLegacyItemDefinition", false, asset)
        {
            PackageName = new FName(asset, "None"),
        };
        asset.Imports = [classImport];
        var ancestry = new AncestryInfo();
        ancestry.SetAsParent(new FName(asset, "UnversionedLegacyItemDefinition"), null);
        var export = new NormalExport
        {
            Asset = asset,
            Extras = [],
            ObjectName = new FName(asset, "TestUnversionedExport"),
            ClassIndex = FPackageIndex.FromImport(0),
            OuterIndex = FPackageIndex.FromRawIndex(0),
            SuperIndex = FPackageIndex.FromRawIndex(0),
            TemplateIndex = FPackageIndex.FromRawIndex(0),
            ObjectFlags = EObjectFlags.RF_Public,
            Data =
            [
                new IntPropertyData(new FName(asset, "Value")) { Value = 42, Ancestry = ancestry },
                new StrPropertyData(new FName(asset, "Label")) { Value = new FString("Legacy unversioned"), Ancestry = ancestry },
            ],
        };
        asset.Exports = [export];
        var assetPath = Path.Combine(directory, "LegacyUnversioned.uasset");
        asset.Write(assetPath);
        return assetPath;
    }

    [Fact]
    public void LegacyUnversionedAsset_WithMappingsReadsProperties_AndWithoutMappingsFallsBackToVisibleRawTree()
    {
        using var temp = new TempDirectory();
        var assetPath = CreateLegacyUnversionedFixture(temp.Root);
        var usmapPath = Path.Combine(temp.Root, "legacy-unversioned.usmap");
        var bytes = File.ReadAllBytes(assetPath);
        Assert.Equal(new byte[] { 0xC1, 0x83, 0x2A, 0x9E }, bytes[..4]);

        var withMappings = UAssetWorkbench.Open(assetPath, EngineVersion.VER_UE4_26, usmapPath);
        Assert.True(withMappings.Asset.HasUnversionedProperties);
        Assert.False(withMappings.IsRawMode);
        var mappedTree = Flatten(withMappings.BuildExportTree(0)).ToList();
        Assert.Equal("42", mappedTree.First(node => node.Name == "Value").Value);
        Assert.Equal("Legacy unversioned", mappedTree.First(node => node.Name == "Label").Value);

        var raw = UAssetWorkbench.Open(assetPath, EngineVersion.VER_UE4_26);
        Assert.True(raw.IsLegacyRawMode);
        Assert.True(raw.IsRawMode);
        Assert.False(raw.IsZenRawMode);
        Assert.Contains(raw.ReadHeaderFields(), field => field.Label == "Raw mode note" && field.Value.Contains(".usmap"));
        var rawTree = Flatten(raw.BuildExportTree(0)).ToList();
        Assert.Contains(rawTree, node => node.Type == "RawExport" && !node.Editable);
        Assert.Contains(rawTree, node => node.Type == "FUnversionedHeader" && node.Value.Contains("schema propert"));
        var rawText = AllTreeText(raw);
        Assert.Contains("UnversionedLegacyItemDefinition", rawText);
        Assert.Contains("TestUnversionedExport", rawText);
        Assert.Contains("Legacy unversioned", rawText);

        var savedPath = Path.Combine(temp.Root, "out", "LegacyUnversionedCopy.uasset");
        raw.SaveBinary(savedPath, splitExports: false);
        Assert.Equal(bytes, File.ReadAllBytes(savedPath));

        // Item Studio / CLI path must also honour mappings for legacy unversioned assets and
        // report the missing mapping clearly instead of silently returning raw exports.
        var propertyTree = ItemJsonService.ReadPropertyTree(assetPath, usmapPath, EngineVersion.VER_UE4_26);
        Assert.Contains(propertyTree, node => node.Name == "Value" && node.RawValue == "42");
        var rawPropertyTree = ItemJsonService.ReadPropertyTree(assetPath, null, EngineVersion.VER_UE4_26);
        var rawPropertyFlat = Flatten(rawPropertyTree).ToList();
        Assert.Contains(rawPropertyFlat, node => node.Type == "RawExport" && !node.Editable);
        Assert.Contains(rawPropertyFlat, node => node.Type == "FUnversionedHeader");
        var rawPropertyText = string.Join('\n', rawPropertyFlat.Select(node => $"{node.Name}|{node.Type}|{node.DisplayValue}|{node.RawValue}"));
        Assert.Contains("UnversionedLegacyItemDefinition", rawPropertyText);
        Assert.Contains("Legacy unversioned", rawPropertyText);
    }

    [Fact]
    public void CorruptLegacyExport_IsReportedClearlyInsteadOfSilentlyBecomingRawExport()
    {
        using var temp = new TempDirectory();
        var path = RealisticFixtureFactory.CreateRichTableFixture(temp.Root, "CorruptExport.uasset");
        var probe = UAssetWorkbench.Open(path, EngineVersion.VER_UE4_26, null, RealisticFixtureFactory.MapOverrides);
        var serialOffset = probe.Asset.Exports.OfType<DataTableExport>().Single().SerialOffset;
        var bytes = File.ReadAllBytes(path);
        var sawClearError = false;
        for (var delta = 0; delta < 80 && !sawClearError; delta++)
        {
            var mutated = (byte[])bytes.Clone();
            var at = (int)serialOffset + delta;
            if (at < 0 || at >= mutated.Length) break;
            mutated[at] ^= 0xFF;
            var mutatedPath = Path.Combine(temp.Root, "mutated", $"CorruptExport-{delta}.uasset");
            Directory.CreateDirectory(Path.GetDirectoryName(mutatedPath)!);
            File.WriteAllBytes(mutatedPath, mutated);
            try
            {
                var opened = UAssetWorkbench.Open(mutatedPath, EngineVersion.VER_UE4_26, null, RealisticFixtureFactory.MapOverrides);
                foreach (var export in opened.Asset.Exports)
                {
                    Assert.IsNotType<RawExport>(export);
                }
            }
            catch (InvalidDataException exception) when (exception.Message.Contains("could not be decoded", StringComparison.OrdinalIgnoreCase))
            {
                Assert.Contains("Could not read", exception.Message);
                Assert.Contains("raw bytes", exception.Message);
                Assert.Contains("CorruptExport-", exception.Message);
                Assert.Contains("offset", exception.Message);
                sawClearError = true;
            }
            catch (InvalidDataException)
            {
                // Header/name-map errors are also clear failures; keep trying export payload offsets.
            }
        }

        Assert.True(sawClearError, "No export corruption triggered the raw-export fallback warning.");
    }

    [Fact]
    public void UiClickHandlersAndBindings_AreWiredStatically_AndCliSigListValidatesArguments()
    {
        var root = TestPaths.Root;
        var xamlPath = Path.Combine(root, "src", "OnyxStudio.App", "MainWindow.xaml");
        _ = System.Xml.Linq.XDocument.Load(xamlPath);
        var xaml = File.ReadAllText(xamlPath);
        var codeBehind = File.ReadAllText(Path.Combine(root, "src", "OnyxStudio.App", "MainWindow.xaml.cs"));

        var handlers = Regex.Matches(xaml, "Click=\"([A-Za-z0-9_]+)\"")
            .Select(match => match.Groups[1].Value)
            .Distinct(StringComparer.Ordinal)
            .ToList();
        Assert.NotEmpty(handlers);
        var missingHandlers = handlers
            .Where(handler => !Regex.IsMatch(codeBehind, @"\b" + Regex.Escape(handler) + @"\s*\("))
            .ToList();
        Assert.True(missingHandlers.Count == 0, "Click handlers without code-behind method: " + string.Join(", ", missingHandlers));

        var sourceFiles = Directory.EnumerateFiles(Path.Combine(root, "src"), "*.cs", SearchOption.AllDirectories)
            .Where(path => !path.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}", StringComparison.Ordinal)
                && !path.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}", StringComparison.Ordinal));
        var source = string.Join('\n', sourceFiles.Select(File.ReadAllText));
        var publicProperties = Regex.Matches(source, @"\bpublic\s+(?:static\s+|virtual\s+|override\s+|sealed\s+|new\s+|required\s+)*(?:[\w<>,\[\]\?\.\(\)]+\s+)+([A-Za-z_][A-Za-z0-9_]*)\s*(?:\{|=>)")
            .Select(match => match.Groups[1].Value)
            .ToHashSet(StringComparer.Ordinal);
        var bindings = Regex.Matches(xaml, @"\{Binding\s+([A-Za-z_][A-Za-z0-9_]*)")
            .Select(match => match.Groups[1].Value)
            .Distinct(StringComparer.Ordinal)
            .ToList();
        Assert.NotEmpty(bindings);
        var missingBindings = bindings.Where(binding => !publicProperties.Contains(binding)).ToList();
        Assert.True(missingBindings.Count == 0, "XAML bindings without a public property: " + string.Join(", ", missingBindings));

        var modCommands = File.ReadAllText(Path.Combine(root, "src", "OnyxStudio.Cli", "ModCommands.cs"));
        Assert.Contains("args.Length < 2 || args[0] != \"list\"", modCommands);

        var selfTest = File.ReadAllText(Path.Combine(root, "src", "OnyxStudio.Cli", "SelfTestCommands.cs"));
        var truncatedCheck = selfTest.IndexOf("truncated .uasset", StringComparison.Ordinal);
        var missingAssetCheck = selfTest.IndexOf("\"missing asset\"", StringComparison.Ordinal);
        var clipboardCheck = selfTest.IndexOf("\"bad clipboard\"", StringComparison.Ordinal);
        var finalReturn = selfTest.IndexOf("Empty/garbage assets, .umap, missing paths", StringComparison.Ordinal);
        Assert.True(truncatedCheck > 0 && missingAssetCheck > truncatedCheck && clipboardCheck > missingAssetCheck && finalReturn > clipboardCheck,
            "The selftest must run the missing-path/override/clipboard/usmap checks before returning its summary.");

        var itemCommands = File.ReadAllText(Path.Combine(root, "src", "OnyxStudio.Cli", "ItemCommands.cs"));
        Assert.True(Regex.Matches(itemCommands, @"HasDanglingOption\(positional").Count >= 5,
            "Property/export/import/scan/viewport commands must reject options that are missing their value.");

        var modTools = File.ReadAllText(Path.Combine(root, "src", "OnyxStudio.App", "ViewModels", "ModToolsViewModel.cs"));
        Assert.Contains("private bool _isRunningOperation;", modTools);
        Assert.Contains("if (_isRunningOperation)", modTools);
        Assert.Contains("_isRunningOperation = false;", modTools);
    }

    [Fact]
    public void SaveBinary_RejectsFolderAtOutputOrCompanion_WithoutTouchingExistingFiles()
    {
        using var temp = new TempDirectory();
        var path = RealisticFixtureFactory.CreateRichTableFixture(temp.Root, "SaveFolderConflict.uasset");
        var workbench = UAssetWorkbench.Open(path, EngineVersion.VER_UE4_26, null, RealisticFixtureFactory.MapOverrides);

        // A folder at the companion path must be rejected before the existing .uasset is replaced.
        var companionConflict = Path.Combine(temp.Root, "Conflict", "Copy.uasset");
        Directory.CreateDirectory(Path.GetDirectoryName(companionConflict)!);
        File.WriteAllBytes(companionConflict, [9, 9, 9, 9]);
        Directory.CreateDirectory(Path.ChangeExtension(companionConflict, ".uexp"));
        var companionError = Assert.Throws<IOException>(() =>
            workbench.SaveBinary(companionConflict, splitExports: true, overwrite: true));
        Assert.Contains("is a folder", companionError.Message);
        Assert.Equal(new byte[] { 9, 9, 9, 9 }, File.ReadAllBytes(companionConflict));

        // A folder at the main output path must be rejected before an existing .uexp is removed.
        var mainConflict = Path.Combine(temp.Root, "Conflict2", "Copy.uasset");
        Directory.CreateDirectory(mainConflict);
        var staleCompanion = Path.ChangeExtension(mainConflict, ".uexp");
        File.WriteAllBytes(staleCompanion, [7, 7, 7]);
        var mainError = Assert.Throws<IOException>(() =>
            workbench.SaveBinary(mainConflict, splitExports: false, overwrite: true));
        Assert.Contains("is a folder", mainError.Message);
        Assert.Equal(new byte[] { 7, 7, 7 }, File.ReadAllBytes(staleCompanion));
    }

    [Fact]
    public void EditedSave_PreservesExternalBulkSidecars_AndJsonImportRefusesToDropThem()
    {
        using var temp = new TempDirectory();
        var path = RealisticFixtureFactory.CreateRichTableFixture(temp.Root, "BulkSource.uasset");
        var ubulkPath = Path.ChangeExtension(path, ".ubulk");
        var uptnlPath = Path.ChangeExtension(path, ".uptnl");
        var ubulkBytes = new byte[] { 0xDE, 0xAD, 0xBE, 0xEF, 0x01, 0x02, 0x03 };
        var uptnlBytes = new byte[] { 0x10, 0x20, 0x30, 0x40 };
        File.WriteAllBytes(ubulkPath, ubulkBytes);
        File.WriteAllBytes(uptnlPath, uptnlBytes);

        var workbench = UAssetWorkbench.Open(path, EngineVersion.VER_UE4_26, null, RealisticFixtureFactory.MapOverrides);
        Assert.Contains(workbench.ReadHeaderFields(), field => field.Label == "Source .ubulk" && field.Value == ubulkPath);
        Assert.Contains(workbench.ReadHeaderFields(), field => field.Label == "Source .uptnl" && field.Value == uptnlPath);
        var damage = Flatten(workbench.BuildExportTree(0)).First(node => node.Name == "Damage");
        workbench.SetValue(0, damage.Path, "42.25");

        using var tempOut = new TempDirectory();
        var savedPath = Path.Combine(tempOut.Root, "BulkEdited.uasset");
        var result = workbench.SaveBinary(savedPath, splitExports: true);
        Assert.True(File.Exists(Path.ChangeExtension(savedPath, ".uexp")));
        Assert.Equal(ubulkBytes, File.ReadAllBytes(Path.ChangeExtension(savedPath, ".ubulk")));
        Assert.Equal(uptnlBytes, File.ReadAllBytes(Path.ChangeExtension(savedPath, ".uptnl")));
        Assert.Contains(".ubulk", result.Summary);
        Assert.Contains("preserved unchanged", result.Summary);
        Assert.Contains(result.OutputFiles, file => file.EndsWith(".ubulk", StringComparison.OrdinalIgnoreCase));
        Assert.Contains(result.OutputFiles, file => file.EndsWith(".uptnl", StringComparison.OrdinalIgnoreCase));

        var reopened = UAssetWorkbench.Open(savedPath, EngineVersion.VER_UE4_26, null, RealisticFixtureFactory.MapOverrides);
        Assert.Contains(Flatten(reopened.BuildExportTree(0)), node => node.Name == "Damage" && node.Value.Contains("42.25"));

        var jsonPath = Path.Combine(tempOut.Root, "bulk-export.json");
        workbench.ExportJson(jsonPath);
        var assetHashBefore = Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(savedPath)));
        var importError = Assert.Throws<InvalidOperationException>(() =>
            UAssetWorkbench.ImportJson(jsonPath, savedPath, splitExports: true, overwrite: true));
        Assert.Contains(".ubulk", importError.Message);
        Assert.Contains(".uptnl", importError.Message);
        Assert.Contains("would be lost", importError.Message);
        Assert.Contains("Nothing was written", importError.Message);
        Assert.Equal(assetHashBefore, Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(savedPath))));
        Assert.Equal(ubulkBytes, File.ReadAllBytes(Path.ChangeExtension(savedPath, ".ubulk")));
        Assert.Equal(uptnlBytes, File.ReadAllBytes(Path.ChangeExtension(savedPath, ".uptnl")));
    }

}
