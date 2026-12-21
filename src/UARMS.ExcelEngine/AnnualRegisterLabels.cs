using System.Text;
using UARMS.Domain.Academic;

namespace UARMS.ExcelEngine;

public enum GradeField { AnnualEffort, FinalExam, FinalGrade }

public static class AnnualRegisterLabels
{
    public static GradeAttemptKind? Attempt(string? text) => Normalize(text) switch
    {
        "د1" or "الدورالاول" or "دوراول" => GradeAttemptKind.FirstRound,
        "د2" or "الدورالثاني" or "دورثاني" => GradeAttemptKind.SecondRound,
        "ق" or "قرار" or "القرار" => GradeAttemptKind.Decision,
        _ => null
    };

    public static GradeField? Field(string? text) => Normalize(text) switch
    {
        "السعيالسنوي" or "سعيالسنوي" or "السعي" or "سعي" => GradeField.AnnualEffort,
        "الامتحانالنهائي" or "امتحاننهائي" or "الامتحان" or "امتحان" => GradeField.FinalExam,
        "الدرجةالنهائية" or "درجةنهائية" => GradeField.FinalGrade,
        _ => null
    };

    private static string Normalize(string? text)
    {
        var result = new StringBuilder();
        foreach (var c in text ?? string.Empty)
        {
            if (char.IsWhiteSpace(c) || char.GetUnicodeCategory(c) == System.Globalization.UnicodeCategory.NonSpacingMark || c == '\u0640')
                continue;
            result.Append(c switch
            {
                'أ' or 'إ' or 'آ' => 'ا',
                >= '٠' and <= '٩' => (char)('0' + c - '٠'),
                >= '۰' and <= '۹' => (char)('0' + c - '۰'),
                _ => c
            });
        }
        return result.ToString();
    }
}
