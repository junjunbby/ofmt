using OnyxStudio.Core.Models;

namespace OnyxStudio.Core.Abstractions;

/// <summary>
/// Renders a square PNG thumbnail for a mesh. The implementation owns the
/// render engine; the asset importer only stores the returned bytes.
/// </summary>
public interface IMeshThumbnailRenderer
{
    Task<byte[]?> RenderAsync(MeshInfo mesh, int size, CancellationToken cancellationToken);
}
