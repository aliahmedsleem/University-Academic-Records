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
    public DbSet<UniversityBranch> UniversityBranches => Set<UniversityBranch>();
    public DbSet<AcademicDepartment> Departments => Set<AcademicDepartment>();
    public DbSet<BranchAssignment> BranchAssignments => Set<BranchAssignment>();
    public DbSet<AcademicStudent> Students => Set<AcademicStudent>();
    public DbSet<RosterImport> RosterImports => Set<RosterImport>();
    public DbSet<AnnualStudentRecord> AnnualStudentRecords => Set<AnnualStudentRecord>();

    protected override void OnModelCreating(ModelBuilder builder)
    {
        base.OnModelCreating(builder);
        builder.Entity<AppUser>().Property(x => x.DisplayName).IsRequired().HasMaxLength(120);
        builder.Entity<AuditEvent>().Property(x => x.ActorId).IsRequired().HasMaxLength(450);
        builder.Entity<AuditEvent>().Property(x => x.TargetId).IsRequired().HasMaxLength(450);
        builder.Entity<AuditEvent>().Property(x => x.Action).IsRequired().HasMaxLength(100);
        builder.Entity<AuditEvent>().HasIndex(x => x.ActorId);
        builder.Entity<UniversityBranch>(e =>
        {
            e.Property(x => x.Name).HasMaxLength(120);
            e.Property(x => x.NormalizedName).HasMaxLength(160);
            e.HasIndex(x => x.NormalizedName).IsUnique();
        });
        builder.Entity<AcademicDepartment>(e =>
        {
            e.Property(x => x.Name).HasMaxLength(120);
            e.Property(x => x.NormalizedName).HasMaxLength(160);
            e.HasIndex(x => new { x.BranchId, x.NormalizedName }).IsUnique();
            e.HasAlternateKey(x => new { x.BranchId, x.Id });
            e.HasOne<UniversityBranch>().WithMany().HasForeignKey(x => x.BranchId).OnDelete(DeleteBehavior.Restrict);
        });
        builder.Entity<BranchAssignment>(e =>
        {
            e.HasKey(x => x.UserId);
            e.HasOne<AppUser>().WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne<UniversityBranch>().WithMany().HasForeignKey(x => x.BranchId).OnDelete(DeleteBehavior.Restrict);
        });
        builder.Entity<AcademicStudent>(e =>
        {
            e.Property(x => x.FullName).HasMaxLength(160);
            e.Property(x => x.NormalizedName).HasMaxLength(200);
            e.Property(x => x.StudentCode).HasMaxLength(80);
            e.Property(x => x.IdentityKey).HasMaxLength(220);
            e.HasIndex(x => new { x.BranchId, x.IdentityKey }).IsUnique();
            e.HasIndex(x => new { x.BranchId, x.NormalizedName });
            e.HasOne<AcademicDepartment>().WithMany().HasForeignKey(x => new { x.BranchId, x.DepartmentId })
                .HasPrincipalKey(x => new { x.BranchId, x.Id }).OnDelete(DeleteBehavior.Restrict);
        });
        builder.Entity<AnnualStudentRecord>(e =>
        {
            e.Property(x=>x.ContextHash).HasMaxLength(64);
            e.Property(x=>x.SourceHash).HasMaxLength(64);
            e.Property(x=>x.AcademicYear).HasMaxLength(40);
            e.Property(x=>x.Stage).HasMaxLength(40);
            e.Property(x=>x.StudyType).HasMaxLength(40);
            e.Property(x=>x.Cohort).HasMaxLength(40);
            e.Property(x=>x.SourceFile).HasMaxLength(255);
            e.Property(x=>x.Sheet).HasMaxLength(128);
            e.Property(x=>x.ActorId).HasMaxLength(450);
            e.HasIndex(x=>new {x.StudentId,x.ContextHash}).IsUnique();
            e.HasIndex(x=>new {x.StudentId,x.SourceHash}).IsUnique();
            e.HasOne<AcademicStudent>().WithMany().HasForeignKey(x=>x.StudentId).OnDelete(DeleteBehavior.Restrict);
        });
        builder.Entity<RosterImport>(e =>
        {
            e.Property(x => x.FileHash).HasMaxLength(64);
            e.Property(x => x.ActorId).HasMaxLength(450);
            e.HasIndex(x => new { x.BranchId, x.FileHash }).IsUnique();
            e.HasOne<AcademicDepartment>().WithMany().HasForeignKey(x => new { x.BranchId, x.DepartmentId })
                .HasPrincipalKey(x => new { x.BranchId, x.Id }).OnDelete(DeleteBehavior.Restrict);
        });
    }
}
