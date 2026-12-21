namespace UARMS.Contracts;

public static class RoleNames
{
    public const string Administrator = "Administrator";
    public const string Registrar = "Registrar";
    public const string ExamCommittee = "ExamCommittee";
    public const string Viewer = "Viewer";

    public static IReadOnlyList<string> All { get; } =
        Array.AsReadOnly(new[] { Administrator, Registrar, ExamCommittee, Viewer });
}

public sealed record LoginRequest(string UserName, string Password);
public sealed record AccessTokenPayload(string AccessToken, long ExpiresIn, string TokenType);
public sealed record UserProfile(string Id, string UserName, string DisplayName, IReadOnlyList<string> Roles, Guid? BranchId = null, string? BranchName = null);
public sealed record CreateUserRequest(string UserName, string DisplayName, string Password, string Role, Guid? BranchId = null);
public sealed record ApiError(string Message);
