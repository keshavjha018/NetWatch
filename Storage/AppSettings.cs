namespace NetWatch.Storage;

public sealed class AppSettings
{
    public double SpeedThresholdMBps { get; set; } = 5.0;
    public double DailyCapGB { get; set; } = 10.0;
    public bool StartWithWindows { get; set; } = false;
}
