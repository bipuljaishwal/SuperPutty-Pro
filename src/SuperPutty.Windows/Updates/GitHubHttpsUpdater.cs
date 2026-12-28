/*
 * Copyright (c) 2009 - 2023 Jim Radford https://www.jimradford.com/
 * Copyright (c) 2026 Bipul Jaishwal (SuperPutty Pro)
 * Licensed under the MIT License (see License.txt).
 */

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using SuperPutty.Core.Security;
using SuperPutty.Core.Updates;

namespace SuperPutty.Windows.Updates
{
    /// <summary>
    /// HTTPS-only GitHub Releases auto-updater that verifies every downloaded asset
    /// against SHA256SUMS.txt using constant-time comparison and deletes unverified files immediately.
    /// </summary>
    public sealed class GitHubHttpsUpdater : IDisposable
    {
        public const string DefaultLatestReleaseApiUrl =
            "https://api.github.com/repos/bipuljaishwal/SuperPutty-Pro/releases/latest";

        private readonly HttpClient _httpClient;
        private readonly string _latestReleaseApiUrl;

        public GitHubHttpsUpdater(
            string latestReleaseApiUrl = DefaultLatestReleaseApiUrl,
            HttpMessageHandler? messageHandler = null)
        {
            if (!ReleaseUpdateVerifier.IsHttpsUrl(latestReleaseApiUrl, out _))
            {
                throw new ArgumentException("Updater API URL must use HTTPS.", nameof(latestReleaseApiUrl));
            }

            _latestReleaseApiUrl = latestReleaseApiUrl;
            _httpClient = messageHandler != null ? new HttpClient(messageHandler) : new HttpClient();
            _httpClient.Timeout = TimeSpan.FromSeconds(60);
            _httpClient.DefaultRequestHeaders.UserAgent.ParseAdd("SuperPuttyPro-Updater/1.0");
            _httpClient.DefaultRequestHeaders.Accept.ParseAdd("application/vnd.github+json");
        }

        public async Task<ReleaseMetadata?> FetchLatestReleaseAsync(CancellationToken cancellationToken = default)
        {
            using HttpResponseMessage response = await _httpClient.GetAsync(_latestReleaseApiUrl, cancellationToken).ConfigureAwait(false);
            response.EnsureSuccessStatusCode();

            string json = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
            using var doc = JsonDocument.Parse(json);
            JsonElement root = doc.RootElement;

            string tagName = root.TryGetProperty("tag_name", out var t) ? t.GetString() ?? "" : "";
            string htmlUrl = root.TryGetProperty("html_url", out var h) ? h.GetString() ?? "" : "";
            bool prerelease = root.TryGetProperty("prerelease", out var p) && p.ValueKind == JsonValueKind.True;

            var assets = new List<ReleaseAssetInfo>();
            if (root.TryGetProperty("assets", out var assetsEl) && assetsEl.ValueKind == JsonValueKind.Array)
            {
                foreach (JsonElement a in assetsEl.EnumerateArray())
                {
                    string name = a.TryGetProperty("name", out var nEl) ? nEl.GetString() ?? "" : "";
                    string url = a.TryGetProperty("browser_download_url", out var uEl) ? uEl.GetString() ?? "" : "";
                    long size = a.TryGetProperty("size", out var sEl) ? sEl.GetInt64() : 0;

                    if (!string.IsNullOrWhiteSpace(name) && ReleaseUpdateVerifier.IsHttpsUrl(url, out _))
                    {
                        assets.Add(new ReleaseAssetInfo(name, url, size));
                    }
                }
            }

            return new ReleaseMetadata(tagName, htmlUrl, prerelease, assets);
        }

        public async Task<UpdateVerificationResult> DownloadAndVerifyAssetAsync(
            ReleaseMetadata release,
            string targetAssetName,
            string destinationDirectory,
            CancellationToken cancellationToken = default,
            IProgress<(long BytesRead, long? TotalBytes)>? progress = null,
            Action? onVerifying = null)
        {
            if (release == null) throw new ArgumentNullException(nameof(release));

            ReleaseAssetInfo? checksumAsset = release.Assets.FirstOrDefault(
                a => string.Equals(a.Name, ReleaseUpdateVerifier.ChecksumsFileName, StringComparison.OrdinalIgnoreCase));
            if (checksumAsset == null)
            {
                return new UpdateVerificationResult(false, null, null, null, $"Release {release.TagName} does not include {ReleaseUpdateVerifier.ChecksumsFileName}.");
            }

            ReleaseAssetInfo? targetAsset = release.Assets.FirstOrDefault(
                a => string.Equals(a.Name, targetAssetName, StringComparison.OrdinalIgnoreCase));
            if (targetAsset == null)
            {
                return new UpdateVerificationResult(false, null, null, null, $"Asset '{targetAssetName}' was not found in release {release.TagName}.");
            }

            if (!ReleaseUpdateVerifier.IsHttpsUrl(checksumAsset.DownloadUrl, out Uri? checksumUri) ||
                !ReleaseUpdateVerifier.IsHttpsUrl(targetAsset.DownloadUrl, out Uri? targetUri))
            {
                return new UpdateVerificationResult(false, null, null, null, "Refusing non-HTTPS update download URL.");
            }

            if (!Directory.Exists(destinationDirectory))
            {
                Directory.CreateDirectory(destinationDirectory);
            }

            string tempPath = Path.Combine(destinationDirectory, targetAsset.Name + "." + Guid.NewGuid().ToString("N") + ".download");
            string finalPath = Path.Combine(destinationDirectory, targetAsset.Name);

            try
            {
                string checksumsContent = await _httpClient.GetStringAsync(checksumUri, cancellationToken).ConfigureAwait(false);

                using (HttpResponseMessage resp = await _httpClient.GetAsync(targetUri, HttpCompletionOption.ResponseHeadersRead, cancellationToken).ConfigureAwait(false))
                {
                    resp.EnsureSuccessStatusCode();
                    long? totalBytes = resp.Content.Headers.ContentLength ?? (targetAsset.SizeBytes > 0 ? targetAsset.SizeBytes : null);

                    await using var remoteStream = await resp.Content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false);
                    await using var localStream = new FileStream(tempPath, FileMode.Create, FileAccess.Write, FileShare.None, 81920, useAsync: true);

                    byte[] buffer = new byte[65536];
                    long bytesReadTotal = 0;
                    int lastReportedPct = -1;
                    long lastReportedTick = 0;
                    int read;
                    while ((read = await remoteStream.ReadAsync(buffer.AsMemory(0, buffer.Length), cancellationToken).ConfigureAwait(false)) > 0)
                    {
                        await localStream.WriteAsync(buffer.AsMemory(0, read), cancellationToken).ConfigureAwait(false);
                        bytesReadTotal += read;

                        if (progress != null)
                        {
                            long now = Environment.TickCount64;
                            int pct = totalBytes.HasValue && totalBytes.Value > 0
                                ? (int)Math.Clamp(bytesReadTotal * 100 / totalBytes.Value, 0, 100)
                                : -1;
                            if (pct != lastReportedPct || (now - lastReportedTick) >= 120)
                            {
                                lastReportedPct = pct;
                                lastReportedTick = now;
                                progress.Report((bytesReadTotal, totalBytes));
                            }
                        }
                    }

                    progress?.Report((bytesReadTotal, totalBytes ?? bytesReadTotal));
                }

                onVerifying?.Invoke();
                UpdateVerificationResult verification = await ReleaseUpdateVerifier.VerifyFileAsync(
                    tempPath, targetAsset.Name, checksumsContent, cancellationToken).ConfigureAwait(false);

                if (!verification.Succeeded)
                {
                    TryDelete(tempPath);
                    return verification;
                }

                File.Move(tempPath, finalPath, overwrite: true);
                return new UpdateVerificationResult(true, finalPath, verification.ExpectedSha256, verification.ActualSha256, null);
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                TryDelete(tempPath);
                throw;
            }
            catch (Exception ex)
            {
                TryDelete(tempPath);
                return new UpdateVerificationResult(false, null, null, null, CoreSecretRedactor.Redact(ex.Message));
            }
        }

        private static void TryDelete(string path)
        {
            try
            {
                if (File.Exists(path))
                {
                    File.Delete(path);
                }
            }
            catch
            {
            }
        }

        public void Dispose()
        {
            _httpClient.Dispose();
        }
    }
}
