using Ofmt.WeaponFixtureGenerator;
using Ofmt.Weapons.Models;
using Ofmt.Weapons.Services;
using UAssetAPI;
using UAssetAPI.ExportTypes;
using UAssetAPI.PropertyTypes.Objects;
using UAssetAPI.UnrealTypes;

namespace Ofmt.Tests;

/// <summary>
/// Real 14.60 headers use DisplayName and AmmoData in the WID; exports from other builds or
/// tools can store Description / AmmoType or variant names. These tests check that the reader
/// resolves the known aliases and reports unknown variants clearly instead of dropping them.
/// </summary>
public sealed class WeaponPropertyNameTests
{
    private sealed class TempWorkspace : IDisposable
    {
        public TempWorkspace()
        {
            Root = TestPaths.NewOutput("weapon-property-names");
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

    private static NormalExport SingleExport(UAsset asset) => asset.Exports.OfType<NormalExport>().Single();

    private static string SaveVariant(
        ItemFixtureSet.GeneratedItemFixtureSet fixture,
        string targetName,
        Action<UAsset, NormalExport> mutate)
    {
        var directory = Path.GetDirectoryName(fixture.RiflePath)!;
        var target = Path.Combine(directory, targetName + ".uasset");
        var workbench = UAssetWorkbench.Open(fixture.RiflePath, EngineVersion.VER_UE4_26);
        var export = SingleExport(workbench.Asset);
        mutate(workbench.Asset, export);
        workbench.SaveBinary(target, splitExports: false, overwrite: true);
        return target;
    }

    [Fact]
    public void ReadSingle_ResolvesDescriptionAndAmmoTypeAliases()
    {
        using var workspace = new TempWorkspace();
        var fixture = ItemFixtureSet.Generate(Path.Combine(workspace.Root, "source"), splitExports: false, includeGameplayExtras: false);
        var aliasPath = SaveVariant(fixture, "WID_AliasProperties", (asset, export) =>
        {
            asset.AddNameReference(new FString("ItemDescription"));
            asset.AddNameReference(new FString("ShortDesc"));
            asset.AddNameReference(new FString("AmmoType"));

            var description = export.Data.Single(property => property.Name.ToString() == "Description");
            description.Name = new FName(asset, "ItemDescription");

            var shortDescription = new StrPropertyData(new FName(asset, "ShortDesc"))
            {
                Value = new FString("Short alias text"),
            };
            export.Data.Add(shortDescription);

            var ammo = export.Data.Single(property => property.Name.ToString() == "AmmoData");
            ammo.Name = new FName(asset, "AmmoType");
        });

        var record = WeaponAssetReader.ReadSingleForValidation(aliasPath);

        Assert.Equal("WID_AliasProperties", record.Id);
        Assert.Equal("Automatic assault rifle with steady recoil and medium range.", record.Description);
        Assert.Equal("Short alias text", record.ShortDescription);
        Assert.Equal("AthenaAmmoDataRifles", record.AmmoName);
        Assert.Contains(record.Properties, property => property.RawName == "ItemDescription" && property.AssetRole == WeaponRoles.Weapon);
        Assert.Contains(record.Properties, property => property.RawName == "AmmoType" && property.AssetRole == WeaponRoles.Weapon);
        Assert.DoesNotContain(record.Warnings, warning => warning.Contains("recognised property name", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void ReadSingle_ExactDescriptionWinsOverAliasAndUnknownVariantsWarn()
    {
        using var workspace = new TempWorkspace();
        var fixture = ItemFixtureSet.Generate(Path.Combine(workspace.Root, "source"), splitExports: false, includeGameplayExtras: false);
        var warningPath = SaveVariant(fixture, "WID_UnknownVariants", (asset, export) =>
        {
            asset.AddNameReference(new FString("DescriptionText"));
            asset.AddNameReference(new FString("WeaponAmmoType"));
            asset.AddNameReference(new FString("ItemDescription"));

            var description = export.Data.Single(property => property.Name.ToString() == "Description");
            description.Name = new FName(asset, "DescriptionText");
            export.Data.Add(new StrPropertyData(new FName(asset, "ItemDescription"))
            {
                Value = new FString("Secondary alias text"),
            });

            var ammo = export.Data.Single(property => property.Name.ToString() == "AmmoData");
            ammo.Name = new FName(asset, "WeaponAmmoType");
        });

        var record = WeaponAssetReader.ReadSingleForValidation(warningPath);

        // A recognised alias is still used, while the unknown look-alike property is reported
        // clearly so the editor never silently pretends the field is unsupported for no reason.
        Assert.Equal("Secondary alias text", record.Description);
        Assert.Null(record.AmmoName);
        Assert.Contains(record.Warnings, warning => warning.Contains("DescriptionText", StringComparison.Ordinal));
        Assert.Contains(record.Warnings, warning => warning.Contains("WeaponAmmoType", StringComparison.Ordinal));
    }

    [Fact]
    public void ReadSingle_TreatsExactDisplayNameAndAmmoDataCaseInsensitively()
    {
        using var workspace = new TempWorkspace();
        var fixture = ItemFixtureSet.Generate(Path.Combine(workspace.Root, "source"), splitExports: false, includeGameplayExtras: false);
        var variantPath = SaveVariant(fixture, "WID_CaseVariants", (asset, export) =>
        {
            asset.AddNameReference(new FString("DESCRIPTION"));
            asset.AddNameReference(new FString("ammodata"));
            export.Data.Single(property => property.Name.ToString() == "Description").Name = new FName(asset, "DESCRIPTION");
            export.Data.Single(property => property.Name.ToString() == "AmmoData").Name = new FName(asset, "ammodata");
        });

        var record = WeaponAssetReader.ReadSingleForValidation(variantPath);

        Assert.Equal("Automatic assault rifle with steady recoil and medium range.", record.Description);
        Assert.Equal("AthenaAmmoDataRifles", record.AmmoName);
        Assert.DoesNotContain(record.Warnings, warning => warning.Contains("recognised property name", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void WeaponStatEditor_LoadsAliasWeaponRowWithoutDependingOnDescriptionProperty()
    {
        using var workspace = new TempWorkspace();
        var fixture = ItemFixtureSet.Generate(Path.Combine(workspace.Root, "source"), splitExports: false, includeGameplayExtras: false);
        var aliasPath = SaveVariant(fixture, "WID_AliasStatEditor", (asset, export) =>
        {
            asset.AddNameReference(new FString("ItemDescription"));
            asset.AddNameReference(new FString("AmmoType"));
            export.Data.Single(property => property.Name.ToString() == "Description").Name = new FName(asset, "ItemDescription");
            export.Data.Single(property => property.Name.ToString() == "AmmoData").Name = new FName(asset, "AmmoType");
        });

        var document = new WeaponStatEditor().Load(aliasPath);

        Assert.Equal(WeaponFixtureSet.RifleRow, document.RowName);
        Assert.Contains(document.Values, value => value.Name == "DmgPB");
        Assert.Contains(document.Values, value => value.Name == "FiringRate");
        Assert.All(document.Values, value => Assert.False(string.IsNullOrWhiteSpace(value.Name)));
    }
}
