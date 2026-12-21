using UARMS.Domain.Academic;
using UARMS.Contracts;
using UARMS.Server.Academics;
using Xunit;

namespace UARMS.Tests;

public class FinalGradePolicyTests
{
    [Theory]
    [InlineData("82","61",82,GradeAttemptKind.FirstRound,"مجتاز")]
    [InlineData("42","75",75,GradeAttemptKind.SecondRound,"مجتاز")]
    [InlineData("50","50",50,GradeAttemptKind.FirstRound,"مجتاز")]
    [InlineData(null,"49",49,GradeAttemptKind.SecondRound,"غير مجتاز")]
    [InlineData("0",null,0,GradeAttemptKind.FirstRound,"غير مجتاز")]
    [InlineData("٤٨","٥٠",50,GradeAttemptKind.SecondRound,"مجتاز")]
    [InlineData("101","60",60,GradeAttemptKind.SecondRound,"مجتاز")]
    public void HigherValidFinalWins(string? first,string? second,int expected,GradeAttemptKind attempt,string status)
    {
        var result=FinalGradePolicy.Resolve(first,second);
        Assert.Equal((decimal)expected,result.Grade);
        Assert.Equal(attempt,result.SelectedAttempt);Assert.Equal(status,result.Status);
    }

    [Fact]
    public void MissingAndInvalidValuesAreNotZero()
    {
        Assert.Null(FinalGradePolicy.Resolve(null,"—").Grade);
        Assert.Equal("درجة غير متاحة",FinalGradePolicy.Resolve(null,"—").Status);
        var invalid=FinalGradePolicy.Resolve("غائب","101");
        Assert.Null(invalid.Grade);Assert.Equal("تحتاج مراجعة",invalid.Status);Assert.NotNull(invalid.Note);
        Assert.Equal(49.75m,FinalGradePolicy.Resolve("٤٩٫٧٥",null).Grade);
    }
    [Fact]
    public void DecisionAndEffortCannotOverrideRoundFinals()
    {
        AnnualGradeRow[] source=[
            new(4,"رياضيات","3","الدور الأول",7,"100","100","45"),
            new(4,"رياضيات","3","الدور الثاني",8,null,null,"48"),
            new(4,"رياضيات","3","القرار",9,null,null,"99"),
            new(7,null,"2","الدور الأول",7,null,null,"75"),
            new(10,"مادة","2","الدور الأول",7,"30","40",null)];
        var results=AnnualCourseEvaluation.Evaluate(source);
        Assert.Equal(48m,results[0].AdoptedGrade);Assert.Equal("الدور الثاني",results[0].AdoptedRound);
        Assert.Equal("غير مجتاز",results[0].Status);
        Assert.Equal("تحتاج مراجعة",results[1].Status);
        Assert.Null(results[2].AdoptedGrade);
    }
}
