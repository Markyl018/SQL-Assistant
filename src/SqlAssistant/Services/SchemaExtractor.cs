using SqlAssistant.Abstractions;
using SqlAssistant.Models;

namespace SqlAssistant.Services;

public sealed class SchemaExtractor
{
    private readonly IDatabaseProvider _databaseProvider;
    private SchemaSnapshot? _cache;

    public SchemaExtractor(IDatabaseProvider databaseProvider)
    {
        _databaseProvider = databaseProvider;
    }

    public async Task<SchemaSnapshot> GetSnapshotAsync(bool forceRefresh, CancellationToken cancellationToken)
    {
        if (!forceRefresh && _cache is not null)
        {
            return _cache;
        }

        var tables = await _databaseProvider.GetTablesAsync(cancellationToken);
        var columns = await _databaseProvider.GetColumnsAsync(cancellationToken);
        var fks = await _databaseProvider.GetForeignKeysAsync(cancellationToken);

        _cache = new SchemaSnapshot
        {
            Tables = tables,
            Columns = columns,
            ForeignKeys = fks
        };

        return _cache;
    }

    public void InvalidateCache()
    {
        _cache = null;
    }
}
