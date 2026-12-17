using System.Security.Cryptography;
using System.Text.Json;
using Ofmt.Runtime.Cooking;
using Ofmt.Weapons.Models;
using Ofmt.Weapons.Services;

namespace Ofmt.Tests;

/// <summary>
/// Core workflow regressions with the real Havoc shotgun, the real 14.60 Pump Shotgun and
/// the real 14.60 DataTables: FModel JSON fallback, mesh resolution, JSON stat import,
/// IMPORT RAW intake into the Raw Assets folder and Havoc → Pump replacement packaging.
/// </summary>
public sealed class CoreWorkflowTests
{
    private const string HavocFile = "WID_Shotgun_RadicalPump_Athena_UR.uasset";
    private const string HavocJson = "WID_Shotgun_RadicalPump_Athena_UR.json";
    private const string PumpFile = "WID_Shotgun_Standard_Athena_SR_Ore_T03.uasset";
    private const string StandardRow = "Shotgun_Standard_Athena_SR_Ore_T03";

    private static string RealDir => Path.Combine(TestPaths.Root, "tests", "Fixtures", "real");
    private static string TrimmedMappingsPath => Path.Combine(RealDir, "fortnite-14.60-trimmed.usmap");

    private sealed class TempWorkspace : IDisposable
    {
        public TempWorkspace() => Root = TestPaths.NewOutput("core-workflow");

        public string Root { get; }

        public string PathOf(string relative) => Path.Combine(Root, relative);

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

    private static string Sha256(string path) =>
        Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(path))).ToLowerInvariant();

    private static string CopyReal(TempWorkspace workspace, string folder, params string[] names)
    {
        var directory = Directory.CreateDirectory(workspace.PathOf(folder)).FullName;
        foreach (var name in names)
        {
            File.Copy(Path.Combine(RealDir, name), Path.Combine(directory, name), overwrite: true);
        }

        return directory;
    }

    [Fact]
    public void HavocScan_FallsBackToFModelJson_ReadsHandleAndMeshReference()
    {
        using var workspace = new TempWorkspace();
        var sourceDir = CopyReal(workspace, "source", HavocFile, HavocJson, "AthenaRangedWeapons.uasset");
        var havocPath = Path.Combine(sourceDir, HavocFile);
        var reader = new WeaponAssetReader { MappingsPath = TrimmedMappingsPath };

        var scan = reader.Scan(havocPath, new ItemScanOptions { UseCache = false, ResolveNearbyDataTables = true });
        Assert.Empty(scan.Issues);
        var item = Assert.Single(scan.Items);
        Assert.Equal("Enhanced Havoc Shotgun", item.DisplayName);
        Assert.Equal("FortWeaponRangedItemDefinition", item.ClassName);
        Assert.Equal("Mythic", item.Rarity);
        Assert.Equal("AthenaRangedWeapons", item.StatTableName);
        Assert.Equal("Shotgun_Radical_Pump_Athena_UR_Ore_T03", item.StatRowName);
        Assert.False(item.HasLinkedStats);
        Assert.Contains(item.Warnings, warning => warning.Contains("FModel JSON sidecar"));
        Assert.Contains(item.Warnings, warning => warning.Contains("Shotgun_Radical_Pump_Athena_UR_Ore_T03"));
        Assert.Null(item.ModelPath);
        Assert.Contains("Pump_Ch4_S2_Shotgun", item.PreviewNote);
        Assert.Contains(item.Properties, property =>
            property.RawName == "DataList[2].PickupSkeletalMesh" &&
            property.Kind == WeaponPropertyKind.Reference &&
            property.RawValue.Contains("Pump_Ch4_S2_Shotgun"));
        Assert.Contains(item.Properties, property =>
            property.RawName == "DataList[10].WeaponSoundLibraries[0]" &&
            property.Kind == WeaponPropertyKind.Reference &&
            property.RawValue.Contains("SL_Radical_PumpShotgun_Fire_Weapon"));
        Assert.Contains(item.Properties, property =>
            property.RawName == "DataList[12].Rarity" &&
            property.DisplayValue == "Mythic");

        // FModel mesh export with the referenced asset name next to the WID resolves the 3D model.
        var exportedMesh = Path.Combine(sourceDir, "Pump_Ch4_S2_Shotgun.glb");
        File.WriteAllText(exportedMesh, "glTF-placeholder");
        var resolved = new WeaponAssetReader { MappingsPath = TrimmedMappingsPath }
            .Scan(havocPath, new ItemScanOptions { UseCache = false, ResolveNearbyDataTables = true });
        var withModel = Assert.Single(resolved.Items);
        Assert.Equal(Path.GetFullPath(exportedMesh), withModel.ModelPath);
        Assert.Equal("glb", withModel.ModelFormat);
        Assert.Null(withModel.PreviewNote);
    }

    [Fact]
    public void StandardPumpScan_ResolvesReferencedMeshFile_AndLinkedStats()
    {
        using var workspace = new TempWorkspace();
        var sourceDir = CopyReal(workspace, "source", PumpFile, "AthenaRangedWeapons.uasset");
        var meshPath = Path.Combine(sourceDir, "SK_Shotgun_Combat.obj");
        File.WriteAllText(meshPath, "o cube\nv 0 0 0\nv 1 0 0\nv 0 1 0\nf 1 2 3\n");
        var pumpPath = Path.Combine(sourceDir, PumpFile);

        var scan = new WeaponAssetReader { MappingsPath = TrimmedMappingsPath }
            .Scan(pumpPath, new ItemScanOptions { UseCache = false, ResolveNearbyDataTables = true });
        var item = Assert.Single(scan.Items);
        Assert.Equal("Pump Shotgun", item.DisplayName);
        Assert.Equal("Legendary", item.Rarity);
        Assert.Equal(StandardRow, item.StatRowName);
        Assert.True(item.HasLinkedStats);
        Assert.Equal(164, item.Properties.Count(property => property.AssetRole == WeaponRoles.Stats));
        Assert.Equal(Path.GetFullPath(meshPath), item.ModelPath);
        Assert.Equal("obj", item.ModelFormat);
        Assert.Contains(item.Properties, property =>
            property.RawName == "WeaponMeshOverride" &&
            property.RawValue.Contains("SK_Shotgun_Combat"));
    }

    [Fact]
    public void FModelJsonImport_LoadsLocalStatRow_MakesStatsEditable_AndBuildsVerifiedPak()
    {
        using var workspace = new TempWorkspace();
        var sourceDir = CopyReal(workspace, "source", PumpFile, "AthenaRangedWeapons.uasset", HavocJson);
        var pumpPath = Path.Combine(sourceDir, PumpFile);
        var tablePath = Path.Combine(sourceDir, "AthenaRangedWeapons.uasset");
        var scan = new WeaponAssetReader { MappingsPath = TrimmedMappingsPath }
            .Scan(pumpPath, new ItemScanOptions { UseCache = false, ResolveNearbyDataTables = true });
        var target = Assert.Single(scan.Items);

        // Adapt the real Havoc FModel JSON to the normal Pump row that exists in the 14.60 table.
        var jsonPath = Path.Combine(sourceDir, "fmodel-pump.json");
        var jsonText = File.ReadAllText(Path.Combine(sourceDir, HavocJson)).Replace(
            "Shotgun_Radical_Pump_Athena_UR_Ore_T03",
            StandardRow,
            StringComparison.Ordinal);
        File.WriteAllText(jsonPath, jsonText);

        var parsed = FModelJsonItemService.Read(jsonPath);
        Assert.Equal("Enhanced Havoc Shotgun", parsed.ItemName);
        Assert.Contains("Pump_Ch4_S2_Shotgun", parsed.MeshAssetPaths);
        Assert.Contains(parsed.AssetReferences, reference => reference.IsMesh && reference.AssetName == "Pump_Ch4_S2_Shotgun");
        Assert.Contains(parsed.AssetReferences, reference => reference.IsSound && reference.AssetName == "SL_Radical_PumpShotgun_Fire_Weapon");
        Assert.Contains(parsed.AssetReferences, reference => reference.IsIcon && reference.AssetName == "T-Icon-Weapons-Ch4S2PumpShotgunWeapon");

        var result = FModelJsonItemService.ApplyToRecord(target, parsed, TrimmedMappingsPath);
        Assert.True(result.StatsImported);
        Assert.Equal(164, result.StatCount);
        Assert.Empty(result.Warnings);
        var updated = result.Record;
        Assert.True(updated.HasLinkedStats);
        Assert.Equal(StandardRow, updated.StatRowName);
        Assert.Equal(tablePath, updated.StatTablePath);
        Assert.Equal("Enhanced Havoc Shotgun", updated.DisplayName);
        var dmgMid = Assert.Single(updated.Properties, property =>
            property.AssetRole == WeaponRoles.Stats && property.RawName == "DmgMid");
        Assert.True(dmgMid.Editable);
        Assert.Equal("6.6", dmgMid.RawValue);
        Assert.Equal(6.6, updated.Stats.DamageMid!.Value, 3);

        // The JSON-imported stats are applicable: stage a manual edit on the imported row and build.
        var change = WeaponModPlanner.PrepareChange(updated, new WeaponPropertyEdit(WeaponRoles.Stats, "DmgMid", "9.5"));
        var build = new WeaponModBuilder().Build(new WeaponModRequest
        {
            Target = updated,
            Mode = WeaponReplaceMode.EditProperties,
            Changes = [change],
            ModName = "HavocStatsJson",
            WorkspaceRoot = workspace.PathOf("workspace"),
            MappingsPath = TrimmedMappingsPath,
            ContainerOutput = WeaponContainerOutput.ClassicPak,
        });
        Assert.NotNull(build.PakPath);
        Assert.True(File.Exists(build.PakPath));
        Assert.Contains(build.Verification, line => line.Contains("Roundtrip stat table") && line.Contains("DmgMid=9.5"));
        Assert.Contains(build.Verification, line => line.StartsWith("Originals unchanged", StringComparison.Ordinal));
    }

    [Fact]
    public void RawImportIntake_CopiesIntoRawAssetsFolder_WritesSidecar_AndReloadsNextStart()
    {
        using var workspace = new TempWorkspace();
        var exported = Path.Combine(workspace.PathOf("fmodel"), "Pump_Ch4_S2_Shotgun.fbx");
        Directory.CreateDirectory(Path.GetDirectoryName(exported)!);
        File.WriteAllText(exported, "placeholder-fbx");
        var rawFolder = workspace.PathOf(Path.Combine("raw", "RawAssets"));

        var result = RawImportIntakeService.Import(
            exported,
            rawFolder,
            "/Game/Weapons/FORT_Shotguns/Mesh/SK_Shotgun_Combat.SK_Shotgun_Combat",
            "SK_Shotgun_Combat");
        Assert.Equal("SK_Shotgun_Combat", result.AssetName);
        Assert.Equal(RawAssetKind.Mesh, result.Kind);
        Assert.Equal("/Game/Weapons/FORT_Shotguns/Mesh/SK_Shotgun_Combat", result.ContentPath);
        Assert.True(File.Exists(result.FilePath));
        Assert.True(File.Exists(result.SidecarPath));
        Assert.Equal("SK_Shotgun_Combat.fbx", Path.GetFileName(result.FilePath));
        Assert.Equal("placeholder-fbx", File.ReadAllText(result.FilePath));
        Assert.Equal(Path.GetFullPath(result.FilePath), Path.GetFullPath(result.FilePath));

        // Next start: Raw Assets tab enumerates the folder and opens the document with the sidecar target path.
        var editor = new RawAssetEditor(workspace.PathOf("previews"));
        var loaded = Directory.EnumerateFiles(rawFolder, "*", SearchOption.AllDirectories)
            .Where(RawAssetEditor.IsSupportedAssetFile)
            .Select(editor.Open)
            .ToList();
        var document = Assert.Single(loaded);
        Assert.Equal("SK_Shotgun_Combat", document.AssetName);
        Assert.Equal(RawAssetKind.Mesh, document.Kind);
        Assert.Equal("/Game/Weapons/FORT_Shotguns/Mesh/SK_Shotgun_Combat", document.ContentPath);
        Assert.Equal(Path.GetFullPath(result.FilePath), document.FilePath);
        Assert.Equal(RawAssetEditor.SidecarPathFor(result.FilePath), document.SidecarPath);
        Assert.NotNull(document.PreviewPath ?? document.SidecarPath);

        // Importing a texture and sound reference also lands in the same raw folder with its own sidecar.
        var soundSource = Path.Combine(workspace.PathOf("fmodel"), "SL_Radical_PumpShotgun_Fire.wav");
        File.WriteAllBytes(soundSource, [0x52, 0x49, 0x46, 0x46, 0x24, 0x00, 0x00, 0x00, 0x57, 0x41, 0x56, 0x45]);
        var sound = RawImportIntakeService.Import(
            soundSource,
            rawFolder,
            "/RadicalWeaponsGameplay/Weapons/RadicalShotgunPump/Audio/SL_Radical_PumpShotgun_Fire_Weapon.0",
            "SL_Radical_PumpShotgun_Fire_Weapon");
        Assert.Equal(RawAssetKind.Sound, sound.Kind);
        Assert.Equal("/RadicalWeaponsGameplay/Weapons/RadicalShotgunPump/Audio/SL_Radical_PumpShotgun_Fire_Weapon", sound.ContentPath);
        Assert.True(File.Exists(sound.FilePath));
        Assert.Equal(2, Directory.EnumerateFiles(rawFolder, "*", SearchOption.AllDirectories).Count(RawAssetEditor.IsSupportedAssetFile));
    }

    [Fact]
    public void HavocToPump_ReplacementBuild_RenamesZenExport_AndBuildsVerifiedPak()
    {
        using var workspace = new TempWorkspace();
        var sourceDir = CopyReal(workspace, "source", HavocFile, HavocJson, "AthenaRangedWeapons.uasset", PumpFile);
        var havocPath = Path.Combine(sourceDir, HavocFile);
        var pumpPath = Path.Combine(sourceDir, PumpFile);
        var havocSha = Sha256(havocPath);
        var pumpSha = Sha256(pumpPath);

        var scan = new WeaponAssetReader { MappingsPath = TrimmedMappingsPath }
            .Scan(havocPath, new ItemScanOptions { UseCache = false, ResolveNearbyDataTables = true });
        var target = Assert.Single(scan.Items);
        var replacement = WeaponAssetReader.ReadSingleForValidation(pumpPath, TrimmedMappingsPath);
        var changes = WeaponModPlanner.PlanReplacementChanges(target, replacement, WeaponReplaceMode.ReplaceWithExisting);
        Assert.Contains(changes, change => change.PropertyName == "WeaponStatHandle" && change.NewRaw.Contains(StandardRow));
        Assert.Contains(changes, change => change.PropertyName == "AssetFile");

        var result = new WeaponModBuilder().Build(new WeaponModRequest
        {
            Target = target,
            Mode = WeaponReplaceMode.ReplaceWithExisting,
            ReplacementSource = replacement,
            Changes = changes,
            ModName = "HavocToPump",
            WorkspaceRoot = workspace.PathOf("workspace"),
            MappingsPath = TrimmedMappingsPath,
            ContainerOutput = WeaponContainerOutput.ClassicPak,
        });

        Assert.NotNull(result.PakPath);
        Assert.True(File.Exists(result.PakPath));
        Assert.Contains(result.Verification, line =>
            line.Contains("Replacement staged") &&
            line.Contains("export name 'WID_Shotgun_Standard_Athena_SR_Ore_T03' → 'WID_Shotgun_RadicalPump_Athena_UR'") &&
            line.Contains("preserved"));
        Assert.Contains(result.Verification, line => line.StartsWith("Originals unchanged", StringComparison.Ordinal));

        // The staged WID is readable again under the target export name and keeps the Pump properties.
        var staged = Directory.EnumerateFiles(result.StagingDirectory, HavocFile, SearchOption.AllDirectories).Single();
        var stagedRecord = WeaponAssetReader.ReadSingleForValidation(staged, TrimmedMappingsPath);
        Assert.Equal("WID_Shotgun_RadicalPump_Athena_UR", stagedRecord.Id);
        Assert.Equal("Pump Shotgun", stagedRecord.DisplayName);
        Assert.Equal("Legendary", stagedRecord.Rarity);
        Assert.Equal(StandardRow, stagedRecord.StatRowName);
        Assert.Equal(havocSha, Sha256(havocPath));
        Assert.Equal(pumpSha, Sha256(pumpPath));
    }

    [Fact]
    public void ItemJsonService_ReadPropertyTree_UsesFModelSidecar_ForUnreadableModernWid()
    {
        using var workspace = new TempWorkspace();
        var sourceDir = CopyReal(workspace, "source", HavocFile, HavocJson);
        var tree = ItemJsonService.ReadPropertyTree(Path.Combine(sourceDir, HavocFile), TrimmedMappingsPath);
        Assert.Contains(tree, node => node.Name == "ItemName" && node.DisplayValue == "Enhanced Havoc Shotgun");
        Assert.Contains(tree, node => node.Name == "DataList[2].PickupSkeletalMesh" && node.DisplayValue == "Pump_Ch4_S2_Shotgun");
        Assert.Contains(tree, node => node.Name == "WeaponStatHandle.RowName" && node.DisplayValue == "Shotgun_Radical_Pump_Athena_UR_Ore_T03");
    }

    [Fact]
    public void RawAssetReference_MarksCookableReferencesOnly()
    {
        var mesh = RawAssetReference.Parse("/Game/Weapons/FORT_Shotguns/Mesh/SK_Shotgun_Combat.SK_Shotgun_Combat", "WeaponMeshOverride");
        var sound = RawAssetReference.Parse("/Game/Sounds/Fort_Weapons/Shotgun/Combat/Shotgun_Combat_Pickup_Cue.Shotgun_Combat_Pickup_Cue", "PickupSoundLibraries[0]");
        var texture = RawAssetReference.Parse("/Game/UI/Foundation/Textures/Icons/ItemTypes/T-Icon-Shotgun-32.0", "MiniMapIconBrush.ResourceObject");
        var blueprint = RawAssetReference.Parse("/Game/Weapons/FORT_Shotguns/Blueprints/B_Shotgun_Standard_TopTier_Athena.B_Shotgun_Standard_TopTier_Athena_C", "WeaponActorClass");
        Assert.NotNull(mesh);
        Assert.Equal("SK_Shotgun_Combat", mesh!.AssetName);
        Assert.Equal("/Game/Weapons/FORT_Shotguns/Mesh/SK_Shotgun_Combat", mesh.PackagePath);
        Assert.True(mesh.NeedsCook);
        Assert.NotNull(sound);
        Assert.True(sound!.IsSound && sound.NeedsCook);
        Assert.NotNull(texture);
        Assert.True(texture!.IsTexture && texture.IsIcon && texture.NeedsCook);
        Assert.Equal("T-Icon-Shotgun-32", texture.AssetName);
        Assert.NotNull(blueprint);
        Assert.False(blueprint!.NeedsCook);
    }
}
