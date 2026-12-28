/*
 * Copyright (c) 2009 - 2023 Jim Radford https://www.jimradford.com/
 * Copyright (c) 2026 Bipul Jaishwal (SuperPutty Pro)
 * Licensed under the MIT License (see License.txt).
 */

using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace SuperPutty.Core.Abstractions
{
    public enum AuditEventType
    {
        SessionConnect,
        SessionDisconnect,
        Command,
        Broadcast,
        Snippet,
        SftpUpload,
        SftpDownload,
        SftpDelete,
        SftpChmod,
        SftpRename,
        SftpMkdir,
        TunnelStart,
        TunnelStop,
        Doctor,
        Undo,
        Vault
    }

    public sealed record AuditEventRecord(
        long Id,
        DateTimeOffset TimestampUtc,
        AuditEventType EventType,
        string ServerKey,
        string ServerName,
        string Environment,
        string RemoteUser,
        string LocalUser,
        string Summary,
        string Payload,
        bool Success,
        long? Bytes = null,
        string? Sha256 = null);

    public sealed class AuditQueryFilter
    {
        public string? SearchText { get; set; }
        public string? ServerKey { get; set; }
        public IReadOnlyCollection<AuditEventType>? EventTypes { get; set; }
        public string? Environment { get; set; }
        public DateTimeOffset? FromUtc { get; set; }
        public DateTimeOffset? ToUtc { get; set; }
        public int Limit { get; set; } = 500;
        public int Offset { get; set; }
    }

    /// <summary>
    /// Searchable, redacted local activity audit store abstraction.
    /// </summary>
    public interface IAuditLogStore : IDisposable
    {
        long Record(AuditEventRecord entry);
        Task<long> RecordAsync(AuditEventRecord entry, CancellationToken cancellationToken = default);
        Task<IReadOnlyList<AuditEventRecord>> QueryAsync(AuditQueryFilter filter, CancellationToken cancellationToken = default);
        Task<IReadOnlyList<string>> GetDistinctServersAsync(CancellationToken cancellationToken = default);
        Task<int> PruneOlderThanAsync(DateTimeOffset cutoffUtc, CancellationToken cancellationToken = default);
        Task ClearAllAsync(CancellationToken cancellationToken = default);
        Task<string> ExportCsvAsync(AuditQueryFilter filter, CancellationToken cancellationToken = default);
        Task<string> ExportJsonAsync(AuditQueryFilter filter, CancellationToken cancellationToken = default);
    }
}
