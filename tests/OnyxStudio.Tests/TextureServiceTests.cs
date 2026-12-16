using OnyxStudio.Textures;

namespace OnyxStudio.Tests;

public sealed class TextureServiceTests
{
    private readonly MagickTextureService _service = new();

    [Theory]
    [InlineData("sample.png")]
    [InlineData("sample.tga")]
    [InlineData("sample.jpg")]
    public async Task SupportedFormats_AreReadable(string fileName)
    {
        var texture = await _service.InspectAsync(
            TestPaths.Asset("texture_formats", fileName),
            CancellationToken.None);

        Assert.True(texture.Width > 0);
        Assert.True(texture.Height > 0);
        Assert.False(string.IsNullOrWhiteSpace(texture.Sha256));
    }

    [Fact]
    public async Task AlphaPng_DetectsTransparentPixels()
    {
        var texture = await _service.InspectAsync(
            TestPaths.Asset("alpha_panel", "T_Alpha_D.png"),
            CancellationToken.None);

        Assert.True(texture.HasAlpha);
        Assert.True(texture.HasTransparentPixels);
    }

    [Fact]
    public async Task ExportPng_CreatesPreviewAndPreservesAlpha()
    {
        var output = TestPaths.NewOutput("texture-export");
        var textureDirectory = Path.Combine(output, "textures");
        var previewDirectory = Path.Combine(output, "previews");

        var result = await _service.ExportPngAsync(
            TestPaths.Asset("alpha_panel", "T_Alpha_D.png"),
            textureDirectory,
            previewDirectory,
            CancellationToken.None);

        Assert.True(result.Exported);
        Assert.NotNull(result.ExportedPath);
        Assert.True(File.Exists(result.ExportedPath));
        Assert.True(File.Exists(result.Source.PreviewPath));
        Assert.True(result.Source.HasTransparentPixels);
        Assert.Equal(
            new byte[] { 0x89, 0x50, 0x4E, 0x47 },
            (await File.ReadAllBytesAsync(result.ExportedPath!, CancellationToken.None))[..4]);

        Directory.Delete(output, recursive: true);
    }

    [Fact]
    public async Task JpgExport_RecordsLossOfAlphaChannelWarning()
    {
        var output = TestPaths.NewOutput("texture-jpg");
        var result = await _service.ExportPngAsync(
            TestPaths.Asset("texture_formats", "sample.jpg"),
            Path.Combine(output, "textures"),
            Path.Combine(output, "previews"),
            CancellationToken.None);

        Assert.False(result.Source.HasAlpha);
        Assert.Contains(result.Warnings, warning => warning.Contains("alpha", StringComparison.OrdinalIgnoreCase));

        Directory.Delete(output, recursive: true);
    }
}
