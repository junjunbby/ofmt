using OnyxStudio.Core.Models;

namespace OnyxStudio.Core.Abstractions;

public interface IReportWriter
{
    Task WriteManifestAsync(ManifestDocument manifest, string path, CancellationToken cancellationToken);

    Task WriteReportAsync(PipelineReport report, string path, CancellationToken cancellationToken);
}
