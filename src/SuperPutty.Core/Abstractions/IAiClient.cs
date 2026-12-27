/*
 * Copyright (c) 2009 - 2023 Jim Radford https://www.jimradford.com/
 * Copyright (c) 2026 Bipul Jaishwal (SuperPutty Pro)
 * Licensed under the MIT License (see License.txt).
 */

using System.Threading;
using System.Threading.Tasks;

namespace SuperPutty.Core.Abstractions
{
    public sealed record AiPromptRequest(
        string SystemPrompt,
        string UserPrompt,
        string? ModelOverride = null,
        double Temperature = 0.2);

    public sealed record AiCompletionResult(
        bool Succeeded,
        string Content,
        string? Model = null,
        string? ErrorMessage = null);

    /// <summary>
    /// Protocol-agnostic abstraction for optional, read-only AI helpers
    /// (OpenAI-compatible /v1/chat/completions, future /v1/responses, etc.).
    /// </summary>
    public interface IAiClient
    {
        string ProviderName { get; }
        Task<AiCompletionResult> CompleteAsync(AiPromptRequest request, CancellationToken cancellationToken = default);
    }
}
