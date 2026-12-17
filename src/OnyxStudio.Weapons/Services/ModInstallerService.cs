using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using OnyxStudio.Weapons.Models;

namespace OnyxStudio.Weapons.Services;

/// <summary>
/// Safe mod installer: conflict check before install, backs up existing files, copies the mod
/// package and a renamed existing .sig into the Paks folder, writes an install manifest and
/// supports one-click rollback/uninstall. The legacy Deploy method on WeaponDeploymentService
/// stays strict and never overwrites files.
/// </summary>
public sealed class ModInstallerService
{
    private const string BackupFolderName = "OnyxStudioBackups";
    private const string ManifestFileName = "install.json";
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
    };

    public InstallConflictReport CheckConflicts(
        WeaponModResult result,
        string paksFolder,
        string? signatureSourcePath = null,
        string? backupRoot = null)
    {
        if (result is null)
        {
            throw new ArgumentNullException(nameof(result));
        }

        var files = new[] { result.PakPath, result.UtocPath, result.UcasPath }
            .Where(path => !string.IsNullOrWhiteSpace(path))
            .Select(path => Path.GetFullPath(path!))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();
        return CheckConflicts(result.PakBaseName, files, paksFolder, signatureSourcePath, backupRoot);
    }

    public InstallConflictReport CheckConflicts(
        string baseName,
        IReadOnlyList<string> packageFiles,
        string paksFolder,
        string? signatureSourcePath = null,
        string? backupRoot = null)
    {
        var checks = new List<string>();
        var conflicts = new List<InstallConflict>();
        var problems = new List<string>();
        var cleanBase = (baseName ?? string.Empty).Trim();
        if (cleanBase.Length == 0 || !cleanBase.EndsWith("_P", StringComparison.OrdinalIgnoreCase))
        {
            problems.Add($"Package name '{cleanBase}' must end with _P (for example MeinMod_P).");
        }
        else
        {
            checks.Add($"Package name '{cleanBase}' ends with _P.");
        }

        if (string.IsNullOrWhiteSpace(paksFolder))
        {
            problems.Add("Choose the Paks folder of your local 14.60 test build.");
            return BuildReport(cleanBase, problems, conflicts, null, false, checks);
        }

        string destinationFolder;
        try
        {
            destinationFolder = Path.GetFullPath(paksFolder.Trim().Trim('"'));
        }
        catch (Exception exception) when (exception is ArgumentException or NotSupportedException or PathTooLongException)
        {
            problems.Add($"Paks folder path is invalid: {exception.Message}");
            return BuildReport(cleanBase, problems, conflicts, null, false, checks);
        }

        if (!Directory.Exists(destinationFolder))
        {
            problems.Add($"Paks folder does not exist: {destinationFolder}");
            return BuildReport(cleanBase, problems, conflicts, null, false, checks);
        }

        checks.Add($"Paks folder found: {destinationFolder}");
        var cleanFiles = (packageFiles ?? [])
            .Where(path => !string.IsNullOrWhiteSpace(path))
            .Select(path => path.Trim().Trim('"'))
            .ToList();
        if (cleanFiles.Count == 0)
        {
            problems.Add("The mod result has no package files (.pak, .utoc, .ucas).");
        }

        var allowed = new[] { ".pak", ".utoc", ".ucas" };
        var validFiles = new List<string>();
        foreach (var file in cleanFiles)
        {
            string full;
            try
            {
                full = Path.GetFullPath(file);
            }
            catch (Exception exception) when (exception is ArgumentException or NotSupportedException or PathTooLongException)
            {
                problems.Add($"Invalid package path '{file}': {exception.Message}");
                continue;
            }

            if (!File.Exists(full))
            {
                problems.Add($"Package file is missing: {Path.GetFileName(full)}");
                continue;
            }

            var extension = Path.GetExtension(full);
            if (!allowed.Contains(extension, StringComparer.OrdinalIgnoreCase))
            {
                problems.Add($"Unexpected package file type: {Path.GetFileName(full)}");
                continue;
            }

            if (!Path.GetFileNameWithoutExtension(full).Equals(cleanBase, StringComparison.OrdinalIgnoreCase))
            {
                problems.Add($"File '{Path.GetFileName(full)}' does not match package base '{cleanBase}'.");
                continue;
            }

            if (new FileInfo(full).Length == 0)
            {
                problems.Add($"Package file is empty: {Path.GetFileName(full)}");
                continue;
            }

            validFiles.Add(full);
        }

        if (validFiles.Count > 0)
        {
            checks.Add($"{validFiles.Count} package file(s) checked: {string.Join(", ", validFiles.Select(Path.GetFileName))}.");
        }

        var destinationNames = validFiles.Select(Path.GetFileName).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        if (cleanBase.EndsWith("_P", StringComparison.OrdinalIgnoreCase))
        {
            destinationNames.Add(cleanBase + ".sig");
        }

        var conflictDetails = new List<InstallConflict>();
        foreach (var name in destinationNames)
        {
            var destination = Path.Combine(destinationFolder, name!);
            if (File.Exists(destination))
            {
                conflictDetails.Add(new InstallConflict(name!,
                    $"Existing file in Paks ({new FileInfo(destination).Length} bytes) will be backed up and replaced."));
            }
        }

        var signatureSource = ResolveSignatureSource(destinationFolder, cleanBase, signatureSourcePath, out var signatureError);
        if (signatureSource is null)
        {
            problems.Add(signatureError ?? "No .sig signature source available.");
        }
        else
        {
            checks.Add($"Signature source: {Path.GetFileName(signatureSource)} → {cleanBase}.sig");
        }

        if (conflictDetails.Count > 0)
        {
            checks.Add($"{conflictDetails.Count} existing file(s) conflict and will be backed up first: {string.Join(", ", conflictDetails.Select(item => item.FileName))}.");
        }

        return BuildReport(cleanBase, problems, conflictDetails, signatureSource, signatureSource is not null && problems.Count == 0, checks);

        InstallConflictReport BuildReport(
            string reportBase,
            List<string> issueList,
            List<InstallConflict> conflictList,
            string? sigSource,
            bool canProceed,
            List<string> reportChecks)
        {
            if (issueList.Count > 0)
            {
                reportChecks.AddRange(issueList.Select(issue => $"FAIL: {issue}"));
            }

            var summary = issueList.Count == 0
                ? $"Install check passed for {reportBase}: {conflictList.Count} existing file(s) to back up; signature {Path.GetFileName(sigSource)}."
                : $"Install check failed for {reportBase}: {string.Join(" ", issueList)}";
            return new InstallConflictReport(reportBase, canProceed, conflictList, sigSource, sigSource is not null, reportChecks, summary);
        }
    }

    public ModInstallResult Install(
        WeaponModResult result,
        string paksFolder,
        bool allowOverwrite = true,
        string? signatureSourcePath = null,
        string? backupRoot = null)
    {
        if (result is null)
        {
            throw new ArgumentNullException(nameof(result));
        }

        var files = new[] { result.PakPath, result.UtocPath, result.UcasPath }
            .Where(path => !string.IsNullOrWhiteSpace(path))
            .Select(path => Path.GetFullPath(path!))
            .ToList();
        return Install(result.PakBaseName, files, paksFolder, allowOverwrite, signatureSourcePath, backupRoot);
    }

    public ModInstallResult Install(
        string baseName,
        IReadOnlyList<string> packageFiles,
        string paksFolder,
        bool allowOverwrite = true,
        string? signatureSourcePath = null,
        string? backupRoot = null)
    {
        var report = CheckConflicts(baseName, packageFiles, paksFolder, signatureSourcePath, backupRoot);
        if (!report.CanProceed)
        {
            throw new InvalidOperationException("Install conflict check failed. " + report.Summary);
        }

        if (report.Conflicts.Count > 0 && !allowOverwrite)
        {
            throw new IOException(
                "Install stopped: existing file(s) would be overwritten (" +
                string.Join(", ", report.Conflicts.Select(item => item.FileName)) +
                "). Enable backup/replace or remove the old files first.");
        }

        var destinationFolder = Path.GetFullPath(paksFolder.Trim().Trim('"'));
        var cleanBase = baseName.Trim();
        var sourceFiles = packageFiles
            .Where(path => !string.IsNullOrWhiteSpace(path))
            .Select(path => Path.GetFullPath(path.Trim().Trim('"')))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();
        var signatureSource = report.SignatureSource
            ?? throw new InvalidOperationException("No .sig signature source is available.");

        var stamp = DateTime.UtcNow.ToString("yyyyMMdd_HHmmss_fff");
        var backupParent = string.IsNullOrWhiteSpace(backupRoot)
            ? Path.Combine(Path.GetDirectoryName(destinationFolder.TrimEnd(Path.DirectorySeparatorChar)) ?? destinationFolder, BackupFolderName)
            : Path.GetFullPath(backupRoot.Trim().Trim('"'));
        var backupDirectory = Path.Combine(backupParent, $"{cleanBase}_{stamp}");
        var suffix = 1;
        while (Directory.Exists(backupDirectory))
        {
            backupDirectory = Path.Combine(backupParent, $"{cleanBase}_{stamp}_{suffix++}");
        }

        Directory.CreateDirectory(backupDirectory);
        var installPlan = new List<(string Source, string Destination, string FileName)>();
        foreach (var source in sourceFiles)
        {
            installPlan.Add((source, Path.Combine(destinationFolder, Path.GetFileName(source)), Path.GetFileName(source)));
        }

        installPlan.Add((signatureSource, Path.Combine(destinationFolder, cleanBase + ".sig"), cleanBase + ".sig"));
        if (installPlan.Select(item => item.FileName).Distinct(StringComparer.OrdinalIgnoreCase).Count() != installPlan.Count)
        {
            throw new InvalidOperationException("Install plan contains duplicate destination file names.");
        }

        var backupEntries = new List<ManifestBackup>();
        var createdFiles = new List<string>();
        var tempFiles = new List<string>();
        var verification = new List<string>();
        try
        {
            // Back up every file that will be replaced or removed later.
            foreach (var item in installPlan)
            {
                if (!File.Exists(item.Destination))
                {
                    backupEntries.Add(new ManifestBackup(item.FileName, false, string.Empty, string.Empty, 0));
                    continue;
                }

                var backupPath = Path.Combine(backupDirectory, item.FileName);
                File.Copy(item.Destination, backupPath, overwrite: false);
                var originalHash = ComputeSha256(item.Destination);
                var backupHash = ComputeSha256(backupPath);
                if (!originalHash.Equals(backupHash, StringComparison.OrdinalIgnoreCase))
                {
                    throw new IOException($"Backup verification failed for '{item.FileName}': SHA-256 differs.");
                }

                backupEntries.Add(new ManifestBackup(item.FileName, true, backupPath, originalHash, new FileInfo(backupPath).Length));
                verification.Add($"Backup: {item.FileName} → {backupPath} (SHA-256 {backupHash[..16]}…).");
            }

            var installedEntries = new List<ManifestInstalled>();
            foreach (var item in installPlan)
            {
                var sourceHash = ComputeSha256(item.Source);
                var temp = Path.Combine(destinationFolder, $".{item.FileName}.onyxtmp-{Guid.NewGuid():N}");
                File.Copy(item.Source, temp, overwrite: false);
                tempFiles.Add(temp);
                var copiedHash = ComputeSha256(temp);
                if (!sourceHash.Equals(copiedHash, StringComparison.OrdinalIgnoreCase))
                {
                    throw new IOException($"Copy verification failed for '{item.FileName}': SHA-256 differs.");
                }

                if (File.Exists(item.Destination))
                {
                    File.Delete(item.Destination);
                }

                File.Move(temp, item.Destination, overwrite: false);
                tempFiles.Remove(temp);
                createdFiles.Add(item.Destination);
                installedEntries.Add(new ManifestInstalled(item.FileName, copiedHash, new FileInfo(item.Destination).Length));
                verification.Add($"Installed: {item.FileName} ({new FileInfo(item.Destination).Length} bytes, SHA-256 {copiedHash[..16]}…).");
            }

            verification.Add($"Signature: '{Path.GetFileName(signatureSource)}' copied as '{cleanBase}.sig'.");
            var manifest = new InstallManifest(
                "onyxstudio.mod-install/1",
                cleanBase,
                destinationFolder,
                backupDirectory,
                DateTimeOffset.UtcNow,
                signatureSource,
                installedEntries,
                backupEntries);
            var manifestPath = Path.Combine(backupDirectory, ManifestFileName);
            File.WriteAllText(manifestPath, JsonSerializer.Serialize(manifest, JsonOptions), new UTF8Encoding(false));
            verification.Add($"Install manifest: {manifestPath}");

            var installedFiles = installPlan.Select(item => item.Destination).ToList();
            var backedUpFiles = backupEntries.Where(entry => entry.Existed).Select(entry => entry.FileName).ToList();
            return new ModInstallResult(
                destinationFolder,
                cleanBase,
                installedFiles,
                backedUpFiles,
                report.Conflicts,
                backupDirectory,
                manifestPath,
                signatureSource,
                verification,
                $"Installed {cleanBase} ({installedFiles.Count} file(s) incl. .sig) to {destinationFolder}; {backedUpFiles.Count} existing file(s) backed up.");
        }
        catch
        {
            foreach (var temp in tempFiles)
            {
                TryDelete(temp);
            }

            foreach (var file in createdFiles)
            {
                TryDelete(file);
            }

            foreach (var entry in backupEntries.Where(entry => entry.Existed))
            {
                try
                {
                    if (File.Exists(entry.BackupPath) && !File.Exists(Path.Combine(destinationFolder, entry.FileName)))
                    {
                        File.Copy(entry.BackupPath, Path.Combine(destinationFolder, entry.FileName), overwrite: false);
                    }
                }
                catch (Exception cleanupException) when (cleanupException is IOException or UnauthorizedAccessException)
                {
                    // Best-effort restore of files we moved during this failed install.
                }
            }

            throw;
        }
    }

    public ModRollbackResult Rollback(
        string paksFolder,
        string baseName,
        string? manifestPath = null,
        string? backupRoot = null,
        bool force = false)
    {
        var resolvedManifest = string.IsNullOrWhiteSpace(manifestPath)
            ? FindManifest(paksFolder, baseName, backupRoot)
            : Path.GetFullPath(manifestPath.Trim().Trim('"'));
        if (resolvedManifest is null || !File.Exists(resolvedManifest))
        {
            throw new FileNotFoundException(
                $"No install manifest found for '{baseName}'. Onyx Studio keeps manifests under '{BackupFolderName}' next to the Paks folder.",
                resolvedManifest ?? Path.Combine(paksFolder ?? string.Empty, BackupFolderName));
        }

        InstallManifest manifest;
        try
        {
            manifest = JsonSerializer.Deserialize<InstallManifest>(File.ReadAllText(resolvedManifest), JsonOptions)
                ?? throw new InvalidDataException($"Install manifest '{resolvedManifest}' is empty or invalid.");
        }
        catch (JsonException exception)
        {
            throw new InvalidDataException($"Install manifest '{resolvedManifest}' is not valid JSON: {exception.Message}", exception);
        }

        if (manifest.Installed is null || manifest.Backups is null || string.IsNullOrWhiteSpace(manifest.PaksFolder))
        {
            throw new InvalidDataException($"Install manifest '{resolvedManifest}' is incomplete (missing installed/backup file lists or Paks folder).");
        }

        var destinationFolder = string.IsNullOrWhiteSpace(paksFolder)
            ? manifest.PaksFolder
            : Path.GetFullPath(paksFolder.Trim().Trim('"'));
        destinationFolder = Path.GetFullPath(destinationFolder.Trim().Trim('"'));

        // Validate every name and backup path before any file is touched. A manually edited or
        // corrupted manifest must never be able to delete or overwrite files outside the Paks folder.
        foreach (var installed in manifest.Installed)
        {
            ValidateManifestFileName(installed.FileName, "Installed");
        }

        foreach (var backup in manifest.Backups)
        {
            ValidateManifestFileName(backup.FileName, "Backups");
            if (backup.Existed)
            {
                ValidateBackupPath(backup.BackupPath, resolvedManifest, backup.FileName);
            }
        }

        var removed = new List<string>();
        var restored = new List<string>();
        var verification = new List<string>();

        // Safety check: do not remove a file that changed after installation unless forced.
        foreach (var installed in manifest.Installed)
        {
            var destination = Path.Combine(destinationFolder, installed.FileName);
            if (!File.Exists(destination))
            {
                continue;
            }

            var currentHash = ComputeSha256(destination);
            if (!currentHash.Equals(installed.Sha256, StringComparison.OrdinalIgnoreCase) && !force)
            {
                throw new InvalidOperationException(
                    $"Rollback stopped: '{installed.FileName}' changed after install (current SHA-256 differs from manifest). " +
                    "Use force to remove it anyway or remove the file manually.");
            }
        }

        // Validate every backup before deleting anything, so a missing or corrupt backup cannot leave the mod removed.
        foreach (var backup in manifest.Backups.Where(entry => entry.Existed))
        {
            if (!File.Exists(backup.BackupPath))
            {
                throw new FileNotFoundException(
                    $"Backup file for '{backup.FileName}' is missing: {backup.BackupPath}. Rollback stopped before removing any installed file; inspect the backup folder.",
                    backup.BackupPath);
            }

            if (!ComputeSha256(backup.BackupPath).Equals(backup.Sha256, StringComparison.OrdinalIgnoreCase))
            {
                throw new InvalidDataException(
                    $"Backup file for '{backup.FileName}' failed SHA-256 verification. Rollback stopped before removing any installed file.");
            }
        }

        foreach (var installed in manifest.Installed)
        {
            var destination = Path.Combine(destinationFolder, installed.FileName);
            if (!File.Exists(destination))
            {
                continue;
            }

            File.Delete(destination);
            removed.Add(destination);
            verification.Add($"Removed: {installed.FileName}");
        }

        foreach (var backup in manifest.Backups)
        {
            var destination = Path.Combine(destinationFolder, backup.FileName);
            if (!backup.Existed)
            {
                if (File.Exists(destination))
                {
                    File.Delete(destination);
                    verification.Add($"Removed unowned leftover: {backup.FileName}");
                }

                continue;
            }

            if (!File.Exists(backup.BackupPath))
            {
                throw new FileNotFoundException(
                    $"Backup file for '{backup.FileName}' is missing: {backup.BackupPath}. Rollback stopped; inspect the backup folder.",
                    backup.BackupPath);
            }

            if (ComputeSha256(backup.BackupPath) != backup.Sha256)
            {
                throw new InvalidDataException($"Backup file for '{backup.FileName}' failed SHA-256 verification.");
            }

            var temp = destination + $".onyxrestore-{Guid.NewGuid():N}";
            File.Copy(backup.BackupPath, temp, overwrite: false);
            if (File.Exists(destination))
            {
                File.Delete(destination);
            }

            File.Move(temp, destination, overwrite: false);
            if (ComputeSha256(destination) != backup.Sha256)
            {
                throw new IOException($"Restored file '{backup.FileName}' failed SHA-256 verification.");
            }

            restored.Add(destination);
            verification.Add($"Restored backup: {backup.FileName}");
        }

        var manifestDirectory = Path.GetDirectoryName(resolvedManifest);
        TryDelete(resolvedManifest);
        if (!string.IsNullOrWhiteSpace(manifestDirectory))
        {
            try
            {
                if (Directory.Exists(manifestDirectory) && !Directory.EnumerateFileSystemEntries(manifestDirectory).Any())
                {
                    Directory.Delete(manifestDirectory);
                }
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                // Leftover empty folder is harmless.
            }
        }

        return new ModRollbackResult(
            destinationFolder,
            manifest.BaseName,
            removed,
            restored,
            verification,
            $"Uninstalled {manifest.BaseName}: {removed.Count} file(s) removed, {restored.Count} backup(s) restored.");
    }

    private static void ValidateManifestFileName(string? fileName, string section)
    {
        var invalid = string.IsNullOrWhiteSpace(fileName)
            || fileName is "." or ".."
            || fileName.Contains('/') || fileName.Contains('\\') || fileName.Contains(':')
            || Path.GetFileName(fileName) != fileName
            || fileName.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0;
        if (invalid)
        {
            throw new InvalidDataException(
                $"Install manifest contains an unsafe file name in '{section}': '{fileName}'. Rollback stopped before touching any file.");
        }
    }

    private static void ValidateBackupPath(string? backupPath, string manifestPath, string fileName)
    {
        var manifestDirectory = Path.GetFullPath(Path.GetDirectoryName(manifestPath) ?? string.Empty);
        if (string.IsNullOrWhiteSpace(backupPath) || !Path.IsPathRooted(backupPath))
        {
            throw new InvalidDataException(
                $"Install manifest backup path for '{fileName}' is not an absolute path. Rollback stopped before touching any file.");
        }

        var fullBackup = Path.GetFullPath(backupPath);
        var comparison = OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
        var prefix = manifestDirectory.EndsWith(Path.DirectorySeparatorChar)
            ? manifestDirectory
            : manifestDirectory + Path.DirectorySeparatorChar;
        if (!fullBackup.StartsWith(prefix, comparison))
        {
            throw new InvalidDataException(
                $"Install manifest backup path for '{fileName}' points outside the backup folder ({backupPath}). Rollback stopped before touching any file.");
        }
    }

    public string? FindManifest(string paksFolder, string baseName, string? backupRoot = null)
    {
        if (string.IsNullOrWhiteSpace(paksFolder) || string.IsNullOrWhiteSpace(baseName))
        {
            return null;
        }

        var destinationFolder = Path.GetFullPath(paksFolder.Trim().Trim('"'));
        var backupParent = string.IsNullOrWhiteSpace(backupRoot)
            ? Path.Combine(Path.GetDirectoryName(destinationFolder.TrimEnd(Path.DirectorySeparatorChar)) ?? destinationFolder, BackupFolderName)
            : Path.GetFullPath(backupRoot.Trim().Trim('"'));
        if (!Directory.Exists(backupParent))
        {
            return null;
        }

        return Directory.EnumerateFiles(backupParent, ManifestFileName, SearchOption.AllDirectories)
            .Where(path => Directory.GetParent(path)?.Name.StartsWith(baseName + "_", StringComparison.OrdinalIgnoreCase) == true)
            .OrderByDescending(File.GetLastWriteTimeUtc)
            .FirstOrDefault();
    }

    private static string? ResolveSignatureSource(string paksFolder, string baseName, string? explicitPath, out string? error)
    {
        error = null;
        if (!string.IsNullOrWhiteSpace(explicitPath))
        {
            try
            {
                var full = Path.GetFullPath(explicitPath.Trim().Trim('"'));
                if (!File.Exists(full))
                {
                    error = $"Selected signature file not found: {full}";
                    return null;
                }

                if (!full.EndsWith(".sig", StringComparison.OrdinalIgnoreCase))
                {
                    error = $"Selected signature file must end with .sig: {Path.GetFileName(full)}";
                    return null;
                }

                if (new FileInfo(full).Length == 0)
                {
                    error = $"Selected signature file is empty: {Path.GetFileName(full)}";
                    return null;
                }

                return full;
            }
            catch (Exception exception) when (exception is ArgumentException or NotSupportedException or PathTooLongException)
            {
                error = $"Selected signature path is invalid: {exception.Message}";
                return null;
            }
        }

        var destinationSig = Path.Combine(paksFolder, baseName + ".sig");
        List<string> signatures;
        try
        {
            signatures = Directory.EnumerateFiles(paksFolder, "*.sig", SearchOption.TopDirectoryOnly)
                .Where(path => new FileInfo(path).Length > 0)
                .OrderBy(path =>
                {
                    var name = Path.GetFileNameWithoutExtension(path);
                    if (!name.Equals(baseName, StringComparison.OrdinalIgnoreCase) &&
                        !name.EndsWith("_P", StringComparison.OrdinalIgnoreCase))
                    {
                        return 0;
                    }

                    return name.Equals(baseName, StringComparison.OrdinalIgnoreCase) ? 2 : 1;
                })
                .ThenBy(path => path, StringComparer.OrdinalIgnoreCase)
                .ToList();
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            error = $"Could not read signatures in '{paksFolder}': {exception.Message}";
            return null;
        }

        var chosen = signatures.FirstOrDefault();
        if (chosen is null)
        {
            error = $"No .sig file found in '{paksFolder}'. Fortnite 14.60 has pak signing active: copy an existing .sig from the Paks folder and rename it to '{baseName}.sig', or select a .sig source.";
            return null;
        }

        return chosen;
    }

    private static string ComputeSha256(string path)
    {
        using var stream = File.OpenRead(path);
        return Convert.ToHexString(SHA256.HashData(stream)).ToLowerInvariant();
    }

    private static void TryDelete(string path)
    {
        try
        {
            if (File.Exists(path))
            {
                File.Delete(path);
            }
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            // Best-effort cleanup.
        }
    }

    private sealed record InstallManifest(
        string Schema,
        string BaseName,
        string PaksFolder,
        string BackupDirectory,
        DateTimeOffset InstalledUtc,
        string SignatureSource,
        List<ManifestInstalled> Installed,
        List<ManifestBackup> Backups);

    private sealed record ManifestInstalled(string FileName, string Sha256, long Bytes);

    private sealed record ManifestBackup(string FileName, bool Existed, string BackupPath, string Sha256, long Bytes);
}
