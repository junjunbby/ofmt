using System.Diagnostics;
using OnyxStudio.Weapons.Models;
using OnyxStudio.Weapons.Services;

namespace OnyxStudio.Runtime.Cooking;

/// <summary>
/// Sound helper: native WAV/OGG/MP3/FLAC playback and replacement already work in the Raw Assets
/// editor. For other game audio formats (WEM, ADPCM, FSB, BIKA, XMA, AT9) Onyx uses an optional
/// local vgmstream-cli installation to decode to WAV; vgmstream itself is not bundled.
/// </summary>
public static class SoundService
{
    public const string VgmstreamSetupUrl = "https://github.com/vgmstream/vgmstream/releases";
    public const string VgmstreamHint =
        "vgmstream-cli is not bundled with Onyx Studio. Install vgmstream and add vgmstream-cli.exe to PATH, " +
        "set ONYXSTUDIO_VGMSTREAM, or pass --vgmstream <path>. WAV/OGG/MP3/FLAC work without it.";

    public static IReadOnlyList<string> NativeFormats { get; } = [".wav", ".ogg", ".mp3", ".flac"];

    public static IReadOnlyList<string> VgmstreamFormats { get; } = [".wem", ".adpcm", ".fsb", ".binka", ".xma", ".at9", ".aax", ".wav"];

    public static string? FindVgmstream(string? configuredPath = null)
    {
        if (!string.IsNullOrWhiteSpace(configuredPath))
        {
            try
            {
                var full = Path.GetFullPath(configuredPath.Trim().Trim('"'));
                if (File.Exists(full))
                {
                    return full;
                }
            }
            catch (Exception exception) when (exception is ArgumentException or NotSupportedException or PathTooLongException)
            {
                // Fall back to auto-detection.
            }
        }

        foreach (var env in new[] { "ONYXSTUDIO_VGMSTREAM", "VGMSTREAM_PATH" })
        {
            var value = Environment.GetEnvironmentVariable(env);
            if (!string.IsNullOrWhiteSpace(value))
            {
                try
                {
                    var full = Path.GetFullPath(value.Trim().Trim('"'));
                    if (File.Exists(full))
                    {
                        return full;
                    }
                }
                catch (Exception exception) when (exception is ArgumentException or NotSupportedException or PathTooLongException)
                {
                    // Ignore malformed environment values.
                }
            }
        }

        var path = Environment.GetEnvironmentVariable("PATH") ?? string.Empty;
        foreach (var directory in path.Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            foreach (var name in new[] { "vgmstream-cli.exe", "vgmstream-cli" })
            {
                try
                {
                    var candidate = Path.Combine(directory, name);
                    if (File.Exists(candidate))
                    {
                        return candidate;
                    }
                }
                catch (Exception exception) when (exception is ArgumentException or NotSupportedException or PathTooLongException)
                {
                    // Ignore malformed PATH entries.
                }
            }
        }

        return null;
    }

    public static SoundConvertResult ConvertToWav(
        string inputPath,
        string outputPath,
        string? vgmstreamPath = null,
        bool overwrite = false)
    {
        if (string.IsNullOrWhiteSpace(inputPath))
        {
            throw new ArgumentException("Choose an input sound file.", nameof(inputPath));
        }

        var input = Path.GetFullPath(inputPath.Trim().Trim('"'));
        if (!File.Exists(input))
        {
            throw new FileNotFoundException($"Sound file not found: {input}", input);
        }

        if (string.IsNullOrWhiteSpace(outputPath))
        {
            throw new ArgumentException("Choose an output .wav path.", nameof(outputPath));
        }

        var output = Path.GetFullPath(outputPath.Trim().Trim('"'));
        if (!output.EndsWith(".wav", StringComparison.OrdinalIgnoreCase))
        {
            output += ".wav";
        }

        var pathComparison = OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
        var sameFile = output.Equals(input, pathComparison);
        if (sameFile && !overwrite)
        {
            throw new InvalidOperationException("Refusing to overwrite the source sound. Choose a new output path or enable overwrite.");
        }

        if (File.Exists(output) && !overwrite)
        {
            throw new IOException($"Output already exists: {output}. Choose a new path or enable overwrite.");
        }

        Directory.CreateDirectory(Path.GetDirectoryName(output)!);
        var extension = Path.GetExtension(input).ToLowerInvariant();
        if (extension == ".wav")
        {
            if (sameFile)
            {
                return new SoundConvertResult(input, output, "copy", $"Source '{Path.GetFileName(input)}' is already a WAV file; kept unchanged.");
            }

            var copyTemp = output + $".onyx-{Guid.NewGuid():N}.tmp.wav";
            try
            {
                File.Copy(input, copyTemp, overwrite: false);
                var sourceLength = new FileInfo(input).Length;
                if (new FileInfo(copyTemp).Length != sourceLength)
                {
                    throw new IOException($"WAV copy verification failed for '{Path.GetFileName(output)}': size differs from source.");
                }

                File.Move(copyTemp, output, overwrite: true);
                if (!File.Exists(output) || new FileInfo(output).Length != sourceLength)
                {
                    throw new IOException($"WAV copy read-back failed for '{Path.GetFileName(output)}'.");
                }

                return new SoundConvertResult(input, output, "copy", $"WAV copied to '{Path.GetFileName(output)}'.");
            }
            finally
            {
                TryDeleteFile(copyTemp);
            }
        }

        var vgmstream = FindVgmstream(vgmstreamPath)
            ?? throw new InvalidOperationException(
                $"'{Path.GetFileName(input)}' ({extension}) needs vgmstream-cli to decode to WAV. {VgmstreamHint} Setup: {VgmstreamSetupUrl}");

        var temp = output + $".onyx-{Guid.NewGuid():N}.tmp.wav";
        try
        {
            var start = new ProcessStartInfo
            {
                FileName = vgmstream,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false,
                CreateNoWindow = true,
            };
            start.ArgumentList.Add("-o");
            start.ArgumentList.Add(temp);
            start.ArgumentList.Add(input);
            using var process = Process.Start(start)
                ?? throw new InvalidOperationException($"vgmstream-cli could not be started: {vgmstream}");
            var stdout = process.StandardOutput.ReadToEndAsync();
            var stderr = process.StandardError.ReadToEndAsync();
            if (!process.WaitForExit(120_000))
            {
                try
                {
                    process.Kill(entireProcessTree: true);
                }
                catch (Exception exception) when (exception is InvalidOperationException or NotSupportedException)
                {
                    // Best effort.
                }

                throw new InvalidOperationException($"vgmstream-cli timed out while decoding '{Path.GetFileName(input)}'.");
            }

            if (process.ExitCode != 0 || !File.Exists(temp) || new FileInfo(temp).Length == 0)
            {
                var detail = string.Join(" | ", new[] { stderr.GetAwaiter().GetResult(), stdout.GetAwaiter().GetResult() }
                    .Where(text => !string.IsNullOrWhiteSpace(text))
                    .Select(text => text.Trim()));
                throw new InvalidOperationException(
                    $"vgmstream-cli failed for '{Path.GetFileName(input)}' (exit {process.ExitCode}). {detail}");
            }

            var decodedLength = new FileInfo(temp).Length;
            File.Move(temp, output, overwrite: true);
            if (!File.Exists(output) || new FileInfo(output).Length != decodedLength)
            {
                throw new IOException($"vgmstream-cli output read-back failed for '{Path.GetFileName(output)}'.");
            }

            return new SoundConvertResult(input, output, "vgmstream", $"Decoded '{Path.GetFileName(input)}' to WAV with vgmstream-cli.");
        }
        finally
        {
            TryDeleteFile(temp);
        }
    }

    private static void TryDeleteFile(string path)
    {
        if (!File.Exists(path))
        {
            return;
        }

        try
        {
            File.Delete(path);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            // Temp cleanup is best effort.
        }
    }

    /// <summary>Replaces the sound inside a raw asset (WAV/OGG/MP3/FLAC) and keeps a .onyxraw.bak backup.</summary>
    public static RawAssetDocument ReplaceInRawAsset(string rawAssetPath, string replacementPath)
    {
        var editor = new RawAssetEditor();
        var document = editor.Open(rawAssetPath);
        if (document.Kind != RawAssetKind.Sound)
        {
            throw new InvalidOperationException($"'{Path.GetFileName(rawAssetPath)}' is not a sound asset.");
        }

        var replacement = Path.GetFullPath(replacementPath.Trim().Trim('"'));
        if (!File.Exists(replacement))
        {
            throw new FileNotFoundException($"Replacement sound not found: {replacement}", replacement);
        }

        if (!NativeFormats.Contains(Path.GetExtension(replacement), StringComparer.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException(
                $"Replacement '{Path.GetFileName(replacement)}' must be WAV, OGG, MP3 or FLAC. Convert other formats to WAV first (vgmstream-cli).");
        }

        return editor.Save(document, document.Properties, replacement);
    }

    public static string DescribeFormats() =>
        $"Native playback/replace: {string.Join(", ", NativeFormats)}. " +
        $"Extra decode via optional vgmstream-cli: {string.Join(", ", VgmstreamFormats)}. {VgmstreamHint}";
}
