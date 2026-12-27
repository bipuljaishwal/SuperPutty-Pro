/*
 * Copyright (c) 2009 - 2023 Jim Radford https://www.jimradford.com/
 * Copyright (c) 2026 Bipul Jaishwal (SuperPutty Pro)
 * Licensed under the MIT License (see License.txt).
 */

using System;
using System.Globalization;
using SuperPutty.Core.Models;

namespace SuperPutty.Core.Telemetry
{
    /// <summary>
    /// Parses compact single-shot Linux telemetry output into a TelemetrySnapshot.
    /// Expected format (4 lines):
    ///   LOAD: 0.24 0.31 0.28   (or CPU: 18.5)
    ///   MEM: usedBytes totalBytes
    ///   DISK: 42%
    ///   UP: up 12 days, 4 hours
    /// </summary>
    public static class LinuxTelemetryParser
    {
        /// <summary>
        /// Multi-line POSIX shell script suitable for piping to <c>sh</c> over stdin (avoids Windows CreateProcess quoting bugs with plink.exe).
        /// Uses /proc/loadavg and /proc/meminfo so it works across Ubuntu, Debian, RHEL, Oracle Linux, Alpine, and BusyBox.
        /// </summary>
        public const string ProbeScript =
            "LC_ALL=C\n" +
            "awk '{print \"CPU: \" $1}' /proc/loadavg 2>/dev/null\n" +
            "awk '/^MemTotal:/{t=$2} /^MemAvailable:/{a=$2} /^MemFree:/{f=$2} END{if(t>0){u=t-(a>0?a:f); printf \"MEM: %.0f %.0f\\n\", u*1024, t*1024}}' /proc/meminfo 2>/dev/null\n" +
            "df -P / 2>/dev/null | awk 'NR==2{print \"DISK: \" $5}'\n" +
            "(uptime -p 2>/dev/null || uptime 2>/dev/null) | sed 's/^/UP: /'\n";

        /// <summary>
        /// Single-line equivalent for SSH.NET exec channels.
        /// </summary>
        public const string ProbeCommand =
            "LC_ALL=C; " +
            "awk '{print \"CPU: \" $1}' /proc/loadavg 2>/dev/null; " +
            "awk '/^MemTotal:/{t=$2} /^MemAvailable:/{a=$2} /^MemFree:/{f=$2} END{if(t>0){u=t-(a>0?a:f); printf \"MEM: %.0f %.0f\\n\", u*1024, t*1024}}' /proc/meminfo 2>/dev/null; " +
            "df -P / 2>/dev/null | awk 'NR==2{print \"DISK: \" $5}'; " +
            "(uptime -p 2>/dev/null || uptime 2>/dev/null) | sed 's/^/UP: /'";

        public static TelemetrySnapshot Parse(string output)
        {
            double? cpu = null;
            long? memUsed = null;
            long? memTotal = null;
            double? diskPercent = null;
            string? uptime = null;

            if (!string.IsNullOrWhiteSpace(output))
            {
                string[] lines = output.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
                foreach (string rawLine in lines)
                {
                    string line = rawLine.Trim();
                    if (line.StartsWith("CPU:", StringComparison.OrdinalIgnoreCase))
                    {
                        string val = line.Substring(4).Trim();
                        if (double.TryParse(val, NumberStyles.Float, CultureInfo.InvariantCulture, out double parsedCpu))
                        {
                            cpu = parsedCpu;
                        }
                    }
                    else if (line.StartsWith("MEM:", StringComparison.OrdinalIgnoreCase))
                    {
                        string[] parts = line.Substring(4).Trim().Split(new[] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries);
                        if (parts.Length >= 2 &&
                            long.TryParse(parts[0], NumberStyles.Integer, CultureInfo.InvariantCulture, out long u) &&
                            long.TryParse(parts[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out long t))
                        {
                            memUsed = u;
                            memTotal = t;
                        }
                    }
                    else if (line.StartsWith("DISK:", StringComparison.OrdinalIgnoreCase))
                    {
                        string val = line.Substring(5).Trim().TrimEnd('%');
                        if (double.TryParse(val, NumberStyles.Float, CultureInfo.InvariantCulture, out double parsedDisk))
                        {
                            diskPercent = parsedDisk;
                        }
                    }
                    else if (line.StartsWith("UP:", StringComparison.OrdinalIgnoreCase))
                    {
                        string val = line.Substring(3).Trim();
                        uptime = string.IsNullOrWhiteSpace(val) ? null : val;
                    }
                }
            }

            return new TelemetrySnapshot(DateTimeOffset.UtcNow, cpu, memUsed, memTotal, diskPercent, uptime);
        }
    }
}
