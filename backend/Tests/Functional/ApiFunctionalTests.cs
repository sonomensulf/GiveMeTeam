using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using GiveMeTeam.Data;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Tests;

[Collection("postgres")]
public sealed class ApiFunctionalTests(PostgresFixture fixture) : IAsyncLifetime
{
    private string _connectionString = null!;
    private WebApplicationFactory<Program> _factory = null!;
    private HttpClient _client = null!;

    public Task InitializeAsync()
    {
        return InitializeCoreAsync();
    }

    private async Task InitializeCoreAsync()
    {
        _connectionString = await fixture.CreateDatabaseAsync();
        _factory = new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
        {
            builder.UseEnvironment("Testing");
            builder.ConfigureServices(services =>
            {
                services.RemoveAll<AppDbContext>();
                services.RemoveAll<DbContextOptions<AppDbContext>>();
                services.AddDbContext<AppDbContext>(options => options
                    .UseNpgsql(_connectionString)
                    .UseSnakeCaseNamingConvention());
            });
        });
        _client = _factory.CreateClient(new WebApplicationFactoryClientOptions
        {
            AllowAutoRedirect = false
        });
    }

    public async Task DisposeAsync()
    {
        _client.Dispose();
        await _factory.DisposeAsync();
    }

    [Fact]
    public async Task Register_Login_Create_Apply_Accept_And_Chat()
    {
        var countryId = await GetReferenceIdAsync("/countries", "code", "ru");
        var author = await RegisterAndLoginAsync("api_author", "author@example.com", countryId);
        var member = await RegisterAndLoginAsync("api_member", "member@example.com", countryId);
        var references = await AnnouncementReferencesAsync();

        var created = await author.PostAsJsonAsync("/announcements", new
        {
            game_id = references.GameId,
            game_mode_id = references.GameModeId,
            title = "Ищем игрока",
            description = "Вечерние игры",
            experience_level_id = references.ExperienceId,
            language_ids = new[] { references.LanguageId },
            age_category_id = references.AgeCategoryId,
            max_participants = 4,
            status = "open"
        });
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        var announcementId = (long)(await ReadJsonAsync(created))["id"]!;

        var applied = await member.PostAsync($"/announcements/{announcementId}/applications", null);
        Assert.Equal(HttpStatusCode.Created, applied.StatusCode);
        var applicationId = (long)(await ReadJsonAsync(applied))["id"]!;

        var accepted = await author.PostAsync($"/applications/{applicationId}/accept", null);
        Assert.Equal(HttpStatusCode.OK, accepted.StatusCode);
        Assert.Equal("accepted", (string?)(await ReadJsonAsync(accepted))["status"]);

        var sent = await member.PostAsJsonAsync($"/announcements/{announcementId}/messages", new { body = "Привет, команда!" });
        Assert.Equal(HttpStatusCode.Created, sent.StatusCode);
        var message = await ReadJsonAsync(sent);
        Assert.Equal("Привет, команда!", (string?)message["body"]);

        var listed = await member.GetAsync($"/announcements/{announcementId}/messages");
        Assert.Equal(HttpStatusCode.OK, listed.StatusCode);
        Assert.Equal(1, (int)Assert.IsType<JsonArray>((await ReadJsonAsync(listed))["items"]!).Count);
    }

    [Fact]
    public async Task ClosingAnnouncement_WithdrawsApplications_AndClearsChat()
    {
        var countryId = await GetReferenceIdAsync("/countries", "code", "ru");
        var author = await RegisterAndLoginAsync("close_author", "close-author@example.com", countryId);
        var member = await RegisterAndLoginAsync("close_member", "close-member@example.com", countryId);
        var references = await AnnouncementReferencesAsync();
        var announcementId = await CreateAnnouncementAsync(author, references, "Закрываем набор");
        var application = await member.PostAsync($"/announcements/{announcementId}/applications", null);
        var applicationId = (long)(await ReadJsonAsync(application))["id"]!;
        Assert.Equal(HttpStatusCode.OK, (await author.PostAsync($"/applications/{applicationId}/accept", null)).StatusCode);
        Assert.Equal(HttpStatusCode.Created, (await member.PostAsJsonAsync(
            $"/announcements/{announcementId}/messages", new { body = "До закрытия" })).StatusCode);

        var closed = await author.PostAsync($"/announcements/{announcementId}/close", null);
        Assert.Equal(HttpStatusCode.OK, closed.StatusCode);
        Assert.Equal("closed", (string?)(await ReadJsonAsync(closed))["status"]);
        var appStatus = await author.GetAsync($"/announcements/{announcementId}/applications");
        Assert.Equal("withdrawn", (string?)Assert.IsType<JsonArray>(await ReadJsonAsync(appStatus))[0]!["status"]);
        var chat = await member.GetAsync($"/announcements/{announcementId}/messages");
        Assert.Equal(HttpStatusCode.Forbidden, chat.StatusCode);
        await using var db = PostgresFixture.CreateContext(_connectionString);
        Assert.All(await db.Messages.ToListAsync(), m => Assert.NotNull(m.DeletedAt));
    }

    [Fact]
    public async Task ChatSupportsLatest_OlderAndNewerCursors()
    {
        var countryId = await GetReferenceIdAsync("/countries", "code", "ru");
        var author = await RegisterAndLoginAsync("chat_author", "chat-author@example.com", countryId);
        var member = await RegisterAndLoginAsync("chat_member", "chat-member@example.com", countryId);
        var refs = await AnnouncementReferencesAsync();
        var announcementId = await CreateAnnouncementAsync(author, refs, "Чат с курсорами");
        var appResponse = await member.PostAsync($"/announcements/{announcementId}/applications", null);
        var appId = (long)(await ReadJsonAsync(appResponse))["id"]!;
        await author.PostAsync($"/applications/{appId}/accept", null);
        var messageIds = new List<long>();
        for (var i = 1; i <= 5; i++)
        {
            var response = await author.PostAsJsonAsync($"/announcements/{announcementId}/messages", new { body = $"Сообщение {i}" });
            messageIds.Add((long)(await ReadJsonAsync(response))["id"]!);
        }

        var latest = await ReadJsonAsync(await member.GetAsync($"/announcements/{announcementId}/messages?limit=2"));
        Assert.Equal(new[] { messageIds[4], messageIds[3] }, Ids(latest));
        Assert.True((bool)latest["has_more"]!);
        var older = await ReadJsonAsync(await member.GetAsync($"/announcements/{announcementId}/messages?before_id={messageIds[3]}&limit=2"));
        Assert.Equal(new[] { messageIds[2], messageIds[1] }, Ids(older));
        // Новее 3-го только 4-е и 5-е: оба помещаются в limit, дальше ничего нет
        var newer = await ReadJsonAsync(await member.GetAsync($"/announcements/{announcementId}/messages?after_id={messageIds[2]}&limit=2"));
        Assert.Equal(new[] { messageIds[4], messageIds[3] }, Ids(newer));
        Assert.False((bool)newer["has_more"]!);

        // Новее 2-го три сообщения (3, 4, 5): вернутся ближайшие к курсору, 5-е останется
        var newerWithMore = await ReadJsonAsync(await member.GetAsync($"/announcements/{announcementId}/messages?after_id={messageIds[1]}&limit=2"));
        Assert.Equal(new[] { messageIds[3], messageIds[2] }, Ids(newerWithMore));
        Assert.True((bool)newerWithMore["has_more"]!);
    }

    [Fact]
    public async Task ApiReturnsStableErrorCodesAndHttpStatuses()
    {
        var anonymous = await _client.PostAsJsonAsync("/announcements", new { });
        Assert.Equal(HttpStatusCode.Unauthorized, anonymous.StatusCode);

        var countryId = await GetReferenceIdAsync("/countries", "code", "ru");
        var user = await RegisterAndLoginAsync("errors_user", "errors@example.com", countryId);
        var invalidChat = await user.GetAsync("/announcements/999999/messages?before_id=5&after_id=6");
        Assert.Equal(HttpStatusCode.BadRequest, invalidChat.StatusCode);
        var error = await ReadJsonAsync(invalidChat);
        Assert.Equal("invalid_cursor", (string?)error["code"]);
        Assert.False(string.IsNullOrWhiteSpace((string?)error["message"]));

        var invalidLogin = await _client.PostAsJsonAsync("/auth/login", new { email = "missing@example.com", password = "wrong" });
        Assert.Equal(HttpStatusCode.Unauthorized, invalidLogin.StatusCode);
        Assert.Equal("invalid_credentials", (string?)(await ReadJsonAsync(invalidLogin))["code"]);
    }

    private async Task<HttpClient> RegisterAndLoginAsync(string nickname, string email, long countryId)
    {
        var registration = await _client.PostAsJsonAsync("/auth/register", new
        {
            nickname,
            email,
            birth_date = "1990-01-01",
            password = "Secure!Password123",
            country_id = countryId
        });
        Assert.Equal(HttpStatusCode.Created, registration.StatusCode);
        var client = _factory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });
        var login = await client.PostAsJsonAsync("/auth/login", new { email, password = "Secure!Password123" });
        Assert.Equal(HttpStatusCode.OK, login.StatusCode);
        return client;
    }

    private async Task<long> CreateAnnouncementAsync(HttpClient client, (long GameId, long GameModeId, long ExperienceId, long AgeCategoryId, long LanguageId) r, string title)
    {
        var response = await client.PostAsJsonAsync("/announcements", new
        {
            game_id = r.GameId, game_mode_id = r.GameModeId, title, description = "Описание объявления",
            experience_level_id = r.ExperienceId, language_ids = new[] { r.LanguageId },
            age_category_id = r.AgeCategoryId, max_participants = 4, status = "open"
        });
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return (long)(await ReadJsonAsync(response))["id"]!;
    }

    private async Task<(long GameId, long GameModeId, long ExperienceId, long AgeCategoryId, long LanguageId)> AnnouncementReferencesAsync()
    {
        var gameId = await GetReferenceIdAsync("/games", "code", "cs2");
        var modes = Assert.IsType<JsonArray>(await ReadJsonAsync(await _client.GetAsync($"/games/{gameId}/modes")));
        var mode = Assert.IsType<JsonObject>(modes.First(x => (string?)x!["name"] == "Premier"));
        return (gameId, (long)mode["id"]!, await GetReferenceIdAsync("/experience-levels", "code", "newbie"),
            await GetReferenceIdAsync("/age-categories", "code", "all"), await GetReferenceIdAsync("/languages", "code", "ru"));
    }

    private async Task<long> GetReferenceIdAsync(string path, string key, string value)
    {
        var rows = Assert.IsType<JsonArray>(await ReadJsonAsync(await _client.GetAsync(path)));
        return (long)Assert.IsType<JsonObject>(rows.First(x => (string?)x![key] == value))["id"]!;
    }

    private static async Task<JsonNode> ReadJsonAsync(HttpResponseMessage response) =>
        (await response.Content.ReadFromJsonAsync<JsonNode>())!;

    private static long[] Ids(JsonNode result) =>
        Assert.IsType<JsonArray>(result["items"]!).Select(x => (long)x!["id"]!).ToArray();
}
