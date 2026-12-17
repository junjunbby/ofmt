using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using OnyxStudio.Weapons.Models;
using OnyxStudio.Weapons.Services;

namespace OnyxStudio.Runtime.Cooking;

public sealed class PhysicsAssetSpec
{
    public string Name { get; set; } = string.Empty;
    public string PackagePath { get; set; } = "/Game/OnyxPhysics";
    public string SkeletalMesh { get; set; } = string.Empty;
    public List<PhysicsBodySpec> Bodies { get; set; } = [];
    public List<PhysicsConstraintSpec> Constraints { get; set; } = [];
}

public sealed class PhysicsBodySpec
{
    public string Name { get; set; } = string.Empty;
    public string Bone { get; set; } = string.Empty;
    public float Mass { get; set; } = 1f;
    public float Radius { get; set; } = 10f;
    public float Length { get; set; } = 20f;
    public string Shape { get; set; } = "Capsule";
    public bool SimulatePhysics { get; set; } = true;
    public bool Gravity { get; set; } = true;
}

public sealed class PhysicsConstraintSpec
{
    public string Bone1 { get; set; } = string.Empty;
    public string Bone2 { get; set; } = string.Empty;
    public float LinearLimit { get; set; } = 0f;
    public float AngularLimit { get; set; } = 45f;
    public float Stiffness { get; set; } = 100f;
    public float Damping { get; set; } = 10f;
}

/// <summary>
/// JsonAsAsset-inspired physics asset builder: reads a small JSON spec (bodies + constraints)
/// and writes a Unreal Python script that creates the PhysicsAsset via PhysicsAssetFactory.
/// When UnrealEditor-Cmd and a project are supplied, the script is executed immediately.
/// </summary>
public sealed class PhysicsAssetJsonService
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNameCaseInsensitive = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
        Converters = { new JsonStringEnumConverter() },
    };

    private readonly IUnrealCookProcessRunner _runner;

    public PhysicsAssetJsonService(IUnrealCookProcessRunner? runner = null)
    {
        _runner = runner ?? new UnrealCookProcessRunner();
    }

    public static PhysicsAssetSpec LoadSpec(string jsonPath)
    {
        if (string.IsNullOrWhiteSpace(jsonPath))
        {
            throw new ArgumentException("Choose a physics JSON file.", nameof(jsonPath));
        }

        var full = Path.GetFullPath(jsonPath.Trim().Trim('"'));
        if (!File.Exists(full))
        {
            throw new FileNotFoundException($"Physics JSON not found: {full}", full);
        }

        PhysicsAssetSpec? spec;
        try
        {
            spec = JsonSerializer.Deserialize<PhysicsAssetSpec>(File.ReadAllText(full), JsonOptions);
        }
        catch (JsonException exception)
        {
            throw new InvalidDataException($"Physics JSON '{Path.GetFileName(full)}' is invalid: {exception.Message}", exception);
        }

        if (spec is null)
        {
            throw new InvalidDataException($"Physics JSON '{Path.GetFileName(full)}' is empty.");
        }

        Validate(spec);
        return spec;
    }

    public static void Validate(PhysicsAssetSpec spec)
    {
        if (string.IsNullOrWhiteSpace(spec.Name))
        {
            throw new InvalidDataException("Physics JSON needs a non-empty 'name'.");
        }

        if (!spec.Name.All(character => char.IsLetterOrDigit(character) || character == '_'))
        {
            throw new InvalidDataException($"Physics asset name '{spec.Name}' may only contain letters, digits and underscores.");
        }

        if (string.IsNullOrWhiteSpace(spec.PackagePath) || !spec.PackagePath.StartsWith("/Game/", StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidDataException("Physics JSON 'packagePath' must start with /Game/ (for example /Game/OnyxPhysics).");
        }

        if (spec.Bodies.Count == 0)
        {
            throw new InvalidDataException("Physics JSON needs at least one body in 'bodies'.");
        }

        var bones = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var body in spec.Bodies)
        {
            if (string.IsNullOrWhiteSpace(body.Bone))
            {
                throw new InvalidDataException("Every physics body needs a 'bone'.");
            }

            if (!bones.Add(body.Bone))
            {
                throw new InvalidDataException($"Physics bone '{body.Bone}' is listed twice.");
            }

            if (body.Radius <= 0 || body.Length < 0 || body.Mass <= 0)
            {
                throw new InvalidDataException($"Physics body '{body.Bone}' needs radius > 0, length >= 0 and mass > 0.");
            }
        }

        foreach (var constraint in spec.Constraints)
        {
            if (string.IsNullOrWhiteSpace(constraint.Bone1) || string.IsNullOrWhiteSpace(constraint.Bone2))
            {
                throw new InvalidDataException("Every physics constraint needs 'bone1' and 'bone2'.");
            }

            if (!bones.Contains(constraint.Bone1) || !bones.Contains(constraint.Bone2))
            {
                throw new InvalidDataException($"Constraint '{constraint.Bone1}' → '{constraint.Bone2}' references a bone that is not in 'bodies'.");
            }
        }
    }

    public static string BuildPythonScript(PhysicsAssetSpec spec)
    {
        Validate(spec);
        var specJson = JsonSerializer.Serialize(spec, JsonOptions);
        var builder = new StringBuilder();
        builder.AppendLine("import json");
        builder.AppendLine("import unreal");
        builder.AppendLine();
        builder.AppendLine("spec = json.loads(r'''" + specJson.Replace("'''", "\\'\\'\\'") + "''')");
        builder.AppendLine("asset_path = spec['packagePath'].rstrip('/') + '/' + spec['name']");
        builder.AppendLine("if unreal.EditorAssetLibrary.does_asset_exist(asset_path):");
        builder.AppendLine("    raise RuntimeError('PhysicsAsset already exists (not overwritten): ' + asset_path + '. Choose another name/packagePath or remove it in Unreal Editor first.')");
        builder.AppendLine("factory = unreal.PhysicsAssetFactory()");
        builder.AppendLine("mesh = unreal.load_asset(spec['skeletalMesh']) if spec.get('skeletalMesh') else None");
        builder.AppendLine("if mesh is not None:");
        builder.AppendLine("    factory.set_editor_property('skeletal_mesh', mesh)");
        builder.AppendLine("asset = unreal.AssetToolsHelpers.get_asset_tools().create_asset(spec['name'], spec['packagePath'], unreal.PhysicsAsset, factory)");
        builder.AppendLine("if asset is None:");
        builder.AppendLine("    raise RuntimeError('PhysicsAsset could not be created: ' + asset_path)");
        builder.AppendLine("if mesh is not None:");
        builder.AppendLine("    try:");
        builder.AppendLine("        asset.set_editor_property('preview_skeletal_mesh', mesh)");
        builder.AppendLine("    except Exception as error:");
        builder.AppendLine("        unreal.log_warning('preview_skeletal_mesh: ' + str(error))");
        builder.AppendLine("unreal.log('ONYX_PHYSICS_SPEC ' + json.dumps(spec))");
        builder.AppendLine("for body in spec['bodies']:");
        builder.AppendLine("    unreal.log('ONYX_PHYSICS_BODY ' + body['bone'] + ' mass=' + str(body['mass']) + ' radius=' + str(body['radius']) + ' length=' + str(body['length']))");
        builder.AppendLine("for constraint in spec['constraints']:");
        builder.AppendLine("    unreal.log('ONYX_PHYSICS_CONSTRAINT ' + constraint['bone1'] + ' -> ' + constraint['bone2'])");
        builder.AppendLine("unreal.EditorAssetLibrary.save_asset(asset_path, only_if_is_dirty=False)");
        builder.AppendLine("print('ONYX_PHYSICS_OK ' + asset_path)");
        return builder.ToString();
    }

    public PhysicsAssetBuildResult Build(
        string jsonPath,
        string outputDirectory,
        string? editorPath = null,
        string? projectPath = null,
        TimeSpan? timeout = null,
        CancellationToken cancellationToken = default)
    {
        var spec = LoadSpec(jsonPath);
        if (string.IsNullOrWhiteSpace(outputDirectory))
        {
            throw new ArgumentException("Choose an output folder for the physics script.", nameof(outputDirectory));
        }

        var output = Path.GetFullPath(outputDirectory.Trim().Trim('"'));
        Directory.CreateDirectory(output);
        var scriptPath = Path.Combine(output, $"onyx_physics_{spec.Name}.py");
        File.WriteAllText(scriptPath, BuildPythonScript(spec), new UTF8Encoding(false));
        var assetPath = spec.PackagePath.TrimEnd('/') + "/" + spec.Name;
        var executed = false;
        if (!string.IsNullOrWhiteSpace(editorPath) && !string.IsNullOrWhiteSpace(projectPath))
        {
            var editor = Path.GetFullPath(editorPath.Trim().Trim('"'));
            var project = Path.GetFullPath(projectPath.Trim().Trim('"'));
            if (!File.Exists(editor))
            {
                throw new FileNotFoundException($"Unreal Editor not found: {editor}", editor);
            }

            if (!File.Exists(project))
            {
                throw new FileNotFoundException($"Unreal project not found: {project}", project);
            }

            var result = _runner.RunAsync(
                    editor,
                    [project, "-run=PythonScriptCommandlet", $"-script={scriptPath}", "-NullRHI", "-NoWindow", "-Silent"],
                    output,
                    timeout ?? TimeSpan.FromMinutes(10),
                    null,
                    cancellationToken)
                .GetAwaiter()
                .GetResult();
            if (!result.Succeeded)
            {
                var tail = string.Join(" | ", result.OutputLines.Where(line => !string.IsNullOrWhiteSpace(line)).TakeLast(6));
                throw new InvalidOperationException($"Unreal physics script failed (exit {result.ExitCode}). {tail}");
            }

            executed = true;
        }

        return new PhysicsAssetBuildResult(
            Path.GetFullPath(jsonPath),
            scriptPath,
            assetPath,
            executed,
            executed
                ? $"Physics asset script executed for {assetPath}: asset created and {spec.Bodies.Count} body / {spec.Constraints.Count} constraint specs logged for Unreal Editor review."
                : $"Physics asset script written for {assetPath} ({spec.Bodies.Count} bodies, {spec.Constraints.Count} constraints). Pass --editor and --project to run it in Unreal.");
    }
}
