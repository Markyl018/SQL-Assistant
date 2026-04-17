using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using SqlAssistant.Abstractions;
using SqlAssistant.Models;

namespace SqlAssistant.Providers.Llm;

public sealed class OpenAiProvider : ILLMProvider
{
    private readonly HttpClient _httpClient;
    private readonly string _apiKey;
    private readonly int _maxTokens;
    private readonly double _temperature;
    private string _model;

    public OpenAiProvider(HttpClient httpClient, LlmOptions options)
    {
        _httpClient = httpClient;
        _apiKey = ResolveApiKey(options.ApiKey);
        _model = options.Model;
        _maxTokens = options.MaxTokens;
        _temperature = options.Temperature;

        _httpClient.BaseAddress = new Uri(options.Endpoint ?? "https://api.openai.com/");
    }

    public string Name => "OpenAI";

    public string Model => _model;

    public void SetModel(string model)
    {
        _model = model;
    }

    public async Task<string> GenerateSqlAsync(string systemPrompt, string schemaText, string userPrompt, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(_apiKey))
        {
            return "ERROR: Invalid request";
        }

        var prompt = $"СХЕМА БАЗЫ ДАННЫХ:\n{schemaText}\n\nЗАПРОС ПОЛЬЗОВАТЕЛЯ:\n{userPrompt}";

        return await ChatAsync(systemPrompt, prompt, cancellationToken);
    }

    public async Task<string> ExplainSqlAsync(string sql, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(_apiKey))
        {
            return "LLM provider is not configured. Configure API keys and provider in appsettings.json.";
        }

        const string system = "Ты объясняешь SQL коротко и понятно на русском языке. Без markdown.";
        var user = $"Объясни логику SQL-запроса:\n{sql}";
        return await ChatAsync(system, user, cancellationToken);
    }

    private async Task<string> ChatAsync(string systemPrompt, string userPrompt, CancellationToken cancellationToken)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, "v1/chat/completions");
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", _apiKey);

        var payload = new
        {
            model = _model,
            temperature = _temperature,
            max_tokens = _maxTokens,
            messages = new object[]
            {
                new { role = "system", content = systemPrompt },
                new { role = "user", content = userPrompt }
            }
        };

        request.Content = new StringContent(JsonSerializer.Serialize(payload), Encoding.UTF8, "application/json");

        using var response = await _httpClient.SendAsync(request, cancellationToken);
        var json = await response.Content.ReadAsStringAsync(cancellationToken);

        if (!response.IsSuccessStatusCode)
        {
            return "ERROR: Invalid request";
        }

        using var doc = JsonDocument.Parse(json);
        if (!doc.RootElement.TryGetProperty("choices", out var choices) || choices.GetArrayLength() == 0)
        {
            return "ERROR: Invalid request";
        }

        var content = choices[0].GetProperty("message").GetProperty("content").GetString();
        return (content ?? "ERROR: Invalid request").Trim();
    }

    private static string ResolveApiKey(string configured)
    {
        if (string.IsNullOrWhiteSpace(configured))
        {
            return string.Empty;
        }

        if (configured.StartsWith("ENV:", StringComparison.OrdinalIgnoreCase))
        {
            var envName = configured.Substring("ENV:".Length);
            return Environment.GetEnvironmentVariable(envName) ?? string.Empty;
        }

        return configured;
    }
}
