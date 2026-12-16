using System.Globalization;
using System.Text;
using UAssetAPI.PropertyTypes.Objects;
using UAssetAPI.PropertyTypes.Structs;
using UAssetAPI.UnrealTypes;
using UAssetAPI.UnrealTypes.EngineEnums;

namespace OnyxStudio.Weapons.Services;

/// <summary>
/// Builds deterministic text snapshots of UAssetAPI properties and DataTable rows.
/// Unlike RawValue.ToString(), this walks nested structs, arrays, maps and text fields,
/// so a rewrite roundtrip is verified on the complete property payload.
/// </summary>
public static class UAssetPropertySnapshot
{
    public static string Capture(PropertyData property)
    {
        var builder = new StringBuilder();
        AppendProperty(builder, property);
        return builder.ToString();
    }

    public static string CaptureList(IEnumerable<PropertyData> properties)
    {
        var builder = new StringBuilder();
        AppendPropertyList(builder, properties);
        return builder.ToString();
    }

    public static string CaptureRows(IEnumerable<StructPropertyData> rows) =>
        CaptureList(rows.Cast<PropertyData>());

    private static void AppendPropertyList(StringBuilder builder, IEnumerable<PropertyData>? properties)
    {
        builder.Append('[');
        if (properties is not null)
        {
            var first = true;
            foreach (var property in properties)
            {
                if (!first)
                {
                    builder.Append(';');
                }

                first = false;
                AppendProperty(builder, property);
            }
        }

        builder.Append(']');
    }

    private static void AppendProperty(StringBuilder builder, PropertyData? property)
    {
        if (property is null)
        {
            builder.Append("null");
            return;
        }

        builder.Append('{');
        AppendString(builder, property.Name?.ToString());
        builder.Append('|')
            .Append(property.ArrayIndex.ToString(CultureInfo.InvariantCulture))
            .Append('|')
            .Append(property.PropertyGuid?.ToString("N") ?? "-")
            .Append('|')
            .Append(property.IsZero ? '1' : '0')
            .Append('|')
            .Append(((int)property.PropertyTagFlags).ToString(CultureInfo.InvariantCulture))
            .Append('|');

        switch (property)
        {
            case FloatPropertyData floatProperty:
                builder.Append("f:")
                    .Append(BitConverter.SingleToInt32Bits(floatProperty.Value).ToString("X8", CultureInfo.InvariantCulture));
                break;
            case DoublePropertyData doubleProperty:
                builder.Append("d:")
                    .Append(BitConverter.DoubleToInt64Bits(doubleProperty.Value).ToString("X16", CultureInfo.InvariantCulture));
                break;
            case IntPropertyData intProperty:
                builder.Append("i:").Append(intProperty.Value.ToString(CultureInfo.InvariantCulture));
                break;
            case Int64PropertyData int64Property:
                builder.Append("l:").Append(int64Property.Value.ToString(CultureInfo.InvariantCulture));
                break;
            case Int16PropertyData int16Property:
                builder.Append("i16:").Append(int16Property.Value.ToString(CultureInfo.InvariantCulture));
                break;
            case Int8PropertyData int8Property:
                builder.Append("i8:").Append(int8Property.Value.ToString(CultureInfo.InvariantCulture));
                break;
            case UInt64PropertyData uint64Property:
                builder.Append("u64:").Append(uint64Property.Value.ToString(CultureInfo.InvariantCulture));
                break;
            case UInt32PropertyData uint32Property:
                builder.Append("u32:").Append(uint32Property.Value.ToString(CultureInfo.InvariantCulture));
                break;
            case UInt16PropertyData uint16Property:
                builder.Append("u16:").Append(uint16Property.Value.ToString(CultureInfo.InvariantCulture));
                break;
            case BoolPropertyData boolProperty:
                builder.Append("b:").Append(boolProperty.Value ? '1' : '0');
                break;
            case BytePropertyData byteProperty:
                builder.Append("byte:").Append(byteProperty.ByteType).Append(':').Append(byteProperty.Value);
                builder.Append(':');
                AppendString(builder, byteProperty.EnumType?.ToString());
                builder.Append(':');
                AppendString(builder, byteProperty.EnumValue?.ToString());
                break;
            case EnumPropertyData enumProperty:
                builder.Append("e:");
                AppendString(builder, enumProperty.EnumType?.ToString());
                builder.Append(':');
                AppendString(builder, enumProperty.InnerType?.ToString());
                builder.Append(':');
                AppendString(builder, enumProperty.Value?.ToString());
                break;
            case NamePropertyData nameProperty:
                builder.Append("n:");
                AppendString(builder, nameProperty.Value?.ToString());
                break;
            case StrPropertyData strProperty:
                builder.Append("s:");
                AppendString(builder, strProperty.Value?.ToString());
                break;
            case ObjectPropertyData objectProperty:
                builder.Append("o:").Append(objectProperty.Value?.Index ?? 0);
                break;
            case SoftObjectPropertyData softObjectProperty:
                builder.Append("soft:");
                AppendSoftObjectPath(builder, softObjectProperty.Value);
                break;
            case SoftObjectPathPropertyData softObjectPathProperty:
                builder.Append("softpath:");
                AppendString(builder, softObjectPathProperty.Path?.ToString());
                builder.Append(':');
                AppendSoftObjectPath(builder, softObjectPathProperty.Value);
                break;
            case TextPropertyData textProperty:
                builder.Append("text:").Append(textProperty.HistoryType).Append(':').Append(textProperty.Flags)
                    .Append(':').Append(textProperty.TransformType).Append(':');
                AppendString(builder, textProperty.Value?.ToString());
                builder.Append(':');
                AppendString(builder, textProperty.TableId?.ToString());
                builder.Append(':');
                AppendString(builder, textProperty.Namespace?.ToString());
                builder.Append(':');
                AppendString(builder, textProperty.CultureInvariantString?.ToString());
                builder.Append(':');
                if (textProperty.SourceFmt is not null)
                {
                    AppendProperty(builder, textProperty.SourceFmt);
                }

                builder.Append(':');
                if (textProperty.Arguments is not null)
                {
                    foreach (var argument in textProperty.Arguments)
                    {
                        builder.Append("arg(").Append(argument.Type).Append(':');
                        AppendString(builder, FormatRaw(argument.Value));
                        builder.Append(')');
                    }
                }

                builder.Append(':');
                if (textProperty.ArgumentsData is not null)
                {
                    foreach (var argumentData in textProperty.ArgumentsData)
                    {
                        builder.Append("argd(");
                        AppendString(builder, argumentData.ArgumentName?.ToString());
                        builder.Append(':');
                        AppendFormatArgumentValue(builder, argumentData.ArgumentValue);
                        builder.Append(')');
                    }
                }

                break;
            case StructPropertyData structProperty:
                builder.Append("st:");
                AppendString(builder, structProperty.StructType?.ToString());
                builder.Append(':')
                    .Append(structProperty.StructGUID.ToString("N"))
                    .Append(':')
                    .Append(structProperty.SerializeNone ? '1' : '0')
                    .Append(':')
                    .Append(structProperty.SerializationControl)
                    .Append(':')
                    .Append(structProperty.Operation);
                AppendPropertyList(builder, structProperty.Value);
                break;
            case RawStructPropertyData rawStructProperty:
                builder.Append("rawstruct:");
                AppendString(builder, rawStructProperty.StructType?.ToString());
                builder.Append(':').Append(rawStructProperty.StructGUID.ToString("N")).Append(':')
                    .Append(BitConverter.ToString(rawStructProperty.Value ?? []));
                break;
            case GameplayTagContainerPropertyData tagContainerProperty:
                builder.Append("tags:[");
                if (tagContainerProperty.Value is not null)
                {
                    var firstTag = true;
                    foreach (var tag in tagContainerProperty.Value)
                    {
                        if (!firstTag)
                        {
                            builder.Append(';');
                        }

                        firstTag = false;
                        AppendString(builder, tag?.ToString());
                    }
                }

                builder.Append(']');
                break;
            case ArrayPropertyData arrayProperty:
                builder.Append("arr:");
                AppendString(builder, arrayProperty.ArrayType?.ToString());
                builder.Append(':');
                AppendPropertyList(builder, arrayProperty.Value);
                if (arrayProperty.DummyStruct is not null)
                {
                    AppendProperty(builder, arrayProperty.DummyStruct);
                }

                break;
            case MapPropertyData mapProperty:
                builder.Append("map:");
                AppendString(builder, mapProperty.KeyType?.ToString());
                builder.Append(':');
                AppendString(builder, mapProperty.ValueType?.ToString());
                builder.Append(':');
                if (mapProperty.Value is not null)
                {
                    foreach (var entry in mapProperty.Value)
                    {
                        AppendProperty(builder, entry.Key);
                        builder.Append('=');
                        AppendProperty(builder, entry.Value);
                        builder.Append(';');
                    }
                }

                if (mapProperty.KeysToRemove is not null)
                {
                    AppendPropertyList(builder, mapProperty.KeysToRemove);
                }

                break;
            default:
                builder.Append("raw:");
                AppendString(builder, property.PropertyType?.ToString());
                builder.Append(':');
                AppendString(builder, FormatRaw(property.RawValue));
                break;
        }

        builder.Append('}');
    }

    private static void AppendSoftObjectPath(StringBuilder builder, FSoftObjectPath path)
    {
        AppendString(builder, path.AssetPath.PackageName?.ToString());
        builder.Append(':');
        AppendString(builder, path.AssetPath.AssetName?.ToString());
        builder.Append(':');
        AppendString(builder, path.SubPathString?.ToString());
    }

    private static void AppendFormatArgumentValue(StringBuilder builder, FFormatArgumentValue argument)
    {
        builder.Append(argument.Type).Append(':');
        builder.Append(argument.Type == EFormatArgumentType.Text && argument.Value is TextPropertyData text
            ? Capture(text)
            : FormatRaw(argument.Value));
    }

    private static string FormatRaw(object? value) => value switch
    {
        null => "null",
        byte[] bytes => BitConverter.ToString(bytes),
        float single => BitConverter.SingleToInt32Bits(single).ToString("X8", CultureInfo.InvariantCulture),
        double number => BitConverter.DoubleToInt64Bits(number).ToString("X16", CultureInfo.InvariantCulture),
        IFormattable formattable => formattable.ToString(null, CultureInfo.InvariantCulture),
        _ => value.ToString() ?? string.Empty,
    };

    private static void AppendString(StringBuilder builder, string? value)
    {
        value ??= string.Empty;
        builder.Append(value.Length.ToString(CultureInfo.InvariantCulture)).Append(':').Append(value);
    }
}
