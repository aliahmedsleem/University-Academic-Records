using System.Data;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.EntityFrameworkCore;
using UARMS.Contracts;
using UARMS.ExcelEngine;
using UARMS.Domain.Academic;
using UARMS.Infrastructure.Persistence;

namespace UARMS.Server.Academics;

public static class AcademicEndpoints
{
    private sealed record Scope(bool Admin, Guid? Branch, bool Writer, string Actor)
    {
        public bool Allows(Guid branch) => Admin || Branch == branch;
    }

    public static void MapAcademicEndpoints(this WebApplication app)
    {
        var api = app.MapGroup("/api/academic").RequireAuthorization();
        api.MapGet("/dashboard", DashboardAsync);
        api.MapPost("/branches", CreateBranchAsync).RequireAuthorization("ManageUsers");
        api.MapGet("/branches/{branchId:guid}/departments", DepartmentsAsync);
        api.MapPost("/branches/{branchId:guid}/departments", CreateDepartmentAsync);
        api.MapGet("/departments/{departmentId:guid}/students", StudentsAsync);
        api.MapGet("/students/search", SearchStudentsAsync);
        api.MapGet("/students/{studentId:guid}/annual-records", AnnualRecordsAsync);
        api.MapPost("/departments/{departmentId:guid}/students/preview", PreviewAsync);
        api.MapPost("/departments/{departmentId:guid}/students/import", ImportAsync);
    }

    private static async Task<Scope> GetScopeAsync(ClaimsPrincipal user, AppDbContext db, CancellationToken ct)
    {
        string actor = user.FindFirstValue(ClaimTypes.NameIdentifier) ?? "";
        bool admin = user.IsInRole(RoleNames.Administrator);
        var branch = admin ? null : await db.BranchAssignments.AsNoTracking().Where(a => a.UserId == actor)
            .Select(a => (Guid?)a.BranchId).SingleOrDefaultAsync(ct);
        return new Scope(admin, branch, admin || user.IsInRole(RoleNames.Registrar), actor);
    }

    private static async Task<IResult> DashboardAsync(ClaimsPrincipal user, AppDbContext db, CancellationToken ct)
    {
        var scope = await GetScopeAsync(user, db, ct);
        var branches = await db.UniversityBranches.AsNoTracking().Where(b => scope.Admin || b.Id == scope.Branch)
            .OrderBy(b => b.Name)
            .Select(b => new BranchSummary(b.Id, b.Name, db.Departments.Count(d => d.BranchId == b.Id), db.Students.Count(s => s.BranchId == b.Id)))
            .ToListAsync(ct);
        return Results.Ok(new AcademicDashboard(branches.Count, branches.Sum(b => b.Departments), branches.Sum(b => b.Students), branches));
    }

    private static async Task<IResult> CreateBranchAsync(CreateBranchRequest request, ClaimsPrincipal user, AppDbContext db, CancellationToken ct)
    {
        if (!ValidName(request.Name)) return Results.BadRequest(new ApiError("أدخل اسم الفرع."));
        string name = request.Name.Trim(), normalized = RosterReader.Normalize(name);
        if (await db.UniversityBranches.AnyAsync(x => x.NormalizedName == normalized, ct))
            return Results.Conflict(new ApiError("الفرع موجود مسبقاً."));
        var branch = new UniversityBranch { Name = name, NormalizedName = normalized };
        db.UniversityBranches.Add(branch);
        Audit(db, user, "CreateBranch", branch.Id);
        try { await db.SaveChangesAsync(ct); }
        catch (DbUpdateException) { return Results.Conflict(new ApiError("تعذر حفظ الفرع أو الاسم مكرر.")); }
        return Results.Json(new BranchSummary(branch.Id, branch.Name, 0, 0), statusCode: 201);
    }

    private static async Task<IResult> DepartmentsAsync(Guid branchId, ClaimsPrincipal user, AppDbContext db, CancellationToken ct)
    {
        var scope = await GetScopeAsync(user, db, ct);
        if (!scope.Allows(branchId)) return Results.Forbid();
        if (!await db.UniversityBranches.AnyAsync(x => x.Id == branchId, ct)) return Results.NotFound();
        return Results.Ok(await db.Departments.AsNoTracking().Where(d => d.BranchId == branchId).OrderBy(d => d.Name)
            .Select(d => new DepartmentSummary(d.Id, d.BranchId, d.Name, db.Students.Count(s => s.DepartmentId == d.Id))).ToListAsync(ct));
    }

    private static async Task<IResult> CreateDepartmentAsync(Guid branchId, CreateDepartmentRequest request, ClaimsPrincipal user, AppDbContext db, CancellationToken ct)
    {
        var scope = await GetScopeAsync(user, db, ct);
        if (!scope.Writer || !scope.Allows(branchId)) return Results.Forbid();
        if (!ValidName(request.Name)) return Results.BadRequest(new ApiError("أدخل اسم القسم."));
        if (!await db.UniversityBranches.AnyAsync(x => x.Id == branchId, ct)) return Results.NotFound();
        string name = request.Name.Trim(), normalized = RosterReader.Normalize(name);
        if (await db.Departments.AnyAsync(x => x.BranchId == branchId && x.NormalizedName == normalized, ct))
            return Results.Conflict(new ApiError("القسم موجود مسبقاً داخل الفرع."));
        var dept = new AcademicDepartment { BranchId = branchId, Name = name, NormalizedName = normalized };
        db.Departments.Add(dept);
        Audit(db, user, "CreateDepartment", dept.Id);
        try { await db.SaveChangesAsync(ct); }
        catch (DbUpdateException) { return Results.Conflict(new ApiError("تعذر حفظ القسم أو الاسم مكرر.")); }
        return Results.Json(new DepartmentSummary(dept.Id, branchId, dept.Name, 0), statusCode: 201);
    }

    private static async Task<IResult> StudentsAsync(Guid departmentId, ClaimsPrincipal user, AppDbContext db, CancellationToken ct)
    {
        var scope = await GetScopeAsync(user, db, ct);
        var dept = await db.Departments.AsNoTracking().SingleOrDefaultAsync(x => x.Id == departmentId, ct);
        if (dept is null || !scope.Allows(dept.BranchId)) return Results.NotFound();
        return Results.Ok(await db.Students.AsNoTracking().Where(x => x.BranchId == dept.BranchId && x.DepartmentId == departmentId)
            .OrderBy(s => s.FullName).ThenBy(s => s.Id).Take(2000)
            .Select(s => new StudentSummary(s.Id, s.FullName, s.StudentCode)).ToListAsync(ct));
    }

    private static async Task<IResult> SearchStudentsAsync(string? q, ClaimsPrincipal user, AppDbContext db, CancellationToken ct)
    {
        if(string.IsNullOrWhiteSpace(q)||q.Trim().Length is <2 or >160)
            return Results.BadRequest(new ApiError("أدخل حرفين على الأقل من اسم الطالب أو رقمه الجامعي."));
        var term=RosterReader.Normalize(q);
        if(term.Length<2)return Results.BadRequest(new ApiError("أدخل عبارة بحث صالحة."));
        var scope=await GetScopeAsync(user,db,ct);
        var results=await (
            from student in db.Students.AsNoTracking()
            join branch in db.UniversityBranches on student.BranchId equals branch.Id
            join dept in db.Departments on student.DepartmentId equals dept.Id
            where (scope.Admin||student.BranchId==scope.Branch) &&
                  (student.NormalizedName.Contains(term)||(student.StudentCode!=null&&student.IdentityKey.Substring(2).Contains(term)))
            orderby student.FullName,student.Id
            select new StudentSearchRow(student.Id,student.FullName,student.StudentCode,branch.Name,dept.Name,
                db.AnnualStudentRecords.Count(r=>r.StudentId==student.Id))).Take(101).ToListAsync(ct);
        return Results.Ok(new StudentSearchResult(results.Take(100).ToArray(),results.Count>100));
    }

    private static async Task<IResult> AnnualRecordsAsync(Guid studentId, ClaimsPrincipal user, AppDbContext db, CancellationToken ct)
    {
        var scope=await GetScopeAsync(user,db,ct);
        var student=await (
            from s in db.Students.AsNoTracking()
            join branch in db.UniversityBranches on s.BranchId equals branch.Id
            join dept in db.Departments on s.DepartmentId equals dept.Id
            where s.Id==studentId&&(scope.Admin||s.BranchId==scope.Branch)
            select new StudentSearchRow(s.Id,s.FullName,s.StudentCode,branch.Name,dept.Name,
                db.AnnualStudentRecords.Count(r=>r.StudentId==s.Id))).SingleOrDefaultAsync(ct);
        if(student is null)return Results.NotFound();
        var records=await db.AnnualStudentRecords.AsNoTracking().Where(x=>x.StudentId==studentId).ToListAsync(ct);
        var details=records.OrderByDescending(x=>x.AcademicYear).ThenByDescending(x=>x.OccurredUtc).Select(x=>
        {
            var grades=JsonSerializer.Deserialize<AnnualGradeRow[]>(x.GradesJson) ?? throw new InvalidDataException("Annual record payload missing.");
            return new StudentAnnualRecord(x.Id,x.AcademicYear,x.Stage,x.StudyType,x.Cohort,x.SourceFile,x.Sheet,x.StudentRow,x.IncompleteAttempts,
                grades,AnnualCourseEvaluation.Evaluate(grades));
        }).ToArray();
        return Results.Ok(new StudentAnnualDetail(student,details));
    }

    private static async Task<IResult> PreviewAsync(Guid departmentId, string fileName, string? tableId, HttpRequest request, ClaimsPrincipal user, AppDbContext db, CancellationToken ct)
    {
        var scope = await GetScopeAsync(user, db, ct);
        if (!scope.Writer) return Results.Forbid();
        if(string.IsNullOrWhiteSpace(fileName)||Path.GetFileName(fileName).Length>255)return Results.BadRequest(new ApiError("اسم الملف غير صالح."));
        var dept = await db.Departments.AsNoTracking().SingleOrDefaultAsync(x => x.Id == departmentId, ct);
        if (dept is null || !scope.Allows(dept.BranchId)) return Results.NotFound();
        try
        {
            var bytes = await ReadBodyAsync(request, ct);
            var inspection=RosterReader.Inspect(bytes,fileName,ct);
            var result = await BuildPreviewAsync(db, dept, fileName, bytes, inspection, tableId, scope.Actor, ct);
            return Results.Ok(result);
        }
        catch (RosterValidationException ex) { return Results.BadRequest(new ApiError(ex.Message)); }
        catch (Exception ex) when (IsWorkbookError(ex))
        { return Results.BadRequest(new ApiError("تعذر قراءة ملف Excel أو تجاوز حدود المعالجة. تأكد من صيغة الملف.")); }
    }

    private static async Task<IResult> ImportAsync(Guid departmentId, string fileName, string previewToken, string? tableId, HttpRequest request,
        ClaimsPrincipal user, AppDbContext db, CancellationToken ct)
    {
        var scope = await GetScopeAsync(user, db, ct);
        if (!scope.Writer) return Results.Forbid();
        var dept = await db.Departments.AsNoTracking().SingleOrDefaultAsync(x => x.Id == departmentId, ct);
        if (dept is null || !scope.Allows(dept.BranchId)) return Results.NotFound();
        if(string.IsNullOrWhiteSpace(fileName)||Path.GetFileName(fileName).Length>255)return Results.BadRequest(new ApiError("اسم الملف غير صالح."));
        byte[] bytes;
        try { bytes = await ReadBodyAsync(request, ct); }
        catch (InvalidDataException) { return Results.BadRequest(new ApiError("حجم الملف غير مدعوم.")); }
        RosterInspection inspection;
        try { inspection=RosterReader.Inspect(bytes,fileName,ct); }
        catch (RosterValidationException ex) { return Results.BadRequest(new ApiError(ex.Message)); }
        catch (Exception ex) when (IsWorkbookError(ex)) { return Results.BadRequest(new ApiError("تعذر قراءة ملف Excel.")); }
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct);
        // Recheck branch assignment inside the transaction before saving.
        var fresh = await GetScopeAsync(user, db, ct);
        if (!fresh.Writer || !fresh.Allows(dept.BranchId)) return Results.Forbid();
        var preview = await BuildPreviewAsync(db, dept, fileName, bytes, inspection, tableId, scope.Actor, ct);
        if (!string.Equals(preview.Token, previewToken, StringComparison.Ordinal) || !preview.CanImport)
            return Results.Conflict(new ApiError("الملف مكرر أو تغيرت البيانات. أعد المعاينة قبل الحفظ."));
        var selected=inspection.Tables.Single(t=>t.Id==preview.SelectedTableId);
        var sourceHash=TableHash(Hash(bytes),selected.Id);
        var contextHash=ContextHash(selected);
        var registers=selected.Registers.ToDictionary(x=>x.StudentRow);
        foreach (var row in preview.Rows.Where(r => r.Status == "جاهز" || r.SaveAnnual))
        {
            Guid studentId;
            if(row.Status=="جاهز")
            {
                var newStudent=new AcademicStudent
                {
                    BranchId = dept.BranchId, DepartmentId = dept.Id, FullName = row.FullName,
                    NormalizedName = RosterReader.Normalize(row.FullName), StudentCode = row.StudentCode,
                    IdentityKey = Key(row.FullName, row.StudentCode)
                };
                db.Students.Add(newStudent);
                studentId=newStudent.Id;
            }
            else studentId=row.MatchedStudentId!.Value;
            if(row.SaveAnnual)
            {
                var register=registers[row.Row];
                var grades=register.Courses.SelectMany(course=>course.Attempts.Select(attempt=>new AnnualGradeRow(
                    course.StartColumn,course.Name,course.Credits,attempt.Kind switch {
                        GradeAttemptKind.FirstRound=>"الدور الأول",GradeAttemptKind.SecondRound=>"الدور الثاني",_=>"القرار"
                    },attempt.SourceRow,attempt.AnnualEffort,attempt.FinalExam,attempt.FinalGrade))).ToArray();
                var annual=new AnnualStudentRecord {StudentId=studentId,SourceHash=sourceHash,ContextHash=contextHash,
                    AcademicYear=selected.AcademicYear,Stage=selected.Stage,StudyType=selected.StudyType,Cohort=selected.Cohort,
                    SourceFile=Path.GetFileName(fileName),Sheet=selected.Sheet,StudentRow=row.Row,IncompleteAttempts=register.IncompleteAttempts,
                    GradesJson=JsonSerializer.Serialize(grades),ActorId=scope.Actor,OccurredUtc=DateTimeOffset.UtcNow};
                db.AnnualStudentRecords.Add(annual);
                Audit(db,user,"ImportAnnualRecord",annual.Id);
            }
        }
        if(!preview.PreviouslyImported)
        {
            var batch = new RosterImport { BranchId = dept.BranchId, DepartmentId = dept.Id, FileHash = sourceHash,
                ActorId = scope.Actor, Count = preview.Ready, OccurredUtc = DateTimeOffset.UtcNow };
            db.RosterImports.Add(batch);
            Audit(db, user, "ImportRoster", batch.Id);
        }
        try { await db.SaveChangesAsync(ct); await tx.CommitAsync(ct); }
        catch (DbUpdateException) { return Results.Conflict(new ApiError("تغيرت البيانات أثناء الحفظ. أعد المعاينة.")); }
        return Results.Ok(new RosterImportResult(preview.Ready, preview.NeedsReview,preview.AnnualReady));
    }

    private static async Task<RosterPreview> BuildPreviewAsync(AppDbContext db, AcademicDepartment dept, string fileName, byte[] bytes,
        RosterInspection inspection,string? tableId,string actor,CancellationToken ct)
    {
        string hash = Hash(bytes);
        var available=inspection.Tables.Where(t=>t.Eligible).ToArray();
        var selected=tableId is not null ? available.FirstOrDefault(t=>t.Id==tableId) : available.Length==1?available[0]:null;
        string? blocked=selected is null ? (available.Length>1?"اختر جدولاً واحداً من القائمة وأعد المعاينة.":"لا يوجد جدول أسماء صالح للحفظ في الملف.") : null;
        if (tableId is not null && selected is null) blocked="الجدول المحدد غير صالح أو غير موجود.";
        if(selected?.Department is not null &&
           !string.Equals(RosterReader.DepartmentKey(selected.Department),RosterReader.DepartmentKey(dept.Name),StringComparison.Ordinal))
            blocked="القسم المكتوب داخل الجدول لا يطابق القسم المحدد. اختر القسم الصحيح وأعد المعاينة.";
        string? tableHash=selected is null?null:TableHash(hash,selected.Id);
        // Legacy name-only imports can gain an annual snapshot without creating a second student.
        var batches=selected is null?new List<RosterImport>():await db.RosterImports.AsNoTracking()
            .Where(x=>x.BranchId==dept.BranchId&&(x.FileHash==hash||x.FileHash==tableHash)).ToListAsync(ct);
        bool imported=batches.Count>0;
        if(batches.Any(x=>x.DepartmentId!=dept.Id))blocked="هذا الجدول سبق رفعه في قسم آخر داخل الفرع.";
        var list=selected?.Candidates??Array.Empty<RosterCandidate>();
        var annualRows=selected?.Registers.ToDictionary(x=>x.StudentRow)??new Dictionary<int,ExtractedAnnualRegister>();
        var contextHash=selected is null?null:ContextHash(selected);
        bool inspectExisting=list.Count>0&&blocked is null;
        var existing = await db.Students.AsNoTracking().Where(s => s.BranchId == dept.BranchId&&inspectExisting)
            .Select(s => new { s.Id,s.DepartmentId,s.IdentityKey,s.NormalizedName,s.StudentCode }).ToListAsync(ct);
        var byKey = existing.ToDictionary(s => s.IdentityKey,StringComparer.Ordinal);
        var nameCounts=existing.GroupBy(s=>s.NormalizedName).ToDictionary(g=>g.Key,g=>g.Count(),StringComparer.Ordinal);
        var uncoded = existing.Where(s => s.StudentCode == null).Select(s => s.NormalizedName).ToHashSet(StringComparer.Ordinal);
        var recordedIds=annualRows.Count==0||blocked is not null?new HashSet<Guid>():
            (await (from a in db.AnnualStudentRecords join st in db.Students on a.StudentId equals st.Id
                where st.BranchId==dept.BranchId&&st.DepartmentId==dept.Id&&(a.ContextHash==contextHash||a.SourceHash==tableHash)
                select a.StudentId).ToListAsync(ct)).ToHashSet();
        var repeatedKeys = list.GroupBy(x => Key(x.Name,x.Code)).Where(g => g.Count() > 1).Select(g => g.Key).ToHashSet();
        var repeatedNames = list.GroupBy(x => RosterReader.Normalize(x.Name)).Where(g => g.Count() > 1 && g.Any(x => x.Code == null))
            .Select(g => g.Key).ToHashSet();
        var rows = list.Select(s =>
        {
            string key = Key(s.Name, s.Code), name = RosterReader.Normalize(s.Name);
            byKey.TryGetValue(key,out var match);
            bool repeated=repeatedKeys.Contains(key)||repeatedNames.Contains(name);
            bool exact=match is not null&&match.DepartmentId==dept.Id&&match.NormalizedName==name&&
                (s.Code is not null||nameCounts.GetValueOrDefault(name)==1);
            string status=blocked is not null?"الجدول غير معتمد":repeated?"تكرار داخل الملف":
                match is not null?(exact?"هوية موجودة":"هوية تحتاج مراجعة"):
                (s.Code==null&&nameCounts.ContainsKey(name))||uncoded.Contains(name)?"اسم يحتاج مراجعة":
                imported?"ملف سبق رفعه":"جاهز";
            bool hasRegister=annualRows.ContainsKey(s.Row);
            bool saveAnnual=blocked is null&&!repeated&&hasRegister&&
                (status=="جاهز" || (exact&&match is not null&&!recordedIds.Contains(match.Id)));
            string annualStatus=saveAnnual?(exact&&s.Code is null?"ربط سجل بالاسم المطابق — بعد التأكيد":"سجل جاهز للحفظ"):
                hasRegister?(exact&&match is not null&&recordedIds.Contains(match.Id)?"سجل الفترة موجود — لن يستبدل":"سجل يحتاج مراجعة"):
                selected?.Kind=="سجل سنوي"?"لا يوجد سجل قابل للاستخراج":"";
            return new RosterRow(s.Sheet,s.Row,s.Name,s.Code,status,annualStatus,saveAnnual,exact?match!.Id:null);
        }).ToArray();
        var branchName = await db.UniversityBranches.Where(x => x.Id == dept.BranchId).Select(x => x.Name).SingleAsync(ct);
        int ready = rows.Count(r => r.Status == "جاهز");
        int annualReady=rows.Count(r=>r.SaveAnnual);
        int skipped=rows.Count(r=>r.Status!="جاهز"&&!r.SaveAnnual);
        if(blocked is null&&ready==0&&annualReady==0)blocked=imported?"هذا الجدول سبق رفعه ولا توجد سجلات سنوية جديدة.":"لا توجد أسماء أو سجلات جديدة جاهزة للحفظ؛ راجع الحالات المستبعدة.";
        var tables=inspection.Tables.Select(t=>new RosterTableSummary(t.Id,t.Sheet,t.Kind,t.HeaderRow,t.RepeatedHeaders,t.ScannedRows,t.Department,t.AcademicYear,t.Stage,t.StudyType,t.Cohort,
            t.CandidateCount,t.EmptyBlocks,t.InvalidNames,t.MissingAttempts,t.Eligible,t.Status,t.GradeGroups.Select(g=>new RosterGradeGroup(g.StartColumn,g.CourseName,g.Credits,g.HasUnlabelledData)).ToArray(),t.Warnings)).ToArray();
        string token = Hash(JsonSerializer.SerializeToUtf8Bytes(new { dept.Id, actor, hash, FileName=Path.GetFileName(fileName),Table=selected?.Id, blocked, rows }));
        return new RosterPreview(Path.GetFileName(fileName), branchName, dept.Name, token, rows.Length, ready, skipped, imported, rows,
            tables,selected?.Id,blocked,blocked is null&&(ready>0||annualReady>0),annualReady);
    }

    private static string ContextHash(RosterTable t) => Hash(JsonSerializer.SerializeToUtf8Bytes(
        new[]{t.AcademicYear,t.Stage,t.StudyType,t.Cohort}.Select(v=>v is null?null:RosterReader.Normalize(v)).ToArray()));
    private static string TableHash(string fileHash,string table) => Hash(System.Text.Encoding.UTF8.GetBytes($"roster-v2:{fileHash}:{table}"));
    private static bool ValidName(string? name) => !string.IsNullOrWhiteSpace(name) && name.Trim().Length is >= 2 and <= 120;
    private static string Key(string name, string? code) => code is null ? "N:" + RosterReader.Normalize(name) : "C:" + RosterReader.Normalize(code);
    private static string Hash(byte[] bytes) => Convert.ToHexString(SHA256.HashData(bytes));
    private static bool IsWorkbookError(Exception ex) => ex is InvalidDataException or IOException or ArgumentException or NotSupportedException or FormatException
        or ExcelDataReader.Exceptions.HeaderException or ExcelDataReader.Exceptions.InvalidPasswordException;
    private static async Task<byte[]> ReadBodyAsync(HttpRequest req, CancellationToken ct)
    {
        if (req.ContentLength > RosterReader.MaxBytes) throw new InvalidDataException("File too large.");
        using var buffer = new MemoryStream();
        var chunk = new byte[65536];
        int n;
        while ((n = await req.Body.ReadAsync(chunk.AsMemory(), ct)) > 0)
        {
            if (buffer.Length + n > RosterReader.MaxBytes) throw new InvalidDataException("File too large.");
            await buffer.WriteAsync(chunk.AsMemory(0,n), ct);
        }
        return buffer.ToArray();
    }
    private static void Audit(AppDbContext db, ClaimsPrincipal user, string action, Guid target) =>
        db.AuditEvents.Add(new AuditEvent { ActorId = user.FindFirstValue(ClaimTypes.NameIdentifier) ?? "", Action = action,
            TargetId = target.ToString(), OccurredUtc = DateTimeOffset.UtcNow });
}
