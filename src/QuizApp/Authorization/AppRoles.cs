namespace QuizApp.Authorization;

/// <summary>Application role names stored in ASP.NET Core Identity.</summary>
public static class AppRoles
{
    public const string Admin = "Admin";
}

/// <summary>Authorization policy names.</summary>
public static class AppPolicies
{
    /// <summary>Only users in the <see cref="AppRoles.Admin"/> role can manage quizzes.</summary>
    public const string AdminOnly = "AdminOnly";

    /// <summary>Rate limiting policy applied to the authentication endpoints.</summary>
    public const string AuthRateLimit = "auth";
}
