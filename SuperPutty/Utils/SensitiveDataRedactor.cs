/*
 * Copyright (c) 2009 - 2023 Jim Radford https://www.jimradford.com/
 * Copyright (c) 2026 Bipul Jaishwal (SuperPutty Pro)
 * Permission is hereby granted, free of charge, to any person obtaining a copy
 * of this software and associated documentation files (the "Software"), to deal
 * in the Software without restriction, including without limitation the rights
 * to use, copy, modify, merge, publish, distribute, sublicense, and/or sell
 * copies of the Software, and to permit persons to whom the Software is
 * furnished to do so, subject to the following conditions:
 *
 * The above copyright notice and this permission notice shall be included in
 * all copies or substantial portions of the Software.
 *
 * THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR
 * IMPLIED, INCLUDING BUT NOT LIMITED TO THE WARRANTIES OF MERCHANTABILITY,
 * FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT. IN NO EVENT SHALL THE
 * AUTHORS OR COPYRIGHT HOLDERS BE LIABLE FOR ANY CLAIM, DAMAGES OR OTHER
 * LIABILITY, WHETHER IN AN ACTION OF CONTRACT, TORT OR OTHERWISE, ARISING FROM,
 * OUT OF OR IN CONNECTION WITH THE SOFTWARE OR THE USE OR OTHER DEALINGS IN
 * THE SOFTWARE.
 */

using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;

namespace SuperPutty.Utils
{
    /// <summary>
    /// Redacts passwords, passphrases, tokens, and credentialed URLs from logs,
    /// command lines, and crash reports.
    /// </summary>
    public static class SensitiveDataRedactor
    {
        public const string RedactedValue = "[REDACTED]";

        private static readonly TimeSpan RegexTimeout = TimeSpan.FromMilliseconds(250);

        // Matches -pw <val>, -pw=<val>, -pw:<val>, -pw "<val>", --password <val>, --passphrase <val>
        private static readonly Regex CliSecretFlagRegex = new Regex(
            @"(?<=^|\s)(-(?:pw|pwfile|password|passphrase)|--(?:password|passphrase))(?:([=:\s]+)(?:""[^""]*""|'[^']*'|[^\s""']+))",
            RegexOptions.IgnoreCase | RegexOptions.Compiled,
            RegexTimeout);

        // Matches password=..., passphrase=..., pwd=..., secret=..., token=..., api_key=...
        private static readonly Regex KeyValueSecretRegex = new Regex(
            @"\b(password|passphrase|passwd|pwd|secret|token|api[_-]?key)\s*([=:])\s*(?:""[^""]*""|'[^']*'|[^\s;,&""']+)",
            RegexOptions.IgnoreCase | RegexOptions.Compiled,
            RegexTimeout);

        // Matches scheme://user:password@host
        private static readonly Regex UriUserInfoSecretRegex = new Regex(
            @"([a-z][a-z0-9+.\-]*://[^:@/\s]+):([^@/\s]+)@",
            RegexOptions.IgnoreCase | RegexOptions.Compiled,
            RegexTimeout);

        private static readonly HashSet<string> SensitiveSettingNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "Password",
            "Passphrase",
            "Pwd",
            "Secret",
            "Token",
            "ApiKey",
            "CommandBarHistory"
        };

        /// <summary>
        /// Redacts known secret patterns from free-form text, command lines, or exception strings.
        /// </summary>
        public static string Redact(string input)
        {
            if (string.IsNullOrEmpty(input))
            {
                return input;
            }

            try
            {
                string result = UriUserInfoSecretRegex.Replace(input, "$1:" + RedactedValue + "@");
                result = CliSecretFlagRegex.Replace(result, "$1$2" + RedactedValue);
                result = KeyValueSecretRegex.Replace(result, "$1$2" + RedactedValue);
                return result;
            }
            catch (RegexMatchTimeoutException)
            {
                return "[REDACTED:TIMEOUT]";
            }
        }

        /// <summary>
        /// Formats command-line arguments safely for logging, masking values following secret flags
        /// and any embedded secret patterns.
        /// </summary>
        public static string RedactArgs(string[] args)
        {
            if (args == null || args.Length == 0)
            {
                return string.Empty;
            }

            var safeArgs = new string[args.Length];
            bool redactNext = false;

            for (int i = 0; i < args.Length; i++)
            {
                string current = args[i] ?? string.Empty;
                if (redactNext)
                {
                    safeArgs[i] = RedactedValue;
                    redactNext = false;
                    continue;
                }

                if (IsSecretFlag(current))
                {
                    safeArgs[i] = current;
                    redactNext = true;
                }
                else
                {
                    safeArgs[i] = Redact(current);
                }
            }

            return string.Join(" ", safeArgs);
        }

        /// <summary>
        /// Returns true if the setting name represents a potentially sensitive value
        /// that should not be logged verbatim.
        /// </summary>
        public static bool IsSensitiveSettingName(string settingName)
        {
            if (string.IsNullOrWhiteSpace(settingName))
            {
                return false;
            }

            if (SensitiveSettingNames.Contains(settingName))
            {
                return true;
            }

            return settingName.IndexOf("password", StringComparison.OrdinalIgnoreCase) >= 0
                || settingName.IndexOf("passphrase", StringComparison.OrdinalIgnoreCase) >= 0
                || settingName.IndexOf("secret", StringComparison.OrdinalIgnoreCase) >= 0
                || settingName.IndexOf("token", StringComparison.OrdinalIgnoreCase) >= 0;
        }

        private static bool IsSecretFlag(string arg)
        {
            return string.Equals(arg, "-pw", StringComparison.OrdinalIgnoreCase)
                || string.Equals(arg, "-pwfile", StringComparison.OrdinalIgnoreCase)
                || string.Equals(arg, "-password", StringComparison.OrdinalIgnoreCase)
                || string.Equals(arg, "--password", StringComparison.OrdinalIgnoreCase)
                || string.Equals(arg, "-passphrase", StringComparison.OrdinalIgnoreCase)
                || string.Equals(arg, "--passphrase", StringComparison.OrdinalIgnoreCase);
        }
    }
}
