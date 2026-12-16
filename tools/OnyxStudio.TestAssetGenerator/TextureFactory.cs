using ImageMagick;

namespace OnyxStudio.TestAssetGenerator;

public static class TextureFactory
{
    public static void CreateChecker(
        string path,
        int size,
        byte[] first,
        byte[] second,
        int cells,
        bool alpha)
    {
        using var image = CreateBase(size, alpha);
        var pixels = image.GetPixels();
        var cellSize = Math.Max(1, size / cells);

        for (var y = 0; y < size; y++)
        {
            for (var x = 0; x < size; x++)
            {
                var checker = ((x / cellSize) + (y / cellSize)) % 2 == 0;
                var color = checker ? first : second;
                var shade = 0.85 + 0.15 * (y / (double)Math.Max(1, size - 1));
                var a = alpha ? color[3] : (byte)255;
                pixels.SetPixel(x, y, new byte[]
                {
                    (byte)Math.Clamp(color[0] * shade, 0, 255),
                    (byte)Math.Clamp(color[1] * shade, 0, 255),
                    (byte)Math.Clamp(color[2] * shade, 0, 255),
                    a,
                });
            }
        }

        image.Format = alpha ? MagickFormat.Png32 : MagickFormat.Png24;
        image.Write(path);
    }

    public static void CreateNormal(string path, int size)
    {
        using var image = CreateBase(size, alpha: false);
        var pixels = image.GetPixels();
        for (var y = 0; y < size; y++)
        {
            for (var x = 0; x < size; x++)
            {
                var wave = (byte)(8 * Math.Sin(x / 7.0) * Math.Cos(y / 9.0));
                pixels.SetPixel(x, y, new byte[]
                {
                    (byte)Math.Clamp(128 + wave, 0, 255),
                    (byte)Math.Clamp(128 - wave, 0, 255),
                    255,
                });
            }
        }

        image.Format = MagickFormat.Png24;
        image.Write(path);
    }

    public static void CreateAlphaPanel(string path, int size)
    {
        using var image = CreateBase(size, alpha: true);
        var pixels = image.GetPixels();
        var center = (size - 1) / 2.0;
        var radius = size * 0.28;

        for (var y = 0; y < size; y++)
        {
            for (var x = 0; x < size; x++)
            {
                var dx = x - center;
                var dy = y - center;
                var inside = Math.Sqrt(dx * dx + dy * dy) < radius;
                var checker = ((x / 16) + (y / 16)) % 2 == 0;
                var r = checker ? (byte)235 : (byte)45;
                var g = checker ? (byte)175 : (byte)190;
                var b = checker ? (byte)90 : (byte)225;
                pixels.SetPixel(x, y, new byte[] { r, g, b, inside ? (byte)0 : (byte)255 });
            }
        }

        image.Format = MagickFormat.Png32;
        image.Write(path);
    }

    public static void CreateFormatSamples(string directory)
    {
        Directory.CreateDirectory(directory);
        var pngPath = Path.Combine(directory, "sample.png");
        CreateChecker(
            pngPath,
            128,
            [232, 126, 58, 255],
            [31, 40, 55, 190],
            8,
            alpha: true);

        using var image = new MagickImage(pngPath);
        image.Format = MagickFormat.Tga;
        image.Write(Path.Combine(directory, "sample.tga"));

        image.Format = MagickFormat.Jpeg;
        image.Quality = 92;
        image.Write(Path.Combine(directory, "sample.jpg"));
    }

    private static MagickImage CreateBase(int size, bool alpha)
    {
        var background = alpha ? MagickColors.Transparent : MagickColors.Black;
        return new MagickImage(background, (uint)size, (uint)size)
        {
            Format = alpha ? MagickFormat.Png32 : MagickFormat.Png24,
        };
    }
}
