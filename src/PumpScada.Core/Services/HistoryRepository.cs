using Microsoft.Data.Sqlite;
using PumpScada.Core.Models;

namespace PumpScada.Core.Services;

/// <summary>
/// 历史数据仓库（SQLite 单文件，免安装）。
/// 生产环境把连接串换成 SQL Server 即可，SQL 基本不用改。
/// </summary>
public sealed partial class HistoryRepository : IDisposable
{
    private const string TimeFormat = "yyyy-MM-dd HH:mm:ss.fff";

    private readonly SqliteConnection _connection;
    private readonly object _sync = new();

    public HistoryRepository(string dbPath)
    {
        DbPath = dbPath;
        var dir = Path.GetDirectoryName(dbPath);
        if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);

        var builder = new SqliteConnectionStringBuilder
        {
            DataSource = dbPath,
            Mode = SqliteOpenMode.ReadWriteCreate,
            Cache = SqliteCacheMode.Shared
        };

        _connection = new SqliteConnection(builder.ToString());
        _connection.Open();
        Initialize();
    }

    public string DbPath { get; }

    private void Initialize()
    {
        Execute("CREATE TABLE IF NOT EXISTS Sample (Id INTEGER PRIMARY KEY AUTOINCREMENT, TagId TEXT NOT NULL, Ts TEXT NOT NULL, Value REAL NOT NULL);");
        Execute("CREATE INDEX IF NOT EXISTS IX_Sample_Tag_Ts ON Sample(TagId, Ts);");
        Execute("CREATE TABLE IF NOT EXISTS Alarm (Id INTEGER PRIMARY KEY AUTOINCREMENT, Ts TEXT NOT NULL, ClearedTs TEXT NULL, TagId TEXT NOT NULL, TagName TEXT NOT NULL, Level INTEGER NOT NULL, Message TEXT NOT NULL, Value REAL NOT NULL);");
        Execute("CREATE INDEX IF NOT EXISTS IX_Alarm_Ts ON Alarm(Ts);");

        // 老库升级：早期版本没有确认字段，用 ALTER 补上，避免用户升级后要删库。
        EnsureColumn("Alarm", "AckTs", "TEXT NULL");
        EnsureColumn("Alarm", "AckUser", "TEXT NULL");

        InitializeOperations();
    }

    private void EnsureColumn(string table, string column, string definition)
    {
        using var command = _connection.CreateCommand();
        command.CommandText = $"PRAGMA table_info({table});";
        using var reader = command.ExecuteReader();
        var exists = false;
        while (reader.Read())
        {
            if (string.Equals(reader.GetString(1), column, StringComparison.OrdinalIgnoreCase))
            {
                exists = true;
                break;
            }
        }

        reader.Close();
        if (!exists)
        {
            Execute($"ALTER TABLE {table} ADD COLUMN {column} {definition};");
        }
    }

    public void InsertSamples(IEnumerable<(string TagId, DateTime Timestamp, double Value)> samples)
    {
        lock (_sync)
        {
            using var transaction = _connection.BeginTransaction();
            using var command = _connection.CreateCommand();
            command.Transaction = transaction;
            command.CommandText = "INSERT INTO Sample (TagId, Ts, Value) VALUES ($tag, $ts, $value);";
            var tagParam = command.Parameters.Add("$tag", SqliteType.Text);
            var tsParam = command.Parameters.Add("$ts", SqliteType.Text);
            var valueParam = command.Parameters.Add("$value", SqliteType.Real);

            foreach (var sample in samples)
            {
                tagParam.Value = sample.TagId;
                tsParam.Value = sample.Timestamp.ToString(TimeFormat);
                valueParam.Value = sample.Value;
                command.ExecuteNonQuery();
            }

            transaction.Commit();
        }
    }

    public long InsertAlarm(AlarmRecord record)
    {
        lock (_sync)
        {
            using var command = _connection.CreateCommand();
            command.CommandText = @"INSERT INTO Alarm (Ts, TagId, TagName, Level, Message, Value)
                                    VALUES ($ts, $tagId, $tagName, $level, $message, $value);
                                    SELECT last_insert_rowid();";
            command.Parameters.AddWithValue("$ts", record.Time.ToString(TimeFormat));
            command.Parameters.AddWithValue("$tagId", record.TagId);
            command.Parameters.AddWithValue("$tagName", record.TagName);
            command.Parameters.AddWithValue("$level", (int)record.Level);
            command.Parameters.AddWithValue("$message", record.Message);
            command.Parameters.AddWithValue("$value", record.Value);

            var id = Convert.ToInt64(command.ExecuteScalar());
            record.DbId = id;
            return id;
        }
    }

    public void MarkAlarmCleared(long id, DateTime clearedAt)
    {
        if (id <= 0) return;

        lock (_sync)
        {
            using var command = _connection.CreateCommand();
            command.CommandText = "UPDATE Alarm SET ClearedTs = $ts WHERE Id = $id;";
            command.Parameters.AddWithValue("$ts", clearedAt.ToString(TimeFormat));
            command.Parameters.AddWithValue("$id", id);
            command.ExecuteNonQuery();
        }
    }

    /// <summary>按时间范围查询历史曲线，自动抽稀到 maxPoints 个点，避免一次画几万个点卡死界面。</summary>
    public List<(DateTime Timestamp, double Value)> QuerySamples(string tagId, DateTime from, DateTime to, int maxPoints = 1500)
    {
        var result = new List<(DateTime, double)>();

        lock (_sync)
        {
            using var command = _connection.CreateCommand();
            command.CommandText = "SELECT Ts, Value FROM Sample WHERE TagId = $tag AND Ts >= $from AND Ts <= $to ORDER BY Ts;";
            command.Parameters.AddWithValue("$tag", tagId);
            command.Parameters.AddWithValue("$from", from.ToString(TimeFormat));
            command.Parameters.AddWithValue("$to", to.ToString(TimeFormat));

            using var reader = command.ExecuteReader();
            while (reader.Read())
            {
                if (DateTime.TryParse(reader.GetString(0), out var ts))
                {
                    result.Add((ts, reader.GetDouble(1)));
                }
            }
        }

        if (result.Count <= maxPoints) return result;

        var step = (int)Math.Ceiling(result.Count / (double)maxPoints);
        return result.Where((_, index) => index % step == 0).ToList();
    }

    public List<AlarmRecord> QueryAlarms(DateTime from, DateTime to, int limit = 1000)
    {
        var result = new List<AlarmRecord>();

        lock (_sync)
        {
            using var command = _connection.CreateCommand();
            command.CommandText = @"SELECT Id, Ts, ClearedTs, TagId, TagName, Level, Message, Value, AckTs, AckUser
                                    FROM Alarm WHERE Ts >= $from AND Ts <= $to
                                    ORDER BY Id DESC LIMIT $limit;";
            command.Parameters.AddWithValue("$from", from.ToString(TimeFormat));
            command.Parameters.AddWithValue("$to", to.ToString(TimeFormat));
            command.Parameters.AddWithValue("$limit", limit);

            using var reader = command.ExecuteReader();
            while (reader.Read())
            {
                var record = new AlarmRecord
                {
                    DbId = reader.GetInt64(0),
                    Time = DateTime.TryParse(reader.GetString(1), out var ts) ? ts : DateTime.MinValue,
                    TagId = reader.GetString(3),
                    TagName = reader.GetString(4),
                    Level = (AlarmLevel)reader.GetInt32(5),
                    Message = reader.GetString(6),
                    Value = reader.GetDouble(7),
                    IsActive = reader.IsDBNull(2),
                    AckUser = reader.IsDBNull(9) ? string.Empty : reader.GetString(9)
                };

                if (!reader.IsDBNull(8) && DateTime.TryParse(reader.GetString(8), out var ack))
                {
                    record.AckAt = ack;
                }

                if (!reader.IsDBNull(2) && DateTime.TryParse(reader.GetString(2), out var cleared))
                {
                    record.ClearedAt = cleared;
                    record.IsActive = false;
                }

                result.Add(record);
            }
        }

        return result;
    }

    public void Purge(int retentionDays)
    {
        if (retentionDays <= 0) return;

        var threshold = DateTime.Now.AddDays(-retentionDays).ToString(TimeFormat);
        lock (_sync)
        {
            using var command = _connection.CreateCommand();
            command.CommandText = "DELETE FROM Sample WHERE Ts < $ts;";
            command.Parameters.AddWithValue("$ts", threshold);
            command.ExecuteNonQuery();
        }
    }

    public long CountSamples()
    {
        lock (_sync)
        {
            using var command = _connection.CreateCommand();
            command.CommandText = "SELECT COUNT(*) FROM Sample;";
            return Convert.ToInt64(command.ExecuteScalar());
        }
    }

    private void Execute(string sql)
    {
        using var command = _connection.CreateCommand();
        command.CommandText = sql;
        command.ExecuteNonQuery();
    }

    public void Dispose()
    {
        lock (_sync)
        {
            _connection.Close();
            _connection.Dispose();
        }
    }
}


