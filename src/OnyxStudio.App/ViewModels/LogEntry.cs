using Microsoft.UI.Xaml.Media;
using OnyxStudio.App.Theme;
using OnyxStudio.Core.Models;

namespace OnyxStudio.App.ViewModels;

public enum LogLevel
{
    Info,
    Success,
    Warning,
    Error,
}

public sealed class LogEntry
{
    public LogEntry(string message, LogLevel level)
    {
        Message = $"{DateTime.Now:HH:mm:ss}  {message}";
        Brush = level switch
        {
            LogLevel.Warning => StudioPalette.WarningBrush(),
            LogLevel.Error => StudioPalette.DangerBrush(),
            LogLevel.Success => StudioPalette.SuccessBrush(),
            _ => StudioPalette.SecondaryBrush(),
        };
    }

    public string Message { get; }

    public Brush Brush { get; }
}

public sealed class ImportRunRow
{
    public ImportRunRow(ImportRun run)
    {
        Title = $"{run.StartedUtc.ToLocalTime():MMM d, HH:mm}  ·  {run.Status}";
        Detail = $"{run.Imported} imported  ·  {run.Duplicates} duplicates  ·  {run.Failed} failed";
        Brush = run.Status switch
        {
            "completed" => StudioPalette.SuccessBrush(),
            "canceled" => StudioPalette.WarningBrush(),
            _ => StudioPalette.DangerBrush(),
        };
    }

    public string Title { get; }

    public string Detail { get; }

    public Brush Brush { get; }
}
