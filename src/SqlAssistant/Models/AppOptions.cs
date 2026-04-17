namespace SqlAssistant.Models;

public sealed class AppOptions
{
    public DatabaseOptions Database { get; init; } = new();
    public LlmOptions LLM { get; init; } = new();
    public SecurityOptions Security { get; init; } = new();
    public LoggingOptions Logging { get; init; } = new();
}

public sealed class DatabaseOptions
{
    public string Provider { get; set; } = "SqlServer";
    public string ConnectionString { get; set; } = string.Empty;
}

public sealed class LlmOptions
{
    public string Provider { get; set; } = "OpenAI";
    public string ApiKey { get; set; } = "ENV:OPENAI_API_KEY";
    public string Model { get; set; } = "gpt-4o";
    public int MaxTokens { get; set; } = 500;
    public double Temperature { get; set; } = 0.1;
    public int RequestTimeoutSeconds { get; set; } = 40;
    public bool EnableHeuristicFallback { get; set; } = false;
    public string? Endpoint { get; set; }
}

public sealed class SecurityOptions
{
    public bool AllowOnlySelect { get; set; } = true;
    public int QueryTimeoutSeconds { get; set; } = 30;
    public int MaxResultRows { get; set; } = 1000;
}

public sealed class LoggingOptions
{
    public string Level { get; set; } = "Information";
    public string FilePath { get; set; } = "logs/sql-assistant-.log";
}
