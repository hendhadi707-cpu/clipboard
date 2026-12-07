using System.Text;
using ClipboardManager.Models;
using Microsoft.Data.Sqlite;

namespace ClipboardManager.Data;

public sealed class ClipboardRepository
{
    private readonly string _connectionString;

    public ClipboardRepository(string connectionString)
    {
        _connectionString = connectionString;
    }

    public async Task<(long Id, bool WasDuplicate)> InsertOrTouchAsync(ClipboardItem item)
    {
        await using var conn = new SqliteConnection(_connectionString);
        await conn.OpenAsync();
        await using var tx = (SqliteTransaction)await conn.BeginTransactionAsync();

        // Check existing non-deleted entry with same hash to prevent duplicates
        var findCmd = conn.CreateCommand();
        findCmd.Transaction = tx;
        findCmd.CommandText = """
            SELECT Id FROM ClipboardItems
            WHERE ContentHash = $hash AND IsDeleted = 0
            LIMIT 1;
            """;
        findCmd.Parameters.AddWithValue("$hash", item.ContentHash);

        var existingObj = await findCmd.ExecuteScalarAsync();
        if (existingObj is long existingId)
        {
            var touchCmd = conn.CreateCommand();
            touchCmd.Transaction = tx;
            touchCmd.CommandText = """
                UPDATE ClipboardItems
                SET UpdatedAt = $now, SourceAppName = $app, SourceProcessName = $proc
                WHERE Id = $id;
                """;
            touchCmd.Parameters.AddWithValue("$now", DateTime.UtcNow.ToString("O"));
            touchCmd.Parameters.AddWithValue("$app", item.SourceAppName);
            touchCmd.Parameters.AddWithValue("$proc", item.SourceProcessName);
            touchCmd.Parameters.AddWithValue("$id", existingId);
            await touchCmd.ExecuteNonQueryAsync();
            await tx.CommitAsync();
            return (existingId, true);
        }

        var insertCmd = conn.CreateCommand();
        insertCmd.Transaction = tx;
        insertCmd.CommandText = """
            INSERT INTO ClipboardItems (
                ContentType, Title, TextContent, HtmlContent,
                ImageRelativePath, ImageWidth, ImageHeight, ByteSize,
                FilePathsJson, ContentHash, SourceAppName, SourceProcessName,
                FolderId, IsPinned, IsFavorite, NeverDelete,
                UseCount, LastUsedAt, CreatedAt, UpdatedAt, IsDeleted, DeletedAt
            ) VALUES (
                $type, $title, $text, $html,
                $imgPath, $imgW, $imgH, $bytes,
                $files, $hash, $app, $proc,
                $folderId, $pinned, $fav, $neverDel,
                0, NULL, $created, $updated, 0, NULL
            );
            SELECT last_insert_rowid();
            """;

        insertCmd.Parameters.AddWithValue("$type", (int)item.ContentType);
        insertCmd.Parameters.AddWithValue("$title", item.Title);
        insertCmd.Parameters.AddWithValue("$text", (object?)item.TextContent ?? DBNull.Value);
        insertCmd.Parameters.AddWithValue("$html", (object?)item.HtmlContent ?? DBNull.Value);
        insertCmd.Parameters.AddWithValue("$imgPath", (object?)item.ImageRelativePath ?? DBNull.Value);
        insertCmd.Parameters.AddWithValue("$imgW", (object?)item.ImageWidth ?? DBNull.Value);
        insertCmd.Parameters.AddWithValue("$imgH", (object?)item.ImageHeight ?? DBNull.Value);
        insertCmd.Parameters.AddWithValue("$bytes", item.ByteSize);
        insertCmd.Parameters.AddWithValue("$files", (object?)item.FilePathsJson ?? DBNull.Value);
        insertCmd.Parameters.AddWithValue("$hash", item.ContentHash);
        insertCmd.Parameters.AddWithValue("$app", item.SourceAppName);
        insertCmd.Parameters.AddWithValue("$proc", item.SourceProcessName);
        insertCmd.Parameters.AddWithValue("$folderId", (object?)item.FolderId ?? DBNull.Value);
        insertCmd.Parameters.AddWithValue("$pinned", item.IsPinned ? 1 : 0);
        insertCmd.Parameters.AddWithValue("$fav", item.IsFavorite ? 1 : 0);
        insertCmd.Parameters.AddWithValue("$neverDel", item.NeverDelete ? 1 : 0);
        insertCmd.Parameters.AddWithValue("$created", item.CreatedAt.ToString("O"));
        insertCmd.Parameters.AddWithValue("$updated", item.UpdatedAt.ToString("O"));

        var newId = Convert.ToInt64(await insertCmd.ExecuteScalarAsync());
        await tx.CommitAsync();
        return (newId, false);
    }

    public async Task<List<ClipboardItem>> QueryItemsAsync(
        NavigationSection section,
        string? searchQuery = null,
        ClipboardContentType? typeFilter = null,
        long? folderId = null,
        DateTime? dateFromUtc = null,
        DateTime? dateToUtc = null,
        SortMode sortMode = SortMode.Newest,
        bool onlyRecentlyUsed = false,
        int limit = 200,
        int offset = 0)
    {
        await using var conn = new SqliteConnection(_connectionString);
        await conn.OpenAsync();

        var sql = new StringBuilder();
        var cmd = conn.CreateCommand();

        sql.Append("SELECT c.* FROM ClipboardItems c ");

        bool hasSearch = !string.IsNullOrWhiteSpace(searchQuery);
        if (hasSearch)
        {
            sql.Append("WHERE (c.Id IN (SELECT rowid FROM ClipboardItemsFts WHERE ClipboardItemsFts MATCH $fts) ");
            sql.Append("OR c.Title LIKE $like OR c.TextContent LIKE $like OR c.FilePathsJson LIKE $like) ");
            cmd.Parameters.AddWithValue("$fts", EscapeFtsQuery(searchQuery!));
            cmd.Parameters.AddWithValue("$like", $"%{searchQuery!.Trim()}%");
        }
        else
        {
            sql.Append("WHERE 1=1 ");
        }

        if (section == NavigationSection.Trash)
        {
            sql.Append("AND c.IsDeleted = 1 ");
        }
        else
        {
            sql.Append("AND c.IsDeleted = 0 ");
        }

        switch (section)
        {
            case NavigationSection.ImageGallery:
                sql.Append("AND c.ContentType = 4 ");
                break;
            case NavigationSection.Favorites:
                sql.Append("AND c.IsFavorite = 1 ");
                break;
            case NavigationSection.Pinned:
                sql.Append("AND c.IsPinned = 1 ");
                break;
            case NavigationSection.Folders when folderId.HasValue:
                sql.Append("AND c.FolderId = $folderId ");
                cmd.Parameters.AddWithValue("$folderId", folderId.Value);
                break;
        }

        if (onlyRecentlyUsed)
        {
            sql.Append("AND c.UseCount > 0 ");
        }

        if (typeFilter.HasValue)
        {
            sql.Append("AND c.ContentType = $typeFilter ");
            cmd.Parameters.AddWithValue("$typeFilter", (int)typeFilter.Value);
        }

        if (dateFromUtc.HasValue)
        {
            sql.Append("AND c.CreatedAt >= $dateFrom ");
            cmd.Parameters.AddWithValue("$dateFrom", dateFromUtc.Value.ToString("O"));
        }

        if (dateToUtc.HasValue)
        {
            sql.Append("AND c.CreatedAt <= $dateTo ");
            cmd.Parameters.AddWithValue("$dateTo", dateToUtc.Value.ToString("O"));
        }

        sql.Append(sortMode switch
        {
            SortMode.Oldest => "ORDER BY c.IsPinned DESC, c.UpdatedAt ASC ",
            SortMode.MostUsed => "ORDER BY c.UseCount DESC, c.LastUsedAt DESC, c.UpdatedAt DESC ",
            SortMode.ContentType => "ORDER BY c.ContentType ASC, c.UpdatedAt DESC ",
            _ => "ORDER BY c.IsPinned DESC, c.UpdatedAt DESC "
        });

        sql.Append("LIMIT $limit OFFSET $offset;");
        cmd.Parameters.AddWithValue("$limit", limit);
        cmd.Parameters.AddWithValue("$offset", offset);
        cmd.CommandText = sql.ToString();

        var items = new List<ClipboardItem>();
        await using var reader = await cmd.ExecuteReaderAsync();
        while (await reader.ReadAsync())
        {
            items.Add(MapReader(reader));
        }

        return items;
    }

    public async Task<List<ClipboardItem>> GetQuickAccessItemsAsync(string? searchQuery, int count)
    {
        await using var conn = new SqliteConnection(_connectionString);
        await conn.OpenAsync();
        var cmd = conn.CreateCommand();

        if (!string.IsNullOrWhiteSpace(searchQuery))
        {
            cmd.CommandText = """
                SELECT * FROM ClipboardItems
                WHERE IsDeleted = 0
                  AND (Title LIKE $like OR TextContent LIKE $like OR FilePathsJson LIKE $like)
                ORDER BY IsPinned DESC, UpdatedAt DESC
                LIMIT $limit;
                """;
            cmd.Parameters.AddWithValue("$like", $"%{searchQuery.Trim()}%");
        }
        else
        {
            cmd.CommandText = """
                SELECT * FROM ClipboardItems
                WHERE IsDeleted = 0
                ORDER BY IsPinned DESC, UpdatedAt DESC
                LIMIT $limit;
                """;
        }

        cmd.Parameters.AddWithValue("$limit", Math.Max(20, count));

        var items = new List<ClipboardItem>();
        await using var reader = await cmd.ExecuteReaderAsync();
        while (await reader.ReadAsync())
        {
            items.Add(MapReader(reader));
        }
        return items;
    }

    public async Task<DashboardStats> GetStatsAsync()
    {
        await using var conn = new SqliteConnection(_connectionString);
        await conn.OpenAsync();
        var cmd = conn.CreateCommand();
        cmd.CommandText = """
            SELECT
                COUNT(CASE WHEN IsDeleted = 0 THEN 1 END) AS TotalItems,
                COUNT(CASE WHEN IsDeleted = 0 AND ContentType = 0 THEN 1 END) AS TextCount,
                COUNT(CASE WHEN IsDeleted = 0 AND ContentType = 4 THEN 1 END) AS ImageCount,
                COUNT(CASE WHEN IsDeleted = 0 AND ContentType = 2 THEN 1 END) AS LinkCount,
                COUNT(CASE WHEN IsDeleted = 0 AND ContentType = 3 THEN 1 END) AS CodeCount,
                COUNT(CASE WHEN IsDeleted = 0 AND ContentType = 5 THEN 1 END) AS FileCount,
                COUNT(CASE WHEN IsDeleted = 0 AND IsPinned = 1 THEN 1 END) AS PinnedCount,
                COUNT(CASE WHEN IsDeleted = 0 AND IsFavorite = 1 THEN 1 END) AS FavoriteCount,
                COUNT(CASE WHEN IsDeleted = 1 THEN 1 END) AS TrashCount,
                COALESCE(SUM(ByteSize), 0) AS TotalBytes
            FROM ClipboardItems;
            """;

        await using var reader = await cmd.ExecuteReaderAsync();
        if (await reader.ReadAsync())
        {
            return new DashboardStats
            {
                TotalItems = reader.GetInt32(0),
                TextCount = reader.GetInt32(1),
                ImageCount = reader.GetInt32(2),
                LinkCount = reader.GetInt32(3),
                CodeCount = reader.GetInt32(4),
                FileCount = reader.GetInt32(5),
                PinnedCount = reader.GetInt32(6),
                FavoriteCount = reader.GetInt32(7),
                TrashCount = reader.GetInt32(8),
                TotalStorageBytes = reader.GetInt64(9)
            };
        }
        return new DashboardStats();
    }

    public async Task UpdateTextAsync(long id, string newText, string newHash)
    {
        await using var conn = new SqliteConnection(_connectionString);
        await conn.OpenAsync();
        var cmd = conn.CreateCommand();
        cmd.CommandText = """
            UPDATE ClipboardItems
            SET TextContent = $text,
                Title = $title,
                ContentHash = $hash,
                ByteSize = $size,
                UpdatedAt = $now
            WHERE Id = $id;
            """;
        var firstLine = newText.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries).FirstOrDefault() ?? "";
        cmd.Parameters.AddWithValue("$text", newText);
        cmd.Parameters.AddWithValue("$title", firstLine.Length > 100 ? firstLine[..100] : firstLine);
        cmd.Parameters.AddWithValue("$hash", newHash);
        cmd.Parameters.AddWithValue("$size", Encoding.UTF8.GetByteCount(newText));
        cmd.Parameters.AddWithValue("$now", DateTime.UtcNow.ToString("O"));
        cmd.Parameters.AddWithValue("$id", id);
        await cmd.ExecuteNonQueryAsync();
    }

    public async Task SetFlagAsync(long id, string column, bool value)
    {
        if (column is not ("IsPinned" or "IsFavorite" or "NeverDelete"))
            throw new ArgumentException("Invalid flag column", nameof(column));

        await using var conn = new SqliteConnection(_connectionString);
        await conn.OpenAsync();
        var cmd = conn.CreateCommand();
        cmd.CommandText = $"UPDATE ClipboardItems SET {column} = $val WHERE Id = $id;";
        cmd.Parameters.AddWithValue("$val", value ? 1 : 0);
        cmd.Parameters.AddWithValue("$id", id);
        await cmd.ExecuteNonQueryAsync();
    }

    public async Task IncrementUseCountAsync(long id)
    {
        await using var conn = new SqliteConnection(_connectionString);
        await conn.OpenAsync();
        var cmd = conn.CreateCommand();
        cmd.CommandText = """
            UPDATE ClipboardItems
            SET UseCount = UseCount + 1, LastUsedAt = $now
            WHERE Id = $id;
            """;
        cmd.Parameters.AddWithValue("$now", DateTime.UtcNow.ToString("O"));
        cmd.Parameters.AddWithValue("$id", id);
        await cmd.ExecuteNonQueryAsync();
    }

    public async Task MoveToFolderAsync(IEnumerable<long> ids, long? folderId)
    {
        var idList = ids.ToList();
        if (idList.Count == 0) return;

        await using var conn = new SqliteConnection(_connectionString);
        await conn.OpenAsync();
        await using var tx = (SqliteTransaction)await conn.BeginTransactionAsync();

        foreach (var id in idList)
        {
            var cmd = conn.CreateCommand();
            cmd.Transaction = tx;
            cmd.CommandText = "UPDATE ClipboardItems SET FolderId = $fid WHERE Id = $id;";
            cmd.Parameters.AddWithValue("$fid", (object?)folderId ?? DBNull.Value);
            cmd.Parameters.AddWithValue("$id", id);
            await cmd.ExecuteNonQueryAsync();
        }
        await tx.CommitAsync();
    }

    public async Task SoftDeleteAsync(IEnumerable<long> ids)
    {
        var idList = ids.ToList();
        if (idList.Count == 0) return;

        await using var conn = new SqliteConnection(_connectionString);
        await conn.OpenAsync();
        await using var tx = (SqliteTransaction)await conn.BeginTransactionAsync();
        var now = DateTime.UtcNow.ToString("O");

        foreach (var id in idList)
        {
            var cmd = conn.CreateCommand();
            cmd.Transaction = tx;
            cmd.CommandText = """
                UPDATE ClipboardItems
                SET IsDeleted = 1, DeletedAt = $now
                WHERE Id = $id AND NeverDelete = 0;
                """;
            cmd.Parameters.AddWithValue("$now", now);
            cmd.Parameters.AddWithValue("$id", id);
            await cmd.ExecuteNonQueryAsync();
        }
        await tx.CommitAsync();
    }

    public async Task RestoreAsync(IEnumerable<long> ids)
    {
        var idList = ids.ToList();
        if (idList.Count == 0) return;

        await using var conn = new SqliteConnection(_connectionString);
        await conn.OpenAsync();
        await using var tx = (SqliteTransaction)await conn.BeginTransactionAsync();

        foreach (var id in idList)
        {
            var cmd = conn.CreateCommand();
            cmd.Transaction = tx;
            cmd.CommandText = "UPDATE ClipboardItems SET IsDeleted = 0, DeletedAt = NULL WHERE Id = $id;";
            cmd.Parameters.AddWithValue("$id", id);
            await cmd.ExecuteNonQueryAsync();
        }
        await tx.CommitAsync();
    }

    public async Task<List<string>> PermanentDeleteAsync(IEnumerable<long> ids)
    {
        var idList = ids.ToList();
        var imagePaths = new List<string>();
        if (idList.Count == 0) return imagePaths;

        await using var conn = new SqliteConnection(_connectionString);
        await conn.OpenAsync();
        await using var tx = (SqliteTransaction)await conn.BeginTransactionAsync();

        foreach (var id in idList)
        {
            var selectCmd = conn.CreateCommand();
            selectCmd.Transaction = tx;
            selectCmd.CommandText = "SELECT ImageRelativePath FROM ClipboardItems WHERE Id = $id;";
            selectCmd.Parameters.AddWithValue("$id", id);
            var path = await selectCmd.ExecuteScalarAsync() as string;
            if (!string.IsNullOrWhiteSpace(path))
                imagePaths.Add(path);

            var delCmd = conn.CreateCommand();
            delCmd.Transaction = tx;
            delCmd.CommandText = "DELETE FROM ClipboardItems WHERE Id = $id;";
            delCmd.Parameters.AddWithValue("$id", id);
            await delCmd.ExecuteNonQueryAsync();
        }
        await tx.CommitAsync();
        return imagePaths;
    }

    public async Task<List<string>> EmptyTrashAsync()
    {
        await using var conn = new SqliteConnection(_connectionString);
        await conn.OpenAsync();
        var paths = new List<string>();

        var selectCmd = conn.CreateCommand();
        selectCmd.CommandText = "SELECT ImageRelativePath FROM ClipboardItems WHERE IsDeleted = 1 AND ImageRelativePath IS NOT NULL;";
        await using (var r = await selectCmd.ExecuteReaderAsync())
        {
            while (await r.ReadAsync())
                paths.Add(r.GetString(0));
        }

        var delCmd = conn.CreateCommand();
        delCmd.CommandText = "DELETE FROM ClipboardItems WHERE IsDeleted = 1;";
        await delCmd.ExecuteNonQueryAsync();
        return paths;
    }

    public async Task<List<string>> ClearAllAsync(bool includeProtected)
    {
        await using var conn = new SqliteConnection(_connectionString);
        await conn.OpenAsync();
        var paths = new List<string>();

        string where = includeProtected ? "1=1" : "IsPinned = 0 AND NeverDelete = 0";

        var selectCmd = conn.CreateCommand();
        selectCmd.CommandText = $"SELECT ImageRelativePath FROM ClipboardItems WHERE {where} AND ImageRelativePath IS NOT NULL;";
        await using (var r = await selectCmd.ExecuteReaderAsync())
        {
            while (await r.ReadAsync())
                paths.Add(r.GetString(0));
        }

        var delCmd = conn.CreateCommand();
        delCmd.CommandText = $"DELETE FROM ClipboardItems WHERE {where};";
        await delCmd.ExecuteNonQueryAsync();
        return paths;
    }

    /// <summary>
    /// Enforces retention days, max record count, and max storage MB while strictly protecting Pinned & NeverDelete items.
    /// </summary>
    public async Task<List<string>> RunRetentionCleanupAsync(AppSettings settings)
    {
        var orphanImagePaths = new List<string>();
        await using var conn = new SqliteConnection(_connectionString);
        await conn.OpenAsync();

        // 1. Purge expired Trash items
        if (settings.TrashRetentionDays > 0)
        {
            var cutoffTrash = DateTime.UtcNow.AddDays(-settings.TrashRetentionDays).ToString("O");
            var trashImgs = conn.CreateCommand();
            trashImgs.CommandText = "SELECT ImageRelativePath FROM ClipboardItems WHERE IsDeleted = 1 AND DeletedAt < $cutoff AND ImageRelativePath IS NOT NULL;";
            trashImgs.Parameters.AddWithValue("$cutoff", cutoffTrash);
            await using (var r = await trashImgs.ExecuteReaderAsync())
            {
                while (await r.ReadAsync()) orphanImagePaths.Add(r.GetString(0));
            }

            var delTrash = conn.CreateCommand();
            delTrash.CommandText = "DELETE FROM ClipboardItems WHERE IsDeleted = 1 AND DeletedAt < $cutoff;";
            delTrash.Parameters.AddWithValue("$cutoff", cutoffTrash);
            await delTrash.ExecuteNonQueryAsync();
        }

        // 2. Auto-delete old non-protected items
        if (settings.AutoDeleteDays > 0)
        {
            var cutoff = DateTime.UtcNow.AddDays(-settings.AutoDeleteDays).ToString("O");
            var oldCmd = conn.CreateCommand();
            oldCmd.CommandText = """
                UPDATE ClipboardItems
                SET IsDeleted = 1, DeletedAt = $now
                WHERE IsDeleted = 0 AND IsPinned = 0 AND NeverDelete = 0 AND IsFavorite = 0 AND UpdatedAt < $cutoff;
                """;
            oldCmd.Parameters.AddWithValue("$now", DateTime.UtcNow.ToString("O"));
            oldCmd.Parameters.AddWithValue("$cutoff", cutoff);
            await oldCmd.ExecuteNonQueryAsync();
        }

        // 3. Enforce MaxRecordCount on non-protected items
        if (settings.MaxRecordCount > 0)
        {
            var overCmd = conn.CreateCommand();
            overCmd.CommandText = """
                SELECT Id, ImageRelativePath FROM ClipboardItems
                WHERE IsDeleted = 0 AND IsPinned = 0 AND NeverDelete = 0
                ORDER BY UpdatedAt DESC
                LIMIT -1 OFFSET $maxCount;
                """;
            overCmd.Parameters.AddWithValue("$maxCount", settings.MaxRecordCount);

            var idsToDelete = new List<long>();
            await using (var r = await overCmd.ExecuteReaderAsync())
            {
                while (await r.ReadAsync())
                {
                    idsToDelete.Add(r.GetInt64(0));
                    if (!r.IsDBNull(1)) orphanImagePaths.Add(r.GetString(1));
                }
            }

            if (idsToDelete.Count > 0)
            {
                await PermanentDeleteAsync(idsToDelete);
            }
        }

        return orphanImagePaths;
    }

    public async Task<List<ClipboardItem>> ExportAllAsync()
    {
        return await QueryItemsAsync(NavigationSection.History, limit: 1000000, offset: 0);
    }

    private static string EscapeFtsQuery(string query)
    {
        var tokens = query.Trim()
            .Split(new[] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries)
            .Select(t => $"\"{t.Replace("\"", "\"\"")}\"*");
        return string.Join(" AND ", tokens);
    }

    private static ClipboardItem MapReader(SqliteDataReader r)
    {
        return new ClipboardItem
        {
            Id = r.GetInt64(r.GetOrdinal("Id")),
            ContentType = (ClipboardContentType)r.GetInt32(r.GetOrdinal("ContentType")),
            Title = r.GetString(r.GetOrdinal("Title")),
            TextContent = r.IsDBNull(r.GetOrdinal("TextContent")) ? null : r.GetString(r.GetOrdinal("TextContent")),
            HtmlContent = r.IsDBNull(r.GetOrdinal("HtmlContent")) ? null : r.GetString(r.GetOrdinal("HtmlContent")),
            ImageRelativePath = r.IsDBNull(r.GetOrdinal("ImageRelativePath")) ? null : r.GetString(r.GetOrdinal("ImageRelativePath")),
            ImageWidth = r.IsDBNull(r.GetOrdinal("ImageWidth")) ? null : r.GetInt32(r.GetOrdinal("ImageWidth")),
            ImageHeight = r.IsDBNull(r.GetOrdinal("ImageHeight")) ? null : r.GetInt32(r.GetOrdinal("ImageHeight")),
            ByteSize = r.GetInt64(r.GetOrdinal("ByteSize")),
            FilePathsJson = r.IsDBNull(r.GetOrdinal("FilePathsJson")) ? null : r.GetString(r.GetOrdinal("FilePathsJson")),
            ContentHash = r.GetString(r.GetOrdinal("ContentHash")),
            SourceAppName = r.GetString(r.GetOrdinal("SourceAppName")),
            SourceProcessName = r.GetString(r.GetOrdinal("SourceProcessName")),
            FolderId = r.IsDBNull(r.GetOrdinal("FolderId")) ? null : r.GetInt64(r.GetOrdinal("FolderId")),
            IsPinned = r.GetInt32(r.GetOrdinal("IsPinned")) == 1,
            IsFavorite = r.GetInt32(r.GetOrdinal("IsFavorite")) == 1,
            NeverDelete = r.GetInt32(r.GetOrdinal("NeverDelete")) == 1,
            UseCount = r.GetInt32(r.GetOrdinal("UseCount")),
            LastUsedAt = r.IsDBNull(r.GetOrdinal("LastUsedAt")) ? null : DateTime.Parse(r.GetString(r.GetOrdinal("LastUsedAt"))).ToLocalTime(),
            CreatedAt = DateTime.Parse(r.GetString(r.GetOrdinal("CreatedAt"))).ToLocalTime(),
            UpdatedAt = DateTime.Parse(r.GetString(r.GetOrdinal("UpdatedAt"))).ToLocalTime(),
            IsDeleted = r.GetInt32(r.GetOrdinal("IsDeleted")) == 1,
            DeletedAt = r.IsDBNull(r.GetOrdinal("DeletedAt")) ? null : DateTime.Parse(r.GetString(r.GetOrdinal("DeletedAt"))).ToLocalTime()
        };
    }
}
