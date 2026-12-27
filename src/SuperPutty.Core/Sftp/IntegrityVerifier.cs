/*
 * Copyright (c) 2009 - 2023 Jim Radford https://www.jimradford.com/
 * Copyright (c) 2026 Bipul Jaishwal (SuperPutty Pro)
 * Licensed under the MIT License (see License.txt).
 */

using System;
using System.IO;
using System.Security.Cryptography;
using System.Threading;
using System.Threading.Tasks;

namespace SuperPutty.Core.Sftp
{
    public static class IntegrityVerifier
    {
        public static async Task<string> ComputeSha256HexAsync(string filePath, CancellationToken cancellationToken = default)
        {
            if (string.IsNullOrWhiteSpace(filePath))
                throw new ArgumentException("File path must not be empty.", nameof(filePath));

            await using var stream = new FileStream(filePath, FileMode.Open, FileAccess.Read, FileShare.Read, 81920, useAsync: true);
            byte[] hash = await SHA256.HashDataAsync(stream, cancellationToken).ConfigureAwait(false);
            return Convert.ToHexString(hash).ToLowerInvariant();
        }

        public static string ComputeSha256Hex(Stream stream)
        {
            if (stream == null) throw new ArgumentNullException(nameof(stream));
            byte[] hash = SHA256.HashData(stream);
            return Convert.ToHexString(hash).ToLowerInvariant();
        }

        public static bool ConstantTimeEqualsHex(string hexA, string hexB)
        {
            if (string.IsNullOrWhiteSpace(hexA) || string.IsNullOrWhiteSpace(hexB))
            {
                return false;
            }

            try
            {
                byte[] a = Convert.FromHexString(hexA.Trim());
                byte[] b = Convert.FromHexString(hexB.Trim());
                return CryptographicOperations.FixedTimeEquals(a, b);
            }
            catch (FormatException)
            {
                return false;
            }
        }
    }
}
