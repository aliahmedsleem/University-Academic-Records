using System.Windows;
using UARMS.Contracts;

namespace UARMS.Desktop;

public partial class AnnualRecordWindow : Window
{
    public AnnualRecordWindow(StudentAnnualDetail detail)
    {
        InitializeComponent();
        DataContext=detail;
        Width=Math.Max(MinWidth,Math.Min(Width,SystemParameters.WorkArea.Width-40));
        Height=Math.Max(MinHeight,Math.Min(Height,SystemParameters.WorkArea.Height-40));
        EmptyCard.Visibility=detail.Records.Count==0?Visibility.Visible:Visibility.Collapsed;
        RecordsCard.Visibility=detail.Records.Count==0?Visibility.Collapsed:Visibility.Visible;
        RecordPicker.ItemsSource=detail.Records;
        if(detail.Records.Count>0)RecordPicker.SelectedIndex=0;
    }
    private void CloseClick(object sender,RoutedEventArgs e)=>Close();
}
