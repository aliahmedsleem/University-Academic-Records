using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using UARMS.Contracts;
using UARMS.Desktop.ViewModels;

namespace UARMS.Desktop;

public partial class AnnualWorkspace : UserControl
{
    public AnnualWorkspace()=>InitializeComponent();
    private ConnectionViewModel? Model=>DataContext as ConnectionViewModel;
    private async void SearchClick(object sender,RoutedEventArgs e)
    {
        if(Model is { IsIdle:true } vm)await vm.SearchAnnualStudentsAsync();
    }
    private async void SearchKeyDown(object sender,KeyEventArgs e)
    {
        if(e.Key!=Key.Enter)return;
        e.Handled=true;
        if(Model is { IsIdle:true } vm)await vm.SearchAnnualStudentsAsync();
    }
    private async void ViewClick(object sender,RoutedEventArgs e)
    {
        if(sender is not FrameworkElement {DataContext:StudentSearchRow row}||Model is not {IsIdle:true} vm)return;
        var detail=await vm.ViewAnnualRecordsAsync(row.Id);
        if(detail is null||!vm.IsSignedIn)return;
        var dialog=new AnnualRecordWindow(detail){Owner=Window.GetWindow(this)};
        dialog.ShowDialog();
    }
}
