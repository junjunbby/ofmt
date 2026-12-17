namespace OnyxStudio.AppLogic;

public enum MainTab
{
    ItemModding,
    RawCooking,
}

/// <summary>
/// Pure mapping between persisted workspaces (AppSettings.UiSettings.Workspace*) and the two
/// top-level tabs: Tab 1 "Item Modding" hosts Library, Item Studio and UAsset; Tab 2
/// "Raw Assets / Cooking" hosts the raw editor, cooking pipeline, retoc tools and raw library.
/// </summary>
public static class WorkspaceTabs
{
    public const string WorkspaceLibrary = "Library";
    public const string WorkspaceItemStudio = "ItemStudio";
    public const string WorkspaceUAsset = "UAsset";
    public const string WorkspaceModTools = "ModTools";
    public const string WorkspaceRawCooking = "RawCooking";

    public static MainTab TabForWorkspace(string? workspace) =>
        string.Equals((workspace ?? string.Empty).Trim(), WorkspaceRawCooking, StringComparison.OrdinalIgnoreCase)
            ? MainTab.RawCooking
            : MainTab.ItemModding;

    public static bool IsItemSubWorkspace(string? workspace) =>
        string.Equals(workspace, WorkspaceLibrary, StringComparison.OrdinalIgnoreCase) ||
        string.Equals(workspace, WorkspaceItemStudio, StringComparison.OrdinalIgnoreCase) ||
        string.Equals(workspace, WorkspaceUAsset, StringComparison.OrdinalIgnoreCase) ||
        string.Equals(workspace, WorkspaceModTools, StringComparison.OrdinalIgnoreCase);

    public static string LastItemWorkspace(string? current) =>
        IsItemSubWorkspace(current) ? current! : WorkspaceLibrary;

    public static string ModeLabelFor(string? workspace) => (workspace ?? string.Empty).Trim().ToLowerInvariant() switch
    {
        "itemstudio" => "ITEM MODDING · ITEM STUDIO",
        "uasset" => "ITEM MODDING · UASSET WORKBENCH",
        "modtools" => "ITEM MODDING · MOD TOOLS",
        "rawcooking" => "RAW ASSETS · COOKING",
        _ => "ITEM MODDING · LIBRARY",
    };
}
