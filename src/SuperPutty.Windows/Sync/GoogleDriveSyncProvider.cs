/*
 * Copyright (c) 2009 - 2023 Jim Radford https://www.jimradford.com/
 * Copyright (c) 2026 Bipul Jaishwal (SuperPutty Pro)
 * Licensed under the MIT License (see License.txt).
 */

using System;
using System.IO;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using SuperPutty.Core.Sync;

namespace SuperPutty.Windows.Sync
{
    /// <summary>
    /// Google Drive v3 sync transport using public OAuth 2.0 + PKCE (no client secret).
    /// Scoped strictly to drive.appdata hidden application folder (cannot read other Drive files).
    /// </summary>
    public sealed class GoogleDriveSyncProvider : ICloudSyncProvider
    {
        private const string AuthEndpoint = "https://accounts.google.com/o/oauth2/v2/auth";
        private const string TokenEndpoint = "https://oauth2.googleapis.com/token";
        private const string Scopes = "https://www.googleapis.com/auth/drive.appdata";
        private const string BundleFileName = "sync.spbundle.enc";

        private static readonly HttpClient SharedHttp = new HttpClient { Timeout = TimeSpan.FromSeconds(45) };

        private readonly OAuthPkceLoopbackClient _oauth;
        private readonly HttpClient _http;

        public GoogleDriveSyncProvider(string clientId, string? tokenCachePath = null, HttpClient? httpClient = null)
        {
            string cachePath = string.IsNullOrWhiteSpace(tokenCachePath)
                ? Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                    "SuperPuttyPro",
                    "sync",
                    "tokens",
                    "gdrive.dpapi")
                : tokenCachePath;

            _http = httpClient ?? SharedHttp;
            _oauth = new OAuthPkceLoopbackClient(
                new OAuthPkceConfig("Google Drive", clientId ?? string.Empty, AuthEndpoint, TokenEndpoint, Scopes, cachePath),
                _http);
        }

        public string ProviderId => "google-drive";
        public string DisplayName => "Google Drive";
        public bool IsSignedIn => _oauth.HasSavedSession;
        public string? AccountLabel => _oauth.AccountLabel ?? (IsSignedIn ? "Connected (appDataFolder)" : null);

        public async Task<bool> SignInAsync(CancellationToken cancellationToken = default)
        {
            bool ok = await _oauth.SignInAsync(cancellationToken).ConfigureAwait(false);
            if (ok) _oauth.SetAccountLabel("Google Drive (appDataFolder)");
            return ok;
        }

        public Task SignOutAsync(CancellationToken cancellationToken = default)
        {
            _oauth.SignOut();
            return Task.CompletedTask;
        }

        public async Task UploadBundleAsync(byte[] encryptedBundle, CancellationToken cancellationToken = default)
        {
            if (encryptedBundle == null || encryptedBundle.Length == 0)
                throw new ArgumentException("Encrypted bundle must not be empty.", nameof(encryptedBundle));

            string token = await _oauth.GetValidAccessTokenAsync(cancellationToken).ConfigureAwait(false);
            (string? fileId, _, _) = await FindBundleFileAsync(token, cancellationToken).ConfigureAwait(false);

            if (string.IsNullOrEmpty(fileId))
            {
                string boundary = "sp_sync_" + Guid.NewGuid().ToString("N");
                string metaJson = JsonSerializer.Serialize(new { name = BundleFileName, parents = new[] { "appDataFolder" } });
                using var mp = new MultipartContent("related", boundary);
                var metaPart = new StringContent(metaJson, Encoding.UTF8, "application/json");
                mp.Add(metaPart);
                var dataPart = new ByteArrayContent(encryptedBundle);
                dataPart.Headers.ContentType = new MediaTypeHeaderValue("application/octet-stream");
                mp.Add(dataPart);

                using var req = new HttpRequestMessage(HttpMethod.Post, "https://www.googleapis.com/upload/drive/v3/files?uploadType=multipart")
                {
                    Content = mp
                };
                req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
                using HttpResponseMessage resp = await _http.SendAsync(req, cancellationToken).ConfigureAwait(false);
                if (!resp.IsSuccessStatusCode)
                    throw new InvalidOperationException($"Google Drive create failed ({(int)resp.StatusCode} {resp.ReasonPhrase}).");
            }
            else
            {
                using var req = new HttpRequestMessage(new HttpMethod("PATCH"),
                    $"https://www.googleapis.com/upload/drive/v3/files/{Uri.EscapeDataString(fileId)}?uploadType=media")
                {
                    Content = new ByteArrayContent(encryptedBundle)
                };
                req.Content.Headers.ContentType = new MediaTypeHeaderValue("application/octet-stream");
                req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
                using HttpResponseMessage resp = await _http.SendAsync(req, cancellationToken).ConfigureAwait(false);
                if (!resp.IsSuccessStatusCode)
                    throw new InvalidOperationException($"Google Drive update failed ({(int)resp.StatusCode} {resp.ReasonPhrase}).");
            }
        }

        public async Task<byte[]?> DownloadLatestAsync(CancellationToken cancellationToken = default)
        {
            string token = await _oauth.GetValidAccessTokenAsync(cancellationToken).ConfigureAwait(false);
            (string? fileId, _, _) = await FindBundleFileAsync(token, cancellationToken).ConfigureAwait(false);
            if (string.IsNullOrEmpty(fileId)) return null;

            using var req = new HttpRequestMessage(HttpMethod.Get,
                $"https://www.googleapis.com/drive/v3/files/{Uri.EscapeDataString(fileId)}?alt=media");
            req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
            using HttpResponseMessage resp = await _http.SendAsync(req, cancellationToken).ConfigureAwait(false);
            if (!resp.IsSuccessStatusCode)
                throw new InvalidOperationException($"Google Drive download failed ({(int)resp.StatusCode} {resp.ReasonPhrase}).");

            return await resp.Content.ReadAsByteArrayAsync(cancellationToken).ConfigureAwait(false);
        }

        public async Task<CloudSyncRemoteMetadata> GetRemoteMetadataAsync(CancellationToken cancellationToken = default)
        {
            string token = await _oauth.GetValidAccessTokenAsync(cancellationToken).ConfigureAwait(false);
            (string? fileId, long size, DateTimeOffset? mod) = await FindBundleFileAsync(token, cancellationToken).ConfigureAwait(false);
            return new CloudSyncRemoteMetadata(
                Exists: !string.IsNullOrEmpty(fileId),
                ETag: fileId,
                SizeBytes: size,
                LastModifiedUtc: mod,
                ProviderName: DisplayName,
                LocationDisplay: "appDataFolder/sync.spbundle.enc");
        }

        private async Task<(string? FileId, long SizeBytes, DateTimeOffset? ModifiedUtc)> FindBundleFileAsync(string token, CancellationToken ct)
        {
            string q = Uri.EscapeDataString($"name='{BundleFileName}' and trashed=false");
            string url = $"https://www.googleapis.com/drive/v3/files?spaces=appDataFolder&q={q}&fields=files(id,size,modifiedTime)&pageSize=1";
            using var req = new HttpRequestMessage(HttpMethod.Get, url);
            req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);

            using HttpResponseMessage resp = await _http.SendAsync(req, ct).ConfigureAwait(false);
            if (!resp.IsSuccessStatusCode)
                throw new InvalidOperationException($"Google Drive list failed ({(int)resp.StatusCode} {resp.ReasonPhrase}).");

            using var doc = JsonDocument.Parse(await resp.Content.ReadAsStringAsync(ct).ConfigureAwait(false));
            if (!doc.RootElement.TryGetProperty("files", out var files) || files.GetArrayLength() == 0)
            {
                return (null, 0, null);
            }

            JsonElement first = files[0];
            string? id = first.TryGetProperty("id", out var idEl) ? idEl.GetString() : null;
            long size = 0;
            if (first.TryGetProperty("size", out var szEl))
            {
                if (szEl.ValueKind == JsonValueKind.Number) size = szEl.GetInt64();
                else if (szEl.ValueKind == JsonValueKind.String) long.TryParse(szEl.GetString(), out size);
            }
            DateTimeOffset? mod = first.TryGetProperty("modifiedTime", out var mEl) &&
                                  DateTimeOffset.TryParse(mEl.GetString(), out DateTimeOffset parsed)
                ? parsed
                : null;
            return (id, size, mod);
        }
    }
}
