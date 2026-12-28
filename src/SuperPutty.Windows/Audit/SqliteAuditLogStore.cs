/*
 * Copyright (c) 2009 - 2023 Jim Radford https://www.jimradford.com/
 * Copyright (c) 2026 Bipul Jaishwal (SuperPutty Pro)
 * Licensed under the MIT License (see License.txt).
 */

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Data.Sqlite;
using SuperPutty.Core.Abstractions;
using SuperPutty.Core.Security;

namespace SuperPutty.Windows.Audit
{
    /// <summary>
    /// SQLite WAL-mode activity audit store with FTS5 full-text indexing and mandatory
    /// pre-insert secret redaction. Stores zero plaintext passwords, tokens, or private keys.
    /// </summary>
    public sealed class SqliteAuditLogStore : IAuditLogStore
    {
        private const string TimestampFormat = "yyyy-MM-ddTHH:mm:ss.fffZ";

        private readonly object _gate = new object();
        private readonly string _dbPath;
        private readonly SqliteConnection _connection;
        private bool _disposed;

        public string DatabasePath => _dbPath;

        public static string DefaultDatabasePath =>
            Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "SuperPuttyPro",
                "audit",
                "activity.db");

        public SqliteAuditLogStore(string? dbPath = null)
        {
            _dbPath = string.IsNullOrWhiteSpace(dbPath) ? DefaultDatabasePath : dbPath;
            string? dir = Path.GetDirectoryName(_dbPath);
            if (!string.IsNullOrWhiteSpace(dir))
            {
                Directory.CreateDirectory(dir);
            }

            var builder = new SqliteConnectionStringBuilder
            {
                DataSource = _dbPath,
                Mode = SqliteOpenMode.ReadWriteCreate,
                Cache = SqliteCacheMode.Shared
            };

            _connection = new SqliteConnection(builder.ToString());
            _connection.Open();
            InitializeSchema();
        }

        private void InitializeSchema()
        {
            using SqliteCommand cmd = _connection.CreateCommand();
            cmd.CommandText = @"
PRAGMA journal_mode = WAL;
PRAGMA synchronous = NORMAL;
PRAGMA busy_timeout = 5000;

CREATE TABLE IF NOT EXISTS audit_events (
    id INTEGER PRIMARY KEY AUTOINCREMENT,
    timestamp_utc TEXT NOT NULL,
    event_type TEXT NOT NULL,
    server_key TEXT NOT NULL,
    server_name TEXT NOT NULL,
    environment TEXT NOT NULL,
    remote_user TEXT NOT NULL,
    local_user TEXT NOT NULL,
    summary TEXT NOT NULL,
    payload TEXT NOT NULL,
    success INTEGER NOT NULL,
    bytes INTEGER NULL,
    sha256 TEXT NULL
);

CREATE INDEX IF NOT EXISTS idx_audit_ts ON audit_events(timestamp_utc DESC);
CREATE INDEX IF NOT EXISTS idx_audit_server ON audit_events(server_key);
CREATE INDEX IF NOT EXISTS idx_audit_type ON audit_events(event_type);

CREATE VIRTUAL TABLE IF NOT EXISTS audit_fts USING fts5(
    server_name,
    server_key,
    remote_user,
    summary,
    payload,
    event_type,
    content='audit_events',
    content_rowid='id'
);

CREATE TRIGGER IF NOT EXISTS audit_events_ai AFTER INSERT ON audit_events BEGIN
    INSERT INTO audit_fts(rowid, server_name, server_key, remote_user, summary, payload, event_type)
    VALUES (new.id, new.server_name, new.server_key, new.remote_user, new.summary, new.payload, new.event_type);
END;

CREATE TRIGGER IF NOT EXISTS audit_events_ad AFTER DELETE ON audit_events BEGIN
    INSERT INTO audit_fts(audit_fts, rowid, server_name, server_key, remote_user, summary, payload, event_type)
    VALUES ('delete', old.id, old.server_name, old.server_key, old.remote_user, old.summary, old.payload, old.event_type);
END;
";
            cmd.ExecuteNonQuery();
        }

        public long Record(AuditEventRecord entry)
        {
            if (entry == null) throw new ArgumentNullException(nameof(entry));

            string ts = entry.TimestampUtc.ToUniversalTime().ToString(TimestampFormat, CultureInfo.InvariantCulture);
            string serverKey = CoreSecretRedactor.Redact(entry.ServerKey ?? string.Empty);
            string serverName = CoreSecretRedactor.Redact(entry.ServerName ?? string.Empty);
            string env = (entry.Environment ?? string.Empty).Trim();
            string remoteUser = CoreSecretRedactor.Redact(entry.RemoteUser ?? string.Empty);
            string localUser = CoreSecretRedactor.Redact(string.IsNullOrWhiteSpace(entry.LocalUser) ? Environment.UserName : entry.LocalUser);
            string summary = CoreSecretRedactor.Redact(entry.Summary ?? string.Empty);
            string payload = CoreSecretRedactor.Redact(entry.Payload ?? string.Empty);
            string sha256 = string.IsNullOrWhiteSpace(entry.Sha256) ? string.Empty : entry.Sha256.Trim();

            lock (_gate)
            {
                ThrowIfDisposed();
                using SqliteCommand cmd = _connection.CreateCommand();
                cmd.CommandText = @"
INSERT INTO audit_events
    (timestamp_utc, event_type, server_key, server_name, environment, remote_user, local_user, summary, payload, success, bytes, sha256)
VALUES
    ($ts, $type, $skey, $sname, $env, $ruser, $luser, $summary, $payload, $success, $bytes, $sha256);
SELECT last_insert_rowid();
";
                cmd.Parameters.AddWithValue("$ts", ts);
                cmd.Parameters.AddWithValue("$type", entry.EventType.ToString());
                cmd.Parameters.AddWithValue("$skey", serverKey);
                cmd.Parameters.AddWithValue("$sname", serverName);
                cmd.Parameters.AddWithValue("$env", env);
                cmd.Parameters.AddWithValue("$ruser", remoteUser);
                cmd.Parameters.AddWithValue("$luser", localUser);
                cmd.Parameters.AddWithValue("$summary", summary);
                cmd.Parameters.AddWithValue("$payload", payload);
                cmd.Parameters.AddWithValue("$success", entry.Success ? 1 : 0);
                cmd.Parameters.AddWithValue("$bytes", entry.Bytes.HasValue ? entry.Bytes.Value : DBNull.Value);
                cmd.Parameters.AddWithValue("$sha256", string.IsNullOrEmpty(sha256) ? DBNull.Value : sha256);

                object? idObj = cmd.ExecuteScalar();
                return idObj is long id ? id : Convert.ToInt64(idObj, CultureInfo.InvariantCulture);
            }
        }

        public Task<long> RecordAsync(AuditEventRecord entry, CancellationToken cancellationToken = default)
        {
            return Task.Run(() => Record(entry), cancellationToken);
        }

        public Task<IReadOnlyList<AuditEventRecord>> QueryAsync(AuditQueryFilter filter, CancellationToken cancellationToken = default)
        {
            return Task.Run<IReadOnlyList<AuditEventRecord>>(() => QueryInternal(filter ?? new AuditQueryFilter()), cancellationToken);
        }

        private List<AuditEventRecord> QueryInternal(AuditQueryFilter filter)
        {
            var results = new List<AuditEventRecord>();
            string? ftsQuery = BuildSafeFtsQuery(filter.SearchText);

            var whereClauses = new List<string>();
            using SqliteCommand cmd = _connection.CreateCommand();

            if (!string.IsNullOrEmpty(ftsQuery))
            {
                whereClauses.Add("e.id IN (SELECT rowid FROM audit_fts WHERE audit_fts MATCH $fts)");
                cmd.Parameters.AddWithValue("$fts", ftsQuery);
            }

            if (!string.IsNullOrWhiteSpace(filter.ServerKey))
            {
                whereClauses.Add("(e.server_key = $skey OR e.server_name = $skey)");
                cmd.Parameters.AddWithValue("$skey", filter.ServerKey.Trim());
            }

            if (!string.IsNullOrWhiteSpace(filter.Environment))
            {
                whereClauses.Add("UPPER(e.environment) = UPPER($env)");
                cmd.Parameters.AddWithValue("$env", filter.Environment.Trim());
            }

            if (filter.EventTypes != null && filter.EventTypes.Count > 0)
            {
                var names = new List<string>();
                int idx = 0;
                foreach (AuditEventType t in filter.EventTypes)
                {
                    string param = "$et" + idx++;
                    names.Add(param);
                    cmd.Parameters.AddWithValue(param, t.ToString());
                }
                whereClauses.Add($"e.event_type IN ({string.Join(", ", names)})");
            }

            if (filter.FromUtc.HasValue)
            {
                whereClauses.Add("e.timestamp_utc >= $fromUtc");
                cmd.Parameters.AddWithValue("$fromUtc", filter.FromUtc.Value.ToUniversalTime().ToString(TimestampFormat, CultureInfo.InvariantCulture));
            }

            if (filter.ToUtc.HasValue)
            {
                whereClauses.Add("e.timestamp_utc <= $toUtc");
                cmd.Parameters.AddWithValue("$toUtc", filter.ToUtc.Value.ToUniversalTime().ToString(TimestampFormat, CultureInfo.InvariantCulture));
            }

            int limit = Math.Clamp(filter.Limit <= 0 ? 500 : filter.Limit, 1, 5000);
            int offset = Math.Max(0, filter.Offset);
            cmd.Parameters.AddWithValue("$limit", limit);
            cmd.Parameters.AddWithValue("$offset", offset);

            string whereSql = whereClauses.Count > 0 ? "WHERE " + string.Join(" AND ", whereClauses) : string.Empty;
            cmd.CommandText = $@"
SELECT e.id, e.timestamp_utc, e.event_type, e.server_key, e.server_name, e.environment,
       e.remote_user, e.local_user, e.summary, e.payload, e.success, e.bytes, e.sha256
FROM audit_events e
{whereSql}
ORDER BY e.timestamp_utc DESC, e.id DESC
LIMIT $limit OFFSET $offset;
";

            lock (_gate)
            {
                ThrowIfDisposed();
                using SqliteDataReader reader = cmd.ExecuteReader();
                while (reader.Read())
                {
                    string tsRaw = reader.GetString(1);
                    DateTimeOffset ts = DateTimeOffset.TryParseExact(
                        tsRaw, TimestampFormat, CultureInfo.InvariantCulture,
                        DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out DateTimeOffset parsedTs)
                        ? parsedTs
                        : DateTimeOffset.TryParse(tsRaw, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out DateTimeOffset fallbackTs)
                            ? fallbackTs
                            : DateTimeOffset.MinValue;

                    AuditEventType eventType = Enum.TryParse(reader.GetString(2), ignoreCase: true, out AuditEventType parsedType)
                        ? parsedType
                        : AuditEventType.Command;

                    results.Add(new AuditEventRecord(
                        reader.GetInt64(0),
                        ts,
                        eventType,
                        reader.GetString(3),
                        reader.GetString(4),
                        reader.GetString(5),
                        reader.GetString(6),
                        reader.GetString(7),
                        reader.GetString(8),
                        reader.GetString(9),
                        reader.GetInt64(10) != 0,
                        reader.IsDBNull(11) ? null : reader.GetInt64(11),
                        reader.IsDBNull(12) ? null : reader.GetString(12)));
                }
            }

            return results;
        }

        public Task<IReadOnlyList<string>> GetDistinctServersAsync(CancellationToken cancellationToken = default)
        {
            return Task.Run<IReadOnlyList<string>>(() =>
            {
                var list = new List<string>();
                lock (_gate)
                {
                    ThrowIfDisposed();
                    using SqliteCommand cmd = _connection.CreateCommand();
                    cmd.CommandText = @"
SELECT DISTINCT server_name
FROM audit_events
WHERE server_name <> ''
ORDER BY server_name COLLATE NOCASE ASC;
";
                    using SqliteDataReader reader = cmd.ExecuteReader();
                    while (reader.Read())
                    {
                        list.Add(reader.GetString(0));
                    }
                }
                return list;
            }, cancellationToken);
        }

        public Task<int> PruneOlderThanAsync(DateTimeOffset cutoffUtc, CancellationToken cancellationToken = default)
        {
            return Task.Run(() =>
            {
                string cutoff = cutoffUtc.ToUniversalTime().ToString(TimestampFormat, CultureInfo.InvariantCulture);
                lock (_gate)
                {
                    ThrowIfDisposed();
                    using SqliteCommand cmd = _connection.CreateCommand();
                    cmd.CommandText = "DELETE FROM audit_events WHERE timestamp_utc < $cutoff;";
                    cmd.Parameters.AddWithValue("$cutoff", cutoff);
                    return cmd.ExecuteNonQuery();
                }
            }, cancellationToken);
        }

        public Task ClearAllAsync(CancellationToken cancellationToken = default)
        {
            return Task.Run(() =>
            {
                lock (_gate)
                {
                    ThrowIfDisposed();
                    using SqliteCommand cmd = _connection.CreateCommand();
                    cmd.CommandText = @"
DELETE FROM audit_events;
INSERT INTO audit_fts(audit_fts) VALUES ('rebuild');
";
                    cmd.ExecuteNonQuery();
                }
            }, cancellationToken);
        }

        public async Task<string> ExportCsvAsync(AuditQueryFilter filter, CancellationToken cancellationToken = default)
        {
            IReadOnlyList<AuditEventRecord> rows = await QueryAsync(filter, cancellationToken).ConfigureAwait(false);
            var sb = new StringBuilder();
            sb.AppendLine("Id,TimestampUtc,EventType,ServerKey,ServerName,Environment,RemoteUser,LocalUser,Success,Bytes,Sha256,Summary,Payload");
            foreach (AuditEventRecord r in rows)
            {
                sb.Append(r.Id).Append(',')
                  .Append(CsvEscape(r.TimestampUtc.ToUniversalTime().ToString(TimestampFormat, CultureInfo.InvariantCulture))).Append(',')
                  .Append(CsvEscape(r.EventType.ToString())).Append(',')
                  .Append(CsvEscape(r.ServerKey)).Append(',')
                  .Append(CsvEscape(r.ServerName)).Append(',')
                  .Append(CsvEscape(r.Environment)).Append(',')
                  .Append(CsvEscape(r.RemoteUser)).Append(',')
                  .Append(CsvEscape(r.LocalUser)).Append(',')
                  .Append(r.Success ? "true" : "false").Append(',')
                  .Append(r.Bytes.HasValue ? r.Bytes.Value.ToString(CultureInfo.InvariantCulture) : string.Empty).Append(',')
                  .Append(CsvEscape(r.Sha256 ?? string.Empty)).Append(',')
                  .Append(CsvEscape(r.Summary)).Append(',')
                  .Append(CsvEscape(r.Payload))
                  .AppendLine();
            }
            return sb.ToString();
        }

        public async Task<string> ExportJsonAsync(AuditQueryFilter filter, CancellationToken cancellationToken = default)
        {
            IReadOnlyList<AuditEventRecord> rows = await QueryAsync(filter, cancellationToken).ConfigureAwait(false);
            var opts = new JsonSerializerOptions
            {
                WriteIndented = true,
                Converters = { new JsonStringEnumConverter() }
            };
            return JsonSerializer.Serialize(rows, opts);
        }

        /// <summary>
        /// Imports sanitized shell commands from a Linux ~/.bash_history file text.
        /// Skips blank lines, comments, and history timestamps (#1700000000), and redacts secrets before storage.
        /// </summary>
        public int ImportBashHistory(string bashHistoryText, string serverKey, string serverName, string environment, string remoteUser)
        {
            if (string.IsNullOrWhiteSpace(bashHistoryText)) return 0;

            int imported = 0;
            DateTimeOffset now = DateTimeOffset.UtcNow;
            string[] lines = bashHistoryText.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
            lock (_gate)
            {
                ThrowIfDisposed();
                using SqliteTransaction tx = _connection.BeginTransaction();
                using SqliteCommand cmd = _connection.CreateCommand();
                cmd.Transaction = tx;
                cmd.CommandText = @"
INSERT INTO audit_events
    (timestamp_utc, event_type, server_key, server_name, environment, remote_user, local_user, summary, payload, success, bytes, sha256)
VALUES
    ($ts, $type, $skey, $sname, $env, $ruser, $luser, $summary, $payload, 1, NULL, NULL);
";
                var pTs = cmd.Parameters.Add("$ts", SqliteType.Text);
                var pType = cmd.Parameters.Add("$type", SqliteType.Text);
                var pSKey = cmd.Parameters.Add("$skey", SqliteType.Text);
                var pSName = cmd.Parameters.Add("$sname", SqliteType.Text);
                var pEnv = cmd.Parameters.Add("$env", SqliteType.Text);
                var pRUser = cmd.Parameters.Add("$ruser", SqliteType.Text);
                var pLUser = cmd.Parameters.Add("$luser", SqliteType.Text);
                var pSummary = cmd.Parameters.Add("$summary", SqliteType.Text);
                var pPayload = cmd.Parameters.Add("$payload", SqliteType.Text);

                string safeKey = CoreSecretRedactor.Redact(serverKey ?? "imported");
                string safeName = CoreSecretRedactor.Redact(serverName ?? "Imported History");
                string safeEnv = (environment ?? string.Empty).Trim();
                string safeRemoteUser = CoreSecretRedactor.Redact(remoteUser ?? string.Empty);
                string safeLocalUser = CoreSecretRedactor.Redact(Environment.UserName);

                DateTimeOffset entryTs = now;
                foreach (string rawLine in lines)
                {
                    string line = rawLine.Trim();
                    if (string.IsNullOrEmpty(line)) continue;
                    if (line.StartsWith("#", StringComparison.Ordinal))
                    {
                        if (line.Length > 1 && long.TryParse(line.Substring(1).Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out long unixSec)
                            && unixSec > 946684800 && unixSec < 4102444800)
                        {
                            entryTs = DateTimeOffset.FromUnixTimeSeconds(unixSec);
                        }
                        continue;
                    }

                    string redacted = CoreSecretRedactor.Redact(line);
                    pTs.Value = entryTs.ToUniversalTime().ToString(TimestampFormat, CultureInfo.InvariantCulture);
                    pType.Value = AuditEventType.Command.ToString();
                    pSKey.Value = safeKey;
                    pSName.Value = safeName;
                    pEnv.Value = safeEnv;
                    pRUser.Value = safeRemoteUser;
                    pLUser.Value = safeLocalUser;
                    pSummary.Value = "[bash_history] " + (redacted.Length > 80 ? redacted.Substring(0, 77) + "..." : redacted);
                    pPayload.Value = redacted;
                    cmd.ExecuteNonQuery();
                    imported++;
                }

                tx.Commit();
            }

            return imported;
        }

        public static string? BuildSafeFtsQuery(string? rawSearch)
        {
            if (string.IsNullOrWhiteSpace(rawSearch)) return null;

            string[] tokens = rawSearch
                .Split(new[] { ' ', '\t', '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries)
                .Select(t => t.Trim().Replace("\"", "\"\""))
                .Where(t => t.Length > 0)
                .ToArray();

            if (tokens.Length == 0) return null;

            // Prefix-match each escaped token inside double quotes so punctuation (-, :, /, .) cannot throw FTS5 syntax errors.
            return string.Join(" AND ", tokens.Select(t => $"\"{t}\"*"));
        }

        private static string CsvEscape(string? value)
        {
            string s = value ?? string.Empty;
            if (s.IndexOfAny(new[] { ',', '"', '\r', '\n' }) >= 0)
            {
                return "\"" + s.Replace("\"", "\"\"") + "\"";
            }
            return s;
        }

        private void ThrowIfDisposed()
        {
            if (_disposed) throw new ObjectDisposedException(nameof(SqliteAuditLogStore));
        }

        public void Dispose()
        {
            lock (_gate)
            {
                if (_disposed) return;
                _disposed = true;
                try { _connection.Close(); } catch { }
                try { _connection.Dispose(); } catch { }
                try { SqliteConnection.ClearPool(_connection); } catch { }
            }
        }
    }
}
