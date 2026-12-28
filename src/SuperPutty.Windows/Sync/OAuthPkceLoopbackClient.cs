/*
 * Copyright (c) 2009 - 2023 Jim Radford https://www.jimradford.com/
 * Copyright (c) 2026 Bipul Jaishwal (SuperPutty Pro)
 * Licensed under the MIT License (see License.txt).
 */

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace SuperPutty.Windows.Sync
{
    public sealed class OAuthTokenCache
    {
        public string AccessToken { get; set; } = string.Empty;
        public string RefreshToken { get; set; } = string.Empty;
        public DateTimeOffset ExpiresUtc { get; set; }
        public string AccountLabel { get; set; } = string.Empty;
    }

    public sealed record OAuthPkceConfig(
        string ProviderId,
        string ClientId,
        string AuthorizationEndpoint,
        string TokenEndpoint,
        string Scope,
        string TokenCachePath);

    /// <summary>
    /// Reusable RFC 8252 loopback OAuth 2.0 Authorization Code + RFC 7636 PKCE (S256) client
    /// for public desktop applications. Zero embedded client secrets; refresh tokens are
    /// protected on disk with Windows DPAPI (CurrentUser scope).
    /// </summary>
    public sealed class OAuthPkceLoopbackClient
    {
        private static readonly byte[] DpapiEntropy = Encoding.UTF8.GetBytes("SuperPuttyPro.OAuthToken.v1");
        private static readonly HttpClient SharedHttp = new HttpClient { Timeout = TimeSpan.FromSeconds(30) };

        private readonly OAuthPkceConfig _config;
        private readonly HttpClient _http;
        private OAuthTokenCache? _cached;

        public OAuthPkceLoopbackClient(OAuthPkceConfig config, HttpClient? httpClient = null)
        {
            _config = config ?? throw new ArgumentNullException(nameof(config));
            _http = httpClient ?? SharedHttp;
            _cached = LoadTokenCache();
        }

        public bool HasSavedSession => _cached != null && (!string.IsNullOrEmpty(_cached.RefreshToken) || !string.IsNullOrEmpty(_cached.AccessToken));
        public string? AccountLabel => string.IsNullOrWhiteSpace(_cached?.AccountLabel) ? null : _cached!.AccountLabel;

        /// <summary>RFC 7636 high-entropy base64url code_verifier (43 chars from 32 random bytes).</summary>
        public static string GenerateCodeVerifier(int byteLength = 32)
        {
            if (byteLength < 32 || byteLength > 96)
                throw new ArgumentOutOfRangeException(nameof(byteLength), "RFC 7636 requires 32..96 random bytes.");
            return Base64UrlEncode(RandomNumberGenerator.GetBytes(byteLength));
        }

        /// <summary>RFC 7636 S256 code_challenge = BASE64URL-ENCODE(SHA256(ASCII(code_verifier))).</summary>
        public static string ComputeCodeChallengeS256(string codeVerifier)
        {
            if (string.IsNullOrWhiteSpace(codeVerifier))
                throw new ArgumentException("Code verifier is required.", nameof(codeVerifier));
            byte[] ascii = Encoding.ASCII.GetBytes(codeVerifier);
            byte[] hash = SHA256.HashData(ascii);
            return Base64UrlEncode(hash);
        }

        public static string Base64UrlEncode(byte[] bytes)
        {
            return Convert.ToBase64String(bytes)
                .TrimEnd('=')
                .Replace('+', '-')
                .Replace('/', '_');
        }

        public async Task<bool> SignInAsync(CancellationToken cancellationToken = default)
        {
            if (string.IsNullOrWhiteSpace(_config.ClientId))
                throw new InvalidOperationException($"Configure the {_config.ProviderId} OAuth Client ID first.");

            int port = GetFreeLoopbackPort();
            string redirectUri = $"http://127.0.0.1:{port}/callback/";
            string verifier = GenerateCodeVerifier();
            string challenge = ComputeCodeChallengeS256(verifier);
            string state = Base64UrlEncode(RandomNumberGenerator.GetBytes(16));

            string authUrl = _config.AuthorizationEndpoint +
                $"?client_id={Uri.EscapeDataString(_config.ClientId.Trim())}" +
                $"&response_type=code" +
                $"&redirect_uri={Uri.EscapeDataString(redirectUri)}" +
                $"&response_mode=query" +
                $"&scope={Uri.EscapeDataString(_config.Scope)}" +
                $"&state={Uri.EscapeDataString(state)}" +
                $"&code_challenge={Uri.EscapeDataString(challenge)}" +
                $"&code_challenge_method=S256";

            using var listener = new HttpListener();
            listener.Prefixes.Add(redirectUri);
            listener.Start();

            try
            {
                Process.Start(new ProcessStartInfo(authUrl) { UseShellExecute = true });

                using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
                timeoutCts.CancelAfter(TimeSpan.FromMinutes(3));

                HttpListenerContext context = await listener.GetContextAsync().WaitAsync(timeoutCts.Token).ConfigureAwait(false);
                var query = ParseQueryString(context.Request.Url?.Query);
                query.TryGetValue("code", out string? code);
                query.TryGetValue("state", out string? returnedState);
                query.TryGetValue("error", out string? error);

                bool valid = string.IsNullOrEmpty(error) &&
                             !string.IsNullOrWhiteSpace(code) &&
                             string.Equals(state, returnedState, StringComparison.Ordinal);

                string html = valid
                    ? "<html><body style='font-family:Segoe UI,sans-serif;text-align:center;padding:60px;background:#0f172a;color:#f1f5f9'><h2>Sign-in complete</h2><p>You can close this browser tab and return to SuperPutty Pro.</p></body></html>"
                    : $"<html><body style='font-family:Segoe UI,sans-serif;text-align:center;padding:60px;background:#0f172a;color:#f87171'><h2>Sign-in failed</h2><p>{WebUtility.HtmlEncode(error ?? "Invalid OAuth state or missing code.")}</p></body></html>";
                byte[] htmlBytes = Encoding.UTF8.GetBytes(html);
                context.Response.ContentType = "text/html; charset=utf-8";
                context.Response.ContentLength64 = htmlBytes.Length;
                await context.Response.OutputStream.WriteAsync(htmlBytes, 0, htmlBytes.Length, cancellationToken).ConfigureAwait(false);
                context.Response.OutputStream.Close();

                if (!valid)
                {
                    return false;
                }

                OAuthTokenCache token = await ExchangeCodeAsync(code!, redirectUri, verifier, cancellationToken).ConfigureAwait(false);
                _cached = token;
                SaveTokenCache(token);
                return true;
            }
            finally
            {
                try { listener.Stop(); } catch { }
            }
        }

        public async Task<string> GetValidAccessTokenAsync(CancellationToken cancellationToken = default)
        {
            _cached ??= LoadTokenCache();
            if (_cached == null)
                throw new InvalidOperationException($"Not signed in to {_config.ProviderId}. Click Sign In first.");

            if (!string.IsNullOrWhiteSpace(_cached.AccessToken) && _cached.ExpiresUtc > DateTimeOffset.UtcNow.AddMinutes(2))
            {
                return _cached.AccessToken;
            }

            if (string.IsNullOrWhiteSpace(_cached.RefreshToken))
                throw new InvalidOperationException($"Session expired for {_config.ProviderId}. Click Sign In again.");

            OAuthTokenCache refreshed = await RefreshTokenAsync(_cached.RefreshToken, _cached.AccountLabel, cancellationToken).ConfigureAwait(false);
            _cached = refreshed;
            SaveTokenCache(refreshed);
            return refreshed.AccessToken;
        }

        public void SetAccountLabel(string accountLabel)
        {
            if (_cached == null || string.IsNullOrWhiteSpace(accountLabel)) return;
            _cached.AccountLabel = accountLabel.Trim();
            SaveTokenCache(_cached);
        }

        public void SignOut()
        {
            _cached = null;
            try
            {
                if (File.Exists(_config.TokenCachePath))
                {
                    byte[] zeros = new byte[Math.Min(4096, (int)new FileInfo(_config.TokenCachePath).Length)];
                    if (zeros.Length > 0) File.WriteAllBytes(_config.TokenCachePath, zeros);
                    File.Delete(_config.TokenCachePath);
                }
            }
            catch
            {
            }
        }

        private async Task<OAuthTokenCache> ExchangeCodeAsync(string code, string redirectUri, string verifier, CancellationToken ct)
        {
            var form = new Dictionary<string, string>
            {
                ["grant_type"] = "authorization_code",
                ["client_id"] = _config.ClientId.Trim(),
                ["code"] = code,
                ["redirect_uri"] = redirectUri,
                ["code_verifier"] = verifier
            };
            return await RequestTokenAsync(form, existingRefresh: string.Empty, existingAccount: string.Empty, ct).ConfigureAwait(false);
        }

        private async Task<OAuthTokenCache> RefreshTokenAsync(string refreshToken, string existingAccount, CancellationToken ct)
        {
            var form = new Dictionary<string, string>
            {
                ["grant_type"] = "refresh_token",
                ["client_id"] = _config.ClientId.Trim(),
                ["refresh_token"] = refreshToken
            };
            return await RequestTokenAsync(form, existingRefresh: refreshToken, existingAccount: existingAccount, ct).ConfigureAwait(false);
        }

        private async Task<OAuthTokenCache> RequestTokenAsync(
            Dictionary<string, string> form,
            string existingRefresh,
            string existingAccount,
            CancellationToken ct)
        {
            using var content = new FormUrlEncodedContent(form);
            using HttpResponseMessage resp = await _http.PostAsync(_config.TokenEndpoint, content, ct).ConfigureAwait(false);
            string body = await resp.Content.ReadAsStringAsync(ct).ConfigureAwait(false);
            if (!resp.IsSuccessStatusCode)
            {
                throw new InvalidOperationException($"OAuth token exchange failed ({(int)resp.StatusCode}). Verify Client ID and redirect URI configuration.");
            }

            using var doc = JsonDocument.Parse(body);
            JsonElement root = doc.RootElement;
            string access = root.TryGetProperty("access_token", out var at) ? at.GetString() ?? string.Empty : string.Empty;
            string refresh = root.TryGetProperty("refresh_token", out var rt) ? rt.GetString() ?? existingRefresh : existingRefresh;
            int expiresIn = root.TryGetProperty("expires_in", out var ex) ? ex.GetInt32() : 3600;

            return new OAuthTokenCache
            {
                AccessToken = access,
                RefreshToken = refresh,
                ExpiresUtc = DateTimeOffset.UtcNow.AddSeconds(Math.Max(60, expiresIn)),
                AccountLabel = existingAccount
            };
        }

        private OAuthTokenCache? LoadTokenCache()
        {
            try
            {
                if (!File.Exists(_config.TokenCachePath)) return null;
                byte[] protectedBytes = File.ReadAllBytes(_config.TokenCachePath);
                byte[] raw = ProtectedData.Unprotect(protectedBytes, DpapiEntropy, DataProtectionScope.CurrentUser);
                try
                {
                    return JsonSerializer.Deserialize<OAuthTokenCache>(raw);
                }
                finally
                {
                    CryptographicOperations.ZeroMemory(raw);
                }
            }
            catch
            {
                return null;
            }
        }

        private void SaveTokenCache(OAuthTokenCache cache)
        {
            string? dir = Path.GetDirectoryName(_config.TokenCachePath);
            if (!string.IsNullOrWhiteSpace(dir)) Directory.CreateDirectory(dir);
            byte[] raw = JsonSerializer.SerializeToUtf8Bytes(cache);
            try
            {
                byte[] protectedBytes = ProtectedData.Protect(raw, DpapiEntropy, DataProtectionScope.CurrentUser);
                File.WriteAllBytes(_config.TokenCachePath, protectedBytes);
            }
            finally
            {
                CryptographicOperations.ZeroMemory(raw);
            }
        }

        private static int GetFreeLoopbackPort()
        {
            using var socket = new TcpListener(IPAddress.Loopback, 0);
            socket.Start();
            int port = ((IPEndPoint)socket.LocalEndpoint).Port;
            socket.Stop();
            return port;
        }

        private static Dictionary<string, string> ParseQueryString(string? query)
        {
            var dict = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            if (string.IsNullOrWhiteSpace(query)) return dict;
            string q = query.TrimStart('?');
            foreach (string pair in q.Split('&', StringSplitOptions.RemoveEmptyEntries))
            {
                int eq = pair.IndexOf('=');
                if (eq > 0)
                {
                    string k = Uri.UnescapeDataString(pair.Substring(0, eq).Replace('+', ' '));
                    string v = Uri.UnescapeDataString(pair.Substring(eq + 1).Replace('+', ' '));
                    dict[k] = v;
                }
            }
            return dict;
        }
    }
}
