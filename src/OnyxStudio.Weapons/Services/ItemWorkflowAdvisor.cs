namespace OnyxStudio.Weapons.Services;

public sealed record ItemWorkflowStep(string Title, string Text);

/// <summary>Enabled state and label of the primary build/deploy action.</summary>
public sealed record ItemBuildActionState(
    bool CanBuild,
    bool CanDeploy,
    bool IsPackageReady,
    bool CanPrimaryAction,
    string PrimaryActionLabel);

/// <summary>
/// Single owner of the build/deploy button state. A finished, undeployed package turns the primary
/// action into "DEPLOY NEW FILES" and disables rebuilding until an input changes and clears the result.
/// After deploy both actions stay disabled until an input changes.
/// </summary>
public static class ItemBuildActions
{
    public const string BuildAndDeployLabel = "BUILD + DEPLOY";
    public const string DeployNewFilesLabel = "DEPLOY NEW FILES";

    public static ItemBuildActionState Resolve(
        bool isBusy,
        bool isDeployed,
        bool hasResult,
        bool hasDeployFolder,
        bool hasBuildSource)
    {
        var isPackageReady = hasResult && !isDeployed;
        var canBuild = !isBusy && !isDeployed && !isPackageReady && hasBuildSource;
        var canDeploy = !isBusy && isPackageReady && hasDeployFolder;
        var canPrimaryAction = !isBusy && (canBuild || canDeploy);
        var label = isPackageReady ? DeployNewFilesLabel : BuildAndDeployLabel;
        return new ItemBuildActionState(canBuild, canDeploy, isPackageReady, canPrimaryAction, label);
    }
}

/// <summary>
/// Pure guidance for the Item Studio workflow. It turns the current selection, edit mode and
/// review state into one short next step so the UI can always answer "what now?".
/// </summary>
public static class ItemWorkflowAdvisor
{
    public const string NoSelectionTitle = "Select an item";
    public const string ReadOnlyTitle = "Read-only item";
    public const string DeployedTitle = "Deployed";
    public const string PackageReadyTitle = "Package ready";
    public const string ReviewTitle = "Review the diff";

    public static ItemWorkflowStep Advise(
        bool hasSelection,
        bool supported,
        bool isDeployed,
        bool hasPackage,
        bool hasDeployFolder,
        int modeIndex,
        bool hasEditedSource,
        bool hasPendingChange,
        bool hasReplacement,
        bool hasCustomAsset)
    {
        if (!hasSelection)
        {
            return new ItemWorkflowStep(
                NoSelectionTitle,
                "Scan a folder or choose an item from the inventory to begin.");
        }

        if (!supported)
        {
            return new ItemWorkflowStep(
                ReadOnlyTitle,
                "This item is read-only. Inspect, compare and export JSON; editing, replacing and building are disabled.");
        }

        if (isDeployed)
        {
            return new ItemWorkflowStep(
                DeployedTitle,
                "Start your test build and load the package in game. Existing files were not overwritten.");
        }

        if (hasPackage)
        {
            return new ItemWorkflowStep(
                PackageReadyTitle,
                hasDeployFolder
                    ? "Deploy the new files to your Paks folder, or change an input to build again."
                    : "Open Folders & deploy target, choose your Paks folder, then deploy.");
        }

        return modeIndex switch
        {
            0 => hasEditedSource
                ? ReviewStep()
                : new ItemWorkflowStep(
                    "Choose edited files",
                    "Open the item in UAssetGUI or export JSON, save a copy, then choose the edited file here."),
            1 => hasPendingChange
                ? ReviewStep()
                : new ItemWorkflowStep(
                    "Edit a property",
                    "Pick an EDIT property in the middle list, change the prefilled value and add the change."),
            2 => hasReplacement
                ? ReviewStep()
                : new ItemWorkflowStep(
                    "Choose a replacement",
                    "Pick another supported item from the same focus."),
            3 => hasCustomAsset
                ? ReviewStep()
                : new ItemWorkflowStep(
                    "Choose your asset",
                    "Pick your own supported .uasset. Onyx Studio validates it before any write."),
            _ => new ItemWorkflowStep(
                "Choose an approach",
                "Pick how you want to change or replace this item."),
        };
    }

    private static ItemWorkflowStep ReviewStep() => new(
        ReviewTitle,
        "Check old → new under Compare, then build the package.");
}
