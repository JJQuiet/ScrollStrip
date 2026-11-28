using System.Windows;
using System.Windows.Threading;

namespace ScrollStrip;

public partial class ShapeWindow : Window
{
    private readonly AppSettings _settings;
    private ShapeLearning Learning => _settings.ShapeLearning;
    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromMilliseconds(120) };

    public ShapeWindow(AppSettings settings)
    {
        InitializeComponent();
        _settings = settings;
        Learning.OpenStudio();
        _timer.Tick += (_, _) => Refresh();
        Closed += (_, _) => { _timer.Stop(); Learning.CloseStudio(); };
        Refresh();
        _timer.Start();
    }

    private void Refresh()
    {
        Sensor.Text = Learning.Sensor;
        Progress.Text = Learning.Status;
        Prediction.Text = Learning.Trial;
        Profiles.ItemsSource = _settings.ShapeProfiles;
        Record.IsEnabled = !Learning.Recording;
        Stop.IsEnabled = Learning.Recording;
        Pose.IsEnabled = ActionBox.IsEnabled = !Learning.Recording;
    }

    private void Start(object sender, RoutedEventArgs e)
    {
        if (string.IsNullOrWhiteSpace(Pose.Text)) { Pose.Focus(); return; }
        Learning.Begin(Pose.Text, (ShapeAction)ActionBox.SelectedIndex);
        Refresh();
    }
    private void Cancel(object sender, RoutedEventArgs e) { Learning.Cancel(); Refresh(); }
    private void Done(object sender, RoutedEventArgs e) => Close();
    private void Remove(object sender, RoutedEventArgs e)
    {
        if (Profiles.SelectedItem is not ShapeProfile selected) return;
        _settings.ShapeProfiles = _settings.ShapeProfiles.Where(p => !ReferenceEquals(p, selected)).ToArray();
        if (!_settings.Save())
            System.Windows.MessageBox.Show(this, "本次已移除，但设置文件写入失败。", "录入与试滑");
        Refresh();
    }
}
