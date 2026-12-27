/*
 * Copyright (c) 2009 - 2023 Jim Radford https://www.jimradford.com/
 * Copyright (c) 2026 Bipul Jaishwal (SuperPutty Pro)
 * Licensed under the MIT License (see License.txt).
 */

using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Runtime.Loader;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using SuperPutty.Core.Models;
using SuperPutty.Core.Sftp;
using SuperPutty.PluginSdk;

namespace SuperPutty.Windows.Plugins
{
    public enum PluginLoadStatus
    {
        Loaded,
        BlockedDisabled,
        BlockedHashMismatch,
        BlockedInvalidManifest,
        Failed
    }

    public sealed record PluginLoadReport(
        string PluginId,
        string AssemblyPath,
        PluginLoadStatus Status,
        string Message,
        string? ComputedSha256 = null);

    public sealed class PluginLoadContext : AssemblyLoadContext
    {
        private readonly AssemblyDependencyResolver _resolver;

        public PluginLoadContext(string pluginAssemblyPath)
            : base(name: Path.GetFileNameWithoutExtension(pluginAssemblyPath), isCollectible: true)
        {
            _resolver = new AssemblyDependencyResolver(pluginAssemblyPath);
        }

        protected override Assembly? Load(AssemblyName assemblyName)
        {
            string? path = _resolver.ResolveAssemblyToPath(assemblyName);
            return path != null ? LoadFromAssemblyPath(path) : null;
        }
    }

    /// <summary>
    /// Isolated plugin loader with disabled-by-default opt-in and Trust-On-First-Use (TOFU)
    /// SHA-256 hash pinning backed exclusively by user-local local-bindings.json.
    /// </summary>
    public sealed class PluginLoader : IDisposable
    {
        private readonly List<(ISuperPuttyPlugin Plugin, PluginLoadContext Context)> _loaded =
            new List<(ISuperPuttyPlugin, PluginLoadContext)>();

        private static readonly JsonSerializerOptions JsonOptions = new JsonSerializerOptions
        {
            PropertyNameCaseInsensitive = true
        };

        /// <summary>
        /// Explicitly opts in a plugin using Trust-On-First-Use by pinning its current assembly SHA-256.
        /// </summary>
        public static async Task<PluginTrustEntry> TrustAndPinPluginAsync(
            LocalBindingsFile localBindings,
            string pluginId,
            string assemblyPath,
            CancellationToken cancellationToken = default)
        {
            if (localBindings == null) throw new ArgumentNullException(nameof(localBindings));
            string sha256 = await IntegrityVerifier.ComputeSha256HexAsync(assemblyPath, cancellationToken).ConfigureAwait(false);
            var entry = new PluginTrustEntry
            {
                Enabled = true,
                PinnedSha256 = sha256,
                TrustedUtc = DateTimeOffset.UtcNow
            };
            localBindings.EnabledPlugins[pluginId] = entry;
            return entry;
        }

        public async Task<IReadOnlyList<PluginLoadReport>> LoadTrustedPluginsAsync(
            string pluginsDirectory,
            LocalBindingsFile localBindings,
            IPluginHost host,
            CancellationToken cancellationToken = default)
        {
            var reports = new List<PluginLoadReport>();
            if (!Directory.Exists(pluginsDirectory))
            {
                return reports;
            }

            foreach (string manifestPath in Directory.EnumerateFiles(pluginsDirectory, "plugin.json", SearchOption.AllDirectories))
            {
                PluginManifest? manifest;
                try
                {
                    manifest = JsonSerializer.Deserialize<PluginManifest>(
                        await File.ReadAllTextAsync(manifestPath, cancellationToken).ConfigureAwait(false),
                        JsonOptions);
                }
                catch (Exception ex)
                {
                    reports.Add(new PluginLoadReport("(unknown)", manifestPath, PluginLoadStatus.BlockedInvalidManifest, ex.Message));
                    continue;
                }

                if (manifest == null ||
                    string.IsNullOrWhiteSpace(manifest.Id) ||
                    string.IsNullOrWhiteSpace(manifest.EntryAssembly) ||
                    string.IsNullOrWhiteSpace(manifest.EntryType))
                {
                    reports.Add(new PluginLoadReport(manifest?.Id ?? "(unknown)", manifestPath, PluginLoadStatus.BlockedInvalidManifest, "Missing required manifest fields."));
                    continue;
                }

                string assemblyPath = Path.Combine(Path.GetDirectoryName(manifestPath)!, manifest.EntryAssembly);
                if (!File.Exists(assemblyPath))
                {
                    reports.Add(new PluginLoadReport(manifest.Id, assemblyPath, PluginLoadStatus.BlockedInvalidManifest, "Entry assembly not found."));
                    continue;
                }

                string currentHash = await IntegrityVerifier.ComputeSha256HexAsync(assemblyPath, cancellationToken).ConfigureAwait(false);

                // Explicit opt-in gate (disabled by default)
                if (!localBindings.EnabledPlugins.TryGetValue(manifest.Id, out PluginTrustEntry? trust) || !trust.Enabled)
                {
                    reports.Add(new PluginLoadReport(
                        manifest.Id,
                        assemblyPath,
                        PluginLoadStatus.BlockedDisabled,
                        "Plugin is disabled by default. Opt in via local-bindings.json to load.",
                        currentHash));
                    continue;
                }

                // TOFU SHA-256 pin enforcement
                if (string.IsNullOrWhiteSpace(trust.PinnedSha256) ||
                    !IntegrityVerifier.ConstantTimeEqualsHex(trust.PinnedSha256, currentHash))
                {
                    reports.Add(new PluginLoadReport(
                        manifest.Id,
                        assemblyPath,
                        PluginLoadStatus.BlockedHashMismatch,
                        "Plugin SHA-256 hash does not match the pinned value in local-bindings.json.",
                        currentHash));
                    continue;
                }

                try
                {
                    var context = new PluginLoadContext(assemblyPath);
                    Assembly asm = context.LoadFromAssemblyPath(assemblyPath);
                    Type? type = asm.GetType(manifest.EntryType, throwOnError: false);
                    if (type == null || !typeof(ISuperPuttyPlugin).IsAssignableFrom(type))
                    {
                        context.Unload();
                        reports.Add(new PluginLoadReport(manifest.Id, assemblyPath, PluginLoadStatus.Failed, "Entry type does not implement ISuperPuttyPlugin.", currentHash));
                        continue;
                    }

                    var plugin = (ISuperPuttyPlugin)Activator.CreateInstance(type)!;
                    await plugin.InitializeAsync(host, cancellationToken).ConfigureAwait(false);
                    _loaded.Add((plugin, context));
                    reports.Add(new PluginLoadReport(manifest.Id, assemblyPath, PluginLoadStatus.Loaded, "Loaded and initialized.", currentHash));
                }
                catch (Exception ex)
                {
                    reports.Add(new PluginLoadReport(manifest.Id, assemblyPath, PluginLoadStatus.Failed, ex.Message, currentHash));
                }
            }

            return reports;
        }

        public void Dispose()
        {
            foreach (var (plugin, context) in _loaded)
            {
                try
                {
                    plugin.Dispose();
                }
                catch
                {
                }
                context.Unload();
            }
            _loaded.Clear();
        }
    }
}
