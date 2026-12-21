using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Net;
using System.IO;
using System.Net.Http;
using System.Runtime.CompilerServices;
using System.Text.Json;
using UARMS.Contracts;
using UARMS.Desktop.Services;

namespace UARMS.Desktop.ViewModels;

public sealed record RoleOption(string Value, string Label);
public sealed record UserRow(string UserName, string DisplayName, string RoleLabel, string Id = "", string BranchLabel = "غير معين", bool CanAssign = true);

public sealed class ConnectionViewModel : INotifyPropertyChanged
{
    private Uri? _sessionAddress;
    private string? _token;
    private UserProfile? _profile;
    private bool _isBusy;
    private string _statusMessage = "";
    private string _serverAddress = DesktopSettings.LoadAddress();

    public event PropertyChangedEventHandler? PropertyChanged;
    public ObservableCollection<UserRow> Users { get; } = new();
    public ObservableCollection<BranchSummary> Branches { get; } = new();
    public ObservableCollection<DepartmentSummary> Departments { get; } = new();
    public ObservableCollection<StudentSummary> Students { get; } = new();
    public ObservableCollection<StudentSearchRow> AnnualSearchResults { get; } = new();
    private string _annualQuery="", _annualSearchMessage="أدخل اسم الطالب أو رقمه الجامعي.";
    public string AnnualQuery { get=>_annualQuery; set { if(Set(ref _annualQuery,value)) {AnnualSearchResults.Clear();AnnualSearchMessage="اضغط بحث لعرض النتائج.";}} }
    public string AnnualSearchMessage { get=>_annualSearchMessage; private set=>Set(ref _annualSearchMessage,value); }
    private AcademicDashboard _dashboard = new(0,0,0, Array.Empty<BranchSummary>());
    public AcademicDashboard Dashboard { get => _dashboard; private set => Set(ref _dashboard, value); }
    private Guid? _selectedBranchId, _selectedDepartmentId;
    private RosterPreview? _preview;
    private string? _previewPath;
    public Guid? SelectedBranchId { get => _selectedBranchId; set => Set(ref _selectedBranchId,value); }
    public Guid? SelectedDepartmentId { get => _selectedDepartmentId; set => Set(ref _selectedDepartmentId,value); }
    public RosterPreview? Preview { get => _preview; private set { if(Set(ref _preview,value)) { Notify(nameof(HasPreview)); Notify(nameof(CanCommit)); } } }
    public bool HasPreview => Preview is not null;
    public bool CanCommit => IsIdle && Preview is { CanImport: true } && _previewPath is not null;
    public bool CanWriteAcademics => IsAdmin || _profile?.Roles.Contains(RoleNames.Registrar) == true;
    public IReadOnlyList<RoleOption> Roles { get; } = new[]
    {
        new RoleOption(RoleNames.Administrator, "مدير النظام"),
        new RoleOption(RoleNames.Registrar, "شعبة التسجيل"),
        new RoleOption(RoleNames.ExamCommittee, "اللجنة الامتحانية"),
        new RoleOption(RoleNames.Viewer, "مشاهدة فقط")
    };

    public string ServerAddress { get => _serverAddress; set => Set(ref _serverAddress, value); }
    public string StatusMessage { get => _statusMessage; private set => Set(ref _statusMessage, value); }
    public bool IsBusy
    {
        get => _isBusy;
        private set { if (Set(ref _isBusy, value)) { Notify(nameof(IsIdle)); Notify(nameof(CanCommit)); } }
    }
    public bool IsIdle => !IsBusy;
    public bool IsSignedIn => _profile is not null;
    public bool IsSignedOut => !IsSignedIn;
    public bool IsAdmin => _profile?.Roles.Contains(RoleNames.Administrator) == true;
    public string DisplayName => _profile?.DisplayName ?? "";
    public string UserName => _profile?.UserName ?? "";
    public string RoleLabel => _profile is null ? "" : TranslateRoles(_profile.Roles);

    public async Task CheckConnectionAsync()
    {
        if (!ServerClient.TryParseAddress(ServerAddress, out var address) || address is null)
        {
            StatusMessage = "أدخل عنوان HTTPS صحيحاً للخادم.";
            return;
        }
        await RunAsync(async () =>
        {
            var health = await ServerClient.CheckAsync(address);
            if(health.Status=="ok"&&health.Application=="UARMS")DesktopSettings.SaveAddress(address);
            StatusMessage = health.Status == "ok" && health.Application == "UARMS"
                ? "تم الاتصال بالخادم بنجاح." : "استجابة غير متوقعة من الخادم.";
        });
    }

    public async Task SignInAsync(string name, string password)
    {
        if (string.IsNullOrWhiteSpace(name) || string.IsNullOrEmpty(password))
        {
            StatusMessage = "أدخل اسم المستخدم وكلمة المرور.";
            return;
        }
        if (!ServerClient.TryParseAddress(ServerAddress, out var address) || address is null)
        {
            StatusMessage = "أدخل عنوان HTTPS صحيحاً للخادم.";
            return;
        }
        await RunAsync(async () =>
        {
            var token = await ServerClient.LoginAsync(address, new LoginRequest(name.Trim(), password));
            if (string.IsNullOrWhiteSpace(token.AccessToken) ||
                !string.Equals(token.TokenType, "Bearer", StringComparison.OrdinalIgnoreCase))
                throw new JsonException("Invalid authentication response.");

            var profile = await ServerClient.MeAsync(address, token.AccessToken);
            DesktopSettings.SaveAddress(address);
            _sessionAddress = address;
            _token = token.AccessToken;
            _profile = profile;
            NotifySession();
            StatusMessage = "";
            await LoadAcademicCoreAsync();
            if (IsAdmin) await LoadUsersCoreAsync();
        });
    }

    public void SignOut()
    {
        if (IsBusy) return;
        ClearSession();
        StatusMessage = "تم تسجيل الخروج من التطبيق.";
    }

    public Task LoadUsersAsync() => IsAdmin && _token is not null
        ? RunAsync(LoadUsersCoreAsync) : Task.CompletedTask;

    public async Task<bool> CreateUserAsync(string name, string displayName, string password, string? role, Guid? branchId = null)
    {
        if (!IsAdmin || _token is null || _sessionAddress is null || role is null) return false;
        if (name.Trim().Length is < 3 or > 64 || displayName.Trim().Length is < 2 or > 120 ||
            password.Length is < 12 or > 128)
        {
            StatusMessage = "تحقق من الاسم وكلمة المرور (12 حرفاً على الأقل).";
            return false;
        }
        if (role != RoleNames.Administrator && branchId is null) { StatusMessage = "حدد فرع المستخدم."; return false; }
        if (role == RoleNames.Administrator) branchId = null;
        bool created = false;
        await RunAsync(async () =>
        {
            await ServerClient.CreateUserAsync(_sessionAddress, _token,
                new CreateUserRequest(name.Trim(), displayName.Trim(), password, role, branchId));
            created = true;
            await LoadUsersCoreAsync();
            StatusMessage = "تم إنشاء الحساب بنجاح.";
        });
        return created;
    }

    private async Task LoadUsersCoreAsync()
    {
        if (_sessionAddress is null || _token is null) return;
        var profiles = await ServerClient.UsersAsync(_sessionAddress, _token);
        Users.Clear();
        foreach (var account in profiles)
            Users.Add(new UserRow(account.UserName, account.DisplayName, TranslateRoles(account.Roles), account.Id, account.Roles.Contains(RoleNames.Administrator) ? "جميع الفروع" : account.BranchName ?? "غير معين", !account.Roles.Contains(RoleNames.Administrator)));
    }

    public Task RefreshDashboardAsync() => IsSignedIn ? RunAsync(LoadAcademicCoreAsync) : Task.CompletedTask;

    private async Task LoadAcademicCoreAsync()
    {
        if (_sessionAddress is null || _token is null) return;
        var selected = SelectedBranchId;
        Dashboard = await ServerClient.DashboardAsync(_sessionAddress,_token);
        Branches.Clear();
        foreach(var branch in Dashboard.Branches) Branches.Add(branch);
        SelectedBranchId = Branches.Any(x => x.Id == selected) ? selected : Branches.FirstOrDefault()?.Id;
        await LoadDepartmentsCoreAsync();
        if (!IsAdmin && Branches.Count == 0) StatusMessage = "لم يعيّن مدير النظام فرعاً لحسابك بعد.";
    }

    private async Task LoadDepartmentsCoreAsync()
    {
        var selected = SelectedDepartmentId;
        ClearPreview();
        Departments.Clear(); Students.Clear();
        if (_sessionAddress is null || _token is null || SelectedBranchId is not Guid branch)
        { SelectedDepartmentId = null; return; }
        foreach(var dept in await ServerClient.DepartmentsAsync(_sessionAddress,_token,branch)) Departments.Add(dept);
        SelectedDepartmentId = Departments.Any(x => x.Id == selected) ? selected : Departments.FirstOrDefault()?.Id;
        await LoadStudentsCoreAsync();
    }

    private async Task LoadStudentsCoreAsync()
    {
        ClearPreview();
        Students.Clear();
        if (_sessionAddress is null || _token is null || SelectedDepartmentId is not Guid dept) return;
        foreach(var student in await ServerClient.StudentsAsync(_sessionAddress,_token,dept)) Students.Add(student);
    }

    public Task SelectBranchAsync(Guid? branch) =>
        RunAsync(async () => { SelectedBranchId = branch; await LoadDepartmentsCoreAsync(); });
    public Task SelectDepartmentAsync(Guid? dept) =>
        RunAsync(async () => { SelectedDepartmentId = dept; await LoadStudentsCoreAsync(); });

    public Task CreateBranchAsync(string name) => !IsAdmin || _sessionAddress is null || _token is null ? Task.CompletedTask :
        RunAsync(async () =>
        {
            var created = await ServerClient.CreateBranchAsync(_sessionAddress,_token,name.Trim());
            SelectedBranchId = created.Id;
            await LoadAcademicCoreAsync();
            StatusMessage = "تم إنشاء الفرع.";
        });

    public Task CreateDepartmentAsync(string name)
    {
        if (!CanWriteAcademics || _sessionAddress is null || _token is null) return Task.CompletedTask;
        if (SelectedBranchId is not Guid branch) { StatusMessage = "حدد الفرع أولاً."; return Task.CompletedTask; }
        return RunAsync(async () =>
        {
            var created = await ServerClient.CreateDepartmentAsync(_sessionAddress,_token,branch,name.Trim());
            SelectedDepartmentId = created.Id;
            await LoadAcademicCoreAsync();
            StatusMessage = "تم إنشاء القسم.";
        });
    }

    public Task AssignUserBranchAsync(UserRow? user, Guid? branch)
    {
        if (!IsAdmin || _sessionAddress is null || _token is null) return Task.CompletedTask;
        if (user is null || !user.CanAssign || branch is null)
        { StatusMessage = "اختر حساباً غير مدير وحدد فرعه."; return Task.CompletedTask; }
        return RunAsync(async () =>
        {
            await ServerClient.AssignBranchAsync(_sessionAddress,_token,user.Id,branch.Value);
            await LoadUsersCoreAsync();
            StatusMessage = "تم تعيين فرع المستخدم.";
        });
    }

    public async Task SearchAnnualStudentsAsync()
    {
        if(!IsSignedIn||_sessionAddress is null||_token is null||IsBusy)return;
        var query=AnnualQuery.Trim();
        AnnualSearchResults.Clear();
        if(query.Length<2){AnnualSearchMessage="أدخل حرفين على الأقل.";return;}
        AnnualSearchMessage="جاري البحث...";
        await RunAsync(async()=>
        {
            var result=await ServerClient.SearchStudentsAsync(_sessionAddress,_token,query);
            foreach(var row in result.Students)AnnualSearchResults.Add(row);
            AnnualSearchMessage=result.Students.Count==0?"لا توجد نتائج مطابقة.":result.Truncated?
                "تم عرض أول 100 نتيجة. أضف جزءاً آخر من الاسم لتضييق البحث.":$"عدد النتائج: {result.Students.Count}";
        });
        if(AnnualSearchMessage=="جاري البحث...")AnnualSearchMessage="تعذر البحث. أعد المحاولة.";
    }
    public async Task<StudentAnnualDetail?> ViewAnnualRecordsAsync(Guid studentId)
    {
        if(!IsSignedIn||_sessionAddress is null||_token is null||IsBusy)return null;
        StudentAnnualDetail? detail=null;
        await RunAsync(async()=>{detail=await ServerClient.AnnualRecordsAsync(_sessionAddress,_token,studentId);});
        return detail;
    }

    public Task SelectRosterTableAsync(string? tableId)
    {
        if(_previewPath is null||string.IsNullOrWhiteSpace(tableId))return Task.CompletedTask;
        return PreviewRosterAsync(_previewPath,tableId);
    }

    public Task PreviewRosterAsync(string path,string? tableId=null)
    {
        if (!CanWriteAcademics || _sessionAddress is null || _token is null || SelectedDepartmentId is not Guid dept)
        { StatusMessage = "حدد القسم قبل رفع الملف."; return Task.CompletedTask; }
        return RunAsync(async () =>
        {
            ClearPreview();
            var result = await ServerClient.PreviewAsync(_sessionAddress,_token,dept,path,tableId);
            _previewPath = path;
            Preview = result;
            StatusMessage = result.BlockedReason ?? $"تم الفحص: {result.Ready} طالب جديد، {result.AnnualReady} سجل سنوي جاهز، {result.NeedsReview} حالة مستبعدة.";
        });
    }

    public Task CommitRosterAsync()
    {
        if (!CanCommit || _sessionAddress is null || _token is null || SelectedDepartmentId is not Guid dept || Preview is null || _previewPath is null)
            return Task.CompletedTask;
        return RunAsync(async () =>
        {
            var result = await ServerClient.ImportAsync(_sessionAddress,_token,dept,_previewPath,Preview.Token,Preview.SelectedTableId);
            ClearPreview();
            await LoadAcademicCoreAsync();
            AnnualSearchResults.Clear(); AnnualSearchMessage="أعد البحث لعرض أحدث السجلات.";
            StatusMessage = $"تم حفظ {result.Imported} طالب جديد و{result.AnnualSaved} سجل سنوي. الحالات المستبعدة: {result.Skipped}.";
        });
    }

    private void ClearPreview()
    {
        _previewPath = null;
        Preview = null;
        Notify(nameof(CanCommit));
    }

    private async Task RunAsync(Func<Task> action)
    {
        if (IsBusy) return;
        IsBusy = true;
        StatusMessage = "جاري المعالجة...";
        try
        {
            await action();
            if (StatusMessage == "جاري المعالجة...") StatusMessage = "";
        }
        catch (ApiException ex)
        {
            if (ex.StatusCode == HttpStatusCode.Unauthorized && IsSignedIn) ClearSession();
            StatusMessage = ex.Message;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            StatusMessage = "تعذر قراءة الملف المحلي أو تجاوز حجمه الحد المسموح.";
        }
        catch (Exception ex) when (ex is HttpRequestException or JsonException or TaskCanceledException or NotSupportedException)
        {
            StatusMessage = "تعذر الاتصال بالخادم. تحقق من عنوانه وشهادة HTTPS وأعد المحاولة.";
        }
        finally { IsBusy = false; }
    }

    private string TranslateRoles(IEnumerable<string> roles) =>
        string.Join("، ", roles.Select(role => Roles.FirstOrDefault(x => x.Value == role)?.Label ?? role));

    private void ClearSession()
    {
        _sessionAddress = null;
        _token = null;
        _profile = null;
        Users.Clear(); Branches.Clear(); Departments.Clear(); Students.Clear();
        AnnualSearchResults.Clear(); AnnualQuery=""; AnnualSearchMessage="أدخل اسم الطالب أو رقمه الجامعي.";
        SelectedBranchId = null; SelectedDepartmentId = null; Dashboard = new(0,0,0,Array.Empty<BranchSummary>()); ClearPreview();
        NotifySession();
    }

    private void NotifySession()
    {
        foreach (var name in new[] { nameof(IsSignedIn), nameof(IsSignedOut), nameof(IsAdmin), nameof(CanWriteAcademics),
            nameof(DisplayName), nameof(UserName), nameof(RoleLabel) }) Notify(name);
    }

    private bool Set<T>(ref T field, T value, [CallerMemberName] string? name = null)
    {
        if (EqualityComparer<T>.Default.Equals(field, value)) return false;
        field = value;
        Notify(name);
        return true;
    }

    private void Notify(string? name) => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
}
