using System.Windows;

namespace ScrollStrip;

public partial class SettingsWindow : Window
{
    private RecordingWindow? _recorder;
    private bool _down;
    internal void Observe(List<TouchContact> contacts, int count)
    {
        var active = contacts.Where(c => c.TipDown).ToArray();
        bool fresh = !_down;
        _down = active.Length > 0 || count > 0;
        var point = active.Length == 1 && count <= 1 ? active[0] : null;
        _recorder?.Observe(point, fresh);
    }

    private void Record(object sender, RoutedEventArgs e)
    {
        var settings = (AppSettings)DataContext;
        var dialog = new RecordingWindow(settings.ZoneMap!, Map.PaintKind) { Owner = this };
        _recorder = dialog;
        settings.EditingMap = true;
        try
        {
            if (dialog.ShowDialog() == true) Map.ApplyRecording(dialog.Layout);
        }
        finally
        {
            _recorder = null;
            settings.EditingMap = IsVisible && IsMouseOver;
        }
    }

    public SettingsWindow(AppSettings settings)
    {
        InitializeComponent();
        settings.EnsureZoneMap();
        DataContext = settings;
        MouseEnter += (_, _) => settings.EditingMap = true;
        MouseLeave += (_, _) => settings.EditingMap = _recorder != null || IsMouseCaptureWithin;
        LostMouseCapture += (_, _) => settings.EditingMap = _recorder != null || IsMouseOver;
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
