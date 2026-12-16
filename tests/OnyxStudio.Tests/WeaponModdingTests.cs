using System.Text.Json;
using OnyxStudio.WeaponFixtureGenerator;
using OnyxStudio.Weapons.Models;
using OnyxStudio.Weapons.Services;
using UAssetAPI;
using UAssetAPI.ExportTypes;
using UAssetAPI.PropertyTypes.Objects;
using UAssetAPI.PropertyTypes.Structs;
using UAssetAPI.UnrealTypes;

namespace OnyxStudio.Tests;

public sealed class WeaponModdingTests
{
    private sealed class TempWorkspace : IDisposable
    {
        public TempWorkspace(bool splitExports = false)
        {
            Root = TestPaths.NewOutput("weapons");
            Fixture = WeaponFixtureSet.Generate(Path.Combine(Root, "source"), splitExports);
        }

        public string Root { get; }

        public WeaponFixtureSet.GeneratedFixtureSet Fixture { get; }

        public string WorkspaceRoot => Path.Combine(Root, "mods");

        public string ScanContent => Path.Combine(Fixture.Root, "FortniteGame", "Content");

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
                // Best-effort temp cleanup.
            }
            catch (UnauthorizedAccessException)
            {
                // Best-effort temp cleanup.
            }
        }
    }

    private static WeaponRecord Rifle(WeaponFolderScanResult scan) =>
        scan.Weapons.Single(weapon => weapon.Id == WeaponFixtureSet.RifleStem);

    private static WeaponProperty Property(WeaponRecord weapon, string role, string rawName) =>
        weapon.Properties.Single(property => property.AssetRole == role && property.RawName == rawName);

    private static WeaponChange Change(IEnumerable<WeaponChange> changes, string role, string propertyName) =>
        changes.Single(change => change.AssetRole == role && change.PropertyName == propertyName);

    private static void ExtractPak(string pakPath, string destinationDirectory)
    {
        Directory.CreateDirectory(destinationDirectory);
        using var stream = new FileStream(pakPath, FileMode.Open, FileAccess.Read, FileShare.Read);
        var reader = new PakBuilder().Reader(stream);
        foreach (var entry in reader.Files())
        {
            var bytes = reader.Get(stream, entry);
            Assert.NotNull(bytes);
            var target = Path.Combine(destinationDirectory, entry.Replace('/', Path.DirectorySeparatorChar));
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            File.WriteAllBytes(target, bytes!);
        }
    }

    [Fact]
    public void Scan_ReadsWeaponsAndLinkedDataTable_WithRawAndReadableValues()
    {
        using var workspace = new TempWorkspace();
        var result = new WeaponAssetReader().Scan(workspace.ScanContent);

        Assert.Empty(result.Issues);
        Assert.Equal(2, result.Weapons.Count);
        Assert.Equal(2, result.CandidateAssetCount);
        Assert.Contains(Path.GetFileName(workspace.Fixture.DataTablePath), result.DataTablesFound);
        Assert.True(result.Container.LooseWeaponCandidateCount >= 2);
        Assert.False(result.Container.UsesIoStore);
        Assert.Contains("No Build.version", result.Container.Notes.Single(note => note.Contains("version", StringComparison.OrdinalIgnoreCase)));

        var rifle = Rifle(result);
        Assert.Equal("Assault Rifle", rifle.DisplayName);
        Assert.Equal(WeaponFixtureSet.RifleStem, rifle.Id);
        Assert.Equal("FortWeaponRangedItemDefinition", rifle.ClassName);
        Assert.Equal("EFortRarity::Rare", rifle.Rarity);
        Assert.Equal("Rare", rifle.RarityText);
        Assert.Equal("AthenaAmmoDataRifles", rifle.AmmoName);
        Assert.Equal("AthenaRangedWeapons", rifle.StatTableName);
        Assert.Equal(WeaponFixtureSet.RifleRow, rifle.StatRowName);
        Assert.True(rifle.HasLinkedStats);
        Assert.Equal(workspace.Fixture.DataTablePath, rifle.StatTablePath, ignoreCase: true);
        Assert.Empty(rifle.Warnings);

        Assert.Equal(31, rifle.Stats.DamageClose);
        Assert.Equal(25.07, rifle.Stats.DamageMid!.Value, 3);
        Assert.Equal(20.06, rifle.Stats.DamageLong!.Value, 3);
        Assert.Equal(5.5, rifle.Stats.FireRate!.Value, 3);
        Assert.Equal(30, rifle.Stats.MagazineSize);
        Assert.Equal(2.3, rifle.Stats.ReloadTime!.Value, 3);
        Assert.Equal(999, rifle.Stats.MaxSpareAmmo);
        Assert.Equal(1, rifle.Stats.PelletsPerShot);
        Assert.Equal(25.07 * 5.5, rifle.Stats.CalculatedDps!.Value, 3);
        Assert.Equal("31", rifle.DamageText);
        Assert.Equal("5.5", rifle.FireRateText);
        Assert.Equal("30", rifle.MagazineText);
        Assert.Equal("2.3", rifle.ReloadText);

        var damage = Property(rifle, WeaponRoles.Stats, "DmgMid");
        Assert.Equal("25.07", damage.RawValue);
        Assert.Equal("25.07 damage", damage.DisplayValue);
        Assert.True(damage.Editable);

        var fireRate = Property(rifle, WeaponRoles.Stats, "FiringRate");
        Assert.Equal("5.5", fireRate.RawValue);
        Assert.Equal("5.5 shots/s", fireRate.DisplayValue);

        var rarity = Property(rifle, WeaponRoles.Weapon, "Rarity");
        Assert.Equal("EFortRarity::Rare", rarity.RawValue);
        Assert.Equal("Rare", rarity.DisplayValue);
        Assert.True(rarity.Editable);
        Assert.Contains("EFortRarity::Legendary", rarity.Options!);

        var displayName = Property(rifle, WeaponRoles.Weapon, "DisplayName");
        Assert.Equal("Assault Rifle", displayName.RawValue);
        Assert.Equal("Assault Rifle", displayName.DisplayValue);
        Assert.False(displayName.Editable);

        var statHandle = Property(rifle, WeaponRoles.Weapon, "WeaponStatHandle");
        Assert.False(statHandle.Editable);
        Assert.Contains("AthenaRangedWeapons", statHandle.DisplayValue);
        Assert.Contains(WeaponFixtureSet.RifleRow, statHandle.DisplayValue);

        var ammo = Property(rifle, WeaponRoles.Weapon, "AmmoData");
        Assert.Equal(WeaponFixtureSet.RifleAmmo, ammo.RawValue);
        Assert.Equal("AthenaAmmoDataRifles", ammo.DisplayValue);
        Assert.False(ammo.Editable);

        var tier = Property(rifle, WeaponRoles.Weapon, "Tier");
        Assert.Equal("EFortItemTier::III", tier.RawValue);
        Assert.Equal("III", tier.DisplayValue);
        Assert.True(tier.Editable);

        Assert.True(rifle.RawPropertyCount >= 20);
        Assert.Equal(rifle.RawPropertyCount, rifle.Properties.Count);
        Assert.Contains("DmgMid", rifle.SearchText);
        Assert.Contains("AthenaAmmoDataRifles", rifle.SearchText);

        var shotgun = result.Weapons.Single(weapon => weapon.Id == WeaponFixtureSet.ShotgunStem);
        Assert.Equal("Pump Shotgun", shotgun.DisplayName);
        Assert.Equal("Epic", shotgun.RarityText);
        Assert.Equal(80, shotgun.Stats.DamageClose);
        Assert.Equal(10, shotgun.Stats.PelletsPerShot);
        Assert.Equal(60 * 1.5 * 10, shotgun.Stats.CalculatedDps!.Value, 3);
    }

    [Fact]
    public void Scan_SingleWidWithoutDataTable_WarnsAndShowsNoStats()
    {
        using var workspace = new TempWorkspace();
        var isolated = Directory.CreateDirectory(Path.Combine(workspace.Root, "isolated")).FullName;
        var copiedWid = Path.Combine(isolated, Path.GetFileName(workspace.Fixture.RiflePath));
        File.Copy(workspace.Fixture.RiflePath, copiedWid);

        var result = new WeaponAssetReader().Scan(isolated);
        var rifle = Assert.Single(result.Weapons);

        Assert.Equal(WeaponFixtureSet.RifleStem, rifle.Id);
        Assert.False(rifle.HasLinkedStats);
        Assert.Null(rifle.StatTablePath);
        Assert.Equal("AthenaRangedWeapons", rifle.StatTableName);
        Assert.Equal(WeaponFixtureSet.RifleRow, rifle.StatRowName);
        Assert.Contains(rifle.Warnings, warning => warning.Contains("AthenaRangedWeapons") && warning.Contains("not in the scanned folder"));
        Assert.Null(rifle.Stats.DamageClose);
        Assert.Null(rifle.Stats.FireRate);
        Assert.Equal("—", rifle.DamageText);
        Assert.Equal("EFortRarity::Rare", Property(rifle, WeaponRoles.Weapon, "Rarity").RawValue);
        Assert.DoesNotContain(rifle.Properties, property => property.AssetRole == WeaponRoles.Stats);
    }

    [Fact]
    public void Scan_LocalizedDisplayName_FallsBackToStem_AndShowsKeyAsReadableMarker()
    {
        using var workspace = new TempWorkspace(splitExports: true);
        var result = new WeaponAssetReader().Scan(workspace.Fixture.CustomPath);
        var custom = Assert.Single(result.Weapons);

        Assert.True(File.Exists(Path.ChangeExtension(workspace.Fixture.CustomPath, ".uexp")));
        Assert.Equal(WeaponFixtureSet.CustomStem, custom.Id);
        Assert.Equal(WeaponFixtureSet.CustomStem, custom.DisplayName);
        Assert.Equal("Legendary", custom.RarityText);
        Assert.Equal("AthenaAmmoDataShells", custom.AmmoName);
        Assert.False(custom.HasLinkedStats);
        var displayName = Property(custom, WeaponRoles.Weapon, "DisplayName");
        Assert.Equal("475FE13F463FF88844EDE0BED1EBCD93", displayName.RawValue);
        Assert.Equal("[localized text key: 475FE13F463FF88844EDE0BED1EBCD93]", displayName.DisplayValue);
        Assert.False(displayName.Editable);
    }

    [Fact]
    public void Scan_SplitExports_AreReadLikeSingleFiles()
    {
        using var workspace = new TempWorkspace(splitExports: true);
        Assert.True(File.Exists(Path.ChangeExtension(workspace.Fixture.RiflePath, ".uexp")));
        Assert.True(File.Exists(Path.ChangeExtension(workspace.Fixture.DataTablePath, ".uexp")));

        var result = new WeaponAssetReader().Scan(workspace.ScanContent);
        Assert.Equal(2, result.Weapons.Count);
        var rifle = Rifle(result);
        Assert.True(rifle.HasLinkedStats);
        Assert.Equal(25.07, rifle.Stats.DamageMid!.Value, 3);
        Assert.Empty(result.Issues);
    }

    [Fact]
    public void Query_FiltersBySearchRarityAmmoAndCompleteStats()
    {
        using var workspace = new TempWorkspace();
        var weapons = new WeaponAssetReader().Scan(workspace.ScanContent).Weapons;

        Assert.Equal(2, WeaponQuery.Filter(weapons, null).Count);
        Assert.Equal(WeaponFixtureSet.RifleStem, Assert.Single(WeaponQuery.Filter(weapons, "rifle")).Id);
        Assert.Equal(WeaponFixtureSet.ShotgunStem, Assert.Single(WeaponQuery.Filter(weapons, "pump")).Id);
        Assert.Equal(WeaponFixtureSet.RifleStem, Assert.Single(WeaponQuery.Filter(weapons, "5.5")).Id);
        Assert.Equal(WeaponFixtureSet.ShotgunStem, Assert.Single(WeaponQuery.Filter(weapons, "AthenaAmmoDataShells")).Id);
        Assert.Equal(WeaponFixtureSet.ShotgunStem, Assert.Single(WeaponQuery.Filter(weapons, "DmgPB 80")).Id);
        Assert.Equal(WeaponFixtureSet.ShotgunStem, Assert.Single(WeaponQuery.Filter(weapons, null, rarity: "Epic")).Id);
        Assert.Equal(WeaponFixtureSet.ShotgunStem, Assert.Single(WeaponQuery.Filter(weapons, null, rarity: "EFortRarity::Epic")).Id);
        Assert.Empty(WeaponQuery.Filter(weapons, null, rarity: "Mythic"));
        Assert.Equal(2, WeaponQuery.Filter(weapons, null, onlyWithStats: true).Count);
        Assert.Equal(WeaponFixtureSet.RifleStem, Assert.Single(WeaponQuery.Filter(weapons, "assault", rarity: "Rare", ammo: "AthenaAmmoDataRifles")).Id);
        Assert.Equal(["Epic", "Rare"], WeaponQuery.DistinctRarities(weapons));
        Assert.Equal(["AthenaAmmoDataRifles", "AthenaAmmoDataShells"], WeaponQuery.DistinctAmmoTypes(weapons));
    }

    [Fact]
    public void Planner_ValidatesChanges_AndBuildsBeforeAfterDiff()
    {
        using var workspace = new TempWorkspace();
        var rifle = Rifle(new WeaponAssetReader().Scan(workspace.ScanContent));

        var damage = WeaponModPlanner.PrepareChange(rifle, new WeaponPropertyEdit(WeaponRoles.Stats, "DmgMid", "99.5"));
        Assert.Equal("25.07", damage.OldRaw);
        Assert.Equal("99.5", damage.NewRaw);
        Assert.Equal("25.07 damage", damage.OldDisplay);
        Assert.Equal("99.5 damage", damage.NewDisplay);
        Assert.Equal("Damage (mid range) (DmgMid): 25.07 damage → 99.5 damage", damage.DisplayLine);
        Assert.Contains("raw 25.07 → 99.5", damage.DetailLine);

        var rarity = WeaponModPlanner.PrepareChange(rifle, new WeaponPropertyEdit(WeaponRoles.Weapon, "Rarity", "Mythic"));
        Assert.Equal("EFortRarity::Rare", rarity.OldRaw);
        Assert.Equal("EFortRarity::Mythic", rarity.NewRaw);
        Assert.Equal("Mythic", rarity.NewDisplay);

        var commaDecimal = WeaponModPlanner.PrepareChange(rifle, new WeaponPropertyEdit(WeaponRoles.Stats, "ReloadTime", "1,75"));
        Assert.Equal("1.75", commaDecimal.NewRaw);
        Assert.Equal("1.75 s", commaDecimal.NewDisplay);

        Assert.Throws<InvalidOperationException>(() =>
            WeaponModPlanner.PrepareChange(rifle, new WeaponPropertyEdit(WeaponRoles.Stats, "DmgMid", "-5")));
        Assert.Throws<InvalidOperationException>(() =>
            WeaponModPlanner.PrepareChange(rifle, new WeaponPropertyEdit(WeaponRoles.Stats, "DmgMid", "abc")));
        Assert.Throws<InvalidOperationException>(() =>
            WeaponModPlanner.PrepareChange(rifle, new WeaponPropertyEdit(WeaponRoles.Stats, "FiringRate", "NaN")));
        Assert.Throws<InvalidOperationException>(() =>
            WeaponModPlanner.PrepareChange(rifle, new WeaponPropertyEdit(WeaponRoles.Stats, "ClipSize", "30.5")));
        Assert.Throws<InvalidOperationException>(() =>
            WeaponModPlanner.PrepareChange(rifle, new WeaponPropertyEdit(WeaponRoles.Weapon, "WeaponStatHandle", "anything")));
        Assert.Throws<InvalidOperationException>(() =>
            WeaponModPlanner.PrepareChange(rifle, new WeaponPropertyEdit(WeaponRoles.Weapon, "Rarity", "SuperRare")));
        Assert.Throws<InvalidOperationException>(() =>
            WeaponModPlanner.PrepareChange(rifle, new WeaponPropertyEdit(WeaponRoles.Stats, "DmgMid", "25.07")));
        Assert.Throws<InvalidOperationException>(() =>
            WeaponModPlanner.PrepareChange(rifle, new WeaponPropertyEdit(WeaponRoles.Stats, "DoesNotExist", "1")));
        Assert.Throws<InvalidOperationException>(() =>
            WeaponModPlanner.PrepareChange(rifle, new WeaponPropertyEdit("BadRole", "DmgMid", "1")));
    }

    [Fact]
    public void Build_EditProperties_RoundtripThroughStagedFilesAndPak_WithBackupAndUnchangedOriginals()
    {
        using var workspace = new TempWorkspace();
        var scan = new WeaponAssetReader().Scan(workspace.ScanContent);
        var rifle = Rifle(scan);
        var originalWeaponHash = WeaponAssetReader.ComputeSha256(rifle.FilePath);
        var originalTableHash = WeaponAssetReader.ComputeSha256(rifle.StatTablePath!);

        var changes = new List<WeaponChange>
        {
            WeaponModPlanner.PrepareChange(rifle, new WeaponPropertyEdit(WeaponRoles.Stats, "DmgMid", "99.5")),
            WeaponModPlanner.PrepareChange(rifle, new WeaponPropertyEdit(WeaponRoles.Stats, "ClipSize", "45")),
            WeaponModPlanner.PrepareChange(rifle, new WeaponPropertyEdit(WeaponRoles.Stats, "FiringRate", "7.25")),
            WeaponModPlanner.PrepareChange(rifle, new WeaponPropertyEdit(WeaponRoles.Weapon, "Rarity", "Legendary")),
            WeaponModPlanner.PrepareChange(rifle, new WeaponPropertyEdit(WeaponRoles.Weapon, "MinLevel", "10")),
            WeaponModPlanner.PrepareChange(rifle, new WeaponPropertyEdit(WeaponRoles.Weapon, "HitNotifyDuration", "2.5")),
        };

        var result = new WeaponModBuilder().Build(new WeaponModRequest
        {
            Target = rifle,
            Mode = WeaponReplaceMode.EditProperties,
            Changes = changes,
            ModName = "TestMod",
            WorkspaceRoot = workspace.WorkspaceRoot,
            ContainerOutput = WeaponContainerOutput.ClassicPak,
        });

        Assert.Equal("TestMod", result.ModName);
        Assert.Equal("TestMod_P", result.PakBaseName);
        Assert.NotNull(result.PakPath);
        Assert.Equal("TestMod_P.pak", Path.GetFileName(result.PakPath));
        Assert.True(File.Exists(result.PakPath));
        Assert.True(new FileInfo(result.PakPath).Length > 0);
        Assert.Equal(6, result.Changes.Count);
        Assert.Null(result.UtocPath);
        Assert.Equal([result.PakPath], result.OutputFiles);
        Assert.True(File.Exists(result.ManifestPath));
        Assert.True(File.Exists(Path.Combine(result.WorkspaceDirectory, "changes.diff.txt")));
        Assert.Contains("TestMod_P", File.ReadAllText(Path.Combine(result.WorkspaceDirectory, "changes.diff.txt")));
        using (var manifest = JsonDocument.Parse(File.ReadAllText(result.ManifestPath)))
        {
            Assert.Equal("onyxstudio.weapon-mod/1", manifest.RootElement.GetProperty("schema").GetString());
            Assert.Equal("ClassicPak", manifest.RootElement.GetProperty("containerOutput").GetString());
            Assert.Equal(6, manifest.RootElement.GetProperty("changes").GetArrayLength());
            Assert.Equal(2, manifest.RootElement.GetProperty("backups").GetArrayLength());
            Assert.NotEmpty(manifest.RootElement.GetProperty("outputs").EnumerateArray().First().GetProperty("sha256").GetString()!);
        }

        // Backup exists and matches the untouched originals.
        var weaponBackup = Path.Combine(result.BackupDirectory, "FortniteGame", "Content", "Athena", "Items", "Weapons", Path.GetFileName(rifle.FilePath));
        var tableBackup = Path.Combine(result.BackupDirectory, "FortniteGame", "Content", "Athena", "Items", "Weapons", Path.GetFileName(rifle.StatTablePath!));
        Assert.True(File.Exists(weaponBackup));
        Assert.True(File.Exists(tableBackup));
        Assert.Equal(originalWeaponHash, WeaponAssetReader.ComputeSha256(weaponBackup));
        Assert.Equal(originalTableHash, WeaponAssetReader.ComputeSha256(tableBackup));
        Assert.Equal(originalWeaponHash, WeaponAssetReader.ComputeSha256(rifle.FilePath));
        Assert.Equal(originalTableHash, WeaponAssetReader.ComputeSha256(rifle.StatTablePath!));

        // Staging is split into .uasset + .uexp for WID and DataTable.
        var stagedRoot = result.StagingDirectory;
        var stagedWeaponsDir = Path.Combine(stagedRoot, "FortniteGame", "Content", "Athena", "Items", "Weapons");
        Assert.Equal(
            [
                "AthenaRangedWeapons.uasset",
                "AthenaRangedWeapons.uexp",
                "WID_Assault_Auto_Athena_R_Ore_T03.uasset",
                "WID_Assault_Auto_Athena_R_Ore_T03.uexp",
            ],
            Directory.EnumerateFiles(stagedWeaponsDir).Select(file => Path.GetFileName(file)!).OrderBy(name => name).ToArray());

        // Roundtrip: read staged files again with the reader.
        var stagedScan = new WeaponAssetReader().Scan(stagedRoot);
        Assert.Empty(stagedScan.Issues);
        var stagedRifle = Assert.Single(stagedScan.Weapons);
        Assert.Equal(WeaponFixtureSet.RifleStem, stagedRifle.Id);
        Assert.Equal("Assault Rifle", stagedRifle.DisplayName);
        Assert.True(stagedRifle.HasLinkedStats);
        Assert.Equal(99.5, stagedRifle.Stats.DamageMid!.Value, 3);
        Assert.Equal(45, stagedRifle.Stats.MagazineSize);
        Assert.Equal(7.25, stagedRifle.Stats.FireRate!.Value, 3);
        Assert.Equal(99.5 * 7.25, stagedRifle.Stats.CalculatedDps!.Value, 3);
        Assert.Equal("EFortRarity::Legendary", stagedRifle.Rarity);
        Assert.Equal("Legendary", stagedRifle.RarityText);
        Assert.Equal("10", Property(stagedRifle, WeaponRoles.Weapon, "MinLevel").RawValue);
        Assert.Equal("2.5 s", Property(stagedRifle, WeaponRoles.Weapon, "HitNotifyDuration").DisplayValue);
        Assert.Equal("99.5 damage", Property(stagedRifle, WeaponRoles.Stats, "DmgMid").DisplayValue);

        Assert.Contains(result.Verification, line => line.Contains("Roundtrip weapon") && line.Contains("MinLevel=10"));
        Assert.Contains(result.Verification, line => line.Contains("Roundtrip stat table") && line.Contains("ClipSize=45") && line.Contains("DmgMid=99.5"));
        Assert.Contains(result.Verification, line => line.StartsWith("Originals unchanged", StringComparison.Ordinal));
        Assert.Contains(result.Verification, line => line.Contains("Built-in PakReader") && line.Contains("V8B") && line.Contains("../../../"));
        Assert.Empty(result.Warnings);

        // Independent pak check and full read-back from the pak itself.
        using (var stream = new FileStream(result.PakPath!, FileMode.Open, FileAccess.Read, FileShare.Read))
        {
            var reader = new PakBuilder().Reader(stream);
            Assert.Equal("../../../", reader.GetMountPoint());
            Assert.Equal(PakVersion.V8B, reader.GetVersion());
            var entries = reader.Files().OrderBy(entry => entry).ToArray();
            Assert.Equal(4, entries.Length);
            Assert.Contains("FortniteGame/Content/Athena/Items/Weapons/WID_Assault_Auto_Athena_R_Ore_T03.uasset", entries);
            Assert.Contains("FortniteGame/Content/Athena/Items/Weapons/WID_Assault_Auto_Athena_R_Ore_T03.uexp", entries);
            Assert.Contains("FortniteGame/Content/Athena/Items/Weapons/AthenaRangedWeapons.uasset", entries);
            Assert.Contains("FortniteGame/Content/Athena/Items/Weapons/AthenaRangedWeapons.uexp", entries);

            var extractRoot = Path.Combine(workspace.Root, "pak-extracted");
            foreach (var entry in entries)
            {
                var bytes = reader.Get(stream, entry);
                Assert.NotNull(bytes);
                var target = Path.Combine(extractRoot, entry.Replace('/', Path.DirectorySeparatorChar));
                Directory.CreateDirectory(Path.GetDirectoryName(target)!);
                File.WriteAllBytes(target, bytes!);
            }
        }

        var pakScan = new WeaponAssetReader().Scan(Path.Combine(workspace.Root, "pak-extracted"));
        var pakRifle = Assert.Single(pakScan.Weapons);
        Assert.Equal(WeaponFixtureSet.RifleStem, pakRifle.Id);
        Assert.Equal(99.5, pakRifle.Stats.DamageMid!.Value, 3);
        Assert.Equal(45, pakRifle.Stats.MagazineSize);
        Assert.Equal(7.25, pakRifle.Stats.FireRate!.Value, 3);
        Assert.Equal("Legendary", pakRifle.RarityText);
        Assert.Equal("99.5 damage", Property(pakRifle, WeaponRoles.Stats, "DmgMid").DisplayValue);

        var repak = PakPackService.FindRepak();
        if (repak is not null)
        {
            Assert.Contains(result.Verification, line => line.StartsWith("repak (", StringComparison.Ordinal) && line.Contains("list contains all 4"));
            var info = ExternalToolLocator.Run(repak.ExecutablePath, ["info", result.PakPath!]);
            Assert.True(info.Success, info.CombinedOutput);
            Assert.Contains("../../../", info.StdOut);
            Assert.Contains("V8B", info.StdOut);
        }
    }

    [Fact]
    public void Build_EditOnlyWeaponProperty_StagesNoDataTable_AndEditsWidOnly()
    {
        using var workspace = new TempWorkspace();
        var rifle = Rifle(new WeaponAssetReader().Scan(workspace.ScanContent));
        var change = WeaponModPlanner.PrepareChange(rifle, new WeaponPropertyEdit(WeaponRoles.Weapon, "Rarity", "Mythic"));

        var result = new WeaponModBuilder().Build(new WeaponModRequest
        {
            Target = rifle,
            Mode = WeaponReplaceMode.EditProperties,
            Changes = [change],
            ModName = "RarityOnly",
            WorkspaceRoot = workspace.WorkspaceRoot,
        });

        var stagedFiles = Directory.EnumerateFiles(result.StagingDirectory, "*", SearchOption.AllDirectories)
            .Select(file => Path.GetFileName(file)!)
            .OrderBy(name => name)
            .ToArray();
        Assert.Equal(["WID_Assault_Auto_Athena_R_Ore_T03.uasset", "WID_Assault_Auto_Athena_R_Ore_T03.uexp"], stagedFiles);
        Assert.Single(Directory.GetFiles(result.BackupDirectory, "*", SearchOption.AllDirectories));
        Assert.Contains("AthenaRangedWeapons", string.Join(" ", new WeaponAssetReader().Scan(result.StagingDirectory).Weapons.Single().Warnings));
        var staged = new WeaponAssetReader().Scan(result.StagingDirectory).Weapons.Single();
        Assert.Equal("EFortRarity::Mythic", Property(staged, WeaponRoles.Weapon, "Rarity").RawValue);
        Assert.Equal("Mythic", staged.RarityText);
        Assert.Equal("AthenaRangedWeapons", staged.StatTableName);
        Assert.False(staged.HasLinkedStats);
    }

    [Fact]
    public void Build_ReplaceWithExisting_SwapsPackageUnderTargetName_WithDiffAndBackups()
    {
        using var workspace = new TempWorkspace();
        var scan = new WeaponAssetReader().Scan(workspace.ScanContent);
        var rifle = Rifle(scan);
        var shotgun = scan.Weapons.Single(weapon => weapon.Id == WeaponFixtureSet.ShotgunStem);
        var originalRifleHash = WeaponAssetReader.ComputeSha256(rifle.FilePath);
        var originalShotgunHash = WeaponAssetReader.ComputeSha256(shotgun.FilePath);
        var originalTableHash = WeaponAssetReader.ComputeSha256(rifle.StatTablePath!);

        var result = new WeaponModBuilder().Build(new WeaponModRequest
        {
            Target = rifle,
            Mode = WeaponReplaceMode.ReplaceWithExisting,
            ReplacementSource = shotgun,
            ModName = "SwapRifle",
            WorkspaceRoot = workspace.WorkspaceRoot,
        });

        Assert.Equal("SwapRifle_P", result.PakBaseName);
        Assert.Equal("SwapRifle_P.pak", Path.GetFileName(result.PakPath));
        Assert.Contains(result.Changes, change => change.PropertyName == "AssetFile" && change.OldDisplay == rifle.FileName && change.NewDisplay == shotgun.FileName);
        Assert.Contains(result.Changes, change => change.PropertyName == "Rarity" && change.OldRaw == "EFortRarity::Rare" && change.NewRaw == "EFortRarity::Epic");
        Assert.Contains(result.Changes, change => change.PropertyName == "WeaponStatHandle" && change.NewDisplay.Contains(WeaponFixtureSet.ShotgunRow));
        Assert.Contains(result.Changes, change => change.AssetRole == WeaponRoles.Stats && change.PropertyName == "DmgPB" && change.OldRaw == "31" && change.NewRaw == "80");
        Assert.Contains(result.Changes, change => change.PropertyName == "BulletsPerCartridge" && change.OldRaw == "1" && change.NewRaw == "10");

        var stagedFiles = Directory.EnumerateFiles(result.StagingDirectory, "*", SearchOption.AllDirectories)
            .Select(file => Path.GetRelativePath(result.StagingDirectory, file).Replace('\\', '/'))
            .OrderBy(name => name)
            .ToArray();
        Assert.Equal(
            [
                "FortniteGame/Content/Athena/Items/Weapons/WID_Assault_Auto_Athena_R_Ore_T03.uasset",
                "FortniteGame/Content/Athena/Items/Weapons/WID_Assault_Auto_Athena_R_Ore_T03.uexp",
            ],
            stagedFiles.ToArray());

        var stagedScan = new WeaponAssetReader().Scan(result.StagingDirectory);
        var stagedWeapon = Assert.Single(stagedScan.Weapons);
        Assert.Equal(WeaponFixtureSet.RifleStem, stagedWeapon.Id);
        Assert.Equal(WeaponFixtureSet.RifleStem, Path.GetFileNameWithoutExtension(stagedWeapon.FileName));
        Assert.Equal("FortWeaponRangedItemDefinition", stagedWeapon.ClassName);
        Assert.Equal("Pump Shotgun", stagedWeapon.DisplayName);
        Assert.Equal("Epic", stagedWeapon.RarityText);
        Assert.Equal("AthenaAmmoDataShells", stagedWeapon.AmmoName);
        Assert.Equal(WeaponFixtureSet.ShotgunRow, stagedWeapon.StatRowName);
        Assert.False(stagedWeapon.HasLinkedStats);
        Assert.Contains(stagedWeapon.Warnings, warning => warning.Contains("AthenaRangedWeapons"));
        Assert.Empty(stagedScan.Issues);

        Assert.Equal(originalRifleHash, WeaponAssetReader.ComputeSha256(rifle.FilePath));
        Assert.Equal(originalShotgunHash, WeaponAssetReader.ComputeSha256(shotgun.FilePath));
        Assert.Equal(originalTableHash, WeaponAssetReader.ComputeSha256(rifle.StatTablePath!));

        var backupFiles = Directory.EnumerateFiles(result.BackupDirectory, "*", SearchOption.AllDirectories).ToList();
        Assert.Contains(backupFiles, file => Path.GetFileName(file) == Path.GetFileName(rifle.FilePath));
        Assert.Contains(backupFiles, file => file.Contains(Path.Combine("Source", Path.GetFileName(shotgun.FilePath)), StringComparison.OrdinalIgnoreCase));
        Assert.Equal(originalShotgunHash, WeaponAssetReader.ComputeSha256(backupFiles.Single(file => file.Contains(Path.Combine("Source", Path.GetFileName(shotgun.FilePath)), StringComparison.OrdinalIgnoreCase))));
        Assert.Contains(result.Verification, line => line.Contains("Replacement staged") && line.Contains(WeaponFixtureSet.RifleStem) && line.Contains("preserved"));

        using (var stream = new FileStream(result.PakPath!, FileMode.Open, FileAccess.Read, FileShare.Read))
        {
            var reader = new PakBuilder().Reader(stream);
            var entries = reader.Files();
            Assert.Equal(2, entries.Length);
            Assert.DoesNotContain(entries, entry => entry.Contains("WID_Shotgun", StringComparison.OrdinalIgnoreCase));
            Assert.DoesNotContain(entries, entry => entry.Contains("AthenaRangedWeapons", StringComparison.OrdinalIgnoreCase));
        }
    }

    [Fact]
    public void Build_CustomAsset_ReplacesTargetAndRejectsNonWeaponAsset()
    {
        using var workspace = new TempWorkspace();
        var rifle = Rifle(new WeaponAssetReader().Scan(workspace.ScanContent));
        var customHash = WeaponAssetReader.ComputeSha256(workspace.Fixture.CustomPath);

        var result = new WeaponModBuilder().Build(new WeaponModRequest
        {
            Target = rifle,
            Mode = WeaponReplaceMode.CustomAsset,
            CustomAssetPath = workspace.Fixture.CustomPath,
            ModName = "CustomRifle",
            WorkspaceRoot = workspace.WorkspaceRoot,
        });

        Assert.Contains(result.Changes, change => change.PropertyName == "AssetFile" && change.NewDisplay == Path.GetFileName(workspace.Fixture.CustomPath));
        Assert.Contains(result.Changes, change => change.PropertyName == "Rarity" && change.OldRaw == "EFortRarity::Rare" && change.NewRaw == "EFortRarity::Legendary");
        Assert.Contains(result.Warnings, warning => warning.Contains("whole WID package", StringComparison.OrdinalIgnoreCase));
        Assert.Contains(result.Verification, line => line.Contains("export name") && line.Contains(WeaponFixtureSet.RifleStem));

        var staged = new WeaponAssetReader().Scan(result.StagingDirectory);
        var weapon = Assert.Single(staged.Weapons);
        Assert.Equal(WeaponFixtureSet.RifleStem, weapon.Id);
        Assert.Equal("Legendary", weapon.RarityText);
        Assert.Equal("AthenaAmmoDataShells", weapon.AmmoName);
        Assert.Equal(WeaponFixtureSet.RifleRow, weapon.StatRowName);
        var displayName = Property(weapon, WeaponRoles.Weapon, "DisplayName");
        Assert.Equal("[localized text key: 475FE13F463FF88844EDE0BED1EBCD93]", displayName.DisplayValue);
        Assert.Equal(WeaponFixtureSet.RifleStem, weapon.DisplayName);
        Assert.Equal(customHash, WeaponAssetReader.ComputeSha256(workspace.Fixture.CustomPath));
        Assert.Contains(
            Directory.EnumerateFiles(result.BackupDirectory, "*", SearchOption.AllDirectories),
            file => Path.GetFileName(file) == Path.GetFileName(workspace.Fixture.CustomPath));

        var customWorkspace = Path.Combine(workspace.Root, "mods-invalid-custom");
        var invalid = Assert.Throws<InvalidDataException>(() => new WeaponModBuilder().Build(new WeaponModRequest
        {
            Target = rifle,
            Mode = WeaponReplaceMode.CustomAsset,
            CustomAssetPath = workspace.Fixture.DataTablePath,
            ModName = "BrokenCustom",
            WorkspaceRoot = customWorkspace,
        }));
        Assert.Contains("weapon", invalid.Message, StringComparison.OrdinalIgnoreCase);
        Assert.False(Directory.Exists(customWorkspace));

        var sameWorkspace = Path.Combine(workspace.Root, "mods-same-source");
        var same = Assert.Throws<InvalidOperationException>(() => new WeaponModBuilder().Build(new WeaponModRequest
        {
            Target = rifle,
            Mode = WeaponReplaceMode.CustomAsset,
            CustomAssetPath = rifle.FilePath,
            ModName = "SameSource",
            WorkspaceRoot = sameWorkspace,
        }));
        Assert.Contains("target file itself", same.Message);
        Assert.False(Directory.Exists(sameWorkspace));
    }

    [Fact]
    public void Build_InvalidRequests_WriteNothingAndKeepWorkspaceClean()
    {
        using var workspace = new TempWorkspace();
        var rifle = Rifle(new WeaponAssetReader().Scan(workspace.ScanContent));
        var workspaceRoot = Path.Combine(workspace.Root, "mods-invalid");
        var builder = new WeaponModBuilder();

        var empty = Assert.Throws<InvalidOperationException>(() => builder.Build(new WeaponModRequest
        {
            Target = rifle,
            Mode = WeaponReplaceMode.EditProperties,
            WorkspaceRoot = workspaceRoot,
        }));
        Assert.Contains("at least one property change", empty.Message);

        var badValue = Assert.Throws<InvalidOperationException>(() => builder.Build(new WeaponModRequest
        {
            Target = rifle,
            Mode = WeaponReplaceMode.EditProperties,
            Changes =
            [
                new WeaponChange(WeaponRoles.Stats, "DmgMid", "Damage", "25.07", "-10", "25.07 damage", "-10 damage"),
            ],
            WorkspaceRoot = workspaceRoot,
        }));
        Assert.Contains("outside the allowed range", badValue.Message);

        var readOnly = Assert.Throws<InvalidOperationException>(() => builder.Build(new WeaponModRequest
        {
            Target = rifle,
            Mode = WeaponReplaceMode.EditProperties,
            Changes =
            [
                new WeaponChange(WeaponRoles.Weapon, "WeaponStatHandle", "Stat table row", "old", "new", "old", "new"),
            ],
            WorkspaceRoot = workspaceRoot,
        }));
        Assert.Contains("read-only", readOnly.Message);

        var noChange = Assert.Throws<InvalidOperationException>(() => builder.Build(new WeaponModRequest
        {
            Target = rifle,
            Mode = WeaponReplaceMode.EditProperties,
            Changes =
            [
                new WeaponChange(WeaponRoles.Stats, "DmgMid", "Damage", "25.07", "25.07", "25.07 damage", "25.07 damage"),
            ],
            WorkspaceRoot = workspaceRoot,
        }));
        Assert.Contains("already has the value", noChange.Message);

        Assert.False(Directory.Exists(workspaceRoot));
    }

    [Fact]
    public void Build_StatEditWithoutLoadedTable_FailsClearly_AndWritesNothing()
    {
        using var workspace = new TempWorkspace();
        var isolated = Directory.CreateDirectory(Path.Combine(workspace.Root, "isolated-stat")).FullName;
        File.Copy(workspace.Fixture.RiflePath, Path.Combine(isolated, Path.GetFileName(workspace.Fixture.RiflePath)));
        var rifle = Assert.Single(new WeaponAssetReader().Scan(isolated).Weapons);
        var workspaceRoot = Path.Combine(workspace.Root, "mods-no-table");

        var exception = Assert.Throws<InvalidOperationException>(() => new WeaponModBuilder().Build(new WeaponModRequest
        {
            Target = rifle,
            Mode = WeaponReplaceMode.EditProperties,
            Changes =
            [
                new WeaponChange(WeaponRoles.Stats, "DmgMid", "Damage", "25.07", "99", "25.07 damage", "99 damage"),
            ],
            ModName = "NoTable",
            WorkspaceRoot = workspaceRoot,
        }));

        Assert.Contains("linked stat table", exception.Message, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("Nothing was written", exception.Message);
        Assert.False(Directory.Exists(workspaceRoot));
    }

    [Fact]
    public void Scan_ReadsWeaponAssetsBackFromBuiltClassicPak()
    {
        using var workspace = new TempWorkspace();
        var rifle = Rifle(new WeaponAssetReader().Scan(workspace.ScanContent));
        var result = new WeaponModBuilder().Build(new WeaponModRequest
        {
            Target = rifle,
            Mode = WeaponReplaceMode.EditProperties,
            Changes =
            [
                WeaponModPlanner.PrepareChange(rifle, new WeaponPropertyEdit(WeaponRoles.Stats, "DmgMid", "77.7")),
                WeaponModPlanner.PrepareChange(rifle, new WeaponPropertyEdit(WeaponRoles.Weapon, "MinLevel", "12")),
            ],
            ModName = "PakRead",
            WorkspaceRoot = workspace.WorkspaceRoot,
        });

        var pakDirectory = Directory.CreateDirectory(Path.Combine(workspace.Root, "pak-only")).FullName;
        var pakCopy = Path.Combine(pakDirectory, Path.GetFileName(result.PakPath!));
        File.Copy(result.PakPath!, pakCopy);

        var scan = new WeaponAssetReader().Scan(pakDirectory);
        Assert.Empty(scan.Issues);
        Assert.Equal([Path.GetFileName(result.PakPath!)], scan.ImportedPakFiles);
        Assert.Contains(scan.Warnings, warning => warning.Contains("classic .pak", StringComparison.OrdinalIgnoreCase));
        var weapon = Assert.Single(scan.Weapons);
        Assert.Equal(WeaponFixtureSet.RifleStem, weapon.Id);
        Assert.True(weapon.HasLinkedStats);
        Assert.Equal(77.7, weapon.Stats.DamageMid!.Value, 3);
        Assert.Equal("77.7 damage", Property(weapon, WeaponRoles.Stats, "DmgMid").DisplayValue);
        Assert.True(weapon.FilePath.Contains(Path.Combine("weapon_pak_cache"), StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void Deployment_CopiesNewModFiles_RefusesOverwrite_AndValidatesNames()
    {
        using var workspace = new TempWorkspace();
        var rifle = Rifle(new WeaponAssetReader().Scan(workspace.ScanContent));
        var result = new WeaponModBuilder().Build(new WeaponModRequest
        {
            Target = rifle,
            Mode = WeaponReplaceMode.EditProperties,
            Changes =
            [
                WeaponModPlanner.PrepareChange(rifle, new WeaponPropertyEdit(WeaponRoles.Stats, "ClipSize", "60")),
            ],
            ModName = "DeployTest",
            WorkspaceRoot = workspace.WorkspaceRoot,
        });

        var paksFolder = Directory.CreateDirectory(Path.Combine(workspace.Root, "Paks")).FullName;
        var existingOriginal = Path.Combine(paksFolder, "pakchunk0-WindowsClient.pak");
        File.WriteAllText(existingOriginal, "original-game-pak-placeholder");
        var originalHash = WeaponAssetReader.ComputeSha256(existingOriginal);
        var deployedHash = WeaponAssetReader.ComputeSha256(result.PakPath!);

        var service = new WeaponDeploymentService();
        var deployment = service.Deploy(result, paksFolder);

        var deployed = Assert.Single(deployment.DeployedFiles);
        Assert.Equal(Path.Combine(paksFolder, "DeployTest_P.pak"), deployed);
        Assert.True(File.Exists(deployed));
        Assert.Equal(deployedHash, WeaponAssetReader.ComputeSha256(deployed));
        Assert.Equal(originalHash, WeaponAssetReader.ComputeSha256(existingOriginal));
        Assert.Contains(deployment.Verification, line => line.Contains("DeployTest_P.pak") && line.Contains(deployedHash));
        Assert.DoesNotContain(Directory.EnumerateFiles(paksFolder), file => Path.GetFileName(file).StartsWith(".", StringComparison.Ordinal));

        var overwrite = Assert.Throws<IOException>(() => service.Deploy(result, paksFolder));
        Assert.Contains("Refusing to overwrite", overwrite.Message);
        Assert.Contains("DeployTest_P.pak", overwrite.Message);
        Assert.Equal(deployedHash, WeaponAssetReader.ComputeSha256(deployed));
        Assert.Equal(originalHash, WeaponAssetReader.ComputeSha256(existingOriginal));

        Assert.Throws<DirectoryNotFoundException>(() => service.Deploy(result, Path.Combine(workspace.Root, "missing-paks")));

        var badName = result with { PakBaseName = "DeployTest" };
        Assert.Throws<InvalidOperationException>(() => service.Deploy(badName, paksFolder));

        var wrongFile = result with { PakBaseName = "Other_P" };
        Assert.Throws<InvalidOperationException>(() => service.Deploy(wrongFile, paksFolder));

        var missing = result with { PakPath = Path.Combine(workspace.Root, "missing_P.pak"), PakBaseName = "missing_P" };
        Assert.Throws<FileNotFoundException>(() => service.Deploy(missing, paksFolder));
    }

    [Fact]
    public void ModName_IsSanitized_AndGetsOnlyOnePPrefix()
    {
        Assert.Equal("My_Mod", WeaponModBuilder.NormalizeModName("My Mod _P", "Fallback"));
        Assert.Equal("Onyx_Test", WeaponModBuilder.NormalizeModName("  Onyx Test!  ", "Fallback"));
        Assert.Equal("Onyx_WeaponMod", WeaponModBuilder.NormalizeModName("---", "Fallback"));
        Assert.Equal("Fallback", WeaponModBuilder.NormalizeModName(null, "Fallback"));
        Assert.Equal("FallbackName_P", WeaponModBuilder.NormalizeModName("FallbackName_P", "Other") + "_P");
        Assert.Equal("Onyx_WID_Assault_Auto_Athena_R_Ore_T03", WeaponModBuilder.NormalizeModName(string.Empty, $"Onyx_{WeaponFixtureSet.RifleStem}"));
    }

    [Fact]
    public void ContainerInspector_DetectsIoStoreClassicAndVersionEvidence()
    {
        using var workspace = new TempWorkspace();
        var buildRoot = Path.Combine(workspace.Root, "build");
        var paks = Directory.CreateDirectory(Path.Combine(buildRoot, "FortniteGame", "Content", "Paks")).FullName;
        Directory.CreateDirectory(Path.Combine(buildRoot, "FortniteGame", "Binaries", "Win64"));
        File.WriteAllText(
            Path.Combine(buildRoot, "FortniteGame", "Build.version"),
            """{"MajorVersion":4,"MinorVersion":26,"PatchVersion":0,"Changelist":12345,"BranchName":"++Fortnite+Release-14.60"}""");
        File.WriteAllBytes(Path.Combine(paks, "pakchunk0-WindowsClient.pak"), [1, 2, 3]);
        File.WriteAllBytes(Path.Combine(paks, "pakchunk0-WindowsClient.utoc"), [1, 2, 3]);
        File.WriteAllBytes(Path.Combine(paks, "pakchunk0-WindowsClient.ucas"), [1, 2, 3]);
        File.WriteAllBytes(Path.Combine(paks, "example.uasset"), [1, 2, 3]);

        var info = WeaponContainerInspector.Inspect(buildRoot);
        Assert.True(info.UsesIoStore);
        Assert.True(info.HasClassicPak);
        Assert.Equal(1, info.PakCount);
        Assert.Equal(1, info.UtocCount);
        Assert.Equal(1, info.UcasCount);
        Assert.Equal(1, info.UassetCount);
        Assert.Contains(info.Evidence, line => line.Contains("Build.version: 4.26.0 (CL 12345)") && line.Contains("14.60"));
        Assert.Contains(info.Notes, note => note.Contains("IoStore", StringComparison.OrdinalIgnoreCase));
        Assert.Contains("IoStore", info.ContainerKind);
        Assert.Equal(paks, WeaponContainerInspector.ResolvePaksFolder(buildRoot));
        Assert.Equal(paks, WeaponContainerInspector.ResolvePaksFolder(paks));

        var classicRoot = Directory.CreateDirectory(Path.Combine(workspace.Root, "classic-build")).FullName;
        File.WriteAllBytes(Path.Combine(classicRoot, "pakchunk0-WindowsClient.pak"), [1]);
        var classic = WeaponContainerInspector.Inspect(classicRoot);
        Assert.False(classic.UsesIoStore);
        Assert.True(classic.HasClassicPak);
        Assert.Equal("Classic .pak", classic.ContainerKind);

        var looseRoot = Directory.CreateDirectory(Path.Combine(workspace.Root, "loose-only")).FullName;
        File.Copy(workspace.Fixture.RiflePath, Path.Combine(looseRoot, Path.GetFileName(workspace.Fixture.RiflePath)));
        var loose = WeaponContainerInspector.Inspect(looseRoot);
        Assert.False(loose.UsesIoStore);
        Assert.False(loose.HasClassicPak);
        Assert.Equal("Loose .uasset files", loose.ContainerKind);
        Assert.Equal(1, loose.LooseWeaponCandidateCount);
        Assert.Null(WeaponContainerInspector.ResolvePaksFolder(looseRoot));
    }

    [Fact]
    public void Build_WarnsWhenClassicPakIsBuiltAgainstIoStoreBuildFolder()
    {
        using var workspace = new TempWorkspace();
        var rifle = Rifle(new WeaponAssetReader().Scan(workspace.ScanContent));
        var buildRoot = Path.Combine(workspace.Root, "fake-build");
        var paks = Directory.CreateDirectory(Path.Combine(buildRoot, "FortniteGame", "Content", "Paks")).FullName;
        File.WriteAllBytes(Path.Combine(paks, "pakchunk0-WindowsClient.utoc"), [1]);
        File.WriteAllBytes(Path.Combine(paks, "pakchunk0-WindowsClient.ucas"), [1]);

        var result = new WeaponModBuilder().Build(new WeaponModRequest
        {
            Target = rifle,
            Mode = WeaponReplaceMode.EditProperties,
            Changes = [WeaponModPlanner.PrepareChange(rifle, new WeaponPropertyEdit(WeaponRoles.Weapon, "MinLevel", "5"))],
            ModName = "ContainerWarn",
            WorkspaceRoot = workspace.WorkspaceRoot,
            BuildFolderPath = buildRoot,
            ContainerOutput = WeaponContainerOutput.ClassicPak,
        });

        Assert.Contains(result.Warnings, warning => warning.Contains("IoStore", StringComparison.OrdinalIgnoreCase) && warning.Contains("classic *_P.pak"));
        Assert.True(File.Exists(result.PakPath));
    }

    [Fact]
    public void Build_IoStoreWithRetoc_CreatesVerifiedContainer_FromSingleFileInputs()
    {
        var retoc = IoStorePackService.FindRetoc();
        if (retoc is null)
        {
            // retoc is an optional external tool. On machines without it, the IoStore path must stay gated.
            return;
        }

        using var workspace = new TempWorkspace(splitExports: false);
        var rifle = Rifle(new WeaponAssetReader().Scan(workspace.ScanContent));
        Assert.False(File.Exists(Path.ChangeExtension(rifle.FilePath, ".uexp")));

        var result = new WeaponModBuilder().Build(new WeaponModRequest
        {
            Target = rifle,
            Mode = WeaponReplaceMode.EditProperties,
            Changes =
            [
                WeaponModPlanner.PrepareChange(rifle, new WeaponPropertyEdit(WeaponRoles.Stats, "DmgMid", "88.8")),
                WeaponModPlanner.PrepareChange(rifle, new WeaponPropertyEdit(WeaponRoles.Weapon, "Rarity", "Legendary")),
            ],
            ModName = "TestZen",
            WorkspaceRoot = workspace.WorkspaceRoot,
            ContainerOutput = WeaponContainerOutput.IoStore,
        });

        Assert.Equal(WeaponContainerOutput.IoStore, result.ContainerOutput);
        Assert.Equal("TestZen_P", result.PakBaseName);
        Assert.NotNull(result.UtocPath);
        Assert.NotNull(result.UcasPath);
        Assert.NotNull(result.PakPath);
        Assert.Equal("TestZen_P.utoc", Path.GetFileName(result.UtocPath));
        Assert.Equal("TestZen_P.ucas", Path.GetFileName(result.UcasPath));
        Assert.Equal("TestZen_P.pak", Path.GetFileName(result.PakPath));
        foreach (var output in result.OutputFiles)
        {
            Assert.True(File.Exists(output), $"missing {output}");
            Assert.True(new FileInfo(output).Length > 0, $"empty {output}");
        }

        Assert.Equal(3, result.OutputFiles.Count);
        Assert.Contains(result.Verification, line => line.Contains("retoc to-zen --version UE4_26"));
        Assert.Contains(result.Verification, line => line.StartsWith("retoc info", StringComparison.Ordinal));
        Assert.Contains(result.Verification, line => line.StartsWith("retoc list", StringComparison.Ordinal));
        Assert.Contains(result.Warnings, warning => warning.Contains("14.60", StringComparison.Ordinal) && warning.Contains("unverified", StringComparison.OrdinalIgnoreCase));

        // Staging must be split even though the input was a single-file .uasset.
        var stagedWid = Path.Combine(result.StagingDirectory, "FortniteGame", "Content", "Athena", "Items", "Weapons", WeaponFixtureSet.RifleStem + ".uasset");
        Assert.True(File.Exists(stagedWid));
        Assert.True(File.Exists(Path.ChangeExtension(stagedWid, ".uexp")));
        var stagedRifle = Assert.Single(new WeaponAssetReader().Scan(result.StagingDirectory).Weapons);
        Assert.True(stagedRifle.HasLinkedStats);
        Assert.Equal(88.8, stagedRifle.Stats.DamageMid!.Value, 3);
        Assert.Equal("Legendary", stagedRifle.RarityText);

        var info = ExternalToolLocator.Run(retoc.ExecutablePath, ["info", result.UtocPath!]);
        Assert.True(info.Success, info.CombinedOutput);
        Assert.Contains("mount_point: ../../../", info.StdOut);
        var list = ExternalToolLocator.Run(retoc.ExecutablePath, ["list", result.UtocPath!]);
        Assert.True(list.Success, list.CombinedOutput);
        Assert.False(string.IsNullOrWhiteSpace(list.StdOut));

        // IoStore deployment copies .utoc, .ucas and the companion .pak generated by retoc.
        var paks = Directory.CreateDirectory(Path.Combine(workspace.Root, "IoStorePaks")).FullName;
        var deployment = new WeaponDeploymentService().Deploy(result, paks);
        Assert.Equal(3, deployment.DeployedFiles.Count);
        Assert.All(deployment.DeployedFiles, file =>
        {
            Assert.True(File.Exists(file));
            Assert.StartsWith("TestZen_P.", Path.GetFileName(file));
        });
        Assert.Throws<IOException>(() => new WeaponDeploymentService().Deploy(result, paks));
    }

    [Fact]
    public void Build_UAssetGuiEdited_ReplacesWidAndDataTable_WithDiffBackupRoundtripAndPakReadback()
    {
        using var workspace = new TempWorkspace(splitExports: true);
        var scan = new WeaponAssetReader().Scan(workspace.ScanContent);
        var rifle = Rifle(scan);
        var edits = WeaponFixtureSet.GenerateUAssetGuiEdits(Path.Combine(workspace.Root, "uassetgui-edit"), splitExports: true);

        Assert.True(File.Exists(edits.EditedWidPath));
        Assert.True(File.Exists(Path.ChangeExtension(edits.EditedWidPath, ".uexp")));
        Assert.True(File.Exists(edits.EditedTablePath));
        Assert.True(File.Exists(Path.ChangeExtension(edits.EditedTablePath, ".uexp")));

        var originalWeaponHash = WeaponAssetReader.ComputeSha256(rifle.FilePath);
        var originalTableHash = WeaponAssetReader.ComputeSha256(rifle.StatTablePath!);
        var editedWeaponBefore = WeaponAssetReader.ComputeSha256(edits.EditedWidPath);
        var editedTableBefore = WeaponAssetReader.ComputeSha256(edits.EditedTablePath);

        var editedWidRecord = WeaponAssetReader.ReadSingleForValidation(edits.EditedWidPath);
        var editedRowProperties = WeaponAssetReader.ReadDataTableRowProperties(edits.EditedTablePath, WeaponFixtureSet.RifleRow);
        var preview = WeaponModPlanner.PlanEditedAssetChanges(rifle, editedWidRecord, editedRowProperties, edits.EditedTablePath);

        Assert.Equal(rifle.FileName, Change(preview, WeaponRoles.Weapon, "AssetFile").OldDisplay);
        Assert.Equal(editedWidRecord.FileName, Change(preview, WeaponRoles.Weapon, "AssetFile").NewDisplay);
        Assert.Equal("EFortRarity::Rare", Change(preview, WeaponRoles.Weapon, "Rarity").OldRaw);
        Assert.Equal("EFortRarity::Legendary", Change(preview, WeaponRoles.Weapon, "Rarity").NewRaw);
        Assert.Equal("Assault Rifle (UAssetGUI edit)", Change(preview, WeaponRoles.Weapon, "DisplayName").NewDisplay);
        Assert.Equal("1", Change(preview, WeaponRoles.Weapon, "MinLevel").OldRaw);
        Assert.Equal("10", Change(preview, WeaponRoles.Weapon, "MinLevel").NewRaw);
        Assert.Equal("25.07", Change(preview, WeaponRoles.Stats, "DmgMid").OldRaw);
        Assert.Equal("42.5", Change(preview, WeaponRoles.Stats, "DmgMid").NewRaw);
        Assert.Equal("30", Change(preview, WeaponRoles.Stats, "ClipSize").OldRaw);
        Assert.Equal("35", Change(preview, WeaponRoles.Stats, "ClipSize").NewRaw);
        Assert.Equal("5.5", Change(preview, WeaponRoles.Stats, "FiringRate").OldRaw);
        Assert.Equal("6.5", Change(preview, WeaponRoles.Stats, "FiringRate").NewRaw);
        var otherRowProperty = WeaponFixtureSet.ShotgunRow + ".DmgMid";
        Assert.Equal("60", Change(preview, WeaponRoles.Stats, otherRowProperty).OldRaw);
        Assert.Equal("75", Change(preview, WeaponRoles.Stats, otherRowProperty).NewRaw);
        Assert.Contains(WeaponFixtureSet.ShotgunRow, Change(preview, WeaponRoles.Stats, otherRowProperty).Label);
        Assert.Equal(originalTableHash, Change(preview, WeaponRoles.Stats, "AssetFile").OldRaw);
        Assert.Equal(editedTableBefore, Change(preview, WeaponRoles.Stats, "AssetFile").NewRaw);
        Assert.DoesNotContain(preview, change => change.AssetRole == WeaponRoles.Weapon && change.PropertyName == "WeaponStatHandle");

        var result = new WeaponModBuilder().Build(new WeaponModRequest
        {
            Target = rifle,
            Mode = WeaponReplaceMode.UAssetGuiEdited,
            EditedWeaponPath = edits.EditedWidPath,
            EditedDataTablePath = edits.EditedTablePath,
            ModName = "GuiMod",
            WorkspaceRoot = workspace.WorkspaceRoot,
            ContainerOutput = WeaponContainerOutput.ClassicPak,
        });

        Assert.Equal("GuiMod", result.ModName);
        Assert.Equal("GuiMod_P", result.PakBaseName);
        Assert.Equal(preview.Count, result.Changes.Count);
        Assert.Equal(
            preview.Select(change => (change.AssetRole, change.PropertyName, change.OldRaw, change.NewRaw)),
            result.Changes.Select(change => (change.AssetRole, change.PropertyName, change.OldRaw, change.NewRaw)));
        Assert.Contains(result.Changes, change => change.AssetRole == WeaponRoles.Weapon && change.PropertyName == "AssetFile");
        Assert.Contains(result.Changes, change => change.AssetRole == WeaponRoles.Stats && change.PropertyName == "AssetFile");
        Assert.Contains(result.Changes, change => change.PropertyName == "Rarity" && change.NewDisplay == "Legendary");
        Assert.Contains(result.Changes, change => change.PropertyName == "DmgMid" && change.NewRaw == "42.5");
        Assert.Contains(result.Changes, change => change.PropertyName == otherRowProperty && change.OldRaw == "60" && change.NewRaw == "75");
        Assert.NotNull(result.PakPath);
        Assert.True(File.Exists(result.PakPath));

        using (var manifest = JsonDocument.Parse(File.ReadAllText(result.ManifestPath)))
        {
            Assert.Equal("UAssetGuiEdited", manifest.RootElement.GetProperty("replaceMode").GetString());
            Assert.Equal(editedWeaponBefore, manifest.RootElement.GetProperty("editedAssets").GetProperty("weapon").GetProperty("sha256").GetString());
            Assert.Equal(editedTableBefore, manifest.RootElement.GetProperty("editedAssets").GetProperty("dataTable").GetProperty("sha256").GetString());
            Assert.Equal(8, manifest.RootElement.GetProperty("backups").GetArrayLength());
            Assert.Equal(preview.Count, manifest.RootElement.GetProperty("changes").GetArrayLength());
        }

        Assert.True(File.Exists(Path.Combine(result.BackupDirectory, "UAssetGUI", "Weapon", Path.GetFileName(edits.EditedWidPath))));
        Assert.True(File.Exists(Path.ChangeExtension(Path.Combine(result.BackupDirectory, "UAssetGUI", "Weapon", Path.GetFileName(edits.EditedWidPath)), ".uexp")));
        Assert.True(File.Exists(Path.Combine(result.BackupDirectory, "UAssetGUI", "DataTable", Path.GetFileName(edits.EditedTablePath))));
        Assert.True(File.Exists(Path.Combine(result.BackupDirectory, "FortniteGame", "Content", "Athena", "Items", "Weapons", Path.GetFileName(rifle.FilePath))));
        Assert.True(File.Exists(Path.Combine(result.BackupDirectory, "FortniteGame", "Content", "Athena", "Items", "Weapons", Path.GetFileName(rifle.StatTablePath!))));

        Assert.Equal(originalWeaponHash, WeaponAssetReader.ComputeSha256(rifle.FilePath));
        Assert.Equal(originalTableHash, WeaponAssetReader.ComputeSha256(rifle.StatTablePath!));
        Assert.Equal(editedWeaponBefore, WeaponAssetReader.ComputeSha256(edits.EditedWidPath));
        Assert.Equal(editedTableBefore, WeaponAssetReader.ComputeSha256(edits.EditedTablePath));

        var stagedRoot = result.StagingDirectory;
        var stagedWeaponsDir = Path.Combine(stagedRoot, "FortniteGame", "Content", "Athena", "Items", "Weapons");
        Assert.Equal(
            [
                "AthenaRangedWeapons.uasset",
                "AthenaRangedWeapons.uexp",
                "WID_Assault_Auto_Athena_R_Ore_T03.uasset",
                "WID_Assault_Auto_Athena_R_Ore_T03.uexp",
            ],
            Directory.EnumerateFiles(stagedWeaponsDir).Select(file => Path.GetFileName(file)!).OrderBy(name => name).ToArray());

        var stagedScan = new WeaponAssetReader().Scan(stagedRoot);
        Assert.Empty(stagedScan.Issues);
        var stagedRifle = Assert.Single(stagedScan.Weapons);
        Assert.Equal(WeaponFixtureSet.RifleStem, stagedRifle.Id);
        Assert.Equal("Assault Rifle (UAssetGUI edit)", stagedRifle.DisplayName);
        Assert.True(stagedRifle.HasLinkedStats);
        Assert.Equal("EFortRarity::Legendary", stagedRifle.Rarity);
        Assert.Equal("EFortItemTier::V", Property(stagedRifle, WeaponRoles.Weapon, "Tier").RawValue);
        Assert.Equal("10", Property(stagedRifle, WeaponRoles.Weapon, "MinLevel").RawValue);
        Assert.Equal("2 s", Property(stagedRifle, WeaponRoles.Weapon, "HitNotifyDuration").DisplayValue);
        Assert.Equal(42.5, stagedRifle.Stats.DamageMid!.Value, 3);
        Assert.Equal(35, stagedRifle.Stats.MagazineSize);
        Assert.Equal(6.5, stagedRifle.Stats.FireRate!.Value, 3);
        Assert.Equal(42.5 * 6.5, stagedRifle.Stats.CalculatedDps!.Value, 3);
        Assert.Equal("33", Property(stagedRifle, WeaponRoles.Stats, "DmgPB").RawValue);
        Assert.Equal("420", Property(stagedRifle, WeaponRoles.Stats, "MaxSpareAmmo").RawValue);
        var stagedTableRows = WeaponAssetReader.ReadDataTableRows(Path.Combine(stagedWeaponsDir, WeaponFixtureSet.TableStem + ".uasset"));
        var stagedShotgun = stagedTableRows.Single(row => row.RowName == WeaponFixtureSet.ShotgunRow);
        Assert.Equal("75", stagedShotgun.Properties.Single(property => property.RawName == "DmgMid").RawValue);

        Assert.Contains(result.Verification, line => line.Contains("UAssetGUI weapon staged", StringComparison.Ordinal) && line.Contains("top-level properties", StringComparison.Ordinal));
        Assert.Contains(result.Verification, line => line.Contains("UAssetGUI stat table staged", StringComparison.Ordinal) && line.Contains("row '" + WeaponFixtureSet.RifleRow + "'", StringComparison.Ordinal));
        Assert.Contains(result.Verification, line => line.StartsWith("Originals unchanged", StringComparison.Ordinal));
        Assert.Contains(result.Warnings, warning => warning.Contains("UAssetGUI-edited", StringComparison.Ordinal) && warning.Contains("14.60", StringComparison.Ordinal));
        Assert.Contains("Mode: UAssetGuiEdited", File.ReadAllText(Path.Combine(result.WorkspaceDirectory, "changes.diff.txt")));

        using (var stream = new FileStream(result.PakPath!, FileMode.Open, FileAccess.Read, FileShare.Read))
        {
            var reader = new PakBuilder().Reader(stream);
            Assert.Equal("../../../", reader.GetMountPoint());
            Assert.Equal(PakVersion.V8B, reader.GetVersion());
            var entries = reader.Files().OrderBy(entry => entry).ToArray();
            Assert.Equal(4, entries.Length);
            Assert.Contains("FortniteGame/Content/Athena/Items/Weapons/WID_Assault_Auto_Athena_R_Ore_T03.uasset", entries);
            Assert.Contains("FortniteGame/Content/Athena/Items/Weapons/WID_Assault_Auto_Athena_R_Ore_T03.uexp", entries);
            Assert.Contains("FortniteGame/Content/Athena/Items/Weapons/AthenaRangedWeapons.uasset", entries);
            Assert.Contains("FortniteGame/Content/Athena/Items/Weapons/AthenaRangedWeapons.uexp", entries);
        }

        var extractRoot = Path.Combine(workspace.Root, "gui-pak-extracted");
        ExtractPak(result.PakPath!, extractRoot);
        var pakScan = new WeaponAssetReader().Scan(extractRoot);
        var pakRifle = Assert.Single(pakScan.Weapons);
        Assert.Equal("Assault Rifle (UAssetGUI edit)", pakRifle.DisplayName);
        Assert.Equal("Legendary", pakRifle.RarityText);
        Assert.Equal(42.5, pakRifle.Stats.DamageMid!.Value, 3);
        Assert.Equal(35, pakRifle.Stats.MagazineSize);
        var pakTablePath = Directory.EnumerateFiles(extractRoot, WeaponFixtureSet.TableStem + ".uasset", SearchOption.AllDirectories).Single();
        var pakShotgun = WeaponAssetReader.ReadDataTableRows(pakTablePath).Single(row => row.RowName == WeaponFixtureSet.ShotgunRow);
        Assert.Equal("75", pakShotgun.Properties.Single(property => property.RawName == "DmgMid").RawValue);
    }

    [Fact]
    public void Build_UAssetGuiEdited_OnlyDataTableOrOnlyWeapon_StagesOnlyThatAsset()
    {
        using var workspace = new TempWorkspace(splitExports: false);
        var scan = new WeaponAssetReader().Scan(workspace.ScanContent);
        var rifle = Rifle(scan);
        var edits = WeaponFixtureSet.GenerateUAssetGuiEdits(Path.Combine(workspace.Root, "uassetgui-single"), splitExports: false);
        Assert.False(File.Exists(Path.ChangeExtension(edits.EditedWidPath, ".uexp")));

        var originalWeaponHash = WeaponAssetReader.ComputeSha256(rifle.FilePath);
        var originalTableHash = WeaponAssetReader.ComputeSha256(rifle.StatTablePath!);

        // Only the edited DataTable is replaced.
        var tableOnlyPreview = WeaponModPlanner.PlanEditedAssetChanges(
            rifle,
            null,
            WeaponAssetReader.ReadDataTableRowProperties(edits.EditedTablePath, WeaponFixtureSet.RifleRow),
            edits.EditedTablePath);
        Assert.All(tableOnlyPreview, change => Assert.Equal(WeaponRoles.Stats, change.AssetRole));
        Assert.Contains(tableOnlyPreview, change => change.PropertyName == "AssetFile");
        Assert.Contains(tableOnlyPreview, change => change.PropertyName == "DmgMid" && change.NewRaw == "42.5");
        Assert.Contains(tableOnlyPreview, change => change.PropertyName == WeaponFixtureSet.ShotgunRow + ".DmgMid" && change.NewRaw == "75");
        Assert.DoesNotContain(tableOnlyPreview, change => change.AssetRole == WeaponRoles.Weapon);

        var tableResult = new WeaponModBuilder().Build(new WeaponModRequest
        {
            Target = rifle,
            Mode = WeaponReplaceMode.UAssetGuiEdited,
            EditedDataTablePath = edits.EditedTablePath,
            ModName = "GuiTableOnly",
            WorkspaceRoot = workspace.WorkspaceRoot,
        });
        Assert.All(tableResult.Changes, change => Assert.Equal(WeaponRoles.Stats, change.AssetRole));
        Assert.Equal(tableOnlyPreview.Count, tableResult.Changes.Count);
        var tableOnlyFiles = Directory.EnumerateFiles(tableResult.StagingDirectory, "*", SearchOption.AllDirectories)
            .Select(file => Path.GetFileName(file)!).OrderBy(name => name).ToArray();
        Assert.Equal(["AthenaRangedWeapons.uasset", "AthenaRangedWeapons.uexp"], tableOnlyFiles);
        var stagedTablePath = Path.Combine(tableResult.StagingDirectory, "FortniteGame", "Content", "Athena", "Items", "Weapons", "AthenaRangedWeapons.uasset");
        var stagedTableRow = WeaponAssetReader.ReadDataTableRowProperties(stagedTablePath, WeaponFixtureSet.RifleRow);
        Assert.Equal("42.5", stagedTableRow.Single(property => property.RawName == "DmgMid").RawValue);
        Assert.Equal("35", stagedTableRow.Single(property => property.RawName == "ClipSize").RawValue);
        Assert.Contains(tableResult.Verification, line => line.Contains("UAssetGUI stat table staged", StringComparison.Ordinal));
        Assert.DoesNotContain(tableResult.Verification, line => line.Contains("UAssetGUI weapon staged", StringComparison.Ordinal));
        using (var manifest = JsonDocument.Parse(File.ReadAllText(tableResult.ManifestPath)))
        {
            Assert.Equal(2, manifest.RootElement.GetProperty("backups").GetArrayLength());
            Assert.Equal(JsonValueKind.Null, manifest.RootElement.GetProperty("editedAssets").GetProperty("weapon").ValueKind);
            Assert.Equal(JsonValueKind.Object, manifest.RootElement.GetProperty("editedAssets").GetProperty("dataTable").ValueKind);
        }

        Assert.Equal(originalWeaponHash, WeaponAssetReader.ComputeSha256(rifle.FilePath));
        Assert.Equal(originalTableHash, WeaponAssetReader.ComputeSha256(rifle.StatTablePath!));
        var pakTableOnly = Path.Combine(workspace.Root, "table-only-pak-extracted");
        ExtractPak(tableResult.PakPath!, pakTableOnly);
        Assert.Equal(
            ["AthenaRangedWeapons.uasset", "AthenaRangedWeapons.uexp"],
            Directory.EnumerateFiles(pakTableOnly, "*", SearchOption.AllDirectories).Select(file => Path.GetFileName(file)!).OrderBy(name => name).ToArray());

        // Only the edited WID is replaced.
        var widOnlyPreview = WeaponModPlanner.PlanEditedAssetChanges(
            rifle,
            WeaponAssetReader.ReadSingleForValidation(edits.EditedWidPath),
            null);
        Assert.All(widOnlyPreview, change => Assert.Equal(WeaponRoles.Weapon, change.AssetRole));
        Assert.Contains(widOnlyPreview, change => change.PropertyName == "AssetFile");
        Assert.Contains(widOnlyPreview, change => change.PropertyName == "Rarity" && change.NewDisplay == "Legendary");
        Assert.DoesNotContain(widOnlyPreview, change => change.AssetRole == WeaponRoles.Stats);

        var widResult = new WeaponModBuilder().Build(new WeaponModRequest
        {
            Target = rifle,
            Mode = WeaponReplaceMode.UAssetGuiEdited,
            EditedWeaponPath = edits.EditedWidPath,
            ModName = "GuiWidOnly",
            WorkspaceRoot = workspace.WorkspaceRoot,
        });
        Assert.All(widResult.Changes, change => Assert.Equal(WeaponRoles.Weapon, change.AssetRole));
        Assert.Equal(widOnlyPreview.Count, widResult.Changes.Count);
        var widOnlyFiles = Directory.EnumerateFiles(widResult.StagingDirectory, "*", SearchOption.AllDirectories)
            .Select(file => Path.GetFileName(file)!).OrderBy(name => name).ToArray();
        Assert.Equal([WeaponFixtureSet.RifleStem + ".uasset", WeaponFixtureSet.RifleStem + ".uexp"], widOnlyFiles);
        var stagedWidScan = new WeaponAssetReader().Scan(widResult.StagingDirectory);
        var stagedWid = Assert.Single(stagedWidScan.Weapons);
        Assert.Equal("Assault Rifle (UAssetGUI edit)", stagedWid.DisplayName);
        Assert.Equal("Legendary", stagedWid.RarityText);
        Assert.Equal("10", Property(stagedWid, WeaponRoles.Weapon, "MinLevel").RawValue);
        Assert.False(stagedWid.HasLinkedStats);
        Assert.Contains(widResult.Verification, line => line.Contains("UAssetGUI weapon staged", StringComparison.Ordinal));
        Assert.DoesNotContain(widResult.Verification, line => line.Contains("UAssetGUI stat table staged", StringComparison.Ordinal));
        Assert.Equal(originalWeaponHash, WeaponAssetReader.ComputeSha256(rifle.FilePath));
        Assert.Equal(originalTableHash, WeaponAssetReader.ComputeSha256(rifle.StatTablePath!));

        // An edited WID with a different internal export name is renamed to the target package name.
        var renameResult = new WeaponModBuilder().Build(new WeaponModRequest
        {
            Target = rifle,
            Mode = WeaponReplaceMode.UAssetGuiEdited,
            EditedWeaponPath = workspace.Fixture.CustomPath,
            ModName = "GuiRenamedWid",
            WorkspaceRoot = workspace.WorkspaceRoot,
        });
        var renamedStagePath = Path.Combine(
            renameResult.StagingDirectory, "FortniteGame", "Content", "Athena", "Items", "Weapons", WeaponFixtureSet.RifleStem + ".uasset");
        Assert.True(File.Exists(renamedStagePath));
        var renamedAsset = new UAsset(renamedStagePath, EngineVersion.VER_UE4_26);
        Assert.Equal(WeaponFixtureSet.RifleStem, Assert.Single(renamedAsset.Exports).ObjectName.ToString());
        Assert.Contains(renameResult.Verification, line => line.Contains("UAssetGUI weapon staged", StringComparison.Ordinal) && line.Contains("→ '" + WeaponFixtureSet.RifleStem + "' (renamed)", StringComparison.Ordinal));
        Assert.Equal(originalWeaponHash, WeaponAssetReader.ComputeSha256(rifle.FilePath));
        Assert.Equal(originalTableHash, WeaponAssetReader.ComputeSha256(rifle.StatTablePath!));
    }

    [Fact]
    public void Build_UAssetGuiEdited_RenamedTableExport_AndSnapshotDetectNestedChanges()
    {
        // Original scan is single-file, edited DataTable is a split export with a different file and export name.
        using var workspace = new TempWorkspace(splitExports: false);
        var scan = new WeaponAssetReader().Scan(workspace.ScanContent);
        var rifle = Rifle(scan);
        var edits = WeaponFixtureSet.GenerateUAssetGuiEdits(Path.Combine(workspace.Root, "uassetgui-renamed"), splitExports: true);
        Assert.True(File.Exists(Path.ChangeExtension(edits.EditedTableRenamedExportPath, ".uexp")));

        var result = new WeaponModBuilder().Build(new WeaponModRequest
        {
            Target = rifle,
            Mode = WeaponReplaceMode.UAssetGuiEdited,
            EditedDataTablePath = edits.EditedTableRenamedExportPath,
            ModName = "GuiRenamedTable",
            WorkspaceRoot = workspace.WorkspaceRoot,
        });
        var stagedTablePath = Path.Combine(
            result.StagingDirectory, "FortniteGame", "Content", "Athena", "Items", "Weapons", WeaponFixtureSet.TableStem + ".uasset");
        Assert.True(File.Exists(stagedTablePath));
        Assert.True(File.Exists(Path.ChangeExtension(stagedTablePath, ".uexp")));
        var stagedAsset = new UAsset(stagedTablePath, EngineVersion.VER_UE4_26);
        var stagedExport = Assert.Single(stagedAsset.Exports.OfType<DataTableExport>());
        Assert.Equal(WeaponFixtureSet.TableStem, stagedExport.ObjectName.ToString());
        Assert.Contains(result.Verification, line =>
            line.Contains("UAssetGUI stat table staged", StringComparison.Ordinal) &&
            line.Contains("'EditedAthenaRangedWeapons' → 'AthenaRangedWeapons' (renamed)", StringComparison.Ordinal) &&
            line.Contains("2 row(s) re-read and verified", StringComparison.Ordinal));
        var stagedRows = WeaponAssetReader.ReadDataTableRows(stagedTablePath);
        Assert.Equal("42.5", stagedRows.Single(row => row.RowName == WeaponFixtureSet.RifleRow).Properties.Single(property => property.RawName == "DmgMid").RawValue);
        Assert.Equal("75", stagedRows.Single(row => row.RowName == WeaponFixtureSet.ShotgunRow).Properties.Single(property => property.RawName == "DmgMid").RawValue);

        // Snapshot comparison must see changes inside nested structs, text and arrays, not only top-level strings.
        var editedWid = new UAsset(edits.EditedWidPath, EngineVersion.VER_UE4_26);
        var normalExport = Assert.Single(editedWid.Exports.OfType<NormalExport>());
        var statHandle = Assert.IsType<StructPropertyData>(normalExport.Data.Single(property => property.Name.ToString() == "WeaponStatHandle"));
        var structBefore = UAssetPropertySnapshot.Capture(statHandle);
        var rowNameProperty = Assert.IsType<NamePropertyData>(statHandle.Value.Single(property => property.Name.ToString() == "RowName"));
        rowNameProperty.Value = new FName(editedWid, "OtherRowName");
        Assert.NotEqual(structBefore, UAssetPropertySnapshot.Capture(statHandle));

        var displayName = Assert.IsType<TextPropertyData>(normalExport.Data.Single(property => property.Name.ToString() == "DisplayName"));
        var textBefore = UAssetPropertySnapshot.Capture(displayName);
        displayName.CultureInvariantString = new FString("Changed display text");
        Assert.NotEqual(textBefore, UAssetPropertySnapshot.Capture(displayName));

        var array = new ArrayPropertyData(new FName(editedWid, "TestArray"))
        {
            ArrayType = new FName(editedWid, "IntProperty"),
            Value = [new IntPropertyData(new FName(editedWid, "0")) { Value = 1 }],
        };
        var arrayBefore = UAssetPropertySnapshot.Capture(array);
        ((IntPropertyData)array.Value[0]).Value = 2;
        Assert.NotEqual(arrayBefore, UAssetPropertySnapshot.Capture(array));
    }

    [Fact]
    public void Build_UAssetGuiEdited_RejectsUnchangedWrongTypeAndMissingRow_WithoutWriting()
    {
        using var workspace = new TempWorkspace();
        var scan = new WeaponAssetReader().Scan(workspace.ScanContent);
        var rifle = Rifle(scan);
        var edits = WeaponFixtureSet.GenerateUAssetGuiEdits(Path.Combine(workspace.Root, "uassetgui-reject"), splitExports: false);
        var copyDir = Directory.CreateDirectory(Path.Combine(workspace.Root, "unchanged-copies")).FullName;
        var unchangedWid = Path.Combine(copyDir, WeaponFixtureSet.RifleStem + ".uasset");
        File.Copy(rifle.FilePath, unchangedWid);
        var unchangedTable = Path.Combine(copyDir, WeaponFixtureSet.TableStem + ".uasset");
        File.Copy(rifle.StatTablePath!, unchangedTable);

        void AssertRejected(WeaponModRequest request, params string[] messageFragments)
        {
            var exception = Assert.Throws<InvalidOperationException>(() => new WeaponModBuilder().Build(request));
            foreach (var fragment in messageFragments)
            {
                Assert.Contains(fragment, exception.Message);
            }

            Assert.False(Directory.Exists(workspace.WorkspaceRoot), "Rejected request must not create a workspace folder.");
        }

        AssertRejected(new WeaponModRequest
        {
            Target = rifle,
            Mode = WeaponReplaceMode.UAssetGuiEdited,
            WorkspaceRoot = workspace.WorkspaceRoot,
        }, "at least one", "Nothing was written");

        AssertRejected(new WeaponModRequest
        {
            Target = rifle,
            Mode = WeaponReplaceMode.UAssetGuiEdited,
            EditedWeaponPath = rifle.FilePath,
            WorkspaceRoot = workspace.WorkspaceRoot,
        }, "original target file itself", "Nothing was written");

        AssertRejected(new WeaponModRequest
        {
            Target = rifle,
            Mode = WeaponReplaceMode.UAssetGuiEdited,
            EditedWeaponPath = unchangedWid,
            WorkspaceRoot = workspace.WorkspaceRoot,
        }, "identical content", "Nothing was written");

        AssertRejected(new WeaponModRequest
        {
            Target = rifle,
            Mode = WeaponReplaceMode.UAssetGuiEdited,
            EditedWeaponPath = edits.EditedTablePath,
            WorkspaceRoot = workspace.WorkspaceRoot,
        }, "not a usable weapon asset", "Nothing was written");

        AssertRejected(new WeaponModRequest
        {
            Target = rifle,
            Mode = WeaponReplaceMode.UAssetGuiEdited,
            EditedWeaponPath = edits.EditedWidPath,
            EditedDataTablePath = edits.EditedWidPath,
            WorkspaceRoot = workspace.WorkspaceRoot,
        }, "different files", "Nothing was written");

        AssertRejected(new WeaponModRequest
        {
            Target = rifle,
            Mode = WeaponReplaceMode.UAssetGuiEdited,
            EditedDataTablePath = rifle.StatTablePath!,
            WorkspaceRoot = workspace.WorkspaceRoot,
        }, "original linked stat table file itself", "Nothing was written");

        AssertRejected(new WeaponModRequest
        {
            Target = rifle,
            Mode = WeaponReplaceMode.UAssetGuiEdited,
            EditedDataTablePath = unchangedTable,
            WorkspaceRoot = workspace.WorkspaceRoot,
        }, "identical content", "Nothing was written");

        AssertRejected(new WeaponModRequest
        {
            Target = rifle,
            Mode = WeaponReplaceMode.UAssetGuiEdited,
            EditedDataTablePath = edits.EditedTableMissingRifleRowPath,
            WorkspaceRoot = workspace.WorkspaceRoot,
        }, "cannot be used for row", "was not found", "Nothing was written");

        AssertRejected(new WeaponModRequest
        {
            Target = rifle,
            Mode = WeaponReplaceMode.UAssetGuiEdited,
            EditedDataTablePath = edits.EditedWidPath,
            WorkspaceRoot = workspace.WorkspaceRoot,
        }, "cannot be used for row", "no DataTable export", "Nothing was written");

        var singleScan = new WeaponAssetReader().Scan(rifle.FilePath);
        var singleRifle = Assert.Single(singleScan.Weapons);
        Assert.False(singleRifle.HasLinkedStats);
        AssertRejected(new WeaponModRequest
        {
            Target = singleRifle,
            Mode = WeaponReplaceMode.UAssetGuiEdited,
            EditedDataTablePath = edits.EditedTablePath,
            WorkspaceRoot = workspace.WorkspaceRoot,
        }, "original linked stat table and row are loaded", "Nothing was written");
    }
}
