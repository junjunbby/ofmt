using System.Diagnostics;
using OnyxStudio.Assets;
using OnyxStudio.Core.Models;

namespace OnyxStudio.Tests;

public sealed class AssetCatalogTests
{
    [Fact]
    public async Task AssetsSurviveReopen()
    {
        var path = Path.Combine(TestPaths.NewOutput("catalog"), "catalog.db");
        var catalog = new AssetCatalog(path);
        await catalog.InitializeAsync();
        var asset = Record("cube.obj", "obj", AssetKind.Mesh, "a");
        Assert.True(await catalog.AddAsync(asset));

        var reopened = new AssetCatalog(path);
        await reopened.InitializeAsync();
        var page = await reopened.QueryAsync(new AssetQuery());
        Assert.Single(page.Items);
        Assert.Equal("cube.obj", page.Items[0].FileName);
        Assert.Equal(1, page.Total);
    }

    [Fact]
    public async Task SearchKindFormatAndSortWork()
    {
        var catalog = await CreateCatalogAsync();
        await catalog.AddRangeAsync(
        [
            Record("cube_textured.obj", "obj", AssetKind.Mesh, "1", 100),
            Record("rock.fbx", "fbx", AssetKind.Mesh, "2", 300),
            Record("T_Rock_D.png", "png", AssetKind.Texture, "3", 200),
            Record("T_Rock_N.tga", "tga", AssetKind.Texture, "4", 400),
        ]);

        var search = await catalog.QueryAsync(new AssetQuery { Search = "rock" });
        Assert.Equal(3, search.Total);

        var meshes = await catalog.QueryAsync(new AssetQuery { Kind = AssetKind.Mesh });
        Assert.Equal(2, meshes.Total);

        var png = await catalog.QueryAsync(new AssetQuery { Format = "png" });
        Assert.Single(png.Items);
        Assert.Equal("T_Rock_D.png", png.Items[0].FileName);

        var bySize = await catalog.QueryAsync(new AssetQuery { Sort = AssetSort.Size, Descending = true });
        Assert.Equal("T_Rock_N.tga", bySize.Items[0].FileName);

        var byName = await catalog.QueryAsync(new AssetQuery { Sort = AssetSort.Name, Descending = false });
        Assert.Equal("cube_textured.obj", byName.Items[0].FileName);
    }

    [Fact]
    public async Task FavoritesAndProjectsPersist()
    {
        var path = Path.Combine(TestPaths.NewOutput("catalog"), "catalog.db");
        var catalog = new AssetCatalog(path);
        await catalog.InitializeAsync();
        var asset = Record("cube.obj", "obj", AssetKind.Mesh, "favorite");
        await catalog.AddAsync(asset);
        await catalog.SetFavoriteAsync(asset.Id, true);

        var projectFolder = TestPaths.NewOutput("project");
        var project = await catalog.OpenProjectAsync(projectFolder);
        var root = await catalog.AddRootAsync(project.Id, projectFolder);

        var reopened = new AssetCatalog(path);
        await reopened.InitializeAsync();
        var favorites = await reopened.QueryAsync(new AssetQuery { FavoritesOnly = true });
        Assert.Single(favorites.Items);

        var lastProject = await reopened.GetLastProjectAsync();
        Assert.NotNull(lastProject);
        Assert.Equal(project.Id, lastProject!.Id);
        var roots = await reopened.GetRootsAsync(project.Id);
        Assert.Single(roots);
        Assert.Equal(root.Path, roots[0].Path);
    }

    [Fact]
    public async Task ProjectRootsAndAssetAssignmentPersist()
    {
        var path = Path.Combine(TestPaths.NewOutput("catalog"), "catalog.db");
        var catalog = new AssetCatalog(path);
        await catalog.InitializeAsync();
        var projectFolder = TestPaths.NewOutput("project-assignment");
        var project = await catalog.OpenProjectAsync(projectFolder);
        var root = await catalog.AddRootAsync(project.Id, projectFolder);
        var asset = Record("assigned.obj", "obj", AssetKind.Mesh, "assigned");
        await catalog.AddAsync(asset);
        await catalog.UpdateAsync(asset with { ProjectId = project.Id });

        var assigned = await catalog.QueryAsync(new AssetQuery { ProjectId = project.Id });
        var assignedAsset = Assert.Single(assigned.Items);
        Assert.Equal(project.Id, assignedAsset.ProjectId);

        await catalog.RemoveRootAsync(root.Id);
        Assert.Empty(await catalog.GetRootsAsync(project.Id));
    }

    [Fact]
    public async Task ImportRunsPersist()
    {
        var catalog = await CreateCatalogAsync();
        var run = await catalog.StartImportRunAsync("test", 3);
        await catalog.FinishImportRunAsync(run.Id, "completed", 2, 1, 0, 0, null);
        var runs = await catalog.GetImportRunsAsync();
        Assert.Single(runs);
        Assert.Equal("completed", runs[0].Status);
        Assert.Equal(2, runs[0].Imported);
        Assert.Equal(1, runs[0].Duplicates);
        Assert.NotNull(runs[0].FinishedUtc);
    }

    [Fact]
    public async Task LargeCollectionSearchStaysFast()
    {
        var catalog = await CreateCatalogAsync();
        var records = Enumerable.Range(0, 5000)
            .Select(index => Record(
                $"asset_{index:0000}.obj",
                "obj",
                index % 5 == 0 ? AssetKind.Texture : AssetKind.Mesh,
                $"hash{index}",
                index))
            .ToArray();
        await catalog.AddRangeAsync(records);

        var stopwatch = Stopwatch.StartNew();
        var page = await catalog.QueryAsync(new AssetQuery { Search = "asset_4999", Limit = 50 });
        stopwatch.Stop();

        Assert.Equal(1, page.Total);
        Assert.Single(page.Items);
        Assert.True(stopwatch.ElapsedMilliseconds < 1000, $"Search took {stopwatch.ElapsedMilliseconds} ms.");

        var all = await catalog.QueryAsync(new AssetQuery { Limit = 100 });
        Assert.Equal(5000, all.Total);
        Assert.Equal(100, all.Items.Count);
    }

    [Fact]
    public async Task DuplicateContentIsRejectedByUniqueIndex()
    {
        var catalog = await CreateCatalogAsync();
        var first = Record("one.obj", "obj", AssetKind.Mesh, "same-hash", 10);
        var second = Record("two.obj", "obj", AssetKind.Mesh, "same-hash", 10);
        Assert.True(await catalog.AddAsync(first));
        Assert.False(await catalog.AddAsync(second));
        var page = await catalog.QueryAsync(new AssetQuery());
        Assert.Single(page.Items);
    }

    private static async Task<AssetCatalog> CreateCatalogAsync()
    {
        var catalog = new AssetCatalog(Path.Combine(TestPaths.NewOutput("catalog"), "catalog.db"));
        await catalog.InitializeAsync();
        return catalog;
    }

    private static AssetRecord Record(
        string fileName,
        string format,
        AssetKind kind,
        string hash,
        long size = 10) =>
        new(
            Guid.NewGuid().ToString("N"),
            fileName,
            Path.Combine(Path.GetTempPath(), fileName),
            format,
            size,
            hash.PadRight(64, '0')[..64],
            DateTimeOffset.UtcNow,
            kind,
            null,
            AssetStatus.Ready,
            null,
            false,
            null,
            null,
            "test",
            null,
            DateTimeOffset.UtcNow);
}
