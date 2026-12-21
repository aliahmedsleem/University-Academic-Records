using System.Text;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using UARMS.Contracts;
using UARMS.Infrastructure.Persistence;

namespace UARMS.Server.Security;

public static class DatabaseSetup
{
    public static async Task InitializeDevelopmentAsync(IServiceProvider services)
    {
        var db = services.GetRequiredService<AppDbContext>();
        // Only for disposable development databases. Never migrate production via EnsureCreated.
        await db.Database.EnsureCreatedAsync();
        await AcademicSchemaUpgrade.ApplyAsync(db);
        var roles = services.GetRequiredService<RoleManager<IdentityRole>>();
        foreach (var name in RoleNames.All)
        {
            if (!await roles.RoleExistsAsync(name))
            {
                var result = await roles.CreateAsync(new IdentityRole(name));
                if (!result.Succeeded)
                    throw new InvalidOperationException($"Could not initialize role {name}.");
            }
        }
    }

    public static async Task CreateFirstAdminAsync(IServiceProvider services)
    {
        var users = services.GetRequiredService<UserManager<AppUser>>();
        if ((await users.GetUsersInRoleAsync(RoleNames.Administrator)).Count != 0)
        {
            Console.WriteLine("An administrator already exists; no account or password was changed.");
            return;
        }

        Console.Write("Admin username [admin]: ");
        var userName = Console.ReadLine()?.Trim();
        if (string.IsNullOrWhiteSpace(userName)) userName = "admin";
        if (userName.Length is < 3 or > 64)
            throw new InvalidOperationException("Username must have 3–64 characters.");
        Console.WriteLine("Use 12+ characters with uppercase, lowercase, digit and symbol.");
        var password = ReadPassword("Admin password: ");
        var confirmation = ReadPassword("Confirm password: ");
        if (password != confirmation || password.Length is < 12 or > 128)
            throw new InvalidOperationException("Passwords did not match or length is invalid.");

        var user = new AppUser { UserName = userName, DisplayName = "مدير النظام", LockoutEnabled = true };
        var db = services.GetRequiredService<AppDbContext>();
        await using var transaction = await db.Database.BeginTransactionAsync();
        var created = await users.CreateAsync(user, password);
        if (!created.Succeeded)
            throw new InvalidOperationException(string.Join("; ", created.Errors.Select(x => x.Description)));
        var assigned = await users.AddToRoleAsync(user, RoleNames.Administrator);
        if (!assigned.Succeeded)
            throw new InvalidOperationException("Could not assign administrator role.");
        db.AuditEvents.Add(new AuditEvent
        {
            ActorId = user.Id, TargetId = user.Id, Action = "BootstrapAdministrator",
            OccurredUtc = DateTimeOffset.UtcNow
        });
        await db.SaveChangesAsync();
        await transaction.CommitAsync();
        Console.WriteLine("Administrator created. Start the server normally to sign in.");
    }

    private static string ReadPassword(string prompt)
    {
        if (Console.IsInputRedirected)
            throw new InvalidOperationException("Administrator setup requires an interactive console.");
        Console.Write(prompt);
        var buffer = new StringBuilder();
        while (true)
        {
            var key = Console.ReadKey(intercept: true);
            if (key.Key == ConsoleKey.Enter) { Console.WriteLine(); return buffer.ToString(); }
            if (key.Key == ConsoleKey.Backspace)
            {
                if (buffer.Length > 0) buffer.Length--;
            }
            else if (!char.IsControl(key.KeyChar) && buffer.Length < 129) buffer.Append(key.KeyChar);
        }
    }
}
