using System.Globalization;
using System.IO.Compression;
using System.Text;
using System.Text.RegularExpressions;
using ExcelDataReader;
using UARMS.Domain.Academic;

namespace UARMS.ExcelEngine;

public sealed record RosterCandidate(string Sheet, int Row, string Name, string? Code);
public sealed record ExtractedAttempt(GradeAttemptKind Kind, int? SourceRow, string? AnnualEffort, string? FinalExam, string? FinalGrade);
public sealed record ExtractedCourse(int StartColumn, string? Name, string? Credits, IReadOnlyList<ExtractedAttempt> Attempts);
public sealed record ExtractedAnnualRegister(int StudentRow, IReadOnlyList<ExtractedCourse> Courses, bool IncompleteAttempts);

public sealed record GradeGroupCheck(int StartColumn, string? CourseName, string? Credits, bool HasUnlabelledData);
public sealed record RosterTable(string Id, string Sheet, string Kind, int HeaderRow, int RepeatedHeaders, int ScannedRows,
    string? Department, string? AcademicYear, string? Stage, string? StudyType, string? Cohort,
    int CandidateCount, int EmptyBlocks, int InvalidNames, int MissingAttempts, bool Eligible,
    string Status, IReadOnlyList<GradeGroupCheck> GradeGroups, IReadOnlyList<string> Warnings,
    IReadOnlyList<RosterCandidate> Candidates, IReadOnlyList<ExtractedAnnualRegister> Registers);
public sealed record RosterInspection(IReadOnlyList<RosterTable> Tables);
public sealed class RosterValidationException(string message) : Exception(message);

public static class RosterReader
{
    public const int MaxBytes = 16 * 1024 * 1024;
    public const int MaxCandidates = 2000;
    private static readonly string[] NameHeaders = ["اسم الطالب", "اسم الطالبة", "اسم الطالب الرباعي", "اسم الطالب الثلاثي", "اسماء الطلبة", "أسماء الطلاب", "اسماء الطالبات", "اسماء الطلاب", "اسماء الطالب", "الاسم الكامل", "الاسم الرباعي", "الاسم الثلاثي", "اسم الطالب الكامل", "الاسم", "student name", "full name", "name"];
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

    private static string Label(string value) => Normalize(value).Replace('أ','ا').Replace('إ','ا').Replace('آ','ا');
    private static readonly HashSet<string> Names = NameHeaders.Select(Label).ToHashSet(StringComparer.Ordinal);
    private static readonly HashSet<string> Codes = CodeHeaders.Select(Label).ToHashSet(StringComparer.Ordinal);

    // Compatibility for unit tests and callers that only need an unambiguous primary roster.
    public static IReadOnlyList<RosterCandidate> Read(byte[] bytes, string fileName, CancellationToken ct)
    {
        var tables = Inspect(bytes,fileName,ct).Tables.Where(t=>t.Eligible).ToArray();
        return tables.Length == 1 ? tables[0].Candidates : Array.Empty<RosterCandidate>();
    }

    public static RosterInspection Inspect(byte[] bytes, string fileName, CancellationToken ct)
    {
        var extension = Path.GetExtension(fileName).ToLowerInvariant();
        if (extension is not (".xls" or ".xlsx" or ".xlsm") || bytes.Length == 0 || bytes.Length > MaxBytes)
            throw new RosterValidationException("الملف فارغ أو نوعه غير مدعوم أو يتجاوز 16 ميغابايت.");
        if (bytes.Length >= 4 && bytes[0] == 0x50 && bytes[1] == 0x4b)
        {
            using var archive = new ZipArchive(new MemoryStream(bytes), ZipArchiveMode.Read);
            if (archive.Entries.Count > 2048 || archive.Entries.Sum(e => e.Length) > 128L * 1024 * 1024)
                throw new RosterValidationException("المصنف كبير جداً بعد فك الضغط.");
        }
        Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
        using var stream = new MemoryStream(bytes, writable:false);
        using var reader = ExcelReaderFactory.CreateReader(stream);
        var tables = new List<RosterTable>();
        int sheets=0, totalRows=0;
        do
        {
            if (++sheets > 32) throw new RosterValidationException("الملف يحتوي أكثر من 32 ورقة.");
            var scan = new SheetScan($"s{sheets}",reader.Name);
            while(reader.Read())
            {
                ct.ThrowIfCancellationRequested();
                if (++totalRows > 100_000 || reader.FieldCount > 256)
                    throw new RosterValidationException("الملف يتجاوز 100000 صف أو 256 عموداً.");
                var cells = new string?[reader.FieldCount];
                for(int c=0;c<cells.Length;c++)
                    cells[c]=Convert.ToString(reader.GetValue(c),CultureInfo.InvariantCulture)?.Trim();
                scan.Accept(cells);
            }
            tables.Add(scan.Finish());
        } while(reader.NextResult());
        return new RosterInspection(tables);
    }

    // The department name is compared conservatively; the prefix "قسم" is optional.
    public static string DepartmentKey(string value)
    {
        string s=Label(value);
        s=Regex.Replace(s,@"^(?:القسم|قسم)\s*[:：\-]?\s+|^(?:القسم|قسم)\s*[:：]\s*","");
        return Regex.Replace(s,@"\s+"," ").Trim();
    }

    private static string? Get(string?[]? row,int i) => row is not null && i>=0 && i<row.Length ? row[i] : null;
    private static bool HasData(string? value) => !string.IsNullOrWhiteSpace(value) && value.Trim() is not ("0" or "0.0" or "-" or "—");
    private static string? CourseTitle(string? value)
    {
        if (string.IsNullOrWhiteSpace(value) || decimal.TryParse(value,NumberStyles.Any,CultureInfo.InvariantCulture,out _) ||
            AnnualRegisterLabels.Field(value) is not null || AnnualRegisterLabels.Attempt(value) is not null) return null;
        return value.Length <= 160 ? value : null;
    }
    private static bool LooksLikeName(string? value)
    {
        if(string.IsNullOrWhiteSpace(value)||value.Length>160||value.Any(char.IsDigit))return false;
        var s=Label(value);
        if(Names.Contains(s)||new[]{"رئيس القسم","اللجنة الامتحانية","عميد الكلية","التوقيع","المرحلة","المجموع","ملاحظات","اسم المادة","اسم المدرس","عدد الطلبة","السنة الدراسية","الدراسة المسائية","الدراسة الصباحية","كلية ","جامعة ","ديوان ","القسم ","قسم ","تمت مراجعة","السجل العام","سجل الدرجات"}.Any(h=>s.StartsWith(Label(h),StringComparison.Ordinal)))return false;
        return s.Split(' ',StringSplitOptions.RemoveEmptyEntries).Length>=2 &&
            s.All(c=>char.IsLetter(c)||char.IsWhiteSpace(c)||char.GetUnicodeCategory(c)==UnicodeCategory.NonSpacingMark||c is '-' or '\'');
    }

    private sealed class SheetScan(string id,string sheet)
    {
        private readonly List<RosterCandidate> _annual=[];
        private readonly List<RosterCandidate> _plain=[];
        private readonly List<GradeGroupCheck> _groups=[];
        private readonly List<ExtractedAnnualRegister> _registers=[];
        private readonly Dictionary<GradeAttemptKind,(int Row,string?[] Cells)> _attemptRows=[];
        private int? _activeStudentRow;
        private string? _activeStudentName;
        private bool _ambiguousAttempts;
        private readonly HashSet<int> _unnamedData=[];
        private readonly HashSet<string> _departments=new(StringComparer.Ordinal);
        private readonly HashSet<string> _years=new(StringComparer.Ordinal);
        private readonly HashSet<string> _stages=new(StringComparer.Ordinal);
        private readonly HashSet<string> _study=new(StringComparer.Ordinal);
        private readonly HashSet<string> _cohorts=new(StringComparer.Ordinal);
        private string?[]? _last,_previous;
        private int _row,_headers,_headerRow,_nameCol=-1,_codeCol=-1,_attemptCol=-1,_invalidNames,_emptyBlocks,_missingAttempts,_orphanGrades;
        private int _annualCount,_plainCount;
        private bool _annualLayout,_multipleColumns,_changedLayout,_active,_second,_decision;
        private string? _groupSignature;
        private bool _auxiliary => new[]{"الاوائل","التسلسل","النتائج","الاحصائيات","المعلومات","السجل العام","ملحق","المحملين","ملخص","ترتيب","ranking","statistics","results","summary"}
            .Any(t=>Label(sheet).Contains(Label(t),StringComparison.Ordinal));

        public void Accept(string?[] cells)
        {
            _row++;
            try
            {
                // Metadata is read only from explicit headings, not inferred from student or course names.
                bool datedHeading=cells.Any(v=>v is not null&&(Label(v).Contains("العام الدراسي")||Label(v).Contains("السنة الدراسية")||Label(v).Contains("سجل الدرجات")));
                foreach(var value in cells)
                {
                    if(string.IsNullOrWhiteSpace(value)||value.Length>250)continue;
                    var text=Label(value);
                    var dep=Regex.Match(text,@"^(?:القسم\s*[:：]|قسم\s+)\s*(.+)$");
                    if(dep.Success && dep.Groups[1].Value.Length<=120) _departments.Add(DepartmentKey(dep.Groups[1].Value));
                    foreach(Match year in Regex.Matches(text,@"(?<!\d)(?:19|20)\d{2}\s*[-–/]\s*(?:19|20)\d{2}(?!\d)"))
                        if(datedHeading) _years.Add(Regex.Replace(year.Value,@"\s+","").Replace('–','-').Replace('/','-'));
                    var stage=Regex.Match(text,@"^المرحلة\s*[:：]?\s*(.+)$");
                    if(stage.Success&&stage.Groups[1].Value.Length<=40)_stages.Add(stage.Groups[1].Value.Trim());
                    var study=Regex.Match(text,@"^الدراسة\s*[:：]?\s*(الصباحية|المسائية|صباحية|مسائية|صباحي|مسائي)$");
                    if(study.Success)_study.Add(study.Groups[1].Value);
                    var cohort=Regex.Match(text,@"^الدفعة\s*[:：]?\s*(.+)$");
                    if(cohort.Success&&cohort.Groups[1].Value.Length<=40)_cohorts.Add(cohort.Groups[1].Value.Trim());
                }

                var nameColumns=Enumerable.Range(0,cells.Length).Where(i=>cells[i] is string v&&Names.Contains(Label(v))).ToArray();
                if(nameColumns.Length>0)
                {
                    if(nameColumns.Length>1)_multipleColumns=true;
                    if(_nameCol>=0&&_nameCol!=nameColumns[0])_changedLayout=true;
                    _nameCol=nameColumns[0]; _headers++; if(_headerRow==0)_headerRow=_row;
                    _codeCol=Array.FindIndex(cells,v=>v is not null&&Codes.Contains(Label(v)));
                }

                int attemptHeader=Array.FindIndex(cells,v=>v is not null&&(Label(v) is "المحاولة" or "المحاولات"));
                if(attemptHeader>=0)
                {
                    if(_attemptCol>=0&&_attemptCol!=attemptHeader)_changedLayout=true;
                    _attemptCol=attemptHeader; _annualLayout=true;
                }
                var currentGroups=new List<GradeGroupCheck>();
                for(int c=0;c+2<cells.Length;c++)
                    if(AnnualRegisterLabels.Field(cells[c])==GradeField.AnnualEffort &&
                       AnnualRegisterLabels.Field(cells[c+1])==GradeField.FinalExam &&
                       AnnualRegisterLabels.Field(cells[c+2])==GradeField.FinalGrade)
                    {
                        currentGroups.Add(new GradeGroupCheck(c+1,CourseTitle(Get(_last,c)),Get(_previous,c),false));
                        c+=2;
                    }
                if(currentGroups.Count>0)
                {
                    CloseAttempt();
                    _annualLayout=true;
                    string signature=string.Join("|",currentGroups.Select(g=>$"{g.StartColumn}:{Label(g.CourseName??"")}:{Label(g.Credits??"")}"));
                    if(_groupSignature is not null&&_groupSignature!=signature)_changedLayout=true;
                    if(_groupSignature is null){_groupSignature=signature;_groups.AddRange(currentGroups);}
                    return;
                }
                if(nameColumns.Length>0||attemptHeader>=0){CloseAttempt();return;}

                int candidateAttempt=_attemptCol>=0?_attemptCol:_nameCol>=0&&_nameCol+1!=_codeCol?_nameCol+1:-1;
                var attempt=AnnualRegisterLabels.Attempt(Get(cells,candidateAttempt));
                if(attempt is null&&_attemptCol<0)
                {
                    for(int c=1;c<cells.Length;c++)
                        if(c!=_codeCol&&AnnualRegisterLabels.Attempt(cells[c])==GradeAttemptKind.FirstRound&&LooksLikeName(cells[c-1]))
                        {candidateAttempt=c;attempt=GradeAttemptKind.FirstRound;if(_nameCol<0)_nameCol=c-1;break;}
                }
                if(attempt is not null && candidateAttempt>=0)
                {
                    _annualLayout=true; _attemptCol=candidateAttempt;
                    if(_nameCol<0)_nameCol=_attemptCol-1;
                    if(attempt==GradeAttemptKind.FirstRound)
                    {
                        CloseAttempt();
                        string? name=Get(cells,_nameCol);
                        if(LooksLikeName(name))
                        {
                            int before=_annualCount;
                            AddCandidate(_annual,ref _annualCount,name!,Get(cells,_codeCol));
                            _active=_annualCount>before;
                            if(_active && _annualCount<=MaxCandidates && !_auxiliary)
                            {
                                _activeStudentRow=_row; _activeStudentName=Normalize(name!);
                                _attemptRows[GradeAttemptKind.FirstRound]=(_row,cells);
                            }
                        }
                        else if(!HasData(name))
                        {
                            _emptyBlocks++;
                            if(HasGradeData(cells))_orphanGrades++;
                        }
                        else _invalidNames++;
                    }
                    else if(_active)
                    {
                        // Only contiguous attempt rows may be attached to the first-round student.
                        var name=Get(cells,_nameCol);
                        if(!string.IsNullOrWhiteSpace(name) && Normalize(name)!=_activeStudentName)
                            _ambiguousAttempts=true;
                        if(_activeStudentRow is int first && (_row-first>2 || _attemptRows.ContainsKey(attempt.Value) ||
                            (attempt==GradeAttemptKind.SecondRound && _decision))) _ambiguousAttempts=true;
                        if(attempt==GradeAttemptKind.SecondRound)_second=true;
                        if(attempt==GradeAttemptKind.Decision)_decision=true;
                        if(_activeStudentRow is not null && !_ambiguousAttempts) _attemptRows[attempt.Value]=(_row,cells);
                    }
                    if(_active)
                        foreach(var g in _groups.Where(g=>g.CourseName is null))
                            if(Enumerable.Range(g.StartColumn-1,3).Any(c=>HasData(Get(cells,c))))_unnamedData.Add(g.StartColumn);
                    return;
                }

                if(_active) CloseAttempt();
                if(!_annualLayout&&_nameCol>=0)
                {
                    if(LooksLikeName(Get(cells,_nameCol))) AddCandidate(_plain,ref _plainCount,Get(cells,_nameCol)!,Get(cells,_codeCol));
                    else if(HasData(Get(cells,_nameCol))) _invalidNames++;
                }
            }
            finally {_previous=_last;_last=cells;}
        }

        private bool HasGradeData(string?[] cells) =>
            _groups.Any(g=>Enumerable.Range(g.StartColumn-1,3).Any(c=>HasData(Get(cells,c))));
        private void AddCandidate(List<RosterCandidate> list,ref int count,string name,string? code)
        {
            if(!string.IsNullOrWhiteSpace(code)&&code.Length>80){_invalidNames++;return;}
            count++;
            if(list.Count<MaxCandidates&&!_auxiliary)
                list.Add(new RosterCandidate(sheet,_row,Regex.Replace(name.Trim(),@"\s+"," "),string.IsNullOrWhiteSpace(code)?null:code.Trim()));
        }
        private int _unsafeAttempts;
        private static string? GradeText(string? value)
        {
            if(string.IsNullOrWhiteSpace(value)) return null;
            if(value.Length>120) throw new RosterValidationException("توجد خلية درجات أطول من 120 حرفاً؛ تحقق من تخطيط السجل.");
            return value;
        }
        private void CloseAttempt()
        {
            if(_active&&(!_second||!_decision))_missingAttempts++;
            if(_ambiguousAttempts) _unsafeAttempts++;
            if(_activeStudentRow is int studentRow && !_ambiguousAttempts && _groups.Count>0)
            {
                GradeAttemptKind[] kinds=[GradeAttemptKind.FirstRound,GradeAttemptKind.SecondRound,GradeAttemptKind.Decision];
                var courses=new List<ExtractedCourse>();
                foreach(var g in _groups)
                {
                    var attempts=kinds.Select(kind=>
                    {
                        if(!_attemptRows.TryGetValue(kind,out var source))return new ExtractedAttempt(kind,null,null,null,null);
                        int c=g.StartColumn-1;
                        return new ExtractedAttempt(kind,source.Row,GradeText(Get(source.Cells,c)),GradeText(Get(source.Cells,c+1)),GradeText(Get(source.Cells,c+2)));
                    }).ToArray();
                    if(g.CourseName is not null || attempts.Any(a=>a.AnnualEffort is not null||a.FinalExam is not null||a.FinalGrade is not null))
                        courses.Add(new ExtractedCourse(g.StartColumn,g.CourseName,GradeText(g.Credits),attempts));
                }
                if(courses.Count>0)_registers.Add(new ExtractedAnnualRegister(studentRow,courses,!_second||!_decision));
            }
            _active=false;_second=false;_decision=false;_ambiguousAttempts=false;
            _activeStudentRow=null;_activeStudentName=null;_attemptRows.Clear();
        }
        private static string? Single(HashSet<string> set)=>set.Count==1?set.Single():null;
        public RosterTable Finish()
        {
            CloseAttempt();
            var annual=_annualLayout||_annualCount>0;
            var count=annual?_annualCount:_plainCount;
            var warnings=new List<string>();
            bool mixed=_changedLayout||_departments.Count>1||_years.Count>1||_stages.Count>1||_study.Count>1||_cohorts.Count>1||_multipleColumns;
            if(mixed)warnings.Add("جدول متعدد السياقات أو أعمدة أسماء مختلفة؛ افصل السجلات قبل الرفع.");
            if(_emptyBlocks>0)warnings.Add($"تم تجاهل {_emptyBlocks} كتلة دور أول بلا اسم.");
            if(_invalidNames>0)warnings.Add($"تم استبعاد {_invalidNames} صفاً باسم أو رقم غير صالح.");
            if(_missingAttempts>0)warnings.Add($"{_missingAttempts} طالب لديهم صفوف محاولات ناقصة؛ لا تُعتمد الدرجات.");
            if(_unsafeAttempts>0)warnings.Add($"{_unsafeAttempts} كتلة محاولات متعارضة؛ لم تُستخرج سجلاتها السنوية.");
            if(_orphanGrades>0)warnings.Add($"{_orphanGrades} كتلة تحتوي درجات بلا اسم؛ لم تُحتسب كطلبة.");
            if(annual&&_groups.Count==0)warnings.Add("لم تُحدد ثلاثية السعي والامتحان والنهائي في هذا القالب؛ المعاينة للأسماء فقط.");
            if(_unnamedData.Count>0)warnings.Add($"{_unnamedData.Count} مجموعة درجات فيها بيانات بلا عنوان مادة.");
            if(count>MaxCandidates)warnings.Add("الجدول يتجاوز 2000 طالب؛ قسّمه إلى ملفات أصغر.");
            var eligible=!_auxiliary&&!mixed&&count>0&&count<=MaxCandidates;
            var kind=_auxiliary?"ورقة مساعدة/ملحق":annual?"سجل سنوي":_headerRow>0?"قائمة أسماء":"غير معروف";
            var status=_auxiliary?"مستبعدة — لا تدخل في عدد الطلبة":mixed?"تحتاج فصل الجداول":count==0?(annual||_headerRow>0?"قالب بلا طلبة":"لا يوجد جدول معروف"):count>MaxCandidates?"تجاوز الحد":"صالح لمعاينة الأسماء";
            var groups=_groups.Select(g=>g with {HasUnlabelledData=_unnamedData.Contains(g.StartColumn)}).ToArray();
            return new RosterTable(id,sheet,kind,_headerRow,Math.Max(0,_headers-1),_row,Single(_departments),Single(_years),Single(_stages),Single(_study),Single(_cohorts),
                count,_emptyBlocks,_invalidNames,_missingAttempts,eligible,status,groups,warnings,eligible?(annual?_annual:_plain):Array.Empty<RosterCandidate>(),eligible?_registers:Array.Empty<ExtractedAnnualRegister>());
        }
    }
}
