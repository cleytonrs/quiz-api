using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Text;
using Microsoft.AspNetCore.Identity;
using Microsoft.IdentityModel.Tokens;
using QuizApp.Authorization;
using QuizApp.DTOs;
using QuizApp.Exceptions;
using QuizApp.Models;

namespace QuizApp.Services;

public class AuthService : IAuthService
{
    /// <summary>Same message for "e-mail already registered" and other identity failures,
    /// so the register endpoint does not confirm which e-mails have an account.</summary>
    public const string RegistrationFailedDetail =
        "Unable to register with these details. If you already have an account, sign in instead.";

    public const string LockedOutMessage =
        "Too many failed sign-in attempts. Please try again in a few minutes.";

    private readonly UserManager<ApplicationUser> _userManager;
    private readonly IConfiguration _configuration;

    public AuthService(UserManager<ApplicationUser> userManager, IConfiguration configuration)
    {
        _userManager = userManager;
        _configuration = configuration;
    }

    public async Task<AuthResultDto> RegisterAsync(RegisterRequest request)
    {
        var existingUser = await _userManager.FindByEmailAsync(request.Email);
        if (existingUser != null)
        {
            throw new Exceptions.ValidationException("Registration failed", new[] { RegistrationFailedDetail });
        }

        var user = new ApplicationUser
        {
            UserName = request.Email,
            Email = request.Email,
            CreatedAt = DateTime.UtcNow
        };

        var result = await _userManager.CreateAsync(user, request.Password);
        if (!result.Succeeded)
        {
            // Duplicate e-mail/user name errors would reveal that an account exists
            var errors = result.Errors
                .Select(e => e.Code is "DuplicateEmail" or "DuplicateUserName" ? RegistrationFailedDetail : e.Description)
                .Distinct()
                .ToArray();
            throw new Exceptions.ValidationException("Registration failed", errors);
        }

        await EnsureAdminRoleAsync(user);
        var token = await GenerateJwtTokenAsync(user);

        return new AuthResultDto
        {
            Token = token,
            Email = user.Email!
        };
    }

    public async Task<AuthResultDto> LoginAsync(LoginRequest request)
    {
        var user = await _userManager.FindByEmailAsync(request.Email);
        if (user == null)
        {
            throw new UnauthorizedException("Invalid email or password");
        }

        // Lockout (configured in Program.cs) protects against password guessing
        if (await _userManager.IsLockedOutAsync(user))
        {
            throw new AppException(LockedOutMessage, StatusCodes.Status429TooManyRequests);
        }

        var isPasswordValid = await _userManager.CheckPasswordAsync(user, request.Password);
        if (!isPasswordValid)
        {
            await _userManager.AccessFailedAsync(user);
            throw new UnauthorizedException("Invalid email or password");
        }

        await _userManager.ResetAccessFailedCountAsync(user);
        await EnsureAdminRoleAsync(user);
        var token = await GenerateJwtTokenAsync(user);

        return new AuthResultDto
        {
            Token = token,
            Email = user.Email!
        };
    }

    /// <summary>
    /// Grants the Admin role to the user whose e-mail matches <c>Admin:Email</c>
    /// (provided through configuration / secrets, never stored in source control).
    /// </summary>
    private async Task EnsureAdminRoleAsync(ApplicationUser user)
    {
        string? adminEmail = _configuration["Admin:Email"];
        if (string.IsNullOrWhiteSpace(adminEmail)
            || !string.Equals(user.Email, adminEmail, StringComparison.OrdinalIgnoreCase))
        {
            return;
        }

        if (!await _userManager.IsInRoleAsync(user, AppRoles.Admin))
        {
            await _userManager.AddToRoleAsync(user, AppRoles.Admin);
        }
    }

    private async Task<string> GenerateJwtTokenAsync(ApplicationUser user)
    {
        var jwtSettings = _configuration.GetSection("Jwt");
        var key = Encoding.UTF8.GetBytes(jwtSettings["Key"] ?? "DefaultDevKeyThatShouldBeChangedInProduction123!");
        var issuer = jwtSettings["Issuer"] ?? "QuizApp";
        var audience = jwtSettings["Audience"] ?? "QuizApp";
        var expirationMinutes = int.Parse(jwtSettings["ExpirationInMinutes"] ?? "60");

        var claims = new List<Claim>
        {
            new(JwtRegisteredClaimNames.Sub, user.Id),
            new(JwtRegisteredClaimNames.Email, user.Email!),
            new(JwtRegisteredClaimNames.Jti, Guid.NewGuid().ToString())
        };

        // Roles go in the short "role" claim (validated with RoleClaimType = "role" in Program.cs)
        IList<string> roles = await _userManager.GetRolesAsync(user) ?? new List<string>();
        claims.AddRange(roles.Select(role => new Claim("role", role)));

        var signingKey = new SymmetricSecurityKey(key);
        var credentials = new SigningCredentials(signingKey, SecurityAlgorithms.HmacSha256);

        var token = new JwtSecurityToken(
            issuer: issuer,
            audience: audience,
            claims: claims,
            expires: DateTime.UtcNow.AddMinutes(expirationMinutes),
            signingCredentials: credentials
        );

        return new JwtSecurityTokenHandler().WriteToken(token);
    }
}
