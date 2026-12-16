namespace OnyxStudio.Tests;

internal static class TestPaths
{
    public static string Root { get; } = FindRoot();

    public static string Asset(params string[] parts) =>
        Path.Combine([Root, "assets", "test", .. parts]);

    public static string NewOutput(string name)
    {
        var path = Path.Combine(Path.GetTempPath(), "onyxstudio-tests", $"{name}-{Guid.NewGuid():N}");
        Directory.CreateDirectory(path);
        return path;
    }

    public static string? NewestFbx()
    {
        var runs = Path.Combine(Root, "artifacts", "phase2", "runs");
        if (!Directory.Exists(runs))
        {
            return null;
        }

        return Directory.EnumerateFiles(runs, "*.fbx", SearchOption.AllDirectories)
            .OrderByDescending(File.GetLastWriteTimeUtc)
            .FirstOrDefault();
    }

    private static string FindRoot()
    {
        var current = new DirectoryInfo(AppContext.BaseDirectory);
        while (current is not null)
        {
            if (File.Exists(Path.Combine(current.FullName, "OnyxStudio.slnx")))
            {
                return current.FullName;
            }

            current = current.Parent;
        }

        throw new InvalidOperationException("Could not locate the OnyxStudio workspace root.");
    }
}
