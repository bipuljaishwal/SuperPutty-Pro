/*
 * Copyright (c) 2009 - 2023 Jim Radford https://www.jimradford.com/
 * Copyright (c) 2026 Bipul Jaishwal (SuperPutty Pro)
 * Licensed under the MIT License (see License.txt).
 */

namespace SuperPutty.Core.Models
{
    public enum TunnelDirection
    {
        Local,
        Remote,
        Dynamic
    }

    public enum TunnelState
    {
        Stopped,
        Starting,
        Running,
        Failed
    }

    public sealed record TunnelDefinition(
        string Id,
        string Name,
        TunnelDirection Direction,
        string BindAddress,
        int BindPort,
        string? TargetHost,
        int? TargetPort,
        bool AutoStart = false);

    public sealed record TunnelStatus(
        string TunnelId,
        TunnelState State,
        string? ErrorMessage = null);
}
