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
        DateTimeOffset LastModifiedUtc);

    public interface ISftpClientSession : IAsyncDisposable
    {
        bool IsConnected { get; }
        Task<IReadOnlyList<RemoteFileEntry>> ListDirectoryAsync(string remotePath, CancellationToken cancellationToken = default);
        Task UploadFileAsync(string localPath, string remotePath, IProgress<double>? progress = null, CancellationToken cancellationToken = default);
        Task DownloadFileAsync(string remotePath, string localPath, IProgress<double>? progress = null, CancellationToken cancellationToken = default);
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
