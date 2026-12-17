using Ofmt.Core;

namespace Ofmt.Infrastructure.Settings;

/// <summary>
/// Adopts local data written before the rename to OFMT. On first start, missing files from
/// %LOCALAPPDATA%\OnyxStudio (previous name, including settings and extracted tools) and
/// %LOCALAPPDATA%\S9Studio (older name) are copied into %LOCALAPPDATA%\OFMT. Existing files in
/// the new folder are never overwritten and the old folders are left untouched. Regenerable
/// WebView2 runtime folders are skipped. The marker file .migrated-from-legacy is written only
/// after every copy succeeded, so a failed copy is retried on the next start.
/// </summary>
public static class LegacyDataMigration
{
    public const string LegacyFolderName = OfmtIdentity.LegacyDataFolderName;
    public const string OlderLegacyFolderName = OfmtIdentity.OlderLegacyDataFolderName;
    public const string CurrentFolderName = OfmtIdentity.DataFolderName;
    public const string MarkerFileName = ".migrated-from-legacy";

    public static readonly IReadOnlyList<string> LegacyFolderNames = [LegacyFolderName, OlderLegacyFolderName];

    private const string ViewportRuntimePrefix = "viewport-runtime";

    private static readonly HashSet<string> SkippedDirectories = new(StringComparer.OrdinalIgnoreCase)
    {
        "webview2",
    };

    public static string LegacyRoot => OfmtIdentity.GetLocalDataFolder(LegacyFolderName);

    public static string OlderLegacyRoot => OfmtIdentity.GetLocalDataFolder(OlderLegacyFolderName);

    public static string CurrentRoot => OfmtIdentity.LocalDataRoot;

    public static void EnsureMigrated() => EnsureMigrated([LegacyRoot, OlderLegacyRoot], CurrentRoot);

    /// <summary>Copies missing files from <paramref name="legacyRoot"/> into <paramref name="currentRoot"/>.</summary>
    /// <returns><c>true</c> when at least one file was copied.</returns>
    public static bool EnsureMigrated(string legacyRoot, string currentRoot) => EnsureMigrated([legacyRoot], currentRoot);

    /// <summary>Copies missing files from every legacy root into <paramref name="currentRoot"/>.</summary>
    /// <returns><c>true</c> when at least one file was copied.</returns>
    public static bool EnsureMigrated(IReadOnlyList<string> legacyRoots, string currentRoot)
    {
        if (legacyRoots is null || legacyRoots.Count == 0 || string.IsNullOrWhiteSpace(currentRoot))
        {
            return false;
        }

        var copied = false;
        try
        {
            var targetRoot = Path.GetFullPath(currentRoot);
            var marker = Path.Combine(targetRoot, MarkerFileName);
            if (File.Exists(marker))
            {
                return false;
            }

            var sourceRoots = new List<string>();
            foreach (var legacyRoot in legacyRoots)
            {
                if (string.IsNullOrWhiteSpace(legacyRoot))
                {
                    continue;
                }

                string sourceRoot;
                try
                {
                    sourceRoot = Path.GetFullPath(legacyRoot);
                }
                catch (Exception exception) when (exception is ArgumentException or NotSupportedException or PathTooLongException)
                {
                    continue;
                }

                if (IsSameOrInside(sourceRoot, targetRoot) || IsSameOrInside(targetRoot, sourceRoot))
                {
                    continue;
                }

                if (Directory.Exists(sourceRoot))
                {
                    sourceRoots.Add(sourceRoot);
                }
            }

            if (sourceRoots.Count == 0)
            {
                return false;
            }

            Directory.CreateDirectory(targetRoot);
            var failed = false;
            foreach (var sourceRoot in sourceRoots)
            {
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
            .Any(part => SkippedDirectories.Contains(part) ||
                         part.StartsWith(ViewportRuntimePrefix, StringComparison.OrdinalIgnoreCase));

    private static bool IsSameOrInside(string path, string parent)
    {
        var prefix = parent.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar) +
                     Path.DirectorySeparatorChar;
        return string.Equals(path, parent, StringComparison.OrdinalIgnoreCase) ||
               path.StartsWith(prefix, StringComparison.OrdinalIgnoreCase);
    }
}
