using Microsoft.Toolkit.Uwp.Notifications;

namespace NetWatch.Services;

/// <summary>
/// Wraps Windows Toast Notifications via Microsoft.Toolkit.Uwp.Notifications 7.x.
/// Thread-safe; dispatches on a background thread so callers are never blocked.
/// </summary>
public sealed class ToastNotifier : IDisposable
{
    public void Show(string title, string body)
    {
        Task.Run(() =>
        {
            try
            {
                new ToastContentBuilder()
                    .AddText(title)
                    .AddText(body)
                    .Show();
            }
            catch { /* never crash the polling loop on a notification failure */ }
        });
    }

    public void Dispose()
    {
        try { ToastNotificationManagerCompat.Uninstall(); } catch { }
    }
}
