using static ApiHelpers;
using System.Security.Claims;

public static class UserEndpoints
{
    public static void MapUserEndpoints(this WebApplication app)
    {
        app.MapGet("/me", GetMe)
            .RequireAuthorization()
            .WithTags("Users")
            .WithSummary("Получение своего профиля")
            .WithDescription("Возвращает данные текущего пользователя.");

        app.MapPatch("/me", UpdateMe)
            .RequireAuthorization()
            .WithTags("Users")
            .WithSummary("Изменение данных профиля")
            .WithDescription("Изменяет email и страну текущего пользователя (пароль изменяется отдельно).");

        app.MapPatch("/me/password", ChangePassword)
            .RequireAuthorization()
            .WithTags("Users")
            .WithSummary("Изменение пароля пользователя")
            .WithDescription("Проверяет текущий пароль и сохраняет новый.");

        app.MapGet("/users/{id:long}", GetPublicProfile)
            .WithTags("Users")
            .WithSummary("Получение публичного профиля")
            .WithDescription("Возвращает никнейм, возраст, страну и активное объявление пользователя.");
    }

    private static async Task<IResult> GetMe(
        ClaimsPrincipal principal,
        UserService service,
        CancellationToken ct)
    {
        if (CurrentUserId(principal) is not long userId) return Unauthorized();

        var result = await service.GetMeAsync(userId, ct);
        return Results.Ok(result);
    }

    private static async Task<IResult> UpdateMe(
        PatchMeRequest request,
        ClaimsPrincipal principal,
        UserService service,
        CancellationToken ct)
    {
        if (CurrentUserId(principal) is not long userId) return Unauthorized();

        await service.UpdateMeAsync(userId, request, ct);
        return Results.NoContent();
    }

    private static async Task<IResult> ChangePassword(
        ChangePasswordRequest request,
        ClaimsPrincipal principal,
        UserService service,
        CancellationToken ct)
    {
        if (CurrentUserId(principal) is not long userId) return Unauthorized();

        await service.ChangePasswordAsync(userId, request, ct);
        return Results.NoContent();
    }

    private static async Task<IResult> GetPublicProfile(
        long id,
        UserService service,
        CancellationToken ct)
    {
        var result = await service.GetPublicProfileAsync(id, ct);
        return Results.Ok(result);
    }
}

public record PatchMeRequest(string? Email, long? CountryId);

public record ChangePasswordRequest(string? CurrentPassword, string? NewPassword);

public record MeResponse(
    long Id,
    string Nickname,
    string Email,
    DateOnly BirthDate,
    DateTimeOffset CreatedAt,
    CountryDto Country);

public record ActiveAnnouncementBrief(
    long Id,
    string Title,
    string Game,
    string GameMode,
    string Status);

public record PublicProfileResponse(
    long Id,
    string Nickname,
    int Age,
    DateTimeOffset CreatedAt,
    CountryDto Country,
    ActiveAnnouncementBrief? ActiveAnnouncement);