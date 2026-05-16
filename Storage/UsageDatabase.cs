using Microsoft.Data.Sqlite;

namespace NetWatch.Storage;

public sealed class UsageDatabase : IDisposable
{
    private static readonly string DbPath =
        Path.Combine(SettingsManager.AppDataDir, "netwatch.db");

    private readonly SqliteConnection _conn;

    public UsageDatabase()
    {
        Directory.CreateDirectory(SettingsManager.AppDataDir);
        _conn = new SqliteConnection($"Data Source={DbPath}");
        _conn.Open();
        Pragma("journal_mode", "WAL");
        Pragma("synchronous", "NORMAL");
        InitSchema();
    }

    private void Pragma(string name, string value)
    {
        using var cmd = _conn.CreateCommand();
        cmd.CommandText = $"PRAGMA {name} = {value}";
        cmd.ExecuteNonQuery();
    }

    private void InitSchema()
    {
        using var cmd = _conn.CreateCommand();
        cmd.CommandText = @"
            CREATE TABLE IF NOT EXISTS daily_usage (
                date         TEXT NOT NULL,
                process_name TEXT NOT NULL,
                bytes_sent   INTEGER NOT NULL DEFAULT 0,
                bytes_recv   INTEGER NOT NULL DEFAULT 0,
                PRIMARY KEY (date, process_name)
            );
            CREATE TABLE IF NOT EXISTS daily_totals (
                date             TEXT PRIMARY KEY,
                total_bytes_sent INTEGER NOT NULL DEFAULT 0,
                total_bytes_recv INTEGER NOT NULL DEFAULT 0,
                cap_alert_fired  INTEGER NOT NULL DEFAULT 0
            );";
        cmd.ExecuteNonQuery();
    }

    public (long sent, long recv, bool capFired) GetTodayTotals(string date)
    {
        using var cmd = _conn.CreateCommand();
        cmd.CommandText = "SELECT total_bytes_sent, total_bytes_recv, cap_alert_fired FROM daily_totals WHERE date=$d";
        cmd.Parameters.AddWithValue("$d", date);
        using var r = cmd.ExecuteReader();
        return r.Read() ? (r.GetInt64(0), r.GetInt64(1), r.GetInt64(2) == 1) : (0, 0, false);
    }

    public void UpsertDailyTotals(string date, long sent, long recv, bool capFired)
    {
        using var cmd = _conn.CreateCommand();
        cmd.CommandText = @"
            INSERT INTO daily_totals (date, total_bytes_sent, total_bytes_recv, cap_alert_fired)
            VALUES ($d,$s,$r,$f)
            ON CONFLICT(date) DO UPDATE SET
                total_bytes_sent=$s, total_bytes_recv=$r, cap_alert_fired=$f";
        cmd.Parameters.AddWithValue("$d", date);
        cmd.Parameters.AddWithValue("$s", sent);
        cmd.Parameters.AddWithValue("$r", recv);
        cmd.Parameters.AddWithValue("$f", capFired ? 1 : 0);
        cmd.ExecuteNonQuery();
    }

    public void ResetDayTotals(string date)
    {
        using var cmd = _conn.CreateCommand();
        cmd.CommandText = "DELETE FROM daily_totals WHERE date=$d; DELETE FROM daily_usage WHERE date=$d;";
        cmd.Parameters.AddWithValue("$d", date);
        cmd.ExecuteNonQuery();
    }

    public long GetProcessTodayTotal(string date, string processName)
    {
        using var cmd = _conn.CreateCommand();
        cmd.CommandText = "SELECT (bytes_sent + bytes_recv) FROM daily_usage WHERE date=$d AND process_name=$p";
        cmd.Parameters.AddWithValue("$d", date);
        cmd.Parameters.AddWithValue("$p", processName);
        using var r = cmd.ExecuteReader();
        return r.Read() ? r.GetInt64(0) : 0;
    }

    public void UpsertProcessDailyTotal(string date, string processName, long bytes)
    {
        using var cmd = _conn.CreateCommand();
        // Store total process bytes in bytes_sent for simplicity.
        cmd.CommandText = @"
            INSERT INTO daily_usage (date, process_name, bytes_sent, bytes_recv)
            VALUES ($d, $p, $b, 0)
            ON CONFLICT(date, process_name) DO UPDATE SET
                bytes_sent = $b";

        cmd.Parameters.AddWithValue("$d", date);
        cmd.Parameters.AddWithValue("$p", processName);
        cmd.Parameters.AddWithValue("$b", bytes);
        cmd.ExecuteNonQuery();
    }

    public void Dispose()
    {
        _conn.Close();
        _conn.Dispose();
    }
}
