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
