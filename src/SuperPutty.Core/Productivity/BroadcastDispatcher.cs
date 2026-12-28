/*
 * Copyright (c) 2009 - 2023 Jim Radford https://www.jimradford.com/
 * Copyright (c) 2026 Bipul Jaishwal (SuperPutty Pro)
 * Licensed under the MIT License (see License.txt).
 */

using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using SuperPutty.Core.Models;
using SuperPutty.Core.Security;

namespace SuperPutty.Core.Productivity
{
    public enum BroadcastFilterScope
    {
        All,
        Dev,
        Staging,
        Prod,
        CheckedOnly
    }

    public sealed record BroadcastTargetDescriptor(
        string Id,
        string DisplayName,
        EnvironmentTag Environment,
        bool AcceptBroadcast,
        bool IsConnected,
        Func<string, CancellationToken, Task<bool>> SendAsync);

    public sealed record BroadcastResult(
        int TotalCandidates,
        int Attempted,
        int Succeeded,
        int Failed,
        int Skipped,
        IReadOnlyList<string> FailedTargets);

    /// <summary>
    /// Concurrency-bounded broadcast planner and dispatcher supporting 5 / 10 / 50+ simultaneous
    /// terminal tabs (PuTTY and ConPTY) without blocking the UI thread.
    /// </summary>
    public static class BroadcastDispatcher
    {
        public static IReadOnlyList<BroadcastTargetDescriptor> SelectTargets(
            IEnumerable<BroadcastTargetDescriptor> allTabs,
            BroadcastFilterScope scope)
        {
            if (allTabs == null) return Array.Empty<BroadcastTargetDescriptor>();

            return allTabs
                .Where(t => t != null && t.IsConnected)
                .Where(t => scope switch
                {
                    BroadcastFilterScope.All => t.AcceptBroadcast,
                    BroadcastFilterScope.CheckedOnly => t.AcceptBroadcast,
                    BroadcastFilterScope.Dev => t.AcceptBroadcast && t.Environment == EnvironmentTag.Dev,
                    BroadcastFilterScope.Staging => t.AcceptBroadcast && t.Environment == EnvironmentTag.Staging,
                    BroadcastFilterScope.Prod => t.AcceptBroadcast && t.Environment == EnvironmentTag.Prod,
                    _ => t.AcceptBroadcast
                })
                .ToList();
        }

        public static SafetyDecision EvaluateSafety(IReadOnlyList<BroadcastTargetDescriptor> targets, string commandText)
        {
            if (targets == null || targets.Count == 0)
            {
                return new SafetyDecision(false, null);
            }

            SafetyDecision broadcastDecision = SafetyGuardService.EvaluateBroadcast(
                targets.Select(t => t.Environment),
                targets.Count);
            if (broadcastDecision.RequiresConfirmation)
            {
                return broadcastDecision;
            }

            bool hasProd = targets.Any(t => t.Environment == EnvironmentTag.Prod);
            if (hasProd)
            {
                SafetyDecision pasteDecision = SafetyGuardService.EvaluatePaste(EnvironmentTag.Prod, commandText);
                if (pasteDecision.RequiresConfirmation)
                {
                    return pasteDecision;
                }
            }

            return new SafetyDecision(false, null);
        }

        private static readonly string[] HighRiskTokens =
        {
            "rm -rf", "rm -fr", "rm -r ", "rm ", "reboot", "shutdown", "poweroff", "halt",
            "mkfs", "dd ", "fdisk", "parted", "kill -9", "killall", "pkill",
            "systemctl stop", "systemctl restart", "systemctl disable", "systemctl mask",
            "chmod -r", "chown -r", "drop ", "truncate ", "delete from ",
            "iptables", "ufw disable", "mv /", "> /dev/", "| sh", "| bash"
        };

        /// <summary>
        /// Returns true when a command is multi-line or contains destructive / service-impacting
        /// patterns that should always require confirmation on PROD targets.
        /// </summary>
        public static bool IsHighRiskCommand(string? commandText)
        {
            if (string.IsNullOrWhiteSpace(commandText)) return false;
            if (commandText.Contains('\n') || commandText.Contains('\r')) return true;

            string lower = commandText.Trim().ToLowerInvariant();
            for (int i = 0; i < HighRiskTokens.Length; i++)
            {
                if (lower.Contains(HighRiskTokens[i], StringComparison.Ordinal))
                {
                    return true;
                }
            }
            return (lower.Contains("service ", StringComparison.Ordinal) &&
                    (lower.Contains(" stop", StringComparison.Ordinal) || lower.Contains(" restart", StringComparison.Ordinal)));
        }

        public static async Task<BroadcastResult> DispatchAsync(
            IReadOnlyList<BroadcastTargetDescriptor> allCandidates,
            IReadOnlyList<BroadcastTargetDescriptor> selectedTargets,
            string payload,
            int maxConcurrency = 10,
            CancellationToken cancellationToken = default)
        {
            int total = allCandidates?.Count ?? 0;
            if (selectedTargets == null || selectedTargets.Count == 0 || string.IsNullOrEmpty(payload))
            {
                return new BroadcastResult(total, 0, 0, 0, total, Array.Empty<string>());
            }

            int cap = Math.Max(1, maxConcurrency);
            using var gate = new SemaphoreSlim(cap, cap);
            int succeeded = 0;
            int failed = 0;
            var failedNames = new List<string>();
            object lockObj = new object();

            IEnumerable<Task> tasks = selectedTargets.Select(async target =>
            {
                await gate.WaitAsync(cancellationToken).ConfigureAwait(false);
                try
                {
                    bool ok = await target.SendAsync(payload, cancellationToken).ConfigureAwait(false);
                    if (ok)
                    {
                        Interlocked.Increment(ref succeeded);
                    }
                    else
                    {
                        Interlocked.Increment(ref failed);
                        lock (lockObj) failedNames.Add(target.DisplayName);
                    }
                }
                catch
                {
                    Interlocked.Increment(ref failed);
                    lock (lockObj) failedNames.Add(target.DisplayName);
                }
                finally
                {
                    gate.Release();
                }
            });

            await Task.WhenAll(tasks).ConfigureAwait(false);
            int skipped = Math.Max(0, total - selectedTargets.Count);
            return new BroadcastResult(total, selectedTargets.Count, succeeded, failed, skipped, failedNames);
        }
    }
}
