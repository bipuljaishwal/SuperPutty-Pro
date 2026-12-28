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
    /// Supports both legacy 4-line format and extended Phase 3 format:
    ///   CPU: 0.24
    ///   LOAD: 0.24 0.31 0.28
    ///   STAT: idleTicks totalTicks
    ///   NET: rxBytes txBytes
    ///   MEM: usedBytes totalBytes
    ///   DISK: 42%
    ///   UP: up 12 days, 4 hours
    /// </summary>
    public static class LinuxTelemetryParser
    {
        /// <summary>
        /// Multi-line POSIX shell script suitable for piping to <c>sh</c> over stdin (avoids Windows CreateProcess quoting bugs with plink.exe).
        /// Uses /proc/loadavg, /proc/stat, /proc/net/dev, and /proc/meminfo so it works across Ubuntu, Debian, RHEL, Oracle Linux, Alpine, and BusyBox.
        /// </summary>
        public const string ProbeScript =
            "LC_ALL=C\n" +
            "awk '{print \"CPU: \" $1; print \"LOAD: \" $1 \" \" $2 \" \" $3}' /proc/loadavg 2>/dev/null\n" +
            "awk '/^cpu /{idle=$5+$6; total=0; for(i=2;i<=NF;i++) total+=$i; printf \"STAT: %.0f %.0f\\n\", idle, total; exit}' /proc/stat 2>/dev/null\n" +
            "awk 'NR>2{sub(/:/,\" \"); if($1!=\"lo\"){rx+=$2; tx+=$10; f=1}} END{if(f) printf \"NET: %.0f %.0f\\n\", rx, tx}' /proc/net/dev 2>/dev/null\n" +
            "awk '/^MemTotal:/{t=$2} /^MemAvailable:/{a=$2} /^MemFree:/{f=$2} END{if(t>0){u=t-(a>0?a:f); printf \"MEM: %.0f %.0f\\n\", u*1024, t*1024}}' /proc/meminfo 2>/dev/null\n" +
            "df -P / 2>/dev/null | awk 'NR==2{print \"DISK: \" $5}'\n" +
            "(uptime -p 2>/dev/null || uptime 2>/dev/null) | sed 's/^/UP: /'\n";

        /// <summary>
        /// Single-line equivalent for SSH.NET exec channels.
        /// </summary>
        public const string ProbeCommand =
            "LC_ALL=C; " +
            "awk '{print \"CPU: \" $1; print \"LOAD: \" $1 \" \" $2 \" \" $3}' /proc/loadavg 2>/dev/null; " +
            "awk '/^cpu /{idle=$5+$6; total=0; for(i=2;i<=NF;i++) total+=$i; printf \"STAT: %.0f %.0f\\n\", idle, total; exit}' /proc/stat 2>/dev/null; " +
            "awk 'NR>2{sub(/:/,\" \"); if($1!=\"lo\"){rx+=$2; tx+=$10; f=1}} END{if(f) printf \"NET: %.0f %.0f\\n\", rx, tx}' /proc/net/dev 2>/dev/null; " +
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
            long? cpuIdleTicks = null;
            long? cpuTotalTicks = null;
            long? netRxBytes = null;
            long? netTxBytes = null;
            double? load1 = null;
            double? load5 = null;
            double? load15 = null;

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
                            if (!load1.HasValue) load1 = parsedCpu;
                        }
                    }
                    else if (line.StartsWith("LOAD:", StringComparison.OrdinalIgnoreCase))
                    {
                        string[] parts = line.Substring(5).Trim().Split(new[] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries);
                        if (parts.Length >= 1 && double.TryParse(parts[0], NumberStyles.Float, CultureInfo.InvariantCulture, out double l1))
                        {
                            load1 = l1;
                            if (!cpu.HasValue) cpu = l1;
                        }
                        if (parts.Length >= 2 && double.TryParse(parts[1], NumberStyles.Float, CultureInfo.InvariantCulture, out double l5))
                            load5 = l5;
                        if (parts.Length >= 3 && double.TryParse(parts[2], NumberStyles.Float, CultureInfo.InvariantCulture, out double l15))
                            load15 = l15;
                    }
                    else if (line.StartsWith("STAT:", StringComparison.OrdinalIgnoreCase))
                    {
                        string[] parts = line.Substring(5).Trim().Split(new[] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries);
                        if (parts.Length >= 2 &&
                            long.TryParse(parts[0], NumberStyles.Integer, CultureInfo.InvariantCulture, out long idle) &&
                            long.TryParse(parts[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out long total) &&
                            idle >= 0 && total >= idle)
                        {
                            cpuIdleTicks = idle;
                            cpuTotalTicks = total;
                        }
                    }
                    else if (line.StartsWith("NET:", StringComparison.OrdinalIgnoreCase))
                    {
                        string[] parts = line.Substring(4).Trim().Split(new[] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries);
                        if (parts.Length >= 2 &&
                            long.TryParse(parts[0], NumberStyles.Integer, CultureInfo.InvariantCulture, out long rx) &&
                            long.TryParse(parts[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out long tx) &&
                            rx >= 0 && tx >= 0)
                        {
                            netRxBytes = rx;
                            netTxBytes = tx;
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

            return new TelemetrySnapshot(
                DateTimeOffset.UtcNow,
                cpu,
                memUsed,
                memTotal,
                diskPercent,
                uptime,
                cpuIdleTicks,
                cpuTotalTicks,
                netRxBytes,
                netTxBytes,
                load1,
                load5,
                load15);
        }

        /// <summary>
        /// Parses raw /proc/net/dev contents directly, summing RX/TX bytes across all non-loopback interfaces.
        /// </summary>
        public static (long RxBytes, long TxBytes)? ParseProcNetDev(string content)
        {
            if (string.IsNullOrWhiteSpace(content)) return null;
            long rxTotal = 0;
            long txTotal = 0;
            bool foundAny = false;

            string[] lines = content.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
            foreach (string raw in lines)
            {
                int colon = raw.IndexOf(':');
                if (colon <= 0) continue;
                string iface = raw.Substring(0, colon).Trim();
                if (string.Equals(iface, "lo", StringComparison.OrdinalIgnoreCase)) continue;

                string[] cols = raw.Substring(colon + 1).Split(new[] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries);
                if (cols.Length < 9) continue;

                if (long.TryParse(cols[0], NumberStyles.Integer, CultureInfo.InvariantCulture, out long rx) &&
                    long.TryParse(cols[8], NumberStyles.Integer, CultureInfo.InvariantCulture, out long tx) &&
                    rx >= 0 && tx >= 0)
                {
                    rxTotal += rx;
                    txTotal += tx;
                    foundAny = true;
                }
            }

            return foundAny ? (rxTotal, txTotal) : null;
        }
    }
}
