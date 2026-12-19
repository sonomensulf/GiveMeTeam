using static ApiHelpers;
using System.Security.Claims;
using Microsoft.AspNetCore.Mvc;

public static class AnnouncementEndpoints
{
    public static void MapAnnouncementEndpoints(this WebApplication app)
    {
        app.MapGet("/announcements", ListAnnouncements)
        .WithTags("Announcements")
        .WithSummary("Список активных объявлений")
        .WithDescription("Возвращает объявления со статусом open и full с фильтрацией и пагинацией. Новые первыми.");

        app.MapPost("/announcements", CreateAnnouncement).RequireAuthorization()
            .WithTags("Announcements")
            .WithSummary("Создание объявления")
            .WithDescription("Создаёт объявление с заданными условиями набора.");

        app.MapGet("/announcements/{id:long}", GetAnnouncement)
            .WithTags("Announcements")
            .WithSummary("Просмотр объявления и состава игровой группы")
            .WithDescription("Возвращает подробности объявления, автора и участников.");

        app.MapGet("/me/announcements", ListMyAnnouncements).RequireAuthorization()
            .WithTags("Announcements")
            .WithSummary("Просмотр собственных объявлений")
            .WithDescription("Возвращает объявления пользователя во всех статусах.");

        app.MapPatch("/announcements/{id:long}", UpdateAnnouncement).RequireAuthorization()
            .WithTags("Announcements")
            .WithSummary("Редактирование собственного объявления")
            .WithDescription("Изменяет поля объявления с учётом бизнес-ограничений.");

        app.MapPost("/announcements/{id:long}/activate", ActivateAnnouncement).RequireAuthorization()
            .WithTags("Announcements")
            .WithSummary("Активация закрытого объявления")
            .WithDescription("Возобновляет набор игроков по закрытому объявлению.");

        app.MapPost("/announcements/{id:long}/close", CloseAnnouncement).RequireAuthorization()
            .WithTags("Announcements")
            .WithSummary("Закрытие собственного объявления")
            .WithDescription("Закрывает набор, отзывает заявки и очищает чат.");

        app.MapDelete("/announcements/{id:long}", DeleteAnnouncement).RequireAuthorization()
            .WithTags("Announcements")
            .WithSummary("Удаление закрытого объявления")
            .WithDescription("Удаляет объявление вместе с заявками и сообщениями.");
    }

    private static async Task<IResult> ListAnnouncements(
        AnnouncementService service,
        CancellationToken ct,
        [FromQuery(Name = "game_id")] long? gameId = null,
        [FromQuery(Name = "game_mode_id")] long? gameModeId = null,
        [FromQuery(Name = "experience_level_id")] long? experienceLevelId = null,
        [FromQuery(Name = "language_id")] long? languageId = null,
        [FromQuery(Name = "age_category_id")] long? ageCategoryId = null,
        [FromQuery(Name = "page")] int? page = null,
        [FromQuery(Name = "page_size")] int? pageSize = null)
    {
        var filter = new AnnouncementListFilter(
            gameId, gameModeId, experienceLevelId, languageId, ageCategoryId, page, pageSize);

        var result = await service.ListAsync(filter, ct);
        return Results.Ok(result);
}

    private static async Task<IResult> CreateAnnouncement(
        CreateAnnouncementRequest request,
        ClaimsPrincipal principal,
        AnnouncementService service,
        CancellationToken ct)
    {
        // id автора берём из cookie-сессии, а не из тела запроса
        if (CurrentUserId(principal) is not long authorId) return Unauthorized();

        var result = await service.CreateAsync(authorId, request, ct);
        return Results.Created($"/announcements/{result.Id}", result);
    }

    private static async Task<IResult> GetAnnouncement(
        long id,
        ClaimsPrincipal principal,
        AnnouncementService service,
        CancellationToken ct)
    {
        // для гостя вернётся null
        var currentUserId = CurrentUserId(principal);

        var result = await service.GetAsync(id, currentUserId, ct);
        return Results.Ok(result);
    }

    private static async Task<IResult> ListMyAnnouncements(
        ClaimsPrincipal principal,
        AnnouncementService service,
        CancellationToken ct)
    {
        if (CurrentUserId(principal) is not long userId) return Unauthorized();

        var result = await service.ListMineAsync(userId, ct);
        return Results.Ok(result);
    }

    private static async Task<IResult> UpdateAnnouncement(
        long id,
        UpdateAnnouncementRequest request,
        ClaimsPrincipal principal,
        AnnouncementService service,
        CancellationToken ct)
    {
        if (CurrentUserId(principal) is not long userId) return Unauthorized();

        var result = await service.UpdateAsync(id, userId, request, ct);
        return Results.Ok(result);
    }

    private static async Task<IResult> ActivateAnnouncement(
        long id,
        ClaimsPrincipal principal,
        AnnouncementService service,
        CancellationToken ct)
    {
        if (CurrentUserId(principal) is not long userId) return Unauthorized();

        var result = await service.ActivateAsync(id, userId, ct);
        return Results.Ok(result);
    }

    private static async Task<IResult> CloseAnnouncement(
        long id,
        ClaimsPrincipal principal,
        AnnouncementService service,
        CancellationToken ct)
    {
        if (CurrentUserId(principal) is not long userId) return Unauthorized();

        var result = await service.CloseAsync(id, userId, ct);
        return Results.Ok(result);
    }

    private static async Task<IResult> DeleteAnnouncement(
        long id,
        ClaimsPrincipal principal,
        AnnouncementService service,
        CancellationToken ct)
    {
        if (CurrentUserId(principal) is not long userId) return Unauthorized();

        await service.DeleteAsync(id, userId, ct);
        return Results.NoContent();
    }
}



public record CreateAnnouncementRequest(
    long GameId,
    long GameModeId,
    string? Title,
    string? Description,
    long ExperienceLevelId,
    List<long>? LanguageIds,
    long AgeCategoryId,
    int MaxParticipants,
    string? Status);

public record AnnouncementResponse(
    long Id,
    long AuthorId,
    long GameId,
    long GameModeId,
    string Title,
    string Description,
    long ExperienceLevelId,
    long AgeCategoryId,
    IReadOnlyList<long> LanguageIds,
    short MaxParticipants,
    string Status,
    DateTimeOffset CreatedAt);

public record AnnouncementListFilter(
    long? GameId,
    long? GameModeId,
    long? ExperienceLevelId,
    long? LanguageId,
    long? AgeCategoryId,
    int? Page,
    int? PageSize);

public record PagedResponse<T>(
    IReadOnlyList<T> Items,
    int Page,
    int PageSize,
    int Total);

public record AuthorBrief(long Id, string Nickname, int Age);
public record NamedRef(long Id, string Name);
public record LanguageBrief(long Id, string Code, string Name);

public record AnnouncementListItem(
    long Id,
    string Title,
    string DescriptionPreview,
    AuthorBrief Author,
    NamedRef Game,
    NamedRef GameMode,
    NamedRef ExperienceLevel,
    NamedRef AgeCategory,
    IReadOnlyList<LanguageBrief> Languages,
    int ParticipantsCount,
    short MaxParticipants,
    bool IsFull,
    string Status,
    DateTimeOffset CreatedAt);

public record GroupMember(long Id, string Nickname, int Age, bool IsAuthor);

public record AnnouncementDetails(
    long Id,
    string Title,
    string Description,
    AuthorBrief Author,
    NamedRef Game,
    NamedRef GameMode,
    NamedRef ExperienceLevel,
    NamedRef AgeCategory,
    IReadOnlyList<LanguageBrief> Languages,
    short MaxParticipants,
    int ParticipantsCount,
    int FreeSlots,
    IReadOnlyList<GroupMember> Members,
    string Status,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt);

public record UpdateAnnouncementRequest(
    long? GameId,
    long? GameModeId,
    string? Title,
    string? Description,
    long? ExperienceLevelId,
    List<long>? LanguageIds,
    long? AgeCategoryId,
    int? MaxParticipants);