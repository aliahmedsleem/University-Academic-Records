using UARMS.Domain.Academic;

namespace UARMS.Application.Importing;

public sealed record SourceCell(string SheetName, int Row, int Column, string? RawText, string? Formula, string? CachedValue);

public sealed record ParsedGradeCell(decimal? Value, SourceCell Source);

public sealed record ParsedAttempt(
    GradeAttemptKind Kind,
    ParsedGradeCell AnnualEffort,
    ParsedGradeCell FinalExam,
    ParsedGradeCell FinalGrade);

public sealed record PreviewCourse(string? Name, string? Code, decimal? Credits, IReadOnlyList<ParsedAttempt> Attempts);

public sealed record PreviewStudent(string Name, string? StudentCode, string SheetName, int FirstRow, IReadOnlyList<PreviewCourse> Courses);

public sealed record ImportIssue(string Code, string Message, string SheetName, int? Row, int? Column, bool RequiresReview);

public sealed record AnnualRegisterPreview(
    AcademicMetadata Metadata,
    IReadOnlyList<PreviewStudent> Students,
    IReadOnlyList<ImportIssue> Issues);
