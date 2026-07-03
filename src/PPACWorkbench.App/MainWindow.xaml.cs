using System.Windows;
using PPACWorkbench.App.ViewModels;

namespace PPACWorkbench.App;

public partial class MainWindow : Window
{
    public MainWindow()
    {
        InitializeComponent();
        DataContext = new MainWindowViewModel();
    }
}
