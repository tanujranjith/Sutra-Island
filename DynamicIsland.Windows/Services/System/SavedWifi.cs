using System.ComponentModel;
using System.Runtime.InteropServices;

namespace DynamicIsland.Windows.Services;

internal sealed record SavedWifi(Guid Adapter, string Name, bool Connected)
{
    // WLAN_INTERFACE_INFO and WLAN_PROFILE_INFO both use WCHAR[256]. Only read profile names.
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct Connection
    {
        public int Mode;
        [MarshalAs(UnmanagedType.LPWStr)] public string Profile;
        public nint Ssid, Bssid;
        public int BssType, Flags;
    }
    [DllImport("wlanapi")] private static extern int WlanOpenHandle(int version, nint reserved, out int negotiated, out nint handle);
    [DllImport("wlanapi")] private static extern int WlanCloseHandle(nint handle, nint reserved);
    [DllImport("wlanapi")] private static extern int WlanEnumInterfaces(nint handle, nint reserved, out nint list);
    [DllImport("wlanapi")] private static extern int WlanGetProfileList(nint handle, in Guid adapter, nint reserved, out nint list);
    [DllImport("wlanapi")] private static extern int WlanQueryInterface(nint handle, in Guid adapter, int opcode, nint reserved, out int size, out nint value, nint type);
    [DllImport("wlanapi")] private static extern int WlanConnect(nint handle, in Guid adapter, in Connection parameters, nint reserved);
    [DllImport("wlanapi")] private static extern void WlanFreeMemory(nint p);
    private static void Ensure(int error) { if (error != 0) throw new Win32Exception(error); }
    private static string Current(nint handle, Guid adapter)
    {
        if (WlanQueryInterface(handle, adapter, 7, 0, out var size, out var data, 0) != 0) return "";
        try { return size >= 520 && Marshal.ReadInt32(data) == 1 ? Marshal.PtrToStringUni(data + 8) ?? "" : ""; }
        finally { WlanFreeMemory(data); }
    }
    internal static List<SavedWifi> Profiles()
    {
        List<SavedWifi> result = [];
        Ensure(WlanOpenHandle(2, 0, out _, out var handle));
        try
        {
            Ensure(WlanEnumInterfaces(handle, 0, out var adapters));
            try
            {
                for (int i = 0; i < Marshal.ReadInt32(adapters); i++)
                {
                    var id = Marshal.PtrToStructure<Guid>(adapters + 8 + i * 532);
                    var current = Current(handle, id);
                    Ensure(WlanGetProfileList(handle, id, 0, out var profiles));
                    try
                    {
                        for (int j = 0; j < Marshal.ReadInt32(profiles); j++)
                        {
                            var name = Marshal.PtrToStringUni(profiles + 8 + j * 516);
                            if (!string.IsNullOrWhiteSpace(name)) result.Add(new(id, name, name == current));
                        }
                    }
                    finally { WlanFreeMemory(profiles); }
                }
            }
            finally { WlanFreeMemory(adapters); }
        }
        finally { WlanCloseHandle(handle, 0); }
        return result;
    }

    internal async Task<bool> ConnectAsync()
    {
        Ensure(WlanOpenHandle(2, 0, out _, out var handle));
        try
        {
            var request = new Connection { Profile = Name, BssType = 3 };
            Ensure(WlanConnect(handle, Adapter, request, 0));
            for (int i = 0; i < 20; i++)
            {
                await Task.Delay(600).ConfigureAwait(false);
                if (Current(handle, Adapter) == Name) return true;
            }
            return false;
        }
        finally { WlanCloseHandle(handle, 0); }
    }
}
