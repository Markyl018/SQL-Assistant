using System.Text.RegularExpressions;
using SqlAssistant.Models;

namespace SqlAssistant.Services;

public sealed class SqlValidator
{
    private static readonly Regex ForbiddenTokens = new(
        @"\b(insert|update|delete|drop|truncate|alter|create|exec|merge|xp_cmdshell)\b",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);

    private static readonly Regex StartsWithSelectOrWith = new(
        @"^\s*(select|with)\b",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);

    private static readonly Regex FromOrJoin = new(
        @"\b(from|join)\s+([\[\]\""""a-zA-Z0-9_\.]+)",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);

    public (bool IsValid, string? Error) Validate(string sql, SchemaSnapshot schema, bool allowOnlySelect)
    {
        if (string.IsNullOrWhiteSpace(sql))
        {
            return (false, "SQL не может быть пустым.");
        }

        if (allowOnlySelect && !StartsWithSelectOrWith.IsMatch(sql))
        {
            return (false, "Разрешены только SELECT-запросы.");
        }

        if (ForbiddenTokens.IsMatch(sql))
        {
            return (false, "Обнаружены запрещенные SQL-операторы.");
        }

        if (sql.Count(ch => ch == ';') > 1)
        {
            return (false, "Обнаружено более одного SQL-оператора.");
        }

        var knownTables = schema.Tables
            .Select(t => NormalizeIdentifier(t.FullName))
            .Concat(schema.Tables.Select(t => NormalizeIdentifier(t.Name)))
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        foreach (Match match in FromOrJoin.Matches(sql))
        {
            var raw = match.Groups[2].Value;
            var normalized = NormalizeIdentifier(raw);
            if (!knownTables.Contains(normalized))
            {
                return (false, $"Таблица '{raw}' отсутствует в схеме.");
            }
        }

        return (true, null);
    }

    private static string NormalizeIdentifier(string value)
    {
        return value.Trim().Trim('[', ']', '"').Replace("[", string.Empty).Replace("]", string.Empty);
    }
}
