using SqlAssistant.Models;

namespace SqlAssistant.Abstractions;

public interface IDatabaseProvider
{
    string Name { get; }

    void SetConnectionString(string connectionString);

    Task<IReadOnlyList<TableInfo>> GetTablesAsync(CancellationToken cancellationToken);

    Task<IReadOnlyList<ColumnInfo>> GetColumnsAsync(CancellationToken cancellationToken);

    Task<IReadOnlyList<ForeignKeyInfo>> GetForeignKeysAsync(CancellationToken cancellationToken);

    Task<QueryExecutionResult> ExecuteQueryAsync(string sql, int timeoutSeconds, int maxRows, CancellationToken cancellationToken);
}
