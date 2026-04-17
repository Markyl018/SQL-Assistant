using Microsoft.Data.Sqlite;
using SqlAssistant.Models;

namespace SqlAssistant.Providers.Database;

public sealed class SqliteProvider : DbProviderBase
{
    public SqliteProvider(string connectionString)
        : base("Sqlite", connectionString)
    {
    }

    protected override SqliteConnection CreateConnection() => new(ConnectionString);

    public override async Task<IReadOnlyList<TableInfo>> GetTablesAsync(CancellationToken cancellationToken)
    {
        const string sql = """
SELECT name
FROM sqlite_master
WHERE type IN ('table', 'view')
  AND name NOT LIKE 'sqlite_%'
ORDER BY name;
""";

        await using var connection = CreateConnection();
        await connection.OpenAsync(cancellationToken);
        await using var command = new SqliteCommand(sql, connection);
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);

        var tables = new List<TableInfo>();
        while (await reader.ReadAsync(cancellationToken))
        {
            tables.Add(new TableInfo
            {
                Schema = "main",
                Name = reader.GetString(0)
            });
        }

        return tables;
    }

    public override async Task<IReadOnlyList<ColumnInfo>> GetColumnsAsync(CancellationToken cancellationToken)
    {
        var tables = await GetTablesAsync(cancellationToken);
        var result = new List<ColumnInfo>();

        await using var connection = CreateConnection();
        await connection.OpenAsync(cancellationToken);

        foreach (var table in tables)
        {
            await using var command = connection.CreateCommand();
            command.CommandText = $"PRAGMA table_info([{table.Name}]);";
            await using var reader = await command.ExecuteReaderAsync(cancellationToken);

            while (await reader.ReadAsync(cancellationToken))
            {
                result.Add(new ColumnInfo
                {
                    TableSchema = "main",
                    TableName = table.Name,
                    Name = reader.GetString(1),
                    DataType = reader.IsDBNull(2) ? "TEXT" : reader.GetString(2),
                    IsNullable = reader.GetInt32(3) == 0,
                    MaxLength = null
                });
            }
        }

        return result;
    }

    public override Task<IReadOnlyList<ForeignKeyInfo>> GetForeignKeysAsync(CancellationToken cancellationToken)
    {
        return Task.FromResult<IReadOnlyList<ForeignKeyInfo>>(new List<ForeignKeyInfo>());
    }
}
