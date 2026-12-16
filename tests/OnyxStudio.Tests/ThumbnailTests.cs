using ImageMagick;
using OnyxStudio.Assets;

namespace OnyxStudio.Tests;

public sealed class ThumbnailTests
{
    [Fact]
    public async Task TextureThumbnailIsUniform512Png()
    {
        var directory = TestPaths.NewOutput("thumbnail");
        var source = Path.Combine(directory, "wide.png");
        Directory.CreateDirectory(directory);
        using (var sourceImage = new MagickImage(new MagickColor("#37D6C4"), 64u, 16u))
        {
            sourceImage.Format = MagickFormat.Png32;
            sourceImage.Write(source);
        }

        var generator = new TextureThumbnailGenerator();
        var bytes = await generator.CreateAsync(source, CancellationToken.None);

        using var image = new MagickImage(bytes);
        Assert.Equal(512, (int)image.Width);
        Assert.Equal(512, (int)image.Height);
        Assert.Equal(MagickFormat.Png, image.Format);

        var pixels = image.GetPixels().ToByteArray(PixelMapping.RGBA)!;
        Assert.Equal(21, pixels[0]);
        Assert.Equal(26, pixels[1]);
        Assert.Equal(34, pixels[2]);

        var center = ((256 * 512) + 256) * 4;
        Assert.Equal(0x37, pixels[center]);
        Assert.Equal(0xD6, pixels[center + 1]);
        Assert.Equal(0xC4, pixels[center + 2]);
    }

    [Fact]
    public async Task ThumbnailStoreIsContentAddressed()
    {
        var root = TestPaths.NewOutput("thumbnail-store");
        var store = new ThumbnailStore(root);
        var hash = new string('a', 64);
        using var image = new MagickImage(new MagickColor("#151A22"), 8u, 8u);
        image.Format = MagickFormat.Png32;

        var path = await store.SaveAsync(hash, image.ToByteArray(), CancellationToken.None);
        Assert.Equal(store.GetPath(hash), path);
        Assert.True(File.Exists(path));
        Assert.True(store.Exists(hash));

        store.Delete(hash);
        Assert.False(store.Exists(hash));
    }

    [Fact]
    public void ThumbnailStoreRejectsInvalidHash()
    {
        var store = new ThumbnailStore(TestPaths.NewOutput("thumbnail-invalid"));
        Assert.Throws<ArgumentException>(() => store.GetPath("not-a-hash"));
    }
}
