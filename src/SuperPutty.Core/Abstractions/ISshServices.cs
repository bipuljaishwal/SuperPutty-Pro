/*
 * Copyright (c) 2009 - 2023 Jim Radford https://www.jimradford.com/
 * Copyright (c) 2026 Bipul Jaishwal (SuperPutty Pro)
 * Licensed under the MIT License (see License.txt).
 */

using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using SuperPutty.Core.Models;

namespace SuperPutty.Core.Abstractions
{
    public sealed record RemoteFileEntry(
        string Name,
        string FullPath,
        bool IsDirectory,
        long SizeBytes,
        DateTimeOffset LastModifiedUtc,
        int? PermissionsMode = null);

    public interface ISftpClientSession : IAsyncDisposable
    {
        bool IsConnected { get; }
        Task<string> GetWorkingDirectoryAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult("/");
        Task<IReadOnlyList<RemoteFileEntry>> ListDirectoryAsync(string remotePath, CancellationToken cancellationToken = default);
        Task UploadFileAsync(string localPath, string remotePath, IProgress<double>? progress = null, CancellationToken cancellationToken = default);
        Task DownloadFileAsync(string remotePath, string localPath, IProgress<double>? progress = null, CancellationToken cancellationToken = default);

        Task<bool> ExistsAsync(string remotePath, CancellationToken cancellationToken = default) =>
            Task.FromResult(false);

        Task<RemoteFileEntry?> GetEntryAsync(string remotePath, CancellationToken cancellationToken = default) =>
            Task.FromResult<RemoteFileEntry?>(null);

        Task CreateDirectoryAsync(string remotePath, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        Task CreateEmptyFileAsync(string remotePath, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        Task RenameAsync(string oldRemotePath, string newRemotePath, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        Task DeleteAsync(string remotePath, bool isDirectory, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        Task SetPermissionsAsync(string remotePath, int octalMode, bool recursive = false, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();
    }

    public interface ISshTunnelManager : IAsyncDisposable
    {
        event EventHandler<TunnelStatus>? StatusChanged;
        IReadOnlyList<TunnelStatus> GetStatuses();
        Task StartTunnelAsync(TunnelDefinition definition, CancellationToken cancellationToken = default);
        Task StopTunnelAsync(string tunnelId, CancellationToken cancellationToken = default);
        Task StopAllAsync(CancellationToken cancellationToken = default);
    }

    public interface ITelemetryCollector
    {
        Task<TelemetrySnapshot?> CollectAsync(CancellationToken cancellationToken = default);
    }
}
