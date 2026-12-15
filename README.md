# cloud9-jetBrains-hackaton

Blazor Web App на .NET 10 с MudBlazor и режимом Interactive Server.

## Структура решения

- [Cloud9.slnx](Cloud9.slnx) — точка входа для IDE и сборки решения.
- [src/Cloud9](src/Cloud9) — Blazor-приложение с маршрутами, темами, статическими ресурсами и данными скаутинга.
- [docs](docs) — документация проекта, включая [дизайн-систему STRAT//IQ](docs/design-system.md).

## Локальная сборка и запуск

Для сборки и запуска из корня репозитория понадобится .NET 10 SDK.

```bash
dotnet build Cloud9.slnx
dotnet run --project src/Cloud9/Cloud9.csproj --launch-profile http
```

Откройте [http://localhost:5080](http://localhost:5080). Кнопка **Check MudBlazor** показывает уведомление и позволяет проверить интерактивность.

## Локальные данные GRID

`Grid:DataPath` в [appsettings.json](src/Cloud9/appsettings.json) указывает на каталог выгрузки. Путь `data/grid` считается от корня веб-проекта, поэтому при локальном запуске это `src/Cloud9/data/grid/`. Каталог исключён из Git и публикации приложения.

Если выгрузка лежит в другом месте, задайте `Grid__DataPath` перед запуском.

```powershell
$env:Grid__DataPath = 'D:\Datasets\GRID'
dotnet run --project src/Cloud9/Cloud9.csproj --launch-profile http
```

При запуске в `Development` приложение выводит фактический путь и наличие каталога в журнале. Демонстрационные отчёты доступны и с пустым каталогом.

Чтобы проверить один файл в каталоге GRID и посчитать записи, передайте его имя или путь внутри этого каталога.

```bash
dotnet run --project src/Cloud9/Cloud9.csproj --no-launch-profile -- read-grid-file series.jsonl.zst
```

Команда читает Zstandard потоком и разбирает каждую строку как JSON в UTF-8. Ошибка JSON содержит номер строки. При ошибке команда завершает работу с ненулевым кодом.

[Разбор реальных событий серии G2 Esports — Cloud9](docs/grid-match-analysis.md)

### Импорт справочников GRID

В корне выгрузки `Grid:DataPath` должны быть `meta/teams.csv`, `meta/players.csv`, `meta/games.csv` и `meta/rosters.csv`.

```bash
dotnet run --project src/Cloud9/Cloud9.csproj --no-launch-profile -- import-grid-metadata
```

Команда импортирует только строки VALORANT (`title = 'val'`). Четыре таблицы обновляются в одной транзакции. База по умолчанию хранится в `src/Cloud9/data/grid/grid.duckdb`. Путь можно переопределить через `Grid__DatabasePath`. Для связи карт и составов используйте `series_id`, `game_id` и `session`.
