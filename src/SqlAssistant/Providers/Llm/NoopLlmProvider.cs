using SqlAssistant.Abstractions;

namespace SqlAssistant.Providers.Llm;

public sealed class NoopLlmProvider : ILLMProvider
{
    private string _model;

    public NoopLlmProvider(string name, string model)
    {
        Name = name;
        _model = model;
    }

    public string Name { get; }

    public string Model => _model;

    public void SetModel(string model)
    {
        _model = model;
    }

    public Task<string> GenerateSqlAsync(string systemPrompt, string schemaText, string userPrompt, CancellationToken cancellationToken)
    {
        return Task.FromResult("ERROR: Invalid request");
    }

    public Task<string> ExplainSqlAsync(string sql, CancellationToken cancellationToken)
    {
        return Task.FromResult("LLM provider is not configured. Configure API keys and provider in appsettings.json.");
    }
}
