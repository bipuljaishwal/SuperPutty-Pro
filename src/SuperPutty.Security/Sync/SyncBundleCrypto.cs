/*
 * Copyright (c) 2009 - 2023 Jim Radford https://www.jimradford.com/
 * Copyright (c) 2026 Bipul Jaishwal (SuperPutty Pro)
 * Licensed under the MIT License (see License.txt).
 */

using System;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Konscious.Security.Cryptography;
using SuperPutty.Core.Sync;

namespace SuperPutty.Security.Sync
{
    /// <summary>
    /// Zero-knowledge AES-256-GCM + Argon2id crypto layer for .spbundle.enc cloud sync bundles.
    /// Binds AAD to format + version + KDF so header tampering fails authentication immediately.
    /// </summary>
    public static class SyncBundleCrypto
    {
        public const int DefaultMemorySizeKb = 65536; // 64 MiB
        public const int DefaultIterations = 3;
        public const int DefaultParallelism = 4;

        private const int KeySizeBytes = 32;
        private const int SaltSizeBytes = 16;
        private const int NonceSizeBytes = 12;
        private const int TagSizeBytes = 16;
        private const int MaxAllowedMemoryKb = 524288; // 512 MiB cap against DoS headers

        private static readonly JsonSerializerOptions JsonOptions = new JsonSerializerOptions
        {
            WriteIndented = false,
            PropertyNamingPolicy = JsonNamingPolicy.CamelCase
        };

        private static readonly JsonSerializerOptions EnvelopeJsonOptions = new JsonSerializerOptions
        {
            WriteIndented = true,
            PropertyNamingPolicy = JsonNamingPolicy.CamelCase
        };

        public static byte[] Encrypt(
            SyncBundlePayload payload,
            string passphrase,
            string deviceId = "",
            int memorySizeKb = DefaultMemorySizeKb,
            int iterations = DefaultIterations,
            int parallelism = DefaultParallelism)
        {
            if (payload == null) throw new ArgumentNullException(nameof(payload));
            if (string.IsNullOrEmpty(passphrase))
                throw new ArgumentException("Sync passphrase must not be empty.", nameof(passphrase));

            ValidateKdfParameters(memorySizeKb, iterations, parallelism);

            byte[] salt = RandomNumberGenerator.GetBytes(SaltSizeBytes);
            byte[] nonce = RandomNumberGenerator.GetBytes(NonceSizeBytes);
            byte[] tag = new byte[TagSizeBytes];
            byte[] passphraseBytes = Encoding.UTF8.GetBytes(passphrase);
            byte[] plaintext = Encoding.UTF8.GetBytes(JsonSerializer.Serialize(payload, JsonOptions));
            byte[] ciphertext = new byte[plaintext.Length];
            byte[]? key = null;

            try
            {
                key = DeriveKey(passphraseBytes, salt, memorySizeKb, iterations, parallelism);
                byte[] aad = BuildAad(SyncBundleEnvelope.ExpectedFormat, SyncBundleEnvelope.CurrentVersion, SyncBundleEnvelope.ExpectedKdf);

                using var gcm = new AesGcm(key, TagSizeBytes);
                gcm.Encrypt(nonce, plaintext, ciphertext, tag, aad);

                var envelope = new SyncBundleEnvelope
                {
                    Format = SyncBundleEnvelope.ExpectedFormat,
                    Version = SyncBundleEnvelope.CurrentVersion,
                    Kdf = SyncBundleEnvelope.ExpectedKdf,
                    MemorySizeKb = memorySizeKb,
                    Iterations = iterations,
                    Parallelism = parallelism,
                    SaltBase64 = Convert.ToBase64String(salt),
                    NonceBase64 = Convert.ToBase64String(nonce),
                    CiphertextBase64 = Convert.ToBase64String(ciphertext),
                    TagBase64 = Convert.ToBase64String(tag),
                    DeviceId = deviceId ?? string.Empty,
                    CreatedUtc = DateTimeOffset.UtcNow
                };

                return Encoding.UTF8.GetBytes(JsonSerializer.Serialize(envelope, EnvelopeJsonOptions));
            }
            finally
            {
                CryptographicOperations.ZeroMemory(passphraseBytes);
                CryptographicOperations.ZeroMemory(plaintext);
                if (key != null) CryptographicOperations.ZeroMemory(key);
            }
        }

        public static SyncBundlePayload Decrypt(byte[] encryptedEnvelopeBytes, string passphrase)
        {
            if (encryptedEnvelopeBytes == null || encryptedEnvelopeBytes.Length == 0)
                throw new CryptographicException("Encrypted sync bundle is empty.");
            if (string.IsNullOrEmpty(passphrase))
                throw new ArgumentException("Sync passphrase must not be empty.", nameof(passphrase));

            SyncBundleEnvelope envelope;
            try
            {
                envelope = JsonSerializer.Deserialize<SyncBundleEnvelope>(encryptedEnvelopeBytes, EnvelopeJsonOptions)
                    ?? throw new CryptographicException("Invalid sync bundle envelope.");
            }
            catch (JsonException ex)
            {
                throw new CryptographicException("Corrupted sync bundle envelope JSON.", ex);
            }

            if (!string.Equals(envelope.Format, SyncBundleEnvelope.ExpectedFormat, StringComparison.Ordinal))
                throw new CryptographicException($"Unsupported sync bundle format: '{envelope.Format}'.");
            if (envelope.Version != SyncBundleEnvelope.CurrentVersion)
                throw new CryptographicException($"Unsupported sync bundle version: {envelope.Version}.");
            if (!string.Equals(envelope.Kdf, SyncBundleEnvelope.ExpectedKdf, StringComparison.Ordinal))
                throw new CryptographicException($"Unsupported sync bundle KDF: '{envelope.Kdf}'.");

            ValidateKdfParameters(envelope.MemorySizeKb, envelope.Iterations, envelope.Parallelism);

            byte[] salt = DecodeRequired(envelope.SaltBase64, SaltSizeBytes, "salt");
            byte[] nonce = DecodeRequired(envelope.NonceBase64, NonceSizeBytes, "nonce");
            byte[] tag = DecodeRequired(envelope.TagBase64, TagSizeBytes, "tag");
            byte[] ciphertext;
            try
            {
                ciphertext = Convert.FromBase64String(envelope.CiphertextBase64);
            }
            catch (FormatException ex)
            {
                throw new CryptographicException("Corrupted ciphertext encoding.", ex);
            }

            byte[] passphraseBytes = Encoding.UTF8.GetBytes(passphrase);
            byte[] plaintext = new byte[ciphertext.Length];
            byte[]? key = null;

            try
            {
                key = DeriveKey(passphraseBytes, salt, envelope.MemorySizeKb, envelope.Iterations, envelope.Parallelism);
                byte[] aad = BuildAad(envelope.Format, envelope.Version, envelope.Kdf);

                using var gcm = new AesGcm(key, TagSizeBytes);
                gcm.Decrypt(nonce, ciphertext, tag, plaintext, aad);

                SyncBundlePayload? payload = JsonSerializer.Deserialize<SyncBundlePayload>(plaintext, JsonOptions);
                return payload ?? throw new CryptographicException("Decrypted sync bundle payload was empty.");
            }
            catch (AuthenticationTagMismatchException ex)
            {
                throw new CryptographicException("Wrong sync passphrase or encrypted bundle has been tampered with.", ex);
            }
            finally
            {
                CryptographicOperations.ZeroMemory(passphraseBytes);
                CryptographicOperations.ZeroMemory(plaintext);
                if (key != null) CryptographicOperations.ZeroMemory(key);
            }
        }

        private static byte[] BuildAad(string format, int version, string kdf)
        {
            return Encoding.UTF8.GetBytes($"{format}:v{version}:{kdf}");
        }

        private static void ValidateKdfParameters(int memorySizeKb, int iterations, int parallelism)
        {
            if (memorySizeKb < 8192 || memorySizeKb > MaxAllowedMemoryKb)
                throw new CryptographicException($"Invalid Argon2id memory parameter: {memorySizeKb} KiB.");
            if (iterations < 1 || iterations > 20)
                throw new CryptographicException($"Invalid Argon2id iterations parameter: {iterations}.");
            if (parallelism < 1 || parallelism > 16)
                throw new CryptographicException($"Invalid Argon2id parallelism parameter: {parallelism}.");
        }

        private static byte[] DecodeRequired(string b64, int expectedLength, string field)
        {
            if (string.IsNullOrWhiteSpace(b64))
                throw new CryptographicException($"Missing sync bundle {field}.");
            byte[] bytes;
            try
            {
                bytes = Convert.FromBase64String(b64);
            }
            catch (FormatException ex)
            {
                throw new CryptographicException($"Invalid base64 encoding for sync bundle {field}.", ex);
            }
            if (bytes.Length != expectedLength)
                throw new CryptographicException($"Unexpected length for sync bundle {field}.");
            return bytes;
        }

        private static byte[] DeriveKey(byte[] passphraseBytes, byte[] salt, int memorySizeKb, int iterations, int parallelism)
        {
            using var argon2 = new Argon2id(passphraseBytes)
            {
                Salt = salt,
                MemorySize = memorySizeKb,
                Iterations = iterations,
                DegreeOfParallelism = parallelism
            };
            return argon2.GetBytes(KeySizeBytes);
        }
    }
}
