using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Net;
using System.Net.Http;
using System.Runtime.CompilerServices;
using System.Text.Json;
using UARMS.Contracts;
using UARMS.Desktop.Services;

namespace UARMS.Desktop.ViewModels;

public sealed record RoleOption(string Value, string Label);
public sealed record UserRow(string UserName, string DisplayName, string RoleLabel);

public sealed class ConnectionViewModel : INotifyPropertyChanged
{
    private Uri? _sessionAddress;
    private string? _token;
    private UserProfile? _profile;
    private bool _isBusy;
    private string _statusMessage = "";
    private string _serverAddress = "https://localhost:7243";

    public event PropertyChangedEventHandler? PropertyChanged;
    public ObservableCollection<UserRow> Users { get; } = new();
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
        private set { if (Set(ref _isBusy, value)) Notify(nameof(IsIdle)); }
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
            _sessionAddress = address;
            _token = token.AccessToken;
            _profile = profile;
            NotifySession();
            StatusMessage = "";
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

    public async Task<bool> CreateUserAsync(string name, string displayName, string password, string? role)
    {
        if (!IsAdmin || _token is null || _sessionAddress is null || role is null) return false;
        if (name.Trim().Length is < 3 or > 64 || displayName.Trim().Length is < 2 or > 120 ||
            password.Length is < 12 or > 128)
        {
            StatusMessage = "تحقق من الاسم وكلمة المرور (12 حرفاً على الأقل).";
            return false;
        }
        bool created = false;
        await RunAsync(async () =>
        {
            await ServerClient.CreateUserAsync(_sessionAddress, _token,
                new CreateUserRequest(name.Trim(), displayName.Trim(), password, role));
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
            Users.Add(new UserRow(account.UserName, account.DisplayName, TranslateRoles(account.Roles)));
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
        Users.Clear();
        NotifySession();
    }

    private void NotifySession()
    {
        foreach (var name in new[] { nameof(IsSignedIn), nameof(IsSignedOut), nameof(IsAdmin),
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
