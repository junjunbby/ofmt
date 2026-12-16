using System.Text;

namespace OnyxStudio.Infrastructure.Logging;

public sealed class FileLogger
{
    private readonly object _sync = new();
    private readonly string _directory;

    public FileLogger(string? directory = null)
    {
        _directory = directory ?? Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "OnyxStudio",
            "logs");
        Directory.CreateDirectory(_directory);
    }

    public string LogPath => Path.Combine(_directory, $"onyxstudio-{DateTime.Now:yyyyMMdd}.log");

    public void Info(string message) => Write("INFO", message);

    public void Warning(string message) => Write("WARN", message);

    public void Error(string message, Exception? exception = null) =>
        Write("ERROR", exception is null ? message : $"{message}{Environment.NewLine}{exception}");

    private void Write(string level, string message)
    {
        var line = $"[{DateTimeOffset.Now:O}] [{level}] {message}{Environment.NewLine}";
        lock (_sync)
        {
            try
            {
                File.AppendAllText(LogPath, line, Encoding.UTF8);
            }
            catch (IOException)
            {
                // Logging must not stop the pipeline.
            }
            catch (UnauthorizedAccessException)
            {
                // Logging must not stop the pipeline.
            }
        }
    }
}
