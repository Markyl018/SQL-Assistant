using Microsoft.Data.Sqlite;
using SqlAssistant.Abstractions;
using SqlAssistant.Models;

namespace SqlAssistant.Services;

public sealed class HistoryStore : IHistoryStore
{
    private readonly string _connectionString;

    public HistoryStore(string sqliteFilePath)
    {
        _connectionString = new SqliteConnectionStringBuilder
        {
            DataSource = sqliteFilePath
        }.ToString();
    }

    public async Task InitializeAsync(CancellationToken cancellationToken)
    {
        await using var connection = new SqliteConnection(_connectionString);
        await connection.OpenAsync(cancellationToken);

        const string sql = """
CREATE TABLE IF NOT EXISTS QueryHistory (
    Id INTEGER PRIMARY KEY AUTOINCREMENT,
    CreatedAt TEXT NOT NULL,
    UserPrompt TEXT NOT NULL,
    SqlText TEXT NOT NULL,
    Status TEXT NOT NULL,
    ErrorMessage TEXT NULL,
    DurationMs INTEGER NOT NULL
);
""";

        await using var command = connection.CreateCommand();
        command.CommandText = sql;
        await command.ExecuteNonQueryAsync(cancellationToken);
    }

    public async Task AddAsync(string userPrompt, string sqlText, string status, int durationMs, string? errorMessage, CancellationToken cancellationToken)
    {
        await using var connection = new SqliteConnection(_connectionString);
        await connection.OpenAsync(cancellationToken);

        const string sql = """
INSERT INTO QueryHistory (CreatedAt, UserPrompt, SqlText, Status, ErrorMessage, DurationMs)
VALUES ($createdAt, $userPrompt, $sqlText, $status, $errorMessage, $durationMs);
""";

        await using var command = connection.CreateCommand();
        command.CommandText = sql;
        command.Parameters.AddWithValue("$createdAt", DateTimeOffset.UtcNow.ToString("O"));
        command.Parameters.AddWithValue("$userPrompt", userPrompt);
        command.Parameters.AddWithValue("$sqlText", sqlText);
        command.Parameters.AddWithValue("$status", status);
        command.Parameters.AddWithValue("$errorMessage", (object?)errorMessage ?? DBNull.Value);
        command.Parameters.AddWithValue("$durationMs", durationMs);

        await command.ExecuteNonQueryAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<QueryHistoryEntry>> GetLatestAsync(int limit, CancellationToken cancellationToken)
    {
        await using var connection = new SqliteConnection(_connectionString);
        await connection.OpenAsync(cancellationToken);

        const string sql = """
SELECT Id, CreatedAt, UserPrompt, SqlText, Status, ErrorMessage, DurationMs
FROM QueryHistory
ORDER BY Id DESC
LIMIT $limit;
""";

        await using var command = connection.CreateCommand();
        command.CommandText = sql;
        command.Parameters.AddWithValue("$limit", limit);

        var items = new List<QueryHistoryEntry>();
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);

        while (await reader.ReadAsync(cancellationToken))
        {
            items.Add(new QueryHistoryEntry
            {
                Id = reader.GetInt64(0),
                CreatedAt = DateTimeOffset.Parse(reader.GetString(1)),
                UserPrompt = reader.GetString(2),
                SqlText = reader.GetString(3),
                Status = reader.GetString(4),
                ErrorMessage = reader.IsDBNull(5) ? null : reader.GetString(5),
                DurationMs = reader.GetInt32(6)
            });
        }

        return items;
    }
}
