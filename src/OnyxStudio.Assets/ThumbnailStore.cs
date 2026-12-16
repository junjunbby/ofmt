namespace OnyxStudio.Assets;

/// <summary>
/// Content-addressed thumbnail cache. The file name is the SHA-256 of the
/// source asset, so the same content always maps to the same thumbnail.
/// </summary>
public sealed class ThumbnailStore
{
    public ThumbnailStore(string? root = null)
    {
        Root = Path.GetFullPath(root ?? Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "OnyxStudio",
            "cache",
            "thumbs"));
        Directory.CreateDirectory(Root);
    }

    public string Root { get; }

    public string GetPath(string sha256)
    {
        ValidateHash(sha256);
        return Path.Combine(Root, sha256[..2], $"{sha256}.png");
    }

    public bool Exists(string sha256) => File.Exists(GetPath(sha256));

    public async Task<string> SaveAsync(string sha256, byte[] png, CancellationToken cancellationToken)
    {
        if (png.Length == 0)
        {
            throw new ArgumentException("The thumbnail is empty.", nameof(png));
        }

        var path = GetPath(sha256);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var temporary = $"{path}.{Guid.NewGuid():N}.tmp";
        await File.WriteAllBytesAsync(temporary, png, cancellationToken);
        File.Move(temporary, path, overwrite: true);
        return path;
    }

    public void Delete(string sha256)
    {
        var path = GetPath(sha256);
        if (File.Exists(path))
        {
            File.Delete(path);
        }
    }

    private static void ValidateHash(string sha256)
    {
        if (sha256.Length != 64 || !sha256.All(Uri.IsHexDigit))
        {
            throw new ArgumentException("The thumbnail key must be a SHA-256 hex string.", nameof(sha256));
        }
    }
}
