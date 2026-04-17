using Npgsql;
using SqlAssistant.Models;

namespace SqlAssistant.Providers.Database;

public sealed class PostgreSqlProvider : DbProviderBase
{
    public PostgreSqlProvider(string connectionString)
        : base("PostgreSql", connectionString)
    {
    }

    protected override NpgsqlConnection CreateConnection() => new(ConnectionString);

    public override async Task<IReadOnlyList<TableInfo>> GetTablesAsync(CancellationToken cancellationToken)
    {
        const string sql = """
SELECT table_schema, table_name
FROM information_schema.tables
WHERE table_schema NOT IN ('pg_catalog', 'information_schema')
  AND table_type IN ('BASE TABLE', 'VIEW')
ORDER BY table_schema, table_name;
""";

        await using var connection = CreateConnection();
        await connection.OpenAsync(cancellationToken);
        await using var command = new NpgsqlCommand(sql, connection);
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);

        var tables = new List<TableInfo>();
        while (await reader.ReadAsync(cancellationToken))
        {
            tables.Add(new TableInfo
            {
                Schema = reader.GetString(0),
                Name = reader.GetString(1)
            });
        }

        return tables;
    }

    public override async Task<IReadOnlyList<ColumnInfo>> GetColumnsAsync(CancellationToken cancellationToken)
    {
        const string sql = """
SELECT table_schema, table_name, column_name, data_type, is_nullable, character_maximum_length
FROM information_schema.columns
WHERE table_schema NOT IN ('pg_catalog', 'information_schema')
ORDER BY table_schema, table_name, ordinal_position;
""";

        await using var connection = CreateConnection();
        await connection.OpenAsync(cancellationToken);
        await using var command = new NpgsqlCommand(sql, connection);
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);

        var columns = new List<ColumnInfo>();
        while (await reader.ReadAsync(cancellationToken))
        {
            columns.Add(new ColumnInfo
            {
                TableSchema = reader.GetString(0),
                TableName = reader.GetString(1),
                Name = reader.GetString(2),
                DataType = reader.GetString(3),
                IsNullable = string.Equals(reader.GetString(4), "YES", StringComparison.OrdinalIgnoreCase),
                MaxLength = reader.IsDBNull(5) ? null : reader.GetInt32(5)
            });
        }

        return columns;
    }

    public override async Task<IReadOnlyList<ForeignKeyInfo>> GetForeignKeysAsync(CancellationToken cancellationToken)
    {
        const string sql = """
SELECT
    tc.table_name AS source_table,
    kcu.column_name AS source_column,
    ccu.table_name AS target_table,
    ccu.column_name AS target_column
FROM information_schema.table_constraints tc
JOIN information_schema.key_column_usage kcu ON tc.constraint_name = kcu.constraint_name
JOIN information_schema.constraint_column_usage ccu ON ccu.constraint_name = tc.constraint_name
WHERE tc.constraint_type = 'FOREIGN KEY';
""";

        await using var connection = CreateConnection();
        await connection.OpenAsync(cancellationToken);
        await using var command = new NpgsqlCommand(sql, connection);
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);

        var fks = new List<ForeignKeyInfo>();
        while (await reader.ReadAsync(cancellationToken))
        {
            fks.Add(new ForeignKeyInfo
            {
                SourceTable = reader.GetString(0),
                SourceColumn = reader.GetString(1),
                TargetTable = reader.GetString(2),
                TargetColumn = reader.GetString(3)
            });
        }

        return fks;
    }
}
