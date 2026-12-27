/*
 * Copyright (c) 2009 - 2023 Jim Radford https://www.jimradford.com/
 * Copyright (c) 2026 Bipul Jaishwal (SuperPutty Pro)
 * Licensed under the MIT License (see License.txt).
 */

using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using SuperPutty.Core.Abstractions;
using SuperPutty.Core.Models;

namespace SuperPutty.PluginSdk
{
    public sealed record PluginManifest(
        string Id,
        string Name,
        string Version,
        string Author,
        string EntryAssembly,
        string EntryType,
        string MinSdkVersion,
        IReadOnlyList<string> Capabilities);

    public sealed record PluginThemePalette(
        string ThemeId,
        string DisplayName,
        bool IsDark,
        string WindowBgHex,
        string SurfaceBgHex,
        string AccentHex,
        string TextPrimaryHex,
        string TextSecondaryHex);

    public interface IPluginHost
    {
        string SdkVersion { get; }
        void LogInfo(string message);
        void LogWarning(string message);
        void RegisterInventorySource(IInventorySource source);
        void RegisterTerminalBackend(ITerminalBackend backend);
        void RegisterTheme(PluginThemePalette theme);
        Task<CredentialSecret?> ResolveCredentialAsync(CredentialRequest request, CancellationToken cancellationToken = default);
    }

    public interface ISuperPuttyPlugin : IDisposable
    {
        string Id { get; }
        string Name { get; }
        string Version { get; }
        Task InitializeAsync(IPluginHost host, CancellationToken cancellationToken = default);
    }
}
