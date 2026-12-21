namespace UARMS.Contracts;

public sealed record BranchSummary(Guid Id, string Name, int Departments, int Students);
public sealed record DepartmentSummary(Guid Id, Guid BranchId, string Name, int Students);
public sealed record StudentSummary(Guid Id, string FullName, string? StudentCode);
public sealed record AcademicDashboard(int BranchCount, int DepartmentCount, int StudentCount, IReadOnlyList<BranchSummary> Branches);
public sealed record CreateBranchRequest(string Name);
public sealed record CreateDepartmentRequest(string Name);
public sealed record AssignBranchRequest(Guid BranchId);
public sealed record RosterRow(string Sheet, int Row, string FullName, string? StudentCode, string Status, string AnnualStatus = "", bool SaveAnnual = false, Guid? MatchedStudentId = null);
public sealed record RosterGradeGroup(int StartColumn,string? CourseName,string? Credits,bool HasUnlabelledData);
public sealed record RosterTableSummary(string Id,string Sheet,string Kind,int HeaderRow,int RepeatedHeaders,int ScannedRows,
    string? Department,string? AcademicYear,string? Stage,string? StudyType,string? Cohort,int CandidateCount,int EmptyBlocks,
    int InvalidNames,int MissingAttempts,bool Eligible,string Status,IReadOnlyList<RosterGradeGroup> GradeGroups,IReadOnlyList<string> Warnings)
{
    public string DisplayLabel => $"{Sheet} — {CandidateCount} طالب";
    public int NamedCourses => GradeGroups.Count(x=>x.CourseName is not null);
    public int UnnamedGroups => GradeGroups.Count(x=>x.CourseName is null);
    public string WarningsText => string.Join(Environment.NewLine,Warnings);
}
public sealed record RosterPreview(string FileName, string BranchName, string DepartmentName,
    string Token, int Total, int Ready, int NeedsReview, bool PreviouslyImported, IReadOnlyList<RosterRow> Rows,
    IReadOnlyList<RosterTableSummary> Tables, string? SelectedTableId, string? BlockedReason, bool CanImport, int AnnualReady = 0)
{
    public IReadOnlyList<RosterTableSummary> SelectableTables => Tables.Where(t=>t.Eligible).ToArray();
    public bool RequiresTableChoice => SelectableTables.Count>1;
    public bool HasSelectedTable => SelectedTableId is not null;
    public RosterTableSummary? SelectedTable => Tables.FirstOrDefault(t=>t.Id==SelectedTableId);
}
public sealed record RosterImportResult(int Imported, int Skipped, int AnnualSaved = 0);

public sealed record StudentSearchRow(Guid Id,string FullName,string? StudentCode,string BranchName,string DepartmentName,int AnnualRecordCount);
public sealed record StudentSearchResult(IReadOnlyList<StudentSearchRow> Students,bool Truncated);
public sealed record AnnualGradeRow(int StartColumn,string? CourseName,string? Credits,string Attempt,int? SourceRow,
    string? AnnualEffort,string? FinalExam,string? FinalGrade)
{
    public string CourseLabel => CourseName ?? $"مجموعة غير مسماة (عمود {StartColumn})";
    public string AttemptLabel => SourceRow is null ? $"{Attempt} — غير موجود" : Attempt;
}
public sealed record AnnualCourseResult(int StartColumn,string? CourseName,string? Credits,string? FirstFinal,string? SecondFinal,
    decimal? AdoptedGrade,string? AdoptedRound,string Status,string? Note)
{
    public string CourseLabel=>CourseName??$"مجموعة غير مسماة (عمود {StartColumn})";
}
public sealed record StudentAnnualRecord(Guid Id,string? AcademicYear,string? Stage,string? StudyType,string? Cohort,
    string SourceFile,string Sheet,int StudentRow,bool IncompleteAttempts,IReadOnlyList<AnnualGradeRow> Grades,IReadOnlyList<AnnualCourseResult>? CourseResults=null)
{
    public string DisplayLabel => $"{AcademicYear ?? "السنة غير مذكورة"} | {Stage ?? "المرحلة غير مذكورة"} | {StudyType ?? "الدراسة غير مذكورة"}";
}
public sealed record StudentAnnualDetail(StudentSearchRow Student,IReadOnlyList<StudentAnnualRecord> Records);
