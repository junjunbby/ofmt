using Ofmt.Mesh;
using Xunit;

namespace Ofmt.Tests;

/// <summary>
/// Fact that runs normally when the bundled native Assimp library can be loaded.
/// On machines where the native library is unavailable or incompatible (for example a Linux
/// distribution whose glibc is older than the win/linux native library shipped by AssimpNetter),
/// the test is reported as skipped with the concrete loader error instead of failing.
/// Real import regressions are not hidden: once the library loads, every assertion runs.
/// </summary>
public sealed class AssimpFactAttribute : FactAttribute
{
    public AssimpFactAttribute()
    {
        if (AssimpTestSupport.SkipReason is { Length: > 0 } reason)
        {
            Skip = reason;
        }
    }
}

internal static class AssimpTestSupport
{
    public static string? SkipReason { get; } = Probe();

    private static string? Probe()
    {
        var fixture = TestPaths.Asset("fbx", "cube_textured.fbx");
        if (!File.Exists(fixture))
        {
            return $"Native Assimp check skipped: FBX fixture '{fixture}' is missing.";
        }

        try
        {
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(20));
            new AssimpMeshImporter().ImportAsync(fixture, timeout.Token).GetAwaiter().GetResult();
            return null;
        }
        catch (Exception exception) when (IsNativeLibraryLoadFailure(exception))
        {
            var inner = exception is TypeInitializationException { InnerException: not null } typeInit
                ? typeInit.InnerException!
                : exception.InnerException ?? exception;
            var detail = inner.Message.Replace('\r', ' ').Replace('\n', ' ').Trim();
            if (detail.Length > 220)
            {
                detail = detail[..220] + "…";
            }

            return "Native Assimp library is not usable on this machine; test skipped. " +
                   $"On Windows OFMT uses the bundled win-x64 assimp.dll. Loader error: {detail}";
        }
        catch (OperationCanceledException)
        {
            // A hung import is a real failure of the test environment/application, not a clean skip.
            return null;
        }
    }

    private static bool IsNativeLibraryLoadFailure(Exception exception)
    {
        for (var current = exception; current is not null; current = current.InnerException)
        {
            if (current is DllNotFoundException or BadImageFormatException or TypeInitializationException)
            {
                return true;
            }

            var message = current.Message;
            if (message.Contains("unmanaged library", StringComparison.OrdinalIgnoreCase) ||
                message.Contains("GLIBC", StringComparison.OrdinalIgnoreCase) ||
                message.Contains("libassimp", StringComparison.OrdinalIgnoreCase) ||
                message.Contains("assimp.dll", StringComparison.OrdinalIgnoreCase) ||
                message.Contains("DllImport", StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        return false;
    }
}
