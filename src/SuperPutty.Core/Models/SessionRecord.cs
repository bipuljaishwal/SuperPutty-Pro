/*
 * Copyright (c) 2009 - 2023 Jim Radford https://www.jimradford.com/
 * Copyright (c) 2026 Bipul Jaishwal (SuperPutty Pro)
 * Licensed under the MIT License (see License.txt).
 */

using System;
using System.Collections.Generic;

namespace SuperPutty.Core.Models
{
    public enum EnvironmentTag
    {
        Unspecified = 0,
        Dev = 1,
        Staging = 2,
        Prod = 3
    }

    public enum TerminalBackendKind
    {
        PuttySetParent,
        ConPtyOpenSsh,
        ConPtyPowerShell,
        ConPtyWsl,
        ConPtyGitBash
    }

    public sealed record SshAuthOptions(
        string? ProxyJump = null,
        bool UseOpenSshAgent = true,
        string? IdentityFilePath = null,
        bool PreferFido2Key = false,
        string? CredentialReferenceId = null,
        string? CredentialProviderId = null);

    public sealed record SessionRecord(
        string SessionId,
        string SessionName,
        string Host,
        int Port,
        string Protocol,
        string Username,
        EnvironmentTag Environment,
        IReadOnlyList<string> Tags,
        TerminalBackendKind PreferredBackend,
        SshAuthOptions SshAuth,
        IReadOnlyList<TunnelDefinition> Tunnels,
        string? PuttyProfile = null,
        string? ExtraArgs = null,
        string? Note = null,
        string? RemotePath = null,
        string? LocalPath = null,
        int SortOrder = 0);
}
