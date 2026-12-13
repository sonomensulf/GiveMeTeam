using GiveMeTeam.Data;
using GiveMeTeam.Data.Entities;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Npgsql;

public class AuthService(AppDbContext db, IPasswordHasher<User> hasher, TimeProvider time)
{
    public async Task<RegisterResponse> RegisterAsync(RegisterRequest r, CancellationToken ct)
    {
        // ── 1. Проверка данных без обращения к базе ──
        Validate(r);

        // ── 2. Страна существует? ──
        var countryId = r.CountryId!.Value;
        if (!await db.Countries.AnyAsync(c => c.Id == countryId, ct))
            throw new ValidationException("validation_error", "Указана несуществующая страна");

        // ── 3. Создание пользователя (в базе хранится только хеш пароля) ──
        var user = new User
        {
            Nickname = r.Nickname!.Trim(),
            Email = r.Email!,
            BirthDate = r.BirthDate!.Value,
            CountryId = countryId
        };
        user.PasswordHash = hasher.HashPassword(user, r.Password!);

        // ── 4. Сохранение (T1: одна вставка в users, атомарна без явной транзакции) ──
        db.Users.Add(user);
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException ex)
            when (ex.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
        {
            // Уникальные индексы uq_users_email и uq_users_nickname
            throw new ConflictException("conflict", "Почта или никнейм уже заняты");
        }

        return new RegisterResponse(user.Id);
    }

    public async Task<AuthUserResponse> LoginAsync(LoginRequest r, CancellationToken ct)
    {
        // ── 1. Проверка данных без обращения к базе ──
        if (string.IsNullOrWhiteSpace(r.Email) || string.IsNullOrEmpty(r.Password))
            throw new ValidationException("validation_error", "Укажите почту и пароль");

        // ── 2. Ищем пользователя по почте (в базе она в нижнем регистре) ──
        var email = r.Email.Trim().ToLowerInvariant();
        var user = await db.Users
            .AsNoTracking()
            .FirstOrDefaultAsync(u => u.Email == email, ct);

        // ── 3. Общее сообщение, чтобы нельзя было узнать, что именно неверно ──
        if (user is null ||
            hasher.VerifyHashedPassword(user, user.PasswordHash, r.Password)
                == PasswordVerificationResult.Failed)
            throw new UnauthorizedException("invalid_credentials", "Неверная почта или пароль");

        return new AuthUserResponse(user.Id, user.Nickname);
    }

    // Формат полей регистрации
    private void Validate(RegisterRequest r)
    {
        if (string.IsNullOrWhiteSpace(r.Nickname) || r.Nickname.Trim().Length > 50)
            throw new ValidationException("validation_error", "Никнейм обязателен и не длиннее 50 символов");

        var emailError = InputRules.EmailError(r.Email);
        if (emailError is not null)
            throw new ValidationException("validation_error", emailError);

        var today = DateOnly.FromDateTime(time.GetUtcNow().UtcDateTime);
        if (r.BirthDate is null || r.BirthDate > today)
            throw new ValidationException("validation_error", "Укажите корректную дату рождения");

        var passwordError = InputRules.PasswordError(r.Password);
        if (passwordError is not null)
            throw new ValidationException("validation_error", passwordError);

        if (r.CountryId is null)
            throw new ValidationException("validation_error", "Выберите страну");
    }
}