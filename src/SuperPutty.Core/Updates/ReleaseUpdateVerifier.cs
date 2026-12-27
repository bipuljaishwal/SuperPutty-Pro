/*
 * Copyright (c) 2009 - 2023 Jim Radford https://www.jimradford.com/
 * Copyright (c) 2026 Bipul Jaishwal (SuperPutty Pro)
 * Licensed under the MIT License (see License.txt).
 */

using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using SuperPutty.Core.Sftp;

namespace SuperPutty.Core.Updates
{
    public sealed record ReleaseAssetInfo(string Name, string DownloadUrl, long SizeBytes);

    public sealed record ReleaseMetadata(
        string TagName,
        string HtmlUrl,
        bool IsPrerelease,
        IReadOnlyList<ReleaseAssetInfo> Assets);

    public sealed record UpdateVerificationResult(
        bool Succeeded,
        string? VerifiedFilePath,
        string? ExpectedSha256,
        string? ActualSha256,
        string? ErrorMessage);

    /// <summary>
    /// Enforces HTTPS-only URLs and parses/verifies SHA256SUMS.txt release checksum files.
    /// </summary>
    public static class ReleaseUpdateVerifier
    {
        public const string ChecksumsFileName = "SHA256SUMS.txt";

        public static bool IsHttpsUrl(string? url, out Uri? uri)
        {
            uri = null;
            if (string.IsNullOrWhiteSpace(url))
            {
                return false;
            }

            if (!Uri.TryCreate(url.Trim(), UriKind.Absolute, out Uri? parsed))
            {
                return false;
            }

            if (!string.Equals(parsed.Scheme, Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase))
            {
                return false;
            }

            uri = parsed;
            return true;
        }

        /// <summary>
        /// Parses standard sha256sum / PowerShell checksum lines:
        ///   "&lt;64-hex&gt;  &lt;filename&gt;" or "&lt;64-hex&gt; *&lt;filename&gt;"
        /// </summary>
        public static IReadOnlyDictionary<string, string> ParseChecksums(string checksumText)
        {
            var map = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            if (string.IsNullOrWhiteSpace(checksumText))
            {
                return map;
            }

            string[] lines = checksumText.Replace("\r\n", "\n").Split('\n');
            foreach (string rawLine in lines)
            {
                string line = rawLine.Trim();
                if (string.IsNullOrEmpty(line) || line.StartsWith('#'))
                {
                    continue;
                }

                int spaceIdx = line.IndexOfAny(new[] { ' ', '\t' });
                if (spaceIdx <= 0)
                {
                    continue;
                }

                string hash = line.Substring(0, spaceIdx).Trim().ToLowerInvariant();
                if (hash.Length != 64 || !IsHexString(hash))
                {
                    continue;
                }

                string fileName = line.Substring(spaceIdx).Trim().TrimStart('*').Trim();
                fileName = Path.GetFileName(fileName);
                if (!string.IsNullOrEmpty(fileName))
                {
                    map[fileName] = hash;
                }
            }

            return map;
        }

        public static async Task<UpdateVerificationResult> VerifyFileAsync(
            string filePath,
            string assetFileName,
            string checksumsContent,
            CancellationToken cancellationToken = default)
        {
            IReadOnlyDictionary<string, string> map = ParseChecksums(checksumsContent);
            if (!map.TryGetValue(Path.GetFileName(assetFileName), out string? expectedHash))
            {
                return new UpdateVerificationResult(
                    false, null, null, null, $"Checksum entry not found for '{assetFileName}' in {ChecksumsFileName}.");
            }

            string actualHash = await IntegrityVerifier.ComputeSha256HexAsync(filePath, cancellationToken).ConfigureAwait(false);
            if (!IntegrityVerifier.ConstantTimeEqualsHex(expectedHash, actualHash))
            {
                return new UpdateVerificationResult(
                    false, null, expectedHash, actualHash, "SHA-256 verification failed: downloaded file hash does not match release checksum.");
            }

            return new UpdateVerificationResult(true, filePath, expectedHash, actualHash, null);
        }

        public static bool IsNewerVersion(string currentVersion, string latestTag)
        {
            string cleanLatest = (latestTag ?? string.Empty).Trim().TrimStart('v', 'V');
            string cleanCurrent = (currentVersion ?? string.Empty).Trim().TrimStart('v', 'V');
            if (Version.TryParse(cleanCurrent, out Version? curr) && Version.TryParse(cleanLatest, out Version? latest))
            {
                return latest > curr;
            }
            return false;
        }

        private static bool IsHexString(string value)
        {
            foreach (char c in value)
            {
                bool isHex = (c >= '0' && c <= '9') || (c >= 'a' && c <= 'f') || (c >= 'A' && c <= 'F');
                if (!isHex) return false;
            }
            return true;
        }
    }
}
