using OnyxStudio.WeaponFixtureGenerator;

if (args.Length == 0 || args[0] is "-h" or "--help")
{
    Console.WriteLine("Onyx Studio weapon/item fixture generator (synthetic UE 4.26 test assets, not game content)");
    Console.WriteLine("Usage: generate <outputDir> [--split] [--uassetgui-edits] [--items] [--gameplay-extras]");
    return 0;
}

try
{
    string? output = null;
    var split = false;
    var includeEdits = false;
    var includeItems = false;
    var includeGameplayExtras = false;
    for (var index = 0; index < args.Length; index++)
    {
        if (args[index].Equals("generate", StringComparison.OrdinalIgnoreCase) && index == 0)
        {
            continue;
        }

        if (args[index].Equals("--split", StringComparison.OrdinalIgnoreCase))
        {
            split = true;
        }
        else if (args[index].Equals("--uassetgui-edits", StringComparison.OrdinalIgnoreCase))
        {
            includeEdits = true;
        }
        else if (args[index].Equals("--items", StringComparison.OrdinalIgnoreCase))
        {
            includeItems = true;
        }
        else if (args[index].Equals("--gameplay-extras", StringComparison.OrdinalIgnoreCase))
        {
            includeGameplayExtras = true;
        }
        else if (output is null)
        {
            output = args[index];
        }
    }

    if (output is null)
    {
        Console.Error.WriteLine("ERROR: missing output directory.");
        return 1;
    }

    if (includeItems)
    {
        var items = ItemFixtureSet.Generate(output, split, includeGameplayExtras);
        Console.WriteLine($"Fixture root: {items.Root}");
        Console.WriteLine($"Split exports: {items.SplitExports}");
        Console.WriteLine($"Items DataTable: {items.ItemsTablePath}");
        Console.WriteLine($"Weapon: {items.RiflePath}");
        Console.WriteLine($"Pickaxe: {items.PickaxePath} (model {items.PickaxeModelPath}, icon {items.PickaxeIconPath})");
        Console.WriteLine($"Glider: {items.GliderPath}");
        Console.WriteLine($"Back Bling: {items.BackBlingPath}");
        Console.WriteLine($"Dance: {items.DancePath}");
        Console.WriteLine($"Emote: {items.EmotePath}");
        Console.WriteLine($"Character: {items.CharacterPath}");
        Console.WriteLine($"Generic item: {items.GenericItemPath}");
        Console.WriteLine($"Unsupported item: {items.UnsupportedPath}");
        if (includeGameplayExtras)
        {
            Console.WriteLine($"Gameplay extras: {items.GameplayDirectory} (Ammo, Consumable, Trap, Utility)");
        }
    }
    else
    {
        var set = WeaponFixtureSet.Generate(output, split);
        Console.WriteLine($"Fixture root: {set.Root}");
        Console.WriteLine($"Split exports: {set.SplitExports}");
        Console.WriteLine($"DataTable: {set.DataTablePath}");
        Console.WriteLine($"Weapon: {set.RiflePath}");
        Console.WriteLine($"Weapon: {set.ShotgunPath}");
        Console.WriteLine($"Custom weapon: {set.CustomPath}");
    }

    if (includeEdits)
    {
        var edits = WeaponFixtureSet.GenerateUAssetGuiEdits(Path.Combine(Path.GetFullPath(output), "uassetgui-edits"), split);
        Console.WriteLine($"UAssetGUI-edited WID: {edits.EditedWidPath}");
        Console.WriteLine($"UAssetGUI-edited DataTable: {edits.EditedTablePath}");
        Console.WriteLine($"UAssetGUI-edited DataTable missing rifle row: {edits.EditedTableMissingRifleRowPath}");
    }

    return 0;
}
catch (Exception exception)
{
    Console.Error.WriteLine($"ERROR: {exception.Message}");
    return 2;
}
