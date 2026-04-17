using Microsoft.Data.SqlClient;
using SqlAssistant.Models;

namespace SqlAssistant.Providers.Database;

public sealed class SqlServerProvider : DbProviderBase
{
    public SqlServerProvider(string connectionString)
        : base("SqlServer", connectionString)
    {
    }

    protected override SqlConnection CreateConnection() => new(ConnectionString);

    public override async Task<IReadOnlyList<TableInfo>> GetTablesAsync(CancellationToken cancellationToken)
    {
        const string sql = """
SELECT TABLE_SCHEMA, TABLE_NAME
FROM INFORMATION_SCHEMA.TABLES
WHERE TABLE_TYPE IN ('BASE TABLE', 'VIEW')
ORDER BY TABLE_SCHEMA, TABLE_NAME;
""";

        await using var connection = CreateConnection();
        await connection.OpenAsync(cancellationToken);
        await using var command = new SqlCommand(sql, connection);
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
SELECT TABLE_SCHEMA, TABLE_NAME, COLUMN_NAME, DATA_TYPE, IS_NULLABLE,
       CHARACTER_MAXIMUM_LENGTH
FROM INFORMATION_SCHEMA.COLUMNS
ORDER BY TABLE_SCHEMA, TABLE_NAME, ORDINAL_POSITION;
""";

        await using var connection = CreateConnection();
        await connection.OpenAsync(cancellationToken);
        await using var command = new SqlCommand(sql, connection);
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
    parent_t.name AS SourceTable,
    parent_c.name AS SourceColumn,
    ref_t.name AS TargetTable,
    ref_c.name AS TargetColumn
FROM sys.foreign_key_columns fkc
INNER JOIN sys.tables parent_t ON fkc.parent_object_id = parent_t.object_id
INNER JOIN sys.columns parent_c ON fkc.parent_object_id = parent_c.object_id AND fkc.parent_column_id = parent_c.column_id
INNER JOIN sys.tables ref_t ON fkc.referenced_object_id = ref_t.object_id
INNER JOIN sys.columns ref_c ON fkc.referenced_object_id = ref_c.object_id AND fkc.referenced_column_id = ref_c.column_id;
""";

        await using var connection = CreateConnection();
        await connection.OpenAsync(cancellationToken);
        await using var command = new SqlCommand(sql, connection);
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
