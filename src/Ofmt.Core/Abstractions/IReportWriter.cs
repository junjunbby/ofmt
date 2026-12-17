using Ofmt.Core.Models;

namespace Ofmt.Core.Abstractions;

public interface IReportWriter
{
    Task WriteManifestAsync(ManifestDocument manifest, string path, CancellationToken cancellationToken);

    Task WriteReportAsync(PipelineReport report, string path, CancellationToken cancellationToken);
}
