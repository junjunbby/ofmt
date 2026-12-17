using System.Text;
using System.Xml.Linq;
using OnyxStudio.AppLogic;
using OnyxStudio.WeaponFixtureGenerator;
using OnyxStudio.Weapons.Models;
using OnyxStudio.Weapons.Services;
using UAssetAPI;
using UAssetAPI.ExportTypes;
using UAssetAPI.PropertyTypes.Objects;
using UAssetAPI.PropertyTypes.Structs;
using UAssetAPI.UnrealTypes;

namespace OnyxStudio.Tests;

public sealed class RoundBTests
{
    private sealed class TempWorkspace : IDisposable
    {
        public TempWorkspace(bool splitExports = false)
        {
            Root = TestPaths.NewOutput("roundb");
            Fixture = WeaponFixtureSet.Generate(Path.Combine(Root, "source"), splitExports);
            Paks = Path.Combine(Root, "Build", "FortniteGame", "Content", "Paks");
            Directory.CreateDirectory(Paks);
        }

        public string Root { get; }
        public WeaponFixtureSet.GeneratedFixtureSet Fixture { get; }
        public string Paks { get; }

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

    private static UAssetTreeNode FindNode(IEnumerable<UAssetTreeNode> nodes, string name) =>
        Flatten(nodes).First(node => node.Name == name);

    private static IEnumerable<UAssetTreeNode> Flatten(IEnumerable<UAssetTreeNode> nodes)
    {
        foreach (var node in nodes)
        {
            yield return node;
            foreach (var child in Flatten(node.Children))
            {
                yield return child;
            }
        }
    }

    private static void WriteMinimalUsmap(string path)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
        using var stream = File.Create(path);
        using var writer = new BinaryWriter(stream);
        writer.Write((ushort)0x30C4);
        writer.Write((byte)0);
        writer.Write((byte)0);
        writer.Write((uint)12);
        writer.Write((uint)12);
        writer.Write(0);
        writer.Write(0);
        writer.Write(0);
    }

    [Fact]
    public void UnknownProperty_IsEditableAsHex_RoundTripsAndReportsPreciseErrors()
    {
        using var workspace = new TempWorkspace();
        var unknownPath = Path.Combine(workspace.Root, "UnknownAsset.uasset");
        var asset = new UAsset(workspace.Fixture.RiflePath, EngineVersion.VER_UE4_26);
        var export = (NormalExport)asset.Exports[0];
        var customType = "MyCustomProperty";
        asset.AddNameReference(new FString(customType));
        var unknown = new UnknownPropertyData(new FName(asset, "CustomBlob"))
        {
            SerializingPropertyType = new FString(customType),
            Value = [0x01, 0x02, 0x03, 0x04],
        };
        export.Data.Add(unknown);
        asset.AddNameReference(new FString("VectorProperty"));
        asset.AddNameReference(new FString("Vector"));
        export.Data.Add(new UAssetAPI.PropertyTypes.Structs.VectorPropertyData(new FName(asset, "Location"))
        {
            Value = new FVector { X = 1, Y = 2, Z = 3 },
        });
        asset.Write(unknownPath);

        var workbench = UAssetWorkbench.Open(unknownPath);
        var node = FindNode(workbench.BuildExportTree(0), "CustomBlob");
        Assert.True(node.Editable);
        Assert.Equal("01 02 03 04", node.RawValue);
        Assert.Contains(customType, node.Type);

        var error = Assert.Throws<InvalidOperationException>(() => workbench.SetValue(0, node.Path, "ZZ"));
        Assert.Contains("UnknownAsset.uasset", error.Message);
        Assert.Contains("CustomBlob", error.Message);
        Assert.Contains("ZZ", error.Message);
        Assert.Empty(workbench.GetPendingChanges());

        var vectorNode = FindNode(workbench.BuildExportTree(0), "Location");
        Assert.True(vectorNode.Editable);
        Assert.Contains("X=1", vectorNode.RawValue);
        workbench.SetValue(0, vectorNode.Path, "X=4, Y=5, Z=6");
        var badVector = Assert.Throws<InvalidOperationException>(() => workbench.SetValue(0, vectorNode.Path, "X=abc"));
        Assert.Contains("Location", badVector.Message);
        Assert.Contains("X=abc", badVector.Message);

        workbench.SetValue(0, node.Path, "0A 0B FF");
        var pending = workbench.GetPendingChanges();
        Assert.Contains(pending, change => change.Name == "CustomBlob" && change.OldValue.Contains("01 02 03 04") && change.NewValue.Contains("0A 0B FF"));
        Assert.Contains(pending, change => change.Name == "Location" && change.NewValue.Contains("X=4"));

        var output = Path.Combine(workspace.Root, "out", "UnknownAsset.uasset");
        workbench.SaveBinary(output, splitExports: false);
        var reopened = UAssetWorkbench.Open(output);
        var readBack = FindNode(reopened.BuildExportTree(0), "CustomBlob");
        Assert.Equal("0A 0B FF", readBack.RawValue);
        var vectorReadBack = FindNode(reopened.BuildExportTree(0), "Location");
        Assert.Contains("X=4", vectorReadBack.RawValue);
        Assert.Contains("Y=5", vectorReadBack.RawValue);
        Assert.Contains("Z=6", vectorReadBack.RawValue);
        Assert.Empty(workbench.GetPendingChanges());
    }

    [Fact]
    public void PakBaseName_BuildsNameWithLoadOrderAnd_P_Ending()
    {
        Assert.Equal("MeinMod_P", WeaponModBuilder.BuildPakBaseName("MeinMod", null));
        Assert.Equal("MeinMod_P", WeaponModBuilder.BuildPakBaseName("MeinMod_P", null));
        Assert.Equal("pakchunk12_MeinMod_P", WeaponModBuilder.BuildPakBaseName("MeinMod", 12));
        Assert.Equal("pakchunk5_OldName_P", WeaponModBuilder.BuildPakBaseName("pakchunk3_OldName", 5));
        Assert.Equal("pakchunk0_Onyx_WeaponMod_P", WeaponModBuilder.BuildPakBaseName("", 0));
        var invalid = Assert.Throws<InvalidOperationException>(() => WeaponModBuilder.BuildPakBaseName("MeinMod", 10000));
        Assert.Contains("0 and 9999", invalid.Message);
    }

    [Fact]
    public void OneClick_LoadsChangesBuildsWithLoadOrderInstallsAndRollsBack()
    {
        using var workspace = new TempWorkspace();
        var sigSource = Path.Combine(workspace.Paks, "pakchunk0-WindowsClient.sig");
        var sigBytes = Encoding.UTF8.GetBytes("base-signature");
        File.WriteAllBytes(sigSource, sigBytes);
        var workflow = new OneClickModWorkflow();
        var result = workflow.Run(new OneClickModRequest
        {
            WeaponPath = workspace.Fixture.RiflePath,
            PresetId = ModPresetLibrary.InfiniteAmmoId,
            ModName = "EinKlick",
            PakLoadOrder = 77,
            WorkspaceRoot = Path.Combine(workspace.Root, "mods"),
            PaksFolder = workspace.Paks,
            Install = true,
        });

        Assert.Equal("pakchunk77_EinKlick_P", result.Build.PakBaseName);
        Assert.NotNull(result.Build.PakPath);
        Assert.True(File.Exists(result.Build.PakPath));
        Assert.Contains("Infinite ammo", result.PresetSummary);
        Assert.Contains(result.Changes, change => change.PropertyName == "MaxSpareAmmo" && change.NewRaw == "999999");
        Assert.NotNull(result.ConflictReport);
        Assert.NotNull(result.Install);
        var installedPak = Path.Combine(workspace.Paks, "pakchunk77_EinKlick_P.pak");
        var installedSig = Path.Combine(workspace.Paks, "pakchunk77_EinKlick_P.sig");
        Assert.True(File.Exists(installedPak));
        Assert.True(File.Exists(installedSig));
        Assert.Equal(sigBytes, File.ReadAllBytes(installedSig));
        Assert.Contains("One-click finished", result.Summary);

        var rollback = new ModInstallerService().Rollback(workspace.Paks, result.Build.PakBaseName);
        Assert.False(File.Exists(installedPak));
        Assert.False(File.Exists(installedSig));
        Assert.Contains(installedPak, rollback.RemovedFiles);
    }

    [Fact]
    public void ReferenceSwap_ReplacesSoftObjectReferenceWithReadBack()
    {
        using var workspace = new TempWorkspace();
        var beforeHash = WeaponAssetReader.ComputeSha256(workspace.Fixture.RiflePath);
        var workbench = UAssetWorkbench.Open(workspace.Fixture.RiflePath);
        var ammoNode = FindNode(workbench.BuildExportTree(0), "AmmoData");
        Assert.Contains("SoftObject", ammoNode.Type);
        var output = Path.Combine(workspace.Root, "swap", Path.GetFileName(workspace.Fixture.RiflePath));
        var result = ReferenceSwapService.Swap(
            workspace.Fixture.RiflePath, 0, ammoNode.Path, WeaponFixtureSet.ShotgunAmmo, output, splitExports: false);
        Assert.Contains("Read back verified", result.Summary);
        Assert.Equal(WeaponFixtureSet.ShotgunAmmo, result.NewValue);
        Assert.Equal(beforeHash, WeaponAssetReader.ComputeSha256(workspace.Fixture.RiflePath));
        var reopened = UAssetWorkbench.Open(output);
        Assert.Equal(WeaponFixtureSet.ShotgunAmmo, FindNode(reopened.BuildExportTree(0), "AmmoData").Value);

        var scalarNode = FindNode(workbench.BuildExportTree(0), "MinLevel");
        var notReference = Assert.Throws<InvalidOperationException>(() => ReferenceSwapService.Swap(
            workspace.Fixture.RiflePath, 0, scalarNode.Path, "/Game/Other.Asset", Path.Combine(workspace.Root, "swap", "Bad.uasset"), splitExports: false));
        Assert.Contains("not a soft object", notReference.Message);
        var samePath = Assert.Throws<InvalidOperationException>(() => ReferenceSwapService.Swap(
            workspace.Fixture.RiflePath, 0, ammoNode.Path, WeaponFixtureSet.ShotgunAmmo, workspace.Fixture.RiflePath, splitExports: false));
        Assert.Contains("never overwritten", samePath.Message);
    }

    [Fact]
    public void WorkspaceTabs_MapModToolsToItemTab()
    {
        Assert.Equal(MainTab.ItemModding, WorkspaceTabs.TabForWorkspace(WorkspaceTabs.WorkspaceModTools));
        Assert.True(WorkspaceTabs.IsItemSubWorkspace(WorkspaceTabs.WorkspaceModTools));
        Assert.Equal(WorkspaceTabs.WorkspaceModTools, WorkspaceTabs.LastItemWorkspace(WorkspaceTabs.WorkspaceModTools));
        Assert.Equal("ITEM MODDING · MOD TOOLS", WorkspaceTabs.ModeLabelFor("ModTools"));
    }

    [Fact]
    public void PropertyTree_ShowsHumanLabelsUnits_AndSearchMatchesLabelUnitTypeValue()
    {
        using var workspace = new TempWorkspace();
        var workbench = UAssetWorkbench.Open(workspace.Fixture.DataTablePath);
        var tree = workbench.BuildExportTree(0);
        var damage = FindNode(tree, "DmgMid");
        Assert.Equal("Damage (mid range)", damage.Label);
        Assert.Equal("damage", damage.Unit);
        Assert.Contains("Damage (mid range)", damage.DisplayName);
        Assert.Contains("damage", damage.DisplayName);

        Assert.True(UAssetTreeFilter.Matches(damage, "Damage (mid range)"));
        Assert.True(UAssetTreeFilter.Matches(damage, "damage"));
        Assert.True(UAssetTreeFilter.Matches(damage, "Float"));
        var dmgClose = FindNode(tree, "DmgPB");
        Assert.True(UAssetTreeFilter.Matches(dmgClose, "31"));
        var fireRate = FindNode(tree, "FiringRate");
        Assert.Equal("Fire rate", fireRate.Label);
        Assert.Equal("shots/s", fireRate.Unit);
    }

    [Fact]
    public void UnchangedAsset_SavesByteIdentical_ForSingleAndSplitAssets()
    {
        using var workspace = new TempWorkspace(splitExports: true);
        var sourceAsset = workspace.Fixture.RiflePath;
        var outPath = Path.Combine(workspace.Root, "out", "ByteIdentical", Path.GetFileName(sourceAsset));
        var workbench = UAssetWorkbench.Open(sourceAsset);
        var result = workbench.SaveBinary(outPath, splitExports: true);
        Assert.Contains("byte-identical", result.Summary, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("Read-back check passed", result.Summary);
        Assert.Equal(File.ReadAllBytes(sourceAsset), File.ReadAllBytes(result.OutputAssetPath));
        Assert.Equal(File.ReadAllBytes(Path.ChangeExtension(sourceAsset, ".uexp")), File.ReadAllBytes(Path.ChangeExtension(result.OutputAssetPath, ".uexp")));

        var singleFixture = WeaponFixtureSet.Generate(Path.Combine(workspace.Root, "single"), splitExports: false);
        var singleOut = Path.Combine(workspace.Root, "out", "ByteIdenticalSingle", Path.GetFileName(singleFixture.RiflePath));
        var singleWorkbench = UAssetWorkbench.Open(singleFixture.RiflePath);
        var singleResult = singleWorkbench.SaveBinary(singleOut, splitExports: false);
        Assert.Single(singleResult.OutputFiles);
        Assert.Contains("byte-identical", singleResult.Summary, StringComparison.OrdinalIgnoreCase);
        Assert.Equal(File.ReadAllBytes(singleFixture.RiflePath), File.ReadAllBytes(singleResult.OutputAssetPath));
    }

    [Fact]
    public void RoundTripGuard_BlocksAnyByteDeviation()
    {
        using var workspace = new TempWorkspace(splitExports: true);
        var baseline = UAssetRoundTripGuard.Capture(workspace.Fixture.RiflePath);
        var staged = Path.Combine(workspace.Root, "staged", Path.GetFileName(workspace.Fixture.RiflePath));
        Directory.CreateDirectory(Path.GetDirectoryName(staged)!);
        UAssetRoundTripGuard.WriteBaseline(baseline, staged);
        var ok = UAssetRoundTripGuard.VerifyStaged(baseline, staged);
        Assert.Contains("byte-identical", ok);

        var uexp = Path.ChangeExtension(staged, ".uexp");
        var bytes = File.ReadAllBytes(uexp);
        bytes[^1] ^= 0xFF;
        File.WriteAllBytes(uexp, bytes);
        var error = Assert.Throws<InvalidDataException>(() => UAssetRoundTripGuard.VerifyStaged(baseline, staged));
        Assert.Contains("Round-trip block", error.Message);
        Assert.Contains("Saving blocked", error.Message);
        Assert.Contains("first difference", error.Message);
    }

    [Fact]
    public void StatEditor_ResolvesWeaponStatHandle_ShowsTable_AndWritesVerifiedOverride()
    {
        using var workspace = new TempWorkspace();
        var editor = new WeaponStatEditor();
        var document = editor.Load(workspace.Fixture.RiflePath);
        Assert.Equal(WeaponFixtureSet.RifleStem, document.WeaponId);
        Assert.Equal("WeaponStatHandle", document.HandlePropertyName);
        Assert.Equal(WeaponFixtureSet.TableStem, document.TableName);
        Assert.Equal(WeaponFixtureSet.RifleRow, document.RowName);
        var damage = document.Values.Single(value => value.Name == "DmgMid");
        Assert.Equal("Damage (mid range)", damage.Label);
        Assert.Equal("damage", damage.Unit);
        Assert.Equal("25.07", damage.Value);
        Assert.StartsWith("25.06", damage.RawValue);
        Assert.True(damage.Editable);

        var outTable = Path.Combine(workspace.Root, "mod", "FortniteGame", "Content", "Athena", "Items", "Weapons", WeaponFixtureSet.TableStem + ".uasset");
        var originalHash = WeaponAssetReader.ComputeSha256(workspace.Fixture.DataTablePath);
        var result = editor.SaveOverride(document, outTable,
        [
            new WeaponStatChange("DmgMid", "99.5"),
            new WeaponStatChange("ClipSize", "45"),
        ], splitExports: false);
        Assert.Contains("read back", result.Summary, StringComparison.OrdinalIgnoreCase);
        Assert.True(File.Exists(result.OutputTablePath));
        Assert.Equal(originalHash, WeaponAssetReader.ComputeSha256(workspace.Fixture.DataTablePath));

        var reopened = editor.Load(workspace.Fixture.RiflePath, explicitTablePath: result.OutputTablePath);
        Assert.Equal("99.5", reopened.Values.Single(value => value.Name == "DmgMid").RawValue);
        Assert.Equal("45", reopened.Values.Single(value => value.Name == "ClipSize").RawValue);
    }

    [Fact]
    public void StatEditor_UnresolvedRowOrMissingTable_FailsWithClearMessage()
    {
        using var workspace = new TempWorkspace();
        var edits = WeaponFixtureSet.GenerateUAssetGuiEdits(Path.Combine(workspace.Root, "edits"), splitExports: false);
        var editor = new WeaponStatEditor();

        var missingRow = Assert.Throws<InvalidDataException>(() => editor.Load(workspace.Fixture.RiflePath, explicitTablePath: edits.EditedTableMissingRifleRowPath));
        Assert.Contains(WeaponFixtureSet.RifleRow, missingRow.Message);
        Assert.Contains("was not found", missingRow.Message);
        Assert.Contains("Available rows", missingRow.Message);

        var emptyDir = Path.Combine(workspace.Root, "alone");
        Directory.CreateDirectory(emptyDir);
        var weaponAlone = Path.Combine(emptyDir, Path.GetFileName(workspace.Fixture.RiflePath));
        File.Copy(workspace.Fixture.RiflePath, weaponAlone);
        var noTable = Assert.Throws<InvalidDataException>(() => editor.Load(weaponAlone));
        Assert.Contains(WeaponFixtureSet.TableStem, noTable.Message);
        Assert.Contains("not found", noTable.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Presets_ApplyOpWeaponInfiniteAmmoAndRarity_WithSkipsAndValidation()
    {
        using var workspace = new TempWorkspace();
        var rifle = WeaponAssetReader.ReadSingleForValidation(workspace.Fixture.RiflePath);

        var op = ModPresetLibrary.Apply(rifle, ModPresetLibrary.OpWeaponId);
        Assert.Contains(op.Changes, change => change.PropertyName == "DmgPB" && change.NewRaw == "999");
        Assert.Contains(op.Changes, change => change.PropertyName == "FiringRate" && change.NewRaw == "20");
        Assert.Contains(op.Changes, change => change.PropertyName == "ClipSize" && change.NewRaw == "999");
        Assert.Contains("10 change(s)", op.Summary);

        var ammo = ModPresetLibrary.Apply(rifle, ModPresetLibrary.InfiniteAmmoId);
        Assert.Contains(ammo.Changes, change => change.PropertyName == "MaxSpareAmmo" && change.NewRaw == "999999");
        Assert.Contains(ammo.Changes, change => change.PropertyName == "ReloadTime" && change.NewRaw == "0.1");

        var rarity = ModPresetLibrary.Apply(rifle, ModPresetLibrary.RarityId, "Legendary");
        var rarityChange = Assert.Single(rarity.Changes);
        Assert.Equal("Rarity", rarityChange.PropertyName);
        Assert.Equal("EFortRarity::Legendary", rarityChange.NewRaw);

        var error = Assert.Throws<InvalidOperationException>(() => ModPresetLibrary.Apply(rifle, ModPresetLibrary.RarityId, "Nope"));
        Assert.Contains("Common", error.Message);
        Assert.Contains("Mythic", error.Message);
    }

    [Fact]
    public void BatchEdit_PreparesSeveralAssets_AndReportsPerAssetErrors()
    {
        using var workspace = new TempWorkspace();
        var service = new BatchEditService();
        var result = service.ApplyPreset(
            [workspace.Fixture.RiflePath, workspace.Fixture.ShotgunPath],
            ModPresetLibrary.InfiniteAmmoId);
        Assert.Equal(2, result.SucceededCount);
        Assert.Equal(0, result.FailedCount);
        Assert.All(result.Items, item => Assert.Contains(item.Changes, change => change.PropertyName == "ClipSize" && change.NewRaw == "999"));
        Assert.Contains("2 asset(s) prepared", result.Summary);

        var missing = Path.Combine(workspace.Root, "Missing.uasset");
        var mixed = service.ApplyPreset(
            [workspace.Fixture.RiflePath, missing],
            ModPresetLibrary.OpWeaponId);
        Assert.Equal(1, mixed.SucceededCount);
        Assert.Equal(1, mixed.FailedCount);
        Assert.False(mixed.Items.Single(item => item.WeaponPath == missing).Success);
        Assert.Contains("not found", mixed.Items.Single(item => item.WeaponPath == missing).Message, StringComparison.OrdinalIgnoreCase);

        var custom = service.ApplyEdits(
        [
            new BatchEditRequest(workspace.Fixture.RiflePath, [new ModPresetEdit(WeaponRoles.Weapon, "Rarity", "Mythic")]),
            new BatchEditRequest(workspace.Fixture.ShotgunPath, [new ModPresetEdit(WeaponRoles.Weapon, "NotAProperty", "1")]),
        ]);
        Assert.True(custom.Items[0].Success);
        Assert.Equal("EFortRarity::Mythic", custom.Items[0].Changes.Single().NewRaw);
        Assert.False(custom.Items[1].Success);
        Assert.Contains("was not found", custom.Items[1].Message);
    }

    [Fact]
    public void AssetRegistrySearch_AndReferencePicker_FilterWithoutExtractingPackages()
    {
        using var workspace = new TempWorkspace();
        var registry = Path.Combine(workspace.Root, "registry", "AssetRegistry.bin");
        Directory.CreateDirectory(Path.GetDirectoryName(registry)!);
        using (var stream = File.Create(registry))
        using (var writer = new BinaryWriter(stream))
        {
            writer.Write(new byte[] { 0, 0, 0, 0, 0xFF, 0x12 });
            foreach (var path in new[]
            {
                "/Game/Weapons/WID_TestRifle.WID_TestRifle",
                "/Game/Meshes/SM_Rock_01.SM_Rock_01",
                "/Game/Meshes/SK_Hero.SK_Hero",
                "/Game/Materials/MI_Gold.MI_Gold",
                "/Game/Textures/T_Gold_D.T_Gold_D",
                "/Game/Audio/SW_Click.SW_Click",
            })
            {
                writer.Write(Encoding.ASCII.GetBytes(path));
                writer.Write((byte)0);
            }
        }

        var located = AssetRegistrySearchService.LocateRegistryFile(Path.GetDirectoryName(registry)!);
        Assert.Equal(registry, located);
        var all = AssetRegistrySearchService.Search(registry);
        Assert.Equal(6, all.Entries.Count);
        Assert.Contains(all.Entries, entry => entry.PackagePath == "/Game/Weapons/WID_TestRifle" && entry.ClassName == "FortWeaponRangedItemDefinition");
        var rifle = AssetRegistrySearchService.Search(registry, "rifle");
        Assert.Single(rifle.Entries);
        Assert.Equal("WID_TestRifle", rifle.Entries[0].AssetName);

        var meshes = ReferencePicker.Pick(registry, "Mesh", "m");
        Assert.Equal(2, meshes.Matches.Count);
        Assert.Contains(meshes.Matches, entry => entry.AssetName == "SM_Rock_01");
        Assert.Contains(meshes.Matches, entry => entry.AssetName == "SK_Hero");
        Assert.Single(ReferencePicker.Pick(registry, "Material").Matches);
        Assert.Equal("MaterialInstanceConstant", ReferencePicker.Pick(registry, "Material").Matches[0].ClassName);
        Assert.Equal("T_Gold_D", ReferencePicker.Pick(registry, "Texture", "gold").Matches.Single().AssetName);
        Assert.Equal("SW_Click", ReferencePicker.Pick(registry, "Sound").Matches.Single().AssetName);
    }

    [Fact]
    public void Preflight_ChecksEmptyModName_EngineVersion_Usmap_InvalidAsset_AndPassesValidStaging()
    {
        using var workspace = new TempWorkspace(splitExports: false);
        var staging = Path.Combine(workspace.Root, "staging");
        var stagedAsset = Path.Combine(staging, "FortniteGame", "Content", "Athena", "Items", "Weapons", Path.GetFileName(workspace.Fixture.RiflePath));
        Directory.CreateDirectory(Path.GetDirectoryName(stagedAsset)!);
        File.Copy(workspace.Fixture.RiflePath, stagedAsset);
        var rifle = WeaponAssetReader.ReadSingleForValidation(workspace.Fixture.RiflePath);
        var changes = new[] { WeaponModPlanner.PrepareChange(rifle, new WeaponPropertyEdit(WeaponRoles.Weapon, "Rarity", "Legendary")) };

        var passed = ModPackagePreflight.Run(new ModPreflightRequest("MeinMod_P", staging, WeaponContainerOutput.ClassicPak, changes));
        Assert.True(passed.Passed, passed.Summary);
        Assert.Contains(passed.Checks, check => check.Id == "mod-name" && check.Detail.Contains("MeinMod_P.pak"));

        var empty = ModPackagePreflight.Run(new ModPreflightRequest("", Path.Combine(workspace.Root, "missing"), WeaponContainerOutput.ClassicPak, []));
        Assert.False(empty.Passed);
        Assert.Contains(empty.Checks, check => check.Id == "non-empty" && check.IsFail);
        Assert.Contains(empty.Checks, check => check.Id == "mod-name" && check.IsFail);
        Assert.Contains(empty.Checks, check => check.Id == "staging" && check.IsFail);

        var wrongEngine = ModPackagePreflight.Run(new ModPreflightRequest("MeinMod", staging, WeaponContainerOutput.ClassicPak, changes, EngineVersion: "5.3"));
        Assert.False(wrongEngine.Passed);
        Assert.Contains(wrongEngine.Checks, check => check.Id == "engine-version" && check.IsFail);

        var missingMap = ModPackagePreflight.Run(new ModPreflightRequest("MeinMod", staging, WeaponContainerOutput.ClassicPak, changes, MappingsPath: Path.Combine(workspace.Root, "nope.usmap")));
        Assert.False(missingMap.Passed);
        Assert.Contains(missingMap.Checks, check => check.Id == "mappings" && check.IsFail);

        var usmap = Path.Combine(workspace.Root, "14.60.usmap");
        WriteMinimalUsmap(usmap);
        var withMap = ModPackagePreflight.Run(new ModPreflightRequest("MeinMod", staging, WeaponContainerOutput.ClassicPak, changes, MappingsPath: usmap));
        Assert.True(withMap.Passed, withMap.Summary);
        Assert.Contains(withMap.Checks, check => check.Id == "mappings" && check.IsPass);

        var badStaging = Path.Combine(workspace.Root, "bad-staging");
        var badAsset = Path.Combine(badStaging, "FortniteGame", "Content", "Broken.uasset");
        Directory.CreateDirectory(Path.GetDirectoryName(badAsset)!);
        File.WriteAllBytes(badAsset, Enumerable.Repeat((byte)0xAB, 64).ToArray());
        var badResult = ModPackagePreflight.Run(new ModPreflightRequest("MeinMod", badStaging, WeaponContainerOutput.ClassicPak, changes));
        Assert.False(badResult.Passed);
        Assert.Contains(badResult.Checks, check => check.Id == "staged-assets" && check.IsFail);

        var missingStatTable = ModPackagePreflight.Run(new ModPreflightRequest(
            "MeinMod",
            staging,
            WeaponContainerOutput.ClassicPak,
            [WeaponModPlanner.PrepareChange(rifle, new WeaponPropertyEdit(WeaponRoles.Stats, "DmgPB", "77"))],
            Target: rifle));
        Assert.False(missingStatTable.Passed);
        Assert.Contains(missingStatTable.Checks, check => check.Id == "references" && check.IsFail);
    }

    [Fact]
    public void Installer_ChecksConflicts_BacksUp_CopiesSig_AndRollsBack()
    {
        using var workspace = new TempWorkspace();
        var sourceFolder = Path.Combine(workspace.Root, "output");
        Directory.CreateDirectory(sourceFolder);
        var pak = Path.Combine(sourceFolder, "MyMod_P.pak");
        File.WriteAllBytes(pak, Encoding.UTF8.GetBytes("new-pak-content"));
        var basePak = Path.Combine(workspace.Paks, "pakchunk0-WindowsClient.pak");
        File.WriteAllBytes(basePak, Encoding.UTF8.GetBytes("base-pak"));
        var baseSig = Path.Combine(workspace.Paks, "pakchunk0-WindowsClient.sig");
        var sigBytes = Encoding.UTF8.GetBytes("existing-signature-bytes");
        File.WriteAllBytes(baseSig, sigBytes);
        var oldMod = Path.Combine(workspace.Paks, "MyMod_P.pak");
        File.WriteAllBytes(oldMod, Encoding.UTF8.GetBytes("old-mod-content"));
        var oldModSig = Path.Combine(workspace.Paks, "MyMod_P.sig");
        File.WriteAllBytes(oldModSig, Encoding.UTF8.GetBytes("old-mod-sig"));

        var installer = new ModInstallerService();
        var report = installer.CheckConflicts("MyMod_P", [pak], workspace.Paks);
        Assert.True(report.CanProceed, report.Summary);
        Assert.Equal(2, report.Conflicts.Count);
        Assert.Equal(baseSig, report.SignatureSource);
        Assert.Contains(report.Conflicts, conflict => conflict.FileName == "MyMod_P.pak");
        Assert.Contains(report.Conflicts, conflict => conflict.FileName == "MyMod_P.sig");

        Assert.Throws<IOException>(() => installer.Install("MyMod_P", [pak], workspace.Paks, allowOverwrite: false));
        Assert.Equal("old-mod-content", File.ReadAllText(oldMod));

        var installed = installer.Install("MyMod_P", [pak], workspace.Paks, allowOverwrite: true);
        Assert.Equal("new-pak-content", File.ReadAllText(oldMod));
        Assert.Equal(sigBytes, File.ReadAllBytes(oldModSig));
        Assert.Contains("MyMod_P.pak", installed.BackedUpFiles);
        Assert.Contains("MyMod_P.sig", installed.BackedUpFiles);
        Assert.True(File.Exists(installed.ManifestPath));
        Assert.Equal("base-pak", File.ReadAllText(basePak));

        var manifest = installer.FindManifest(workspace.Paks, "MyMod_P");
        Assert.Equal(installed.ManifestPath, manifest);
        var rollback = installer.Rollback(workspace.Paks, "MyMod_P");
        Assert.Equal("old-mod-content", File.ReadAllText(oldMod));
        Assert.Equal("old-mod-sig", File.ReadAllText(oldModSig));
        Assert.Contains(oldMod, rollback.RestoredFiles);
        Assert.Null(installer.FindManifest(workspace.Paks, "MyMod_P"));
        Assert.Equal("base-pak", File.ReadAllText(basePak));

        // Clean install removes its own files without leaving a signature behind.
        var freshPak = Path.Combine(sourceFolder, "FreshMod_P.pak");
        File.WriteAllBytes(freshPak, Encoding.UTF8.GetBytes("fresh-pak"));
        var clean = installer.Install("FreshMod_P", [freshPak], workspace.Paks, allowOverwrite: true);
        var freshPakDest = Path.Combine(workspace.Paks, "FreshMod_P.pak");
        var freshSigDest = Path.Combine(workspace.Paks, "FreshMod_P.sig");
        Assert.True(File.Exists(freshPakDest));
        Assert.True(File.Exists(freshSigDest));
        var cleanRollback = installer.Rollback(workspace.Paks, "FreshMod_P", clean.ManifestPath);
        Assert.False(File.Exists(freshPakDest));
        Assert.False(File.Exists(freshSigDest));
        Assert.Contains(freshPakDest, cleanRollback.RemovedFiles);
    }

    [Fact]
    public void Installer_RejectsWrongName_AndMissingSignature()
    {
        using var workspace = new TempWorkspace();
        var sourceFolder = Path.Combine(workspace.Root, "output");
        Directory.CreateDirectory(sourceFolder);
        var pak = Path.Combine(sourceFolder, "MyMod_P.pak");
        File.WriteAllBytes(pak, Encoding.UTF8.GetBytes("pak"));
        var installer = new ModInstallerService();

        var badName = installer.CheckConflicts("MyMod", [pak], workspace.Paks);
        Assert.False(badName.CanProceed);
        Assert.Contains("_P", badName.Summary);

        var wrongFile = installer.CheckConflicts("Other_P", [pak], workspace.Paks);
        Assert.False(wrongFile.CanProceed);
        Assert.Contains("does not match package base", wrongFile.Summary);

        var noSig = installer.CheckConflicts("MyMod_P", [pak], workspace.Paks);
        Assert.False(noSig.CanProceed);
        Assert.False(noSig.SignatureAvailable);
        Assert.Contains(".sig", noSig.Summary);
        var missingPak = installer.CheckConflicts("MyMod_P", [Path.Combine(workspace.Root, "MyMod_P.pak")], workspace.Paks);
        Assert.False(missingPak.CanProceed);
        Assert.Contains("missing", missingPak.Summary, StringComparison.OrdinalIgnoreCase);

        var modified = Path.Combine(workspace.Paks, "pakchunk0-WindowsClient.sig");
        File.WriteAllBytes(modified, Encoding.UTF8.GetBytes("sig"));
        var installed = installer.Install("MyMod_P", [pak], workspace.Paks, allowOverwrite: true);
        var destination = Path.Combine(workspace.Paks, "MyMod_P.pak");
        File.WriteAllText(destination, "changed after install");
        var block = Assert.Throws<InvalidOperationException>(() => installer.Rollback(workspace.Paks, "MyMod_P"));
        Assert.Contains("changed after install", block.Message);
        var forcedRollback = installer.Rollback(workspace.Paks, "MyMod_P", installed.ManifestPath, force: true);
        Assert.Contains(destination, forcedRollback.RemovedFiles);
        Assert.False(File.Exists(destination));
    }

    [Fact]
    public void BatchBuild_AppliesPresetToSeveralAssets_BuildsInstallsAndReportsErrors()
    {
        using var workspace = new TempWorkspace();
        var sigSource = Path.Combine(workspace.Paks, "pakchunk0-WindowsClient.sig");
        File.WriteAllBytes(sigSource, Encoding.UTF8.GetBytes("base-signature"));
        var missing = Path.Combine(workspace.Root, "MissingWID.uasset");
        var result = new BatchModWorkflow().Run(new BatchBuildRequest
        {
            WeaponPaths = [workspace.Fixture.RiflePath, workspace.Fixture.ShotgunPath, missing],
            ModNamePrefix = "Massen",
            PresetId = ModPresetLibrary.InfiniteAmmoId,
            PakLoadOrder = 55,
            WorkspaceRoot = Path.Combine(workspace.Root, "batchmods"),
            PaksFolder = workspace.Paks,
            Install = true,
        });

        Assert.Equal(2, result.SucceededCount);
        Assert.Equal(1, result.FailedCount);
        Assert.Contains("2 succeeded, 1 failed", result.Summary);
        var built = result.Items.Where(item => item.Success).ToList();
        Assert.All(built, item => Assert.Contains("incl. .sig", item.Message));
        foreach (var item in built)
        {
            var package = item.Result!.Build.PakBaseName;
            Assert.StartsWith("pakchunk55_Massen_", package);
            Assert.EndsWith("_P", package);
            Assert.True(File.Exists(Path.Combine(workspace.Paks, package + ".pak")));
            Assert.True(File.Exists(Path.Combine(workspace.Paks, package + ".sig")));
            Assert.Contains(item.Result.Changes, change => change.PropertyName == "MaxSpareAmmo");
        }

        var failed = result.Items.Single(item => !item.Success);
        Assert.Contains("MissingWID", failed.Message);
        Assert.Throws<InvalidOperationException>(() => new BatchModWorkflow().Run(new BatchBuildRequest
        {
            WeaponPaths = [workspace.Fixture.RiflePath],
            PresetId = ModPresetLibrary.InfiniteAmmoId,
            WorkspaceRoot = Path.Combine(workspace.Root, "batchmods2"),
            Install = true,
        }));
    }

    [Fact]
    public void UnrealPak_IsUsedWhenConfigured_AndFailsClearlyWhenMissingOrBroken()
    {
        using var workspace = new TempWorkspace();
        var staging = Path.Combine(workspace.Root, "staging", "FortniteGame", "Content", "Data");
        Directory.CreateDirectory(staging);
        File.WriteAllBytes(Path.Combine(staging, "Test.uasset"), Enumerable.Repeat((byte)0x42, 64).ToArray());
        var pak = Path.Combine(workspace.Root, "out", "Broken_P.pak");
        var missingTool = Path.Combine(workspace.Root, "tools", "UnrealPak.exe");
        var missing = Assert.Throws<FileNotFoundException>(() =>
            PakPackService.CreateClassicPak(Path.Combine(workspace.Root, "staging"), pak, configuredUnrealPakPath: missingTool));
        Assert.Contains("UnrealPak", missing.Message);
        Assert.False(File.Exists(pak));

        Directory.CreateDirectory(Path.GetDirectoryName(missingTool)!);
        File.WriteAllText(missingTool, "not a real tool");
        Assert.NotNull(PakPackService.FindUnrealPak(missingTool));
        Assert.NotNull(PakPackService.FindUnrealPak(Path.GetDirectoryName(missingTool)));
        Assert.Null(PakPackService.FindUnrealPak(Path.Combine(workspace.Root, "nothing")));

        if (!OperatingSystem.IsWindows())
        {
            var script = Path.Combine(workspace.Root, "tools", "fake_unrealpak.sh");
            File.WriteAllText(script, "#!/bin/sh\necho fake unrealpak failure\nexit 3\n");
            File.SetUnixFileMode(script, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
            var brokenPak = Path.Combine(workspace.Root, "out", "BrokenScript_P.pak");
            var broken = Assert.Throws<InvalidDataException>(() =>
                PakPackService.CreateClassicPak(Path.Combine(workspace.Root, "staging"), brokenPak, configuredUnrealPakPath: script));
            Assert.Contains("UnrealPak failed", broken.Message);
            Assert.Contains("fake unrealpak failure", broken.Message);
            Assert.False(File.Exists(brokenPak));
        }
    }

    [Fact]
    public void PakPack_HandlesQuotedPathsWithSpaces_AndRemovesPakWhenRepakVerificationFails()
    {
        if (OperatingSystem.IsWindows())
        {
            return;
        }

        using var workspace = new TempWorkspace();
        var staging = Path.Combine(workspace.Root, "sta ging");
        var stagingContent = Path.Combine(staging, "FortniteGame", "Content");
        Directory.CreateDirectory(stagingContent);
        File.WriteAllBytes(Path.Combine(stagingContent, "Test File.uasset"), [1, 2, 3, 4, 5]);

        var okRepak = Path.Combine(workspace.Root, "tools", "fake_repak_ok.sh");
        Directory.CreateDirectory(Path.GetDirectoryName(okRepak)!);
        File.WriteAllText(okRepak, "#!/bin/sh\nif [ \"$1\" = \"info\" ]; then echo \"pak info ok\"; exit 0; fi\nif [ \"$1\" = \"list\" ]; then echo \"FortniteGame/Content/Test File.uasset\"; exit 0; fi\nexit 4\n");
        File.SetUnixFileMode(okRepak, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);

        var pak = Path.Combine(workspace.Root, "out dir", "Mod P.pak");
        var built = PakPackService.CreateClassicPak($"\"{staging}\"", $"\"{pak}\"", configuredRepakPath: okRepak);
        Assert.Equal(Path.GetFullPath(pak), built.PakPath);
        Assert.True(File.Exists(pak));
        Assert.Contains(built.Verification, line => line.StartsWith("repak (", StringComparison.Ordinal));

        var failingRepak = Path.Combine(workspace.Root, "tools", "fake_repak_fail.sh");
        File.WriteAllText(failingRepak, "#!/bin/sh\necho repak broke\nexit 3\n");
        File.SetUnixFileMode(failingRepak, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        var badPak = Path.Combine(workspace.Root, "out dir", "Bad P.pak");
        var failed = Assert.Throws<InvalidDataException>(() =>
            PakPackService.CreateClassicPak(staging, badPak, configuredRepakPath: failingRepak));
        Assert.Contains("repak info failed", failed.Message);
        Assert.False(File.Exists(badPak), "A failed verification must not leave a new .pak behind.");
    }

    [Fact]
    public void ModToolsWindow_HasAllRequiredElementsAndHandlers_AndXamlIsWellFormed()
    {
        var xamlPath = Path.Combine(TestPaths.Root, "src", "OnyxStudio.App", "MainWindow.xaml");
        var document = XDocument.Load(xamlPath);
        var xaml = File.ReadAllText(xamlPath);
        string[] requiredNames =
        [
            "ModToolsToggle", "ModToolsOverlay", "ModToolsStatusBar", "AssetPendingChangesText",
            "ModStatList", "ModPresetCombo", "ModRegistryResultsList", "ModOneClickButton",
            "ModUninstallButton", "ModBatchButton", "ModBatchBuildButton", "ModSwapReferenceButton",
            "ModSaveStatButton", "ModApplyPresetButton", "ModSearchRegistryButton", "ModPickReferencesButton",
            "ModUseUAssetSelectionButton", "ModWeaponPathBox", "ModMappingsBox", "ModPaksFolderBox",
            "ModLoadOrderBox", "ModInstallSummary", "ModBuildSummary", "ModToolsStatusText",
        ];
        var ids = document.Descendants()
            .Select(element => element.Attribute("AutomationProperties.AutomationId")?.Value)
            .Concat(document.Descendants().Select(element => element.Attribute(XNamespace.Get("http://schemas.microsoft.com/winfx/2006/xaml") + "Name")?.Value))
            .Where(value => value is not null)
            .ToHashSet(StringComparer.Ordinal);
        foreach (var name in requiredNames)
        {
            Assert.Contains(name, ids);
        }

        Assert.Contains("DisplayName" , xaml);
        Assert.Contains("PendingChangesSummary", xaml);
        var codeBehind = File.ReadAllText(Path.Combine(TestPaths.Root, "src", "OnyxStudio.App", "MainWindow.xaml.cs"));
        foreach (var handler in new[]
        {
            "ModToolsToggle_Click", "ModChooseWeapon_Click", "ModLoadWeapon_Click", "ModChooseMappings_Click",
            "ModChoosePaks_Click", "ModChooseWorkspace_Click", "ModApplyPreset_Click", "ModSaveStatOverride_Click",
            "ModOneClick_Click", "ModUninstall_Click", "ModBatch_Click", "ModBatchBuild_Click",
            "ModChooseRegistry_Click", "ModSearchRegistry_Click", "ModPickReferences_Click",
            "ModUseUAssetSelection_Click", "ModSwapReference_Click",
        })
        {
            Assert.Contains($"Click=\"{handler}\"", xaml);
            Assert.Contains($"void {handler}(", codeBehind);
        }

        var vm = File.ReadAllText(Path.Combine(TestPaths.Root, "src", "OnyxStudio.App", "ViewModels", "ModToolsViewModel.cs"));
        Assert.Contains("UnrealPakPath = _settings.UnrealPakPath", vm);
        Assert.Contains("RunBatchBuildAsync", vm);
        var settingsVm = File.ReadAllText(Path.Combine(TestPaths.Root, "src", "OnyxStudio.App", "ViewModels", "PathSettingsViewModel.cs"));
        Assert.Contains("UnrealPakPath", settingsVm);
    }

    [Fact]
    public void StructuredCodec_HandlesGuidDateTimeBoxAndPerPlatformArrays()
    {
        var guid = new GuidPropertyData(FName.DefineDummy(null, "G")) { Value = Guid.Parse("00112233-4455-6677-8899-aabbccddeeff") };
        Assert.True(StructuredValueCodec.TryDescribe(guid, out var guidType, out var guidText));
        Assert.Equal("Guid", guidType);
        Assert.Contains("00112233", guidText);
        Assert.True(StructuredValueCodec.TryApply(guid, "11111111-2222-3333-4444-555555555555", out var guidError), guidError);
        Assert.Equal(Guid.Parse("11111111-2222-3333-4444-555555555555"), guid.Value);
        Assert.False(StructuredValueCodec.TryApply(guid, "not-a-guid", out var badGuid));
        Assert.Contains("Guid", badGuid);

        var date = new DateTimePropertyData(FName.DefineDummy(null, "D")) { Value = new DateTime(2024, 5, 6, 7, 8, 9, DateTimeKind.Utc) };
        Assert.True(StructuredValueCodec.TryDescribe(date, out var dateType, out _));
        Assert.Equal("DateTime", dateType);
        Assert.True(StructuredValueCodec.TryApply(date, "2025-01-02T03:04:05.0000000Z", out var dateError), dateError);
        Assert.Equal(2025, date.Value.Year);

        var box = new BoxPropertyData(FName.DefineDummy(null, "B"))
        {
            Value = new TBox<FVector>(new FVector { X = 1, Y = 2, Z = 3 }, new FVector { X = 4, Y = 5, Z = 6 }, 1),
        };
        Assert.True(StructuredValueCodec.TryDescribe(box, out var boxType, out var boxText));
        Assert.Equal("TBox`1", boxType);
        Assert.Contains("Min=", boxText);
        Assert.Contains("Max=", boxText);
        Assert.True(StructuredValueCodec.TryApply(box, "Min=(X=10, Y=20, Z=30), Max=(X=40, Y=50, Z=60), IsValid=1", out var boxError), boxError);
        Assert.Equal(10, box.Value.Min.X);
        Assert.Equal(60, box.Value.Max.Z);

        var perPlatform = new PerPlatformFloatPropertyData(FName.DefineDummy(null, "P")) { Value = [1f, 2f] };
        Assert.True(StructuredValueCodec.TryDescribe(perPlatform, out var platformType, out var platformText));
        Assert.Contains("Single[]", platformType);
        Assert.Equal("1, 2", platformText);
        Assert.True(StructuredValueCodec.TryApply(perPlatform, "3.5, 4.5, 5.5", out var platformError), platformError);
        Assert.Equal([3.5f, 4.5f, 5.5f], perPlatform.Value);
    }

    [Fact]
    public void Rollback_RejectsManifestFileNamesThatEscapeThePaksFolder()
    {
        using var workspace = new TempWorkspace();
        File.WriteAllBytes(Path.Combine(workspace.Paks, "pakchunk0-WindowsClient.sig"), Encoding.UTF8.GetBytes("base-signature"));
        var sourceFolder = Path.Combine(workspace.Root, "output");
        Directory.CreateDirectory(sourceFolder);
        var newPak = Path.Combine(sourceFolder, "MyMod_P.pak");
        File.WriteAllBytes(newPak, Encoding.UTF8.GetBytes("new-pak"));
        var installer = new ModInstallerService();
        var installed = installer.Install("MyMod_P", [newPak], workspace.Paks, allowOverwrite: true);
        var victim = Path.Combine(Path.GetDirectoryName(workspace.Paks)!, "victim.txt");
        File.WriteAllText(victim, "keep me");

        var manifestText = File.ReadAllText(installed.ManifestPath);
        Assert.Contains("\"fileName\": \"MyMod_P.pak\"", manifestText);
        File.WriteAllText(installed.ManifestPath, manifestText.Replace("\"fileName\": \"MyMod_P.pak\"", "\"fileName\": \"../victim.txt\""));

        var blocked = Assert.Throws<InvalidDataException>(() => installer.Rollback(workspace.Paks, "MyMod_P", installed.ManifestPath));
        Assert.Contains("unsafe file name", blocked.Message);
        Assert.True(File.Exists(victim));
        Assert.Equal("keep me", File.ReadAllText(victim));
        Assert.True(File.Exists(Path.Combine(workspace.Paks, "MyMod_P.pak")));
        Assert.True(File.Exists(installed.ManifestPath));
    }

    [Fact]
    public void Rollback_CorruptOrMissingBackup_StopsBeforeRemovingInstalledFiles()
    {
        using var workspace = new TempWorkspace();
        var sigSource = Path.Combine(workspace.Paks, "pakchunk0-WindowsClient.sig");
        File.WriteAllBytes(sigSource, Encoding.UTF8.GetBytes("base-signature"));
        var existingPak = Path.Combine(workspace.Paks, "MyMod_P.pak");
        File.WriteAllBytes(existingPak, Encoding.UTF8.GetBytes("old-pak"));
        var sourceFolder = Path.Combine(workspace.Root, "output");
        Directory.CreateDirectory(sourceFolder);
        var newPak = Path.Combine(sourceFolder, "MyMod_P.pak");
        File.WriteAllBytes(newPak, Encoding.UTF8.GetBytes("new-pak"));
        var installer = new ModInstallerService();
        var installed = installer.Install("MyMod_P", [newPak], workspace.Paks, allowOverwrite: true);
        Assert.Equal("new-pak", File.ReadAllText(existingPak));
        var backupPak = Directory.GetFiles(installed.BackupDirectory, "MyMod_P.pak", SearchOption.AllDirectories).Single();
        File.WriteAllText(backupPak, "corrupted-backup");

        var blocked = Assert.Throws<InvalidDataException>(() => installer.Rollback(workspace.Paks, "MyMod_P", installed.ManifestPath));
        Assert.Contains("before removing", blocked.Message);
        Assert.True(File.Exists(existingPak));
        Assert.Equal("new-pak", File.ReadAllText(existingPak));

        File.Delete(backupPak);
        var missing = Assert.Throws<FileNotFoundException>(() => installer.Rollback(workspace.Paks, "MyMod_P", installed.ManifestPath));
        Assert.Contains("before removing", missing.Message);
        Assert.True(File.Exists(existingPak));
    }
}
