using System.Windows;

namespace RegionManager.App;

public partial class StartupNotice : Window
{
    private readonly Action openDashboard;
    public StartupNotice(Action openDashboard)
    {
        this.openDashboard = openDashboard;
        InitializeComponent();
    }

    private void OpenDashboard(object sender, RoutedEventArgs e) { openDashboard(); Close(); }
    private void Dismiss(object sender, RoutedEventArgs e) => Close();
}
