using System.Text;
using System.Text.Json;
using SqlAssistant.Abstractions;
using SqlAssistant.Models;

namespace SqlAssistant.Providers.Llm;

public sealed class OllamaProvider : ILLMProvider
{
    private readonly HttpClient _httpClient;
    private readonly int _maxTokens;
    private readonly double _temperature;
    private string _model;

    public OllamaProvider(HttpClient httpClient, LlmOptions options)
    {
        _httpClient = httpClient;
        _model = options.Model;
        _maxTokens = options.MaxTokens;
        _temperature = options.Temperature;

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
        var prompt = $"СХЕМА БАЗЫ ДАННЫХ:\n{schemaText}\n\nЗАПРОС ПОЛЬЗОВАТЕЛЯ:\n{userPrompt}";
        return await ChatAsync(systemPrompt, prompt, cancellationToken);
    }

    public async Task<string> ExplainSqlAsync(string sql, CancellationToken cancellationToken)
    {
        const string system = "Ты объясняешь SQL коротко и понятно на русском языке. Без markdown.";
        var user = $"Объясни логику SQL-запроса:\n{sql}";
        return await ChatAsync(system, user, cancellationToken);
    }

    private async Task<string> ChatAsync(string systemPrompt, string userPrompt, CancellationToken cancellationToken)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, "api/chat");

        var payload = new
        {
            model = _model,
            stream = false,
            options = new
            {
                temperature = _temperature,
                num_predict = _maxTokens
            },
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
        if (!doc.RootElement.TryGetProperty("message", out var message)
            || !message.TryGetProperty("content", out var contentElement))
        {
            return "ERROR: Invalid request";
        }

        var content = contentElement.GetString();
        return (content ?? "ERROR: Invalid request").Trim();
    }
}
