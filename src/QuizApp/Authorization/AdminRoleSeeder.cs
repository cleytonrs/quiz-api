using Microsoft.AspNetCore.Identity;

using QuizApp.Models;

namespace QuizApp.Authorization;

/// <summary>
/// Makes sure the Admin role exists and that the user whose e-mail is configured in
/// <c>Admin:Email</c> (environment variable <c>Admin__Email</c>) belongs to it.
/// The e-mail is never stored in source control.
/// </summary>
public static class AdminRoleSeeder
{
    public static async Task SeedAsync(IServiceProvider services, string? adminEmail)
    {
        RoleManager<IdentityRole> roleManager = services.GetRequiredService<RoleManager<IdentityRole>>();

        if (!await roleManager.RoleExistsAsync(AppRoles.Admin))
        {
            await roleManager.CreateAsync(new IdentityRole(AppRoles.Admin));
        }

        if (string.IsNullOrWhiteSpace(adminEmail))
        {
            return;
        }

        UserManager<ApplicationUser> userManager = services.GetRequiredService<UserManager<ApplicationUser>>();
        ApplicationUser? user = await userManager.FindByEmailAsync(adminEmail);

        if (user is not null && !await userManager.IsInRoleAsync(user, AppRoles.Admin))
        {
            await userManager.AddToRoleAsync(user, AppRoles.Admin);
        }
    }
}
