# cloud9-jetBrains-hackaton

Blazor Web App на .NET 10 с MudBlazor и режимом Interactive Server.

Иконки агентов и изображения карт принадлежат Riot Games. Иконки, изображения и координаты подписей предоставлены [Valorant‑API](https://valorant-api.com/). STRAT//IQ — независимый проект сообщества.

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

## API VALORANT

Маршруты доступны на том же сервере, что и сайт, и возвращают JSON.

| Запрос | Результат |
| --- | --- |
| `GET /api/matches?limit=50&offset=0` | Страница матчей с командами и числом карт. `limit` от 1 до 100. |
| `GET /api/matches/{seriesId}` | Карты матча, счёт каждой карты и признак наличия файла событий `hasReplay`. |
| `GET /api/matches/{seriesId}/games/{gameId}/rounds` | Раунды карты со временем начала, победителем и количеством убийств и кастов. |
| `GET /api/matches/{seriesId}/games/{gameId}/rounds/{roundId}` | Убийства и касты выбранного раунда с исходными GRID ID, порядком и координатами события. |
| `GET /api/matches/{seriesId}/games/{gameId}/ability-casts` | Касты из Ability Supplement с исходными кадрами, расчётным состоянием и `quality`. |

После импорта справочников список матчей берётся из DuckDB. Для раундов положите файл `val/events_{seriesId}_grid.jsonl.zst` в `Grid:DataPath`. Поддерживается и размещение файла прямо в `Grid:DataPath`. После импорта Ability Supplement совпавшие касты связываются по `casts[].source.id` и `gridEventId`.

Неизвестный матч, карта, раунд или отсутствующий файл событий дают `404`. Для карты без импортированного Ability Supplement возвращается пустой массив. Ошибочные параметры пагинации дают `400`, а недоступная база или повреждённые локальные данные дают `503`.

Пример матча для проверки [G2 Esports — Cloud9](http://localhost:5080/api/matches/2775977).

## Player Analytics и Anti-Strat API

| Запрос | Результат |
| --- | --- |
| `GET /api/players?seriesId=2775977` | Метрики игроков с разбивкой по карте, стороне и агенту. Фильтры `playerId`, `map`, `side` (`attacker` или `defender`) и `agent` применяются также к итогам. |
| `GET /api/players/trade-clutch?seriesId=2775977` | Размены и клатчи по раундам. Фильтры `map` и `playerId`; `tradeWindowMs` от 1 до 60000, по умолчанию 5000. Счётчик `tradeEligibleDeaths` относится ко всему раунду. |
| `GET /api/reports/scouting?seriesId=2775977&teamId=…` | Отчёт по команде с наблюдениями, покрытием выборки и рекомендациями. Можно передать `map`. |
| `GET /api/reports/recommendations?seriesId=2775977&teamId=…` | Рекомендации и подтверждающие события с `replayUrl`. Можно передать `map`. |

Маршруты читают локальный файл событий GRID. Если файл отсутствует, API возвращает `404`. Если фильтры не нашли данных в существующей серии, ответ содержит пустой массив либо отчёт с нулевым покрытием. Некорректные параметры дают `400`, несогласованные данные GRID дают `503`.

### Локальная приоритизация рекомендаций

Чтобы отчёт учитывал порядок от локальной модели, запустите Ollama на `127.0.0.1:11434` и передайте имя установленной модели в `ScoutingAI__Model`. Модель получает список рекомендаций и ссылок из отчёта. Сервер принимает только порядок, в котором каждая рекомендация появляется один раз и сохраняет свои ссылки на события. При отключённой модели, ошибке или ответе с неизвестными значениями API возвращает исходный порядок правил. [Структурированные ответы Ollama](https://docs.ollama.com/capabilities/structured-outputs)

Для проверки с запущенной моделью задайте `CLOUD9_TEST_OLLAMA_MODEL` и выполните `dotnet test Cloud9.slnx -c Release --filter FullyQualifiedName~ValidatesRealLocalModel`. Тест проверяет принятый ответ модели и возврат к правилам при обращении к недоступной модели. По умолчанию тест пропускается.

## Utility Intelligence API

Импортируйте серию с помощью её GRID ID. Команда берёт поток из `Grid:DataPath` и использует Ability Supplement из `val-ability-supplements` или ранее импортированное дополнение. Для перехода к исходным раундам через API матчей также импортируйте справочники командой `import-grid-metadata`.

```bash
dotnet run --project src/Cloud9/Cloud9.csproj --no-launch-profile -- import-grid-utility 2775977
```

Импорт обновляет касты, раунды и составы выбранной серии в одной транзакции. Повторный запуск заменяет предыдущие записи серии. В аналитику входят завершённые раунды валидных сессий с учётом отменённых событий и рестартов карт.

Страница Utility Placement показывает до 500 последних кастов с координатами на Ascent. После импорта нажмите Reload casts. Если кастов Ascent пока нет, страница показывает отдельную выборку с меткой DEMO DATA.

| Запрос | Результат |
| --- | --- |
| `GET /api/utility/casts` | Касты с координатами, направлением, качеством и привязкой к событию GRID. |
| `GET /api/utility/abilities` | Способности и число кастов по агентам. |
| `GET /api/utility/rounds` | Раунды, подходящие по карте, команде, игроку, агенту и стороне. |
| `GET /api/utility/usage` | Число подходящих раундов, раундов с кастами и частота применения. |
| `GET /api/utility/timings?bucketMs=5000` | Интервалы времени с количеством кастов. |
| `GET /api/utility/history` | Исторические примеры со ссылкой на исходный раунд. |
| `GET /api/utility/clusters` | Группы кастов с центроидом, средним направлением и числом кастов и раундов. |

Фильтры кастов — `seriesId`, `session`, `gameId`, `roundId`, `map`, `teamId`, `playerId`, `agent`, `abilityId`, `side` (`attacker` или `defender`), `quality`, `fromMs`, `toMs`, `buyPhase` и `hasPosition`. Параметры `limit` и `offset` поддерживают постраничные ответы `casts`, `abilities`, `rounds`, `history` и `clusters`.

DBSCAN группирует отфильтрованные касты по карте, агенту и способности. Радиус составляет 100 единиц XY, допустимая разница направлений составляет 30°, минимум для ядра кластера — три каста. Для исторических примеров передайте `clusterId` в `GET /api/utility/history` с теми же фильтрами. В примеры входят касты, привязанные к исходному раунду.

Время каста отсчитывается от конца закупки и может быть отрицательным. Касты только из Supplement без однозначного раунда сохраняются с пустыми `roundId`, `roundTimeMs` и `buyPhase`. Позиция описывает точку каста. Поле `positionSource` показывает происхождение координат, а `isEstimatedPosition` отмечает интерполяцию, экстраполяцию и ближайший замер.

`usage.frequency` — доля подходящих раундов, в которых встретился хотя бы один каст с выбранными параметрами. Качество, время и фаза закупки фильтруют касты в числителе. При выборе способности знаменатель учитывает раунды с игроками, использующими соответствующих агентов.

## Интеграционная проверка и замер API

```powershell
dotnet test Cloud9.slnx --configuration Release
./tests/Measure-GridAnalytics.ps1 -GridPath 'D:\Datasets\GRID' -SeriesId 2775977
```

Автоматический тест проверяет импорт синтетической серии с Ability Supplement, повторную загрузку, пропущенные координаты и согласованность Utility API с отчётом. Скрипт запускает Release-сборку с локальной выгрузкой GRID и временной DuckDB, сравнивает счётчики до и после повторного импорта и выводит время импорта и среднее время ответов пяти маршрутов после прогрева.

## Локальные задания и дополнительные отчёты

`GET /api/strategies` по умолчанию использует тактические правила. Fast A/B требует установку Spike на известной точке к 25-й секунде. Late Execute определяется установкой с 55-й секунды. Split требует двух разных игроков на двух подходах к одной точке в течение 10 секунд до установки с разницей между наблюдениями до 4 секунд. Split имеет приоритет над правилами времени. Первые зоны точек и подходов приближённо размечены по координатам Ascent. Раунды без достаточных признаков входят в `unknownRounds`. Параметр `kind=observed` включает прежнюю группировку по отдельным событиям GRID.

| Запрос | Что возвращает |
| --- | --- |
| `POST /api/import/jobs` с JSON `{"seriesId":"2775977"}` | Локальное задание импорта. Адрес из `Location` используется для `GET` статуса и `DELETE` отмены. Номер активного задания возвращается повторно при запросе той же серии. |
| `GET /api/datasets/{seriesId}/quality` | Состояние сессий в файле GRID и счётчики покрытия, пропусков и качества в последнем завершённом импорте. |
| `GET /api/strategies/drift?baselineSeriesId=…&comparisonSeriesId=…&teamId=…` | Частоты в долях и их разница по совпадающим картам и сторонам. Группы с малой выборкой или неполной классификацией содержат предупреждения. |
| `GET /api/reports/historical-counters?seriesIds=…&opponentId=…&map=…&side=…&strategyId=…&before=…` | Проверенные игровые эпизоды из одной–четырёх локальных серий, указанных через запятую. Укажите дату и время ISO 8601 в `before`. Ответ содержит ссылку на паттерн и последующий фраг команды-победителя. На исход раунда могли влиять и другие факторы. |

Импорт заменяет Supplement и связанные записи Utility одной транзакцией. Кадры и лента реплея используют общий кэш процесса с версией по SHA-256 исходного файла.

Для сравнения старого и нового запроса каталога DuckDB на одной базе задайте `CLOUD9_PROFILE_DUCKDB` как путь к импортированной DuckDB и запустите `dotnet test Cloud9.slnx -c Release --filter FullyQualifiedName~DuckDbCatalogProfileTests --logger "console;verbosity=detailed"`.
