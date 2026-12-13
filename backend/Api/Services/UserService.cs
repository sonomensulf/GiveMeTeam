using GiveMeTeam.Data;
using GiveMeTeam.Data.Entities;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Npgsql;

public class UserService(AppDbContext db, IPasswordHasher<User> hasher, TimeProvider time)
{
    public async Task<MeResponse> GetMeAsync(long userId, CancellationToken ct)
    {
        var me = await db.Users
            .AsNoTracking()
            .Where(u => u.Id == userId)
            .Select(u => new
            {
                u.Id,
                u.Nickname,
                u.Email,
                u.BirthDate,
                u.CreatedAt,
                CountryId = u.Country.Id,
                CountryCode = u.Country.Code,
                CountryName = u.Country.Name
            })
            .SingleOrDefaultAsync(ct);

        // cookie есть, а пользователя в базе уже нет
        if (me is null)
            throw new UnauthorizedException("unauthorized", "Не авторизован");

        return new MeResponse(
            me.Id,
            me.Nickname,
            me.Email,
            me.BirthDate,
            me.CreatedAt,
            new CountryDto(me.CountryId, me.CountryCode, me.CountryName));
    }

    public async Task UpdateMeAsync(long userId, PatchMeRequest r, CancellationToken ct)
    {
        // ── 1. Проверки, не требующие базы ──
        if (r.Email is null && r.CountryId is null)
            throw new ValidationException("validation_error", "Укажите email или страну");

        if (r.Email is not null)
        {
            var emailError = InputRules.EmailError(r.Email);
            if (emailError is not null)
                throw new ValidationException("validation_error", emailError);
        }

        // ── 2. Страна существует? ──
        if (r.CountryId is long countryId
            && !await db.Countries.AnyAsync(c => c.Id == countryId, ct))
            throw new ValidationException("validation_error", "Указана несуществующая страна");

        // ── 3. Пользователь (с отслеживанием, будем менять) ──
        var user = await db.Users.FirstOrDefaultAsync(u => u.Id == userId, ct);
        if (user is null)
            throw new UnauthorizedException("unauthorized", "Не авторизован");

        // ── 4. Применяем только то, что пришло ──
        if (r.Email is not null)
            user.Email = r.Email;
        if (r.CountryId is not null)
            user.CountryId = r.CountryId.Value;

        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException ex)
            when (ex.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
        {
            // Уникальный индекс uq_users_email
            throw new ConflictException("conflict", "Эта почта уже занята");
        }
    }

    public async Task ChangePasswordAsync(long userId, ChangePasswordRequest r, CancellationToken ct)
    {
        // ── 1. Проверки, не требующие базы ──
        if (string.IsNullOrEmpty(r.CurrentPassword))
            throw new ValidationException("validation_error", "Укажите текущий пароль");

        var passwordError = InputRules.PasswordError(r.NewPassword);
        if (passwordError is not null)
            throw new ValidationException("validation_error", passwordError);

        // ── 2. Пользователь ──
        var user = await db.Users.FirstOrDefaultAsync(u => u.Id == userId, ct);
        if (user is null)
            throw new UnauthorizedException("unauthorized", "Не авторизован");

        // ── 3. Текущий пароль должен совпасть ──
        if (hasher.VerifyHashedPassword(user, user.PasswordHash, r.CurrentPassword)
                == PasswordVerificationResult.Failed)
            throw new ValidationException("validation_error", "Неверный текущий пароль");

        // ── 4. Сохраняем хеш нового пароля ──
        user.PasswordHash = hasher.HashPassword(user, r.NewPassword!);
        await db.SaveChangesAsync(ct);
    }

    public async Task<PublicProfileResponse> GetPublicProfileAsync(long id, CancellationToken ct)
    {
        // ── 1. Один запрос: пользователь + страна + активное объявление ──
        var row = await db.Users
            .AsNoTracking()
            .Where(u => u.Id == id)
            .Select(u => new
            {
                u.Id,
                u.Nickname,
                u.BirthDate,
                u.CreatedAt,
                CountryId = u.Country.Id,
                CountryCode = u.Country.Code,
                CountryName = u.Country.Name,
                Active = u.Announcements
                    .Where(a => a.Status == AnnouncementStatus.Open
                                || a.Status == AnnouncementStatus.Full)
                    .Select(a => new
                    {
                        a.Id,
                        a.Title,
                        GameName = a.Game.Name,
                        ModeName = a.GameMode.Name,
                        a.Status
                    })
                    .FirstOrDefault()
            })
            .SingleOrDefaultAsync(ct);

        if (row is null)
            throw new NotFoundException("not_found", "Пользователь не найден");

        // ── 2. Возраст считаем в C#, email и дата рождения не отдаются ──
        var today = DateOnly.FromDateTime(time.GetUtcNow().UtcDateTime);
        return new PublicProfileResponse(
            row.Id,
            row.Nickname,
            AgeCalculator.FullYears(row.BirthDate, today),
            row.CreatedAt,
            new CountryDto(row.CountryId, row.CountryCode, row.CountryName),
            row.Active is null
                ? null
                : new ActiveAnnouncementBrief(
                    row.Active.Id, row.Active.Title,
                    row.Active.GameName, row.Active.ModeName, row.Active.Status));
    }
}