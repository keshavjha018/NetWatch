using System.Runtime.InteropServices;

namespace NetWatch.Native;

/// <summary>
/// P/Invoke wrapper for GetExtendedTcpTable (iphlpapi.dll).
/// Returns all active TCP connections with their owning PIDs.
/// </summary>
public static class TcpTable
{
    private const int AF_INET = 2;

    [DllImport("iphlpapi.dll", SetLastError = true)]
    private static extern uint GetExtendedTcpTable(
        IntPtr pTcpTable, ref int pdwSize, bool bOrder,
        int ulAf, TcpTableClass tableClass, uint reserved);

    private enum TcpTableClass
    {
        TcpTableOwnerPidAll = 5
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct MibTcpRowOwnerPid
    {
        public uint State;
        public uint LocalAddr;
        public uint LocalPort;   // network byte order
        public uint RemoteAddr;
        public uint RemotePort;  // network byte order
        public uint OwningPid;
    }

    public static List<MibTcpRowOwnerPid> GetConnections()
    {
        var result = new List<MibTcpRowOwnerPid>();
        int size = 0;
        GetExtendedTcpTable(IntPtr.Zero, ref size, true, AF_INET, TcpTableClass.TcpTableOwnerPidAll, 0);
        if (size == 0) return result;

        var buf = Marshal.AllocHGlobal(size);
        try
        {
            uint ret = GetExtendedTcpTable(buf, ref size, true, AF_INET, TcpTableClass.TcpTableOwnerPidAll, 0);
            if (ret != 0) return result;

            int numEntries = Marshal.ReadInt32(buf);
            int rowSize = Marshal.SizeOf<MibTcpRowOwnerPid>();
            IntPtr rowBase = buf + sizeof(int);

            for (int i = 0; i < numEntries; i++)
            {
                var row = Marshal.PtrToStructure<MibTcpRowOwnerPid>(rowBase + i * rowSize);
                result.Add(row);
            }
        }
        finally { Marshal.FreeHGlobal(buf); }

        return result;
    }
}
