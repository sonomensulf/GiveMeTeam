using GiveMeTeam.Data;
using GiveMeTeam.Data.Entities;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace Tests;

public class ApplicationsTests
{
    private readonly AppDbContext _db;
    private readonly ApplicationService _service;

    private const long CountryId = 1;
    private const long AuthorId = 1;          // автор объявления 1
    private const long ApplicantId = 2;
    private const long OtherApplicantId = 3;
    private const long OtherAuthorId = 4;     // автор объявления 2
    private const long AnnouncementId = 1;
    private const long OtherAnnouncementId = 2;

    public ApplicationsTests()
    {
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options;

        _db = new AppDbContext(options);
        _service = new ApplicationService(
            _db,
            new TestTimeProvider(new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero)));

        SeedBase();
    }

    // ---------------- ПЕРЕХОДЫ СТАТУСОВ ЗАЯВКИ ----------------

    [Theory]
    [InlineData("pending", "accepted")]
    [InlineData("pending", "rejected")]
    [InlineData("pending", "withdrawn")]
    [InlineData("accepted", "withdrawn")]   // выход из группы
    [InlineData("accepted", "rejected")]    // исключение участника
    public void Status_CanTransition_WhenTransitionIsAllowed(string from, string to)
    {
        Assert.True(ApplicationStatus.CanTransition(from, to));
        ApplicationStatus.EnsureTransition(from, to);
    }

    [Theory]
    [InlineData("pending", "pending")]
    [InlineData("accepted", "accepted")]
    [InlineData("accepted", "pending")]
    [InlineData("rejected", "pending")]
    [InlineData("rejected", "accepted")]
    [InlineData("rejected", "withdrawn")]
    [InlineData("rejected", "rejected")]
    [InlineData("withdrawn", "pending")]
    [InlineData("withdrawn", "accepted")]
    [InlineData("withdrawn", "rejected")]
    [InlineData("withdrawn", "withdrawn")]
    [InlineData("pending", "unknown")]
    [InlineData("unknown", "accepted")]
    public void Status_ThrowsConflict_WhenTransitionIsNotAllowed(string from, string to)
    {
        Assert.False(ApplicationStatus.CanTransition(from, to));

        var exception = Assert.Throws<ConflictException>(
            () => ApplicationStatus.EnsureTransition(from, to));

        Assert.Equal("invalid_status_transition", exception.Code);
        Assert.Equal(409, exception.StatusCode);
    }

    [Theory]
    [InlineData("rejected")]
    [InlineData("withdrawn")]
    public void Status_FinalStatuses_HaveNoOutgoingTransitions(string from)
    {
        foreach (var to in new[] { "pending", "accepted", "rejected", "withdrawn" })
            Assert.False(ApplicationStatus.CanTransition(from, to));
    }

    // ---------------- ПОДАЧА ЗАЯВКИ (правила T5) ----------------

    [Theory]
    [InlineData("open")]
    public void Create_AllowsOpenAnnouncement(string status)
    {
        ApplicationRules.EnsureAnnouncementOpen(status);
    }

    [Theory]
    [InlineData("full")]
    [InlineData("closed")]
    public void Create_ThrowsConflict_WhenAnnouncementIsNotOpen(string status)
    {
        var exception = Assert.Throws<ConflictException>(
            () => ApplicationRules.EnsureAnnouncementOpen(status));

        Assert.Equal("announcement_not_open", exception.Code);
        Assert.Equal(409, exception.StatusCode);
    }

    [Fact]
    public void Create_ThrowsConflict_WhenApplyingToOwnAnnouncement()
    {
        var exception = Assert.Throws<ConflictException>(
            () => ApplicationRules.EnsureNotOwnAnnouncement(AuthorId, AuthorId));

        Assert.Equal("own_announcement", exception.Code);
        Assert.Equal(409, exception.StatusCode);
    }

    [Fact]
    public void Create_AllowsApplyingToSomeoneElsesAnnouncement()
    {
        ApplicationRules.EnsureNotOwnAnnouncement(AuthorId, ApplicantId);
    }

    [Fact]
    public void Create_ThrowsConflict_WhenApplicantIsYoungerThanCategoryMinimum()
    {
        var exception = Assert.Throws<ConflictException>(
            () => ApplicationRules.EnsureApplicantAge(
                new DateOnly(2008, 1, 2), 18, new DateOnly(2026, 1, 1)));

        Assert.Equal("age_restricted", exception.Code);
        Assert.Equal(409, exception.StatusCode);
    }

    [Fact]
    public void Create_AllowsApplicantAtCategoryMinimumAge()
    {
        ApplicationRules.EnsureApplicantAge(
            new DateOnly(2008, 1, 1), 18, new DateOnly(2026, 1, 1));
    }

    [Fact]
    public void Create_AllowsAnyAgeForCategoryWithoutRestriction()
    {
        ApplicationRules.EnsureApplicantAge(
            new DateOnly(2025, 12, 31), 0, new DateOnly(2026, 1, 1));
    }

    [Fact]
    public void Create_ThrowsConflict_WhenApplicantIsAlreadyInGroup()
    {
        var exception = Assert.Throws<ConflictException>(
            () => ApplicationRules.EnsureApplicantNotInGroup(true));

        Assert.Equal("already_in_group", exception.Code);
        Assert.Equal(409, exception.StatusCode);
    }

    [Fact]
    public void Create_AllowsApplicantWithoutGroup()
    {
        ApplicationRules.EnsureApplicantNotInGroup(false);
    }

    [Fact]
    public void Create_ThrowsConflict_WhenApplicantHasActiveAnnouncement()
    {
        var exception = Assert.Throws<ConflictException>(
            () => ApplicationRules.EnsureApplicantHasNoActiveAnnouncement(true));

        Assert.Equal("active_announcement_exists", exception.Code);
        Assert.Equal(409, exception.StatusCode);
    }

    [Fact]
    public void Create_AllowsApplicantWithoutActiveAnnouncement()
    {
        ApplicationRules.EnsureApplicantHasNoActiveAnnouncement(false);
    }

    [Fact]
    public void Create_ThrowsConflict_WhenPreviousApplicationWasRejected()
    {
        var exception = Assert.Throws<ConflictException>(
            () => ApplicationRules.EnsureNotRejectedBefore(true));

        Assert.Equal("application_rejected", exception.Code);
        Assert.Equal(409, exception.StatusCode);
    }

    [Fact]
    public void Create_AllowsRepeatApplication_WhenNoRejectedApplicationExists()
    {
        // после withdrawn повторная подача разрешена: rejected-заявки нет
        ApplicationRules.EnsureNotRejectedBefore(false);
    }

    [Fact]
    public void Create_ThrowsConflict_WhenActiveApplicationAlreadyExists()
    {
        var exception = Assert.Throws<ConflictException>(
            () => ApplicationRules.EnsureNoActiveApplication(true));

        Assert.Equal("application_exists", exception.Code);
        Assert.Equal(409, exception.StatusCode);
    }

    [Fact]
    public void Create_AllowsApplication_WhenNoActiveApplicationExists()
    {
        ApplicationRules.EnsureNoActiveApplication(false);
    }

    [Theory]
    [InlineData(5)]
    [InlineData(6)]
    public void Create_ThrowsConflict_WhenApplicantHasFivePendingApplications(int pending)
    {
        var exception = Assert.Throws<ConflictException>(
            () => ApplicationRules.EnsurePendingLimit(pending));

        Assert.Equal("pending_limit", exception.Code);
        Assert.Equal(409, exception.StatusCode);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(4)]
    public void Create_AllowsApplicantWithFewerThanFivePendingApplications(int pending)
    {
        ApplicationRules.EnsurePendingLimit(pending);
    }

    // ---------------- ПРИНЯТИЕ ЗАЯВКИ (правила T6) ----------------

    [Theory]
    [InlineData(4, 4)]
    [InlineData(5, 4)]
    [InlineData(2, 2)]
    public void Accept_ThrowsConflict_WhenGroupHasNoFreeSlots(int participants, int max)
    {
        var exception = Assert.Throws<ConflictException>(
            () => ApplicationRules.EnsureFreeSlot(participants, max));

        Assert.Equal("group_full", exception.Code);
        Assert.Equal(409, exception.StatusCode);
    }

    [Theory]
    [InlineData(1, 2)]
    [InlineData(3, 4)]
    [InlineData(9, 10)]
    public void Accept_AllowsWhenThereIsAtLeastOneFreeSlot(int participants, int max)
    {
        ApplicationRules.EnsureFreeSlot(participants, max);
    }

    [Fact]
    public void Accept_ThrowsConflict_WhenCandidateIsAlreadyInAnotherGroup()
    {
        var exception = Assert.Throws<ConflictException>(
            () => ApplicationRules.EnsureCandidateNotInOtherGroup(true));

        Assert.Equal("already_in_group", exception.Code);
        Assert.Equal(409, exception.StatusCode);
    }

    [Fact]
    public void Accept_AllowsCandidateWithoutGroup()
    {
        ApplicationRules.EnsureCandidateNotInOtherGroup(false);
    }

    [Fact]
    public void Accept_ThrowsConflict_WhenCandidateHasActiveAnnouncement()
    {
        var exception = Assert.Throws<ConflictException>(
            () => ApplicationRules.EnsureCandidateHasNoActiveAnnouncement(true));

        Assert.Equal("active_announcement_exists", exception.Code);
        Assert.Equal(409, exception.StatusCode);
    }

    [Fact]
    public void Accept_AllowsCandidateWithoutActiveAnnouncement()
    {
        ApplicationRules.EnsureCandidateHasNoActiveAnnouncement(false);
    }

    [Fact]
    public void Accept_OnlyPendingApplicationCanBeAccepted()
    {
        ApplicationStatus.EnsureTransition(ApplicationStatus.Pending, ApplicationStatus.Accepted);

        foreach (var from in new[] { "accepted", "rejected", "withdrawn" })
        {
            var exception = Assert.Throws<ConflictException>(
                () => ApplicationStatus.EnsureTransition(from, ApplicationStatus.Accepted));
            Assert.Equal("invalid_status_transition", exception.Code);
        }
    }

    // ---------------- АВТОМАТИЧЕСКИЕ ПЕРЕХОДЫ open <-> full ----------------

    [Theory]
    // принятие заявки: participants = автор + принятые, включая только что принятого
    [InlineData("open", 3, 4, "open")]
    [InlineData("open", 4, 4, "full")]
    // выход / исключение / отклонение участника из полной группы
    [InlineData("full", 3, 4, "open")]
    [InlineData("full", 1, 2, "open")]
    // группа остаётся полной, пока мест нет
    [InlineData("full", 4, 4, "full")]
    // закрытое объявление статус не меняет
    [InlineData("closed", 1, 4, "closed")]
    public void GroupChange_RecalculatesAnnouncementStatus(
        string current, int participants, int max, string expected)
    {
        var target = AnnouncementStatus.Recalculate(current, participants, max);

        Assert.Equal(expected, target);
        if (target != current)
            AnnouncementStatus.EnsureTransition(current, target);
    }

    // ---------------- ПРАВА ДОСТУПА (403) ----------------

    [Fact]
    public void Accept_ThrowsForbidden_WhenCurrentUserIsNotAuthor()
    {
        var exception = Assert.Throws<ForbiddenException>(
            () => ApplicationRules.EnsureIsAuthor(
                AuthorId, ApplicantId, "Принимать заявки может только автор объявления"));

        Assert.Equal("forbidden", exception.Code);
        Assert.Equal(403, exception.StatusCode);
    }

    [Fact]
    public void Accept_AllowsAuthor()
    {
        ApplicationRules.EnsureIsAuthor(AuthorId, AuthorId, "msg");
    }

    [Fact]
    public void Reject_ThrowsForbidden_WhenCurrentUserIsApplicantInsteadOfAuthor()
    {
        var exception = Assert.Throws<ForbiddenException>(
            () => ApplicationRules.EnsureIsAuthor(
                AuthorId, ApplicantId, "Отклонять заявки может только автор объявления"));

        Assert.Equal(403, exception.StatusCode);
    }

    [Fact]
    public void Withdraw_ThrowsForbidden_WhenCurrentUserIsNotApplicant()
    {
        // автор не может отозвать чужую заявку
        var exception = Assert.Throws<ForbiddenException>(
            () => ApplicationRules.EnsureIsApplicant(
                ApplicantId, AuthorId, "Отозвать заявку может только заявитель"));

        Assert.Equal("forbidden", exception.Code);
        Assert.Equal(403, exception.StatusCode);
    }

    [Fact]
    public void Withdraw_AllowsApplicant()
    {
        ApplicationRules.EnsureIsApplicant(ApplicantId, ApplicantId, "msg");
    }

    // ---------------- МОИ ЗАЯВКИ (ListMineAsync) ----------------

    [Fact]
    public async Task ListMine_ReturnsOnlyOwnApplications()
    {
        AddApplication(AnnouncementId, ApplicantId, "pending", Day(1));
        AddApplication(AnnouncementId, OtherApplicantId, "pending", Day(2));
        await _db.SaveChangesAsync();

        var result = await _service.ListMineAsync(ApplicantId, CancellationToken.None);

        var item = Assert.Single(result);
        Assert.Equal("pending", item.Status);
    }

    [Fact]
    public async Task ListMine_ReturnsAllStatuses_NewestFirst()
    {
        AddApplication(AnnouncementId, OtherApplicantId, "withdrawn", Day(1));
        AddApplication(OtherAnnouncementId, OtherApplicantId, "pending", Day(3));
        AddApplication(AnnouncementId, OtherApplicantId, "accepted", Day(2));
        await _db.SaveChangesAsync();

        var result = await _service.ListMineAsync(OtherApplicantId, CancellationToken.None);

        Assert.Equal(3, result.Count);
        Assert.Equal(
            new[] { "pending", "accepted", "withdrawn" },
            result.Select(x => x.Status).ToArray());
    }

    [Fact]
    public async Task ListMine_IncludesAnnouncementInfo()
    {
        AddApplication(AnnouncementId, ApplicantId, "pending", Day(1));
        await _db.SaveChangesAsync();

        var result = await _service.ListMineAsync(ApplicantId, CancellationToken.None);

        var item = Assert.Single(result);
        Assert.Equal(AnnouncementId, item.Announcement.Id);
        Assert.Equal("Announcement 1", item.Announcement.Title);
        Assert.Equal(AuthorId, item.Announcement.AuthorId);
        Assert.Equal("author", item.Announcement.AuthorNickname);
        Assert.Equal("Test Game", item.Announcement.Game.Name);
        Assert.Equal("Test Mode", item.Announcement.GameMode.Name);
    }

    [Fact]
    public async Task ListMine_ReturnsEmptyList_WhenUserHasNoApplications()
    {
        var result = await _service.ListMineAsync(ApplicantId, CancellationToken.None);

        Assert.Empty(result);
    }

    // ---------------- ВХОДЯЩИЕ ЗАЯВКИ НА ВСЕ ОБЪЯВЛЕНИЯ (ListAllAsync) ----------------

    [Fact]
    public async Task ListAll_ReturnsOnlyApplicationsToAuthorsAnnouncements()
    {
        AddApplication(AnnouncementId, ApplicantId, "pending", Day(1));
        AddApplication(OtherAnnouncementId, OtherApplicantId, "pending", Day(2));
        await _db.SaveChangesAsync();

        var result = await _service.ListAllAsync(AuthorId, CancellationToken.None);

        var item = Assert.Single(result);
        Assert.Equal(AnnouncementId, item.Announcement.Id);
        Assert.Equal(ApplicantId, item.Applicant.Id);
    }

    [Fact]
    public async Task ListAll_ReturnsAllStatuses_NewestFirst()
    {
        AddApplication(AnnouncementId, ApplicantId, "rejected", Day(1));
        AddApplication(AnnouncementId, OtherApplicantId, "accepted", Day(2));
        await _db.SaveChangesAsync();

        var result = await _service.ListAllAsync(AuthorId, CancellationToken.None);

        Assert.Equal(2, result.Count);
        Assert.Equal(OtherApplicantId, result[0].Applicant.Id);
        Assert.Equal(ApplicantId, result[1].Applicant.Id);
    }

    [Fact]
    public async Task ListAll_CalculatesApplicantAge()
    {
        // OtherApplicant родился 2000-06-15, «сегодня» 2026-01-01 -> 25 полных лет
        AddApplication(AnnouncementId, OtherApplicantId, "pending", Day(1));
        await _db.SaveChangesAsync();

        var result = await _service.ListAllAsync(AuthorId, CancellationToken.None);

        var item = Assert.Single(result);
        Assert.Equal(25, item.Applicant.Age);
        Assert.Equal("applicant2", item.Applicant.Nickname);
    }

    [Fact]
    public async Task ListAll_ReturnsEmptyList_WhenAuthorHasNoIncomingApplications()
    {
        var result = await _service.ListAllAsync(AuthorId, CancellationToken.None);

        Assert.Empty(result);
    }

    // ---------------- ЗАЯВКИ НА ОДНО ОБЪЯВЛЕНИЕ (ListOneAnnouncementAsync) ----------------

    [Fact]
    public async Task ListOne_ThrowsNotFound_WhenAnnouncementDoesNotExist()
    {
        var exception = await Assert.ThrowsAsync<NotFoundException>(
            () => _service.ListOneAnnouncementAsync(999, AuthorId, CancellationToken.None));

        Assert.Equal("not_found", exception.Code);
        Assert.Equal(404, exception.StatusCode);
    }

    [Fact]
    public async Task ListOne_ThrowsForbidden_WhenCurrentUserIsNotAuthor()
    {
        AddApplication(AnnouncementId, ApplicantId, "pending", Day(1));
        await _db.SaveChangesAsync();

        var exception = await Assert.ThrowsAsync<ForbiddenException>(
            () => _service.ListOneAnnouncementAsync(
                AnnouncementId, ApplicantId, CancellationToken.None));

        Assert.Equal("forbidden", exception.Code);
        Assert.Equal(403, exception.StatusCode);
    }

    [Fact]
    public async Task ListOne_ReturnsApplicationsOfThatAnnouncementOnly_NewestFirst()
    {
        AddApplication(AnnouncementId, ApplicantId, "pending", Day(1));
        AddApplication(AnnouncementId, OtherApplicantId, "accepted", Day(2));
        AddApplication(OtherAnnouncementId, ApplicantId, "pending", Day(3));
        await _db.SaveChangesAsync();

        var result = await _service.ListOneAnnouncementAsync(
            AnnouncementId, AuthorId, CancellationToken.None);

        Assert.Equal(2, result.Count);
        Assert.All(result, x => Assert.Equal(AnnouncementId, x.Announcement.Id));
        Assert.Equal(OtherApplicantId, result[0].Applicant.Id);
        Assert.Equal(ApplicantId, result[1].Applicant.Id);
    }

    [Fact]
    public async Task ListOne_ReturnsEmptyList_WhenAnnouncementHasNoApplications()
    {
        var result = await _service.ListOneAnnouncementAsync(
            AnnouncementId, AuthorId, CancellationToken.None);

        Assert.Empty(result);
    }

    // ---------------- ВСПОМОГАТЕЛЬНЫЕ МЕТОДЫ ----------------

    private static DateTimeOffset Day(int day) =>
        new(2025, 12, day, 0, 0, 0, TimeSpan.Zero);

    private Application AddApplication(
        long announcementId, long applicantId, string status, DateTimeOffset createdAt)
    {
        var application = new Application
        {
            AnnouncementId = announcementId,
            ApplicantId = applicantId,
            Status = status,
            CreatedAt = createdAt,
            UpdatedAt = createdAt
        };
        _db.Applications.Add(application);
        return application;
    }

    private User NewUser(long id, string nickname, DateOnly birthDate) => new()
    {
        Id = id,
        Nickname = nickname,
        Email = $"{nickname}@example.com",
        PasswordHash = "hash",
        BirthDate = birthDate,
        CountryId = CountryId
    };

    private Announcement NewAnnouncement(long id, long authorId, string title) => new()
    {
        Id = id,
        AuthorId = authorId,
        GameId = 1,
        GameModeId = 1,
        Title = title,
        Description = "Description",
        ExperienceLevelId = 1,
        AgeCategoryId = 1,
        MaxParticipants = 4,
        Status = "open"
    };

    // Справочники, 4 пользователя и 2 объявления
    private void SeedBase()
    {
        _db.Countries.Add(new Country { Id = CountryId, Code = "ru", Name = "Russia" });
        _db.Games.Add(new Game { Id = 1, Code = "test", Name = "Test Game" });
        _db.GameModes.Add(new GameMode { Id = 1, GameId = 1, Name = "Test Mode" });
        _db.ExperienceLevels.Add(new ExperienceLevel { Id = 1, Code = "newbie", Name = "Newbie" });
        _db.AgeCategories.Add(new AgeCategory { Id = 1, Code = "all", Name = "All", MinAge = 0 });

        _db.Users.AddRange(
            NewUser(AuthorId, "author", new DateOnly(1990, 1, 1)),
            NewUser(ApplicantId, "applicant1", new DateOnly(2005, 1, 1)),
            NewUser(OtherApplicantId, "applicant2", new DateOnly(2000, 6, 15)),
            NewUser(OtherAuthorId, "author2", new DateOnly(1995, 3, 3)));

        _db.Announcements.AddRange(
            NewAnnouncement(AnnouncementId, AuthorId, "Announcement 1"),
            NewAnnouncement(OtherAnnouncementId, OtherAuthorId, "Announcement 2"));

        _db.SaveChanges();
    }

    private sealed class TestTimeProvider(DateTimeOffset utcNow) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => utcNow;
    }
}