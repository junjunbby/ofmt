using Microsoft.UI.Xaml;
using OnyxStudio.App.Controls;
using OnyxStudio.Weapons.Models;

namespace OnyxStudio.App.ViewModels;

/// <summary>Flattened, visible row of the recursive UAsset property tree.</summary>
public sealed class UAssetTreeRow
{
    public UAssetTreeRow(UAssetTreeNode node, int exportIndex, int depth, bool hasChildren, bool isExpanded)
    {
        Node = node;
        ExportIndex = exportIndex;
        HasChildren = hasChildren;
        IsExpanded = isExpanded;
        Indent = new Thickness(Math.Min(depth, 10) * 16, 0, 0, 0);
    }

    public UAssetTreeNode Node { get; }

    public int ExportIndex { get; }

    public string Path => Node.Path;

    public string Name => Node.Name;

    public string DisplayName => Node.DisplayName;

    public string Type => Node.Type;

    public string Value => Node.Value;

    public string RawValue => Node.RawValue;

    public string Hint => Node.Hint;

    public string AddKind => Node.AddKind;

    public bool Editable => Node.Editable;

    public bool IsNumeric => Node.IsNumeric;

    public bool CanDelete => Node.CanDelete;

    public bool CanDuplicate => Node.CanDuplicate;

    public bool HasChildren { get; }

    public bool IsExpanded { get; }

    public Thickness Indent { get; }

    public string Glyph => !HasChildren ? "·" : IsExpanded ? "▾" : "▸";

    public bool CanAdd => !string.IsNullOrEmpty(Node.AddKind);

    public Visibility AddVisibility => CanAdd ? Visibility.Visible : Visibility.Collapsed;

    public string AddLabel => Node.AddKind switch
    {
        UAssetAddKinds.StructField => "ADD FIELD",
        UAssetAddKinds.ArrayElement => "ADD ITEM",
        UAssetAddKinds.SetElement => "ADD ITEM",
        UAssetAddKinds.MapEntry => "ADD ENTRY",
        UAssetAddKinds.TableRow => "ADD ROW",
        _ => string.Empty,
    };

    public NumberTextTone ValueTone => Node.Editable ? NumberTextTone.Editable : NumberTextTone.ReadOnly;
}
