/*
 * Copyright (c) 2009 - 2023 Jim Radford https://www.jimradford.com/
 * Copyright (c) 2026 Bipul Jaishwal (SuperPutty Pro)
 * Licensed under the MIT License (see License.txt).
 */

using System;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using SuperPutty.Core.Abstractions;
using SuperPutty.Core.Models;
using SuperPutty.Core.Security;

namespace SuperPutty.Windows.Ai
{
    /// <summary>
    /// OpenAI-compatible /v1/chat/completions client supporting local Ollama (no auth),
    /// LM Studio, vLLM, and BYOK cloud providers. Disabled by default and redacts secrets before send.
    /// </summary>
    public sealed class OpenAiCompatibleClient : IAiClient, IDisposable
    {
        private readonly AiAssistantSettings _settings;
        private readonly Func<CancellationToken, Task<CredentialSecret?>>? _apiKeyResolver;
        private readonly HttpClient _httpClient;
        private readonly bool _ownsClient;

        public OpenAiCompatibleClient(
            AiAssistantSettings settings,
            Func<CancellationToken, Task<CredentialSecret?>>? apiKeyResolver = null,
            HttpMessageHandler? messageHandler = null)
        {
            _settings = settings ?? throw new ArgumentNullException(nameof(settings));
            _apiKeyResolver = apiKeyResolver;
            _ownsClient = true;
            _httpClient = messageHandler != null ? new HttpClient(messageHandler) : new HttpClient();
            _httpClient.Timeout = TimeSpan.FromSeconds(Math.Clamp(settings.TimeoutSeconds, 5, 180));
        }

        public string ProviderName => "OpenAI-Compatible (/v1/chat/completions)";

        public async Task<AiCompletionResult> CompleteAsync(AiPromptRequest request, CancellationToken cancellationToken = default)
        {
            if (!_settings.Enabled)
            {
                return new AiCompletionResult(false, string.Empty, null, "AI Assistant is disabled by default. Enable it explicitly in local-bindings.json or panel settings.");
            }

            if (!Uri.TryCreate(_settings.EndpointUrl, UriKind.Absolute, out Uri? endpoint) ||
                (!string.Equals(endpoint.Scheme, Uri.UriSchemeHttp, StringComparison.OrdinalIgnoreCase) &&
                 !string.Equals(endpoint.Scheme, Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase)))
            {
                return new AiCompletionResult(false, string.Empty, null, "Invalid AI endpoint URL.");
            }

            string systemPrompt = _settings.RedactBeforeSend ? CoreSecretRedactor.Redact(request.SystemPrompt) : request.SystemPrompt;
            string userPrompt = _settings.RedactBeforeSend ? CoreSecretRedactor.Redact(request.UserPrompt) : request.UserPrompt;
            string model = !string.IsNullOrWhiteSpace(request.ModelOverride) ? request.ModelOverride! : _settings.Model;

            var payload = new
            {
                model,
                temperature = request.Temperature,
                messages = new[]
                {
                    new { role = "system", content = systemPrompt },
                    new { role = "user", content = userPrompt }
                }
            };

            string jsonBody = JsonSerializer.Serialize(payload);
            using var httpRequest = new HttpRequestMessage(HttpMethod.Post, endpoint)
            {
                Content = new StringContent(jsonBody, Encoding.UTF8, "application/json")
            };

            CredentialSecret? apiKey = null;
            try
            {
                if (_apiKeyResolver != null)
                {
                    apiKey = await _apiKeyResolver(cancellationToken).ConfigureAwait(false);
                    if (apiKey != null)
                    {
                        string keyValue = apiKey.CopyAsUtf8String();
                        if (!string.IsNullOrWhiteSpace(keyValue))
                        {
                            httpRequest.Headers.Authorization = new AuthenticationHeaderValue("Bearer", keyValue);
                        }
                    }
                }

                using HttpResponseMessage response = await _httpClient.SendAsync(httpRequest, cancellationToken).ConfigureAwait(false);
                string responseText = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);

                if (!response.IsSuccessStatusCode)
                {
                    return new AiCompletionResult(false, string.Empty, model, $"HTTP {(int)response.StatusCode}: {CoreSecretRedactor.Redact(responseText)}");
                }

                using var doc = JsonDocument.Parse(responseText);
                string content = doc.RootElement
                    .GetProperty("choices")[0]
                    .GetProperty("message")
                    .GetProperty("content")
                    .GetString() ?? string.Empty;

                return new AiCompletionResult(true, content, model);
            }
            catch (Exception ex)
            {
                return new AiCompletionResult(false, string.Empty, model, CoreSecretRedactor.Redact(ex.Message));
            }
            finally
            {
                apiKey?.Dispose();
            }
        }

        public void Dispose()
        {
            if (_ownsClient)
            {
                _httpClient.Dispose();
            }
        }
    }
}
