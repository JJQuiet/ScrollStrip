using System.Runtime.InteropServices;
using static ScrollStrip.NativeMethods;

namespace ScrollStrip;

/// <summary>
/// Hidden message-only window that receives precision touchpad raw input
/// and fires ContactsReceived with parsed finger contacts.
/// </summary>
public sealed class TouchpadListener : IDisposable
{
    public event Action<List<TouchContact>, int, string, bool>? ContactsReceived;
    public Func<bool>? ReadShape { get; set; }

    private IntPtr _hwnd;
    private WndProcDelegate? _wndProcDelegate;
    private readonly Dictionary<IntPtr, HidContactParser> _parsers = new();

    public void Start()
    {
        var hInstance = GetModuleHandle(null);
        var className = "ScrollStripMsgWnd_" + Guid.NewGuid().ToString("N")[..8];

        _wndProcDelegate = WndProc;

        var wc = new WNDCLASSEX
        {
            cbSize = (uint)Marshal.SizeOf<WNDCLASSEX>(),
            lpfnWndProc = _wndProcDelegate,
            hInstance = hInstance,
            lpszClassName = className,
        };
        RegisterClassEx(ref wc);

        _hwnd = CreateWindowEx(0, className, "", 0,
            0, 0, 0, 0, HWND_MESSAGE, IntPtr.Zero, hInstance, IntPtr.Zero);

        if (_hwnd == IntPtr.Zero)
            throw new InvalidOperationException($"CreateWindowEx failed: {Marshal.GetLastWin32Error()}");

        var rid = new RAWINPUTDEVICE[]
        {
            new()
            {
                usUsagePage = 0x000D,
                usUsage     = 0x0005,
                dwFlags     = RIDEV_INPUTSINK | RIDEV_DEVNOTIFY,
                hwndTarget  = _hwnd,
            }
        };

        if (!RegisterRawInputDevices(rid, (uint)rid.Length, (uint)Marshal.SizeOf<RAWINPUTDEVICE>()))
            throw new InvalidOperationException($"RegisterRawInputDevices failed: {Marshal.GetLastWin32Error()}");

        // Created on WPF's dispatcher thread, which also owns the calibration UI.
    }

    private IntPtr WndProc(IntPtr hwnd, uint msg, IntPtr wParam, IntPtr lParam)
    {
        if (msg == WM_INPUT) HandleRawInput(lParam);
        if (msg == WM_INPUT_DEVICE_CHANGE)
        {
            if (_parsers.Remove(lParam, out var removed)) removed.Dispose();
            return IntPtr.Zero;
        }
        return DefWindowProc(hwnd, msg, wParam, lParam);
    }

    private unsafe void HandleRawInput(IntPtr lParam)
    {
        uint size = 0;
        uint headerSize = (uint)Marshal.SizeOf<RAWINPUTHEADER>();
        GetRawInputData(lParam, RID_INPUT, IntPtr.Zero, ref size, headerSize);
        if (size == 0) return;

        byte[] buf = new byte[size];
        fixed (byte* p = buf)
        {
            uint read = GetRawInputData(lParam, RID_INPUT, (IntPtr)p, ref size, headerSize);
            if (read != size || read < headerSize + 8) return;

            var header = Marshal.PtrToStructure<RAWINPUTHEADER>((IntPtr)p);
            if (header.dwType != RIM_TYPEHID) return;

            int rawhidOffset = (int)headerSize;
            uint dwSizeHid = (uint)Marshal.ReadInt32((IntPtr)p, rawhidOffset);
            uint dwCount   = (uint)Marshal.ReadInt32((IntPtr)p, rawhidOffset + 4);
            if (dwCount == 0 || dwSizeHid == 0) return;

            int dataOffset = rawhidOffset + 8;
            if ((ulong)dwSizeHid * dwCount > size - (uint)dataOffset) return;

            byte[] report = new byte[dwSizeHid];
            var parser = GetOrCreateParser(header.hDevice);
            if (parser == null) return;

            for (uint i = 0; i < dwCount; i++)
            {
                Marshal.Copy((IntPtr)(p + dataOffset + i * dwSizeHid), report, 0, report.Length);
                int contactCount = parser.GetContactCount(report);
                var contacts = parser.Parse(report, ReadShape?.Invoke() == true);
                if (contacts.Count > 0 || contactCount >= 0)
                    ContactsReceived?.Invoke(contacts, contactCount, parser.DeviceKey, parser.SupportsShape);
            }
        }
    }

    private HidContactParser? GetOrCreateParser(IntPtr hDevice)
    {
        if (hDevice == IntPtr.Zero) return null;

        if (_parsers.TryGetValue(hDevice, out var existing) && existing.IsValid)
            return existing;

        var parser = new HidContactParser();
        if (!parser.Init(hDevice))
        {
            parser.Dispose();
            return null;
        }

        _parsers[hDevice] = parser;
        return parser;
    }

    public void Dispose()
    {
        if (_hwnd != IntPtr.Zero)
        {
            DestroyWindow(_hwnd);
            _hwnd = IntPtr.Zero;
        }
        foreach (var p in _parsers.Values) p.Dispose();
        _parsers.Clear();
        _wndProcDelegate = null;
    }
}
