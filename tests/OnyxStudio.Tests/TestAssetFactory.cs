using System.Buffers.Binary;
using System.Text;
using ImageMagick;

namespace OnyxStudio.Tests;

internal static class TestAssetFactory
{
    public static string CreateGltf(string directory)
    {
        Directory.CreateDirectory(directory);
        var binPath = Path.Combine(directory, "triangle.bin");
        File.WriteAllBytes(binPath, CreateTriangleBuffer());
        var json = """
            {
              "asset": { "version": "2.0", "generator": "Onyx Studio tests" },
              "scene": 0,
              "scenes": [ { "nodes": [ 0 ] } ],
              "nodes": [ { "mesh": 0 } ],
              "meshes": [ { "primitives": [ { "attributes": { "POSITION": 0 }, "indices": 1, "material": 0 } ] } ],
              "materials": [ { "name": "TestRed", "pbrMetallicRoughness": { "baseColorFactor": [ 0.8, 0.2, 0.2, 1.0 ] } } ],
              "buffers": [ { "uri": "triangle.bin", "byteLength": 42 } ],
              "bufferViews": [
                { "buffer": 0, "byteOffset": 0, "byteLength": 36, "target": 34962 },
                { "buffer": 0, "byteOffset": 36, "byteLength": 6, "target": 34963 }
              ],
              "accessors": [
                { "bufferView": 0, "componentType": 5126, "count": 3, "type": "VEC3", "min": [ 0, 0, 0 ], "max": [ 1, 1, 0 ] },
                { "bufferView": 1, "componentType": 5123, "count": 3, "type": "SCALAR" }
              ]
            }
            """;
        var path = Path.Combine(directory, "triangle.gltf");
        File.WriteAllText(path, json, new UTF8Encoding(false));
        return path;
    }

    public static string CreateGlb(string directory)
    {
        Directory.CreateDirectory(directory);
        var json = """
            {
              "asset": { "version": "2.0", "generator": "Onyx Studio tests" },
              "scene": 0,
              "scenes": [ { "nodes": [ 0 ] } ],
              "nodes": [ { "mesh": 0 } ],
              "meshes": [ { "primitives": [ { "attributes": { "POSITION": 0 }, "indices": 1, "material": 0 } ] } ],
              "materials": [ { "name": "TestGreen", "pbrMetallicRoughness": { "baseColorFactor": [ 0.2, 0.8, 0.3, 1.0 ] } } ],
              "buffers": [ { "byteLength": 42 } ],
              "bufferViews": [
                { "buffer": 0, "byteOffset": 0, "byteLength": 36, "target": 34962 },
                { "buffer": 0, "byteOffset": 36, "byteLength": 6, "target": 34963 }
              ],
              "accessors": [
                { "bufferView": 0, "componentType": 5126, "count": 3, "type": "VEC3", "min": [ 0, 0, 0 ], "max": [ 1, 1, 0 ] },
                { "bufferView": 1, "componentType": 5123, "count": 3, "type": "SCALAR" }
              ]
            }
            """;
        var jsonBytes = Encoding.UTF8.GetBytes(json);
        var binBytes = CreateTriangleBuffer();
        var jsonPadded = Pad(jsonBytes, 0x20);
        var binPadded = Pad(binBytes, 0x00);
        var total = 12 + 8 + jsonPadded.Length + 8 + binPadded.Length;

        using var stream = new MemoryStream(total);
        using var writer = new BinaryWriter(stream, Encoding.UTF8, leaveOpen: true);
        writer.Write(0x46546C67u);
        writer.Write(2u);
        writer.Write((uint)total);
        writer.Write((uint)jsonPadded.Length);
        writer.Write(0x4E4F534Au);
        writer.Write(jsonPadded);
        writer.Write((uint)binPadded.Length);
        writer.Write(0x004E4942u);
        writer.Write(binPadded);
        writer.Flush();

        var path = Path.Combine(directory, "triangle.glb");
        File.WriteAllBytes(path, stream.ToArray());
        return path;
    }

    public static string CreateObjWithMissingTexture(string directory)
    {
        Directory.CreateDirectory(directory);
        File.WriteAllText(
            Path.Combine(directory, "missing.mtl"),
            """
            newmtl Missing
            Kd 1 1 1
            map_Kd does_not_exist.png
            """,
            new UTF8Encoding(false));
        var path = Path.Combine(directory, "missing_texture.obj");
        File.WriteAllText(
            path,
            """
            mtllib missing.mtl
            o panel
            v 0 0 0
            v 1 0 0
            v 1 1 0
            v 0 1 0
            vt 0 0
            vt 1 0
            vt 1 1
            vt 0 1
            vn 0 0 1
            usemtl Missing
            f 1/1/1 2/2/1 3/3/1
            f 1/1/1 3/3/1 4/4/1
            """,
            new UTF8Encoding(false));
        return path;
    }

    public static string CreateBrokenObj(string directory)
    {
        Directory.CreateDirectory(directory);
        var path = Path.Combine(directory, "broken.obj");
        File.WriteAllText(path, "v 0 0 0\nf 1 2 3\n", new UTF8Encoding(false));
        return path;
    }

    public static string CreateObj(string directory, string name, float offset)
    {
        Directory.CreateDirectory(directory);
        var path = Path.Combine(directory, name);
        File.WriteAllText(
            path,
            $"""
            o {Path.GetFileNameWithoutExtension(name)}
            v {offset} 0 0
            v {offset + 1} 0 0
            v {offset + 1} 1 0
            v {offset} 1 0
            f 1 2 3
            f 1 3 4
            """,
            new UTF8Encoding(false));
        return path;
    }

    public static string CreateTexture(string directory, string name, MagickFormat format, MagickColor color)
    {
        Directory.CreateDirectory(directory);
        var path = Path.Combine(directory, name);
        using var image = new MagickImage(color, 16, 16);
        image.Format = format;
        image.Write(path);
        return path;
    }

    private static byte[] CreateTriangleBuffer()
    {
        var buffer = new byte[42];
        WriteFloat(buffer, 0, 0);
        WriteFloat(buffer, 4, 0);
        WriteFloat(buffer, 8, 0);
        WriteFloat(buffer, 12, 1);
        WriteFloat(buffer, 16, 0);
        WriteFloat(buffer, 20, 0);
        WriteFloat(buffer, 24, 1);
        WriteFloat(buffer, 28, 1);
        WriteFloat(buffer, 32, 0);
        BinaryPrimitives.WriteUInt16LittleEndian(buffer.AsSpan(36), 0);
        BinaryPrimitives.WriteUInt16LittleEndian(buffer.AsSpan(38), 1);
        BinaryPrimitives.WriteUInt16LittleEndian(buffer.AsSpan(40), 2);
        return buffer;
    }

    private static void WriteFloat(byte[] buffer, int offset, float value) =>
        BinaryPrimitives.WriteSingleLittleEndian(buffer.AsSpan(offset), value);

    private static byte[] Pad(byte[] data, byte fill)
    {
        var length = (data.Length + 3) & ~3;
        var result = new byte[length];
        Array.Fill(result, fill);
        Array.Copy(data, result, data.Length);
        return result;
    }
}
