using System.Globalization;
using Microsoft.Data.Sqlite;
using OnyxStudio.Core.Models;

namespace OnyxStudio.Assets;

/// <summary>
/// Local SQLite catalog for imported assets. Every operation opens a short
/// connection; SQLite WAL mode keeps reads responsive during background imports.
/// </summary>
public sealed class AssetCatalog
{
    private const string SelectColumns = """
        id, file_name, original_path, format, size_bytes, sha256, imported_utc,
        kind, thumbnail_path, status, project_id, favorite, metadata_json,
        license, source, error, modified_utc
        """;

    private readonly string _connectionString;

    public AssetCatalog(string? databasePath = null)
    {
        DatabasePath = Path.GetFullPath(databasePath ?? Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "OnyxStudio",
            "catalog.db"));
        _connectionString = new SqliteConnectionStringBuilder
        {
            DataSource = DatabasePath,
            Mode = SqliteOpenMode.ReadWriteCreate,
            Cache = SqliteCacheMode.Shared,
        }.ToString();
    }

    public string DatabasePath { get; }

    public async Task InitializeAsync(CancellationToken cancellationToken = default)
    {
        var directory = Path.GetDirectoryName(DatabasePath);
        if (!string.IsNullOrWhiteSpace(directory))
        {
            Directory.CreateDirectory(directory);
        }

        await using var connection = await OpenAsync(cancellationToken);
        await using (var pragma = connection.CreateCommand())
        {
            pragma.CommandText = "PRAGMA journal_mode=WAL;";
            await pragma.ExecuteScalarAsync(cancellationToken);
        }

        await using var command = connection.CreateCommand();
        command.CommandText = """
            CREATE TABLE IF NOT EXISTS meta (
                key TEXT PRIMARY KEY,
                value TEXT NOT NULL
            );
            INSERT OR IGNORE INTO meta(key, value) VALUES ('schema_version', '1');

            CREATE TABLE IF NOT EXISTS projects (
                id TEXT PRIMARY KEY,
                name TEXT NOT NULL,
                path TEXT NOT NULL,
                created_utc TEXT NOT NULL,
                last_opened_utc TEXT NOT NULL
            );
            CREATE UNIQUE INDEX IF NOT EXISTS ux_projects_path ON projects(path COLLATE NOCASE);

            CREATE TABLE IF NOT EXISTS project_roots (
                id TEXT PRIMARY KEY,
                project_id TEXT NOT NULL,
                path TEXT NOT NULL,
                added_utc TEXT NOT NULL,
                FOREIGN KEY(project_id) REFERENCES projects(id) ON DELETE CASCADE
            );
            CREATE UNIQUE INDEX IF NOT EXISTS ux_project_roots ON project_roots(project_id, path COLLATE NOCASE);

            CREATE TABLE IF NOT EXISTS assets (
                id TEXT PRIMARY KEY,
                file_name TEXT NOT NULL,
                original_path TEXT NOT NULL,
                format TEXT NOT NULL,
                size_bytes INTEGER NOT NULL,
                sha256 TEXT NOT NULL,
                imported_utc TEXT NOT NULL,
                kind INTEGER NOT NULL,
                thumbnail_path TEXT,
                status INTEGER NOT NULL,
                project_id TEXT,
                favorite INTEGER NOT NULL DEFAULT 0,
                metadata_json TEXT,
                license TEXT,
                source TEXT,
                error TEXT,
                modified_utc TEXT
            );
            CREATE UNIQUE INDEX IF NOT EXISTS ux_assets_content ON assets(sha256, size_bytes);
            CREATE INDEX IF NOT EXISTS ix_assets_name ON assets(file_name COLLATE NOCASE);
            CREATE INDEX IF NOT EXISTS ix_assets_imported ON assets(imported_utc DESC);
            CREATE INDEX IF NOT EXISTS ix_assets_kind ON assets(kind);
            CREATE INDEX IF NOT EXISTS ix_assets_format ON assets(format);
            CREATE INDEX IF NOT EXISTS ix_assets_project ON assets(project_id);
            CREATE INDEX IF NOT EXISTS ix_assets_favorite ON assets(favorite);

            CREATE TABLE IF NOT EXISTS import_runs (
                id TEXT PRIMARY KEY,
                started_utc TEXT NOT NULL,
                finished_utc TEXT,
                status TEXT NOT NULL,
                total INTEGER NOT NULL,
                imported INTEGER NOT NULL,
                duplicates INTEGER NOT NULL,
                failed INTEGER NOT NULL,
                canceled INTEGER NOT NULL,
                source TEXT,
                message TEXT
            );
            CREATE INDEX IF NOT EXISTS ix_import_runs_started ON import_runs(started_utc DESC);
            """;
        await command.ExecuteNonQueryAsync(cancellationToken);
    }

    public async Task<AssetRecord?> FindByHashAsync(
        string sha256,
        long sizeBytes,
        CancellationToken cancellationToken = default)
    {
        await using var connection = await OpenAsync(cancellationToken);
        await using var command = connection.CreateCommand();
        command.CommandText = $"SELECT {SelectColumns} FROM assets WHERE sha256 = @sha256 AND size_bytes = @size LIMIT 1;";
        command.Parameters.AddWithValue("@sha256", sha256);
        command.Parameters.AddWithValue("@size", sizeBytes);
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        return await reader.ReadAsync(cancellationToken) ? ReadRecord(reader) : null;
    }

    public async Task<AssetRecord?> GetAsync(string id, CancellationToken cancellationToken = default)
    {
        await using var connection = await OpenAsync(cancellationToken);
        await using var command = connection.CreateCommand();
        command.CommandText = $"SELECT {SelectColumns} FROM assets WHERE id = @id LIMIT 1;";
        command.Parameters.AddWithValue("@id", id);
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        return await reader.ReadAsync(cancellationToken) ? ReadRecord(reader) : null;
    }

    public async Task<bool> AddAsync(AssetRecord asset, CancellationToken cancellationToken = default)
    {
        await using var connection = await OpenAsync(cancellationToken);
        await using var command = CreateInsertCommand(connection, asset);
        return await command.ExecuteNonQueryAsync(cancellationToken) > 0;
    }

    public async Task AddRangeAsync(
        IReadOnlyList<AssetRecord> assets,
        CancellationToken cancellationToken = default)
    {
        if (assets.Count == 0)
        {
            return;
        }

        await using var connection = await OpenAsync(cancellationToken);
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken);
        foreach (var asset in assets)
        {
            cancellationToken.ThrowIfCancellationRequested();
            await using var command = CreateInsertCommand(connection, asset);
            command.Transaction = (SqliteTransaction)transaction;
            await command.ExecuteNonQueryAsync(cancellationToken);
        }

        await transaction.CommitAsync(cancellationToken);
    }

    public async Task UpdateAsync(AssetRecord asset, CancellationToken cancellationToken = default)
    {
        await using var connection = await OpenAsync(cancellationToken);
        await using var command = connection.CreateCommand();
        command.CommandText = """
            UPDATE assets SET
                file_name = @file_name,
                original_path = @original_path,
                format = @format,
                size_bytes = @size_bytes,
                sha256 = @sha256,
                imported_utc = @imported_utc,
                kind = @kind,
                thumbnail_path = @thumbnail_path,
                status = @status,
                project_id = @project_id,
                favorite = @favorite,
                metadata_json = @metadata_json,
                license = @license,
                source = @source,
                error = @error,
                modified_utc = @modified_utc
            WHERE id = @id;
            """;
        AddAssetParameters(command, asset);
        await command.ExecuteNonQueryAsync(cancellationToken);
    }

    public async Task SetFavoriteAsync(string id, bool favorite, CancellationToken cancellationToken = default)
    {
        await using var connection = await OpenAsync(cancellationToken);
        await using var command = connection.CreateCommand();
        command.CommandText = "UPDATE assets SET favorite = @favorite WHERE id = @id;";
        command.Parameters.AddWithValue("@favorite", favorite ? 1 : 0);
        command.Parameters.AddWithValue("@id", id);
        await command.ExecuteNonQueryAsync(cancellationToken);
    }

    public async Task RemoveAsync(string id, CancellationToken cancellationToken = default)
    {
        await using var connection = await OpenAsync(cancellationToken);
        await using var command = connection.CreateCommand();
        command.CommandText = "DELETE FROM assets WHERE id = @id;";
        command.Parameters.AddWithValue("@id", id);
        await command.ExecuteNonQueryAsync(cancellationToken);
    }

    public async Task<AssetPage> QueryAsync(AssetQuery query, CancellationToken cancellationToken = default)
    {
        await using var connection = await OpenAsync(cancellationToken);
        var total = await CountCoreAsync(connection, query, cancellationToken);

        await using var command = connection.CreateCommand();
        var where = BuildWhere(command, query);
        var order = query.Sort switch
        {
            AssetSort.Name => "file_name COLLATE NOCASE",
            AssetSort.Size => "size_bytes",
            _ => "imported_utc",
        };
        var direction = query.Descending ? "DESC" : "ASC";
        command.CommandText = $"""
            SELECT {SelectColumns}
            FROM assets
            WHERE {where}
            ORDER BY {order} {direction}, id ASC
            LIMIT @limit OFFSET @offset;
            """;
        command.Parameters.AddWithValue("@limit", Math.Clamp(query.Limit, 1, 2000));
        command.Parameters.AddWithValue("@offset", Math.Max(0, query.Offset));

        var items = new List<AssetRecord>();
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        while (await reader.ReadAsync(cancellationToken))
        {
            items.Add(ReadRecord(reader));
        }

        return new AssetPage(items, total);
    }

    public async Task<int> CountAsync(AssetQuery query, CancellationToken cancellationToken = default)
    {
        await using var connection = await OpenAsync(cancellationToken);
        return await CountCoreAsync(connection, query, cancellationToken);
    }

    public async Task<IReadOnlyList<string>> GetFormatsAsync(CancellationToken cancellationToken = default)
    {
        await using var connection = await OpenAsync(cancellationToken);
        await using var command = connection.CreateCommand();
        command.CommandText = "SELECT DISTINCT format FROM assets ORDER BY format COLLATE NOCASE;";
        var formats = new List<string>();
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        while (await reader.ReadAsync(cancellationToken))
        {
            formats.Add(reader.GetString(0));
        }

        return formats;
    }

    public async Task<ProjectRecord> OpenProjectAsync(string path, CancellationToken cancellationToken = default)
    {
        var fullPath = Path.GetFullPath(path);
        if (!Directory.Exists(fullPath))
        {
            throw new DirectoryNotFoundException($"Project folder not found: {fullPath}");
        }

        await using var connection = await OpenAsync(cancellationToken);
        await using (var find = connection.CreateCommand())
        {
            find.CommandText = "SELECT id, name, path, created_utc, last_opened_utc FROM projects WHERE path = @path COLLATE NOCASE LIMIT 1;";
            find.Parameters.AddWithValue("@path", fullPath);
            await using var reader = await find.ExecuteReaderAsync(cancellationToken);
            if (await reader.ReadAsync(cancellationToken))
            {
                var existing = ReadProject(reader);
                await reader.DisposeAsync();
                await using var update = connection.CreateCommand();
                update.CommandText = "UPDATE projects SET last_opened_utc = @now WHERE id = @id;";
                update.Parameters.AddWithValue("@now", DateTimeOffset.UtcNow.ToString("O", CultureInfo.InvariantCulture));
                update.Parameters.AddWithValue("@id", existing.Id);
                await update.ExecuteNonQueryAsync(cancellationToken);
                return existing with { LastOpenedUtc = DateTimeOffset.UtcNow };
            }
        }

        var project = new ProjectRecord(
            Guid.NewGuid().ToString("N"),
            Path.GetFileName(fullPath.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)),
            fullPath,
            DateTimeOffset.UtcNow,
            DateTimeOffset.UtcNow);
        await using var insert = connection.CreateCommand();
        insert.CommandText = """
            INSERT INTO projects(id, name, path, created_utc, last_opened_utc)
            VALUES (@id, @name, @path, @created, @opened);
            """;
        insert.Parameters.AddWithValue("@id", project.Id);
        insert.Parameters.AddWithValue("@name", project.Name);
        insert.Parameters.AddWithValue("@path", project.Path);
        insert.Parameters.AddWithValue("@created", project.CreatedUtc.ToString("O", CultureInfo.InvariantCulture));
        insert.Parameters.AddWithValue("@opened", project.LastOpenedUtc.ToString("O", CultureInfo.InvariantCulture));
        await insert.ExecuteNonQueryAsync(cancellationToken);
        return project;
    }

    public async Task<ProjectRecord?> GetLastProjectAsync(CancellationToken cancellationToken = default)
    {
        await using var connection = await OpenAsync(cancellationToken);
        await using var command = connection.CreateCommand();
        command.CommandText = """
            SELECT id, name, path, created_utc, last_opened_utc
            FROM projects ORDER BY last_opened_utc DESC LIMIT 1;
            """;
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        return await reader.ReadAsync(cancellationToken) ? ReadProject(reader) : null;
    }

    public async Task<ProjectRoot> AddRootAsync(
        string projectId,
        string path,
        CancellationToken cancellationToken = default)
    {
        var fullPath = Path.GetFullPath(path);
        if (!Directory.Exists(fullPath))
        {
            throw new DirectoryNotFoundException($"Asset folder not found: {fullPath}");
        }

        await using var connection = await OpenAsync(cancellationToken);
        await using (var find = connection.CreateCommand())
        {
            find.CommandText = "SELECT id, project_id, path, added_utc FROM project_roots WHERE project_id = @project AND path = @path COLLATE NOCASE LIMIT 1;";
            find.Parameters.AddWithValue("@project", projectId);
            find.Parameters.AddWithValue("@path", fullPath);
            await using var reader = await find.ExecuteReaderAsync(cancellationToken);
            if (await reader.ReadAsync(cancellationToken))
            {
                return ReadRoot(reader);
            }
        }

        var root = new ProjectRoot(
            Guid.NewGuid().ToString("N"),
            projectId,
            fullPath,
            DateTimeOffset.UtcNow);
        await using var insert = connection.CreateCommand();
        insert.CommandText = """
            INSERT INTO project_roots(id, project_id, path, added_utc)
            VALUES (@id, @project, @path, @added);
            """;
        insert.Parameters.AddWithValue("@id", root.Id);
        insert.Parameters.AddWithValue("@project", root.ProjectId);
        insert.Parameters.AddWithValue("@path", root.Path);
        insert.Parameters.AddWithValue("@added", root.AddedUtc.ToString("O", CultureInfo.InvariantCulture));
        await insert.ExecuteNonQueryAsync(cancellationToken);
        return root;
    }

    public async Task<IReadOnlyList<ProjectRoot>> GetRootsAsync(
        string projectId,
        CancellationToken cancellationToken = default)
    {
        await using var connection = await OpenAsync(cancellationToken);
        await using var command = connection.CreateCommand();
        command.CommandText = """
            SELECT id, project_id, path, added_utc
            FROM project_roots WHERE project_id = @project ORDER BY path COLLATE NOCASE;
            """;
        command.Parameters.AddWithValue("@project", projectId);
        var roots = new List<ProjectRoot>();
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        while (await reader.ReadAsync(cancellationToken))
        {
            roots.Add(ReadRoot(reader));
        }

        return roots;
    }

    public async Task RemoveRootAsync(string rootId, CancellationToken cancellationToken = default)
    {
        await using var connection = await OpenAsync(cancellationToken);
        await using var command = connection.CreateCommand();
        command.CommandText = "DELETE FROM project_roots WHERE id = @id;";
        command.Parameters.AddWithValue("@id", rootId);
        await command.ExecuteNonQueryAsync(cancellationToken);
    }

    public async Task<ImportRun> StartImportRunAsync(
        string? source,
        int total,
        CancellationToken cancellationToken = default)
    {
        var run = new ImportRun(
            Guid.NewGuid().ToString("N"),
            DateTimeOffset.UtcNow,
            null,
            "running",
            total,
            0,
            0,
            0,
            0,
            source,
            null);
        await using var connection = await OpenAsync(cancellationToken);
        await using var command = connection.CreateCommand();
        command.CommandText = """
            INSERT INTO import_runs(id, started_utc, finished_utc, status, total, imported, duplicates, failed, canceled, source, message)
            VALUES (@id, @started, NULL, @status, @total, 0, 0, 0, 0, @source, NULL);
            """;
        command.Parameters.AddWithValue("@id", run.Id);
        command.Parameters.AddWithValue("@started", run.StartedUtc.ToString("O", CultureInfo.InvariantCulture));
        command.Parameters.AddWithValue("@status", run.Status);
        command.Parameters.AddWithValue("@total", run.Total);
        command.Parameters.AddWithValue("@source", (object?)source ?? DBNull.Value);
        await command.ExecuteNonQueryAsync(cancellationToken);
        return run;
    }

    public async Task FinishImportRunAsync(
        string runId,
        string status,
        int imported,
        int duplicates,
        int failed,
        int canceled,
        string? message,
        CancellationToken cancellationToken = default)
    {
        await using var connection = await OpenAsync(cancellationToken);
        await using var command = connection.CreateCommand();
        command.CommandText = """
            UPDATE import_runs SET
                finished_utc = @finished,
                status = @status,
                imported = @imported,
                duplicates = @duplicates,
                failed = @failed,
                canceled = @canceled,
                message = @message
            WHERE id = @id;
            """;
        command.Parameters.AddWithValue("@finished", DateTimeOffset.UtcNow.ToString("O", CultureInfo.InvariantCulture));
        command.Parameters.AddWithValue("@status", status);
        command.Parameters.AddWithValue("@imported", imported);
        command.Parameters.AddWithValue("@duplicates", duplicates);
        command.Parameters.AddWithValue("@failed", failed);
        command.Parameters.AddWithValue("@canceled", canceled);
        command.Parameters.AddWithValue("@message", (object?)message ?? DBNull.Value);
        command.Parameters.AddWithValue("@id", runId);
        await command.ExecuteNonQueryAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<ImportRun>> GetImportRunsAsync(
        int limit = 10,
        CancellationToken cancellationToken = default)
    {
        await using var connection = await OpenAsync(cancellationToken);
        await using var command = connection.CreateCommand();
        command.CommandText = """
            SELECT id, started_utc, finished_utc, status, total, imported, duplicates, failed, canceled, source, message
            FROM import_runs ORDER BY started_utc DESC LIMIT @limit;
            """;
        command.Parameters.AddWithValue("@limit", Math.Clamp(limit, 1, 100));
        var runs = new List<ImportRun>();
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        while (await reader.ReadAsync(cancellationToken))
        {
            runs.Add(new ImportRun(
                reader.GetString(0),
                ParseDate(reader.GetString(1)),
                reader.IsDBNull(2) ? null : ParseDate(reader.GetString(2)),
                reader.GetString(3),
                reader.GetInt32(4),
                reader.GetInt32(5),
                reader.GetInt32(6),
                reader.GetInt32(7),
                reader.GetInt32(8),
                reader.IsDBNull(9) ? null : reader.GetString(9),
                reader.IsDBNull(10) ? null : reader.GetString(10)));
        }

        return runs;
    }

    private async Task<int> CountCoreAsync(
        SqliteConnection connection,
        AssetQuery query,
        CancellationToken cancellationToken)
    {
        await using var command = connection.CreateCommand();
        var where = BuildWhere(command, query);
        command.CommandText = $"SELECT COUNT(*) FROM assets WHERE {where};";
        var value = await command.ExecuteScalarAsync(cancellationToken);
        return Convert.ToInt32(value, CultureInfo.InvariantCulture);
    }

    private static string BuildWhere(SqliteCommand command, AssetQuery query)
    {
        var clauses = new List<string> { "1 = 1" };
        if (!string.IsNullOrWhiteSpace(query.Search))
        {
            clauses.Add("(file_name LIKE @search ESCAPE '\\' OR original_path LIKE @search ESCAPE '\\' OR metadata_json LIKE @search ESCAPE '\\')");
            command.Parameters.AddWithValue("@search", $"%{EscapeLike(query.Search.Trim())}%");
        }

        if (query.Kind.HasValue)
        {
            clauses.Add("kind = @kind");
            command.Parameters.AddWithValue("@kind", (int)query.Kind.Value);
        }

        if (!string.IsNullOrWhiteSpace(query.Format))
        {
            clauses.Add("format = @format COLLATE NOCASE");
            command.Parameters.AddWithValue("@format", query.Format.Trim().TrimStart('.'));
        }

        if (!string.IsNullOrWhiteSpace(query.ProjectId))
        {
            clauses.Add("project_id = @project");
            command.Parameters.AddWithValue("@project", query.ProjectId);
        }

        if (!string.IsNullOrWhiteSpace(query.PathPrefix))
        {
            var prefix = query.PathPrefix.TrimEnd('\\', '/') + Path.DirectorySeparatorChar;
            clauses.Add("original_path LIKE @pathPrefix ESCAPE '\\'");
            command.Parameters.AddWithValue("@pathPrefix", $"{EscapeLike(prefix)}%");
        }

        if (query.FavoritesOnly)
        {
            clauses.Add("favorite = 1");
        }

        if (query.RecentOnly)
        {
            clauses.Add("imported_utc >= @recentCutoff");
            command.Parameters.AddWithValue(
                "@recentCutoff",
                DateTimeOffset.UtcNow.AddDays(-30).ToString("O", CultureInfo.InvariantCulture));
        }

        return string.Join(" AND ", clauses);
    }

    private static SqliteCommand CreateInsertCommand(SqliteConnection connection, AssetRecord asset)
    {
        var command = connection.CreateCommand();
        command.CommandText = """
            INSERT OR IGNORE INTO assets(
                id, file_name, original_path, format, size_bytes, sha256, imported_utc,
                kind, thumbnail_path, status, project_id, favorite, metadata_json,
                license, source, error, modified_utc)
            VALUES (
                @id, @file_name, @original_path, @format, @size_bytes, @sha256, @imported_utc,
                @kind, @thumbnail_path, @status, @project_id, @favorite, @metadata_json,
                @license, @source, @error, @modified_utc);
            """;
        AddAssetParameters(command, asset);
        return command;
    }

    private static void AddAssetParameters(SqliteCommand command, AssetRecord asset)
    {
        command.Parameters.AddWithValue("@id", asset.Id);
        command.Parameters.AddWithValue("@file_name", asset.FileName);
        command.Parameters.AddWithValue("@original_path", asset.OriginalPath);
        command.Parameters.AddWithValue("@format", asset.Format);
        command.Parameters.AddWithValue("@size_bytes", asset.SizeBytes);
        command.Parameters.AddWithValue("@sha256", asset.Sha256);
        command.Parameters.AddWithValue("@imported_utc", asset.ImportedUtc.ToString("O", CultureInfo.InvariantCulture));
        command.Parameters.AddWithValue("@kind", (int)asset.Kind);
        command.Parameters.AddWithValue("@thumbnail_path", (object?)asset.ThumbnailPath ?? DBNull.Value);
        command.Parameters.AddWithValue("@status", (int)asset.Status);
        command.Parameters.AddWithValue("@project_id", (object?)asset.ProjectId ?? DBNull.Value);
        command.Parameters.AddWithValue("@favorite", asset.Favorite ? 1 : 0);
        command.Parameters.AddWithValue("@metadata_json", (object?)asset.MetadataJson ?? DBNull.Value);
        command.Parameters.AddWithValue("@license", (object?)asset.License ?? DBNull.Value);
        command.Parameters.AddWithValue("@source", (object?)asset.Source ?? DBNull.Value);
        command.Parameters.AddWithValue("@error", (object?)asset.Error ?? DBNull.Value);
        command.Parameters.AddWithValue(
            "@modified_utc",
            asset.ModifiedUtc.HasValue
                ? asset.ModifiedUtc.Value.ToString("O", CultureInfo.InvariantCulture)
                : DBNull.Value);
    }

    private static AssetRecord ReadRecord(SqliteDataReader reader) =>
        new(
            reader.GetString(0),
            reader.GetString(1),
            reader.GetString(2),
            reader.GetString(3),
            reader.GetInt64(4),
            reader.GetString(5),
            ParseDate(reader.GetString(6)),
            (AssetKind)reader.GetInt32(7),
            reader.IsDBNull(8) ? null : reader.GetString(8),
            (AssetStatus)reader.GetInt32(9),
            reader.IsDBNull(10) ? null : reader.GetString(10),
            reader.GetInt32(11) != 0,
            reader.IsDBNull(12) ? null : reader.GetString(12),
            reader.IsDBNull(13) ? null : reader.GetString(13),
            reader.IsDBNull(14) ? null : reader.GetString(14),
            reader.IsDBNull(15) ? null : reader.GetString(15),
            reader.IsDBNull(16) ? null : ParseDate(reader.GetString(16)));

    private static ProjectRecord ReadProject(SqliteDataReader reader) =>
        new(
            reader.GetString(0),
            reader.GetString(1),
            reader.GetString(2),
            ParseDate(reader.GetString(3)),
            ParseDate(reader.GetString(4)));

    private static ProjectRoot ReadRoot(SqliteDataReader reader) =>
        new(
            reader.GetString(0),
            reader.GetString(1),
            reader.GetString(2),
            ParseDate(reader.GetString(3)));

    private static DateTimeOffset ParseDate(string value) =>
        DateTimeOffset.Parse(value, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind);

    private static string EscapeLike(string value) =>
        value.Replace("\\", "\\\\", StringComparison.Ordinal)
            .Replace("%", "\\%", StringComparison.Ordinal)
            .Replace("_", "\\_", StringComparison.Ordinal);

    private async Task<SqliteConnection> OpenAsync(CancellationToken cancellationToken)
    {
        var connection = new SqliteConnection(_connectionString);
        await connection.OpenAsync(cancellationToken);
        await using var command = connection.CreateCommand();
        command.CommandText = "PRAGMA foreign_keys=ON; PRAGMA busy_timeout=5000;";
        await command.ExecuteNonQueryAsync(cancellationToken);
        return connection;
    }
}
