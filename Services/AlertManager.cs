using NetWatch.Services;

namespace NetWatch.Services;

/// <summary>
/// Confidence-window speed threshold alert algorithm.
/// Fires a toast only when ≥75% of the last 4 samples exceed the threshold,
/// with a 20-second cooldown between alerts.
/// </summary>
public sealed class AlertManager
{
    public record Sample(DateTime Timestamp, double TotalMBps, List<ProcessNetTracker.ProcessBandwidth> Processes);

    private readonly Queue<Sample> _window = new();
    private DateTime _lastAlert = DateTime.MinValue;
    private readonly ToastNotifier _toaster;
    private readonly DailyUsageTracker _dailyTracker;

    private const int WindowSeconds = 4;
    private const double ExceedanceRatio = 0.75;   // ≥75% of window samples must exceed threshold
    private const int MinSamples = 3;
    private const int CooldownSeconds = 20;

    public double ThresholdMBps { get; set; } = 5.0;

    public AlertManager(ToastNotifier toaster, DailyUsageTracker dailyTracker)
    {
        _toaster = toaster;
        _dailyTracker = dailyTracker;
    }

    public void OnNewSample(double totalMBps, List<ProcessNetTracker.ProcessBandwidth> processes)
    {
        var now = DateTime.UtcNow;
        _window.Enqueue(new Sample(now, totalMBps, processes));

        // Evict samples older than the window
        while (_window.Count > 0 && (now - _window.Peek().Timestamp).TotalSeconds > WindowSeconds)
            _window.Dequeue();

        if (_window.Count < MinSamples) return;

        int exceeding = _window.Count(s => s.TotalMBps > ThresholdMBps);
        double ratio = (double)exceeding / _window.Count;
        if (ratio < ExceedanceRatio) return;
        if ((now - _lastAlert).TotalSeconds < CooldownSeconds) return;

        _lastAlert = now;
        FireAlert(processes);
    }

    private void FireAlert(List<ProcessNetTracker.ProcessBandwidth> processes)
    {
        // Use the latest sample's processes, which already represents the 4-second instantaneous average.
        var windowProcs = processes
            .OrderByDescending(p => p.MBps)
            .ToList();

        string topName = windowProcs.Count > 0 ? windowProcs[0].ProcessName : "unknown";
        double topMBps = windowProcs.Count > 0 ? windowProcs[0].MBps : 0;
        
        long dailyBytes = _dailyTracker.GetProcessTodayTotal(topName);
        double dailyMB = dailyBytes / 1_048_576.0;

        string title = $"⚠ High Network Usage — {topName}";
        string usageLine = $"Today's Usage: {(dailyMB >= 1024 ? $"{dailyMB / 1024:F2} GB" : $"{dailyMB:F0} MB")}";
        
        string lines = string.Join("\n", windowProcs
            .Take(3)
            .Select(p => $"• {p.ProcessName}: {p.MBps:F1} MB/s"));
            
        string body = $"Top process: {topName} ({topMBps:F1} MB/s)\n{usageLine}\n\n{lines}";

        _toaster.Show(title, body);
    }

    public void Reset() => _window.Clear();
}
