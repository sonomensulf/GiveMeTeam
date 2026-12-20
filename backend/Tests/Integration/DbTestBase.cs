using GiveMeTeam.Data;
using GiveMeTeam.Data.Entities;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using Xunit;

namespace Tests;

[Collection("postgres")]
public abstract class DbTestBase(PostgresFixture fixture) : IAsyncLifetime
{
    protected string ConnectionString = null!;

    // xUnit создаёт новый экземпляр класса на КАЖДЫЙ тест,
    // поэтому у каждого теста своя чистая база
    public async Task InitializeAsync() =>
        ConnectionString = await fixture.CreateDatabaseAsync();

    public Task DisposeAsync() => Task.CompletedTask;

    protected AppDbContext NewContext() => PostgresFixture.CreateContext(ConnectionString);

    // ---------- Заполнение данных (справочники уже есть из миграции) ----------

    protected async Task<User> AddUserAsync(
        string nickname, DateOnly? birthDate = null, string? email = null, long? countryId = null)
    {
        await using var db = NewContext();
        var user = new User
        {
            Nickname = nickname,
            Email = email ?? $"{nickname.ToLowerInvariant()}@example.com",
            PasswordHash = "hash",
            BirthDate = birthDate ?? new DateOnly(2000, 1, 1),
            CountryId = countryId
                ?? await db.Countries.Where(c => c.Code == "ru").Select(c => c.Id).SingleAsync()
        };
        db.Users.Add(user);
        await db.SaveChangesAsync();
        return user;
    }

    // Собирает объявление, но НЕ сохраняет (чтобы тест мог что-то испортить)
    protected async Task<Announcement> BuildAnnouncementAsync(
        long authorId, string status = "open", string gameCode = "cs2", string modeName = "Premier")
    {
        await using var db = NewContext();
        var game = await db.Games.SingleAsync(g => g.Code == gameCode);
        var mode = await db.GameModes.SingleAsync(m => m.GameId == game.Id && m.Name == modeName);
        var exp = await db.ExperienceLevels.SingleAsync(e => e.Code == "newbie");
        var age = await db.AgeCategories.SingleAsync(c => c.Code == "all");

        return new Announcement
        {
            AuthorId = authorId,
            GameId = game.Id,
            GameModeId = mode.Id,
            Title = "Title",
            Description = "Description",
            ExperienceLevelId = exp.Id,
            AgeCategoryId = age.Id,
            MaxParticipants = 4,
            Status = status
        };
    }

    protected async Task<Announcement> AddAnnouncementAsync(long authorId, string status = "open")
    {
        var announcement = await BuildAnnouncementAsync(authorId, status);
        await using var db = NewContext();
        db.Announcements.Add(announcement);
        await db.SaveChangesAsync();
        return announcement;
    }

    protected async Task<Application> AddApplicationAsync(
        long announcementId, long applicantId, string status = "pending")
    {
        await using var db = NewContext();
        var application = new Application
        {
            AnnouncementId = announcementId,
            ApplicantId = applicantId,
            Status = status
        };
        db.Applications.Add(application);
        await db.SaveChangesAsync();
        return application;
    }

    protected async Task<Message> AddMessageAsync(long announcementId, long senderId, string body)
    {
        await using var db = NewContext();
        var message = new Message { AnnouncementId = announcementId, SenderId = senderId, Body = body };
        db.Messages.Add(message);
        await db.SaveChangesAsync();
        return message;
    }

    // ---------- Проверка ошибок БД ----------

    // SaveChanges оборачивает ошибку PostgreSQL в DbUpdateException,
    // а ExecuteSql... бросает PostgresException напрямую. Достаём её в обоих случаях.
    protected static async Task<PostgresException> ExpectPgErrorAsync(Func<Task> action)
    {
        var ex = await Assert.ThrowsAnyAsync<Exception>(action);
        return ex as PostgresException
            ?? ex.InnerException as PostgresException
            ?? throw new Xunit.Sdk.XunitException($"Ожидалась ошибка PostgreSQL, получено: {ex}");
    }
}