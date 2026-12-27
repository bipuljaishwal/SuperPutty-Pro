/*
 * Copyright (c) 2009 - 2023 Jim Radford https://www.jimradford.com/
 * Copyright (c) 2026 Bipul Jaishwal (SuperPutty Pro)
 * Licensed under the MIT License (see License.txt).
 */

using System;

namespace SuperPutty.Core.Models
{
    public sealed record TelemetrySnapshot(
        DateTimeOffset TimestampUtc,
        double? CpuPercent,
        long? MemoryUsedBytes,
        long? MemoryTotalBytes,
        double? DiskUsedPercent,
        string? UptimeDisplay);
}
