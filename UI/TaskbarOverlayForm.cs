using System.Drawing.Text;
using System.Runtime.InteropServices;

namespace NetWatch.UI;

/// <summary>
/// A borderless, transparent overlay window that floats over the taskbar.
/// Used to display wide text like "100 KB/s" that physically cannot fit in a NotifyIcon.
/// </summary>
public sealed class TaskbarOverlayForm : Form
{
    private string _speedText = "0 KB/s";
    private bool _overThreshold = false;

    // ── Native APIs ──────────────────────────────────────────────────────────
    [DllImport("user32.dll", SetLastError = true)]
    private static extern IntPtr FindWindow(string lpClassName, string? lpWindowName);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern IntPtr FindWindowEx(IntPtr hwndParent, IntPtr hwndChildAfter, string lpszClass, string? lpszWindow);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetWindowRect(IntPtr hWnd, out RECT lpRect);

    [DllImport("user32.dll")]
    private static extern bool SetWindowPos(IntPtr hWnd, IntPtr hWndInsertAfter, int X, int Y, int cx, int cy, uint uFlags);

    [StructLayout(LayoutKind.Sequential)]
    private struct RECT { public int Left; public int Top; public int Right; public int Bottom; }

    private static readonly IntPtr HWND_TOPMOST = new IntPtr(-1);
    private const uint SWP_NOSIZE = 0x0001;
    private const uint SWP_NOMOVE = 0x0002;
    private const uint SWP_NOACTIVATE = 0x0010;
    // ─────────────────────────────────────────────────────────────────────────

    // Use native layered window flag to prevent the window from taking focus or activating
    protected override CreateParams CreateParams
    {
        get
        {
            var cp = base.CreateParams;
            cp.ExStyle |= 0x80; // WS_EX_TOOLWINDOW (hide from alt-tab)
            cp.ExStyle |= 0x08000000; // WS_EX_NOACTIVATE
            return cp;
        }
    }

    public TaskbarOverlayForm()
    {
        FormBorderStyle = FormBorderStyle.None;
        ShowInTaskbar = false;
        TopMost = true;
        
        // Transparent background
        BackColor = Color.Magenta;
        TransparencyKey = Color.Magenta;

        // Size to fit "999.9 MB/s" in 10pt font
        Size = new Size(80, 40);
        
        DoubleBuffered = true;
    }

    public void UpdateSpeed(double totalMBps, double thresholdMBps)
    {
        _overThreshold = totalMBps > thresholdMBps && thresholdMBps > 0;
        
        if (totalMBps >= 1.0)
            _speedText = $"{totalMBps:F1} MB/s";
        else
            _speedText = $"{totalMBps * 1024:F0} KB/s";

        // Force to stay above taskbar if it got pushed back
        if (Visible)
        {
            SetWindowPos(Handle, HWND_TOPMOST, 0, 0, 0, 0, SWP_NOMOVE | SWP_NOSIZE | SWP_NOACTIVATE);
            Invalidate();
        }
    }

    protected override void OnLoad(EventArgs e)
    {
        base.OnLoad(e);
        Reposition();
    }

    public void Reposition()
    {
        var bounds = Screen.PrimaryScreen!.Bounds;
        var work = Screen.PrimaryScreen.WorkingArea;

        int taskbarHeight = bounds.Height - work.Height;
        if (taskbarHeight <= 0) taskbarHeight = 40; // Fallback

        // Find the native system tray container
        IntPtr trayWnd = FindWindow("Shell_TrayWnd", null);
        IntPtr notifyWnd = FindWindowEx(trayWnd, IntPtr.Zero, "TrayNotifyWnd", null);

        int x = bounds.Width - 220; // Default fallback

        if (notifyWnd != IntPtr.Zero && GetWindowRect(notifyWnd, out RECT rect))
        {
            // Position exactly to the left of the tray area
            x = rect.Left - Width - 8; 
        }

        int y = work.Bottom + (taskbarHeight - Height) / 2;
        Location = new Point(x, y);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        e.Graphics.Clear(BackColor);

        // Native taskbar text styling
        e.Graphics.TextRenderingHint = TextRenderingHint.SingleBitPerPixelGridFit; // Avoid pink anti-aliasing fringes
        
        using var font = new Font("Segoe UI", 9.5f, FontStyle.Regular, GraphicsUnit.Point);
        using var brush = new SolidBrush(_overThreshold ? Color.FromArgb(255, 100, 100) : Color.White);

        var sf = new StringFormat
        {
            Alignment = StringAlignment.Far, // Align right so it grows leftwards
            LineAlignment = StringAlignment.Center
        };

        var rect = new RectangleF(0, 0, Width, Height);
        e.Graphics.DrawString(_speedText, font, brush, rect, sf);
    }
}
