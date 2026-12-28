/*
 * Copyright (c) 2009 - 2023 Jim Radford https://www.jimradford.com/
 * Copyright (c) 2026 Bipul Jaishwal (SuperPutty Pro)
 * Licensed under the MIT License (see License.txt).
 */

using System;
using System.Collections.Generic;
using System.Linq;
using SuperPutty.Core.Models;

namespace SuperPutty.Core.Telemetry
{
    public enum ServerHealthState
    {
        Offline = 0,
        Healthy = 1,
        Warning = 2,
        Critical = 3
    }

    public sealed record TelemetryThresholds(
        double CpuWarning = 70.0,
        double CpuCritical = 90.0,
        double RamWarning = 75.0,
        double RamCritical = 90.0,
        double DiskWarning = 80.0,
        double DiskCritical = 90.0);

    public sealed record TelemetrySample(
        DateTimeOffset TimestampUtc,
        double? CpuUsagePercent,
        double? RamUsagePercent,
        double? DiskUsagePercent,
        double? NetRxKBps,
        double? NetTxKBps,
        double? Load1m,
        double? Load5m,
        double? Load15m,
        long? MemoryUsedBytes,
        long? MemoryTotalBytes,
        string? UptimeDisplay,
        ServerHealthState Health);

    public sealed record ServerHealthSnapshot(
        string ServerKey,
        string DisplayName,
        string Environment,
        string Endpoint,
        string SourceLabel,
        bool IsConnected,
        ServerHealthState Health,
        TelemetrySample? Latest,
        IReadOnlyList<TelemetrySample> History,
        string? LastError,
        DateTimeOffset LastUpdatedUtc);

    /// <summary>
    /// Thread-safe bounded ring-buffer store tracking multi-server telemetry samples,
    /// delta-based CPU % (/proc/stat), network throughput (/proc/net/dev), and health states.
    /// </summary>
    public sealed class TelemetryHistoryStore
    {
        private sealed class ServerState
        {
            public string ServerKey = string.Empty;
            public string DisplayName = string.Empty;
            public string Environment = string.Empty;
            public string Endpoint = string.Empty;
            public string SourceLabel = string.Empty;
            public bool IsConnected;
            public ServerHealthState Health = ServerHealthState.Offline;
            public string? LastError;
            public DateTimeOffset LastUpdatedUtc;
            public long? PrevCpuIdle;
            public long? PrevCpuTotal;
            public long? PrevNetRx;
            public long? PrevNetTx;
            public DateTimeOffset? PrevTimestampUtc;
            public readonly Queue<TelemetrySample> Samples = new Queue<TelemetrySample>();
        }

        private readonly object _gate = new object();
        private readonly int _capacity;
        private readonly Dictionary<string, ServerState> _servers = new Dictionary<string, ServerState>(StringComparer.OrdinalIgnoreCase);

        public TelemetryThresholds Thresholds { get; set; }

        public int Capacity => _capacity;

        public TelemetryHistoryStore(int capacity = 60, TelemetryThresholds? thresholds = null)
        {
            _capacity = Math.Max(1, capacity);
            Thresholds = thresholds ?? new TelemetryThresholds();
        }

        public static double? ComputeCpuPercent(long? prevIdle, long? prevTotal, long? currIdle, long? currTotal)
        {
            if (!prevIdle.HasValue || !prevTotal.HasValue || !currIdle.HasValue || !currTotal.HasValue)
                return null;

            long deltaTotal = currTotal.Value - prevTotal.Value;
            long deltaIdle = currIdle.Value - prevIdle.Value;
            if (deltaTotal <= 0 || deltaIdle < 0 || deltaIdle > deltaTotal)
                return null;

            double busyPct = (deltaTotal - deltaIdle) * 100.0 / deltaTotal;
            return Math.Clamp(Math.Round(busyPct, 1), 0.0, 100.0);
        }

        public static double? ComputeNetRateKBps(long? prevBytes, long? currBytes, double elapsedSeconds)
        {
            if (!prevBytes.HasValue || !currBytes.HasValue || elapsedSeconds <= 0.0)
                return null;

            long delta = currBytes.Value - prevBytes.Value;
            if (delta < 0) return null;

            return Math.Round((delta / 1024.0) / elapsedSeconds, 1);
        }

        public static ServerHealthState ClassifyHealth(
            double? cpuPercent,
            double? ramPercent,
            double? diskPercent,
            bool isUnreachable,
            TelemetryThresholds? thresholds = null)
        {
            if (isUnreachable) return ServerHealthState.Critical;

            TelemetryThresholds t = thresholds ?? new TelemetryThresholds();
            bool hasAny = cpuPercent.HasValue || ramPercent.HasValue || diskPercent.HasValue;
            if (!hasAny) return ServerHealthState.Offline;

            if ((cpuPercent.HasValue && cpuPercent.Value > t.CpuCritical) ||
                (ramPercent.HasValue && ramPercent.Value > t.RamCritical) ||
                (diskPercent.HasValue && diskPercent.Value > t.DiskCritical))
            {
                return ServerHealthState.Critical;
            }

            if ((cpuPercent.HasValue && cpuPercent.Value >= t.CpuWarning) ||
                (ramPercent.HasValue && ramPercent.Value >= t.RamWarning) ||
                (diskPercent.HasValue && diskPercent.Value >= t.DiskWarning))
            {
                return ServerHealthState.Warning;
            }

            return ServerHealthState.Healthy;
        }

        public ServerHealthSnapshot RecordSnapshot(
            string serverKey,
            string displayName,
            string environment,
            string endpoint,
            string sourceLabel,
            TelemetrySnapshot raw)
        {
            if (string.IsNullOrWhiteSpace(serverKey)) throw new ArgumentException("Server key is required.", nameof(serverKey));
            if (raw == null) throw new ArgumentNullException(nameof(raw));

            lock (_gate)
            {
                ServerState state = GetOrCreateLocked(serverKey, displayName, environment, endpoint, sourceLabel);
                double? cpuPct = ComputeCpuPercent(state.PrevCpuIdle, state.PrevCpuTotal, raw.CpuIdleTicks, raw.CpuTotalTicks);
                double elapsedSec = state.PrevTimestampUtc.HasValue
                    ? (raw.TimestampUtc - state.PrevTimestampUtc.Value).TotalSeconds
                    : 0.0;
                double? rxKbps = ComputeNetRateKBps(state.PrevNetRx, raw.NetRxBytes, elapsedSec);
                double? txKbps = ComputeNetRateKBps(state.PrevNetTx, raw.NetTxBytes, elapsedSec);

                double? ramPct = (raw.MemoryUsedBytes.HasValue && raw.MemoryTotalBytes.HasValue && raw.MemoryTotalBytes.Value > 0)
                    ? Math.Clamp(Math.Round(raw.MemoryUsedBytes.Value * 100.0 / raw.MemoryTotalBytes.Value, 1), 0.0, 100.0)
                    : null;

                ServerHealthState health = ClassifyHealth(cpuPct, ramPct, raw.DiskUsedPercent, isUnreachable: false, Thresholds);

                var sample = new TelemetrySample(
                    raw.TimestampUtc,
                    cpuPct,
                    ramPct,
                    raw.DiskUsedPercent,
                    rxKbps,
                    txKbps,
                    raw.Load1m ?? raw.CpuPercent,
                    raw.Load5m,
                    raw.Load15m,
                    raw.MemoryUsedBytes,
                    raw.MemoryTotalBytes,
                    raw.UptimeDisplay,
                    health);

                if (raw.CpuIdleTicks.HasValue && raw.CpuTotalTicks.HasValue)
                {
                    state.PrevCpuIdle = raw.CpuIdleTicks;
                    state.PrevCpuTotal = raw.CpuTotalTicks;
                }
                if (raw.NetRxBytes.HasValue && raw.NetTxBytes.HasValue)
                {
                    state.PrevNetRx = raw.NetRxBytes;
                    state.PrevNetTx = raw.NetTxBytes;
                }
                state.PrevTimestampUtc = raw.TimestampUtc;
                state.IsConnected = true;
                state.Health = health;
                state.LastError = null;
                state.LastUpdatedUtc = raw.TimestampUtc;

                state.Samples.Enqueue(sample);
                while (state.Samples.Count > _capacity)
                {
                    state.Samples.Dequeue();
                }

                return ToSnapshotLocked(state);
            }
        }

        public ServerHealthSnapshot RecordError(
            string serverKey,
            string displayName,
            string environment,
            string endpoint,
            string sourceLabel,
            string errorMessage,
            bool markCritical = true)
        {
            lock (_gate)
            {
                ServerState state = GetOrCreateLocked(serverKey, displayName, environment, endpoint, sourceLabel);
                state.IsConnected = false;
                state.LastError = errorMessage;
                state.LastUpdatedUtc = DateTimeOffset.UtcNow;
                state.Health = markCritical && state.Samples.Count > 0 ? ServerHealthState.Critical : ServerHealthState.Offline;
                return ToSnapshotLocked(state);
            }
        }

        public void RegisterServer(string serverKey, string displayName, string environment, string endpoint, string sourceLabel)
        {
            if (string.IsNullOrWhiteSpace(serverKey)) return;
            lock (_gate)
            {
                GetOrCreateLocked(serverKey, displayName, environment, endpoint, sourceLabel);
            }
        }

        public void MarkOffline(string serverKey, string? reason = null)
        {
            lock (_gate)
            {
                if (!_servers.TryGetValue(serverKey, out ServerState? state)) return;
                state.IsConnected = false;
                state.Health = ServerHealthState.Offline;
                state.LastError = reason;
                state.LastUpdatedUtc = DateTimeOffset.UtcNow;
            }
        }

        public void RemoveServer(string serverKey)
        {
            lock (_gate)
            {
                _servers.Remove(serverKey);
            }
        }

        public ServerHealthSnapshot? GetServer(string serverKey)
        {
            lock (_gate)
            {
                return _servers.TryGetValue(serverKey, out ServerState? state) ? ToSnapshotLocked(state) : null;
            }
        }

        public IReadOnlyList<ServerHealthSnapshot> GetAllServers()
        {
            lock (_gate)
            {
                return _servers.Values
                    .OrderByDescending(s => (int)s.Health)
                    .ThenBy(s => s.DisplayName, StringComparer.OrdinalIgnoreCase)
                    .Select(ToSnapshotLocked)
                    .ToList();
            }
        }

        public void Clear()
        {
            lock (_gate)
            {
                _servers.Clear();
            }
        }

        private ServerState GetOrCreateLocked(string key, string displayName, string environment, string endpoint, string sourceLabel)
        {
            if (!_servers.TryGetValue(key, out ServerState? state))
            {
                state = new ServerState
                {
                    ServerKey = key,
                    LastUpdatedUtc = DateTimeOffset.UtcNow
                };
                _servers[key] = state;
            }
            if (!string.IsNullOrWhiteSpace(displayName)) state.DisplayName = displayName;
            state.Environment = environment ?? string.Empty;
            if (!string.IsNullOrWhiteSpace(endpoint)) state.Endpoint = endpoint;
            if (!string.IsNullOrWhiteSpace(sourceLabel)) state.SourceLabel = sourceLabel;
            return state;
        }

        private static ServerHealthSnapshot ToSnapshotLocked(ServerState state)
        {
            TelemetrySample[] history = state.Samples.ToArray();
            TelemetrySample? latest = history.Length > 0 ? history[history.Length - 1] : null;
            return new ServerHealthSnapshot(
                state.ServerKey,
                state.DisplayName,
                state.Environment,
                state.Endpoint,
                state.SourceLabel,
                state.IsConnected,
                state.Health,
                latest,
                history,
                state.LastError,
                state.LastUpdatedUtc);
        }
    }
}
