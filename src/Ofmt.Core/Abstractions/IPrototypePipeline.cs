using Ofmt.Core.Models;

namespace Ofmt.Core.Abstractions;

public interface IPrototypePipeline
{
    Task<PrototypeAnalysis> AnalyzeAsync(
        PipelineRequest request,
        IProgress<PipelineProgress>? progress,
        CancellationToken cancellationToken);

    Task<PipelineReport> ExportAsync(
        PrototypeAnalysis analysis,
        IProgress<PipelineProgress>? progress,
        CancellationToken cancellationToken);
}
