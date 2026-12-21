using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Windows.Input;
using UARMS.Desktop.Services;

namespace UARMS.Desktop.ViewModels;

public sealed class ConnectionViewModel : INotifyPropertyChanged
{
    private string _serverAddress = "https://localhost:7243";
    private string _statusMessage = "لم يتم فحص الاتصال بعد";
    private string _details = "";
    private readonly AsyncCommand _checkCommand;

    public ConnectionViewModel() => _checkCommand = new AsyncCommand(CheckAsync);

    public event PropertyChangedEventHandler? PropertyChanged;
    public ICommand CheckConnectionCommand => _checkCommand;

    public string ServerAddress
    {
        get => _serverAddress;
        set => Set(ref _serverAddress, value);
    }

    public string StatusMessage
    {
        get => _statusMessage;
        private set => Set(ref _statusMessage, value);
    }

    public string Details
    {
        get => _details;
        private set => Set(ref _details, value);
    }

    private async Task CheckAsync()
    {
        Details = "";
        if (!ServerClient.TryParseAddress(ServerAddress, out var address) || address is null)
        {
            StatusMessage = "أدخل عنوان HTTPS صحيحاً للخادم دون مسار إضافي.";
            return;
        }

        StatusMessage = "جاري فحص الاتصال...";
        try
        {
            var health = await ServerClient.CheckAsync(address);
            if (health is null || health.Status != "ok" || health.Application != "UARMS")
            {
                StatusMessage = "استجابة غير متوقعة من الخادم.";
                return;
            }
            StatusMessage = "تم الاتصال بالخادم بنجاح";
            Details = $"إصدار الخادم: {health.Version} | وقت الفحص: {DateTime.Now:HH:mm:ss}";
        }
        catch (Exception ex) when (ex is System.Net.Http.HttpRequestException or
                                    System.Text.Json.JsonException or TaskCanceledException or
                                    NotSupportedException)
        {
            StatusMessage = "تعذر الاتصال بالخادم";
            Details = "تحقق من تشغيل الخادم وعنوانه وشهادة HTTPS الموثوقة ثم أعد المحاولة.";
        }
    }

    private void Set(ref string field, string value, [CallerMemberName] string? name = null)
    {
        if (field == value) return;
        field = value;
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
    }

    private sealed class AsyncCommand(Func<Task> execute) : ICommand
    {
        private bool _busy;
        public event EventHandler? CanExecuteChanged;
        public bool CanExecute(object? parameter) => !_busy;

        public async void Execute(object? parameter)
        {
            if (_busy) return;
            _busy = true;
            CanExecuteChanged?.Invoke(this, EventArgs.Empty);
            try { await execute(); }
            finally
            {
                _busy = false;
                CanExecuteChanged?.Invoke(this, EventArgs.Empty);
            }
        }
    }
}
