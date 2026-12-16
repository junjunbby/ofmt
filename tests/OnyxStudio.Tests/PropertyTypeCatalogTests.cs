using OnyxStudio.Weapons.Models;
using OnyxStudio.Weapons.Services;
using UAssetAPI;
using UAssetAPI.ExportTypes;
using UAssetAPI.PropertyTypes.Objects;
using UAssetAPI.UnrealTypes;
using Xunit;

namespace OnyxStudio.Tests;

public sealed class PropertyTypeCatalogTests
{
    [Fact]
    public void Catalog_MatchesWorkbenchKindsAndNumericClassification()
    {
        Assert.Equal(UAssetWorkbench.AddPropertyKinds, UAssetPropertyTypeCatalog.AddPropertyKindList);
        Assert.Equal(27, UAssetPropertyTypeCatalog.AddPropertyKindList.Count);
        foreach (var kind in UAssetWorkbench.AddPropertyKinds)
        {
            var info = UAssetPropertyTypeCatalog.Get(kind);
            Assert.Equal(kind, info.Kind);
            Assert.True(info.PropertyTypeName.EndsWith("Property", StringComparison.Ordinal));
            Assert.Equal(UAssetWorkbench.IsNumericKind(kind), UAssetPropertyTypeCatalog.IsNumericKind(kind));
            Assert.Equal(UAssetPropertyTypeCatalog.KindFromPropertyType(info.PropertyTypeName), kind);
            Assert.False(string.IsNullOrWhiteSpace(info.DisplayName));
            Assert.False(string.IsNullOrWhiteSpace(info.Description));
        }

        Assert.True(UAssetPropertyTypeCatalog.IsNumericKind("Object"));
        Assert.True(UAssetPropertyTypeCatalog.IsNumericKind("ObjectProperty"));
        Assert.True(UAssetPropertyTypeCatalog.IsNumericKind("FloatProperty"));
        Assert.False(UAssetPropertyTypeCatalog.IsNumericKind("NameProperty"));
        Assert.False(UAssetPropertyTypeCatalog.IsNumericKind("StructProperty"));
        Assert.False(UAssetPropertyTypeCatalog.IsNumericKind("not-a-kind"));
    }

    [Fact]
    public void Catalog_NormalizesAliasesAndReportsUnsupportedKinds()
    {
        Assert.Equal("Bool", UAssetPropertyTypeCatalog.NormalizeKind("boolean"));
        Assert.Equal("Bool", UAssetPropertyTypeCatalog.NormalizeKind("BoolProperty"));
        Assert.Equal("String", UAssetPropertyTypeCatalog.NormalizeKind("str"));
        Assert.Equal("String", UAssetPropertyTypeCatalog.KindFromPropertyType("StrProperty"));
        Assert.Equal("SoftObjectPath", UAssetPropertyTypeCatalog.NormalizeKind("SoftClassPath"));
        Assert.Equal("MulticastDelegate", UAssetPropertyTypeCatalog.NormalizeKind("MulticastInlineDelegateProperty"));
        Assert.Equal("Int", UAssetPropertyTypeCatalog.KindFromPropertyType("Int32Property"));
        Assert.Null(UAssetPropertyTypeCatalog.TryNormalizeKind("DefinitelyUnknown"));
        Assert.Null(UAssetPropertyTypeCatalog.KindFromPropertyType("DefinitelyUnknownProperty"));

        var error = Assert.Throws<NotSupportedException>(() => UAssetPropertyTypeCatalog.NormalizeKind("DefinitelyUnknown"));
        Assert.Contains("not supported", error.Message, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("SoftObjectPath", error.Message);
    }

    [Fact]
    public void Catalog_StructRequirementsAndSchemaSupportMatchWorkbenchRules()
    {
        Assert.True(UAssetPropertyTypeCatalog.RequiresStructType("Enum"));
        Assert.True(UAssetPropertyTypeCatalog.RequiresStructType("Struct"));
        Assert.True(UAssetPropertyTypeCatalog.RequiresStructType("RawStruct"));
        Assert.False(UAssetPropertyTypeCatalog.RequiresStructType("Int"));
        Assert.False(UAssetPropertyTypeCatalog.RequiresStructType("Array"));

        Assert.True(UAssetPropertyTypeCatalog.IsContainerKind("Array"));
        Assert.True(UAssetPropertyTypeCatalog.IsContainerKind("Set"));
        Assert.True(UAssetPropertyTypeCatalog.IsContainerKind("Map"));
        Assert.False(UAssetPropertyTypeCatalog.IsContainerKind("Struct"));

        foreach (var kind in new[] { "Bool", "Int", "Float", "Double", "Name", "String", "Text" })
        {
            Assert.True(UAssetPropertyTypeCatalog.IsSchemaSupported(kind), kind);
        }

        Assert.False(UAssetPropertyTypeCatalog.IsSchemaSupported("Object"));
        Assert.False(UAssetPropertyTypeCatalog.IsSchemaSupported("Map"));
        Assert.Equal("false", UAssetPropertyTypeCatalog.DefaultValueText("Bool"));
        Assert.Equal("0", UAssetPropertyTypeCatalog.DefaultValueText("Int"));
        Assert.Equal("None", UAssetPropertyTypeCatalog.DefaultValueText("Enum"));
        Assert.Equal("Object=0; Delegate=None", UAssetPropertyTypeCatalog.DefaultValueText("Delegate"));

        Assert.Equal("FloatProperty", UAssetPropertyTypeCatalog.PropertyTypeNameForKind("Float"));
        Assert.Equal(StudioDescriptions.TypeDescription("Float"), UAssetPropertyTypeCatalog.Description("Float"));
        Assert.Equal(StudioDescriptions.TypeDescription("SoftObjectPath"), UAssetPropertyTypeCatalog.Description("SoftObjectPathProperty"));
        Assert.Equal("Float", UAssetPropertyTypeCatalog.DisplayName("FloatProperty"));
    }

    [Fact]
    public void ClipboardCodec_RoundTripsPropertyAndMapEntryPayloads()
    {
        var property = new UAssetClipboardPayload
        {
            Kind = UAssetClipboardKinds.Property,
            SourceAsset = "WID_Test.uasset",
            SourceExport = "+1 DataTable",
            SourcePath = "Rows[0]/Fields[0]",
            Summary = "IntProperty property 'DmgPB'",
            PropertyJson = "{\"Name\":\"DmgPB\"}",
        };
        var parsed = UAssetClipboardCodec.ParseClipboard(UAssetClipboardCodec.SerializeClipboard(property));
        Assert.Equal(property.Version, parsed.Version);
        Assert.Equal(property.Kind, parsed.Kind);
        Assert.Equal(property.Summary, parsed.Summary);
        Assert.Equal(property.PropertyJson, parsed.PropertyJson);

        var mapEntry = new UAssetClipboardPayload
        {
            Kind = UAssetClipboardKinds.MapEntry,
            Summary = "map entry 0 (Name -> Struct)",
            KeyJson = "{\"Key\":1}",
            ValueJson = "{\"Value\":2}",
        };
        var parsedEntry = UAssetClipboardCodec.ParseClipboard(UAssetClipboardCodec.SerializeClipboard(mapEntry));
        Assert.Equal(UAssetClipboardKinds.MapEntry, parsedEntry.Kind);
        Assert.Equal(mapEntry.KeyJson, parsedEntry.KeyJson);
        Assert.Equal(mapEntry.ValueJson, parsedEntry.ValueJson);

        Assert.Throws<InvalidOperationException>(() => UAssetClipboardCodec.SerializeClipboard(null!));
        Assert.Contains("clipboard is empty", Assert.Throws<InvalidOperationException>(() => UAssetClipboardCodec.ParseClipboard("   ")).Message);
        Assert.Contains("invalid clipboard data", Assert.Throws<InvalidOperationException>(() => UAssetClipboardCodec.ParseClipboard("not json")).Message);
        Assert.Contains("does not contain", Assert.Throws<InvalidOperationException>(() => UAssetClipboardCodec.ParseClipboard("{}")).Message);
    }

    [Fact]
    public void ClipboardCodec_ParsesAndFormatsMapOverrides()
    {
        var parsed = UAssetClipboardCodec.ParseMapStructOverrides("Tracks=KeyStruct:ValueStruct\n# comment\nIds=:ValueStruct;Flags=KeyStruct:");
        Assert.Equal(3, parsed.Count);
        Assert.Equal("KeyStruct:ValueStruct", parsed["Tracks"]);
        Assert.Equal(":ValueStruct", parsed["Ids"]);
        Assert.Equal("KeyStruct:", parsed["Flags"]);

        var formatted = UAssetClipboardCodec.FormatMapStructOverrides(parsed);
        Assert.Contains("Tracks=KeyStruct:ValueStruct", formatted);
        Assert.Contains("Ids=:ValueStruct", formatted);
        Assert.True(formatted.IndexOf("Flags=", StringComparison.Ordinal) < formatted.IndexOf("Ids=", StringComparison.Ordinal));

        Assert.Throws<InvalidOperationException>(() => UAssetClipboardCodec.ParseMapStructOverrides("NoSeparator"));
        Assert.Throws<InvalidOperationException>(() => UAssetClipboardCodec.ParseMapStructOverrides("=Key:Value"));
        Assert.Throws<InvalidOperationException>(() => UAssetClipboardCodec.ParseMapStructOverrides("Bad=Key:Val=ue"));
        Assert.Empty(UAssetClipboardCodec.FormatMapStructOverrides(null));
    }

    [Fact]
    public void ClipboardCodec_AppliesOverridesToAsset()
    {
        var asset = new UAsset(EngineVersion.VER_UE4_26, null);
        UAssetClipboardCodec.ApplyMapStructTypeOverrides(asset, new Dictionary<string, string>
        {
            ["Tracks"] = "KeyStruct:ValueStruct",
            ["Ids"] = ":LinearColor",
        });
        Assert.Equal("KeyStruct", asset.MapStructTypeOverride["Tracks"].Item1?.ToString());
        Assert.Equal("ValueStruct", asset.MapStructTypeOverride["Tracks"].Item2?.ToString());
        Assert.Null(asset.MapStructTypeOverride["Ids"].Item1);
        Assert.Equal("LinearColor", asset.MapStructTypeOverride["Ids"].Item2.ToString());
    }
}
