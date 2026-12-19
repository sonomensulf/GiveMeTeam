using System.Security.Claims;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;

public static class AuthEndpoints
{
    public static void MapAuthEndpoints(this WebApplication app)
    {
        app.MapPost("/auth/register", Register)
            .WithTags("Authentication")
            .WithSummary("Регистрация нового пользователя")
            .WithDescription("Создаёт аккаунт с никнеймом, почтой, датой рождения и паролем.");

        app.MapPost("/auth/login", Login)
            .WithTags("Authentication")
            .WithSummary("Вход в аккаунт пользователя")
            .WithDescription("Проверяет учётные данные и создаёт cookie-сессию.");

        app.MapPost("/auth/logout", (Delegate)Logout).RequireAuthorization()
            .WithTags("Authentication")
            .WithSummary("Выход из аккаунта пользователя")
            .WithDescription("Завершает текущую авторизованную cookie-сессию.");
    }

    private static async Task<IResult> Register(
        RegisterRequest request,
        AuthService service,
        CancellationToken ct)
    {
        var result = await service.RegisterAsync(request, ct);
        return Results.Created($"/users/{result.Id}", result);
    }

    private static async Task<IResult> Login(
        LoginRequest request,
        HttpContext http,
        AuthService service,
        CancellationToken ct)
    {
        var user = await service.LoginAsync(request, ct);

        // создаём cookie-сессию
        var claims = new List<Claim>
        {
            new(ClaimTypes.NameIdentifier, user.Id.ToString()),
            new(ClaimTypes.Name, user.Nickname)
        };
        var principal = new ClaimsPrincipal(
            new ClaimsIdentity(claims, CookieAuthenticationDefaults.AuthenticationScheme));

        await http.SignInAsync(CookieAuthenticationDefaults.AuthenticationScheme, principal);

        return Results.Ok(user);
    }

    private static async Task<IResult> Logout(HttpContext http)
    {
        await http.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
        return Results.NoContent();
    }
}

public record RegisterRequest(
    string? Nickname,
    string? Email,
    DateOnly? BirthDate,
    string? Password,
    long? CountryId);

public record LoginRequest(string? Email, string? Password);

public record RegisterResponse(long Id);

public record AuthUserResponse(long Id, string Nickname);