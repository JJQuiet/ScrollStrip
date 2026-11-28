namespace ScrollStrip;

public partial class SettingsWindow : System.Windows.Window
{
    public SettingsWindow(AppSettings settings)
    {
        InitializeComponent();
        DataContext = settings;
    }

    private void OpenShapes(object sender, System.Windows.RoutedEventArgs e)
    {
        if (DataContext is AppSettings settings) new ShapeWindow(settings) { Owner = this }.ShowDialog();
    }

    protected override void OnClosing(System.ComponentModel.CancelEventArgs e)
    {
        e.Cancel = true;
        Hide();
    }
}
