using System.Net.NetworkInformation;

namespace NetWatch.Services;

/// <summary>
/// Polls Wi-Fi network interfaces every second and computes up/down speeds.
/// Fires SpeedUpdated with rates in MB/s and raw delta bytes.
/// </summary>
public sealed class NetworkMonitor : IDisposable
{
    public record SpeedSample(
        double DownMBps, double UpMBps,
        long DownDeltaBytes, long UpDeltaBytes);

    public event Action<SpeedSample>? SpeedUpdated;

    private long _lastDown;
    private long _lastUp;
    private DateTime _lastPoll = DateTime.MinValue;
    private readonly object _lock = new();

    /// <summary>Call this once per second from the main polling timer.</summary>
    public void Poll()
    {
        lock (_lock)
        {
            long down = 0, up = 0;
            foreach (var nic in NetworkInterface.GetAllNetworkInterfaces())
            {
                if (nic.NetworkInterfaceType != NetworkInterfaceType.Wireless80211 &&
                    nic.NetworkInterfaceType != NetworkInterfaceType.Ethernet) continue;
                if (nic.OperationalStatus != OperationalStatus.Up) continue;
                var stats = nic.GetIPStatistics();
                down += stats.BytesReceived;
                up += stats.BytesSent;
            }

            var now = DateTime.UtcNow;
            if (_lastPoll == DateTime.MinValue)
            {
                _lastDown = down; _lastUp = up; _lastPoll = now;
                return;
            }

            double elapsed = (now - _lastPoll).TotalSeconds;
            if (elapsed <= 0) return;

            long deltaDown = Math.Max(0, down - _lastDown);
            long deltaUp = Math.Max(0, up - _lastUp);
            double downMBps = deltaDown / 1_048_576.0 / elapsed;
            double upMBps = deltaUp / 1_048_576.0 / elapsed;

            _lastDown = down; _lastUp = up; _lastPoll = now;

            SpeedUpdated?.Invoke(new SpeedSample(downMBps, upMBps, deltaDown, deltaUp));
        }
    }

    public void Dispose() { }
}
