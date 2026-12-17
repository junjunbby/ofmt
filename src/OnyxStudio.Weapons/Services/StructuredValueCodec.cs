using System.Globalization;
using System.Reflection;
using UAssetAPI.PropertyTypes.Objects;
using UAssetAPI.UnrealTypes;

namespace OnyxStudio.Weapons.Services;

/// <summary>
/// Generic display/edit fallback for property types that UAssetAPI exposes as structured values
/// (for example Vector, Rotator, Quat, LinearColor, Color, Guid, IntPoint, IntVector, Vector2D).
/// Values are edited as "X=1, Y=2, Z=3" or positional "1, 2, 3". Byte arrays use hex.
/// </summary>
public static class StructuredValueCodec
{
    public static bool TryDescribe(PropertyData property, out string typeLabel, out string text)
    {
        typeLabel = string.Empty;
        text = string.Empty;
        var member = FindValueMember(property.GetType());
        if (member is null)
        {
            return false;
        }

        var value = GetValue(member, property);
        if (value is byte[] bytes)
        {
            typeLabel = "Raw bytes";
            text = UAssetRoundTripGuard.FormatHex(bytes);
            return true;
        }

        if (value is null || value is string || value is FString || value is FName || value.GetType().IsPrimitive || value.GetType().IsEnum)
        {
            return false;
        }

        var valueType = value.GetType();
        if (valueType.IsArray || typeof(System.Collections.IEnumerable).IsAssignableFrom(valueType))
        {
            return false;
        }

        var fields = GetScalarMembers(valueType);
        if (fields.Count == 0)
        {
            return false;
        }

        typeLabel = valueType.Name;
        text = string.Join(", ", fields.Select(field => $"{field.Name}={FormatScalar(GetMemberValue(field, value))}"));
        return true;
    }

    public static bool TryApply(PropertyData property, string input, out string error)
    {
        error = string.Empty;
        var member = FindValueMember(property.GetType());
        if (member is null)
        {
            return false;
        }

        var current = GetValue(member, property);
        if (current is byte[] || IsByteArrayMember(member))
        {
            try
            {
                SetValue(member, property, UAssetRoundTripGuard.ParseHex(input));
                return true;
            }
            catch (FormatException exception)
            {
                error = exception.Message;
                return false;
            }
        }

        if (current is null)
        {
            return false;
        }

        var valueType = current.GetType();
        var fields = GetScalarMembers(valueType);
        if (fields.Count == 0)
        {
            return false;
        }

        var text = (input ?? string.Empty).Trim();
        if (text.Length == 0)
        {
            error = $"Expected {string.Join(", ", fields.Select(field => $"{field.Name}=<{TypeName(MemberType(field))}>"))}.";
            return false;
        }

        var tokens = text.Split([',', ';'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        var values = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var positional = 0;
        foreach (var token in tokens)
        {
            var equals = token.IndexOf('=');
            if (equals > 0)
            {
                var name = token[..equals].Trim();
                if (!fields.Any(field => field.Name.Equals(name, StringComparison.OrdinalIgnoreCase)))
                {
                    error = $"Field '{name}' is not part of {valueType.Name}. Known fields: {string.Join(", ", fields.Select(field => field.Name))}.";
                    return false;
                }

                values[name] = token[(equals + 1)..].Trim();
            }
            else
            {
                if (positional >= fields.Count)
                {
                    error = $"{valueType.Name} has only {fields.Count} field(s): {string.Join(", ", fields.Select(field => field.Name))}.";
                    return false;
                }

                values[fields[positional].Name] = token;
                positional++;
            }
        }

        var parsed = new object?[fields.Count];
        for (var i = 0; i < fields.Count; i++)
        {
            var field = fields[i];
            if (!values.TryGetValue(field.Name, out var raw))
            {
                parsed[i] = GetMemberValue(field, current);
                continue;
            }

            if (!TryParseScalar(raw, MemberType(field), out var converted, out var parseError))
            {
                error = $"Field '{field.Name}': {parseError}";
                return false;
            }

            parsed[i] = converted;
        }

        for (var i = 0; i < fields.Count; i++)
        {
            SetMemberValue(fields[i], current, parsed[i]);
        }

        SetValue(member, property, current);
        return true;
    }

    private static readonly BindingFlags Flags = BindingFlags.Public | BindingFlags.Instance;

    private static MemberInfo? FindValueMember(Type type) =>
        (MemberInfo?)type.GetProperty("Value", Flags) ?? type.GetField("Value", Flags);

    private static Type MemberType(MemberInfo member) =>
        member switch
        {
            PropertyInfo property => property.PropertyType,
            FieldInfo field => field.FieldType,
            _ => typeof(object),
        };

    private static bool IsByteArrayMember(MemberInfo member) => MemberType(member) == typeof(byte[]);

    private static object? GetValue(MemberInfo member, object instance) =>
        member switch
        {
            PropertyInfo property => property.GetValue(instance),
            FieldInfo field => field.GetValue(instance),
            _ => null,
        };

    private static void SetValue(MemberInfo member, object instance, object? value)
    {
        if (member is PropertyInfo property)
        {
            if (!property.CanWrite)
            {
                throw new InvalidOperationException($"Property '{property.Name}' is read-only.");
            }

            property.SetValue(instance, value);
        }
        else if (member is FieldInfo field)
        {
            field.SetValue(instance, value);
        }
    }

    private static List<MemberInfo> GetScalarMembers(Type type)
    {
        var result = new List<MemberInfo>();
        foreach (var field in type.GetFields(Flags).OrderBy(field => field.MetadataToken))
        {
            if (!field.IsInitOnly && IsScalarType(field.FieldType))
            {
                result.Add(field);
            }
        }

        foreach (var property in type.GetProperties(Flags).OrderBy(property => property.MetadataToken))
        {
            if (property.CanRead && property.CanWrite && property.GetIndexParameters().Length == 0 && IsScalarType(property.PropertyType))
            {
                if (!result.Any(existing => existing.Name.Equals(property.Name, StringComparison.Ordinal)))
                {
                    result.Add(property);
                }
            }
        }

        return result;
    }

    private static bool IsScalarType(Type type) =>
        type.IsPrimitive || type.IsEnum || type == typeof(string) || type == typeof(decimal) || type == typeof(FString) || type == typeof(FName);

    private static object? GetMemberValue(MemberInfo member, object instance) => member switch
    {
        FieldInfo field => field.GetValue(instance),
        PropertyInfo property => property.GetValue(instance),
        _ => null,
    };

    private static void SetMemberValue(MemberInfo member, object instance, object? value)
    {
        if (member is FieldInfo field)
        {
            field.SetValue(instance, value);
        }
        else if (member is PropertyInfo property)
        {
            property.SetValue(instance, value);
        }
    }

    private static string FormatScalar(object? value) => value switch
    {
        null => "0",
        float single => single.ToString("G9", CultureInfo.InvariantCulture),
        double number => number.ToString("G17", CultureInfo.InvariantCulture),
        bool flag => flag ? "true" : "false",
        IFormattable formattable => formattable.ToString(null, CultureInfo.InvariantCulture),
        _ => value.ToString() ?? string.Empty,
    };

    private static string TypeName(Type type) => type.Name;

    private static bool TryParseScalar(string raw, Type type, out object? value, out string error)
    {
        value = null;
        error = string.Empty;
        var text = raw.Trim();
        try
        {
            if (type == typeof(bool))
            {
                if (!bool.TryParse(text, out var flag))
                {
                    if (text == "1") flag = true;
                    else if (text == "0") flag = false;
                    else
                    {
                        error = $"'{raw}' is not a Bool (true/false).";
                        return false;
                    }
                }

                value = flag;
                return true;
            }

            if (type == typeof(string))
            {
                value = raw;
                return true;
            }

            if (type == typeof(FString))
            {
                value = new FString(raw);
                return true;
            }

            if (type == typeof(float))
            {
                if (!float.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var single) || float.IsNaN(single) || float.IsInfinity(single))
                {
                    error = $"'{raw}' is not a finite Float.";
                    return false;
                }

                value = single;
                return true;
            }

            if (type == typeof(double))
            {
                if (!double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var number) || double.IsNaN(number) || double.IsInfinity(number))
                {
                    error = $"'{raw}' is not a finite Double.";
                    return false;
                }

                value = number;
                return true;
            }

            if (type.IsEnum)
            {
                value = Enum.Parse(type, text, ignoreCase: true);
                return true;
            }

            value = Convert.ChangeType(text, type, CultureInfo.InvariantCulture);
            return true;
        }
        catch (Exception exception) when (exception is FormatException or OverflowException or InvalidCastException or ArgumentException)
        {
            error = $"'{raw}' is not a valid {type.Name}: {exception.Message}";
            return false;
        }
    }
}
