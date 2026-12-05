using PumpScada.Core.Models;

namespace PumpScada.Core.Services;

/// <summary>
/// 历史库的"业务侧"扩展：用户、审计、设备台账、班次统计、报警确认。
/// 用 partial 拆文件，避免 HistoryRepository.cs 变成几千行。
/// </summary>
public sealed partial class HistoryRepository
{
    private void InitializeOperations()
    {
        Execute("CREATE TABLE IF NOT EXISTS User (Id INTEGER PRIMARY KEY AUTOINCREMENT, UserName TEXT NOT NULL UNIQUE, DisplayName TEXT NOT NULL, Role INTEGER NOT NULL, PasswordHash TEXT NOT NULL, Salt TEXT NOT NULL, Enabled INTEGER NOT NULL DEFAULT 1, LastLogin TEXT NULL);");
        Execute("CREATE TABLE IF NOT EXISTS Audit (Id INTEGER PRIMARY KEY AUTOINCREMENT, Ts TEXT NOT NULL, User TEXT NOT NULL, Category INTEGER NOT NULL, Action TEXT NOT NULL, Detail TEXT NOT NULL, Success INTEGER NOT NULL);");
        Execute("CREATE INDEX IF NOT EXISTS IX_Audit_Ts ON Audit(Ts);");
        Execute("CREATE TABLE IF NOT EXISTS Device (Key TEXT PRIMARY KEY, Name TEXT NOT NULL, TagId TEXT NOT NULL, TotalSeconds REAL NOT NULL, StartCount INTEGER NOT NULL, FaultCount INTEGER NOT NULL, LastStart TEXT NULL, LastStop TEXT NULL);");
        Execute("CREATE TABLE IF NOT EXISTS Shift (Id INTEGER PRIMARY KEY AUTOINCREMENT, ShiftName TEXT NOT NULL, StartTs TEXT NOT NULL, EndTs TEXT NOT NULL, Volume REAL NOT NULL, Energy REAL NOT NULL, PumpHours REAL NOT NULL);");
        Execute("CREATE INDEX IF NOT EXISTS IX_Shift_Start ON Shift(StartTs);");
    }

    // ---------------- 用户 ----------------

    public List<UserAccount> QueryUsers()
    {
        var list = new List<UserAccount>();
        lock (_sync)
        {
            using var command = _connection.CreateCommand();
            command.CommandText = "SELECT Id, UserName, DisplayName, Role, PasswordHash, Salt, Enabled, LastLogin FROM User ORDER BY Role DESC, UserName;";
            using var reader = command.ExecuteReader();
            while (reader.Read())
            {
                list.Add(new UserAccount
                {
                    Id = reader.GetInt64(0),
                    UserName = reader.GetString(1),
                    DisplayName = reader.GetString(2),
                    Role = (UserRole)reader.GetInt32(3),
                    PasswordHash = reader.GetString(4),
                    Salt = reader.GetString(5),
                    Enabled = reader.GetInt32(6) != 0,
                    LastLogin = reader.IsDBNull(7) ? null : DateTime.TryParse(reader.GetString(7), out var t) ? t : null
                });
            }
        }

        return list;
    }

    public UserAccount? FindUser(string userName)
    {
        lock (_sync)
        {
            using var command = _connection.CreateCommand();
            command.CommandText = "SELECT Id, UserName, DisplayName, Role, PasswordHash, Salt, Enabled, LastLogin FROM User WHERE UserName = $name;";
            command.Parameters.AddWithValue("$name", userName);
            using var reader = command.ExecuteReader();
            if (!reader.Read()) return null;

            return new UserAccount
            {
                Id = reader.GetInt64(0),
                UserName = reader.GetString(1),
                DisplayName = reader.GetString(2),
                Role = (UserRole)reader.GetInt32(3),
                PasswordHash = reader.GetString(4),
                Salt = reader.GetString(5),
                Enabled = reader.GetInt32(6) != 0,
                LastLogin = reader.IsDBNull(7) ? null : DateTime.TryParse(reader.GetString(7), out var t) ? t : null
            };
        }
    }

    public long InsertUser(UserAccount user)
    {
        lock (_sync)
        {
            using var command = _connection.CreateCommand();
            command.CommandText = @"INSERT INTO User (UserName, DisplayName, Role, PasswordHash, Salt, Enabled)
                                    VALUES ($name, $display, $role, $hash, $salt, $enabled);
                                    SELECT last_insert_rowid();";
            command.Parameters.AddWithValue("$name", user.UserName);
            command.Parameters.AddWithValue("$display", user.DisplayName);
            command.Parameters.AddWithValue("$role", (int)user.Role);
            command.Parameters.AddWithValue("$hash", user.PasswordHash);
            command.Parameters.AddWithValue("$salt", user.Salt);
            command.Parameters.AddWithValue("$enabled", user.Enabled ? 1 : 0);
            var id = Convert.ToInt64(command.ExecuteScalar());
            user.Id = id;
            return id;
        }
    }

    public void UpdateUserPassword(long id, string hash, string salt)
    {
        lock (_sync)
        {
            using var command = _connection.CreateCommand();
            command.CommandText = "UPDATE User SET PasswordHash = $hash, Salt = $salt WHERE Id = $id;";
            command.Parameters.AddWithValue("$hash", hash);
            command.Parameters.AddWithValue("$salt", salt);
            command.Parameters.AddWithValue("$id", id);
            command.ExecuteNonQuery();
        }
    }

    public void UpdateUserEnabled(long id, bool enabled)
    {
        lock (_sync)
        {
            using var command = _connection.CreateCommand();
            command.CommandText = "UPDATE User SET Enabled = $enabled WHERE Id = $id;";
            command.Parameters.AddWithValue("$enabled", enabled ? 1 : 0);
            command.Parameters.AddWithValue("$id", id);
            command.ExecuteNonQuery();
        }
    }

    public void TouchUserLogin(long id, DateTime time)
    {
        lock (_sync)
        {
            using var command = _connection.CreateCommand();
            command.CommandText = "UPDATE User SET LastLogin = $ts WHERE Id = $id;";
            command.Parameters.AddWithValue("$ts", time.ToString(TimeFormat));
            command.Parameters.AddWithValue("$id", id);
            command.ExecuteNonQuery();
        }
    }

    // ---------------- 审计 ----------------

    public void InsertAudit(AuditEntry entry)
    {
        lock (_sync)
        {
            using var command = _connection.CreateCommand();
            command.CommandText = @"INSERT INTO Audit (Ts, User, Category, Action, Detail, Success)
                                    VALUES ($ts, $user, $category, $action, $detail, $success);";
            command.Parameters.AddWithValue("$ts", entry.Time.ToString(TimeFormat));
            command.Parameters.AddWithValue("$user", entry.User);
            command.Parameters.AddWithValue("$category", (int)entry.Category);
            command.Parameters.AddWithValue("$action", entry.Action);
            command.Parameters.AddWithValue("$detail", entry.Detail);
            command.Parameters.AddWithValue("$success", entry.Success ? 1 : 0);
            command.ExecuteNonQuery();
        }
    }

    public List<AuditEntry> QueryAudit(DateTime from, DateTime to, int limit = 500)
    {
        var list = new List<AuditEntry>();
        lock (_sync)
        {
            using var command = _connection.CreateCommand();
            command.CommandText = @"SELECT Id, Ts, User, Category, Action, Detail, Success
                                    FROM Audit WHERE Ts >= $from AND Ts <= $to
                                    ORDER BY Id DESC LIMIT $limit;";
            command.Parameters.AddWithValue("$from", from.ToString(TimeFormat));
            command.Parameters.AddWithValue("$to", to.ToString(TimeFormat));
            command.Parameters.AddWithValue("$limit", limit);
            using var reader = command.ExecuteReader();
            while (reader.Read())
            {
                list.Add(new AuditEntry
                {
                    DbId = reader.GetInt64(0),
                    Time = DateTime.TryParse(reader.GetString(1), out var t) ? t : DateTime.MinValue,
                    User = reader.GetString(2),
                    Category = (AuditCategory)reader.GetInt32(3),
                    Action = reader.GetString(4),
                    Detail = reader.GetString(5),
                    Success = reader.GetInt32(6) != 0
                });
            }
        }

        return list;
    }

    // ---------------- 设备台账 ----------------

    public List<DeviceRuntime> QueryDevices()
    {
        var list = new List<DeviceRuntime>();
        lock (_sync)
        {
            using var command = _connection.CreateCommand();
            command.CommandText = "SELECT Key, Name, TagId, TotalSeconds, StartCount, FaultCount, LastStart, LastStop FROM Device ORDER BY Key;";
            using var reader = command.ExecuteReader();
            while (reader.Read())
            {
                list.Add(new DeviceRuntime
                {
                    Key = reader.GetString(0),
                    Name = reader.GetString(1),
                    TagId = reader.GetString(2),
                    TotalSeconds = reader.GetDouble(3),
                    StartCount = reader.GetInt32(4),
                    FaultCount = reader.GetInt32(5),
                    LastStart = reader.IsDBNull(6) ? null : DateTime.TryParse(reader.GetString(6), out var s) ? s : null,
                    LastStop = reader.IsDBNull(7) ? null : DateTime.TryParse(reader.GetString(7), out var e) ? e : null
                });
            }
        }

        return list;
    }

    public void SaveDevice(DeviceRuntime device)
    {
        lock (_sync)
        {
            using var command = _connection.CreateCommand();
            command.CommandText = @"INSERT INTO Device (Key, Name, TagId, TotalSeconds, StartCount, FaultCount, LastStart, LastStop)
                                    VALUES ($key, $name, $tag, $seconds, $starts, $faults, $lastStart, $lastStop)
                                    ON CONFLICT(Key) DO UPDATE SET
                                        Name = excluded.Name,
                                        TagId = excluded.TagId,
                                        TotalSeconds = excluded.TotalSeconds,
                                        StartCount = excluded.StartCount,
                                        FaultCount = excluded.FaultCount,
                                        LastStart = excluded.LastStart,
                                        LastStop = excluded.LastStop;";
            command.Parameters.AddWithValue("$key", device.Key);
            command.Parameters.AddWithValue("$name", device.Name);
            command.Parameters.AddWithValue("$tag", device.TagId);
            command.Parameters.AddWithValue("$seconds", device.TotalSeconds);
            command.Parameters.AddWithValue("$starts", device.StartCount);
            command.Parameters.AddWithValue("$faults", device.FaultCount);
            command.Parameters.AddWithValue("$lastStart", (object?)device.LastStart?.ToString(TimeFormat) ?? DBNull.Value);
            command.Parameters.AddWithValue("$lastStop", (object?)device.LastStop?.ToString(TimeFormat) ?? DBNull.Value);
            command.ExecuteNonQuery();
        }
    }

    // ---------------- 班次 ----------------

    public void InsertShift(ShiftSummary summary)
    {
        lock (_sync)
        {
            using var command = _connection.CreateCommand();
            command.CommandText = @"INSERT INTO Shift (ShiftName, StartTs, EndTs, Volume, Energy, PumpHours)
                                    VALUES ($name, $start, $end, $volume, $energy, $hours);";
            command.Parameters.AddWithValue("$name", summary.ShiftName);
            command.Parameters.AddWithValue("$start", summary.Start.ToString(TimeFormat));
            command.Parameters.AddWithValue("$end", summary.End.ToString(TimeFormat));
            command.Parameters.AddWithValue("$volume", summary.Volume);
            command.Parameters.AddWithValue("$energy", summary.EnergyKwh);
            command.Parameters.AddWithValue("$hours", summary.PumpHours);
            command.ExecuteNonQuery();
        }
    }

    public List<ShiftSummary> QueryShifts(DateTime from, DateTime to, int limit = 60)
    {
        var list = new List<ShiftSummary>();
        lock (_sync)
        {
            using var command = _connection.CreateCommand();
            command.CommandText = @"SELECT ShiftName, StartTs, EndTs, Volume, Energy, PumpHours
                                    FROM Shift WHERE EndTs >= $from AND StartTs <= $to
                                    ORDER BY StartTs DESC LIMIT $limit;";
            command.Parameters.AddWithValue("$from", from.ToString(TimeFormat));
            command.Parameters.AddWithValue("$to", to.ToString(TimeFormat));
            command.Parameters.AddWithValue("$limit", limit);
            using var reader = command.ExecuteReader();
            while (reader.Read())
            {
                list.Add(new ShiftSummary
                {
                    ShiftName = reader.GetString(0),
                    Start = DateTime.TryParse(reader.GetString(1), out var s) ? s : DateTime.MinValue,
                    End = DateTime.TryParse(reader.GetString(2), out var e) ? e : DateTime.MinValue,
                    Volume = reader.GetDouble(3),
                    EnergyKwh = reader.GetDouble(4),
                    PumpHours = reader.GetDouble(5)
                });
            }
        }

        return list;
    }

    // ---------------- 报警确认 ----------------

    public void AckAlarm(long id, DateTime time, string user)
    {
        if (id <= 0) return;
        lock (_sync)
        {
            using var command = _connection.CreateCommand();
            command.CommandText = "UPDATE Alarm SET AckTs = $ts, AckUser = $user WHERE Id = $id;";
            command.Parameters.AddWithValue("$ts", time.ToString(TimeFormat));
            command.Parameters.AddWithValue("$user", user);
            command.Parameters.AddWithValue("$id", id);
            command.ExecuteNonQuery();
        }
    }

    /// <summary>报警统计：总数、未确认数、紧急数，用于首页 KPI。</summary>
    public (int Total, int Unacked, int Critical) GetAlarmStats(DateTime from, DateTime to)
    {
        lock (_sync)
        {
            using var command = _connection.CreateCommand();
            command.CommandText = @"SELECT COUNT(*),
                                           SUM(CASE WHEN AckTs IS NULL THEN 1 ELSE 0 END),
                                           SUM(CASE WHEN Level >= 3 THEN 1 ELSE 0 END)
                                    FROM Alarm WHERE Ts >= $from AND Ts <= $to;";
            command.Parameters.AddWithValue("$from", from.ToString(TimeFormat));
            command.Parameters.AddWithValue("$to", to.ToString(TimeFormat));
            using var reader = command.ExecuteReader();
            if (!reader.Read()) return (0, 0, 0);
            var total = reader.GetInt32(0);
            var unacked = reader.IsDBNull(1) ? 0 : reader.GetInt32(1);
            var critical = reader.IsDBNull(2) ? 0 : reader.GetInt32(2);
            return (total, unacked, critical);
        }
    }
}
