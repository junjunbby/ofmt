using OnyxStudio.Weapons.Models;
using UAssetAPI.UnrealTypes;

namespace OnyxStudio.Weapons.Services;

/// <summary>
/// Shows any DataTable as a grid and edits single cells through the verified UAssetWorkbench
/// SetValue path (read-back after every write). Saves a copy; the source asset stays untouched.
/// </summary>
public sealed class DataTableGridEditor
{
    private readonly UAssetWorkbench _workbench;

    private DataTableGridEditor(UAssetWorkbench workbench, DataTableGrid grid)
    {
        _workbench = workbench;
        Grid = grid;
    }

    public DataTableGrid Grid { get; private set; }

    public static DataTableGridEditor Open(string assetPath, string? mappingsPath = null, int exportIndex = 0)
    {
        if (string.IsNullOrWhiteSpace(assetPath))
        {
            throw new ArgumentException("Choose a DataTable .uasset file.", nameof(assetPath));
        }

        var full = Path.GetFullPath(assetPath.Trim().Trim('"'));
        if (!File.Exists(full))
        {
            throw new FileNotFoundException($"DataTable asset not found: {full}", full);
        }

        var workbench = UAssetWorkbench.Open(full, EngineVersion.UNKNOWN, string.IsNullOrWhiteSpace(mappingsPath) ? null : mappingsPath.Trim().Trim('"'));
        if (exportIndex < 0 || exportIndex >= workbench.ExportCount)
        {
            throw new InvalidOperationException($"Export index {exportIndex} is outside '{Path.GetFileName(full)}' ({workbench.ExportCount} export(s)).");
        }

        var document = workbench.ReadDataTableDocument(exportIndex);
        var columns = document.Columns.Select(column => column.Name).ToList();
        var rows = document.Rows
            .Select(row => new DataTableGridRow(row.Name, new Dictionary<string, string>(row.Values, StringComparer.Ordinal)))
            .ToList();
        var grid = new DataTableGrid(full, exportIndex, document.RowStruct, columns, rows);
        return new DataTableGridEditor(workbench, grid);
    }

    public string SetCell(string rowName, string column, string newValue)
    {
        if (string.IsNullOrWhiteSpace(rowName) || string.IsNullOrWhiteSpace(column))
        {
            throw new InvalidOperationException("Choose a row and a column to edit.");
        }

        var row = Grid.Rows.FirstOrDefault(candidate => candidate.Name.Equals(rowName.Trim(), StringComparison.OrdinalIgnoreCase))
            ?? throw new InvalidOperationException($"Row '{rowName}' was not found in {Path.GetFileName(Grid.SourcePath)}.");
        if (!Grid.Columns.Any(candidate => candidate.Equals(column.Trim(), StringComparison.OrdinalIgnoreCase)))
        {
            throw new InvalidOperationException($"Column '{column}' was not found. Available: {string.Join(", ", Grid.Columns)}.");
        }

        var rowNode = _workbench.BuildExportTree(Grid.ExportIndex)
            .FirstOrDefault(node => node.ValueKind == UAssetValueKinds.Row && node.Name.Equals(row.Name, StringComparison.OrdinalIgnoreCase))
            ?? throw new InvalidOperationException($"Row '{row.Name}' is missing in the DataTable tree.");
        var cellNode = rowNode.Children.FirstOrDefault(node => node.Name.Equals(column.Trim(), StringComparison.OrdinalIgnoreCase))
            ?? throw new InvalidOperationException($"Column '{column}' is missing in row '{row.Name}'.");
        var summary = _workbench.SetValue(Grid.ExportIndex, cellNode.Path, newValue ?? string.Empty);
        var updatedCells = new Dictionary<string, string>(row.Cells, StringComparer.Ordinal);
        var actualColumn = Grid.Columns.First(candidate => candidate.Equals(column.Trim(), StringComparison.OrdinalIgnoreCase));
        updatedCells[actualColumn] = newValue ?? string.Empty;
        var updatedRows = Grid.Rows
            .Select(candidate => candidate.Name.Equals(row.Name, StringComparison.OrdinalIgnoreCase)
                ? new DataTableGridRow(candidate.Name, updatedCells)
                : candidate)
            .ToList();
        Grid = Grid with { Rows = updatedRows };
        return summary;
    }

    public DataTableGridSaveResult Save(string outputPath, bool splitExports = true, bool overwrite = false)
    {
        if (string.IsNullOrWhiteSpace(outputPath))
        {
            throw new ArgumentException("Choose an output .uasset path.", nameof(outputPath));
        }

        var saved = _workbench.SaveBinary(outputPath, splitExports, overwrite);
        var verification = new List<string>
        {
            saved.Summary,
            $"SHA-256: {saved.Sha256}",
        };
        var reopened = Open(saved.OutputAssetPath, mappingsPath: null, exportIndex: Grid.ExportIndex);
        if (reopened.Grid.Rows.Count != Grid.Rows.Count)
        {
            throw new InvalidDataException($"DataTable read-back row count differs ({reopened.Grid.Rows.Count} vs {Grid.Rows.Count}).");
        }

        verification.Add($"Read-back verified: {reopened.Grid.Rows.Count} row(s) x {reopened.Grid.Columns.Count} column(s).");
        return new DataTableGridSaveResult(saved.OutputAssetPath, verification,
            $"Saved DataTable copy '{Path.GetFileName(saved.OutputAssetPath)}' ({Grid.Rows.Count} row(s), {Grid.Columns.Count} column(s)). Original untouched.");
    }

    public static DataTableGridSaveResult EditCell(
        string inputPath,
        string outputPath,
        string rowName,
        string column,
        string newValue,
        string? mappingsPath = null,
        bool splitExports = true,
        bool overwrite = false)
    {
        var editor = Open(inputPath, mappingsPath);
        editor.SetCell(rowName, column, newValue);
        return editor.Save(outputPath, splitExports, overwrite);
    }
}
