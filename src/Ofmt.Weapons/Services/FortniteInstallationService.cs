using Ofmt.Weapons.Models;
using Ofmt.Core;

namespace Ofmt.Weapons.Services;

/// <summary>
/// Finds a local Fortnite installation (Paks folder, executable, Oodle DLL) and an optional
/// Retrac mods folder, then installs/uninstalls mods directly into it with the Round B
/// backup/rollback installer.
/// </summary>
public static class FortniteInstallationLocator
{
    public static FortniteInstallation? Detect(string? rootOverride = null)
    {
        var candidates = new List<(string Path, string Source)>();
        if (!string.IsNullOrWhiteSpace(rootOverride))
        {
            candidates.Add((rootOverride.Trim().Trim('"'), "configured"));
        }

        var genericFortnitePath = Environment.GetEnvironmentVariable("FORTNITE_PATH");
        if (!string.IsNullOrWhiteSpace(genericFortnitePath))
        {
            candidates.Add((genericFortnitePath.Trim().Trim('"'), "FORTNITE_PATH"));
        }

        if (OfmtIdentity.FindEnvironmentVariable("FORTNITE_PATH") is { } fortniteEnvironment)
        {
            candidates.Add((fortniteEnvironment.Value.Trim().Trim('"'), fortniteEnvironment.Name));
        }

        var programFiles = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
        if (!string.IsNullOrWhiteSpace(programFiles))
        {
            candidates.Add((Path.Combine(programFiles, "Epic Games", "Fortnite"), "Epic Games default"));
        }

        candidates.Add((@"C:\Fortnite", "C:\\Fortnite"));
        candidates.Add((Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "FortniteGame"), "LocalAppData"));

        foreach (var (candidate, source) in candidates)
        {
            var detected = TryDetect(candidate, source);
            if (detected is not null)
            {
                return detected;
            }
        }

        return null;
    }

    public static FortniteInstallation DetectOrThrow(string? rootOverride = null)
    {
        return Detect(rootOverride)
            ?? throw new DirectoryNotFoundException(
                "No Fortnite installation found. Set OFMT_FORTNITE_PATH (or FORTNITE_PATH) or choose the FortniteGame folder / Paks folder manually.");
    }

    public static FortniteInstallation? TryDetect(string? path, string source = "manual")
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            return null;
        }

        string full;
        try
        {
            full = Path.GetFullPath(path.Trim().Trim('"'));
        }
        catch (Exception exception) when (exception is ArgumentException or NotSupportedException or PathTooLongException)
        {
            return null;
        }

        if (!Directory.Exists(full))
        {
            return null;
        }

        string? paks = null;
        string? gameRoot = null;
        var directPaks = Path.Combine(full, "FortniteGame", "Content", "Paks");
        if (Directory.Exists(directPaks))
        {
            paks = directPaks;
            gameRoot = full;
        }
        else if (Directory.Exists(Path.Combine(full, "Content", "Paks")))
        {
            paks = Path.Combine(full, "Content", "Paks");
            gameRoot = Path.GetFileName(full).Equals("FortniteGame", StringComparison.OrdinalIgnoreCase)
                ? Path.GetDirectoryName(full) ?? full
                : full;
        }
        else if (Path.GetFileName(full).Equals("Paks", StringComparison.OrdinalIgnoreCase))
        {
            paks = full;
            var content = Directory.GetParent(full);
            var fortniteGame = content?.Parent;
            gameRoot = fortniteGame is not null && fortniteGame.Name.Equals("FortniteGame", StringComparison.OrdinalIgnoreCase)
                ? fortniteGame.Parent?.FullName ?? fortniteGame.FullName
                : fortniteGame?.FullName ?? full;
        }
        else
        {
            try
            {
                if (Directory.EnumerateFiles(full, "*.pak", SearchOption.TopDirectoryOnly).Any())
                {
                    paks = full;
                    gameRoot = full;
                }
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                return null;
            }
        }

        if (paks is null || gameRoot is null)
        {
            return null;
        }

        var executable = new[]
            {
                Path.Combine(gameRoot, "FortniteGame", "Binaries", "Win64", "FortniteClient-Win64-Shipping.exe"),
                Path.Combine(gameRoot, "FortniteGame", "Binaries", "Win64", "FortniteClient-Win64-Shipping_EAC.exe"),
                Path.Combine(gameRoot, "Binaries", "Win64", "FortniteClient-Win64-Shipping.exe"),
            }
            .FirstOrDefault(File.Exists);
        var oodle = ToolAutoLocator.FindOodle(gameRoot);
        var retrac = FindRetracModsFolder(gameRoot, paks);
        return new FortniteInstallation(gameRoot, paks, retrac, executable, oodle, source);
    }

    public static string? FindRetracModsFolder(string gameRoot, string paksFolder)
    {
        var candidates = new List<string>();
        var genericRetracMods = Environment.GetEnvironmentVariable("RETRAC_MODS_PATH");
        if (!string.IsNullOrWhiteSpace(genericRetracMods))
        {
            candidates.Add(genericRetracMods.Trim().Trim('"'));
        }

        var ofmtRetracMods = OfmtIdentity.GetEnvironmentVariable("RETRAC_MODS");
        if (!string.IsNullOrWhiteSpace(ofmtRetracMods))
        {
            candidates.Add(ofmtRetracMods.Trim().Trim('"'));
        }

        candidates.Add(Path.Combine(gameRoot, "Retrac", "Mods"));
        candidates.Add(Path.Combine(gameRoot, "RetracMods"));
        candidates.Add(Path.Combine(paksFolder, "Retrac"));
        candidates.Add(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Retrac", "Mods"));
        candidates.Add(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Retrac", "Mods"));
        foreach (var candidate in candidates)
        {
            try
            {
                if (Directory.Exists(candidate))
                {
                    return Path.GetFullPath(candidate);
                }
            }
            catch (Exception exception) when (exception is ArgumentException or NotSupportedException or PathTooLongException)
            {
                // Ignore malformed candidates.
            }
        }

        return null;
    }

    public static string ResolveInstallTarget(FortniteInstallation installation, bool useRetracMods)
    {
        ArgumentNullException.ThrowIfNull(installation);
        if (useRetracMods)
        {
            return installation.RetracModsFolder
                ?? throw new InvalidOperationException(
                    "No Retrac mods folder was found. Create one (for example Fortnite/Retrac/Mods) or set OFMT_RETRAC_MODS (or RETRAC_MODS_PATH), or install into the Paks folder instead.");
        }

        return installation.PaksFolder;
    }
}

public sealed class FortniteModService
{
    private readonly ModInstallerService _installer;

    public FortniteModService(ModInstallerService? installer = null)
    {
        _installer = installer ?? new ModInstallerService();
    }

    public ModInstallResult InstallMod(
        FortniteInstallation installation,
        string baseName,
        IReadOnlyList<string> packageFiles,
        bool useRetracMods = false,
        string? signatureSourcePath = null,
        string? backupRoot = null,
        bool allowOverwrite = true)
    {
        ArgumentNullException.ThrowIfNull(installation);
        var target = FortniteInstallationLocator.ResolveInstallTarget(installation, useRetracMods);
        Directory.CreateDirectory(target);
        var signature = signatureSourcePath ?? FindSignature(target) ?? FindSignature(installation.PaksFolder);
        return _installer.Install(baseName, packageFiles, target, allowOverwrite, signature, backupRoot);
    }

    public ModRollbackResult UninstallMod(
        FortniteInstallation installation,
        string baseName,
        bool useRetracMods = false,
        string? backupRoot = null,
        bool force = false)
    {
        ArgumentNullException.ThrowIfNull(installation);
        var target = FortniteInstallationLocator.ResolveInstallTarget(installation, useRetracMods);
        return _installer.Rollback(target, baseName, null, backupRoot, force);
    }

    private static string? FindSignature(string folder)
    {
        try
        {
            if (!Directory.Exists(folder))
            {
                return null;
            }

            return Directory.EnumerateFiles(folder, "*.sig", SearchOption.TopDirectoryOnly)
                .OrderBy(path => path, StringComparer.OrdinalIgnoreCase)
                .FirstOrDefault();
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }
}
