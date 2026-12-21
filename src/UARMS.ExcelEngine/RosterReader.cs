using System.Globalization;
using System.IO.Compression;
using System.Text;
using System.Text.RegularExpressions;
using ExcelDataReader;
using UARMS.Domain.Academic;

namespace UARMS.ExcelEngine;

public sealed record RosterCandidate(string Sheet, int Row, string Name, string? Code);

public static class RosterReader
{
    public const int MaxBytes = 16 * 1024 * 1024;
    public const int MaxCandidates = 2000;
    private static readonly string[] NameHeaders = ["اسم الطالب", "اسم الطالبة", "اسم الطالب الرباعي", "اسم الطالب الثلاثي", "اسماء الطلبة", "أسماء الطلاب", "الاسم الكامل", "اسم الطالب الكامل", "الاسم", "student name", "full name", "name"];
    private static readonly string[] CodeHeaders = ["الرقم الجامعي", "رقم الطالب", "رقم القيد", "الرقم الدراسي", "student id", "student code", "الرقم الجامعي للطالب"];
    public static string Normalize(string value)
    {
        var text = new StringBuilder();
        foreach (char c in value.Normalize(NormalizationForm.FormKC))
        {
            if (char.GetUnicodeCategory(c) == UnicodeCategory.NonSpacingMark || c == '\u0640') continue;
            text.Append(c switch
            {
                >= '٠' and <= '٩' => (char)('0' + c - '٠'),
                >= '۰' and <= '۹' => (char)('0' + c - '۰'),
                _ => c
            });
        }
        return Regex.Replace(text.ToString().Trim(), @"\s+", " ").ToUpperInvariant();
    }

    public static IReadOnlyList<RosterCandidate> Read(byte[] bytes, string fileName, CancellationToken ct)
    {
        var extension = Path.GetExtension(fileName).ToLowerInvariant();
        if (extension is not (".xls" or ".xlsx" or ".xlsm") || bytes.Length == 0 || bytes.Length > MaxBytes)
            throw new InvalidDataException("نوع أو حجم الملف غير مدعوم.");
        if (bytes.Length >= 4 && bytes[0] == 0x50 && bytes[1] == 0x4b)
        {
            using var archive = new ZipArchive(new MemoryStream(bytes), ZipArchiveMode.Read);
            if (archive.Entries.Count > 2048 || archive.Entries.Sum(e => e.Length) > 128L * 1024 * 1024)
                throw new InvalidDataException("المصنف كبير جداً بعد فك الضغط.");
        }

        Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
        using var stream = new MemoryStream(bytes, writable: false);
        using var reader = ExcelReaderFactory.CreateReader(stream);
        var candidates = new List<RosterCandidate>();
        int sheets = 0, totalRows = 0;
        do
        {
            if (++sheets > 32) throw new InvalidDataException("عدد أوراق الملف كبير جداً.");
            int row = 0, nameCol = -1, codeCol = -1;
            var sheetRows = new List<(RosterCandidate Candidate, bool Annual)>();
            while (reader.Read())
            {
                ct.ThrowIfCancellationRequested();
                row++;
                if (++totalRows > 100_000 || reader.FieldCount > 256)
                    throw new InvalidDataException("الملف يتجاوز حدود المعالجة.");
                string?[] cells = new string?[reader.FieldCount];
                for (int i = 0; i < cells.Length; i++)
                    cells[i] = Convert.ToString(reader.GetValue(i), CultureInfo.InvariantCulture)?.Trim();
                int header = Array.FindIndex(cells, v => v is not null && NameHeaders.Any(h => Normalize(h) == Normalize(v)));
                if (header >= 0)
                {
                    nameCol = header;
                    codeCol = Array.FindIndex(cells, v => v is not null && CodeHeaders.Any(h => Normalize(h) == Normalize(v)));
                    continue;
                }

                // Annual-register layout: name immediately before first-round marker.
                int attemptCol = Array.FindIndex(cells, v => AnnualRegisterLabels.Attempt(v) == GradeAttemptKind.FirstRound);
                bool annual = attemptCol > 0 && LooksLikeName(cells[attemptCol - 1]);
                int col = annual ? attemptCol - 1 : nameCol;
                if (col < 0 || col >= cells.Length || !LooksLikeName(cells[col])) continue;
                if (col + 1 < cells.Length && AnnualRegisterLabels.Attempt(cells[col + 1]) is GradeAttemptKind.SecondRound or GradeAttemptKind.Decision) continue;
                string? code = codeCol >= 0 && codeCol < cells.Length ? cells[codeCol] : null;
                if (string.IsNullOrWhiteSpace(code)) code = null;
                if (code?.Length > 80) throw new InvalidDataException("يوجد رقم طالب أطول من الحد المسموح.");
                sheetRows.Add((new RosterCandidate(reader.Name, row, Regex.Replace(cells[col]!.Trim(), @"\s+", " "), code),annual));
                if (candidates.Count + sheetRows.Count > MaxCandidates) throw new InvalidDataException("قسّم الملف إلى دفعات لا تتجاوز 2000 طالب.");
            }
            // When annual attempts are detected, do not interpret unrelated prose in the name column as students.
            bool annualSheet = sheetRows.Any(x => x.Annual);
            candidates.AddRange(sheetRows.Where(x => !annualSheet || x.Annual).Select(x => x.Candidate));
        } while (reader.NextResult());
        return candidates;
    }

    private static bool LooksLikeName(string? value)
    {
        if (string.IsNullOrWhiteSpace(value) || value.Length > 160 || value.Any(char.IsDigit)) return false;
        string s = Normalize(value);
        if (NameHeaders.Any(h => Normalize(h) == s) ||
            new[] { "رئيس القسم", "اللجنة الامتحانية", "عميد الكلية", "التوقيع", "المرحلة", "المجموع", "ملاحظات", "اسم المادة", "اسم المدرس", "عدد الطلبة", "السنة الدراسية", "الدراسة المسائية", "الدراسة الصباحية" }.Any(h => s.StartsWith(Normalize(h), StringComparison.Ordinal)))
            return false;
        return s.Split(' ', StringSplitOptions.RemoveEmptyEntries).Length >= 2 &&
            s.All(c => char.IsLetter(c) || char.IsWhiteSpace(c) || char.GetUnicodeCategory(c) == UnicodeCategory.NonSpacingMark || c is '-' or '\'');
    }
}
