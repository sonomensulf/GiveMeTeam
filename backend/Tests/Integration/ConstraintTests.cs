using GiveMeTeam.Data.Entities;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using Xunit;

namespace Tests;

public class ConstraintTests(PostgresFixture fixture) : DbTestBase(fixture)
{
    // ================= CHECK: users =================

    [Fact]
    public async Task Users_RejectEmailWithUppercase()
    {
        var error = await ExpectPgErrorAsync(
            () => AddUserAsync("alice", email: "Alice@Example.com"));

        Assert.Equal(PostgresErrorCodes.CheckViolation, error.SqlState);
        Assert.Equal("ck_users_email_lower", error.ConstraintName);
    }

    [Fact]
    public async Task Users_RejectBirthDateInFuture()
    {
        var future = DateOnly.FromDateTime(DateTime.UtcNow.AddDays(2));

        var error = await ExpectPgErrorAsync(() => AddUserAsync("alice", birthDate: future));

        Assert.Equal("ck_users_birth_date_not_future", error.ConstraintName);
    }

    [Fact]
    public async Task Users_RejectBlankNickname()
    {
        var error = await ExpectPgErrorAsync(() => AddUserAsync("   "));

        Assert.Equal("ck_users_nickname_not_empty", error.ConstraintName);
    }

    // ================= UNIQUE: users =================

    [Fact]
    public async Task Users_RejectDuplicateNickname()
    {
        await AddUserAsync("alice", email: "a1@example.com");

        var error = await ExpectPgErrorAsync(() => AddUserAsync("alice", email: "a2@example.com"));

        Assert.Equal(PostgresErrorCodes.UniqueViolation, error.SqlState);
        Assert.Equal("uq_users_nickname", error.ConstraintName);
    }

    [Fact]
    public async Task Users_RejectDuplicateEmail()
    {
        await AddUserAsync("alice", email: "same@example.com");

        var error = await ExpectPgErrorAsync(() => AddUserAsync("bob", email: "same@example.com"));

        Assert.Equal("uq_users_email", error.ConstraintName);
    }

    // ================= CHECK: announcements =================

    [Fact]
    public Task Announcements_RejectBlankTitle() =>
        AssertAnnouncementRejectedAsync(a => a.Title = "   ", "ck_announcements_title_not_empty");

    [Fact]
    public Task Announcements_RejectDescriptionLongerThan2000() =>
        AssertAnnouncementRejectedAsync(
            a => a.Description = new string('a', 2001), "ck_announcements_description_length");

    [Theory]
    [InlineData(1)]
    [InlineData(11)]
    public Task Announcements_RejectMaxParticipantsOutside2To10(int value) =>
        AssertAnnouncementRejectedAsync(
            a => a.MaxParticipants = (short)value, "ck_announcements_max_participants");

    [Fact]
    public Task Announcements_RejectUnknownStatus() =>
        AssertAnnouncementRejectedAsync(a => a.Status = "done", "ck_announcements_status");

    private async Task AssertAnnouncementRejectedAsync(Action<Announcement> breakIt, string constraint)
    {
        var author = await AddUserAsync("author");
        var announcement = await BuildAnnouncementAsync(author.Id);
        breakIt(announcement);

        await using var db = NewContext();
        db.Announcements.Add(announcement);
        var error = await ExpectPgErrorAsync(() => db.SaveChangesAsync());

        Assert.Equal(PostgresErrorCodes.CheckViolation, error.SqlState);
        Assert.Equal(constraint, error.ConstraintName);
    }

    // ================= CHECK: messages, applications =================

    [Fact]
    public async Task Messages_RejectBlankBody()
    {
        var author = await AddUserAsync("author");
        var announcement = await AddAnnouncementAsync(author.Id);

        var error = await ExpectPgErrorAsync(() => AddMessageAsync(announcement.Id, author.Id, "   "));

        Assert.Equal("ck_messages_body_not_empty", error.ConstraintName);
    }

    [Fact]
    public async Task Applications_RejectUpdatedAtEarlierThanCreatedAt()
    {
        var author = await AddUserAsync("author");
        var applicant = await AddUserAsync("applicant");
        var announcement = await AddAnnouncementAsync(author.Id);

        await using var db = NewContext();
        var error = await ExpectPgErrorAsync(() => db.Database.ExecuteSqlInterpolatedAsync(
            $@"INSERT INTO applications (announcement_id, applicant_id, status, created_at, updated_at)
               VALUES ({announcement.Id}, {applicant.Id}, 'pending', now(), now() - interval '1 day')"));

        Assert.Equal("ck_applications_updated_at", error.ConstraintName);
    }

    // ================= Частичный индекс: одно активное объявление =================

    [Theory]
    [InlineData("open", "open")]
    [InlineData("open", "full")]
    [InlineData("full", "open")]
    public async Task Announcements_RejectSecondActiveAnnouncementOfSameAuthor(string first, string second)
    {
        var author = await AddUserAsync("author");
        await AddAnnouncementAsync(author.Id, first);

        var error = await ExpectPgErrorAsync(() => AddAnnouncementAsync(author.Id, second));

        Assert.Equal(PostgresErrorCodes.UniqueViolation, error.SqlState);
        Assert.Equal("uq_announcements_author_active", error.ConstraintName);
    }

    [Fact]
    public async Task Announcements_AllowManyClosedAnnouncementsPlusOneActive()
    {
        var author = await AddUserAsync("author");

        await AddAnnouncementAsync(author.Id, "closed");
        await AddAnnouncementAsync(author.Id, "closed");
        await AddAnnouncementAsync(author.Id, "open");   // исключение не ожидается

        await using var db = NewContext();
        Assert.Equal(3, await db.Announcements.CountAsync(a => a.AuthorId == author.Id));
    }

    [Fact]
    public async Task Announcements_AllowDifferentAuthorsToHaveActiveAnnouncements()
    {
        var first = await AddUserAsync("author1");
        var second = await AddUserAsync("author2");

        await AddAnnouncementAsync(first.Id, "open");
        await AddAnnouncementAsync(second.Id, "open");
    }

    // ================= Частичные индексы: заявки =================

    [Theory]
    [InlineData("pending", "pending")]
    [InlineData("pending", "accepted")]
    [InlineData("accepted", "pending")]
    public async Task Applications_RejectSecondActiveApplicationToSameAnnouncement(
        string first, string second)
    {
        var author = await AddUserAsync("author");
        var applicant = await AddUserAsync("applicant");
        var announcement = await AddAnnouncementAsync(author.Id);
        await AddApplicationAsync(announcement.Id, applicant.Id, first);

        var error = await ExpectPgErrorAsync(
            () => AddApplicationAsync(announcement.Id, applicant.Id, second));

        Assert.Equal("uq_applications_announcement_applicant_active", error.ConstraintName);
    }

    [Theory]
    [InlineData("rejected")]
    [InlineData("withdrawn")]
    public async Task Applications_AllowNewApplicationAfterFinalStatus(string finalStatus)
    {
        var author = await AddUserAsync("author");
        var applicant = await AddUserAsync("applicant");
        var announcement = await AddAnnouncementAsync(author.Id);
        await AddApplicationAsync(announcement.Id, applicant.Id, finalStatus);

        await AddApplicationAsync(announcement.Id, applicant.Id, "pending");   // исключения нет
    }

    [Fact]
    public async Task Applications_RejectAcceptedInTwoGroups()
    {
        var author1 = await AddUserAsync("author1");
        var author2 = await AddUserAsync("author2");
        var applicant = await AddUserAsync("applicant");
        var announcement1 = await AddAnnouncementAsync(author1.Id);
        var announcement2 = await AddAnnouncementAsync(author2.Id);
        await AddApplicationAsync(announcement1.Id, applicant.Id, "accepted");

        var error = await ExpectPgErrorAsync(
            () => AddApplicationAsync(announcement2.Id, applicant.Id, "accepted"));

        Assert.Equal("uq_applications_applicant_accepted", error.ConstraintName);
    }

    [Fact]
    public async Task Applications_AllowPendingInManyAnnouncements()
    {
        var author1 = await AddUserAsync("author1");
        var author2 = await AddUserAsync("author2");
        var applicant = await AddUserAsync("applicant");
        var announcement1 = await AddAnnouncementAsync(author1.Id);
        var announcement2 = await AddAnnouncementAsync(author2.Id);

        await AddApplicationAsync(announcement1.Id, applicant.Id, "pending");
        await AddApplicationAsync(announcement2.Id, applicant.Id, "pending");
    }

    // ================= Составной FK (game_id, game_mode_id) =================

    [Fact]
    public async Task Announcements_RejectGameModeFromAnotherGame()
    {
        var author = await AddUserAsync("author");
        var announcement = await BuildAnnouncementAsync(author.Id);   // игра cs2

        // подменяем режим на режим Dota 2
        await using var db = NewContext();
        announcement.GameModeId = await db.GameModes
            .Where(m => m.Game.Code == "dota2" && m.Name == "Turbo")
            .Select(m => m.Id).SingleAsync();
        db.Announcements.Add(announcement);

        var error = await ExpectPgErrorAsync(() => db.SaveChangesAsync());

        Assert.Equal(PostgresErrorCodes.ForeignKeyViolation, error.SqlState);
        Assert.Equal("fk_announcements_game_modes_game_id_game_mode_id", error.ConstraintName);
    }

    [Fact]
    public async Task Announcements_AcceptGameModeOfTheSameGame()
    {
        var author = await AddUserAsync("author");

        await AddAnnouncementAsync(author.Id);   // cs2 + Premier, исключения нет
    }

    // ================= FK users.country_id =================

    [Fact]
    public async Task Users_RejectNonExistentCountry()
    {
        var error = await ExpectPgErrorAsync(() => AddUserAsync("alice", countryId: 99999));

        Assert.Equal(PostgresErrorCodes.ForeignKeyViolation, error.SqlState);
        Assert.Equal("fk_users_countries_country_id", error.ConstraintName);
    }

    [Fact]
    public async Task Countries_CannotBeDeleted_WhenUsersReferenceThem()
    {
        var user = await AddUserAsync("alice");

        await using var db = NewContext();
        var error = await ExpectPgErrorAsync(() => db.Database.ExecuteSqlInterpolatedAsync(
            $"DELETE FROM countries WHERE id = {user.CountryId}"));

        Assert.Equal("fk_users_countries_country_id", error.ConstraintName);
    }

    [Fact]
    public async Task Countries_CanBeDeleted_WhenNoUsersReferenceThem()
    {
        await AddUserAsync("alice");   // пользователь из России

        await using var db = NewContext();
        var deleted = await db.Database.ExecuteSqlRawAsync("DELETE FROM countries WHERE code = 'jp'");

        Assert.Equal(1, deleted);
    }

    // ================= Каскады и Restrict =================

    [Fact]
    public async Task DeletingAnnouncement_CascadesToApplicationsMessagesAndLanguages()
    {
        var author = await AddUserAsync("author");
        var member = await AddUserAsync("member");
        var announcement = await AddAnnouncementAsync(author.Id, "closed");
        await AddApplicationAsync(announcement.Id, member.Id, "withdrawn");
        await AddMessageAsync(announcement.Id, author.Id, "Привет");

        await using (var db = NewContext())
        {
            var ru = await db.Languages.SingleAsync(l => l.Code == "ru");
            db.AnnouncementLanguages.Add(
                new AnnouncementLanguage { AnnouncementId = announcement.Id, LanguageId = ru.Id });
            await db.SaveChangesAsync();
        }

        await using (var db = NewContext())
            await db.Database.ExecuteSqlInterpolatedAsync(
                $"DELETE FROM announcements WHERE id = {announcement.Id}");

        await using var check = NewContext();
        Assert.Equal(0, await check.Announcements.CountAsync());
        Assert.Equal(0, await check.Applications.CountAsync());
        Assert.Equal(0, await check.Messages.CountAsync());
        Assert.Equal(0, await check.AnnouncementLanguages.CountAsync());
        Assert.Equal(2, await check.Users.CountAsync());   // пользователи на месте
    }

    [Fact]
    public async Task Users_CannotBeDeleted_WhenTheyAuthoredAnnouncements()
    {
        var author = await AddUserAsync("author");
        await AddAnnouncementAsync(author.Id, "closed");

        await using var db = NewContext();
        var error = await ExpectPgErrorAsync(() => db.Database.ExecuteSqlInterpolatedAsync(
            $"DELETE FROM users WHERE id = {author.Id}"));

        Assert.Equal("fk_announcements_users_author_id", error.ConstraintName);
    }
}