using System.Numerics;
using System.Text;

namespace OnyxStudio.TestAssetGenerator;

public static class ModelFactory
{
    public static (int Vertices, int Triangles, int Materials, int Textures) CreateCube(string directory)
    {
        Directory.CreateDirectory(directory);
        TextureFactory.CreateChecker(
            Path.Combine(directory, "T_Cube_D.png"),
            128,
            [235, 137, 52, 255],
            [22, 31, 45, 255],
            4,
            alpha: false);
        TextureFactory.CreateNormal(Path.Combine(directory, "T_Cube_N.png"), 128);

        var obj = new ObjWriter();
        AddBox(obj, new Vector3(0, 0, 0), new Vector3(2, 2, 2), "M_Cube");
        obj.Write(Path.Combine(directory, "cube_textured.obj"), "cube_textured.mtl");

        WriteMtl(Path.Combine(directory, "cube_textured.mtl"),
        [
            new MaterialSpec("M_Cube", "T_Cube_D.png", "T_Cube_N.png", null, null),
        ]);

        return (obj.VertexCount, obj.TriangleCount, 1, 2);
    }

    public static (int Vertices, int Triangles, int Materials, int Textures) CreateMultiMaterial(string directory)
    {
        Directory.CreateDirectory(directory);
        TextureFactory.CreateChecker(
            Path.Combine(directory, "T_Red_D.png"),
            128,
            [206, 66, 71, 255],
            [75, 20, 26, 255],
            4,
            alpha: false);
        TextureFactory.CreateChecker(
            Path.Combine(directory, "T_Blue_D.png"),
            128,
            [58, 126, 224, 255],
            [18, 35, 72, 255],
            4,
            alpha: false);

        var obj = new ObjWriter();
        AddBox(obj, new Vector3(-1.25f, 0.5f, 0), new Vector3(1, 1, 1), "M_Red");
        AddBox(obj, new Vector3(1.25f, 0.5f, 0), new Vector3(1, 1, 1), "M_Blue");
        obj.Write(Path.Combine(directory, "multi_material.obj"), "multi_material.mtl");

        WriteMtl(Path.Combine(directory, "multi_material.mtl"),
        [
            new MaterialSpec("M_Red", "T_Red_D.png", null, null, null),
            new MaterialSpec("M_Blue", "T_Blue_D.png", null, null, null),
        ]);

        return (obj.VertexCount, obj.TriangleCount, 2, 2);
    }

    public static (int Vertices, int Triangles, int Materials, int Textures) CreateAlphaPanel(string directory)
    {
        Directory.CreateDirectory(directory);
        TextureFactory.CreateAlphaPanel(Path.Combine(directory, "T_Alpha_D.png"), 128);

        var obj = new ObjWriter();
        var a = obj.AddVertex(new Vector3(-1, 0, 0), new Vector2(0, 1), new Vector3(0, 0, 1));
        var b = obj.AddVertex(new Vector3(1, 0, 0), new Vector2(1, 1), new Vector3(0, 0, 1));
        var c = obj.AddVertex(new Vector3(1, 2, 0), new Vector2(1, 0), new Vector3(0, 0, 1));
        var d = obj.AddVertex(new Vector3(-1, 2, 0), new Vector2(0, 0), new Vector3(0, 0, 1));
        obj.AddQuad(a, b, c, d, "M_Alpha");
        obj.Write(Path.Combine(directory, "alpha_panel.obj"), "alpha_panel.mtl");

        WriteMtl(Path.Combine(directory, "alpha_panel.mtl"),
        [
            new MaterialSpec("M_Alpha", "T_Alpha_D.png", null, null, "T_Alpha_D.png"),
        ]);

        return (obj.VertexCount, obj.TriangleCount, 1, 1);
    }

    public static (int Vertices, int Triangles, int Materials, int Textures) CreateComplexSphere(string directory)
    {
        Directory.CreateDirectory(directory);
        TextureFactory.CreateChecker(
            Path.Combine(directory, "T_Rock_A.png"),
            128,
            [120, 122, 128, 255],
            [45, 49, 57, 255],
            6,
            alpha: false);
        TextureFactory.CreateChecker(
            Path.Combine(directory, "T_Rock_B.png"),
            128,
            [112, 88, 62, 255],
            [50, 34, 25, 255],
            6,
            alpha: false);
        TextureFactory.CreateChecker(
            Path.Combine(directory, "T_Rock_C.png"),
            128,
            [66, 102, 92, 255],
            [23, 45, 43, 255],
            6,
            alpha: false);

        const int rings = 24;
        const int segments = 64;
        const float radius = 1.5f;
        var center = new Vector3(0, 1.5f, 0);
        var obj = new ObjWriter();
        var ids = new int[rings + 1, segments + 1];

        for (var ring = 0; ring <= rings; ring++)
        {
            var theta = MathF.PI * ring / rings;
            var y = MathF.Cos(theta);
            var r = MathF.Sin(theta);
            for (var segment = 0; segment <= segments; segment++)
            {
                var phi = MathF.Tau * segment / segments;
                var normal = new Vector3(r * MathF.Cos(phi), y, r * MathF.Sin(phi));
                var position = center + normal * radius;
                ids[ring, segment] = obj.AddVertex(
                    position,
                    new Vector2((float)segment / segments, 1f - (float)ring / rings),
                    Vector3.Normalize(normal));
            }
        }

        for (var ring = 0; ring < rings; ring++)
        {
            var material = ring < rings / 3 ? "M_Rock_A" : ring < 2 * rings / 3 ? "M_Rock_B" : "M_Rock_C";
            for (var segment = 0; segment < segments; segment++)
            {
                var a = ids[ring, segment];
                var b = ids[ring + 1, segment];
                var c = ids[ring + 1, segment + 1];
                var d = ids[ring, segment + 1];

                // The two pole rings collapse to one point. Skip the
                // degenerate triangles there instead of writing duplicate faces.
                if (ring > 0)
                {
                    obj.AddTriangle(a, d, c, material);
                }

                if (ring < rings - 1)
                {
                    obj.AddTriangle(a, c, b, material);
                }
            }
        }

        obj.Write(Path.Combine(directory, "complex_sphere.obj"), "complex_sphere.mtl");
        WriteMtl(Path.Combine(directory, "complex_sphere.mtl"),
        [
            new MaterialSpec("M_Rock_A", "T_Rock_A.png", null, null, null),
            new MaterialSpec("M_Rock_B", "T_Rock_B.png", null, null, null),
            new MaterialSpec("M_Rock_C", "T_Rock_C.png", null, null, null),
        ]);

        return (obj.VertexCount, obj.TriangleCount, 3, 3);
    }

    public static void CreateBroken(string directory)
    {
        Directory.CreateDirectory(directory);
        var path = Path.Combine(directory, "broken.obj");
        File.WriteAllText(path, """
            # Malformed test asset: face index is out of range.
            v 0 0 0
            v 1 0 0
            v 0 1 0
            f 1 2 99
            """, new UTF8Encoding(false));
    }

    public static void CreateReadme(string directory)
    {
        var text = """
            # Onyx Studio Phase 2 test assets

            All files in this folder are original, deterministic geometry and
            texture data generated by `tools/OnyxStudio.TestAssetGenerator`.
            They contain no Fortnite or other third-party game content.

            The generator writes these models:

            - `cube_textured`: one static mesh, one material, diffuse and normal texture.
            - `multi_material`: two boxes, two materials, two diffuse textures.
            - `alpha_panel`: one quad, one material, transparent texture.
            - `complex_sphere`: dense UV sphere, three materials and three textures.

            `texture_formats` contains the same original checker image as PNG,
            TGA and JPG for texture service tests. `broken.obj` is an intentional
            invalid file for the error path.

            Regenerate with:

            ```powershell
            dotnet run --project tools/OnyxStudio.TestAssetGenerator -- assets/test
            ```
            """;
        File.WriteAllText(Path.Combine(directory, "README.md"), text, new UTF8Encoding(false));
    }

    private static void AddBox(ObjWriter obj, Vector3 center, Vector3 size, string material)
    {
        var h = size * 0.5f;
        AddFace(obj, center, h, material,
            new Vector3(1, -1, -1), new Vector3(1, 1, -1), new Vector3(1, 1, 1), new Vector3(1, -1, 1),
            new Vector3(1, 0, 0));
        AddFace(obj, center, h, material,
            new Vector3(-1, -1, 1), new Vector3(-1, 1, 1), new Vector3(-1, 1, -1), new Vector3(-1, -1, -1),
            new Vector3(-1, 0, 0));
        AddFace(obj, center, h, material,
            new Vector3(-1, 1, -1), new Vector3(-1, 1, 1), new Vector3(1, 1, 1), new Vector3(1, 1, -1),
            new Vector3(0, 1, 0));
        AddFace(obj, center, h, material,
            new Vector3(-1, -1, 1), new Vector3(-1, -1, -1), new Vector3(1, -1, -1), new Vector3(1, -1, 1),
            new Vector3(0, -1, 0));
        AddFace(obj, center, h, material,
            new Vector3(-1, -1, 1), new Vector3(1, -1, 1), new Vector3(1, 1, 1), new Vector3(-1, 1, 1),
            new Vector3(0, 0, 1));
        AddFace(obj, center, h, material,
            new Vector3(1, -1, -1), new Vector3(-1, -1, -1), new Vector3(-1, 1, -1), new Vector3(1, 1, -1),
            new Vector3(0, 0, -1));
    }

    private static void AddFace(
        ObjWriter obj,
        Vector3 center,
        Vector3 halfSize,
        string material,
        Vector3 a,
        Vector3 b,
        Vector3 c,
        Vector3 d,
        Vector3 normal)
    {
        var uvs = new[]
        {
            new Vector2(0, 1),
            new Vector2(1, 1),
            new Vector2(1, 0),
            new Vector2(0, 0),
        };
        var ia = obj.AddVertex(center + a * halfSize, uvs[0], normal);
        var ib = obj.AddVertex(center + b * halfSize, uvs[1], normal);
        var ic = obj.AddVertex(center + c * halfSize, uvs[2], normal);
        var id = obj.AddVertex(center + d * halfSize, uvs[3], normal);
        obj.AddQuad(ia, ib, ic, id, material);
    }

    private static void WriteMtl(string path, IReadOnlyList<MaterialSpec> materials)
    {
        var builder = new StringBuilder();
        builder.AppendLine("# Onyx Studio original test material library.");
        foreach (var material in materials)
        {
            builder.AppendLine($"newmtl {material.Name}");
            builder.AppendLine("Kd 0.8 0.8 0.8");
            builder.AppendLine($"map_Kd {material.Diffuse}");
            if (!string.IsNullOrWhiteSpace(material.Normal))
            {
                builder.AppendLine($"map_Bump {material.Normal}");
            }

            if (!string.IsNullOrWhiteSpace(material.Specular))
            {
                builder.AppendLine($"map_Ks {material.Specular}");
            }

            if (!string.IsNullOrWhiteSpace(material.Opacity))
            {
                builder.AppendLine($"map_d {material.Opacity}");
            }

            builder.AppendLine();
        }

        File.WriteAllText(path, builder.ToString(), new UTF8Encoding(false));
    }

    private sealed record MaterialSpec(string Name, string Diffuse, string? Normal, string? Specular, string? Opacity);
}
