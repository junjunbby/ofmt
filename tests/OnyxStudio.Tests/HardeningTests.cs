using System.Reflection;
using OnyxStudio.WeaponFixtureGenerator;
using OnyxStudio.Weapons.Services;
using UAssetAPI;
using UAssetAPI.UnrealTypes;

namespace OnyxStudio.Tests;

public sealed class HardeningTests
{
    private sealed class TempWorkspace : IDisposable
    {
        public TempWorkspace()
        {
            Root = TestPaths.NewOutput("hardening");
            Directory.CreateDirectory(Root);
        }

        public string Root { get; }

        public void Dispose()
        {
            try
            {
                if (Directory.Exists(Root))
                {
                    Directory.Delete(Root, recursive: true);
                }
            }
            catch (IOException)
            {
            }
            catch (UnauthorizedAccessException)
            {
            }
        }
    }

    private static string CreateSingleAsset(string root)
    {
        var fixture = ItemFixtureSet.Generate(Path.Combine(root, "single"), splitExports: false);
        return fixture.RiflePath;
    }

    private static string CreateSplitAsset(string root)
    {
        var fixture = ItemFixtureSet.Generate(Path.Combine(root, "split"), splitExports: true);
        return fixture.RiflePath;
    }

    private sealed record HeaderInfo(int NameCount, int NameOffset, int ImportCount, int ExportCount);

    private static HeaderInfo ReadHeaderInfo(string path)
    {
        var asset = new UAsset(path, EngineVersion.VER_UE4_26);
        static object ReadField(UAsset value, string name)
        {
            var field = typeof(UAsset).GetField(name, BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public)
                        ?? throw new InvalidOperationException($"UAssetAPI field '{name}' was not found.");
            return field.GetValue(value)!;
        }

        return new HeaderInfo(
            (int)ReadField(asset, "NameCount"),
            (int)ReadField(asset, "NameOffset"),
            asset.Imports?.Count ?? 0,
            asset.Exports?.Count ?? 0);
    }

    private static string WriteMutated(string root, string name, byte[] bytes)
    {
        var path = Path.Combine(root, name);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllBytes(path, bytes);
        return path;
    }

    private static void AssertActionableReadError(Exception exception)
    {
        Assert.True(exception.Message.Length > 20, $"Error message is too short: '{exception.Message}'");
        Assert.True(
            exception.Message.Contains("Could not read", StringComparison.OrdinalIgnoreCase) ||
            exception.Message.Contains("empty", StringComparison.OrdinalIgnoreCase) ||
            exception.Message.Contains("very small", StringComparison.OrdinalIgnoreCase),
            $"Message does not say what happened: {exception.Message}");
        Assert.True(
            exception.Message.Contains("Export", StringComparison.OrdinalIgnoreCase) ||
            exception.Message.Contains("Check the engine version", StringComparison.OrdinalIgnoreCase) ||
            exception.Message.Contains("copy the original", StringComparison.OrdinalIgnoreCase) ||
            exception.Message.Contains("FModel", StringComparison.OrdinalIgnoreCase),
            $"Message does not say what to do: {exception.Message}");
    }

    // ------------------------------------------------------------------ guard direct tests

    [Fact]
    public void Guard_EnsureSupportedPath_RejectsUmapAndForeignExtensions()
    {
        UAssetOpenGuard.EnsureSupportedPath("/tmp/Example.uasset");
        UAssetOpenGuard.EnsureSupportedPath("/tmp/Example.uexp");

        var map = Assert.Throws<InvalidOperationException>(() => UAssetOpenGuard.EnsureSupportedPath("/tmp/Level.umap"));
        Assert.Contains(".umap", map.Message);
        Assert.Contains("does not parse or modify maps", map.Message);
        Assert.Contains("UAssetGUI", map.Message);

        var foreign = Assert.Throws<InvalidOperationException>(() => UAssetOpenGuard.EnsureSupportedPath("/tmp/Notes.txt"));
        Assert.Contains(".uasset or .uexp", foreign.Message);
    }

    [Fact]
    public void Guard_ValidateAssetFile_RejectsMissingEmptyShortAndBadSignature()
    {
        using var workspace = new TempWorkspace();
        var missing = Path.Combine(workspace.Root, "missing.uasset");
        var notFound = Assert.Throws<FileNotFoundException>(() => UAssetOpenGuard.ValidateAssetFile(missing));
        Assert.Contains("not found", notFound.Message);

        var empty = WriteMutated(workspace.Root, "empty.uasset", []);
        var emptyError = Assert.Throws<InvalidDataException>(() => UAssetOpenGuard.ValidateAssetFile(empty));
        Assert.Contains("empty", emptyError.Message);
        Assert.Contains("0 bytes", emptyError.Message);
        Assert.Contains("Export the asset again", emptyError.Message);
        AssertActionableReadError(emptyError);

        var shortFile = WriteMutated(workspace.Root, "short.uasset", [1, 2, 3, 4, 5, 6, 7]);
        var shortError = Assert.Throws<InvalidDataException>(() => UAssetOpenGuard.ValidateAssetFile(shortFile));
        Assert.Contains("very small", shortError.Message);
        AssertActionableReadError(shortError);

        var badSignature = WriteMutated(workspace.Root, "bad-signature.uasset", Enumerable.Repeat((byte)0x42, 64).ToArray());
        var signatureError = Assert.Throws<InvalidDataException>(() => UAssetOpenGuard.ValidateAssetFile(badSignature));
        Assert.Contains("signature", signatureError.Message);
        AssertActionableReadError(signatureError);

        var valid = CreateSingleAsset(workspace.Root);
        UAssetOpenGuard.ValidateAssetFile(valid);
        UAssetOpenGuard.ValidatePreflight(valid);

        var emptyUexp = WriteMutated(workspace.Root, "empty.uexp", []);
        var uexpError = Assert.Throws<InvalidDataException>(() => UAssetOpenGuard.ValidateAssetFile(emptyUexp, isUexp: true));
        Assert.Contains("empty", uexpError.Message);
        Assert.Contains("split asset", uexpError.Message);
        Assert.Contains("export both .uasset and .uexp again", uexpError.Message);
    }

    [Fact]
    public void Guard_ValidateHeaderCounts_RejectsNegativeHugeCountsAndBadOffsets()
    {
        using var workspace = new TempWorkspace();
        var valid = CreateSingleAsset(workspace.Root);
        var info = ReadHeaderInfo(valid);
        var bytes = new FileInfo(valid).Length;

        UAssetOpenGuard.ValidateHeaderCounts("ok.uasset", bytes, info.NameCount, info.NameOffset, info.ImportCount, 400, info.ExportCount, 600);
        UAssetOpenGuard.ValidateHeaderCounts("empty-tables.uasset", bytes, 0, 0, 0, 0, 0, 0);

        var negative = Assert.Throws<InvalidDataException>(() =>
            UAssetOpenGuard.ValidateHeaderCounts("bad.uasset", bytes, -1, 0, 0, 0, 0, 0));
        Assert.Contains("negative name count", negative.Message);
        AssertActionableReadError(negative);

        var hugeNames = Assert.Throws<InvalidDataException>(() =>
            UAssetOpenGuard.ValidateHeaderCounts("bad.uasset", bytes, 2_000_000, info.NameOffset, 0, 0, 0, 0));
        Assert.Contains("unrealistic name count", hugeNames.Message);
        Assert.Contains("corrupted or truncated", hugeNames.Message);
        AssertActionableReadError(hugeNames);

        var hugeImports = Assert.Throws<InvalidDataException>(() =>
            UAssetOpenGuard.ValidateHeaderCounts("bad.uasset", bytes, info.NameCount, info.NameOffset, int.MaxValue, 100, 0, 0));
        Assert.Contains("unrealistic import count", hugeImports.Message);
        AssertActionableReadError(hugeImports);

        var hugeExports = Assert.Throws<InvalidDataException>(() =>
            UAssetOpenGuard.ValidateHeaderCounts("bad.uasset", bytes, info.NameCount, info.NameOffset, 0, 0, 1_000_000, 100));
        Assert.Contains("unrealistic export count", hugeExports.Message);
        AssertActionableReadError(hugeExports);

        var badOffset = Assert.Throws<InvalidDataException>(() =>
            UAssetOpenGuard.ValidateHeaderCounts("bad.uasset", bytes, info.NameCount, (int)bytes + 50, 0, 0, 0, 0));
        Assert.Contains("name table offset", badOffset.Message);
        Assert.Contains("outside", badOffset.Message);
        AssertActionableReadError(badOffset);

        var negativeOffset = Assert.Throws<InvalidDataException>(() =>
            UAssetOpenGuard.ValidateHeaderCounts("bad.uasset", bytes, 1, -5, 0, 0, 0, 0));
        Assert.Contains("name table offset", negativeOffset.Message);
        AssertActionableReadError(negativeOffset);
    }

    [Fact]
    public void Guard_ValidateNamesAndDepth_RejectEmptyLongInvalidUtf8AndDeepTrees()
    {
        UAssetOpenGuard.ValidateName("FortItemRow");
        UAssetOpenGuard.ValidateNames(["None", "FortItemRow", new string('A', 1024)], "valid.uasset");
        UAssetOpenGuard.ValidateDepth(0);
        UAssetOpenGuard.ValidateDepth(UAssetOpenGuard.MaxTreeDepth);

        var empty = Assert.Throws<InvalidDataException>(() => UAssetOpenGuard.ValidateName("   ", "name map entry #1"));
        Assert.Contains("name map entry #1 is empty", empty.Message);
        Assert.Contains("Export the asset again", empty.Message);

        var longName = Assert.Throws<InvalidDataException>(() => UAssetOpenGuard.ValidateName(new string('A', 1025), "name map entry #2"));
        Assert.Contains("1025 characters", longName.Message);
        Assert.Contains("1024", longName.Message);
        AssertActionableReadError(longName);

        var invalidUtf8 = Assert.Throws<InvalidDataException>(() => UAssetOpenGuard.ValidateNames(["Good", "Bad\uFFFDName"], "utf8.uasset"));
        Assert.Contains("utf8.uasset", invalidUtf8.Message);
        Assert.Contains("invalid UTF-8", invalidUtf8.Message);
        Assert.Contains("name map entry #1", invalidUtf8.Message);
        AssertActionableReadError(invalidUtf8);

        var control = Assert.Throws<InvalidDataException>(() => UAssetOpenGuard.ValidateName("Bad\0Name", "name map entry #3"));
        Assert.Contains("invalid UTF-8 or control characters", control.Message);

        var deep = Assert.Throws<InvalidDataException>(() => UAssetOpenGuard.ValidateDepth(UAssetOpenGuard.MaxTreeDepth + 1));
        Assert.Contains("deeper than 128", deep.Message);
        Assert.Contains("UAssetGUI", deep.Message);
        AssertActionableReadError(deep);

        var negativeDepth = Assert.Throws<InvalidDataException>(() => UAssetOpenGuard.ValidateDepth(-1));
        Assert.Contains("negative", negativeDepth.Message);

        UAssetOpenGuard.ValidateDepthFromPath("Rows[0]/Fields[0]/Fields[1]");
        var deepPath = string.Join("/", Enumerable.Repeat("Fields[0]", UAssetOpenGuard.MaxTreeDepth + 2));
        var deepPathError = Assert.Throws<InvalidDataException>(() => UAssetOpenGuard.ValidateDepthFromPath(deepPath));
        Assert.Contains("deeper than 128", deepPathError.Message);

        UAssetOpenGuard.ValidateHeaderCounts("post.uasset", 2048, 30, 4, 1);
        var postHuge = Assert.Throws<InvalidDataException>(() => UAssetOpenGuard.ValidateHeaderCounts("post.uasset", 2048, 500_000, 4, 1));
        Assert.Contains("unrealistic name count", postHuge.Message);
    }

    [Fact]
    public void Guard_EnsureChildUnderRoot_BlocksTraversalAndAbsolutePaths()
    {
        using var workspace = new TempWorkspace();
        var root = Path.Combine(workspace.Root, "output");
        Directory.CreateDirectory(root);

        var normal = UAssetOpenGuard.EnsureChildUnderRoot(root, Path.Combine("sub", "nested", "file.uasset"));
        Assert.Equal(Path.Combine(Path.GetFullPath(root), "sub", "nested", "file.uasset"), normal);

        var badPaths = new[]
        {
            "../evil.uasset",
            "..\\evil.uasset",
            Path.Combine("sub", "..", "..", "evil.uasset"),
            "/tmp/evil.uasset",
            "C:\\evil.uasset",
            "C:evil.uasset",
            ".",
            "..",
        };
        foreach (var bad in badPaths)
        {
            var error = Assert.Throws<InvalidOperationException>(() => UAssetOpenGuard.EnsureChildUnderRoot(root, bad));
            Assert.True(
                error.Message.Contains("escapes", StringComparison.OrdinalIgnoreCase) ||
                error.Message.Contains("absolute", StringComparison.OrdinalIgnoreCase) ||
                error.Message.Contains("relative", StringComparison.OrdinalIgnoreCase),
                $"Unexpected message for '{bad}': {error.Message}");
            Assert.True(
                error.Message.Contains("Nothing was written", StringComparison.OrdinalIgnoreCase) ||
                error.Message.Contains("nothing was written", StringComparison.OrdinalIgnoreCase) ||
                error.Message.Contains("target folder", StringComparison.OrdinalIgnoreCase),
                $"Message does not say what to do for '{bad}': {error.Message}");
        }

        Assert.Throws<InvalidOperationException>(() => UAssetOpenGuard.EnsureChildUnderRoot(" ", "file.uasset"));
        Assert.Throws<InvalidOperationException>(() => UAssetOpenGuard.EnsureChildUnderRoot(root, " "));
        Assert.Throws<InvalidOperationException>(() => UAssetOpenGuard.EnsureChildUnderRoot(root, "bad\0name.uasset"));
    }

    // ------------------------------------------------------------------ Open integration tests

    [Fact]
    public void Open_RejectsEmptyShortAndGarbageFilesWithActionableErrors()
    {
        using var workspace = new TempWorkspace();
        var empty = WriteMutated(workspace.Root, "empty.uasset", []);
        var emptyError = Assert.Throws<InvalidDataException>(() => UAssetWorkbench.Open(empty));
        Assert.Contains("empty", emptyError.Message);
        Assert.Contains("0 bytes", emptyError.Message);
        Assert.Contains("Export the asset again", emptyError.Message);

        var garbage = WriteMutated(workspace.Root, "garbage.uasset", [1, 2, 3, 4, 5, 6, 7, 8]);
        var smallError = Assert.Throws<InvalidDataException>(() => UAssetWorkbench.Open(garbage, EngineVersion.VER_UE4_26));
        Assert.Contains("Could not read", smallError.Message);
        Assert.Contains("very small", smallError.Message);
        AssertActionableReadError(smallError);

        var badSignature = WriteMutated(workspace.Root, "garbage64.uasset", Enumerable.Repeat((byte)0x42, 96).ToArray());
        var signatureError = Assert.Throws<InvalidDataException>(() => UAssetWorkbench.Open(badSignature, EngineVersion.VER_UE4_26));
        AssertActionableReadError(signatureError);
        Assert.True(
            signatureError.Message.Contains("signature", StringComparison.OrdinalIgnoreCase) ||
            signatureError.Message.Contains("Could not read", StringComparison.OrdinalIgnoreCase),
            signatureError.Message);
    }

    [Fact]
    public void Open_RejectsTruncatedSingleAndSplitAssets()
    {
        using var workspace = new TempWorkspace();
        var singlePath = CreateSingleAsset(workspace.Root);
        var bytes = File.ReadAllBytes(singlePath);
        var lengths = new SortedSet<int> { 1, 2, 7, 15, 16, 31, bytes.Length - 1 };
        foreach (var divisor in new[] { 8, 4, 3, 2 })
        {
            var length = bytes.Length / divisor;
            if (length >= 32 && length < bytes.Length)
            {
                lengths.Add(length);
            }
        }

        foreach (var length in lengths)
        {
            var truncated = WriteMutated(workspace.Root, Path.Combine("truncated", $"single-{length}.uasset"), bytes[..length]);
            var error = Assert.Throws<InvalidDataException>(() => UAssetWorkbench.Open(truncated, EngineVersion.VER_UE4_26));
            AssertActionableReadError(error);
        }

        var splitPath = CreateSplitAsset(workspace.Root);
        var uexpPath = Path.ChangeExtension(splitPath, ".uexp");
        var uexpBytes = File.ReadAllBytes(uexpPath);
        var splitDir = Path.Combine(workspace.Root, "split-uexp");
        Directory.CreateDirectory(splitDir);
        foreach (var length in new SortedSet<int> { 0, 1, Math.Max(1, uexpBytes.Length / 2), Math.Max(1, uexpBytes.Length - 1) })
        {
            var stem = $"cut-{length}";
            File.Copy(splitPath, Path.Combine(splitDir, stem + ".uasset"));
            File.WriteAllBytes(Path.Combine(splitDir, stem + ".uexp"), uexpBytes[..length]);
            var error = Assert.Throws<InvalidDataException>(() =>
                UAssetWorkbench.Open(Path.Combine(splitDir, stem + ".uasset"), EngineVersion.VER_UE4_26));
            AssertActionableReadError(error);
        }
    }

    [Fact]
    public void Open_RejectsUnrealisticHeaderCountsBeforeReading()
    {
        using var workspace = new TempWorkspace();
        var validPath = CreateSingleAsset(workspace.Root);
        var bytes = File.ReadAllBytes(validPath);
        var info = ReadHeaderInfo(validPath);

        var pattern = new byte[8];
        BitConverter.GetBytes(info.NameCount).CopyTo(pattern, 0);
        BitConverter.GetBytes(info.NameOffset).CopyTo(pattern, 4);
        var headerLength = Math.Min(Math.Max(info.NameOffset, 64), bytes.Length);
        var index = bytes.AsSpan(0, headerLength).IndexOf(pattern);
        Assert.True(index >= 0, "NameCount/NameOffset pair was not found in the header.");

        var huge = (byte[])bytes.Clone();
        BitConverter.GetBytes(100_000).CopyTo(huge, index);
        var hugePath = WriteMutated(workspace.Root, "huge-name-count.uasset", huge);
        var error = Assert.Throws<InvalidDataException>(() => UAssetWorkbench.Open(hugePath, EngineVersion.VER_UE4_26));
        Assert.Contains("unrealistic name count", error.Message);
        AssertActionableReadError(error);

        var badOffset = (byte[])bytes.Clone();
        BitConverter.GetBytes((int)bytes.Length + 4096).CopyTo(badOffset, index + 4);
        var offsetPath = WriteMutated(workspace.Root, "bad-name-offset.uasset", badOffset);
        var offsetError = Assert.Throws<InvalidDataException>(() => UAssetWorkbench.Open(offsetPath, EngineVersion.VER_UE4_26));
        Assert.Contains("offset", offsetError.Message);
        AssertActionableReadError(offsetError);
    }

    [Fact]
    public void Open_RejectsCorruptedNameMapAndInvalidUtf8NameBytes()
    {
        using var workspace = new TempWorkspace();
        var validPath = CreateSingleAsset(workspace.Root);
        var bytes = File.ReadAllBytes(validPath);
        var info = ReadHeaderInfo(validPath);

        var length = BitConverter.ToInt32(bytes, info.NameOffset);
        if (length < 1 || info.NameOffset + 4 + length > bytes.Length)
        {
            // Fall back to a UTF-8 length of 4 bytes at the start of the name map.
            BitConverter.GetBytes(4).CopyTo(bytes, info.NameOffset);
            bytes[info.NameOffset + 4] = (byte)'N';
            bytes[info.NameOffset + 5] = (byte)'o';
            bytes[info.NameOffset + 6] = (byte)'n';
            bytes[info.NameOffset + 7] = (byte)'e';
            bytes[info.NameOffset + 8] = 0;
        }

        var start = info.NameOffset + 4;
        bytes[start] = 0xFF;
        bytes[start + 1] = 0xFE;
        var path = WriteMutated(workspace.Root, "invalid-utf8.uasset", bytes);

        var error = Assert.Throws<InvalidDataException>(() => UAssetWorkbench.Open(path, EngineVersion.VER_UE4_26));
        AssertActionableReadError(error);
        Assert.True(
            error.Message.Contains("UTF-8", StringComparison.OrdinalIgnoreCase) ||
            error.Message.Contains("name", StringComparison.OrdinalIgnoreCase) ||
            error.Message.Contains("Could not read", StringComparison.OrdinalIgnoreCase),
            error.Message);
    }

    [Fact]
    public void Open_RejectsHugeNamesThroughGuard()
    {
        var tooLong = new string('N', 1025);
        var error = Assert.Throws<InvalidDataException>(() => UAssetOpenGuard.ValidateName(tooLong, "name map entry #0"));
        Assert.Contains("1024", error.Message);

        var huge = new string('N', 1_000_000);
        var hugeError = Assert.Throws<InvalidDataException>(() => UAssetOpenGuard.ValidateName(huge, "name map entry #0"));
        Assert.Contains("1000000 characters", hugeError.Message);
        Assert.Contains("shorter name", hugeError.Message);
    }

    [Fact]
    public void Open_DeterministicFuzz_MutationsEitherOpenOrFailCleanly()
    {
        using var workspace = new TempWorkspace();
        var validPath = CreateSingleAsset(workspace.Root);
        var original = File.ReadAllBytes(validPath);
        var random = new Random(20261216);
        var fuzzDir = Path.Combine(workspace.Root, "fuzz");
        Directory.CreateDirectory(fuzzDir);

        for (var i = 0; i < 150; i++)
        {
            var mutated = (byte[])original.Clone();
            var target = random.Next(mutated.Length);
            mutated[target] ^= (byte)random.Next(1, 256);
            var path = Path.Combine(fuzzDir, $"fuzz-{i:000}.uasset");
            File.WriteAllBytes(path, mutated);

            try
            {
                UAssetWorkbench.Open(path, EngineVersion.VER_UE4_26);
            }
            catch (InvalidDataException exception)
            {
                AssertActionableReadError(exception);
            }
            catch (InvalidOperationException exception)
            {
                Assert.True(exception.Message.Length > 20, $"Mutation {i} threw a short message: '{exception.Message}'");
            }
            catch (Exception exception)
            {
                Assert.Fail($"Mutation {i} at byte {target} threw unexpected {exception.GetType().Name}: {exception.Message}");
            }
        }
    }
}
