using System.Windows;
using UARMS.Desktop.ViewModels;

namespace UARMS.Desktop;

public partial class MainWindow : Window
{
    public MainWindow()
    {
        InitializeComponent();
        DataContext = new ConnectionViewModel();
    }
}
