using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using SqlAssistant.Abstractions;
using SqlAssistant.Models;

namespace SqlAssistant.Providers.Llm;

public sealed class OllamaProvider : ILLMProvider
{
    private readonly HttpClient _httpClient;
    private readonly int _maxTokens;
    private readonly double _temperature;
    private readonly int _requestTimeoutSeconds;
    private string _model;

    public OllamaProvider(HttpClient httpClient, LlmOptions options)
    {
        _httpClient = httpClient;
        _model = options.Model;
        _maxTokens = options.MaxTokens;
        _temperature = options.Temperature;
        _requestTimeoutSeconds = Math.Max(5, options.RequestTimeoutSeconds);

        _httpClient.BaseAddress = new Uri(options.Endpoint ?? "http://localhost:11434/");
    }

    public string Name => "Ollama";

    public string Model => _model;

    public void SetModel(string model)
    {
        _model = model;
    }

    public async Task<string> GenerateSqlAsync(string systemPrompt, string schemaText, string userPrompt, CancellationToken cancellationToken)
    {
        var ruJsonPrompt =
            "СХЕМА БАЗЫ ДАННЫХ:\n" + schemaText + "\n\n" +
            "ЗАПРОС ПОЛЬЗОВАТЕЛЯ:\n" + userPrompt + "\n\n" +
            "Верни строго JSON-объект формата:\n" +
            "{\"sql\":\"<SQL>\"}\n\n" +
            "Требования:\n" +
            "- Только один SQL SELECT/WITH запрос.\n" +
            "- Никакого markdown, комментариев, пояснений или дополнительных ключей JSON.\n" +
            "- Если запрос невалиден, верни: {\"sql\":\"ERROR: Invalid request\"}";

        var raw = await ChatAsync(systemPrompt, ruJsonPrompt, cancellationToken, requireJsonFormat: true);
        var sql = ExtractSqlFromModelOutput(raw);
        if (!IsError(sql))
        {
            return sql;
        }

        // Fallback 1: an English JSON prompt often works better for local models.
        var enJsonPrompt =
            "DATABASE SCHEMA:\n" + schemaText + "\n\n" +
            "USER REQUEST:\n" + userPrompt + "\n\n" +
            "Return strictly a JSON object with this exact shape:\n" +
            "{\"sql\":\"<SQL>\"}\n\n" +
            "Rules:\n" +
            "- Return exactly one SELECT or WITH query.\n" +
            "- No markdown, comments, explanations, or extra JSON keys.\n" +
            "- If request is unsafe/irrelevant, return {\"sql\":\"ERROR: Invalid request\"}.";

        raw = await ChatAsync(systemPrompt, enJsonPrompt, cancellationToken, requireJsonFormat: true);
        sql = ExtractSqlFromModelOutput(raw);
        if (!IsError(sql))
        {
            return sql;
        }

        // Fallback 2: plain SQL output (non-JSON) and then best-effort extraction.
        var plainSqlPrompt =
            "СХЕМА БАЗЫ ДАННЫХ:\n" + schemaText + "\n\n" +
            "ЗАПРОС ПОЛЬЗОВАТЕЛЯ:\n" + userPrompt + "\n\n" +
            "Верни только один SQL SELECT/WITH запрос без markdown и пояснений.";

        raw = await ChatAsync(systemPrompt, plainSqlPrompt, cancellationToken, requireJsonFormat: false);
        sql = ExtractSqlFromModelOutput(raw);
        return sql;
    }

    public async Task<string> ExplainSqlAsync(string sql, CancellationToken cancellationToken)
    {
        const string system = "Ты объясняешь SQL коротко и понятно на русском языке. Без markdown.";
        var user = $"Объясни логику SQL-запроса:\n{sql}";
        return await ChatAsync(system, user, cancellationToken);
    }

    private async Task<string> ChatAsync(string systemPrompt, string userPrompt, CancellationToken cancellationToken, bool requireJsonFormat = false)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, "api/chat");

        var payload = new Dictionary<string, object?>
        {
            ["model"] = _model,
            ["stream"] = false,
            ["think"] = false,
            ["options"] = new Dictionary<string, object?>
            {
                ["temperature"] = _temperature,
                ["num_predict"] = _maxTokens
            },
            ["messages"] = new object[]
            {
                new { role = "system", content = systemPrompt },
                new { role = "user", content = userPrompt }
            }
        };

        if (requireJsonFormat)
        {
            payload["format"] = "json";
        }

        request.Content = new StringContent(JsonSerializer.Serialize(payload), Encoding.UTF8, "application/json");

        using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeoutCts.CancelAfter(TimeSpan.FromSeconds(_requestTimeoutSeconds));

        HttpResponseMessage response;
        string json;

        try
        {
            response = await _httpClient.SendAsync(request, timeoutCts.Token);
            json = await response.Content.ReadAsStringAsync(timeoutCts.Token);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return "ERROR: Invalid request";
        }

        if (!response.IsSuccessStatusCode)
        {
            return "ERROR: Invalid request";
        }

        using var responseDisposable = response;
        using var doc = JsonDocument.Parse(json);
        if (!doc.RootElement.TryGetProperty("message", out var message)
            || !message.TryGetProperty("content", out var contentElement))
        {
            return "ERROR: Invalid request";
        }

        var content = contentElement.GetString();
        if (!string.IsNullOrWhiteSpace(content))
        {
            return content.Trim();
        }

        // qwen3.x in Ollama may place output in `thinking` and leave `content` empty.
        if (message.TryGetProperty("thinking", out var thinkingElement))
        {
            var thinking = thinkingElement.GetString();
            if (!string.IsNullOrWhiteSpace(thinking))
            {
                return thinking.Trim();
            }
        }

        return "ERROR: Invalid request";
    }

    private static string ExtractSqlFromModelOutput(string raw)
    {
        if (string.IsNullOrWhiteSpace(raw))
        {
            return "ERROR: Invalid request";
        }

        var text = raw.Trim();
        if (text.StartsWith("ERROR:", StringComparison.OrdinalIgnoreCase))
        {
            return text;
        }

        // Some local models emit hidden reasoning blocks; strip them.
        text = Regex.Replace(text, "<think>[\\s\\S]*?</think>", string.Empty, RegexOptions.IgnoreCase).Trim();

        if (TryExtractSqlFromJson(text, out var jsonSql))
        {
            return jsonSql;
        }

        var blocks = Regex.Matches(text, "```(?:sql)?\\s*([\\s\\S]*?)```", RegexOptions.IgnoreCase);
        for (var i = blocks.Count - 1; i >= 0; i--)
        {
            var candidate = blocks[i].Groups[1].Value.Trim();
            if (Regex.IsMatch(candidate, "\\b(select|with)\\b", RegexOptions.IgnoreCase))
            {
                return candidate;
            }
        }

        var sqlStart = Regex.Match(text, "\\b(select|with)\\b[\\s\\S]*", RegexOptions.IgnoreCase);
        if (sqlStart.Success)
        {
            return sqlStart.Value.Trim();
        }

        return "ERROR: Invalid request";
    }

    private static bool TryExtractSqlFromJson(string text, out string sql)
    {
        sql = string.Empty;

        try
        {
            using var doc = JsonDocument.Parse(text);
            if (TryFindSqlValue(doc.RootElement, out var rawSql) && !string.IsNullOrWhiteSpace(rawSql))
            {
                sql = rawSql.Trim();
                return true;
            }

            return false;
        }
        catch
        {
            return false;
        }
    }

    private static bool TryFindSqlValue(JsonElement element, out string sql)
    {
        sql = string.Empty;

        if (element.ValueKind == JsonValueKind.Object)
        {
            if (element.TryGetProperty("sql", out var sqlElement)
                && sqlElement.ValueKind == JsonValueKind.String)
            {
                var candidate = sqlElement.GetString();
                if (!string.IsNullOrWhiteSpace(candidate))
                {
                    sql = candidate.Trim();
                    return true;
                }
            }

            foreach (var property in element.EnumerateObject())
            {
                if (TryFindSqlValue(property.Value, out sql))
                {
                    return true;
                }
            }

            return false;
        }

        if (element.ValueKind == JsonValueKind.Array)
        {
            foreach (var item in element.EnumerateArray())
            {
                if (TryFindSqlValue(item, out sql))
                {
                    return true;
                }
            }

            return false;
        }

        if (element.ValueKind == JsonValueKind.String)
        {
            var str = element.GetString();
            if (string.IsNullOrWhiteSpace(str))
            {
                return false;
            }

            var trimmed = str.Trim();
            if ((trimmed.StartsWith("{", StringComparison.Ordinal) && trimmed.EndsWith("}", StringComparison.Ordinal))
                || (trimmed.StartsWith("[", StringComparison.Ordinal) && trimmed.EndsWith("]", StringComparison.Ordinal)))
            {
                if (TryExtractSqlFromJson(trimmed, out sql))
                {
                    return true;
                }
            }
        }

        return false;
    }

    private static bool IsError(string sql)
    {
        return string.IsNullOrWhiteSpace(sql)
            || sql.StartsWith("ERROR:", StringComparison.OrdinalIgnoreCase);
    }
}
