namespace UARMS.Domain.Academic;

// Unknown metadata remains null. Never infer a cohort from the file name alone.
public sealed record AcademicMetadata(
    string? DepartmentName,
    string? AcademicYear,
    string? Stage,
    string? Cohort,
    string? StudyType);
