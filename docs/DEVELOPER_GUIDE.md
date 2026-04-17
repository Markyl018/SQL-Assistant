# Руководство разработчика

## Архитектура

Приложение построено модульно:

- `TuiController` - цикл ввода команд и рендеринг в консоли через Spectre.Console
- `QueryProcessor` - orchestration: схема -> LLM -> валидация -> выполнение -> история
- `SchemaExtractor` - извлечение и кэширование схемы БД
- `SqlValidator` - проверка безопасности SQL
- `IDatabaseProvider` - абстракция для SQL Server/PostgreSQL/SQLite
- `ILLMProvider` - абстракция LLM-провайдеров
- `HistoryStore` - сохранение истории в SQLite

## Точки расширения

1. Новый провайдер БД:
   - Реализовать `IDatabaseProvider`
   - Добавить создание в `DatabaseProviderFactory`

2. Новый провайдер LLM:
   - Реализовать `ILLMProvider`
   - Добавить создание в `LlmProviderFactory`

3. Улучшение SQL-валидации:
   - Расширить `SqlValidator`
   - При необходимости заменить regex на SQL AST парсер

## Сборка

```bash
dotnet restore
dotnet build
```

## Запуск

```bash
dotnet run
```

## Основные конфиги

`appsettings.json`:

- `Database.Provider`
- `Database.ConnectionString`
- `LLM.Provider`
- `LLM.ApiKey`
- `LLM.Model`
- `Security.QueryTimeoutSeconds`
- `Security.MaxResultRows`

Переопределения окружением:

- `SQL_CONNECTION_STRING`
- `OPENAI_API_KEY`
- `AZURE_OPENAI_KEY`
- `GEMINI_API_KEY`

## Логирование

Логи пишутся в файл, путь задается в `Logging.FilePath`.
