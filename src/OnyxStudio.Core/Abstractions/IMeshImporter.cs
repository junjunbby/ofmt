using OnyxStudio.Core.Models;

namespace OnyxStudio.Core.Abstractions;

public interface IMeshImporter
{
    bool Supports(string path);

    Task<MeshInfo> ImportAsync(string path, CancellationToken cancellationToken);
}
