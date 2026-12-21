using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using UARMS.Infrastructure.Persistence;
using Xunit;

namespace UARMS.Tests;

public class DevelopmentUpgradeTests
{
    private sealed class LegacyContext(DbContextOptions<LegacyContext> options) : IdentityDbContext<AppUser>(options)
    {
        public DbSet<AuditEvent> AuditEvents => Set<AuditEvent>();
    }

    [Fact]
    public async Task ExistingIdentityDatabaseGetsAcademicTablesWithoutLosingAccount()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        await using (var old = new LegacyContext(new DbContextOptionsBuilder<LegacyContext>().UseSqlite(connection).Options))
        {
            await old.Database.EnsureCreatedAsync();
            old.Users.Add(new AppUser { Id="synthetic-old-admin", UserName="old-admin", DisplayName="Existing account" });
            await old.SaveChangesAsync();
        }
        await using var db = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>().UseSqlite(connection).Options);
        await AcademicSchemaUpgrade.ApplyAsync(db);
        await AcademicSchemaUpgrade.ApplyAsync(db);
        Assert.NotNull(await db.Users.FindAsync("synthetic-old-admin"));
        var branch = new UniversityBranch { Name="فرع", NormalizedName="فرع" };
        db.UniversityBranches.Add(branch);
        await db.SaveChangesAsync();
        Assert.Equal(1,await db.UniversityBranches.CountAsync());
        Assert.Empty(await db.AnnualStudentRecords.ToListAsync());
    }
}
