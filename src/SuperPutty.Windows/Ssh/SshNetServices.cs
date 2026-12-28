/*
 * Copyright (c) 2009 - 2023 Jim Radford https://www.jimradford.com/
 * Copyright (c) 2026 Bipul Jaishwal (SuperPutty Pro)
 * Licensed under the MIT License (see License.txt).
 */

using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Renci.SshNet;
using Renci.SshNet.Sftp;
using SuperPutty.Core.Abstractions;
using SuperPutty.Core.Models;
using SuperPutty.Core.Telemetry;

namespace SuperPutty.Windows.Ssh
{
    internal static class SshConnectionFactory
    {
        public static ConnectionInfo Build(
            string host,
            int port,
            string username,
            string? privateKeyPath = null,
            string? password = null,
            string? privateKeyPassphrase = null,
            byte[]? privateKeyBytes = null)
        {
            if (string.IsNullOrWhiteSpace(host))
                throw new ArgumentException("SSH host is required.", nameof(host));
            if (port < 1 || port > 65535)
                throw new ArgumentOutOfRangeException(nameof(port), "Port must be between 1 and 65535.");
            if (string.IsNullOrWhiteSpace(username))
                throw new ArgumentException("SSH username is required.", nameof(username));

            var methods = new List<AuthenticationMethod>();
            if (privateKeyBytes != null && privateKeyBytes.Length > 0)
            {
                using var ms = new MemoryStream(privateKeyBytes, writable: false);
                PrivateKeyFile keyFile = string.IsNullOrEmpty(privateKeyPassphrase)
                    ? new PrivateKeyFile(ms)
                    : new PrivateKeyFile(ms, privateKeyPassphrase);
                methods.Add(new PrivateKeyAuthenticationMethod(username, keyFile));
            }
            else if (!string.IsNullOrWhiteSpace(privateKeyPath))
            {
                if (!File.Exists(privateKeyPath))
                    throw new FileNotFoundException("Private key file was not found.", privateKeyPath);

                PrivateKeyFile keyFile = string.IsNullOrEmpty(privateKeyPassphrase)
                    ? new PrivateKeyFile(privateKeyPath)
                    : new PrivateKeyFile(privateKeyPath, privateKeyPassphrase);
                methods.Add(new PrivateKeyAuthenticationMethod(username, keyFile));
            }
            if (!string.IsNullOrEmpty(password))
            {
                methods.Add(new PasswordAuthenticationMethod(username, password));
            }
            if (methods.Count == 0)
            {
                throw new InvalidOperationException("Provide a private key file, password, or Vault secret to connect.");
            }

            return new ConnectionInfo(host.Trim(), port, username.Trim(), methods.ToArray())
            {
                Timeout = TimeSpan.FromSeconds(15)
            };
        }
    }

    public sealed class SshNetSftpSession : ISftpClientSession
    {
        private readonly SftpClient _client;

        public SshNetSftpSession(ConnectionInfo connectionInfo)
        {
            _client = new SftpClient(connectionInfo ?? throw new ArgumentNullException(nameof(connectionInfo)));
        }

        public static SshNetSftpSession Create(
            string host,
            int port,
            string username,
            string? privateKeyPath = null,
            string? password = null,
            string? privateKeyPassphrase = null,
            byte[]? privateKeyBytes = null)
        {
            return new SshNetSftpSession(
                SshConnectionFactory.Build(host, port, username, privateKeyPath, password, privateKeyPassphrase, privateKeyBytes));
        }

        public bool IsConnected => _client.IsConnected;

        public Task<string> GetWorkingDirectoryAsync(CancellationToken cancellationToken = default)
        {
            return Task.Run(() =>
            {
                try
                {
                    string wd = _client.WorkingDirectory;
                    return string.IsNullOrWhiteSpace(wd) ? "/" : wd;
                }
                catch
                {
                    return "/";
                }
            }, cancellationToken);
        }

        public Task ConnectAsync(CancellationToken cancellationToken = default)
        {
            return _client.ConnectAsync(cancellationToken);
        }

        public async Task<IReadOnlyList<RemoteFileEntry>> ListDirectoryAsync(string remotePath, CancellationToken cancellationToken = default)
        {
            var entries = new List<RemoteFileEntry>();
            await foreach (ISftpFile file in _client.ListDirectoryAsync(remotePath, cancellationToken).ConfigureAwait(false))
            {
                if (file.Name == ".") continue;
                bool isDir = file.IsDirectory;
                long size = file.Length;
                int mode = GetMode(file);

                // Resolve symbolic links so directory symlinks (e.g., tomcat_logs -> /opt/tomcat/logs/)
                // are treated as directories for browsing and recursive download instead of failing
                // with SSH_FX_FAILURE when opened as regular files.
                if (file.IsSymbolicLink && !isDir)
                {
                    try
                    {
                        var targetAttrs = _client.GetAttributes(file.FullName);
                        if (targetAttrs != null)
                        {
                            isDir = targetAttrs.IsDirectory;
                            if (!isDir) size = targetAttrs.Size;
                        }
                    }
                    catch
                    {
                        // Broken or restricted symlink — leave as-is without failing the listing.
                    }
                }

                entries.Add(new RemoteFileEntry(
                    file.Name,
                    file.FullName,
                    isDir,
                    size,
                    new DateTimeOffset(file.LastWriteTimeUtc, TimeSpan.Zero),
                    mode));
            }
            return entries.OrderByDescending(e => e.IsDirectory).ThenBy(e => e.Name, StringComparer.OrdinalIgnoreCase).ToList();
        }

        public Task<bool> ExistsAsync(string remotePath, CancellationToken cancellationToken = default)
        {
            return Task.Run(() => _client.Exists(remotePath), cancellationToken);
        }

        public Task<RemoteFileEntry?> GetEntryAsync(string remotePath, CancellationToken cancellationToken = default)
        {
            return Task.Run<RemoteFileEntry?>(() =>
            {
                if (!_client.Exists(remotePath)) return null;
                ISftpFile f = _client.Get(remotePath);
                return new RemoteFileEntry(
                    f.Name, f.FullName, f.IsDirectory, f.Length,
                    new DateTimeOffset(f.LastWriteTimeUtc, TimeSpan.Zero), GetMode(f));
            }, cancellationToken);
        }

        public Task CreateDirectoryAsync(string remotePath, CancellationToken cancellationToken = default)
        {
            return Task.Run(() => _client.CreateDirectory(remotePath), cancellationToken);
        }

        public Task CreateEmptyFileAsync(string remotePath, CancellationToken cancellationToken = default)
        {
            return Task.Run(() =>
            {
                using var ms = new MemoryStream(Array.Empty<byte>());
                _client.UploadFile(ms, remotePath, canOverride: false);
            }, cancellationToken);
        }

        public Task RenameAsync(string oldRemotePath, string newRemotePath, CancellationToken cancellationToken = default)
        {
            return Task.Run(() => _client.RenameFile(oldRemotePath, newRemotePath), cancellationToken);
        }

        public Task DeleteAsync(string remotePath, bool isDirectory, CancellationToken cancellationToken = default)
        {
            return Task.Run(() =>
            {
                if (isDirectory) DeleteDirectoryRecursive(remotePath, cancellationToken);
                else _client.DeleteFile(remotePath);
            }, cancellationToken);
        }

        private void DeleteDirectoryRecursive(string remotePath, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            foreach (ISftpFile child in _client.ListDirectory(remotePath))
            {
                if (child.Name == "." || child.Name == "..") continue;
                if (child.IsDirectory) DeleteDirectoryRecursive(child.FullName, cancellationToken);
                else _client.DeleteFile(child.FullName);
            }
            _client.DeleteDirectory(remotePath);
        }

        public Task SetPermissionsAsync(string remotePath, int octalMode, bool recursive = false, CancellationToken cancellationToken = default)
        {
            return Task.Run(() =>
            {
                short mode = (short)(octalMode & 0x1FF);
                if (recursive && _client.Get(remotePath).IsDirectory)
                {
                    ChmodRecursive(remotePath, mode, cancellationToken);
                }
                else
                {
                    _client.ChangePermissions(remotePath, mode);
                }
            }, cancellationToken);
        }

        private void ChmodRecursive(string dirPath, short mode, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            _client.ChangePermissions(dirPath, mode);
            foreach (ISftpFile child in _client.ListDirectory(dirPath))
            {
                if (child.Name == "." || child.Name == "..") continue;
                if (child.IsDirectory) ChmodRecursive(child.FullName, mode, cancellationToken);
                else _client.ChangePermissions(child.FullName, mode);
            }
        }

        private static int GetMode(ISftpFile file)
        {
            int m = 0;
            if (file.OwnerCanRead) m |= 0x100;
            if (file.OwnerCanWrite) m |= 0x080;
            if (file.OwnerCanExecute) m |= 0x040;
            if (file.GroupCanRead) m |= 0x020;
            if (file.GroupCanWrite) m |= 0x010;
            if (file.GroupCanExecute) m |= 0x008;
            if (file.OthersCanRead) m |= 0x004;
            if (file.OthersCanWrite) m |= 0x002;
            if (file.OthersCanExecute) m |= 0x001;
            return m;
        }

        public Task UploadFileAsync(string localPath, string remotePath, IProgress<double>? progress = null, CancellationToken cancellationToken = default)
        {
            return Task.Run(() =>
            {
                using var fs = new FileStream(localPath, FileMode.Open, FileAccess.Read, FileShare.Read);
                long total = Math.Max(1, fs.Length);
                _client.UploadFile(fs, remotePath, canOverride: true, uploaded =>
                {
                    progress?.Report(Math.Clamp((double)uploaded / total, 0.0, 1.0));
                });
            }, cancellationToken);
        }

        public Task DownloadFileAsync(string remotePath, string localPath, IProgress<double>? progress = null, CancellationToken cancellationToken = default)
        {
            return Task.Run(() =>
            {
                ISftpFile attrs = _client.Get(remotePath);
                long total = Math.Max(1, attrs.Length);
                using var fs = new FileStream(localPath, FileMode.Create, FileAccess.Write, FileShare.None);
                _client.DownloadFile(remotePath, fs, downloaded =>
                {
                    progress?.Report(Math.Clamp((double)downloaded / total, 0.0, 1.0));
                });
            }, cancellationToken);
        }

        public ValueTask DisposeAsync()
        {
            if (_client.IsConnected)
            {
                _client.Disconnect();
            }
            _client.Dispose();
            return ValueTask.CompletedTask;
        }
    }

    public sealed class SshNetTunnelManager : ISshTunnelManager
    {
        private readonly SshClient _sshClient;
        private readonly ConcurrentDictionary<string, (ForwardedPort Port, TunnelStatus Status)> _tunnels =
            new ConcurrentDictionary<string, (ForwardedPort, TunnelStatus)>(StringComparer.OrdinalIgnoreCase);

        public SshNetTunnelManager(ConnectionInfo connectionInfo)
        {
            _sshClient = new SshClient(connectionInfo ?? throw new ArgumentNullException(nameof(connectionInfo)));
        }

        /// <summary>
        /// Creates a tunnel manager using an SSH private key file and/or password authentication.
        /// Credentials remain strictly in memory and are never logged or passed via CLI arguments.
        /// </summary>
        public static SshNetTunnelManager Create(
            string host,
            int port,
            string username,
            string? privateKeyPath = null,
            string? password = null,
            string? privateKeyPassphrase = null,
            byte[]? privateKeyBytes = null)
        {
            return new SshNetTunnelManager(
                SshConnectionFactory.Build(host, port, username, privateKeyPath, password, privateKeyPassphrase, privateKeyBytes));
        }

        public async Task ConnectAsync(CancellationToken cancellationToken = default)
        {
            if (!_sshClient.IsConnected)
            {
                await _sshClient.ConnectAsync(cancellationToken).ConfigureAwait(false);
            }
        }

        public event EventHandler<TunnelStatus>? StatusChanged;

        public IReadOnlyList<TunnelStatus> GetStatuses()
        {
            return _tunnels.Values.Select(v => v.Status).ToList();
        }

        public async Task StartTunnelAsync(TunnelDefinition definition, CancellationToken cancellationToken = default)
        {
            if (definition == null) throw new ArgumentNullException(nameof(definition));

            if (!_sshClient.IsConnected)
            {
                await _sshClient.ConnectAsync(cancellationToken).ConfigureAwait(false);
            }

            if (_tunnels.ContainsKey(definition.Id))
            {
                await StopTunnelAsync(definition.Id, cancellationToken).ConfigureAwait(false);
            }

            string bind = string.IsNullOrWhiteSpace(definition.BindAddress) ? "127.0.0.1" : definition.BindAddress;
            ForwardedPort port = definition.Direction switch
            {
                TunnelDirection.Local => new ForwardedPortLocal(
                    bind, (uint)definition.BindPort, definition.TargetHost ?? "127.0.0.1", (uint)(definition.TargetPort ?? 0)),
                TunnelDirection.Remote => new ForwardedPortRemote(
                    bind, (uint)definition.BindPort, definition.TargetHost ?? "127.0.0.1", (uint)(definition.TargetPort ?? 0)),
                TunnelDirection.Dynamic => new ForwardedPortDynamic(bind, (uint)definition.BindPort),
                _ => throw new NotSupportedException($"Unsupported tunnel direction: {definition.Direction}")
            };

            UpdateStatus(definition.Id, port, TunnelState.Starting, null);
            try
            {
                _sshClient.AddForwardedPort(port);
                port.Exception += (s, e) => UpdateStatus(definition.Id, port, TunnelState.Failed, e.Exception?.Message);
                port.Start();
                UpdateStatus(definition.Id, port, TunnelState.Running, null);
            }
            catch (Exception ex)
            {
                UpdateStatus(definition.Id, port, TunnelState.Failed, ex.Message);
                throw;
            }
        }

        public Task StopTunnelAsync(string tunnelId, CancellationToken cancellationToken = default)
        {
            if (_tunnels.TryRemove(tunnelId, out var entry))
            {
                try
                {
                    if (entry.Port.IsStarted) entry.Port.Stop();
                    _sshClient.RemoveForwardedPort(entry.Port);
                }
                catch
                {
                }
                var stopped = new TunnelStatus(tunnelId, TunnelState.Stopped);
                StatusChanged?.Invoke(this, stopped);
            }
            return Task.CompletedTask;
        }

        public async Task StopAllAsync(CancellationToken cancellationToken = default)
        {
            foreach (string id in _tunnels.Keys.ToList())
            {
                await StopTunnelAsync(id, cancellationToken).ConfigureAwait(false);
            }
        }

        private void UpdateStatus(string id, ForwardedPort port, TunnelState state, string? error)
        {
            var status = new TunnelStatus(id, state, error);
            _tunnels[id] = (port, status);
            StatusChanged?.Invoke(this, status);
        }

        public async ValueTask DisposeAsync()
        {
            await StopAllAsync().ConfigureAwait(false);
            if (_sshClient.IsConnected) _sshClient.Disconnect();
            _sshClient.Dispose();
        }
    }

    public sealed class SshNetTelemetryCollector : ITelemetryCollector, IDisposable
    {
        private readonly SshClient _client;

        public SshNetTelemetryCollector(ConnectionInfo connectionInfo)
        {
            _client = new SshClient(connectionInfo ?? throw new ArgumentNullException(nameof(connectionInfo)));
        }

        public static SshNetTelemetryCollector Create(
            string host,
            int port,
            string username,
            string? privateKeyPath = null,
            string? password = null,
            string? privateKeyPassphrase = null,
            byte[]? privateKeyBytes = null)
        {
            return new SshNetTelemetryCollector(
                SshConnectionFactory.Build(host, port, username, privateKeyPath, password, privateKeyPassphrase, privateKeyBytes));
        }

        public async Task<TelemetrySnapshot?> CollectAsync(CancellationToken cancellationToken = default)
        {
            try
            {
                if (!_client.IsConnected)
                {
                    await _client.ConnectAsync(cancellationToken).ConfigureAwait(false);
                }

                return await Task.Run(() =>
                {
                    using SshCommand cmd = _client.CreateCommand(LinuxTelemetryParser.ProbeCommand);
                    cmd.CommandTimeout = TimeSpan.FromSeconds(5);
                    string output = cmd.Execute();
                    return LinuxTelemetryParser.Parse(output);
                }, cancellationToken).ConfigureAwait(false);
            }
            catch
            {
                return null;
            }
        }

        public void Dispose()
        {
            if (_client.IsConnected) _client.Disconnect();
            _client.Dispose();
        }
    }
}
