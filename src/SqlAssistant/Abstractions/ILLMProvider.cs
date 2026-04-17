namespace SqlAssistant.Abstractions;

public interface ILLMProvider
{
    string Name { get; }

    string Model { get; }

    void SetModel(string model);

    Task<string> GenerateSqlAsync(string systemPrompt, string schemaText, string userPrompt, CancellationToken cancellationToken);

    Task<string> ExplainSqlAsync(string sql, CancellationToken cancellationToken);
}
