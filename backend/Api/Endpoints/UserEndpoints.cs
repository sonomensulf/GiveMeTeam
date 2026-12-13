using static ApiHelpers;
using System.Security.Claims;

public static class UserEndpoints
{
    public static void MapUserEndpoints(this WebApplication app)
    {
        app.MapGet("/me", GetMe).RequireAuthorization();
        app.MapPatch("/me", UpdateMe).RequireAuthorization();
        app.MapPatch("/me/password", ChangePassword).RequireAuthorization();
        app.MapGet("/users/{id:long}", GetPublicProfile);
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