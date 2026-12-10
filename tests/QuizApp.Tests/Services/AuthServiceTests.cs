using System.IdentityModel.Tokens.Jwt;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Configuration;
using Moq;
using QuizApp.DTOs;
using QuizApp.Exceptions;
using QuizApp.Models;
using QuizApp.Services;

namespace QuizApp.Tests.Services;

public class AuthServiceTests
{
    private readonly Mock<UserManager<ApplicationUser>> _userManagerMock;
    private readonly IConfiguration _configuration;
    private readonly AuthService _authService;

    public AuthServiceTests()
    {
        var store = new Mock<IUserStore<ApplicationUser>>();
        _userManagerMock = new Mock<UserManager<ApplicationUser>>(
            store.Object, null!, null!, null!, null!, null!, null!, null!, null!);

        var configData = new Dictionary<string, string?>
        {
            { "Jwt:Key", "TestKeyThatIsLongEnoughForHmacSha256Algorithm123!" },
            { "Jwt:Issuer", "TestIssuer" },
            { "Jwt:Audience", "TestAudience" },
            { "Jwt:ExpirationInMinutes", "60" }
        };

        _configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(configData)
            .Build();

        _authService = new AuthService(_userManagerMock.Object, _configuration);
    }

    [Fact]
    public async Task RegisterAsync_Should_Return_Token_And_Email_On_Success()
    {
        var request = new RegisterRequest { Email = "test@example.com", Password = "password123" };

        _userManagerMock.Setup(x => x.FindByEmailAsync(request.Email))
            .ReturnsAsync((ApplicationUser?)null);

        _userManagerMock.Setup(x => x.CreateAsync(It.IsAny<ApplicationUser>(), request.Password))
            .ReturnsAsync(IdentityResult.Success);

        var result = await _authService.RegisterAsync(request);

        Assert.NotNull(result);
        Assert.Equal("test@example.com", result.Email);
        Assert.NotEmpty(result.Token);
    }

    [Fact]
    public async Task RegisterAsync_Should_Not_Reveal_That_Email_Exists()
    {
        var request = new RegisterRequest { Email = "existing@example.com", Password = "password123" };
        var existingUser = new ApplicationUser { Email = "existing@example.com", UserName = "existing@example.com" };

        _userManagerMock.Setup(x => x.FindByEmailAsync(request.Email))
            .ReturnsAsync(existingUser);

        var exception = await Assert.ThrowsAsync<Exceptions.ValidationException>(
            () => _authService.RegisterAsync(request));

        // Generic 400 instead of 409 "Email is already in use" (prevents account enumeration)
        Assert.Equal(400, exception.StatusCode);
        Assert.Equal("Registration failed", exception.Message);
        Assert.Contains(AuthService.RegistrationFailedDetail, exception.Details);
        Assert.DoesNotContain(exception.Details, d => d.Contains("in use", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public async Task RegisterAsync_Should_Mask_Identity_Duplicate_Email_Error()
    {
        var request = new RegisterRequest { Email = "test@example.com", Password = "password123" };

        _userManagerMock.Setup(x => x.FindByEmailAsync(request.Email))
            .ReturnsAsync((ApplicationUser?)null);
        _userManagerMock.Setup(x => x.CreateAsync(It.IsAny<ApplicationUser>(), request.Password))
            .ReturnsAsync(IdentityResult.Failed(new IdentityError
            {
                Code = "DuplicateEmail",
                Description = "Email 'test@example.com' is already taken."
            }));

        var exception = await Assert.ThrowsAsync<Exceptions.ValidationException>(
            () => _authService.RegisterAsync(request));

        Assert.Equal(new[] { AuthService.RegistrationFailedDetail }, exception.Details);
    }

    [Fact]
    public async Task RegisterAsync_Should_Grant_Admin_Role_To_Configured_Admin_Email()
    {
        var config = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                { "Jwt:Key", "TestKeyThatIsLongEnoughForHmacSha256Algorithm123!" },
                { "Admin:Email", "admin@example.com" }
            })
            .Build();
        var service = new AuthService(_userManagerMock.Object, config);
        var request = new RegisterRequest { Email = "Admin@Example.com", Password = "password123" };

        _userManagerMock.Setup(x => x.FindByEmailAsync(request.Email))
            .ReturnsAsync((ApplicationUser?)null);
        _userManagerMock.Setup(x => x.CreateAsync(It.IsAny<ApplicationUser>(), request.Password))
            .ReturnsAsync(IdentityResult.Success);
        _userManagerMock.Setup(x => x.IsInRoleAsync(It.IsAny<ApplicationUser>(), "Admin"))
            .ReturnsAsync(false);
        _userManagerMock.Setup(x => x.AddToRoleAsync(It.IsAny<ApplicationUser>(), "Admin"))
            .ReturnsAsync(IdentityResult.Success);

        await service.RegisterAsync(request);

        _userManagerMock.Verify(x => x.AddToRoleAsync(It.IsAny<ApplicationUser>(), "Admin"), Times.Once);
    }

    [Fact]
    public async Task RegisterAsync_Should_Not_Grant_Admin_Role_To_Other_Users()
    {
        var request = new RegisterRequest { Email = "user@example.com", Password = "password123" };

        _userManagerMock.Setup(x => x.FindByEmailAsync(request.Email))
            .ReturnsAsync((ApplicationUser?)null);
        _userManagerMock.Setup(x => x.CreateAsync(It.IsAny<ApplicationUser>(), request.Password))
            .ReturnsAsync(IdentityResult.Success);

        await _authService.RegisterAsync(request);

        _userManagerMock.Verify(x => x.AddToRoleAsync(It.IsAny<ApplicationUser>(), It.IsAny<string>()), Times.Never);
    }

    [Fact]
    public async Task RegisterAsync_Should_Throw_ValidationException_When_Identity_Fails()
    {
        var request = new RegisterRequest { Email = "test@example.com", Password = "password123" };

        _userManagerMock.Setup(x => x.FindByEmailAsync(request.Email))
            .ReturnsAsync((ApplicationUser?)null);

        _userManagerMock.Setup(x => x.CreateAsync(It.IsAny<ApplicationUser>(), request.Password))
            .ReturnsAsync(IdentityResult.Failed(new IdentityError { Description = "Some error" }));

        var exception = await Assert.ThrowsAsync<Exceptions.ValidationException>(
            () => _authService.RegisterAsync(request));

        Assert.Equal("Registration failed", exception.Message);
        Assert.Contains("Some error", exception.Details);
    }

    [Fact]
    public async Task LoginAsync_Should_Return_Token_And_Email_On_Success()
    {
        var request = new LoginRequest { Email = "test@example.com", Password = "password123" };
        var user = new ApplicationUser { Id = "user-id-1", Email = "test@example.com", UserName = "test@example.com" };

        _userManagerMock.Setup(x => x.FindByEmailAsync(request.Email))
            .ReturnsAsync(user);

        _userManagerMock.Setup(x => x.CheckPasswordAsync(user, request.Password))
            .ReturnsAsync(true);

        var result = await _authService.LoginAsync(request);

        Assert.NotNull(result);
        Assert.Equal("test@example.com", result.Email);
        Assert.NotEmpty(result.Token);
    }

    [Fact]
    public async Task LoginAsync_Should_Throw_UnauthorizedException_When_User_Not_Found()
    {
        var request = new LoginRequest { Email = "nonexistent@example.com", Password = "password123" };

        _userManagerMock.Setup(x => x.FindByEmailAsync(request.Email))
            .ReturnsAsync((ApplicationUser?)null);

        var exception = await Assert.ThrowsAsync<UnauthorizedException>(
            () => _authService.LoginAsync(request));

        Assert.Equal("Invalid email or password", exception.Message);
        Assert.Equal(401, exception.StatusCode);
    }

    [Fact]
    public async Task LoginAsync_Should_Throw_UnauthorizedException_When_Password_Is_Wrong()
    {
        var request = new LoginRequest { Email = "test@example.com", Password = "wrongpassword" };
        var user = new ApplicationUser { Id = "user-id-1", Email = "test@example.com", UserName = "test@example.com" };

        _userManagerMock.Setup(x => x.FindByEmailAsync(request.Email))
            .ReturnsAsync(user);

        _userManagerMock.Setup(x => x.CheckPasswordAsync(user, request.Password))
            .ReturnsAsync(false);

        var exception = await Assert.ThrowsAsync<UnauthorizedException>(
            () => _authService.LoginAsync(request));

        Assert.Equal("Invalid email or password", exception.Message);
        Assert.Equal(401, exception.StatusCode);
    }

    [Fact]
    public async Task LoginAsync_Should_Return_Same_Generic_Error_For_Wrong_Email_And_Wrong_Password()
    {
        // Requirement 7.4: Do not reveal which field is wrong
        var wrongEmailRequest = new LoginRequest { Email = "wrong@example.com", Password = "password123" };
        var wrongPasswordRequest = new LoginRequest { Email = "test@example.com", Password = "wrongpassword" };
        var user = new ApplicationUser { Id = "user-id-1", Email = "test@example.com", UserName = "test@example.com" };

        _userManagerMock.Setup(x => x.FindByEmailAsync("wrong@example.com"))
            .ReturnsAsync((ApplicationUser?)null);
        _userManagerMock.Setup(x => x.FindByEmailAsync("test@example.com"))
            .ReturnsAsync(user);
        _userManagerMock.Setup(x => x.CheckPasswordAsync(user, "wrongpassword"))
            .ReturnsAsync(false);

        var wrongEmailException = await Assert.ThrowsAsync<UnauthorizedException>(
            () => _authService.LoginAsync(wrongEmailRequest));
        var wrongPasswordException = await Assert.ThrowsAsync<UnauthorizedException>(
            () => _authService.LoginAsync(wrongPasswordRequest));

        // Both should return the same generic message
        Assert.Equal(wrongEmailException.Message, wrongPasswordException.Message);
        Assert.Equal("Invalid email or password", wrongEmailException.Message);
    }

    [Fact]
    public async Task LoginAsync_Should_Include_Role_Claims_In_Token()
    {
        var request = new LoginRequest { Email = "admin@example.com", Password = "password123" };
        var user = new ApplicationUser { Id = "admin-id", Email = "admin@example.com", UserName = "admin@example.com" };

        _userManagerMock.Setup(x => x.FindByEmailAsync(request.Email)).ReturnsAsync(user);
        _userManagerMock.Setup(x => x.CheckPasswordAsync(user, request.Password)).ReturnsAsync(true);
        _userManagerMock.Setup(x => x.GetRolesAsync(user)).ReturnsAsync(new List<string> { "Admin" });

        var result = await _authService.LoginAsync(request);

        var token = new JwtSecurityTokenHandler().ReadJwtToken(result.Token);
        Assert.Contains(token.Claims, c => c.Type == "role" && c.Value == "Admin");
        Assert.Contains(token.Claims, c => c.Type == JwtRegisteredClaimNames.Sub && c.Value == "admin-id");
    }

    [Fact]
    public async Task LoginAsync_Should_Not_Include_Role_Claim_For_Regular_User()
    {
        var request = new LoginRequest { Email = "test@example.com", Password = "password123" };
        var user = new ApplicationUser { Id = "user-id-1", Email = "test@example.com", UserName = "test@example.com" };

        _userManagerMock.Setup(x => x.FindByEmailAsync(request.Email)).ReturnsAsync(user);
        _userManagerMock.Setup(x => x.CheckPasswordAsync(user, request.Password)).ReturnsAsync(true);
        _userManagerMock.Setup(x => x.GetRolesAsync(user)).ReturnsAsync(new List<string>());

        var result = await _authService.LoginAsync(request);

        var token = new JwtSecurityTokenHandler().ReadJwtToken(result.Token);
        Assert.DoesNotContain(token.Claims, c => c.Type == "role");
    }

    [Fact]
    public async Task LoginAsync_Should_Record_Failed_Attempt_When_Password_Is_Wrong()
    {
        var request = new LoginRequest { Email = "test@example.com", Password = "wrongpassword" };
        var user = new ApplicationUser { Id = "user-id-1", Email = "test@example.com", UserName = "test@example.com" };

        _userManagerMock.Setup(x => x.FindByEmailAsync(request.Email)).ReturnsAsync(user);
        _userManagerMock.Setup(x => x.CheckPasswordAsync(user, request.Password)).ReturnsAsync(false);

        await Assert.ThrowsAsync<UnauthorizedException>(() => _authService.LoginAsync(request));

        _userManagerMock.Verify(x => x.AccessFailedAsync(user), Times.Once);
        _userManagerMock.Verify(x => x.ResetAccessFailedCountAsync(user), Times.Never);
    }

    [Fact]
    public async Task LoginAsync_Should_Reset_Failed_Attempts_On_Success()
    {
        var request = new LoginRequest { Email = "test@example.com", Password = "password123" };
        var user = new ApplicationUser { Id = "user-id-1", Email = "test@example.com", UserName = "test@example.com" };

        _userManagerMock.Setup(x => x.FindByEmailAsync(request.Email)).ReturnsAsync(user);
        _userManagerMock.Setup(x => x.CheckPasswordAsync(user, request.Password)).ReturnsAsync(true);

        await _authService.LoginAsync(request);

        _userManagerMock.Verify(x => x.ResetAccessFailedCountAsync(user), Times.Once);
    }

    [Fact]
    public async Task LoginAsync_Should_Return_429_When_Account_Is_Locked_Out()
    {
        var request = new LoginRequest { Email = "test@example.com", Password = "password123" };
        var user = new ApplicationUser { Id = "user-id-1", Email = "test@example.com", UserName = "test@example.com" };

        _userManagerMock.Setup(x => x.FindByEmailAsync(request.Email)).ReturnsAsync(user);
        _userManagerMock.Setup(x => x.IsLockedOutAsync(user)).ReturnsAsync(true);

        var exception = await Assert.ThrowsAsync<AppException>(() => _authService.LoginAsync(request));

        Assert.Equal(429, exception.StatusCode);
        Assert.Equal(AuthService.LockedOutMessage, exception.Message);
        // The password is not even checked while the account is locked
        _userManagerMock.Verify(x => x.CheckPasswordAsync(It.IsAny<ApplicationUser>(), It.IsAny<string>()), Times.Never);
    }
}
