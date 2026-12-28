/*
 * Copyright (c) 2009 - 2023 Jim Radford https://www.jimradford.com/
 * Copyright (c) 2026 Bipul Jaishwal (SuperPutty Pro)
 * Licensed under the MIT License (see License.txt).
 */

using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using SuperPutty.Core.Sync;

namespace SuperPutty.Windows.Sync
{
    /// <summary>
    /// Zero-OAuth encrypted sync transport backed by a local Microsoft OneDrive or Google Drive Desktop synced folder.
    /// Writes sync.spbundle.enc atomically with temp-file + Flush(true) + File.Replace.
    /// </summary>
    public sealed class LocalFolderSyncProvider : ICloudSyncProvider
    {
        public const string DefaultBundleFileName = "sync.spbundle.enc";

        private string _folderPath;
        private readonly string _bundleFileName;

        public LocalFolderSyncProvider(string folderPath, string bundleFileName = DefaultBundleFileName)
        {
            _folderPath = folderPath ?? string.Empty;
            _bundleFileName = string.IsNullOrWhiteSpace(bundleFileName) ? DefaultBundleFileName : bundleFileName;
        }

        public string ProviderId => "local-folder";
        public string DisplayName => "Local Synced Folder";
        public string FolderPath => _folderPath;
        public string BundleFilePath => string.IsNullOrWhiteSpace(_folderPath) ? string.Empty : Path.Combine(_folderPath, _bundleFileName);
        public bool IsSignedIn => !string.IsNullOrWhiteSpace(_folderPath) && Directory.Exists(_folderPath);
        public string? AccountLabel => IsSignedIn ? _folderPath : null;

        public void SetFolderPath(string folderPath)
        {
            _folderPath = folderPath ?? string.Empty;
        }

        public Task<bool> SignInAsync(CancellationToken cancellationToken = default)
        {
            if (string.IsNullOrWhiteSpace(_folderPath))
                throw new InvalidOperationException("Select a local synced folder path first.");
            Directory.CreateDirectory(_folderPath);
            return Task.FromResult(Directory.Exists(_folderPath));
        }

        public Task SignOutAsync(CancellationToken cancellationToken = default)
        {
            // Local folder provider has no remote session token to clear.
            return Task.CompletedTask;
        }

        public Task UploadBundleAsync(byte[] encryptedBundle, CancellationToken cancellationToken = default)
        {
            if (encryptedBundle == null || encryptedBundle.Length == 0)
                throw new ArgumentException("Encrypted bundle must not be empty.", nameof(encryptedBundle));
            if (string.IsNullOrWhiteSpace(_folderPath))
                throw new InvalidOperationException("Local synced folder path is not configured.");

            return Task.Run(() =>
            {
                Directory.CreateDirectory(_folderPath);
                string target = BundleFilePath;
                string temp = target + "." + Guid.NewGuid().ToString("N") + ".tmp";

                using (var fs = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                {
                    fs.Write(encryptedBundle, 0, encryptedBundle.Length);
                    fs.Flush(flushToDisk: true);
                }

                if (File.Exists(target))
                {
                    File.Replace(temp, target, destinationBackupFileName: target + ".bak", ignoreMetadataErrors: true);
                }
                else
                {
                    File.Move(temp, target);
                }
            }, cancellationToken);
        }

        public Task<byte[]?> DownloadLatestAsync(CancellationToken cancellationToken = default)
        {
            if (string.IsNullOrWhiteSpace(_folderPath))
                return Task.FromResult<byte[]?>(null);

            string target = BundleFilePath;
            if (!File.Exists(target))
                return Task.FromResult<byte[]?>(null);

            return File.ReadAllBytesAsync(target, cancellationToken)!;
        }

        public Task<CloudSyncRemoteMetadata> GetRemoteMetadataAsync(CancellationToken cancellationToken = default)
        {
            string target = BundleFilePath;
            if (string.IsNullOrWhiteSpace(target) || !File.Exists(target))
            {
                return Task.FromResult(new CloudSyncRemoteMetadata(
                    Exists: false,
                    ETag: null,
                    SizeBytes: 0,
                    LastModifiedUtc: null,
                    ProviderName: DisplayName,
                    LocationDisplay: target));
            }

            var info = new FileInfo(target);
            string etag = $"{info.Length}:{info.LastWriteTimeUtc.Ticks}";
            return Task.FromResult(new CloudSyncRemoteMetadata(
                Exists: true,
                ETag: etag,
                SizeBytes: info.Length,
                LastModifiedUtc: info.LastWriteTimeUtc,
                ProviderName: DisplayName,
                LocationDisplay: target));
        }

        public static IReadOnlyList<(string Label, string Path)> DetectDefaultSyncedFolders()
        {
            var found = new List<(string, string)>();
            string userProfile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);

            void TryAdd(string label, string? basePath)
            {
                if (string.IsNullOrWhiteSpace(basePath) || !Directory.Exists(basePath)) return;
                found.Add((label, System.IO.Path.Combine(basePath, "SuperPuttyProSync")));
            }

            TryAdd("OneDrive", Environment.GetEnvironmentVariable("OneDrive"));
            TryAdd("OneDrive (Personal)", Environment.GetEnvironmentVariable("OneDriveConsumer"));
            TryAdd("OneDrive (Work)", Environment.GetEnvironmentVariable("OneDriveCommercial"));
            TryAdd("Google Drive", System.IO.Path.Combine(userProfile, "Google Drive"));
            return found;
        }
    }
}
