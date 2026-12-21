using UARMS.Domain.Academic;
using UARMS.ExcelEngine;
using Xunit;

namespace UARMS.Tests;

public class AnnualRegisterLabelsTests
{
    [Theory]
    [InlineData("د1", GradeAttemptKind.FirstRound)]
    [InlineData("د ١", GradeAttemptKind.FirstRound)]
    [InlineData("الدور الأول", GradeAttemptKind.FirstRound)]
    [InlineData("د2", GradeAttemptKind.SecondRound)]
    [InlineData("د۲", GradeAttemptKind.SecondRound)]
    [InlineData("ق", GradeAttemptKind.Decision)]
    [InlineData("قرار", GradeAttemptKind.Decision)]
    public void MatchesAttemptLabels(string text, GradeAttemptKind expected) =>
        Assert.Equal<GradeAttemptKind?>(expected, AnnualRegisterLabels.Attempt(text));

    [Theory]
    [InlineData("السعي السنوي", GradeField.AnnualEffort)]
    [InlineData("الامتحان النهائي", GradeField.FinalExam)]
    [InlineData("الدرجة النهائية", GradeField.FinalGrade)]
    public void MatchesGradeFields(string text, GradeField expected) =>
        Assert.Equal<GradeField?>(expected, AnnualRegisterLabels.Field(text));

    [Fact]
    public void UnknownLabelsAreNotGuessed()
    {
        Assert.Null(AnnualRegisterLabels.Attempt("رأس الجدول"));
        Assert.Null(AnnualRegisterLabels.Field("النتيجة"));
    }

    [Fact]
    public void ZeroAndMissingAreDifferent()
    {
        var grades = new AttemptGrades(GradeAttemptKind.FirstRound, null, 0m, null);
        Assert.Null(grades.AnnualEffort);
        Assert.Equal<decimal?>(0m, grades.FinalExam);
        Assert.Null(grades.FinalGrade);
    }
}
