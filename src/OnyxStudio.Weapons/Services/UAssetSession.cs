using UAssetAPI;
using UAssetAPI.ExportTypes;
using UAssetAPI.PropertyTypes.Objects;
using UAssetAPI.PropertyTypes.Structs;
using UAssetAPI.UnrealTypes;

namespace OnyxStudio.Weapons.Services;

internal sealed class UAssetSession
{
    private UAssetSession(string filePath, UAsset asset, Export primaryExport, NormalExport normalExport, string className)
    {
        FilePath = filePath;
        Asset = asset;
        PrimaryExport = primaryExport;
        NormalExport = normalExport;
        ClassName = className;
    }

    public string FilePath { get; }

    public UAsset Asset { get; }

    public Export PrimaryExport { get; }

    public NormalExport NormalExport { get; }

    public string ClassName { get; }

    public string Stem => Path.GetFileNameWithoutExtension(FilePath);

    public bool HadSeparateUexp { get; init; }

    internal static bool IsZenFile(string filePath)
    {
        try
        {
            using var stream = File.OpenRead(filePath);
            Span<byte> magic = stackalloc byte[4];
            if (stream.Read(magic) != 4) return false;
            if (System.Buffers.Binary.BinaryPrimitives.ReadUInt32LittleEndian(magic) == ZenPackage.LegacyMagic) return false;
            return ZenPackage.TryRead(filePath, out _) is not null;
        }
        catch
        {
            return false;
        }
    }

    public static UAsset LoadAsset(string filePath, string? mappingsPath = null, EngineVersion requestedEngine = EngineVersion.UNKNOWN)
    {
        if (IsZenFile(filePath))
        {
            var workbench = UAssetWorkbench.Open(filePath, requestedEngine, mappingsPath);
            if (workbench.IsZenRawMode)
            {
                throw new InvalidDataException(
                    $"{workbench.ContainerFormat}: Zum Lesen der Properties in Item Studio/CLI wird eine passende .usmap benötigt (--mappings <datei.usmap>). {workbench.ZenRawModeReason}");
            }

            return workbench.Asset;
        }

        try
        {
            return new UAsset(filePath, EngineVersion.UNKNOWN);
        }
        catch (UnknownEngineVersionException)
        {
            return new UAsset(filePath, EngineVersion.VER_UE4_26);
        }
        catch (FormatException exception)
        {
            throw new InvalidDataException(
                $"UAssetAPI could not parse '{Path.GetFileName(filePath)}': {exception.Message}. " +
                "If the asset is unversioned, a matching .usmap file is required; Fortnite 14.60 cooked assets are expected to be versioned.",
                exception);
        }
        catch (Exception exception) when (exception is ArgumentOutOfRangeException or IndexOutOfRangeException or InvalidOperationException or EndOfStreamException or OverflowException)
        {
            var hasCompanion = File.Exists(Path.ChangeExtension(filePath, ".uexp"));
            var hint = hasCompanion
                ? string.Empty
                : " If this is a split export, place the matching .uexp file next to the .uasset.";
            throw new InvalidDataException(
                $"UAssetAPI could not parse '{Path.GetFileName(filePath)}': {exception.Message}.{hint}",
                exception);
        }
    }

    /// <summary>Opens any readable item definition (weapon or other item kind). Classification happens in ItemClassifier.</summary>
    public static UAssetSession OpenItem(string filePath, string? mappingsPath = null, EngineVersion requestedEngine = EngineVersion.UNKNOWN)
    {
        var asset = LoadAsset(filePath, mappingsPath, requestedEngine);
        var stem = Path.GetFileNameWithoutExtension(filePath);
        var candidates = asset.Exports
            .Where(export => export is not DataTableExport)
            .Select(export => new
            {
                Export = export,
                Normal = export as NormalExport,
                ClassName = export.GetExportClassType()?.ToString() ?? string.Empty,
            })
            .ToList();

        var chosen = candidates.FirstOrDefault(item =>
                item.Normal is not null &&
                item.ClassName.Contains("ItemDefinition", StringComparison.OrdinalIgnoreCase))
            ?? candidates.FirstOrDefault(item =>
                item.ClassName.Contains("Weapon", StringComparison.OrdinalIgnoreCase) &&
                (item.ClassName.Contains("Definition", StringComparison.OrdinalIgnoreCase) ||
                 item.ClassName.Contains("Item", StringComparison.OrdinalIgnoreCase)))
            ?? candidates.FirstOrDefault(item =>
                item.Normal?.Data.Any(property =>
                    property.Name.ToString().Equals("WeaponStatHandle", StringComparison.Ordinal) ||
                    (property is StructPropertyData structProperty &&
                     structProperty.StructType?.ToString().Equals("DataTableRowHandle", StringComparison.Ordinal) == true)) == true)
            ?? candidates.FirstOrDefault(item =>
                item.Export.ObjectName.ToString().Equals(stem, StringComparison.OrdinalIgnoreCase))
            ?? candidates.FirstOrDefault(item => item.Normal is not null);

        if (chosen?.Normal is null)
        {
            throw new InvalidDataException($"'{Path.GetFileName(filePath)}' has no readable weapon/item export.");
        }

        return new UAssetSession(
            Path.GetFullPath(filePath),
            asset,
            chosen.Export,
            chosen.Normal,
            chosen.ClassName)
        {
            HadSeparateUexp = File.Exists(Path.ChangeExtension(filePath, "uexp")),
        };
    }

    public static UAssetSession OpenWeapon(string filePath, string? mappingsPath = null, EngineVersion requestedEngine = EngineVersion.UNKNOWN)
    {
        var session = OpenItem(filePath, mappingsPath, requestedEngine);
        var stem = Path.GetFileNameWithoutExtension(filePath);
        if (!LooksLikeWeapon(session.ClassName, session.NormalExport, session.PrimaryExport.ObjectName.ToString(), stem))
        {
            throw new InvalidDataException(
                $"'{Path.GetFileName(filePath)}' is not a weapon item definition (class '{session.ClassName}'). " +
                "Expected FortWeaponRangedItemDefinition, FortWeaponMeleeItemDefinition or another FortWeapon*ItemDefinition.");
        }

        return session;
    }

    public static UAssetSession OpenDataTable(string filePath, string? mappingsPath = null, EngineVersion requestedEngine = EngineVersion.UNKNOWN)
    {
        var asset = LoadAsset(filePath, mappingsPath, requestedEngine);
        var tableExport = asset.Exports.OfType<DataTableExport>().FirstOrDefault(export => export.Table is not null)
            ?? asset.Exports.OfType<DataTableExport>().FirstOrDefault();
        if (tableExport?.Table is null)
        {
            throw new InvalidDataException($"'{Path.GetFileName(filePath)}' has no DataTable export.");
        }

        var export = (Export)tableExport;
        var className = export.GetExportClassType()?.ToString() ?? "DataTable";
        return new UAssetSession(Path.GetFullPath(filePath), asset, export, tableExport, className)
        {
            HadSeparateUexp = File.Exists(Path.ChangeExtension(filePath, "uexp")),
        };
    }

    public DataTableExport DataTable => (DataTableExport)PrimaryExport;

    public StructPropertyData? FindRow(string? rowName)
    {
        if (string.IsNullOrWhiteSpace(rowName))
        {
            return null;
        }

        var rows = DataTable.Table.Data;
        return rows.FirstOrDefault(row => row.Name.ToString().Equals(rowName, StringComparison.Ordinal))
            ?? rows.FirstOrDefault(row => row.Name.ToString().Equals(rowName, StringComparison.OrdinalIgnoreCase));
    }

    public static bool LooksLikeWeapon(string className, NormalExport normalExport, string objectName, string stem)
    {
        if (className.Contains("Weapon", StringComparison.OrdinalIgnoreCase) &&
            (className.Contains("ItemDefinition", StringComparison.OrdinalIgnoreCase) ||
             className.Contains("WeaponDefinition", StringComparison.OrdinalIgnoreCase)))
        {
            return true;
        }

        if (normalExport.Data.Any(property => property.Name.ToString().Equals("WeaponStatHandle", StringComparison.Ordinal)))
        {
            return true;
        }

        return stem.StartsWith("WID_", StringComparison.OrdinalIgnoreCase) &&
               normalExport.Data.Count > 0 &&
               (className.Contains("Fort", StringComparison.OrdinalIgnoreCase) ||
                objectName.StartsWith("WID_", StringComparison.OrdinalIgnoreCase));
    }

    public static string? ResolveTableName(UAsset asset, FPackageIndex? index)
    {
        if (index is null || index.IsNull() || !index.IsImport())
        {
            return null;
        }

        var import = index.ToImport(asset);
        return import?.ObjectName.ToString();
    }

    public static string? ResolveImportPackagePath(UAsset asset, FPackageIndex? index)
    {
        if (index is null || index.IsNull() || !index.IsImport())
        {
            return null;
        }

        var parts = new List<string>();
        var current = index.ToImport(asset);
        var guard = 0;
        while (current is not null && guard++ < 32)
        {
            parts.Add(current.ObjectName.ToString());
            if (current.OuterIndex is null || current.OuterIndex.IsNull() || !current.OuterIndex.IsImport())
            {
                break;
            }

            current = current.OuterIndex.ToImport(asset);
        }

        parts.Reverse();
        var joined = string.Join(".", parts);
        return joined.StartsWith("/", StringComparison.Ordinal) ? joined : null;
    }

    public static string? ResolvePackagePathFromImport(UAsset asset, FPackageIndex? index)
    {
        if (index is null || index.IsNull() || !index.IsImport())
        {
            return null;
        }

        var parts = new List<string>();
        var current = index.ToImport(asset);
        var guard = 0;
        while (current is not null && guard++ < 32)
        {
            var name = current.ObjectName.ToString();
            if (name.StartsWith("/", StringComparison.Ordinal))
            {
                // Package imports store the full package path as their object name.
                return name;
            }

            parts.Add(name);
            if (current.OuterIndex is null || current.OuterIndex.IsNull() || !current.OuterIndex.IsImport())
            {
                break;
            }

            current = current.OuterIndex.ToImport(asset);
        }

        parts.Reverse();
        return parts.Count == 0 ? null : string.Join(".", parts);
    }
}
