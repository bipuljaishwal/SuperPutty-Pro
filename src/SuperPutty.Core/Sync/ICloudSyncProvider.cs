/*
 * Copyright (c) 2009 - 2023 Jim Radford https://www.jimradford.com/
 * Copyright (c) 2026 Bipul Jaishwal (SuperPutty Pro)
 * Licensed under the MIT License (see License.txt).
 */

using System;
using System.Threading;
using System.Threading.Tasks;

namespace SuperPutty.Core.Sync
{
    public sealed record CloudSyncRemoteMetadata(
        bool Exists,
        string? ETag,
        long SizeBytes,
        DateTimeOffset? LastModifiedUtc,
        string ProviderName,
        string LocationDisplay);

    /// <summary>
    /// Abstraction for zero-knowledge encrypted sync transports (Local Synced Folder,
    /// Microsoft OneDrive AppFolder, Google Drive drive.appdata).
    /// Implementations only ever handle opaque .spbundle.enc ciphertext bytes.
    /// </summary>
    public interface ICloudSyncProvider
    {
        string ProviderId { get; }
        string DisplayName { get; }
        bool IsSignedIn { get; }
        string? AccountLabel { get; }

        Task<bool> SignInAsync(CancellationToken cancellationToken = default);
        Task SignOutAsync(CancellationToken cancellationToken = default);
        Task UploadBundleAsync(byte[] encryptedBundle, CancellationToken cancellationToken = default);
        Task<byte[]?> DownloadLatestAsync(CancellationToken cancellationToken = default);
        Task<CloudSyncRemoteMetadata> GetRemoteMetadataAsync(CancellationToken cancellationToken = default);
    }
}
