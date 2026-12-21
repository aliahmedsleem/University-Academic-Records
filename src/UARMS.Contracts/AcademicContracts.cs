namespace UARMS.Contracts;

public sealed record BranchSummary(Guid Id, string Name, int Departments, int Students);
public sealed record DepartmentSummary(Guid Id, Guid BranchId, string Name, int Students);
public sealed record StudentSummary(Guid Id, string FullName, string? StudentCode);
public sealed record AcademicDashboard(int BranchCount, int DepartmentCount, int StudentCount, IReadOnlyList<BranchSummary> Branches);
public sealed record CreateBranchRequest(string Name);
public sealed record CreateDepartmentRequest(string Name);
public sealed record AssignBranchRequest(Guid BranchId);
public sealed record RosterRow(string Sheet, int Row, string FullName, string? StudentCode, string Status);
public sealed record RosterPreview(string FileName, string BranchName, string DepartmentName,
    string Token, int Total, int Ready, int NeedsReview, bool PreviouslyImported, IReadOnlyList<RosterRow> Rows);
public sealed record RosterImportResult(int Imported, int Skipped);
