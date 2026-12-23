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
    A["Разработчик"] -->|"git push"| B["GitHub Repository"]

    B -->|"Push / Pull Request"| C["GitHub Actions CI"]

    C --> D["Restore .NET dependencies"]
    D --> E["Build Backend"]
    E --> F["Run Backend Tests"]

    F -->|"Успешно"| G["Готовность к развёртыванию"]
    F -->|"Ошибка"| H["CI Failed"]

    G --> I["Docker Compose"]
    I --> J["Frontend: Nginx"]
    I --> K["Backend: ASP.NET Core"]
    I --> L["PostgreSQL"]

    J -->|"API requests"| K
    K -->|"SQL queries"| L
```

## Запуск проекта локально

### Требования

- Docker с Docker Compose;
- .NET SDK 10;
- PostgreSQL запускается в Docker Compose.

### 1. Запустить PostgreSQL и frontend

Перед запуском Compose задайте пароль в окружении текущего терминала:

```bash
# PowerShell
$env:DB_PASSWORD = "local-dev-password"

# Bash
export DB_PASSWORD="local-dev-password"
```

Затем из корня репозитория запустите PostgreSQL и frontend:

```bash
docker compose -f docker/docker-compose.yml up -d db web
```

Frontend будет доступен по адресу [http://localhost:8080](http://localhost:8080). Контейнер базы данных публикует порт `5432`; Compose использует базу `givemeteam`, пользователя `postgres` и пароль из переменной `DB_PASSWORD`.

### 2. Настроить подключение API к базе

API запускается локально на хосте и слушает порт `5080`, куда Nginx пересылает `/api/`. Из корня репозитория настройте строку подключения и примените миграции:

```bash
dotnet user-secrets --project backend/Api/Api.csproj init
dotnet user-secrets --project backend/Api/Api.csproj set "ConnectionStrings:Default" "Host=localhost;Port=5432;Database=givemeteam;Username=postgres;Password=local-dev-password"
dotnet ef database update --project backend/Data/Data.csproj --startup-project backend/Api/Api.csproj
```

Если `dotnet ef` отсутствует, установите инструмент EF Core CLI (`dotnet tool install --global dotnet-ef`). В строке подключения укажите тот же пароль, что и в `DB_PASSWORD`.

### 3. Запустить API

```bash
dotnet run --project backend/Api/Api.csproj --urls http://localhost:5080
```

Откройте [http://localhost:8080](http://localhost:8080). Для интерактивной документации API в режиме Development откройте [http://localhost:5080/swagger](http://localhost:5080/swagger). Спецификация OpenAPI доступна по адресу `http://localhost:5080/openapi/v1.json`.

Остановить контейнеры можно командой:

```bash
docker compose -f docker/docker-compose.yml down
```

Чтобы также удалить локальные данные PostgreSQL, добавьте `-v` к `down`.

## Документация

- [ER-диаграмма (Draw.io)](docs/ER_diagram.drawio)
- [Документация API (Swagger UI, Development)](http://localhost:5080/swagger)
- [Спецификация API OpenAPI (Development)](http://localhost:5080/openapi/v1.json)
- [Техническое задание XML со встроенным DTD](docs/technical_specification.xml)
- [Техническое задание Markdown](docs/technical_specification.md)
- [User Stories](docs/user_stories.md)
- [Инструкция по использованию UI](docs/UI/UI.md)
- [Описание транзакций](docs/transactions.md)