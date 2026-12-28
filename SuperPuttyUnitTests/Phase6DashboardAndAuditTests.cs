/*
 * Copyright (c) 2009 - 2023 Jim Radford https://www.jimradford.com/
 * Copyright (c) 2026 Bipul Jaishwal (SuperPutty Pro)
 * Licensed under the MIT License (see License.txt).
 */

using System;
using System.IO;
using System.Threading.Tasks;
using NUnit.Framework;
using SuperPutty.Core.Abstractions;
using SuperPutty.Core.Models;
using SuperPutty.Core.Telemetry;
using SuperPutty.Windows.Audit;

namespace SuperPuttyUnitTests
{
    [TestFixture]
    public class Phase6DashboardAndAuditTests
    {
        private string _tempDir;

        [SetUp]
        public void SetUp()
        {
            _tempDir = Path.Combine(Path.GetTempPath(), "sp_phase6_tests_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(_tempDir);
        }

        [TearDown]
        public void TearDown()
        {
            try
            {
                if (Directory.Exists(_tempDir))
                {
                    Directory.Delete(_tempDir, recursive: true);
                }
            }
            catch
            {
            }
        }

        [Test]
        public void LinuxTelemetryParser_ParsesExtendedMetrics_AndLegacyFormat()
        {
            string extended =
                "CPU: 0.42\n" +
                "LOAD: 0.42 0.35 0.28\n" +
                "STAT: 9000 10000\n" +
                "NET: 102400 204800\n" +
                "MEM: 4294967296 8589934592\n" +
                "DISK: 67%\n" +
                "UP: up 5 days, 2 hours\n";

            TelemetrySnapshot snap = LinuxTelemetryParser.Parse(extended);
            Assert.That(snap.HasAnyMetric, Is.True);
            Assert.That(snap.Load1m, Is.EqualTo(0.42).Within(0.001));
            Assert.That(snap.Load5m, Is.EqualTo(0.35).Within(0.001));
            Assert.That(snap.Load15m, Is.EqualTo(0.28).Within(0.001));
            Assert.That(snap.CpuIdleTicks, Is.EqualTo(9000));
            Assert.That(snap.CpuTotalTicks, Is.EqualTo(10000));
            Assert.That(snap.NetRxBytes, Is.EqualTo(102400));
            Assert.That(snap.NetTxBytes, Is.EqualTo(204800));
            Assert.That(snap.MemoryUsedBytes, Is.EqualTo(4294967296));
            Assert.That(snap.MemoryTotalBytes, Is.EqualTo(8589934592));
            Assert.That(snap.DiskUsedPercent, Is.EqualTo(67.0).Within(0.001));
            Assert.That(snap.UptimeDisplay, Is.EqualTo("up 5 days, 2 hours"));

            string legacy = "CPU: 0.15\nMEM: 1000 2000\nDISK: 12%\nUP: up 1 hour\n";
            TelemetrySnapshot legacySnap = LinuxTelemetryParser.Parse(legacy);
            Assert.That(legacySnap.HasAnyMetric, Is.True);
            Assert.That(legacySnap.CpuPercent, Is.EqualTo(0.15).Within(0.001));
            Assert.That(legacySnap.CpuIdleTicks, Is.Null);
        }

        [Test]
        public void LinuxTelemetryParser_ParseProcNetDev_IgnoresLoopback()
        {
            string procNetDev =
                "Inter-|   Receive                                                |  Transmit\n" +
                " face |bytes    packets errs drop fifo frame compressed multicast|bytes    packets errs drop fifo colls carrier compressed\n" +
                "    lo: 9999999    100    0    0    0     0          0         0  9999999    100    0    0    0     0       0          0\n" +
                "  eth0: 100000      50    0    0    0     0          0         0   200000     60    0    0    0     0       0          0\n" +
                "docker0: 50000      10    0    0    0     0          0         0    25000     12    0    0    0     0       0          0\n";

            var parsed = LinuxTelemetryParser.ParseProcNetDev(procNetDev);
            Assert.That(parsed, Is.Not.Null);
            Assert.That(parsed.Value.RxBytes, Is.EqualTo(150000));
            Assert.That(parsed.Value.TxBytes, Is.EqualTo(225000));
        }

        [Test]
        public void TelemetryHistoryStore_CpuDelta_AndWrapHandling()
        {
            Assert.That(TelemetryHistoryStore.ComputeCpuPercent(null, null, 100, 200), Is.Null);
            Assert.That(TelemetryHistoryStore.ComputeCpuPercent(100, 200, 175, 300), Is.EqualTo(25.0).Within(0.01));
            Assert.That(TelemetryHistoryStore.ComputeCpuPercent(500, 1000, 100, 200), Is.Null); // wrap/reboot
            Assert.That(TelemetryHistoryStore.ComputeCpuPercent(100, 200, 100, 200), Is.Null); // zero elapsed
            Assert.That(TelemetryHistoryStore.ComputeCpuPercent(100, 200, 100, 300), Is.EqualTo(100.0).Within(0.01));
        }

        [Test]
        public void TelemetryHistoryStore_NetRateKBps_ComputesAccurately()
        {
            Assert.That(TelemetryHistoryStore.ComputeNetRateKBps(null, 2048, 2.0), Is.Null);
            Assert.That(TelemetryHistoryStore.ComputeNetRateKBps(0, 10240, 2.0), Is.EqualTo(5.0).Within(0.01));
            Assert.That(TelemetryHistoryStore.ComputeNetRateKBps(5000, 1000, 2.0), Is.Null); // counter reset
            Assert.That(TelemetryHistoryStore.ComputeNetRateKBps(0, 1024, 0.0), Is.Null);
        }

        [Test]
        public void TelemetryHistoryStore_ClassifyHealth_RespectsExactBoundaries()
        {
            var t = new TelemetryThresholds(CpuWarning: 70, CpuCritical: 90, RamWarning: 75, RamCritical: 90, DiskWarning: 80, DiskCritical: 90);

            Assert.That(TelemetryHistoryStore.ClassifyHealth(69.9, 74.9, 79.9, false, t), Is.EqualTo(ServerHealthState.Healthy));
            Assert.That(TelemetryHistoryStore.ClassifyHealth(70.0, 40.0, 40.0, false, t), Is.EqualTo(ServerHealthState.Warning));
            Assert.That(TelemetryHistoryStore.ClassifyHealth(40.0, 75.0, 40.0, false, t), Is.EqualTo(ServerHealthState.Warning));
            Assert.That(TelemetryHistoryStore.ClassifyHealth(40.0, 40.0, 80.0, false, t), Is.EqualTo(ServerHealthState.Warning));
            Assert.That(TelemetryHistoryStore.ClassifyHealth(90.0, 40.0, 40.0, false, t), Is.EqualTo(ServerHealthState.Warning));
            Assert.That(TelemetryHistoryStore.ClassifyHealth(90.1, 40.0, 40.0, false, t), Is.EqualTo(ServerHealthState.Critical));
            Assert.That(TelemetryHistoryStore.ClassifyHealth(10.0, 95.0, 10.0, false, t), Is.EqualTo(ServerHealthState.Critical));
            Assert.That(TelemetryHistoryStore.ClassifyHealth(10.0, 10.0, 91.0, false, t), Is.EqualTo(ServerHealthState.Critical));
            Assert.That(TelemetryHistoryStore.ClassifyHealth(10.0, 10.0, 10.0, true, t), Is.EqualTo(ServerHealthState.Critical));
            Assert.That(TelemetryHistoryStore.ClassifyHealth(null, null, null, false, t), Is.EqualTo(ServerHealthState.Offline));
        }

        [Test]
        public void TelemetryHistoryStore_RingBuffer_StaysStrictlyBounded()
        {
            var store = new TelemetryHistoryStore(capacity: 60);
            DateTimeOffset start = DateTimeOffset.UtcNow.AddMinutes(-100);

            for (int i = 0; i < 1000; i++)
            {
                var snap = new TelemetrySnapshot(
                    start.AddSeconds(i * 5),
                    0.5,
                    500,
                    1000,
                    30.0,
                    "up 1 day",
                    CpuIdleTicks: 1000L + (i * 80L),
                    CpuTotalTicks: 1000L + (i * 100L),
                    NetRxBytes: i * 10240L,
                    NetTxBytes: i * 5120L,
                    Load1m: 0.5);

                store.RecordSnapshot("srv-1", "Web 1", "PROD", "10.0.0.1:22", "SSH.NET", snap);
            }

            ServerHealthSnapshot state = store.GetServer("srv-1");
            Assert.That(state, Is.Not.Null);
            Assert.That(state.History.Count, Is.EqualTo(60));
            Assert.That(state.Latest.CpuUsagePercent, Is.EqualTo(20.0).Within(0.1));
            Assert.That(state.Latest.NetRxKBps, Is.EqualTo(2.0).Within(0.1));
            Assert.That(state.Latest.NetTxKBps, Is.EqualTo(1.0).Within(0.1));
        }

        [Test]
        public async Task SqliteAuditLogStore_FtsSearch_AndDateFiltering_WorkFast()
        {
            string dbPath = Path.Combine(_tempDir, "activity.db");
            using var store = new SqliteAuditLogStore(dbPath);

            DateTimeOffset yesterday = DateTimeOffset.UtcNow.AddDays(-1);
            DateTimeOffset today = DateTimeOffset.UtcNow;

            store.Record(new AuditEventRecord(0, yesterday, AuditEventType.Command, "srv3", "Server 3", "PROD", "ubuntu", "bipul",
                "Restart nginx", "sudo systemctl restart nginx", true));
            store.Record(new AuditEventRecord(0, today, AuditEventType.SftpUpload, "srv3", "Server 3", "PROD", "ubuntu", "bipul",
                "Upload config", "/etc/nginx/nginx.conf", true, Bytes: 4096, Sha256: "verified"));
            store.Record(new AuditEventRecord(0, yesterday, AuditEventType.Command, "srv1", "Server 1", "DEV", "ubuntu", "bipul",
                "Check disk", "df -h", true));

            var matches = await store.QueryAsync(new AuditQueryFilter
            {
                SearchText = "nginx",
                ServerKey = "Server 3",
                EventTypes = new[] { AuditEventType.Command },
                FromUtc = yesterday.AddHours(-1),
                ToUtc = yesterday.AddHours(1)
            });

            Assert.That(matches.Count, Is.EqualTo(1));
            Assert.That(matches[0].Summary, Is.EqualTo("Restart nginx"));
            Assert.That(matches[0].ServerName, Is.EqualTo("Server 3"));
            Assert.That(matches[0].Environment, Is.EqualTo("PROD"));

            // Punctuation inside FTS5 query must not throw syntax error
            var punct = await store.QueryAsync(new AuditQueryFilter { SearchText = "/etc/nginx/nginx.conf -v:1" });
            Assert.That(punct, Is.Not.Null);
        }

        [Test]
        public async Task SqliteAuditLogStore_RedactsSecrets_BeforePersistence()
        {
            string dbPath = Path.Combine(_tempDir, "redact.db");
            using var store = new SqliteAuditLogStore(dbPath);

            string secretCmd = "plink -pw SuperSecret123 host; curl -H \"Authorization: Bearer eyJhbGciOiJIUzI1NiJ9.abc\" https://api.local; password=MyDbPassword99";
            string keyText = "-----BEGIN OPENSSH PRIVATE KEY-----\nabcdefg\n-----END OPENSSH PRIVATE KEY-----";

            store.Record(new AuditEventRecord(0, DateTimeOffset.UtcNow, AuditEventType.Command, "s1", "Srv1", "PROD", "root", "bipul",
                "Secret test", secretCmd + "\n" + keyText, true));

            var rows = await store.QueryAsync(new AuditQueryFilter());
            Assert.That(rows.Count, Is.EqualTo(1));
            string payload = rows[0].Payload;

            Assert.That(payload, Does.Not.Contain("SuperSecret123"));
            Assert.That(payload, Does.Not.Contain("eyJhbGciOiJIUzI1NiJ9"));
            Assert.That(payload, Does.Not.Contain("MyDbPassword99"));
            Assert.That(payload, Does.Not.Contain("abcdefg"));
            Assert.That(payload, Does.Contain("[REDACTED]"));
            Assert.That(payload, Does.Contain("[REDACTED_PRIVATE_KEY]"));
        }

        [Test]
        public async Task SqliteAuditLogStore_Prune_AndExports_WorkCorrectly()
        {
            string dbPath = Path.Combine(_tempDir, "export.db");
            using var store = new SqliteAuditLogStore(dbPath);

            store.Record(new AuditEventRecord(0, DateTimeOffset.UtcNow.AddDays(-100), AuditEventType.Command, "old", "OldSrv", "DEV", "u", "l",
                "Old \"quoted\"\nline", "echo \"hi,world\"", true));
            store.Record(new AuditEventRecord(0, DateTimeOffset.UtcNow.AddDays(-1), AuditEventType.TunnelStart, "new", "NewSrv", "PROD", "u", "l",
                "Start tunnel", "-L 5432:db:5432", true));

            string csv = await store.ExportCsvAsync(new AuditQueryFilter());
            Assert.That(csv, Does.Contain("\"echo \"\"hi,world\"\"\""));
            Assert.That(csv, Does.Contain("\"Old \"\"quoted\"\"\nline\""));

            string json = await store.ExportJsonAsync(new AuditQueryFilter());
            Assert.That(json, Does.Contain("NewSrv"));
            Assert.That(json, Does.Contain("TunnelStart"));

            int pruned = await store.PruneOlderThanAsync(DateTimeOffset.UtcNow.AddDays(-30));
            Assert.That(pruned, Is.EqualTo(1));

            var remaining = await store.QueryAsync(new AuditQueryFilter());
            Assert.That(remaining.Count, Is.EqualTo(1));
            Assert.That(remaining[0].ServerName, Is.EqualTo("NewSrv"));
        }

        [Test]
        public async Task SqliteAuditLogStore_ImportBashHistory_SanitizesAndSkipsComments()
        {
            string dbPath = Path.Combine(_tempDir, "bash.db");
            using var store = new SqliteAuditLogStore(dbPath);

            string history =
                "#1735000000\n" +
                "docker ps -a\n" +
                "# regular comment\n" +
                "\n" +
                "export API_KEY=top_secret_val\n";

            int imported = store.ImportBashHistory(history, "srv-h", "HistorySrv", "STAGING", "ubuntu");
            Assert.That(imported, Is.EqualTo(2));

            var rows = await store.QueryAsync(new AuditQueryFilter { ServerKey = "HistorySrv" });
            Assert.That(rows.Count, Is.EqualTo(2));
            Assert.That(rows[0].Payload + " " + rows[1].Payload, Does.Not.Contain("top_secret_val"));
            Assert.That(rows[0].Payload + " " + rows[1].Payload, Does.Contain("docker ps -a"));
        }
    }
}
