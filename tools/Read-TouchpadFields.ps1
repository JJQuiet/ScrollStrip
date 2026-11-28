# Read the input descriptor of each precision touchpad. Windows PowerShell 5.1 or PowerShell 7.
if (-not ('ScrollStripDescriptor' -as [type])) {
Add-Type -TypeDefinition @'
using System;
using System.Text;
using System.Runtime.InteropServices;
using System.ComponentModel;

public static class ScrollStripDescriptor {
    [StructLayout(LayoutKind.Sequential)]
    struct Device { public IntPtr Handle; public uint Type; }

    [StructLayout(LayoutKind.Explicit, Size=64)]
    struct Caps {
        [FieldOffset(0)] public ushort Usage;
        [FieldOffset(2)] public ushort Page;
        [FieldOffset(48)] public ushort InputValueCount;
    }
    [StructLayout(LayoutKind.Explicit, Size=72)]
    struct ValueCap {
        [FieldOffset(0)] public ushort Page;
        [FieldOffset(2)] public byte Report;
        [FieldOffset(6)] public ushort Collection;
        [FieldOffset(12)] public byte Range;
        [FieldOffset(40)] public int Min;
        [FieldOffset(44)] public int Max;
        [FieldOffset(56)] public ushort First;
        [FieldOffset(58)] public ushort Last;
        public bool Has(ushort usage) { return Range == 0 ? First == usage : First <= usage && usage <= Last; }
    }
    [DllImport("user32.dll", SetLastError=true)]
    static extern uint GetRawInputDeviceList([Out] Device[] list, ref uint count, uint size);
    [DllImport("user32.dll", SetLastError=true, EntryPoint="GetRawInputDeviceInfoW")]
    static extern uint Info(IntPtr device, uint command, IntPtr data, ref uint size);
    [DllImport("hid.dll")] static extern int HidP_GetCaps(IntPtr data, out Caps cap);
    [DllImport("hid.dll")] static extern int HidP_GetValueCaps(int type, [Out] ValueCap[] caps, ref ushort n, IntPtr data);
    const int Ok = 0x110000;

    public static string Scan() {
        uint n = 0, size = (uint)Marshal.SizeOf(typeof(Device));
        if (GetRawInputDeviceList(null, ref n, size) == uint.MaxValue) throw new Win32Exception();
        var list = new Device[n + 16]; n = (uint)list.Length;
        uint found = GetRawInputDeviceList(list, ref n, size);
        if (found == uint.MaxValue) throw new Win32Exception();
        var result = new StringBuilder();
        int pads = 0, unreadable = 0;
        for (int i = 0; i < found; i++) {
            if (list[i].Type != 2) continue;
            uint bytes = 0;
            if (Info(list[i].Handle, 0x20000005, IntPtr.Zero, ref bytes) == uint.MaxValue || bytes == 0) { unreadable++; continue; }
            IntPtr data = Marshal.AllocHGlobal(checked((int)bytes));
            try {
                Caps c;
                if (Info(list[i].Handle, 0x20000005, data, ref bytes) == uint.MaxValue || HidP_GetCaps(data, out c) != Ok) { unreadable++; continue; }
                if (c.Page != 13 || c.Usage != 5) continue;
                result.AppendLine("Precision touchpad #" + (++pads));
                var values = new ValueCap[c.InputValueCount];
                ushort count = (ushort)values.Length;
                if (count > 0 && HidP_GetValueCaps(0, values, ref count, data) != Ok) {
                    result.AppendLine("Input capability lookup failed."); continue;
                }
                string[] names = {"X","Y","Width","Height","Pressure","Azimuth","TotalForce"};
                ushort[] pages = {1,1,13,13,13,13,32}, ids = {48,49,72,73,48,63,0x494};
                for (int f=0; f<names.Length; f++) {
                    bool seen = false;
                    for (int j=0; j<count; j++) {
                        ValueCap v = values[j];
                        if (v.Page != pages[f] || !v.Has(ids[f])) continue;
                        seen = true;
                        result.AppendLine(string.Format("  {0,-10} report={1} collection={2} range={3}..{4}", names[f], v.Report, v.Collection, v.Min, v.Max));
                    }
                    if (!seen) result.AppendLine("  " + names[f] + " : absent");
                }
            } finally { Marshal.FreeHGlobal(data); }
        }
        if (pads == 0) result.AppendLine("No precision touchpad collection was identified in Raw Input.");
        if (unreadable != 0) result.AppendLine("Unreadable HID collections: " + unreadable);
        return result.ToString();
    }
}
'@
}
[ScrollStripDescriptor]::Scan()
