using System.Threading;
using NetWatch.Services;
using NetWatch.Storage;
using NetWatch.UI;

namespace NetWatch;

/// <summary>
/// ApplicationContext that owns the system tray icon and all services.
/// Drives a 1-second polling timer that wires the entire data pipeline.
/// </summary>
public sealed class TrayApp : ApplicationContext, IDisposable
{
    // ── Services ─────────────────────────────────────────────────────────────
    private readonly SettingsManager _settingsMgr = new();
    private readonly AppSettings _settings;
    private readonly UsageDatabase _db;
    private readonly ToastNotifier _toaster = new();
    private readonly NetworkMonitor _netMon = new();
    private readonly ProcessNetTracker _procTracker = new();
    private readonly AlertManager _alertMgr;
    private readonly DailyUsageTracker _dailyTracker;
    private readonly TaskbarOverlayForm _overlay;

    // ── UI ────────────────────────────────────────────────────────────────────
    private readonly NotifyIcon _trayIcon;
    private readonly ToolStripMenuItem _speedItem;
    private readonly ToolStripMenuItem _usageItem;

    // ── State ─────────────────────────────────────────────────────────────────
    private double _lastDownMBps;
    private double _lastUpMBps;
    private readonly System.Windows.Forms.Timer _pollTimer;

    public TrayApp()
    {
        _settings = _settingsMgr.Load();
        _db = new UsageDatabase();
        _dailyTracker = new DailyUsageTracker(_db, _toaster) { CapGB = _settings.DailyCapGB };
        _alertMgr = new AlertManager(_toaster, _dailyTracker) { ThresholdMBps = _settings.SpeedThresholdMBps };

        // Build context menu
        _speedItem = new ToolStripMenuItem("↓ -- KB/s  ↑ -- KB/s") { Enabled = false };
        _usageItem = new ToolStripMenuItem("Today: -- MB") { Enabled = false };

        var menu = new ContextMenuStrip();
        menu.Items.Add(new ToolStripMenuItem("NetWatch") { Enabled = false, Font = new System.Drawing.Font("Segoe UI", 9f, System.Drawing.FontStyle.Bold) });
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add(_speedItem);
        menu.Items.Add(_usageItem);
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add("Settings…", null, OnOpenSettings);
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add("Exit", null, (_, _) => ExitApp());

        _overlay = new TaskbarOverlayForm();

        _trayIcon = new NotifyIcon
        {
            Visible = true,
            Text = "NetWatch",
            ContextMenuStrip = menu,
            Icon = CreateStaticTrayIcon()
        };

        // Show overlay without stealing focus
        _overlay.Show();

        // Wire up daily totals display update
        _dailyTracker.DailyTotalsUpdated += (down, up) =>
        {
            double totalMB = (down + up) / 1_048_576.0;
            string label = totalMB >= 1024
                ? $"Today: {totalMB / 1024:F2} GB"
                : $"Today: {totalMB:F0} MB";
            _usageItem.Text = label;
        };

        // Wire speed updates into the pipeline
        _netMon.SpeedUpdated += HandleSpeedUpdate;

        // Start polling timer: fire immediately, then every 1s
        _pollTimer = new System.Windows.Forms.Timer { Interval = 1000 };
        _pollTimer.Tick += OnTick;
        _pollTimer.Start();
        
        // Initial tick
        OnTick(null, EventArgs.Empty);
    }

    private void OnTick(object? sender, EventArgs e)
    {
        try
        {
            _netMon.Poll();
        }
        catch { /* swallow transient errors */ }
    }

    // Called from NetworkMonitor on every successful poll
    private void HandleSpeedUpdate(NetworkMonitor.SpeedSample sample)
    {
        _lastDownMBps = sample.DownMBps;
        _lastUpMBps = sample.UpMBps;

        // Update daily usage
        _dailyTracker.AddBytes(sample.DownDeltaBytes, sample.UpDeltaBytes);

        // Per-process attribution (offset from timer so it doesn't block icon update)
        Task.Run(() =>
        {
            try
            {
                var (topProcs, processBytes) = _procTracker.Poll(sample.DownDeltaBytes, sample.UpDeltaBytes);
                
                // Track process daily usage
                _dailyTracker.AddProcessBytes(processBytes);
                
                double total = sample.DownMBps + sample.UpMBps;
                _alertMgr.OnNewSample(total, topProcs);
            }
            catch { }
        });

        // Update tray icon & tooltip on UI thread directly
        UpdateTrayIcon(sample.DownMBps, sample.UpMBps);
    }

    private void UpdateTrayIcon(double down, double up)
    {
        // Update the overlay text
        double total = down + up;
        _overlay.UpdateSpeed(total, _settings.SpeedThresholdMBps);

        // Update context menu separated speeds
        string downStr = FormatSpeed(down);
        string upStr = FormatSpeed(up);
        _trayIcon.Text = $"NetWatch  ↓{downStr}  ↑{upStr}";
        _speedItem.Text = $"↓ {downStr}   ↑ {upStr}";
    }

    private static Icon CreateStaticTrayIcon()
    {
        using var bmp = new Bitmap(16, 16);
        using var g = Graphics.FromImage(bmp);
        g.Clear(Color.Transparent);
        using var pen = new Pen(Color.White, 2f);
        // Draw a simple static network/monitor symbol
        g.DrawRectangle(pen, 2, 4, 12, 8);
        g.DrawLine(pen, 5, 14, 11, 14);
        g.DrawLine(pen, 8, 12, 8, 14);
        return Icon.FromHandle(bmp.GetHicon());
    }

    private static string FormatSpeed(double mbps)
    {
        if (mbps >= 1) return $"{mbps:F1} MB/s";
        double kbps = mbps * 1024;
        return kbps >= 1 ? $"{kbps:F0} KB/s" : "0 KB/s";
    }

    private void OnOpenSettings(object? sender, EventArgs e)
    {
        var form = new SettingsForm(_settingsMgr, _settings,
            onSaved: ApplySettings,
            onResetUsage: () => _dailyTracker.ResetToday());
        form.Show();
    }

    private void ApplySettings()
    {
        _alertMgr.ThresholdMBps = _settings.SpeedThresholdMBps;
        _dailyTracker.CapGB = _settings.DailyCapGB;
        _alertMgr.Reset();
    }

    private void ExitApp()
    {
        _pollTimer.Stop();
        _pollTimer.Dispose();
        _trayIcon.Visible = false;
        Application.Exit();
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _pollTimer.Stop();
            _pollTimer.Dispose();
            _trayIcon.Dispose();
            _dailyTracker.Dispose();
            _db.Dispose();
            _toaster.Dispose();
            _overlay.Dispose();
        }
        base.Dispose(disposing);
    }
}
