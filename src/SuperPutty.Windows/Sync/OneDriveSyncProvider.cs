/*
 * Copyright (c) 2009 - 2023 Jim Radford https://www.jimradford.com/
 * Copyright (c) 2026 Bipul Jaishwal (SuperPutty Pro)
 * Licensed under the MIT License (see License.txt).
 */

using System;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using SuperPutty.Core.Sync;

namespace SuperPutty.Windows.Sync
{
    /// <summary>
    /// Microsoft OneDrive AppFolder sync transport using public OAuth 2.0 + PKCE (no client secret).
    /// Scoped strictly to Files.ReadWrite.AppFolder (/Apps/SuperPutty Pro/sync.spbundle.enc).
    /// </summary>
    public sealed class OneDriveSyncProvider : ICloudSyncProvider
    {
        private const string AuthEndpoint = "https://login.microsoftonline.com/common/oauth2/v2.0/authorize";
        private const string TokenEndpoint = "https://login.microsoftonline.com/common/oauth2/v2.0/token";
        private const string Scopes = "Files.ReadWrite.AppFolder offline_access User.Read";
        private const string GraphItemUrl = "https://graph.microsoft.com/v1.0/me/drive/special/approot:/sync.spbundle.enc";
        private const string GraphContentUrl = "https://graph.microsoft.com/v1.0/me/drive/special/approot:/sync.spbundle.enc:/content";

        private static readonly HttpClient SharedHttp = new HttpClient { Timeout = TimeSpan.FromSeconds(45) };

        private readonly OAuthPkceLoopbackClient _oauth;
        private readonly HttpClient _http;

        public OneDriveSyncProvider(string clientId, string? tokenCachePath = null, HttpClient? httpClient = null)
        {
            string cachePath = string.IsNullOrWhiteSpace(tokenCachePath)
                ? Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                    "SuperPuttyPro",
                    "sync",
                    "tokens",
                    "onedrive.dpapi")
                : tokenCachePath;

            _http = httpClient ?? SharedHttp;
            _oauth = new OAuthPkceLoopbackClient(
                new OAuthPkceConfig("OneDrive", clientId ?? string.Empty, AuthEndpoint, TokenEndpoint, Scopes, cachePath),
                _http);
        }

        public string ProviderId => "onedrive";
        public string DisplayName => "Microsoft OneDrive";
        public bool IsSignedIn => _oauth.HasSavedSession;
        public string? AccountLabel => _oauth.AccountLabel;

        public async Task<bool> SignInAsync(CancellationToken cancellationToken = default)
        {
            bool ok = await _oauth.SignInAsync(cancellationToken).ConfigureAwait(false);
            if (!ok) return false;

            try
            {
                string token = await _oauth.GetValidAccessTokenAsync(cancellationToken).ConfigureAwait(false);
                using var req = new HttpRequestMessage(HttpMethod.Get, "https://graph.microsoft.com/v1.0/me?$select=userPrincipalName,displayName");
                req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
                using HttpResponseMessage resp = await _http.SendAsync(req, cancellationToken).ConfigureAwait(false);
                if (resp.IsSuccessStatusCode)
                {
                    using var doc = JsonDocument.Parse(await resp.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false));
                    string? upn = doc.RootElement.TryGetProperty("userPrincipalName", out var u) ? u.GetString() : null;
                    string? name = doc.RootElement.TryGetProperty("displayName", out var n) ? n.GetString() : null;
                    if (!string.IsNullOrWhiteSpace(upn ?? name))
                    {
                        _oauth.SetAccountLabel(upn ?? name!);
                    }
                }
            }
            catch
            {
                // Non-fatal; sync still succeeds without profile label.
            }

            return true;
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
            using var req = new HttpRequestMessage(HttpMethod.Put, GraphContentUrl)
            {
                Content = new ByteArrayContent(encryptedBundle)
            };
            req.Content.Headers.ContentType = new MediaTypeHeaderValue("application/octet-stream");
            req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);

            using HttpResponseMessage resp = await _http.SendAsync(req, cancellationToken).ConfigureAwait(false);
            if (!resp.IsSuccessStatusCode)
            {
                throw new InvalidOperationException($"OneDrive upload failed ({(int)resp.StatusCode} {resp.ReasonPhrase}).");
            }
        }

        public async Task<byte[]?> DownloadLatestAsync(CancellationToken cancellationToken = default)
        {
            string token = await _oauth.GetValidAccessTokenAsync(cancellationToken).ConfigureAwait(false);
            using var req = new HttpRequestMessage(HttpMethod.Get, GraphContentUrl);
            req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);

            using HttpResponseMessage resp = await _http.SendAsync(req, cancellationToken).ConfigureAwait(false);
            if (resp.StatusCode == HttpStatusCode.NotFound) return null;
            if (!resp.IsSuccessStatusCode)
            {
                throw new InvalidOperationException($"OneDrive download failed ({(int)resp.StatusCode} {resp.ReasonPhrase}).");
            }

            return await resp.Content.ReadAsByteArrayAsync(cancellationToken).ConfigureAwait(false);
        }

        public async Task<CloudSyncRemoteMetadata> GetRemoteMetadataAsync(CancellationToken cancellationToken = default)
        {
            string token = await _oauth.GetValidAccessTokenAsync(cancellationToken).ConfigureAwait(false);
            using var req = new HttpRequestMessage(HttpMethod.Get, GraphItemUrl);
            req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);

            using HttpResponseMessage resp = await _http.SendAsync(req, cancellationToken).ConfigureAwait(false);
            if (resp.StatusCode == HttpStatusCode.NotFound)
            {
                return new CloudSyncRemoteMetadata(false, null, 0, null, DisplayName, "AppFolder/sync.spbundle.enc");
            }
            if (!resp.IsSuccessStatusCode)
            {
                throw new InvalidOperationException($"OneDrive metadata check failed ({(int)resp.StatusCode} {resp.ReasonPhrase}).");
            }

            using var doc = JsonDocument.Parse(await resp.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false));
            JsonElement root = doc.RootElement;
            string? etag = root.TryGetProperty("eTag", out var et) ? et.GetString() : null;
            long size = root.TryGetProperty("size", out var sz) ? sz.GetInt64() : 0;
            DateTimeOffset? mod = root.TryGetProperty("lastModifiedDateTime", out var lm) &&
                                  DateTimeOffset.TryParse(lm.GetString(), out DateTimeOffset parsed)
                ? parsed
                : null;

            return new CloudSyncRemoteMetadata(true, etag, size, mod, DisplayName, "AppFolder/sync.spbundle.enc");
        }
    }
}
