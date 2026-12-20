using System.Text;
using GiveMeTeam.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.EntityFrameworkCore.Storage;
using Xunit;

namespace Tests;

// ---------- Миграции на ПУСТОЙ базе ----------
[Collection("postgres")]
public class MigrationTests(PostgresFixture fixture)
{
    [Fact]
    public async Task Migrate_OnEmptyDatabase_AppliesAllMigrations()
    {
        await using var db = PostgresFixture.CreateContext(await fixture.CreateEmptyDatabaseAsync());

        await db.Database.MigrateAsync();

        var applied = await db.Database.GetAppliedMigrationsAsync();
        Assert.Equal(db.Database.GetMigrations(), applied);
        Assert.Empty(await db.Database.GetPendingMigrationsAsync());
        Assert.Contains(applied, m => m.EndsWith("_InitialCreate"));
        Assert.Contains(applied, m => m.EndsWith("_AddUpdatedAtTriggers"));
        Assert.Contains(applied, m => m.EndsWith("_SeedReferenceData"));
        Assert.Contains(applied, m => m.EndsWith("_MessagesCursorIndex"));
    }

    [Fact]
    public void Model_HasNoPendingChanges_ComparedToMigrations()
    {
        // Если вы изменили сущности/конфигурации и забыли сделать миграцию — тест упадёт
        using var db = PostgresFixture.CreateContext("Host=localhost;Database=unused");

        Assert.False(db.Database.HasPendingModelChanges());
    }

    [Fact]
    public async Task Migrate_DownToZero_RemovesAllTables()
    {
        await using var db = PostgresFixture.CreateContext(await fixture.CreateEmptyDatabaseAsync());
        await db.Database.MigrateAsync();

        // Проверяем методы Down() всех миграций
        await db.GetService<IMigrator>().MigrateAsync("0");

        var tables = await db.Database.SqlQueryRaw<int>(
            "SELECT count(*)::int AS \"Value\" FROM information_schema.tables " +
            "WHERE table_schema = 'public' AND table_name <> '__EFMigrationsHistory'")
            .SingleAsync();
        Assert.Equal(0, tables);
    }
}

// ---------- Справочники и индекс — на базе, созданной из миграций ----------
public class ReferenceDataTests(PostgresFixture fixture) : DbTestBase(fixture)
{
    [Fact]
    public async Task ReferenceData_IsLoadedByMigration()
    {
        await using var db = NewContext();

        Assert.Equal(11, await db.Countries.CountAsync());
        Assert.Equal(7, await db.Languages.CountAsync());
        Assert.Equal(7, await db.Games.CountAsync());
        Assert.Equal(29, await db.GameModes.CountAsync());
        Assert.Equal(5, await db.ExperienceLevels.CountAsync());
        Assert.Equal(6, await db.AgeCategories.CountAsync());
    }

    [Fact]
    public async Task Countries_ContainExpectedCodes()
    {
        await using var db = NewContext();

        var codes = await db.Countries.Select(c => c.Code).ToListAsync();

        Assert.Contains("ru", codes);
        Assert.Contains("kz", codes);
        Assert.Contains("us", codes);
        Assert.Equal(codes.Count, codes.Distinct().Count());
    }

    [Fact]
    public async Task GameModes_BelongToExistingGames_AndAreSplitCorrectly()
    {
        await using var db = NewContext();

        var cs2Modes = await db.GameModes.CountAsync(m => m.Game.Code == "cs2");
        var wotModes = await db.GameModes.CountAsync(m => m.Game.Code == "wot");

        Assert.Equal(4, cs2Modes);
        Assert.Equal(6, wotModes);
    }

    [Fact]
    public async Task AgeCategories_HaveExpectedMinAges()
    {
        await using var db = NewContext();

        var ages = await db.AgeCategories.OrderBy(c => c.MinAge).Select(c => (int)c.MinAge).ToListAsync();

        Assert.Equal(new[] { 0, 14, 16, 18, 22, 30 }, ages);
    }

    // ---------- Индекс messages (announcement_id, id) ----------

    [Fact]
    public async Task Messages_HasCursorIndex_AndOldIndexIsRemoved()
    {
        await using var db = NewContext();

        var indexes = await db.Database.SqlQueryRaw<string>(
            "SELECT indexname AS \"Value\" FROM pg_indexes " +
            "WHERE schemaname = 'public' AND tablename = 'messages'").ToListAsync();
        var definition = await db.Database.SqlQueryRaw<string>(
            "SELECT indexdef AS \"Value\" FROM pg_indexes " +
            "WHERE indexname = 'ix_messages_announcement_id_id'").SingleAsync();

        Assert.Contains("ix_messages_announcement_id_id", indexes);
        Assert.DoesNotContain("ix_messages_announcement_created", indexes);
        Assert.Contains("(announcement_id, id)", definition);
    }

    [Fact]
    public async Task Messages_CursorQuery_CanUseTheIndex()
    {
        await using var db = NewContext();
        await using var tx = await db.Database.BeginTransactionAsync();

        // Запрещаем полный перебор таблицы (только внутри этой транзакции),
        // иначе на пустой таблице планировщик выберет Seq Scan
        await db.Database.ExecuteSqlRawAsync("SET LOCAL enable_seqscan = off");

        await using var cmd = db.Database.GetDbConnection().CreateCommand();
        cmd.Transaction = tx.GetDbTransaction();
        cmd.CommandText = "EXPLAIN SELECT id FROM messages " +
                          "WHERE announcement_id = 1 AND id < 100 ORDER BY id DESC LIMIT 20";

        var plan = new StringBuilder();
        await using var reader = await cmd.ExecuteReaderAsync();
        while (await reader.ReadAsync())
            plan.AppendLine(reader.GetString(0));

        Assert.Contains("ix_messages_announcement_id_id", plan.ToString());
    }
}