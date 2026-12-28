/*
 * Copyright (c) 2009 - 2023 Jim Radford https://www.jimradford.com/
 * Copyright (c) 2026 Bipul Jaishwal (SuperPutty Pro)
 * Licensed under the MIT License (see License.txt).
 */

using System;
using System.Collections.Generic;
using System.Text;

namespace SuperPutty.Core.Telemetry
{
    /// <summary>
    /// Describes how telemetry should launch <c>plink.exe</c> safely without colliding with
    /// active PuTTY port-forwarding tunnels.
    /// </summary>
    public sealed record PlinkLaunchPlan(
        bool CanLaunch,
        bool UsesSavedProfile,
        IReadOnlyList<string> Arguments,
        string SourceLabel,
        string? SkipReason = null)
    {
        public string BuildIdentity(string plinkExecutable)
        {
            return $"{plinkExecutable}|{UsesSavedProfile}|{string.Join("\u001F", Arguments)}";
        }
    }

    /// <summary>
    /// Pure helpers for persistent framed Plink telemetry sessions, tunnel-safe CLI argument
    /// construction, retry backoff, and high-load throttling.
    /// </summary>
    public static class PlinkTelemetryHelpers
    {
        public const int DefaultPollingIntervalSeconds = 15;
        public const int IdleCloseSeconds = 60;
        public const int ProbeTimeoutSeconds = 12;

        /// <summary>
        /// Builds safe <c>plink.exe</c> launch arguments.
        /// Because Plink has no flag to disable port forwards baked into a saved profile when using
        /// <c>-load</c>, profiles with non-empty <paramref name="profilePortForwardings"/> never pass
        /// <c>-load</c>; instead they connect directly with <c>-P/-l/-i</c> when no proxy is set,
        /// or skip polling cleanly to protect the active tunnel.
        /// </summary>
        public static PlinkLaunchPlan BuildLaunchPlan(
            string? puttyProfile,
            string? profilePortForwardings,
            string? profileHost,
            int profilePort,
            string? profileUser,
            string? profileKeyFile,
            int profileProxyMethod,
            string? sessionHost,
            int sessionPort,
            string? sessionUser)
        {
            string trimmedProfile = (puttyProfile ?? string.Empty).Trim();
            bool hasSessionHostOverride = !string.IsNullOrWhiteSpace(sessionHost);
            string effectiveHost = hasSessionHostOverride
                ? sessionHost!.Trim()
                : (profileHost ?? string.Empty).Trim();
            int effectivePort = hasSessionHostOverride && sessionPort > 0 && sessionPort <= 65535
                ? sessionPort
                : (profilePort > 0 && profilePort <= 65535 ? profilePort : 22);
            string effectiveUser = !string.IsNullOrWhiteSpace(sessionUser)
                ? sessionUser!.Trim()
                : (profileUser ?? string.Empty).Trim();

            bool hasPortForwardings = !string.IsNullOrWhiteSpace(profilePortForwardings);

            if (hasPortForwardings)
            {
                if (profileProxyMethod != 0 || string.IsNullOrWhiteSpace(effectiveHost))
                {
                    return new PlinkLaunchPlan(
                        CanLaunch: false,
                        UsesSavedProfile: false,
                        Arguments: Array.Empty<string>(),
                        SourceLabel: $"plink:{(string.IsNullOrEmpty(trimmedProfile) ? effectiveHost : trimmedProfile)}",
                        SkipReason: "Tunnel profile has saved port forwards — skipped to protect active tunnel");
                }

                var directArgs = new List<string>
                {
                    "-batch",
                    "-P",
                    effectivePort.ToString()
                };
                if (!string.IsNullOrWhiteSpace(effectiveUser))
                {
                    directArgs.Add("-l");
                    directArgs.Add(effectiveUser);
                }
                if (!string.IsNullOrWhiteSpace(profileKeyFile))
                {
                    directArgs.Add("-i");
                    directArgs.Add(profileKeyFile!.Trim());
                }
                directArgs.Add(effectiveHost);
                directArgs.Add("sh");

                return new PlinkLaunchPlan(
                    CanLaunch: true,
                    UsesSavedProfile: false,
                    Arguments: directArgs,
                    SourceLabel: $"plink:{effectiveHost}:{effectivePort} (no-fwd)");
            }

            if (string.IsNullOrEmpty(trimmedProfile))
            {
                return new PlinkLaunchPlan(
                    CanLaunch: false,
                    UsesSavedProfile: false,
                    Arguments: Array.Empty<string>(),
                    SourceLabel: "plink:unconfigured",
                    SkipReason: "No PuTTY profile configured");
            }

            var profileArgs = new List<string>
            {
                "-batch",
                "-load",
                trimmedProfile
            };

            if (hasSessionHostOverride)
            {
                if (effectivePort > 0 && effectivePort <= 65535)
                {
                    profileArgs.Add("-P");
                    profileArgs.Add(effectivePort.ToString());
                }
                if (!string.IsNullOrWhiteSpace(effectiveUser))
                {
                    profileArgs.Add("-l");
                    profileArgs.Add(effectiveUser);
                }
                profileArgs.Add(effectiveHost);
            }

            profileArgs.Add("sh");

            return new PlinkLaunchPlan(
                CanLaunch: true,
                UsesSavedProfile: true,
                Arguments: profileArgs,
                SourceLabel: $"plink:{trimmedProfile}");
        }

        /// <summary>
        /// Wraps <see cref="LinuxTelemetryParser.ProbeScript"/> with a unique end sentinel line
        /// so multiple probes can reuse a single persistent remote <c>sh</c> channel safely.
        /// </summary>
        public static string BuildFramedProbeCommand(string endMarker)
        {
            if (string.IsNullOrWhiteSpace(endMarker))
            {
                throw new ArgumentException("End marker is required.", nameof(endMarker));
            }
            return LinuxTelemetryParser.ProbeScript + $"printf '%s\\n' '{endMarker}'\n";
        }

        /// <summary>
        /// Generates a unique end-of-frame marker containing only shell-safe alphanumeric/underscore characters.
        /// </summary>
        public static string CreateEndMarker()
        {
            return "__SPP_END_" + Guid.NewGuid().ToString("N") + "__";
        }

        /// <summary>
        /// Checks whether <paramref name="buffer"/> contains a complete line matching <paramref name="endMarker"/>.
        /// If found, returns the payload lines preceding the marker and trims the consumed prefix from the buffer.
        /// </summary>
        public static bool TryExtractFramedOutput(StringBuilder buffer, string endMarker, out string payload)
        {
            payload = string.Empty;
            if (buffer == null || string.IsNullOrEmpty(endMarker) || buffer.Length == 0)
            {
                return false;
            }

            string text = buffer.ToString();
            int pos = 0;
            while (pos < text.Length)
            {
                int nl = text.IndexOf('\n', pos);
                if (nl < 0)
                {
                    // Incomplete line — wait for more data from stdout.
                    break;
                }

                int lineLen = nl - pos;
                string line = text.Substring(pos, lineLen).TrimEnd('\r');
                if (string.Equals(line, endMarker, StringComparison.Ordinal))
                {
                    payload = text.Substring(0, pos);
                    buffer.Remove(0, nl + 1);
                    return true;
                }

                pos = nl + 1;
            }

            return false;
        }

        /// <summary>
        /// Computes the next polling delay in seconds using gentle failure backoff and
        /// courtesy throttling when the remote host is already under heavy CPU/load pressure.
        /// </summary>
        public static int ComputeRetryBackoffSeconds(
            int consecutiveFailures,
            int baseIntervalSeconds,
            double? cpuUsagePercent = null,
            double? load1m = null)
        {
            int safeBase = Math.Max(5, baseIntervalSeconds);
            if (consecutiveFailures <= 0)
            {
                bool isHighLoad = (cpuUsagePercent.HasValue && cpuUsagePercent.Value >= 90.0) ||
                                  (load1m.HasValue && load1m.Value >= 6.0);
                if (isHighLoad)
                {
                    return Math.Min(60, Math.Max(30, safeBase * 2));
                }
                return safeBase;
            }

            if (consecutiveFailures == 1) return Math.Max(15, safeBase);
            if (consecutiveFailures == 2) return 30;
            if (consecutiveFailures <= 4) return 60;
            return 120;
        }
    }
}
