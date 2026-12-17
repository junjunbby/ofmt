using Ofmt.Weapons.Models;
using UAssetAPI.UnrealTypes;

namespace Ofmt.Weapons.Services;

/// <summary>
/// Shows any DataTable as a grid and edits single cells through the verified UAssetWorkbench
/// SetValue path (read-back after every write). Saves a copy; the source asset stays untouched.
/// </summary>
public sealed class DataTableGridEditor
{
    private readonly UAssetWorkbench _workbench;
    private readonly string? _mappingsPath;
    private readonly Dictionary<(string Row, string Column), string> _editedCells = new();

    private DataTableGridEditor(UAssetWorkbench workbench, DataTableGrid grid, string? mappingsPath)
    {
        _workbench = workbench;
        _mappingsPath = mappingsPath;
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

        var resolvedMappings = string.IsNullOrWhiteSpace(mappingsPath) ? null : Path.GetFullPath(mappingsPath.Trim().Trim('"'));
        var workbench = UAssetWorkbench.Open(full, EngineVersion.UNKNOWN, resolvedMappings);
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
        return new DataTableGridEditor(workbench, grid, resolvedMappings);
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
        // Use the canonical value read back from the edited asset (for example enum values,
        // normalized numbers or object indices) so the grid and final save verification use
        // exactly what the asset contains, not the raw user input.
        var canonical = newValue ?? string.Empty;
        var refreshed = _workbench.ReadDataTableDocument(Grid.ExportIndex);
        var refreshedRow = refreshed.Rows.FirstOrDefault(candidate => candidate.Name.Equals(row.Name, StringComparison.OrdinalIgnoreCase));
        if (refreshedRow is not null && refreshedRow.Values.TryGetValue(actualColumn, out var readBack))
        {
            canonical = readBack;
        }

        updatedCells[actualColumn] = canonical;
        var updatedRows = Grid.Rows
            .Select(candidate => candidate.Name.Equals(row.Name, StringComparison.OrdinalIgnoreCase)
                ? new DataTableGridRow(candidate.Name, updatedCells)
                : candidate)
            .ToList();
        Grid = Grid with { Rows = updatedRows };
        _editedCells[(row.Name, actualColumn)] = canonical;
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
        var reopened = Open(saved.OutputAssetPath, _mappingsPath, Grid.ExportIndex);
        if (reopened.Grid.Rows.Count != Grid.Rows.Count || reopened.Grid.Columns.Count != Grid.Columns.Count)
        {
            throw new InvalidDataException($"DataTable read-back shape differs ({reopened.Grid.Rows.Count}x{reopened.Grid.Columns.Count} vs {Grid.Rows.Count}x{Grid.Columns.Count}).");
        }

        foreach (var edit in _editedCells)
        {
            var actualRow = reopened.Grid.Rows.FirstOrDefault(row => row.Name.Equals(edit.Key.Row, StringComparison.OrdinalIgnoreCase))
                ?? throw new InvalidDataException($"DataTable read-back is missing row '{edit.Key.Row}'.");
            actualRow.Cells.TryGetValue(edit.Key.Column, out var readBack);
            if (!CellMatches(edit.Value, readBack))
            {
                throw new InvalidDataException($"DataTable read-back mismatch for {edit.Key.Row}.{edit.Key.Column}: '{readBack}' vs '{edit.Value}'.");
            }
        }

        verification.Add($"Read-back verified: {reopened.Grid.Rows.Count} row(s) x {reopened.Grid.Columns.Count} column(s), {_editedCells.Count} edited cell(s).");
        return new DataTableGridSaveResult(saved.OutputAssetPath, verification,
            $"Saved DataTable copy '{Path.GetFileName(saved.OutputAssetPath)}' ({Grid.Rows.Count} row(s), {Grid.Columns.Count} column(s)). Original untouched.");
    }

    private static bool CellMatches(string expected, string? actual)
    {
        if (string.Equals(expected, actual, StringComparison.Ordinal))
        {
            return true;
        }

        if (double.TryParse(expected, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var expectedNumber) &&
            double.TryParse(actual, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var actualNumber))
        {
            return Math.Abs(expectedNumber - actualNumber) <= 1e-6;
        }

        return false;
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
