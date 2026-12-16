using System.Text.Json;
using OnyxStudio.Core.Models;

namespace OnyxStudio.Tests;

public sealed class ViewportProtocolTests
{
    [Fact]
    public void LoadedMessage_ParsesStatsAndBounds()
    {
        const string json = """
            {
              "type": "loaded",
              "vertices": 36,
              "triangles": 12,
              "materials": 1,
              "textures": 2,
              "bounds": {
                "min": { "x": -1, "y": -1, "z": -1 },
                "max": { "x": 1, "y": 1, "z": 1 },
                "size": { "x": 2, "y": 2, "z": 2 }
              },
              "warnings": []
            }
            """;

        var message = ViewportProtocol.Parse(json);

        Assert.Equal("loaded", message.Type);
        Assert.NotNull(message.Stats);
        Assert.Equal(36, message.Stats.Vertices);
        Assert.Equal(12, message.Stats.Triangles);
        Assert.Equal(1, message.Stats.Materials);
        Assert.Equal(2, message.Stats.Textures);
        Assert.Equal(-1f, message.Stats.Bounds?.Min?.X);
        Assert.Equal(2f, message.Stats.Bounds?.Size?.Z);
    }

    [Fact]
    public void ErrorMessage_KeepsMessageAndDetails()
    {
        var message = ViewportProtocol.Parse(
            """{"type":"error","message":"Loader failed","details":"stack"}""");

        Assert.Equal("error", message.Type);
        Assert.Null(message.Stats);
        Assert.Equal("Loader failed", message.Message);
        Assert.Equal("stack", message.Details);
    }

    [Fact]
    public void MessageWithoutType_IsRejected()
    {
        Assert.Throws<JsonException>(() => ViewportProtocol.Parse("""{"vertices":1}"""));
    }
}
