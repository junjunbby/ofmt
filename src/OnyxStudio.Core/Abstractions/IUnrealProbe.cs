using OnyxStudio.Core.Models;

namespace OnyxStudio.Core.Abstractions;

public interface IUnrealProbe
{
    Task<UnrealAvailability> DetectAsync(CancellationToken cancellationToken);
}
