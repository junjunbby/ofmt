using Ofmt.Core.Models;

namespace Ofmt.Core.Abstractions;

public interface IMeshImporter
{
    bool Supports(string path);

    Task<MeshInfo> ImportAsync(string path, CancellationToken cancellationToken);
}
