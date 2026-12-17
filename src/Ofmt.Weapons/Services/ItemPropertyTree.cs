using System.Globalization;
using UAssetAPI;
using UAssetAPI.PropertyTypes.Objects;
using UAssetAPI.PropertyTypes.Structs;
using UAssetAPI.UnrealTypes;

namespace Ofmt.Weapons.Services;

public sealed record ItemPropertyNode(
    string Name,
    string Type,
    string DisplayValue,
    string RawValue,
    bool Editable,
    IReadOnlyList<ItemPropertyNode> Children);

/// <summary>
/// Recursive, readable view of an asset's properties: structs, arrays, maps, enums, text,
/// names and references are shown as a tree instead of one collapsed summary string.
/// </summary>
public static class ItemPropertyTree
{
    public static IReadOnlyList<ItemPropertyNode> BuildList(IEnumerable<PropertyData> properties, UAsset asset) =>
        properties.Select(property => Build(property, asset)).ToList();

    public static ItemPropertyNode Build(PropertyData property, UAsset asset)
    {
        var name = property.Name?.ToString() ?? string.Empty;
        switch (property)
        {
            case FloatPropertyData value:
                return Scalar(name, "Float", FormatFloat(value.Value), FormatFloat(value.Value), true);
            case DoublePropertyData value:
                return Scalar(name, "Double", value.Value.ToString("0.########", CultureInfo.InvariantCulture), value.Value.ToString("0.########", CultureInfo.InvariantCulture), true);
            case IntPropertyData value:
                return Scalar(name, "Int", value.Value.ToString(CultureInfo.InvariantCulture), value.Value.ToString(CultureInfo.InvariantCulture), true);
            case Int64PropertyData value:
                return Scalar(name, "Int64", value.Value.ToString(CultureInfo.InvariantCulture), value.Value.ToString(CultureInfo.InvariantCulture), true);
            case Int16PropertyData value:
                return Scalar(name, "Int16", value.Value.ToString(CultureInfo.InvariantCulture), value.Value.ToString(CultureInfo.InvariantCulture), true);
            case Int8PropertyData value:
                return Scalar(name, "Int8", value.Value.ToString(CultureInfo.InvariantCulture), value.Value.ToString(CultureInfo.InvariantCulture), true);
            case UInt64PropertyData value:
                return Scalar(name, "UInt64", value.Value.ToString(CultureInfo.InvariantCulture), value.Value.ToString(CultureInfo.InvariantCulture), true);
            case UInt32PropertyData value:
                return Scalar(name, "UInt32", value.Value.ToString(CultureInfo.InvariantCulture), value.Value.ToString(CultureInfo.InvariantCulture), true);
            case UInt16PropertyData value:
                return Scalar(name, "UInt16", value.Value.ToString(CultureInfo.InvariantCulture), value.Value.ToString(CultureInfo.InvariantCulture), true);
            case BoolPropertyData value:
                return Scalar(name, "Bool", value.Value ? "Yes" : "No", value.Value ? "true" : "false", true);
            case EnumPropertyData value:
            {
                var raw = value.Value?.ToString() ?? string.Empty;
                var display = raw.Contains("::", StringComparison.Ordinal)
                    ? raw[(raw.LastIndexOf("::", StringComparison.Ordinal) + 2)..]
                    : raw;
                var editable = name is "Rarity" or "Tier";
                return Scalar(name, $"Enum<{value.EnumType}>", display, raw, editable);
            }
            case BytePropertyData value:
                return Scalar(name, "Byte", value.Value.ToString() ?? string.Empty, value.RawValue?.ToString() ?? string.Empty, false);
            case NamePropertyData value:
                return Scalar(name, "Name", value.Value?.ToString() ?? string.Empty, value.Value?.ToString() ?? string.Empty, false);
            case StrPropertyData value:
                return Scalar(name, "String", value.Value?.ToString() ?? string.Empty, value.Value?.ToString() ?? string.Empty, false);
            case TextPropertyData value:
            {
                var key = value.Value?.ToString() ?? string.Empty;
                var invariant = value.CultureInvariantString?.ToString() ?? string.Empty;
                var raw = string.IsNullOrWhiteSpace(key) ? invariant : key;
                var display = value.HistoryType switch
                {
                    TextHistoryType.None or TextHistoryType.Base => string.IsNullOrWhiteSpace(invariant) ? $"[localized text key: {key}]" : invariant,
                    TextHistoryType.StringTableEntry => $"[string table {value.TableId}: {key}]",
                    _ => $"[{value.HistoryType}] {(string.IsNullOrWhiteSpace(invariant) ? key : invariant)}",
                };
                var children = new List<ItemPropertyNode>();
                if (!string.IsNullOrWhiteSpace(value.Namespace?.ToString()))
                {
                    children.Add(Scalar("Namespace", "String", value.Namespace!.ToString(), value.Namespace.ToString(), false));
                }

                if (value.HistoryType != TextHistoryType.None)
                {
                    children.Add(Scalar("HistoryType", "Enum", value.HistoryType.ToString(), value.HistoryType.ToString(), false));
                }

                return new ItemPropertyNode(name, name == "DisplayName" ? "Text (display name)" : "Text", display, raw, false, children);
            }
            case SoftObjectPropertyData value:
            {
                var assetPath = value.Value.AssetPath;
                var package = assetPath.PackageName?.ToString() ?? string.Empty;
                var assetName = assetPath.AssetName?.ToString() ?? string.Empty;
                var raw = string.IsNullOrWhiteSpace(package) ? assetName : $"{package}.{assetName}";
                var sub = value.Value.SubPathString?.ToString();
                var display = string.IsNullOrWhiteSpace(assetName) ? package : assetName;
                if (!string.IsNullOrWhiteSpace(sub))
                {
                    display += $"  (subpath {sub})";
                }

                return Scalar(name, "SoftObject", display, string.IsNullOrWhiteSpace(sub) ? raw : $"{raw}:{sub}", false);
            }
            case SoftObjectPathPropertyData value:
                return Scalar(name, "SoftObjectPath", value.Path?.ToString() ?? string.Empty, value.Value.ToString() ?? string.Empty, false);
            case ObjectPropertyData value:
            {
                var display = DescribeObject(asset, value.Value);
                return Scalar(name, "Object reference", display, (value.Value?.Index ?? 0).ToString(CultureInfo.InvariantCulture), false);
            }
            case StructPropertyData value:
            {
                var children = BuildList(value.Value ?? [], asset);
                var display = $"{value.StructType}: {children.Count} field(s)";
                var label = name is "WeaponStatHandle" or "DataTableRowHandle" ? "DataTableRowHandle" : value.StructType?.ToString() ?? "Struct";
                return new ItemPropertyNode(name, label, display, display, false, children);
            }
            case RawStructPropertyData value:
                return Scalar(name, $"RawStruct<{value.StructType}>", $"{value.Value?.Length ?? 0} byte(s)", Convert.ToHexString(value.Value ?? []), false);
            case ArrayPropertyData value:
            {
                var children = BuildList(value.Value ?? [], asset);
                var display = $"{value.ArrayType}[{children.Count}]";
                return new ItemPropertyNode(name, display, $"{children.Count} element(s)", $"{value.ArrayType}[{children.Count}]", false, children);
            }
            case MapPropertyData value:
            {
                var children = new List<ItemPropertyNode>();
                if (value.Value is not null)
                {
                    foreach (var entry in value.Value)
                    {
                        var keyNode = Build(entry.Key, asset);
                        var valueNode = Build(entry.Value, asset);
                        children.Add(new ItemPropertyNode(
                            keyNode.DisplayValue,
                            $"{keyNode.Type} → {valueNode.Type}",
                            valueNode.DisplayValue,
                            $"{keyNode.RawValue}={valueNode.RawValue}",
                            false,
                            [keyNode, valueNode]));
                    }
                }

                var display = $"{value.KeyType} → {value.ValueType} ({children.Count})";
                return new ItemPropertyNode(name, "Map", display, display, false, children);
            }
            case GameplayTagContainerPropertyData value:
                return Scalar(name, "GameplayTagContainer", $"{value.Value?.Length ?? 0} tag(s)", string.Join(", ", value.Value ?? []), false);
            default:
            {
                if (StructuredValueCodec.TryDescribeMaterialInput(property, out var materialInputType, out var materialInputText))
                {
                    return Scalar(name, materialInputType, materialInputText, materialInputText, false);
                }

                var raw = property.RawValue?.ToString() ?? string.Empty;
                return Scalar(name, property.PropertyType?.ToString() ?? property.GetType().Name, raw, raw, false);
            }
        }
    }

    private static ItemPropertyNode Scalar(string name, string type, string display, string raw, bool editable) =>
        new(name, type, display, raw, editable, []);

    private static string DescribeObject(UAsset asset, FPackageIndex? index)
    {
        if (index is null || index.IsNull())
        {
            return "(null)";
        }

        try
        {
            if (index.IsImport())
            {
                var import = index.ToImport(asset);
                var path = UAssetSession.ResolvePackagePathFromImport(asset, index);
                return string.IsNullOrWhiteSpace(path)
                    ? import?.ObjectName.ToString() ?? $"import {index.Index}"
                    : $"{import?.ObjectName}  [{path}]";
            }

            if (index.IsExport())
            {
                return index.ToExport(asset)?.ObjectName.ToString() ?? $"export {index.Index}";
            }
        }
        catch (Exception exception) when (exception is InvalidOperationException or ArgumentOutOfRangeException or NullReferenceException)
        {
            return $"reference {index.Index}";
        }

        return index.Index.ToString(CultureInfo.InvariantCulture);
    }

    private static string FormatFloat(float value) => value.ToString("0.########", CultureInfo.InvariantCulture);
}
