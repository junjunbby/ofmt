using OnyxStudio.Infrastructure.Settings;
using OnyxStudio.Runtime.Retoc;
using OnyxStudio.Weapons.Models;

namespace OnyxStudio.Cli;

/// <summary>CLI surface for container work: native classic .pak, retoc for IoStore/Zen and inspection.</summary>
public static class RetocCommands
{
    public static int Run(string[] args)
    {
        if (args.Length == 0 || args[0] is "help" or "--help" or "-h")
        {
            PrintHelp();
            return 0;
        }

        try
        {
            var operation = args[0].ToLowerInvariant();
            var rest = args.Skip(1).ToArray();
            var settings = AppSettings.Load();
            var options = ParseOptions(rest, out var positional);
            var version = Value(options, "--version") ?? RetocEngine.DefaultVersion;
            var retocPath = Value(options, "--retoc") ?? settings.RetocPath;
            var repakPath = Value(options, "--repak") ?? settings.RepakPath;
            var engine = new RetocEngine(retocPath, repakPath);
            var progress = new InlineProgress<RetocProgress>(value =>
            {
                if (value.LogLine is null)
                {
                    Console.WriteLine($"[retoc {value.Operation} {value.Percent:0}% · {value.Mode}] {value.Message}");
                }
                else
                {
                    Console.WriteLine($"  {value.LogLine}");
                }
            });

            switch (operation)
            {
                case "info" or "list" or "verify":
                {
                    if (positional.Count != 1)
                    {
                        Console.Error.WriteLine("ERROR: use: retoc info <file.pak|file.utoc>");
                        return 1;
                    }

                    var result = engine.Inspect(positional[0], progress);
                    Console.WriteLine($"Mode: {result.Mode}");
                    Console.WriteLine(result.Message);
                    foreach (var line in result.Verification)
                    {
                        Console.WriteLine($"  {line}");
                    }

                    return 0;
                }
                case "pack":
                {
                    if (positional.Count != 2)
                    {
                        Console.Error.WriteLine("ERROR: use: retoc pack <stagingDir> <outputDir> [--name <base>] [--container classic|iostore] [--version UE4_26]");
                        return 1;
                    }

                    var containerText = (Value(options, "--container") ?? "classic").Trim().ToLowerInvariant();
                    var container = containerText switch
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

                    var result = engine.Pack(new RetocPackRequest
                    {
                        StagingDirectory = positional[0],
                        OutputDirectory = positional[1],
                        PakBaseName = Value(options, "--name") ?? "OnyxRaw_P",
                        ContainerOutput = container.Value,
                        Version = version,
                        RetocPath = retocPath,
                        RepakPath = repakPath,
                    }, progress);
                    PrintResult(result);
                    return 0;
                }
                case "unpack":
                {
                    if (positional.Count != 2)
                    {
                        Console.Error.WriteLine("ERROR: use: retoc unpack <file.pak|file.utoc> <outputDir> [--version UE4_26]");
                        return 1;
                    }

                    var result = engine.Unpack(positional[0], positional[1], version, progress);
                    PrintResult(result);
                    return 0;
                }
                case "to-zen":
                {
                    if (positional.Count != 2)
                    {
                        Console.Error.WriteLine("ERROR: use: retoc to-zen <stagingDir> <output.utoc> [--version UE4_26]");
                        return 1;
                    }

                    var result = engine.ToZen(positional[0], positional[1], version, progress);
                    PrintResult(result);
                    return 0;
                }
                case "to-legacy":
                {
                    if (positional.Count != 2)
                    {
                        Console.Error.WriteLine("ERROR: use: retoc to-legacy <inputPaksFolderOrUtoc> <outputDir> [--version UE4_26] [--filter <x>] [--shaders]");
                        return 1;
                    }

                    var result = engine.ToLegacy(
                        positional[0],
                        positional[1],
                        version,
                        filters: options.TryGetValue("--filter", out var filters) ? filters : null,
                        includeShaders: options.ContainsKey("--shaders"),
                        progress: progress);
                    PrintResult(result);
                    return 0;
                }
                default:
                    Console.Error.WriteLine($"ERROR: unknown retoc command '{args[0]}'.");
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

    private static void PrintResult(RetocOperationResult result)
    {
        Console.WriteLine($"{result.Operation} OK ({result.Mode}): {result.Message}");
        foreach (var verification in result.Verification.Take(20))
        {
            Console.WriteLine($"  {verification}");
        }

        if (result.OutputFiles.Count > 0)
        {
            Console.WriteLine($"  Files ({result.OutputFiles.Count}):");
            foreach (var file in result.OutputFiles.Take(40))
            {
                Console.WriteLine($"    {file}");
            }
        }
    }

    private static void PrintHelp()
    {
        Console.WriteLine("""
            retoc — native classic .pak engine + retoc integration (Onyx Studio)
              retoc info <file.pak|file.utoc>
              retoc pack <stagingDir> <outputDir> [--name <base>] [--container classic|iostore] [--version UE4_26]
              retoc unpack <file.pak|file.utoc> <outputDir> [--version UE4_26]
              retoc to-zen <stagingDir> <output.utoc> [--version UE4_26]
              retoc to-legacy <inputPaksFolderOrUtoc> <outputDir> [--version UE4_26] [--filter <x>] [--shaders]

            Classic .pak pack/unpack/verify is native (built-in PakBuilder/PakReader, no retoc.exe needed).
            IoStore .utoc/.ucas and Legacy ↔ Zen use retoc when found via --retoc, Settings → RETOC or PATH;
            when missing, the command fails with the exact download hint (https://github.com/trumank/retoc/releases).
            """);
    }

    private static Dictionary<string, List<string>> ParseOptions(string[] args, out List<string> positional)
    {
        positional = [];
        var options = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);
        var flags = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "--shaders", "--no-shaders" };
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
