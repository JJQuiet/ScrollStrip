namespace ScrollStrip;

public enum ShapeAction { Pointer, Vertical, Horizontal }

public readonly record struct ShapeSample(double Width, double Height)
{
    [System.Text.Json.Serialization.JsonIgnore]
    public bool Valid => Width > 0 && Height > 0 && double.IsFinite(Width) && double.IsFinite(Height);
    public double Distance(ShapeSample other) =>
        Math.Sqrt(Math.Pow(Math.Log(Width / other.Width), 2) + Math.Pow(Math.Log(Height / other.Height), 2));

    public static ShapeSample Median(IReadOnlyList<ShapeSample> samples) =>
        new(Middle(samples.Select(s => s.Width)), Middle(samples.Select(s => s.Height)));

    private static double Middle(IEnumerable<double> values)
    {
        var sorted = values.Order().ToArray();
        return (sorted[(sorted.Length - 1) / 2] + sorted[sorted.Length / 2]) / 2;
    }
}

public sealed record ShapeProfile(string Name, string Device, ShapeAction Action, ShapeSample[] Samples)
{
    public override string ToString() => $"{Name}　·　{ShapeLearning.Label(Action)}";
}

public sealed class ShapeLearning
{
    public const int Repetitions = 6;
    public bool InStudio { get; private set; }
    public bool Recording => _batchName != null;
    public string Status { get; private set; } = "等待触摸板输入。";
    public string Sensor { get; private set; } = "请用一根手指在触摸板上滑动。";
    public string Trial { get; private set; } = "";
    private string? _batchName;
    private string? _batchDevice;
    private ShapeAction _batchAction;
    private readonly List<ShapeSample> _batch = [];
    private readonly Queue<ShapeSample> _recent = new(5);
    private TouchContact? _start;
    private string? _device;
    private ShapeSample? _observed;
    private bool _blocked;
    private bool _resumeAfterLift;
    private ShapeAction? _decision;

    public static string Label(ShapeAction action) => action switch
    {
        ShapeAction.Vertical => "竖向滚动", ShapeAction.Horizontal => "横向滚动", _ => "移动光标"
    };

    public void OpenStudio()
    {
        InStudio = true;
        _resumeAfterLift = true;
        Trial = "";
        Status = "先选择动作，录入一组自然滑动。已有样本时可直接试滑。";
    }

    public void CloseStudio()
    {
        Cancel();
        InStudio = false;
        ResetStroke();
        _resumeAfterLift = _touchDown;
    }

    public void Begin(string name, ShapeAction action)
    {
        Cancel();
        _batchName = name.Trim();
        _batchAction = action;
        ResetStroke();
        _resumeAfterLift = _touchDown;
        Trial = "";
        Status = $"正在录入「{_batchName}」　0/{Repetitions}，每次滑动后请抬手。";
    }

    public void Cancel()
    {
        _batchName = null;
        _batchDevice = null;
        _batch.Clear();
        Status = "试滑可预览识别结果。";
    }

    // null means keep observing. The same early-motion sample is used for enrollment and inference.
    private bool _touchDown;
    public ShapeAction? Observe(List<TouchContact> contacts, int count, string device, bool supported, AppSettings settings)
    {
        var down = contacts.Where(c => c.TipDown).ToArray();
        if (down.Length == 0)
        {
            if (_device != null && device != _device) return null;
            if (Recording && !_blocked && _observed.HasValue) CompleteStroke(settings);
            ResetStroke();
            _touchDown = false;
            _resumeAfterLift = false;
            return null;
        }
        _touchDown = true;
        if (_resumeAfterLift) return ShapeAction.Pointer;
        if (_device != null && _device != device) _blocked = true;
        _device = device;
        if (count > 1 || down.Length != 1 || !down[0].Confident) _blocked = true;
        if (_blocked) return ShapeAction.Pointer;
        var c = down[0];
        if (InStudio)
            Sensor = !supported ? "当前设备没有同时报告接触宽和高，无法录入形状。" :
                device.Length == 0 ? "无法取得触摸板标识，无法保存此设备的录入。" :
                c.Width == 0 || c.Height == 0 ? "设备声明了宽和高，等待有效读数。" :
                $"当前接触宽 {c.Width}，高 {c.Height}（设备原始单位）";
        if (!supported || device.Length == 0) return ShapeAction.Pointer;
        if (_start != null && c.ContactId != _start.ContactId) { _blocked = true; return ShapeAction.Pointer; }
        _start ??= c;
        if (_decision.HasValue) return _decision;
        if (c.Width == 0 || c.Height == 0) return null;
        if (_recent.Count == 5) _recent.Dequeue();
        _recent.Enqueue(new(c.Width, c.Height));
        double dx = (c.NormX - _start.NormX) * c.WidthToHeight, dy = c.NormY - _start.NormY;
        if (_recent.Count < 3 || dx*dx + dy*dy < 0.0001) return null;
        _observed = ShapeSample.Median(_recent.ToArray());
        _decision = Classify(settings.ShapeProfiles, device, _observed.Value, out string reason);
        if (InStudio) Trial = reason;
        return _decision;
    }

    private void ResetStroke()
    {
        _start = null;
        _device = null;
        _observed = null;
        _decision = null;
        _blocked = false;
        _recent.Clear();
    }

    private void CompleteStroke(AppSettings settings)
    {
        _batchDevice ??= _device;
        if (_device != _batchDevice)
        {
            Status = "这组样本已绑定另一块触摸板。请使用同一设备，或取消后重新录入。";
            return;
        }
        _batch.Add(_observed!.Value);
        Status = $"正在录入「{_batchName}」　{_batch.Count}/{Repetitions}。";
        if (_batch.Count < Repetitions) return;
        var profile = new ShapeProfile(_batchName!, _device!, _batchAction, _batch.ToArray());
        settings.ShapeProfiles = [..settings.ShapeProfiles ?? [], profile];
        bool saved = settings.Save();
        Cancel();
        Status = saved ? $"已保存「{profile.Name}」。再自然滑几次，看下方试滑结果。"
            : $"「{profile.Name}」本次可用，设置文件写入失败。";
    }

    public static ShapeAction Classify(ShapeProfile[]? profiles, string device, ShapeSample sample, out string reason)
    {
        var scores = new List<(ShapeProfile Profile, double Score, double Radius)>();
        foreach (var p in profiles ?? [])
        {
            if (p == null || p.Device != device || p.Samples is not { Length: Repetitions } || !p.Samples.All(s => s.Valid)) continue;
            var center = ShapeSample.Median(p.Samples);
            var spread = p.Samples.Select(s => s.Distance(center)).Order().ToArray();
            scores.Add((p, sample.Distance(center), Math.Clamp(2.0 * spread[^2], 0.12, 0.65)));
        }
        if (!scores.Any(p => p.Profile.Action == ShapeAction.Pointer) || !scores.Any(p => p.Profile.Action != ShapeAction.Pointer))
        {
            reason = "移动光标 · 当前设备还需分别录入移动和滚动样本。";
            return ShapeAction.Pointer;
        }
        var best = scores.MinBy(s => s.Score);
        if (best.Score > best.Radius || scores.Any(s => s.Profile.Action != best.Profile.Action && s.Score <= best.Score * 1.4 + 0.08))
        {
            reason = "移动光标 · 接触形状不明确或不同动作的样本重叠。";
            return ShapeAction.Pointer;
        }
        reason = $"{Label(best.Profile.Action)} · 匹配「{best.Profile.Name}」";
        return best.Profile.Action;
    }
}
