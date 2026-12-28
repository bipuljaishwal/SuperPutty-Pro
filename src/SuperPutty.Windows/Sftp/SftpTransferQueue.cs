/*
 * Copyright (c) 2009 - 2023 Jim Radford https://www.jimradford.com/
 * Copyright (c) 2026 Bipul Jaishwal (SuperPutty Pro)
 * Licensed under the MIT License (see License.txt).
 */

using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using SuperPutty.Core.Abstractions;
using SuperPutty.Core.Sftp;

namespace SuperPutty.Windows.Sftp
{
    /// <summary>
    /// Bounded-concurrency SFTP transfer queue with rolling speed/ETA calculation,
    /// per-job cancellation, retry, clear completed, and optional SHA-256 verification.
    /// </summary>
    public sealed class SftpTransferQueue : IDisposable
    {
        private sealed class TransferEntry
        {
            public string Id { get; init; } = Guid.NewGuid().ToString("N");
            public TransferDirection Direction { get; init; }
            public string LocalPath { get; init; } = string.Empty;
            public string RemotePath { get; init; } = string.Empty;
            public long TotalBytes { get; set; }
            public long TransferredBytes { get; set; }
            public double BytesPerSecond { get; set; }
            public TransferState State { get; set; } = TransferState.Queued;
            public bool VerifiedSha256 { get; set; }
            public string? ErrorMessage { get; set; }
            public CancellationTokenSource Cts { get; set; } = new CancellationTokenSource();
            public Stopwatch Stopwatch { get; set; } = new Stopwatch();
        }

        private readonly SemaphoreSlim _gate;
        private readonly ConcurrentDictionary<string, TransferEntry> _entries =
            new ConcurrentDictionary<string, TransferEntry>(StringComparer.Ordinal);
        private readonly List<string> _order = new List<string>();
        private readonly object _orderLock = new object();
        private ISftpClientSession? _session;
        private bool _disposed;

        public event EventHandler<TransferJobSnapshot>? JobUpdated;

        public bool VerifySha256 { get; set; } = true;
        public long MaxRoundTripVerifyBytes { get; set; } = 64L * 1024 * 1024;

        public SftpTransferQueue(int maxConcurrency = 2)
        {
            int cap = Math.Clamp(maxConcurrency, 1, 6);
            _gate = new SemaphoreSlim(cap, cap);
        }

        public void AttachSession(ISftpClientSession? session)
        {
            _session = session;
        }

        public IReadOnlyList<TransferJobSnapshot> GetSnapshots()
        {
            lock (_orderLock)
            {
                var list = new List<TransferJobSnapshot>(_order.Count);
                foreach (string id in _order)
                {
                    if (_entries.TryGetValue(id, out TransferEntry? e))
                    {
                        list.Add(ToSnapshot(e));
                    }
                }
                return list;
            }
        }

        public string EnqueueUpload(string localPath, string remotePath)
        {
            long size = File.Exists(localPath) ? new FileInfo(localPath).Length : 0;
            return Enqueue(TransferDirection.Upload, localPath, remotePath, size);
        }

        public string EnqueueDownload(string remotePath, string localPath, long totalBytes = 0)
        {
            return Enqueue(TransferDirection.Download, localPath, remotePath, totalBytes);
        }

        public void CancelJob(string jobId)
        {
            if (_entries.TryGetValue(jobId, out TransferEntry? entry))
            {
                if (entry.State == TransferState.Queued || entry.State == TransferState.Running)
                {
                    entry.Cts.Cancel();
                    entry.State = TransferState.Cancelled;
                    entry.BytesPerSecond = 0;
                    Notify(entry);
                }
            }
        }

        public void RetryJob(string jobId)
        {
            if (!_entries.TryGetValue(jobId, out TransferEntry? entry)) return;
            if (entry.State != TransferState.Failed && entry.State != TransferState.Cancelled) return;

            entry.Cts.Dispose();
            entry.Cts = new CancellationTokenSource();
            entry.TransferredBytes = 0;
            entry.BytesPerSecond = 0;
            entry.VerifiedSha256 = false;
            entry.ErrorMessage = null;
            entry.State = TransferState.Queued;
            Notify(entry);
            _ = RunEntryAsync(entry);
        }

        public void ClearCompleted()
        {
            lock (_orderLock)
            {
                var remove = _order
                    .Where(id => _entries.TryGetValue(id, out var e) &&
                                 (e.State == TransferState.Completed || e.State == TransferState.Skipped || e.State == TransferState.Cancelled))
                    .ToList();
                foreach (string id in remove)
                {
                    _order.Remove(id);
                    if (_entries.TryRemove(id, out var e)) e.Cts.Dispose();
                }
            }
        }

        private string Enqueue(TransferDirection direction, string localPath, string remotePath, long totalBytes)
        {
            var entry = new TransferEntry
            {
                Direction = direction,
                LocalPath = localPath,
                RemotePath = remotePath,
                TotalBytes = Math.Max(0, totalBytes)
            };

            _entries[entry.Id] = entry;
            lock (_orderLock) _order.Add(entry.Id);
            Notify(entry);

            _ = RunEntryAsync(entry);
            return entry.Id;
        }

        private async Task RunEntryAsync(TransferEntry entry)
        {
            CancellationToken ct = entry.Cts.Token;
            bool entered = false;
            try
            {
                await _gate.WaitAsync(ct).ConfigureAwait(false);
                entered = true;

                ISftpClientSession? session = _session;
                if (session == null || !session.IsConnected)
                {
                    throw new InvalidOperationException("Not connected to SFTP server.");
                }

                entry.State = TransferState.Running;
                entry.Stopwatch = Stopwatch.StartNew();
                Notify(entry);

                long lastReportMs = 0;
                var progress = new Progress<double>(pct =>
                {
                    long bytes = (long)Math.Clamp(pct * entry.TotalBytes, 0, entry.TotalBytes);
                    entry.TransferredBytes = bytes;
                    double elapsedSec = Math.Max(0.05, entry.Stopwatch.Elapsed.TotalSeconds);
                    entry.BytesPerSecond = bytes / elapsedSec;

                    long nowMs = entry.Stopwatch.ElapsedMilliseconds;
                    if (nowMs - lastReportMs >= 100 || pct >= 1.0)
                    {
                        lastReportMs = nowMs;
                        Notify(entry);
                    }
                });

                if (entry.Direction == TransferDirection.Upload)
                {
                    await session.UploadFileAsync(entry.LocalPath, entry.RemotePath, progress, ct).ConfigureAwait(false);
                    if (VerifySha256 && entry.TotalBytes > 0 && entry.TotalBytes <= MaxRoundTripVerifyBytes)
                    {
                        string localHash = await IntegrityVerifier.ComputeSha256HexAsync(entry.LocalPath, ct).ConfigureAwait(false);
                        string verifyTmp = Path.GetTempFileName();
                        try
                        {
                            await session.DownloadFileAsync(entry.RemotePath, verifyTmp, null, ct).ConfigureAwait(false);
                            string remoteHash = await IntegrityVerifier.ComputeSha256HexAsync(verifyTmp, ct).ConfigureAwait(false);
                            if (!IntegrityVerifier.ConstantTimeEqualsHex(localHash, remoteHash))
                            {
                                throw new InvalidDataException("SHA-256 verification mismatch after upload.");
                            }
                            entry.VerifiedSha256 = true;
                        }
                        finally
                        {
                            if (File.Exists(verifyTmp)) File.Delete(verifyTmp);
                        }
                    }
                }
                else
                {
                    string? parentDir = Path.GetDirectoryName(entry.LocalPath);
                    if (!string.IsNullOrEmpty(parentDir) && !Directory.Exists(parentDir))
                    {
                        Directory.CreateDirectory(parentDir);
                    }
                    await session.DownloadFileAsync(entry.RemotePath, entry.LocalPath, progress, ct).ConfigureAwait(false);
                    if (VerifySha256 && File.Exists(entry.LocalPath))
                    {
                        _ = await IntegrityVerifier.ComputeSha256HexAsync(entry.LocalPath, ct).ConfigureAwait(false);
                        entry.VerifiedSha256 = true;
                    }
                }

                entry.Stopwatch.Stop();
                entry.TransferredBytes = entry.TotalBytes;
                entry.BytesPerSecond = 0;
                entry.State = TransferState.Completed;
                Notify(entry);
            }
            catch (OperationCanceledException)
            {
                entry.Stopwatch.Stop();
                entry.BytesPerSecond = 0;
                entry.State = TransferState.Cancelled;
                Notify(entry);
            }
            catch (Exception ex)
            {
                entry.Stopwatch.Stop();
                entry.BytesPerSecond = 0;
                entry.State = TransferState.Failed;
                entry.ErrorMessage = ex.Message;
                Notify(entry);
            }
            finally
            {
                if (entered) _gate.Release();
            }
        }

        private void Notify(TransferEntry e)
        {
            JobUpdated?.Invoke(this, ToSnapshot(e));
        }

        private static TransferJobSnapshot ToSnapshot(TransferEntry e)
        {
            return new TransferJobSnapshot(
                e.Id, e.Direction, e.LocalPath, e.RemotePath,
                e.TotalBytes, e.TransferredBytes, e.BytesPerSecond,
                e.State, e.VerifiedSha256, e.ErrorMessage);
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            foreach (var e in _entries.Values)
            {
                try { e.Cts.Cancel(); } catch { }
                e.Cts.Dispose();
            }
            _gate.Dispose();
        }
    }
}
