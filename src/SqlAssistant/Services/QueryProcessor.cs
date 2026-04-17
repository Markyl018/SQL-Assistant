using SqlAssistant.Abstractions;
using SqlAssistant.Models;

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

    public QueryProcessor(
        IDatabaseProvider databaseProvider,
        ILLMProvider llmProvider,
        SchemaExtractor schemaExtractor,
        PromptBuilder promptBuilder,
        SqlValidator validator,
        IHistoryStore historyStore,
        SecurityOptions securityOptions)
    {
        _databaseProvider = databaseProvider;
        _llmProvider = llmProvider;
        _schemaExtractor = schemaExtractor;
        _promptBuilder = promptBuilder;
        _validator = validator;
        _historyStore = historyStore;
        _securityOptions = securityOptions;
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

        var sql = await _llmProvider.GenerateSqlAsync(systemPrompt, schemaText, userPrompt, cancellationToken);
        LastGeneratedSql = sql;

        if (sql.StartsWith("ERROR:", StringComparison.OrdinalIgnoreCase))
        {
            await _historyStore.AddAsync(userPrompt, sql, "Rejected", 0, "LLM rejected request", cancellationToken);
            return (false, "Модель отклонила запрос как небезопасный или нерелевантный.", sql, null);
        }

        var validation = _validator.Validate(sql, schema, _securityOptions.AllowOnlySelect);
        if (!validation.IsValid)
        {
            await _historyStore.AddAsync(userPrompt, sql, "Rejected", 0, validation.Error, cancellationToken);
            return (false, validation.Error ?? "Ошибка валидации SQL.", sql, null);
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

            return (true, "Запрос выполнен успешно.", sql, result);
        }
        catch (Exception ex)
        {
            await _historyStore.AddAsync(userPrompt, sql, "Error", 0, ex.Message, cancellationToken);
            return (false, $"Ошибка выполнения SQL: {ex.Message}", sql, null);
        }
    }

    public async Task<(bool Success, string Message, QueryExecutionResult? Result)> ExecuteSqlAsync(string sql, string sourcePrompt, CancellationToken cancellationToken)
    {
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
}
