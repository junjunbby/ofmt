namespace OnyxStudio.AppLogic;

/// <summary>Collections/steps of the UAsset workbench that a refresh can reload.</summary>
[Flags]
public enum UAssetRefreshPart
{
    None = 0,
    Header = 1 << 0,
    Names = 1 << 1,
    Imports = 1 << 2,
    Exports = 1 << 3,
    SelectedExport = 1 << 4,
    TableHelp = 1 << 5,
    TableShape = 1 << 6,
    Tree = 1 << 7,
    Json = 1 << 8,
    Container = 1 << 9,
    AssetState = 1 << 10,
    UndoState = 1 << 11,
    Tabs = 1 << 12,
}

/// <summary>What one refresh call must do: which collections to reload and whether to keep selection.</summary>
public sealed record UAssetRefreshPlan(UAssetRefreshPart Parts, bool KeepSelection, string Summary)
{
    public bool Includes(UAssetRefreshPart part) => (Parts & part) == part;

    public IReadOnlyList<string> PartNames
    {
        get
        {
            var names = new List<string>();
            foreach (var part in AllParts)
            {
                if (Includes(part))
                {
                    names.Add(part.ToString());
                }
            }

            return names;
        }
    }

    internal static readonly UAssetRefreshPart[] AllParts =
    [
        UAssetRefreshPart.Header,
        UAssetRefreshPart.Names,
        UAssetRefreshPart.Imports,
        UAssetRefreshPart.Exports,
        UAssetRefreshPart.SelectedExport,
        UAssetRefreshPart.TableHelp,
        UAssetRefreshPart.TableShape,
        UAssetRefreshPart.Tree,
        UAssetRefreshPart.Json,
        UAssetRefreshPart.Container,
        UAssetRefreshPart.AssetState,
        UAssetRefreshPart.UndoState,
        UAssetRefreshPart.Tabs,
    ];
}

/// <summary>
/// Single place that decides which parts of the UAsset workbench view model must be refreshed for a
/// given action. The view model executes one refresh path from the returned plan instead of keeping
/// several ad-hoc refresh methods.
/// </summary>
public static class UAssetRefreshCoordinator
{
    public const UAssetRefreshPart Collections =
        UAssetRefreshPart.Header |
        UAssetRefreshPart.Names |
        UAssetRefreshPart.Imports |
        UAssetRefreshPart.Exports |
        UAssetRefreshPart.SelectedExport;

    public const UAssetRefreshPart FullState =
        Collections |
        UAssetRefreshPart.TableHelp |
        UAssetRefreshPart.TableShape |
        UAssetRefreshPart.Tree |
        UAssetRefreshPart.Json |
        UAssetRefreshPart.Container |
        UAssetRefreshPart.AssetState |
        UAssetRefreshPart.UndoState;

    public static UAssetRefreshPlan ForMutation() =>
        new(FullState, KeepSelection: false, "Reload header, names, imports, exports, tree, JSON, container, table help and undo state after an edit.");

    public static UAssetRefreshPlan ForUndoRedo() =>
        new(FullState, KeepSelection: false, "Reload every collection after undo or redo.");

    public static UAssetRefreshPlan ForPaste() =>
        new(FullState, KeepSelection: false, "Reload every collection after pasting a clipboard entry.");

    public static UAssetRefreshPlan ForOpen() =>
        new(FullState | UAssetRefreshPart.Tabs, KeepSelection: false, "Reload all state and tab visibility for a newly opened asset.");

    public static UAssetRefreshPlan ForViewRefresh() =>
        new(UAssetRefreshPart.Tree | UAssetRefreshPart.Json, KeepSelection: true, "Rebuild the tree and JSON from the in-memory asset.");

    public static UAssetRefreshPlan ForTreeOnly() =>
        new(UAssetRefreshPart.Tree, KeepSelection: true, "Rebuild only the property tree (filter, expand/collapse, hide read-only).");

    public static UAssetRefreshPlan ForSettingsChange() =>
        new(UAssetRefreshPart.Tree, KeepSelection: true, "Rebuild the tree after a display setting changed.");

    public static UAssetRefreshPlan ForSave() =>
        new(UAssetRefreshPart.AssetState, KeepSelection: true, "Refresh counts, dirty badge and source hash after saving a copy.");
}
