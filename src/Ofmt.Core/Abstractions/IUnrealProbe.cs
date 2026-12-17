using Ofmt.Core.Models;

namespace Ofmt.Core.Abstractions;

public interface IUnrealProbe
{
    Task<UnrealAvailability> DetectAsync(CancellationToken cancellationToken);
}
