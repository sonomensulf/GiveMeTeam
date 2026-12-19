
using GiveMeTeam.Data;
using GiveMeTeam.Data.Entities;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using Xunit;

namespace Tests;

public class AuthTests
{
    private readonly AppDbContext _db;
    private readonly AuthService _service;
    private readonly IPasswordHasher<User> _hasher;
    private readonly TimeProvider _time;

    private const long CountryId = 1;

    public AuthTests()
    {
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options;

        _db = new AppDbContext(options);

        _hasher = new PasswordHasher<User>();

        _time = new TestTimeProvider(
            new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero));

        _service = new AuthService(_db, _hasher, _time);

        _db.Countries.Add(new Country
        {
            Id = CountryId,
            Code = "RU",
            Name = "Russia"
        });

        _db.SaveChanges();
    }

    private RegisterRequest ValidRegisterRequest(
        string nickname = "TestPlayer",
        string email = "test@example.com",
        string password = "Password1!",
        DateOnly? birthDate = null,
        long? countryId = CountryId)
    {
        return new RegisterRequest(
            nickname,
            email,
            birthDate ?? new DateOnly(2000, 1, 1),
            password,
            countryId);
    }

    private async Task<User> CreateUserAsync(
        string nickname = "TestPlayer",
        string email = "test@example.com",
        string password = "Password1!")
    {
        var request = ValidRegisterRequest(
            nickname,
            email,
            password);

        await _service.RegisterAsync(request, CancellationToken.None);

        return await _db.Users.SingleAsync();
    }

    // ---------------- REGISTRATION ----------------

    [Fact]
    public async Task Register_Succeeds_WhenDataIsValid()
    {
        var request = ValidRegisterRequest();

        var result = await _service.RegisterAsync(
            request, CancellationToken.None);

        Assert.True(result.Id > 0);
        Assert.Single(_db.Users);
    }

    [Fact]
    public async Task Register_ThrowsValidationException_WhenPasswordIsTooShort()
    {
        var request = ValidRegisterRequest(password: "Ab1!");

        await Assert.ThrowsAsync<ValidationException>(
            () => _service.RegisterAsync(request, CancellationToken.None));
    }

    [Fact]
    public async Task Register_ThrowsValidationException_WhenPasswordHasNoSpecialCharacter()
    {
        var request = ValidRegisterRequest(password: "Password123");

        await Assert.ThrowsAsync<ValidationException>(
            () => _service.RegisterAsync(request, CancellationToken.None));
    }

    [Fact]
    public async Task Register_Succeeds_WhenPasswordHasExactlyEightCharactersAndSpecialCharacter()
    {
        var request = ValidRegisterRequest(password: "Abcdef1!");

        var result = await _service.RegisterAsync(
            request, CancellationToken.None);

        Assert.True(result.Id > 0);
    }

    [Fact]
    public async Task Register_ThrowsValidationException_WhenEmailContainsUppercaseLetters()
    {
        var request = ValidRegisterRequest(email: "Test@Example.com");

        await Assert.ThrowsAsync<ValidationException>(
            () => _service.RegisterAsync(request, CancellationToken.None));
    }

    [Theory]
    [InlineData("invalid-email")]
    [InlineData("test@")]
    [InlineData("@example.com")]
    [InlineData("test.example.com")]
    public async Task Register_ThrowsValidationException_WhenEmailIsInvalid(
        string email)
    {
        var request = ValidRegisterRequest(email: email);

        await Assert.ThrowsAsync<ValidationException>(
            () => _service.RegisterAsync(request, CancellationToken.None));
    }

    [Fact]
    public async Task Register_ThrowsValidationException_WhenNicknameIsWhitespace()
    {
        var request = ValidRegisterRequest(nickname: "   ");

        await Assert.ThrowsAsync<ValidationException>(
            () => _service.RegisterAsync(request, CancellationToken.None));
    }

    [Fact]
    public async Task Register_ThrowsValidationException_WhenNicknameIsLongerThan50Characters()
    {
        var request = ValidRegisterRequest(
            nickname: new string('A', 51));

        await Assert.ThrowsAsync<ValidationException>(
            () => _service.RegisterAsync(request, CancellationToken.None));
    }

    [Fact]
    public async Task Register_Succeeds_WhenNicknameHasExactly50Characters()
    {
        var request = ValidRegisterRequest(
            nickname: new string('A', 50));

        var result = await _service.RegisterAsync(
            request, CancellationToken.None);

        Assert.True(result.Id > 0);
    }

    [Fact]
    public async Task Register_ThrowsValidationException_WhenBirthDateIsInFuture()
    {
        var request = ValidRegisterRequest(
            birthDate: new DateOnly(2027, 1, 1));

        await Assert.ThrowsAsync<ValidationException>(
            () => _service.RegisterAsync(request, CancellationToken.None));
    }

    [Fact]
    public async Task Register_ThrowsValidationException_WhenCountryIdIsNull()
    {
        var request = ValidRegisterRequest(countryId: null);

        await Assert.ThrowsAsync<ValidationException>(
            () => _service.RegisterAsync(request, CancellationToken.None));
    }

    [Fact]
    public async Task Register_ThrowsValidationException_WhenCountryDoesNotExist()
    {
        var request = ValidRegisterRequest(countryId: 999);

        await Assert.ThrowsAsync<ValidationException>(
            () => _service.RegisterAsync(request, CancellationToken.None));
    }

    [Fact]
    public async Task Register_Succeeds_WhenCountryExists()
    {
        var request = ValidRegisterRequest(countryId: CountryId);

        var result = await _service.RegisterAsync(
            request, CancellationToken.None);

        Assert.True(result.Id > 0);
    }

    [Fact]
    public async Task Register_ThrowsConflictException_WhenEmailAlreadyExists()
    {
        var exception = await RegisterAndSimulateUniqueViolationAsync(
            ValidRegisterRequest(email: "existing@example.com"),
            "uq_users_email");

        Assert.Equal("conflict", exception.Code);
        Assert.Equal(409, exception.StatusCode);
    }

    [Fact]
    public async Task Register_ThrowsConflictException_WhenNicknameAlreadyExists()
    {
        var exception = await RegisterAndSimulateUniqueViolationAsync(
            ValidRegisterRequest(nickname: "ExistingPlayer"),
            "uq_users_nickname");

        Assert.Equal("conflict", exception.Code);
        Assert.Equal(409, exception.StatusCode);
    }

    [Fact]
    public async Task Register_StoresPasswordHash_InsteadOfPlainText()
    {
        const string password = "Password1!";

        await CreateUserAsync(password: password);

        var user = await _db.Users.SingleAsync();

        Assert.NotEqual(password, user.PasswordHash);

        Assert.Equal(
            PasswordVerificationResult.Success,
            _hasher.VerifyHashedPassword(
                user, user.PasswordHash, password));
    }

    // ---------------- LOGIN ----------------

    [Fact]
    public async Task Login_Succeeds_WhenCredentialsAreCorrect()
    {
        await CreateUserAsync();

        var request = new LoginRequest(
            "test@example.com",
            "Password1!");

        var result = await _service.LoginAsync(
            request, CancellationToken.None);

        Assert.Equal("TestPlayer", result.Nickname);
    }

    [Fact]
    public async Task Login_Succeeds_WhenEmailContainsUppercaseLetters()
    {
        await CreateUserAsync();

        var request = new LoginRequest(
            "TEST@EXAMPLE.COM",
            "Password1!");

        var result = await _service.LoginAsync(
            request, CancellationToken.None);

        Assert.Equal("TestPlayer", result.Nickname);
    }

    [Fact]
    public async Task Login_ThrowsUnauthorizedException_WhenEmailIsIncorrect()
    {
        await CreateUserAsync();

        var request = new LoginRequest(
            "wrong@example.com",
            "Password1!");

        var exception = await Assert.ThrowsAsync<UnauthorizedException>(
            () => _service.LoginAsync(request, CancellationToken.None));

        Assert.Equal("invalid_credentials", exception.Code);
        Assert.Equal("Неверная почта или пароль", exception.Message);
    }

    [Fact]
    public async Task Login_ThrowsUnauthorizedException_WhenPasswordIsIncorrect()
    {
        await CreateUserAsync();

        var request = new LoginRequest(
            "test@example.com",
            "WrongPassword1!");

        var exception = await Assert.ThrowsAsync<UnauthorizedException>(
            () => _service.LoginAsync(request, CancellationToken.None));

        Assert.Equal("invalid_credentials", exception.Code);
        Assert.Equal("Неверная почта или пароль", exception.Message);
    }

    [Theory]
    [InlineData("", "Password1!")]
    [InlineData("test@example.com", "")]
    [InlineData("   ", "Password1!")]
    [InlineData(null, "Password1!")]
    [InlineData("test@example.com", null)]
    public async Task Login_ThrowsValidationException_WhenEmailOrPasswordIsEmpty(
        string? email,
        string? password)
    {
        var request = new LoginRequest(email, password);

        await Assert.ThrowsAsync<ValidationException>(
            () => _service.LoginAsync(request, CancellationToken.None));
    }

    private async Task<ConflictException> RegisterAndSimulateUniqueViolationAsync(
        RegisterRequest request,
        string constraintName)
    {
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options;
        var db = new UniqueViolationDbContext(options);

        db.Countries.Add(new Country
        {
            Id = CountryId,
            Code = "RU",
            Name = "Russia"
        });
        await db.SaveChangesAsync();

        var service = new AuthService(db, _hasher, _time);
        var existingRequest = constraintName == "uq_users_email"
            ? ValidRegisterRequest(nickname: "OtherPlayer", email: request.Email!)
            : ValidRegisterRequest(nickname: request.Nickname!, email: "other@example.com");
        await service.RegisterAsync(existingRequest, CancellationToken.None);

        db.UniqueViolation = new PostgresException(
            "duplicate key value violates unique constraint",
            "ERROR",
            "ERROR",
            PostgresErrorCodes.UniqueViolation,
            constraintName: constraintName);

        return await Assert.ThrowsAsync<ConflictException>(
            () => service.RegisterAsync(request, CancellationToken.None));
    }

    private sealed class UniqueViolationDbContext(
        DbContextOptions<AppDbContext> options) : AppDbContext(options)
    {
        public PostgresException? UniqueViolation { get; set; }

        public override Task<int> SaveChangesAsync(
            CancellationToken cancellationToken = default)
        {
            if (UniqueViolation is not null)
            {
                throw new DbUpdateException(
                    "Simulated unique constraint violation",
                    UniqueViolation);
            }

            return base.SaveChangesAsync(cancellationToken);
        }
    }

    // ---------------- TEST TIME PROVIDER ----------------

    private sealed class TestTimeProvider(DateTimeOffset utcNow)
        : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => utcNow;
    }
}
