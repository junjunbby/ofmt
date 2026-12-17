using System.Collections;
using System.Globalization;
using System.Reflection;
using UAssetAPI.PropertyTypes.Objects;
using UAssetAPI.PropertyTypes.Structs;
using UAssetAPI.UnrealTypes;

namespace Ofmt.Weapons.Services;

/// <summary>
/// Generic display/edit fallback for property types that UAssetAPI exposes as structured values
/// (for example Vector, Rotator, Quat, LinearColor, Color, Guid, DateTime, IntPoint, IntVector,
/// Vector2D, Box, PerPlatform arrays). Values are edited as "X=1, Y=2, Z=3" or positional
/// "1, 2, 3". Nested values use "Min=(X=1, Y=2, Z=3), Max=(...)". Byte arrays use hex.
/// </summary>
public static class StructuredValueCodec
{
    public static bool TryDescribeMaterialInput(PropertyData property, out string typeLabel, out string text)
    {
        typeLabel = string.Empty;
        text = string.Empty;
        var type = property.GetType();
        var baseType = type.BaseType;
        while (baseType is not null && !(baseType.IsGenericType && baseType.GetGenericTypeDefinition().Name.StartsWith("MaterialInputPropertyData", StringComparison.Ordinal)))
        {
            baseType = baseType.BaseType;
        }

        if (baseType is null)
        {
            return false;
        }

        var flags = BindingFlags.Public | BindingFlags.Instance;
        object? Field(string name) => type.GetField(name, flags)?.GetValue(property);
        var expressionName = Field("ExpressionName")?.ToString() ?? "None";
        var expression = Field("Expression")?.ToString() ?? "None";
        var outputIndex = Field("OutputIndex")?.ToString() ?? "0";
        var inputName = Field("InputName")?.ToString() ?? "None";
        var mask = Field("Mask")?.ToString() ?? "0";
        var maskR = Field("MaskR")?.ToString() ?? "0";
        var maskG = Field("MaskG")?.ToString() ?? "0";
        var maskB = Field("MaskB")?.ToString() ?? "0";
        var maskA = Field("MaskA")?.ToString() ?? "0";
        var valueMember = FindValueMember(type);
        var rawValue = valueMember is null ? null : GetValue(valueMember, property);
        string constant;
        switch (rawValue)
        {
            case ColorPropertyData colorValue when colorValue.Value is System.Drawing.Color color:
                constant = $"Color(R={color.R}, G={color.G}, B={color.B}, A={color.A})";
                break;
            case VectorPropertyData vectorValue:
                constant = TryFormatValue(vectorValue.Value, 1, out var vectorText) ? vectorText : "(vector)";
                break;
            case Vector2DPropertyData vector2Value:
                constant = TryFormatValue(vector2Value.Value, 1, out var vector2Text) ? vector2Text : "(vector2)";
                break;
            case null:
                constant = "None";
                break;
            default:
                constant = FormatScalar(rawValue);
                break;
        }

        typeLabel = property.PropertyType?.ToString() ?? type.Name.Replace("PropertyData", string.Empty);
        text = $"ExpressionName={expressionName}, Expression={expression}, OutputIndex={outputIndex}, InputName={inputName}, Mask={mask} (R={maskR}, G={maskG}, B={maskB}, A={maskA}), Constant={constant}";
        return true;
    }

    public static bool TryDescribe(PropertyData property, out string typeLabel, out string text)
    {
        if (TryDescribeMaterialInput(property, out typeLabel, out text))
        {
            return true;
        }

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

        if (value is null)
        {
            return false;
        }

        if (TryDescribeSpecial(value, out typeLabel, out text))
        {
            return true;
        }

        var valueType = value.GetType();
        if (IsScalarType(valueType) || value is string || value is FString || value is FName)
        {
            return false;
        }

        if (value is Array array)
        {
            var elementType = valueType.GetElementType();
            if (elementType is null || !IsSupportedType(elementType, 1))
            {
                return false;
            }

            typeLabel = $"{elementType.Name}[]";
            if (array.Length == 0)
            {
                text = "(empty)";
                return true;
            }

            var parts = new List<string>(array.Length);
            foreach (var item in array)
            {
                if (!TryFormatValue(item, 1, out var part))
                {
                    return false;
                }

                parts.Add(part);
            }

            text = string.Join(", ", parts);
            return true;
        }

        if (value is IEnumerable)
        {
            return false;
        }

        var members = GetCompositeMembers(valueType, 1);
        if (members.Count == 0)
        {
            return false;
        }

        typeLabel = valueType.Name;
        var formatted = new List<string>(members.Count);
        foreach (var field in members)
        {
            if (!TryFormatValue(GetMemberValue(field, value), 1, out var part))
            {
                return false;
            }

            formatted.Add($"{field.Name}={part}");
        }

        text = string.Join(", ", formatted);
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

        if (TryApplySpecial(current, input, out var specialValue, out error))
        {
            SetValue(member, property, specialValue);
            return true;
        }

        if (error.Length > 0)
        {
            return false;
        }

        var text = (input ?? string.Empty).Trim();
        if (current is Array array)
        {
            var elementType = current.GetType().GetElementType();
            if (elementType is null || !IsSupportedType(elementType, 1))
            {
                return false;
            }

            if (text.Length == 0 || text.Equals("(empty)", StringComparison.OrdinalIgnoreCase))
            {
                SetValue(member, property, Array.CreateInstance(elementType, 0));
                return true;
            }

            var parts = SplitTopLevel(text);
            var result = Array.CreateInstance(elementType, parts.Count);
            for (var i = 0; i < parts.Count; i++)
            {
                if (!TryParseValue(parts[i], elementType, 1, out var item, out var itemError))
                {
                    error = $"Element {i + 1}: {itemError}";
                    return false;
                }

                result.SetValue(item, i);
            }

            SetValue(member, property, result);
            return true;
        }

        var valueType = current.GetType();
        if (IsScalarType(valueType))
        {
            return false;
        }

        var fields = GetCompositeMembers(valueType, 1);
        if (fields.Count == 0)
        {
            return false;
        }

        if (text.Length == 0)
        {
            error = $"Expected {string.Join(", ", fields.Select(field => $"{field.Name}=<{TypeName(MemberType(field))}>"))}.";
            return false;
        }

        if (!TryParseComposite(text, current, fields, 1, out error))
        {
            return false;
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

    private static bool TryDescribeSpecial(object value, out string typeLabel, out string text)
    {
        typeLabel = string.Empty;
        text = string.Empty;
        switch (value)
        {
            case Guid guid:
                typeLabel = "Guid";
                text = guid.ToString("D");
                return true;
            case DateTime dateTime:
                typeLabel = "DateTime";
                text = dateTime.ToString("O", CultureInfo.InvariantCulture);
                return true;
            case TimeSpan timeSpan:
                typeLabel = "TimeSpan";
                text = timeSpan.ToString("c", CultureInfo.InvariantCulture);
                return true;
            default:
                return false;
        }
    }

    private static bool TryApplySpecial(object current, string input, out object? value, out string error)
    {
        value = null;
        error = string.Empty;
        var text = (input ?? string.Empty).Trim();
        switch (current)
        {
            case Guid:
                if (!Guid.TryParse(text, out var guid))
                {
                    error = $"'{input}' is not a valid Guid (for example 00112233-4455-6677-8899-aabbccddeeff).";
                    return false;
                }

                value = guid;
                return true;
            case DateTime:
                if (DateTime.TryParse(text, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out var dateTime))
                {
                    value = dateTime;
                    return true;
                }

                if (long.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out var ticks) && ticks >= DateTime.MinValue.Ticks && ticks <= DateTime.MaxValue.Ticks)
                {
                    value = new DateTime(ticks);
                    return true;
                }

                error = $"'{input}' is not a valid DateTime (ISO date/time or ticks).";
                return false;
            case TimeSpan:
                if (!TimeSpan.TryParse(text, CultureInfo.InvariantCulture, out var timeSpan))
                {
                    error = $"'{input}' is not a valid TimeSpan (for example 01:30:00).";
                    return false;
                }

                value = timeSpan;
                return true;
            default:
                return false;
        }
    }

    private static List<MemberInfo> GetCompositeMembers(Type type, int depth)
    {
        var result = new List<MemberInfo>();
        if (depth > 3)
        {
            return result;
        }

        foreach (var field in type.GetFields(Flags).OrderBy(field => field.MetadataToken))
        {
            if (!field.IsInitOnly && IsSupportedType(field.FieldType, depth + 1))
            {
                result.Add(field);
            }
        }

        foreach (var property in type.GetProperties(Flags).OrderBy(property => property.MetadataToken))
        {
            if (property.CanRead && property.CanWrite && property.GetIndexParameters().Length == 0 && IsSupportedType(property.PropertyType, depth + 1))
            {
                if (!result.Any(existing => existing.Name.Equals(property.Name, StringComparison.Ordinal)))
                {
                    result.Add(property);
                }
            }
        }

        return result;
    }

    private static bool IsSupportedType(Type type, int depth)
    {
        if (IsScalarType(type) || type == typeof(Guid) || type == typeof(DateTime) || type == typeof(TimeSpan) || type == typeof(byte[]))
        {
            return true;
        }

        if (type.IsArray)
        {
            var element = type.GetElementType();
            return element is not null && IsScalarType(element);
        }

        if (depth > 3 || type.IsPrimitive || type.IsEnum || type == typeof(string) || type == typeof(FString) || type == typeof(FName))
        {
            return false;
        }

        if (typeof(IEnumerable).IsAssignableFrom(type))
        {
            return false;
        }

        return GetCompositeMembers(type, depth + 1).Count > 0;
    }

    private static bool TryFormatValue(object? value, int depth, out string text)
    {
        text = string.Empty;
        if (value is null)
        {
            text = "0";
            return true;
        }

        if (TryDescribeSpecial(value, out _, out text))
        {
            return true;
        }

        if (value is byte[] bytes)
        {
            text = UAssetRoundTripGuard.FormatHex(bytes);
            return true;
        }

        var type = value.GetType();
        if (IsScalarType(type) || value is string || value is FString || value is FName)
        {
            text = FormatScalar(value);
            return true;
        }

        if (value is Array array)
        {
            var elementType = type.GetElementType();
            if (elementType is null || !IsScalarType(elementType))
            {
                return false;
            }

            var parts = new List<string>(array.Length);
            foreach (var item in array)
            {
                parts.Add(FormatScalar(item));
            }

            text = string.Join(", ", parts);
            return true;
        }

        if (value is IEnumerable || depth > 3)
        {
            return false;
        }

        var members = GetCompositeMembers(type, depth);
        if (members.Count == 0)
        {
            return false;
        }

        var formatted = new List<string>(members.Count);
        foreach (var member in members)
        {
            if (!TryFormatValue(GetMemberValue(member, value), depth + 1, out var part))
            {
                return false;
            }

            formatted.Add($"{member.Name}={part}");
        }

        text = string.Join(", ", formatted);
        return true;
    }

    private static bool TryParseValue(string raw, Type type, int depth, out object? value, out string error)
    {
        value = null;
        error = string.Empty;
        var text = raw.Trim();
        if (type == typeof(Guid))
        {
            if (!Guid.TryParse(text, out var guid))
            {
                error = $"'{raw}' is not a valid Guid.";
                return false;
            }

            value = guid;
            return true;
        }

        if (type == typeof(DateTime))
        {
            if (DateTime.TryParse(text, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out var dateTime))
            {
                value = dateTime;
                return true;
            }

            if (long.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out var ticks) && ticks >= DateTime.MinValue.Ticks && ticks <= DateTime.MaxValue.Ticks)
            {
                value = new DateTime(ticks);
                return true;
            }

            error = $"'{raw}' is not a valid DateTime.";
            return false;
        }

        if (type == typeof(TimeSpan))
        {
            if (!TimeSpan.TryParse(text, CultureInfo.InvariantCulture, out var timeSpan))
            {
                error = $"'{raw}' is not a valid TimeSpan.";
                return false;
            }

            value = timeSpan;
            return true;
        }

        if (type == typeof(byte[]))
        {
            try
            {
                value = UAssetRoundTripGuard.ParseHex(text);
                return true;
            }
            catch (FormatException exception)
            {
                error = exception.Message;
                return false;
            }
        }

        if (IsScalarType(type))
        {
            return TryParseScalar(raw, type, out value, out error);
        }

        if (type.IsArray)
        {
            var elementType = type.GetElementType();
            if (elementType is null || !IsScalarType(elementType))
            {
                error = $"Unsupported array element type {type.GetElementType()?.Name}.";
                return false;
            }

            if (text.Length == 0 || text.Equals("(empty)", StringComparison.OrdinalIgnoreCase))
            {
                value = Array.CreateInstance(elementType, 0);
                return true;
            }

            var parts = SplitTopLevel(text);
            var array = Array.CreateInstance(elementType, parts.Count);
            for (var i = 0; i < parts.Count; i++)
            {
                if (!TryParseScalar(parts[i], elementType, out var item, out var itemError))
                {
                    error = $"Element {i + 1}: {itemError}";
                    return false;
                }

                array.SetValue(item, i);
            }

            value = array;
            return true;
        }

        if (depth > 3)
        {
            error = $"Nesting is too deep for {type.Name}.";
            return false;
        }

        var instance = Activator.CreateInstance(type);
        if (instance is null)
        {
            error = $"Cannot create {type.Name}.";
            return false;
        }

        var members = GetCompositeMembers(type, depth);
        if (members.Count == 0)
        {
            error = $"{type.Name} has no editable fields.";
            return false;
        }

        var inner = text;
        if (inner.StartsWith('(') && inner.EndsWith(')'))
        {
            inner = inner[1..^1];
        }

        if (!TryParseComposite(inner, instance, members, depth, out error))
        {
            return false;
        }

        value = instance;
        return true;
    }

    private static bool TryParseComposite(string text, object instance, List<MemberInfo> fields, int depth, out string error)
    {
        error = string.Empty;
        var tokens = SplitTopLevel(text);
        var values = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var positional = 0;
        foreach (var token in tokens)
        {
            var equals = FindTopLevelEquals(token);
            if (equals > 0)
            {
                var name = token[..equals].Trim();
                if (!fields.Any(field => field.Name.Equals(name, StringComparison.OrdinalIgnoreCase)))
                {
                    error = $"Field '{name}' is not part of {instance.GetType().Name}. Known fields: {string.Join(", ", fields.Select(field => field.Name))}.";
                    return false;
                }

                values[name] = token[(equals + 1)..].Trim();
            }
            else
            {
                if (positional >= fields.Count)
                {
                    error = $"{instance.GetType().Name} has only {fields.Count} field(s): {string.Join(", ", fields.Select(field => field.Name))}.";
                    return false;
                }

                values[fields[positional].Name] = token;
                positional++;
            }
        }

        foreach (var field in fields)
        {
            if (!values.TryGetValue(field.Name, out var raw))
            {
                continue;
            }

            if (!TryParseValue(raw, MemberType(field), depth + 1, out var converted, out var parseError))
            {
                error = $"Field '{field.Name}': {parseError}";
                return false;
            }

            SetMemberValue(field, instance, converted);
        }

        return true;
    }

    private static List<string> SplitTopLevel(string text)
    {
        var result = new List<string>();
        var current = new System.Text.StringBuilder();
        var depth = 0;
        foreach (var character in text)
        {
            if (character == '(')
            {
                depth++;
                current.Append(character);
            }
            else if (character == ')')
            {
                depth = Math.Max(0, depth - 1);
                current.Append(character);
            }
            else if ((character == ',' || character == ';') && depth == 0)
            {
                var token = current.ToString().Trim();
                if (token.Length > 0)
                {
                    result.Add(token);
                }

                current.Clear();
            }
            else
            {
                current.Append(character);
            }
        }

        var last = current.ToString().Trim();
        if (last.Length > 0)
        {
            result.Add(last);
        }

        return result;
    }

    private static int FindTopLevelEquals(string token)
    {
        var depth = 0;
        for (var i = 0; i < token.Length; i++)
        {
            if (token[i] == '(') depth++;
            else if (token[i] == ')') depth = Math.Max(0, depth - 1);
            else if (token[i] == '=' && depth == 0) return i;
        }

        return -1;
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

            if (type == typeof(FName))
            {
                value = FName.DefineDummy(null, text);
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
