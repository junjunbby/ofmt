using Ofmt.Infrastructure.Blender;

namespace Ofmt.Tests;

public sealed class ProcessRunnerTests
{
    [Fact]
    public async Task LongProcess_TimesOutAndIsKilled()
    {
        var runner = new BlenderProcessRunner();
        var (executable, arguments) = LongRunningProcess();

        var result = await runner.RunAsync(
            executable,
            arguments,
            TestPaths.NewOutput("process-timeout"),
            TimeSpan.FromMilliseconds(400),
            output: null,
            CancellationToken.None);

        Assert.True(result.TimedOut);
        Assert.False(result.Canceled);
        Assert.False(result.Succeeded);
    }

    [Fact]
    public async Task LongProcess_CancellationStopsTheProcess()
    {
        var runner = new BlenderProcessRunner();
        using var cancellation = new CancellationTokenSource();
        var (executable, arguments) = LongRunningProcess();

        var task = runner.RunAsync(
            executable,
            arguments,
            TestPaths.NewOutput("process-cancel"),
            TimeSpan.FromSeconds(10),
            output: null,
            cancellation.Token);
        await Task.Delay(250);
        cancellation.Cancel();
        var result = await task;

        Assert.True(result.Canceled);
        Assert.False(result.TimedOut);
    }

    /// <summary>
    /// Returns a process that stays alive for several seconds without relying on cmd.exe.
    /// On Linux the sleep binary is started directly (no shell child that could outlive a kill).
    /// </summary>
    private static (string Executable, string[] Arguments) LongRunningProcess()
    {
        if (OperatingSystem.IsWindows())
        {
            return (
                Path.Combine(Environment.SystemDirectory, "cmd.exe"),
                ["/c", "ping", "-n", "8", "127.0.0.1"]);
        }

        foreach (var candidate in new[] { "/bin/sleep", "/usr/bin/sleep" })
        {
            if (File.Exists(candidate))
            {
                return (candidate, ["8"]);
            }
        }

        return ("/bin/sh", ["-c", "exec sleep 8"]);
    }
}
