using UARMS.Contracts;
using UARMS.Domain.Academic;

namespace UARMS.Server.Academics;

public static class AnnualCourseEvaluation
{
    public static IReadOnlyList<AnnualCourseResult> Evaluate(IReadOnlyList<AnnualGradeRow> rows)
    {
        return rows.GroupBy(r=>r.StartColumn).OrderBy(g=>g.Key).Select(group=>
        {
            var header=group.First();
            var first=group.SingleOrDefault(r=>r.Attempt=="الدور الأول");
            var second=group.SingleOrDefault(r=>r.Attempt=="الدور الثاني");
            string? a=first?.SourceRow is not null?first.FinalGrade:null;
            string? b=second?.SourceRow is not null?second.FinalGrade:null;
            var result=FinalGradePolicy.Resolve(a,b);
            string? round=result.SelectedAttempt switch
            {
                GradeAttemptKind.FirstRound=>"الدور الأول",GradeAttemptKind.SecondRound=>"الدور الثاني",_=>null
            };
            bool unnamed=string.IsNullOrWhiteSpace(header.CourseName);
            return new AnnualCourseResult(group.Key,header.CourseName,header.Credits,a,b,result.Grade,round,
                unnamed?"تحتاج مراجعة":result.Status,
                unnamed?string.Join(" ",new[]{"اسم المادة غير محدد.",result.Note}.Where(t=>!string.IsNullOrWhiteSpace(t))):result.Note);
        }).ToArray();
    }
}
