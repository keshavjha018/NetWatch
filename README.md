# NetWatch

NetWatch is a lightweight Windows desktop application that monitors your network speed and data usage. It features a native-looking taskbar overlay to display real-time bandwidth, along with intelligent alerts for high network consumption and daily data caps.

Built with C# (.NET 8 WinForms) with a focus on low resource usage and zero-elevation requirements.

## Features

- **Live Taskbar Overlay**: Displays total real-time network speed (sum of upload and download) seamlessly on your taskbar, formatted natively (e.g., `120 KB/s` or `1.5 MB/s`).
- **System Tray Menu**: Right-click the tray icon to see exact, separated Download and Upload speeds, as well as total data consumed for the current day.
- **High Bandwidth Alerts**: Get a Windows Toast Notification if your speed exceeds a custom threshold for a sustained period. It intelligently identifies and names the specific process (e.g., `chrome.exe`) consuming the bandwidth using real TCP byte counters (no admin rights required).
- **Daily Data Cap Alerts**: Set a daily data limit (in GB). You'll be alerted if you exceed it. Usage is persisted automatically to a local SQLite database and resets at midnight.
- **Settings Panel**: Easily configure your speed threshold, daily data cap, and "Start with Windows" preference.

## How It Works Under the Hood

### Architecture Data Flow

```mermaid
graph TD
    Timer(("1s Timer")) -->|"Ticks"| TrayApp

    subgraph Data Collection
        TrayApp -->|"Poll"| NetMon["NetworkMonitor"]
        NetMon -->|"Global Interfaces"| IPStats["IPStatistics"]
        
        TrayApp -->|"Poll GlobalDeltas"| ProcNet["ProcessNetTracker"]
        ProcNet -->|"TCP Connections"| TcpTable["GetExtendedTcpTable"]
        ProcNet -->|"Per-Conn Bytes"| EStats["GetPerTcpConnectionEStats"]
    end

    subgraph Analytics & Storage
        NetMon -->|"SpeedUpdate Event"| TrayApp
        ProcNet -->|"Process Bandwidths"| TrayApp
        
        TrayApp -->|"AddProcessBytes"| DailyTrack["DailyUsageTracker"]
        DailyTrack -->|"Flush Every 60s"| SQLite[("UsageDatabase")]
    end

    subgraph Alerts & UI
        TrayApp -->|"OnNewSample"| AlertMgr["AlertManager"]
        DailyTrack -->|"GetProcessTodayTotal"| AlertMgr
        AlertMgr -->|"If Speed > Threshold"| Toaster["ToastNotifier"]
        
        TrayApp -->|"Update UI"| Overlay["TaskbarOverlayForm"]
        TrayApp -->|"Update Menu"| TrayMenu["NotifyIcon Context Menu"]
    end
```

- **Interface Monitoring**: Automatically monitors all active Wi-Fi and Ethernet adapters, ignoring loopback or virtual adapters.
- **Per-Process Attribution**: Uses `GetExtendedTcpTable` combined with `GetPerTcpConnectionEStats` to read actual hardware byte counters per TCP connection. This provides highly accurate, real-time process bandwidth tracking without requiring Administrator privileges or ETW. Unmonitored traffic (e.g. UDP like QUIC) is safely bucketed into an `[UDP/Unmonitored]` process category.
- **Overlay Window**: Because standard Windows tray icons are strictly limited to a 16x16 square grid (which cuts off wide text like `100 KB/s`), NetWatch uses a custom borderless, transparent overlay window that securely anchors itself to the taskbar area for a native look.

## Prerequisites

To build the project from source, you need:
- **Windows 10 or 11**
- **.NET 8.0 SDK** (or later)

## Build Instructions

1. Clone or download the repository to your local machine.
2. Open a terminal (PowerShell or Command Prompt) and navigate to the project directory:
   ```powershell
   cd path\to\netwatch
   ```
3. Build the application for debugging:
   ```powershell
   dotnet build
   ```
4. **Publish as a Single Executable** (Recommended for deployment):
   ```powershell
   dotnet publish -c Release -r win-x64 --self-contained -p:PublishSingleFile=true
   ```

## Installation & Usage

NetWatch does not require a complex installer. It is designed to be a portable, single-file executable.

1. Navigate to the publish directory:
   `bin\Release\net8.0-windows10.0.17763.0\win-x64\publish\`
2. Move `NetWatch.exe` to a permanent location on your system (e.g., `C:\Program Files\NetWatch\` or a utilities folder).
3. Double-click `NetWatch.exe` to run it.
4. Look for the network monitor text overlay on your taskbar (bottom right) and the small monitor icon in your system tray.
5. **Configure Settings**: Right-click the tray icon and select **Settings...**
   - Adjust your *Speed Alert Threshold*.
   - Adjust your *Daily Data Cap*.
   - Check **Start with Windows** to have NetWatch run automatically on boot.

*(Configuration and local SQLite database files are securely stored in `%AppData%\NetWatch`)*

## Constraints & Memory

- **Footprint**: Designed to consume minimal system resources (target < 50 MB RAM).
- **Permissions**: Runs cleanly as a standard user.
- **UI Framework**: Plain WinForms to minimize dependencies.
