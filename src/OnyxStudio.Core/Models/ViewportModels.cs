using System.Text.Json;

namespace OnyxStudio.Core.Models;

public sealed class ViewportStats
{
    public int Vertices { get; set; }

    public int Triangles { get; set; }

    public int Materials { get; set; }

    public int Textures { get; set; }

    public ViewportBounds? Bounds { get; set; }

    public string[]? Warnings { get; set; }
}

public sealed class ViewportBounds
{
    public ViewportVector? Min { get; set; }

    public ViewportVector? Max { get; set; }

    public ViewportVector? Size { get; set; }
}

public sealed class ViewportVector
{
    public float X { get; set; }

    public float Y { get; set; }

    public float Z { get; set; }
}

public sealed record ViewportMessage(
    string Type,
    ViewportStats? Stats,
    string? Message,
    string? Details);

public static class ViewportProtocol
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
    };

    public static ViewportMessage Parse(string json)
    {
        using var document = JsonDocument.Parse(json);
        var root = document.RootElement;
        if (!root.TryGetProperty("type", out var typeElement) ||
            string.IsNullOrWhiteSpace(typeElement.GetString()))
        {
            throw new JsonException("The viewport message has no type.");
        }

        var type = typeElement.GetString()!;
        return type switch
        {
            "loaded" => new ViewportMessage(
                type,
                JsonSerializer.Deserialize<ViewportStats>(json, JsonOptions)
                    ?? throw new JsonException("The viewport returned no statistics."),
                null,
                null),
            "error" => new ViewportMessage(
                type,
                null,
                root.TryGetProperty("message", out var message) ? message.GetString() : "The viewport reported an error.",
                root.TryGetProperty("details", out var details) ? details.GetString() : null),
            _ => new ViewportMessage(type, null, null, null),
        };
    }
}
