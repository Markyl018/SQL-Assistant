using Spectre.Console;
using SqlAssistant.Models;

namespace SqlAssistant.Services;

public sealed class TuiController
{
    private readonly QueryProcessor _queryProcessor;
    private readonly AppOptions _options;
    private readonly string _historyDir;

    public TuiController(QueryProcessor queryProcessor, AppOptions options)
    {
        _queryProcessor = queryProcessor;
        _options = options;
        _historyDir = Path.Combine(AppContext.BaseDirectory, "exports");
    }

    public async Task RunAsync(CancellationToken cancellationToken)
    {
        await PrintHeaderAsync(cancellationToken);

        while (!cancellationToken.IsCancellationRequested)
        {
            var input = AnsiConsole.Ask<string>("[green]>[/]").Trim();
            if (string.IsNullOrWhiteSpace(input))
            {
                continue;
            }

            if (input.StartsWith('/'))
            {
                var shouldContinue = await HandleCommandAsync(input, cancellationToken);
                if (!shouldContinue)
                {
                    return;
                }

                continue;
            }

            await HandleNaturalLanguageRequestAsync(input, cancellationToken);
        }
    }

    private async Task PrintHeaderAsync(CancellationToken cancellationToken)
    {
        var schema = await _queryProcessor.GetSchemaAsync(forceRefresh: true, cancellationToken);
        var panel = new Panel($"""
[bold yellow]SQL Assistant v1.0[/]
Provider: [white]{_options.Database.Provider}[/]
Model: [white]{_options.LLM.Model}[/]
Tables: [white]{schema.Tables.Count}[/]
Ready for commands. Type [green]/help[/]
""")
        {
            Header = new PanelHeader("System Status"),
            Border = BoxBorder.Rounded
        };

        AnsiConsole.Write(panel);
    }

    private async Task HandleNaturalLanguageRequestAsync(string input, CancellationToken cancellationToken)
    {
        AnsiConsole.MarkupLine("[grey]Генерирую SQL...[/]");

        var outcome = await _queryProcessor.ProcessNaturalLanguageQueryAsync(input, cancellationToken);
        if (!string.IsNullOrWhiteSpace(outcome.Sql))
        {
            AnsiConsole.Write(new Panel(new Markup(outcome.Sql.EscapeMarkup())) { Header = new PanelHeader("Generated SQL") });
        }

        if (!outcome.Success || outcome.Result is null)
        {
            AnsiConsole.MarkupLine($"[red]{outcome.Message.EscapeMarkup()}[/]");
            return;
        }

        if (!string.IsNullOrWhiteSpace(outcome.Message))
        {
            AnsiConsole.MarkupLine($"[grey]{outcome.Message.EscapeMarkup()}[/]");
        }

        RenderResult(outcome.Result);
    }

    private async Task<bool> HandleCommandAsync(string input, CancellationToken cancellationToken)
    {
        var chunks = input.Split(' ', 2, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        var command = chunks[0].ToLowerInvariant();
        var argument = chunks.Length > 1 ? chunks[1] : string.Empty;

        switch (command)
        {
            case "/help":
                PrintHelp();
                return true;

            case "/schema":
                await ShowSchemaAsync(argument, cancellationToken);
                return true;

            case "/history":
                await ShowHistoryAsync(cancellationToken);
                return true;

            case "/explain":
                var explanation = await _queryProcessor.ExplainLastSqlAsync(cancellationToken);
                AnsiConsole.Write(new Panel(new Markup(explanation.EscapeMarkup())) { Header = new PanelHeader("SQL Explain") });
                return true;

            case "/edit":
                await EditLastSqlAsync(cancellationToken);
                return true;

            case "/export":
                ExportLastResult(argument);
                return true;

            case "/model":
                if (string.IsNullOrWhiteSpace(argument))
                {
                    AnsiConsole.MarkupLine("[red]Использование: /model <name>[/]");
                    return true;
                }
                _queryProcessor.UpdateModel(argument);
                _options.LLM.Model = argument;
                AnsiConsole.MarkupLine($"[green]Модель переключена на:[/] {argument}");
                return true;

            case "/connect":
                if (string.IsNullOrWhiteSpace(argument))
                {
                    AnsiConsole.MarkupLine("[red]Использование: /connect <connection-string>[/]");
                    return true;
                }
                _queryProcessor.UpdateConnectionString(argument);
                _options.Database.ConnectionString = argument;
                await PrintHeaderAsync(cancellationToken);
                return true;

            case "/exit":
                return false;

            default:
                AnsiConsole.MarkupLine("[red]Неизвестная команда. Используйте /help[/]");
                return true;
        }
    }

    private static void PrintHelp()
    {
        AnsiConsole.MarkupLine("[bold]Команды:[/]");
        AnsiConsole.MarkupLine("/help - список команд");
        AnsiConsole.MarkupLine("/schema - список таблиц");
        AnsiConsole.MarkupLine("/schema <table> - структура таблицы");
        AnsiConsole.MarkupLine("/explain - объяснить последний SQL");
        AnsiConsole.MarkupLine("/edit - редактировать последний SQL и выполнить");
        AnsiConsole.MarkupLine("/history - история последних 20 запросов");
        AnsiConsole.MarkupLine("/export csv|json - экспорт последнего результата");
        AnsiConsole.MarkupLine("/connect <string> - сменить строку подключения");
        AnsiConsole.MarkupLine("/model <name> - сменить модель LLM");
        AnsiConsole.MarkupLine("/exit - выход");
    }

    private async Task ShowSchemaAsync(string argument, CancellationToken cancellationToken)
    {
        var schema = await _queryProcessor.GetSchemaAsync(forceRefresh: false, cancellationToken);

        if (string.IsNullOrWhiteSpace(argument))
        {
            var table = new Table().Border(TableBorder.Rounded);
            table.AddColumn("Schema");
            table.AddColumn("Table");

            foreach (var t in schema.Tables.OrderBy(t => t.Schema).ThenBy(t => t.Name))
            {
                table.AddRow(t.Schema, t.Name);
            }

            AnsiConsole.Write(table);
            return;
        }

        var target = schema.Tables.FirstOrDefault(t =>
            string.Equals(t.Name, argument, StringComparison.OrdinalIgnoreCase)
            || string.Equals(t.FullName, argument, StringComparison.OrdinalIgnoreCase));

        if (target is null)
        {
            AnsiConsole.MarkupLine("[red]Таблица не найдена.[/]");
            return;
        }

        var columns = schema.Columns
            .Where(c => string.Equals(c.TableName, target.Name, StringComparison.OrdinalIgnoreCase)
                && string.Equals(c.TableSchema, target.Schema, StringComparison.OrdinalIgnoreCase))
            .ToList();

        var view = new Table().Border(TableBorder.Rounded);
        view.AddColumn("Column");
        view.AddColumn("Type");
        view.AddColumn("Nullable");

        foreach (var c in columns)
        {
            var type = c.MaxLength.HasValue ? $"{c.DataType}({c.MaxLength})" : c.DataType;
            view.AddRow(c.Name, type, c.IsNullable ? "YES" : "NO");
        }

        AnsiConsole.Write(view);
    }

    private async Task ShowHistoryAsync(CancellationToken cancellationToken)
    {
        var history = await _queryProcessor.GetHistoryAsync(cancellationToken);
        var table = new Table().Border(TableBorder.Rounded);
        table.AddColumn("ID");
        table.AddColumn("Time");
        table.AddColumn("Status");
        table.AddColumn("Prompt");

        foreach (var entry in history)
        {
            table.AddRow(
                entry.Id.ToString(),
                entry.CreatedAt.LocalDateTime.ToString("yyyy-MM-dd HH:mm:ss"),
                entry.Status,
                entry.UserPrompt.Length > 60 ? entry.UserPrompt[..60] + "..." : entry.UserPrompt);
        }

        AnsiConsole.Write(table);
    }

    private async Task EditLastSqlAsync(CancellationToken cancellationToken)
    {
        var lastSql = _queryProcessor.LastGeneratedSql;
        if (string.IsNullOrWhiteSpace(lastSql))
        {
            AnsiConsole.MarkupLine("[red]Нет SQL для редактирования.[/]");
            return;
        }

        AnsiConsole.Write(new Panel(new Markup(lastSql.EscapeMarkup())) { Header = new PanelHeader("Current SQL") });
        var edited = AnsiConsole.Ask<string>("Введите новую SQL строку (одной строкой):");

        if (string.IsNullOrWhiteSpace(edited))
        {
            AnsiConsole.MarkupLine("[red]SQL не может быть пустым.[/]");
            return;
        }

        var outcome = await _queryProcessor.ExecuteSqlAsync(edited, "/edit", cancellationToken);
        if (!outcome.Success || outcome.Result is null)
        {
            AnsiConsole.MarkupLine($"[red]{outcome.Message.EscapeMarkup()}[/]");
            return;
        }

        RenderResult(outcome.Result);
    }

    private void ExportLastResult(string argument)
    {
        var result = _queryProcessor.LastResult;
        if (result is null)
        {
            AnsiConsole.MarkupLine("[red]Нет результата для экспорта.[/]");
            return;
        }

        var format = argument.Trim().ToLowerInvariant();
        if (format is "csv")
        {
            var path = ExportService.ExportCsv(result, _historyDir);
            AnsiConsole.MarkupLine($"[green]CSV экспортирован:[/] {path}");
            return;
        }

        if (format is "json")
        {
            var path = ExportService.ExportJson(result, _historyDir);
            AnsiConsole.MarkupLine($"[green]JSON экспортирован:[/] {path}");
            return;
        }

        AnsiConsole.MarkupLine("[red]Использование: /export csv|json[/]");
    }

    private static void RenderResult(QueryExecutionResult result)
    {
        var table = new Table().Border(TableBorder.Rounded);
        foreach (var col in result.Columns)
        {
            table.AddColumn(col);
        }

        foreach (var row in result.Rows.Take(100))
        {
            table.AddRow(result.Columns.Select(c => (row.TryGetValue(c, out var value) ? value?.ToString() : string.Empty) ?? string.Empty).ToArray());
        }

        AnsiConsole.Write(table);
        AnsiConsole.MarkupLine($"[grey]Rows: {result.Rows.Count} | Time: {result.Elapsed.TotalMilliseconds:F0} ms[/]");

        if (result.Rows.Count >= 100)
        {
            AnsiConsole.MarkupLine("[grey]Показаны первые 100 строк.[/]");
        }
    }
}
