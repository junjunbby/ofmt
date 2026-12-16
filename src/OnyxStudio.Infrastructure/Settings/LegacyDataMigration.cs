namespace OnyxStudio.Infrastructure.Settings;

/// <summary>
/// Adopts local data written before the rename to Onyx Studio. On first start, files from
/// %LOCALAPPDATA%\S9Studio (settings, catalog, workspaces such as weapon_mods/exports) are copied
/// into %LOCALAPPDATA%\OnyxStudio. Existing files in the new folder are never overwritten and
/// the old folder is left untouched. Regenerable WebView2 runtime folders are skipped. The marker
/// file .migrated-from-legacy is written only after every copy succeeded, so a failed copy is
/// retried on the next start.
/// </summary>
public static class LegacyDataMigration
{
    public const string LegacyFolderName = "S9Studio";
    public const string CurrentFolderName = "OnyxStudio";
    public const string MarkerFileName = ".migrated-from-legacy";

    private static readonly HashSet<string> SkippedDirectories = new(StringComparer.OrdinalIgnoreCase)
    {
        "webview2",
        "viewport-runtime",
    };

    public static string LegacyRoot => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        LegacyFolderName);

    public static string CurrentRoot => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        CurrentFolderName);

    public static void EnsureMigrated() => EnsureMigrated(LegacyRoot, CurrentRoot);

    /// <summary>Copies missing files from <paramref name="legacyRoot"/> into <paramref name="currentRoot"/>.</summary>
    /// <returns><c>true</c> when at least one file was copied.</returns>
    public static bool EnsureMigrated(string legacyRoot, string currentRoot)
    {
        if (string.IsNullOrWhiteSpace(legacyRoot) || string.IsNullOrWhiteSpace(currentRoot))
        {
            return false;
        }

        var copied = false;
        try
        {
            var sourceRoot = Path.GetFullPath(legacyRoot);
            var targetRoot = Path.GetFullPath(currentRoot);
            if (IsSameOrInside(sourceRoot, targetRoot) || IsSameOrInside(targetRoot, sourceRoot))
            {
                return false;
            }

            if (!Directory.Exists(sourceRoot))
            {
                return false;
            }

            Directory.CreateDirectory(targetRoot);
            var marker = Path.Combine(targetRoot, MarkerFileName);
            if (File.Exists(marker))
            {
                return false;
            }

            var failed = false;
            foreach (var source in Directory.EnumerateFiles(sourceRoot, "*", SearchOption.AllDirectories))
            {
                var relative = Path.GetRelativePath(sourceRoot, source);
                if (IsSkipped(relative))
                {
                    continue;
                }

                var target = Path.Combine(targetRoot, relative);
                if (File.Exists(target))
                {
                    continue;
                }

                try
                {
                    Directory.CreateDirectory(Path.GetDirectoryName(target)!);
                    File.Copy(source, target, overwrite: false);
                    copied = true;
                }
                catch (IOException)
                {
                    // A locked or vanishing source file is retried on the next start.
                    failed = true;
                }
                catch (UnauthorizedAccessException)
                {
                    failed = true;
                }
            }

            if (!failed)
            {
                try
                {
                    File.WriteAllText(marker, DateTimeOffset.UtcNow.ToString("O"));
                }
                catch (IOException)
                {
                }
                catch (UnauthorizedAccessException)
                {
                }
            }
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or NotSupportedException or ArgumentException)
        {
            // Migration is best-effort and must never block startup.
        }

        return copied;
    }

    private static bool IsSkipped(string relativePath) =>
        relativePath.Split(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)
            .Any(part => SkippedDirectories.Contains(part));

    private static bool IsSameOrInside(string path, string parent)
    {
        var prefix = parent.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar) +
                     Path.DirectorySeparatorChar;
        return string.Equals(path, parent, StringComparison.OrdinalIgnoreCase) ||
               path.StartsWith(prefix, StringComparison.OrdinalIgnoreCase);
    }
}
