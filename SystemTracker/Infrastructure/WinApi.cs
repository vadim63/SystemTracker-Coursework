using System.Runtime.InteropServices;
using System.Text;

namespace SystemTracker.Infrastructure;

internal static class WinApi
{
    [StructLayout(LayoutKind.Sequential)]
    public struct MemoryStatusEx
    {
        public uint Length;
        public uint MemoryLoad;
        public ulong TotalPhys;
        public ulong AvailPhys;
        public ulong TotalPageFile;
        public ulong AvailPageFile;
        public ulong TotalVirtual;
        public ulong AvailVirtual;
        public ulong AvailExtendedVirtual;
    }

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GlobalMemoryStatusEx(ref MemoryStatusEx buffer);

    public static MemoryStatusEx GetMemoryStatus()
    {
        var m = new MemoryStatusEx { Length = (uint)Marshal.SizeOf<MemoryStatusEx>() };
        GlobalMemoryStatusEx(ref m);
        return m;
    }

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetSystemTimes(out long idle, out long kernel, out long user);

    public static (long Idle, long Kernel, long User) GetCpuTimes()
    {
        GetSystemTimes(out var i, out var k, out var u);
        return (i, k, u);
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct IoCounters
    {
        public ulong ReadOperationCount, WriteOperationCount, OtherOperationCount;
        public ulong ReadTransferCount, WriteTransferCount, OtherTransferCount;
    }

    private const uint ProcessQueryLimitedInformation = 0x1000;

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern IntPtr OpenProcess(uint access, [MarshalAs(UnmanagedType.Bool)] bool inherit, int pid);

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool CloseHandle(IntPtr handle);

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetProcessIoCounters(IntPtr process, out IoCounters counters);

    [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool QueryFullProcessImageName(IntPtr process, int flags, StringBuilder name, ref int size);

    [DllImport("advapi32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool OpenProcessToken(IntPtr process, uint access, out IntPtr token);

    private const uint TokenQuery = 0x0008;

    public static bool TryGetProcessInfo(int pid, out IoCounters io, out string path)
    {
        io = default;
        path = "";
        var h = OpenProcess(ProcessQueryLimitedInformation, false, pid);
        if (h == IntPtr.Zero) return false;
        try
        {
            var ok = GetProcessIoCounters(h, out io);
            var sb = new StringBuilder(520);
            var size = sb.Capacity;
            if (QueryFullProcessImageName(h, 0, sb, ref size)) path = sb.ToString();
            return ok;
        }
        finally { CloseHandle(h); }
    }

    public static string? TryGetOwner(int pid)
    {
        var h = OpenProcess(ProcessQueryLimitedInformation, false, pid);
        if (h == IntPtr.Zero) return null;
        try
        {
            if (!OpenProcessToken(h, TokenQuery, out var token)) return null;
            try
            {
                using var id = new System.Security.Principal.WindowsIdentity(token);
                var name = id.Name;
                var slash = name.LastIndexOf('\\');
                return slash >= 0 ? name[(slash + 1)..] : name;
            }
            finally { CloseHandle(token); }
        }
        catch (Exception failure) { SystemTracker.Infrastructure.Log.Occasional("WinApi", failure); return null; }
        finally { CloseHandle(h); }
    }

    private const int AfInet = 2;
    private const int TcpTableOwnerPidAll = 5;
    private const int UdpTableOwnerPid = 1;
    private const int ErrorInsufficientBuffer = 122;

    [DllImport("iphlpapi.dll", SetLastError = true)]
    private static extern int GetExtendedTcpTable(IntPtr table, ref int size, bool sort, int af, int tableClass, int reserved);

    [DllImport("iphlpapi.dll", SetLastError = true)]
    private static extern int GetExtendedUdpTable(IntPtr table, ref int size, bool sort, int af, int tableClass, int reserved);

    public readonly record struct RawTcp(uint State, uint LocalAddr, int LocalPort, uint RemoteAddr, int RemotePort, int Pid);
    public readonly record struct RawUdp(uint LocalAddr, int LocalPort, int Pid);

    private static int Port(uint raw) => (int)(((raw & 0xFF) << 8) | ((raw >> 8) & 0xFF));

    public static List<RawTcp> GetTcpTable()
    {
        var result = new List<RawTcp>();
        ReadTable(GetExtendedTcpTable, TcpTableOwnerPidAll, 6, (p, o) =>
            result.Add(new RawTcp((uint)Marshal.ReadInt32(p, o), (uint)Marshal.ReadInt32(p, o + 4),
                Port((uint)Marshal.ReadInt32(p, o + 8)), (uint)Marshal.ReadInt32(p, o + 12),
                Port((uint)Marshal.ReadInt32(p, o + 16)), Marshal.ReadInt32(p, o + 20))));
        return result;
    }

    public static List<RawUdp> GetUdpTable()
    {
        var result = new List<RawUdp>();
        ReadTable(GetExtendedUdpTable, UdpTableOwnerPid, 3, (p, o) =>
            result.Add(new RawUdp((uint)Marshal.ReadInt32(p, o), Port((uint)Marshal.ReadInt32(p, o + 4)),
                Marshal.ReadInt32(p, o + 8))));
        return result;
    }

    private delegate int TableFn(IntPtr table, ref int size, bool sort, int af, int tableClass, int reserved);

    private static void ReadTable(TableFn fn, int tableClass, int dwordsPerRow, Action<IntPtr, int> readRow)
    {
        var size = 0;
        var rc = fn(IntPtr.Zero, ref size, false, AfInet, tableClass, 0);
        for (var attempt = 0; rc == ErrorInsufficientBuffer && attempt < 5; attempt++)
        {
            var buffer = Marshal.AllocHGlobal(size);
            try
            {
                rc = fn(buffer, ref size, false, AfInet, tableClass, 0);
                if (rc != 0) continue;
                var count = Marshal.ReadInt32(buffer);
                for (var i = 0; i < count; i++) readRow(buffer, 4 + i * dwordsPerRow * 4);
                return;
            }
            finally { Marshal.FreeHGlobal(buffer); }
        }
    }
}
