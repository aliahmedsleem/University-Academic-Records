using System.Data;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.EntityFrameworkCore;
using UARMS.Contracts;
using UARMS.ExcelEngine;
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

    private static async Task<IResult> PreviewAsync(Guid departmentId, string fileName, string? tableId, HttpRequest request, ClaimsPrincipal user, AppDbContext db, CancellationToken ct)
    {
        var scope = await GetScopeAsync(user, db, ct);
        if (!scope.Writer) return Results.Forbid();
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
        foreach (var row in preview.Rows.Where(r => r.Status == "جاهز"))
        {
            db.Students.Add(new AcademicStudent
            {
                BranchId = dept.BranchId, DepartmentId = dept.Id, FullName = row.FullName,
                NormalizedName = RosterReader.Normalize(row.FullName), StudentCode = row.StudentCode,
                IdentityKey = Key(row.FullName, row.StudentCode)
            });
        }
        var batch = new RosterImport { BranchId = dept.BranchId, DepartmentId = dept.Id, FileHash = TableHash(Hash(bytes),preview.SelectedTableId!),
            ActorId = scope.Actor, Count = preview.Ready, OccurredUtc = DateTimeOffset.UtcNow };
        db.RosterImports.Add(batch);
        Audit(db, user, "ImportRoster", batch.Id);
        try { await db.SaveChangesAsync(ct); await tx.CommitAsync(ct); }
        catch (DbUpdateException) { return Results.Conflict(new ApiError("تغيرت البيانات أثناء الحفظ. أعد المعاينة.")); }
        return Results.Ok(new RosterImportResult(preview.Ready, preview.NeedsReview));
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
        // Preserve duplicate protection for files imported before table-level tracking was introduced.
        var imported = selected is not null && await db.RosterImports.AnyAsync(x => x.BranchId == dept.BranchId && (x.FileHash == hash || x.FileHash==tableHash), ct);
        if(imported)blocked="هذا الجدول سبق رفعه في الفرع.";
        var list=selected?.Candidates??Array.Empty<RosterCandidate>();
        bool inspectExisting=list.Count>0&&blocked is null;
        var existing = await db.Students.AsNoTracking().Where(s => s.BranchId == dept.BranchId&&inspectExisting)
            .Select(s => new { s.IdentityKey, s.NormalizedName, s.StudentCode }).ToListAsync(ct);
        var keys = existing.Select(s => s.IdentityKey).ToHashSet(StringComparer.Ordinal);
        var names = existing.Select(s => s.NormalizedName).ToHashSet(StringComparer.Ordinal);
        var uncoded = existing.Where(s => s.StudentCode == null).Select(s => s.NormalizedName).ToHashSet(StringComparer.Ordinal);
        var repeatedKeys = list.GroupBy(x => Key(x.Name,x.Code)).Where(g => g.Count() > 1).Select(g => g.Key).ToHashSet();
        var repeatedNames = list.GroupBy(x => RosterReader.Normalize(x.Name)).Where(g => g.Count() > 1 && g.Any(x => x.Code == null))
            .Select(g => g.Key).ToHashSet();
        var rows = list.Select(s =>
        {
            string key = Key(s.Name, s.Code), name = RosterReader.Normalize(s.Name);
            string status = imported ? "ملف سبق رفعه" : blocked is not null?"الجدول غير معتمد":(repeatedKeys.Contains(key) || repeatedNames.Contains(name)) ? "تكرار داخل الملف" :
                keys.Contains(key) ? "هوية موجودة" : (s.Code == null && names.Contains(name)) || uncoded.Contains(name) ? "اسم يحتاج مراجعة" : "جاهز";
            return new RosterRow(s.Sheet, s.Row, s.Name, s.Code, status);
        }).ToArray();
        var branchName = await db.UniversityBranches.Where(x => x.Id == dept.BranchId).Select(x => x.Name).SingleAsync(ct);
        int ready = rows.Count(r => r.Status == "جاهز");
        if(blocked is null&&ready==0)blocked="لا توجد أسماء جديدة جاهزة للحفظ؛ راجع الحالات المكررة.";
        var tables=inspection.Tables.Select(t=>new RosterTableSummary(t.Id,t.Sheet,t.Kind,t.HeaderRow,t.RepeatedHeaders,t.ScannedRows,t.Department,t.AcademicYear,t.Stage,t.StudyType,t.Cohort,
            t.CandidateCount,t.EmptyBlocks,t.InvalidNames,t.MissingAttempts,t.Eligible,t.Status,t.GradeGroups.Select(g=>new RosterGradeGroup(g.StartColumn,g.CourseName,g.Credits,g.HasUnlabelledData)).ToArray(),t.Warnings)).ToArray();
        string token = Hash(JsonSerializer.SerializeToUtf8Bytes(new { dept.Id, actor, hash, Table=selected?.Id, blocked, rows }));
        return new RosterPreview(Path.GetFileName(fileName), branchName, dept.Name, token, rows.Length, ready, rows.Length - ready, imported, rows,
            tables,selected?.Id,blocked,blocked is null&&ready>0);
    }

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
