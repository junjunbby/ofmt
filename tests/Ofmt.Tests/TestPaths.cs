namespace Ofmt.Tests;

internal static class TestPaths
{
    public static string Root { get; } = FindRoot();

    public static string Asset(params string[] parts) =>
        Path.Combine([Root, "assets", "test", .. parts]);

    public static string NewOutput(string name)
    {
        var path = Path.Combine(Path.GetTempPath(), "ofmt-tests", $"{name}-{Guid.NewGuid():N}");
        Directory.CreateDirectory(path);
        return path;
    }

    public static string? NewestFbx()
    {
        var fixture = Asset("fbx", "cube_textured.fbx");
        return File.Exists(fixture) ? fixture : null;
    }

    private static string FindRoot()
    {
        var current = new DirectoryInfo(AppContext.BaseDirectory);
        while (current is not null)
        {
            if (File.Exists(Path.Combine(current.FullName, "OFMT.slnx")))
            {
                return current.FullName;
            }

            current = current.Parent;
        }

        throw new InvalidOperationException("Could not locate the Ofmt workspace root.");
    }
}
