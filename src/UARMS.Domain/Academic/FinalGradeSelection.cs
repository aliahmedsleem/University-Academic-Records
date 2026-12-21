using System.Globalization;

namespace UARMS.Domain.Academic;

public sealed record FinalGradeSelection(decimal? Grade,GradeAttemptKind? SelectedAttempt,string Status,string? Note);

public static class FinalGradePolicy
{
    public const decimal PassingGrade=50m;

    // Only explicit final grades for the first and second rounds enter the comparison.
    // No effort/exam calculation, no decision-row substitution, no missing-as-zero.
    public static FinalGradeSelection Resolve(string? first,string? second)
    {
        var a=Parse(first);var b=Parse(second);
        bool invalid=(!Missing(first)&&a is null)||(!Missing(second)&&b is null);
        decimal? best;GradeAttemptKind? chosen;
        if(a.HasValue&&(!b.HasValue||a.Value>=b.Value)){best=a;chosen=GradeAttemptKind.FirstRound;}
        else if(b.HasValue){best=b;chosen=GradeAttemptKind.SecondRound;}
        else {best=null;chosen=null;}
        string status=best is decimal grade?(grade>=PassingGrade?"مجتاز":"غير مجتاز"):
            invalid?"تحتاج مراجعة":"درجة غير متاحة";
        return new(best,chosen,status,invalid?"توجد قيمة نهائية غير رقمية أو خارج 0–100؛ لم تدخل في المقارنة.":null);
    }
    private static bool Missing(string? raw)=>string.IsNullOrWhiteSpace(raw)||raw.Trim() is "-" or "—" or "–";
    private static decimal? Parse(string? raw)
    {
        if(Missing(raw))return null;
        var text=string.Concat(raw!.Trim().Select(c=>c switch {
            >= '٠' and <= '٩'=>(char)('0'+c-'٠'),
            >= '۰' and <= '۹'=>(char)('0'+c-'۰'),
            '٫'=>'.',
            _=>c
        }));
        return decimal.TryParse(text,NumberStyles.AllowLeadingSign|NumberStyles.AllowDecimalPoint|NumberStyles.AllowExponent,
            CultureInfo.InvariantCulture,out var value)&&value>=0m&&value<=100m?value:null;
    }
}
