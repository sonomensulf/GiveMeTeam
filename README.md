# GiveMeTeam

GiveMeTeam — веб-сервис для поиска игроков и формирования игровых команд.

## Архитектура

Система состоит из статического веб-клиента, HTTP API и PostgreSQL. Frontend написан на HTML, CSS и JavaScript без отдельного сборщика. Nginx отдаёт страницы и проксирует запросы `/api/` в ASP.NET Core API. API реализует проверки доступа и бизнес-правила через сервисы, а Entity Framework Core и Npgsql обеспечивают работу с PostgreSQL. Вход хранится в защищённой HTTP-only cookie.

```mermaid
flowchart LR
    User[Пользователь в браузере]
    Web[Frontend: HTML, CSS, JavaScript]
    Nginx[Nginx: статика и reverse proxy]
    API[ASP.NET Core API: endpoints и сервисы]
    EF[Entity Framework Core / Npgsql]
    DB[(PostgreSQL)]

    User --> Web
    Web --> Nginx
    Nginx -->|страницы и ресурсы| Web
    Web -->|HTTP /api/*, cookie auth| Nginx
    Nginx -->|проксирование, удаление /api| API
    API --> EF --> DB
```

## диаграмма CI/CD и развёртывания

```mermaid
flowchart TD
    A[Разработчик] -->|git push| B[GitHub]
    B --> C[GitHub Actions]
    C --> D[Сборка и тесты backend]
    D --> E[Тесты frontend]
    E --> F[Сборка Docker-образов]
    F -->|push в main| G[CD: self-hosted runner на моём ПК]
    G --> H[Docker Compose]
    H --> I[web: Nginx]
    H --> J[api: ASP.NET Core]
    H --> K[db: PostgreSQL]
    I --> J --> K
```

## Запуск проекта локально

Нужен только Docker с Docker Compose. Команды выполняются из корня репозитория (PowerShell):

```powershell
$env:DB_PASSWORD = "local-dev-password"
$env:ASPNETCORE_ENVIRONMENT = "Development"   # включает Swagger
docker compose -f docker/docker-compose.yml up -d --build
```

- Сайт: http://localhost:8080
- Документация API (Swagger): http://localhost:5080/swagger

Миграции применяются автоматически при старте API.
Остановка: `docker compose -f docker/docker-compose.yml down`

## Документация

- [ER-диаграмма (Draw.io)](docs/ER_diagram.drawio)
- [Документация API (Swagger UI, Development)](http://localhost:5080/swagger)
- [Спецификация API OpenAPI (Development)](http://localhost:5080/openapi/v1.json)
- [Техническое задание XML со встроенным DTD](docs/technical_specification.xml)
- [Техническое задание Markdown](docs/technical_specification.md)
- [User Stories](docs/user_stories.md)
- [Инструкция по использованию UI](docs/UI/UI.md)
- [Описание транзакций](docs/transactions.md)