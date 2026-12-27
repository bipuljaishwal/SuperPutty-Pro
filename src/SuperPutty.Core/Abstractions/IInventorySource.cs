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
    public enum InventorySourceKind
    {
        OpenSshConfig,
        Docker,
        Kubernetes,
        Tailscale,
        AwsSsm,
        AzureVm,
        OciCompute,
        Plugin
    }

    public sealed record InventoryItem(
        string ExternalId,
        string DisplayName,
        string FolderPath,
        string Host,
        int Port,
        string Protocol,
        string? Username,
        EnvironmentTag Environment,
        IReadOnlyList<string> Tags,
        TerminalBackendKind PreferredBackend,
        string LaunchExecutable,
        IReadOnlyList<string> LaunchArguments,
        IReadOnlyDictionary<string, string>? Metadata = null);

    public sealed record InventoryRefreshResult(
        string SourceId,
        DateTimeOffset RefreshedUtc,
        bool Succeeded,
        IReadOnlyList<InventoryItem> Items,
        string? ErrorMessage = null);

    /// <summary>
    /// Read-only, refreshable dynamic inventory provider (Docker, Kubernetes, Tailscale, Cloud CLIs, Plugins).
    /// Implementations must never persist secrets and must pass process arguments via ArgumentList.
    /// </summary>
    public interface IInventorySource
    {
        string SourceId { get; }
        string DisplayName { get; }
        InventorySourceKind Kind { get; }
        bool IsReadOnly { get; }

        Task<bool> CheckAvailabilityAsync(CancellationToken cancellationToken = default);
        Task<InventoryRefreshResult> RefreshAsync(CancellationToken cancellationToken = default);
    }
}
