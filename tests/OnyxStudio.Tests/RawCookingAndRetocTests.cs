using System.Text;
using System.Text.Json;
using ImageMagick;
using OnyxStudio.AppLogic;
using OnyxStudio.Runtime.Cooking;
using OnyxStudio.Runtime.Retoc;
using OnyxStudio.WeaponFixtureGenerator;
using OnyxStudio.Weapons.Models;
using OnyxStudio.Weapons.Services;
using Xunit;

namespace OnyxStudio.Tests;

public sealed class RawCookingAndRetocTests
{
    private sealed class TempDir : IDisposable
    {
        public TempDir(string label = "raw")
        {
            Root = TestPaths.NewOutput(label);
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

    private static string WritePng(string path, uint width, uint height, MagickColor color)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        using var image = new MagickImage(color, width, height);
        image.Write(path);
        return path;
    }

    private static string WriteWav(string path, double seconds, double frequency = 440, int sampleRate = 8000)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var samples = (int)(seconds * sampleRate);
        var data = new byte[samples * 2];
        for (var index = 0; index < samples; index++)
        {
            var value = (short)(Math.Sin(2 * Math.PI * frequency * index / sampleRate) * 12000);
            data[index * 2] = (byte)(value & 0xFF);
            data[index * 2 + 1] = (byte)((value >> 8) & 0xFF);
        }

        using var stream = new FileStream(path, FileMode.Create, FileAccess.Write);
        using var writer = new BinaryWriter(stream, Encoding.ASCII);
        writer.Write(Encoding.ASCII.GetBytes("RIFF"));
        writer.Write(36 + data.Length);
        writer.Write(Encoding.ASCII.GetBytes("WAVE"));
        writer.Write(Encoding.ASCII.GetBytes("fmt "));
        writer.Write(16);
        writer.Write((short)1);
        writer.Write((short)1);
        writer.Write(sampleRate);
        writer.Write(sampleRate * 2);
        writer.Write((short)2);
        writer.Write((short)16);
        writer.Write(Encoding.ASCII.GetBytes("data"));
        writer.Write(data.Length);
        writer.Write(data);
        return path;
    }

    private static string WriteObj(string path)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, """
            o Quad
            v 0 0 0
            v 1 0 0
            v 1 1 0
            v 0 1 0
            usemtl MatA
            f 1 2 3 4
            """);
        return path;
    }

    [Fact]
    public void RawAssetEditor_Texture_PreviewPropertiesResizeFormatAndReplacementRoundtrip()
    {
        using var temp = new TempDir("raw-texture");
        var source = WritePng(Path.Combine(temp.Root, "T_Test.png"), 16, 8, MagickColors.Red);
        var editor = new RawAssetEditor(Path.Combine(temp.Root, "previews"));

        var document = editor.Open(source);
        Assert.Equal(RawAssetKind.Texture, document.Kind);
        Assert.Equal("T_Test", document.AssetName);
        Assert.Equal("/Game/OnyxCooked/Textures/T_Test", document.ContentPath);
        Assert.Equal(16, document.PixelWidth);
        Assert.Equal(8, document.PixelHeight);
        Assert.NotNull(document.PreviewPath);
        Assert.True(File.Exists(document.PreviewPath));
        Assert.Equal("PNG", document.Properties.TextureFormat);
        Assert.True(document.Properties.Srgb);

        var properties = document.Properties.Clone();
        properties.Width = 32;
        properties.Height = 32;
        properties.TextureFormat = "TGA";
        properties.Compression = "TC_BC7";
        properties.Filter = "TF_NEAREST";
        properties.MipGenSettings = "TMGS_NO_MIPMAPS";
        properties.TextureGroup = "TEXTUREGROUP_WEAPON";
        properties.Srgb = false;
        properties.LodBias = 2;
        properties.NeverStream = true;

        var saved = editor.Save(document, properties);
        Assert.EndsWith(".tga", saved.FilePath, StringComparison.OrdinalIgnoreCase);
        Assert.Equal(32, saved.PixelWidth);
        Assert.Equal(32, saved.PixelHeight);
        Assert.Equal(32, saved.Properties.Width);
        Assert.Equal(32, saved.Properties.Height);
        Assert.Equal("TGA", saved.Properties.TextureFormat);
        Assert.True(File.Exists(RawAssetEditor.SidecarPathFor(saved.FilePath)));
        Assert.True(File.Exists(saved.PreviewPath));

        var reopened = editor.Open(saved.FilePath);
        Assert.Equal("TC_BC7", reopened.Properties.Compression);
        Assert.Equal("TF_NEAREST", reopened.Properties.Filter);
        Assert.Equal("TMGS_NO_MIPMAPS", reopened.Properties.MipGenSettings);
        Assert.Equal("TEXTUREGROUP_WEAPON", reopened.Properties.TextureGroup);
        Assert.False(reopened.Properties.Srgb);
        Assert.Equal(2, reopened.Properties.LodBias);
        Assert.True(reopened.Properties.NeverStream);

        // Replacement image: 4x4 blue PNG replaces the saved TGA and keeps the edited properties.
        var replacement = WritePng(Path.Combine(temp.Root, "T_Blue.png"), 4, 4, MagickColors.Blue);
        var replaceProps = reopened.Properties.Clone();
        replaceProps.Width = 4;
        replaceProps.Height = 4;
        replaceProps.TextureFormat = "PNG";
        var replaced = editor.Save(reopened, replaceProps, replacement);
        Assert.EndsWith(".png", replaced.FilePath, StringComparison.OrdinalIgnoreCase);
        Assert.Equal(4, replaced.PixelWidth);
        Assert.Equal(4, replaced.PixelHeight);
        Assert.Equal("TC_BC7", replaced.Properties.Compression);
    }

    [Fact]
    public void RawAssetEditor_Sound_ReadsWaveformDurationAndPersistsEditsAndReplacement()
    {
        using var temp = new TempDir("raw-sound");
        var source = WriteWav(Path.Combine(temp.Root, "S_Test.wav"), 0.5);
        var editor = new RawAssetEditor(Path.Combine(temp.Root, "previews"));

        var document = editor.Open(source);
        Assert.Equal(RawAssetKind.Sound, document.Kind);
        Assert.Equal("/Game/OnyxCooked/Sounds/S_Test", document.ContentPath);
        Assert.InRange(document.DurationSeconds, 0.49, 0.51);
        Assert.Equal(8000, document.SampleRate);
        Assert.Equal(1, document.Channels);
        Assert.Equal(16, document.BitsPerSample);
        Assert.Equal(128, document.Waveform.Count);
        Assert.Contains(document.Waveform, value => value > 0.2f);
        var waveform = RawAssetUi.ToWaveformText(document.Waveform, 48);
        Assert.Equal(48, waveform.Length);
        Assert.Contains(waveform, character => "▁▂▃▄▅▆▇█".Contains(character));

        var properties = document.Properties.Clone();
        properties.Volume = 0.65;
        properties.Pitch = 1.25;
        properties.Looping = true;
        properties.LoadingBehavior = "LOAD_ON_DEMAND";
        var saved = editor.Save(document, properties);
        Assert.True(File.Exists(saved.SidecarPath));
        var reopened = editor.Open(source);
        Assert.Equal(0.65, reopened.Properties.Volume!.Value, 3);
        Assert.Equal(1.25, reopened.Properties.Pitch!.Value, 3);
        Assert.True(reopened.Properties.Looping);
        Assert.Equal("LOAD_ON_DEMAND", reopened.Properties.LoadingBehavior);

        var replacement = WriteWav(Path.Combine(temp.Root, "S_Short.wav"), 0.25, 220);
        var replaceProps = reopened.Properties.Clone();
        replaceProps.Volume = 0.8;
        var replaced = editor.Save(reopened, replaceProps, replacement);
        Assert.InRange(replaced.DurationSeconds, 0.24, 0.26);
        Assert.Equal(0.8, replaced.Properties.Volume!.Value, 3);
        Assert.True(File.Exists(source + ".onyxraw.bak"));
    }

    [Fact]
    public void RawAssetEditor_Mesh_ParsesObjStatsAndSavesProperties()
    {
        using var temp = new TempDir("raw-mesh");
        var source = WriteObj(Path.Combine(temp.Root, "SM_Quad.obj"));
        var editor = new RawAssetEditor(Path.Combine(temp.Root, "previews"));

        var document = editor.Open(source);
        Assert.Equal(RawAssetKind.Mesh, document.Kind);
        Assert.Equal(4, document.VertexCount);
        Assert.Equal(2, document.TriangleCount);
        Assert.Contains("MatA", document.Materials);
        Assert.Contains("X 0..1", document.BoundsText);
        Assert.Equal("/Game/OnyxCooked/Meshes/SM_Quad", document.ContentPath);

        var properties = document.Properties.Clone();
        properties.ImportScale = 2.5;
        properties.Collision = "UseSimpleAsComplex";
        properties.CombineMeshes = false;
        properties.ImportMaterials = false;
        properties.GenerateLightmapUvs = false;
        var saved = editor.Save(document, properties);
        var reopened = editor.Open(saved.FilePath);
        Assert.Equal(2.5, reopened.Properties.ImportScale!.Value, 3);
        Assert.Equal("UseSimpleAsComplex", reopened.Properties.Collision);
        Assert.False(reopened.Properties.CombineMeshes);
        Assert.False(reopened.Properties.ImportMaterials);
        Assert.False(reopened.Properties.GenerateLightmapUvs);
    }

    [Fact]
    public void RawImportScriptBuilder_GeneratesUnrealPythonWithEditorProperties()
    {
        var texture = new RawImportItem(
            "T_Test",
            RawAssetKind.Texture,
            "/Game/OnyxCooked/Textures/T_Test",
            @"C:\stage\T_Test.png",
            new RawAssetProperties
            {
                Compression = "TC_BC7",
                Filter = "TF_NEAREST",
                MipGenSettings = "TMGS_NO_MIPMAPS",
                TextureGroup = "TEXTUREGROUP_WEAPON",
                Srgb = false,
                NeverStream = true,
            });
        var sound = new RawImportItem(
            "S_Test",
            RawAssetKind.Sound,
            "/Game/OnyxCooked/Sounds/S_Test",
            @"C:\stage\S_Test.wav",
            new RawAssetProperties { Volume = 0.5, Pitch = 1.25, Looping = true, LoadingBehavior = "LOAD_ON_DEMAND" });
        var mesh = new RawImportItem(
            "SK_Test",
            RawAssetKind.Mesh,
            "/Game/OnyxCooked/Meshes/SK_Test",
            @"C:\stage\SK_Test.fbx",
            new RawAssetProperties { ImportScale = 0.5, CombineMeshes = false, GenerateLightmapUvs = false, Collision = "UseSimpleAsComplex" },
            Skeletal: true);

        var script = RawImportScriptBuilder.Build([texture, sound, mesh]);

        Assert.Contains("import unreal", script);
        Assert.Contains("unreal.AssetImportTask()", script);
        Assert.Contains("PythonScriptCommandlet", script);
        Assert.Contains("/Game/OnyxCooked/Textures/T_Test", script);
        Assert.Contains("/Game/OnyxCooked/Sounds/S_Test", script);
        Assert.Contains("/Game/OnyxCooked/Meshes/SK_Test", script);
        Assert.Contains("TC_BC7", script);
        Assert.Contains("TF_NEAREST", script);
        Assert.Contains("TMGS_NO_MIPMAPS", script);
        Assert.Contains("TEXTUREGROUP_WEAPON", script);
        Assert.Contains("\\\"kind\\\":\\\"Texture\\\"", script);
        Assert.Contains("\\\"looping\\\":true", script);
        Assert.Contains("ONYX_IMPORT_DONE", script);
        // Real UE4.26 Python property names and enum resolvers (case-insensitive for TC_ / TEXTUREGROUP_ tokens).
        Assert.Contains("'compression_settings'", script);
        Assert.Contains("'lod_group'", script);
        Assert.Contains("'mip_gen_settings'", script);
        Assert.Contains("'filter'", script);
        Assert.Contains("TextureCompressionSettings", script);
        Assert.Contains("TextureGroup", script);
        Assert.Contains("SoundWaveLoadingBehavior", script);
        Assert.Contains("'loading_behavior'", script);
        Assert.Contains("static_mesh_import_data", script);
        Assert.Contains("'combine_meshes'", script);
        Assert.Contains("'generate_lightmap_u_vs'", script);
        Assert.Contains("CollisionTraceFlag", script);
        Assert.Contains("'body_setup'", script);
        Assert.Contains("import_as_skeletal", script);
        Assert.Contains("FBXIT_SKELETAL_MESH", script);
        Assert.Contains("Editor properties were not applied", script);
        Assert.DoesNotContain("sound_compression_quality", script);
        Assert.DoesNotContain("apply_common", script);
    }

    [Fact]
    public void RawAssetEditor_JpgAndTga_DeriveFormatFromExtensionAndKeepItOnSave()
    {
        using var temp = new TempDir("raw-formats");
        var editor = new RawAssetEditor(Path.Combine(temp.Root, "previews"));
        var jpg = Path.Combine(temp.Root, "T_Photo.jpg");
        using (var image = new MagickImage(MagickColors.Orange, 12, 8))
        {
            image.Format = MagickFormat.Jpeg;
            image.Write(jpg);
        }

        var jpgDocument = editor.Open(jpg);
        Assert.Equal("JPG", jpgDocument.Properties.TextureFormat);
        var jpgSaved = editor.Save(jpgDocument, jpgDocument.Properties.Clone());
        Assert.Equal(jpg, jpgSaved.FilePath);
        Assert.Equal("JPG", jpgSaved.Properties.TextureFormat);
        Assert.True(File.Exists(jpg));
        Assert.Equal("JPG", editor.Open(jpg).Properties.TextureFormat);

        var tga = Path.Combine(temp.Root, "T_Icon.tga");
        using (var image = new MagickImage(MagickColors.Teal, 10, 10))
        {
            image.Format = MagickFormat.Tga;
            image.Write(tga);
        }

        var tgaDocument = editor.Open(tga);
        Assert.Equal("TGA", tgaDocument.Properties.TextureFormat);
        var tgaSaved = editor.Save(tgaDocument, tgaDocument.Properties.Clone());
        Assert.Equal(tga, tgaSaved.FilePath);
        Assert.Equal("TGA", tgaSaved.Properties.TextureFormat);
        Assert.False(File.Exists(Path.Combine(temp.Root, "T_Icon.png")));
    }

    [Fact]
    public async Task RawCookPipeline_PsaFile_IsRejectedWithClearMessage()
    {
        using var temp = new TempDir("raw-psa");
        var raw = Path.Combine(temp.Root, "raw");
        Directory.CreateDirectory(raw);
        File.WriteAllBytes(Path.Combine(raw, "A_Run.psa"), [1, 2, 3]);
        var project = Path.Combine(temp.Root, "proj");
        Directory.CreateDirectory(Path.Combine(project, "Content"));
        var uproject = Path.Combine(project, "Game.uproject");
        File.WriteAllText(uproject, "{}");
        var editor = Path.Combine(temp.Root, "UnrealEditor-Cmd.exe");
        File.WriteAllText(editor, "stub");
        Assert.False(RawAssetEditor.IsSupportedAssetFile(Path.Combine(raw, "A_Run.psa")));

        var pipeline = new RawAssetCookPipeline(new FakeProcessRunner(), (request, _, _) => Task.FromResult(FakeCookResult(request.StagingRoot!, [])));
        var exception = await Assert.ThrowsAsync<InvalidOperationException>(() => pipeline.RunAsync(new RawCookRequest
        {
            RawAssetsFolder = raw,
            EditorPath = editor,
            ProjectPath = uproject,
            StagingRoot = Path.Combine(temp.Root, "staging"),
            ModName = "Psa",
        }));
        Assert.Contains("PSA animation files are not supported", exception.Message);
        Assert.Contains("UFMT", exception.Message);
    }

    [Fact]
    public void RawAssetUi_ResolveRetocOutputPath_AppendsUtocForFoldersAndDefaults()
    {
        var staging = Path.Combine(Path.GetTempPath(), "onyx-staging");
        Assert.Equal(Path.Combine(staging, "RetocOut", "MyRaw.utoc"), RawAssetUi.ResolveRetocOutputPath(null, staging, "MyRaw_P", forZen: true));
        Assert.Equal(Path.Combine(staging, "RetocOut", "MyRaw.utoc"), RawAssetUi.ResolveRetocOutputPath("  ", staging, "MyRaw_P", forZen: true));
        Assert.Equal(Path.Combine(staging, "OutDir", "MyRaw.utoc"), RawAssetUi.ResolveRetocOutputPath(Path.Combine(staging, "OutDir"), staging, "MyRaw_P", forZen: true));
        Assert.Equal(Path.Combine(staging, "explicit.utoc"), RawAssetUi.ResolveRetocOutputPath(Path.Combine(staging, "explicit.utoc"), staging, "MyRaw_P", forZen: true));
        Assert.Equal(Path.Combine(staging, "OutDir"), RawAssetUi.ResolveRetocOutputPath(Path.Combine(staging, "OutDir"), staging, "MyRaw_P", forZen: false));
    }

    [Fact]
    public void IoStorePackService_BuildToZenArguments_PassesSelectedVersion()
    {
        var args = IoStorePackService.BuildToZenArguments("stage", "out.utoc", "UE5_1");
        Assert.Equal(["to-zen", "--version", "UE5_1", "stage", "out.utoc"], args);
        var fallback = IoStorePackService.BuildToZenArguments("stage", "out.utoc", null);
        Assert.Equal(["to-zen", "--version", "UE4_26", "stage", "out.utoc"], fallback);
    }

    private sealed class FakeProcessRunner : IUnrealCookProcessRunner
    {
        public List<(string Executable, IReadOnlyList<string> Arguments, string WorkingDirectory)> Calls { get; } = [];

        public Func<string, IReadOnlyList<string>, UnrealCookProcessResult?>? Handler { get; set; }

        public async Task<UnrealCookProcessResult> RunAsync(
            string executablePath,
            IReadOnlyList<string> arguments,
            string workingDirectory,
            TimeSpan timeout,
            IProgress<string>? output,
            CancellationToken cancellationToken)
        {
            Calls.Add((executablePath, arguments.ToList(), workingDirectory));
            cancellationToken.ThrowIfCancellationRequested();
            var result = Handler?.Invoke(executablePath, arguments);
            if (result is not null)
            {
                return result;
            }

            await Task.Yield();
            cancellationToken.ThrowIfCancellationRequested();
            return new UnrealCookProcessResult(0, "ok", string.Empty, false, false, TimeSpan.FromMilliseconds(5), ["ok"]);
        }
    }

    private static UnrealCookResult FakeCookResult(string stagingRoot, IEnumerable<string> contentRelativeBases)
    {
        var staging = Path.Combine(stagingRoot, "fake-cook-work", "Staging");
        var content = Path.Combine(staging, "FortniteGame", "Content");
        foreach (var relativeBase in contentRelativeBases)
        {
            var stem = Path.Combine(content, relativeBase.Replace('/', Path.DirectorySeparatorChar));
            Directory.CreateDirectory(Path.GetDirectoryName(stem)!);
            File.WriteAllBytes(stem + ".uasset", [1, 2, 3, 4]);
            File.WriteAllBytes(stem + ".uexp", [5, 6, 7]);
        }

        var work = Path.Combine(stagingRoot, "fake-cook-work");
        var output = Path.Combine(work, "Output");
        Directory.CreateDirectory(output);
        var pak = Path.Combine(output, "OnyxRawCook_P.pak");
        File.WriteAllBytes(pak, [1]);
        var package = new WeaponModResult(
            "OnyxRawCook", "OnyxRawCook_P", work, staging, Path.Combine(work, "Backup"), output,
            pak, null, null, [pak], Path.Combine(work, "manifest.json"), [], [], [], WeaponContainerOutput.ClassicPak);
        return new UnrealCookResult(
            "FakeEditor.exe", "Game.uproject", content, staging, output, Path.Combine(work, "cook.log"),
            "FakeEditor.exe Game.uproject -run=Cook", 0, TimeSpan.FromSeconds(1), package, null, ["cook staged"], []);
    }

    private sealed record CookFixture(string Root, string RawFolder, string Project, string Editor, string Blender, string Staging, FakeProcessRunner Runner);

    private static CookFixture CreateCookFixture(string label)
    {
        var root = Path.Combine(Path.GetTempPath(), "onyx-raw-tests", label + "_" + Guid.NewGuid().ToString("N"));
        var raw = Path.Combine(root, "RawAssets");
        var projectDir = Path.Combine(root, "Game");
        Directory.CreateDirectory(Path.Combine(projectDir, "Content"));
        var project = Path.Combine(projectDir, "Game.uproject");
        File.WriteAllText(project, "{}");
        var editor = Path.Combine(root, "UnrealEditor-Cmd.exe");
        File.WriteAllText(editor, "fake");
        var blender = Path.Combine(root, "blender.exe");
        File.WriteAllText(blender, "fake");
        var staging = Path.Combine(root, "cook");
        Directory.CreateDirectory(raw);
        return new CookFixture(root, raw, project, editor, blender, staging, new FakeProcessRunner());
    }

    [Fact]
    public async Task RawCookPipeline_RunsValidatePrepareImportCookCollect_AndRegistersLibrary()
    {
        var fixture = CreateCookFixture("pipeline");
        try
        {
            WritePng(Path.Combine(fixture.RawFolder, "T_Test.png"), 8, 8, MagickColors.Green);
            WriteWav(Path.Combine(fixture.RawFolder, "S_Test.wav"), 0.2);
            var progress = new List<RawCookProgress>();
            var pipeline = new RawAssetCookPipeline(
                fixture.Runner,
                (request, _, _) => Task.FromResult(FakeCookResult(request.StagingRoot!, ["OnyxCooked/Textures/T_Test", "OnyxCooked/Sounds/S_Test"])));
            var request = new RawCookRequest
            {
                RawAssetsFolder = fixture.RawFolder,
                EditorPath = fixture.Editor,
                ProjectPath = fixture.Project,
                BlenderPath = fixture.Blender,
                StagingRoot = fixture.Staging,
                ModName = "Unit Cook",
            };

            var result = await pipeline.RunAsync(request, new InlineProgress<RawCookProgress>(progress.Add));

            Assert.Equal("Unit_Cook", result.ModName);
            var pipelineCall = Assert.Single(fixture.Runner.Calls);
            Assert.Equal(fixture.Editor, pipelineCall.Executable);
            Assert.Contains(fixture.Project, pipelineCall.Arguments);
            Assert.Contains("-run=PythonScriptCommandlet", pipelineCall.Arguments);
            Assert.Contains("-NullRHI", pipelineCall.Arguments);
            var scriptArgument = pipelineCall.Arguments.Single(argument => argument.StartsWith("-script=", StringComparison.Ordinal));
            var scriptPath = scriptArgument["-script=".Length..];
            Assert.True(File.Exists(scriptPath));
            Assert.Contains("/Game/OnyxCooked/Textures/T_Test", File.ReadAllText(scriptPath));
            Assert.Contains("-run=Cook", result.Cook.CommandLine);

            Assert.Equal(2, result.Assets.Count);
            var texture = result.Assets.Single(asset => asset.AssetName == "T_Test");
            Assert.Equal("Texture", texture.Kind);
            Assert.Equal("/Game/OnyxCooked/Textures/T_Test", texture.ContentPath);
            Assert.Equal("OnyxCooked/Textures/T_Test", texture.ContentRelativeBase);
            Assert.Contains("OnyxCooked/Textures/T_Test.uasset", texture.Files);
            Assert.Contains("OnyxCooked/Textures/T_Test.uexp", texture.Files);
            Assert.True(texture.IsValid);
            Assert.True(File.Exists(Path.Combine(texture.LibraryRoot, "OnyxCooked", "Textures", "T_Test.uasset")));
            Assert.True(File.Exists(result.LibraryManifestPath));

            var library = RawCookedLibraryStore.Load(fixture.Staging);
            Assert.Equal(2, library.Count);
            Assert.Contains(library, asset => asset.AssetName == "S_Test" && asset.Kind == "Sound");
            Assert.True(File.Exists(RawCookedLibraryStore.GetManifestPath(fixture.Staging)));
            Assert.Contains(RawCookedLibraryStore.Load(fixture.Staging), asset => asset.Id == texture.Id);

            var states = result.Steps.ToDictionary(step => step.Id, step => step.State);
            Assert.Equal(RawCookStepState.Succeeded, states[RawAssetCookPipeline.StepValidate]);
            Assert.Equal(RawCookStepState.Succeeded, states[RawAssetCookPipeline.StepPrepare]);
            Assert.Equal(RawCookStepState.Skipped, states[RawAssetCookPipeline.StepBlender]);
            Assert.Equal(RawCookStepState.Succeeded, states[RawAssetCookPipeline.StepImport]);
            Assert.Equal(RawCookStepState.Succeeded, states[RawAssetCookPipeline.StepCook]);
            Assert.Equal(RawCookStepState.Succeeded, states[RawAssetCookPipeline.StepCollect]);
            Assert.Equal(100, progress[^1].Percent);
            Assert.Equal(RawCookStepState.Succeeded, progress[^1].State);
            Assert.Contains(progress, value => value.StepId == RawAssetCookPipeline.StepImport && value.State == RawCookStepState.Running);
        }
        finally
        {
            TryDelete(fixture.Root);
        }
    }

    [Fact]
    public async Task RawCookPipeline_PskMesh_UsesBlenderAndImportsConvertedFbx()
    {
        var fixture = CreateCookFixture("pipeline-psk");
        try
        {
            File.WriteAllBytes(Path.Combine(fixture.RawFolder, "SK_Test.psk"), [1, 2, 3]);
            fixture.Runner.Handler = (executable, arguments) =>
            {
                if (executable == fixture.Blender && arguments.Count >= 2)
                {
                    File.WriteAllBytes(arguments[^1], [9, 9, 9]);
                }

                return null;
            };
            var pipeline = new RawAssetCookPipeline(
                fixture.Runner,
                (request, _, _) => Task.FromResult(FakeCookResult(request.StagingRoot!, ["OnyxCooked/Meshes/SK_Test"])));

            var result = await pipeline.RunAsync(new RawCookRequest
            {
                RawAssetsFolder = fixture.RawFolder,
                EditorPath = fixture.Editor,
                ProjectPath = fixture.Project,
                BlenderPath = fixture.Blender,
                StagingRoot = fixture.Staging,
                ModName = "PskCook",
            });

            Assert.Equal(2, fixture.Runner.Calls.Count);
            var blenderCall = fixture.Runner.Calls[0];
            Assert.Equal(fixture.Blender, blenderCall.Executable);
            Assert.Contains("--background", blenderCall.Arguments);
            Assert.Contains("--python", blenderCall.Arguments);
            Assert.Contains("--", blenderCall.Arguments);
            var importCall = fixture.Runner.Calls[1];
            var scriptPath = importCall.Arguments.Single(argument => argument.StartsWith("-script=", StringComparison.Ordinal))["-script=".Length..];
            var script = File.ReadAllText(scriptPath);
            Assert.Contains("SK_Test.fbx", script);
            Assert.Contains("/Game/OnyxCooked/Meshes/SK_Test", script);
            Assert.Contains("\\\"skeletal\\\":true", script);
            Assert.Equal(RawCookStepState.Succeeded, result.Steps.Single(step => step.Id == RawAssetCookPipeline.StepBlender).State);
            Assert.Equal("Mesh", Assert.Single(result.Assets).Kind);
        }
        finally
        {
            TryDelete(fixture.Root);
        }
    }

    [Fact]
    public async Task RawCookPipeline_ValidationFailure_ReportsFailedStepAndWritesNoWorkFolder()
    {
        var fixture = CreateCookFixture("pipeline-invalid");
        try
        {
            WritePng(Path.Combine(fixture.RawFolder, "T_Test.png"), 4, 4, MagickColors.White);
            var progress = new List<RawCookProgress>();
            var pipeline = new RawAssetCookPipeline(fixture.Runner, (_, _, _) => throw new InvalidOperationException("Cook must not run."));

            var exception = await Assert.ThrowsAsync<InvalidOperationException>(() => pipeline.RunAsync(new RawCookRequest
            {
                RawAssetsFolder = fixture.RawFolder,
                EditorPath = Path.Combine(fixture.Root, "missing-editor.exe"),
                ProjectPath = fixture.Project,
                StagingRoot = fixture.Staging,
            }, new InlineProgress<RawCookProgress>(progress.Add)));

            Assert.Contains("Unreal Editor", exception.Message);
            Assert.Empty(fixture.Runner.Calls);
            Assert.False(Directory.Exists(Path.Combine(fixture.Staging, "RawCook")));
            Assert.Contains(progress, value => value.StepId == RawAssetCookPipeline.StepValidate && value.State == RawCookStepState.Failed);
        }
        finally
        {
            TryDelete(fixture.Root);
        }
    }

    [Fact]
    public async Task RawCookPipeline_CancellationDuringImport_MarksStepCanceledAndRethrows()
    {
        var fixture = CreateCookFixture("pipeline-cancel");
        try
        {
            WritePng(Path.Combine(fixture.RawFolder, "T_Test.png"), 4, 4, MagickColors.White);
            using var cts = new CancellationTokenSource();
            var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            fixture.Runner.Handler = (_, _) => null;
            var pipeline = new RawAssetCookPipeline(new BlockingRunner(started), (_, _, _) => throw new InvalidOperationException("Cook must not run."));
            var progress = new List<RawCookProgress>();
            var run = pipeline.RunAsync(new RawCookRequest
            {
                RawAssetsFolder = fixture.RawFolder,
                EditorPath = fixture.Editor,
                ProjectPath = fixture.Project,
                StagingRoot = fixture.Staging,
            }, new InlineProgress<RawCookProgress>(progress.Add), cts.Token);

            await started.Task.WaitAsync(TimeSpan.FromSeconds(10));
            cts.Cancel();
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() => run);
            Assert.Contains(progress, value => value.StepId == RawAssetCookPipeline.StepImport && value.State == RawCookStepState.Canceled);
            Assert.Contains(progress, value => value.Message.Contains("canceled", StringComparison.OrdinalIgnoreCase));
        }
        finally
        {
            TryDelete(fixture.Root);
        }
    }

    private sealed class BlockingRunner : IUnrealCookProcessRunner
    {
        private readonly TaskCompletionSource _started;

        public BlockingRunner(TaskCompletionSource started) => _started = started;

        public async Task<UnrealCookProcessResult> RunAsync(
            string executablePath,
            IReadOnlyList<string> arguments,
            string workingDirectory,
            TimeSpan timeout,
            IProgress<string>? output,
            CancellationToken cancellationToken)
        {
            _started.TrySetResult();
            await Task.Delay(Timeout.Infinite, cancellationToken);
            throw new InvalidOperationException("unreachable");
        }
    }

    [Fact]
    public void RawAssetInsertion_MergesCookedAssetIntoItemModStagingManifestAndPak()
    {
        using var temp = new TempDir("raw-insert");
        var fixture = WeaponFixtureSet.Generate(Path.Combine(temp.Root, "source"), false);
        var scan = new WeaponAssetReader().Scan(Path.Combine(fixture.Root, "FortniteGame", "Content"));
        var rifle = scan.Weapons.Single(weapon => weapon.Id == WeaponFixtureSet.RifleStem);

        var libraryRoot = Path.Combine(temp.Root, "library", "packages", "OnyxCooked_Textures_T_Rock");
        var uasset = Path.Combine(libraryRoot, "OnyxCooked", "Textures", "T_Rock.uasset");
        var uexp = Path.Combine(libraryRoot, "OnyxCooked", "Textures", "T_Rock.uexp");
        Directory.CreateDirectory(Path.GetDirectoryName(uasset)!);
        File.WriteAllBytes(uasset, [10, 20, 30]);
        File.WriteAllBytes(uexp, [40, 50]);
        var cooked = new RawCookedAsset
        {
            Id = "OnyxCooked_Textures_T_Rock",
            AssetName = "T_Rock",
            Kind = "Texture",
            ContentPath = "/Game/OnyxCooked/Textures/T_Rock",
            ContentRelativeBase = "OnyxCooked/Textures/T_Rock",
            SourcePath = Path.Combine(temp.Root, "T_Rock.png"),
            LibraryRoot = libraryRoot,
            Files = ["OnyxCooked/Textures/T_Rock.uasset", "OnyxCooked/Textures/T_Rock.uexp"],
            CookedUtc = DateTimeOffset.UtcNow,
        };
        Assert.True(cooked.IsValid);
        RawCookedLibraryStore.Merge(Path.Combine(temp.Root, "cook"), [cooked]);
        var loaded = Assert.Single(RawCookedLibraryStore.Load(Path.Combine(temp.Root, "cook")));

        var change = WeaponModPlanner.PrepareChange(rifle, new WeaponPropertyEdit(WeaponRoles.Weapon, "Rarity", "Legendary"));
        var result = new WeaponModBuilder().Build(new WeaponModRequest
        {
            Target = rifle,
            Mode = WeaponReplaceMode.EditProperties,
            Changes = [change],
            ModName = "RawMergedMod",
            WorkspaceRoot = Path.Combine(temp.Root, "mods"),
            RawAssets =
            [
                new RawAssetInsertion
                {
                    Id = loaded.Id,
                    AssetName = loaded.AssetName,
                    Kind = loaded.Kind,
                    ContentPath = loaded.ContentPath,
                    LibraryRoot = loaded.LibraryRoot,
                    Files = loaded.Files,
                },
            ],
        });

        Assert.Contains(result.Changes, item => item.AssetRole == "RawAsset" && item.AssetRoleLabel == "Raw asset" && item.NewRaw == "/Game/OnyxCooked/Textures/T_Rock");
        Assert.Contains(result.Verification, line => line.Contains("Cooked raw asset merged", StringComparison.Ordinal) && line.Contains("T_Rock", StringComparison.Ordinal));
        var stagedUasset = Path.Combine(result.StagingDirectory, "FortniteGame", "Content", "OnyxCooked", "Textures", "T_Rock.uasset");
        var stagedUexp = Path.Combine(result.StagingDirectory, "FortniteGame", "Content", "OnyxCooked", "Textures", "T_Rock.uexp");
        Assert.True(File.Exists(stagedUasset));
        Assert.True(File.Exists(stagedUexp));
        Assert.Equal([10, 20, 30], File.ReadAllBytes(stagedUasset));

        var pakEntries = new PakToolService(autoDetect: false, repak: null).ListPak(result.PakPath!);
        Assert.Contains("FortniteGame/Content/OnyxCooked/Textures/T_Rock.uasset", pakEntries);
        Assert.Contains("FortniteGame/Content/OnyxCooked/Textures/T_Rock.uexp", pakEntries);

        using var manifest = JsonDocument.Parse(File.ReadAllText(result.ManifestPath));
        var inserted = manifest.RootElement.GetProperty("insertedRawAssets");
        Assert.Equal(1, inserted.GetArrayLength());
        Assert.Equal("T_Rock", inserted[0].GetProperty("assetName").GetString());
        Assert.Equal("/Game/OnyxCooked/Textures/T_Rock", inserted[0].GetProperty("contentPath").GetString());
        Assert.Equal(2, inserted[0].GetProperty("files").GetArrayLength());
        Assert.NotEmpty(inserted[0].GetProperty("files")[0].GetProperty("sha256").GetString()!);
    }

    [Fact]
    public void RawAssetInsertion_MissingLibraryFile_FailsCleanlyWithoutOutput()
    {
        using var temp = new TempDir("raw-insert-missing");
        var fixture = WeaponFixtureSet.Generate(Path.Combine(temp.Root, "source"), false);
        var scan = new WeaponAssetReader().Scan(Path.Combine(fixture.Root, "FortniteGame", "Content"));
        var rifle = scan.Weapons.Single(weapon => weapon.Id == WeaponFixtureSet.RifleStem);
        var change = WeaponModPlanner.PrepareChange(rifle, new WeaponPropertyEdit(WeaponRoles.Weapon, "Rarity", "Legendary"));

        var exception = Assert.Throws<DirectoryNotFoundException>(() => new WeaponModBuilder().Build(new WeaponModRequest
        {
            Target = rifle,
            Mode = WeaponReplaceMode.EditProperties,
            Changes = [change],
            ModName = "BrokenRawMod",
            WorkspaceRoot = Path.Combine(temp.Root, "mods"),
            RawAssets =
            [
                new RawAssetInsertion
                {
                    Id = "gone",
                    AssetName = "T_Gone",
                    Kind = "Texture",
                    ContentPath = "/Game/OnyxCooked/Textures/T_Gone",
                    LibraryRoot = Path.Combine(temp.Root, "missing-library"),
                    Files = ["OnyxCooked/Textures/T_Gone.uasset"],
                },
            ],
        }));

        Assert.Contains("no longer in the raw library", exception.Message);
        Assert.Empty(Directory.EnumerateFiles(Path.Combine(temp.Root, "mods"), "*.pak", SearchOption.AllDirectories));
    }

    [Fact]
    public void RetocEngine_ClassicPakPackUnpackInspect_WorksNativelyWithoutRetoc()
    {
        using var temp = new TempDir("retoc-native");
        var staging = Path.Combine(temp.Root, "Staging");
        var asset = Path.Combine(staging, "FortniteGame", "Content", "OnyxCooked", "Textures", "T_Test.uasset");
        Directory.CreateDirectory(Path.GetDirectoryName(asset)!);
        File.WriteAllBytes(asset, [7, 8, 9, 10]);
        File.WriteAllText(Path.Combine(staging, "FortniteGame", "Content", "OnyxCooked", "Textures", "T_Test.uexp"), "payload");
        var engine = new RetocEngine(retocPath: null, repakPath: null, autoDetect: false);
        Assert.Null(engine.ExternalRetocPath);
        var progress = new List<RetocProgress>();

        var pack = engine.Pack(new RetocPackRequest
        {
            StagingDirectory = staging,
            OutputDirectory = Path.Combine(temp.Root, "out"),
            PakBaseName = "NativeTest",
        }, new InlineProgress<RetocProgress>(progress.Add));

        Assert.Equal(RetocExecutionMode.Native, pack.Mode);
        Assert.Contains("no retoc needed", pack.Message);
        Assert.Single(pack.OutputFiles);
        Assert.EndsWith("NativeTest_P.pak", pack.OutputFiles[0], StringComparison.OrdinalIgnoreCase);
        Assert.True(File.Exists(pack.OutputFiles[0]));
        Assert.Contains(progress, value => value.Mode == RetocExecutionMode.Native && value.Percent == 100);

        var unpackDir = Path.Combine(temp.Root, "unpacked");
        var unpack = engine.Unpack(pack.OutputFiles[0], unpackDir);
        Assert.Equal(RetocExecutionMode.Native, unpack.Mode);
        Assert.Equal(2, unpack.OutputFiles.Count);
        Assert.Equal([7, 8, 9, 10], File.ReadAllBytes(Path.Combine(unpackDir, "FortniteGame", "Content", "OnyxCooked", "Textures", "T_Test.uasset")));
        Assert.Equal("payload", File.ReadAllText(Path.Combine(unpackDir, "FortniteGame", "Content", "OnyxCooked", "Textures", "T_Test.uexp")));

        var inspect = engine.Inspect(pack.OutputFiles[0]);
        Assert.Equal(RetocExecutionMode.Native, inspect.Mode);
        Assert.Contains("2 file(s)", inspect.Message);
        Assert.Contains(inspect.Verification, line => line.Contains("T_Test.uasset", StringComparison.Ordinal));

        var legacy = engine.ToLegacy(pack.OutputFiles[0], Path.Combine(temp.Root, "legacy"));
        Assert.Equal(RetocExecutionMode.Native, legacy.Mode);
        Assert.Equal(2, legacy.OutputFiles.Count);
    }

    [Fact]
    public void RetocEngine_IoStoreWithoutRetoc_FailsWithExactDownloadHint()
    {
        using var temp = new TempDir("retoc-missing");
        var utoc = Path.Combine(temp.Root, "Fake.utoc");
        File.WriteAllBytes(utoc, [1, 2, 3]);
        var engine = new RetocEngine(retocPath: null, repakPath: null, autoDetect: false);
        Assert.False(engine.ExternalRetocAvailable);
        Assert.Contains("Native classic .pak pack/unpack", engine.CapabilitySummary);

        var unpack = Assert.Throws<InvalidOperationException>(() => engine.Unpack(utoc, Path.Combine(temp.Root, "out")));
        Assert.Contains("retoc was not found", unpack.Message);
        Assert.Contains("https://github.com/trumank/retoc/releases", unpack.Message);
        Assert.Contains("Classic .pak", unpack.Message);

        var toZen = Assert.Throws<InvalidOperationException>(() => engine.ToZen(Path.Combine(temp.Root), Path.Combine(temp.Root, "out.utoc")));
        Assert.Contains("retoc was not found", toZen.Message);
        Assert.Contains("https://github.com/trumank/retoc/releases", toZen.Message);

        var toLegacy = Assert.Throws<InvalidOperationException>(() => engine.ToLegacy(utoc, Path.Combine(temp.Root, "legacy")));
        Assert.Contains("retoc was not found", toLegacy.Message);

        var pack = Assert.Throws<InvalidOperationException>(() => engine.Pack(new RetocPackRequest
        {
            StagingDirectory = temp.Root,
            OutputDirectory = Path.Combine(temp.Root, "out"),
            PakBaseName = "IoStoreTest",
            ContainerOutput = WeaponContainerOutput.IoStore,
        }));
        Assert.Contains("retoc was not found", pack.Message);
        Assert.Contains("classic .pak", pack.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void WorkspaceTabs_MapAllWorkspacesToTwoMainTabs()
    {
        Assert.Equal(MainTab.ItemModding, WorkspaceTabs.TabForWorkspace(WorkspaceTabs.WorkspaceLibrary));
        Assert.Equal(MainTab.ItemModding, WorkspaceTabs.TabForWorkspace(WorkspaceTabs.WorkspaceItemStudio));
        Assert.Equal(MainTab.ItemModding, WorkspaceTabs.TabForWorkspace(WorkspaceTabs.WorkspaceUAsset));
        Assert.Equal(MainTab.RawCooking, WorkspaceTabs.TabForWorkspace(WorkspaceTabs.WorkspaceRawCooking));
        Assert.Equal(MainTab.ItemModding, WorkspaceTabs.TabForWorkspace(null));

        Assert.Equal(WorkspaceTabs.WorkspaceItemStudio, WorkspaceTabs.LastItemWorkspace(WorkspaceTabs.WorkspaceItemStudio));
        Assert.Equal(WorkspaceTabs.WorkspaceLibrary, WorkspaceTabs.LastItemWorkspace(WorkspaceTabs.WorkspaceRawCooking));
        Assert.Equal("RAW ASSETS · COOKING", WorkspaceTabs.ModeLabelFor("RawCooking"));
        Assert.Equal("ITEM MODDING · ITEM STUDIO", WorkspaceTabs.ModeLabelFor("ItemStudio"));
        Assert.Equal("ITEM MODDING · UASSET WORKBENCH", WorkspaceTabs.ModeLabelFor("UAsset"));
        Assert.Equal("ITEM MODDING · LIBRARY", WorkspaceTabs.ModeLabelFor("Library"));
    }

    [Fact]
    public void RawAssetUi_ExposesEditorOptionsAndWaveformFormatter()
    {
        Assert.Contains("TC_BC7", RawAssetUi.TextureCompressionOptions);
        Assert.Contains("TF_NEAREST", RawAssetUi.TextureFilterOptions);
        Assert.Contains("TMGS_NO_MIPMAPS", RawAssetUi.TextureMipGenOptions);
        Assert.Contains("TEXTUREGROUP_WEAPON", RawAssetUi.TextureGroupOptions);
        Assert.Contains("PNG", RawAssetUi.TextureFormatOptions);
        Assert.Contains("LOAD_ON_DEMAND", RawAssetUi.SoundLoadingOptions);
        Assert.Contains("UseSimpleAsComplex", RawAssetUi.MeshCollisionOptions);
        Assert.DoesNotContain("NoCollision", RawAssetUi.MeshCollisionOptions);
        Assert.Equal(new string('·', 64), RawAssetUi.ToWaveformText([], 64));
        var wave = RawAssetUi.ToWaveformText([0f, 0.25f, 0.5f, 1f, 0.1f, 0f], 6);
        Assert.Equal(6, wave.Length);
        Assert.Contains("█", wave);
        Assert.Equal("1:05.0", RawAssetUi.FormatDuration(65));
        Assert.Equal("0.500 s", RawAssetUi.FormatDuration(0.5));
    }

    [Fact]
    public void AppUi_ExposesTwoMainTabsRawEditorAndInsertControls()
    {
        var repo = TestPaths.Root;
        var xaml = File.ReadAllText(Path.Combine(repo, "src", "OnyxStudio.App", "MainWindow.xaml"));
        var codeBehind = File.ReadAllText(Path.Combine(repo, "src", "OnyxStudio.App", "MainWindow.xaml.cs"));
        var rawVm = File.ReadAllText(Path.Combine(repo, "src", "OnyxStudio.App", "ViewModels", "RawCookingViewModel.cs"));
        var itemVm = File.ReadAllText(Path.Combine(repo, "src", "OnyxStudio.App", "ViewModels", "WeaponModdingViewModel.cs"));

        foreach (var name in new[]
                 {
                     "ItemModdingToggle", "RawCookingToggle", "ItemSubNav", "RawCookingOverlay", "RawStatusBar",
                     "RawAssetsFolderBox", "RawEditorPathBox", "RawProjectPathBox", "RawBlenderPathBox", "RawAssetList",
                     "RawCookedLibraryList", "RawAddToItemModButton", "RawTexturePreview", "RawWaveformText", "RawSoundPlayer",
                     "RawPlaySoundButton", "RawStopSoundButton", "RawTextureWidthBox", "RawTextureCompressionCombo",
                     "RawTextureMipCombo", "RawSoundVolumeBox", "RawChooseReplacementButton", "RawSaveAssetButton",
                     "RawCookButton", "RawCancelCookButton", "RawCookStepsList", "RawCookLogList", "RawRetocInputBox",
                     "RawRetocOutputBox", "RawRetocPackButton", "RawRetocUnpackButton", "RawRetocToLegacyButton",
                     "RawRetocToZenButton", "RawRetocStatusText", "WeaponCookedRawAssetCombo", "WeaponInsertRawAssetButton",
                     "WeaponRefreshRawLibraryButton", "WeaponInsertedRawAssetsList", "WeaponInsertedRawAssetsSummary",
                 })
        {
            Assert.Contains($"x:Name=\"{name}\"", xaml);
        }

        foreach (var handler in new[]
                 {
                     "ItemModdingToggle_Click", "RawCookingToggle_Click", "ShowRawCookingWorkspaceAsync", "RawBrowsePath_Click",
                     "RawLoadAssets_Click", "RawAddFiles_Click", "RawRefreshLibrary_Click", "RawAddToItemMod_Click",
                     "RawChooseReplacement_Click", "RawSaveAsset_Click", "RawPlaySound_Click", "RawStopSound_Click",
                     "RawSavePaths_Click", "RawCook_Click", "RawCancelCook_Click", "RawRefreshRetoc_Click",
                     "RawRetocPack_Click", "RawRetocUnpack_Click", "RawRetocToLegacy_Click", "RawRetocToZen_Click",
                     "WeaponsInsertRawAsset_Click", "WeaponsRefreshRawLibrary_Click", "WeaponsRemoveRawAsset_Click",
                 })
        {
            Assert.Contains(handler, codeBehind);
        }

        Assert.Contains("RawAssetCookPipeline", rawVm);
        Assert.Contains("RetocEngine", rawVm);
        Assert.Contains("LoadCookedLibrary", codeBehind);
        Assert.Contains("TabForWorkspace", codeBehind);
        Assert.Contains("RawCookingOverlay.Visibility = Visibility.Visible", codeBehind);
        Assert.Contains("ItemModdingToggle.IsChecked = true", codeBehind);
        Assert.Contains("RawCookingToggle.IsChecked = false", codeBehind);
        Assert.Contains("WorkspaceRawCooking", codeBehind);
        Assert.Contains("RawAssets = InsertedRawAssets.Select", itemVm);
        Assert.Contains("AddCookedRawAsset", itemVm);
        Assert.Contains("CookedRawAssets", itemVm);
    }

    private static void TryDelete(string path)
    {
        try
        {
            if (Directory.Exists(path))
            {
                Directory.Delete(path, recursive: true);
            }
        }
        catch (IOException)
        {
        }
        catch (UnauthorizedAccessException)
        {
        }
    }

    private sealed class InlineProgress<T> : IProgress<T>
    {
        private readonly Action<T> _handler;
        public InlineProgress(Action<T> handler) => _handler = handler;
        public void Report(T value) => _handler(value);
    }
}
