using System.ComponentModel;
using System.IO;
using System.Runtime.CompilerServices;
using System.Text.Json;
using Microsoft.Win32;

namespace ScrollStrip;

public class AppSettings : INotifyPropertyChanged, System.Text.Json.Serialization.IJsonOnDeserializing, System.Text.Json.Serialization.IJsonOnDeserialized
{
    private static readonly string SettingsPath = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
        "ScrollStrip", "settings.json");

    private bool _loading;
    void System.Text.Json.Serialization.IJsonOnDeserializing.OnDeserializing() => _loading = true;
    void System.Text.Json.Serialization.IJsonOnDeserialized.OnDeserialized() => _loading = false;
    private bool _shapeMode;
    public bool ShapeMode { get => _shapeMode; set => Set(ref _shapeMode, value); }
    public ShapeProfile[] ShapeProfiles { get; set; } = [];
    [System.Text.Json.Serialization.JsonIgnore]
    public ShapeLearning ShapeLearning { get; } = new();
    private bool _wholePad = true;
    private int _angleDegrees = 35;
    private int _pointerTopHeight = 88;
    private int _pointerBottomHeight = 24;
    public bool WholePad
    {
        get => _wholePad;
        set
        {
            if (value == _wholePad) return;
            Set(ref _wholePad, value);
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(EdgeOnly)));
        }
    }

    [System.Text.Json.Serialization.JsonIgnore]
    public bool EdgeOnly
    {
        get => !WholePad;
        set { if (value) WholePad = false; }
    }
    public int AngleDegrees { get => _angleDegrees; set => Set(ref _angleDegrees, Math.Clamp(value, 5, 60)); }

    public int PointerTopHeight { get => _pointerTopHeight; set => Set(ref _pointerTopHeight, Math.Clamp(value, 0, 200)); }
    public int PointerBottomHeight { get => _pointerBottomHeight; set => Set(ref _pointerBottomHeight, Math.Clamp(value, 0, 200)); }

    private bool _edgeScrollEnabled = true;
    private bool _leftEdgeEnabled = true;
    private bool _rightEdgeEnabled = true;
    private int _rightEdgeWidthPct = 10;
    private bool _topEdgeEnabled = true;
    private int _topEdgeHeightPct = 10;
    private bool _bottomEdgeEnabled = false;
    private int _bottomEdgeHeightPct = 10;
    private double _topJitterTolerancePct = 0.15;
    private double _topActivationDistancePct = 0.0;
    private double _topScrollSpeedMultiplier = 3.0;
    private double _verticalScrollSpeedMultiplier = 1.5;
    private double _horizontalScrollSpeedMultiplier = 1.5;
    private bool _lockCursorDuringScroll = true;
    private bool _runAtStartup = false;
    private bool _invertVerticalScroll = false;
    private bool _invertHorizontalScroll = false;
    private bool _inertiaEnabled = true;
    private int _inertiaStrength = 5;

    public bool EdgeScrollEnabled                  { get => _edgeScrollEnabled;                set => Set(ref _edgeScrollEnabled, value); }
    public bool LeftEdgeEnabled { get => _leftEdgeEnabled; set => Set(ref _leftEdgeEnabled, value); }
    public bool RightEdgeEnabled                   { get => _rightEdgeEnabled;                 set => Set(ref _rightEdgeEnabled, value); }
    public int  RightEdgeWidthPct                  { get => _rightEdgeWidthPct;                set => Set(ref _rightEdgeWidthPct, Math.Clamp(value, 5, 30)); }
    public bool TopEdgeEnabled { get => _topEdgeEnabled; set => Set(ref _topEdgeEnabled, value); }
    public int TopEdgeHeightPct { get => _topEdgeHeightPct; set => Set(ref _topEdgeHeightPct, Math.Clamp(value, 5, 30)); }
    public bool BottomEdgeEnabled                  { get => _bottomEdgeEnabled;                set => Set(ref _bottomEdgeEnabled, value); }
    public int  BottomEdgeHeightPct                { get => _bottomEdgeHeightPct;              set => Set(ref _bottomEdgeHeightPct, Math.Clamp(value, 5, 30)); }
    public double TopJitterTolerancePct { get => _topJitterTolerancePct; set => Set(ref _topJitterTolerancePct, Math.Clamp(value, 0.0, 1.0)); }
    public double TopActivationDistancePct { get => _topActivationDistancePct; set => Set(ref _topActivationDistancePct, Math.Clamp(value, 0.0, 3.0)); }
    public double TopScrollSpeedMultiplier { get => _topScrollSpeedMultiplier; set => Set(ref _topScrollSpeedMultiplier, Math.Clamp(value, 0.5, 10.0)); }
    public double VerticalScrollSpeedMultiplier    { get => _verticalScrollSpeedMultiplier;    set => Set(ref _verticalScrollSpeedMultiplier, Math.Clamp(value, 0.5, 5.0)); }
    public double HorizontalScrollSpeedMultiplier  { get => _horizontalScrollSpeedMultiplier;  set => Set(ref _horizontalScrollSpeedMultiplier, Math.Clamp(value, 0.5, 5.0)); }
    public bool LockCursorDuringScroll             { get => _lockCursorDuringScroll;           set => Set(ref _lockCursorDuringScroll, value); }
    public bool RunAtStartup                       { get => _runAtStartup;                     set { Set(ref _runAtStartup, value); if (!_loading) ApplyStartup(value); } }
    public bool InvertVerticalScroll               { get => _invertVerticalScroll;             set => Set(ref _invertVerticalScroll, value); }
    public bool InvertHorizontalScroll             { get => _invertHorizontalScroll;           set => Set(ref _invertHorizontalScroll, value); }
    public bool InertiaEnabled                     { get => _inertiaEnabled;                   set => Set(ref _inertiaEnabled, value); }
    public int  InertiaStrength                    { get => _inertiaStrength;                  set => Set(ref _inertiaStrength, Math.Clamp(value, 1, 10)); }

    public event PropertyChangedEventHandler? PropertyChanged;

    private void Set<T>(ref T field, T value, [CallerMemberName] string? prop = null)
    {
        if (EqualityComparer<T>.Default.Equals(field, value)) return;
        field = value;
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(prop));
        if (!_loading) Save();
    }

    public static AppSettings Load()
    {
        try
        {
            if (File.Exists(SettingsPath))
            {
                var json = File.ReadAllText(SettingsPath);
                return JsonSerializer.Deserialize<AppSettings>(json) ?? new AppSettings();
            }
        }
        catch { }
        return new AppSettings();
    }

    public bool Save()
    {
        string temporary = SettingsPath + ".tmp";
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(SettingsPath)!);
            File.WriteAllText(temporary, JsonSerializer.Serialize(this, new JsonSerializerOptions { WriteIndented = true }));
            File.Move(temporary, SettingsPath, overwrite: true);
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Text.Json.JsonException)
        {
            return false;
        }
    }

    private static void ApplyStartup(bool enable)
    {
        const string keyPath = @"SOFTWARE\Microsoft\Windows\CurrentVersion\Run";
        const string valueName = "ScrollStrip";
        using var key = Registry.CurrentUser.OpenSubKey(keyPath, writable: true);
        if (key == null) return;
        if (enable)
            key.SetValue(valueName, $"\"{Environment.ProcessPath}\"");
        else
            key.DeleteValue(valueName, throwOnMissingValue: false);
    }
}
