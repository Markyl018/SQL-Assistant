using System.Text;
using System.Text.Json;
using SqlAssistant.Models;

namespace SqlAssistant.Services;

public static class ExportService
{
    public static string ExportCsv(QueryExecutionResult result, string outputDirectory)
    {
        Directory.CreateDirectory(outputDirectory);
        var path = Path.Combine(outputDirectory, $"result-{DateTime.Now:yyyyMMdd-HHmmss}.csv");

        var sb = new StringBuilder();
        sb.AppendLine(string.Join(',', result.Columns.Select(EscapeCsv)));

        foreach (var row in result.Rows)
        {
            var values = result.Columns.Select(c => EscapeCsv(row.TryGetValue(c, out var value) ? value?.ToString() ?? string.Empty : string.Empty));
            sb.AppendLine(string.Join(',', values));
        }

        File.WriteAllText(path, sb.ToString(), Encoding.UTF8);
        return path;
    }

    public static string ExportJson(QueryExecutionResult result, string outputDirectory)
    {
        Directory.CreateDirectory(outputDirectory);
        var path = Path.Combine(outputDirectory, $"result-{DateTime.Now:yyyyMMdd-HHmmss}.json");

        var data = result.Rows.Select(row => result.Columns.ToDictionary(c => c, c => row.TryGetValue(c, out var value) ? value : null));
        var json = JsonSerializer.Serialize(data, new JsonSerializerOptions { WriteIndented = true });
        File.WriteAllText(path, json, Encoding.UTF8);
        return path;
    }

    private static string EscapeCsv(string? value)
    {
        var safe = value ?? string.Empty;
        if (safe.Contains(',') || safe.Contains('"') || safe.Contains('\n'))
        {
            safe = '"' + safe.Replace("\"", "\"\"") + '"';
        }

        return safe;
    }
}
