using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using Point = System.Windows.Point;

namespace ScrollStrip;

internal sealed class RecordingWindow : Window
{
    private readonly ZoneEditor _map;
    private readonly char _kind;
    private readonly TextBlock _status = new();
    private int _samples;
    internal string Layout => _map.RecordedLayout!;

    internal RecordingWindow(string layout, char kind)
    {
        _kind = kind;
        Title = kind == PadZones.Vertical ? "录入竖向滚动区" : "录入移动光标区";
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        ResizeMode = ResizeMode.NoResize;
        SizeToContent = SizeToContent.WidthAndHeight;
        var panel = new StackPanel { Margin = new Thickness(16) };
        panel.Children.Add(new TextBlock { Text = "像平时一样落指、滑动、抬手。每次只记起手位置附近的 3 × 3 格。\n换几个常用落点重复录入，按 Enter 保存，Esc 取消。", Margin = new Thickness(0,0,0,10) });
        _map = new ZoneEditor { Width = 400, Height = 240, RecordedLayout = layout, IsHitTestVisible = false };
        panel.Children.Add(_map);
        panel.Children.Add(_status);
        _status.Text = "等待落指";
        Content = panel;
        PreviewKeyDown += (_, e) =>
        {
            if (e.Key == Key.Escape) DialogResult = false;
            else if (e.Key == Key.Enter && _samples > 0) DialogResult = true;
        };
    }

    internal void Observe(TouchContact? contact, bool fresh)
    {
        Point? finger = null;
        if (contact != null && double.IsFinite(contact.NormX) && double.IsFinite(contact.NormY))
        {
            finger = new Point(contact.NormX, contact.NormY);
            if (fresh)
            {
                int x = PadZones.Cell(contact.NormX, PadZones.Columns);
                int y = PadZones.Cell(contact.NormY, PadZones.Rows);
                _map.RecordedLayout = PadZones.Fill(Layout, Math.Max(0,x-1), Math.Max(0,y-1),
                    Math.Min(PadZones.Columns-1,x+1), Math.Min(PadZones.Rows-1,y+1), _kind);
                _status.Text = $"已录入 {++_samples} 次起手";
            }
        }
        _map.Finger = finger;
        _map.InvalidateVisual();
    }
}
