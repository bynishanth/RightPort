using System.Text.Json;
using Microsoft.Data.Sqlite;
using RightPort.Core.Models;

namespace RightPort.Core.Storage;

/// <summary>
/// Offline-only SQLite WAL database stored under %LOCALAPPDATA%\RightPort\rightport.db.
/// All queries are strictly parameterized. Supports full export, per-device forget, and wipe.
/// </summary>
public sealed class RightPortDatabase : IDisposable
{
    private readonly string _connectionString;
    private readonly object _lock = new();
    private SqliteConnection? _connection;

    public string DatabasePath { get; }

    public RightPortDatabase(string databasePath)
    {
        DatabasePath = databasePath;
        var dir = Path.GetDirectoryName(databasePath);
        if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
        _connectionString = new SqliteConnectionStringBuilder
        {
            DataSource = databasePath,
            Mode = SqliteOpenMode.ReadWriteCreate,
            Cache = SqliteCacheMode.Shared
        }.ToString();
    }

    private SqliteConnection GetOpenConnection()
    {
        if (_connection == null)
        {
            _connection = new SqliteConnection(_connectionString);
            _connection.Open();
        }
        else if (_connection.State != System.Data.ConnectionState.Open)
        {
            _connection.Open();
        }
        return _connection;
    }

    public void Initialize()
    {
        lock (_lock)
        {
            var conn = GetOpenConnection();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = """
                PRAGMA journal_mode = WAL;
                PRAGMA synchronous = NORMAL;
                PRAGMA foreign_keys = ON;

                CREATE TABLE IF NOT EXISTS device_profiles (
                    identity_key TEXT PRIMARY KEY,
                    default_name TEXT NOT NULL,
                    custom_name TEXT,
                    manufacturer TEXT NOT NULL DEFAULT '',
                    vendor_id INTEGER NOT NULL,
                    product_id INTEGER NOT NULL,
                    category INTEGER NOT NULL,
                    has_unique_serial INTEGER NOT NULL,
                    is_identity_ambiguous INTEGER NOT NULL,
                    first_connected_at TEXT NOT NULL,
                    last_connected_at TEXT NOT NULL,
                    highest_observed_speed INTEGER NOT NULL,
                    highest_reported_capability INTEGER NOT NULL,
                    best_observed_port_key TEXT,
                    best_measured_port_key TEXT,
                    best_measured_read_mbps REAL,
                    best_measured_write_mbps REAL,
                    connection_count INTEGER NOT NULL DEFAULT 0,
                    disconnect_count INTEGER NOT NULL DEFAULT 0,
                    unexpected_disconnect_count INTEGER NOT NULL DEFAULT 0
                );

                CREATE TABLE IF NOT EXISTS connection_events (
                    id INTEGER PRIMARY KEY AUTOINCREMENT,
                    device_identity_key TEXT NOT NULL,
                    device_name TEXT NOT NULL,
                    category INTEGER NOT NULL,
                    event_type TEXT NOT NULL,
                    physical_port_key TEXT NOT NULL,
                    logical_port_key TEXT NOT NULL,
                    port_label TEXT,
                    negotiated_speed INTEGER NOT NULL,
                    device_capability INTEGER NOT NULL,
                    hub_depth INTEGER NOT NULL,
                    parent_hub_name TEXT,
                    drive_letter TEXT,
                    cable_label TEXT,
                    severity INTEGER NOT NULL,
                    summary TEXT,
                    timestamp TEXT NOT NULL
                );
                CREATE INDEX IF NOT EXISTS idx_events_device ON connection_events(device_identity_key);
                CREATE INDEX IF NOT EXISTS idx_events_ts ON connection_events(timestamp DESC);

                CREATE TABLE IF NOT EXISTS port_mappings (
                    physical_port_key TEXT PRIMARY KEY,
                    label TEXT NOT NULL,
                    side INTEGER NOT NULL,
                    position REAL NOT NULL,
                    connector_type INTEGER NOT NULL,
                    is_external_hub INTEGER NOT NULL,
                    is_user_mapped INTEGER NOT NULL,
                    merged_logical_keys_json TEXT NOT NULL,
                    highest_verified_speed TEXT,
                    notes TEXT,
                    updated_at TEXT NOT NULL
                );

                CREATE TABLE IF NOT EXISTS benchmarks (
                    id INTEGER PRIMARY KEY AUTOINCREMENT,
                    device_identity_key TEXT NOT NULL,
                    device_name TEXT NOT NULL,
                    physical_port_key TEXT NOT NULL,
                    port_label TEXT,
                    setup_label TEXT NOT NULL,
                    cable_label TEXT NOT NULL DEFAULT '',
                    hub_depth INTEGER NOT NULL,
                    connection_path TEXT NOT NULL,
                    negotiated_speed INTEGER NOT NULL,
                    test_size_bytes INTEGER NOT NULL,
                    preset TEXT NOT NULL,
                    write_test_performed INTEGER NOT NULL,
                    used_unbuffered_io INTEGER NOT NULL,
                    integrity_verified INTEGER NOT NULL,
                    read_avg_mbps REAL NOT NULL,
                    read_peak_mbps REAL NOT NULL,
                    write_avg_mbps REAL,
                    write_peak_mbps REAL,
                    consistency_percent REAL NOT NULL,
                    duration_seconds REAL NOT NULL,
                    test_conditions TEXT NOT NULL,
                    timestamp TEXT NOT NULL,
                    read_samples_json TEXT NOT NULL,
                    write_samples_json TEXT NOT NULL
                );
                CREATE INDEX IF NOT EXISTS idx_bench_device ON benchmarks(device_identity_key);
                """;
            cmd.ExecuteNonQuery();
        }
    }

    public void UpsertDeviceProfile(DeviceProfileRecord profile)
    {
        lock (_lock)
        {
            var conn = GetOpenConnection();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = """
                INSERT INTO device_profiles (
                    identity_key, default_name, custom_name, manufacturer, vendor_id, product_id,
                    category, has_unique_serial, is_identity_ambiguous, first_connected_at, last_connected_at,
                    highest_observed_speed, highest_reported_capability, best_observed_port_key,
                    best_measured_port_key, best_measured_read_mbps, best_measured_write_mbps,
                    connection_count, disconnect_count, unexpected_disconnect_count
                ) VALUES (
                    $id, $dname, $cname, $mfg, $vid, $pid,
                    $cat, $uniq, $ambig, $first, $last,
                    $hobs, $hcap, $bobs,
                    $bmeas, $bread, $bwrite,
                    $ccnt, $dcnt, $ucnt
                )
                ON CONFLICT(identity_key) DO UPDATE SET
                    default_name = excluded.default_name,
                    custom_name = COALESCE(device_profiles.custom_name, excluded.custom_name),
                    manufacturer = CASE WHEN excluded.manufacturer <> '' THEN excluded.manufacturer ELSE device_profiles.manufacturer END,
                    category = excluded.category,
                    last_connected_at = excluded.last_connected_at,
                    highest_observed_speed = MAX(device_profiles.highest_observed_speed, excluded.highest_observed_speed),
                    highest_reported_capability = MAX(device_profiles.highest_reported_capability, excluded.highest_reported_capability),
                    best_observed_port_key = CASE WHEN excluded.highest_observed_speed >= device_profiles.highest_observed_speed AND excluded.best_observed_port_key IS NOT NULL
                                                  THEN excluded.best_observed_port_key ELSE device_profiles.best_observed_port_key END,
                    best_measured_port_key = CASE WHEN COALESCE(excluded.best_measured_read_mbps, -1) > COALESCE(device_profiles.best_measured_read_mbps, -1)
                                                  THEN excluded.best_measured_port_key ELSE device_profiles.best_measured_port_key END,
                    best_measured_read_mbps = MAX(COALESCE(device_profiles.best_measured_read_mbps, -1), COALESCE(excluded.best_measured_read_mbps, -1)),
                    best_measured_write_mbps = MAX(COALESCE(device_profiles.best_measured_write_mbps, -1), COALESCE(excluded.best_measured_write_mbps, -1)),
                    connection_count = MAX(device_profiles.connection_count, excluded.connection_count),
                    disconnect_count = MAX(device_profiles.disconnect_count, excluded.disconnect_count),
                    unexpected_disconnect_count = MAX(device_profiles.unexpected_disconnect_count, excluded.unexpected_disconnect_count);
                """;
            cmd.Parameters.AddWithValue("$id", profile.IdentityKey);
            cmd.Parameters.AddWithValue("$dname", profile.DefaultName);
            cmd.Parameters.AddWithValue("$cname", (object?)profile.CustomName ?? DBNull.Value);
            cmd.Parameters.AddWithValue("$mfg", profile.Manufacturer);
            cmd.Parameters.AddWithValue("$vid", profile.VendorId);
            cmd.Parameters.AddWithValue("$pid", profile.ProductId);
            cmd.Parameters.AddWithValue("$cat", (int)profile.Category);
            cmd.Parameters.AddWithValue("$uniq", profile.HasUniqueSerial ? 1 : 0);
            cmd.Parameters.AddWithValue("$ambig", profile.IsIdentityAmbiguous ? 1 : 0);
            cmd.Parameters.AddWithValue("$first", profile.FirstConnectedAt.ToString("O"));
            cmd.Parameters.AddWithValue("$last", profile.LastConnectedAt.ToString("O"));
            cmd.Parameters.AddWithValue("$hobs", (int)profile.HighestObservedSpeed);
            cmd.Parameters.AddWithValue("$hcap", (int)profile.HighestReportedCapability);
            cmd.Parameters.AddWithValue("$bobs", (object?)profile.BestObservedPortKey ?? DBNull.Value);
            cmd.Parameters.AddWithValue("$bmeas", (object?)profile.BestMeasuredPortKey ?? DBNull.Value);
            cmd.Parameters.AddWithValue("$bread", profile.BestMeasuredReadMBps.HasValue ? profile.BestMeasuredReadMBps.Value : DBNull.Value);
            cmd.Parameters.AddWithValue("$bwrite", profile.BestMeasuredWriteMBps.HasValue ? profile.BestMeasuredWriteMBps.Value : DBNull.Value);
            cmd.Parameters.AddWithValue("$ccnt", profile.ConnectionCount);
            cmd.Parameters.AddWithValue("$dcnt", profile.DisconnectCount);
            cmd.Parameters.AddWithValue("$ucnt", profile.UnexpectedDisconnectCount);
            cmd.ExecuteNonQuery();
        }
    }

    public void SetCustomDeviceName(string identityKey, string? customName)
    {
        lock (_lock)
        {
            var conn = GetOpenConnection();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = "UPDATE device_profiles SET custom_name = $name WHERE identity_key = $id;";
            cmd.Parameters.AddWithValue("$id", identityKey);
            cmd.Parameters.AddWithValue("$name", string.IsNullOrWhiteSpace(customName) ? DBNull.Value : customName.Trim());
            cmd.ExecuteNonQuery();
        }
    }

    public List<DeviceProfileRecord> GetDeviceProfiles()
    {
        lock (_lock)
        {
            var list = new List<DeviceProfileRecord>();
            var conn = GetOpenConnection();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = "SELECT * FROM device_profiles ORDER BY last_connected_at DESC;";
            using var r = cmd.ExecuteReader();
            while (r.Read())
            {
                double? bRead = r.IsDBNull(15) ? null : r.GetDouble(15);
                double? bWrite = r.IsDBNull(16) ? null : r.GetDouble(16);
                list.Add(new DeviceProfileRecord
                {
                    IdentityKey = r.GetString(0),
                    DefaultName = r.GetString(1),
                    CustomName = r.IsDBNull(2) ? null : r.GetString(2),
                    Manufacturer = r.GetString(3),
                    VendorId = (ushort)r.GetInt32(4),
                    ProductId = (ushort)r.GetInt32(5),
                    Category = (UsbDeviceCategory)r.GetInt32(6),
                    HasUniqueSerial = r.GetInt32(7) == 1,
                    IsIdentityAmbiguous = r.GetInt32(8) == 1,
                    FirstConnectedAt = DateTimeOffset.Parse(r.GetString(9)),
                    LastConnectedAt = DateTimeOffset.Parse(r.GetString(10)),
                    HighestObservedSpeed = (UsbSpeedCategory)r.GetInt32(11),
                    HighestReportedCapability = (UsbSpeedCategory)r.GetInt32(12),
                    BestObservedPortKey = r.IsDBNull(13) ? null : r.GetString(13),
                    BestMeasuredPortKey = r.IsDBNull(14) ? null : r.GetString(14),
                    BestMeasuredReadMBps = bRead is >= 0 ? bRead : null,
                    BestMeasuredWriteMBps = bWrite is >= 0 ? bWrite : null,
                    ConnectionCount = r.GetInt32(17),
                    DisconnectCount = r.GetInt32(18),
                    UnexpectedDisconnectCount = r.GetInt32(19)
                });
            }
            return list;
        }
    }

    public void AddConnectionEvents(IEnumerable<ConnectionEventRecord> events)
    {
        lock (_lock)
        {
            var conn = GetOpenConnection();
            using var tx = conn.BeginTransaction();
            using var cmd = conn.CreateCommand();
            cmd.Transaction = tx;
            cmd.CommandText = """
                INSERT INTO connection_events (
                    device_identity_key, device_name, category, event_type,
                    physical_port_key, logical_port_key, port_label, negotiated_speed,
                    device_capability, hub_depth, parent_hub_name, drive_letter,
                    cable_label, severity, summary, timestamp
                ) VALUES (
                    $did, $dname, $cat, $etype,
                    $pk, $lk, $plabel, $nspeed,
                    $dcap, $hdepth, $phub, $dlet,
                    $cable, $sev, $sum, $ts
                );
                """;
            foreach (var ev in events)
            {
                cmd.Parameters.Clear();
                cmd.Parameters.AddWithValue("$did", ev.DeviceIdentityKey);
                cmd.Parameters.AddWithValue("$dname", ev.DeviceName);
                cmd.Parameters.AddWithValue("$cat", (int)ev.Category);
                cmd.Parameters.AddWithValue("$etype", ev.EventType);
                cmd.Parameters.AddWithValue("$pk", ev.PhysicalPortKey);
                cmd.Parameters.AddWithValue("$lk", ev.LogicalPortKey);
                cmd.Parameters.AddWithValue("$plabel", (object?)ev.PortLabel ?? DBNull.Value);
                cmd.Parameters.AddWithValue("$nspeed", (int)ev.NegotiatedSpeed);
                cmd.Parameters.AddWithValue("$dcap", (int)ev.DeviceCapability);
                cmd.Parameters.AddWithValue("$hdepth", ev.HubDepth);
                cmd.Parameters.AddWithValue("$phub", (object?)ev.ParentHubName ?? DBNull.Value);
                cmd.Parameters.AddWithValue("$dlet", (object?)ev.DriveLetter ?? DBNull.Value);
                cmd.Parameters.AddWithValue("$cable", (object?)ev.CableLabel ?? DBNull.Value);
                cmd.Parameters.AddWithValue("$sev", (int)ev.Severity);
                cmd.Parameters.AddWithValue("$sum", (object?)ev.Summary ?? DBNull.Value);
                cmd.Parameters.AddWithValue("$ts", ev.Timestamp.ToString("O"));
                cmd.ExecuteNonQuery();
            }
            tx.Commit();
        }
    }

    public List<ConnectionEventRecord> GetConnectionEvents(string? search = null, int limit = 500)
    {
        lock (_lock)
        {
            var list = new List<ConnectionEventRecord>();
            var conn = GetOpenConnection();
            using var cmd = conn.CreateCommand();
            if (string.IsNullOrWhiteSpace(search))
            {
                cmd.CommandText = "SELECT * FROM connection_events ORDER BY timestamp DESC LIMIT $lim;";
                cmd.Parameters.AddWithValue("$lim", limit);
            }
            else
            {
                cmd.CommandText = """
                    SELECT * FROM connection_events
                    WHERE device_name LIKE $q OR COALESCE(port_label, '') LIKE $q OR event_type LIKE $q OR COALESCE(summary, '') LIKE $q
                    ORDER BY timestamp DESC LIMIT $lim;
                    """;
                cmd.Parameters.AddWithValue("$q", $"%{search.Trim()}%");
                cmd.Parameters.AddWithValue("$lim", limit);
            }
            using var r = cmd.ExecuteReader();
            while (r.Read())
            {
                list.Add(new ConnectionEventRecord
                {
                    Id = r.GetInt64(0),
                    DeviceIdentityKey = r.GetString(1),
                    DeviceName = r.GetString(2),
                    Category = (UsbDeviceCategory)r.GetInt32(3),
                    EventType = r.GetString(4),
                    PhysicalPortKey = r.GetString(5),
                    LogicalPortKey = r.GetString(6),
                    PortLabel = r.IsDBNull(7) ? null : r.GetString(7),
                    NegotiatedSpeed = (UsbSpeedCategory)r.GetInt32(8),
                    DeviceCapability = (UsbSpeedCategory)r.GetInt32(9),
                    HubDepth = r.GetInt32(10),
                    ParentHubName = r.IsDBNull(11) ? null : r.GetString(11),
                    DriveLetter = r.IsDBNull(12) ? null : r.GetString(12),
                    CableLabel = r.IsDBNull(13) ? null : r.GetString(13),
                    Severity = (NotificationSeverity)r.GetInt32(14),
                    Summary = r.IsDBNull(15) ? null : r.GetString(15),
                    Timestamp = DateTimeOffset.Parse(r.GetString(16))
                });
            }
            return list;
        }
    }

    public void SavePortMapping(PortMapEntry entry)
    {
        lock (_lock)
        {
            var conn = GetOpenConnection();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = """
                INSERT INTO port_mappings (
                    physical_port_key, label, side, position, connector_type,
                    is_external_hub, is_user_mapped, merged_logical_keys_json,
                    highest_verified_speed, notes, updated_at
                ) VALUES (
                    $pk, $lbl, $side, $pos, $conn,
                    $hub, $umap, $merged,
                    $hvs, $notes, $upd
                )
                ON CONFLICT(physical_port_key) DO UPDATE SET
                    label = excluded.label,
                    side = excluded.side,
                    position = excluded.position,
                    connector_type = excluded.connector_type,
                    is_external_hub = excluded.is_external_hub,
                    is_user_mapped = excluded.is_user_mapped,
                    merged_logical_keys_json = excluded.merged_logical_keys_json,
                    highest_verified_speed = COALESCE(excluded.highest_verified_speed, port_mappings.highest_verified_speed),
                    notes = excluded.notes,
                    updated_at = excluded.updated_at;
                """;
            cmd.Parameters.AddWithValue("$pk", entry.PhysicalPortKey);
            cmd.Parameters.AddWithValue("$lbl", entry.Label);
            cmd.Parameters.AddWithValue("$side", (int)entry.Side);
            cmd.Parameters.AddWithValue("$pos", entry.Position);
            cmd.Parameters.AddWithValue("$conn", (int)entry.ConnectorType);
            cmd.Parameters.AddWithValue("$hub", entry.IsExternalHub ? 1 : 0);
            cmd.Parameters.AddWithValue("$umap", entry.IsUserMapped ? 1 : 0);
            cmd.Parameters.AddWithValue("$merged", JsonSerializer.Serialize(entry.MergedLogicalPortKeys));
            cmd.Parameters.AddWithValue("$hvs", (object?)entry.HighestVerifiedSpeed ?? DBNull.Value);
            cmd.Parameters.AddWithValue("$notes", (object?)entry.Notes ?? DBNull.Value);
            cmd.Parameters.AddWithValue("$upd", entry.UpdatedAt.ToString("O"));
            cmd.ExecuteNonQuery();
        }
    }

    public List<PortMapEntry> GetPortMappings()
    {
        lock (_lock)
        {
            var list = new List<PortMapEntry>();
            var conn = GetOpenConnection();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = "SELECT * FROM port_mappings ORDER BY side, position;";
            using var r = cmd.ExecuteReader();
            while (r.Read())
            {
                list.Add(new PortMapEntry
                {
                    PhysicalPortKey = r.GetString(0),
                    Label = r.GetString(1),
                    Side = (PortSide)r.GetInt32(2),
                    Position = r.GetDouble(3),
                    ConnectorType = (PortConnectorType)r.GetInt32(4),
                    IsExternalHub = r.GetInt32(5) == 1,
                    IsUserMapped = r.GetInt32(6) == 1,
                    MergedLogicalPortKeys = JsonSerializer.Deserialize<List<string>>(r.GetString(7)) ?? [],
                    HighestVerifiedSpeed = r.IsDBNull(8) ? null : r.GetString(8),
                    Notes = r.IsDBNull(9) ? null : r.GetString(9),
                    UpdatedAt = DateTimeOffset.Parse(r.GetString(10))
                });
            }
            return list;
        }
    }

    public void DeletePortMapping(string physicalPortKey)
    {
        lock (_lock)
        {
            var conn = GetOpenConnection();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = "DELETE FROM port_mappings WHERE physical_port_key = $pk;";
            cmd.Parameters.AddWithValue("$pk", physicalPortKey);
            cmd.ExecuteNonQuery();
        }
    }

    public void ResetAllPortMappings()
    {
        lock (_lock)
        {
            var conn = GetOpenConnection();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = "DELETE FROM port_mappings;";
            cmd.ExecuteNonQuery();
        }
    }

    public long AddBenchmark(BenchmarkRecord b)
    {
        lock (_lock)
        {
            var conn = GetOpenConnection();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = """
                INSERT INTO benchmarks (
                    device_identity_key, device_name, physical_port_key, port_label,
                    setup_label, cable_label, hub_depth, connection_path, negotiated_speed,
                    test_size_bytes, preset, write_test_performed, used_unbuffered_io,
                    integrity_verified, read_avg_mbps, read_peak_mbps, write_avg_mbps,
                    write_peak_mbps, consistency_percent, duration_seconds, test_conditions,
                    timestamp, read_samples_json, write_samples_json
                ) VALUES (
                    $did, $dname, $pk, $plbl,
                    $slabel, $clabel, $hd, $cpath, $ns,
                    $sz, $pre, $wt, $ub,
                    $iv, $ravg, $rpk, $wavg,
                    $wpk, $cons, $dur, $cond,
                    $ts, $rsamp, $wsamp
                );
                SELECT last_insert_rowid();
                """;
            cmd.Parameters.AddWithValue("$did", b.DeviceIdentityKey);
            cmd.Parameters.AddWithValue("$dname", b.DeviceName);
            cmd.Parameters.AddWithValue("$pk", b.PhysicalPortKey);
            cmd.Parameters.AddWithValue("$plbl", (object?)b.PortLabel ?? DBNull.Value);
            cmd.Parameters.AddWithValue("$slabel", b.SetupLabel);
            cmd.Parameters.AddWithValue("$clabel", b.CableLabel);
            cmd.Parameters.AddWithValue("$hd", b.HubDepth);
            cmd.Parameters.AddWithValue("$cpath", b.ConnectionPath);
            cmd.Parameters.AddWithValue("$ns", (int)b.NegotiatedSpeed);
            cmd.Parameters.AddWithValue("$sz", b.TestSizeBytes);
            cmd.Parameters.AddWithValue("$pre", b.Preset);
            cmd.Parameters.AddWithValue("$wt", b.WriteTestPerformed ? 1 : 0);
            cmd.Parameters.AddWithValue("$ub", b.UsedUnbufferedIo ? 1 : 0);
            cmd.Parameters.AddWithValue("$iv", b.IntegrityVerified ? 1 : 0);
            cmd.Parameters.AddWithValue("$ravg", b.ReadAvgMBps);
            cmd.Parameters.AddWithValue("$rpk", b.ReadPeakMBps);
            cmd.Parameters.AddWithValue("$wavg", b.WriteAvgMBps.HasValue ? b.WriteAvgMBps.Value : DBNull.Value);
            cmd.Parameters.AddWithValue("$wpk", b.WritePeakMBps.HasValue ? b.WritePeakMBps.Value : DBNull.Value);
            cmd.Parameters.AddWithValue("$cons", b.ConsistencyPercent);
            cmd.Parameters.AddWithValue("$dur", b.DurationSeconds);
            cmd.Parameters.AddWithValue("$cond", b.TestConditions);
            cmd.Parameters.AddWithValue("$ts", b.Timestamp.ToString("O"));
            cmd.Parameters.AddWithValue("$rsamp", JsonSerializer.Serialize(b.ReadSamplesMBps));
            cmd.Parameters.AddWithValue("$wsamp", JsonSerializer.Serialize(b.WriteSamplesMBps));
            var id = (long)(cmd.ExecuteScalar() ?? 0L);
            b.Id = id;
            return id;
        }
    }

    public List<BenchmarkRecord> GetBenchmarks(string? deviceIdentityKey = null)
    {
        lock (_lock)
        {
            var list = new List<BenchmarkRecord>();
            var conn = GetOpenConnection();
            using var cmd = conn.CreateCommand();
            if (string.IsNullOrWhiteSpace(deviceIdentityKey))
            {
                cmd.CommandText = "SELECT * FROM benchmarks ORDER BY timestamp DESC;";
            }
            else
            {
                cmd.CommandText = "SELECT * FROM benchmarks WHERE device_identity_key = $did ORDER BY timestamp DESC;";
                cmd.Parameters.AddWithValue("$did", deviceIdentityKey);
            }
            using var r = cmd.ExecuteReader();
            while (r.Read())
            {
                list.Add(new BenchmarkRecord
                {
                    Id = r.GetInt64(0),
                    DeviceIdentityKey = r.GetString(1),
                    DeviceName = r.GetString(2),
                    PhysicalPortKey = r.GetString(3),
                    PortLabel = r.IsDBNull(4) ? null : r.GetString(4),
                    SetupLabel = r.GetString(5),
                    CableLabel = r.GetString(6),
                    HubDepth = r.GetInt32(7),
                    ConnectionPath = r.GetString(8),
                    NegotiatedSpeed = (UsbSpeedCategory)r.GetInt32(9),
                    TestSizeBytes = r.GetInt64(10),
                    Preset = r.GetString(11),
                    WriteTestPerformed = r.GetInt32(12) == 1,
                    UsedUnbufferedIo = r.GetInt32(13) == 1,
                    IntegrityVerified = r.GetInt32(14) == 1,
                    ReadAvgMBps = r.GetDouble(15),
                    ReadPeakMBps = r.GetDouble(16),
                    WriteAvgMBps = r.IsDBNull(17) ? null : r.GetDouble(17),
                    WritePeakMBps = r.IsDBNull(18) ? null : r.GetDouble(18),
                    ConsistencyPercent = r.GetDouble(19),
                    DurationSeconds = r.GetDouble(20),
                    TestConditions = r.GetString(21),
                    Timestamp = DateTimeOffset.Parse(r.GetString(22)),
                    ReadSamplesMBps = JsonSerializer.Deserialize<List<double>>(r.GetString(23)) ?? [],
                    WriteSamplesMBps = JsonSerializer.Deserialize<List<double>>(r.GetString(24)) ?? []
                });
            }
            return list;
        }
    }

    public void ForgetDevice(string identityKey)
    {
        lock (_lock)
        {
            var conn = GetOpenConnection();
            using var tx = conn.BeginTransaction();
            foreach (var sql in new[]
            {
                "DELETE FROM connection_events WHERE device_identity_key = $id;",
                "DELETE FROM benchmarks WHERE device_identity_key = $id;",
                "DELETE FROM device_profiles WHERE identity_key = $id;"
            })
            {
                using var cmd = conn.CreateCommand();
                cmd.Transaction = tx;
                cmd.CommandText = sql;
                cmd.Parameters.AddWithValue("$id", identityKey);
                cmd.ExecuteNonQuery();
            }
            tx.Commit();
        }
    }

    public void ClearHistory()
    {
        lock (_lock)
        {
            var conn = GetOpenConnection();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = "DELETE FROM connection_events;";
            cmd.ExecuteNonQuery();
        }
    }

    public string ExportAllDataJson()
    {
        var export = new
        {
            ExportedAt = DateTimeOffset.UtcNow,
            Product = "RightPort",
            Devices = GetDeviceProfiles(),
            PortMappings = GetPortMappings(),
            ConnectionHistory = GetConnectionEvents(limit: 5000),
            Benchmarks = GetBenchmarks()
        };
        return JsonSerializer.Serialize(export, new JsonSerializerOptions { WriteIndented = true });
    }

    public void WipeAllData()
    {
        lock (_lock)
        {
            var conn = GetOpenConnection();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = """
                DELETE FROM connection_events;
                DELETE FROM benchmarks;
                DELETE FROM port_mappings;
                DELETE FROM device_profiles;
                VACUUM;
                """;
            cmd.ExecuteNonQuery();
        }
    }

    public void Dispose()
    {
        lock (_lock)
        {
            _connection?.Dispose();
            _connection = null;
        }
    }
}
