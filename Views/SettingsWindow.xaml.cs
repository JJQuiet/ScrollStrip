using System.Windows;

namespace ScrollStrip;

public partial class SettingsWindow : Window
{
    public SettingsWindow(AppSettings settings)
    {
        InitializeComponent();
        settings.EnsureZoneMap();
        DataContext = settings;
        MouseEnter += (_, _) => settings.EditingMap = true;
        MouseLeave += (_, _) => settings.EditingMap = IsMouseCaptureWithin;
        LostMouseCapture += (_, _) => settings.EditingMap = IsMouseOver;
        IsVisibleChanged += (_, _) => settings.EditingMap = IsVisible && IsMouseOver;
    }
    private void SelectPaint(object sender, RoutedEventArgs e)
    {
        if (Map != null && sender is System.Windows.Controls.RadioButton { Tag: string tag })
            Map.PaintKind = tag[0];
    }
    private void UndoZone(object sender, RoutedEventArgs e) => Map.Undo();
    protected override void OnClosing(System.ComponentModel.CancelEventArgs e)
    {
        e.Cancel = true;
        Hide();
    }
}
