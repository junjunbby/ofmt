using System.Text.Json;
using OnyxStudio.Weapons.Models;
using UAssetAPI;
using UAssetAPI.UnrealTypes;

namespace OnyxStudio.Weapons.Services;

/// <summary>
/// Pure serialization helpers extracted from the UAsset Workbench: clipboard payload JSON and
/// map struct type overrides. Kept free of UI and workbench state so they are easy to test.
/// </summary>
public static class UAssetClipboardCodec
{
    public static string SerializeClipboard(UAssetClipboardPayload payload)
    {
        if (payload is null)
        {
            throw new InvalidOperationException("Nothing is on the clipboard. Copy a property, row, element or map entry first.");
        }

        return JsonSerializer.Serialize(payload);
    }

    public static UAssetClipboardPayload ParseClipboard(string? clipboardText)
    {
        if (string.IsNullOrWhiteSpace(clipboardText))
        {
            throw new InvalidOperationException("The Onyx Studio clipboard is empty. Copy a property, row, element or map entry first.");
        }

        try
        {
            var payload = JsonSerializer.Deserialize<UAssetClipboardPayload>(clipboardText);
            if (payload is null || string.IsNullOrWhiteSpace(payload.Summary))
            {
                throw new InvalidOperationException("The clipboard does not contain an Onyx Studio asset entry.");
            }

            return payload;
        }
        catch (JsonException exception)
        {
            throw new InvalidOperationException(
                "The clipboard does not contain an Onyx Studio asset entry (invalid clipboard data). Copy the entry again inside Onyx Studio.", exception);
        }
    }

    /// <summary>
    /// Parses UAssetGUI-style map struct type overrides. Accepts lines of the form
    /// "MapPropertyName=KeyStruct:ValueStruct" (semicolon or newline separated). An empty side
    /// is allowed, for example "Items=:LinearColor" or "Ids=Guid:".
    /// </summary>
    public static IReadOnlyDictionary<string, string> ParseMapStructOverrides(string? text)
    {
        var result = new Dictionary<string, string>(StringComparer.Ordinal);
        if (string.IsNullOrWhiteSpace(text))
        {
            return result;
        }

        var lines = text.Replace("\r\n", "\n").Replace('\r', '\n')
            .Split(['\n', ';'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        foreach (var rawLine in lines)
        {
            var line = rawLine.Trim();
            if (line.Length == 0 || line.StartsWith('#') || line.StartsWith("//", StringComparison.Ordinal))
            {
                continue;
            }

            var equals = line.IndexOf('=');
            if (equals <= 0 || equals == line.Length - 1)
            {
                throw new InvalidOperationException(
                    $"Map struct type override '{line}' is not valid. Use MapPropertyName=KeyStruct:ValueStruct, for example Tracks=MovieSceneTrackIdentifier:MovieSceneTrackIdentifier.");
            }

            var name = line[..equals].Trim();
            var value = NormalizeMapStructOverrideValue(line[(equals + 1)..]);
            if (name.Length == 0 || value is null)
            {
                throw new InvalidOperationException(
                    $"Map struct type override '{line}' needs a property name and at least one struct type. Use MapPropertyName=KeyStruct:ValueStruct.");
            }

            result[name] = value;
        }

        return result;
    }

    public static string FormatMapStructOverrides(IEnumerable<KeyValuePair<string, string>>? overrides)
    {
        if (overrides is null)
        {
            return string.Empty;
        }

        return string.Join(Environment.NewLine, overrides
            .Where(pair => !string.IsNullOrWhiteSpace(pair.Key) && !string.IsNullOrWhiteSpace(pair.Value))
            .OrderBy(pair => pair.Key, StringComparer.Ordinal)
            .Select(pair => $"{pair.Key.Trim()}={pair.Value.Trim()}"));
    }

    public static string? NormalizeMapStructOverrideValue(string? value)
    {
        var raw = (value ?? string.Empty).Trim();
        if (raw.Length == 0)
        {
            return null;
        }

        var colon = raw.IndexOf(':');
        var keyType = colon >= 0 ? raw[..colon].Trim() : raw;
        var valueType = colon >= 0 ? raw[(colon + 1)..].Trim() : string.Empty;
        if (keyType.Length == 0 && valueType.Length == 0)
        {
            return null;
        }

        if (keyType.Length > 0 && (keyType.Contains('=') || keyType.Contains(';')) ||
            valueType.Length > 0 && (valueType.Contains('=') || valueType.Contains(';')))
        {
            throw new InvalidOperationException(
                $"Map struct type override '{raw}' contains '=' or ';' inside a struct type name. Use MapPropertyName=KeyStruct:ValueStruct.");
        }

        return $"{keyType}:{valueType}";
    }

    public static void ApplyMapStructTypeOverrides(UAsset asset, IReadOnlyDictionary<string, string> overrides)
    {
        foreach (var pair in overrides)
        {
            var colon = pair.Value.IndexOf(':');
            var keyType = colon >= 0 ? pair.Value[..colon] : pair.Value;
            var valueType = colon >= 0 ? pair.Value[(colon + 1)..] : string.Empty;
            asset.MapStructTypeOverride[pair.Key] = new Tuple<FString, FString>(
                keyType.Length == 0 ? null! : new FString(keyType),
                valueType.Length == 0 ? null! : new FString(valueType));
        }
    }
}
