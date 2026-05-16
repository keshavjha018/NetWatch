using NetWatch.Services;
using NetWatch.Storage;

namespace NetWatch.Services;

/// <summary>
/// Accumulates per-day network usage in memory and flushes to SQLite every 60 seconds.
/// Fires a cap alert toast once per calendar day when the daily cap is exceeded.
/// Resets automatically at midnight.
/// </summary>
public sealed class DailyUsageTracker : IDisposable
{
    public event Action<long, long>? DailyTotalsUpdated; // (totalDown, totalUp)

    private long _dayDownBytes;
    private long _dayUpBytes;
    private bool _capAlertFiredToday;
    private string _currentDate = "";
    private DateTime _lastFlush = DateTime.MinValue;
    private readonly Dictionary<string, long> _processDayBytes = new();

    private readonly UsageDatabase _db;
    private readonly ToastNotifier _toaster;
    private readonly object _lock = new();

    public double CapGB { get; set; } = 10.0;

    public DailyUsageTracker(UsageDatabase db, ToastNotifier toaster)
    {
        _db = db;
        _toaster = toaster;
        LoadToday();
    }

    private void LoadToday()
    {
        _currentDate = DateTime.Now.ToString("yyyy-MM-dd");
        var (sent, recv, capFired) = _db.GetTodayTotals(_currentDate);
        _dayDownBytes = recv;
        _dayUpBytes = sent;
        _capAlertFiredToday = capFired;
    }

    public void AddBytes(long downBytes, long upBytes)
    {
        lock (_lock)
        {
            // Midnight rollover check
            string today = DateTime.Now.ToString("yyyy-MM-dd");
            if (today != _currentDate)
            {
                FlushToDb();
                _currentDate = today;
                _dayDownBytes = 0;
                _dayUpBytes = 0;
                _processDayBytes.Clear();
                _capAlertFiredToday = false;
            }

            _dayDownBytes += downBytes;
            _dayUpBytes += upBytes;

            DailyTotalsUpdated?.Invoke(_dayDownBytes, _dayUpBytes);

            // Check cap
            if (!_capAlertFiredToday)
            {
                double totalGB = (_dayDownBytes + _dayUpBytes) / 1_073_741_824.0;
                if (totalGB >= CapGB)
                {
                    _capAlertFiredToday = true;
                    _toaster.Show("📊 Daily Data Cap Reached",
                        $"You've used {totalGB:F2} GB today, exceeding your {CapGB:F1} GB limit.");
                }
            }

            // Flush every 60 seconds
            if ((DateTime.UtcNow - _lastFlush).TotalSeconds >= 60)
                FlushToDb();
        }
    }

    public void AddProcessBytes(Dictionary<string, long> processDeltas)
    {
        lock (_lock)
        {
            foreach (var (name, bytes) in processDeltas)
            {
                if (!_processDayBytes.ContainsKey(name))
                {
                    // Lazy load from DB on first sighting
                    _processDayBytes[name] = _db.GetProcessTodayTotal(_currentDate, name);
                }
                _processDayBytes[name] += bytes;
            }
        }
    }

    public long GetProcessTodayTotal(string processName)
    {
        lock (_lock)
        {
            if (_processDayBytes.TryGetValue(processName, out long bytes))
                return bytes;
            
            // Lazy load if not in memory
            long dbBytes = Math.Max(0, _db.GetProcessTodayTotal(_currentDate, processName));
            _processDayBytes[processName] = dbBytes;
            return dbBytes;
        }
    }

    public void ResetToday()
    {
        lock (_lock)
        {
            _dayDownBytes = 0;
            _dayUpBytes = 0;
            _processDayBytes.Clear();
            _capAlertFiredToday = false;
            _db.ResetDayTotals(_currentDate);
            _lastFlush = DateTime.UtcNow;
            DailyTotalsUpdated?.Invoke(0, 0);
        }
    }

    public (long downBytes, long upBytes) GetToday()
    {
        lock (_lock) { return (_dayDownBytes, _dayUpBytes); }
    }

    private void FlushToDb()
    {
        _db.UpsertDailyTotals(_currentDate, _dayUpBytes, _dayDownBytes, _capAlertFiredToday);
        foreach (var (name, bytes) in _processDayBytes)
        {
            _db.UpsertProcessDailyTotal(_currentDate, name, bytes);
        }
        _lastFlush = DateTime.UtcNow;
    }

    public void Dispose()
    {
        lock (_lock) { FlushToDb(); }
    }
}
