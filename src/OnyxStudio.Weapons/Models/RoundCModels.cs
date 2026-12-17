namespace OnyxStudio.Weapons.Models;

public sealed record LocresEntry(
    string Namespace,
    string Key,
    string Value,
    uint SourceHash,
    uint NamespaceHash,
    uint KeyHash)
{
    public string DisplayKey => $"{Namespace}::{Key}";
}

public sealed record LocresDocument(
    string SourcePath,
    byte Version,
    IReadOnlyList<LocresEntry> Entries)
{
    public string Summary => $"{Path.GetFileName(SourcePath)}: {Entries.Count} text(s) in {Entries.Select(entry => entry.Namespace).Distinct(StringComparer.Ordinal).Count()} namespace(s), Locres v{Version}.";
}

public sealed record LocresWriteResult(
    string OutputPath,
    int ChangedCount,
    IReadOnlyList<string> Verification,
    string Summary);

public sealed record DataTableGridRow(string Name, IReadOnlyDictionary<string, string> Cells)
{
    public string Preview => string.Join("  ·  ", Cells.Select(pair => $"{pair.Key}={pair.Value}"));
}

public sealed record DataTableGrid(
    string SourcePath,
    int ExportIndex,
    string RowStruct,
    IReadOnlyList<string> Columns,
    IReadOnlyList<DataTableGridRow> Rows)
{
    public string Summary => $"{Path.GetFileName(SourcePath)}: {Rows.Count} row(s) x {Columns.Count} column(s) ({RowStruct}).";
}

public sealed record DataTableGridSaveResult(
    string OutputPath,
    IReadOnlyList<string> Verification,
    string Summary);

public sealed record BuildDiffEntry(string RelativePath, string Change, long LeftSize, long RightSize, string LeftSha256, string RightSha256);

public sealed record BuildDiffResult(
    string LeftRoot,
    string RightRoot,
    IReadOnlyList<BuildDiffEntry> Entries)
{
    public int AddedCount => Entries.Count(entry => entry.Change == "Added");
    public int RemovedCount => Entries.Count(entry => entry.Change == "Removed");
    public int ChangedCount => Entries.Count(entry => entry.Change == "Changed");
    public string Summary => $"Build diff: {AddedCount} added, {RemovedCount} removed, {ChangedCount} changed ({Entries.Count} difference(s)).";
}

public sealed record TextureEditResult(
    string InputPath,
    string OutputPath,
    string OutputFormat,
    int Width,
    int Height,
    bool NormalFlipApplied,
    string Summary);

public sealed record SoundConvertResult(
    string InputPath,
    string OutputPath,
    string Tool,
    string Summary);

public sealed record BlenderConversionResult(
    string SourcePath,
    string? AnimationPath,
    string OutputPath,
    string Summary);

public sealed record CookQueueItemResult(string SourcePath, bool Success, string Message);

public sealed record CookQueueResult(IReadOnlyList<CookQueueItemResult> Items)
{
    public int SucceededCount => Items.Count(item => item.Success);
    public int FailedCount => Items.Count(item => !item.Success);
    public string Summary => $"Cook queue: {SucceededCount} succeeded, {FailedCount} failed ({Items.Count} asset(s)).";
}

public sealed record PhysicsAssetBuildResult(
    string JsonPath,
    string ScriptPath,
    string AssetPath,
    bool Executed,
    string Summary);

public sealed record FortniteInstallation(
    string GameRoot,
    string PaksFolder,
    string? RetracModsFolder,
    string? ExecutablePath,
    string? OodlePath,
    string Source)
{
    public string Summary =>
        $"Fortnite installation: {GameRoot} (Paks: {PaksFolder}" +
        (RetracModsFolder is null ? string.Empty : $", Retrac mods: {RetracModsFolder}") +
        (OodlePath is null ? ", Oodle DLL not found" : ", Oodle DLL found") + ").";
}
