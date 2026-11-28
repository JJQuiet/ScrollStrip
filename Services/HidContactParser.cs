using System.Runtime.InteropServices;
using static ScrollStrip.NativeMethods;

namespace ScrollStrip;

public record TouchContact(int ContactId, double NormX, double NormY, bool TipDown, double WidthToHeight = 1, uint Width = 0, uint Height = 0, bool Confident = true);

/// <summary>
/// Parses precision touchpad HID reports using preparsed data obtained
/// from GetRawInputDeviceInfo(RIDI_PREPARSEDDATA) — no CreateFile needed.
/// </summary>
public sealed class HidContactParser : IDisposable
{
    private const ushort UP_GENERIC   = 0x01;
    private const ushort UP_DIGITIZER = 0x0D;
    private const ushort U_X           = 0x30;
    private const ushort U_Y           = 0x31;
    private const ushort U_TIP         = 0x42;
    private const ushort U_CONTACT_ID  = 0x51;
    private const ushort U_CONTACT_COUNT = 0x54;

    private IntPtr _preparsedData;
    private HIDP_CAPS _caps;

    // link collection → (xMax, yMax); only collections with both are finger contacts
    private readonly Dictionary<ushort, (int xMax, int yMax, double width, double height)> _fingerCollections = new();
    // link collection → button usage (tip switch)
    private readonly HashSet<ushort> _tipCollections = new();

    private readonly HashSet<ushort> _widthCollections = new(), _heightCollections = new(), _confidenceCollections = new();
    public string DeviceKey { get; private set; } = "";
    public bool SupportsShape { get; private set; }

    [DllImport("user32.dll", EntryPoint = "GetRawInputDeviceInfoW", ExactSpelling = true)]
    private static extern uint GetDeviceName(IntPtr device, uint command, IntPtr buffer, ref uint chars);

    private static unsafe string DeviceIdentity(IntPtr device)
    {
        uint chars = 0;
        GetDeviceName(device, RIDI_DEVICENAME, IntPtr.Zero, ref chars);
        if (chars == 0 || chars > 8192) return "";
        var buffer = new char[chars + 1];
        fixed (char* data = buffer)
        {
            if (GetDeviceName(device, RIDI_DEVICENAME, (IntPtr)data, ref chars) == uint.MaxValue) return "";
            var name = new string(data);
            if (name.Length == 0) return "";
            return Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(name)));
        }
    }

    public bool IsValid => _preparsedData != IntPtr.Zero;

    /// <summary>
    /// Initialize using the hDevice from RAWINPUTHEADER via RIDI_PREPARSEDDATA.
    /// This is the correct approach — no CreateFile required.
    /// </summary>
    public bool Init(IntPtr hDevice)
    {
        Free();

        uint size = 0;
        GetRawInputDeviceInfo(hDevice, RIDI_PREPARSEDDATA, IntPtr.Zero, ref size);
        if (size == 0) return false;

        _preparsedData = Marshal.AllocHGlobal((int)size);
        uint result = GetRawInputDeviceInfo(hDevice, RIDI_PREPARSEDDATA, _preparsedData, ref size);
        if (result == uint.MaxValue) { Free(); return false; }

        if (HidP_GetCaps(_preparsedData, out _caps) != HIDP_STATUS_SUCCESS)
        { Free(); return false; }

        DeviceKey = DeviceIdentity(hDevice);
        BuildCollectionMaps();
        SupportsShape = _fingerCollections.Keys.Any(k => _widthCollections.Contains(k) && _heightCollections.Contains(k));
        return _fingerCollections.Count > 0;
    }

    private void BuildCollectionMaps()
    {
        _fingerCollections.Clear();
        _tipCollections.Clear();
        _widthCollections.Clear();
        _heightCollections.Clear();
        _confidenceCollections.Clear();

        // Value caps → find which link collections have X and Y
        ushort numValueCaps = _caps.NumberInputValueCaps;
        if (numValueCaps == 0) return;

        var valueCaps = new HIDP_VALUE_CAPS[numValueCaps];
        if (HidP_GetValueCaps(HIDP_REPORT_TYPE.HidP_Input, valueCaps, ref numValueCaps, _preparsedData)
            != HIDP_STATUS_SUCCESS) return;

        foreach (var vc in valueCaps)
        {
            if (vc.LinkCollection == 0) continue; // skip root collection
            if (!_fingerCollections.TryGetValue(vc.LinkCollection, out var lim))
                lim = default;

            bool Has(ushort usage) => vc.IsRange ? usage >= vc.UsageMin && usage <= vc.UsageMax : usage == vc.UsageMin;
            if (vc.UsagePage == UP_DIGITIZER)
            {
                if (Has(0x48)) _widthCollections.Add(vc.LinkCollection);
                if (Has(0x49)) _heightCollections.Add(vc.LinkCollection);
            }
            if (vc.UsagePage == UP_GENERIC && Has(U_X))
                lim = (vc.LogicalMax, lim.yMax, AxisLength(vc), lim.height);
            if (vc.UsagePage == UP_GENERIC && Has(U_Y))
                lim = (lim.xMax, vc.LogicalMax, lim.width, AxisLength(vc));

            _fingerCollections[vc.LinkCollection] = lim;
        }

        // Remove collections missing X or Y
        foreach (var key in _fingerCollections.Keys.Where(k => {
            var l = _fingerCollections[k];
            return l.xMax == 0 || l.yMax == 0;
        }).ToList())
            _fingerCollections.Remove(key);

        // Button caps → find which collections have Tip Switch
        ushort numButtonCaps = _caps.NumberInputButtonCaps;
        if (numButtonCaps == 0) return;

        var buttonCaps = new HIDP_BUTTON_CAPS[numButtonCaps];
        if (HidP_GetButtonCaps(HIDP_REPORT_TYPE.HidP_Input, buttonCaps, ref numButtonCaps, _preparsedData)
            != HIDP_STATUS_SUCCESS) return;

        foreach (var bc in buttonCaps)
        {
            if (bc.UsagePage != UP_DIGITIZER) continue;
            bool Has(ushort usage) => bc.IsRange ? usage >= bc.UsageMin && usage <= bc.UsageMax : usage == bc.UsageMin;
            if (Has(U_TIP)) _tipCollections.Add(bc.LinkCollection);
            if (Has(0x47)) _confidenceCollections.Add(bc.LinkCollection);
        }
    }

    private static double AxisLength(HIDP_VALUE_CAPS cap)
    {
        double unit = cap.Units switch { 0x11 => 10.0, 0x13 => 25.4, _ => 0 };
        int exponent = (int)(cap.UnitsExp & 15);
        if (exponent >= 8) exponent -= 16;
        double logicalSpan = (double)cap.LogicalMax - cap.LogicalMin;
        return logicalSpan > 0 ? (cap.PhysicalMax - (double)cap.PhysicalMin) * unit
            * Math.Pow(10, exponent) * cap.LogicalMax / logicalSpan : 0;
    }

    public List<TouchContact> Parse(byte[] report, bool readShape = false)
    {
        if (!IsValid || report.Length == 0 || _fingerCollections.Count == 0) return [];

        var contacts = new List<TouchContact>();

        unsafe
        {
            fixed (byte* pReport = report)
            {
                IntPtr pRep = (IntPtr)pReport;
                uint repLen = (uint)report.Length;

                foreach (var (col, limits) in _fingerCollections)
                {
                    var xResult = HidP_GetUsageValue(HIDP_REPORT_TYPE.HidP_Input,
                        UP_GENERIC, col, U_X, out uint xVal, _preparsedData, pRep, repLen);
                    var yResult = HidP_GetUsageValue(HIDP_REPORT_TYPE.HidP_Input,
                        UP_GENERIC, col, U_Y, out uint yVal, _preparsedData, pRep, repLen);

                    if (xResult != HIDP_STATUS_SUCCESS || yResult != HIDP_STATUS_SUCCESS) continue;

                    HidP_GetUsageValue(HIDP_REPORT_TYPE.HidP_Input,
                        UP_DIGITIZER, col, U_CONTACT_ID, out uint contactId, _preparsedData, pRep, repLen);

                    // TipSwitch is a button — use HidP_GetUsages
                    bool tipDown = false;
                    bool confident = !_confidenceCollections.Contains(col);
                    if (_tipCollections.Contains(col))
                    {
                        var usages = new ushort[8];
                        uint usageLen = (uint)usages.Length;
                        int r = HidP_GetUsages(HIDP_REPORT_TYPE.HidP_Input,
                            UP_DIGITIZER, col, usages, ref usageLen, _preparsedData, pRep, repLen);
                        if (r == HIDP_STATUS_SUCCESS)
                            for (int i = 0; i < (int)usageLen; i++)
                            {
                                if (usages[i] == U_TIP) tipDown = true;
                                if (usages[i] == 0x47) confident = true;
                            }
                    }
                    else
                    {
                        // Fallback: if X/Y are non-zero, assume finger is down
                        tipDown = xVal != 0 || yVal != 0;
                    }

                    if (!tipDown && xVal == 0 && yVal == 0 && !readShape) continue;

                    double normX = (double)xVal / limits.xMax;
                    double normY = (double)yVal / limits.yMax;

                    uint width = 0, height = 0;
                    if (readShape && tipDown && confident && _widthCollections.Contains(col) && _heightCollections.Contains(col))
                    {
                        if (HidP_GetUsageValue(HIDP_REPORT_TYPE.HidP_Input, UP_DIGITIZER, col, 0x48, out width, _preparsedData, pRep, repLen) != HIDP_STATUS_SUCCESS) width = 0;
                        if (HidP_GetUsageValue(HIDP_REPORT_TYPE.HidP_Input, UP_DIGITIZER, col, 0x49, out height, _preparsedData, pRep, repLen) != HIDP_STATUS_SUCCESS) height = 0;
                    }
                    contacts.Add(new TouchContact((int)contactId, normX, normY, tipDown, limits.width > 0 && limits.height > 0 ? limits.width / limits.height : (double)limits.xMax / limits.yMax, width, height, confident));
                }
            }
        }

        return contacts;
    }

    public int GetContactCount(byte[] report)
    {
        if (!IsValid || report.Length == 0) return 0;
        unsafe
        {
            fixed (byte* p = report)
            {
                int r = HidP_GetUsageValue(HIDP_REPORT_TYPE.HidP_Input,
                    UP_DIGITIZER, 0, U_CONTACT_COUNT, out uint count,
                    _preparsedData, (IntPtr)p, (uint)report.Length);
                return r == HIDP_STATUS_SUCCESS ? (int)count : -1;
            }
        }
    }

    private void Free()
    {
        if (_preparsedData != IntPtr.Zero)
        {
            Marshal.FreeHGlobal(_preparsedData);
            _preparsedData = IntPtr.Zero;
        }
        _fingerCollections.Clear();
        _tipCollections.Clear();
        _widthCollections.Clear();
        _heightCollections.Clear();
        _confidenceCollections.Clear();
    }

    public void Dispose() => Free();
}
