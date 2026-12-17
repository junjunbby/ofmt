using System.Text;
using OnyxStudio.Weapons.Models;
using OnyxStudio.Weapons.Services;

namespace OnyxStudio.Runtime.Cooking;

/// <summary>
/// Blender CLI conversion for PSK meshes and PSA animations to FBX (including armature/skinning
/// and baked animation). Blender itself is not bundled; Onyx auto-detects it or shows the setup hint.
/// </summary>
public sealed class BlenderCliService
{
    public const string BlenderSetupUrl = "https://www.blender.org/download/";
    public const string BlenderSetupHint =
        "Blender is not bundled with Onyx Studio. Install Blender, add blender.exe to PATH, or set ONYXSTUDIO_BLENDER / the Blender path in Settings → PATHS & TOOLS. " +
        "For PSK/PSA import install the free Blender PSK/PSA add-on (io_scene_psk_psa).";

    public const string BlenderScript = """
import os
import sys
import bpy

argv = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
if len(argv) < 2:
    raise RuntimeError("Expected: -- <source.psk> <output.fbx> [animation.psa]")

source, output = argv[0], argv[1]
animation = argv[2] if len(argv) > 2 and argv[2] else None
os.makedirs(os.path.dirname(os.path.abspath(output)), exist_ok=True)
bpy.ops.wm.read_factory_settings(use_empty=True)

def call_operator(candidates, path):
    last_error = None
    for module_path, operator_name in candidates:
        try:
            module = bpy.ops
            for part in module_path.split("."):
                module = getattr(module, part)
            operator = getattr(module, operator_name)
            operator(filepath=path)
            return True
        except Exception as error:
            last_error = error
    return last_error

extension = os.path.splitext(source)[1].lower()
if extension == ".psk":
    result = call_operator([("import_scene", "psk"), ("psk", "import_file")], source)
    if result is not True:
        raise RuntimeError("Blender PSK add-on is not installed (bpy.ops.import_scene.psk / bpy.ops.psk.import_file missing): " + str(result))
else:
    raise RuntimeError("Unsupported mesh source for Blender conversion: " + source)

if animation:
    result = call_operator([("import_scene", "psa"), ("psa", "import_file")], animation)
    if result is not True:
        raise RuntimeError("Blender PSA add-on is not installed (bpy.ops.import_scene.psa / bpy.ops.psa.import_file missing): " + str(result))

for obj in list(bpy.context.scene.objects):
    obj.select_set(True)
    if obj.type == "ARMATURE":
        bpy.context.view_layer.objects.active = obj

if hasattr(bpy.ops, "better_export") and hasattr(bpy.ops.better_export, "fbx"):
    bpy.ops.better_export.fbx(filepath=output, my_scale=0.01, use_optimize_for_game_engine=False, use_edge_crease=False)
else:
    bpy.ops.export_scene.fbx(
        filepath=output,
        global_scale=0.01,
        object_types={"ARMATURE", "MESH"},
        add_leaf_bones=False,
        bake_anim=bool(animation),
        bake_anim_use_all_actions=True,
        bake_anim_use_nla_strips=False,
        path_mode="COPY",
        embed_textures=False,
    )
print("ONYX_BLENDER_OK " + output)
""";

    private readonly IUnrealCookProcessRunner _runner;

    public BlenderCliService(IUnrealCookProcessRunner? runner = null)
    {
        _runner = runner ?? new UnrealCookProcessRunner();
    }

    public async Task<BlenderConversionResult> ConvertToFbxAsync(
        string sourcePath,
        string outputPath,
        string? animationPath = null,
        string? blenderPath = null,
        TimeSpan? timeout = null,
        IProgress<string>? progress = null,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(sourcePath))
        {
            throw new ArgumentException("Choose a .psk mesh file.", nameof(sourcePath));
        }

        var source = Path.GetFullPath(sourcePath.Trim().Trim('"'));
        if (!File.Exists(source))
        {
            throw new FileNotFoundException($"PSK mesh not found: {source}", source);
        }

        if (!Path.GetExtension(source).Equals(".psk", StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException($"Blender PSK/PSA conversion expects a .psk mesh, got '{Path.GetExtension(source)}'.");
        }

        string? animation = null;
        if (!string.IsNullOrWhiteSpace(animationPath))
        {
            animation = Path.GetFullPath(animationPath.Trim().Trim('"'));
            if (!File.Exists(animation))
            {
                throw new FileNotFoundException($"PSA animation not found: {animation}", animation);
            }

            if (!Path.GetExtension(animation).Equals(".psa", StringComparison.OrdinalIgnoreCase))
            {
                throw new InvalidOperationException($"Animation must be a .psa file, got '{Path.GetExtension(animation)}'.");
            }
        }

        var output = Path.GetFullPath(outputPath.Trim().Trim('"'));
        if (!output.EndsWith(".fbx", StringComparison.OrdinalIgnoreCase))
        {
            output += ".fbx";
        }

        var blender = ResolveBlender(blenderPath);
        Directory.CreateDirectory(Path.GetDirectoryName(output)!);
        var scriptDirectory = Path.Combine(Path.GetTempPath(), "OnyxStudio", "Blender", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(scriptDirectory);
        var scriptPath = Path.Combine(scriptDirectory, "onyx_blender_convert.py");
        await File.WriteAllTextAsync(scriptPath, BlenderScript, new UTF8Encoding(false), cancellationToken);
        try
        {
            var arguments = new List<string> { "--background", "--python", scriptPath, "--", source, output };
            if (animation is not null)
            {
                arguments.Add(animation);
            }

            var result = await _runner.RunAsync(
                blender,
                arguments,
                scriptDirectory,
                timeout ?? TimeSpan.FromMinutes(15),
                progress,
                cancellationToken);
            if (!result.Succeeded || !File.Exists(output) || new FileInfo(output).Length == 0)
            {
                var tail = string.Join(" | ", result.OutputLines.Where(line => !string.IsNullOrWhiteSpace(line)).TakeLast(6));
                throw new InvalidOperationException(
                    $"Blender PSK/PSA conversion failed for {Path.GetFileName(source)} (exit {result.ExitCode}). " +
                    $"Install the Blender PSK/PSA add-on or convert manually. {BlenderSetupHint} {tail}");
            }

            var animationNote = animation is null ? string.Empty : $" + {Path.GetFileName(animation)}";
            return new BlenderConversionResult(source, animation, output,
                $"Blender converted {Path.GetFileName(source)}{animationNote} to FBX: {Path.GetFileName(output)} ({new FileInfo(output).Length} bytes).");
        }
        finally
        {
            try
            {
                if (Directory.Exists(scriptDirectory))
                {
                    Directory.Delete(scriptDirectory, recursive: true);
                }
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                // Temp cleanup is best effort.
            }
        }
    }

    public static string ResolveBlender(string? configuredPath)
    {
        var tool = ToolAutoLocator.FindBlender(configuredPath);
        if (tool is null)
        {
            throw new InvalidOperationException($"Blender was not found. {BlenderSetupHint} Setup: {BlenderSetupUrl}");
        }

        return tool.ExecutablePath;
    }
}
