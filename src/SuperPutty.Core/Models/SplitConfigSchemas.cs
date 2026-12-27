/*
 * Copyright (c) 2009 - 2023 Jim Radford https://www.jimradford.com/
 * Copyright (c) 2026 Bipul Jaishwal (SuperPutty Pro)
 * Licensed under the MIT License (see License.txt).
 */

using System;
using System.Collections.Generic;
using SuperPutty.Core.Models;

namespace SuperPutty.Core.Models
{
    /// <summary>
    /// Shareable, Git-friendly team inventory file (team-inventory.json).
    /// Must NEVER contain passwords, passphrases, API keys, private key contents,
    /// or user-specific local vault references.
    /// </summary>
    public sealed class TeamInventoryFile
    {
        public const int CurrentSchemaVersion = 1;
        public const string DefaultFileName = "team-inventory.json";

        public int SchemaVersion { get; set; } = CurrentSchemaVersion;
        public string Kind { get; set; } = "superputty-pro-team-inventory";
        public string Description { get; set; } = "Shared server tree — contains NO secrets or local vault bindings.";
        public List<string> Folders { get; set; } = new List<string>();
        public List<TeamSessionEntry> Sessions { get; set; } = new List<TeamSessionEntry>();
        public List<TeamSnippetEntry> SharedSnippets { get; set; } = new List<TeamSnippetEntry>();
    }

    public sealed class TeamSessionEntry
    {
        public string SessionId { get; set; } = string.Empty;
        public string SessionName { get; set; } = string.Empty;
        public string Host { get; set; } = string.Empty;
        public int Port { get; set; } = 22;
        public string Protocol { get; set; } = "SSH";
        public string Username { get; set; } = string.Empty;
        public string Environment { get; set; } = nameof(EnvironmentTag.Unspecified);
        public List<string> Tags { get; set; } = new List<string>();
        public string PreferredBackend { get; set; } = nameof(TerminalBackendKind.ConPtyOpenSsh);
        public string? ProxyJump { get; set; }
        public string? ExtraArgs { get; set; }
        public string? Note { get; set; }
        public List<TunnelDefinition> Tunnels { get; set; } = new List<TunnelDefinition>();
    }

    public sealed class TeamSnippetEntry
    {
        public string Name { get; set; } = string.Empty;
        public string CommandText { get; set; } = string.Empty;
        public List<string> Tags { get; set; } = new List<string>();
        public bool AppendNewLine { get; set; } = true;
    }

    /// <summary>
    /// User-only, gitignored local configuration holding vault bindings,
    /// plugin trust/SHA-256 pins, enabled inventory sources, and opt-in AI settings.
    /// </summary>
    public sealed class LocalBindingsFile
    {
        public const int CurrentSchemaVersion = 1;
        public const string DefaultFileName = "local-bindings.json";

        public int SchemaVersion { get; set; } = CurrentSchemaVersion;
        public string Kind { get; set; } = "superputty-pro-local-bindings";
        public Dictionary<string, LocalSessionBinding> SessionBindings { get; set; } =
            new Dictionary<string, LocalSessionBinding>(StringComparer.OrdinalIgnoreCase);
        public Dictionary<string, PluginTrustEntry> EnabledPlugins { get; set; } =
            new Dictionary<string, PluginTrustEntry>(StringComparer.OrdinalIgnoreCase);
        public Dictionary<string, InventorySourceConfig> InventorySources { get; set; } =
            new Dictionary<string, InventorySourceConfig>(StringComparer.OrdinalIgnoreCase);
        public AiAssistantSettings AiAssistant { get; set; } = new AiAssistantSettings();
    }

    public sealed class LocalSessionBinding
    {
        public string? CredentialProviderId { get; set; }
        public string? CredentialReferenceId { get; set; }
        public string? IdentityFilePath { get; set; }
        public bool PreferFido2Key { get; set; }
        public bool UseOpenSshAgent { get; set; } = true;
    }

    public sealed class PluginTrustEntry
    {
        public bool Enabled { get; set; }
        public string? PinnedSha256 { get; set; }
        public DateTimeOffset? TrustedUtc { get; set; }
    }

    public sealed class InventorySourceConfig
    {
        public bool Enabled { get; set; }
        public Dictionary<string, string> Options { get; set; } =
            new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
    }

    public sealed class AiAssistantSettings
    {
        /// <summary>Strictly disabled by default.</summary>
        public bool Enabled { get; set; } = false;
        public string EndpointUrl { get; set; } = "http://localhost:11434/v1/chat/completions";
        public string Model { get; set; } = "qwen2.5-coder:7b";
        public string? ApiKeyVaultReferenceId { get; set; }
        public string? ApiKeyProviderId { get; set; }
        public bool RedactBeforeSend { get; set; } = true;
        public int TimeoutSeconds { get; set; } = 30;
    }
}
