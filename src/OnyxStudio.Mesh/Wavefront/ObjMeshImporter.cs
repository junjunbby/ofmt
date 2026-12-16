using System.Numerics;
using OnyxStudio.Core.Abstractions;
using OnyxStudio.Core.Exceptions;
using OnyxStudio.Core.Models;
using OnyxStudio.Core.Utilities;

namespace OnyxStudio.Mesh.Wavefront;

public sealed class ObjMeshImporter : IMeshImporter
{
    private readonly ObjParser _parser = new();

    public bool Supports(string path) => string.Equals(
        Path.GetExtension(path),
        ".obj",
        StringComparison.OrdinalIgnoreCase);

    public async Task<MeshInfo> ImportAsync(string path, CancellationToken cancellationToken)
    {
        var fullPath = Path.GetFullPath(path);
        if (!Supports(fullPath))
        {
            throw new MeshImportException("mesh.unsupported", $"Not an OBJ file: {fullPath}");
        }

        var scene = await _parser.ParseAsync(fullPath, cancellationToken);
        var warnings = new List<string>(scene.Warnings);
        var assetDirectory = Path.GetDirectoryName(fullPath)
            ?? throw new MeshImportException("mesh.obj_directory", "The OBJ file has no directory.");

        foreach (var library in scene.MaterialLibraries)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var libraryPath = ResolvePath(assetDirectory, library);
            var parsed = new MtlParser().Parse(libraryPath, warnings);
            foreach (var (name, material) in parsed)
            {
                scene.Materials[name] = material;
            }
        }

        var usedMaterialNames = scene.Triangles
            .Select(triangle => triangle.MaterialName)
            .Distinct(StringComparer.Ordinal)
            .ToArray();

        if (usedMaterialNames.Length == 0)
        {
            usedMaterialNames = ["default"];
        }

        var materials = new List<MaterialInfo>();
        foreach (var materialName in usedMaterialNames)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (!scene.Materials.TryGetValue(materialName, out var material))
            {
                material = new ObjMaterial(materialName);
                warnings.Add($"Material '{materialName}' has no MTL definition.");
            }

            materials.Add(new MaterialInfo(materialName, BuildBindings(material, assetDirectory, warnings)));
        }

        var referenced = scene.ReferencedPositionIndices.ToArray();
        var points = referenced.Select(index => scene.Positions[index]).ToArray();
        var bounds = BoundingBox.FromPoints(points);

        var sha256 = await FileHasher.ComputeSha256Async(fullPath, cancellationToken);
        var fileInfo = new FileInfo(fullPath);

        return new MeshInfo(
            fullPath,
            fileInfo.Name,
            MeshFormat.Obj,
            fileInfo.Length,
            sha256,
            scene.Positions.Count,
            scene.Triangles.Count,
            scene.TextureCoordinates.Count > 0 ? 1 : 0,
            scene.Normals.Count,
            materials.Count,
            bounds,
            materials,
            warnings.Distinct(StringComparer.Ordinal).ToArray());
    }

    private static IReadOnlyList<TextureBinding> BuildBindings(
        ObjMaterial material,
        string assetDirectory,
        ICollection<string> warnings)
    {
        var bindings = new List<TextureBinding>();
        foreach (var (slot, mapKey) in new[]
                 {
                     ("Diffuse", "diffuse"),
                     ("Normal", "normal"),
                     ("Specular", "specular"),
                     ("Opacity", "opacity"),
                 })
        {
            var configuredPath = material.GetMap(mapKey);
            if (string.IsNullOrWhiteSpace(configuredPath))
            {
                bindings.Add(new TextureBinding(slot, null, false));
                continue;
            }

            var resolvedPath = ResolvePath(assetDirectory, configuredPath);
            var exists = File.Exists(resolvedPath);
            if (!exists)
            {
                warnings.Add($"Texture for {material.Name}/{slot} not found: {resolvedPath}");
            }

            bindings.Add(new TextureBinding(slot, resolvedPath, exists));
        }

        return bindings;
    }

    private static string ResolvePath(string baseDirectory, string configuredPath)
    {
        var normalized = configuredPath.Replace('\\', '/');
        if (Path.IsPathRooted(normalized))
        {
            return Path.GetFullPath(normalized);
        }

        return Path.GetFullPath(Path.Combine(baseDirectory, normalized));
    }
}
