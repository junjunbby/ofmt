using System.Text.Json;
using Ofmt.Assets;
using Ofmt.Core.Models;
using Ofmt.WeaponFixtureGenerator;
using Ofmt.Weapons.Models;
using Ofmt.Weapons.Services;
using UAssetAPI;
using UAssetAPI.ExportTypes;
using UAssetAPI.UnrealTypes;

namespace Ofmt.Tests;

public sealed class ItemStudioTests
{
    private sealed class TempWorkspace : IDisposable
    {
        public TempWorkspace(bool splitExports = true, bool includeGameplayExtras = false)
        {
            Root = TestPaths.NewOutput("items");
            Fixture = ItemFixtureSet.Generate(Path.Combine(Root, "source"), splitExports, includeGameplayExtras);
        }

        public string Root { get; }

        public ItemFixtureSet.GeneratedItemFixtureSet Fixture { get; }

        public string WorkspaceRoot => Path.Combine(Root, "mods");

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

    private sealed class SyncProgress<T> : IProgress<T>
    {
        private readonly Action<T> _handler;

        public SyncProgress(Action<T> handler) => _handler = handler;

        public void Report(T value) => _handler(value);
    }

    private static WeaponRecord Item(WeaponFolderScanResult scan, string id) =>
        scan.Items.Single(item => item.Id == id);

    [Fact]
    public void Scan_ClassifiesAllItemKinds_WithSupportDataTableRowsAndPreviews()
    {
        using var workspace = new TempWorkspace();
        var scan = new WeaponAssetReader().Scan(workspace.Fixture.ScanContent);

        Assert.Empty(scan.Issues);
        Assert.Equal(workspace.Fixture.ExpectedItemCount, scan.Items.Count);
        Assert.Equal(scan.Items.Count, scan.CandidateAssetCount);
        Assert.Contains(ItemFixtureSet.ItemsTableStem + ".uasset", scan.DataTablesFound);

        Assert.Equal(2, scan.Items.Count(item => item.ItemKind == ItemKind.Weapon));
        Assert.Equal(1, scan.Items.Count(item => item.ItemKind == ItemKind.Pickaxe));
        Assert.Equal(1, scan.Items.Count(item => item.ItemKind == ItemKind.Glider));
        Assert.Equal(1, scan.Items.Count(item => item.ItemKind == ItemKind.BackBling));
        Assert.Equal(1, scan.Items.Count(item => item.ItemKind == ItemKind.Dance));
        Assert.Equal(1, scan.Items.Count(item => item.ItemKind == ItemKind.Emote));
        Assert.Equal(1, scan.Items.Count(item => item.ItemKind == ItemKind.Character));
        Assert.Equal(1, scan.Items.Count(item => item.ItemKind == ItemKind.Item));
        Assert.Equal(1, scan.Items.Count(item => item.ItemKind == ItemKind.Unsupported));

        var rifle = Item(scan, WeaponFixtureSet.RifleStem);
        Assert.Equal(ItemKind.Weapon, rifle.ItemKind);
        Assert.Equal("Weapon", rifle.ItemKindLabel);
        Assert.True(rifle.Supported);
        Assert.True(rifle.HasLinkedStats);
        Assert.Equal(25.07, rifle.Stats.DamageMid!.Value, 3);
        Assert.Equal("Rare", rifle.RarityText);
        Assert.Equal(workspace.Fixture.RiflePath, rifle.FilePath, ignoreCase: true);
        Assert.NotNull(rifle.ModelPath);
        Assert.Equal("obj", rifle.ModelFormat);
        Assert.NotNull(rifle.IconPath);
        Assert.True(File.Exists(rifle.IconPath));

        var pickaxe = Item(scan, ItemFixtureSet.PickaxeStem);
        Assert.Equal(ItemKind.Pickaxe, pickaxe.ItemKind);
        Assert.Equal("Pickaxe", pickaxe.ItemKindLabel);
        Assert.True(pickaxe.Supported);
        Assert.Equal("Default Pickaxe", pickaxe.DisplayName);
        Assert.Equal("Rare", pickaxe.RarityText);
        Assert.True(pickaxe.HasLinkedStats);
        Assert.Equal(ItemFixtureSet.ItemsTableStem, pickaxe.StatTableName);
        Assert.Equal(ItemFixtureSet.PickaxeRow, pickaxe.StatRowName);
        Assert.Equal(workspace.Fixture.PickaxeModelPath, pickaxe.ModelPath, ignoreCase: true);
        Assert.Equal(workspace.Fixture.PickaxeIconPath, pickaxe.IconPath, ignoreCase: true);
        Assert.Equal("MaxStackSize", pickaxe.Properties.Single(property =>
            property.AssetRole == WeaponRoles.Stats && property.RawName == "MaxStackSize").RawName);

        var glider = Item(scan, ItemFixtureSet.GliderStem);
        Assert.Equal(ItemKind.Glider, glider.ItemKind);
        Assert.Equal("Epic", glider.RarityText);
        Assert.Equal(workspace.Fixture.GliderModelPath, glider.ModelPath, ignoreCase: true);
        Assert.Equal(workspace.Fixture.GliderIconPath, glider.IconPath, ignoreCase: true);
        Assert.True(glider.HasLinkedStats);

        var backBling = Item(scan, ItemFixtureSet.BackBlingStem);
        Assert.Equal(ItemKind.BackBling, backBling.ItemKind);
        Assert.Equal("Back Bling", backBling.ItemKindLabel);
        Assert.NotNull(backBling.ModelPath);

        var dance = Item(scan, ItemFixtureSet.DanceStem);
        Assert.Equal(ItemKind.Dance, dance.ItemKind);
        Assert.Null(dance.ModelPath);
        Assert.Null(dance.IconPath);
        Assert.False(string.IsNullOrWhiteSpace(dance.PreviewNote));

        var emote = Item(scan, ItemFixtureSet.EmoteStem);
        Assert.Equal(ItemKind.Emote, emote.ItemKind);
        Assert.Null(emote.ModelPath);
        Assert.Equal(workspace.Fixture.EmoteIconPath, emote.IconPath, ignoreCase: true);

        var character = Item(scan, ItemFixtureSet.CharacterStem);
        Assert.Equal(ItemKind.Character, character.ItemKind);
        Assert.Equal("Legendary", character.RarityText);
        Assert.Equal(workspace.Fixture.CharacterModelPath, character.ModelPath, ignoreCase: true);

        var generic = Item(scan, ItemFixtureSet.GenericItemStem);
        Assert.Equal(ItemKind.Item, generic.ItemKind);
        Assert.Equal("Supply Cache", generic.DisplayName);
        Assert.Equal("Common", generic.RarityText);
        Assert.True(generic.HasLinkedStats);
        Assert.Equal("7", generic.Properties.Single(property => property.AssetRole == WeaponRoles.Stats && property.RawName == "MaxStackSize").RawValue);
        Assert.Equal("5", generic.Properties.Single(property => property.AssetRole == WeaponRoles.Weapon && property.RawName == "MaxStackSize").RawValue);

        var unsupported = Item(scan, ItemFixtureSet.UnsupportedStem);
        Assert.Equal(ItemKind.Unsupported, unsupported.ItemKind);
        Assert.False(unsupported.Supported);
        Assert.Equal("Unsupported", unsupported.ItemKindLabel);
        Assert.False(string.IsNullOrWhiteSpace(unsupported.SupportNote));
        Assert.Contains(unsupported.Warnings, warning => warning.Contains("not a recognised item definition", StringComparison.OrdinalIgnoreCase));
        Assert.All(unsupported.Properties, property => Assert.False(property.Editable));
    }

    [Fact]
    public void Scan_UsesParallelProgressCancellationAndIndexCache()
    {
        using var workspace = new TempWorkspace();
        var cacheDirectory = Path.Combine(workspace.Root, "cache");
        var options = new ItemScanOptions
        {
            CacheDirectory = cacheDirectory,
            MaxDegreeOfParallelism = 4,
        };
        var progressReports = new List<ItemScanProgress>();
        var progress = new SyncProgress<ItemScanProgress>(value => progressReports.Add(value));

        var first = new WeaponAssetReader().Scan(workspace.Fixture.ScanContent, options, progress, CancellationToken.None);
        Assert.False(first.FromCache);
        Assert.Equal(workspace.Fixture.ExpectedItemCount, first.Items.Count);
        Assert.NotEmpty(progressReports);
        Assert.Equal(workspace.Fixture.ExpectedItemCount, progressReports[^1].Completed);
        Assert.Equal(workspace.Fixture.ExpectedItemCount, progressReports[^1].Total);
        Assert.True(Directory.EnumerateFiles(cacheDirectory, "items-*.json").Any());

        var second = new WeaponAssetReader().Scan(workspace.Fixture.ScanContent, options, null, CancellationToken.None);
        Assert.True(second.FromCache);
        Assert.Equal(first.Items.Count, second.Items.Count);
        var firstPickaxe = Item(first, ItemFixtureSet.PickaxeStem);
        var secondPickaxe = Item(second, ItemFixtureSet.PickaxeStem);
        Assert.Equal(firstPickaxe.DisplayName, secondPickaxe.DisplayName);
        Assert.Equal(firstPickaxe.ItemKind, secondPickaxe.ItemKind);
        Assert.Equal(firstPickaxe.ModelPath, secondPickaxe.ModelPath);
        Assert.Equal(firstPickaxe.IconPath, secondPickaxe.IconPath);
        Assert.Equal(firstPickaxe.Properties.Count, secondPickaxe.Properties.Count);

        using var cts = new CancellationTokenSource();
        var cancelProgress = new SyncProgress<ItemScanProgress>(value =>
        {
            if (value.Completed >= 1)
            {
                cts.Cancel();
            }
        });
        Assert.ThrowsAny<OperationCanceledException>(() =>
            new WeaponAssetReader().Scan(
                workspace.Fixture.ScanContent,
                new ItemScanOptions { UseCache = false, MaxDegreeOfParallelism = 1 },
                cancelProgress,
                cts.Token));
    }

    [Fact]
    public void Inventory_FiltersBySearchKindRaritySupportAndModel()
    {
        using var workspace = new TempWorkspace();
        var items = new WeaponAssetReader().Scan(workspace.Fixture.ScanContent).Items;

        Assert.Equal(items.Count, ItemInventory.Filter(items).Count);
        Assert.Equal(ItemFixtureSet.PickaxeStem, Assert.Single(ItemInventory.Filter(items, new ItemInventoryFilter { Search = "Default Pickaxe" })).Id);
        Assert.Equal(ItemFixtureSet.PickaxeStem, Assert.Single(ItemInventory.Filter(items, new ItemInventoryFilter { Search = "Pickaxe Rare" })).Id);
        Assert.Equal(WeaponFixtureSet.RifleStem, Assert.Single(ItemInventory.Filter(items, new ItemInventoryFilter { Kind = ItemKind.Weapon, Search = "Assault" })).Id);
        Assert.Single(ItemInventory.Filter(items, new ItemInventoryFilter { Kind = ItemKind.Character }));
        Assert.Single(ItemInventory.Filter(items, new ItemInventoryFilter { Kind = ItemKind.Dance }));
        Assert.Empty(ItemInventory.Filter(items, new ItemInventoryFilter { Kind = ItemKind.Cosmetic }));
        Assert.Single(ItemInventory.Filter(items, new ItemInventoryFilter { Rarity = "Legendary" }));
        Assert.Equal(3, ItemInventory.Filter(items, new ItemInventoryFilter { Rarity = "EFortRarity::Rare" }).Count);
        Assert.All(ItemInventory.Filter(items, new ItemInventoryFilter { OnlySupported = true }), item => Assert.True(item.Supported));
        Assert.Equal(items.Count - 1, ItemInventory.Filter(items, new ItemInventoryFilter { OnlySupported = true }).Count);
        var withModel = ItemInventory.Filter(items, new ItemInventoryFilter { OnlyWithModel = true });
        Assert.Equal(5, withModel.Count);
        Assert.DoesNotContain(withModel, item => item.Id == ItemFixtureSet.EmoteStem);

        var summary = ItemInventory.Summarize(items, withModel.Count);
        Assert.Equal(items.Count, summary.Total);
        Assert.Equal(5, summary.WithModel);
        Assert.Equal(4, summary.WithIcon);
        Assert.Equal(items.Count - 1, summary.Supported);
        Assert.Equal(1, summary.Unsupported);
        Assert.Equal(3, summary.Gameplay);
        Assert.Equal(6, summary.Cosmetics);
        Assert.Contains("Legendary", summary.Rarities);
        Assert.Contains(ItemKind.Pickaxe, summary.Kinds);
    }

    [Fact]
    public void ViewportPayload_BuildsWeaponCardAndHonestNoModelState()
    {
        using var workspace = new TempWorkspace();
        var scan = new WeaponAssetReader().Scan(workspace.Fixture.ScanContent);

        var riflePayload = ItemViewportPayloadBuilder.Build(Item(scan, WeaponFixtureSet.RifleStem));
        Assert.True(riflePayload.HasModel);
        Assert.True(riflePayload.HasIcon);
        Assert.Equal("obj", riflePayload.ModelFormat);
        Assert.Equal("Weapon", riflePayload.KindLabel);
        Assert.Equal("Rare", riflePayload.RarityText);
        Assert.Contains(riflePayload.CardStats, stat => stat.Label == "Damage" && stat.Value == "31");
        Assert.Contains(riflePayload.CardStats, stat => stat.Label == "Magazine" && stat.Value == "30");
        Assert.Contains(riflePayload.CardStats, stat => stat.Label == "Fire rate" && stat.Value == "5.5");
        Assert.Contains(riflePayload.CardStats, stat => stat.Label == "Ammo" && stat.Value == "AthenaAmmoDataRifles");
        Assert.Contains("Assault Rifle", riflePayload.ViewportName);
        Assert.Equal("Gameplay", riflePayload.Focus);
        Assert.Equal("Weapons & gameplay", riflePayload.FocusLabel);
        Assert.Equal("#3d8bff", riflePayload.RarityColor);
        Assert.Equal("AthenaAmmoDataRifles", riflePayload.AmmoType);

        var pickaxePayload = ItemViewportPayloadBuilder.Build(Item(scan, ItemFixtureSet.PickaxeStem));
        Assert.True(pickaxePayload.HasModel);
        Assert.Equal("Cosmetic", pickaxePayload.Focus);
        Assert.Equal(ItemRarityPalette.ColorFor(pickaxePayload.RarityText), pickaxePayload.RarityColor);
        Assert.Equal("#9aa4b2", ItemRarityPalette.ColorFor("EFortRarity::Common"));
        Assert.Equal("#ff9f1c", ItemRarityPalette.ColorFor("Legendary"));
        Assert.Equal("#b05cff", ItemRarityPalette.ColorFor("EFortRarity::Epic"));
        Assert.Contains(pickaxePayload.CardStats, stat => stat.Label == "Type" && stat.Value == "Pickaxe");

        var emotePayload = ItemViewportPayloadBuilder.Build(Item(scan, ItemFixtureSet.EmoteStem));
        Assert.False(emotePayload.HasModel);
        Assert.True(emotePayload.HasIcon);
        Assert.Null(emotePayload.ModelPath);
        Assert.Contains("No 3D model resolved", emotePayload.Hint);
        Assert.Contains(ItemFixtureSet.EmoteStem, emotePayload.Hint);

        var unsupportedPayload = ItemViewportPayloadBuilder.Build(Item(scan, ItemFixtureSet.UnsupportedStem));
        Assert.False(unsupportedPayload.Supported);
        Assert.Contains("not a recognised item definition", unsupportedPayload.Hint, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void ItemJson_RoundTrip_ExportEditImport_BuildsEditedItemUnderTargetName()
    {
        using var workspace = new TempWorkspace();
        var scan = new WeaponAssetReader().Scan(workspace.Fixture.ScanContent);
        var pickaxe = Item(scan, ItemFixtureSet.PickaxeStem);

        var exportPath = Path.Combine(workspace.Root, "pickaxe.json");
        var exported = ItemJsonService.ExportJson(pickaxe.FilePath, exportPath);
        Assert.True(exported.Bytes > 1000);
        Assert.Equal(ItemFixtureSet.PickaxeStem, exported.ItemId);
        Assert.True(File.Exists(exportPath));

        var json = File.ReadAllText(exportPath);
        Assert.Contains("Default Pickaxe", json);
        Assert.Contains("MaxStackSize", json);
        var editedJson = json.Replace("Default Pickaxe", "Golden Pickaxe", StringComparison.Ordinal);
        Assert.NotEqual(json, editedJson);
        File.WriteAllText(exportPath, editedJson);

        var importDirectory = Path.Combine(workspace.Root, "json-edit");
        var importedAssetPath = Path.Combine(importDirectory, ItemFixtureSet.PickaxeStem + ".uasset");
        var imported = ItemJsonService.ImportJson(exportPath, importedAssetPath, splitExports: true);
        Assert.True(File.Exists(importedAssetPath));
        Assert.True(File.Exists(Path.ChangeExtension(importedAssetPath, ".uexp")));
        Assert.NotEmpty(imported.OutputFiles);

        var importedRecord = WeaponAssetReader.ReadSingleForValidation(importedAssetPath);
        Assert.Equal("Golden Pickaxe", importedRecord.DisplayName);
        Assert.Equal(ItemKind.Pickaxe, importedRecord.ItemKind);

        var result = new WeaponModBuilder().Build(new WeaponModRequest
        {
            Target = pickaxe,
            Mode = WeaponReplaceMode.UAssetGuiEdited,
            EditedWeaponPath = importedAssetPath,
            ModName = "GoldenPickaxe",
            WorkspaceRoot = workspace.WorkspaceRoot,
        });

        Assert.Contains(result.Changes, change => change.PropertyName == "DisplayName" && change.NewDisplay == "Golden Pickaxe");
        var staged = new WeaponAssetReader().Scan(result.StagingDirectory);
        var stagedPickaxe = Assert.Single(staged.Items);
        Assert.Equal(ItemFixtureSet.PickaxeStem, stagedPickaxe.Id);
        Assert.Equal("Golden Pickaxe", stagedPickaxe.DisplayName);
        Assert.Equal(ItemKind.Pickaxe, stagedPickaxe.ItemKind);
        Assert.Contains(result.Verification, line => line.Contains("UAssetGUI item staged", StringComparison.Ordinal));
        Assert.True(File.Exists(result.PakPath));
    }

    [Fact]
    public void Inventory_FocusFilterSplitsGameplayCosmeticsAndOther()
    {
        using var workspace = new TempWorkspace(includeGameplayExtras: true);
        var scan = new WeaponAssetReader().Scan(workspace.Fixture.ScanContent);
        Assert.Empty(scan.Issues);
        Assert.Equal(14, scan.Items.Count);
        Assert.Equal(7, scan.Items.Count(item => item.Focus == ItemFocus.Gameplay));
        Assert.Equal(6, scan.Items.Count(item => item.Focus == ItemFocus.Cosmetic));
        Assert.Equal(1, scan.Items.Count(item => item.Focus == ItemFocus.Other));
        Assert.DoesNotContain(ItemInventory.Filter(scan.Items, new ItemInventoryFilter { Focus = ItemFocus.Gameplay }), item => item.Focus != ItemFocus.Gameplay);
        Assert.Equal(6, ItemInventory.Filter(scan.Items, new ItemInventoryFilter { Focus = ItemFocus.Cosmetic }).Count);
        var gameplay = ItemInventory.Filter(scan.Items, new ItemInventoryFilter { Focus = ItemFocus.Gameplay, OnlySupported = true });
        Assert.Equal(7, gameplay.Count);
        Assert.All(gameplay, item => Assert.True(item.IsGameplayItem));
        Assert.Equal(ItemFocus.Gameplay, scan.Items.Single(item => item.Id == WeaponFixtureSet.RifleStem).Focus);
        Assert.Equal(ItemFocus.Gameplay, scan.Items.Single(item => item.Id == ItemFixtureSet.GenericItemStem).Focus);
        Assert.Equal(ItemFocus.Cosmetic, scan.Items.Single(item => item.Id == ItemFixtureSet.PickaxeStem).Focus);
        Assert.Equal(ItemFocus.Other, scan.Items.Single(item => item.Id == ItemFixtureSet.UnsupportedStem).Focus);

        var summary = ItemInventory.Summarize(scan.Items, gameplay.Count);
        Assert.Equal(7, summary.Gameplay);
        Assert.Equal(6, summary.Cosmetics);
        Assert.Equal(13, summary.Supported);
    }

    [Fact]
    public void Classify_RejectsUnknownItemDefinitionClasses_RegardlessOfStem()
    {
        foreach (var (stem, cls) in new[]
                 {
                     ("WID_Future", "FortMysteryItemDefinition"),
                     ("Item_Future", "FortMysteryItemDefinition"),
                     ("Random_Future", "FortMysteryItemDefinition"),
                     ("WID_Future", "FortMysteryDefinition"),
                 })
        {
            var result = ItemClassifier.Classify(stem, cls);
            Assert.Equal(ItemKind.Unsupported, result.Kind);
            Assert.False(result.Supported, $"{stem} / {cls} must stay read-only");
            Assert.Contains("not a recognised item definition", result.SupportNote, StringComparison.OrdinalIgnoreCase);
        }

        Assert.Equal(ItemKind.Consumable, ItemClassifier.Classify("Item_Shield", "FortShieldItemDefinition").Kind);
        var generic = ItemClassifier.Classify("Item_Cache", "FortItemDefinition");
        Assert.Equal(ItemKind.Item, generic.Kind);
        Assert.True(generic.Supported);
        var weapon = ItemClassifier.Classify("WID_Test", "FortWeaponRangedItemDefinition");
        Assert.Equal(ItemKind.Weapon, weapon.Kind);
        Assert.True(weapon.Supported);
    }

    [Fact]
    public void FocusAndKindLabels_RoundTripThroughDomainMetadata()
    {
        Assert.Equal(["All items", "Weapons & gameplay", "Cosmetics (readable)"], ItemFocusLabels.FilterOptions);
        Assert.Equal("All items", ItemFocusLabels.LabelFor(null));
        Assert.Equal("Weapons & gameplay", ItemFocusLabels.LabelFor(ItemFocus.Gameplay));
        Assert.Null(ItemFocusLabels.ParseFilter("All items"));
        Assert.Equal(ItemFocus.Gameplay, ItemFocusLabels.ParseFilter("Weapons & gameplay"));
        Assert.Equal(ItemFocus.Cosmetic, ItemFocusLabels.ParseFilter("Cosmetics (readable)"));
        Assert.Equal(ItemFocus.Gameplay, ItemFocusLabels.Parse("gameplay"));
        Assert.Equal(ItemFocus.Cosmetic, ItemFocusLabels.Parse("cosmetic"));
        Assert.Equal(ItemFocus.Other, ItemFocusLabels.Parse("unsupported"));
        foreach (var kind in ItemKindLabels.FilterKinds)
        {
            Assert.Equal(kind, ItemKindLabels.Parse(kind.Label()));
        }

        Assert.Equal(ItemKind.Character, ItemKindLabels.Parse("Character / Skin"));
        Assert.Equal(ItemKind.BackBling, ItemKindLabels.Parse("Back Bling"));
    }

    [Fact]
    public void Build_TrapAndConsumable_UseFullGameplayWorkflow()
    {
        using var workspace = new TempWorkspace(includeGameplayExtras: true);
        var scan = new WeaponAssetReader().Scan(workspace.Fixture.ScanContent);

        var trap = Item(scan, ItemFixtureSet.TrapStem);
        var trapRarity = WeaponModPlanner.PrepareChange(trap, new WeaponPropertyEdit(WeaponRoles.Weapon, "Rarity", "Legendary"));
        var trapStack = WeaponModPlanner.PrepareChange(trap, new WeaponPropertyEdit(WeaponRoles.Stats, "MaxStackSize", "10"));
        var trapBuilt = new WeaponModBuilder().Build(new WeaponModRequest
        {
            Target = trap,
            Mode = WeaponReplaceMode.EditProperties,
            Changes = [trapRarity, trapStack],
            ModName = "TrapMod",
            WorkspaceRoot = Path.Combine(workspace.WorkspaceRoot, "trap"),
        });
        Assert.True(File.Exists(trapBuilt.PakPath));
        var trapScan = new WeaponAssetReader().Scan(trapBuilt.StagingDirectory);
        Assert.Empty(trapScan.Issues);
        var stagedTrap = Assert.Single(trapScan.Items);
        Assert.Equal(ItemKind.Trap, stagedTrap.ItemKind);
        Assert.Equal(ItemFocus.Gameplay, stagedTrap.Focus);
        Assert.Equal("Legendary", stagedTrap.RarityText);
        var trapPayload = ItemViewportPayloadBuilder.Build(stagedTrap);
        Assert.Equal("Gameplay", trapPayload.Focus);
        Assert.Contains(trapPayload.CardStats, stat => stat.Label == "Max stack" && stat.Value == "10");

        var consumable = Item(scan, ItemFixtureSet.ConsumableStem);
        var exportPath = Path.Combine(workspace.Root, "medkit.json");
        ItemJsonService.ExportJson(consumable.FilePath, exportPath);
        var editedJson = File.ReadAllText(exportPath).Replace("Medkit", "Field Medkit", StringComparison.Ordinal);
        File.WriteAllText(exportPath, editedJson);
        var importedPath = Path.Combine(workspace.Root, "json-edit", ItemFixtureSet.ConsumableStem + ".uasset");
        ItemJsonService.ImportJson(exportPath, importedPath, splitExports: true);
        var consumableBuilt = new WeaponModBuilder().Build(new WeaponModRequest
        {
            Target = consumable,
            Mode = WeaponReplaceMode.UAssetGuiEdited,
            EditedWeaponPath = importedPath,
            ModName = "FieldMedkit",
            WorkspaceRoot = Path.Combine(workspace.WorkspaceRoot, "consumable"),
        });
        Assert.True(File.Exists(consumableBuilt.PakPath));
        var consumableScan = new WeaponAssetReader().Scan(consumableBuilt.StagingDirectory);
        Assert.Empty(consumableScan.Issues);
        var stagedConsumable = Assert.Single(consumableScan.Items);
        Assert.Equal(ItemKind.Consumable, stagedConsumable.ItemKind);
        Assert.Equal(ItemFocus.Gameplay, stagedConsumable.Focus);
        Assert.Equal("Field Medkit", stagedConsumable.DisplayName);
        var consumablePayload = ItemViewportPayloadBuilder.Build(stagedConsumable);
        Assert.Equal("Gameplay", consumablePayload.Focus);
        Assert.Contains(consumablePayload.CardStats, stat => stat.Label == "Type" && stat.Value == "Consumable");
    }

    [Fact]
    public void Scan_GameplayItems_HaveFocusPreviewsEditablePropertiesAndGameCardPayload()
    {
        using var workspace = new TempWorkspace(includeGameplayExtras: true);
        var scan = new WeaponAssetReader().Scan(workspace.Fixture.ScanContent);
        Assert.Empty(scan.Issues);

        var expected = new Dictionary<string, ItemKind>
        {
            [ItemFixtureSet.AmmoStem] = ItemKind.Ammo,
            [ItemFixtureSet.ConsumableStem] = ItemKind.Consumable,
            [ItemFixtureSet.TrapStem] = ItemKind.Trap,
            [ItemFixtureSet.UtilityStem] = ItemKind.Utility,
        };
        foreach (var (stem, kind) in expected)
        {
            var item = Item(scan, stem);
            Assert.Equal(kind, item.ItemKind);
            Assert.True(item.Supported, item.SupportNote);
            Assert.Equal(ItemFocus.Gameplay, item.Focus);
            Assert.Equal("Weapons & gameplay", item.FocusLabel);
            Assert.True(item.HasLinkedStats);
            Assert.False(string.IsNullOrWhiteSpace(item.IconPath));
            Assert.Contains(item.Properties, property => property.Editable);

            var payload = ItemViewportPayloadBuilder.Build(item);
            Assert.Equal("Gameplay", payload.Focus);
            Assert.Equal("Weapons & gameplay", payload.FocusLabel);
            Assert.False(string.IsNullOrWhiteSpace(payload.Description));
            Assert.True(payload.HasIcon);
            Assert.Contains(payload.CardStats, stat => stat.Label == "Type" && stat.Value == kind.Label());
            Assert.Contains(payload.CardStats, stat => stat.Label == "Max stack");
            Assert.Contains(payload.CardStats, stat => stat.Label == "Category");
            Assert.Equal(ItemRarityPalette.ColorFor(item.RarityText), payload.RarityColor);
        }

        var ammoPayload = ItemViewportPayloadBuilder.Build(Item(scan, ItemFixtureSet.AmmoStem));
        Assert.Contains("ammunition", ammoPayload.Description, StringComparison.OrdinalIgnoreCase);
        Assert.Equal("#4fc15d", ammoPayload.RarityColor);
        Assert.Contains(ammoPayload.CardStats, stat => stat.Label == "Max stack" && stat.Value == "999");
        var trap = Item(scan, ItemFixtureSet.TrapStem);
        Assert.Equal("Floor Spike Trap", trap.DisplayName);
        Assert.Contains(trap.Properties, property => property.AssetRole == WeaponRoles.Stats && property.RawName == "Description" && property.RawValue.Contains("spike trap", StringComparison.OrdinalIgnoreCase));

        var weapon = ItemViewportPayloadBuilder.Build(Item(scan, WeaponFixtureSet.RifleStem));
        Assert.Equal("Gameplay", weapon.Focus);
        Assert.Equal("#3d8bff", weapon.RarityColor);
    }

    [Fact]
    public void Build_GameplayItems_EditBuildAndReplaceStayInGameplayWorkflow()
    {
        using var workspace = new TempWorkspace(includeGameplayExtras: true);
        var scan = new WeaponAssetReader().Scan(workspace.Fixture.ScanContent);
        var ammo = Item(scan, ItemFixtureSet.AmmoStem);
        var rarity = WeaponModPlanner.PrepareChange(ammo, new WeaponPropertyEdit(WeaponRoles.Weapon, "Rarity", "Legendary"));
        var stack = WeaponModPlanner.PrepareChange(ammo, new WeaponPropertyEdit(WeaponRoles.Stats, "MaxStackSize", "250"));
        var built = new WeaponModBuilder().Build(new WeaponModRequest
        {
            Target = ammo,
            Mode = WeaponReplaceMode.EditProperties,
            Changes = [rarity, stack],
            ModName = "AmmoMod",
            WorkspaceRoot = workspace.WorkspaceRoot,
        });
        Assert.True(File.Exists(built.PakPath));
        Assert.Contains(built.Verification, line => line.Contains("Roundtrip stat table", StringComparison.Ordinal) && line.Contains("MaxStackSize=250"));
        var staged = new WeaponAssetReader().Scan(built.StagingDirectory);
        Assert.Empty(staged.Issues);
        var stagedAmmo = Assert.Single(staged.Items);
        Assert.Equal(ItemKind.Ammo, stagedAmmo.ItemKind);
        Assert.Equal(ItemFocus.Gameplay, stagedAmmo.Focus);
        Assert.Equal("Legendary", stagedAmmo.RarityText);
        Assert.Equal("250", stagedAmmo.Properties.Single(property => property.AssetRole == WeaponRoles.Stats && property.RawName == "MaxStackSize").RawValue);
        var stagedPayload = ItemViewportPayloadBuilder.Build(stagedAmmo);
        Assert.Equal("#ff9f1c", stagedPayload.RarityColor);
        Assert.Contains(stagedPayload.CardStats, stat => stat.Label == "Max stack" && stat.Value == "250");

        var utility = Item(scan, ItemFixtureSet.UtilityStem);
        var consumable = Item(scan, ItemFixtureSet.ConsumableStem);
        var replaced = new WeaponModBuilder().Build(new WeaponModRequest
        {
            Target = utility,
            Mode = WeaponReplaceMode.ReplaceWithExisting,
            ReplacementSource = consumable,
            ModName = "MedkitUtility",
            WorkspaceRoot = workspace.WorkspaceRoot,
        });
        Assert.True(File.Exists(replaced.PakPath));
        Assert.Contains(replaced.Changes, change => change.PropertyName == "AssetFile" && change.NewDisplay == consumable.FileName);
        var replacedScan = new WeaponAssetReader().Scan(replaced.StagingDirectory);
        Assert.Empty(replacedScan.Issues);
        var replacedUtility = Assert.Single(replacedScan.Items);
        Assert.Equal(ItemFixtureSet.UtilityStem, replacedUtility.Id);
        Assert.Equal("Medkit", replacedUtility.DisplayName);
        Assert.Equal(ItemKind.Consumable, replacedUtility.ItemKind);
        Assert.Equal(ItemFocus.Gameplay, replacedUtility.Focus);
        Assert.Equal(ItemFixtureSet.ConsumableRow, replacedUtility.StatRowName);
    }

    [Fact]
    public void Build_GenericItem_EditsAssetAndDataTableRow_AndRejectsUnsupportedItem()
    {
        using var workspace = new TempWorkspace();
        var scan = new WeaponAssetReader().Scan(workspace.Fixture.ScanContent);
        var pickaxe = Item(scan, ItemFixtureSet.PickaxeStem);

        var rarity = WeaponModPlanner.PrepareChange(pickaxe, new WeaponPropertyEdit(WeaponRoles.Weapon, "Rarity", "Legendary"));
        var stack = WeaponModPlanner.PrepareChange(pickaxe, new WeaponPropertyEdit(WeaponRoles.Stats, "MaxStackSize", "5"));
        Assert.Equal("MaxStackSize (MaxStackSize): 1 → 5", stack.DisplayLine);

        var result = new WeaponModBuilder().Build(new WeaponModRequest
        {
            Target = pickaxe,
            Mode = WeaponReplaceMode.EditProperties,
            Changes = [rarity, stack],
            ModName = "PickaxeMod",
            WorkspaceRoot = workspace.WorkspaceRoot,
        });

        Assert.Equal("PickaxeMod_P", result.PakBaseName);
        Assert.Equal(2, result.Changes.Count);
        Assert.Contains(result.Verification, line => line.Contains("Roundtrip item", StringComparison.Ordinal));
        Assert.Contains(result.Verification, line => line.Contains("Roundtrip stat table", StringComparison.Ordinal) && line.Contains("MaxStackSize=5"));

        var stagedScan = new WeaponAssetReader().Scan(result.StagingDirectory);
        Assert.Empty(stagedScan.Issues);
        var stagedPickaxe = Assert.Single(stagedScan.Items);
        Assert.Equal(ItemKind.Pickaxe, stagedPickaxe.ItemKind);
        Assert.Equal("Legendary", stagedPickaxe.RarityText);
        Assert.Equal("5", stagedPickaxe.Properties.Single(property => property.AssetRole == WeaponRoles.Stats && property.RawName == "MaxStackSize").RawValue);
        Assert.Equal("1", stagedPickaxe.Properties.Single(property => property.AssetRole == WeaponRoles.Weapon && property.RawName == "MaxStackSize").RawValue);

        var unsupported = Item(scan, ItemFixtureSet.UnsupportedStem);
        var unsupportedWorkspace = Path.Combine(workspace.Root, "unsupported-mods");
        var exception = Assert.Throws<InvalidOperationException>(() => new WeaponModBuilder().Build(new WeaponModRequest
        {
            Target = unsupported,
            Mode = WeaponReplaceMode.EditProperties,
            Changes = [new WeaponChange(WeaponRoles.Weapon, "MaxStackSize", "MaxStackSize", "0", "1", "0", "1")],
            WorkspaceRoot = unsupportedWorkspace,
        }));
        Assert.Contains("not supported", exception.Message, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("Nothing was written", exception.Message);
        Assert.False(Directory.Exists(unsupportedWorkspace));
    }

    [Fact]
    public void Build_GenericItem_ReplaceWithExisting_WorksUnderTargetName()
    {
        using var workspace = new TempWorkspace();
        var scan = new WeaponAssetReader().Scan(workspace.Fixture.ScanContent);
        var pickaxe = Item(scan, ItemFixtureSet.PickaxeStem);
        var glider = Item(scan, ItemFixtureSet.GliderStem);

        var result = new WeaponModBuilder().Build(new WeaponModRequest
        {
            Target = pickaxe,
            Mode = WeaponReplaceMode.ReplaceWithExisting,
            ReplacementSource = glider,
            ModName = "GliderPickaxe",
            WorkspaceRoot = workspace.WorkspaceRoot,
        });

        Assert.Contains(result.Changes, change => change.PropertyName == "AssetFile" && change.NewDisplay == glider.FileName);
        Assert.Contains(result.Changes, change => change.PropertyName == "Rarity" && change.NewRaw == "EFortRarity::Epic");
        Assert.Contains(result.Warnings, warning => warning.Contains("whole item package", StringComparison.OrdinalIgnoreCase));
        var staged = new WeaponAssetReader().Scan(result.StagingDirectory);
        var stagedPickaxe = Assert.Single(staged.Items);
        Assert.Equal(ItemFixtureSet.PickaxeStem, stagedPickaxe.Id);
        Assert.Equal("Standard Glider", stagedPickaxe.DisplayName);
        Assert.Equal("Glider", stagedPickaxe.ClassName.Contains("Glider") ? "Glider" : stagedPickaxe.ClassName);
        Assert.Equal(ItemFixtureSet.GliderRow, stagedPickaxe.StatRowName);
        Assert.Empty(staged.Issues);
    }

    [Fact]
    public void ToolDetector_FindsLocalToolsAndReportsMissingWithDownloadHints()
    {
        using var workspace = new TempWorkspace();
        var toolsDirectory = Directory.CreateDirectory(Path.Combine(workspace.Root, "tools")).FullName;
        var expected = new Dictionary<StudioToolKind, string>
        {
            [StudioToolKind.UAssetGui] = "UAssetGUI.exe",
            [StudioToolKind.FModel] = "FModel.exe",
            [StudioToolKind.Repak] = "repak.exe",
            [StudioToolKind.Retoc] = "retoc.exe",
            [StudioToolKind.Blender] = "blender.exe",
        };
        foreach (var fileName in expected.Values)
        {
            File.WriteAllText(Path.Combine(toolsDirectory, fileName), "not-a-real-executable");
        }

        var detector = new StudioToolDetector();
        var found = detector.DetectAll(new StudioToolDetectionOptions
        {
            SearchDirectories = [toolsDirectory],
            IncludeSystemPaths = false,
            ProbeVersions = false,
        });
        Assert.Equal(5, found.Count);
        Assert.All(found, tool =>
        {
            Assert.True(tool.Found, tool.Message);
            Assert.Equal(Path.Combine(toolsDirectory, expected[tool.Kind]), tool.ExecutablePath, ignoreCase: true);
            Assert.True(File.Exists(tool.ExecutablePath));
        });

        var emptyDirectory = Directory.CreateDirectory(Path.Combine(workspace.Root, "empty-tools")).FullName;
        var missing = detector.DetectAll(new StudioToolDetectionOptions
        {
            SearchDirectories = [emptyDirectory],
            IncludeSystemPaths = false,
            IncludeBundledTools = false,
            ProbeVersions = false,
        });
        Assert.All(missing, tool =>
        {
            Assert.False(tool.Found);
            Assert.Null(tool.ExecutablePath);
            Assert.Contains("was not found", tool.Message);
            Assert.Contains("http", tool.DownloadUrl);
            Assert.False(string.IsNullOrWhiteSpace(tool.DownloadHint));
        });
        Assert.Contains(missing, tool => tool.Kind == StudioToolKind.UAssetGui && tool.DownloadUrl.Contains("UAssetGUI", StringComparison.OrdinalIgnoreCase));
        Assert.Contains(missing, tool => tool.Kind == StudioToolKind.Retoc && tool.DownloadUrl.Contains("retoc", StringComparison.OrdinalIgnoreCase));
        Assert.Contains(missing, tool => tool.Kind == StudioToolKind.FModel && tool.DownloadUrl.Contains("fmodel", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void PakToolService_ReadsExtractsPacksAndVerifies_WithoutExternalTools()
    {
        using var workspace = new TempWorkspace();
        var scan = new WeaponAssetReader().Scan(workspace.Fixture.ScanContent);
        var pickaxe = Item(scan, ItemFixtureSet.PickaxeStem);
        var build = new WeaponModBuilder().Build(new WeaponModRequest
        {
            Target = pickaxe,
            Mode = WeaponReplaceMode.EditProperties,
            Changes =
            [
                WeaponModPlanner.PrepareChange(pickaxe, new WeaponPropertyEdit(WeaponRoles.Stats, "MaxStackSize", "3")),
                WeaponModPlanner.PrepareChange(pickaxe, new WeaponPropertyEdit(WeaponRoles.Weapon, "Rarity", "Legendary")),
            ],
            ModName = "PakToolTest",
            WorkspaceRoot = workspace.WorkspaceRoot,
        });

        var pakService = new PakToolService(autoDetect: false);
        var info = pakService.ReadPak(build.PakPath!);
        Assert.Equal(4, info.FileCount);
        Assert.Equal(PakVersion.V8B, info.Version);
        var entries = pakService.ListPak(build.PakPath!);
        Assert.Contains("FortniteGame/Content/Athena/Items/Pickaxes/AthenaPickaxe_Default.uasset", entries);
        Assert.Contains("FortniteGame/Content/Athena/Items/Pickaxes/AthenaPickaxe_Default.uexp", entries);
        Assert.Contains("FortniteGame/Content/Athena/Items/AthenaItems.uasset", entries);
        Assert.Contains("FortniteGame/Content/Athena/Items/AthenaItems.uexp", entries);

        var verification = pakService.VerifyPak(build.PakPath!);
        Assert.Equal(4, verification.FileCount);
        Assert.Contains(verification.Checks, check => check.Contains("Built-in PakReader", StringComparison.Ordinal));
        Assert.Contains(verification.Checks, check => check.Contains("repak was not found", StringComparison.OrdinalIgnoreCase));

        var extractDirectory = Path.Combine(workspace.Root, "extracted");
        var extracted = pakService.ExtractPak(build.PakPath!, extractDirectory);
        Assert.Equal(4, extracted.Count);
        var extractedPickaxe = Path.Combine(extractDirectory, "FortniteGame", "Content", "Athena", "Items", "Pickaxes", ItemFixtureSet.PickaxeStem + ".uasset");
        Assert.True(File.Exists(extractedPickaxe));
        var extractedScan = new WeaponAssetReader().Scan(extractDirectory);
        var extractedItem = Item(extractedScan, ItemFixtureSet.PickaxeStem);
        Assert.Equal("3", extractedItem.Properties.Single(property => property.AssetRole == WeaponRoles.Stats && property.RawName == "MaxStackSize").RawValue);

        var repackedPath = Path.Combine(workspace.Root, "repacked.pak");
        var repacked = pakService.PackDirectory(build.StagingDirectory, repackedPath);
        Assert.True(File.Exists(repackedPath));
        Assert.Contains(repacked.Verification, line => line.Contains("Built-in PakReader", StringComparison.OrdinalIgnoreCase));
        Assert.Equal(4, pakService.VerifyPak(repackedPath).FileCount);
    }

    [Fact]
    public void RetocToolService_MissingToolFailsWithDownloadHint()
    {
        var service = new RetocToolService(autoDetect: false);
        Assert.False(service.IsAvailable);
        Assert.Null(service.ExecutablePath);
        var exception = Assert.Throws<InvalidOperationException>(() => service.Info("missing.utoc"));
        Assert.Contains("retoc was not found", exception.Message);
        Assert.Contains("https://github.com/trumank/retoc/releases", exception.Message);
        Assert.Contains("IoStore", exception.Message);
    }

    [Fact]
    public async Task AssetImport_IndexesItemsWithKindMetadataThumbnailsAndSkipsDataTablesInFolders()
    {
        using var workspace = new TempWorkspace();
        var catalogPath = Path.Combine(workspace.Root, "catalog", "catalog.db");
        var catalog = new AssetCatalog(catalogPath);
        await catalog.InitializeAsync();
        var thumbnails = new ThumbnailStore(Path.Combine(workspace.Root, "thumbs"));
        var service = new AssetImportService(catalog, thumbnails);

        var summary = await service.ImportFolderAsync(
            workspace.Fixture.ScanContent,
            new AssetImportOptions(Source: "items-fixture"),
            null,
            CancellationToken.None);

        Assert.False(summary.WasCanceled);
        Assert.Equal(0, summary.Failed);
        Assert.Equal(0, summary.Duplicates);
        var itemsPage = await catalog.QueryAsync(new AssetQuery { Kind = AssetKind.Item, Limit = 100 });
        Assert.Equal(workspace.Fixture.ExpectedItemCount, itemsPage.Total);
        Assert.Equal(workspace.Fixture.ExpectedItemCount, summary.Imported - (await catalog.QueryAsync(new AssetQuery { Limit = 200 })).Items.Count(asset => asset.Kind != AssetKind.Item));

        var pickaxe = itemsPage.Items.Single(asset => asset.FileName == ItemFixtureSet.PickaxeStem + ".uasset");
        Assert.Equal(AssetKind.Item, pickaxe.Kind);
        Assert.Equal("uasset", pickaxe.Format);
        Assert.Equal(AssetStatus.Ready, pickaxe.Status);
        Assert.NotNull(pickaxe.ThumbnailPath);
        Assert.True(File.Exists(pickaxe.ThumbnailPath));
        var metadata = AssetMetadataJson.Deserialize(pickaxe.MetadataJson);
        Assert.NotNull(metadata);
        Assert.True(metadata!.IsItem);
        Assert.Equal("Pickaxe", metadata.ItemKind);
        Assert.Equal("AthenaPickaxeItemDefinition", metadata.ClassName);
        Assert.Equal("Rare", metadata.Rarity);
        Assert.Equal(ItemFixtureSet.PickaxeStem, metadata.ItemId);
        Assert.Equal("Athena/Items/Pickaxes/AthenaPickaxe_Default.uasset", metadata.GamePath);
        Assert.Equal(ItemFixtureSet.ItemsTableStem, metadata.DataTable);
        Assert.Equal(ItemFixtureSet.PickaxeRow, metadata.DataTableRow);
        Assert.True(metadata.ItemSupported);
        Assert.Equal(workspace.Fixture.PickaxeModelPath, metadata.ModelPath, ignoreCase: true);
        Assert.Equal(workspace.Fixture.PickaxeIconPath, metadata.IconPath, ignoreCase: true);

        var unsupported = itemsPage.Items.Single(asset => asset.FileName == ItemFixtureSet.UnsupportedStem + ".uasset");
        var unsupportedMetadata = AssetMetadataJson.Deserialize(unsupported.MetadataJson);
        Assert.NotNull(unsupportedMetadata);
        Assert.Equal("Unsupported", unsupportedMetadata!.ItemKind);
        Assert.False(unsupportedMetadata.ItemSupported);
        Assert.Contains(unsupportedMetadata.Warnings!, warning => warning.Contains("not a recognised item definition", StringComparison.OrdinalIgnoreCase));

        var tableAsset = await catalog.QueryAsync(new AssetQuery { Search = ItemFixtureSet.ItemsTableStem + ".uasset", Limit = 10 });
        Assert.Empty(tableAsset.Items);

        var directTable = await service.ImportPathsAsync(
            [workspace.Fixture.ItemsTablePath],
            new AssetImportOptions(),
            null,
            CancellationToken.None);
        Assert.Equal(1, directTable.Failed);
        var failed = Assert.Single(directTable.Items);
        Assert.Contains("no readable weapon/item export", failed.Message);
    }

    [Fact]
    public void AssetPathGuard_AllowsProjectItemTreesButProtectsGameInstall()
    {
        Assert.True(AssetPathGuard.IsSupported("C:/exports/FortniteGame/Content/Athena/Items/Pickaxes/AthenaPickaxe_Default.uasset"));
        Assert.Equal(AssetKind.Item, AssetPathGuard.KindFor("C:/exports/AthenaPickaxe_Default.uasset"));
        Assert.False(AssetPathGuard.IsProtected("C:/exports/FortniteGame/Content/Athena/Items/Pickaxes/AthenaPickaxe_Default.uasset"));
        Assert.True(AssetPathGuard.IsProtected("C:/Program Files/Epic Games/Fortnite/FortniteGame/Content/Paks/pakchunk0-WindowsClient.pak"));
        Assert.True(AssetPathGuard.IsProtected("D:/Games/Fortnite/FortniteGame/Binaries/Win64/FortniteClient.exe"));
    }

    [Fact]
    public void PropertyTree_ShowsStructsEnumsTextNamesAndReferencesReadably()
    {
        using var workspace = new TempWorkspace();
        var asset = new UAsset(workspace.Fixture.PickaxePath, EngineVersion.UNKNOWN);
        var export = Assert.IsType<NormalExport>(asset.Exports.First(item => item is NormalExport));
        var tree = ItemPropertyTree.BuildList(export.Data, asset);

        var handle = tree.Single(node => node.Name == "ItemData");
        Assert.Equal("DataTableRowHandle", handle.Type);
        Assert.Contains(handle.Children, child => child.Name == "DataTable" && child.Type == "Object reference");
        Assert.Contains(handle.Children, child => child.Name == "RowName" && child.DisplayValue == ItemFixtureSet.PickaxeRow);

        var rarity = tree.Single(node => node.Name == "Rarity");
        Assert.Equal("Enum<EFortRarity>", rarity.Type);
        Assert.Equal("Rare", rarity.DisplayValue);
        Assert.Equal("EFortRarity::Rare", rarity.RawValue);
        Assert.True(rarity.Editable);

        var displayName = tree.Single(node => node.Name == "DisplayName");
        Assert.Equal("Default Pickaxe", displayName.DisplayValue);
        Assert.Equal("Text (display name)", displayName.Type);

        var itemType = tree.Single(node => node.Name == "ItemType");
        Assert.Equal("Name", itemType.Type);
        Assert.Contains("AthenaPickaxeItemDefinition", itemType.DisplayValue);
    }

    [Fact]
    public void Build_RejectsUnsupportedEditedReplacementAndTargetSources_WithoutWriting()
    {
        using var workspace = new TempWorkspace();
        var scan = new WeaponAssetReader().Scan(workspace.Fixture.ScanContent);
        var pickaxe = Item(scan, ItemFixtureSet.PickaxeStem);
        var unsupported = Item(scan, ItemFixtureSet.UnsupportedStem);
        var modsRoot = Path.Combine(workspace.Root, "mods-unsupported");

        Assert.Throws<InvalidOperationException>(() => WeaponEditedAssetInspector.Prepare(pickaxe, unsupported.FilePath, null));
        Assert.Throws<InvalidOperationException>(() => WeaponEditedAssetInspector.ValidateEditedWeapon(pickaxe, unsupported.FilePath));
        var unsupportedJsonPath = Path.Combine(workspace.Root, "unsupported.json");
        ItemJsonService.ExportJson(unsupported.FilePath, unsupportedJsonPath);
        var renamedUnsupported = ItemJsonService.ImportJson(
            unsupportedJsonPath,
            Path.Combine(workspace.Root, "unsupported-json", pickaxe.Id + ".uasset"),
            splitExports: true);
        Assert.Throws<InvalidOperationException>(() => WeaponEditedAssetInspector.ValidateEditedWeapon(pickaxe, renamedUnsupported.OutputAssetPath));
        Assert.Throws<InvalidOperationException>(() => new WeaponModBuilder().Build(new WeaponModRequest
        {
            Target = pickaxe,
            Mode = WeaponReplaceMode.UAssetGuiEdited,
            EditedWeaponPath = renamedUnsupported.OutputAssetPath,
            ModName = "UnsupportedJson",
            WorkspaceRoot = modsRoot,
        }));
        Assert.Throws<InvalidOperationException>(() => WeaponEditedAssetInspector.Prepare(unsupported, pickaxe.FilePath, null));
        Assert.Throws<InvalidOperationException>(() => WeaponModPlanner.PlanReplacementChanges(pickaxe, unsupported, WeaponReplaceMode.ReplaceWithExisting));

        Assert.Throws<InvalidOperationException>(() => new WeaponModBuilder().Build(new WeaponModRequest
        {
            Target = pickaxe,
            Mode = WeaponReplaceMode.ReplaceWithExisting,
            ReplacementSource = unsupported,
            ModName = "UnsupportedReplace",
            WorkspaceRoot = modsRoot,
        }));
        Assert.Throws<InvalidOperationException>(() => new WeaponModBuilder().Build(new WeaponModRequest
        {
            Target = pickaxe,
            Mode = WeaponReplaceMode.CustomAsset,
            CustomAssetPath = unsupported.FilePath,
            ModName = "UnsupportedCustom",
            WorkspaceRoot = modsRoot,
        }));
        Assert.Throws<InvalidOperationException>(() => new WeaponModBuilder().Build(new WeaponModRequest
        {
            Target = pickaxe,
            Mode = WeaponReplaceMode.UAssetGuiEdited,
            EditedWeaponPath = unsupported.FilePath,
            ModName = "UnsupportedEdited",
            WorkspaceRoot = modsRoot,
        }));

        Assert.False(Directory.Exists(modsRoot));
    }

    [Fact]
    public void Scan_SingleFile_ResolvesNearbyLinkedDataTable_AndBuildsStatEdit()
    {
        using var workspace = new TempWorkspace();
        var singleScan = new WeaponAssetReader().Scan(
            workspace.Fixture.PickaxePath,
            new ItemScanOptions { ResolveNearbyDataTables = true });
        var pickaxe = Assert.Single(singleScan.Items);
        Assert.True(pickaxe.HasLinkedStats);
        Assert.Equal(ItemFixtureSet.ItemsTableStem, pickaxe.StatTableName);
        Assert.Equal(ItemFixtureSet.PickaxeRow, pickaxe.StatRowName);
        Assert.Contains(ItemFixtureSet.ItemsTableStem + ".uasset", singleScan.DataTablesFound);

        var validationRecord = WeaponAssetReader.ReadSingleForValidation(workspace.Fixture.PickaxePath);
        Assert.True(validationRecord.HasLinkedStats);

        var change = WeaponModPlanner.PrepareChange(pickaxe, new WeaponPropertyEdit(WeaponRoles.Stats, "MaxStackSize", "4"));
        var result = new WeaponModBuilder().Build(new WeaponModRequest
        {
            Target = pickaxe,
            Mode = WeaponReplaceMode.EditProperties,
            Changes = [change],
            ModName = "SingleFileStat",
            WorkspaceRoot = workspace.WorkspaceRoot,
        });
        Assert.Contains(result.Changes, item => item.PropertyName == "MaxStackSize" && item.NewRaw == "4");
        Assert.True(File.Exists(result.PakPath));
    }

    [Fact]
    public void Scan_Cache_InvalidatesWhenLinkedDataTableAppears_AndKeepsDataTablesFound()
    {
        using var workspace = new TempWorkspace();
        var cacheDirectory = Path.Combine(workspace.Root, "cache");
        var options = new ItemScanOptions { CacheDirectory = cacheDirectory, MaxDegreeOfParallelism = 4 };
        var tablePath = workspace.Fixture.ItemsTablePath;
        var tableUexp = Path.ChangeExtension(tablePath, ".uexp");
        var tableBytes = File.ReadAllBytes(tablePath);
        byte[]? tableUexpBytes = File.Exists(tableUexp) ? File.ReadAllBytes(tableUexp) : null;
        File.Delete(tablePath);
        if (File.Exists(tableUexp))
        {
            File.Delete(tableUexp);
        }

        var first = new WeaponAssetReader().Scan(workspace.Fixture.ScanContent, options, null, CancellationToken.None);
        Assert.False(first.FromCache);
        var pickaxeWithoutTable = Item(first, ItemFixtureSet.PickaxeStem);
        Assert.False(pickaxeWithoutTable.HasLinkedStats);
        Assert.DoesNotContain(ItemFixtureSet.ItemsTableStem + ".uasset", first.DataTablesFound);

        File.WriteAllBytes(tablePath, tableBytes);
        if (tableUexpBytes is not null)
        {
            File.WriteAllBytes(tableUexp, tableUexpBytes);
        }

        var second = new WeaponAssetReader().Scan(workspace.Fixture.ScanContent, options, null, CancellationToken.None);
        Assert.False(second.FromCache);
        Assert.True(Item(second, ItemFixtureSet.PickaxeStem).HasLinkedStats);
        Assert.Contains(ItemFixtureSet.ItemsTableStem + ".uasset", second.DataTablesFound);

        var third = new WeaponAssetReader().Scan(workspace.Fixture.ScanContent, options, null, CancellationToken.None);
        Assert.True(third.FromCache);
        Assert.True(Item(third, ItemFixtureSet.PickaxeStem).HasLinkedStats);
        Assert.Contains(ItemFixtureSet.ItemsTableStem + ".uasset", third.DataTablesFound);
    }

    [Fact]
    public void JsonImport_RefusesToOverwriteExistingOutputUnlessExplicitlyAllowed()
    {
        using var workspace = new TempWorkspace();
        var exportPath = Path.Combine(workspace.Root, "pickaxe-overwrite.json");
        ItemJsonService.ExportJson(workspace.Fixture.PickaxePath, exportPath);
        var outputDirectory = Path.Combine(workspace.Root, "json-overwrite");
        var outputPath = Path.Combine(outputDirectory, ItemFixtureSet.PickaxeStem + ".uasset");
        ItemJsonService.ImportJson(exportPath, outputPath, splitExports: true);
        var originalBytes = File.ReadAllBytes(outputPath);

        var exception = Assert.Throws<InvalidOperationException>(() =>
            ItemJsonService.ImportJson(exportPath, outputPath, splitExports: true));
        Assert.Contains("already exists", exception.Message, StringComparison.OrdinalIgnoreCase);
        Assert.Equal(originalBytes, File.ReadAllBytes(outputPath));

        var rewritten = ItemJsonService.ImportJson(exportPath, outputPath, splitExports: true, overwrite: true);
        Assert.Equal(outputPath, rewritten.OutputAssetPath);
        Assert.True(File.Exists(outputPath));
    }
}
