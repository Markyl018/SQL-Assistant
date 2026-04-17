using SqlAssistant.Abstractions;
using SqlAssistant.Models;

namespace SqlAssistant.Providers.Llm;

public static class LlmProviderFactory
{
    public static ILLMProvider Create(HttpClient httpClient, LlmOptions options)
    {
        return options.Provider.Trim().ToLowerInvariant() switch
        {
            "openai" => new OpenAiProvider(httpClient, options),
            "azureopenai" => new NoopLlmProvider("AzureOpenAI", options.Model),
            "gemini" => new NoopLlmProvider("Gemini", options.Model),
            "ollama" => new OllamaProvider(httpClient, options),
            _ => new NoopLlmProvider(options.Provider, options.Model)
        };
    }
}
