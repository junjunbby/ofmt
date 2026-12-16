using ImageMagick;
using OnyxStudio.Assets;
using OnyxStudio.Core.Abstractions;
using OnyxStudio.Core.Models;

namespace OnyxStudio.Tests;

public sealed class AssetImportTests
{
    [Fact]
    public async Task ImportsObjAndAllTextureFormatsWithThumbnails()
    {
        var (catalog, service, thumbnails) = await CreateServiceAsync();
        var textureDirectory = TestPaths.Asset("texture_formats");
        var summary = await service.ImportPathsAsync(
        [
            TestPaths.Asset("cube_textured", "cube_textured.obj"),
            Path.Combine(textureDirectory, "sample.png"),
            Path.Combine(textureDirectory, "sample.tga"),
            Path.Combine(textureDirectory, "sample.jpg"),
        ],
            new AssetImportOptions(Source: "tests"),
            null,
            CancellationToken.None);

        Assert.False(summary.WasCanceled);
        Assert.Equal(4, summary.Imported);
        Assert.Equal(0, summary.Failed);
        Assert.Equal(0, summary.Duplicates);

        var page = await catalog.QueryAsync(new AssetQuery { Limit = 10 });
        Assert.Equal(4, page.Total);
        Assert.All(page.Items, asset =>
        {
            Assert.NotNull(asset.ThumbnailPath);
            Assert.True(File.Exists(asset.ThumbnailPath), $"Missing thumbnail for {asset.FileName}.");
            Assert.True(File.Exists(thumbnails.GetPath(asset.Sha256)));
        });

        var mesh = page.Items.Single(asset => asset.Kind == AssetKind.Mesh);
        var metadata = AssetMetadataJson.Deserialize(mesh.MetadataJson);
        Assert.NotNull(metadata);
        Assert.True(metadata!.VertexCount > 0);
        Assert.True(metadata.TriangleCount > 0);
        Assert.Equal("cube_textured.obj", mesh.FileName);
    }

    [Fact]
    public async Task ImportsSupportedFilesFromFolderRecursively()
    {
        var (catalog, service, _) = await CreateServiceAsync();
        var root = TestPaths.NewOutput("folder-import");
        var nested = Directory.CreateDirectory(Path.Combine(root, "nested")).FullName;
        File.Copy(
            TestPaths.Asset("cube_textured", "cube_textured.obj"),
            Path.Combine(root, "cube.obj"));
        File.Copy(
            TestPaths.Asset("texture_formats", "sample.png"),
            Path.Combine(root, "sample.png"));
        File.Copy(
            TestPaths.Asset("texture_formats", "sample.tga"),
            Path.Combine(nested, "sample.tga"));
        File.WriteAllText(Path.Combine(root, "notes.txt"), "ignored");

        var summary = await service.ImportFolderAsync(
            root,
            new AssetImportOptions(),
            null,
            CancellationToken.None);

        Assert.Equal(3, summary.Imported);
        Assert.Equal(0, summary.Failed);
        Assert.Equal(0, summary.Duplicates);
        var page = await catalog.QueryAsync(new AssetQuery { Limit = 10 });
        Assert.Equal(3, page.Total);
    }

    [Fact]
    public async Task ImportsGltfAndGlb()
    {
        var (catalog, service, _) = await CreateServiceAsync();
        var directory = TestPaths.NewOutput("gltf");
        var gltf = TestAssetFactory.CreateGltf(directory);
        var glb = TestAssetFactory.CreateGlb(directory);

        var summary = await service.ImportPathsAsync(
            [gltf, glb],
            new AssetImportOptions(),
            null,
            CancellationToken.None);

        Assert.True(
            summary.Imported == 2,
            string.Join(" | ", summary.Items.Select(item => $"{item.Status}: {item.Message}")));
        var page = await catalog.QueryAsync(new AssetQuery { Kind = AssetKind.Mesh });
        Assert.Equal(2, page.Total);
        foreach (var asset in page.Items)
        {
            var metadata = AssetMetadataJson.Deserialize(asset.MetadataJson);
            Assert.NotNull(metadata);
            Assert.Equal(3, metadata!.VertexCount);
            Assert.Equal(1, metadata.TriangleCount);
        }
    }

    [Fact]
    public async Task ImportsFbxWhenArtifactExists()
    {
        var fbx = TestPaths.NewestFbx();
        Assert.False(
            string.IsNullOrWhiteSpace(fbx),
            "No FBX artifact was found. Run the Phase 2 export or provide an FBX fixture.");

        var (catalog, service, _) = await CreateServiceAsync();
        var summary = await service.ImportPathsAsync(
            [fbx!],
            new AssetImportOptions(),
            null,
            CancellationToken.None);

        Assert.Equal(1, summary.Imported);
        var page = await catalog.QueryAsync(new AssetQuery { Kind = AssetKind.Mesh });
        var asset = Assert.Single(page.Items);
        var metadata = AssetMetadataJson.Deserialize(asset.MetadataJson);
        Assert.NotNull(metadata);
        Assert.True(metadata!.TriangleCount > 0);
    }

    [Fact]
    public async Task DuplicateImportIsSkipped()
    {
        var (catalog, service, _) = await CreateServiceAsync();
        var path = TestPaths.Asset("cube_textured", "cube_textured.obj");
        var first = await service.ImportPathsAsync([path], new AssetImportOptions(), null, CancellationToken.None);
        var second = await service.ImportPathsAsync([path], new AssetImportOptions(), null, CancellationToken.None);

        Assert.Equal(1, first.Imported);
        Assert.Equal(0, second.Imported);
        Assert.Equal(1, second.Duplicates);
        var page = await catalog.QueryAsync(new AssetQuery());
        Assert.Single(page.Items);
    }

    [Fact]
    public async Task MissingTextureIsRecordedAsWarning()
    {
        var (catalog, service, _) = await CreateServiceAsync();
        var directory = TestPaths.NewOutput("missing-texture");
        var path = TestAssetFactory.CreateObjWithMissingTexture(directory);
        var summary = await service.ImportPathsAsync([path], new AssetImportOptions(), null, CancellationToken.None);

        Assert.Equal(1, summary.Imported);
        var asset = Assert.Single((await catalog.QueryAsync(new AssetQuery())).Items);
        Assert.Equal(AssetStatus.Ready, asset.Status);
        var metadata = AssetMetadataJson.Deserialize(asset.MetadataJson);
        Assert.NotNull(metadata);
        Assert.Contains(metadata!.Warnings!, warning => warning.Contains("not found", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public async Task BrokenFileIsIndexedAsInvalid()
    {
        var (catalog, service, _) = await CreateServiceAsync();
        var directory = TestPaths.NewOutput("broken");
        var path = TestAssetFactory.CreateBrokenObj(directory);
        var summary = await service.ImportPathsAsync([path], new AssetImportOptions(), null, CancellationToken.None);

        Assert.Equal(1, summary.Failed);
        var asset = Assert.Single((await catalog.QueryAsync(new AssetQuery())).Items);
        Assert.Equal(AssetStatus.Invalid, asset.Status);
        Assert.False(string.IsNullOrWhiteSpace(asset.Error));
    }

    [Fact]
    public async Task CanceledImportStopsAndKeepsFinishedAssets()
    {
        var (catalog, service, _) = await CreateServiceAsync();
        var directory = TestPaths.NewOutput("cancel");
        var paths = new[]
        {
            TestAssetFactory.CreateObj(directory, "one.obj", 0),
            TestAssetFactory.CreateObj(directory, "two.obj", 2),
            TestAssetFactory.CreateObj(directory, "three.obj", 4),
        };

        using var cancellation = new CancellationTokenSource();
        var progress = new Progress<AssetImportProgress>(value =>
        {
            if (value.Completed >= 1)
            {
                cancellation.Cancel();
            }
        });

        var summary = await service.ImportPathsAsync(
            paths,
            new AssetImportOptions(),
            progress,
            cancellation.Token);

        Assert.True(summary.WasCanceled);
        Assert.True(summary.Canceled >= 1);
        Assert.True(summary.Imported >= 1, "At least one finished asset must remain in the catalog.");
        var page = await catalog.QueryAsync(new AssetQuery());
        Assert.Equal(summary.Imported, page.Total);
    }

    [Fact]
    public async Task CatalogSurvivesRestartAfterImport()
    {
        var database = Path.Combine(TestPaths.NewOutput("restart"), "catalog.db");
        var catalog = new AssetCatalog(database);
        await catalog.InitializeAsync();
        var thumbnails = new ThumbnailStore(Path.Combine(Path.GetDirectoryName(database)!, "thumbs"));
        var service = new AssetImportService(catalog, thumbnails, new TestMeshThumbnailRenderer());
        await service.ImportPathsAsync(
            [TestPaths.Asset("cube_textured", "cube_textured.obj")],
            new AssetImportOptions(),
            null,
            CancellationToken.None);

        var reopened = new AssetCatalog(database);
        await reopened.InitializeAsync();
        var page = await reopened.QueryAsync(new AssetQuery());
        var asset = Assert.Single(page.Items);
        Assert.Equal(AssetStatus.Ready, asset.Status);
        Assert.True(File.Exists(asset.ThumbnailPath));
    }

    private static async Task<(AssetCatalog Catalog, AssetImportService Service, ThumbnailStore Thumbnails)>
        CreateServiceAsync()
    {
        var root = TestPaths.NewOutput("import");
        var catalog = new AssetCatalog(Path.Combine(root, "catalog.db"));
        await catalog.InitializeAsync();
        var thumbnails = new ThumbnailStore(Path.Combine(root, "thumbs"));
        var service = new AssetImportService(catalog, thumbnails, new TestMeshThumbnailRenderer());
        return (catalog, service, thumbnails);
    }

    private sealed class TestMeshThumbnailRenderer : IMeshThumbnailRenderer
    {
        public Task<byte[]?> RenderAsync(MeshInfo mesh, int size, CancellationToken cancellationToken)
        {
            using var image = new MagickImage(new MagickColor("#151A22"), (uint)size, (uint)size);
            image.Format = MagickFormat.Png32;
            return Task.FromResult<byte[]?>(image.ToByteArray());
        }
    }
}
