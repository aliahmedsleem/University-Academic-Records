using System.Windows;
using System.Windows.Controls.Primitives;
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

    private void AdaptiveColumns_SizeChanged(object sender, SizeChangedEventArgs e)
    {
        if (sender is UniformGrid panel && e.NewSize.Width > 0)
        {
            var columns = panel == AccountCards && e.NewSize.Width >= 900 ? 3 : e.NewSize.Width >= 620 ? 2 : 1;
            if (panel.Columns != columns) panel.Columns = columns;
        }
    }

    private void WorkspaceContent_SizeChanged(object sender, SizeChangedEventArgs e)
    {
        // The table grows with the workspace; the page remains scrollable when the form is open.
        if (UserGrid is not null && e.NewSize.Height > 0)
            UserGrid.Height = Math.Clamp(e.NewSize.Height - 235, 220, 720);
    }

    private async void LoginClick(object sender, RoutedEventArgs e)
    {
        if (!_model.IsIdle) return;
        var password = LoginPassword.Password;
        LoginPassword.Clear();
        await _model.SignInAsync(LoginName.Text, password);
        if (_model.IsSignedIn)
        {
            HomeNav.IsChecked = true;
            UserFormToggle.IsChecked = false;
        }
    }

    private async void CheckClick(object sender, RoutedEventArgs e) =>
        await _model.CheckConnectionAsync();

    private void LogoutClick(object sender, RoutedEventArgs e)
    {
        _model.SignOut();
        HomeNav.IsChecked = true;
        UserFormToggle.IsChecked = false;
        LoginPassword.Clear();
        NewPassword.Clear();
        NewUserName.Clear();
        NewDisplayName.Clear();
        NewRole.SelectedIndex = 3;
    }

    private async void RefreshDashboardClick(object sender, RoutedEventArgs e) => await _model.RefreshDashboardAsync();

    private async void AssignBranchClick(object sender, RoutedEventArgs e) =>
        await _model.AssignUserBranchAsync(UserGrid.SelectedItem as UserRow, AssignBranchPicker.SelectedValue is Guid id ? id : null);

    private async void RefreshUsersClick(object sender, RoutedEventArgs e) =>
        await _model.LoadUsersAsync();

    private async void CreateUserClick(object sender, RoutedEventArgs e)
    {
        if (!_model.IsIdle) return;
        var password = NewPassword.Password;
        NewPassword.Clear();
        if (await _model.CreateUserAsync(NewUserName.Text, NewDisplayName.Text, password, NewRole.SelectedValue as string, NewUserBranch.SelectedValue is Guid branch ? branch : null))
        {
            NewUserName.Clear();
            NewDisplayName.Clear();
            NewRole.SelectedIndex = 3;
            UserFormToggle.IsChecked = false;
        }
    }
}
