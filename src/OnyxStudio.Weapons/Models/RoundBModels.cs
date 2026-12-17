namespace OnyxStudio.Weapons.Models;

/// <summary>One pending property change compared with the state at open / last save.</summary>
public sealed record UAssetPendingChange(
    int ExportIndex,
    string Path,
    string Name,
    string Type,
    string OldValue,
    string NewValue);

/// <summary>A row shown by the stat editor.</summary>
public sealed record WeaponStatValue(
    string Name,
    string Label,
    string Unit,
    string Type,
    string Value,
    string RawValue,
    bool Editable,
    string Hint)
{
    public string DisplayLabel => string.IsNullOrWhiteSpace(Unit) ? Label : $"{Label} ({Unit})";
}

/// <summary>Result of reading a WID's WeaponStatHandle and its linked DataTable row.</summary>
public sealed record WeaponStatDocument(
    string WeaponPath,
    string WeaponId,
    string HandlePropertyName,
    string TableName,
    string TablePath,
    string RowName,
    string? MappingsPath,
    IReadOnlyList<WeaponStatValue> Values,
    IReadOnlyList<string> Warnings)
{
    public string Summary =>
        $"{WeaponId}: {HandlePropertyName} → {TableName} / {RowName} ({Values.Count} value(s))";
}

public sealed record WeaponStatChange(string PropertyName, string NewValue);

public sealed record WeaponStatWriteResult(
    string OutputTablePath,
    string TableName,
    string RowName,
    IReadOnlyList<string> OutputFiles,
    IReadOnlyList<WeaponStatChange> Changes,
    IReadOnlyList<string> Verification,
    string Sha256,
    string Summary);

public sealed record ModPresetEdit(string AssetRole, string PropertyName, string Value);

public sealed record ModPreset(
    string Id,
    string Name,
    string Description,
    string? ParameterName,
    IReadOnlyList<string> ParameterOptions,
    string? DefaultParameter,
    IReadOnlyList<ModPresetEdit> Edits);

public sealed record ModPresetApplyResult(
    string PresetId,
    string PresetName,
    IReadOnlyList<WeaponChange> Changes,
    IReadOnlyList<string> Skipped,
    string Summary);

public sealed record BatchEditRequest(string WeaponPath, IReadOnlyList<ModPresetEdit> Edits);

public sealed record BatchEditItemResult(
    string WeaponPath,
    string WeaponId,
    bool Success,
    IReadOnlyList<WeaponChange> Changes,
    string Message);

public sealed record BatchEditResult(IReadOnlyList<BatchEditItemResult> Items)
{
    public int SucceededCount => Items.Count(item => item.Success);
    public int FailedCount => Items.Count(item => !item.Success);
    public string Summary => $"{SucceededCount} asset(s) prepared, {FailedCount} failed.";
}

/// <summary>Lightweight asset registry index entry (no full package extraction needed).</summary>
public sealed record AssetRegistryEntry(
    string PackagePath,
    string AssetName,
    string ClassName,
    string SourceFile);

public sealed record AssetSearchResult(IReadOnlyList<AssetRegistryEntry> Entries, string SourceFile, string Summary)
{
    public bool Available => Entries.Count > 0;
}

public sealed record ReferencePickerCategory(string Name, IReadOnlyList<string> Extensions);

public sealed record ReferencePickerResult(
    string Category,
    string Query,
    IReadOnlyList<AssetRegistryEntry> Matches,
    string Summary);

public sealed record PreflightCheck(string Id, string Label, string State, string Detail)
{
    public bool IsPass => State.Equals("PASS", StringComparison.OrdinalIgnoreCase);
    public bool IsFail => State.Equals("FAIL", StringComparison.OrdinalIgnoreCase);
}

public sealed record PreflightReport(bool Passed, IReadOnlyList<PreflightCheck> Checks, string Summary);

public sealed record ModPreflightRequest(
    string ModName,
    string StagingDirectory,
    WeaponContainerOutput ContainerOutput,
    IReadOnlyList<WeaponChange> Changes,
    string? MappingsPath = null,
    string? EngineVersion = null,
    string? PaksFolder = null,
    WeaponRecord? Target = null,
    int? PakLoadOrder = null);

/// <summary>Result of checking whether an install can proceed and which files collide.</summary>
public sealed record InstallConflict(string FileName, string Detail);

public sealed record InstallConflictReport(
    string BaseName,
    bool CanProceed,
    IReadOnlyList<InstallConflict> Conflicts,
    string? SignatureSource,
    bool SignatureAvailable,
    IReadOnlyList<string> Checks,
    string Summary);

public sealed record ModInstallResult(
    string PaksFolder,
    string BaseName,
    IReadOnlyList<string> InstalledFiles,
    IReadOnlyList<string> BackedUpFiles,
    IReadOnlyList<InstallConflict> Conflicts,
    string BackupDirectory,
    string ManifestPath,
    string SignatureSource,
    IReadOnlyList<string> Verification,
    string Summary);

public sealed record OneClickModRequest
{
    public required string WeaponPath { get; init; }
    public string ModName { get; init; } = "MeinMod";
    public int? PakLoadOrder { get; init; } = 99;
    public string? PresetId { get; init; }
    public string? PresetParameter { get; init; }
    public IReadOnlyList<WeaponPropertyEdit>? Edits { get; init; }
    public required string WorkspaceRoot { get; init; }
    public string? PaksFolder { get; init; }
    public bool Install { get; init; } = true;
    public bool AllowOverwriteExisting { get; init; } = true;
    public string? MappingsPath { get; init; }
    public string? SignatureSourcePath { get; init; }
    public string? BackupRoot { get; init; }
    public string? BuildFolderPath { get; init; }
    public WeaponContainerOutput ContainerOutput { get; init; } = WeaponContainerOutput.ClassicPak;
    public string? RepakPath { get; init; }
    public string? UnrealPakPath { get; init; }
    public string? RetocPath { get; init; }
    public bool UseSeparateExportFiles { get; init; } = true;
}

public sealed record BatchBuildRequest
{
    public required IReadOnlyList<string> WeaponPaths { get; init; }
    public string ModNamePrefix { get; init; } = "BatchMod";
    public required string PresetId { get; init; }
    public string? PresetParameter { get; init; }
    public required string WorkspaceRoot { get; init; }
    public string? PaksFolder { get; init; }
    public bool Install { get; init; }
    public bool AllowOverwriteExisting { get; init; } = true;
    public string? MappingsPath { get; init; }
    public string? SignatureSourcePath { get; init; }
    public string? BackupRoot { get; init; }
    public string? BuildFolderPath { get; init; }
    public int? PakLoadOrder { get; init; }
    public WeaponContainerOutput ContainerOutput { get; init; } = WeaponContainerOutput.ClassicPak;
    public string? RepakPath { get; init; }
    public string? UnrealPakPath { get; init; }
    public string? RetocPath { get; init; }
    public bool UseSeparateExportFiles { get; init; } = true;
}

public sealed record BatchBuildItemResult(
    string WeaponPath,
    string WeaponId,
    bool Success,
    string ModName,
    OneClickModResult? Result,
    string Message);

public sealed record BatchBuildResult(IReadOnlyList<BatchBuildItemResult> Items)
{
    public int SucceededCount => Items.Count(item => item.Success);
    public int FailedCount => Items.Count(item => !item.Success);
    public string Summary => $"Batch build: {SucceededCount} succeeded, {FailedCount} failed ({Items.Count} asset(s)).";
}

public sealed record OneClickModResult(
    WeaponRecord Target,
    IReadOnlyList<WeaponChange> Changes,
    WeaponModResult Build,
    InstallConflictReport? ConflictReport,
    ModInstallResult? Install,
    string PresetSummary,
    string Summary);

public sealed record ReferenceSwapResult(
    string SourceAssetPath,
    string OutputAssetPath,
    string PropertyName,
    string PropertyPath,
    string OldValue,
    string NewValue,
    string Sha256,
    string Summary);

public sealed record ModRollbackResult(
    string PaksFolder,
    string BaseName,
    IReadOnlyList<string> RemovedFiles,
    IReadOnlyList<string> RestoredFiles,
    IReadOnlyList<string> Verification,
    string Summary);
