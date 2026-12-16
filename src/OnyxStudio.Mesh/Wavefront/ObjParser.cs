using System.Globalization;
using System.Numerics;
using System.Text;
using OnyxStudio.Core.Exceptions;

namespace OnyxStudio.Mesh.Wavefront;

public sealed class ObjParser
{
    public async Task<ObjScene> ParseAsync(string path, CancellationToken cancellationToken)
    {
        if (!File.Exists(path))
        {
            throw new MeshImportException("mesh.file_missing", $"Mesh file not found: {path}");
        }

        var scene = new ObjScene();
        var currentMaterial = "default";
        var lineNumber = 0;

        await using var stream = new FileStream(
            path,
            FileMode.Open,
            FileAccess.Read,
            FileShare.Read,
            bufferSize: 64 * 1024,
            useAsync: true);
        using var reader = new StreamReader(stream, Encoding.UTF8, detectEncodingFromByteOrderMarks: true);

        while (await reader.ReadLineAsync(cancellationToken) is { } rawLine)
        {
            cancellationToken.ThrowIfCancellationRequested();
            lineNumber++;

            var line = StripComment(rawLine).Trim();
            if (line.Length == 0)
            {
                continue;
            }

            var space = line.IndexOfAny([' ', '\t']);
            var keyword = space < 0 ? line : line[..space];
            var rest = space < 0 ? string.Empty : line[(space + 1)..].Trim();

            try
            {
                switch (keyword)
                {
                    case "v":
                        scene.Positions.Add(ParseVector3(rest));
                        break;
                    case "vt":
                        scene.TextureCoordinates.Add(ParseVector2(rest));
                        break;
                    case "vn":
                        scene.Normals.Add(ParseVector3(rest));
                        break;
                    case "f":
                        ParseFace(rest, scene, currentMaterial, lineNumber);
                        break;
                    case "usemtl":
                        currentMaterial = string.IsNullOrWhiteSpace(rest) ? "default" : rest;
                        if (!scene.Materials.ContainsKey(currentMaterial))
                        {
                            scene.Materials[currentMaterial] = new ObjMaterial(currentMaterial);
                        }

                        break;
                    case "mtllib":
                        foreach (var library in rest.Split([' ', '\t'], StringSplitOptions.RemoveEmptyEntries))
                        {
                            scene.MaterialLibraries.Add(library);
                        }

                        break;
                    case "o":
                    case "g":
                        if (!string.IsNullOrWhiteSpace(rest))
                        {
                            scene.ObjectNames.Add(rest);
                        }

                        break;
                }
            }
            catch (MeshImportException)
            {
                throw;
            }
            catch (Exception exception) when (exception is FormatException or OverflowException or IndexOutOfRangeException)
            {
                throw new MeshImportException(
                    "mesh.obj_parse",
                    $"Invalid OBJ data at line {lineNumber}.",
                    rawLine,
                    exception);
            }
        }

        if (scene.Positions.Count == 0)
        {
            throw new MeshImportException("mesh.obj_empty", "The OBJ file has no positions.");
        }

        if (scene.Triangles.Count == 0)
        {
            throw new MeshImportException("mesh.obj_no_faces", "The OBJ file has no faces.");
        }

        return scene;
    }

    private static void ParseFace(
        string value,
        ObjScene scene,
        string materialName,
        int lineNumber)
    {
        var tokens = value.Split([' ', '\t'], StringSplitOptions.RemoveEmptyEntries);
        if (tokens.Length < 3)
        {
            throw new MeshImportException(
                "mesh.obj_face",
                $"A face needs at least three vertices (line {lineNumber}).");
        }

        var vertices = tokens.Select(token => ParseVertexRef(token, scene, lineNumber)).ToArray();
        for (var index = 1; index < vertices.Length - 1; index++)
        {
            var a = vertices[0];
            var b = vertices[index];
            var c = vertices[index + 1];

            if (a.Position == b.Position || b.Position == c.Position || a.Position == c.Position)
            {
                scene.Warnings.Add($"Degenerate face skipped at OBJ line {lineNumber}.");
                continue;
            }

            scene.Triangles.Add(new ObjTriangle(
                a.Position,
                b.Position,
                c.Position,
                a.Texture,
                b.Texture,
                c.Texture,
                a.Normal,
                b.Normal,
                c.Normal,
                materialName));
        }
    }

    private static ObjVertexRef ParseVertexRef(string token, ObjScene scene, int lineNumber)
    {
        var parts = token.Split('/');
        if (parts.Length is < 1 or > 3 || parts[0].Length == 0)
        {
            throw new MeshImportException(
                "mesh.obj_face_ref",
                $"Invalid face reference '{token}' at line {lineNumber}.");
        }

        var position = ResolveIndex(parts[0], scene.Positions.Count, lineNumber, "position");
        int? texture = parts.Length > 1 && parts[1].Length > 0
            ? ResolveIndex(parts[1], scene.TextureCoordinates.Count, lineNumber, "UV")
            : null;
        int? normal = parts.Length > 2 && parts[2].Length > 0
            ? ResolveIndex(parts[2], scene.Normals.Count, lineNumber, "normal")
            : null;

        return new ObjVertexRef(position, texture, normal);
    }

    private static int ResolveIndex(string token, int count, int lineNumber, string kind)
    {
        if (!int.TryParse(token, NumberStyles.Integer, CultureInfo.InvariantCulture, out var parsed))
        {
            throw new MeshImportException(
                "mesh.obj_index",
                $"Invalid {kind} index '{token}' at line {lineNumber}.");
        }

        var resolved = parsed > 0 ? parsed - 1 : count + parsed;
        if (parsed == 0 || resolved < 0 || resolved >= count)
        {
            throw new MeshImportException(
                "mesh.obj_index_range",
                $"{kind} index '{token}' is out of range at line {lineNumber} (count {count}).");
        }

        return resolved;
    }

    private static Vector3 ParseVector3(string value)
    {
        var parts = value.Split([' ', '\t'], StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length < 3)
        {
            throw new FormatException("Expected three coordinates.");
        }

        return new Vector3(
            float.Parse(parts[0], CultureInfo.InvariantCulture),
            float.Parse(parts[1], CultureInfo.InvariantCulture),
            float.Parse(parts[2], CultureInfo.InvariantCulture));
    }

    private static Vector2 ParseVector2(string value)
    {
        var parts = value.Split([' ', '\t'], StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length < 1)
        {
            throw new FormatException("Expected at least one UV coordinate.");
        }

        var u = float.Parse(parts[0], CultureInfo.InvariantCulture);
        var v = parts.Length > 1 ? float.Parse(parts[1], CultureInfo.InvariantCulture) : 0f;
        return new Vector2(u, v);
    }

    private static string StripComment(string line)
    {
        var comment = line.IndexOf('#');
        return comment >= 0 ? line[..comment] : line;
    }

    private readonly record struct ObjVertexRef(int Position, int? Texture, int? Normal);
}
