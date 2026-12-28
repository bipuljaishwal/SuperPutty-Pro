/*
 * Copyright (c) 2009 - 2023 Jim Radford https://www.jimradford.com/
 * Copyright (c) 2026 Bipul Jaishwal (SuperPutty Pro)
 * Licensed under the MIT License (see License.txt).
 */

using System;
using System.Collections.Generic;
using System.Linq;
using SuperPutty.Core.Models;

namespace SuperPutty.Core.Security
{
    public sealed record SafetyDecision(bool RequiresConfirmation, string? Reason);

    /// <summary>
    /// Enforces environment-aware safety guards for PROD / STAGING / DEV sessions.
    /// </summary>
    public static class SafetyGuardService
    {
        public static EnvironmentTag InferEnvironment(string? explicitTagsCsv, string? sessionId = null)
        {
            if (HasAnyTag(explicitTagsCsv, "prod", "production"))
            {
                return EnvironmentTag.Prod;
            }
            if (HasAnyTag(explicitTagsCsv, "staging", "stage", "uat", "preprod"))
            {
                return EnvironmentTag.Staging;
            }
            if (HasAnyTag(explicitTagsCsv, "dev", "development", "sandbox", "local"))
            {
                return EnvironmentTag.Dev;
            }

            if (!string.IsNullOrWhiteSpace(sessionId))
            {
                string id = sessionId.ToLowerInvariant();
                if (id.StartsWith("prod/") || id.Contains("/prod/") || id.Contains("production") ||
                    HasToken(id, "prod"))
                    return EnvironmentTag.Prod;
                if (id.StartsWith("staging/") || id.Contains("/staging/") || id.StartsWith("stage/") ||
                    HasToken(id, "staging") || HasToken(id, "stage") || HasToken(id, "uat") || HasToken(id, "preprod"))
                    return EnvironmentTag.Staging;
                if (id.StartsWith("dev/") || id.Contains("/dev/") ||
                    HasToken(id, "dev") || HasToken(id, "sandbox"))
                    return EnvironmentTag.Dev;
            }

            return EnvironmentTag.Unspecified;
        }

        private static bool HasToken(string value, string token)
        {
            string[] parts = value.Split(new[] { '/', '\\', '-', '_', '.', ' ', '(', ')' }, StringSplitOptions.RemoveEmptyEntries);
            foreach (string part in parts)
            {
                if (string.Equals(part, token, StringComparison.OrdinalIgnoreCase))
                {
                    return true;
                }
            }
            return false;
        }

        public static SafetyDecision EvaluatePaste(EnvironmentTag env, string text)
        {
            if (env == EnvironmentTag.Prod && !string.IsNullOrEmpty(text) && (text.Contains('\n') || text.Contains('\r')))
            {
                int lines = text.Split(new[] { "\r\n", "\n", "\r" }, StringSplitOptions.RemoveEmptyEntries).Length;
                return new SafetyDecision(true, $"Multi-line paste ({lines} lines) targets a PROD session.");
            }
            return new SafetyDecision(false, null);
        }

        public static SafetyDecision EvaluateBroadcast(IEnumerable<EnvironmentTag> targetEnvironments, int targetCount)
        {
            if (targetCount <= 1)
            {
                return new SafetyDecision(false, null);
            }

            int prodCount = targetEnvironments.Count(e => e == EnvironmentTag.Prod);
            if (prodCount > 0)
            {
                return new SafetyDecision(
                    true,
                    $"Broadcasting command to {targetCount} tabs including {prodCount} PROD session(s).");
            }

            return new SafetyDecision(false, null);
        }

        public static SafetyDecision EvaluateAutoLoginScript(EnvironmentTag env)
        {
            if (env == EnvironmentTag.Prod)
            {
                return new SafetyDecision(true, "Executing an auto-login script on a PROD session requires confirmation.");
            }
            return new SafetyDecision(false, null);
        }

        private static bool HasAnyTag(string? csv, params string[] candidates)
        {
            if (string.IsNullOrWhiteSpace(csv)) return false;
            string[] parts = csv.Split(new[] { ',', ';', ' ' }, StringSplitOptions.RemoveEmptyEntries);
            foreach (string part in parts)
            {
                string clean = part.Trim().TrimStart('#');
                foreach (string candidate in candidates)
                {
                    if (string.Equals(clean, candidate, StringComparison.OrdinalIgnoreCase))
                    {
                        return true;
                    }
                }
            }
            return false;
        }
    }
}
