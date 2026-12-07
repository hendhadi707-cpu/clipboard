using ClipboardManager.Models;
using Microsoft.Data.Sqlite;

namespace ClipboardManager.Data;

public sealed class FolderRepository
{
    private readonly string _connectionString;

    public FolderRepository(string connectionString)
    {
        _connectionString = connectionString;
    }

    public async Task<List<ClipboardFolder>> GetAllAsync()
    {
        await using var conn = new SqliteConnection(_connectionString);
        await conn.OpenAsync();
        var cmd = conn.CreateCommand();
        cmd.CommandText = """
            SELECT f.Id, f.Name, f.ColorHex, f.SortOrder, f.CreatedAt,
                   COUNT(c.Id) AS ItemCount
            FROM Folders f
            LEFT JOIN ClipboardItems c ON c.FolderId = f.Id AND c.IsDeleted = 0
            GROUP BY f.Id
            ORDER BY f.SortOrder ASC, f.Name ASC;
            """;

        var list = new List<ClipboardFolder>();
        await using var r = await cmd.ExecuteReaderAsync();
        while (await r.ReadAsync())
        {
            list.Add(new ClipboardFolder
            {
                Id = r.GetInt64(0),
                Name = r.GetString(1),
                ColorHex = r.GetString(2),
                SortOrder = r.GetInt32(3),
                CreatedAt = DateTime.Parse(r.GetString(4)).ToLocalTime(),
                ItemCount = r.GetInt32(5)
            });
        }
        return list;
    }

    public async Task<long> CreateAsync(string name, string colorHex = "#0078D4")
    {
        await using var conn = new SqliteConnection(_connectionString);
        await conn.OpenAsync();
        var cmd = conn.CreateCommand();
        cmd.CommandText = """
            INSERT INTO Folders (Name, ColorHex, SortOrder, CreatedAt)
            VALUES ($name, $color, 0, $created);
            SELECT last_insert_rowid();
            """;
        cmd.Parameters.AddWithValue("$name", name.Trim());
        cmd.Parameters.AddWithValue("$color", colorHex);
        cmd.Parameters.AddWithValue("$created", DateTime.UtcNow.ToString("O"));
        return Convert.ToInt64(await cmd.ExecuteScalarAsync());
    }

    public async Task RenameAsync(long id, string newName)
    {
        await using var conn = new SqliteConnection(_connectionString);
        await conn.OpenAsync();
        var cmd = conn.CreateCommand();
        cmd.CommandText = "UPDATE Folders SET Name = $name WHERE Id = $id;";
        cmd.Parameters.AddWithValue("$name", newName.Trim());
        cmd.Parameters.AddWithValue("$id", id);
        await cmd.ExecuteNonQueryAsync();
    }

    public async Task DeleteAsync(long id)
    {
        await using var conn = new SqliteConnection(_connectionString);
        await conn.OpenAsync();
        var cmd = conn.CreateCommand();
        cmd.CommandText = "DELETE FROM Folders WHERE Id = $id;";
        cmd.Parameters.AddWithValue("$id", id);
        await cmd.ExecuteNonQueryAsync();
    }
}
