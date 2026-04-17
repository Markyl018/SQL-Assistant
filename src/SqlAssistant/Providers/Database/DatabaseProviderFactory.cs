using SqlAssistant.Abstractions;
using SqlAssistant.Models;

namespace SqlAssistant.Providers.Database;

public static class DatabaseProviderFactory
{
    public static IDatabaseProvider Create(DatabaseOptions options)
    {
        return options.Provider.Trim().ToLowerInvariant() switch
        {
            "sqlserver" or "mssql" => new SqlServerProvider(options.ConnectionString),
            "postgres" or "postgresql" => new PostgreSqlProvider(options.ConnectionString),
            "sqlite" => new SqliteProvider(options.ConnectionString),
            _ => throw new NotSupportedException($"Database provider '{options.Provider}' is not supported.")
        };
    }
}
