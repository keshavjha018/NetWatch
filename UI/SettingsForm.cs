using NetWatch.Storage;

namespace NetWatch.UI;

/// <summary>
/// Minimal settings dialog. Opens from the tray right-click menu.
/// </summary>
public sealed class SettingsForm : Form
{
    private readonly SettingsManager _sm;
    private readonly AppSettings _settings;
    private readonly Action _onSaved;

    private NumericUpDown _speedThreshold = null!;
    private NumericUpDown _dailyCap = null!;
    private CheckBox _startWithWindows = null!;
    private Button _resetUsage = null!;
    private Button _saveBtn = null!;
    private Button _cancelBtn = null!;
    private Action _onResetUsage = null!;

    public SettingsForm(SettingsManager sm, AppSettings settings, Action onSaved, Action onResetUsage)
    {
        _sm = sm;
        _settings = settings;
        _onSaved = onSaved;
        _onResetUsage = onResetUsage;
        BuildUI();
    }

    private void BuildUI()
    {
        Text = "NetWatch Settings";
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        MinimizeBox = false;
        StartPosition = FormStartPosition.CenterScreen;
        Size = new Size(360, 260);
        BackColor = SystemColors.Window;
        ForeColor = SystemColors.ControlText;
        Font = new Font("Segoe UI", 9f);

        var layout = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            Padding = new Padding(16),
            ColumnCount = 2,
            RowCount = 5,
            BackColor = Color.Transparent
        };
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 60));
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 40));

        int row = 0;

        // Speed threshold
        AddLabel(layout, "Speed Alert Threshold (MB/s):", row);
        _speedThreshold = new NumericUpDown
        {
            Minimum = 0.1m, Maximum = 1000m,
            DecimalPlaces = 1, Increment = 0.5m,
            Value = (decimal)_settings.SpeedThresholdMBps,
            BackColor = SystemColors.Window,
            ForeColor = SystemColors.WindowText, Dock = DockStyle.Fill
        };
        layout.Controls.Add(_speedThreshold, 1, row++);

        // Daily cap
        AddLabel(layout, "Daily Data Cap (GB):", row);
        _dailyCap = new NumericUpDown
        {
            Minimum = 0.1m, Maximum = 10000m,
            DecimalPlaces = 1, Increment = 0.5m,
            Value = (decimal)_settings.DailyCapGB,
            BackColor = SystemColors.Window,
            ForeColor = SystemColors.WindowText, Dock = DockStyle.Fill
        };
        layout.Controls.Add(_dailyCap, 1, row++);

        // Start with Windows
        AddLabel(layout, "Start with Windows:", row);
        _startWithWindows = new CheckBox
        {
            Checked = _sm.IsStartWithWindowsEnabled(),
            ForeColor = SystemColors.ControlText, Dock = DockStyle.Fill
        };
        layout.Controls.Add(_startWithWindows, 1, row++);

        // Reset usage
        _resetUsage = MakeButton("Reset Today's Usage", Color.FromArgb(220, 53, 69), Color.White);
        _resetUsage.Click += (_, _) =>
        {
            _onResetUsage();
            MessageBox.Show("Today's usage has been reset.", "NetWatch",
                MessageBoxButtons.OK, MessageBoxIcon.Information);
        };
        layout.SetColumnSpan(_resetUsage, 2);
        layout.Controls.Add(_resetUsage, 0, row++);

        // Save / Cancel
        var btnPanel = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill, FlowDirection = FlowDirection.RightToLeft,
            BackColor = Color.Transparent
        };
        _cancelBtn = MakeButton("Cancel", SystemColors.Control, SystemColors.ControlText);
        _cancelBtn.Click += (_, _) => Close();
        _saveBtn = MakeButton("Save", Color.FromArgb(0, 120, 212), Color.White);
        _saveBtn.Click += OnSave;
        btnPanel.Controls.Add(_cancelBtn);
        btnPanel.Controls.Add(_saveBtn);
        layout.SetColumnSpan(btnPanel, 2);
        layout.Controls.Add(btnPanel, 0, row);

        Controls.Add(layout);
    }

    private static void AddLabel(TableLayoutPanel table, string text, int row)
    {
        table.Controls.Add(new Label
        {
            Text = text, Dock = DockStyle.Fill,
            TextAlign = ContentAlignment.MiddleLeft,
            ForeColor = SystemColors.ControlText
        }, 0, row);
    }

    private static Button MakeButton(string text, Color back, Color fore = default)
    {
        if (fore == default) fore = Color.White;
        return new Button
        {
            Text = text, BackColor = back, ForeColor = fore,
            FlatStyle = FlatStyle.Flat, Height = 30, Padding = new Padding(4)
        };
    }

    private void OnSave(object? s, EventArgs e)
    {
        _settings.SpeedThresholdMBps = (double)_speedThreshold.Value;
        _settings.DailyCapGB = (double)_dailyCap.Value;
        _settings.StartWithWindows = _startWithWindows.Checked;
        _sm.Save(_settings);
        _sm.SetStartWithWindows(_settings.StartWithWindows);
        _onSaved();
        Close();
    }
}
