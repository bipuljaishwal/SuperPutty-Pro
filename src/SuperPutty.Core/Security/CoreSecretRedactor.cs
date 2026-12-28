/*
 * Copyright (c) 2009 - 2023 Jim Radford https://www.jimradford.com/
 * Copyright (c) 2026 Bipul Jaishwal (SuperPutty Pro)
 * Licensed under the MIT License (see License.txt).
 */

using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;

namespace SuperPutty.Core.Security
{
    /// <summary>
    /// Core secret redaction helper shared by inventory, plugin host, logging, and AI clients.
    /// </summary>
    public static class CoreSecretRedactor
    {
        public const string RedactedValue = "[REDACTED]";
        private static readonly TimeSpan RegexTimeout = TimeSpan.FromMilliseconds(250);

        private static readonly Regex CliSecretFlagRegex = new Regex(
            @"(?<=^|\s)(-(?:pw|pwfile|password|passphrase)|--(?:password|passphrase))(?:([=:\s]+)(?:""[^""]*""|'[^']*'|[^\s""']+))",
            RegexOptions.IgnoreCase | RegexOptions.Compiled,
            RegexTimeout);

        private static readonly Regex KeyValueSecretRegex = new Regex(
            @"\b(password|passphrase|passwd|pwd|secret|token|api[_-]?key|authorization|bearer)\s*([=:])\s*(?:""[^""]*""|'[^']*'|[^\s;,&""']+)",
            RegexOptions.IgnoreCase | RegexOptions.Compiled,
            RegexTimeout);

        private static readonly Regex BearerHeaderRegex = new Regex(
            @"\b(Bearer)\s+[A-Za-z0-9\-._~+/]+=*",
            RegexOptions.IgnoreCase | RegexOptions.Compiled,
            RegexTimeout);

        private static readonly Regex UriUserInfoSecretRegex = new Regex(
            @"([a-z][a-z0-9+.\-]*://[^:@/\s]+):([^@/\s]+)@",
            RegexOptions.IgnoreCase | RegexOptions.Compiled,
            RegexTimeout);

        private static readonly Regex InlinePwStripRegex = new Regex(
            @"(?:^|\s)-pw[=:\s]+(?:""[^""]*""|'[^']*'|[^\s""']+)",
            RegexOptions.IgnoreCase | RegexOptions.Compiled,
            RegexTimeout);

        private static readonly Regex PrivateKeyBlockRegex = new Regex(
            @"-----BEGIN [A-Z0-9 ]*PRIVATE KEY-----[\s\S]*?(?:-----END [A-Z0-9 ]*PRIVATE KEY-----|$)",
            RegexOptions.IgnoreCase | RegexOptions.Compiled,
            RegexTimeout);

        public static string Redact(string? input)
        {
            if (string.IsNullOrEmpty(input))
            {
                return input ?? string.Empty;
            }

            try
            {
                string result = PrivateKeyBlockRegex.Replace(input, "[REDACTED_PRIVATE_KEY]");
                result = UriUserInfoSecretRegex.Replace(result, "$1:" + RedactedValue + "@");
                result = BearerHeaderRegex.Replace(result, "$1 " + RedactedValue);
                result = CliSecretFlagRegex.Replace(result, "$1$2" + RedactedValue);
                result = KeyValueSecretRegex.Replace(result, "$1$2" + RedactedValue);
                return result;
            }
            catch (RegexMatchTimeoutException)
            {
                return "[REDACTED:TIMEOUT]";
            }
        }

        public static string StripCliPasswordFlags(string? args)
        {
            if (string.IsNullOrWhiteSpace(args))
            {
                return string.Empty;
            }

            return InlinePwStripRegex.Replace(args, string.Empty).Trim();
        }
    }
}
