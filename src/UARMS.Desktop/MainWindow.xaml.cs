using System.Windows;
using UARMS.Desktop.ViewModels;

namespace UARMS.Desktop;

public partial class MainWindow : Window
{
    private readonly ConnectionViewModel _model = new();

    public MainWindow()
    {
        InitializeComponent();
        DataContext = _model;
    }

    private async void LoginClick(object sender, RoutedEventArgs e)
    {
        if (!_model.IsIdle) return;
        var password = LoginPassword.Password;
        LoginPassword.Clear();
        await _model.SignInAsync(LoginName.Text, password);
        if (_model.IsSignedIn) WorkspaceTabs.SelectedIndex = 0;
    }

    private async void CheckClick(object sender, RoutedEventArgs e) =>
        await _model.CheckConnectionAsync();

    private void LogoutClick(object sender, RoutedEventArgs e)
    {
        _model.SignOut();
        LoginPassword.Clear();
        NewPassword.Clear();
        NewUserName.Clear();
        NewDisplayName.Clear();
        NewRole.SelectedIndex = 3;
    }

    private async void RefreshUsersClick(object sender, RoutedEventArgs e) =>
        await _model.LoadUsersAsync();

    private async void CreateUserClick(object sender, RoutedEventArgs e)
    {
        if (!_model.IsIdle) return;
        var password = NewPassword.Password;
        NewPassword.Clear();
        if (await _model.CreateUserAsync(NewUserName.Text, NewDisplayName.Text, password, NewRole.SelectedValue as string))
        {
            NewUserName.Clear();
            NewDisplayName.Clear();
            NewRole.SelectedIndex = 3;
        }
    }
}
