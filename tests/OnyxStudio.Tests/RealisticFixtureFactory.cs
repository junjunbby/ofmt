using OnyxStudio.Weapons.Services;
using UAssetAPI;
using UAssetAPI.ExportTypes;
using UAssetAPI.PropertyTypes.Objects;
using UAssetAPI.PropertyTypes.Structs;
using UAssetAPI.UnrealTypes;

namespace OnyxStudio.Tests;

/// <summary>
/// Builds a realistic UE 4.26 DataTable fixture whose row contains a Map property with struct
/// keys and struct values plus the less common property types (SoftObjectPath, FieldPath,
/// Delegate, MulticastDelegate, RawStruct, StringTableEntry text and legacy AssetObject).
/// The fixture is written through UAssetAPI and read back through UAssetWorkbench, so tests
/// exercise the real binary format rather than an in-memory mock.
/// </summary>
internal static class RealisticFixtureFactory
{
    public const string TableName = "WID_RealisticFixture";
    public const string RowName = "Rifle_Row";

    public static IReadOnlyDictionary<string, string> MapOverrides { get; } =
        new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["OnyxTracks"] = "OnyxTrackKey:OnyxTrackSettings",
        };

    public static string CreateRichTableFixture(string root, string? fileName = null)
    {
        var baseDir = Path.Combine(root, "base");
        var outDir = Path.Combine(root, "fixture");
        Directory.CreateDirectory(baseDir);
        Directory.CreateDirectory(outDir);
        var basePath = Path.Combine(baseDir, "RealisticTableBase.uasset");
        var outPath = Path.Combine(outDir, fileName ?? "RealisticTable.uasset");

        UAssetWorkbench.CreateDataTable(
            basePath,
            TableName,
            "FortItemRow",
            RowName,
            splitExports: false,
            overwrite: true);

        var workbench = UAssetWorkbench.Open(basePath, EngineVersion.VER_UE4_26, null, MapOverrides);
        var asset = workbench.Asset;
        var table = asset.Exports.OfType<DataTableExport>().Single();
        var row = table.Table.Data.Single();

        FName N(string value)
        {
            asset.AddNameReference(new FString(value));
            return new FName(asset, value);
        }


        // Nested struct value.
        row.Value.Add(new StructPropertyData(N("Stats"))
        {
            StructType = N("TestDamageStats"),
            Value =
            [
                new FloatPropertyData(N("Damage")) { Value = 25.5f },
                new IntPropertyData(N("MagazineSize")) { Value = 30 },
            ],
        });

        // Map with struct key and struct value. UE 4.26 stores the struct field lists inline;
        // the concrete struct types come from the asset's MapStructTypeOverride table.
        var key = new StructPropertyData(N("TrackKey"))
        {
            StructType = N("OnyxTrackKey"),
            Value =
            [
                new IntPropertyData(N("Identifier")) { Value = 7 },
            ],
        };
        var mapValue = new StructPropertyData(N("TrackValue"))
        {
            StructType = N("OnyxTrackSettings"),
            Value =
            [
                new FloatPropertyData(N("Volume")) { Value = 0.75f },
                new NamePropertyData(N("Label")) { Value = N("Intro") },
            ],
        };
        var tracks = new MapPropertyData(N("OnyxTracks"))
        {
            KeyType = N("StructProperty"),
            ValueType = N("StructProperty"),
            KeysToRemove = [],
            Value = new TMap<PropertyData, PropertyData>(),
        };
        tracks.Value.Add(key, mapValue);
        asset.MapStructTypeOverride["OnyxTracks"] = new Tuple<FString, FString>(
            new FString("OnyxTrackKey"),
            new FString("OnyxTrackSettings"));
        row.Value.Add(tracks);

        // SoftObjectPath (legacy/soft object path property stored as FSoftObjectPath).
        var softPath = "/Game/Weapons/TestRifle.TestRifle";
        asset.AddNameReference(new FString(softPath));
        row.Value.Add(new SoftObjectPathPropertyData(N("SoftTarget"))
        {
            Value = new FSoftObjectPath(null, new FName(asset, softPath), new FString(string.Empty)),
        });

        // FieldPath: owner package index + field names from inner to outer.
        row.Value.Add(new FieldPathPropertyData(N("FieldRef"))
        {
            Value = new FFieldPath([N("Damage")], FPackageIndex.FromRawIndex(-1)),
        });

        // Single-cast delegate.
        row.Value.Add(new DelegatePropertyData(N("OnHit"))
        {
            Value = new FDelegate(FPackageIndex.FromRawIndex(0), N("HandleHit")),
        });

        // Multicast delegate with two entries.
        row.Value.Add(new MulticastDelegatePropertyData(N("OnEvents"))
        {
            Value =
            [
                new FDelegate(FPackageIndex.FromRawIndex(0), N("HandleOne")),
                new FDelegate(FPackageIndex.FromRawIndex(-1), N("HandleTwo")),
            ],
        });

        // RawStruct: 16 raw bytes for a Guid-shaped value.
        row.Value.Add(new RawStructPropertyData(N("RawBlob"))
        {
            StructType = N("RawPayloadStruct"),
            Value = [0xDE, 0xAD, 0xBE, 0xEF, 0x01, 0x02, 0x03, 0x04],
        });

        // Text history StringTableEntry: TableId + Key.
        row.Value.Add(new TextPropertyData(N("TableLabel"))
        {
            HistoryType = TextHistoryType.StringTableEntry,
            TableId = N("WeaponTable"),
            Value = new FString("Rifle_Desc"),
            Flags = ETextFlag.Transient,
        });

        // Legacy AssetObjectProperty path string.
        row.Value.Add(new AssetObjectPropertyData(N("LegacyObject"))
        {
            Value = new FString("/Game/Legacy/OldAsset.OldAsset"),
        });

        workbench.SaveBinary(outPath, splitExports: false, overwrite: true);
        return outPath;
    }
}
