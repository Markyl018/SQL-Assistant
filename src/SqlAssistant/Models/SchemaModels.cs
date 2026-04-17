namespace SqlAssistant.Models;

public sealed class TableInfo
{
    public required string Schema { get; init; }
    public required string Name { get; init; }
    public string? Description { get; init; }

    public string FullName => string.IsNullOrWhiteSpace(Schema) ? Name : $"{Schema}.{Name}";
}

public sealed class ColumnInfo
{
    public required string TableSchema { get; init; }
    public required string TableName { get; init; }
    public required string Name { get; init; }
    public required string DataType { get; init; }
    public bool IsNullable { get; init; }
    public int? MaxLength { get; init; }
}

public sealed class ForeignKeyInfo
{
    public required string SourceTable { get; init; }
    public required string SourceColumn { get; init; }
    public required string TargetTable { get; init; }
    public required string TargetColumn { get; init; }
}

public sealed class SchemaSnapshot
{
    public required IReadOnlyList<TableInfo> Tables { get; init; }
    public required IReadOnlyList<ColumnInfo> Columns { get; init; }
    public required IReadOnlyList<ForeignKeyInfo> ForeignKeys { get; init; }

    public IReadOnlyList<ColumnInfo> GetColumnsForTable(string tableName)
    {
        return Columns
            .Where(c => string.Equals(c.TableName, tableName, StringComparison.OrdinalIgnoreCase))
            .ToList();
    }
}
