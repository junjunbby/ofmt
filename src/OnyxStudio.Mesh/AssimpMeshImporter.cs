using System.Numerics;
using Assimp;
using OnyxStudio.Core.Abstractions;
using OnyxStudio.Core.Exceptions;
using OnyxStudio.Core.Models;
using OnyxStudio.Core.Utilities;
using AssimpMaterial = Assimp.Material;
using AssimpMesh = Assimp.Mesh;
using BoundingBox = OnyxStudio.Core.Models.BoundingBox;

namespace OnyxStudio.Mesh;

public sealed class AssimpMeshImporter : IMeshImporter
{
    private static readonly HashSet<string> Extensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".fbx",
        ".glb",
        ".gltf",
    };

    public bool Supports(string path) => Extensions.Contains(Path.GetExtension(path));

    public async Task<MeshInfo> ImportAsync(string path, CancellationToken cancellationToken)
    {
        var fullPath = Path.GetFullPath(path);
        if (!Supports(fullPath))
        {
            throw new MeshImportException("mesh.unsupported", $"Not an Assimp-supported file: {fullPath}");
        }

        var fileInfo = new FileInfo(fullPath);
        if (!fileInfo.Exists)
        {
            throw new MeshImportException("mesh.file_missing", $"Mesh file not found: {fullPath}");
        }

        cancellationToken.ThrowIfCancellationRequested();
        var scene = await Task.Run(() => ImportScene(fullPath), cancellationToken);
        cancellationToken.ThrowIfCancellationRequested();

        var warnings = new List<string>();
        var format = MeshFormatExtensions.FromPath(fullPath);
        var metersPerUnit = UnitConversion.MetersPerUnit;
        if (format == MeshFormat.Fbx)
        {
            var unit = FbxUnitReader.Read(fullPath);
            metersPerUnit = unit.MetersPerUnit;
            if (unit.Warning is not null)
            {
                warnings.Add(unit.Warning);
            }
            else if (Math.Abs(metersPerUnit - UnitConversion.MetersPerUnit) > 0.000001)
            {
                warnings.Add(
                    $"FBX unit scale {unit.UnitScaleFactor:0.####} cm/unit was normalized to meters " +
                    $"(factor {metersPerUnit:0.######}).");
            }
        }

        var meshCount = scene.MeshCount;
        var vertexCount = scene.Meshes.Sum(mesh => mesh.VertexCount);
        var triangleCount = scene.Meshes.Sum(mesh => mesh.FaceCount);
        var uvChannels = scene.Meshes.Count == 0
            ? 0
            : scene.Meshes.Max(mesh => mesh.TextureCoordinateChannelCount);
        var normalCount = scene.Meshes.Sum(mesh => mesh.Normals.Count);

        var points = scene.Meshes
            .SelectMany(mesh => mesh.Vertices)
            .Select(vertex => new Vector3(vertex.X, vertex.Y, vertex.Z))
            .ToArray();
        var bounds = UnitConversion.Scale(BoundingBox.FromPoints(points), metersPerUnit);

        if (uvChannels == 0)
        {
            warnings.Add("The mesh has no UV coordinates.");
        }

        if (normalCount == 0)
        {
            warnings.Add("The mesh has no normals.");
        }

        if (scene.HasAnimations)
        {
            warnings.Add("Animation data was ignored in this prototype analysis.");
        }

        var materialDirectory = Path.GetDirectoryName(fullPath)!;
        var materials = BuildMaterials(scene, materialDirectory, warnings);

        if (scene.MaterialCount == 0)
        {
            materials.Add(new MaterialInfo("default", EmptyBindings()));
        }

        if (meshCount == 0 || triangleCount == 0)
        {
            throw new MeshImportException("mesh.assimp_empty", "Assimp found no triangles in the mesh.");
        }

        var sha256 = await FileHasher.ComputeSha256Async(fullPath, cancellationToken);

        return new MeshInfo(
            fullPath,
            fileInfo.Name,
            format,
            fileInfo.Length,
            sha256,
            vertexCount,
            triangleCount,
            uvChannels,
            normalCount,
            materials.Count,
            bounds,
            materials,
            warnings.Distinct(StringComparer.Ordinal).ToArray(),
            metersPerUnit);
    }

    private static Scene ImportScene(string path)
    {
        try
        {
            using var context = new AssimpContext();
            return context.ImportFile(
                path,
                PostProcessSteps.Triangulate | PostProcessSteps.PreTransformVertices);
        }
        catch (Exception exception) when (exception is AssimpException or InvalidOperationException)
        {
            throw new MeshImportException(
                "mesh.assimp_import",
                $"Assimp could not import {Path.GetFileName(path)}.",
                exception.Message,
                exception);
        }
    }

    private static List<MaterialInfo> BuildMaterials(
        Scene scene,
        string assetDirectory,
        ICollection<string> warnings)
    {
        var result = new List<MaterialInfo>();
        foreach (var material in scene.Materials)
        {
            var bindings = new List<TextureBinding>();
            AddBinding(bindings, material, TextureType.Diffuse, "Diffuse", assetDirectory, warnings);
            AddBinding(bindings, material, TextureType.Normals, "Normal", assetDirectory, warnings);
            AddBinding(bindings, material, TextureType.Specular, "Specular", assetDirectory, warnings);
            AddBinding(bindings, material, TextureType.Opacity, "Opacity", assetDirectory, warnings);
            result.Add(new MaterialInfo(material.Name, bindings));
        }

        return result;
    }

    private static void AddBinding(
        ICollection<TextureBinding> bindings,
        AssimpMaterial material,
        TextureType type,
        string slot,
        string assetDirectory,
        ICollection<string> warnings)
    {
        if (!material.GetMaterialTexture(type, 0, out var texture) ||
            string.IsNullOrWhiteSpace(texture.FilePath))
        {
            bindings.Add(new TextureBinding(slot, null, false));
            return;
        }

        if (texture.FilePath.StartsWith('*'))
        {
            warnings.Add($"Embedded texture for {material.Name}/{slot} is not exported by this prototype.");
            bindings.Add(new TextureBinding(slot, null, false));
            return;
        }

        var candidate = texture.FilePath.Replace('\\', '/');
        var fullPath = Path.IsPathRooted(candidate)
            ? Path.GetFullPath(candidate)
            : Path.GetFullPath(Path.Combine(assetDirectory, candidate));
        var exists = File.Exists(fullPath);
        if (!exists)
        {
            warnings.Add($"Texture for {material.Name}/{slot} not found: {fullPath}");
        }

        bindings.Add(new TextureBinding(slot, fullPath, exists));
    }

    private static IReadOnlyList<TextureBinding> EmptyBindings() =>
    [
        new("Diffuse", null, false),
        new("Normal", null, false),
        new("Specular", null, false),
        new("Opacity", null, false),
    ];
}
