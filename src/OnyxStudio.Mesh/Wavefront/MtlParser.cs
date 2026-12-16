using System.Globalization;
using System.Numerics;

namespace OnyxStudio.Mesh.Wavefront;

public sealed class MtlParser
{
    public IReadOnlyDictionary<string, ObjMaterial> Parse(string path, ICollection<string> warnings)
    {
        var materials = new Dictionary<string, ObjMaterial>(StringComparer.Ordinal);
        if (!File.Exists(path))
        {
            warnings.Add($"Material library not found: {path}");
            return materials;
        }

        ObjMaterial? current = null;
        var lineNumber = 0;

        foreach (var rawLine in File.ReadLines(path))
        {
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
                    case "newmtl":
                        current = new ObjMaterial(rest);
                        materials[current.Name] = current;
                        break;
                    case "Kd":
                        if (current is not null)
                        {
                            current.DiffuseColor = ParseColor(rest);
                        }

                        break;
                    case "map_Kd":
                        current?.SetMap("diffuse", ParseMapPath(rest));
                        break;
                    case "map_Bump":
                    case "bump":
                        current?.SetMap("normal", ParseMapPath(rest));
                        break;
                    case "map_Ks":
                        current?.SetMap("specular", ParseMapPath(rest));
                        break;
                    case "map_d":
                        current?.SetMap("opacity", ParseMapPath(rest));
                        break;
                }
            }
            catch (FormatException)
            {
                warnings.Add($"Invalid MTL value at line {lineNumber} in {Path.GetFileName(path)}.");
            }
        }

        return materials;
    }

    private static Vector3 ParseColor(string value)
    {
        var parts = value.Split([' ', '\t'], StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length < 3)
        {
            throw new FormatException("Expected three color values.");
        }

        return new Vector3(
            float.Parse(parts[0], CultureInfo.InvariantCulture),
            float.Parse(parts[1], CultureInfo.InvariantCulture),
            float.Parse(parts[2], CultureInfo.InvariantCulture));
    }

    private static string ParseMapPath(string value)
    {
        var trimmed = value.Trim().Trim('"');
        if (trimmed.Length == 0)
        {
            return string.Empty;
        }

        // MTL texture options can precede the path. The last token is the
        // path for the files emitted by the Phase 2 asset generator.
        var tokens = trimmed.Split([' ', '\t'], StringSplitOptions.RemoveEmptyEntries);
        return tokens[^1].Trim('"').Replace('\\', '/');
    }

    private static string StripComment(string line)
    {
        var comment = line.IndexOf('#');
        return comment >= 0 ? line[..comment] : line;
    }
}
