namespace SqlAssistant.Models;

public sealed class QueryExecutionResult
{
    public required IReadOnlyList<string> Columns { get; init; }
    public required IReadOnlyList<IReadOnlyDictionary<string, object?>> Rows { get; init; }
    public required TimeSpan Elapsed { get; init; }
}

public sealed class QueryHistoryEntry
{
    public long Id { get; init; }
    public required DateTimeOffset CreatedAt { get; init; }
    public required string UserPrompt { get; init; }
    public required string SqlText { get; init; }
    public required string Status { get; init; }
    public string? ErrorMessage { get; init; }
    public int DurationMs { get; init; }
}
