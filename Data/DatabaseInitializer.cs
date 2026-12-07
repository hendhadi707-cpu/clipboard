using System.IO;
using Microsoft.Data.Sqlite;

namespace ClipboardManager.Data;

public sealed class DatabaseInitializer
{
    private readonly string _dbPath;

    public DatabaseInitializer(string dbPath)
    {
        _dbPath = dbPath;
    }

    public string ConnectionString => new SqliteConnectionStringBuilder
    {
        DataSource = _dbPath,
        Mode = SqliteOpenMode.ReadWriteCreate,
        Cache = SqliteCacheMode.Shared,
        Pooling = true
    }.ToString();

    public async Task InitializeAsync()
    {
        var dir = Path.GetDirectoryName(_dbPath);
        if (!string.IsNullOrWhiteSpace(dir))
            Directory.CreateDirectory(dir);

        await using var conn = new SqliteConnection(ConnectionString);
        await conn.OpenAsync();

        var cmd = conn.CreateCommand();
        cmd.CommandText = """
            PRAGMA journal_mode = WAL;
            PRAGMA synchronous = NORMAL;
            PRAGMA foreign_keys = ON;
            PRAGMA temp_store = MEMORY;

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
            CREATE INDEX IF NOT EXISTS IX_ClipboardItems_CreatedAt ON ClipboardItems(CreatedAt DESC);
            CREATE INDEX IF NOT EXISTS IX_ClipboardItems_ContentType ON ClipboardItems(ContentType);
            CREATE INDEX IF NOT EXISTS IX_ClipboardItems_FolderId ON ClipboardItems(FolderId);
            CREATE INDEX IF NOT EXISTS IX_ClipboardItems_UseCount ON ClipboardItems(UseCount DESC);
            CREATE INDEX IF NOT EXISTS IX_ClipboardItems_Flags ON ClipboardItems(IsDeleted, IsPinned, IsFavorite);

            CREATE VIRTUAL TABLE IF NOT EXISTS ClipboardItemsFts USING fts5(
                Title,
                TextContent,
                FilePathsJson,
                SourceAppName,
                content='ClipboardItems',
                content_rowid='Id'
            );

            CREATE TRIGGER IF NOT EXISTS TR_ClipboardItems_AI AFTER INSERT ON ClipboardItems BEGIN
                INSERT INTO ClipboardItemsFts(rowid, Title, TextContent, FilePathsJson, SourceAppName)
                VALUES (new.Id, new.Title, COALESCE(new.TextContent, ''), COALESCE(new.FilePathsJson, ''), new.SourceAppName);
            END;

            CREATE TRIGGER IF NOT EXISTS TR_ClipboardItems_AD AFTER DELETE ON ClipboardItems BEGIN
                INSERT INTO ClipboardItemsFts(ClipboardItemsFts, rowid, Title, TextContent, FilePathsJson, SourceAppName)
                VALUES ('delete', old.Id, old.Title, COALESCE(old.TextContent, ''), COALESCE(old.FilePathsJson, ''), old.SourceAppName);
            END;

            CREATE TRIGGER IF NOT EXISTS TR_ClipboardItems_AU AFTER UPDATE ON ClipboardItems BEGIN
                INSERT INTO ClipboardItemsFts(ClipboardItemsFts, rowid, Title, TextContent, FilePathsJson, SourceAppName)
                VALUES ('delete', old.Id, old.Title, COALESCE(old.TextContent, ''), COALESCE(old.FilePathsJson, ''), old.SourceAppName);
                INSERT INTO ClipboardItemsFts(rowid, Title, TextContent, FilePathsJson, SourceAppName)
                VALUES (new.Id, new.Title, COALESCE(new.TextContent, ''), COALESCE(new.FilePathsJson, ''), new.SourceAppName);
            END;

            CREATE TABLE IF NOT EXISTS AppSettings (
                Key TEXT PRIMARY KEY,
                JsonValue TEXT NOT NULL
            );
            """;

        await cmd.ExecuteNonQueryAsync();
    }
}
