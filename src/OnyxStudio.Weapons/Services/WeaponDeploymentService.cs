using OnyxStudio.Weapons.Models;

namespace OnyxStudio.Weapons.Services;

public sealed class WeaponDeploymentService
{
    public WeaponDeploymentResult Deploy(WeaponModResult result, string paksFolder)
    {
        if (result is null)
        {
            throw new ArgumentNullException(nameof(result));
        }

        if (string.IsNullOrWhiteSpace(paksFolder))
        {
            throw new ArgumentException("A Paks folder is required.", nameof(paksFolder));
        }

        var destinationFolder = Path.GetFullPath(paksFolder);
        if (!Directory.Exists(destinationFolder))
        {
            throw new DirectoryNotFoundException($"Paks folder does not exist: {destinationFolder}");
        }

        var sourceFiles = new[] { result.PakPath, result.UtocPath, result.UcasPath }
            .Where(path => !string.IsNullOrWhiteSpace(path))
            .Select(path => Path.GetFullPath(path!))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();

        if (sourceFiles.Count == 0)
        {
            throw new InvalidOperationException("The mod result has no package files to deploy.");
        }

        var expectedBaseName = result.PakBaseName; // e.g. Onyx_Rifle_P
        if (!expectedBaseName.EndsWith("_P", StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException(
                $"Refusing to deploy '{expectedBaseName}': a mod package name must end with _P.");
        }

        foreach (var source in sourceFiles)
        {
            if (!File.Exists(source))
            {
                throw new FileNotFoundException($"Mod package file is missing: {source}", source);
            }

            var fileName = Path.GetFileName(source);
            var extension = Path.GetExtension(fileName);
            var allowed = new[] { ".pak", ".utoc", ".ucas" };
            if (!allowed.Contains(extension, StringComparer.OrdinalIgnoreCase))
            {
                throw new InvalidOperationException($"Refusing to deploy unexpected file type: {fileName}");
            }

            if (!Path.GetFileNameWithoutExtension(fileName).Equals(expectedBaseName, StringComparison.OrdinalIgnoreCase))
            {
                throw new InvalidOperationException(
                    $"Refusing to deploy '{fileName}': file name does not match package base '{expectedBaseName}'.");
            }
        }

        var conflicts = sourceFiles
            .Select(source => Path.Combine(destinationFolder, Path.GetFileName(source)))
            .Where(File.Exists)
            .ToList();
        if (conflicts.Count > 0)
        {
            throw new IOException(
                "Refusing to overwrite existing file(s) in the Paks folder: " +
                string.Join(", ", conflicts.Select(Path.GetFileName)) +
                ". Onyx Studio never overwrites originals or earlier mods. Choose a different mod name or remove the old mod files yourself.");
        }

        var created = new List<string>();
        var tempFiles = new List<string>();
        var verification = new List<string>();
        try
        {
            foreach (var source in sourceFiles)
            {
                var destination = Path.Combine(destinationFolder, Path.GetFileName(source));
                var temp = Path.Combine(destinationFolder, $".{Path.GetFileName(source)}.onyxtmp-{Guid.NewGuid():N}");
                var sourceHash = PakPackService.ComputeSha256(source);
                File.Copy(source, temp, overwrite: false);
                tempFiles.Add(temp);
                var copiedHash = PakPackService.ComputeSha256(temp);
                if (!string.Equals(sourceHash, copiedHash, StringComparison.OrdinalIgnoreCase))
                {
                    throw new IOException($"Copy verification failed for '{Path.GetFileName(source)}': SHA-256 differs.");
                }

                if (File.Exists(destination))
                {
                    throw new IOException($"Refusing to overwrite existing file: {destination}");
                }

                File.Move(temp, destination, overwrite: false);
                tempFiles.Remove(temp);
                created.Add(destination);
                verification.Add($"{Path.GetFileName(destination)}: copied, {new FileInfo(destination).Length} bytes, SHA-256 {copiedHash}.");
            }
        }
        catch
        {
            foreach (var temp in tempFiles)
            {
                try
                {
                    if (File.Exists(temp))
                    {
                        File.Delete(temp);
                    }
                }
                catch (IOException)
                {
                    // Best-effort cleanup of our own temp file.
                }
            }

            foreach (var file in created)
            {
                try
                {
                    if (File.Exists(file))
                    {
                        File.Delete(file);
                    }
                }
                catch (IOException)
                {
                    // Best-effort rollback of files created in this call only.
                }
            }

            throw;
        }

        return new WeaponDeploymentResult(destinationFolder, created, verification);
    }
}
