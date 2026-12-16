using System.Diagnostics;
using System.Globalization;
using System.Text;
using System.Text.Json;
using OnyxStudio.Weapons.Models;

namespace OnyxStudio.Weapons.Services;

public sealed class UnrealCookException : Exception
{
    public UnrealCookException(string code, string message, string? logPath = null, Exception? inner = null)
        : base(message, inner)
    {
        Code = code;
        LogPath = logPath;
    }

    public string Code { get; }

    public string? LogPath { get; }
}

public sealed record UnrealCookRequest
{
    public string? EditorPath { get; init; }

    public string? ProjectPath { get; init; }

    public string? StagingRoot { get; init; }

    public string ModName { get; init; } = "OnyxCook";

    public WeaponContainerOutput ContainerOutput { get; init; } = WeaponContainerOutput.ClassicPak;

    public string? PaksFolder { get; init; }

    public string TargetPlatform { get; init; } = "WindowsNoEditor";

    public bool Iterate { get; init; } = true;

    public TimeSpan Timeout { get; init; } = TimeSpan.FromMinutes(60);

    public string? RepakPath { get; init; }

    public string? RetocPath { get; init; }
}

public sealed record UnrealCookProgress(string Stage, double Percent, string Message, string? LogLine = null);

public sealed record UnrealCookProcessResult(
    int ExitCode,
    string StdOut,
    string StdErr,
    bool TimedOut,
    bool Canceled,
    TimeSpan Duration,
    IReadOnlyList<string> OutputLines)
{
    public bool Succeeded => !TimedOut && !Canceled && ExitCode == 0;
}

public sealed record UnrealCookResult(
    string EditorPath,
    string ProjectPath,
    string CookedContentPath,
    string StagingDirectory,
    string OutputDirectory,
    string LogPath,
    string CommandLine,
    int ExitCode,
    TimeSpan Duration,
    WeaponModResult Package,
    WeaponDeploymentResult? Deployment,
    IReadOnlyList<string> Verification,
    IReadOnlyList<string> Warnings);

public interface IUnrealCookProcessRunner
{
    Task<UnrealCookProcessResult> RunAsync(
        string executablePath,
        IReadOnlyList<string> arguments,
        string workingDirectory,
        TimeSpan timeout,
        IProgress<string>? output,
        CancellationToken cancellationToken);
}

/// <summary>
/// Runs UnrealEditor-Cmd.exe with the same cook commandlet arguments used by UFMT:
/// "&lt;uproject&gt;" -run=Cook -TargetPlatform=WindowsNoEditor -unversioned -iterate -NullRHI -NoWindow -Silent.
/// The process output is streamed to a log file and to progress callbacks. After a successful cook
/// the cooked Content tree is staged under FortniteGame/Content, packed as a classic .pak or
/// IoStore container, and optionally deployed into the configured Paks folder.
/// </summary>
public sealed class UnrealCookService
{
    public const string DefaultTargetPlatform = "WindowsNoEditor";

    public static string DefaultStagingRoot => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "OnyxStudio",
        "cook");

    public static IReadOnlyList<string> BuildCookArguments(
        string projectPath,
        string targetPlatform = DefaultTargetPlatform,
        bool iterate = true)
    {
        if (string.IsNullOrWhiteSpace(projectPath))
        {
            throw new ArgumentException("A .uproject path is required.", nameof(projectPath));
        }

        var arguments = new List<string>
        {
            projectPath.Trim().Trim('"'),
            "-run=Cook",
            $"-TargetPlatform={(string.IsNullOrWhiteSpace(targetPlatform) ? DefaultTargetPlatform : targetPlatform.Trim())}",
            "-unversioned",
        };
        if (iterate)
        {
            arguments.Add("-iterate");
        }

        arguments.Add("-NullRHI");
        arguments.Add("-NoWindow");
        arguments.Add("-Silent");
        return arguments;
    }

    public static string FormatCommandLine(string executablePath, IReadOnlyList<string> arguments)
    {
        static string Quote(string value) => value.Any(char.IsWhiteSpace) ? $"\"{value}\"" : value;
        return string.Join(' ', new[] { Quote(executablePath) }.Concat(arguments.Select(Quote)));
    }

    public static string ResolveCookedContentPath(string projectPath, string targetPlatform = DefaultTargetPlatform)
    {
        var projectFull = Path.GetFullPath(projectPath.Trim().Trim('"'));
        var projectDirectory = Path.GetDirectoryName(projectFull)!;
        var projectName = Path.GetFileNameWithoutExtension(projectFull);
        return Path.Combine(projectDirectory, "Saved", "Cooked", targetPlatform, projectName, "Content");
    }

    /// <summary>
    /// Resolves UnrealEditor-Cmd.exe from a configured file or engine folder. When nothing is
    /// configured, common Epic Games install folders and ONYXSTUDIO_UNREAL_EDITOR are checked as
    /// a suggestion. Returns null when no editor executable exists.
    /// </summary>
    public static string? ResolveEditorExecutable(string? configuredPath, bool autoDetect = true)
    {
        if (!string.IsNullOrWhiteSpace(configuredPath))
        {
            return ResolveFromPath(configuredPath);
        }

        if (!autoDetect)
        {
            return null;
        }

        foreach (var variable in new[] { "ONYXSTUDIO_UNREAL_EDITOR", "ONYXSTUDIO_UE423" })
        {
            var value = Environment.GetEnvironmentVariable(variable);
            if (!string.IsNullOrWhiteSpace(value))
            {
                var resolved = ResolveFromPath(value);
                if (resolved is not null)
                {
                    return resolved;
                }
            }
        }

        try
        {
            var epicRoot = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "Epic Games");
            if (Directory.Exists(epicRoot))
            {
                foreach (var directory in Directory.EnumerateDirectories(epicRoot, "UE_*")
                             .OrderByDescending(path => path, StringComparer.OrdinalIgnoreCase))
                {
                    var resolved = ResolveFromPath(directory);
                    if (resolved is not null)
                    {
                        return resolved;
                    }
                }
            }
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            // Auto-detection is only a suggestion; the settings path remains authoritative.
        }

        return null;
    }

    public async Task<UnrealCookResult> CookAsync(
        UnrealCookRequest request,
        IProgress<UnrealCookProgress>? progress = null,
        CancellationToken cancellationToken = default,
        IUnrealCookProcessRunner? runner = null)
    {
        if (request is null)
        {
            throw new ArgumentNullException(nameof(request));
        }

        progress?.Report(new UnrealCookProgress("Validating", 5, "Checking Unreal Engine, project and cook folder…"));
        var editor = ResolveEditorExecutable(request.EditorPath)
            ?? throw new UnrealCookException(
                "unreal.editor_missing",
                "Unreal Editor executable (UnrealEditor-Cmd.exe) was not found. " +
                "Open Settings → PATHS & TOOLS → UNREAL EDITOR (UnrealEditor-Cmd.exe) and choose the file, or enter the engine folder " +
                "(for example C:\\Program Files\\Epic Games\\UE_4.26). " +
                (string.IsNullOrWhiteSpace(request.EditorPath)
                    ? "No editor path is configured."
                    : $"Configured path: {request.EditorPath}"));

        if (string.IsNullOrWhiteSpace(request.ProjectPath))
        {
            throw new UnrealCookException(
                "unreal.project_missing",
                "No Unreal project (.uproject) is configured. Open Settings → PATHS & TOOLS → UNREAL PROJECT (.uproject) and choose your project file.");
        }

        var projectFull = Path.GetFullPath(request.ProjectPath.Trim().Trim('"'));
        if (!projectFull.EndsWith(".uproject", StringComparison.OrdinalIgnoreCase))
        {
            throw new UnrealCookException(
                "unreal.project_invalid",
                $"The Unreal project path must point to a .uproject file: {projectFull}. Open Settings → PATHS & TOOLS → UNREAL PROJECT (.uproject) and choose the file.");
        }

        if (!File.Exists(projectFull))
        {
            throw new UnrealCookException(
                "unreal.project_not_found",
                $"Unreal project file not found: {projectFull}. Open Settings → PATHS & TOOLS → UNREAL PROJECT (.uproject) and choose an existing .uproject file.");
        }

        var projectDirectory = Path.GetDirectoryName(projectFull)!;
        var projectContent = Path.Combine(projectDirectory, "Content");
        if (!Directory.Exists(projectContent))
        {
            throw new UnrealCookException(
                "unreal.project_content_missing",
                $"The Unreal project has no Content folder: {projectContent}. " +
                "Put your imported models, sounds, textures and assets into that Content folder (or import them in Unreal Editor) before cooking.");
        }

        var stagingRoot = string.IsNullOrWhiteSpace(request.StagingRoot)
            ? DefaultStagingRoot
            : Path.GetFullPath(request.StagingRoot.Trim().Trim('"'));
        var safeModName = SafeName(request.ModName, "OnyxCook");
        var workDirectory = Path.Combine(stagingRoot, $"{safeModName}_{DateTime.Now:yyyyMMdd_HHmmss_fff}");
        var stagingDirectory = Path.Combine(workDirectory, "Staging");
        var outputDirectory = Path.Combine(workDirectory, "Output");
        var backupDirectory = Path.Combine(workDirectory, "Backup");
        var logDirectory = Path.Combine(workDirectory, "Logs");
        Directory.CreateDirectory(stagingDirectory);
        Directory.CreateDirectory(outputDirectory);
        Directory.CreateDirectory(backupDirectory);
        Directory.CreateDirectory(logDirectory);
        var logPath = Path.Combine(logDirectory, "cook.log");

        var targetPlatform = string.IsNullOrWhiteSpace(request.TargetPlatform) ? DefaultTargetPlatform : request.TargetPlatform.Trim();
        var arguments = BuildCookArguments(projectFull, targetPlatform, request.Iterate);
        var commandLine = FormatCommandLine(editor, arguments);
        var logLines = new List<string>();
        var logSync = new object();
        var started = Stopwatch.StartNew();

        void AppendLog(string line)
        {
            lock (logSync)
            {
                logLines.Add(line);
            }
        }

        AppendLog($"Onyx Studio Unreal cook · {DateTimeOffset.Now:yyyy-MM-dd HH:mm:ss zzz}");
        AppendLog($"Command: {commandLine}");
        AppendLog($"Editor: {editor}");
        AppendLog($"Project: {projectFull}");
        AppendLog($"Working directory: {projectDirectory}");
        AppendLog($"Target platform: {targetPlatform}");
        AppendLog(new string('-', 72));

        var outputLines = 0;
        var lineProgress = new InlineProgress<string>(line =>
        {
            AppendLog(line);
            var count = Interlocked.Increment(ref outputLines);
            var percent = Math.Min(80, 12 + count * 0.35);
            progress?.Report(new UnrealCookProgress("Cooking", percent, $"Unreal cook output: {count} line(s)", line));
        });

        progress?.Report(new UnrealCookProgress("Starting", 10, $"Starting Unreal cook: {Path.GetFileName(editor)}"));
        UnrealCookProcessResult processResult;
        try
        {
            processResult = await (runner ?? new UnrealCookProcessRunner()).RunAsync(
                editor,
                arguments,
                projectDirectory,
                request.Timeout,
                lineProgress,
                cancellationToken);
        }
        catch (UnrealCookException exception)
        {
            AppendLog($"ERROR: {exception.Message}");
            WriteLog(logPath, logLines, logSync);
            throw new UnrealCookException(exception.Code, exception.Message, logPath, exception);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            AppendLog($"ERROR: {exception.Message}");
            WriteLog(logPath, logLines, logSync);
            throw new UnrealCookException(
                "unreal.cook_start_failed",
                $"Unreal Editor could not be started: {exception.Message}. Check the editor path in Settings → PATHS & TOOLS → UNREAL EDITOR. Log: {logPath}",
                logPath,
                exception);
        }

        started.Stop();
        if (processResult.StdOut.Length > 0 && outputLines == 0)
        {
            foreach (var line in processResult.StdOut.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries))
            {
                AppendLog(line);
            }
        }

        if (processResult.StdErr.Length > 0)
        {
            foreach (var line in processResult.StdErr.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries))
            {
                AppendLog("STDERR: " + line);
            }
        }

        AppendLog(new string('-', 72));
        AppendLog($"Exit code: {processResult.ExitCode} · duration: {processResult.Duration.TotalSeconds:0.0}s · timed out: {processResult.TimedOut} · canceled: {processResult.Canceled}");
        WriteLog(logPath, logLines, logSync);

        if (processResult.Canceled || cancellationToken.IsCancellationRequested)
        {
            throw new UnrealCookException("unreal.cook_canceled", $"Unreal cook was canceled. Log: {logPath}", logPath);
        }

        if (processResult.TimedOut)
        {
            throw new UnrealCookException(
                "unreal.cook_timeout",
                $"Unreal cook timed out after {request.Timeout.TotalMinutes:0.#} minutes. Log: {logPath}. " +
                "Check the log for the last cooked asset, or raise the timeout with --timeout.",
                logPath);
        }

        if (processResult.ExitCode != 0)
        {
            throw new UnrealCookException(
                "unreal.cook_failed",
                $"Unreal cook failed with exit code {processResult.ExitCode}. Log: {logPath}. {Tail(logLines)}",
                logPath);
        }

        var cookedContent = ResolveCookedContentPath(projectFull, targetPlatform);
        if (!Directory.Exists(cookedContent))
        {
            throw new UnrealCookException(
                "unreal.cook_output_missing",
                $"Unreal cook exited with code 0, but no cooked Content folder was found at {cookedContent}. " +
                $"Check the project name and target platform in the log: {logPath}",
                logPath);
        }

        var cookedFiles = Directory.EnumerateFiles(cookedContent, "*", SearchOption.AllDirectories).ToList();
        if (cookedFiles.Count == 0)
        {
            throw new UnrealCookException(
                "unreal.cook_output_empty",
                $"Unreal cook exited with code 0, but the cooked Content folder is empty: {cookedContent}. " +
                $"Make sure the project Content contains assets and check the log: {logPath}",
                logPath);
        }

        progress?.Report(new UnrealCookProgress("Staging", 85, $"Copying {cookedFiles.Count} cooked file(s) into the staging folder…"));
        var contentStaging = Path.Combine(stagingDirectory, "FortniteGame", "Content");
        Directory.CreateDirectory(contentStaging);
        foreach (var file in cookedFiles)
        {
            var relative = Path.GetRelativePath(cookedContent, file);
            var destination = Path.Combine(contentStaging, relative);
            Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
            File.Copy(file, destination, overwrite: true);
        }

        var verification = new List<string>
        {
            $"Unreal cook command: {commandLine}",
            $"Unreal cook exit code: {processResult.ExitCode} · {processResult.Duration.TotalSeconds:0.0}s",
            $"Cooked content: {cookedContent} ({cookedFiles.Count} file(s))",
            $"Staged under FortniteGame/Content: {contentStaging}",
        };
        var warnings = new List<string>
        {
            "Cooked assets come from your own Unreal project. Loading them in a real Fortnite 14.60 build is unverified; deploy only into a local test build.",
        };

        progress?.Report(new UnrealCookProgress("Packaging", 92, "Packing cooked content…"));
        var pakBaseName = safeModName + "_P";
        string? pakPath = null;
        string? utocPath = null;
        string? ucasPath = null;
        IReadOnlyList<string> outputFiles;
        if (request.ContainerOutput == WeaponContainerOutput.IoStore)
        {
            var ioStore = IoStorePackService.CreateIoStoreContainer(stagingDirectory, outputDirectory, pakBaseName, request.RetocPath);
            pakPath = ioStore.PakPath;
            utocPath = ioStore.UtocPath;
            ucasPath = ioStore.UcasPath;
            outputFiles = ioStore.OutputFiles;
            verification.AddRange(ioStore.Verification);
            warnings.Add("IoStore output was built with retoc to-zen --version UE4_26 from cooked split exports; loading it in a real 14.60 build is unverified.");
        }
        else
        {
            var classic = PakPackService.CreateClassicPak(stagingDirectory, Path.Combine(outputDirectory, pakBaseName + ".pak"), request.RepakPath);
            pakPath = classic.PakPath;
            outputFiles = [classic.PakPath];
            verification.AddRange(classic.Verification);
        }

        var manifestPath = Path.Combine(workDirectory, "manifest.json");
        var manifest = new
        {
            schema = "onyxstudio.cook/1",
            generatedUtc = DateTimeOffset.UtcNow,
            tool = "Onyx Studio Unreal cook",
            editor,
            project = projectFull,
            targetPlatform,
            commandLine,
            exitCode = processResult.ExitCode,
            durationSeconds = Math.Round(processResult.Duration.TotalSeconds, 2),
            cookedContent,
            cookedFileCount = cookedFiles.Count,
            stagingDirectory,
            outputDirectory,
            pakBaseName,
            containerOutput = request.ContainerOutput.ToString(),
            outputs = outputFiles,
            logPath,
            verification,
            warnings,
        };
        File.WriteAllText(manifestPath, JsonSerializer.Serialize(manifest, new JsonSerializerOptions
        {
            WriteIndented = true,
            PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        }), new UTF8Encoding(false));

        var package = new WeaponModResult(
            safeModName,
            pakBaseName,
            workDirectory,
            stagingDirectory,
            backupDirectory,
            outputDirectory,
            pakPath,
            utocPath,
            ucasPath,
            outputFiles,
            manifestPath,
            [],
            warnings,
            verification,
            request.ContainerOutput);

        WeaponDeploymentResult? deployment = null;
        if (!string.IsNullOrWhiteSpace(request.PaksFolder))
        {
            progress?.Report(new UnrealCookProgress("Deploying", 96, $"Deploying new files to {request.PaksFolder}…"));
            try
            {
                deployment = new WeaponDeploymentService().Deploy(package, request.PaksFolder);
                verification.AddRange(deployment.Verification);
                progress?.Report(new UnrealCookProgress("Done", 100, $"Cooked, packed and deployed {deployment.DeployedFiles.Count} file(s)."));
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or InvalidOperationException or ArgumentException)
            {
                throw new UnrealCookException(
                    "unreal.deploy_failed",
                    $"Cook and package succeeded, but deploy failed: {exception.Message} Package: {package.PrimaryOutputPath}. Log: {logPath}",
                    logPath,
                    exception);
            }
        }
        else
        {
            warnings.Add("Deploy was not requested for this run. The package is ready in Output; use DEPLOY NEW FILES or set Paks folder in Settings → PATHS & TOOLS to deploy it.");
            progress?.Report(new UnrealCookProgress("Done", 100, $"Cooked and packed: {package.PrimaryOutputPath}"));
        }

        return new UnrealCookResult(
            editor,
            projectFull,
            cookedContent,
            stagingDirectory,
            outputDirectory,
            logPath,
            commandLine,
            processResult.ExitCode,
            processResult.Duration,
            package,
            deployment,
            verification,
            warnings);
    }

    private static string? ResolveFromPath(string path)
    {
        try
        {
            var candidate = path.Trim().Trim('"');
            if (File.Exists(candidate))
            {
                return Path.GetFullPath(candidate);
            }

            if (!Directory.Exists(candidate))
            {
                return null;
            }

            var root = Path.GetFullPath(candidate);
            foreach (var relative in new[]
                     {
                         Path.Combine("Engine", "Binaries", "Win64", "UnrealEditor-Cmd.exe"),
                         Path.Combine("Engine", "Binaries", "Win64", "UE4Editor-Cmd.exe"),
                         Path.Combine("Engine", "Binaries", "Win64", "UnrealEditor.exe"),
                         Path.Combine("Engine", "Binaries", "Win64", "UE4Editor.exe"),
                         "UnrealEditor-Cmd.exe",
                         "UE4Editor-Cmd.exe",
                     })
            {
                var executable = Path.Combine(root, relative);
                if (File.Exists(executable))
                {
                    return executable;
                }
            }
        }
        catch (Exception exception) when (exception is ArgumentException or NotSupportedException or PathTooLongException or IOException or UnauthorizedAccessException)
        {
            return null;
        }

        return null;
    }

    private static string SafeName(string? value, string fallback)
    {
        var cleaned = new string((value ?? string.Empty).Trim()
            .Select(character => char.IsLetterOrDigit(character) || character is '_' or '-' ? character : '_')
            .ToArray()).Trim('_');
        return cleaned.Length == 0 ? fallback : cleaned;
    }

    private static string Tail(IReadOnlyList<string> lines)
    {
        var tail = lines.Where(line => !string.IsNullOrWhiteSpace(line)).TakeLast(6).ToList();
        return tail.Count == 0 ? "No output was captured." : "Last output: " + string.Join(" | ", tail);
    }

    private static void WriteLog(string logPath, List<string> lines, object sync)
    {
        try
        {
            lock (sync)
            {
                Directory.CreateDirectory(Path.GetDirectoryName(logPath)!);
                File.WriteAllLines(logPath, lines, new UTF8Encoding(false));
            }
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            // The log is best effort; the exception message still carries the path.
        }
    }

    private sealed class InlineProgress<T> : IProgress<T>
    {
        private readonly Action<T> _handler;

        public InlineProgress(Action<T> handler) => _handler = handler;

        public void Report(T value) => _handler(value);
    }
}

public sealed class UnrealCookProcessRunner : IUnrealCookProcessRunner
{
    private const int MaxCapturedLines = 4000;

    public async Task<UnrealCookProcessResult> RunAsync(
        string executablePath,
        IReadOnlyList<string> arguments,
        string workingDirectory,
        TimeSpan timeout,
        IProgress<string>? output,
        CancellationToken cancellationToken)
    {
        if (!File.Exists(executablePath))
        {
            throw new UnrealCookException("unreal.editor_missing", $"Unreal Editor executable not found: {executablePath}");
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
                throw new UnrealCookException("unreal.cook_start_failed", "Unreal Editor did not start.");
            }
        }
        catch (Exception exception) when (exception is not UnrealCookException)
        {
            throw new UnrealCookException("unreal.cook_start_failed", $"Unreal Editor could not be started: {exception.Message}", inner: exception);
        }

        process.BeginOutputReadLine();
        process.BeginErrorReadLine();
        var timedOut = false;
        var canceled = false;
        using var timeoutSource = new CancellationTokenSource(timeout);
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, timeoutSource.Token);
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
            return new UnrealCookProcessResult(
                process.HasExited ? process.ExitCode : -1,
                stdout.ToString(),
                stderr.ToString(),
                timedOut,
                canceled,
                started.Elapsed,
                lines.ToArray());
        }
    }

    private static void Append(string? line, StringBuilder text, ICollection<string> lines, object sync, IProgress<string>? output)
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
