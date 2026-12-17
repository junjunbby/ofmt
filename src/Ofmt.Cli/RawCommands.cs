using System.Text;
using System.Text.Json;
using Ofmt.AppLogic;
using Ofmt.Infrastructure.Settings;
using Ofmt.Runtime.Cooking;
using Ofmt.Weapons.Models;

namespace Ofmt.Cli;

/// <summary>CLI surface for the Raw Assets / Cooking tab: inspect, list, cook and library.</summary>
public static class RawCommands
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
    };

    public static async Task<int> RunAsync(string[] args)
    {
        Console.OutputEncoding = new UTF8Encoding(false);
        if (args.Length == 0 || args[0] is "help" or "--help" or "-h")
        {
            PrintHelp();
            return 0;
        }

        try
        {
            var command = args[0].ToLowerInvariant();
            var rest = args.Skip(1).ToArray();
            var options = ParseOptions(rest, out var positional);
            switch (command)
            {
                case "info":
                    return Info(positional, options);
                case "list":
                    return List(positional);
                case "import":
                    return Import(positional, options);
                case "library":
                    return Library(options);
                case "cook":
                    return await CookAsync(args);
                default:
                    Console.Error.WriteLine($"ERROR: unknown raw command '{args[0]}'.");
                    PrintHelp();
                    return 1;
            }
        }
        catch (Exception exception) when (exception is not OutOfMemoryException)
        {
            Console.Error.WriteLine($"ERROR: {exception.Message}");
            return 1;
        }
    }

    private static int Info(List<string> positional, Dictionary<string, List<string>> options)
    {
        if (positional.Count != 1)
        {
            Console.Error.WriteLine("ERROR: use: raw info <file> [--json <file>]");
            return 1;
        }

        var document = new RawAssetEditor().Open(positional[0]);
        Console.WriteLine($"File: {document.FilePath}");
        Console.WriteLine($"Kind: {document.Kind}  Asset: {document.AssetName}  Content: {document.ContentPath}");
        Console.WriteLine($"Details: {document.SizeText}");
        if (document.Kind == RawAssetKind.Sound && document.Waveform.Count > 0)
        {
            Console.WriteLine("Waveform: " + RawAssetUi.ToWaveformText(document.Waveform, 72));
        }

        if (document.Kind == RawAssetKind.Mesh && !string.IsNullOrWhiteSpace(document.BoundsText))
        {
            Console.WriteLine($"Bounds: {document.BoundsText}");
            Console.WriteLine($"Materials: {(document.Materials.Count == 0 ? "—" : string.Join(", ", document.Materials))}");
        }

        Console.WriteLine("Properties:");
        Console.WriteLine(JsonSerializer.Serialize(document.Properties, JsonOptions));
        var jsonPath = Value(options, "--json");
        if (!string.IsNullOrWhiteSpace(jsonPath))
        {
            File.WriteAllText(Path.GetFullPath(jsonPath), JsonSerializer.Serialize(new
            {
                document.FilePath,
                kind = document.Kind.ToString(),
                document.AssetName,
                document.ContentPath,
                document.SizeText,
                document.Waveform,
                properties = document.Properties,
            }, JsonOptions), new UTF8Encoding(false));
            Console.WriteLine($"JSON written: {Path.GetFullPath(jsonPath)}");
        }

        return 0;
    }

    private static int List(List<string> positional)
    {
        if (positional.Count != 1 || !Directory.Exists(positional[0]))
        {
            Console.Error.WriteLine("ERROR: use: raw list <folder>");
            return 1;
        }

        var editor = new RawAssetEditor();
        var files = Directory.EnumerateFiles(positional[0], "*", SearchOption.AllDirectories)
            .Where(RawAssetEditor.IsSupportedAssetFile)
            .OrderBy(path => path, StringComparer.OrdinalIgnoreCase)
            .ToList();
        Console.WriteLine($"{files.Count} raw asset(s) in {Path.GetFullPath(positional[0])}");
        foreach (var file in files)
        {
            var document = editor.Open(file);
            Console.WriteLine($"  {Path.GetRelativePath(positional[0], file)}  [{document.KindLabel}]  {document.SizeText}");
        }

        return 0;
    }

    private static int Import(List<string> positional, Dictionary<string, List<string>> options)
    {
        if (positional.Count == 0)
        {
            Console.Error.WriteLine("ERROR: use: raw import <sourceFile> --folder <rawAssetsFolder> [--content </Game/Path/Asset>] [--name <AssetName>]");
            return 1;
        }

        var folder = Value(options, "--folder") ?? Value(options, "--raw-folder");
        if (string.IsNullOrWhiteSpace(folder))
        {
            Console.Error.WriteLine("ERROR: --folder <rawAssetsFolder> is required for raw import.");
            return 1;
        }

        var result = RawImportIntakeService.Import(
            positional[0],
            folder,
            Value(options, "--content") ?? Value(options, "--target-content"),
            Value(options, "--name") ?? Value(options, "--target-name"));
        Console.WriteLine($"Imported raw asset: {result.AssetName} [{result.Kind}]");
        Console.WriteLine($"  file={result.FilePath}");
        Console.WriteLine($"  sidecar={result.SidecarPath}");
        Console.WriteLine($"  contentPath={result.ContentPath}  bytes={result.SizeBytes}");
        return 0;
    }

    private static int Library(Dictionary<string, List<string>> options)
    {
        var staging = Value(options, "--staging") ?? AppSettings.Load().CookStagingRoot;
        var assets = RawCookedLibraryStore.Load(staging);
        Console.WriteLine($"Raw cooked library: {RawCookedLibraryStore.GetManifestPath(staging)} ({assets.Count} asset(s))");
        foreach (var asset in assets)
        {
            Console.WriteLine($"  {(asset.IsValid ? "OK " : "MISSING ")} {asset.AssetName} [{asset.Kind}] -> {asset.ContentPath} ({asset.Files.Count} file(s))");
        }

        return 0;
    }

    private static async Task<int> CookAsync(string[] args)
    {
        if (args.Length < 2)
        {
            Console.Error.WriteLine("ERROR: use: raw cook <rawFolder> [--editor <exe>] [--project <.uproject>] [--blender <exe>] [--staging <dir>] [--paks <folder>] [--name <modName>] [--container classic|iostore] [--platform WindowsNoEditor] [--deploy] [--timeout <minutes>] [--json <file>]");
            return 1;
        }

        var rawFolder = args[1];
        var options = ParseOptions(args.Skip(2).ToArray(), out var positional);
        if (positional.Count != 0)
        {
            Console.Error.WriteLine("ERROR: unexpected positional argument for raw cook: " + string.Join(" ", positional));
            return 1;
        }

        var settings = AppSettings.Load();
        var container = (Value(options, "--container") ?? "classic").Trim().ToLowerInvariant() switch
        {
            "classic" or "pak" => WeaponContainerOutput.ClassicPak,
            "iostore" or "zen" or "utoc" => WeaponContainerOutput.IoStore,
            _ => (WeaponContainerOutput?)null,
        };
        if (container is null)
        {
            Console.Error.WriteLine("ERROR: --container must be 'classic' or 'iostore'.");
            return 1;
        }

        var request = new RawCookRequest
        {
            RawAssetsFolder = rawFolder,
            EditorPath = Value(options, "--editor") ?? settings.UnrealEditorPath,
            ProjectPath = Value(options, "--project") ?? settings.UnrealProjectPath,
            BlenderPath = Value(options, "--blender") ?? settings.BlenderPath,
            StagingRoot = Value(options, "--staging") ?? settings.CookStagingRoot,
            PaksFolder = Value(options, "--paks") ?? settings.PaksFolder,
            ModName = Value(options, "--name") ?? "OfmtRawCook",
            ContainerOutput = container.Value,
            TargetPlatform = Value(options, "--platform") ?? "WindowsNoEditor",
            Deploy = options.ContainsKey("--deploy"),
            Timeout = TimeSpan.FromMinutes(int.TryParse(Value(options, "--timeout"), out var minutes) ? Math.Clamp(minutes, 1, 720) : 60),
            RepakPath = settings.RepakPath,
            RetocPath = settings.RetocPath,
        };

        using var cts = new CancellationTokenSource();
        ConsoleCancelEventHandler handler = (_, eventArgs) =>
        {
            eventArgs.Cancel = true;
            Console.WriteLine("Canceling raw cook…");
            cts.Cancel();
        };
        Console.CancelKeyPress += handler;
        try
        {
            var progress = new InlineProgress<RawCookProgress>(value =>
            {
                if (value.LogLine is not null)
                {
                    Console.WriteLine($"    {value.LogLine}");
                }
                else
                {
                    Console.WriteLine($"[{value.Percent:0}% · {value.State}] {value.StepTitle}: {value.Message}");
                }
            });
            var result = await new RawAssetCookPipeline().RunAsync(request, progress, cts.Token);
            Console.WriteLine();
            Console.WriteLine($"Raw cook OK: {result.Assets.Count} asset(s) in library {result.LibraryManifestPath}");
            foreach (var asset in result.Assets)
            {
                Console.WriteLine($"  {asset.AssetName} [{asset.Kind}] -> {asset.ContentPath} ({asset.Files.Count} cooked file(s))");
            }

            Console.WriteLine($"Package: {result.Cook.Package.PrimaryOutputPath}");
            Console.WriteLine($"Import script: {result.ImportScriptPath}");
            Console.WriteLine($"Cook log: {result.Cook.LogPath}");
            foreach (var warning in result.Warnings.Distinct())
            {
                Console.WriteLine($"WARN: {warning}");
            }

            var jsonPath = Value(options, "--json");
            if (!string.IsNullOrWhiteSpace(jsonPath))
            {
                File.WriteAllText(Path.GetFullPath(jsonPath), JsonSerializer.Serialize(new
                {
                    modName = result.ModName,
                    libraryManifest = result.LibraryManifestPath,
                    importScript = result.ImportScriptPath,
                    package = result.Cook.Package.PrimaryOutputPath,
                    assets = result.Assets,
                    warnings = result.Warnings.Distinct().ToList(),
                }, JsonOptions), new UTF8Encoding(false));
            }

            return 0;
        }
        catch (OperationCanceledException)
        {
            Console.Error.WriteLine("Raw cook canceled.");
            return 130;
        }
        finally
        {
            Console.CancelKeyPress -= handler;
        }
    }

    private static void PrintHelp()
    {
        Console.WriteLine("""
            raw — Raw Assets / Cooking (OFMT)
              raw info <file> [--json <file>]         Inspect texture/sound/mesh metadata, waveform and sidecar properties
              raw list <folder>                       List supported raw assets in a folder
              raw import <file> --folder <dir> [--content </Game/Path/Asset>] [--name <Name>]
                                                      Copy a mesh/texture/sound into the Raw Assets folder and write its sidecar
              raw cook <rawFolder> [options]          Prepare → (Blender PSK/PSA) → UE Python import → UE cook → raw library
                  --editor <exe> --project <.uproject> --blender <exe> --staging <dir> --paks <folder>
                  --name <modName> --container classic|iostore --platform WindowsNoEditor --deploy --timeout <min> --json <file>
              raw library [--staging <dir>]           List cooked raw assets ready for Item Modding

            Paths default to Settings → PATHS & TOOLS (Unreal Editor, Unreal Project, Blender, Cook / Staging, Paks, Retoc, Repak).
            """);
    }

    private static Dictionary<string, List<string>> ParseOptions(string[] args, out List<string> positional)
    {
        positional = [];
        var options = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);
        var flags = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "--deploy" };
        for (var index = 0; index < args.Length; index++)
        {
            var arg = args[index];
            if (!arg.StartsWith("--", StringComparison.Ordinal))
            {
                positional.Add(arg);
                continue;
            }

            var name = arg;
            string? value = null;
            var equals = arg.IndexOf('=');
            if (equals > 0)
            {
                name = arg[..equals];
                value = arg[(equals + 1)..];
            }
            else if (!flags.Contains(name) && index + 1 < args.Length && !args[index + 1].StartsWith("--", StringComparison.Ordinal))
            {
                value = args[++index];
            }

            if (!options.TryGetValue(name, out var values))
            {
                values = [];
                options[name] = values;
            }

            if (value is not null)
            {
                values.Add(value);
            }
        }

        return options;
    }

    private static string? Value(Dictionary<string, List<string>> options, string name) =>
        options.TryGetValue(name, out var values) && values.Count > 0 ? values[^1] : null;

    private sealed class InlineProgress<T> : IProgress<T>
    {
        private readonly Action<T> _handler;
        public InlineProgress(Action<T> handler) => _handler = handler;
        public void Report(T value) => _handler(value);
    }
}
