using Microsoft.EntityFrameworkCore;
using GiveMeTeam.Data.Entities;
using Npgsql;
using Xunit;

namespace Tests;

public class TransactionTests(PostgresFixture fixture) : DbTestBase(fixture)
{
    [Fact]
    public async Task Rollback_DiscardsEverythingDoneInTransaction()
    {
        await using (var db = NewContext())
        {
            await using var tx = await db.Database.BeginTransactionAsync();
            db.Users.Add(new User
            {
                Nickname = "ghost",
                Email = "ghost@example.com",
                PasswordHash = "hash",
                BirthDate = new DateOnly(2000, 1, 1),
                CountryId = await db.Countries.Where(c => c.Code == "ru").Select(c => c.Id).SingleAsync()
            });
            await db.SaveChangesAsync();

            await tx.RollbackAsync();
        }

        await using var check = NewContext();
        Assert.False(await check.Users.AnyAsync());
    }

    [Fact]
    public async Task Transaction_IsRolledBackAsAWhole_WhenSecondStepViolatesIndex()
    {
        var author = await AddUserAsync("author");
        var first = await BuildAnnouncementAsync(author.Id, "open");
        var second = await BuildAnnouncementAsync(author.Id, "open");

        await using (var db = NewContext())
        {
            await using var tx = await db.Database.BeginTransactionAsync();

            db.Announcements.Add(first);
            await db.SaveChangesAsync();                       // шаг 1 успешен

            db.Announcements.Add(second);
            var error = await ExpectPgErrorAsync(() => db.SaveChangesAsync());   // шаг 2 падает
            Assert.Equal("uq_announcements_author_active", error.ConstraintName);

            await tx.RollbackAsync();
        }

        // Первое объявление тоже не должно сохраниться
        await using var check = NewContext();
        Assert.Equal(0, await check.Announcements.CountAsync());
    }

    [Fact]
    public async Task Close_T4_WithdrawsApplicationsAndDeletesMessagesAtomically()
    {
        var author = await AddUserAsync("author");
        var member = await AddUserAsync("member");
        var candidate = await AddUserAsync("candidate");
        var announcement = await AddAnnouncementAsync(author.Id);
        await AddApplicationAsync(announcement.Id, member.Id, "accepted");
        await AddApplicationAsync(announcement.Id, candidate.Id, "pending");
        await AddMessageAsync(announcement.Id, author.Id, "Привет");
        await AddMessageAsync(announcement.Id, member.Id, "Здарова");

        await using (var db = NewContext())
        {
            var service = new AnnouncementService(db, TimeProvider.System);
            await service.CloseAsync(announcement.Id, author.Id, CancellationToken.None);
        }

        await using var check = NewContext();   // свежий контекст — читаем из БД, а не из кэша
        Assert.Equal("closed", await check.Announcements
            .Where(a => a.Id == announcement.Id).Select(a => a.Status).SingleAsync());
        Assert.All(await check.Applications.ToListAsync(), a => Assert.Equal("withdrawn", a.Status));
        Assert.All(await check.Messages.ToListAsync(), m => Assert.NotNull(m.DeletedAt));
    }

    [Fact]
    public async Task Activate_T3_LeavesNoChanges_WhenAuthorAlreadyHasActiveAnnouncement()
    {
        var author = await AddUserAsync("author");
        var otherAuthor = await AddUserAsync("other");
        var otherAnnouncement = await AddAnnouncementAsync(otherAuthor.Id);
        await AddAnnouncementAsync(author.Id, "open");                         // активное
        var closed = await AddAnnouncementAsync(author.Id, "closed");          // хотим активировать
        await AddApplicationAsync(otherAnnouncement.Id, author.Id, "pending"); // не должна измениться

        await using (var db = NewContext())
        {
            var service = new AnnouncementService(db, TimeProvider.System);
            var ex = await Assert.ThrowsAsync<ConflictException>(
                () => service.ActivateAsync(closed.Id, author.Id, CancellationToken.None));
            Assert.Equal("active_announcement_exists", ex.Code);
        }

        await using var check = NewContext();
        Assert.Equal("closed", await check.Announcements
            .Where(a => a.Id == closed.Id).Select(a => a.Status).SingleAsync());
        Assert.Equal("pending", await check.Applications
            .Where(a => a.ApplicantId == author.Id).Select(a => a.Status).SingleAsync());
    }
}