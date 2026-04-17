using Microsoft.Extensions.Configuration;
using Serilog;
using SqlAssistant.Models;
using SqlAssistant.Providers.Database;
using SqlAssistant.Providers.Llm;
using SqlAssistant.Services;

var configuration = new ConfigurationBuilder()
	.SetBasePath(AppContext.BaseDirectory)
	.AddJsonFile("appsettings.json", optional: true, reloadOnChange: false)
	.AddEnvironmentVariables()
	.Build();

var options = new AppOptions();
configuration.Bind(options);

var overrideConnection = Environment.GetEnvironmentVariable("SQL_CONNECTION_STRING");
if (!string.IsNullOrWhiteSpace(overrideConnection))
{
	options.Database.ConnectionString = overrideConnection;
}

Directory.CreateDirectory("logs");
Log.Logger = new LoggerConfiguration()
	.WriteTo.File(
		options.Logging.FilePath,
		rollingInterval: RollingInterval.Day,
		retainedFileCountLimit: 10)
	.CreateLogger();

try
{
	if (string.IsNullOrWhiteSpace(options.Database.ConnectionString))
	{
		Console.WriteLine("Database connection string is empty. Update appsettings.json or SQL_CONNECTION_STRING.");
		return;
	}

	using var httpClient = new HttpClient();
	if (string.Equals(options.LLM.Provider, "Ollama", StringComparison.OrdinalIgnoreCase))
	{
		var (ok, message) = await ProbeOllamaAsync(options.LLM, CancellationToken.None);
		if (!ok)
		{
			Console.WriteLine(message);
			return;
		}
	}

	var dbProvider = DatabaseProviderFactory.Create(options.Database);
	var llmProvider = LlmProviderFactory.Create(httpClient, options.LLM);
	var schemaExtractor = new SchemaExtractor(dbProvider);
	var promptBuilder = new PromptBuilder();
	var sqlValidator = new SqlValidator();
	var historyPath = Path.Combine(AppContext.BaseDirectory, "sql-assistant-history.db");
	var historyStore = new HistoryStore(historyPath);
	await historyStore.InitializeAsync(CancellationToken.None);

	var processor = new QueryProcessor(
		dbProvider,
		llmProvider,
		schemaExtractor,
		promptBuilder,
		sqlValidator,
		historyStore,
		options.Security,
		options.LLM.EnableHeuristicFallback);

	var tui = new TuiController(processor, options);
	await tui.RunAsync(CancellationToken.None);
}
catch (Exception ex)
{
	Log.Error(ex, "Unhandled exception");
	Console.WriteLine($"Fatal error: {ex.Message}");
}
finally
{
	Log.CloseAndFlush();
}

static async Task<(bool Ok, string Message)> ProbeOllamaAsync(LlmOptions options, CancellationToken cancellationToken)
{
	var endpoint = options.Endpoint ?? "http://localhost:11434/";
	var baseUri = new Uri(endpoint, UriKind.Absolute);
	using var httpClient = new HttpClient
	{
		BaseAddress = baseUri,
		Timeout = TimeSpan.FromSeconds(3)
	};

	try
	{
		using var response = await httpClient.GetAsync("api/tags", cancellationToken);

		if (!response.IsSuccessStatusCode)
		{
			return (false,
				$"Ollama is configured but not ready at '{endpoint}' (HTTP {(int)response.StatusCode}). " +
				"Start Ollama (`ollama serve`) and verify endpoint/model settings.");
		}

		return (true, "Ollama is available.");
	}
	catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or InvalidOperationException)
	{
		return (false,
			$"Ollama is configured but not reachable at '{endpoint}'. " +
			"Start Ollama (`ollama serve`) and verify endpoint/model settings.");
	}
}
