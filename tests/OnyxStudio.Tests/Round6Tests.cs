using OnyxStudio.Infrastructure.Settings;
using OnyxStudio.WeaponFixtureGenerator;
using OnyxStudio.Weapons.Models;
using OnyxStudio.Weapons.Services;

namespace OnyxStudio.Tests;

public sealed class Round6Tests
{
    private sealed class SyncProgress<T> : IProgress<T>
    {
        public List<T> Values { get; } = [];

        public void Report(T value) => Values.Add(value);
    }

    private sealed class FakeCookRunner : IUnrealCookProcessRunner
    {
        public string? ExecutablePath { get; private set; }

        public IReadOnlyList<string>? Arguments { get; private set; }

        public string? WorkingDirectory { get; private set; }

        public TimeSpan Timeout { get; private set; }

        public Func<string, UnrealCookProcessResult>? ResultFactory { get; set; }

        public Exception? ExceptionToThrow { get; set; }

        public Task<UnrealCookProcessResult> RunAsync(
            string executablePath,
            IReadOnlyList<string> arguments,
            string workingDirectory,
            TimeSpan timeout,
            IProgress<string>? output,
            CancellationToken cancellationToken)
        {
            ExecutablePath = executablePath;
            Arguments = arguments;
            WorkingDirectory = workingDirectory;
            Timeout = timeout;
            if (ExceptionToThrow is not null)
            {
                throw ExceptionToThrow;
            }

            output?.Report("Log line from fake cook");
            return Task.FromResult(ResultFactory?.Invoke(workingDirectory) ??
                                   new UnrealCookProcessResult(0, "ok", string.Empty, false, false, TimeSpan.FromSeconds(1), ["ok"]));
        }
    }

    private static (string Root, string Editor, string Project) CreateCookEnvironment(string name)
    {
        var root = TestPaths.NewOutput(name);
        var editor = Path.Combine(root, "UnrealEditor-Cmd.exe");
        File.WriteAllText(editor, string.Empty);
        var projectDirectory = Path.Combine(root, "MyProject");
        Directory.CreateDirectory(Path.Combine(projectDirectory, "Content"));
        var project = Path.Combine(projectDirectory, "MyProject.uproject");
        File.WriteAllText(project, "{}");
        return (root, editor, project);
    }

    private static UnrealCookProcessResult WriteCookedOutput(string projectPath, string fileName = "TestItem.uasset")
    {
        var cooked = UnrealCookService.ResolveCookedContentPath(projectPath, UnrealCookService.DefaultTargetPlatform);
        var directory = Path.Combine(cooked, "Athena", "Items");
        Directory.CreateDirectory(directory);
        File.WriteAllText(Path.Combine(directory, fileName), "cooked-bytes");
        return new UnrealCookProcessResult(0, "Cook complete", string.Empty, false, false, TimeSpan.FromSeconds(2), ["Cook complete"]);
    }

    [Fact]
    public void UnrealCook_BuildCookArguments_MatchesUfmtOrder()
    {
        var arguments = UnrealCookService.BuildCookArguments(@"C:\My Project\MyProject.uproject");

        Assert.Equal(
            [
                @"C:\My Project\MyProject.uproject",
                "-run=Cook",
                "-TargetPlatform=WindowsNoEditor",
                "-unversioned",
                "-iterate",
                "-NullRHI",
                "-NoWindow",
                "-Silent",
            ],
            arguments);

        var withoutIterate = UnrealCookService.BuildCookArguments(@"C:\My Project\MyProject.uproject", "Windows", iterate: false);
        Assert.DoesNotContain("-iterate", withoutIterate);
        Assert.Contains("-TargetPlatform=Windows", withoutIterate);
        Assert.Equal("-Silent", withoutIterate[^1]);
        Assert.Throws<ArgumentException>(() => UnrealCookService.BuildCookArguments(" "));
    }

    [Fact]
    public void UnrealCook_FormatCommandLine_QuotesPathsWithSpaces()
    {
        var arguments = UnrealCookService.BuildCookArguments(@"C:\My Project\MyProject.uproject");
        var commandLine = UnrealCookService.FormatCommandLine(
            @"C:\Program Files\Epic Games\UE_4.26\Engine\Binaries\Win64\UnrealEditor-Cmd.exe",
            arguments);

        Assert.Equal(
            "\"C:\\Program Files\\Epic Games\\UE_4.26\\Engine\\Binaries\\Win64\\UnrealEditor-Cmd.exe\" \"C:\\My Project\\MyProject.uproject\" -run=Cook -TargetPlatform=WindowsNoEditor -unversioned -iterate -NullRHI -NoWindow -Silent",
            commandLine);
    }

    [Fact]
    public void UnrealCook_ResolveCookedContentPath_UsesProjectNameAndPlatform()
    {
        var root = TestPaths.NewOutput("cook-path");
        var project = Path.Combine(root, "MyProject", "MyProject.uproject");
        var cooked = UnrealCookService.ResolveCookedContentPath(project, "WindowsNoEditor");

        Assert.Equal(Path.Combine(root, "MyProject", "Saved", "Cooked", "WindowsNoEditor", "MyProject", "Content"), cooked);
    }

    [Fact]
    public void UnrealCook_ResolveEditorExecutable_AcceptsFileAndEngineFolder()
    {
        var root = TestPaths.NewOutput("cook-editor");
        var editor = Path.Combine(root, "UnrealEditor-Cmd.exe");
        File.WriteAllText(editor, string.Empty);
        Assert.Equal(Path.GetFullPath(editor), UnrealCookService.ResolveEditorExecutable(editor));

        var engine = Path.Combine(root, "UE_4.26");
        var engineEditor = Path.Combine(engine, "Engine", "Binaries", "Win64", "UnrealEditor-Cmd.exe");
        Directory.CreateDirectory(Path.GetDirectoryName(engineEditor)!);
        File.WriteAllText(engineEditor, string.Empty);
        Assert.Equal(Path.GetFullPath(engineEditor), UnrealCookService.ResolveEditorExecutable(engine));

        Assert.Null(UnrealCookService.ResolveEditorExecutable(Path.Combine(root, "missing.exe")));
        Assert.Null(UnrealCookService.ResolveEditorExecutable(null, autoDetect: false));
    }

    [Fact]
    public async Task UnrealCook_MissingEditor_ReportsSettingsHint()
    {
        var root = TestPaths.NewOutput("cook-no-editor");
        var exception = await Assert.ThrowsAsync<UnrealCookException>(() =>
            new UnrealCookService().CookAsync(new UnrealCookRequest
            {
                EditorPath = Path.Combine(root, "missing", "UnrealEditor-Cmd.exe"),
                ProjectPath = Path.Combine(root, "My.uproject"),
            }));

        Assert.Equal("unreal.editor_missing", exception.Code);
        Assert.Contains("Settings → PATHS & TOOLS", exception.Message);
        Assert.Contains("UNREAL EDITOR", exception.Message);
        Assert.Contains("Configured path:", exception.Message);
    }

    [Fact]
    public async Task UnrealCook_MissingOrInvalidProject_ReportsSettingsHint()
    {
        var environment = CreateCookEnvironment("cook-project-errors");
        var service = new UnrealCookService();

        var missing = await Assert.ThrowsAsync<UnrealCookException>(() =>
            service.CookAsync(new UnrealCookRequest { EditorPath = environment.Editor, ProjectPath = null }));
        Assert.Equal("unreal.project_missing", missing.Code);
        Assert.Contains("Settings → PATHS & TOOLS", missing.Message);
        Assert.Contains("UNREAL PROJECT", missing.Message);

        var invalid = await Assert.ThrowsAsync<UnrealCookException>(() =>
            service.CookAsync(new UnrealCookRequest { EditorPath = environment.Editor, ProjectPath = Path.Combine(environment.Root, "not-a-project.txt") }));
        Assert.Equal("unreal.project_invalid", invalid.Code);
        Assert.Contains(".uproject", invalid.Message);

        var notFound = await Assert.ThrowsAsync<UnrealCookException>(() =>
            service.CookAsync(new UnrealCookRequest { EditorPath = environment.Editor, ProjectPath = Path.Combine(environment.Root, "Missing.uproject") }));
        Assert.Equal("unreal.project_not_found", notFound.Code);
        Assert.Contains("UNREAL PROJECT", notFound.Message);

        var noContentDirectory = Path.Combine(environment.Root, "NoContent");
        Directory.CreateDirectory(noContentDirectory);
        var noContentProject = Path.Combine(noContentDirectory, "NoContent.uproject");
        File.WriteAllText(noContentProject, "{}");
        var noContent = await Assert.ThrowsAsync<UnrealCookException>(() =>
            service.CookAsync(new UnrealCookRequest { EditorPath = environment.Editor, ProjectPath = noContentProject }));
        Assert.Equal("unreal.project_content_missing", noContent.Code);
        Assert.Contains("Content folder", noContent.Message);
        Assert.Contains("imported models, sounds, textures", noContent.Message);
    }

    [Fact]
    public async Task UnrealCook_FakeRunner_Success_StagesPacksLogsAndDeploys()
    {
        var environment = CreateCookEnvironment("cook-success");
        var staging = Path.Combine(environment.Root, "cook");
        var paks = Path.Combine(environment.Root, "paks");
        Directory.CreateDirectory(paks);
        var runner = new FakeCookRunner
        {
            ResultFactory = _ => WriteCookedOutput(environment.Project),
        };
        var progress = new SyncProgress<UnrealCookProgress>();

        var result = await new UnrealCookService().CookAsync(
            new UnrealCookRequest
            {
                EditorPath = environment.Editor,
                ProjectPath = environment.Project,
                StagingRoot = staging,
                ModName = "TestCook",
                PaksFolder = paks,
            },
            progress,
            CancellationToken.None,
            runner);

        Assert.Equal(Path.GetFullPath(environment.Editor), result.EditorPath);
        Assert.Equal(Path.GetFullPath(environment.Project), result.ProjectPath);
        Assert.Equal(
            [
                Path.GetFullPath(environment.Project),
                "-run=Cook",
                "-TargetPlatform=WindowsNoEditor",
                "-unversioned",
                "-iterate",
                "-NullRHI",
                "-NoWindow",
                "-Silent",
            ],
            runner.Arguments);
        Assert.Equal(Path.GetDirectoryName(Path.GetFullPath(environment.Project)), runner.WorkingDirectory);
        Assert.Equal(TimeSpan.FromMinutes(60), runner.Timeout);

        Assert.True(File.Exists(result.LogPath));
        var log = File.ReadAllText(result.LogPath);
        Assert.Contains("Command:", log);
        Assert.Contains("-run=Cook", log);
        Assert.Contains("Log line from fake cook", log);
        Assert.Contains("Exit code: 0", log);

        Assert.True(File.Exists(result.Package.PakPath));
        Assert.EndsWith("TestCook_P.pak", result.Package.PakPath);
        Assert.True(File.Exists(Path.Combine(result.StagingDirectory, "FortniteGame", "Content", "Athena", "Items", "TestItem.uasset")));
        Assert.True(File.Exists(result.Package.ManifestPath));
        Assert.Contains("onyxstudio.cook/1", File.ReadAllText(result.Package.ManifestPath));
        Assert.NotNull(result.Deployment);
        Assert.Contains(result.Deployment!.DeployedFiles, file => file.EndsWith("TestCook_P.pak", StringComparison.OrdinalIgnoreCase));
        Assert.True(File.Exists(Path.Combine(paks, "TestCook_P.pak")));
        Assert.Contains(progress.Values, value => value.Stage == "Cooking" && value.LogLine == "Log line from fake cook");
        Assert.Contains(progress.Values, value => value.Stage == "Done" && value.Percent == 100);
    }

    [Fact]
    public async Task UnrealCook_WithoutDeploy_DoesNotClaimPaksFolderIsMissing()
    {
        var environment = CreateCookEnvironment("cook-no-deploy");
        var runner = new FakeCookRunner { ResultFactory = _ => WriteCookedOutput(environment.Project) };

        var result = await new UnrealCookService().CookAsync(
            new UnrealCookRequest
            {
                EditorPath = environment.Editor,
                ProjectPath = environment.Project,
                StagingRoot = Path.Combine(environment.Root, "cook"),
                ModName = "NoDeploy",
            },
            runner: runner);

        Assert.Null(result.Deployment);
        Assert.Contains(result.Warnings, warning => warning.Contains("Deploy was not requested", StringComparison.Ordinal));
        Assert.DoesNotContain(result.Warnings, warning => warning.Contains("No Paks folder is configured", StringComparison.Ordinal));
    }

    [Fact]
    public async Task UnrealCook_FakeRunner_NonZeroExit_ThrowsWithLog()
    {
        var environment = CreateCookEnvironment("cook-exit");
        var runner = new FakeCookRunner
        {
            ResultFactory = _ => new UnrealCookProcessResult(5, string.Empty, "boom", false, false, TimeSpan.FromSeconds(1), ["boom"]),
        };

        var exception = await Assert.ThrowsAsync<UnrealCookException>(() =>
            new UnrealCookService().CookAsync(
                new UnrealCookRequest { EditorPath = environment.Editor, ProjectPath = environment.Project, StagingRoot = Path.Combine(environment.Root, "cook") },
                runner: runner));

        Assert.Equal("unreal.cook_failed", exception.Code);
        Assert.Contains("exit code 5", exception.Message);
        Assert.NotNull(exception.LogPath);
        Assert.True(File.Exists(exception.LogPath));
        Assert.Contains("Exit code: 5", File.ReadAllText(exception.LogPath!));
    }

    [Fact]
    public async Task UnrealCook_FakeRunner_TimeoutAndCancel_ThrowClearErrors()
    {
        var environment = CreateCookEnvironment("cook-timeout");
        var request = new UnrealCookRequest
        {
            EditorPath = environment.Editor,
            ProjectPath = environment.Project,
            StagingRoot = Path.Combine(environment.Root, "cook"),
        };

        var timeoutRunner = new FakeCookRunner
        {
            ResultFactory = _ => new UnrealCookProcessResult(-1, string.Empty, string.Empty, true, false, TimeSpan.FromMinutes(1), []),
        };
        var timeout = await Assert.ThrowsAsync<UnrealCookException>(() => new UnrealCookService().CookAsync(request, runner: timeoutRunner));
        Assert.Equal("unreal.cook_timeout", timeout.Code);
        Assert.Contains("timed out", timeout.Message);
        Assert.True(File.Exists(timeout.LogPath));

        var cancelRunner = new FakeCookRunner
        {
            ResultFactory = _ => new UnrealCookProcessResult(-1, string.Empty, string.Empty, false, true, TimeSpan.FromSeconds(1), []),
        };
        var canceled = await Assert.ThrowsAsync<UnrealCookException>(() => new UnrealCookService().CookAsync(request, runner: cancelRunner));
        Assert.Equal("unreal.cook_canceled", canceled.Code);
        Assert.Contains("canceled", canceled.Message);
    }

    [Fact]
    public async Task UnrealCook_FakeRunner_OutputMissingOrEmpty_ThrowsClearErrors()
    {
        var environment = CreateCookEnvironment("cook-output");
        var request = new UnrealCookRequest
        {
            EditorPath = environment.Editor,
            ProjectPath = environment.Project,
            StagingRoot = Path.Combine(environment.Root, "cook"),
        };

        var missingRunner = new FakeCookRunner
        {
            ResultFactory = _ => new UnrealCookProcessResult(0, "ok", string.Empty, false, false, TimeSpan.FromSeconds(1), ["ok"]),
        };
        var missing = await Assert.ThrowsAsync<UnrealCookException>(() => new UnrealCookService().CookAsync(request, runner: missingRunner));
        Assert.Equal("unreal.cook_output_missing", missing.Code);
        Assert.Contains("no cooked Content folder", missing.Message);
        Assert.True(File.Exists(missing.LogPath));

        var emptyRunner = new FakeCookRunner
        {
            ResultFactory = _ =>
            {
                var cooked = UnrealCookService.ResolveCookedContentPath(environment.Project, UnrealCookService.DefaultTargetPlatform);
                Directory.CreateDirectory(cooked);
                return new UnrealCookProcessResult(0, "ok", string.Empty, false, false, TimeSpan.FromSeconds(1), ["ok"]);
            },
        };
        var empty = await Assert.ThrowsAsync<UnrealCookException>(() => new UnrealCookService().CookAsync(request, runner: emptyRunner));
        Assert.Equal("unreal.cook_output_empty", empty.Code);
        Assert.Contains("empty", empty.Message);
    }

    [Fact]
    public async Task UnrealCook_FakeRunner_StartFailureAndDeployFailure_ThrowClearErrors()
    {
        var environment = CreateCookEnvironment("cook-failures");
        var request = new UnrealCookRequest
        {
            EditorPath = environment.Editor,
            ProjectPath = environment.Project,
            StagingRoot = Path.Combine(environment.Root, "cook"),
        };

        var startRunner = new FakeCookRunner { ExceptionToThrow = new InvalidOperationException("boom") };
        var start = await Assert.ThrowsAsync<UnrealCookException>(() => new UnrealCookService().CookAsync(request, runner: startRunner));
        Assert.Equal("unreal.cook_start_failed", start.Code);
        Assert.Contains("could not be started", start.Message);
        Assert.Contains("UNREAL EDITOR", start.Message);
        Assert.True(File.Exists(start.LogPath));

        var deployRunner = new FakeCookRunner { ResultFactory = _ => WriteCookedOutput(environment.Project) };
        var deployRequest = request with { PaksFolder = Path.Combine(environment.Root, "missing-paks") };
        var deploy = await Assert.ThrowsAsync<UnrealCookException>(() => new UnrealCookService().CookAsync(deployRequest, runner: deployRunner));
        Assert.Equal("unreal.deploy_failed", deploy.Code);
        Assert.Contains("Cook and package succeeded, but deploy failed", deploy.Message);
        Assert.Contains("Log:", deploy.Message);
        Assert.True(File.Exists(deploy.LogPath));
    }

    [Fact]
    public void AppSettings_PathFields_RoundTripAndNormalize()
    {
        var directory = TestPaths.NewOutput("path-settings");
        var path = Path.Combine(directory, "settings.json");
        var settings = new AppSettings
        {
            UnrealEditorPath = "  \"C:\\UE\\UnrealEditor-Cmd.exe\"  ",
            UnrealProjectPath = "C:\\Projects\\MyProject.uproject",
            GameBuildPath = "D:\\Fortnite",
            PaksFolder = "D:\\Fortnite\\Paks",
            ExportRoot = "D:\\Exports",
            CookStagingRoot = "D:\\Cook",
            WorkspaceRoot = "D:\\Work",
            UAssetGuiPath = "C:\\Tools\\UAssetGUI.exe",
            FModelPath = "C:\\Tools\\FModel.exe",
            BlenderPath = "C:\\Tools\\blender.exe",
            RetocPath = "C:\\Tools\\retoc.exe",
            RepakPath = "C:\\Tools\\repak.exe",
            MappingsPath = "C:\\Tools\\Mappings.usmap",
        };

        settings.Save(path);
        var loaded = AppSettings.Load(path);

        Assert.Equal(@"C:\UE\UnrealEditor-Cmd.exe", loaded.UnrealEditorPath);
        Assert.Equal(@"C:\Projects\MyProject.uproject", loaded.UnrealProjectPath);
        Assert.Equal(@"D:\Fortnite", loaded.GameBuildPath);
        Assert.Equal(@"D:\Fortnite\Paks", loaded.PaksFolder);
        Assert.Equal(@"D:\Exports", loaded.ExportRoot);
        Assert.Equal(@"D:\Cook", loaded.CookStagingRoot);
        Assert.Equal(@"D:\Work", loaded.WorkspaceRoot);
        Assert.Equal(@"C:\Tools\UAssetGUI.exe", loaded.UAssetGuiPath);
        Assert.Equal(@"C:\Tools\FModel.exe", loaded.FModelPath);
        Assert.Equal(@"C:\Tools\blender.exe", loaded.BlenderPath);
        Assert.Equal(@"C:\Tools\retoc.exe", loaded.RetocPath);
        Assert.Equal(@"C:\Tools\repak.exe", loaded.RepakPath);
        Assert.Equal(@"C:\Tools\Mappings.usmap", loaded.MappingsPath);

        loaded.PaksFolder = "   ";
        loaded.BlenderPath = "\"\"";
        loaded.Save(path);
        var cleared = AppSettings.Load(path);
        Assert.Null(cleared.PaksFolder);
        Assert.Null(cleared.BlenderPath);
        Assert.Equal(@"D:\Exports", cleared.ExportRoot);
    }

    [Fact]
    public void UiSettings_ContentEquals_DetectsChanges()
    {
        var left = new UiSettings { AccentColor = "Gold", FontSize = "Large", ViewportGrid = false, LastWorkspace = "ItemStudio" };
        var right = left.Clone();
        Assert.True(left.ContentEquals(right));

        right.ViewportGrid = true;
        Assert.False(left.ContentEquals(right));

        right = left.Clone();
        right.LastWorkspace = "UAsset";
        Assert.False(left.ContentEquals(right));

        var normalizedLeft = new UiSettings { FontSize = "Huge", Theme = "Neon" };
        var normalizedRight = new UiSettings();
        Assert.True(normalizedLeft.ContentEquals(normalizedRight));
    }

    [Fact]
    public void DataTableSchemas_WeaponAndItem_Defaults()
    {
        var weapon = DataTableSchemas.ForItem(ItemKind.Weapon);
        Assert.Equal("FortRangedWeaponStats", weapon.RowStruct);
        Assert.Equal(13, weapon.Columns.Count);
        Assert.Contains(weapon.Columns, column => column.Name == "DmgPB" && column.Kind == "Float" && column.Value == "25");
        Assert.Contains(weapon.Columns, column => column.Name == "ClipSize" && column.Kind == "Int" && column.Value == "30");
        Assert.Same(weapon, DataTableSchemas.ForRowStruct("fortrangedweaponstats"));

        var item = DataTableSchemas.ForItem(ItemKind.Pickaxe);
        Assert.Equal("FortItemRow", item.RowStruct);
        Assert.Equal(5, item.Columns.Count);
        Assert.Contains(item.Columns, column => column.Name == "MaxStackSize" && column.Kind == "Int" && column.Value == "1");
        Assert.Contains(item.Columns, column => column.Name == "bIsConsumable" && column.Kind == "Bool" && column.Value == "false");
        Assert.Same(item, DataTableSchemas.ForRowStruct("FortItemRow"));

        Assert.Null(DataTableSchemas.ForRowStruct("CustomRow"));
        Assert.Equal("WID_Test_Stats", DataTableSchemas.DefaultTableName("WID_Test", ItemKind.Weapon));
        Assert.Equal("Pickaxe_Test_Data", DataTableSchemas.DefaultTableName("Pickaxe_Test", ItemKind.Pickaxe));
        Assert.Equal("WID_Test", DataTableSchemas.DefaultRowName("WID_Test"));
        Assert.Equal("WeaponStatHandle", DataTableSchemas.DefaultHandleName(ItemKind.Weapon));
        Assert.Equal("ItemData", DataTableSchemas.DefaultHandleName(ItemKind.Pickaxe));
    }

    [Fact]
    public void CreateDataTable_WithSchemaColumns_PrefillsFirstRow()
    {
        var root = TestPaths.NewOutput("schema-table");
        var tablePath = Path.Combine(root, "out", "WID_Test_Stats.uasset");
        var created = UAssetWorkbench.CreateDataTable(
            tablePath,
            "WID_Test_Stats",
            DataTableSchemas.WeaponRowStruct,
            "WID_Test",
            splitExports: true,
            overwrite: false,
            columns: DataTableSchemas.Weapon.Columns);

        Assert.True(File.Exists(tablePath));
        Assert.True(File.Exists(Path.ChangeExtension(tablePath, ".uexp")));
        var workbench = UAssetWorkbench.Open(tablePath);
        var row = workbench.BuildExportTree(0).Single(node => node.Name == "WID_Test" && node.ValueKind == UAssetValueKinds.Row);
        Assert.Equal(13, row.Children.Count);
        Assert.Contains(row.Children, field => field.Name == "DmgPB" && field.Value == "25");
        Assert.Contains(row.Children, field => field.Name == "ClipSize" && field.Value == "30");
        Assert.Contains(row.Children, field => field.Name == "Durability" && field.Value == "150");

        var itemPath = Path.Combine(root, "out", "Pickaxe_Test_Data.uasset");
        UAssetWorkbench.CreateDataTable(
            itemPath,
            "Pickaxe_Test_Data",
            DataTableSchemas.ItemRowStruct,
            "Pickaxe_Test",
            splitExports: false,
            overwrite: false,
            columns: DataTableSchemas.Item.Columns);
        var itemRow = UAssetWorkbench.Open(itemPath).BuildExportTree(0).Single(node => node.Name == "Pickaxe_Test" && node.ValueKind == UAssetValueKinds.Row);
        Assert.Equal(5, itemRow.Children.Count);
        Assert.Contains(itemRow.Children, field => field.Name == "Category" && field.Value == "Item");
        Assert.Contains(itemRow.Children, field => field.Name == "bIsConsumable" && field.Value == "false");
    }

    [Fact]
    public void ItemDataTableService_CreateForItem_CreatesTableAndLinkedCopy()
    {
        var root = TestPaths.NewOutput("item-table");
        var fixture = ItemFixtureSet.Generate(Path.Combine(root, "source"), splitExports: true);
        var scan = new WeaponAssetReader().Scan(fixture.ScanContent);
        var rifle = scan.Items.Single(item => string.Equals(Path.GetFullPath(item.FilePath), Path.GetFullPath(fixture.RiflePath), StringComparison.OrdinalIgnoreCase));
        var tablePath = Path.Combine(root, "out", "WID_Test_Stats.uasset");

        var result = ItemDataTableService.CreateForItem(
            rifle,
            tablePath,
            "WID_Test_Stats",
            "FortRangedWeaponStats",
            "WID_Test",
            prefillSchema: true,
            linkItem: true);

        Assert.Equal("WID_Test_Stats", result.TableName);
        Assert.Equal("FortRangedWeaponStats", result.RowStruct);
        Assert.Equal("WID_Test", result.RowName);
        Assert.Equal(13, result.ColumnCount);
        Assert.Contains("no cooking or pak is needed", result.Message);
        Assert.True(File.Exists(tablePath));
        Assert.True(File.Exists(Path.ChangeExtension(tablePath, ".uexp")));

        var table = UAssetWorkbench.Open(tablePath);
        var row = table.BuildExportTree(0).Single(node => node.Name == "WID_Test" && node.ValueKind == UAssetValueKinds.Row);
        Assert.Contains(row.Children, field => field.Name == "DmgPB" && field.Value == "25");

        Assert.NotNull(result.Link);
        Assert.Equal(Path.Combine(root, "out", "Linked", rifle.Id + ".uasset"), result.Link!.OutputPath);
        Assert.True(File.Exists(result.Link.OutputPath));
        var linked = UAssetWorkbench.Open(result.Link.OutputPath);
        var handle = linked.BuildExportTree(0).Single(node => node.Name == "WeaponStatHandle");
        Assert.Contains(handle.Children, field => field.Name == "RowName" && field.Value == "WID_Test");
        Assert.Contains(linked.ReadImports(), import => import.ClassName == "DataTable" && import.ObjectName == "WID_Test_Stats");
        Assert.Contains(linked.ReadImports(), import => import.PackageName == "/Game/Athena/Items/WID_Test_Stats");
    }

    [Fact]
    public void ItemDataTableService_LinkItemToTable_RejectsOverwritingOriginal()
    {
        var root = TestPaths.NewOutput("item-table-link");
        var fixture = ItemFixtureSet.Generate(Path.Combine(root, "source"), splitExports: true);
        var tablePath = Path.Combine(root, "out", "WID_Test_Stats.uasset");
        UAssetWorkbench.CreateDataTable(tablePath, "WID_Test_Stats", "FortRangedWeaponStats", "WID_Test", splitExports: true);

        var overwrite = Assert.Throws<InvalidOperationException>(() =>
            ItemDataTableService.LinkItemToTable(fixture.RiflePath, tablePath, "WID_Test", fixture.RiflePath));
        Assert.Contains("never overwritten", overwrite.Message);

        var missingTable = Assert.Throws<FileNotFoundException>(() =>
            ItemDataTableService.LinkItemToTable(fixture.RiflePath, Path.Combine(root, "out", "Missing.uasset"), "WID_Test", Path.Combine(root, "out", "Linked.uasset")));
        Assert.Contains("DataTable file not found", missingTable.Message);

        var linkedPath = Path.Combine(root, "out", "Linked", "WID_Linked.uasset");
        var result = ItemDataTableService.LinkItemToTable(
            fixture.RiflePath,
            tablePath,
            "WID_Test",
            linkedPath,
            handleName: "WeaponStatHandle",
            packagePath: "/Game/Athena/Items",
            forceNewHandle: false);
        Assert.Equal("WeaponStatHandle", result.HandleName);
        Assert.Equal("WID_Test_Stats", result.TableName);
        Assert.Equal("WID_Test", result.RowName);
        Assert.Equal("/Game/Athena/Items/WID_Test_Stats", result.PackagePath);
        Assert.True(File.Exists(linkedPath));
        Assert.Contains(result.Verification, line => line.Contains("Read-back check passed", StringComparison.Ordinal));
    }

    [Fact]
    public void StudioDescriptionExtractor_ExtractsRealAssetDescriptionAndFields()
    {
        var root = TestPaths.NewOutput("descriptions-extract");
        var fixture = ItemFixtureSet.Generate(Path.Combine(root, "source"), splitExports: true);

        var result = StudioDescriptionExtractor.Extract(fixture.RiflePath);

        Assert.Equal(1, result.AssetsScanned);
        Assert.Contains("DmgPB", result.Fields);
        Assert.Contains("Description", result.Fields);
        Assert.True(result.Items.ContainsKey("WID_Assault_Auto_Athena_R_Ore_T03"));
        Assert.Contains("Automatic assault rifle", result.Items["WID_Assault_Auto_Athena_R_Ore_T03"]);

        var catalogPath = Path.Combine(root, "descriptions.json");
        var written = StudioDescriptionExtractor.WriteCatalog(catalogPath, result);
        Assert.Equal(Path.GetFullPath(catalogPath), written);
        var json = File.ReadAllText(written);
        Assert.Contains("Automatic assault rifle", json);
        Assert.Contains("DmgPB", json);
        Assert.Contains("onyxstudio.descriptions/1", json);
    }

    [Fact]
    public void StudioDescriptions_RealAssetOverridesAndRegisteredDescriptions_WinOverCuratedFallback()
    {
        try
        {
            StudioDescriptions.ClearOverrides();
            Assert.Contains("damage", StudioDescriptions.PropertyDescription("DmgPB"), StringComparison.OrdinalIgnoreCase);
            Assert.Equal(string.Empty, StudioDescriptions.ItemDescription("WID_Real_Test"));

            StudioDescriptions.ApplyOverridesJson(
                """{"properties":{"DmgPB":"Real asset field note"},"items":{"WID_Real_Test":"Real asset description"},"fields":["DmgPB","RealOnlyField"]}""");
            Assert.Equal("Real asset field note", StudioDescriptions.PropertyDescription("DmgPB"));
            Assert.Equal("Real asset description", StudioDescriptions.ItemDescription("WID_Real_Test"));
            Assert.Equal("Real asset description", StudioDescriptions.ItemDescription("wid_real_test"));
            Assert.True(StudioDescriptions.IsKnownField("RealOnlyField"));
            Assert.False(StudioDescriptions.IsKnownField("NotARealField"));

            StudioDescriptions.RegisterItemDescription("WID_Registered", "Registered from scan");
            Assert.Equal("Registered from scan", StudioDescriptions.ItemDescription("WID_Registered"));
        }
        finally
        {
            StudioDescriptions.ClearOverrides();
        }

        Assert.Contains("damage", StudioDescriptions.PropertyDescription("DmgPB"), StringComparison.OrdinalIgnoreCase);
    }
}
