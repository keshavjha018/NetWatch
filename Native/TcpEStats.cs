using System.Runtime.InteropServices;
using NetWatch.Native;

namespace NetWatch.Native;

/// <summary>
/// P/Invoke wrapper for GetPerTcpConnectionEStats / SetPerTcpConnectionEStats.
/// Provides real byte-level per-connection transfer counters without admin rights
/// for connections owned by the current user.
/// Falls back gracefully if access is denied.
/// </summary>
public static class TcpEStats
{
    // ── Native types ─────────────────────────────────────────────────────────

    private enum TcpEstatsType
    {
        TcpConnectionEstatsData = 1,
    }

    // MIB_TCPROW (used to identify connection to EStats API)
    [StructLayout(LayoutKind.Sequential)]
    private struct MibTcpRow
    {
        public uint State;
        public uint LocalAddr;
        public uint LocalPort;   // network byte order
        public uint RemoteAddr;
        public uint RemotePort;  // network byte order
    }

    // TCP_ESTATS_DATA_RW_v0
    [StructLayout(LayoutKind.Sequential)]
    private struct TcpEstatsDataRw
    {
        [MarshalAs(UnmanagedType.U1)]
        public bool EnableCollection;
    }

    // TCP_ESTATS_DATA_ROD_v0
    [StructLayout(LayoutKind.Sequential)]
    public struct TcpEstatsDataRod
    {
        public ulong DataBytesOut;
        public ulong DataSegsOut;
        public ulong DataBytesIn;
        public ulong DataSegsIn;
        public ulong SegsIn;
        public ulong SegsOut;
        public uint SoftErrors;
        public uint SoftErrorReason;
        public uint SndUna;
        public uint SndNxt;
        public uint SndMax;
        public ulong ThruBytesAcked;
        public uint RcvNxt;
        public ulong ThruBytesReceived;
    }

    [DllImport("iphlpapi.dll", SetLastError = true)]
    private static extern uint GetPerTcpConnectionEStats(
        ref MibTcpRow row,
        TcpEstatsType estatsType,
        IntPtr ros, uint rosVersion, uint rosSize,
        IntPtr rod, uint rodVersion, uint rodSize,
        IntPtr rw, uint rwVersion, uint rwSize);

    [DllImport("iphlpapi.dll", SetLastError = true)]
    private static extern uint SetPerTcpConnectionEStats(
        ref MibTcpRow row,
        TcpEstatsType estatsType,
        IntPtr rw, uint rwVersion, uint rwSize, uint offset);

    // ── Public API ────────────────────────────────────────────────────────────

    /// <summary>Tries to enable EStats collection for a connection. Returns false on access denied.</summary>
    public static bool TryEnable(TcpTable.MibTcpRowOwnerPid conn)
    {
        var row = ToMibTcpRow(conn);
        var rw = new TcpEstatsDataRw { EnableCollection = true };
        int sz = Marshal.SizeOf<TcpEstatsDataRw>();
        var ptr = Marshal.AllocHGlobal(sz);
        try
        {
            Marshal.StructureToPtr(rw, ptr, false);
            uint ret = SetPerTcpConnectionEStats(ref row, TcpEstatsType.TcpConnectionEstatsData,
                ptr, 0, (uint)sz, 0);
            return ret == 0;
        }
        finally { Marshal.FreeHGlobal(ptr); }
    }

    /// <summary>Reads cumulative bytes out/in for a connection. Returns false if unavailable.</summary>
    public static bool TryRead(TcpTable.MibTcpRowOwnerPid conn, out ulong bytesOut, out ulong bytesIn)
    {
        bytesOut = 0; bytesIn = 0;
        var row = ToMibTcpRow(conn);
        int sz = Marshal.SizeOf<TcpEstatsDataRod>();
        var ptr = Marshal.AllocHGlobal(sz);
        try
        {
            // Zero memory to prevent garbage values from unpopulated fields
            byte[] zeros = new byte[sz];
            Marshal.Copy(zeros, 0, ptr, sz);

            uint ret = GetPerTcpConnectionEStats(ref row, TcpEstatsType.TcpConnectionEstatsData,
                IntPtr.Zero, 0, 0,
                ptr, 0, (uint)sz,
                IntPtr.Zero, 0, 0);
            if (ret != 0) return false;
            var rod = Marshal.PtrToStructure<TcpEstatsDataRod>(ptr);
            bytesOut = rod.DataBytesOut;
            bytesIn = rod.DataBytesIn;
            return true;
        }
        finally { Marshal.FreeHGlobal(ptr); }
    }

    private static MibTcpRow ToMibTcpRow(TcpTable.MibTcpRowOwnerPid c) => new()
    {
        State = c.State,
        LocalAddr = c.LocalAddr,
        LocalPort = c.LocalPort,
        RemoteAddr = c.RemoteAddr,
        RemotePort = c.RemotePort
    };
}
