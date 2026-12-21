namespace UARMS.Infrastructure.Persistence;

public sealed class UniversityBranch
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string Name { get; set; } = "";
    public string NormalizedName { get; set; } = "";
}
public sealed class AcademicDepartment
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid BranchId { get; set; }
    public string Name { get; set; } = "";
    public string NormalizedName { get; set; } = "";
}
public sealed class BranchAssignment
{
    public string UserId { get; set; } = "";
    public Guid BranchId { get; set; }
}
public sealed class AcademicStudent
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid BranchId { get; set; }
    public Guid DepartmentId { get; set; }
    public string FullName { get; set; } = "";
    public string NormalizedName { get; set; } = "";
    public string? StudentCode { get; set; }
    public string IdentityKey { get; set; } = "";
}
public sealed class RosterImport
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid BranchId { get; set; }
    public Guid DepartmentId { get; set; }
    public string FileHash { get; set; } = "";
    public string ActorId { get; set; } = "";
    public int Count { get; set; }
    public DateTimeOffset OccurredUtc { get; set; }
}
