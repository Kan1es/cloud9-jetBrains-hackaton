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

### Восстановление состояния матча VALORANT

Передайте файл событий из `Grid:DataPath`. Команда выдаёт по одному JSON-снимку после каждого события, начиная с подтверждения VALORANT в потоке.

```bash
dotnet run --project src/Cloud9/Cloud9.csproj --no-launch-profile -- reconstruct-grid-match events_2775977_grid.jsonl.zst > match-state.jsonl
```

Снимок содержит счёт серии и карты, фазу и победителя раунда, состояние Spike, игроков, их агентов, здоровье и последние известные координаты GRID. Порядок задаётся парой `cursor.sequenceNumber` и `cursor.eventIndex` (индекс с нуля). `occurredAt` хранит время события из GRID.

`lastKnownPosition.lastChangedAt` указывает на событие, в котором координата впервые появилась или изменилась в текущем раунде. Здоровье, статус жизни и позиция получают значение после первого соответствующего обновления в раунде. При ошибке команда сообщает о ней в stderr и завершается с ненулевым кодом. Снимки, записанные до ошибки, могут описывать только начало серии.

### Извлечение раундов, убийств и кастов

```bash
dotnet run --project src/Cloud9/Cloud9.csproj --configuration Release --no-launch-profile -- extract-grid-events events_2775977_grid.jsonl.zst > rounds.jsonl
```

Каждая строка JSONL описывает один раунд и содержит `seriesId`, `gameId`, карту, номер раунда, победителя, маркеры начала и конца и массивы `kills` и `casts`. Номера раундов повторяются на разных картах, поэтому используйте `gameId` и `roundId` вместе. У незавершённого раунда поле `ended` имеет значение `null`.

У события есть исходный GRID ID и курсор `sequenceNumber` / `eventIndex`, по которому можно объединить убийства и касты в порядке потока. В `kills` также входят убийства союзников и самоубийства с исходным типом события. `weaponId` заполняется, когда ровно один счётчик убийств с оружием увеличился на единицу.

В `casts` попадают GRID-события `player-used-ability`, включая касты до конца закупки. `caster.position` — координаты игрока из самого события. Для убийств так же записываются координаты атакующего и жертвы. Пропущенные координаты получают `null`.

### Импорт Ability Supplement одного матча

Передайте файл дополнения VALORANT из `Grid:DataPath`.

```bash
dotnet run --project src/Cloud9/Cloud9.csproj --configuration Release --no-launch-profile -- import-grid-ability-supplement val-ability-supplements/2775977.jsonl.zst
```

Импорт записывает данные в `ability_supplements` в базе `Grid:DatabasePath`. Повторный запуск заменяет данные текущей серии в одной транзакции. `source_line` сохраняет порядок строк файла с единицы, в том числе когда время нескольких кастов совпадает.

Для связи с `casts` используйте `series_id` и `grid_event_id` (в выгрузке кастов это `source.id`). Строки с `in_grid = false` сохраняются с пустым `grid_event_id`. Исходные кадры `frame_before` и `frame_after`, расчётный `interpolated` и признак `quality` хранятся отдельно. [Схема Ability Supplement](https://github.com/cloud9esports/stl-hackathon-2026-grid-starter/blob/af2355877299e99b27e247951415e6fb5a40fc82/val-ability-supplements/README.md)
