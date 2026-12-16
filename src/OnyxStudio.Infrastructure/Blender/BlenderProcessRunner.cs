using System.Diagnostics;
using System.Text;
using OnyxStudio.Core.Exceptions;
using OnyxStudio.Core.Models;

namespace OnyxStudio.Infrastructure.Blender;

public sealed class BlenderProcessRunner
{
    private const int MaxCapturedLines = 4000;

    public async Task<BlenderRunResult> RunAsync(
        string executablePath,
        IReadOnlyList<string> arguments,
        string workingDirectory,
        TimeSpan timeout,
        IProgress<string>? output,
        CancellationToken cancellationToken)
    {
        if (!File.Exists(executablePath))
        {
            throw new BlenderException(
                "blender.executable_missing",
                $"Blender executable not found: {executablePath}");
        }

        Directory.CreateDirectory(workingDirectory);
        var stdout = new StringBuilder();
        var stderr = new StringBuilder();
        var lines = new List<string>();
        var sync = new object();
        var started = Stopwatch.StartNew();

        var startInfo = new ProcessStartInfo
        {
            FileName = executablePath,
            WorkingDirectory = workingDirectory,
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8,
        };

        foreach (var argument in arguments)
        {
            startInfo.ArgumentList.Add(argument);
        }

        using var process = new Process { StartInfo = startInfo, EnableRaisingEvents = true };
        process.OutputDataReceived += (_, eventArgs) => Append(eventArgs.Data, stdout, lines, sync, output);
        process.ErrorDataReceived += (_, eventArgs) => Append(eventArgs.Data, stderr, lines, sync, output);

        try
        {
            if (!process.Start())
            {
                throw new BlenderException("blender.start_failed", "Blender did not start.");
            }
        }
        catch (Exception exception) when (exception is not BlenderException)
        {
            throw new BlenderException(
                "blender.start_failed",
                "Blender could not be started.",
                exception.Message,
                exception);
        }

        process.BeginOutputReadLine();
        process.BeginErrorReadLine();

        var timedOut = false;
        var canceled = false;
        using var timeoutSource = new CancellationTokenSource(timeout);
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(
            cancellationToken,
            timeoutSource.Token);

        try
        {
            await process.WaitForExitAsync(linked.Token);
        }
        catch (OperationCanceledException)
        {
            canceled = cancellationToken.IsCancellationRequested;
            timedOut = !canceled;
            TryKill(process);
        }

        // WaitForExitAsync can return before the asynchronous output events
        // are flushed. The synchronous overload drains them.
        try
        {
            process.WaitForExit(5000);
        }
        catch (InvalidOperationException)
        {
            // The process was already cleaned up.
        }

        started.Stop();
        lock (sync)
        {
            return new BlenderRunResult(
                process.HasExited ? process.ExitCode : -1,
                stdout.ToString(),
                stderr.ToString(),
                timedOut,
                canceled,
                started.Elapsed,
                lines.ToArray());
        }
    }

    private static void Append(
        string? line,
        StringBuilder text,
        ICollection<string> lines,
        object sync,
        IProgress<string>? output)
    {
        if (line is null)
        {
            return;
        }

        lock (sync)
        {
            if (lines.Count < MaxCapturedLines)
            {
                lines.Add(line);
                text.AppendLine(line);
            }
            else if (lines.Count == MaxCapturedLines)
            {
                lines.Add("[output truncated]");
                text.AppendLine("[output truncated]");
            }
        }

        output?.Report(line);
    }

    private static void TryKill(Process process)
    {
        try
        {
            if (!process.HasExited)
            {
                process.Kill(entireProcessTree: true);
                process.WaitForExit(5000);
            }
        }
        catch (Exception exception) when (exception is InvalidOperationException or NotSupportedException)
        {
            // The process ended between the check and the kill.
        }
    }
}
