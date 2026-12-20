using GiveMeTeam.Data;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using Testcontainers.PostgreSql;
using Xunit;

namespace Tests;

// Общий для всех тестов контейнер с PostgreSQL
public class PostgresFixture : IAsyncLifetime
{
    private const string TemplateDb = "template_givemeteam";

    private readonly PostgreSqlContainer _container = new PostgreSqlBuilder("postgres:18")
        .WithImage("postgres:18")
        .Build();

    public async Task InitializeAsync()
    {
        await _container.StartAsync();

        // Эталонная база: создаём и применяем все миграции (схема + триггеры + справочники)
        await ExecuteAdminAsync($"CREATE DATABASE {TemplateDb}");
        await using (var db = CreateContext(ConnectionStringFor(TemplateDb)))
            await db.Database.MigrateAsync();

        // Закрываем соединения к эталону: PostgreSQL не копирует базу, к которой кто-то подключён
        NpgsqlConnection.ClearAllPools();
    }

    public async Task DisposeAsync() => await _container.DisposeAsync();

    // Новая база — копия эталона (уже с миграциями и справочниками)
    public async Task<string> CreateDatabaseAsync()
    {
        var name = $"test_{Guid.NewGuid():N}";
        await ExecuteAdminAsync($"CREATE DATABASE {name} TEMPLATE {TemplateDb}");
        return ConnectionStringFor(name);
    }

    // Новая пустая база — для тестов самих миграций
    public async Task<string> CreateEmptyDatabaseAsync()
    {
        var name = $"empty_{Guid.NewGuid():N}";
        await ExecuteAdminAsync($"CREATE DATABASE {name}");
        return ConnectionStringFor(name);
    }

    // Контекст с теми же настройками, что и в Program.cs
    public static AppDbContext CreateContext(string connectionString)
    {
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseNpgsql(connectionString)
            .UseSnakeCaseNamingConvention()
            .Options;
        return new AppDbContext(options);
    }

    private string ConnectionStringFor(string database) =>
        new NpgsqlConnectionStringBuilder(_container.GetConnectionString())
        {
            Database = database
        }.ConnectionString;

    private async Task ExecuteAdminAsync(string sql)
    {
        await using var conn = new NpgsqlConnection(_container.GetConnectionString());
        await conn.OpenAsync();
        await using var cmd = new NpgsqlCommand(sql, conn);
        await cmd.ExecuteNonQueryAsync();
    }
}

[CollectionDefinition("postgres")]
public class PostgresCollection : ICollectionFixture<PostgresFixture>;