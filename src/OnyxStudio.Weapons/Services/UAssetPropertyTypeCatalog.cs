namespace OnyxStudio.Weapons.Services;

/// <summary>One addable property kind with its UAssetAPI type name and editor metadata.</summary>
public sealed record UAssetPropertyKindInfo(
    string Kind,
    string PropertyTypeName,
    bool IsNumeric,
    bool RequiresStructType,
    bool IsContainer,
    bool IsSchemaSupported,
    string DefaultValueText,
    string DisplayName,
    string Description);

/// <summary>
/// Single source of truth for the UAsset Workbench property kinds: aliases, UAssetAPI property
/// type names, numeric classification, struct-type requirements, schema support and descriptions.
/// Workbench, CLI and UI should delegate here instead of keeping their own copies.
/// </summary>
public static class UAssetPropertyTypeCatalog
{
    private static readonly string[] AddKindOrder =
    [
        "Bool", "Byte", "Int", "Int8", "Int16", "Int64", "UInt16", "UInt32", "UInt64",
        "Float", "Double", "Enum", "Name", "String", "Text", "Object", "SoftObject", "SoftObjectPath",
        "Struct", "RawStruct", "Array", "Set", "Map", "GameplayTagContainer", "Delegate", "MulticastDelegate", "FieldPath",
    ];

    private static readonly Dictionary<string, string> Aliases = new(StringComparer.OrdinalIgnoreCase)
    {
        ["bool"] = "Bool",
        ["boolean"] = "Bool",
        ["byte"] = "Byte",
        ["int"] = "Int",
        ["int32"] = "Int",
        ["int8"] = "Int8",
        ["sbyte"] = "Int8",
        ["int16"] = "Int16",
        ["short"] = "Int16",
        ["int64"] = "Int64",
        ["long"] = "Int64",
        ["uint16"] = "UInt16",
        ["ushort"] = "UInt16",
        ["uint32"] = "UInt32",
        ["uint"] = "UInt32",
        ["uint64"] = "UInt64",
        ["ulong"] = "UInt64",
        ["float"] = "Float",
        ["single"] = "Float",
        ["double"] = "Double",
        ["enum"] = "Enum",
        ["name"] = "Name",
        ["str"] = "String",
        ["string"] = "String",
        ["text"] = "Text",
        ["object"] = "Object",
        ["softobject"] = "SoftObject",
        ["softobjectpath"] = "SoftObjectPath",
        ["softclasspath"] = "SoftObjectPath",
        ["struct"] = "Struct",
        ["rawstruct"] = "RawStruct",
        ["delegate"] = "Delegate",
        ["multicastdelegate"] = "MulticastDelegate",
        ["multicastinlinedelegate"] = "MulticastDelegate",
        ["fieldpath"] = "FieldPath",
        ["array"] = "Array",
        ["set"] = "Set",
        ["map"] = "Map",
        ["gameplaytagcontainer"] = "GameplayTagContainer",
    };

    private static readonly Dictionary<string, UAssetPropertyKindInfo> KindMap = BuildKinds();

    public static IReadOnlyList<string> AddPropertyKindList => AddKindOrder;
    public static IReadOnlyList<string> AddPropertyKinds => AddKindOrder;
    public static IReadOnlyDictionary<string, UAssetPropertyKindInfo> Kinds => KindMap;
    public static IReadOnlyCollection<UAssetPropertyKindInfo> All => KindMap.Values;

    public static bool IsSupportedKind(string? kind) => TryNormalizeKind(kind) is not null;

    /// <summary>Alias of <see cref="IsNumericKind"/> kept for callers that use catalog names.</summary>
    public static bool IsNumeric(string? kind) => IsNumericKind(kind);

    public static bool IsNumericKind(string? kind)
    {
        var normalized = TryNormalizeKind(kind);
        return normalized is not null && KindMap[normalized].IsNumeric;
    }

    /// <summary>Normalizes an alias or property type name; returns null for unknown kinds.</summary>
    public static string? TryNormalizeKind(string? kind)
    {
        var cleaned = Clean(kind);
        if (cleaned.Length == 0)
        {
            return null;
        }

        return Aliases.TryGetValue(cleaned, out var normalized) ? normalized : null;
    }

    /// <summary>Normalizes an alias or property type name; throws with the supported kind list.</summary>
    public static string NormalizeKind(string kind)
    {
        return TryNormalizeKind(kind)
            ?? throw new NotSupportedException(
                $"Property kind '{kind}' is not supported. Supported kinds: {string.Join(", ", AddKindOrder)}.");
    }

    /// <summary>Maps a UAssetAPI property type name (for example FloatProperty) back to the editor kind.</summary>
    public static string? KindFromPropertyType(string? typeName) => TryNormalizeKind(typeName);

    public static string PropertyTypeNameForKind(string kind) => Get(kind).PropertyTypeName;
    public static bool RequiresStructType(string kind) => Get(kind).RequiresStructType;
    public static bool IsContainerKind(string kind) => Get(kind).IsContainer;
    public static bool IsSchemaSupported(string kind) => Get(kind).IsSchemaSupported;
    public static string DefaultValueText(string kind) => Get(kind).DefaultValueText;
    public static string DisplayName(string? kindOrType) => Find(kindOrType)?.DisplayName ?? (kindOrType ?? string.Empty).Trim();

    public static string Description(string? kindOrType)
    {
        var info = Find(kindOrType);
        return info is null ? StudioDescriptions.TypeDescription(kindOrType) : info.Description;
    }

    public static UAssetPropertyKindInfo? Find(string? kindOrType)
    {
        var normalized = TryNormalizeKind(kindOrType);
        return normalized is not null && KindMap.TryGetValue(normalized, out var info) ? info : null;
    }

    public static UAssetPropertyKindInfo Get(string kind)
    {
        var normalized = NormalizeKind(kind);
        return KindMap[normalized];
    }

    private static string Clean(string? kind)
    {
        var cleaned = (kind ?? string.Empty).Trim();
        if (cleaned.EndsWith("Property", StringComparison.OrdinalIgnoreCase))
        {
            cleaned = cleaned[..^"Property".Length];
        }

        return cleaned;
    }

    private static Dictionary<string, UAssetPropertyKindInfo> BuildKinds()
    {
        var entries = new (string Kind, string PropertyType, string DefaultValue, bool RequiresStruct, bool Container, bool Schema)[]
        {
            ("Bool", "BoolProperty", "false", false, false, true),
            ("Byte", "ByteProperty", "0", false, false, false),
            ("Int", "IntProperty", "0", false, false, true),
            ("Int8", "Int8Property", "0", false, false, false),
            ("Int16", "Int16Property", "0", false, false, false),
            ("Int64", "Int64Property", "0", false, false, false),
            ("UInt16", "UInt16Property", "0", false, false, false),
            ("UInt32", "UInt32Property", "0", false, false, false),
            ("UInt64", "UInt64Property", "0", false, false, false),
            ("Float", "FloatProperty", "0", false, false, true),
            ("Double", "DoubleProperty", "0", false, false, true),
            ("Enum", "EnumProperty", "None", true, false, false),
            ("Name", "NameProperty", "None", false, false, true),
            ("String", "StrProperty", "", false, false, true),
            ("Text", "TextProperty", "", false, false, true),
            ("Object", "ObjectProperty", "0", false, false, false),
            ("SoftObject", "SoftObjectProperty", "None", false, false, false),
            ("SoftObjectPath", "SoftObjectPathProperty", "None", false, false, false),
            ("Struct", "StructProperty", "", true, false, false),
            ("RawStruct", "RawStructProperty", "", true, false, false),
            ("Array", "ArrayProperty", "", false, true, false),
            ("Set", "SetProperty", "", false, true, false),
            ("Map", "MapProperty", "", false, true, false),
            ("GameplayTagContainer", "GameplayTagContainerProperty", "", false, false, false),
            ("Delegate", "DelegateProperty", "Object=0; Delegate=None", false, false, false),
            ("MulticastDelegate", "MulticastDelegateProperty", "", false, false, false),
            ("FieldPath", "FieldPathProperty", "", false, false, false),
        };

        var map = new Dictionary<string, UAssetPropertyKindInfo>(StringComparer.Ordinal);
        foreach (var entry in entries)
        {
            var numeric = entry.Kind is "Byte" or "Int" or "Int8" or "Int16" or "Int64" or "UInt16" or "UInt32" or "UInt64"
                or "Float" or "Double" or "Object";
            var description = StudioDescriptions.TypeDescription(entry.Kind);
            map[entry.Kind] = new UAssetPropertyKindInfo(
                entry.Kind,
                entry.PropertyType,
                numeric,
                entry.RequiresStruct,
                entry.Container,
                entry.Schema,
                entry.DefaultValue,
                entry.Kind,
                description);
        }

        return map;
    }
}
