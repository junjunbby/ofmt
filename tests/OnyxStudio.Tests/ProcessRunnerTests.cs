using OnyxStudio.Infrastructure.Blender;

namespace OnyxStudio.Tests;

public sealed class ProcessRunnerTests
{
    [Fact]
    public async Task LongProcess_TimesOutAndIsKilled()
    {
        var runner = new BlenderProcessRunner();

        var result = await runner.RunAsync(
            CmdPath(),
            ["/c", "ping", "-n", "8", "127.0.0.1"],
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

        var task = runner.RunAsync(
            CmdPath(),
            ["/c", "ping", "-n", "8", "127.0.0.1"],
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

    private static string CmdPath() => Path.Combine(Environment.SystemDirectory, "cmd.exe");
}
