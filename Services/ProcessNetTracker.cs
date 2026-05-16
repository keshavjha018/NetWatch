using System.Diagnostics;
using NetWatch.Native;

namespace NetWatch.Services;

/// <summary>
/// Tracks per-process bandwidth using GetExtendedTcpTable + GetPerTcpConnectionEStats.
/// Provides real byte-accurate attribution for TCP traffic (no admin required for user-owned connections).
/// Falls back to connection-count proportioning for connections it cannot read.
/// UDP traffic remains unattributed and surfaces as "[UDP/other]".
/// </summary>
public sealed class ProcessNetTracker : IDisposable
{
    public record ProcessBandwidth(string ProcessName, double MBps);

    // Per connection: cumulative bytes seen at last poll
    private readonly Dictionary<ConnKey, (ulong lastOut, ulong lastIn, bool estatEnabled)> _connState = new();
    // 4-second rolling window: each slot is a dict of pid->bytes
    private readonly Queue<Dictionary<int, long>> _window = new();
    private const int WindowSeconds = 4;
    private readonly object _lock = new();

    // Cache process names to avoid repeated lookups
    private readonly Dictionary<int, string> _procNameCache = new();
    private DateTime _cacheExpiry = DateTime.MinValue;

    private readonly record struct ConnKey(uint LocalAddr, uint LocalPort, uint RemoteAddr, uint RemotePort);

    /// <summary>
    /// Call once per second. totalWifiDeltaBytes is used for fallback proportioning.
    /// Returns top N processes by bandwidth over the rolling window and a dictionary of all process bytes this tick.
    /// </summary>
    public (List<ProcessBandwidth> TopProcesses, Dictionary<string, long> ProcessBytesThisTick) Poll(long totalDownDelta, long totalUpDelta)
    {
        lock (_lock)
        {
            RefreshProcNameCache();
            var connections = TcpTable.GetConnections();
            var currentKeys = new HashSet<ConnKey>();
            var pidBytesThisTick = new Dictionary<int, long>();
            long attributedBytes = 0;

            foreach (var c in connections)
            {
                var key = new ConnKey(c.LocalAddr, c.LocalPort, c.RemoteAddr, c.RemotePort);
                currentKeys.Add(key);

                // Try to enable EStats for new connections
                if (!_connState.ContainsKey(key))
                {
                    bool enabled = TcpEStats.TryEnable(c);
                    ulong initOut = 0, initIn = 0;
                    if (TcpEStats.TryRead(c, out ulong bOut, out ulong bIn))
                    {
                        initOut = bOut;
                        initIn = bIn;
                    }
                    _connState[key] = (initOut, initIn, enabled);
                }

                var state = _connState[key];
                if (!TcpEStats.TryRead(c, out ulong bytesOut, out ulong bytesIn))
                    continue;

                ulong deltaOut = bytesOut >= state.lastOut ? bytesOut - state.lastOut : 0;
                ulong deltaIn = bytesIn >= state.lastIn ? bytesIn - state.lastIn : 0;
                
                // Cap delta to something reasonable (e.g. 100 GB/s) to prevent any 
                // lingering uninitialized memory bugs from overflowing our stats.
                ulong maxReasonableBytes = 100ul * 1024 * 1024 * 1024; 
                if (deltaOut > maxReasonableBytes) deltaOut = 0;
                if (deltaIn > maxReasonableBytes) deltaIn = 0;

                long delta = (long)(deltaOut + deltaIn);

                _connState[key] = (bytesOut, bytesIn, state.estatEnabled);

                int pid = (int)c.OwningPid;
                if (!pidBytesThisTick.ContainsKey(pid)) pidBytesThisTick[pid] = 0;
                pidBytesThisTick[pid] += delta;
                attributedBytes += delta;
            }

            // Fallback: for unattributed traffic, bucket into UDP/Unmonitored
            // We do not distribute by connection count because it's highly inaccurate and 
            // assigns bandwidth to Idle (PID 0) due to TIME_WAIT connections.
            long unattributed = Math.Max(0, (totalDownDelta + totalUpDelta) - attributedBytes);
            if (unattributed > 100_000) // >100KB unattributed → show as UDP/Unmonitored
            {
                const int UDP_PID = -1;
                if (!pidBytesThisTick.ContainsKey(UDP_PID)) pidBytesThisTick[UDP_PID] = 0;
                pidBytesThisTick[UDP_PID] += unattributed;
            }

            // Prune stale connection states
            foreach (var staleKey in _connState.Keys.Except(currentKeys).ToList())
                _connState.Remove(staleKey);

            // Push to rolling window
            _window.Enqueue(pidBytesThisTick);
            while (_window.Count > WindowSeconds) _window.Dequeue();

            // Aggregate window
            var pidTotal = new Dictionary<int, long>();
            foreach (var tick in _window)
                foreach (var (pid, bytes) in tick)
                {
                    if (!pidTotal.ContainsKey(pid)) pidTotal[pid] = 0;
                    pidTotal[pid] += bytes;
                }

            // Map PID to name for the current tick's bytes
            var nameBytesThisTick = new Dictionary<string, long>();
            foreach (var kv in pidBytesThisTick)
            {
                string name = kv.Key == -1 ? "[UDP/Unmonitored]"
                    : _procNameCache.TryGetValue(kv.Key, out var n) ? n : $"PID {kv.Key}";
                if (!nameBytesThisTick.ContainsKey(name)) nameBytesThisTick[name] = 0;
                nameBytesThisTick[name] += kv.Value;
            }

            double windowSecs = _window.Count;
            var topProcs = pidTotal
                .OrderByDescending(kv => kv.Value)
                .Take(5)
                .Select(kv =>
                {
                    string name = kv.Key == -1 ? "[UDP/Unmonitored]"
                        : _procNameCache.TryGetValue(kv.Key, out var n) ? n : $"PID {kv.Key}";
                    double mbps = kv.Value / 1_048_576.0 / windowSecs;
                    return new ProcessBandwidth(name, mbps);
                })
                .ToList();

            return (topProcs, nameBytesThisTick);
        }
    }

    private void RefreshProcNameCache()
    {
        if (DateTime.UtcNow < _cacheExpiry) return;
        _procNameCache.Clear();
        try
        {
            foreach (var p in Process.GetProcesses())
            {
                try { _procNameCache[p.Id] = p.ProcessName; } catch { }
            }
        }
        catch { }
        _cacheExpiry = DateTime.UtcNow.AddSeconds(5);
    }

    public void Dispose() { }
}
