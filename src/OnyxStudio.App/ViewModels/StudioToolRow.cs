using Microsoft.UI.Xaml.Media;
using OnyxStudio.App.Theme;
using OnyxStudio.Weapons.Services;

namespace OnyxStudio.App.ViewModels;

/// <summary>Display row for one locally detected tool (UAssetGUI, FModel, repak, retoc, Blender).</summary>
public sealed class StudioToolRow
{
    public StudioToolRow(StudioToolInfo info)
    {
        Info = info;
    }

    public StudioToolInfo Info { get; }

    public string Name => Info.Name;

    public bool Found => Info.Found;

    public string StatusLabel => Info.Found ? "FOUND" : "MISSING";

    public string VersionLine => Info.Found
        ? (string.IsNullOrWhiteSpace(Info.Version) ? Info.ExecutablePath ?? "found" : $"{Info.Version}  ·  {Info.ExecutablePath}")
        : "Not installed";

    public string DetailLine => Info.Found
        ? VersionLine
        : $"{Info.DownloadUrl} — {Info.DownloadHint}";

    public Brush StatusBrush => Info.Found
        ? StudioPalette.SuccessBrush()
        : StudioPalette.WarningBrush();

    public string ToolTipText => Info.Message;
}
