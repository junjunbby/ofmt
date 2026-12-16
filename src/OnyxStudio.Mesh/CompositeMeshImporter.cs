using OnyxStudio.Core.Abstractions;
using OnyxStudio.Core.Exceptions;
using OnyxStudio.Core.Models;
using OnyxStudio.Mesh.Wavefront;

namespace OnyxStudio.Mesh;

public sealed class CompositeMeshImporter : IMeshImporter
{
    private readonly ObjMeshImporter _obj = new();
    private readonly AssimpMeshImporter _assimp = new();

    public bool Supports(string path) => _obj.Supports(path) || _assimp.Supports(path);

    public Task<MeshInfo> ImportAsync(string path, CancellationToken cancellationToken)
    {
        if (_obj.Supports(path))
        {
            return _obj.ImportAsync(path, cancellationToken);
        }

        if (_assimp.Supports(path))
        {
            return _assimp.ImportAsync(path, cancellationToken);
        }

        throw new MeshImportException(
            "mesh.unsupported_format",
            $"Unsupported mesh format: {Path.GetExtension(path)}");
    }
}
