using SqlAssistant.Models;

namespace SqlAssistant.Abstractions;

public interface IHistoryStore
{
    Task InitializeAsync(CancellationToken cancellationToken);

    Task AddAsync(string userPrompt, string sqlText, string status, int durationMs, string? errorMessage, CancellationToken cancellationToken);

    Task<IReadOnlyList<QueryHistoryEntry>> GetLatestAsync(int limit, CancellationToken cancellationToken);
}
