using GiveMeTeam.Data;
using GiveMeTeam.Data.Entities;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace Tests;

public class MessagesTests
{
    private readonly AppDbContext _db;
    private readonly MessageService _service;

    private const long CountryId = 1;

    private const long AuthorId = 1;          // автор объявлений 1 и 3
    private const long MemberId = 2;          // заявка accepted в объявлении 1
    private const long PendingUserId = 3;     // заявка pending
    private const long RejectedUserId = 4;    // заявка rejected
    private const long WithdrawnUserId = 5;   // заявка withdrawn
    private const long StrangerId = 6;        // автор объявления 2, в объявлении 1 посторонний

    private const long AnnouncementId = 1;        // open
    private const long OtherAnnouncementId = 2;   // open, другой автор
    private const long ClosedAnnouncementId = 3;  // closed

    public MessagesTests()
    {
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options;

        _db = new AppDbContext(options);
        _service = new MessageService(
            _db,
            new TestTimeProvider(new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero)));

        SeedBase();
    }

    // ---------------- ПРОВЕРКА ПАРАМЕТРОВ ВЫДАЧИ (400) ----------------

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    [InlineData(101)]
    public async Task List_ThrowsValidationException_WhenLimitIsOutside1To100(int limit)
    {
        var exception = await Assert.ThrowsAsync<ValidationException>(
            () => ListAsync(AnnouncementId, AuthorId, limit: limit));

        Assert.Equal("invalid_limit", exception.Code);
        Assert.Equal(400, exception.StatusCode);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(100)]
    public async Task List_AcceptsBoundaryLimits(int limit)
    {
        var result = await ListAsync(AnnouncementId, AuthorId, limit: limit);

        Assert.Empty(result.Items);
    }

    [Fact]
    public async Task List_ThrowsValidationException_WhenBothCursorsAreProvided()
    {
        var exception = await Assert.ThrowsAsync<ValidationException>(
            () => ListAsync(AnnouncementId, AuthorId, before: 5, after: 3));

        Assert.Equal("invalid_cursor", exception.Code);
        Assert.Equal(400, exception.StatusCode);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-5)]
    public async Task List_ThrowsValidationException_WhenBeforeIdIsLessThanOne(long before)
    {
        var exception = await Assert.ThrowsAsync<ValidationException>(
            () => ListAsync(AnnouncementId, AuthorId, before: before));

        Assert.Equal("invalid_cursor", exception.Code);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-5)]
    public async Task List_ThrowsValidationException_WhenAfterIdIsLessThanOne(long after)
    {
        var exception = await Assert.ThrowsAsync<ValidationException>(
            () => ListAsync(AnnouncementId, AuthorId, after: after));

        Assert.Equal("invalid_cursor", exception.Code);
    }

    [Fact]
    public async Task List_AcceptsCursorEqualToOne()
    {
        AddMessages(AnnouncementId, AuthorId, 1, 3);
        await _db.SaveChangesAsync();

        var result = await ListAsync(AnnouncementId, AuthorId, before: 1);

        Assert.Empty(result.Items);
        Assert.False(result.HasMore);
    }

    // ---------------- ДОСТУП К ЧАТУ (404 / 403 / 409) ----------------

    [Fact]
    public async Task List_ThrowsNotFound_WhenAnnouncementDoesNotExist()
    {
        var exception = await Assert.ThrowsAsync<NotFoundException>(
            () => ListAsync(999, AuthorId));

        Assert.Equal("not_found", exception.Code);
        Assert.Equal(404, exception.StatusCode);
    }

    [Theory]
    [InlineData(StrangerId)]
    [InlineData(PendingUserId)]
    [InlineData(RejectedUserId)]
    [InlineData(WithdrawnUserId)]
    public async Task List_ThrowsForbidden_WhenUserHasNoAccessToChat(long userId)
    {
        var exception = await Assert.ThrowsAsync<ForbiddenException>(
            () => ListAsync(AnnouncementId, userId));

        Assert.Equal("forbidden", exception.Code);
        Assert.Equal(403, exception.StatusCode);
    }

    [Theory]
    [InlineData(AuthorId)]
    [InlineData(MemberId)]
    public async Task List_AllowsAuthorAndAcceptedMember(long userId)
    {
        AddMessages(AnnouncementId, AuthorId, 1, 2);
        await _db.SaveChangesAsync();

        var result = await ListAsync(AnnouncementId, userId);

        Assert.Equal(2, result.Items.Count);
    }

    [Fact]
    public async Task List_ThrowsConflict_WhenAnnouncementIsClosed()
    {
        var exception = await Assert.ThrowsAsync<ConflictException>(
            () => ListAsync(ClosedAnnouncementId, AuthorId));

        Assert.Equal("chat_closed", exception.Code);
        Assert.Equal(409, exception.StatusCode);
    }

    [Fact]
    public async Task List_ThrowsForbidden_BeforeChatClosedCheck_ForStrangerInClosedAnnouncement()
    {
        // сначала проверяется доступ, потом статус объявления
        await Assert.ThrowsAsync<ForbiddenException>(
            () => ListAsync(ClosedAnnouncementId, StrangerId));
    }

    [Fact]
    public async Task List_LosesAccessImmediately_WhenMemberApplicationBecomesRejected()
    {
        AddMessage(1, AnnouncementId, MemberId, "Привет от участника");
        await _db.SaveChangesAsync();

        var memberApplication = await _db.Applications.SingleAsync(
            a => a.AnnouncementId == AnnouncementId && a.ApplicantId == MemberId);
        memberApplication.Status = ApplicationStatus.Rejected;
        await _db.SaveChangesAsync();

        // участник больше не имеет доступа
        await Assert.ThrowsAsync<ForbiddenException>(
            () => ListAsync(AnnouncementId, MemberId));

        // а ранее отправленные им сообщения сохраняются и видны автору
        var result = await ListAsync(AnnouncementId, AuthorId);
        var item = Assert.Single(result.Items);
        Assert.Equal("Привет от участника", item.Body);
    }

    // ---------------- КУРСОРНАЯ ВЫДАЧА: БЕЗ КУРСОРОВ ----------------

    [Fact]
    public async Task List_WithoutCursors_ReturnsLatestMessagesNewestFirst()
    {
        AddMessages(AnnouncementId, AuthorId, 1, 10);
        await _db.SaveChangesAsync();

        var result = await ListAsync(AnnouncementId, AuthorId, limit: 3);

        Assert.Equal(new long[] { 10, 9, 8 }, Ids(result));
        Assert.True(result.HasMore);
    }

    [Fact]
    public async Task List_WithoutCursors_UsesDefaultLimitOf20()
    {
        AddMessages(AnnouncementId, AuthorId, 1, 25);
        await _db.SaveChangesAsync();

        var result = await ListAsync(AnnouncementId, AuthorId);

        Assert.Equal(20, result.Items.Count);
        Assert.Equal(25, result.Items[0].Id);
        Assert.Equal(6, result.Items[^1].Id);
        Assert.True(result.HasMore);
    }

    [Fact]
    public async Task List_HasMoreIsFalse_WhenMessagesCountEqualsLimit()
    {
        AddMessages(AnnouncementId, AuthorId, 1, 3);
        await _db.SaveChangesAsync();

        var result = await ListAsync(AnnouncementId, AuthorId, limit: 3);

        Assert.Equal(new long[] { 3, 2, 1 }, Ids(result));
        Assert.False(result.HasMore);
    }

    [Fact]
    public async Task List_ReturnsEmptyList_WhenChatHasNoMessages()
    {
        var result = await ListAsync(AnnouncementId, AuthorId);

        Assert.Empty(result.Items);
        Assert.False(result.HasMore);
    }

    [Fact]
    public async Task List_ReturnsSenderAndBody()
    {
        AddMessage(1, AnnouncementId, MemberId, "Привет, во сколько играем?");
        await _db.SaveChangesAsync();

        var result = await ListAsync(AnnouncementId, AuthorId);

        var item = Assert.Single(result.Items);
        Assert.Equal(MemberId, item.Sender.Id);
        Assert.Equal("member", item.Sender.Nickname);
        Assert.Equal("Привет, во сколько играем?", item.Body);
    }

    [Fact]
    public async Task List_ReturnsMessagesOfRequestedAnnouncementOnly()
    {
        AddMessages(AnnouncementId, AuthorId, 1, 2);
        AddMessages(OtherAnnouncementId, StrangerId, 101, 103);
        await _db.SaveChangesAsync();

        var result = await ListAsync(AnnouncementId, AuthorId);

        Assert.Equal(new long[] { 2, 1 }, Ids(result));
    }

    // ---------------- КУРСОРНАЯ ВЫДАЧА: before_id ----------------

    [Fact]
    public async Task List_BeforeId_ReturnsMessagesOlderThanCursorClosestToIt()
    {
        AddMessages(AnnouncementId, AuthorId, 1, 10);
        await _db.SaveChangesAsync();

        var result = await ListAsync(AnnouncementId, AuthorId, before: 8, limit: 3);

        Assert.Equal(new long[] { 7, 6, 5 }, Ids(result));
        Assert.True(result.HasMore);
    }

    [Fact]
    public async Task List_BeforeId_HasMoreIsFalse_WhenNoOlderMessagesRemain()
    {
        AddMessages(AnnouncementId, AuthorId, 1, 10);
        await _db.SaveChangesAsync();

        var result = await ListAsync(AnnouncementId, AuthorId, before: 3, limit: 5);

        Assert.Equal(new long[] { 2, 1 }, Ids(result));
        Assert.False(result.HasMore);
    }

    [Fact]
    public async Task List_BeforeId_ScrollingUpLoadsAllMessagesWithoutGapsOrDuplicates()
    {
        AddMessages(AnnouncementId, AuthorId, 1, 7);
        await _db.SaveChangesAsync();

        var all = new List<long>();
        long? before = null;
        bool hasMore;
        do
        {
            var page = await ListAsync(AnnouncementId, AuthorId, before: before, limit: 3);
            all.AddRange(Ids(page));
            before = page.Items[^1].Id;   // следующий курсор: id последнего элемента
            hasMore = page.HasMore;
        } while (hasMore);

        Assert.Equal(new long[] { 7, 6, 5, 4, 3, 2, 1 }, all);
    }

    // ---------------- КУРСОРНАЯ ВЫДАЧА: after_id ----------------

    [Fact]
    public async Task List_AfterId_ReturnsMessagesNewerThanCursorNewestFirst()
    {
        AddMessages(AnnouncementId, AuthorId, 1, 10);
        await _db.SaveChangesAsync();

        var result = await ListAsync(AnnouncementId, AuthorId, after: 8, limit: 5);

        Assert.Equal(new long[] { 10, 9 }, Ids(result));
        Assert.False(result.HasMore);
    }

    [Fact]
    public async Task List_AfterId_ReturnsMessagesClosestToCursor_WhenMoreThanLimitAccumulated()
    {
        AddMessages(AnnouncementId, AuthorId, 1, 10);
        await _db.SaveChangesAsync();

        // сообщения 3..10 новее курсора 2, но берутся ближайшие к нему: 3, 4, 5
        var result = await ListAsync(AnnouncementId, AuthorId, after: 2, limit: 3);

        Assert.Equal(new long[] { 5, 4, 3 }, Ids(result));
        Assert.True(result.HasMore);
    }

    [Fact]
    public async Task List_AfterId_ReturnsEmptyList_WhenCursorIsNewestMessage()
    {
        AddMessages(AnnouncementId, AuthorId, 1, 10);
        await _db.SaveChangesAsync();

        var result = await ListAsync(AnnouncementId, AuthorId, after: 10);

        Assert.Empty(result.Items);
        Assert.False(result.HasMore);
    }

    [Fact]
    public async Task List_AfterId_PollingLoadsAllNewMessagesWithoutGapsOrDuplicates()
    {
        AddMessages(AnnouncementId, AuthorId, 1, 10);
        await _db.SaveChangesAsync();

        var all = new List<long>();
        long cursor = 1;
        bool hasMore;
        do
        {
            var page = await ListAsync(AnnouncementId, AuthorId, after: cursor, limit: 3);
            // порядок «новые первыми» внутри порции
            Assert.Equal(page.Items.Select(i => i.Id).OrderByDescending(x => x), Ids(page));
            all.AddRange(Ids(page));
            cursor = page.Items[0].Id;    // следующий курсор: id первого элемента
            hasMore = page.HasMore;
        } while (hasMore);

        Assert.Equal(new long[] { 4, 3, 2, 7, 6, 5, 10, 9, 8 }, all);
    }

    // ---------------- УДАЛЁННЫЕ СООБЩЕНИЯ ----------------

    [Fact]
    public async Task List_SkipsDeletedMessages()
    {
        AddMessages(AnnouncementId, AuthorId, 1, 5);
        MarkDeleted(3);
        MarkDeleted(5);
        await _db.SaveChangesAsync();

        var result = await ListAsync(AnnouncementId, AuthorId);

        Assert.Equal(new long[] { 4, 2, 1 }, Ids(result));
    }

    [Fact]
    public async Task List_DeletedMessagesDoNotCountTowardsLimitOrHasMore()
    {
        AddMessages(AnnouncementId, AuthorId, 1, 5);
        MarkDeleted(4);
        MarkDeleted(5);
        await _db.SaveChangesAsync();

        var result = await ListAsync(AnnouncementId, AuthorId, limit: 3);

        Assert.Equal(new long[] { 3, 2, 1 }, Ids(result));
        Assert.False(result.HasMore);
    }

    [Fact]
    public async Task List_CursorMayPointToDeletedMessage()
    {
        AddMessages(AnnouncementId, AuthorId, 1, 5);
        MarkDeleted(3);
        await _db.SaveChangesAsync();

        var older = await ListAsync(AnnouncementId, AuthorId, before: 3);
        var newer = await ListAsync(AnnouncementId, AuthorId, after: 3);

        Assert.Equal(new long[] { 2, 1 }, Ids(older));
        Assert.Equal(new long[] { 5, 4 }, Ids(newer));
    }

    // ---------------- ОТПРАВКА СООБЩЕНИЯ: ВАЛИДАЦИЯ ТЕКСТА (T9) ----------------

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("\n\t ")]
    public async Task Send_ThrowsValidationException_WhenBodyIsEmpty(string? body)
    {
        var exception = await Assert.ThrowsAsync<ValidationException>(
            () => _service.SendAsync(
                AnnouncementId, AuthorId, new CreateMessageRequest(body), CancellationToken.None));

        Assert.Equal("invalid_body", exception.Code);
        Assert.Equal(400, exception.StatusCode);
    }

    [Fact]
    public async Task Send_ThrowsValidationException_WhenBodyExceeds2000Characters()
    {
        var exception = await Assert.ThrowsAsync<ValidationException>(
            () => _service.SendAsync(
                AnnouncementId, AuthorId,
                new CreateMessageRequest(new string('a', 2001)), CancellationToken.None));

        Assert.Equal("invalid_body", exception.Code);
        Assert.Equal(400, exception.StatusCode);
    }

    [Theory]
    [InlineData("x")]
    [InlineData("  Привет  ")]
    public void Body_IsAccepted_WhenNotEmpty(string body)
    {
        MessageRules.EnsureBodyValid(body);
    }

    [Fact]
    public void Body_IsAccepted_WhenExactly2000Characters()
    {
        MessageRules.EnsureBodyValid(new string('a', 2000));
    }

    [Fact]
    public void Body_IsRejected_WhenExactly2001Characters()
    {
        var exception = Assert.Throws<ValidationException>(
            () => MessageRules.EnsureBodyValid(new string('a', 2001)));

        Assert.Equal("invalid_body", exception.Code);
    }

    // ---------------- ПРАВИЛА ДОСТУПА К ЧАТУ ----------------

    [Fact]
    public void Chat_ThrowsForbidden_WhenUserHasNoAccess()
    {
        var exception = Assert.Throws<ForbiddenException>(
            () => MessageRules.EnsureHasChatAccess(false));

        Assert.Equal("forbidden", exception.Code);
        Assert.Equal(403, exception.StatusCode);
    }

    [Fact]
    public void Chat_AllowsUserWithAccess()
    {
        MessageRules.EnsureHasChatAccess(true);
    }

    [Theory]
    [InlineData("open")]
    [InlineData("full")]
    public void Chat_IsAvailable_WhenAnnouncementIsActive(string status)
    {
        MessageRules.EnsureChatActive(status);
    }

    [Theory]
    [InlineData("closed")]
    [InlineData("unknown")]
    public void Chat_ThrowsConflict_WhenAnnouncementIsNotActive(string status)
    {
        var exception = Assert.Throws<ConflictException>(
            () => MessageRules.EnsureChatActive(status));

        Assert.Equal("chat_closed", exception.Code);
        Assert.Equal(409, exception.StatusCode);
    }

    // ---------------- МЯГКОЕ УДАЛЕНИЕ: ПРАВИЛА ----------------

    [Fact]
    public void Delete_AllowsAnnouncementAuthor()
    {
        MessageRules.EnsureCanDelete(isAuthor: true, isSenderWithAccess: false);
    }

    [Fact]
    public void Delete_AllowsSenderWhoStillHasAccess()
    {
        MessageRules.EnsureCanDelete(isAuthor: false, isSenderWithAccess: true);
    }

    [Fact]
    public void Delete_AllowsAuthorWhoIsAlsoSender()
    {
        MessageRules.EnsureCanDelete(isAuthor: true, isSenderWithAccess: true);
    }

    [Fact]
    public void Delete_ThrowsForbidden_WhenUserIsNeitherAuthorNorSenderWithAccess()
    {
        // сюда попадают чужие сообщения и бывший участник, потерявший доступ
        var exception = Assert.Throws<ForbiddenException>(
            () => MessageRules.EnsureCanDelete(isAuthor: false, isSenderWithAccess: false));

        Assert.Equal("forbidden", exception.Code);
        Assert.Equal(403, exception.StatusCode);
    }

    [Fact]
    public void Delete_ThrowsNotFound_WhenMessageIsAlreadyDeleted()
    {
        var exception = Assert.Throws<NotFoundException>(
            () => MessageRules.EnsureNotDeleted(
                new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero)));

        Assert.Equal("not_found", exception.Code);
        Assert.Equal(404, exception.StatusCode);
    }

    [Fact]
    public void Delete_AllowsMessageThatIsNotDeleted()
    {
        MessageRules.EnsureNotDeleted(null);
    }

    // ---------------- ВСПОМОГАТЕЛЬНЫЕ МЕТОДЫ ----------------

    private Task<MessageListResponse> ListAsync(
        long announcementId, long userId,
        long? before = null, long? after = null, int? limit = null) =>
        _service.ListAsync(
            announcementId, userId,
            new MessageListFilter(before, after, limit),
            CancellationToken.None);

    private static long[] Ids(MessageListResponse response) =>
        response.Items.Select(i => i.Id).ToArray();

    private Message AddMessage(
        long id, long announcementId, long senderId, string body,
        DateTimeOffset? deletedAt = null)
    {
        var message = new Message
        {
            Id = id,
            AnnouncementId = announcementId,
            SenderId = senderId,
            Body = body,
            CreatedAt = new DateTimeOffset(2025, 12, 1, 0, 0, 0, TimeSpan.Zero),
            DeletedAt = deletedAt
        };
        _db.Messages.Add(message);
        return message;
    }

    // Сообщения с id от fromId до toId включительно
    private void AddMessages(long announcementId, long senderId, long fromId, long toId)
    {
        for (var id = fromId; id <= toId; id++)
            AddMessage(id, announcementId, senderId, $"Сообщение {id}");
    }

    private void MarkDeleted(long messageId)
    {
        var message = _db.Messages.Local.Single(m => m.Id == messageId);
        message.DeletedAt = new DateTimeOffset(2025, 12, 2, 0, 0, 0, TimeSpan.Zero);
    }

    private User NewUser(long id, string nickname) => new()
    {
        Id = id,
        Nickname = nickname,
        Email = $"{nickname}@example.com",
        PasswordHash = "hash",
        BirthDate = new DateOnly(2000, 1, 1),
        CountryId = CountryId
    };

    private Announcement NewAnnouncement(long id, long authorId, string status) => new()
    {
        Id = id,
        AuthorId = authorId,
        GameId = 1,
        GameModeId = 1,
        Title = $"Announcement {id}",
        Description = "Description",
        ExperienceLevelId = 1,
        AgeCategoryId = 1,
        MaxParticipants = 4,
        Status = status
    };

    private Application NewApplication(long announcementId, long applicantId, string status) => new()
    {
        AnnouncementId = announcementId,
        ApplicantId = applicantId,
        Status = status,
        CreatedAt = new DateTimeOffset(2025, 12, 1, 0, 0, 0, TimeSpan.Zero),
        UpdatedAt = new DateTimeOffset(2025, 12, 1, 0, 0, 0, TimeSpan.Zero)
    };

    // Справочники, 6 пользователей, 3 объявления и заявки в разных статусах
    private void SeedBase()
    {
        _db.Countries.Add(new Country { Id = CountryId, Code = "ru", Name = "Russia" });
        _db.Games.Add(new Game { Id = 1, Code = "test", Name = "Test Game" });
        _db.GameModes.Add(new GameMode { Id = 1, GameId = 1, Name = "Test Mode" });
        _db.ExperienceLevels.Add(new ExperienceLevel { Id = 1, Code = "newbie", Name = "Newbie" });
        _db.AgeCategories.Add(new AgeCategory { Id = 1, Code = "all", Name = "All", MinAge = 0 });

        _db.Users.AddRange(
            NewUser(AuthorId, "author"),
            NewUser(MemberId, "member"),
            NewUser(PendingUserId, "pending"),
            NewUser(RejectedUserId, "rejected"),
            NewUser(WithdrawnUserId, "withdrawn"),
            NewUser(StrangerId, "stranger"));

        _db.Announcements.AddRange(
            NewAnnouncement(AnnouncementId, AuthorId, "open"),
            NewAnnouncement(OtherAnnouncementId, StrangerId, "open"),
            NewAnnouncement(ClosedAnnouncementId, AuthorId, "closed"));

        _db.Applications.AddRange(
            NewApplication(AnnouncementId, MemberId, "accepted"),
            NewApplication(AnnouncementId, PendingUserId, "pending"),
            NewApplication(AnnouncementId, RejectedUserId, "rejected"),
            NewApplication(AnnouncementId, WithdrawnUserId, "withdrawn"));

        _db.SaveChanges();
    }

    private sealed class TestTimeProvider(DateTimeOffset utcNow) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => utcNow;
    }
}