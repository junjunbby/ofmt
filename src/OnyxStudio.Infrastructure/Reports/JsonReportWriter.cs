using System.Text.Json;
using System.Text.Json.Serialization;
using OnyxStudio.Core.Abstractions;
using OnyxStudio.Core.Models;

namespace OnyxStudio.Infrastructure.Reports;

public sealed class JsonReportWriter : IReportWriter
{
    private readonly JsonSerializerOptions _options = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        DictionaryKeyPolicy = JsonNamingPolicy.CamelCase,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        Converters =
        {
            new JsonStringEnumConverter(JsonNamingPolicy.CamelCase),
            new Vector3JsonConverter(),
        },
    };

    public Task WriteManifestAsync(ManifestDocument manifest, string path, CancellationToken cancellationToken)
    {
        return WriteAsync(manifest, path, cancellationToken);
    }

    public Task WriteReportAsync(PipelineReport report, string path, CancellationToken cancellationToken)
    {
        return WriteAsync(report, path, cancellationToken);
    }

    private async Task WriteAsync<T>(T value, string path, CancellationToken cancellationToken)
    {
        var fullPath = Path.GetFullPath(path);
        Directory.CreateDirectory(Path.GetDirectoryName(fullPath)!);
        var temporaryPath = $"{fullPath}.{Guid.NewGuid():N}.tmp";

        try
        {
            await using (var stream = new FileStream(
                             temporaryPath,
                             FileMode.CreateNew,
                             FileAccess.Write,
                             FileShare.None,
                             bufferSize: 64 * 1024,
                             useAsync: true))
            {
                await JsonSerializer.SerializeAsync(stream, value, _options, cancellationToken);
                await stream.FlushAsync(cancellationToken);
            }

            File.Move(temporaryPath, fullPath, overwrite: true);
        }
        finally
        {
            if (File.Exists(temporaryPath))
            {
                File.Delete(temporaryPath);
            }
        }
    }
}
