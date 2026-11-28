using Brushes = System.Windows.Media.Brushes;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using Brush = System.Windows.Media.Brush;
using Color = System.Windows.Media.Color;
using Pen = System.Windows.Media.Pen;
using Point = System.Windows.Point;

namespace ScrollStrip;

public sealed class ZoneEditor : FrameworkElement
{
    internal char PaintKind { get; set; } = PadZones.Vertical;
    private static readonly Brush PointerBrush = Paint(0xE7, 0xEA, 0xEE);
    private static readonly Brush VerticalBrush = Paint(0x80, 0xC0, 0xB5);
    private static readonly Pen GridPen = new(Paint(0xF7, 0xF9, 0xFA), 0.55);
    private readonly Stack<string> _undo = new();
    private (int X, int Y) _start, _end;
    private bool _drag;
    private string? _preview;

    private static Brush Paint(byte r, byte g, byte b)
    {
        var brush = new SolidColorBrush(Color.FromRgb(r,g,b));
        brush.Freeze();
        return brush;
    }
    private (int X,int Y) Cell(Point p) =>
        (PadZones.Cell(p.X / ActualWidth, PadZones.Columns), PadZones.Cell(p.Y / ActualHeight, PadZones.Rows));

    protected override void OnRender(DrawingContext dc)
    {
        base.OnRender(dc);
        var map = RecordedLayout ?? _preview ?? (DataContext as AppSettings)?.ZoneMap;
        if (map == null) return;
        double w = ActualWidth / PadZones.Columns, h = ActualHeight / PadZones.Rows;
        for (int y = 0; y < PadZones.Rows; y++)
        for (int x = 0; x < PadZones.Columns; x++)
        {
            Brush brush = map[y * PadZones.Columns + x] switch
            {
                PadZones.Vertical => VerticalBrush, _ => PointerBrush
            };
            dc.DrawRectangle(brush, GridPen, new Rect(x*w, y*h, w, h));
        }
        if (Finger is Point finger)
            dc.DrawEllipse(Brushes.White, new Pen(Brushes.Black, 2), new Point(finger.X * ActualWidth, finger.Y * ActualHeight), 4, 4);
    }

    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
    {
        if (DataContext is not AppSettings settings || settings.ZoneMap == null || !CaptureMouse()) return;
        _drag = true;
        _start = Cell(e.GetPosition(this));
        Preview(_start, settings.ZoneMap);
        e.Handled = true;
    }
    protected override void OnMouseMove(System.Windows.Input.MouseEventArgs e)
    {
        if (!_drag || DataContext is not AppSettings settings || settings.ZoneMap == null) return;
        var cell = Cell(e.GetPosition(this));
        if (cell != _end) Preview(cell, settings.ZoneMap);
    }
    private void Preview((int X,int Y) cell, string map)
    {
        _end = cell;
        _preview = PadZones.Fill(map, _start.X, _start.Y, cell.X, cell.Y, PaintKind);
        InvalidateVisual();
    }
    protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
    {
        if (!_drag || DataContext is not AppSettings settings || settings.ZoneMap == null) return;
        Preview(Cell(e.GetPosition(this)), settings.ZoneMap);
        if (_preview != settings.ZoneMap)
        {
            _undo.Push(settings.ZoneMap);
            settings.ZoneMap = _preview;
            Persist(settings);
        }
        ReleaseMouseCapture();
        e.Handled = true;
    }
    protected override void OnLostMouseCapture(System.Windows.Input.MouseEventArgs e)
    {
        _drag = false;
        _preview = null;
        InvalidateVisual();
        base.OnLostMouseCapture(e);
    }
    internal string? RecordedLayout { get; set; }
    internal Point? Finger { get; set; }

    internal void ApplyRecording(string layout)
    {
        if (DataContext is not AppSettings settings || settings.ZoneMap == layout) return;
        _undo.Push(settings.ZoneMap!);
        settings.ZoneMap = layout;
        Persist(settings);
        InvalidateVisual();
    }

    internal void Undo()
    {
        if (_drag || DataContext is not AppSettings settings || !_undo.TryPop(out var previous)) return;
        settings.ZoneMap = previous;
        Persist(settings);
        InvalidateVisual();
    }
    private static void Persist(AppSettings settings)
    {
        if (!settings.Save()) System.Windows.MessageBox.Show("本次划区已生效，但设置文件写入失败。", "ScrollStrip");
    }
}
