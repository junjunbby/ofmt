using System.Text;
using ImageMagick;
using Ofmt.Runtime.Cooking;
using Ofmt.WeaponFixtureGenerator;
using Ofmt.Weapons.Models;
using Ofmt.Weapons.Services;

namespace Ofmt.Tests;

public sealed class RoundCTests
{
    private sealed class TempDir : IDisposable
    {
        public TempDir(string name)
        {
            Root = TestPaths.NewOutput(name);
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

    private sealed class FakeCookRunner : IUnrealCookProcessRunner
    {
        private readonly Func<string, IReadOnlyList<string>, UnrealCookProcessResult>? _handler;

        public FakeCookRunner(Func<string, IReadOnlyList<string>, UnrealCookProcessResult>? handler = null)
        {
            _handler = handler;
        }

        public List<(string Executable, IReadOnlyList<string> Arguments)> Calls { get; } = [];

        public Task<UnrealCookProcessResult> RunAsync(
            string executablePath,
            IReadOnlyList<string> arguments,
            string workingDirectory,
            TimeSpan timeout,
            IProgress<string>? output,
            CancellationToken cancellationToken)
        {
            Calls.Add((executablePath, arguments.ToList()));
            var result = _handler?.Invoke(executablePath, arguments)
                ?? new UnrealCookProcessResult(0, "ok", string.Empty, false, false, TimeSpan.FromMilliseconds(1), ["ok"]);
            return Task.FromResult(result);
        }
    }

    private static byte[] BuildFbkpBody(params string[] paths)
    {
        using var stream = new MemoryStream();
        using var writer = new BinaryWriter(stream, Encoding.UTF8, leaveOpen: true);
        writer.Write(0x504B4246u);
        writer.Write((byte)2);
        writer.Write(paths.Length);
        foreach (var path in paths)
        {
            writer.Write((long)1234);
            writer.Write(false);
            writer.Write(path);
        }

        writer.Flush();
        return stream.ToArray();
    }

    private static byte[] WrapLz4Uncompressed(byte[] body)
    {
        using var stream = new MemoryStream();
        using var writer = new BinaryWriter(stream, Encoding.UTF8, leaveOpen: true);
        writer.Write(new byte[] { 0x04, 0x22, 0x4D, 0x18 });
        writer.Write((byte)0x60); // version 01 + independent blocks
        writer.Write((byte)0x70); // 4 MB max block
        writer.Write((byte)0x00); // header checksum (decoder ignores)
        writer.Write(0x80000000u | (uint)body.Length);
        writer.Write(body);
        writer.Write(0u);
        writer.Flush();
        return stream.ToArray();
    }

    private static byte[] WrapLz4LiteralCompressed(byte[] body, bool blockChecksum = false)
    {
        using var block = new MemoryStream();
        using (var writer = new BinaryWriter(block, Encoding.UTF8, leaveOpen: true))
        {
            if (body.Length >= 15)
            {
                writer.Write((byte)0xF0);
                var remaining = body.Length - 15;
                while (remaining >= 255)
                {
                    writer.Write((byte)255);
                    remaining -= 255;
                }

                writer.Write((byte)remaining);
            }
            else
            {
                writer.Write((byte)(body.Length << 4));
            }

            writer.Write(body);
        }

        var compressed = block.ToArray();
        using var stream = new MemoryStream();
        using var frame = new BinaryWriter(stream, Encoding.UTF8, leaveOpen: true);
        frame.Write(new byte[] { 0x04, 0x22, 0x4D, 0x18 });
        frame.Write((byte)(0x60 | (blockChecksum ? 0x10 : 0)));
        frame.Write((byte)0x70);
        frame.Write((byte)0x00);
        frame.Write((uint)compressed.Length);
        frame.Write(compressed);
        if (blockChecksum)
        {
            frame.Write(0u);
        }

        frame.Write(0u);
        frame.Flush();
        return stream.ToArray();
    }

    [Fact]
    public void BundledTools_AreEmbedded_ExtractWithVerifiedHashesAndLicenses()
    {
        Assert.True(BundledTools.HasEmbeddedResource(BundledTools.RepakResource));
        Assert.True(BundledTools.HasEmbeddedResource(BundledTools.RetocResource));
        Assert.True(BundledTools.HasEmbeddedResource(BundledTools.RepakLicenseResource));
        Assert.True(BundledTools.HasEmbeddedResource(BundledTools.RepakApacheResource));
        Assert.True(BundledTools.HasEmbeddedResource(BundledTools.RetocLicenseResource));
        Assert.Equal(2, BundledTools.Tools.Count);
        var defaultDirectory = Path.GetFullPath(BundledTools.DefaultToolsDirectory);
        var expectedRoots = new[]
        {
            Path.GetFullPath(AppContext.BaseDirectory),
            Path.GetFullPath(Ofmt.Core.OfmtIdentity.LocalDataRoot),
        };
        Assert.Contains(expectedRoots, root => string.Equals(defaultDirectory, Path.Combine(root, "Tools"), StringComparison.OrdinalIgnoreCase));

        using var temp = new TempDir("bundled-tools");
        var written = BundledTools.ExtractTo(temp.Root);
        Assert.Equal(5, written.Count);
        var repak = Path.Combine(temp.Root, "repak.exe");
        var retoc = Path.Combine(temp.Root, "retoc.exe");
        Assert.True(File.Exists(repak));
        Assert.True(File.Exists(retoc));
        Assert.Equal(BundledTools.RepakSha256, Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(File.ReadAllBytes(repak))).ToLowerInvariant());
        Assert.Equal(BundledTools.RetocSha256, Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(File.ReadAllBytes(retoc))).ToLowerInvariant());
        Assert.True(new FileInfo(repak).Length > 1_000_000);
        Assert.True(new FileInfo(retoc).Length > 1_000_000);
        Assert.Contains("MIT", File.ReadAllText(Path.Combine(temp.Root, "repak-LICENSE-MIT.txt")));
        Assert.Contains("Apache", File.ReadAllText(Path.Combine(temp.Root, "repak-LICENSE-APACHE.txt")));
        Assert.Contains("MIT", File.ReadAllText(Path.Combine(temp.Root, "retoc-LICENSE-MIT.txt")));

        var second = BundledTools.ExtractTo(temp.Root);
        Assert.Empty(second);
        if (!OperatingSystem.IsWindows())
        {
            Assert.Null(BundledTools.FindBundledRepak());
            Assert.Null(BundledTools.FindBundledRetoc());
        }
    }

    [Fact]
    public void ToolAutoLocator_FindsUnrealPakBlenderAndOodleFromLocalRoots()
    {
        using var temp = new TempDir("tool-locator");
        var engineRoot = Path.Combine(temp.Root, "UE_4.26");
        var engineBin = Path.Combine(engineRoot, "Engine", "Binaries", "Win64");
        Directory.CreateDirectory(engineBin);
        var unrealPak = Path.Combine(engineBin, "UnrealPak.exe");
        var editor = Path.Combine(engineBin, "UnrealEditor-Cmd.exe");
        var engineOodle = Path.Combine(engineBin, ToolAutoLocator.OodleFileName);
        File.WriteAllBytes(unrealPak, [1]);
        File.WriteAllBytes(editor, [1]);
        File.WriteAllBytes(engineOodle, [1]);

        var gameRoot = Path.Combine(temp.Root, "Fortnite");
        var gameBin = Path.Combine(gameRoot, "FortniteGame", "Binaries", "Win64");
        Directory.CreateDirectory(gameBin);
        var gameOodle = Path.Combine(gameBin, ToolAutoLocator.OodleFileName);
        File.WriteAllBytes(gameOodle, [1]);

        var blender = Path.Combine(temp.Root, "Blender", "blender.exe");
        Directory.CreateDirectory(Path.GetDirectoryName(blender)!);
        File.WriteAllBytes(blender, [1]);

        Assert.Equal(unrealPak, ToolAutoLocator.FindUnrealPak(null, editor)?.ExecutablePath);
        Assert.Equal(blender, ToolAutoLocator.FindBlender(blender)?.ExecutablePath);
        Assert.Equal(gameOodle, ToolAutoLocator.FindOodle(gameRoot));
        Assert.Equal(engineOodle, ToolAutoLocator.FindOodle(null, editor));
        Assert.Contains("not bundle", ToolAutoLocator.OodleHint, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Locres_RoundTripsAllVersions_EditsValueAndKeepsSourceUntouched()
    {
        var entries = new List<LocresEntry>
        {
            new("Weapons", "Rifle_Name", "Assault Rifle", 0x1111u, 0xAAAAu, 0xBBBBu),
            new("Weapons", "Rifle_Desc", "A reliable rifle.", 0x2222u, 0xAAAAu, 0xCCCCu),
            new("Items", "Ammo_Light", "Light Bullets", 0x3333u, 0xDDDDu, 0xEEEEu),
        };

        using var temp = new TempDir("locres");
        foreach (var version in new byte[] { 0, 1, 2, 3 })
        {
            var document = new LocresDocument("source.locres", version, entries);
            var bytes = LocresService.Serialize(document);
            var parsed = LocresService.Parse("source.locres", bytes);
            Assert.Equal(version, parsed.Version);
            Assert.Equal(3, parsed.Entries.Count);
            Assert.Equal("Assault Rifle", parsed.Entries[0].Value);
            Assert.Equal("Light Bullets", parsed.Entries[2].Value);
            if (version >= 2)
            {
                Assert.Equal(0xAAAAu, parsed.Entries[0].NamespaceHash);
                Assert.Equal(0xBBBBu, parsed.Entries[0].KeyHash);
            }
        }

        var sourcePath = Path.Combine(temp.Root, "Game.locres");
        var sourceBytes = LocresService.Serialize(new LocresDocument(sourcePath, 3, entries));
        File.WriteAllBytes(sourcePath, sourceBytes);
        var loaded = LocresService.Load(sourcePath);
        Assert.Contains(LocresService.Search(loaded, "Rifle"), entry => entry.Key == "Rifle_Name");
        Assert.Single(LocresService.Search(loaded, "Light Bullets"));

        var edited = LocresService.WithValue(loaded, "Weapons::Rifle_Name", "OFMT Rifle");
        var output = Path.Combine(temp.Root, "Game_edited.locres");
        var result = LocresService.Save(edited, output);
        Assert.Equal(1, result.ChangedCount);
        Assert.Contains(result.Verification, line => line.Contains("Read-back verified", StringComparison.OrdinalIgnoreCase));
        var reloaded = LocresService.Load(output);
        Assert.Equal("OFMT Rifle", reloaded.Entries.Single(entry => entry.Key == "Rifle_Name").Value);
        Assert.Equal("A reliable rifle.", reloaded.Entries.Single(entry => entry.Key == "Rifle_Desc").Value);
        Assert.Equal(sourceBytes, File.ReadAllBytes(sourcePath));

        Assert.Throws<InvalidOperationException>(() => LocresService.Save(edited, sourcePath));
        Assert.Throws<InvalidOperationException>(() => LocresService.WithValue(loaded, "Missing_Key", "x"));
        var duplicate = loaded with { Entries = loaded.Entries.Concat([new LocresEntry("Items", "Rifle_Name", "x", 0, 0, 0)]).ToList() };
        Assert.Throws<InvalidOperationException>(() => LocresService.WithValue(duplicate, "Rifle_Name", "x"));

        // A source Locres with duplicate Namespace::Key rows must still save without crashing after writing.
        var duplicateSourcePath = Path.Combine(temp.Root, "DuplicateSource.locres");
        var duplicateEntries = entries.Concat([new LocresEntry("Weapons", "Rifle_Name", "Second value", 0x4444u, 0xAAAAu, 0xBBBBu)]).ToList();
        File.WriteAllBytes(duplicateSourcePath, LocresService.Serialize(new LocresDocument(duplicateSourcePath, 3, duplicateEntries)));
        var duplicateLoaded = LocresService.Load(duplicateSourcePath);
        var duplicateOutput = Path.Combine(temp.Root, "DuplicateCopy.locres");
        var duplicateSave = LocresService.Save(duplicateLoaded, duplicateOutput);
        Assert.Equal(0, duplicateSave.ChangedCount);
        Assert.Equal(4, LocresService.Load(duplicateOutput).Entries.Count);
    }

    [Fact]
    public void Locres_InvalidFile_ThrowsClearError()
    {
        using var temp = new TempDir("locres-bad");
        var path = Path.Combine(temp.Root, "Broken.locres");
        File.WriteAllBytes(path, [0x0E, 0x14, 0x74, 0x75, 0x67, 0x4A, 0x03, 0xFC, 0x4A, 0x15, 0x90, 0x9D, 0xC3, 0x37, 0x7F, 0x1B, 0x03, 0x01]);
        var exception = Assert.Throws<InvalidDataException>(() => LocresService.Load(path));
        Assert.Contains("Locres", exception.Message);

        var overflowPath = Path.Combine(temp.Root, "Overflow.locres");
        File.WriteAllBytes(overflowPath, [1, 0, 0, 0, 0, 0, 0, 0x80]);
        Assert.Throws<InvalidDataException>(() => LocresService.Load(overflowPath));
    }

    [Fact]
    public void AssetRegistry_ReadsFbkpPlainLz4AndJson_WithFModelPathNormalization()
    {
        using var temp = new TempDir("fbkp");
        var body = BuildFbkpBody(
            "FortniteGame/Content/Athena/Items/Weapons/WID_TestRifle.uasset",
            "/Game/Athena/Items/Weapons/Ammo/Ammo_Light.Ammo_Light");
        var plain = Path.Combine(temp.Root, "plain.fbkp");
        File.WriteAllBytes(plain, body);
        var plainEntries = AssetRegistrySearchService.Load(plain);
        Assert.Equal(2, plainEntries.Count);
        Assert.Contains(plainEntries, entry => entry.PackagePath == "/Game/Athena/Items/Weapons/WID_TestRifle" && entry.ClassName == "FortWeaponRangedItemDefinition");
        Assert.Contains(plainEntries, entry => entry.PackagePath == "/Game/Athena/Items/Weapons/Ammo/Ammo_Light");

        var lz4 = Path.Combine(temp.Root, "compressed.fbkp");
        File.WriteAllBytes(lz4, WrapLz4Uncompressed(body));
        var lz4Entries = AssetRegistrySearchService.Load(lz4);
        Assert.Equal(2, lz4Entries.Count);
        Assert.Equal(plainEntries.Select(entry => entry.PackagePath), lz4Entries.Select(entry => entry.PackagePath));

        var compressed = Path.Combine(temp.Root, "literal-compressed.fbkp");
        File.WriteAllBytes(compressed, WrapLz4LiteralCompressed(body, blockChecksum: true));
        var compressedEntries = AssetRegistrySearchService.Load(compressed);
        Assert.Equal(2, compressedEntries.Count);
        Assert.Equal(plainEntries.Select(entry => entry.PackagePath), compressedEntries.Select(entry => entry.PackagePath));

        var json = Path.Combine(temp.Root, "list.fbkp");
        File.WriteAllText(json, """{"paths":["/Game/Athena/Items/Weapons/WID_JsonRifle.uasset","FortniteGame/Content/Athena/Items/Weapons/SM_Rock.uasset"]}""");
        var jsonEntries = AssetRegistrySearchService.Load(json);
        Assert.Equal(2, jsonEntries.Count);
        Assert.Contains(jsonEntries, entry => entry.PackagePath == "/Game/Athena/Items/Weapons/WID_JsonRifle");
        Assert.Contains(jsonEntries, entry => entry.PackagePath == "/Game/Athena/Items/Weapons/SM_Rock" && entry.ClassName == "StaticMesh");

        var search = AssetRegistrySearchService.Search(lz4, "WID_TestRifle");
        Assert.Single(search.Entries);
        Assert.Equal(2, AssetRegistrySearchService.LoadFbkpPaths(lz4).Count);

        var badReserved = WrapLz4Uncompressed(body);
        badReserved[4] |= 0x02;
        var badReservedPath = Path.Combine(temp.Root, "bad-reserved.fbkp");
        File.WriteAllBytes(badReservedPath, badReserved);
        Assert.Throws<InvalidDataException>(() => AssetRegistrySearchService.Load(badReservedPath));

        var badBlock = WrapLz4Uncompressed(body);
        badBlock[5] = 0x30;
        var badBlockPath = Path.Combine(temp.Root, "bad-block.fbkp");
        File.WriteAllBytes(badBlockPath, badBlock);
        Assert.Throws<InvalidDataException>(() => AssetRegistrySearchService.Load(badBlockPath));
    }

    [Fact]
    public void DataTableGrid_LoadsEditsCellAndSavesVerifiedCopy()
    {
        using var temp = new TempDir("datatable-grid");
        var fixture = WeaponFixtureSet.Generate(Path.Combine(temp.Root, "source"), splitExports: false);
        var originalHash = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(File.ReadAllBytes(fixture.DataTablePath)));

        var editor = DataTableGridEditor.Open(fixture.DataTablePath);
        Assert.Equal(2, editor.Grid.Rows.Count);
        Assert.Contains("DmgMid", editor.Grid.Columns);
        Assert.Contains(editor.Grid.Rows, row => row.Name == WeaponFixtureSet.RifleRow);

        editor.SetCell(WeaponFixtureSet.RifleRow, "DmgMid", "99.5");
        var output = Path.Combine(temp.Root, "out", "AthenaRangedWeapons.uasset");
        var result = editor.Save(output, splitExports: false);
        Assert.Contains(result.Verification, line => line.Contains("Read-back verified", StringComparison.OrdinalIgnoreCase));

        var reopened = DataTableGridEditor.Open(output);
        var row = reopened.Grid.Rows.Single(candidate => candidate.Name == WeaponFixtureSet.RifleRow);
        Assert.Contains("99.5", row.Cells["DmgMid"]);
        Assert.Equal(originalHash, Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(File.ReadAllBytes(fixture.DataTablePath))));
        Assert.Throws<InvalidOperationException>(() => editor.SetCell(WeaponFixtureSet.RifleRow, "NoSuchColumn", "1"));
        Assert.Throws<InvalidOperationException>(() => editor.SetCell("NoSuchRow", "DmgMid", "1"));
    }

    [Fact]
    public void TextureEditor_ConvertsPngDdsAndFlipsNormalGreenChannel()
    {
        using var temp = new TempDir("texture-editor");
        var source = Path.Combine(temp.Root, "T_Normal.png");
        using (var image = new MagickImage(new MagickColor(100, 200, 50), 4, 4))
        {
            image.Write(source);
        }

        var flipped = Path.Combine(temp.Root, "T_Normal_GL.png");
        var flipResult = TextureEditorService.Convert(source, flipped, normalFlip: true);
        Assert.True(flipResult.NormalFlipApplied);
        using (var image = new MagickImage(flipped))
        {
            var bytes = image.GetPixels().ToByteArray(PixelMapping.RGB)!;
            Assert.Equal(100, bytes[0]);
            Assert.Equal(55, bytes[1]);
            Assert.Equal(50, bytes[2]);
        }

        var dds = Path.Combine(temp.Root, "T_Normal.dds");
        var ddsResult = TextureEditorService.Convert(source, dds);
        Assert.Equal("DDS", ddsResult.OutputFormat);
        Assert.True(new FileInfo(dds).Length > 0);
        Assert.Contains("dds", TextureEditorService.Inspect(dds), StringComparison.OrdinalIgnoreCase);

        var back = Path.Combine(temp.Root, "T_Normal_Back.png");
        var backResult = TextureEditorService.Convert(dds, back);
        Assert.Equal(4, backResult.Width);
        Assert.Equal(4, backResult.Height);
        Assert.Throws<InvalidOperationException>(() => TextureEditorService.Convert(source, source));
        Assert.Throws<InvalidOperationException>(() => TextureEditorService.Convert(source, Path.Combine(temp.Root, "x.gif")));
        var broken = Path.Combine(temp.Root, "broken.png");
        File.WriteAllBytes(broken, [1, 2, 3, 4]);
        Assert.Throws<InvalidDataException>(() => TextureEditorService.Inspect(broken));

        if (!OperatingSystem.IsWindows())
        {
            var lowerCaseOutput = Path.Combine(temp.Root, "t_normal.png");
            var lowerResult = TextureEditorService.Convert(source, lowerCaseOutput);
            Assert.True(File.Exists(lowerCaseOutput));
            Assert.True(File.Exists(source));
            Assert.Equal("PNG", lowerResult.OutputFormat);
        }
    }

    [Fact]
    public void SoundService_CopiesWavReplacesRawSoundAndExplainsVgmstream()
    {
        using var temp = new TempDir("sound-service");
        var raw = Path.Combine(temp.Root, "S_Test.wav");
        var replacement = Path.Combine(temp.Root, "S_New.wav");
        WriteMinimalWav(raw, 1);
        WriteMinimalWav(replacement, 2);

        var originalBytes = File.ReadAllBytes(raw);
        var converted = SoundService.ConvertToWav(raw, Path.Combine(temp.Root, "copy.wav"));
        Assert.Equal("copy", converted.Tool);
        Assert.True(File.Exists(converted.OutputPath));
        Assert.Equal(originalBytes, File.ReadAllBytes(converted.OutputPath));
        Assert.Throws<ArgumentException>(() => SoundService.ConvertToWav(raw, "  "));
        var samePath = SoundService.ConvertToWav(raw, raw, overwrite: true);
        Assert.Equal(raw, samePath.OutputPath);
        Assert.Equal(originalBytes, File.ReadAllBytes(raw));

        var oldLength = new FileInfo(raw).Length;
        var replaced = SoundService.ReplaceInRawAsset(raw, replacement);
        Assert.Equal(new FileInfo(replacement).Length, new FileInfo(raw).Length);
        Assert.Equal(oldLength, new FileInfo(raw + ".ofmtraw.bak").Length);
        Assert.Equal(RawAssetKind.Sound, replaced.Kind);

        var wem = Path.Combine(temp.Root, "S_Test.wem");
        File.WriteAllBytes(wem, [1, 2, 3]);
        var exception = Assert.Throws<InvalidOperationException>(() => SoundService.ConvertToWav(wem, Path.Combine(temp.Root, "wem.wav")));
        Assert.Contains("vgmstream", exception.Message, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("WAV", SoundService.DescribeFormats());
    }

    private static void WriteMinimalWav(string path, int sampleCount)
    {
        var dataLength = sampleCount * 2;
        using var stream = File.Create(path);
        using var writer = new BinaryWriter(stream);
        writer.Write(Encoding.ASCII.GetBytes("RIFF"));
        writer.Write(36 + dataLength);
        writer.Write(Encoding.ASCII.GetBytes("WAVE"));
        writer.Write(Encoding.ASCII.GetBytes("fmt "));
        writer.Write(16);
        writer.Write((short)1);
        writer.Write((short)1);
        writer.Write(8000);
        writer.Write(16000);
        writer.Write((short)2);
        writer.Write((short)16);
        writer.Write(Encoding.ASCII.GetBytes("data"));
        writer.Write(dataLength);
        for (var i = 0; i < sampleCount; i++)
        {
            writer.Write((short)(i * 100));
        }
    }

    [Fact]
    public void BuildDiff_ComparesFoldersAndAssets()
    {
        using var temp = new TempDir("build-diff");
        var left = Path.Combine(temp.Root, "left");
        var right = Path.Combine(temp.Root, "right");
        Directory.CreateDirectory(Path.Combine(left, "FortniteGame", "Content"));
        Directory.CreateDirectory(Path.Combine(right, "FortniteGame", "Content"));
        File.WriteAllText(Path.Combine(left, "FortniteGame", "Content", "same.txt"), "same");
        File.WriteAllText(Path.Combine(right, "FortniteGame", "Content", "same.txt"), "same");
        File.WriteAllText(Path.Combine(left, "FortniteGame", "Content", "changed.txt"), "old");
        File.WriteAllText(Path.Combine(right, "FortniteGame", "Content", "changed.txt"), "new!");
        File.WriteAllText(Path.Combine(left, "FortniteGame", "Content", "removed.txt"), "gone");
        File.WriteAllText(Path.Combine(right, "FortniteGame", "Content", "added.txt"), "new");

        var diff = BuildDiffService.CompareBuilds(left, right);
        Assert.Equal(1, diff.AddedCount);
        Assert.Equal(1, diff.RemovedCount);
        Assert.Equal(1, diff.ChangedCount);
        Assert.Contains(diff.Entries, entry => entry.RelativePath.EndsWith("added.txt") && entry.Change == "Added");
        Assert.Contains(diff.Entries, entry => entry.RelativePath.EndsWith("removed.txt") && entry.Change == "Removed");
        Assert.Contains(diff.Entries, entry => entry.RelativePath.EndsWith("changed.txt") && entry.Change == "Changed");
        Assert.DoesNotContain(diff.Entries, entry => entry.RelativePath.EndsWith("same.txt"));

        var fixture = WeaponFixtureSet.Generate(Path.Combine(temp.Root, "assets"), splitExports: false);
        var same = BuildDiffService.CompareAssets(fixture.RiflePath, fixture.RiflePath);
        Assert.False(same.HasChanges);
        var different = BuildDiffService.CompareAssets(fixture.RiflePath, fixture.ShotgunPath);
        Assert.True(different.HasChanges);
    }

    [Fact]
    public void BuildDiff_KeepsCaseDistinctFilesOnCaseSensitiveFilesystems()
    {
        if (OperatingSystem.IsWindows())
        {
            return;
        }

        using var temp = new TempDir("build-diff-case");
        var left = Path.Combine(temp.Root, "left");
        var right = Path.Combine(temp.Root, "right");
        Directory.CreateDirectory(left);
        Directory.CreateDirectory(right);
        File.WriteAllText(Path.Combine(left, "Weapon_A.uasset"), "upper-left");
        File.WriteAllText(Path.Combine(left, "weapon_a.uasset"), "lower-left");
        File.WriteAllText(Path.Combine(right, "Weapon_A.uasset"), "upper-left");
        File.WriteAllText(Path.Combine(right, "weapon_a.uasset"), "lower-right");

        var diff = BuildDiffService.CompareBuilds(left, right);
        Assert.Equal(1, diff.ChangedCount);
        Assert.Equal(0, diff.AddedCount);
        Assert.Equal(0, diff.RemovedCount);
        var changed = Assert.Single(diff.Entries);
        Assert.Equal("weapon_a.uasset", changed.RelativePath);
    }

    [Fact]
    public async Task BlenderCli_ConvertsPskWithOptionalPsa_AndReportsMissingBlender()
    {
        using var temp = new TempDir("blender-cli");
        var psk = Path.Combine(temp.Root, "SK_Test.psk");
        var psa = Path.Combine(temp.Root, "SK_Test.psa");
        File.WriteAllBytes(psk, [1, 2, 3]);
        File.WriteAllBytes(psa, [4, 5, 6]);
        var output = Path.Combine(temp.Root, "out", "SK_Test.fbx");
        var runner = new FakeCookRunner((_, arguments) =>
        {
            var separator = arguments.ToList().IndexOf("--");
            var target = arguments[separator + 2];
            File.WriteAllBytes(target, [0x46, 0x42, 0x58]);
            return new UnrealCookProcessResult(0, "OFMT_BLENDER_OK", string.Empty, false, false, TimeSpan.FromMilliseconds(1), ["OFMT_BLENDER_OK"]);
        });

        var fakeBlender = Path.Combine(temp.Root, "blender.exe");
        File.WriteAllBytes(fakeBlender, [1]);
        var service = new BlenderCliService(runner);
        var result = await service.ConvertToFbxAsync(psk, output, psa, blenderPath: fakeBlender);
        Assert.True(File.Exists(output));
        Assert.Equal(psa, result.AnimationPath);
        var call = Assert.Single(runner.Calls);
        Assert.Equal(fakeBlender, call.Executable);
        Assert.Contains("--background", call.Arguments);
        Assert.Contains(psk, call.Arguments);
        Assert.Contains(psa, call.Arguments);
        Assert.Contains("import_scene", BlenderCliService.BlenderScript);
        Assert.Contains("psa", BlenderCliService.BlenderScript);
        Assert.Contains("bake_anim", BlenderCliService.BlenderScript);
        Assert.Contains("ARMATURE", BlenderCliService.BlenderScript);

        var missing = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            new BlenderCliService(new FakeCookRunner()).ConvertToFbxAsync(psk, Path.Combine(temp.Root, "x.fbx"), blenderPath: Path.Combine(temp.Root, "missing-blender")));
        Assert.Contains("Blender", missing.Message);
        Assert.Contains("blender.org", missing.Message);
    }

    [Fact]
    public async Task CookQueue_ProcessesEachAssetSeparately_AndContinuesAfterFailure()
    {
        using var temp = new TempDir("cook-queue");
        var a = Path.Combine(temp.Root, "T_A.png");
        var b = Path.Combine(temp.Root, "T_B.png");
        var c = Path.Combine(temp.Root, "T_C.png");
        foreach (var path in new[] { a, b, c })
        {
            using var image = new MagickImage(MagickColors.White, 2, 2);
            image.Write(path);
        }

        var seen = new List<RawCookRequest>();
        var queue = new CookQueueService((request, _, _) =>
        {
            seen.Add(request);
            if (Path.GetFileName(request.RawAssetsFolder).Contains("T_B", StringComparison.Ordinal))
            {
                throw new InvalidOperationException("simulated cook failure");
            }

            Assert.True(File.Exists(Path.Combine(request.RawAssetsFolder, Path.GetFileName(request.ModName.Replace("Queue_", string.Empty)) + ".png")));
            return Task.FromResult(new RawCookResult(request.ModName, temp.Root, string.Empty, string.Empty, null!, [], [], []));
        });

        var missing = Path.Combine(temp.Root, "T_Missing.png");
        var result = await queue.RunAsync(new RawCookRequest { ModName = "Queue" }, [a, "", "bad\0name.png", missing, b, c]);
        Assert.Equal(6, result.Items.Count);
        Assert.Equal(2, result.SucceededCount);
        Assert.Equal(4, result.FailedCount);
        Assert.Contains(result.Items, item => !item.Success && item.Message.Contains("simulated cook failure"));
        Assert.Contains(result.Items, item => !item.Success && item.Message.Contains("empty", StringComparison.OrdinalIgnoreCase));
        Assert.Contains(result.Items, item => !item.Success && item.Message.Contains("not found", StringComparison.OrdinalIgnoreCase));
        Assert.Equal(3, seen.Count);
        Assert.All(seen, request => Assert.True(Directory.Exists(request.RawAssetsFolder) || request.RawAssetsFolder.Contains("T_")));
        Assert.Contains(seen, request => request.ModName == "Queue_T_A");
        Assert.Contains(seen, request => request.ModName == "Queue_T_C");
    }

    [Fact]
    public void PhysicsAssetJson_BuildsValidatedScriptAndRunsWhenEditorGiven()
    {
        using var temp = new TempDir("physics-json");
        var json = Path.Combine(temp.Root, "physics.json");
        File.WriteAllText(json, """
            {
              "name": "PA_TestRifle",
              "packagePath": "/Game/OfmtPhysics",
              "skeletalMesh": "/Game/Weapons/SK_Rifle.SK_Rifle",
              "bodies": [
                { "bone": "root", "mass": 2, "radius": 8, "length": 20 },
                { "bone": "magazine", "mass": 0.5, "radius": 4, "length": 10 }
              ],
              "constraints": [
                { "bone1": "root", "bone2": "magazine", "linearLimit": 1, "angularLimit": 30 }
              ]
            }
            """);
        var output = Path.Combine(temp.Root, "out");
        var service = new PhysicsAssetJsonService(new FakeCookRunner());
        var result = service.Build(json, output);
        Assert.False(result.Executed);
        Assert.Equal("/Game/OfmtPhysics/PA_TestRifle", result.AssetPath);
        var script = File.ReadAllText(result.ScriptPath);
        Assert.Contains("PhysicsAssetFactory", script);
        Assert.Contains("PA_TestRifle", script);
        Assert.Contains("magazine", script);
        Assert.Contains("OFMT_PHYSICS_OK", script);

        var editor = Path.Combine(temp.Root, "UnrealEditor-Cmd.exe");
        var project = Path.Combine(temp.Root, "Test.uproject");
        File.WriteAllBytes(editor, [1]);
        File.WriteAllText(project, "{}");
        var runner = new FakeCookRunner();
        var executed = new PhysicsAssetJsonService(runner).Build(json, output, editor, project);
        Assert.True(executed.Executed);
        var call = Assert.Single(runner.Calls);
        Assert.Contains(call.Arguments, argument => argument.Contains("PythonScriptCommandlet"));
        Assert.Contains(call.Arguments, argument => argument.Contains("ofmt_physics_PA_TestRifle.py"));

        var invalid = Path.Combine(temp.Root, "invalid.json");
        File.WriteAllText(invalid, """{"name":"PA_Bad","packagePath":"/Game/X","bodies":[]}""");
        var exception = Assert.Throws<InvalidDataException>(() => PhysicsAssetJsonService.LoadSpec(invalid));
        Assert.Contains("at least one body", exception.Message);
    }

    [Fact]
    public void FortniteLocator_DetectsInstallation_AndInstallsRollsBackInPaksAndRetrac()
    {
        using var temp = new TempDir("fortnite");
        var gameRoot = Path.Combine(temp.Root, "Fortnite");
        var paks = Path.Combine(gameRoot, "FortniteGame", "Content", "Paks");
        var bin = Path.Combine(gameRoot, "FortniteGame", "Binaries", "Win64");
        var retrac = Path.Combine(gameRoot, "Retrac", "Mods");
        Directory.CreateDirectory(paks);
        Directory.CreateDirectory(bin);
        Directory.CreateDirectory(retrac);
        File.WriteAllBytes(Path.Combine(bin, "FortniteClient-Win64-Shipping.exe"), [1]);
        File.WriteAllBytes(Path.Combine(bin, ToolAutoLocator.OodleFileName), [1]);
        File.WriteAllBytes(Path.Combine(paks, "Base.sig"), [9]);

        var installation = FortniteInstallationLocator.Detect(gameRoot);
        Assert.NotNull(installation);
        Assert.Equal(paks, installation!.PaksFolder);
        Assert.Equal(retrac, installation.RetracModsFolder);
        Assert.NotNull(installation.ExecutablePath);
        Assert.NotNull(installation.OodlePath);
        Assert.Contains("Fortnite installation", installation.Summary);

        var source = Path.Combine(temp.Root, "package");
        Directory.CreateDirectory(source);
        var pak = Path.Combine(source, "OfmtTest_P.pak");
        File.WriteAllBytes(pak, [1, 2, 3, 4]);
        var service = new FortniteModService();

        var installed = service.InstallMod(installation, "OfmtTest_P", [pak]);
        Assert.True(File.Exists(Path.Combine(paks, "OfmtTest_P.pak")));
        Assert.True(File.Exists(Path.Combine(paks, "OfmtTest_P.sig")));
        Assert.True(File.Exists(installed.ManifestPath));
        var rolledBack = service.UninstallMod(installation, "OfmtTest_P");
        Assert.False(File.Exists(Path.Combine(paks, "OfmtTest_P.pak")));
        Assert.Contains("Uninstalled", rolledBack.Summary);

        var retracInstalled = service.InstallMod(installation, "OfmtTest_P", [pak], useRetracMods: true);
        Assert.True(File.Exists(Path.Combine(retrac, "OfmtTest_P.pak")));
        Assert.True(File.Exists(Path.Combine(retrac, "OfmtTest_P.sig")));
        Assert.True(File.Exists(retracInstalled.ManifestPath));
        var retracRollback = service.UninstallMod(installation, "OfmtTest_P", useRetracMods: true);
        Assert.False(File.Exists(Path.Combine(retrac, "OfmtTest_P.pak")));
        Assert.Contains("Uninstalled", retracRollback.Summary);
    }
}
