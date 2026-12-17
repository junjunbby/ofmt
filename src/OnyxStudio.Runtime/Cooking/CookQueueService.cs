using OnyxStudio.Weapons.Models;

namespace OnyxStudio.Runtime.Cooking;

/// <summary>
/// Cooks several raw assets one after another through <see cref="RawAssetCookPipeline"/>.
/// Each asset gets its own staging run so one bad file does not stop the rest of the queue.
/// </summary>
public sealed class CookQueueService
{
    private readonly Func<RawCookRequest, IProgress<RawCookProgress>?, CancellationToken, Task<RawCookResult>> _runner;

    public CookQueueService(
        Func<RawCookRequest, IProgress<RawCookProgress>?, CancellationToken, Task<RawCookResult>>? runner = null)
    {
        _runner = runner ?? ((request, progress, token) => new RawAssetCookPipeline().RunAsync(request, progress, token));
    }

    public async Task<CookQueueResult> RunAsync(
        RawCookRequest template,
        IReadOnlyList<string> assetPaths,
        IProgress<RawCookProgress>? progress = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(template);
        if (assetPaths is null || assetPaths.Count == 0)
        {
            throw new InvalidOperationException("Add at least one raw asset to the cook queue.");
        }

        var results = new List<CookQueueItemResult>();
        var queueRoot = Path.Combine(Path.GetTempPath(), "OnyxStudio", "CookQueue", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(queueRoot);
        try
        {
            for (var index = 0; index < assetPaths.Count; index++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var assetPath = assetPaths[index] ?? string.Empty;
                var source = assetPath;
                try
                {
                    if (string.IsNullOrWhiteSpace(assetPath))
                    {
                        throw new InvalidOperationException("Raw asset path is empty.");
                    }

                    source = Path.GetFullPath(assetPath.Trim().Trim('"'));
                    if (!File.Exists(source))
                    {
                        results.Add(new CookQueueItemResult(source, false, $"File not found: {source}"));
                        continue;
                    }

                    var itemFolder = Path.Combine(queueRoot, $"{index:D3}_{Path.GetFileNameWithoutExtension(source)}");
                    Directory.CreateDirectory(itemFolder);
                    var staged = Path.Combine(itemFolder, Path.GetFileName(source));
                    File.Copy(source, staged, overwrite: true);
                    var sidecar = RawAssetEditor.SidecarPathFor(source);
                    if (File.Exists(sidecar))
                    {
                        File.Copy(sidecar, RawAssetEditor.SidecarPathFor(staged), overwrite: true);
                    }

                    if (Path.GetExtension(source).Equals(".psk", StringComparison.OrdinalIgnoreCase))
                    {
                        var psa = Path.ChangeExtension(source, ".psa");
                        if (File.Exists(psa))
                        {
                            File.Copy(psa, Path.ChangeExtension(staged, ".psa"), overwrite: true);
                        }
                    }

                    var assetName = Path.GetFileNameWithoutExtension(source);
                    var request = template with
                    {
                        RawAssetsFolder = itemFolder,
                        ModName = $"{template.ModName}_{assetName}",
                    };
                    var result = await _runner(request, progress, cancellationToken);
                    results.Add(new CookQueueItemResult(source, true,
                        $"Cooked {assetName}: {result.Assets.Count} asset(s), {result.Warnings.Count} warning(s)."));
                }
                catch (OperationCanceledException)
                {
                    throw;
                }
                catch (Exception exception)
                {
                    results.Add(new CookQueueItemResult(source, false, exception.Message));
                }
            }
        }
        finally
        {
            try
            {
                if (Directory.Exists(queueRoot))
                {
                    Directory.Delete(queueRoot, recursive: true);
                }
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                // Temp cleanup is best effort.
            }
        }

        return new CookQueueResult(results);
    }
}
