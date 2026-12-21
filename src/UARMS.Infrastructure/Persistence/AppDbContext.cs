using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;

namespace UARMS.Infrastructure.Persistence;

public sealed class AppUser : IdentityUser
{
    public string DisplayName { get; set; } = string.Empty;
}

public sealed class AuditEvent
{
    public long Id { get; set; }
    public string ActorId { get; set; } = string.Empty;
    public string Action { get; set; } = string.Empty;
    public string TargetId { get; set; } = string.Empty;
    public DateTimeOffset OccurredUtc { get; set; }
}

public sealed class AppDbContext(DbContextOptions<AppDbContext> options)
    : IdentityDbContext<AppUser>(options)
{
    public DbSet<AuditEvent> AuditEvents => Set<AuditEvent>();

    protected override void OnModelCreating(ModelBuilder builder)
    {
        base.OnModelCreating(builder);
        builder.Entity<AppUser>().Property(x => x.DisplayName).IsRequired().HasMaxLength(120);
        builder.Entity<AuditEvent>().Property(x => x.ActorId).IsRequired().HasMaxLength(450);
        builder.Entity<AuditEvent>().Property(x => x.TargetId).IsRequired().HasMaxLength(450);
        builder.Entity<AuditEvent>().Property(x => x.Action).IsRequired().HasMaxLength(100);
        builder.Entity<AuditEvent>().HasIndex(x => x.ActorId);
    }
}
