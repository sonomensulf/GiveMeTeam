using GiveMeTeam.Data;
using Microsoft.EntityFrameworkCore;

namespace Tests;

public class AnnouncementsTests
{
    private readonly AppDbContext _db;
    private readonly AnnouncementService _service;

    public AnnouncementsTests()
    {
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options;

        _db = new AppDbContext(options);
        _service = new AnnouncementService(
            _db,
            new TestTimeProvider(new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero)));
    }

    [Theory]
    [InlineData("open", "full")]
    [InlineData("open", "closed")]
    [InlineData("full", "open")]
    [InlineData("full", "closed")]
    [InlineData("closed", "open")]
    public void Status_CanTransition_WhenTransitionIsAllowed(string from, string to)
    {
        Assert.True(AnnouncementStatus.CanTransition(from, to));
        AnnouncementStatus.EnsureTransition(from, to);
    }

    [Theory]
    [InlineData("open", "open")]
    [InlineData("full", "full")]
    [InlineData("closed", "closed")]
    [InlineData("closed", "full")]
    [InlineData("full", "unknown")]
    [InlineData("unknown", "open")]
    public void Status_ThrowsConflict_WhenTransitionIsNotAllowed(string from, string to)
    {
        Assert.False(AnnouncementStatus.CanTransition(from, to));

        var exception = Assert.Throws<ConflictException>(
            () => AnnouncementStatus.EnsureTransition(from, to));

        Assert.Equal("invalid_status_transition", exception.Code);
        Assert.Equal(409, exception.StatusCode);
    }

    [Theory]
    [InlineData("open", true)]
    [InlineData("full", true)]
    [InlineData("closed", false)]
    public void Status_IdentifiesActiveAnnouncements(string status, bool expected)
    {
        Assert.Equal(expected, AnnouncementStatus.IsActive(status));
    }

    [Theory]
    [InlineData("open", 2, 4, "open")]
    [InlineData("open", 4, 4, "full")]
    [InlineData("open", 5, 4, "full")]
    [InlineData("full", 3, 4, "open")]
    [InlineData("full", 4, 4, "full")]
    [InlineData("closed", 3, 4, "closed")]
    public void Status_RecalculatesAfterParticipantOrCapacityChange(
        string current, int participants, int maxParticipants, string expected)
    {
        Assert.Equal(expected,
            AnnouncementStatus.Recalculate(current, participants, maxParticipants));
    }

    [Fact]
    public void Create_ThrowsConflict_WhenAuthorAlreadyHasAnActiveAnnouncement()
    {
        var exception = Assert.Throws<ConflictException>(
            () => AnnouncementRules.EnsureNoOtherActiveAnnouncement(true));

        Assert.Equal("active_announcement_exists", exception.Code);
        Assert.Equal(409, exception.StatusCode);
    }

    [Fact]
    public void Create_AllowsAuthorWithoutAnActiveAnnouncement()
    {
        AnnouncementRules.EnsureNoOtherActiveAnnouncement(false);
    }

    [Fact]
    public void CreateOrActivate_ThrowsConflict_WhenAuthorHasAcceptedApplication()
    {
        var exception = Assert.Throws<ConflictException>(
            () => AnnouncementRules.EnsureAuthorNotInAcceptedGroup(true));

        Assert.Equal("already_in_group", exception.Code);
        Assert.Equal(409, exception.StatusCode);
    }

    [Fact]
    public void CreateOrActivate_AllowsAuthorWithoutAcceptedApplication()
    {
        AnnouncementRules.EnsureAuthorNotInAcceptedGroup(false);
    }

    [Fact]
    public void Create_ThrowsConflict_WhenAuthorAlreadyHasTenAnnouncements()
    {
        var exception = Assert.Throws<ConflictException>(
            () => AnnouncementRules.EnsureAnnouncementLimit(10));

        Assert.Equal("announcement_limit", exception.Code);
        Assert.Equal(409, exception.StatusCode);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(9)]
    public void Create_AllowsAuthorWithFewerThanTenAnnouncements(int total)
    {
        AnnouncementRules.EnsureAnnouncementLimit(total);
    }

    [Fact]
    public void Create_ThrowsConflict_WhenAuthorIsYoungerThanCategoryMinimum()
    {
        var exception = Assert.Throws<ConflictException>(
            () => AnnouncementRules.EnsureAuthorAge(
                new DateOnly(2008, 1, 2), 18, new DateOnly(2026, 1, 1)));

        Assert.Equal("age_restricted", exception.Code);
        Assert.Equal(409, exception.StatusCode);
    }

    [Fact]
    public void Create_AllowsAuthorAtCategoryMinimumAge()
    {
        AnnouncementRules.EnsureAuthorAge(
            new DateOnly(2008, 1, 1), 18, new DateOnly(2026, 1, 1));
    }

    [Fact]
    public void Update_ThrowsConflict_WhenMaxParticipantsWouldExcludeCurrentMembers()
    {
        var exception = Assert.Throws<ConflictException>(
            () => AnnouncementRules.EnsureMaxParticipants(participants: 4, maxParticipants: 3));

        Assert.Equal("max_participants_too_small", exception.Code);
        Assert.Equal(409, exception.StatusCode);
    }

    [Fact]
    public void Update_AllowsMaxParticipantsEqualToCurrentMemberCount()
    {
        AnnouncementRules.EnsureMaxParticipants(participants: 4, maxParticipants: 4);
    }

    [Fact]
    public void Update_ThrowsConflict_WhenRestrictedFieldsChangeAndApplicationsExist()
    {
        var exception = Assert.Throws<ConflictException>(
            () => AnnouncementRules.EnsureFieldsEditable(
                restrictedFieldsChanged: true, hasApplications: true));

        Assert.Equal("fields_locked", exception.Code);
        Assert.Equal(409, exception.StatusCode);
    }

    [Theory]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(false, false)]
    public void Update_AllowsEdit_WhenFieldsAreUnchangedOrNoApplicationsExist(
        bool restrictedFieldsChanged, bool hasApplications)
    {
        AnnouncementRules.EnsureFieldsEditable(restrictedFieldsChanged, hasApplications);
    }

    [Theory]
    [InlineData("open")]
    [InlineData("full")]
    public void Delete_ThrowsConflict_WhenAnnouncementIsNotClosed(string status)
    {
        var exception = Assert.Throws<ConflictException>(
            () => AnnouncementRules.EnsureCanDelete(status));

        Assert.Equal("invalid_status_transition", exception.Code);
        Assert.Equal(409, exception.StatusCode);
    }

    [Fact]
    public void Delete_AllowsClosedAnnouncement()
    {
        AnnouncementRules.EnsureCanDelete(AnnouncementStatus.Closed);
    }

    [Fact]
    public async Task Create_ThrowsValidationException_WhenTitleIsEmpty()
    {
        var exception = await CreateAndGetValidationExceptionAsync(
            ValidRequest(title: "  "));

        Assert.Equal("invalid_title", exception.Code);
    }

    [Fact]
    public async Task Create_ThrowsValidationException_WhenTitleExceeds150Characters()
    {
        var exception = await CreateAndGetValidationExceptionAsync(
            ValidRequest(title: new string('a', 151)));

        Assert.Equal("invalid_title", exception.Code);
    }

    [Fact]
    public async Task Create_ThrowsValidationException_WhenDescriptionIsEmpty()
    {
        var exception = await CreateAndGetValidationExceptionAsync(
            ValidRequest(description: "  "));

        Assert.Equal("invalid_description", exception.Code);
    }

    [Fact]
    public async Task Create_ThrowsValidationException_WhenDescriptionExceeds2000Characters()
    {
        var exception = await CreateAndGetValidationExceptionAsync(
            ValidRequest(description: new string('a', 2001)));

        Assert.Equal("invalid_description", exception.Code);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(11)]
    public async Task Create_ThrowsValidationException_WhenMaxParticipantsIsOutside2To10(
        int maxParticipants)
    {
        var exception = await CreateAndGetValidationExceptionAsync(
            ValidRequest(maxParticipants: maxParticipants));

        Assert.Equal("invalid_max_participants", exception.Code);
    }

    [Theory]
    [InlineData("full")]
    [InlineData("pending")]
    [InlineData("")]
    public async Task Create_ThrowsValidationException_WhenInitialStatusIsNotOpenOrClosed(
        string status)
    {
        var exception = await CreateAndGetValidationExceptionAsync(
            ValidRequest(status: status));

        Assert.Equal("invalid_status", exception.Code);
    }

    [Fact]
    public async Task Create_ThrowsValidationException_WhenNoLanguageIsProvided()
    {
        var exception = await CreateAndGetValidationExceptionAsync(
            ValidRequest(languageIds: []));

        Assert.Equal("invalid_languages", exception.Code);
    }

    [Fact]
    public async Task Create_ThrowsValidationException_WhenLanguageIdsAreDuplicated()
    {
        var exception = await CreateAndGetValidationExceptionAsync(
            ValidRequest(languageIds: [1, 1]));

        Assert.Equal("invalid_languages", exception.Code);
    }

    [Fact]
    public async Task Create_AcceptsBoundaryValuesForTitleDescriptionAndGroupSize()
    {
        var request = ValidRequest(
            title: new string('t', 150),
            description: new string('d', 2000),
            maxParticipants: 10);

        // These checks run before database reference checks and transaction creation.
        // Invalid reference IDs therefore produce invalid_game, proving format validation passed.
        var exception = await CreateAndGetValidationExceptionAsync(request);

        Assert.Equal("invalid_game", exception.Code);
    }

    private async Task<ValidationException> CreateAndGetValidationExceptionAsync(
        CreateAnnouncementRequest request)
    {
        return await Assert.ThrowsAsync<ValidationException>(
            () => _service.CreateAsync(1, request, CancellationToken.None));
    }

    private static CreateAnnouncementRequest ValidRequest(
        string? title = "Looking for teammates",
        string? description = "Let's play together",
        int maxParticipants = 4,
        string? status = "open",
        List<long>? languageIds = null) => new(
            GameId: 1,
            GameModeId: 1,
            Title: title,
            Description: description,
            ExperienceLevelId: 1,
            LanguageIds: languageIds ?? [1],
            AgeCategoryId: 1,
            MaxParticipants: maxParticipants,
            Status: status);

    private sealed class TestTimeProvider(DateTimeOffset utcNow) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => utcNow;
    }
}
