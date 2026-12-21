using System.Security.Claims;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using UARMS.Contracts;
using UARMS.Infrastructure.Persistence;

namespace UARMS.Server.Security;

public static class AuthEndpoints
{
    public static void MapAuthEndpoints(this WebApplication app)
    {
        app.MapPost("/api/auth/login", LoginAsync).RequireRateLimiting("Login");
        app.MapGet("/api/auth/me", MeAsync).RequireAuthorization();

        var admin = app.MapGroup("/api/admin/users").RequireAuthorization("ManageUsers");
        admin.MapGet("", ListAsync);
        admin.MapPost("", CreateAsync);
        admin.MapPost("/{userId}/branch", AssignBranchAsync);
    }

    private static async Task<IResult> LoginAsync(LoginRequest request,
        UserManager<AppUser> users, SignInManager<AppUser> signIn)
    {
        if (string.IsNullOrWhiteSpace(request.UserName) || request.UserName.Length > 64 ||
            string.IsNullOrEmpty(request.Password) || request.Password.Length > 128)
            return Results.Unauthorized();

        var user = await users.FindByNameAsync(request.UserName.Trim());
        if (user is null)
            return Results.Unauthorized();

        var result = await signIn.CheckPasswordSignInAsync(user, request.Password, lockoutOnFailure: true);
        if (!result.Succeeded)
            return Results.Unauthorized();

        var principal = await signIn.CreateUserPrincipalAsync(user);
        return Results.SignIn(principal, authenticationScheme: IdentityConstants.BearerScheme);
    }

    private static async Task<IResult> MeAsync(ClaimsPrincipal principal, UserManager<AppUser> users, AppDbContext db, CancellationToken ct)
    {
        var user = await users.GetUserAsync(principal);
        return user is null ? Results.Unauthorized() : Results.Ok(await ProfileAsync(user, users, db, ct));
    }

    private static async Task<IResult> ListAsync(UserManager<AppUser> users, AppDbContext db, CancellationToken ct)
    {
        var records = await users.Users.AsNoTracking().OrderBy(x => x.UserName).Take(200).ToListAsync(ct);
        var result = new List<UserProfile>();
        foreach (var record in records) result.Add(await ProfileAsync(record, users, db, ct));
        return Results.Ok(result);
    }

    private static async Task<IResult> CreateAsync(CreateUserRequest request, ClaimsPrincipal principal,
        UserManager<AppUser> users, AppDbContext db, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(request.UserName) ||
            request.UserName.Trim().Length is < 3 or > 64 ||
            string.IsNullOrWhiteSpace(request.DisplayName) ||
            request.DisplayName.Trim().Length is < 2 or > 120 ||
            string.IsNullOrEmpty(request.Password) || request.Password.Length is < 12 or > 128 ||
            !RoleNames.All.Contains(request.Role, StringComparer.Ordinal))
            return Results.BadRequest(new ApiError("تحقق من الاسم واسم المستخدم وكلمة المرور والصلاحية."));

        if (request.Role != RoleNames.Administrator && (request.BranchId is null || !await db.UniversityBranches.AnyAsync(b => b.Id == request.BranchId, ct)))
            return Results.BadRequest(new ApiError("حدد فرع المستخدم."));
        if (request.Role == RoleNames.Administrator && request.BranchId is not null)
            return Results.BadRequest(new ApiError("مدير النظام غير مرتبط بفرع معين."));

        if (await users.FindByNameAsync(request.UserName.Trim()) is not null)
            return Results.Conflict(new ApiError("اسم المستخدم موجود مسبقاً."));

        var user = new AppUser
        {
            UserName = request.UserName.Trim(),
            DisplayName = request.DisplayName.Trim(),
            LockoutEnabled = true
        };
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        try
        {
            var created = await users.CreateAsync(user, request.Password);
            if (!created.Succeeded)
                return Results.BadRequest(new ApiError("تعذر إنشاء الحساب. اختر اسم مستخدم صالحاً وكلمة مرور لا تقل عن 12 حرفاً تشمل حرفاً كبيراً وصغيراً ورقماً ورمزاً."));
            var assigned = await users.AddToRoleAsync(user, request.Role);
            if (!assigned.Succeeded)
                return Results.BadRequest(new ApiError("تعذر تعيين صلاحية المستخدم."));
            if (request.BranchId is Guid branchId)
                db.BranchAssignments.Add(new BranchAssignment { UserId = user.Id, BranchId = branchId });
            db.AuditEvents.Add(new AuditEvent
            {
                ActorId = users.GetUserId(principal)!,
                TargetId = user.Id,
                Action = "CreateUser",
                OccurredUtc = DateTimeOffset.UtcNow
            });
            await db.SaveChangesAsync(ct);
            await transaction.CommitAsync(ct);
            return Results.Json(await ProfileAsync(user, users, db, ct), statusCode: StatusCodes.Status201Created);
        }
        catch (DbUpdateException)
        {
            return Results.Conflict(new ApiError("تعذر حفظ الحساب. تحقق من عدم تكرار اسم المستخدم."));
        }
    }

    private static async Task<IResult> AssignBranchAsync(string userId, AssignBranchRequest request, ClaimsPrincipal principal,
        UserManager<AppUser> users, AppDbContext db, CancellationToken ct)
    {
        var target = await users.FindByIdAsync(userId);
        if (target is null) return Results.NotFound();
        if (await users.IsInRoleAsync(target, RoleNames.Administrator)) return Results.BadRequest(new ApiError("مدير النظام يرى جميع الفروع."));
        if (!await db.UniversityBranches.AnyAsync(x => x.Id == request.BranchId, ct)) return Results.NotFound();
        var assignment = await db.BranchAssignments.SingleOrDefaultAsync(x => x.UserId == userId, ct);
        if (assignment is null) db.BranchAssignments.Add(new BranchAssignment { UserId = userId, BranchId = request.BranchId });
        else assignment.BranchId = request.BranchId;
        db.AuditEvents.Add(new AuditEvent { ActorId = users.GetUserId(principal)!, TargetId = userId,
            Action = "AssignBranch", OccurredUtc = DateTimeOffset.UtcNow });
        await db.SaveChangesAsync(ct);
        return Results.Ok(await ProfileAsync(target, users, db, ct));
    }

    private static async Task<UserProfile> ProfileAsync(AppUser user, UserManager<AppUser> users, AppDbContext db, CancellationToken ct)
    {
        var branch = await (from a in db.BranchAssignments.AsNoTracking()
                            join b in db.UniversityBranches.AsNoTracking() on a.BranchId equals b.Id
                            where a.UserId == user.Id select new { b.Id, b.Name }).SingleOrDefaultAsync(ct);
        return new UserProfile(user.Id, user.UserName ?? "", user.DisplayName,
            (await users.GetRolesAsync(user)).ToArray(), branch?.Id, branch?.Name);
    }
}
