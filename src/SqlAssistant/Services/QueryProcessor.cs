using SqlAssistant.Abstractions;
using SqlAssistant.Models;
using System.Text.RegularExpressions;

namespace SqlAssistant.Services;

public sealed class QueryProcessor
{
    private readonly IDatabaseProvider _databaseProvider;
    private readonly ILLMProvider _llmProvider;
    private readonly SchemaExtractor _schemaExtractor;
    private readonly PromptBuilder _promptBuilder;
    private readonly SqlValidator _validator;
    private readonly IHistoryStore _historyStore;
    private readonly SecurityOptions _securityOptions;
    private readonly bool _enableHeuristicFallback;

    public QueryProcessor(
        IDatabaseProvider databaseProvider,
        ILLMProvider llmProvider,
        SchemaExtractor schemaExtractor,
        PromptBuilder promptBuilder,
        SqlValidator validator,
        IHistoryStore historyStore,
        SecurityOptions securityOptions,
        bool enableHeuristicFallback = false)
    {
        _databaseProvider = databaseProvider;
        _llmProvider = llmProvider;
        _schemaExtractor = schemaExtractor;
        _promptBuilder = promptBuilder;
        _validator = validator;
        _historyStore = historyStore;
        _securityOptions = securityOptions;
        _enableHeuristicFallback = enableHeuristicFallback;
    }

    public string? LastGeneratedSql { get; private set; }

    public QueryExecutionResult? LastResult { get; private set; }

    public async Task<SchemaSnapshot> GetSchemaAsync(bool forceRefresh, CancellationToken cancellationToken)
    {
        return await _schemaExtractor.GetSnapshotAsync(forceRefresh, cancellationToken);
    }

    public void UpdateConnectionString(string connectionString)
    {
        _databaseProvider.SetConnectionString(connectionString);
        _schemaExtractor.InvalidateCache();
    }

    public void UpdateModel(string model)
    {
        _llmProvider.SetModel(model);
    }

    public async Task<(bool Success, string Message, string? Sql, QueryExecutionResult? Result)> ProcessNaturalLanguageQueryAsync(string userPrompt, CancellationToken cancellationToken)
    {
        var schema = await _schemaExtractor.GetSnapshotAsync(forceRefresh: false, cancellationToken);
        var systemPrompt = _promptBuilder.BuildSystemPrompt();
        var schemaText = _promptBuilder.BuildSchemaText(schema);

        var sqlSource = "LLM";
        var sql = await _llmProvider.GenerateSqlAsync(systemPrompt, schemaText, userPrompt, cancellationToken);
        LastGeneratedSql = sql;

        if (sql.StartsWith("ERROR:", StringComparison.OrdinalIgnoreCase))
        {
            if (!_enableHeuristicFallback || !TryBuildHeuristicSql(userPrompt, schema, out var heuristicSql))
            {
                await _historyStore.AddAsync(userPrompt, sql, "Rejected", 0, "LLM rejected request", cancellationToken);
                return (false, "Модель отклонила запрос как небезопасный или нерелевантный.", sql, null);
            }

            sql = heuristicSql;
            sqlSource = "Heuristic";
            LastGeneratedSql = sql;
        }

        sql = NormalizeSqlForProvider(sql);
        LastGeneratedSql = sql;

        var validation = _validator.Validate(sql, schema, _securityOptions.AllowOnlySelect);
        if (!validation.IsValid)
        {
            if (!_enableHeuristicFallback || !TryBuildHeuristicSql(userPrompt, schema, out var heuristicSql))
            {
                await _historyStore.AddAsync(userPrompt, sql, "Rejected", 0, validation.Error, cancellationToken);
                return (false, validation.Error ?? "Ошибка валидации SQL.", sql, null);
            }

            sql = heuristicSql;
            sqlSource = "Heuristic";
            LastGeneratedSql = sql;

            sql = NormalizeSqlForProvider(sql);
            LastGeneratedSql = sql;

            validation = _validator.Validate(sql, schema, _securityOptions.AllowOnlySelect);
            if (!validation.IsValid)
            {
                await _historyStore.AddAsync(userPrompt, sql, "Rejected", 0, validation.Error, cancellationToken);
                return (false, validation.Error ?? "Ошибка валидации SQL.", sql, null);
            }
        }

        try
        {
            var result = await _databaseProvider.ExecuteQueryAsync(
                sql,
                _securityOptions.QueryTimeoutSeconds,
                _securityOptions.MaxResultRows,
                cancellationToken);

            LastResult = result;
            await _historyStore.AddAsync(userPrompt, sql, "Success", (int)result.Elapsed.TotalMilliseconds, null, cancellationToken);

            return (true, $"Запрос выполнен успешно. Источник SQL: {sqlSource}", sql, result);
        }
        catch (Exception ex)
        {
            await _historyStore.AddAsync(userPrompt, sql, "Error", 0, ex.Message, cancellationToken);
            return (false, $"Ошибка выполнения SQL: {ex.Message}", sql, null);
        }
    }

    public async Task<(bool Success, string Message, QueryExecutionResult? Result)> ExecuteSqlAsync(string sql, string sourcePrompt, CancellationToken cancellationToken)
    {
        sql = NormalizeSqlForProvider(sql);

        var schema = await _schemaExtractor.GetSnapshotAsync(forceRefresh: false, cancellationToken);
        var validation = _validator.Validate(sql, schema, _securityOptions.AllowOnlySelect);
        if (!validation.IsValid)
        {
            return (false, validation.Error ?? "Ошибка валидации SQL.", null);
        }

        try
        {
            var result = await _databaseProvider.ExecuteQueryAsync(
                sql,
                _securityOptions.QueryTimeoutSeconds,
                _securityOptions.MaxResultRows,
                cancellationToken);

            LastGeneratedSql = sql;
            LastResult = result;
            await _historyStore.AddAsync(sourcePrompt, sql, "Success", (int)result.Elapsed.TotalMilliseconds, null, cancellationToken);
            return (true, "SQL выполнен успешно.", result);
        }
        catch (Exception ex)
        {
            await _historyStore.AddAsync(sourcePrompt, sql, "Error", 0, ex.Message, cancellationToken);
            return (false, ex.Message, null);
        }
    }

    public async Task<string> ExplainLastSqlAsync(CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(LastGeneratedSql))
        {
            return "Нет SQL для объяснения. Сначала выполните запрос.";
        }

        return await _llmProvider.ExplainSqlAsync(LastGeneratedSql, cancellationToken);
    }

    public Task<IReadOnlyList<QueryHistoryEntry>> GetHistoryAsync(CancellationToken cancellationToken)
    {
        return _historyStore.GetLatestAsync(20, cancellationToken);
    }

    private static bool TryBuildHeuristicSql(string userPrompt, SchemaSnapshot schema, out string sql)
    {
        sql = string.Empty;
        var text = userPrompt.Trim().ToLowerInvariant();

        var customers = schema.Tables.FirstOrDefault(t => string.Equals(t.Name, "Customers", StringComparison.OrdinalIgnoreCase));
        var orders = schema.Tables.FirstOrDefault(t => string.Equals(t.Name, "Orders", StringComparison.OrdinalIgnoreCase));

        if (customers is null && text.Contains("клиент"))
        {
            return false;
        }

        if (text.Contains("топ") && text.Contains("клиент"))
        {
            if (customers is null || orders is null)
            {
                return false;
            }

            var m = Regex.Match(text, @"топ\D*(\d+)");
            var n = m.Success && int.TryParse(m.Groups[1].Value, out var parsed) ? parsed : 10;
            n = Math.Clamp(n, 1, 1000);

            sql = $"SELECT c.[Name] AS CustomerName, SUM(o.[TotalAmount]) AS TotalSpent " +
                  $"FROM [{customers.Name}] c INNER JOIN [{orders.Name}] o ON c.[Id] = o.[CustomerId] " +
                  $"GROUP BY c.[Name] ORDER BY TotalSpent DESC LIMIT {n};";
            return true;
        }

        if (text.Contains("сумм") && text.Contains("прод") && text.Contains("клиент"))
        {
            if (customers is null || orders is null)
            {
                return false;
            }

            sql = $"SELECT c.[Name] AS CustomerName, SUM(o.[TotalAmount]) AS TotalSpent " +
                  $"FROM [{customers.Name}] c INNER JOIN [{orders.Name}] o ON c.[Id] = o.[CustomerId] " +
                  $"GROUP BY c.[Name] ORDER BY TotalSpent DESC;";
            return true;
        }

        if ((text.Contains("все") || text.Contains("покажи")) && text.Contains("клиент"))
        {
            if (customers is null)
            {
                return false;
            }

            sql = $"SELECT [Id], [Name], [City] FROM [{customers.Name}] ORDER BY [Id] LIMIT 100;";
            return true;
        }

        return false;
    }

    private string NormalizeSqlForProvider(string sql)
    {
        if (!string.Equals(_databaseProvider.Name, "Sqlite", StringComparison.OrdinalIgnoreCase))
        {
            return sql;
        }

        var topMatch = Regex.Match(sql, @"^\s*select\s+top\s+(\d+)\s+", RegexOptions.IgnoreCase);
        if (!topMatch.Success)
        {
            return sql;
        }

        var limit = topMatch.Groups[1].Value;
        var withoutTop = Regex.Replace(sql, @"^\s*select\s+top\s+\d+\s+", "SELECT ", RegexOptions.IgnoreCase);

        if (Regex.IsMatch(withoutTop, @"\blimit\s+\d+\b", RegexOptions.IgnoreCase))
        {
            return withoutTop;
        }

        var trimmed = withoutTop.TrimEnd();
        if (trimmed.EndsWith(';'))
        {
            trimmed = trimmed[..^1].TrimEnd();
        }

        return $"{trimmed} LIMIT {limit};";
    }
}
