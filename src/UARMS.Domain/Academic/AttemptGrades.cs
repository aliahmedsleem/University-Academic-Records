namespace UARMS.Domain.Academic;

// No calculation or substitution at ingestion: null means missing, zero is a real value.
public sealed record AttemptGrades(
    GradeAttemptKind Kind,
    decimal? AnnualEffort,
    decimal? FinalExam,
    decimal? FinalGrade);
