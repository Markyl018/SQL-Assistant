using System.Data.Common;
using System.Diagnostics;
using SqlAssistant.Abstractions;
using SqlAssistant.Models;

namespace SqlAssistant.Providers.Database;

public abstract class DbProviderBase : IDatabaseProvider
{
    private string _connectionString;

    protected DbProviderBase(string name, string connectionString)
    {
        Name = name;
        _connectionString = connectionString;
    }

    public string Name { get; }

    public void SetConnectionString(string connectionString)
    {
        _connectionString = connectionString;
    }

    protected string ConnectionString => _connectionString;

    protected abstract DbConnection CreateConnection();

    public abstract Task<IReadOnlyList<TableInfo>> GetTablesAsync(CancellationToken cancellationToken);

    public abstract Task<IReadOnlyList<ColumnInfo>> GetColumnsAsync(CancellationToken cancellationToken);

    public abstract Task<IReadOnlyList<ForeignKeyInfo>> GetForeignKeysAsync(CancellationToken cancellationToken);

    public async Task<QueryExecutionResult> ExecuteQueryAsync(string sql, int timeoutSeconds, int maxRows, CancellationToken cancellationToken)
    {
        await using var connection = CreateConnection();
        await connection.OpenAsync(cancellationToken);

        await using var command = connection.CreateCommand();
        command.CommandText = sql;
        command.CommandTimeout = timeoutSeconds;

        var stopwatch = Stopwatch.StartNew();
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);

        var columns = Enumerable.Range(0, reader.FieldCount)
            .Select(reader.GetName)
            .ToList();

        var rows = new List<IReadOnlyDictionary<string, object?>>();
        while (await reader.ReadAsync(cancellationToken) && rows.Count < maxRows)
        {
            var row = new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase);
            foreach (var col in columns)
            {
                row[col] = reader[col] is DBNull ? null : reader[col];
            }
            rows.Add(row);
        }

        stopwatch.Stop();

        return new QueryExecutionResult
        {
            Columns = columns,
            Rows = rows,
            Elapsed = stopwatch.Elapsed
        };
    }
}
