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

 // A read-only imported source snapshot, not a calculated/official grade result.
 public sealed class AnnualStudentRecord
 {
     public Guid Id { get; set; } = Guid.NewGuid();
     public Guid StudentId { get; set; }
     public string ContextHash { get; set; } = "";
     public string SourceHash { get; set; } = "";
     public string? AcademicYear { get; set; }
     public string? Stage { get; set; }
     public string? StudyType { get; set; }
     public string? Cohort { get; set; }
     public string SourceFile { get; set; } = "";
     public string Sheet { get; set; } = "";
     public int StudentRow { get; set; }
     public bool IncompleteAttempts { get; set; }
     public string GradesJson { get; set; } = "";
     public string ActorId { get; set; } = "";
     public DateTimeOffset OccurredUtc { get; set; }
 }
