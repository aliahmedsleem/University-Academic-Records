using System.Windows;
using System.Windows.Controls;
using Microsoft.Win32;
using UARMS.Desktop.ViewModels;

namespace UARMS.Desktop;

public partial class AcademicWorkspace : UserControl
{
    public AcademicWorkspace() => InitializeComponent();
    private ConnectionViewModel? Model => DataContext as ConnectionViewModel;

    private async void BranchChanged(object sender, SelectionChangedEventArgs e)
    {
        if (Model is { IsIdle: true, IsSignedIn: true } vm)
            await vm.SelectBranchAsync(BranchPicker.SelectedValue is Guid id ? id : null);
    }
    private async void DepartmentChanged(object sender, SelectionChangedEventArgs e)
    {
        if (Model is { IsIdle: true, IsSignedIn: true } vm)
            await vm.SelectDepartmentAsync(DepartmentPicker.SelectedValue is Guid id ? id : null);
    }
    private async void CreateBranchClick(object sender, RoutedEventArgs e)
    {
        if (Model is not { IsIdle: true } vm) return;
        await vm.CreateBranchAsync(BranchName.Text);
    }
    private async void CreateDepartmentClick(object sender, RoutedEventArgs e)
    {
        if (Model is not { IsIdle: true } vm) return;
        await vm.CreateDepartmentAsync(DepartmentName.Text);
    }
    private async void PreviewClick(object sender, RoutedEventArgs e)
    {
        if (Model is not { IsIdle: true } vm) return;
        if (vm.SelectedDepartmentId is null)
        {
            MessageBox.Show("حدد القسم أولاً.", "رفع الطلبة", MessageBoxButton.OK, MessageBoxImage.Information); return;
        }
        var dialog = new OpenFileDialog { Filter = "Excel (*.xls;*.xlsx;*.xlsm)|*.xls;*.xlsx;*.xlsm", Multiselect = false };
        if (dialog.ShowDialog() == true) await vm.PreviewRosterAsync(dialog.FileName);
    }
    private async void SelectTableClick(object sender,RoutedEventArgs e)
    {
        if(Model is { IsIdle:true } vm && RosterTablePicker.SelectedValue is string id) await vm.SelectRosterTableAsync(id);
    }
    private async void CommitClick(object sender, RoutedEventArgs e)
    {
        if (Model is not { CanCommit: true, Preview: not null } vm) return;
        var p = vm.Preview;
        var answer = MessageBox.Show($"حفظ {p.Ready} طالب جديد و{p.AnnualReady} سجل سنوي في {p.BranchName} / {p.DepartmentName}؟\nراجع مطابقة الأسماء والأرقام قبل التأكيد. لن تستبدل السجلات الموجودة.\nلن تحفظ {p.NeedsReview} حالة مستبعدة.",
            "حفظ الطلبة والسجلات السنوية", MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No,
            MessageBoxOptions.RightAlign | MessageBoxOptions.RtlReading);
        if (answer == MessageBoxResult.Yes) await vm.CommitRosterAsync();
    }
}
