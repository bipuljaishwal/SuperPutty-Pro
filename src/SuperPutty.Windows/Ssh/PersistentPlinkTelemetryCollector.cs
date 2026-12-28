/*
 * Copyright (c) 2009 - 2023 Jim Radford https://www.jimradford.com/
 * Copyright (c) 2026 Bipul Jaishwal (SuperPutty Pro)
 * Licensed under the MIT License (see License.txt).
 */

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using SuperPutty.Core.Models;
using SuperPutty.Core.Security;
using SuperPutty.Core.Telemetry;

namespace SuperPutty.Windows.Ssh
{
    /// <summary>
    /// Maintains a single persistent <c>plink.exe ... sh</c> session per monitored server so
    /// telemetry polling never spawns/kills a new TCP/SSH handshake every few seconds.
    /// Uses stdin framing with unique markers and closes gracefully via EOF/exit before disposal.
    /// </summary>
    public sealed class PersistentPlinkTelemetryCollector : IDisposable
    {
        private readonly string _plinkExe;
        private readonly IReadOnlyList<string> _arguments;
        private readonly SemaphoreSlim _probeLock = new SemaphoreSlim(1, 1);
        private readonly object _stateLock = new object();
        private readonly Queue<string> _recentStderr = new Queue<string>();
        private readonly StringBuilder _stdoutBuffer = new StringBuilder();

        private Process? _process;
        private StreamWriter? _stdinWriter;
        private Task? _stdoutReaderTask;
        private Task? _stderrReaderTask;
        private string? _activeMarker;
        private TaskCompletionSource<string>? _activeTcs;
        private bool _disposed;

        public string Identity { get; }
        public DateTimeOffset LastActivityUtc { get; private set; } = DateTimeOffset.UtcNow;

        public bool IsRunning
        {
            get
            {
                lock (_stateLock)
                {
                    return _process != null && !_process.HasExited;
                }
            }
        }

        public PersistentPlinkTelemetryCollector(string plinkExe, PlinkLaunchPlan launchPlan)
        {
            if (string.IsNullOrWhiteSpace(plinkExe))
                throw new ArgumentException("plink.exe path is required.", nameof(plinkExe));
            if (launchPlan == null || !launchPlan.CanLaunch)
                throw new ArgumentException("A launchable PlinkLaunchPlan is required.", nameof(launchPlan));

            _plinkExe = plinkExe;
            _arguments = launchPlan.Arguments;
            Identity = launchPlan.BuildIdentity(plinkExe);
        }

        public async Task<(TelemetrySnapshot? Snapshot, string? ErrorHint)> CollectAsync(
            CancellationToken cancellationToken = default)
        {
            await _probeLock.WaitAsync(cancellationToken).ConfigureAwait(false);
            try
            {
                if (_disposed)
                {
                    return (null, "collector closed");
                }

                LastActivityUtc = DateTimeOffset.UtcNow;

                string? startError = EnsureProcessStarted();
                if (startError != null)
                {
                    return (null, startError);
                }

                string marker = PlinkTelemetryHelpers.CreateEndMarker();
                var tcs = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);

                StreamWriter? writer;
                lock (_stateLock)
                {
                    if (_process == null || _process.HasExited || _stdinWriter == null)
                    {
                        return (null, BuildStderrHint("session closed"));
                    }
                    _stdoutBuffer.Clear();
                    _activeMarker = marker;
                    _activeTcs = tcs;
                    writer = _stdinWriter;
                }

                try
                {
                    string framed = PlinkTelemetryHelpers.BuildFramedProbeCommand(marker);
                    await writer.WriteAsync(framed).ConfigureAwait(false);
                    await writer.FlushAsync().ConfigureAwait(false);
                }
                catch (Exception ex)
                {
                    ClearActiveWaiter();
                    await CloseSessionGracefullyAsync().ConfigureAwait(false);
                    return (null, BuildStderrHint(ex.Message));
                }

                using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
                timeoutCts.CancelAfter(TimeSpan.FromSeconds(PlinkTelemetryHelpers.ProbeTimeoutSeconds));
                using CancellationTokenRegistration reg = timeoutCts.Token.Register(() =>
                {
                    tcs.TrySetCanceled(timeoutCts.Token);
                });

                try
                {
                    string output = await tcs.Task.ConfigureAwait(false);
                    LastActivityUtc = DateTimeOffset.UtcNow;
                    TelemetrySnapshot parsed = LinuxTelemetryParser.Parse(output);
                    if (!parsed.HasAnyMetric)
                    {
                        return (null, "no metrics returned");
                    }
                    return (parsed, null);
                }
                catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
                {
                    await CloseSessionGracefullyAsync().ConfigureAwait(false);
                    return (null, "timed out");
                }
                catch (Exception ex)
                {
                    await WaitBrieflyForStderrAsync().ConfigureAwait(false);
                    string hint = BuildStderrHint(ex.Message);
                    await CloseSessionGracefullyAsync().ConfigureAwait(false);
                    return (null, hint);
                }
                finally
                {
                    ClearActiveWaiter();
                }
            }
            finally
            {
                _probeLock.Release();
            }
        }

        private string? EnsureProcessStarted()
        {
            lock (_stateLock)
            {
                if (_process != null && !_process.HasExited && _stdinWriter != null)
                {
                    return null;
                }
            }

            CloseSessionGracefullySync();

            try
            {
                var psi = new ProcessStartInfo
                {
                    FileName = _plinkExe,
                    RedirectStandardInput = true,
                    RedirectStandardOutput = true,
                    RedirectStandardError = true,
                    UseShellExecute = false,
                    CreateNoWindow = true,
                    StandardOutputEncoding = Encoding.UTF8,
                    StandardErrorEncoding = Encoding.UTF8
                };
                foreach (string arg in _arguments)
                {
                    psi.ArgumentList.Add(arg);
                }

                var proc = new Process { StartInfo = psi };
                if (!proc.Start())
                {
                    proc.Dispose();
                    return "failed to launch plink.exe";
                }

                var writer = new StreamWriter(
                    proc.StandardInput.BaseStream,
                    new UTF8Encoding(encoderShouldEmitUTF8Identifier: false))
                {
                    NewLine = "\n"
                };

                lock (_stateLock)
                {
                    _recentStderr.Clear();
                    _stdoutBuffer.Clear();
                    _process = proc;
                    _stdinWriter = writer;
                    _stdoutReaderTask = Task.Run(() => ReadStdoutLoopAsync(proc));
                    _stderrReaderTask = Task.Run(() => ReadStderrLoopAsync(proc));
                }

                return null;
            }
            catch (Exception ex)
            {
                return RedactAndTrim(ex.Message);
            }
        }

        private async Task ReadStdoutLoopAsync(Process proc)
        {
            char[] chunk = new char[2048];
            try
            {
                StreamReader reader = proc.StandardOutput;
                while (true)
                {
                    int read = await reader.ReadAsync(chunk, 0, chunk.Length).ConfigureAwait(false);
                    if (read <= 0) break;

                    TaskCompletionSource<string>? completed = null;
                    string payload = string.Empty;

                    lock (_stateLock)
                    {
                        _stdoutBuffer.Append(chunk, 0, read);
                        // Guard against runaway output from a misbehaving remote profile banner.
                        if (_stdoutBuffer.Length > 64 * 1024)
                        {
                            _stdoutBuffer.Remove(0, _stdoutBuffer.Length - 32 * 1024);
                        }

                        if (!string.IsNullOrEmpty(_activeMarker) &&
                            _activeTcs != null &&
                            PlinkTelemetryHelpers.TryExtractFramedOutput(_stdoutBuffer, _activeMarker!, out payload))
                        {
                            completed = _activeTcs;
                            _activeMarker = null;
                            _activeTcs = null;
                        }
                    }

                    completed?.TrySetResult(payload);
                }
            }
            catch
            {
                // Process exited or pipe closed — handled by EOF notification below.
            }
            finally
            {
                TaskCompletionSource<string>? pending;
                lock (_stateLock)
                {
                    pending = _activeTcs;
                    _activeTcs = null;
                    _activeMarker = null;
                }
                if (pending != null)
                {
                    await WaitBrieflyForStderrAsync().ConfigureAwait(false);
                    int exitCode = 0;
                    try { if (proc.HasExited) exitCode = proc.ExitCode; } catch { }
                    string fallback = exitCode != 0 ? $"exit code {exitCode}" : "session closed";
                    pending.TrySetException(new IOException(BuildStderrHint(fallback)));
                }
            }
        }

        private async Task ReadStderrLoopAsync(Process proc)
        {
            try
            {
                StreamReader reader = proc.StandardError;
                while (true)
                {
                    string? line = await reader.ReadLineAsync().ConfigureAwait(false);
                    if (line == null) break;
                    string trimmed = line.Trim();
                    if (trimmed.Length == 0) continue;

                    lock (_stateLock)
                    {
                        _recentStderr.Enqueue(trimmed);
                        while (_recentStderr.Count > 12)
                        {
                            _recentStderr.Dequeue();
                        }
                    }
                }
            }
            catch
            {
            }
        }

        private async Task WaitBrieflyForStderrAsync()
        {
            Task? errTask;
            lock (_stateLock)
            {
                errTask = _stderrReaderTask;
            }
            if (errTask != null && !errTask.IsCompleted)
            {
                await Task.WhenAny(errTask, Task.Delay(250)).ConfigureAwait(false);
            }
        }

        private void ClearActiveWaiter()
        {
            lock (_stateLock)
            {
                _activeMarker = null;
                _activeTcs = null;
            }
        }

        private string BuildStderrHint(string fallback)
        {
            string joined;
            lock (_stateLock)
            {
                joined = _recentStderr.Count > 0
                    ? string.Join(" ", _recentStderr.Where(l => !string.IsNullOrWhiteSpace(l)))
                    : fallback;
            }
            return RedactAndTrim(joined);
        }

        private static string RedactAndTrim(string raw)
        {
            string redacted = CoreSecretRedactor.Redact(raw ?? string.Empty).Trim();
            if (redacted.Length > 140)
            {
                redacted = redacted.Substring(0, 137) + "...";
            }
            return redacted;
        }

        private Task CloseSessionGracefullyAsync()
        {
            return Task.Run(CloseSessionGracefullySync);
        }

        private void CloseSessionGracefullySync()
        {
            Process? proc;
            StreamWriter? writer;
            lock (_stateLock)
            {
                proc = _process;
                writer = _stdinWriter;
                _process = null;
                _stdinWriter = null;
                _activeMarker = null;
                _activeTcs = null;
                _stdoutBuffer.Clear();
            }

            if (writer != null)
            {
                try
                {
                    if (proc != null && !proc.HasExited)
                    {
                        writer.Write("exit\n");
                        writer.Flush();
                    }
                }
                catch { }
                try { writer.Dispose(); } catch { }
            }

            if (proc != null)
            {
                try
                {
                    if (!proc.HasExited && !proc.WaitForExit(800))
                    {
                        proc.Kill(entireProcessTree: true);
                    }
                }
                catch { }
                try { proc.Dispose(); } catch { }
            }
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            CloseSessionGracefullySync();
            try { _probeLock.Dispose(); } catch { }
        }
    }
}
