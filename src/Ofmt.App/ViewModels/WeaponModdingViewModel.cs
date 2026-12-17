using Ofmt.Core;
using System.Collections.ObjectModel;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Media;
using Ofmt.App.Services;
using Ofmt.App.Theme;
using Ofmt.Core.Models;
using Ofmt.Infrastructure.Settings;
using Ofmt.Pipeline;
using Ofmt.Runtime.Cooking;
using Ofmt.Weapons.Models;
using Ofmt.Weapons.Services;

namespace Ofmt.App.ViewModels;

public sealed class WeaponModdingViewModel : ObservableObject
{
    private const string AllKinds = "All item kinds";
    private const string AllRarities = "All rarities";
    private const string AllAmmo = "All ammo types";
    private const string AllProperties = "All properties";
    private const string EditableProperties = "Editable only";
    private const string WeaponProperties = "Item asset";
    private const string StatProperties = "DataTable row";

    private readonly WeaponAssetReader _reader = new();
    private readonly WeaponModBuilder _builder = new();
    private readonly WeaponDeploymentService _deployment = new();
    private readonly StudioToolDetector _toolDetector = new();
    private readonly PrototypePipeline _pipeline = new();
    private readonly ViewportHost? _viewport;
    private readonly AppSettings _settings;
    private CancellationTokenSource? _scanCts;
    private string? _tempJsonDirectory;
    private int _viewportRequestId;
    private string _kindFilter = AllKinds;
    private string _focusFilter = ItemFocusLabels.LabelFor(ItemFocus.Gameplay);
    private bool _onlySupported;
    private bool _scanInProgress;
    private double _scanProgressValue;
    private string _scanProgressText = string.Empty;
    private string _toolsSummary = "Tools: not checked yet.";
    private string _inventorySummary = "0 items";
    private bool _toolsBusy;

    private WeaponFolderScanResult? _scan;
    private List<WeaponRecord> _allWeapons = [];
    private List<WeaponProperty> _allProperties = [];
    private string? _pendingWeaponId;
    private WeaponItemRow? _selectedWeapon;
    private WeaponPropertyRow? _selectedProperty;
    private string _searchText = string.Empty;
    private string _rarityFilter = AllRarities;
    private string _ammoFilter = AllAmmo;
    private bool _onlyWithStats;
    private string _propertySearchText = string.Empty;
    private string _propertyRoleFilter = AllProperties;
    private int _modeIndex;
    private WeaponItemRow? _selectedReplacement;
    private string _editedWeaponPath = string.Empty;
    private string _editedWeaponStatus = "No UAssetGUI-edited WID chosen (optional).";
    private WeaponRecord? _editedWeaponPreview;
    private string _editedTablePath = string.Empty;
    private string _editedTableStatus = "No UAssetGUI-edited DataTable chosen (optional).";
    private IReadOnlyList<WeaponProperty>? _editedTableProperties;
    private string _customAssetPath = string.Empty;
    private string _customAssetStatus = "No custom .uasset chosen.";
    private WeaponRecord? _customPreviewRecord;
    private int _containerIndex;
    private string _modName = string.Empty;
    private static string DefaultWorkspaceRoot => Path.Combine(OfmtIdentity.LocalDataRoot, "weapon_mods");

    private string _workspaceRoot = DefaultWorkspaceRoot;
    private string _buildFolderPath = string.Empty;
    private string _paksFolderPath = string.Empty;
    private string _editPropertyName = string.Empty;
    private string _editPropertyLabel = "No property selected";
    private string _editPropertyHint = "Select an editable property in the list.";
    private string _editValue = string.Empty;
    private int _statsModeIndex;
    private string _fmodelImportStatus = "No FModel JSON imported yet. Importing a FModel .json loads the item properties and the linked stat row values into OFMT.";
    private string _fmodelImportDetails = string.Empty;
    private string _fmodelImportWarnings = string.Empty;
    private bool _canAddChange;
    private bool _isBusy;
    private bool _isDeployed;
    private WeaponModResult? _lastResult;
    private string _sourceSummary = "No source loaded. Scan an exported weapon folder, a single WID_*.uasset, or a folder with unencrypted classic .pak files.";
    private string _containerSummary = "Container: —";
    private string _evidenceSummary = "Engine/build version: not checked.";
    private string _sourceNotes = string.Empty;
    private string _weaponsSummary = "0 weapons";
    private string _propertiesSummary = "0 properties";
    private string _diffSummary = "No changes yet.";
    private string _selectedTitle = "No weapon selected";
    private string _selectedSubtitle = "Scan a folder with WID_* weapon assets and the matching AthenaRangedWeapons DataTable.";
    private string _selectedStatsLine = string.Empty;
    private string _selectedLinkedLine = string.Empty;
    private string _selectedWarningsText = string.Empty;
    private string _statusText = "Ready. Only local files are used; originals are never overwritten.";
    private bool _statusIsError;
    private bool _statusIsSuccess;
    private string _resultHeader = string.Empty;
    private string _resultPaths = string.Empty;
    private string _resultVerification = string.Empty;
    private string _resultWarnings = string.Empty;
    private string _deploymentText = string.Empty;
    private Visibility _inventoryListVisibility = Visibility.Visible;
    private Visibility _inventoryEmptyVisibility = Visibility.Collapsed;
    private string _inventoryEmptyTitle = "No item source loaded";
    private string _inventoryEmptyText = "Scan an exported folder or a single .uasset file to load weapons and gameplay items.";
    private Visibility _propertiesListVisibility = Visibility.Collapsed;
    private Visibility _propertiesEmptyVisibility = Visibility.Visible;
    private string _propertiesEmptyText = "Select an item to read its properties.";
    private Visibility _diffEntriesVisibility = Visibility.Collapsed;
    private Visibility _noDiffVisibility = Visibility.Visible;
    private string _nextStepTitle = "Select an item";
    private string _nextStepText = "Scan a folder or choose an item from the inventory to begin.";
    private bool _cookInProgress;
    private double _cookProgressValue;
    private string _cookProgressText = string.Empty;
    private string _cookLogPath = string.Empty;
    private string _cookSummary = string.Empty;

    /// <summary>
    /// Optional .usmap mapping file for unversioned / Zen-IoStore assets. Shared with the global
    /// path settings and saved immediately so scan or single-file reads can use it right away.
    /// </summary>
    public string MappingsPath
    {
        get => _settings.MappingsPath ?? string.Empty;
        set
        {
            var normalized = (value ?? string.Empty).Trim().Trim('"');
            if (string.Equals(_settings.MappingsPath ?? string.Empty, normalized, StringComparison.OrdinalIgnoreCase))
            {
                return;
            }

            _settings.MappingsPath = normalized.Length == 0 ? null : normalized;
            _settings.Save();
            _reader.MappingsPath = MappingsPathOrNull();
            Raise(nameof(MappingsPath));
            Log(string.IsNullOrEmpty(normalized)
                ? "Mappings cleared: unversioned / Zen-IoStore properties need a matching .usmap file again."
                : $"Mappings selected: {Path.GetFileName(normalized)}. Scan or rescan the asset to read its typed properties.");
        }
    }

    private string? MappingsPathOrNull() => string.IsNullOrWhiteSpace(_settings.MappingsPath) ? null : _settings.MappingsPath!.Trim().Trim('"');

    public WeaponModdingViewModel(ViewportHost? viewport = null, AppSettings? settings = null)
    {
        _viewport = viewport;
        _settings = settings ?? new AppSettings();
        _reader.MappingsPath = MappingsPathOrNull();
        if (!string.IsNullOrWhiteSpace(_settings.WorkspaceRoot))
        {
            _workspaceRoot = _settings.WorkspaceRoot!;
        }

        if (!string.IsNullOrWhiteSpace(_settings.GameBuildPath))
        {
            _buildFolderPath = _settings.GameBuildPath!;
        }

        if (!string.IsNullOrWhiteSpace(_settings.PaksFolder))
        {
            _paksFolderPath = _settings.PaksFolder!;
        }

        ReloadCookedRawAssets();
        Log("Item Studio ready. OFMT works only on local files you provide and never overwrites originals.");
        Log("Focus: weapons and gameplay items (weapons, ammo, consumables, traps, utility, generic ItemDefinitions) use the full workflow. Cosmetics stay readable in the model; unsupported items stay read-only.");
    }

    public ObservableCollection<WeaponItemRow> Weapons { get; } = [];

    public ObservableCollection<StudioToolRow> Tools { get; } = [];

    public ObservableCollection<string> KindOptions { get; } =
        new([AllKinds, .. ItemKindLabels.FilterKinds.Select(kind => kind.Label())]);

    public ObservableCollection<string> FocusOptions { get; } =
        new(ItemFocusLabels.FilterOptions);

    public ObservableCollection<WeaponItemRow> ReplacementCandidates { get; } = [];

    public ObservableCollection<WeaponPropertyRow> Properties { get; } = [];

    public ObservableCollection<WeaponChange> PendingChanges { get; } = [];

    public ObservableCollection<WeaponChange> DiffEntries { get; } = [];

    /// <summary>Cooked raw assets from the Raw Assets / Cooking library (staging root in Settings).</summary>
    public ObservableCollection<RawCookedAsset> CookedRawAssets { get; } = [];

    /// <summary>Cooked raw assets merged into the next item mod build.</summary>
    public ObservableCollection<RawCookedAsset> InsertedRawAssets { get; } = [];

    public ObservableCollection<string> RarityOptions { get; } = [AllRarities];

    public ObservableCollection<string> AmmoOptions { get; } = [AllAmmo];

    public ObservableCollection<string> PropertyRoleOptions { get; } = [AllProperties, EditableProperties, WeaponProperties, StatProperties];

    public ObservableCollection<string> Logs { get; } = [];

    public string FocusFilter
    {
        get => _focusFilter;
        set
        {
            var normalized = value is not null && FocusOptions.Contains(value)
                ? value
                : ItemFocusLabels.AllOption;
            if (Set(ref _focusFilter, normalized))
            {
                ApplyWeaponFilter();
            }
        }
    }

    public string KindFilter
    {
        get => _kindFilter;
        set
        {
            var normalized = string.IsNullOrWhiteSpace(value) ? AllKinds : value;
            if (Set(ref _kindFilter, normalized))
            {
                AlignFocusToKind(KindForFilter(normalized));
                ApplyWeaponFilter();
            }
        }
    }

    public bool OnlySupported
    {
        get => _onlySupported;
        set
        {
            if (Set(ref _onlySupported, value))
            {
                ApplyWeaponFilter();
            }
        }
    }

    public bool ScanInProgress
    {
        get => _scanInProgress;
        private set
        {
            if (Set(ref _scanInProgress, value))
            {
                Raise(nameof(ScanProgressVisibility));
            }
        }
    }

    public double ScanProgressValue
    {
        get => _scanProgressValue;
        private set => Set(ref _scanProgressValue, value);
    }

    public string ScanProgressText
    {
        get => _scanProgressText;
        private set => Set(ref _scanProgressText, value);
    }

    public Visibility ScanProgressVisibility => ScanInProgress ? Visibility.Visible : Visibility.Collapsed;

    public string InventorySummary
    {
        get => _inventorySummary;
        private set => Set(ref _inventorySummary, value);
    }

    public string ToolsSummary
    {
        get => _toolsSummary;
        private set => Set(ref _toolsSummary, value);
    }

    public WeaponRecord? SelectedRecord => _selectedWeapon?.Record;

    public string? SelectedModelPath => _selectedWeapon?.Record.ModelPath;

    public string SearchText
    {
        get => _searchText;
        set
        {
            if (Set(ref _searchText, value ?? string.Empty))
            {
                ApplyWeaponFilter();
            }
        }
    }

    public string RarityFilter
    {
        get => _rarityFilter;
        set
        {
            var normalized = string.IsNullOrWhiteSpace(value) ? AllRarities : value;
            if (Set(ref _rarityFilter, normalized))
            {
                ApplyWeaponFilter();
            }
        }
    }

    public string AmmoFilter
    {
        get => _ammoFilter;
        set
        {
            var normalized = string.IsNullOrWhiteSpace(value) ? AllAmmo : value;
            if (Set(ref _ammoFilter, normalized))
            {
                ApplyWeaponFilter();
            }
        }
    }

    public bool OnlyWithStats
    {
        get => _onlyWithStats;
        set
        {
            if (Set(ref _onlyWithStats, value))
            {
                ApplyWeaponFilter();
            }
        }
    }

    public string PropertySearchText
    {
        get => _propertySearchText;
        set
        {
            if (Set(ref _propertySearchText, value ?? string.Empty))
            {
                RefreshProperties();
            }
        }
    }

    public string PropertyRoleFilter
    {
        get => _propertyRoleFilter;
        set
        {
            var normalized = string.IsNullOrWhiteSpace(value) ? AllProperties : value;
            if (Set(ref _propertyRoleFilter, normalized))
            {
                RefreshProperties();
            }
        }
    }

    public WeaponItemRow? SelectedWeapon
    {
        get => _selectedWeapon;
        set
        {
            if (ReferenceEquals(_selectedWeapon, value))
            {
                return;
            }

            _selectedWeapon = value;
            Raise();
            OnSelectedWeaponChanged();
        }
    }

    public WeaponPropertyRow? SelectedProperty
    {
        get => _selectedProperty;
        set
        {
            if (ReferenceEquals(_selectedProperty, value))
            {
                return;
            }

            _selectedProperty = value;
            Raise();
            OnSelectedPropertyChanged();
        }
    }

    public int ModeIndex
    {
        get => _modeIndex;
        set
        {
            if (value is < 0 or > 3)
            {
                return;
            }

            if (Set(ref _modeIndex, value))
            {
                InvalidateBuildResult();
                Raise(nameof(UAssetGuiModeVisibility));
                Raise(nameof(EditModeVisibility));
                Raise(nameof(ExistingModeVisibility));
                Raise(nameof(CustomModeVisibility));
                RefreshModePreview();
            }
        }
    }

    /// <summary>0 = edit stats/properties manually, 1 = import FModel JSON for stats.</summary>
    public int StatsModeIndex
    {
        get => _statsModeIndex;
        set
        {
            if (value is < 0 or > 1)
            {
                return;
            }

            if (Set(ref _statsModeIndex, value))
            {
                Raise(nameof(ManualApproachVisibility));
                Raise(nameof(JsonStatsModeVisibility));
                if (value == 1 && ModeIndex != 1)
                {
                    ModeIndex = 1;
                }
            }
        }
    }

    public Visibility ManualApproachVisibility => StatsModeIndex == 0 ? Visibility.Visible : Visibility.Collapsed;

    public Visibility JsonStatsModeVisibility => StatsModeIndex == 1 ? Visibility.Visible : Visibility.Collapsed;

    public string FModelImportStatus
    {
        get => _fmodelImportStatus;
        private set => Set(ref _fmodelImportStatus, value);
    }

    public string FModelImportDetails
    {
        get => _fmodelImportDetails;
        private set
        {
            if (Set(ref _fmodelImportDetails, value))
            {
                Raise(nameof(FModelImportDetailsVisibility));
            }
        }
    }

    public Visibility FModelImportDetailsVisibility => string.IsNullOrWhiteSpace(FModelImportDetails) ? Visibility.Collapsed : Visibility.Visible;

    public string FModelImportWarnings
    {
        get => _fmodelImportWarnings;
        private set
        {
            if (Set(ref _fmodelImportWarnings, value))
            {
                Raise(nameof(FModelImportWarningsVisibility));
            }
        }
    }

    public Visibility FModelImportWarningsVisibility => string.IsNullOrWhiteSpace(FModelImportWarnings) ? Visibility.Collapsed : Visibility.Visible;

    public Visibility UAssetGuiModeVisibility => ModeIndex == 0 ? Visibility.Visible : Visibility.Collapsed;

    public Visibility EditModeVisibility => ModeIndex == 1 ? Visibility.Visible : Visibility.Collapsed;

    public Visibility ExistingModeVisibility => ModeIndex == 2 ? Visibility.Visible : Visibility.Collapsed;

    public Visibility CustomModeVisibility => ModeIndex == 3 ? Visibility.Visible : Visibility.Collapsed;

    public WeaponItemRow? SelectedReplacement
    {
        get => _selectedReplacement;
        set
        {
            if (Set(ref _selectedReplacement, value))
            {
                InvalidateBuildResult();
                RefreshModePreview();
            }
        }
    }

    public string CustomAssetPath
    {
        get => _customAssetPath;
        private set => Set(ref _customAssetPath, value);
    }

    public string CustomAssetStatus
    {
        get => _customAssetStatus;
        private set => Set(ref _customAssetStatus, value);
    }

    public string EditedWeaponPath
    {
        get => _editedWeaponPath;
        private set => Set(ref _editedWeaponPath, value);
    }

    public string EditedWeaponStatus
    {
        get => _editedWeaponStatus;
        private set => Set(ref _editedWeaponStatus, value);
    }

    public string EditedTablePath
    {
        get => _editedTablePath;
        private set => Set(ref _editedTablePath, value);
    }

    public string EditedTableStatus
    {
        get => _editedTableStatus;
        private set => Set(ref _editedTableStatus, value);
    }

    public int ContainerIndex
    {
        get => _containerIndex;
        set
        {
            if (value is < 0 or > 1)
            {
                return;
            }

            if (Set(ref _containerIndex, value))
            {
                InvalidateBuildResult();
                Raise(nameof(ContainerSummaryLine));
            }
        }
    }

    public string ContainerSummaryLine => ContainerIndex == 1
        ? "IoStore (.utoc/.ucas) via retoc to-zen --version UE4_26; retoc must be installed. Unverified on a real 14.60 build."
        : "Classic *_P.pak (V8B, Zlib, mount ../../../), checked with built-in PakReader and repak when installed.";

    public string ModName
    {
        get => _modName;
        set
        {
            if (Set(ref _modName, value ?? string.Empty))
            {
                InvalidateBuildResult();
            }
        }
    }

    public string WorkspaceRoot
    {
        get => _workspaceRoot;
        set
        {
            if (Set(ref _workspaceRoot, value ?? string.Empty))
            {
                InvalidateBuildResult();
            }
        }
    }

    public string BuildFolderPath
    {
        get => _buildFolderPath;
        set
        {
            if (Set(ref _buildFolderPath, value ?? string.Empty))
            {
                InvalidateBuildResult();
            }
        }
    }

    public string PaksFolderPath
    {
        get => _paksFolderPath;
        set
        {
            if (Set(ref _paksFolderPath, value ?? string.Empty))
            {
                // The Paks folder is only the deploy target; a finished package stays valid.
                RaiseBuildState();
                RefreshNextStep();
            }
        }
    }

    public string EditPropertyName
    {
        get => _editPropertyName;
        private set => Set(ref _editPropertyName, value);
    }

    public string EditPropertyLabel
    {
        get => _editPropertyLabel;
        private set => Set(ref _editPropertyLabel, value);
    }

    public string EditPropertyHint
    {
        get => _editPropertyHint;
        private set => Set(ref _editPropertyHint, value);
    }

    public string EditValue
    {
        get => _editValue;
        set => Set(ref _editValue, value ?? string.Empty);
    }

    public bool CanAddChange
    {
        get => _canAddChange;
        private set => Set(ref _canAddChange, value);
    }

    /// <summary>True when the selected editable property is a number; the UI then uses the outlined number field.</summary>
    public bool EditValueIsNumeric => _selectedProperty is not null &&
                                      _selectedProperty.Property.Editable &&
                                      _selectedProperty.Property.Kind is WeaponPropertyKind.Float or WeaponPropertyKind.Integer;

    public Visibility EditValueNumberVisibility => EditValueIsNumeric ? Visibility.Visible : Visibility.Collapsed;

    public Visibility EditValueTextVisibility => EditValueIsNumeric ? Visibility.Collapsed : Visibility.Visible;

    public bool IsBusy
    {
        get => _isBusy;
        private set
        {
            if (Set(ref _isBusy, value))
            {
                RaiseBuildState();
                Raise(nameof(BusyVisibility));
                Raise(nameof(CanCook));
            }
        }
    }

    public Visibility BusyVisibility => IsBusy ? Visibility.Visible : Visibility.Collapsed;

    public bool CanCook => !IsBusy;

    public bool CookInProgress
    {
        get => _cookInProgress;
        private set
        {
            if (Set(ref _cookInProgress, value))
            {
                Raise(nameof(CookProgressVisibility));
                Raise(nameof(CanCook));
            }
        }
    }

    public double CookProgressValue
    {
        get => _cookProgressValue;
        private set => Set(ref _cookProgressValue, value);
    }

    public string CookProgressText
    {
        get => _cookProgressText;
        private set => Set(ref _cookProgressText, value);
    }

    public Visibility CookProgressVisibility => CookInProgress ? Visibility.Visible : Visibility.Collapsed;

    public string CookLogPath
    {
        get => _cookLogPath;
        private set
        {
            if (Set(ref _cookLogPath, value))
            {
                Raise(nameof(CookLogVisibility));
            }
        }
    }

    public Visibility CookLogVisibility => string.IsNullOrWhiteSpace(CookLogPath) ? Visibility.Collapsed : Visibility.Visible;

    public string CookSummary
    {
        get => _cookSummary;
        private set
        {
            if (Set(ref _cookSummary, value))
            {
                Raise(nameof(CookSummaryVisibility));
            }
        }
    }

    public Visibility CookSummaryVisibility => string.IsNullOrWhiteSpace(CookSummary) ? Visibility.Collapsed : Visibility.Visible;

    public string SelectedItemDescription => SelectedRecord is null ? string.Empty : StudioDescriptions.ItemDescription(SelectedRecord.Id);

    public Visibility SelectedItemDescriptionVisibility => string.IsNullOrWhiteSpace(SelectedItemDescription) ? Visibility.Collapsed : Visibility.Visible;

    private bool HasBuildSource => _selectedWeapon is not null && _selectedWeapon.Record.Supported && ModeIndex switch
    {
        0 => _editedWeaponPreview is not null || _editedTableProperties is not null,
        1 => PendingChanges.Count > 0,
        2 => SelectedReplacement is not null && !string.Equals(SelectedReplacement.Id, _selectedWeapon.Id, StringComparison.OrdinalIgnoreCase),
        3 => _customPreviewRecord is not null,
        _ => false,
    };

    private ItemBuildActionState BuildState => ItemBuildActions.Resolve(
        IsBusy,
        _isDeployed,
        _lastResult is not null,
        !string.IsNullOrWhiteSpace(_paksFolderPath),
        HasBuildSource);

    public bool CanBuild => BuildState.CanBuild;

    public bool CanDeploy => BuildState.CanDeploy;

    public bool IsPackageReady => BuildState.IsPackageReady;

    public bool CanPrimaryAction => BuildState.CanPrimaryAction;

    public string PrimaryActionLabel => BuildState.PrimaryActionLabel;

    public Visibility HasResultVisibility => _lastResult is not null ? Visibility.Visible : Visibility.Collapsed;

    public Visibility NoSelectionVisibility => _selectedWeapon is null ? Visibility.Visible : Visibility.Collapsed;

    public Visibility InventoryListVisibility
    {
        get => _inventoryListVisibility;
        private set => Set(ref _inventoryListVisibility, value);
    }

    public Visibility InventoryEmptyVisibility
    {
        get => _inventoryEmptyVisibility;
        private set => Set(ref _inventoryEmptyVisibility, value);
    }

    public string InventoryEmptyTitle
    {
        get => _inventoryEmptyTitle;
        private set => Set(ref _inventoryEmptyTitle, value);
    }

    public string InventoryEmptyText
    {
        get => _inventoryEmptyText;
        private set => Set(ref _inventoryEmptyText, value);
    }

    public Visibility PropertiesListVisibility
    {
        get => _propertiesListVisibility;
        private set => Set(ref _propertiesListVisibility, value);
    }

    public Visibility PropertiesEmptyVisibility
    {
        get => _propertiesEmptyVisibility;
        private set => Set(ref _propertiesEmptyVisibility, value);
    }

    public string PropertiesEmptyText
    {
        get => _propertiesEmptyText;
        private set => Set(ref _propertiesEmptyText, value);
    }

    public Visibility DiffEntriesVisibility
    {
        get => _diffEntriesVisibility;
        private set => Set(ref _diffEntriesVisibility, value);
    }

    public Visibility NoDiffVisibility
    {
        get => _noDiffVisibility;
        private set => Set(ref _noDiffVisibility, value);
    }

    public string NextStepTitle
    {
        get => _nextStepTitle;
        private set => Set(ref _nextStepTitle, value);
    }

    public string NextStepText
    {
        get => _nextStepText;
        private set => Set(ref _nextStepText, value);
    }

    public string SourceSummary
    {
        get => _sourceSummary;
        private set => Set(ref _sourceSummary, value);
    }

    public string ContainerSummary
    {
        get => _containerSummary;
        private set => Set(ref _containerSummary, value);
    }

    public string EvidenceSummary
    {
        get => _evidenceSummary;
        private set => Set(ref _evidenceSummary, value);
    }

    public string SourceNotes
    {
        get => _sourceNotes;
        private set
        {
            if (Set(ref _sourceNotes, value))
            {
                Raise(nameof(SourceNotesVisibility));
            }
        }
    }

    public Visibility SourceNotesVisibility => string.IsNullOrWhiteSpace(SourceNotes) ? Visibility.Collapsed : Visibility.Visible;

    public string WeaponsSummary
    {
        get => _weaponsSummary;
        private set => Set(ref _weaponsSummary, value);
    }

    public string PropertiesSummary
    {
        get => _propertiesSummary;
        private set => Set(ref _propertiesSummary, value);
    }

    public string DiffSummary
    {
        get => _diffSummary;
        private set => Set(ref _diffSummary, value);
    }

    public string SelectedTitle
    {
        get => _selectedTitle;
        private set => Set(ref _selectedTitle, value);
    }

    public string SelectedSubtitle
    {
        get => _selectedSubtitle;
        private set => Set(ref _selectedSubtitle, value);
    }

    public string SelectedStatsLine
    {
        get => _selectedStatsLine;
        private set => Set(ref _selectedStatsLine, value);
    }

    public string SelectedLinkedLine
    {
        get => _selectedLinkedLine;
        private set => Set(ref _selectedLinkedLine, value);
    }

    public string SelectedHelpText
    {
        get
        {
            if (_selectedWeapon is null)
            {
                return string.Empty;
            }

            var record = _selectedWeapon.Record;
            if (record.HasLinkedStats)
            {
                var damageNote = record.IsWeapon ? " " + StudioDescriptions.PropertyDescription("DmgPB") : string.Empty;
                return "Shown stats come from the linked DataTable row; the item only stores the row reference." +
                       damageNote +
                       " Edit the values in the linked DataTable, not on the item shell.";
            }

            return record.IsWeapon
                ? "No linked DataTable row is loaded, so damage, fire rate and magazine values cannot be read or edited here. " +
                  StudioDescriptions.ConceptDescription("datatable")
                : "This item has no linked DataTable row; only properties stored directly in the asset are shown. " +
                  StudioDescriptions.ConceptDescription("itemlink");
        }
    }

    public Visibility SelectedHelpVisibility => _selectedWeapon is null ? Visibility.Collapsed : Visibility.Visible;

    public string SelectedWarningsText
    {
        get => _selectedWarningsText;
        private set
        {
            if (Set(ref _selectedWarningsText, value))
            {
                Raise(nameof(SelectedWarningsVisibility));
            }
        }
    }

    public Visibility SelectedWarningsVisibility => string.IsNullOrWhiteSpace(SelectedWarningsText) ? Visibility.Collapsed : Visibility.Visible;

    public string StatusText
    {
        get => _statusText;
        private set => Set(ref _statusText, value);
    }

    public Brush StatusBrush => _statusIsError
        ? StudioPalette.DangerBrush()
        : _statusIsSuccess ? StudioPalette.SuccessBrush() : StudioPalette.PrimaryBrush();

    public string ResultHeader
    {
        get => _resultHeader;
        private set => Set(ref _resultHeader, value);
    }

    public string ResultPaths
    {
        get => _resultPaths;
        private set => Set(ref _resultPaths, value);
    }

    public string ResultVerification
    {
        get => _resultVerification;
        private set => Set(ref _resultVerification, value);
    }

    public string ResultWarnings
    {
        get => _resultWarnings;
        private set => Set(ref _resultWarnings, value);
    }

    public string DeploymentText
    {
        get => _deploymentText;
        private set
        {
            if (Set(ref _deploymentText, value))
            {
                Raise(nameof(DeploymentVisibility));
            }
        }
    }

    public Visibility DeploymentVisibility => string.IsNullOrWhiteSpace(DeploymentText) ? Visibility.Collapsed : Visibility.Visible;

    public void Log(string message)
    {
        Logs.Add($"{DateTime.Now:HH:mm:ss}  {message}");
        while (Logs.Count > 100)
        {
            Logs.RemoveAt(0);
        }
    }

    public async Task ScanAsync(string path)
    {
        if (string.IsNullOrWhiteSpace(path) || IsBusy)
        {
            return;
        }

        _scanCts?.Dispose();
        _scanCts = new CancellationTokenSource();
        var token = _scanCts.Token;
        IsBusy = true;
        ScanInProgress = true;
        ScanProgressValue = 0;
        ScanProgressText = "Preparing scan …";
        SetStatus($"Scanning {path} …");
        try
        {
            var progress = new Progress<ItemScanProgress>(value =>
            {
                if (token.IsCancellationRequested)
                {
                    return;
                }

                ScanProgressValue = value.Fraction * 100;
                ScanProgressText = value.Total == 0
                    ? "Preparing render index …"
                    : $"{value.Completed}/{value.Total}  ·  {value.CurrentFile}";
            });
            var options = new ItemScanOptions
            {
                MaxDegreeOfParallelism = Math.Max(2, Environment.ProcessorCount),
                ResolveNearbyDataTables = true,
            };
            var result = await Task.Run(() => _reader.Scan(path, options, progress, token), token);
            _scan = result;
            InvalidateBuildResult();
            foreach (var scanned in result.Items)
            {
                StudioDescriptions.RegisterItemDescription(scanned.Id, scanned.Description ?? scanned.ShortDescription);
            }

            _allWeapons = result.Items.ToList();
            _customPreviewRecord = null;
            _customAssetStatus = "No custom .uasset chosen.";
            ResetEditedSources();
            _selectedWeapon = null;
            Raise(nameof(SelectedWeapon));
            _pendingWeaponId = null;
            PendingChanges.Clear();

            SourceSummary = result.SourcePath;
            ContainerSummary = $"Container: {result.Container.Summary}";
            EvidenceSummary = $"Engine/build version: {result.Container.EvidenceText}";
            if (string.IsNullOrWhiteSpace(PaksFolderPath))
            {
                var autoPaks = WeaponContainerInspector.ResolvePaksFolder(result.SourcePath);
                if (!string.IsNullOrWhiteSpace(autoPaks))
                {
                    PaksFolderPath = autoPaks!;
                    Log($"Paks folder auto-detected: {autoPaks}");
                }
            }
            var notes = new List<string>();
            notes.AddRange(result.Container.Notes);
            notes.AddRange(result.Warnings);
            notes.AddRange(result.Issues.Select(issue => $"ERROR {Path.GetFileName(issue.Path)}: {issue.Message}"));
            SourceNotes = string.Join(Environment.NewLine, notes);

            Log($"Scan: {result.Summary}. {result.Container.Summary}. {(result.FromCache ? "Index cache used. " : string.Empty)}{result.DurationMs} ms.");
            foreach (var note in result.Container.Notes)
            {
                Log($"NOTE: {note}");
            }

            foreach (var warning in result.Warnings)
            {
                Log($"WARN: {warning}");
            }

            foreach (var issue in result.Issues)
            {
                Log($"ERROR: {Path.GetFileName(issue.Path)}: {issue.Message}");
            }

            RefreshFilterOptions();
            ApplyWeaponFilter();

            if (result.Items.Count == 0)
            {
                SetStatus(
                    result.Issues.Count > 0
                        ? "No readable item assets found. See the messages above."
                        : "No item assets found. Export item .uasset files (WID_*, CID_*, EID_*, pickaxes, gliders, back bling, ItemDefinitions and their DataTables) or provide unencrypted classic .pak files.",
                    error: result.Issues.Count > 0);
            }
            else
            {
                SetStatus(
                    $"Loaded {result.Items.Count} item(s): {result.Items.Count(item => item.IsGameplayItem)} weapons & gameplay, " +
                    $"{result.Items.Count(item => item.IsCosmeticItem)} cosmetics (readable), " +
                    $"{result.Items.Count(item => item.Supported)} supported, " +
                    $"{result.Items.Count(item => !string.IsNullOrWhiteSpace(item.ModelPath))} with 3D model, " +
                    $"{result.Items.Count(item => !string.IsNullOrWhiteSpace(item.IconPath))} with icon, " +
                    $"{result.Items.Count(item => item.HasLinkedStats)} with linked DataTable row.");
            }
        }
        catch (OperationCanceledException)
        {
            SetStatus("Scan canceled. Previous results were kept.");
            Log("Scan canceled by user. Previous results were kept.");
        }
        catch (Exception exception)
        {
            _scan = null;
            _allWeapons = [];
            Weapons.Clear();
            ReplacementCandidates.Clear();
            _selectedWeapon = null;
            Raise(nameof(SelectedWeapon));
            Raise(nameof(NoSelectionVisibility));
            _pendingWeaponId = null;
            InvalidateBuildResult();
            PendingChanges.Clear();
            ResetEditedSources();
            RefreshPropertiesForSelection();
            RefreshReplacementCandidates();
            RefreshWeaponDerived();
            RefreshEmptyStates();
            SourceSummary = path;
            ContainerSummary = "Container: scan failed";
            EvidenceSummary = "Engine/build version: —";
            SourceNotes = $"ERROR: {exception.Message}";
            SetStatus($"Scan failed: {exception.Message}", error: true);
            Log($"ERROR: Scan failed: {exception.Message}");
        }
        finally
        {
            IsBusy = false;
            ScanInProgress = false;
            ScanProgressText = string.Empty;
            _scanCts?.Dispose();
            _scanCts = null;
            RefreshWeaponDerived();
            RefreshModePreview();
        }
    }

    public void CancelScan()
    {
        if (_scanCts is { IsCancellationRequested: false } cts)
        {
            cts.Cancel();
            SetStatus("Canceling scan …");
            Log("Scan cancellation requested.");
        }
    }

    public void SelectItemById(string id)
    {
        if (string.IsNullOrWhiteSpace(id))
        {
            return;
        }

        var row = Weapons.FirstOrDefault(item => string.Equals(item.Id, id, StringComparison.OrdinalIgnoreCase))
            ?? Weapons.FirstOrDefault(item => string.Equals(item.Record.FileName, id, StringComparison.OrdinalIgnoreCase));
        if (row is null)
        {
            _searchText = string.Empty;
            Raise(nameof(SearchText));
            _focusFilter = ItemFocusLabels.AllOption;
            Raise(nameof(FocusFilter));
            _kindFilter = AllKinds;
            Raise(nameof(KindFilter));
            _rarityFilter = AllRarities;
            Raise(nameof(RarityFilter));
            _ammoFilter = AllAmmo;
            Raise(nameof(AmmoFilter));
            _onlyWithStats = false;
            Raise(nameof(OnlyWithStats));
            _onlySupported = false;
            Raise(nameof(OnlySupported));
            ApplyWeaponFilter();
            row = Weapons.FirstOrDefault(item => string.Equals(item.Id, id, StringComparison.OrdinalIgnoreCase))
                ?? Weapons.FirstOrDefault(item => string.Equals(item.Record.FileName, id, StringComparison.OrdinalIgnoreCase));
        }

        if (row is not null)
        {
            SelectedWeapon = row;
        }
        else
        {
            SetStatus($"Item '{id}' was not found in the scanned source.", error: true);
        }
    }

    public async Task ScanAndSelectAsync(string path, string? itemId)
    {
        await ScanAsync(path);
        if (!string.IsNullOrWhiteSpace(itemId))
        {
            SelectItemById(itemId!);
        }
    }

    public async Task RefreshToolsAsync()
    {
        if (_toolsBusy)
        {
            return;
        }

        _toolsBusy = true;
        ToolsSummary = "Detecting local tools …";
        try
        {
            var infos = await Task.Run(() => _toolDetector.DetectAll(BuildToolOptions()));
            Tools.Clear();
            foreach (var info in infos)
            {
                Tools.Add(new StudioToolRow(info));
            }

            ToolsSummary = string.Join("  ·  ", infos.Select(tool => $"{tool.Name} {(tool.Found ? "OK" : "missing")}"));
            Log($"TOOLS: {ToolsSummary}");
            foreach (var tool in infos.Where(tool => !tool.Found))
            {
                Log($"TOOL MISSING: {tool.Name}: {tool.DownloadUrl} — {tool.DownloadHint}");
            }
        }
        catch (Exception exception)
        {
            ToolsSummary = $"Tool detection failed: {exception.Message}";
            Log($"ERROR: Tool detection failed: {exception.Message}");
        }
        finally
        {
            _toolsBusy = false;
        }
    }

    public async Task OpenSelectedInUAssetGuiAsync()
    {
        if (_selectedWeapon is null)
        {
            SetStatus("Select an item first.", error: true);
            return;
        }

        var path = _selectedWeapon.Record.FilePath;
        if (!File.Exists(path))
        {
            SetStatus($"Asset file not found: {path}", error: true);
            return;
        }

        try
        {
            await Task.Run(() => StudioToolLauncher.OpenInUAssetGui(path, BuildToolOptions()));
            SetStatus($"Opened {Path.GetFileName(path)} in UAssetGUI. Save edits as a separate copy, then choose it in mode A or export/import JSON.");
            Log($"UASSETGUI: opened {path}");
        }
        catch (Exception exception)
        {
            SetStatus(exception.Message, error: true);
            Log($"ERROR: {exception.Message}");
            await RefreshToolsAsync();
        }
    }

    public async Task LaunchFModelAsync()
    {
        var hint = !string.IsNullOrWhiteSpace(PaksFolderPath) && Directory.Exists(PaksFolderPath)
            ? PaksFolderPath
            : _scan?.SourcePath;
        try
        {
            await Task.Run(() => StudioToolLauncher.OpenInFModel(BuildToolOptions()));
            var hintText = string.IsNullOrWhiteSpace(hint) ? string.Empty : $" Use your local folder: {hint}.";
            SetStatus($"FModel launched. Select your Paks folder in FModel, export assets, then scan the exported folder in OFMT.{hintText}");
            Log($"FMODEL: launched. Select Paks folder manually and export assets; FModel has no supported folder argument.{hintText}");
        }
        catch (Exception exception)
        {
            SetStatus(exception.Message, error: true);
            Log($"ERROR: {exception.Message}");
            await RefreshToolsAsync();
        }
    }

    public async Task<string?> ExportSelectedJsonAsync(string outputPath)
    {
        if (_selectedWeapon is null)
        {
            SetStatus("Select an item first.", error: true);
            return null;
        }

        if (string.IsNullOrWhiteSpace(outputPath))
        {
            SetStatus("Choose an output .json file first.", error: true);
            return null;
        }

        var target = _selectedWeapon.Record;
        IsBusy = true;
        SetStatus($"Exporting {target.Id} to JSON …");
        try
        {
            var result = await Task.Run(() => ItemJsonService.ExportJson(target.FilePath, outputPath, mappingsPath: MappingsPathOrNull()));
            SetStatus($"JSON exported: {result.JsonPath} ({result.Bytes} bytes). Edit it, then import it with IMPORT JSON.");
            Log($"JSON EXPORT: {target.Id} -> {result.JsonPath} ({result.ClassName}, {result.Bytes} bytes)");
            return result.JsonPath;
        }
        catch (Exception exception)
        {
            SetStatus($"JSON export failed: {exception.Message}", error: true);
            Log($"ERROR: JSON export failed: {exception.Message}");
            return null;
        }
        finally
        {
            IsBusy = false;
        }
    }

    /// <summary>
    /// Imports an FModel item JSON (for example WID_Shotgun_RadicalPump_Athena_UR.json) for stats only:
    /// reads the properties/DataList/WeaponStatHandle and loads the linked DataTable row from the
    /// local stat table so the values become editable in the property list.
    /// </summary>
    public async Task ImportFModelJsonAsync(string jsonPath)
    {
        if (string.IsNullOrWhiteSpace(jsonPath))
        {
            return;
        }

        if (_selectedWeapon is null)
        {
            FModelImportStatus = "Select an item before importing an FModel JSON.";
            SetStatus("Select an item before importing an FModel JSON.", error: true);
            return;
        }

        if (!_selectedWeapon.Record.Supported)
        {
            FModelImportStatus = "This item kind is read-only. JSON import is disabled.";
            SetStatus("This item kind is read-only. JSON import is disabled.", error: true);
            return;
        }

        var selected = _selectedWeapon;
        var target = selected.Record;
        InvalidateBuildResult();
        FModelImportStatus = $"Reading {Path.GetFileName(jsonPath)} …";
        FModelImportDetails = string.Empty;
        FModelImportWarnings = string.Empty;
        try
        {
            var result = await Task.Run(() =>
            {
                var json = FModelJsonItemService.Read(jsonPath);
                return FModelJsonItemService.ApplyToRecord(target, json, MappingsPathOrNull());
            });

            if (!ReferenceEquals(_selectedWeapon, selected))
            {
                return;
            }

            var updated = result.Record;
            var index = _allWeapons.FindIndex(item => string.Equals(item.Id, target.Id, StringComparison.OrdinalIgnoreCase));
            if (index >= 0)
            {
                _allWeapons[index] = updated;
            }

            StatsModeIndex = 1;
            ModeIndex = 1;
            FModelImportDetails =
                $"{updated.DisplayName}  ·  {updated.ClassName}  ·  rarity {updated.RarityText}  ·  " +
                $"{result.Json.Properties.Count} JSON properties  ·  " +
                (result.StatsImported
                    ? $"stat row {updated.StatRowName} loaded from {Path.GetFileName(result.StatTablePath ?? updated.StatTablePath ?? "DataTable")} ({result.StatCount} values)"
                    : $"stat row {updated.StatRowName ?? "—"} not loaded");
            FModelImportWarnings = string.Join(Environment.NewLine, result.Warnings);
            FModelImportStatus = result.StatsImported
                ? $"FModel JSON imported: {Path.GetFileName(jsonPath)}. Stat values are editable in the property list and can be staged as changes."
                : $"FModel JSON imported: {Path.GetFileName(jsonPath)}. Item properties are shown; stat values need a matching local DataTable row.";
            ApplyWeaponFilter();
            RefreshModePreview();
            SetStatus(FModelImportStatus, success: true);
            Log($"FMODEL JSON imported: {Path.GetFileName(jsonPath)} -> {updated.DisplayName} ({updated.ClassName}), " +
                $"table {updated.StatTableName ?? "—"} row {updated.StatRowName ?? "—"}, {result.StatCount} stat value(s), {result.Warnings.Count} warning(s)");
            foreach (var warning in result.Warnings)
            {
                Log($"WARN: {warning}");
            }
        }
        catch (Exception exception) when (exception is not OperationCanceledException and not OutOfMemoryException)
        {
            if (!ReferenceEquals(_selectedWeapon, selected))
            {
                return;
            }

            FModelImportStatus = $"FModel JSON rejected: {exception.Message}";
            SetStatus(FModelImportStatus, error: true);
            Log($"ERROR: FModel JSON rejected: {exception.Message}");
        }
    }

    public async Task SetEditedJsonAsync(string jsonPath)
    {
        if (string.IsNullOrWhiteSpace(jsonPath))
        {
            return;
        }

        if (_selectedWeapon is null)
        {
            SetStatus("Select a target item before importing an edited JSON.", error: true);
            return;
        }

        if (!_selectedWeapon.Record.Supported)
        {
            SetStatus("This item kind is marked unsupported/read-only. Editing, replacing and building are disabled.", error: true);
            return;
        }

        InvalidateBuildResult();
        var selected = _selectedWeapon;
        var target = selected.Record;
        CleanupTempJsonDirectory();
        var tempDirectory = Path.Combine(Path.GetTempPath(), "ofmt-item-json", Guid.NewGuid().ToString("N"));
        _tempJsonDirectory = tempDirectory;
        _editedWeaponPreview = null;
        _editedTableProperties = null;
        EditedWeaponPath = jsonPath;
        EditedWeaponStatus = "Importing JSON …";
        RefreshModePreview();
        try
        {
            var (record, assetPath) = await Task.Run(() =>
            {
                var imported = ItemJsonService.ImportJson(jsonPath, Path.Combine(tempDirectory, target.Id + ".uasset"), splitExports: true);
                var validated = WeaponEditedAssetInspector.ValidateEditedWeapon(target, imported.OutputAssetPath, MappingsPathOrNull());
                return (validated, imported.OutputAssetPath);
            });

            if (!ReferenceEquals(_selectedWeapon, selected))
            {
                return;
            }

            _editedWeaponPreview = record;
            ModeIndex = 0;
            EditedWeaponPath = assetPath;
            EditedWeaponStatus = $"Valid item JSON: {record.ClassName}  ·  {record.RarityText}  ·  {Path.GetFileName(jsonPath)}";
            SetStatus("Item JSON imported and validated. Review the diff before building.");
            Log($"ITEM JSON imported: {Path.GetFileName(jsonPath)} -> {record.ClassName}");
        }
        catch (Exception exception)
        {
            if (!ReferenceEquals(_selectedWeapon, selected))
            {
                return;
            }

            _editedWeaponPreview = null;
            EditedWeaponStatus = $"Not usable: {exception.Message}";
            SetStatus($"Item JSON rejected: {exception.Message}", error: true);
            Log($"ERROR: Item JSON rejected: {exception.Message}");
            CleanupTempJsonDirectory();
        }

        RefreshModePreview();
    }

    public async Task ExportSelectedModelAsync(string outputDirectory, string? blenderPath = null)
    {
        if (_selectedWeapon is null)
        {
            SetStatus("Select an item first.", error: true);
            return;
        }

        var target = _selectedWeapon.Record;
        if (string.IsNullOrWhiteSpace(target.ModelPath) || !File.Exists(target.ModelPath))
        {
            SetStatus($"No 3D model resolved for {target.Id}. {target.PreviewNote}", error: true);
            Log($"ERROR: No 3D model resolved for {target.Id}: {target.PreviewNote}");
            return;
        }

        if (string.IsNullOrWhiteSpace(outputDirectory))
        {
            SetStatus("Choose an output folder for the model export first.", error: true);
            return;
        }

        IsBusy = true;
        try
        {
            var request = new PipelineRequest(target.ModelPath, outputDirectory, blenderPath ?? _settings.BlenderPath, 1.0, true);
            var progress = new Progress<PipelineProgress>(value => SetStatus($"{value.Stage}: {value.Message}"));
            var analysis = await _pipeline.AnalyzeAsync(request, progress, CancellationToken.None);
            if (!analysis.Success)
            {
                var errors = string.Join("; ", analysis.Errors.Select(error => error.Message));
                SetStatus($"Model export analysis failed: {errors}", error: true);
                Log($"ERROR: Model export analysis failed: {errors}");
                return;
            }

            var report = await _pipeline.ExportAsync(analysis, progress, CancellationToken.None);
            if (report.Status is PipelineStatus.Success or PipelineStatus.CompletedWithWarnings)
            {
                SetStatus($"Model exported: {report.Fbx?.FbxPath ?? report.ReportPath}");
                Log($"MODEL EXPORT OK: {target.Id} · {report.Fbx?.FbxPath ?? "no FBX"} · report {report.ReportPath}");
            }
            else
            {
                var errors = string.Join("; ", report.Errors.Select(error => error.Message));
                SetStatus($"Model export failed: {errors}", error: true);
                Log($"ERROR: Model export failed: {errors}");
            }
        }
        catch (Exception exception)
        {
            SetStatus($"Model export failed: {exception.Message}", error: true);
            Log($"ERROR: Model export failed: {exception.Message}");
        }
        finally
        {
            IsBusy = false;
        }
    }

    public Task RefreshViewportAsync() => LoadSelectedItemViewportAsync();

    /// <summary>
    /// Applies the saved global path settings to the Item Studio fields and refreshes tool detection.
    /// Global settings are authoritative; cleared fields fall back to the defaults so Build and
    /// Cook always target the same folders.
    /// </summary>
    public void ApplySettings()
    {
        WorkspaceRoot = string.IsNullOrWhiteSpace(_settings.WorkspaceRoot) ? DefaultWorkspaceRoot : _settings.WorkspaceRoot!;
        BuildFolderPath = _settings.GameBuildPath ?? string.Empty;
        PaksFolderPath = _settings.PaksFolder ?? string.Empty;
        _reader.MappingsPath = MappingsPathOrNull();
        Raise(nameof(MappingsPath));
        ReloadCookedRawAssets();
        _ = RefreshToolsAsync();
    }

    private RawCookedAsset? _selectedCookedRawAsset;

    public RawCookedAsset? SelectedCookedRawAsset
    {
        get => _selectedCookedRawAsset;
        set
        {
            if (Set(ref _selectedCookedRawAsset, value))
            {
                Raise(nameof(CanInsertRawAsset));
            }
        }
    }

    public bool CanInsertRawAsset => SelectedCookedRawAsset is { IsValid: true };

    public Visibility InsertedRawAssetsVisibility => InsertedRawAssets.Count > 0 ? Visibility.Visible : Visibility.Collapsed;

    public string InsertedRawAssetsSummary => InsertedRawAssets.Count == 0
        ? "No cooked raw asset inserted yet. Cook assets in the Raw Assets / Cooking tab, then insert them here."
        : $"{InsertedRawAssets.Count} cooked raw asset(s) will be merged into the next package: " +
          string.Join(", ", InsertedRawAssets.Select(asset => $"{asset.AssetName} [{asset.Kind}]"));

    public void ReloadCookedRawAssets()
    {
        var previous = SelectedCookedRawAsset?.Id;
        CookedRawAssets.Clear();
        foreach (var asset in RawCookedLibraryStore.Load(_settings.CookStagingRoot))
        {
            CookedRawAssets.Add(asset);
        }

        SelectedCookedRawAsset = CookedRawAssets.FirstOrDefault(asset => asset.Id == previous) ?? CookedRawAssets.FirstOrDefault();
        Raise(nameof(CanInsertRawAsset));
    }

    public void InsertSelectedRawAsset()
    {
        if (SelectedCookedRawAsset is null)
        {
            SetStatus("No cooked raw asset selected. Cook assets in Raw Assets / Cooking first, then press REFRESH RAW LIBRARY.", error: true);
            return;
        }

        AddCookedRawAsset(SelectedCookedRawAsset);
    }

    public void AddCookedRawAsset(RawCookedAsset asset)
    {
        if (asset is null)
        {
            return;
        }

        if (!asset.IsValid)
        {
            var invalidMessage = $"Raw asset '{asset.AssetName}' has missing cooked files in {asset.LibraryRoot}. Re-cook it in Raw Assets / Cooking.";
            SetStatus(invalidMessage, error: true);
            Log($"ERROR: {invalidMessage}");
            return;
        }

        if (InsertedRawAssets.Any(item => string.Equals(item.Id, asset.Id, StringComparison.OrdinalIgnoreCase)))
        {
            SetStatus($"Raw asset '{asset.AssetName}' is already in the merge list for this item mod.");
            Log($"RAW ASSET already inserted: {asset.AssetName}");
            return;
        }

        InsertedRawAssets.Add(asset);
        Raise(nameof(InsertedRawAssetsVisibility));
        Raise(nameof(InsertedRawAssetsSummary));
        InvalidateBuildResult();
        var message = $"Added raw asset '{asset.AssetName}' ({asset.Kind}, {asset.ContentPath}) to the item mod. It will be packed into the next package when you press BUILD.";
        SetStatus(message, success: true);
        Log($"RAW ASSET INSERTED: {asset.AssetName} · {asset.Kind} · {asset.ContentPath} · {asset.Files.Count} file(s)");
    }

    public void RemoveCookedRawAsset(RawCookedAsset asset)
    {
        if (asset is null || !InsertedRawAssets.Remove(asset))
        {
            return;
        }

        Raise(nameof(InsertedRawAssetsVisibility));
        Raise(nameof(InsertedRawAssetsSummary));
        InvalidateBuildResult();
        var message = $"Removed raw asset '{asset.AssetName}' from the item mod merge list.";
        SetStatus(message);
        Log($"RAW ASSET REMOVED: {asset.AssetName}");
    }

    public IReadOnlyList<string> GetSelectedHandleNames()
    {
        if (_selectedWeapon is null || !File.Exists(_selectedWeapon.Record.FilePath))
        {
            return [];
        }

        try
        {
            return UAssetWorkbench.Open(_selectedWeapon.Record.FilePath, mappingsPath: MappingsPathOrNull()).BuildExportTree(0)
                .Where(node => node.Type == "Struct · DataTableRowHandle")
                .Select(node => node.Name)
                .ToList();
        }
        catch (Exception exception) when (exception is not OutOfMemoryException)
        {
            return [];
        }
    }

    public async Task<bool> CreateDataTableForSelectedAsync(
        string outputTablePath,
        string? tableName,
        string? rowStructName,
        string? rowName,
        bool prefillSchema,
        bool linkItem,
        string? linkedItemOutputPath)
    {
        if (_selectedWeapon is null)
        {
            SetStatus("Select an item first.", error: true);
            return false;
        }

        var item = _selectedWeapon.Record;
        IsBusy = true;
        SetStatus($"Creating DataTable for {item.Id} …");
        try
        {
            var result = await Task.Run(() => ItemDataTableService.CreateForItem(
                item,
                outputTablePath,
                tableName,
                rowStructName,
                rowName,
                prefillSchema,
                linkItem,
                linkedItemOutputPath));
            Log($"DATATABLE: {result.Message}");
            foreach (var file in result.Table.OutputFiles)
            {
                Log($"DATATABLE OUTPUT: {file}");
            }

            if (result.Link is not null)
            {
                foreach (var line in result.Link.Verification)
                {
                    Log($"DATATABLE LINK: {line}");
                }
            }

            SetStatus(result.Message, success: true);
            return true;
        }
        catch (Exception exception) when (exception is not OutOfMemoryException)
        {
            SetStatus($"DataTable creation failed: {exception.Message}", error: true);
            Log($"ERROR: DataTable creation failed: {exception.Message}");
            return false;
        }
        finally
        {
            IsBusy = false;
        }
    }

    public async Task<bool> LinkSelectedToTableAsync(
        string tablePath,
        string rowName,
        string outputPath,
        string? handleName,
        string? packagePath,
        bool forceNewHandle)
    {
        if (_selectedWeapon is null)
        {
            SetStatus("Select an item first.", error: true);
            return false;
        }

        var item = _selectedWeapon.Record;
        IsBusy = true;
        SetStatus($"Linking {item.Id} to DataTable row '{rowName}' …");
        try
        {
            var result = await Task.Run(() => ItemDataTableService.LinkItemToTable(
                item.FilePath,
                tablePath,
                rowName,
                outputPath,
                handleName,
                packagePath,
                forceNewHandle));
            Log($"DATATABLE LINK: {result.Message}");
            foreach (var line in result.Verification)
            {
                Log($"DATATABLE LINK: {line}");
            }

            SetStatus($"Linked {item.Id} to {result.TableName} / {result.RowName}. Linked copy: {result.OutputPath}", success: true);
            return true;
        }
        catch (Exception exception) when (exception is not OutOfMemoryException)
        {
            SetStatus($"DataTable link failed: {exception.Message}", error: true);
            Log($"ERROR: DataTable link failed: {exception.Message}");
            return false;
        }
        finally
        {
            IsBusy = false;
        }
    }

    /// <summary>
    /// Cooks the configured Unreal project, stages the cooked Content, packs it and optionally
    /// deploys it to the configured Paks folder. Missing paths fail with a clear hint.
    /// </summary>
    public async Task<bool> CookAsync(bool deploy)
    {
        if (_cookInProgress)
        {
            return false;
        }

        if (deploy && string.IsNullOrWhiteSpace(_settings.PaksFolder))
        {
            const string message = "Choose a Paks folder in Settings → PATHS & TOOLS → PAKS FOLDER before cooking and deploying.";
            SetStatus(message, error: true);
            Log($"ERROR: {message}");
            return false;
        }

        var request = new UnrealCookRequest
        {
            EditorPath = _settings.UnrealEditorPath,
            ProjectPath = _settings.UnrealProjectPath,
            StagingRoot = _settings.CookStagingRoot,
            ModName = string.IsNullOrWhiteSpace(ModName) ? "OfmtCook" : ModName,
            ContainerOutput = ContainerIndex == 1 ? WeaponContainerOutput.IoStore : WeaponContainerOutput.ClassicPak,
            PaksFolder = deploy ? _settings.PaksFolder : null,
            RepakPath = _settings.RepakPath,
            RetocPath = _settings.RetocPath,
        };

        CookInProgress = true;
        IsBusy = true;
        CookProgressValue = 0;
        CookProgressText = "Checking Unreal Engine and project…";
        CookLogPath = string.Empty;
        CookSummary = string.Empty;
        SetStatus("Cooking Unreal project…");
        try
        {
            var progress = new Progress<UnrealCookProgress>(value =>
            {
                CookProgressValue = value.Percent;
                CookProgressText = $"{value.Stage}: {value.Message}";
                if (value.LogLine is null)
                {
                    Log($"COOK {value.Stage}: {value.Message}");
                }
            });
            var result = await Task.Run(() => new UnrealCookService().CookAsync(request, progress, CancellationToken.None));
            CookLogPath = result.LogPath;
            CookSummary = $"Cooked {result.Package.PakBaseName} · {result.Package.PrimaryOutputPath}" +
                          (result.Deployment is null
                              ? string.Empty
                              : $" · deployed {result.Deployment.DeployedFiles.Count} file(s) to {result.Deployment.PaksFolder}");
            foreach (var line in result.Verification)
            {
                Log($"COOK: {line}");
            }

            foreach (var warning in result.Warnings)
            {
                Log($"WARN: {warning}");
            }

            SetStatus(
                result.Deployment is null
                    ? $"Cooked and packed: {result.Package.PrimaryOutputPath}"
                    : $"Cooked, packed and deployed {result.Deployment.DeployedFiles.Count} file(s).",
                success: true);
            return true;
        }
        catch (UnrealCookException exception)
        {
            CookLogPath = exception.LogPath ?? string.Empty;
            CookSummary = exception.Message;
            SetStatus(exception.Message, error: true);
            Log($"ERROR: {exception.Message}");
            if (!string.IsNullOrWhiteSpace(exception.LogPath))
            {
                Log($"COOK LOG: {exception.LogPath}");
            }

            return false;
        }
        catch (Exception exception) when (exception is not OutOfMemoryException)
        {
            CookSummary = exception.Message;
            SetStatus($"Cook failed: {exception.Message}", error: true);
            Log($"ERROR: Cook failed: {exception.Message}");
            return false;
        }
        finally
        {
            CookInProgress = false;
            IsBusy = false;
        }
    }

    private StudioToolDetectionOptions BuildToolOptions()
    {
        var paths = new Dictionary<StudioToolKind, string>();
        void Add(StudioToolKind kind, string? value)
        {
            if (!string.IsNullOrWhiteSpace(value))
            {
                paths[kind] = value!;
            }
        }

        Add(StudioToolKind.UAssetGui, _settings.UAssetGuiPath);
        Add(StudioToolKind.FModel, _settings.FModelPath);
        Add(StudioToolKind.Blender, _settings.BlenderPath);
        Add(StudioToolKind.Retoc, _settings.RetocPath);
        Add(StudioToolKind.Repak, _settings.RepakPath);
        return new StudioToolDetectionOptions { ConfiguredPaths = paths };
    }

    public void Dispose()
    {
        CancelScan();
        CleanupTempJsonDirectory();
    }

    private void CleanupTempJsonDirectory()
    {
        if (_tempJsonDirectory is not null && Directory.Exists(_tempJsonDirectory))
        {
            try
            {
                Directory.Delete(_tempJsonDirectory, recursive: true);
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                // Temp JSON cleanup is best effort.
            }
        }

        _tempJsonDirectory = null;
    }

    private async Task LoadSelectedItemViewportAsync()
    {
        if (_viewport is null || _selectedWeapon is null)
        {
            return;
        }

        var selected = _selectedWeapon;
        var requestId = Interlocked.Increment(ref _viewportRequestId);
        var payload = ItemViewportPayloadBuilder.Build(selected.Record);
        try
        {
            var stats = await _viewport.LoadItemAsync(payload);
            if (requestId != Volatile.Read(ref _viewportRequestId))
            {
                return;
            }

            if (stats is not null)
            {
                Log($"VIEWPORT: {payload.ViewportName} · {stats.Triangles} triangles · {stats.Materials} material(s) · {payload.ModelFormat?.ToUpperInvariant()}");
            }
            else
            {
                Log($"VIEWPORT: {payload.DisplayName}: {payload.Hint}");
            }
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            if (requestId != Volatile.Read(ref _viewportRequestId))
            {
                return;
            }

            Log($"VIEWPORT: {payload.DisplayName}: {exception.Message}");
        }
    }

    public void AddChange()
    {
        if (_selectedWeapon is null)
        {
            SetStatus("Select an item first.", error: true);
            return;
        }

        if (!_selectedWeapon.Record.Supported)
        {
            SetStatus("This item kind is marked unsupported/read-only. Editing, replacing and building are disabled.", error: true);
            return;
        }

        if (_selectedProperty is null)
        {
            SetStatus("Select an editable property in the properties list first.", error: true);
            return;
        }

        try
        {
            var change = WeaponModPlanner.PrepareChange(
                _selectedWeapon.Record,
                new WeaponPropertyEdit(_selectedProperty.AssetRole, _selectedProperty.RawName, EditValue));
            InvalidateBuildResult();
            var existing = PendingChanges.FirstOrDefault(item =>
                item.AssetRole == change.AssetRole && item.PropertyName == change.PropertyName);
            if (existing is not null)
            {
                PendingChanges.Remove(existing);
            }

            PendingChanges.Add(change);
            _pendingWeaponId = _selectedWeapon.Id;
            EditValue = string.Empty;
            SetStatus($"Change staged: {change.DisplayLine}");
            Log($"CHANGE: {change.DisplayLine} ({change.DetailLine})");
            RefreshModePreview();
        }
        catch (Exception exception)
        {
            SetStatus($"Change rejected: {exception.Message}", error: true);
            Log($"ERROR: {exception.Message}");
        }
    }

    public void ClearPendingChanges()
    {
        if (PendingChanges.Count == 0)
        {
            return;
        }

        InvalidateBuildResult();
        PendingChanges.Clear();
        Log("Pending property changes cleared.");
        RefreshModePreview();
    }

    public async Task SetCustomAssetAsync(string path)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            return;
        }

        InvalidateBuildResult();
        CustomAssetPath = path;
        CustomAssetStatus = "Checking custom .uasset …";
        _customPreviewRecord = null;
        RefreshModePreview();
        try
        {
            var record = await Task.Run(() => WeaponAssetReader.ReadSingleForValidation(path, MappingsPathOrNull()));
            if (!record.Supported)
            {
                throw new InvalidOperationException(record.SupportNote ?? "This item kind is not supported.");
            }

            _customPreviewRecord = record;
            CustomAssetStatus = $"Valid item asset: {record.ItemKindLabel}  ·  {record.ClassName}  ·  {record.RarityText}  ·  {Path.GetFileName(record.FilePath)}";
            Log($"Custom asset checked: {Path.GetFileName(path)} ({record.ClassName}).");
        }
        catch (Exception exception)
        {
            _customPreviewRecord = null;
            CustomAssetStatus = $"Not usable: {exception.Message}";
            SetStatus($"Custom asset rejected: {exception.Message}", error: true);
            Log($"ERROR: Custom asset rejected: {exception.Message}");
        }

        RefreshModePreview();
    }

    public async Task SetEditedWeaponAsync(string path)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            return;
        }

        if (_selectedWeapon is null)
        {
            SetStatus("Select a target item before choosing an edited .uasset.", error: true);
            return;
        }

        if (!_selectedWeapon.Record.Supported)
        {
            SetStatus("This item kind is marked unsupported/read-only. Editing, replacing and building are disabled.", error: true);
            return;
        }

        InvalidateBuildResult();
        var selected = _selectedWeapon;
        var target = selected.Record;
        EditedWeaponPath = path;
        EditedWeaponStatus = "Checking edited WID …";
        _editedWeaponPreview = null;
        RefreshModePreview();
        try
        {
            var record = await Task.Run(() => WeaponEditedAssetInspector.ValidateEditedWeapon(target, path, MappingsPathOrNull()));

            if (!ReferenceEquals(_selectedWeapon, selected))
            {
                return;
            }

            _editedWeaponPreview = record;
            EditedWeaponStatus = $"Valid weapon asset: {record.ClassName}  ·  {record.RarityText}  ·  {Path.GetFileName(record.FilePath)}";
            Log($"UAssetGUI-edited weapon checked: {Path.GetFileName(path)} ({record.ClassName}).");
            SetStatus($"Edited WID accepted for target {target.Id}. Review the diff before building.");
        }
        catch (Exception exception)
        {
            if (!ReferenceEquals(_selectedWeapon, selected))
            {
                return;
            }

            _editedWeaponPreview = null;
            EditedWeaponStatus = $"Not usable: {exception.Message}";
            SetStatus($"Edited WID rejected: {exception.Message}", error: true);
            Log($"ERROR: Edited WID rejected: {exception.Message}");
        }

        RefreshModePreview();
    }

    public async Task SetEditedTableAsync(string path)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            return;
        }

        if (_selectedWeapon is null)
        {
            SetStatus("Select a target item before choosing an edited DataTable.", error: true);
            return;
        }

        if (!_selectedWeapon.Record.Supported)
        {
            SetStatus("This item kind is marked unsupported/read-only. Editing, replacing and building are disabled.", error: true);
            return;
        }

        InvalidateBuildResult();
        var selected = _selectedWeapon;
        var target = selected.Record;
        EditedTablePath = path;
        EditedTableStatus = "Checking edited DataTable …";
        _editedTableProperties = null;
        RefreshModePreview();
        var rowName = target.StatRowName ?? "?";
        try
        {
            var source = await Task.Run(() => WeaponEditedAssetInspector.ValidateEditedDataTable(target, path, MappingsPathOrNull()));

            if (!ReferenceEquals(_selectedWeapon, selected))
            {
                return;
            }

            _editedTableProperties = source.RowProperties;
            EditedTableStatus = $"Valid DataTable row: {rowName}  ·  {source.RowProperties.Count} properties  ·  {Path.GetFileName(source.TablePath)}";
            Log($"UAssetGUI-edited DataTable checked: {Path.GetFileName(source.TablePath)} (row {rowName}, {source.RowProperties.Count} properties).");
            SetStatus($"Edited DataTable accepted for row {rowName}. Review the diff before building.");
        }
        catch (Exception exception)
        {
            if (!ReferenceEquals(_selectedWeapon, selected))
            {
                return;
            }

            _editedTableProperties = null;
            EditedTableStatus = $"Not usable: {exception.Message}";
            SetStatus($"Edited DataTable rejected: {exception.Message}", error: true);
            Log($"ERROR: Edited DataTable rejected: {exception.Message}");
        }

        RefreshModePreview();
    }

    private void ResetEditedSources()
    {
        CleanupTempJsonDirectory();
        _editedWeaponPreview = null;
        EditedWeaponPath = string.Empty;
        EditedWeaponStatus = "No edited item .uasset or JSON chosen (optional).";
        _editedTableProperties = null;
        EditedTablePath = string.Empty;
        EditedTableStatus = "No UAssetGUI-edited DataTable chosen (optional).";
    }

    public async Task BuildAsync()
    {
        if (!CanBuild || _selectedWeapon is null)
        {
            SetStatus("Nothing to build. Choose a valid edited .uasset/JSON, add a change, choose a replacement item, or choose a valid custom .uasset.", error: true);
            return;
        }

        if (!_selectedWeapon.Record.Supported)
        {
            SetStatus("This item kind is marked unsupported/read-only. Editing, replacing and building are disabled.", error: true);
            return;
        }

        if (string.IsNullOrWhiteSpace(WorkspaceRoot))
        {
            SetStatus("Enter or choose a workspace folder for backups and build outputs.", error: true);
            return;
        }

        var target = _selectedWeapon.Record;
        var mode = ModeIndex switch
        {
            0 => WeaponReplaceMode.UAssetGuiEdited,
            1 => WeaponReplaceMode.EditProperties,
            2 => WeaponReplaceMode.ReplaceWithExisting,
            3 => WeaponReplaceMode.CustomAsset,
            _ => WeaponReplaceMode.EditProperties,
        };
        var request = new WeaponModRequest
        {
            Target = target,
            Mode = mode,
            Changes = mode == WeaponReplaceMode.EditProperties ? PendingChanges.ToList() : [],
            ReplacementSource = mode == WeaponReplaceMode.ReplaceWithExisting ? SelectedReplacement?.Record : null,
            CustomAssetPath = mode == WeaponReplaceMode.CustomAsset ? CustomAssetPath : null,
            EditedWeaponPath = mode == WeaponReplaceMode.UAssetGuiEdited ? EditedWeaponPath : null,
            EditedDataTablePath = mode == WeaponReplaceMode.UAssetGuiEdited ? EditedTablePath : null,
            ModName = ModName,
            WorkspaceRoot = WorkspaceRoot,
            ContainerOutput = ContainerIndex == 1 ? WeaponContainerOutput.IoStore : WeaponContainerOutput.ClassicPak,
            BuildFolderPath = string.IsNullOrWhiteSpace(BuildFolderPath) ? null : BuildFolderPath,
            RepakPath = _settings.RepakPath,
            MappingsPath = MappingsPathOrNull(),
            UnrealPakPath = _settings.UnrealPakPath,
            RetocPath = _settings.RetocPath,
            RawAssets = InsertedRawAssets.Select(asset => new RawAssetInsertion
            {
                Id = asset.Id,
                AssetName = asset.AssetName,
                Kind = asset.Kind,
                ContentPath = asset.ContentPath,
                LibraryRoot = asset.LibraryRoot,
                Files = asset.Files.ToList(),
            }).ToList(),
        };

        IsBusy = true;
        SetStatus($"Building {WeaponModBuilder.NormalizeModName(ModName, $"OFMT_{target.Id}")} (diff was shown before writing) …");
        var builtSuccessfully = false;
        try
        {
            var result = await Task.Run(() => _builder.Build(request));
            ApplyResult(result);
            builtSuccessfully = true;
            if (mode == WeaponReplaceMode.EditProperties)
            {
                PendingChanges.Clear();
                DiffEntries.Clear();
                foreach (var change in result.Changes)
                {
                    DiffEntries.Add(change);
                }

                DiffSummary = $"Built {result.PakBaseName}: {result.Changes.Count} change(s) written and verified.";
                Raise(nameof(DiffSummary));
            }

            var label = result.PakBaseName;
            SetStatus($"Built {label}. Output: {result.PrimaryOutputPath}");
            Log($"BUILD OK: {label} · {result.Changes.Count} change(s) · {result.ContainerOutput} · {result.OutputDirectory}");
            foreach (var line in result.Verification)
            {
                Log($"VERIFY: {line}");
            }

            foreach (var warning in result.Warnings)
            {
                Log($"WARN: {warning}");
            }
        }
        catch (Exception exception)
        {
            ApplyResult(null);
            SetStatus($"Build failed: {exception.Message}", error: true);
            Log($"ERROR: Build failed: {exception.Message}");
        }
        finally
        {
            IsBusy = false;
            if (builtSuccessfully && mode == WeaponReplaceMode.EditProperties)
            {
                RaiseBuildState();
            }
            else
            {
                RefreshModePreview();
            }

            RefreshWeaponDerived();
        }
    }

    /// <summary>Primary action (F9): builds and deploys, or deploys a finished package without rebuilding.</summary>
    public async Task RunPrimaryActionAsync()
    {
        if (IsPackageReady)
        {
            if (!string.IsNullOrWhiteSpace(PaksFolderPath))
            {
                await DeployAsync();
            }
            else
            {
                const string message = "Package is ready. Open Folders & deploy target, choose your Paks folder, then deploy.";
                SetStatus(message);
                Log($"INFO: {message}");
            }

            return;
        }

        await BuildAndDeployAsync();
    }

    public async Task BuildAndDeployAsync()
    {
        if (IsPackageReady)
        {
            await RunPrimaryActionAsync();
            return;
        }

        if (!CanBuild || _selectedWeapon is null)
        {
            const string message = "Nothing to build. Choose a valid edited .uasset/JSON, add a change, choose a replacement item, or choose a valid custom .uasset.";
            SetStatus(message, error: true);
            Log($"ERROR: {message}");
            return;
        }

        await BuildAsync();
        if (_lastResult is null)
        {
            return;
        }

        if (string.IsNullOrWhiteSpace(PaksFolderPath))
        {
            const string message = "Built the package. Open Folders & deploy target, choose your Paks folder, then deploy.";
            SetStatus(message);
            Log($"INFO: {message}");
            return;
        }

        if (!_isDeployed)
        {
            await DeployAsync();
        }
    }

    public async Task DeployAsync()
    {
        if (_lastResult is null)
        {
            SetStatus("Build a mod package first.", error: true);
            Log("ERROR: Deploy needs a built package first.");
            return;
        }

        if (string.IsNullOrWhiteSpace(PaksFolderPath))
        {
            const string message = "Choose the Paks folder of your local build (for example FortniteGame\\Content\\Paks) first.";
            SetStatus(message, error: true);
            Log($"ERROR: {message}");
            return;
        }

        IsBusy = true;
        SetStatus("Deploying new *_P files (existing files are never overwritten) …");
        try
        {
            var deployment = await Task.Run(() => _deployment.Deploy(_lastResult, PaksFolderPath));
            _isDeployed = true;
            DeploymentText =
                $"Deployed {deployment.DeployedFiles.Count} new file(s) to {deployment.PaksFolder}:" + Environment.NewLine +
                string.Join(Environment.NewLine, deployment.DeployedFiles.Select(file => $"  {file}")) + Environment.NewLine +
                string.Join(Environment.NewLine, deployment.Verification.Select(line => $"  {line}"));
            Raise(nameof(DeploymentText));
            Raise(nameof(DeploymentVisibility));
            SetStatus($"Deployed {deployment.DeployedFiles.Count} new file(s). Existing files were not touched.", success: true);
            Log($"DEPLOY OK: {string.Join(", ", deployment.DeployedFiles.Select(Path.GetFileName))} -> {deployment.PaksFolder}");
            foreach (var line in deployment.Verification)
            {
                Log($"DEPLOY: {line}");
            }
        }
        catch (Exception exception)
        {
            SetStatus($"Deploy failed: {exception.Message}", error: true);
            Log($"ERROR: Deploy failed: {exception.Message}");
        }
        finally
        {
            IsBusy = false;
            RefreshNextStep();
            RaiseBuildState();
        }
    }

    private void ApplyResult(WeaponModResult? result)
    {
        _lastResult = result;
        _isDeployed = false;
        if (result is null)
        {
            ResultHeader = string.Empty;
            ResultPaths = string.Empty;
            ResultVerification = string.Empty;
            ResultWarnings = string.Empty;
            DeploymentText = string.Empty;
        }
        else
        {
            ResultHeader = $"{result.PakBaseName}  ·  {result.ContainerOutput}  ·  {result.Changes.Count} change(s)";
            var paths = new List<string>
            {
                $"Workspace: {result.WorkspaceDirectory}",
                $"Output: {result.OutputDirectory}",
                $"Primary package: {result.PrimaryOutputPath}",
                $"Manifest: {result.ManifestPath}",
                $"Backup: {result.BackupDirectory}",
            };
            if (!string.IsNullOrWhiteSpace(result.UtocPath))
            {
                paths.Add($"Utoc: {result.UtocPath}");
            }

            if (!string.IsNullOrWhiteSpace(result.UcasPath))
            {
                paths.Add($"Ucas: {result.UcasPath}");
            }

            ResultPaths = string.Join(Environment.NewLine, paths);
            ResultVerification = string.Join(Environment.NewLine, result.Verification);
            ResultWarnings = result.Warnings.Count == 0
                ? "No warnings."
                : string.Join(Environment.NewLine, result.Warnings.Select(warning => $"WARN: {warning}"));
            DeploymentText = string.Empty;
        }

        Raise(nameof(HasResultVisibility));
        RaiseBuildState();
        RefreshNextStep();
    }

    private void OnSelectedWeaponChanged()
    {
        Raise(nameof(SelectedRecord));
        Raise(nameof(SelectedModelPath));
        Raise(nameof(SelectedItemDescription));
        Raise(nameof(SelectedItemDescriptionVisibility));
        Raise(nameof(NoSelectionVisibility));
        if (_selectedWeapon is null)
        {
            RefreshPropertiesForSelection();
            RefreshReplacementCandidates();
            SelectedReplacement = null;
            RefreshWeaponDerived();
            RefreshModePreview();
            return;
        }

        var isNewTarget = !string.Equals(_pendingWeaponId, _selectedWeapon.Id, StringComparison.OrdinalIgnoreCase);
        if (isNewTarget)
        {
            InvalidateBuildResult();
            _pendingWeaponId = _selectedWeapon.Id;
            PendingChanges.Clear();
            _propertySearchText = string.Empty;
            Raise(nameof(PropertySearchText));
            _propertyRoleFilter = AllProperties;
            Raise(nameof(PropertyRoleFilter));
            _customPreviewRecord = null;
            CustomAssetStatus = "No custom .uasset chosen.";
            CustomAssetPath = string.Empty;
            ResetEditedSources();
        }

        RefreshPropertiesForSelection();
        RefreshReplacementCandidates();
        RefreshWeaponDerived();
        RefreshModePreview();
        _ = LoadSelectedItemViewportAsync();
    }

    private void RefreshWeaponDerived()
    {
        if (_selectedWeapon is null)
        {
            SelectedTitle = "No item selected";
            SelectedSubtitle = "Scan an exported item folder or a single .uasset/.pak file to load weapons and gameplay items.";
            SelectedStatsLine = string.Empty;
            SelectedLinkedLine = string.Empty;
            SelectedWarningsText = string.Empty;
        }
        else
        {
            var record = _selectedWeapon.Record;
            SelectedTitle = _selectedWeapon.Title;
            SelectedSubtitle = $"{record.Id}  ·  {record.ItemKindLabel}  ·  {record.FileName}  ·  {record.ClassName}";
            var modelBadge = string.IsNullOrWhiteSpace(record.ModelPath)
                ? "no 3D model resolved"
                : $"3D model {Path.GetFileName(record.ModelPath)} ({record.ModelFormat?.ToUpperInvariant() ?? "?"})";
            var iconBadge = string.IsNullOrWhiteSpace(record.IconPath) ? "no icon" : $"icon {Path.GetFileName(record.IconPath)}";
            SelectedStatsLine = record.IsWeapon
                ? $"{record.RarityText}  ·  DMG {record.DamageText}  ·  ROF {record.FireRateText}  ·  MAG {record.MagazineText}  ·  " +
                  $"Reload {record.ReloadText} s  ·  Ammo {record.AmmoText}  ·  DPS {record.Stats.CalculatedDps?.ToString("0.##") ?? "—"} (calc.)  ·  {modelBadge}  ·  {iconBadge}"
                : $"{record.ItemKindLabel}  ·  {record.RarityText}  ·  {record.ClassName}  ·  {modelBadge}  ·  {iconBadge}";
            SelectedLinkedLine = record.HasLinkedStats
                ? $"{(record.IsWeapon ? "Stat table" : "Data table")}: {record.StatTableName}  ·  row {record.StatRowName}  ·  {record.StatTablePath}"
                : record.IsWeapon
                    ? $"Stat table: {record.StatTableName ?? "—"}  ·  row {record.StatRowName ?? "—"}  ·  NOT LOADED (damage/fire-rate editing unavailable)"
                    : $"Data table: {record.StatTableName ?? "—"}  ·  row {record.StatRowName ?? "—"}  ·  NOT LOADED (only properties stored directly in the asset are available)";
            var warningLines = new List<string>();
            if (!record.Supported && !string.IsNullOrWhiteSpace(record.SupportNote))
            {
                warningLines.Add($"READ-ONLY: {record.SupportNote}");
            }

            warningLines.AddRange(record.Warnings.Select(warning => $"WARN: {warning}"));
            SelectedWarningsText = string.Join(Environment.NewLine, warningLines);
        }

        Raise(nameof(SelectedTitle));
        Raise(nameof(SelectedSubtitle));
        Raise(nameof(SelectedStatsLine));
        Raise(nameof(SelectedLinkedLine));
        Raise(nameof(SelectedHelpText));
        Raise(nameof(SelectedHelpVisibility));
        Raise(nameof(SelectedWarningsText));
        Raise(nameof(SelectedWarningsVisibility));
    }

    private void RefreshPropertiesForSelection()
    {
        _allProperties = _selectedWeapon?.Record.Properties.ToList() ?? [];
        _selectedProperty = null;
        Raise(nameof(SelectedProperty));
        OnSelectedPropertyChanged();
        RefreshProperties();
    }

    private void RefreshProperties()
    {
        IEnumerable<WeaponProperty> query = _allProperties;
        switch (PropertyRoleFilter)
        {
            case EditableProperties:
                query = query.Where(property => property.Editable);
                break;
            case WeaponProperties:
                query = query.Where(property => property.AssetRole == WeaponRoles.Weapon);
                break;
            case StatProperties:
                query = query.Where(property => property.AssetRole == WeaponRoles.Stats);
                break;
        }

        var tokens = PropertySearchText.Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (tokens.Length > 0)
        {
            query = query.Where(property =>
            {
                var haystack = $"{property.AssetRoleLabel} {property.RawName} {property.Label} {property.RawValue} {property.DisplayValue}";
                return tokens.All(token => haystack.Contains(token, StringComparison.OrdinalIgnoreCase));
            });
        }

        var filtered = query.ToList();
        Properties.Clear();
        foreach (var property in filtered)
        {
            Properties.Add(new WeaponPropertyRow(property));
        }

        if (_selectedProperty is not null)
        {
            var selectedKey = $"{_selectedProperty.AssetRole}|{_selectedProperty.RawName}";
            var match = Properties.FirstOrDefault(row => $"{row.AssetRole}|{row.RawName}" == selectedKey);
            if (!ReferenceEquals(match, _selectedProperty))
            {
                _selectedProperty = match;
                Raise(nameof(SelectedProperty));
                OnSelectedPropertyChanged();
            }
        }

        PropertiesSummary = $"{Properties.Count} of {_allProperties.Count} properties";
        RefreshPropertyEmptyState();
    }

    private void OnSelectedPropertyChanged()
    {
        if (_selectedProperty is null)
        {
            EditPropertyName = string.Empty;
            EditPropertyLabel = "No property selected";
            EditPropertyHint = "Select an editable property in the list.";
            EditValue = string.Empty;
            CanAddChange = false;
            RaiseEditValueMode();
            return;
        }

        EditPropertyName = _selectedProperty.RawName;
        EditPropertyLabel = $"{_selectedProperty.Label} ({_selectedProperty.RawName})  ·  {_selectedProperty.RoleLabel}";
        var editable = _selectedProperty.Property.Editable;
        var editHint = editable
            ? _selectedProperty.Property.Options is { Count: > 0 } options
                ? $"Current: {_selectedProperty.Property.DisplayValue}. Allowed values: {string.Join(" | ", options)}"
                : _selectedProperty.Property.Kind switch
                {
                    WeaponPropertyKind.Float => $"Current: {_selectedProperty.Property.DisplayValue}. Enter a new number.",
                    WeaponPropertyKind.Integer => $"Current: {_selectedProperty.Property.DisplayValue}. Enter a new whole number.",
                    WeaponPropertyKind.Boolean => $"Current: {_selectedProperty.Property.DisplayValue}. Use true or false.",
                    _ => "Enter a new value.",
                }
            : "Read-only property. Choose a property marked EDIT.";
        var propertyNote = _selectedProperty.Property.Description;
        EditPropertyHint = string.IsNullOrWhiteSpace(propertyNote)
            ? editHint
            : $"{editHint} {propertyNote}";
        CanAddChange = editable;
        if (editable)
        {
            // Prefill the current value so one click on a property leads straight into editing.
            EditValue = _selectedProperty.Property.Kind == WeaponPropertyKind.Enum
                ? _selectedProperty.Property.DisplayValue
                : _selectedProperty.Property.RawValue;
            if (ModeIndex == 0 && _editedWeaponPreview is null && _editedTableProperties is null)
            {
                ModeIndex = 1;
            }
        }
        else
        {
            EditValue = string.Empty;
        }

        RaiseEditValueMode();
    }

    private void RaiseEditValueMode()
    {
        Raise(nameof(EditValueIsNumeric));
        Raise(nameof(EditValueNumberVisibility));
        Raise(nameof(EditValueTextVisibility));
    }

    private void RefreshFilterOptions()
    {
        var rarities = WeaponQuery.DistinctRarities(_allWeapons);
        var ammoTypes = WeaponQuery.DistinctAmmoTypes(_allWeapons);
        RarityOptions.Clear();
        RarityOptions.Add(AllRarities);
        foreach (var rarity in rarities)
        {
            RarityOptions.Add(rarity);
        }

        AmmoOptions.Clear();
        AmmoOptions.Add(AllAmmo);
        foreach (var ammo in ammoTypes)
        {
            AmmoOptions.Add(ammo);
        }

        if (!RarityOptions.Contains(_rarityFilter))
        {
            _rarityFilter = AllRarities;
            Raise(nameof(RarityFilter));
        }

        if (!AmmoOptions.Contains(_ammoFilter))
        {
            _ammoFilter = AllAmmo;
            Raise(nameof(AmmoFilter));
        }
    }

    private static ItemKind? KindForFilter(string filter)
    {
        if (string.IsNullOrWhiteSpace(filter) || string.Equals(filter, AllKinds, StringComparison.Ordinal))
        {
            return null;
        }

        var kind = ItemKindLabels.Parse(filter);
        return kind == ItemKind.Unknown ? null : kind;
    }

    /// <summary>
    /// Choosing a kind in the filter switches the focus when needed (for example Pickaxe opens the
    /// readable cosmetic focus, Unsupported opens all items), so a kind is never hidden by a dead-end filter.
    /// </summary>
    private void AlignFocusToKind(ItemKind? kind)
    {
        if (kind is null)
        {
            return;
        }

        var focus = ItemFocusLabels.FocusFor(kind.Value);
        var target = focus == ItemFocus.Other ? ItemFocusLabels.AllOption : ItemFocusLabels.Label(focus);
        if (!string.Equals(_focusFilter, target, StringComparison.Ordinal))
        {
            _focusFilter = target;
            Raise(nameof(FocusFilter));
        }
    }

    private void ApplyWeaponFilter()
    {
        var previousId = _selectedWeapon?.Id;
        var filtered = ItemInventory.Filter(
            _allWeapons,
            new ItemInventoryFilter
            {
                Search = SearchText,
                Kind = KindForFilter(_kindFilter),
                Focus = ItemFocusLabels.ParseFilter(_focusFilter),
                Rarity = _rarityFilter == AllRarities ? null : _rarityFilter,
                OnlyWithLinkedData = _onlyWithStats,
                OnlySupported = _onlySupported,
            });
        if (_ammoFilter != AllAmmo)
        {
            filtered = filtered
                .Where(item => string.Equals(item.AmmoName ?? item.AmmoText, _ammoFilter, StringComparison.OrdinalIgnoreCase))
                .ToList();
        }

        Weapons.Clear();
        foreach (var weapon in filtered)
        {
            Weapons.Add(new WeaponItemRow(weapon));
        }

        WeaponsSummary = $"{Weapons.Count} of {_allWeapons.Count} item(s)";
        InventorySummary =
            $"{Weapons.Count} shown of {_allWeapons.Count}  ·  {_allWeapons.Count(item => item.IsGameplayItem)} weapons & gameplay  ·  " +
            $"{_allWeapons.Count(item => item.IsCosmeticItem)} cosmetics (readable)  ·  " +
            $"{_allWeapons.Count(item => !item.Supported)} read-only  ·  " +
            $"{_allWeapons.Count(item => !string.IsNullOrWhiteSpace(item.ModelPath))} 3D  ·  " +
            $"{_allWeapons.Count(item => !string.IsNullOrWhiteSpace(item.IconPath))} icons";
        var nextSelection = previousId is null
            ? Weapons.FirstOrDefault()
            : Weapons.FirstOrDefault(row => string.Equals(row.Id, previousId, StringComparison.OrdinalIgnoreCase)) ?? Weapons.FirstOrDefault();
        _selectedWeapon = null;
        Raise(nameof(SelectedWeapon));
        SelectedWeapon = nextSelection;
        if (nextSelection is null)
        {
            _allProperties = [];
            Properties.Clear();
            PropertiesSummary = "0 of 0 properties";
            _selectedProperty = null;
            Raise(nameof(SelectedProperty));
            OnSelectedPropertyChanged();
            RefreshPropertyEmptyState();
            RefreshReplacementCandidates();
            RefreshWeaponDerived();
            RefreshModePreview();
        }

        RefreshEmptyStates();
    }

    private void RefreshReplacementCandidates()
    {
        var currentId = _selectedWeapon?.Id;
        var previousId = SelectedReplacement?.Id;
        ReplacementCandidates.Clear();
        var targetFocus = _selectedWeapon?.Record.Focus ?? ItemFocus.Gameplay;
        foreach (var weapon in _allWeapons.Where(weapon =>
                     weapon.Supported &&
                     weapon.Focus == targetFocus &&
                     !string.Equals(weapon.Id, currentId, StringComparison.OrdinalIgnoreCase)))
        {
            ReplacementCandidates.Add(new WeaponItemRow(weapon));
        }

        var next = previousId is null
            ? null
            : ReplacementCandidates.FirstOrDefault(row => string.Equals(row.Id, previousId, StringComparison.OrdinalIgnoreCase));
        _selectedReplacement = next;
        Raise(nameof(SelectedReplacement));
        RefreshModePreview();
    }

    private void RefreshModePreview()
    {
        DiffEntries.Clear();
        if (_selectedWeapon is null)
        {
            DiffSummary = "No changes yet.";
            Raise(nameof(DiffSummary));
            RefreshDiffEmptyState();
            RefreshNextStep();
            RaiseCanBuild();
            return;
        }

        if (ModeIndex == 0)
        {
            if (_editedWeaponPreview is not null || _editedTableProperties is not null)
            {
                try
                {
                    var tablePath = _editedTableProperties is not null ? EditedTablePath : null;
                    foreach (var change in WeaponModPlanner.PlanEditedAssetChanges(
                                 _selectedWeapon.Record, _editedWeaponPreview, _editedTableProperties, tablePath, MappingsPathOrNull()))
                    {
                        DiffEntries.Add(change);
                    }
                }
                catch (Exception exception)
                {
                    Log($"ERROR: UAssetGUI diff preview failed: {exception.Message}");
                }
            }
        }
        else if (ModeIndex == 1)
        {
            foreach (var change in PendingChanges)
            {
                DiffEntries.Add(change);
            }
        }
        else if (ModeIndex == 2)
        {
            if (SelectedReplacement is not null &&
                !string.Equals(SelectedReplacement.Id, _selectedWeapon.Id, StringComparison.OrdinalIgnoreCase))
            {
                try
                {
                    foreach (var change in WeaponModPlanner.PlanReplacementChanges(
                                 _selectedWeapon.Record, SelectedReplacement.Record, WeaponReplaceMode.ReplaceWithExisting))
                    {
                        DiffEntries.Add(change);
                    }
                }
                catch (Exception exception)
                {
                    Log($"ERROR: Replacement preview failed: {exception.Message}");
                }
            }
        }
        else if (ModeIndex == 3 && _customPreviewRecord is not null)
        {
            try
            {
                foreach (var change in WeaponModPlanner.PlanReplacementChanges(
                             _selectedWeapon.Record, _customPreviewRecord, WeaponReplaceMode.CustomAsset))
                {
                    DiffEntries.Add(change);
                }
            }
            catch (Exception exception)
            {
                Log($"ERROR: Custom asset preview failed: {exception.Message}");
            }
        }

        DiffSummary = DiffEntries.Count == 0
            ? ModeIndex switch
            {
                0 => "Choose an edited .uasset, edited DataTable and/or item JSON to preview old → new changes.",
                1 => "Select an editable property, enter a new value, and add it to the diff.",
                2 => "Choose another scanned supported item to preview the replacement diff.",
                _ => "Choose a custom .uasset to preview the replacement diff.",
            }
            : $"{DiffEntries.Count} change(s) previewed. Review old → new below before writing.";
        Raise(nameof(DiffSummary));
        RefreshDiffEmptyState();
        RefreshNextStep();
        RaiseCanBuild();
    }

    private void RefreshEmptyStates()
    {
        var empty = Weapons.Count == 0;
        InventoryListVisibility = empty ? Visibility.Collapsed : Visibility.Visible;
        InventoryEmptyVisibility = empty ? Visibility.Visible : Visibility.Collapsed;
        if (_scan is null)
        {
            InventoryEmptyTitle = "No item source loaded";
            InventoryEmptyText = "Scan an exported item folder or a single .uasset file to load weapons and gameplay items.";
        }
        else if (_allWeapons.Count == 0)
        {
            InventoryEmptyTitle = "No items found";
            InventoryEmptyText = "Open Source details to read the notes, then scan another export folder.";
        }
        else
        {
            InventoryEmptyTitle = "No matching items";
            InventoryEmptyText = "Clear the search or adjust focus, kind, rarity, ammo or support filters.";
        }
    }

    private void RefreshPropertyEmptyState()
    {
        var empty = Properties.Count == 0;
        PropertiesListVisibility = empty ? Visibility.Collapsed : Visibility.Visible;
        PropertiesEmptyVisibility = empty ? Visibility.Visible : Visibility.Collapsed;
        PropertiesEmptyText = _selectedWeapon is null
            ? "Select an item to read its properties."
            : _allProperties.Count == 0
                ? "This item has no readable properties."
                : "No properties match this search or role filter.";
    }

    private void RefreshDiffEmptyState()
    {
        var empty = DiffEntries.Count == 0;
        DiffEntriesVisibility = empty ? Visibility.Collapsed : Visibility.Visible;
        NoDiffVisibility = empty ? Visibility.Visible : Visibility.Collapsed;
    }

    private void RefreshNextStep()
    {
        var replacementReady = _selectedWeapon is not null &&
                               SelectedReplacement is not null &&
                               !string.Equals(SelectedReplacement.Id, _selectedWeapon.Id, StringComparison.OrdinalIgnoreCase);
        var step = ItemWorkflowAdvisor.Advise(
            hasSelection: _selectedWeapon is not null,
            supported: _selectedWeapon?.Record.Supported == true,
            isDeployed: _isDeployed,
            hasPackage: _lastResult is not null,
            hasDeployFolder: !string.IsNullOrWhiteSpace(PaksFolderPath),
            modeIndex: ModeIndex,
            hasEditedSource: _editedWeaponPreview is not null || _editedTableProperties is not null,
            hasPendingChange: PendingChanges.Count > 0,
            hasReplacement: replacementReady,
            hasCustomAsset: _customPreviewRecord is not null);
        NextStepTitle = step.Title;
        NextStepText = step.Text;
    }

    private void InvalidateBuildResult()
    {
        if (_lastResult is null)
        {
            return;
        }

        ApplyResult(null);
        Log("Previous build result cleared because an input changed. Build again before deploying.");
    }

    private void RaiseCanBuild() => RaiseBuildState();

    private void RaiseBuildState()
    {
        Raise(nameof(CanBuild));
        Raise(nameof(CanDeploy));
        Raise(nameof(IsPackageReady));
        Raise(nameof(CanPrimaryAction));
        Raise(nameof(PrimaryActionLabel));
    }

    private void SetStatus(string text, bool error = false, bool success = false)
    {
        _statusIsError = error;
        _statusIsSuccess = success && !error;
        StatusText = text;
        Raise(nameof(StatusBrush));
    }
}
