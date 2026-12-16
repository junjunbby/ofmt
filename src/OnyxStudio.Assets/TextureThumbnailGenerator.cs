using ImageMagick;

namespace OnyxStudio.Assets;

/// <summary>
/// Creates a uniform 512 x 512 texture thumbnail on the same neutral
/// background used by the mesh thumbnail renderer.
/// </summary>
public sealed class TextureThumbnailGenerator
{
    public const int Size = 512;
    public const string Background = "#151A22";

    public Task<byte[]> CreateAsync(string path, CancellationToken cancellationToken) =>
        Task.Run(() => CreateCore(path, cancellationToken), cancellationToken);

    private static byte[] CreateCore(string path, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        using var source = new MagickImage(path);
        source.AutoOrient();
        source.Resize(new MagickGeometry(Size, Size) { IgnoreAspectRatio = false });

        using var canvas = new MagickImage(new MagickColor(Background), Size, Size);
        canvas.Composite(source, Gravity.Center, CompositeOperator.Over);
        canvas.Format = MagickFormat.Png32;
        return canvas.ToByteArray();
    }
}
