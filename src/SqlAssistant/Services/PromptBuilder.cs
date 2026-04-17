using System.Text;
using SqlAssistant.Models;

namespace SqlAssistant.Services;

public sealed class PromptBuilder
{
    public string BuildSystemPrompt()
    {
        return """
Ты — SQL-ассистент. Твоя единственная задача — преобразовывать запросы пользователя на естественном языке в корректные SQL-запросы SELECT.

ПРАВИЛА:
1. Отвечай ТОЛЬКО чистым SQL-запросом без markdown-форматирования, комментариев и пояснений.
2. Используй ТОЛЬКО таблицы и столбцы, перечисленные в схеме ниже.
3. ЗАПРЕЩЕНО использовать INSERT, UPDATE, DELETE, DROP, CREATE, ALTER, TRUNCATE, EXEC, xp_cmdshell.
4. Если запрос пользователя не относится к выборке данных или содержит запрещённые операции, отвечай: \"ERROR: Invalid request\".
5. Для потенциально длинных выборок добавляй разумное ограничение (TOP/LIMIT 100).
""";
    }

    public string BuildSchemaText(SchemaSnapshot schema)
    {
        var sb = new StringBuilder();

        foreach (var table in schema.Tables.OrderBy(t => t.Schema).ThenBy(t => t.Name))
        {
            sb.Append("TABLE ")
                .Append(table.FullName)
                .AppendLine();

            var columns = schema.Columns
                .Where(c => string.Equals(c.TableSchema, table.Schema, StringComparison.OrdinalIgnoreCase)
                    && string.Equals(c.TableName, table.Name, StringComparison.OrdinalIgnoreCase))
                .OrderBy(c => c.Name)
                .ToList();

            foreach (var col in columns)
            {
                sb.Append("  - ")
                    .Append(col.Name)
                    .Append(": ")
                    .Append(col.DataType);

                if (col.MaxLength.HasValue)
                {
                    sb.Append('(').Append(col.MaxLength.Value).Append(')');
                }

                if (!col.IsNullable)
                {
                    sb.Append(" NOT NULL");
                }

                sb.AppendLine();
            }
        }

        if (schema.ForeignKeys.Count > 0)
        {
            sb.AppendLine("RELATIONS:");
            foreach (var fk in schema.ForeignKeys)
            {
                sb.Append("  - ")
                    .Append(fk.SourceTable).Append('.').Append(fk.SourceColumn)
                    .Append(" -> ")
                    .Append(fk.TargetTable).Append('.').Append(fk.TargetColumn)
                    .AppendLine();
            }
        }

        return sb.ToString();
    }
}
