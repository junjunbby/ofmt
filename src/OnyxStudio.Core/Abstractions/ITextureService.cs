using OnyxStudio.Core.Models;

namespace OnyxStudio.Core.Abstractions;

public interface ITextureService
{
    bool Supports(string path);

    Task<TextureInfo> InspectAsync(string path, CancellationToken cancellationToken);

    Task<TextureResult> ExportPngAsync(
        string sourcePath,
        string outputDirectory,
        string previewDirectory,
        CancellationToken cancellationToken);
}
