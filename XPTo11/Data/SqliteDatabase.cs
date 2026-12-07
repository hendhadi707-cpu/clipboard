using System;
using System.Collections.Generic;
using System.Data.SQLite;
using System.IO;
using System.Text;
using ClipboardManager.Models;

namespace ClipboardManager.Data
{
    public sealed class SqliteDatabase
    {
        private readonly string _connectionString;

        public SqliteDatabase(string dbPath)
        {
            var dir = Path.GetDirectoryName(dbPath);
            if (!string.IsNullOrWhiteSpace(dir))
                Directory.CreateDirectory(dir);

            var builder = new SQLiteConnectionStringBuilder
            {
                DataSource = dbPath,
                Version = 3,
                Pooling = true
            };
            _connectionString = builder.ToString();
        }

        public void Initialize()
        {
            using (var conn = new SQLiteConnection(_connectionString))
            {
                conn.Open();
                using (var cmd = conn.CreateCommand())
                {
                    cmd.CommandText = @"
                        PRAGMA journal_mode = WAL;
                        PRAGMA synchronous = NORMAL;
                        PRAGMA foreign_keys = ON;

                        CREATE TABLE IF NOT EXISTS Folders (
                            Id INTEGER PRIMARY KEY AUTOINCREMENT,
                            Name TEXT NOT NULL,
                            ColorHex TEXT NOT NULL DEFAULT '#0078D4',
                            SortOrder INTEGER NOT NULL DEFAULT 0,
                            CreatedAt TEXT NOT NULL
                        );

                        CREATE TABLE IF NOT EXISTS ClipboardItems (
                            Id INTEGER PRIMARY KEY AUTOINCREMENT,
                            ContentType INTEGER NOT NULL,
                            Title TEXT NOT NULL,
                            TextContent TEXT NULL,
                            HtmlContent TEXT NULL,
                            ImageRelativePath TEXT NULL,
                            ImageWidth INTEGER NULL,
                            ImageHeight INTEGER NULL,
                            ByteSize INTEGER NOT NULL DEFAULT 0,
                            FilePathsJson TEXT NULL,
                            ContentHash TEXT NOT NULL,
                            SourceAppName TEXT NOT NULL DEFAULT '',
                            SourceProcessName TEXT NOT NULL DEFAULT '',
                            FolderId INTEGER NULL REFERENCES Folders(Id) ON DELETE SET NULL,
                            IsPinned INTEGER NOT NULL DEFAULT 0,
                            IsFavorite INTEGER NOT NULL DEFAULT 0,
                            NeverDelete INTEGER NOT NULL DEFAULT 0,
                            UseCount INTEGER NOT NULL DEFAULT 0,
                            LastUsedAt TEXT NULL,
                            CreatedAt TEXT NOT NULL,
                            UpdatedAt TEXT NOT NULL,
                            IsDeleted INTEGER NOT NULL DEFAULT 0,
                            DeletedAt TEXT NULL
                        );

                        CREATE INDEX IF NOT EXISTS IX_ClipboardItems_ContentHash ON ClipboardItems(ContentHash);
                        CREATE INDEX IF NOT EXISTS IX_ClipboardItems_UpdatedAt ON ClipboardItems(UpdatedAt DESC);
                        CREATE INDEX IF NOT EXISTS IX_ClipboardItems_ContentType ON ClipboardItems(ContentType);
                        CREATE INDEX IF NOT EXISTS IX_ClipboardItems_FolderId ON ClipboardItems(FolderId);
                        CREATE INDEX IF NOT EXISTS IX_ClipboardItems_Flags ON ClipboardItems(IsDeleted, IsPinned, IsFavorite);
                    ";
                    cmd.ExecuteNonQuery();
                }
            }
        }

        public long InsertOrTouch(ClipboardItem item)
        {
            using (var conn = new SQLiteConnection(_connectionString))
            {
                conn.Open();
                using (var tx = conn.BeginTransaction())
                {
                    using (var find = conn.CreateCommand())
                    {
                        find.Transaction = tx;
                        find.CommandText = "SELECT Id FROM ClipboardItems WHERE ContentHash = @hash AND IsDeleted = 0 LIMIT 1;";
                        find.Parameters.AddWithValue("@hash", item.ContentHash);
                        var existing = find.ExecuteScalar();
                        if (existing != null && existing != DBNull.Value)
                        {
                            long existingId = Convert.ToInt64(existing);
                            using (var touch = conn.CreateCommand())
                            {
                                touch.Transaction = tx;
                                touch.CommandText = "UPDATE ClipboardItems SET UpdatedAt = @now, SourceAppName = @app, SourceProcessName = @proc WHERE Id = @id;";
                                touch.Parameters.AddWithValue("@now", DateTime.UtcNow.ToString("O"));
                                touch.Parameters.AddWithValue("@app", item.SourceAppName);
                                touch.Parameters.AddWithValue("@proc", item.SourceProcessName);
                                touch.Parameters.AddWithValue("@id", existingId);
                                touch.ExecuteNonQuery();
                            }
                            tx.Commit();
                            return existingId;
                        }
                    }

                    using (var ins = conn.CreateCommand())
                    {
                        ins.Transaction = tx;
                        ins.CommandText = @"
                            INSERT INTO ClipboardItems (
                                ContentType, Title, TextContent, HtmlContent,
                                ImageRelativePath, ImageWidth, ImageHeight, ByteSize,
                                FilePathsJson, ContentHash, SourceAppName, SourceProcessName,
                                FolderId, IsPinned, IsFavorite, NeverDelete,
                                UseCount, LastUsedAt, CreatedAt, UpdatedAt, IsDeleted, DeletedAt
                            ) VALUES (
                                @type, @title, @text, @html,
                                @imgPath, @imgW, @imgH, @bytes,
                                @files, @hash, @app, @proc,
                                @folderId, @pinned, @fav, @neverDel,
                                0, NULL, @created, @updated, 0, NULL
                            );
                            SELECT last_insert_rowid();
                        ";
                        ins.Parameters.AddWithValue("@type", (int)item.ContentType);
                        ins.Parameters.AddWithValue("@title", item.Title);
                        ins.Parameters.AddWithValue("@text", (object)item.TextContent ?? DBNull.Value);
                        ins.Parameters.AddWithValue("@html", (object)item.HtmlContent ?? DBNull.Value);
                        ins.Parameters.AddWithValue("@imgPath", (object)item.ImageRelativePath ?? DBNull.Value);
                        ins.Parameters.AddWithValue("@imgW", (object)item.ImageWidth ?? DBNull.Value);
                        ins.Parameters.AddWithValue("@imgH", (object)item.ImageHeight ?? DBNull.Value);
                        ins.Parameters.AddWithValue("@bytes", item.ByteSize);
                        ins.Parameters.AddWithValue("@files", (object)item.FilePathsJson ?? DBNull.Value);
                        ins.Parameters.AddWithValue("@hash", item.ContentHash);
                        ins.Parameters.AddWithValue("@app", item.SourceAppName);
                        ins.Parameters.AddWithValue("@proc", item.SourceProcessName);
                        ins.Parameters.AddWithValue("@folderId", (object)item.FolderId ?? DBNull.Value);
                        ins.Parameters.AddWithValue("@pinned", item.IsPinned ? 1 : 0);
                        ins.Parameters.AddWithValue("@fav", item.IsFavorite ? 1 : 0);
                        ins.Parameters.AddWithValue("@neverDel", item.NeverDelete ? 1 : 0);
                        ins.Parameters.AddWithValue("@created", item.CreatedAt.ToString("O"));
                        ins.Parameters.AddWithValue("@updated", item.UpdatedAt.ToString("O"));

                        long newId = Convert.ToInt64(ins.ExecuteScalar());
                        tx.Commit();
                        return newId;
                    }
                }
            }
        }

        public List<ClipboardItem> QueryItems(
            NavigationSection section,
            string searchQuery,
            ClipboardContentType? typeFilter,
            long? folderId,
            SortMode sortMode,
            bool onlyRecentlyUsed,
            int limit = 500)
        {
            var list = new List<ClipboardItem>();
            using (var conn = new SQLiteConnection(_connectionString))
            {
                conn.Open();
                using (var cmd = conn.CreateCommand())
                {
                    var sql = new StringBuilder("SELECT * FROM ClipboardItems WHERE ");
                    sql.Append(section == NavigationSection.Trash ? "IsDeleted = 1 " : "IsDeleted = 0 ");

                    if (!string.IsNullOrWhiteSpace(searchQuery))
                    {
                        sql.Append("AND (Title LIKE @like OR TextContent LIKE @like OR FilePathsJson LIKE @like) ");
                        cmd.Parameters.AddWithValue("@like", "%" + searchQuery.Trim() + "%");
                    }

                    if (section == NavigationSection.ImageGallery)
                        sql.Append("AND ContentType = 4 ");
                    else if (section == NavigationSection.Favorites)
                        sql.Append("AND IsFavorite = 1 ");
                    else if (section == NavigationSection.Pinned)
                        sql.Append("AND IsPinned = 1 ");
                    else if (section == NavigationSection.Folders && folderId.HasValue)
                    {
                        sql.Append("AND FolderId = @fid ");
                        cmd.Parameters.AddWithValue("@fid", folderId.Value);
                    }

                    if (onlyRecentlyUsed)
                        sql.Append("AND UseCount > 0 ");

                    if (typeFilter.HasValue)
                    {
                        sql.Append("AND ContentType = @tf ");
                        cmd.Parameters.AddWithValue("@tf", (int)typeFilter.Value);
                    }

                    switch (sortMode)
                    {
                        case SortMode.Oldest:
                            sql.Append("ORDER BY IsPinned DESC, UpdatedAt ASC ");
                            break;
                        case SortMode.MostUsed:
                            sql.Append("ORDER BY UseCount DESC, UpdatedAt DESC ");
                            break;
                        case SortMode.ContentType:
                            sql.Append("ORDER BY ContentType ASC, UpdatedAt DESC ");
                            break;
                        default:
                            sql.Append("ORDER BY IsPinned DESC, UpdatedAt DESC ");
                            break;
                    }

                    sql.Append("LIMIT @limit;");
                    cmd.Parameters.AddWithValue("@limit", limit);
                    cmd.CommandText = sql.ToString();

                    using (var r = cmd.ExecuteReader())
                    {
                        while (r.Read())
                            list.Add(MapReader(r));
                    }
                }
            }
            return list;
        }

        public DashboardStats GetStats()
        {
            using (var conn = new SQLiteConnection(_connectionString))
            {
                conn.Open();
                using (var cmd = conn.CreateCommand())
                {
                    cmd.CommandText = @"
                        SELECT
                            COUNT(CASE WHEN IsDeleted = 0 THEN 1 END),
                            COUNT(CASE WHEN IsDeleted = 0 AND ContentType = 0 THEN 1 END),
                            COUNT(CASE WHEN IsDeleted = 0 AND ContentType = 4 THEN 1 END),
                            COUNT(CASE WHEN IsDeleted = 0 AND IsPinned = 1 THEN 1 END),
                            COUNT(CASE WHEN IsDeleted = 1 THEN 1 END)
                        FROM ClipboardItems;";
                    using (var r = cmd.ExecuteReader())
                    {
                        if (r.Read())
                        {
                            return new DashboardStats
                            {
                                TotalItems = r.GetInt32(0),
                                TextCount = r.GetInt32(1),
                                ImageCount = r.GetInt32(2),
                                PinnedCount = r.GetInt32(3),
                                TrashCount = r.GetInt32(4)
                            };
                        }
                    }
                }
            }
            return new DashboardStats();
        }

        public void SetFlag(long id, string column, bool value)
        {
            if (column != "IsPinned" && column != "IsFavorite" && column != "NeverDelete")
                throw new ArgumentException("Invalid column");

            using (var conn = new SQLiteConnection(_connectionString))
            {
                conn.Open();
                using (var cmd = conn.CreateCommand())
                {
                    cmd.CommandText = "UPDATE ClipboardItems SET " + column + " = @val WHERE Id = @id;";
                    cmd.Parameters.AddWithValue("@val", value ? 1 : 0);
                    cmd.Parameters.AddWithValue("@id", id);
                    cmd.ExecuteNonQuery();
                }
            }
        }

        public void IncrementUseCount(long id)
        {
            using (var conn = new SQLiteConnection(_connectionString))
            {
                conn.Open();
                using (var cmd = conn.CreateCommand())
                {
                    cmd.CommandText = "UPDATE ClipboardItems SET UseCount = UseCount + 1, LastUsedAt = @now WHERE Id = @id;";
                    cmd.Parameters.AddWithValue("@now", DateTime.UtcNow.ToString("O"));
                    cmd.Parameters.AddWithValue("@id", id);
                    cmd.ExecuteNonQuery();
                }
            }
        }

        public void UpdateText(long id, string text, string hash)
        {
            using (var conn = new SQLiteConnection(_connectionString))
            {
                conn.Open();
                using (var cmd = conn.CreateCommand())
                {
                    cmd.CommandText = "UPDATE ClipboardItems SET TextContent = @t, Title = @title, ContentHash = @h, ByteSize = @sz, UpdatedAt = @now WHERE Id = @id;";
                    var first = text.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
                    var title = first.Length > 0 ? first[0] : "";
                    if (title.Length > 100) title = title.Substring(0, 100);
                    cmd.Parameters.AddWithValue("@t", text);
                    cmd.Parameters.AddWithValue("@title", title);
                    cmd.Parameters.AddWithValue("@h", hash);
                    cmd.Parameters.AddWithValue("@sz", Encoding.UTF8.GetByteCount(text));
                    cmd.Parameters.AddWithValue("@now", DateTime.UtcNow.ToString("O"));
                    cmd.Parameters.AddWithValue("@id", id);
                    cmd.ExecuteNonQuery();
                }
            }
        }

        public void SoftDelete(IEnumerable<long> ids)
        {
            using (var conn = new SQLiteConnection(_connectionString))
            {
                conn.Open();
                using (var tx = conn.BeginTransaction())
                {
                    var now = DateTime.UtcNow.ToString("O");
                    foreach (var id in ids)
                    {
                        using (var cmd = conn.CreateCommand())
                        {
                            cmd.Transaction = tx;
                            cmd.CommandText = "UPDATE ClipboardItems SET IsDeleted = 1, DeletedAt = @now WHERE Id = @id AND NeverDelete = 0;";
                            cmd.Parameters.AddWithValue("@now", now);
                            cmd.Parameters.AddWithValue("@id", id);
                            cmd.ExecuteNonQuery();
                        }
                    }
                    tx.Commit();
                }
            }
        }

        public void Restore(IEnumerable<long> ids)
        {
            using (var conn = new SQLiteConnection(_connectionString))
            {
                conn.Open();
                using (var tx = conn.BeginTransaction())
                {
                    foreach (var id in ids)
                    {
                        using (var cmd = conn.CreateCommand())
                        {
                            cmd.Transaction = tx;
                            cmd.CommandText = "UPDATE ClipboardItems SET IsDeleted = 0, DeletedAt = NULL WHERE Id = @id;";
                            cmd.Parameters.AddWithValue("@id", id);
                            cmd.ExecuteNonQuery();
                        }
                    }
                    tx.Commit();
                }
            }
        }

        public List<string> PermanentDelete(IEnumerable<long> ids)
        {
            var paths = new List<string>();
            using (var conn = new SQLiteConnection(_connectionString))
            {
                conn.Open();
                using (var tx = conn.BeginTransaction())
                {
                    foreach (var id in ids)
                    {
                        using (var sel = conn.CreateCommand())
                        {
                            sel.Transaction = tx;
                            sel.CommandText = "SELECT ImageRelativePath FROM ClipboardItems WHERE Id = @id;";
                            sel.Parameters.AddWithValue("@id", id);
                            var p = sel.ExecuteScalar() as string;
                            if (!string.IsNullOrWhiteSpace(p)) paths.Add(p);
                        }
                        using (var del = conn.CreateCommand())
                        {
                            del.Transaction = tx;
                            del.CommandText = "DELETE FROM ClipboardItems WHERE Id = @id;";
                            del.Parameters.AddWithValue("@id", id);
                            del.ExecuteNonQuery();
                        }
                    }
                    tx.Commit();
                }
            }
            return paths;
        }

        public List<string> EmptyTrash()
        {
            var paths = new List<string>();
            using (var conn = new SQLiteConnection(_connectionString))
            {
                conn.Open();
                using (var sel = conn.CreateCommand())
                {
                    sel.CommandText = "SELECT ImageRelativePath FROM ClipboardItems WHERE IsDeleted = 1 AND ImageRelativePath IS NOT NULL;";
                    using (var r = sel.ExecuteReader())
                    {
                        while (r.Read()) paths.Add(r.GetString(0));
                    }
                }
                using (var del = conn.CreateCommand())
                {
                    del.CommandText = "DELETE FROM ClipboardItems WHERE IsDeleted = 1;";
                    del.ExecuteNonQuery();
                }
            }
            return paths;
        }

        public List<string> ClearAll()
        {
            var paths = new List<string>();
            using (var conn = new SQLiteConnection(_connectionString))
            {
                conn.Open();
                using (var sel = conn.CreateCommand())
                {
                    sel.CommandText = "SELECT ImageRelativePath FROM ClipboardItems WHERE ImageRelativePath IS NOT NULL;";
                    using (var r = sel.ExecuteReader())
                    {
                        while (r.Read()) paths.Add(r.GetString(0));
                    }
                }
                using (var del = conn.CreateCommand())
                {
                    del.CommandText = "DELETE FROM ClipboardItems;";
                    del.ExecuteNonQuery();
                }
            }
            return paths;
        }

        public void MoveToFolder(IEnumerable<long> ids, long? folderId)
        {
            using (var conn = new SQLiteConnection(_connectionString))
            {
                conn.Open();
                using (var tx = conn.BeginTransaction())
                {
                    foreach (var id in ids)
                    {
                        using (var cmd = conn.CreateCommand())
                        {
                            cmd.Transaction = tx;
                            cmd.CommandText = "UPDATE ClipboardItems SET FolderId = @fid WHERE Id = @id;";
                            cmd.Parameters.AddWithValue("@fid", (object)folderId ?? DBNull.Value);
                            cmd.Parameters.AddWithValue("@id", id);
                            cmd.ExecuteNonQuery();
                        }
                    }
                    tx.Commit();
                }
            }
        }

        public List<ClipboardFolder> GetFolders()
        {
            var list = new List<ClipboardFolder>();
            using (var conn = new SQLiteConnection(_connectionString))
            {
                conn.Open();
                using (var cmd = conn.CreateCommand())
                {
                    cmd.CommandText = "SELECT Id, Name, ColorHex, SortOrder, CreatedAt FROM Folders ORDER BY Name ASC;";
                    using (var r = cmd.ExecuteReader())
                    {
                        while (r.Read())
                        {
                            list.Add(new ClipboardFolder
                            {
                                Id = r.GetInt64(0),
                                Name = r.GetString(1),
                                ColorHex = r.GetString(2),
                                SortOrder = r.GetInt32(3),
                                CreatedAt = DateTime.Parse(r.GetString(4)).ToLocalTime()
                            });
                        }
                    }
                }
            }
            return list;
        }

        public long CreateFolder(string name)
        {
            using (var conn = new SQLiteConnection(_connectionString))
            {
                conn.Open();
                using (var cmd = conn.CreateCommand())
                {
                    cmd.CommandText = "INSERT INTO Folders (Name, ColorHex, SortOrder, CreatedAt) VALUES (@n, '#0078D4', 0, @c); SELECT last_insert_rowid();";
                    cmd.Parameters.AddWithValue("@n", name.Trim());
                    cmd.Parameters.AddWithValue("@c", DateTime.UtcNow.ToString("O"));
                    return Convert.ToInt64(cmd.ExecuteScalar());
                }
            }
        }

        public void DeleteFolder(long id)
        {
            using (var conn = new SQLiteConnection(_connectionString))
            {
                conn.Open();
                using (var cmd = conn.CreateCommand())
                {
                    cmd.CommandText = "DELETE FROM Folders WHERE Id = @id;";
                    cmd.Parameters.AddWithValue("@id", id);
                    cmd.ExecuteNonQuery();
                }
            }
        }

        public List<string> RunRetentionCleanup(AppSettings settings)
        {
            var orphanPaths = new List<string>();
            using (var conn = new SQLiteConnection(_connectionString))
            {
                conn.Open();
                if (settings.AutoDeleteDays > 0)
                {
                    using (var cmd = conn.CreateCommand())
                    {
                        cmd.CommandText = "UPDATE ClipboardItems SET IsDeleted = 1, DeletedAt = @now WHERE IsDeleted = 0 AND IsPinned = 0 AND NeverDelete = 0 AND IsFavorite = 0 AND UpdatedAt < @cut;";
                        cmd.Parameters.AddWithValue("@now", DateTime.UtcNow.ToString("O"));
                        cmd.Parameters.AddWithValue("@cut", DateTime.UtcNow.AddDays(-settings.AutoDeleteDays).ToString("O"));
                        cmd.ExecuteNonQuery();
                    }
                }

                if (settings.MaxRecordCount > 0)
                {
                    var ids = new List<long>();
                    using (var cmd = conn.CreateCommand())
                    {
                        cmd.CommandText = "SELECT Id FROM ClipboardItems WHERE IsDeleted = 0 AND IsPinned = 0 AND NeverDelete = 0 ORDER BY UpdatedAt DESC LIMIT -1 OFFSET @max;";
                        cmd.Parameters.AddWithValue("@max", settings.MaxRecordCount);
                        using (var r = cmd.ExecuteReader())
                        {
                            while (r.Read()) ids.Add(r.GetInt64(0));
                        }
                    }
                    if (ids.Count > 0)
                        orphanPaths.AddRange(PermanentDelete(ids));
                }
            }
            return orphanPaths;
        }

        private static ClipboardItem MapReader(SQLiteDataReader r)
        {
            return new ClipboardItem
            {
                Id = r.GetInt64(r.GetOrdinal("Id")),
                ContentType = (ClipboardContentType)r.GetInt32(r.GetOrdinal("ContentType")),
                Title = r.GetString(r.GetOrdinal("Title")),
                TextContent = r.IsDBNull(r.GetOrdinal("TextContent")) ? null : r.GetString(r.GetOrdinal("TextContent")),
                HtmlContent = r.IsDBNull(r.GetOrdinal("HtmlContent")) ? null : r.GetString(r.GetOrdinal("HtmlContent")),
                ImageRelativePath = r.IsDBNull(r.GetOrdinal("ImageRelativePath")) ? null : r.GetString(r.GetOrdinal("ImageRelativePath")),
                ImageWidth = r.IsDBNull(r.GetOrdinal("ImageWidth")) ? (int?)null : r.GetInt32(r.GetOrdinal("ImageWidth")),
                ImageHeight = r.IsDBNull(r.GetOrdinal("ImageHeight")) ? (int?)null : r.GetInt32(r.GetOrdinal("ImageHeight")),
                ByteSize = r.GetInt64(r.GetOrdinal("ByteSize")),
                FilePathsJson = r.IsDBNull(r.GetOrdinal("FilePathsJson")) ? null : r.GetString(r.GetOrdinal("FilePathsJson")),
                ContentHash = r.GetString(r.GetOrdinal("ContentHash")),
                SourceAppName = r.GetString(r.GetOrdinal("SourceAppName")),
                SourceProcessName = r.GetString(r.GetOrdinal("SourceProcessName")),
                FolderId = r.IsDBNull(r.GetOrdinal("FolderId")) ? (long?)null : r.GetInt64(r.GetOrdinal("FolderId")),
                IsPinned = r.GetInt32(r.GetOrdinal("IsPinned")) == 1,
                IsFavorite = r.GetInt32(r.GetOrdinal("IsFavorite")) == 1,
                NeverDelete = r.GetInt32(r.GetOrdinal("NeverDelete")) == 1,
                UseCount = r.GetInt32(r.GetOrdinal("UseCount")),
                LastUsedAt = r.IsDBNull(r.GetOrdinal("LastUsedAt")) ? (DateTime?)null : DateTime.Parse(r.GetString(r.GetOrdinal("LastUsedAt"))).ToLocalTime(),
                CreatedAt = DateTime.Parse(r.GetString(r.GetOrdinal("CreatedAt"))).ToLocalTime(),
                UpdatedAt = DateTime.Parse(r.GetString(r.GetOrdinal("UpdatedAt"))).ToLocalTime(),
                IsDeleted = r.GetInt32(r.GetOrdinal("IsDeleted")) == 1,
                DeletedAt = r.IsDBNull(r.GetOrdinal("DeletedAt")) ? (DateTime?)null : DateTime.Parse(r.GetString(r.GetOrdinal("DeletedAt"))).ToLocalTime()
            };
        }
    }
}
