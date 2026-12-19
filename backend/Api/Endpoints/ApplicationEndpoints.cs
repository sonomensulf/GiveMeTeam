using static ApiHelpers;
using System.Security.Claims;

public static class ApplicationEndpoints
{
    public static void MapApplicationEndpoints(this WebApplication app)
    {
        app.MapPost("/announcements/{id:long}/applications", CreateApplication).RequireAuthorization()
            .WithTags("Applications")
            .WithSummary("Подача заявки")
            .WithDescription("Создаёт заявку на участие в открытой группе.");

        app.MapGet("/announcements/{id:long}/applications", ListOneAnnouncementApplications).RequireAuthorization()
            .WithTags("Applications")
            .WithSummary("Просмотр заявок на одно собственное объявление")
            .WithDescription("Возвращает заявки всех статусов с данными заявителей на конкретное объявление. Используется на странице объявления");

        app.MapGet("/me/applications", ListMyApplications).RequireAuthorization()
            .WithTags("Applications")
            .WithSummary("Просмотр отправленных заявок")
            .WithDescription("Возвращает собственные заявки (на чужие объявления) всех статусов и объявления.");

        app.MapGet("/me/announcements/applications", ListAllAnnouncementsApplications).RequireAuthorization()
            .WithTags("Applications")
            .WithSummary("Просмотр заявок на все собственные объявления")
            .WithDescription("Возвращает входящие заявки на все объявления с данными заявителей и объявлений. Используется в личном кабинете");

        app.MapPost("/applications/{id:long}/accept", AcceptApplication).RequireAuthorization()
            .WithTags("Applications")
            .WithSummary("Принятие заявки")
            .WithDescription("Принимает заявку и обновляет статусы группы и других заявок.");

        app.MapPost("/applications/{id:long}/reject", RejectApplication).RequireAuthorization()
            .WithTags("Applications")
            .WithSummary("Отклонение заявки или исключение участника")
            .WithDescription("Отклоняет заявку или исключает участника из группы с запретом на повторную отправку.");

        app.MapPost("/applications/{id:long}/withdraw", WithdrawApplication).RequireAuthorization()
            .WithTags("Applications")
            .WithSummary("Отзыв заявки или выход из группы")
            .WithDescription("Отзывает заявку или удаляет участие с пересчётом статуса группы.");
    }

    private static async Task<IResult> CreateApplication(
        long id,
        ClaimsPrincipal principal,
        ApplicationService service,
        CancellationToken ct)
    {
        // id заявителя берём из cookie-сессии, а не из тела запроса
        if (CurrentUserId(principal) is not long applicantId) return Unauthorized();

        var result = await service.CreateAsync(id, applicantId, ct);
        return Results.Created($"/applications/{result.Id}", result);
    }

    private static async Task<IResult> ListMyApplications(
        ClaimsPrincipal principal,
        ApplicationService service,
        CancellationToken ct)
    {
        if (CurrentUserId(principal) is not long userId) return Unauthorized();

        var result = await service.ListMineAsync(userId, ct);
        return Results.Ok(result);
    }

    private static async Task<IResult> ListAllAnnouncementsApplications(
        ClaimsPrincipal principal,
        ApplicationService service,
        CancellationToken ct)
    {
        if (CurrentUserId(principal) is not long userId) return Unauthorized();

        var result = await service.ListAllAsync(userId, ct);
        return Results.Ok(result);
    }

    private static async Task<IResult> ListOneAnnouncementApplications(
        long id,
        ClaimsPrincipal principal,
        ApplicationService service,
        CancellationToken ct)
    {
        if (CurrentUserId(principal) is not long userId) return Unauthorized();

        var result = await service.ListOneAnnouncementAsync(id, userId, ct);
        return Results.Ok(result);
    }

    private static async Task<IResult> AcceptApplication(
        long id,
        ClaimsPrincipal principal,
        ApplicationService service,
        CancellationToken ct)
    {
        if (CurrentUserId(principal) is not long userId) return Unauthorized();

        var result = await service.AcceptAsync(id, userId, ct);
        return Results.Ok(result);
    }

    private static async Task<IResult> RejectApplication(
        long id,
        ClaimsPrincipal principal,
        ApplicationService service,
        CancellationToken ct)
    {
        if (CurrentUserId(principal) is not long userId) return Unauthorized();

        var result = await service.RejectAsync(id, userId, ct);
        return Results.Ok(result);
    }

    private static async Task<IResult> WithdrawApplication(
        long id,
        ClaimsPrincipal principal,
        ApplicationService service,
        CancellationToken ct)
    {
        if (CurrentUserId(principal) is not long userId) return Unauthorized();

        var result = await service.WithdrawAsync(id, userId, ct);
        return Results.Ok(result);
    }
}

public record ApplicationResponse(
    long Id,
    long AnnouncementId,
    long ApplicantId,
    string Status,
    DateTimeOffset CreatedAt);

public record ApplicationAnnouncementBrief(
    long Id,
    string Title,
    string Status,
    long AuthorId,
    string AuthorNickname,
    NamedRef Game,
    NamedRef GameMode);

public record MyApplicationItem(
    long Id,
    string Status,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt,
    ApplicationAnnouncementBrief Announcement);

public record ApplicantBrief(long Id, string Nickname, int Age);

public record IncomingAnnouncementBrief(long Id, string Title, string Status);

public record IncomingApplicationItem(
    long Id,
    string Status,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt,
    ApplicantBrief Applicant,
    IncomingAnnouncementBrief Announcement);