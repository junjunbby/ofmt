using OnyxStudio.WeaponFixtureGenerator;
using OnyxStudio.Weapons.Models;
using OnyxStudio.Weapons.Services;

namespace OnyxStudio.Tests;

public sealed class StudioDescriptionsTests
{
    [Fact]
    public void EveryKnownPropertyTypeConceptAndHeader_HasANonEmptyDescription()
    {
        Assert.NotEmpty(StudioDescriptions.KnownPropertyNames);
        Assert.NotEmpty(StudioDescriptions.KnownTypeNames);
        Assert.NotEmpty(StudioDescriptions.KnownConceptNames);

        foreach (var name in StudioDescriptions.KnownPropertyNames)
        {
            Assert.False(string.IsNullOrWhiteSpace(StudioDescriptions.PropertyDescription(name)), $"Missing property description: {name}");
        }

        foreach (var name in StudioDescriptions.KnownTypeNames)
        {
            Assert.False(string.IsNullOrWhiteSpace(StudioDescriptions.TypeDescription(name)), $"Missing type description: {name}");
        }

        foreach (var name in StudioDescriptions.KnownConceptNames)
        {
            Assert.False(string.IsNullOrWhiteSpace(StudioDescriptions.ConceptDescription(name)), $"Missing concept description: {name}");
        }

        foreach (var label in new[]
                 {
                     "Source asset", "Source .uexp", "Asset bytes", ".uexp bytes", "SHA-256", "Requested engine",
                     "Detected engine", "Mappings", "Legacy file version", "Package flags", "Name map entries",
                     "Imports", "Exports", "Custom versions",
                 })
        {
            Assert.False(string.IsNullOrWhiteSpace(StudioDescriptions.HeaderDescription(label)), $"Missing header description: {label}");
        }
    }

    [Fact]
    public void Descriptions_CoverDataTableDamageAndItemLinks_WithConcreteMeaning()
    {
        var datatable = StudioDescriptions.ConceptDescription("datatable");
        Assert.Contains("row", datatable, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("column", datatable, StringComparison.OrdinalIgnoreCase);

        var damage = StudioDescriptions.PropertyDescription("DmgPB");
        Assert.Contains("damage", damage, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("higher", damage, StringComparison.OrdinalIgnoreCase);

        var rowName = StudioDescriptions.PropertyDescription("RowName");
        Assert.Contains("row", rowName, StringComparison.OrdinalIgnoreCase);

        var link = StudioDescriptions.ConceptDescription("itemlink");
        Assert.Contains("DataTableRowHandle", link, StringComparison.Ordinal);
        Assert.Contains("RowName", link, StringComparison.Ordinal);

        Assert.Contains("spreadsheet", StudioDescriptions.ConceptDescription("datatable"), StringComparison.OrdinalIgnoreCase);
        Assert.Contains("column", StudioDescriptions.ConceptDescription("column"), StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void UnknownNames_ReturnEmpty_AndLookupIsCaseInsensitive()
    {
        Assert.Equal(string.Empty, StudioDescriptions.PropertyDescription("NotARealProperty"));
        Assert.Equal(string.Empty, StudioDescriptions.PropertyDescription(null));
        Assert.Equal(string.Empty, StudioDescriptions.TypeDescription("NotARealType"));
        Assert.Equal(string.Empty, StudioDescriptions.ConceptDescription("not-a-concept"));
        Assert.Equal(string.Empty, StudioDescriptions.HeaderDescription("Unknown header"));

        Assert.Equal(StudioDescriptions.PropertyDescription("DmgPB"), StudioDescriptions.PropertyDescription("dmgpb"));
        Assert.Equal(StudioDescriptions.ConceptDescription("datatable"), StudioDescriptions.ConceptDescription("DataTable"));
        Assert.Equal(StudioDescriptions.TypeDescription("Float"), StudioDescriptions.TypeDescription("FloatProperty"));
        Assert.Equal(StudioDescriptions.TypeDescription("Struct"), StudioDescriptions.TypeDescription("Struct · DataTableRowHandle"));
        Assert.Equal(StudioDescriptions.TypeDescription("Row"), StudioDescriptions.TypeDescription("Row · FortItemRow"));
    }

    [Fact]
    public void WeaponPropertyCatalog_DescribesEveryKnownRawName_AndUnknownStaysEmpty()
    {
        Assert.True(WeaponPropertyCatalog.KnownRawNames.Count >= 30);
        foreach (var rawName in WeaponPropertyCatalog.KnownRawNames)
        {
            var description = WeaponPropertyCatalog.DescriptionFor(rawName);
            Assert.False(string.IsNullOrWhiteSpace(description), $"Missing catalog description for {rawName}");
            Assert.Equal(description, StudioDescriptions.PropertyDescription(rawName));
        }

        Assert.Equal(string.Empty, WeaponPropertyCatalog.DescriptionFor("UnknownRawName"));
    }

    [Fact]
    public void WorkbenchHeaderFields_AndWeaponProperties_CarryDescriptions()
    {
        var root = TestPaths.NewOutput("descriptions");
        var fixture = ItemFixtureSet.Generate(Path.Combine(root, "source"), splitExports: true);
        var tablePath = Path.Combine(fixture.WeaponsDirectory, "AthenaRangedWeapons.uasset");
        Assert.True(File.Exists(tablePath));
        var workbench = UAssetWorkbench.Open(tablePath);
        var header = workbench.ReadHeaderFields();
        Assert.NotEmpty(header);
        Assert.All(header, field => Assert.False(string.IsNullOrWhiteSpace(field.Description), $"Header field without description: {field.Group}/{field.Label}"));

        var scan = new WeaponAssetReader().Scan(fixture.ScanContent);
        var weapon = scan.Items.Single(item => string.Equals(Path.GetFullPath(item.FilePath), Path.GetFullPath(fixture.RiflePath), StringComparison.OrdinalIgnoreCase));
        var described = weapon.Properties.Where(property => !string.IsNullOrWhiteSpace(property.Description)).ToList();
        Assert.NotEmpty(described);
        Assert.Contains(described, property => property.RawName == "DmgPB" && property.Description.Contains("damage", StringComparison.OrdinalIgnoreCase));
    }
}
