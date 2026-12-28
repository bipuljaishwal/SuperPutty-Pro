/*
 * Copyright (c) 2009 - 2023 Jim Radford https://www.jimradford.com/
 * Copyright (c) 2026 Bipul Jaishwal (SuperPutty Pro)
 * Licensed under the MIT License (see License.txt).
 */

using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Konscious.Security.Cryptography;
using SuperPutty.Core.Models;

namespace SuperPutty.Security.Vault
{
    public sealed class VaultFileModel
    {
        public int SchemaVersion { get; set; } = 1;
        public string Kdf { get; set; } = "Argon2id";
        public int MemorySizeKb { get; set; } = 65536; // 64 MiB
        public int Iterations { get; set; } = 3;
        public int DegreeOfParallelism { get; set; } = 4;
        public string SaltBase64 { get; set; } = string.Empty;
        public string KeyCheckNonceBase64 { get; set; } = string.Empty;
        public string KeyCheckCiphertextBase64 { get; set; } = string.Empty;
        public string KeyCheckTagBase64 { get; set; } = string.Empty;
        public Dictionary<string, VaultEntryRecord> Entries { get; set; } =
            new Dictionary<string, VaultEntryRecord>(StringComparer.OrdinalIgnoreCase);
    }

    public sealed class VaultEntryRecord
    {
        public string Kind { get; set; } = nameof(CredentialKind.Password);
        public string NonceBase64 { get; set; } = string.Empty;
        public string CiphertextBase64 { get; set; } = string.Empty;
        public string TagBase64 { get; set; } = string.Empty;
        public DateTimeOffset UpdatedUtc { get; set; } = DateTimeOffset.UtcNow;
    }

    public sealed record VaultEntrySummary(
        string ReferenceId,
        CredentialKind Kind,
        DateTimeOffset UpdatedUtc);

    /// <summary>
    /// Zero-trust local credential vault encrypted with AES-256-GCM and Argon2id key derivation.
    /// Every entry uses a unique 96-bit nonce, 128-bit authentication tag, and AAD bound to schemaVersion + entryId.
    /// </summary>
    public sealed class AesGcmArgon2Vault : IDisposable
    {
        private const int KeySizeBytes = 32;
        private const int NonceSizeBytes = 12;
        private const int TagSizeBytes = 16;
        private const int SaltSizeBytes = 16;
        private const string KeyCheckAad = "v1:__vault_key_check__";
        private static readonly byte[] KeyCheckPlaintext = Encoding.UTF8.GetBytes("SUPERPUTTY-PRO-VAULT-OK");

        private static readonly JsonSerializerOptions JsonOptions = new JsonSerializerOptions
        {
            WriteIndented = true,
            PropertyNamingPolicy = JsonNamingPolicy.CamelCase
        };

        private readonly string _vaultFilePath;
        private readonly object _sync = new object();
        private VaultFileModel? _vault;
        private byte[]? _masterKey;
        private bool _disposed;

        public AesGcmArgon2Vault(string vaultFilePath)
        {
            if (string.IsNullOrWhiteSpace(vaultFilePath))
                throw new ArgumentException("Vault file path must not be empty.", nameof(vaultFilePath));
            _vaultFilePath = vaultFilePath;
        }

        public string VaultFilePath => _vaultFilePath;
        public bool VaultExists => File.Exists(_vaultFilePath);

        public bool IsUnlocked
        {
            get
            {
                lock (_sync)
                {
                    return _masterKey != null && _vault != null;
                }
            }
        }

        public void InitializeNew(string masterPassphrase, int memorySizeKb = 65536, int iterations = 3, int parallelism = 4)
        {
            if (string.IsNullOrEmpty(masterPassphrase))
                throw new ArgumentException("Master passphrase must not be empty.", nameof(masterPassphrase));

            byte[] salt = RandomNumberGenerator.GetBytes(SaltSizeBytes);
            byte[] passphraseBytes = Encoding.UTF8.GetBytes(masterPassphrase);
            try
            {
                byte[] derivedKey = DeriveKey(passphraseBytes, salt, memorySizeKb, iterations, parallelism);
                var vault = CreateVaultModel(derivedKey, salt, memorySizeKb, iterations, parallelism);

                lock (_sync)
                {
                    ZeroKeyUnlocked();
                    _masterKey = derivedKey;
                    _vault = vault;
                    PersistUnlocked();
                }
            }
            finally
            {
                CryptographicOperations.ZeroMemory(passphraseBytes);
            }
        }

        public bool UnlockWithPassphrase(string masterPassphrase)
        {
            if (string.IsNullOrEmpty(masterPassphrase) || !File.Exists(_vaultFilePath))
            {
                return false;
            }

            VaultFileModel? loaded = LoadVaultFile();
            if (loaded == null)
            {
                return false;
            }

            byte[] salt = Convert.FromBase64String(loaded.SaltBase64);
            byte[] passphraseBytes = Encoding.UTF8.GetBytes(masterPassphrase);
            byte[]? candidateKey = null;

            try
            {
                candidateKey = DeriveKey(
                    passphraseBytes,
                    salt,
                    loaded.MemorySizeKb,
                    loaded.Iterations,
                    loaded.DegreeOfParallelism);

                if (!VerifyKeyCheck(loaded, candidateKey))
                {
                    CryptographicOperations.ZeroMemory(candidateKey);
                    return false;
                }

                lock (_sync)
                {
                    ZeroKeyUnlocked();
                    _masterKey = candidateKey;
                    candidateKey = null;
                    _vault = loaded;
                }

                return true;
            }
            catch (CryptographicException)
            {
                if (candidateKey != null) CryptographicOperations.ZeroMemory(candidateKey);
                return false;
            }
            finally
            {
                CryptographicOperations.ZeroMemory(passphraseBytes);
            }
        }

        /// <summary>
        /// Unlocks the vault directly with a previously derived 32-byte master key
        /// (e.g., released by Windows Hello + DPAPI quick-unlock).
        /// </summary>
        public bool UnlockWithMasterKey(ReadOnlySpan<byte> masterKeyBytes)
        {
            if (masterKeyBytes.Length != KeySizeBytes || !File.Exists(_vaultFilePath))
            {
                return false;
            }

            VaultFileModel? loaded = LoadVaultFile();
            if (loaded == null)
            {
                return false;
            }

            byte[] keyCopy = masterKeyBytes.ToArray();
            if (!VerifyKeyCheck(loaded, keyCopy))
            {
                CryptographicOperations.ZeroMemory(keyCopy);
                return false;
            }

            lock (_sync)
            {
                ZeroKeyUnlocked();
                _masterKey = keyCopy;
                _vault = loaded;
            }
            return true;
        }

        /// <summary>
        /// Exports a copy of the active master key so the Windows Hello + DPAPI helper can seal it.
        /// Caller is responsible for zeroing the returned buffer immediately after sealing.
        /// </summary>
        public byte[] ExportMasterKeyCopy()
        {
            lock (_sync)
            {
                EnsureUnlocked();
                byte[] copy = new byte[KeySizeBytes];
                Buffer.BlockCopy(_masterKey!, 0, copy, 0, KeySizeBytes);
                return copy;
            }
        }

        public void SetSecret(string referenceId, CredentialKind kind, ReadOnlySpan<byte> secretUtf8)
        {
            if (string.IsNullOrWhiteSpace(referenceId))
                throw new ArgumentException("Reference ID must not be empty.", nameof(referenceId));

            lock (_sync)
            {
                EnsureUnlocked();

                byte[] nonce = RandomNumberGenerator.GetBytes(NonceSizeBytes);
                byte[] ciphertext = new byte[secretUtf8.Length];
                byte[] tag = new byte[TagSizeBytes];
                byte[] aad = BuildEntryAad(_vault!.SchemaVersion, referenceId);

                using (var aesGcm = new AesGcm(_masterKey!, TagSizeBytes))
                {
                    aesGcm.Encrypt(nonce, secretUtf8, ciphertext, tag, aad);
                }

                _vault.Entries[referenceId] = new VaultEntryRecord
                {
                    Kind = kind.ToString(),
                    NonceBase64 = Convert.ToBase64String(nonce),
                    CiphertextBase64 = Convert.ToBase64String(ciphertext),
                    TagBase64 = Convert.ToBase64String(tag),
                    UpdatedUtc = DateTimeOffset.UtcNow
                };

                PersistUnlocked();
            }
        }

        public CredentialSecret? GetSecret(string referenceId)
        {
            if (string.IsNullOrWhiteSpace(referenceId))
            {
                return null;
            }

            lock (_sync)
            {
                EnsureUnlocked();

                if (!_vault!.Entries.TryGetValue(referenceId, out VaultEntryRecord? entry))
                {
                    return null;
                }

                byte[] nonce = Convert.FromBase64String(entry.NonceBase64);
                byte[] ciphertext = Convert.FromBase64String(entry.CiphertextBase64);
                byte[] tag = Convert.FromBase64String(entry.TagBase64);
                byte[] plaintext = new byte[ciphertext.Length];
                byte[] aad = BuildEntryAad(_vault.SchemaVersion, referenceId);

                try
                {
                    using (var aesGcm = new AesGcm(_masterKey!, TagSizeBytes))
                    {
                        aesGcm.Decrypt(nonce, ciphertext, tag, plaintext, aad);
                    }
                }
                catch
                {
                    CryptographicOperations.ZeroMemory(plaintext);
                    throw;
                }

                CredentialKind kind = Enum.TryParse(entry.Kind, ignoreCase: true, out CredentialKind parsed)
                    ? parsed
                    : CredentialKind.Password;

                return new CredentialSecret(plaintext, kind);
            }
        }

        public bool DeleteSecret(string referenceId)
        {
            if (string.IsNullOrWhiteSpace(referenceId))
            {
                return false;
            }

            lock (_sync)
            {
                EnsureUnlocked();
                bool removed = _vault!.Entries.Remove(referenceId);
                if (removed)
                {
                    PersistUnlocked();
                }
                return removed;
            }
        }

        /// <summary>
        /// Lists stored vault entry metadata (ID, kind, last updated) without decrypting secrets.
        /// </summary>
        public IReadOnlyList<VaultEntrySummary> ListEntries()
        {
            lock (_sync)
            {
                EnsureUnlocked();
                var list = new List<VaultEntrySummary>(_vault!.Entries.Count);
                foreach (var kvp in _vault.Entries)
                {
                    CredentialKind kind = Enum.TryParse(kvp.Value.Kind, ignoreCase: true, out CredentialKind parsed)
                        ? parsed
                        : CredentialKind.Password;
                    list.Add(new VaultEntrySummary(kvp.Key, kind, kvp.Value.UpdatedUtc));
                }
                list.Sort((a, b) => string.Compare(a.ReferenceId, b.ReferenceId, StringComparison.OrdinalIgnoreCase));
                return list;
            }
        }

        /// <summary>
        /// Decrypts a stored secret as a UTF-8 string and zeroes the temporary byte buffer immediately.
        /// </summary>
        public string? GetSecretString(string referenceId)
        {
            using CredentialSecret? secret = GetSecret(referenceId);
            if (secret == null)
            {
                return null;
            }
            return secret.CopyAsUtf8String();
        }

        /// <summary>
        /// Stores raw private key file bytes (.ppk, .pem, OpenSSH) encrypted directly inside the vault.
        /// </summary>
        public void StorePrivateKeyBytes(string referenceId, ReadOnlySpan<byte> privateKeyBytes)
        {
            SetSecret(referenceId, CredentialKind.PrivateKeyContent, privateKeyBytes);
        }

        /// <summary>
        /// Decrypts a stored private key blob as a disposable CredentialSecret (zeroes buffer on Dispose).
        /// </summary>
        public CredentialSecret? GetPrivateKeyBytes(string referenceId)
        {
            CredentialSecret? secret = GetSecret(referenceId);
            return secret;
        }

        /// <summary>
        /// Re-encrypts every vault entry under a new Argon2id-derived Master Passphrase atomically.
        /// </summary>
        public bool ChangeMasterPassphrase(string currentPassphrase, string newPassphrase)
        {
            if (string.IsNullOrEmpty(currentPassphrase) || string.IsNullOrEmpty(newPassphrase))
            {
                return false;
            }

            if (!UnlockWithPassphrase(currentPassphrase))
            {
                return false;
            }

            lock (_sync)
            {
                EnsureUnlocked();
                var oldVault = _vault!;
                var decryptedEntries = new List<(string RefId, CredentialKind Kind, byte[] Plaintext, DateTimeOffset UpdatedUtc)>();

                try
                {
                    foreach (var kvp in oldVault.Entries)
                    {
                        using CredentialSecret? secret = GetSecret(kvp.Key);
                        if (secret == null) continue;
                        decryptedEntries.Add((kvp.Key, secret.Kind, secret.AsSpan().ToArray(), kvp.Value.UpdatedUtc));
                    }

                    byte[] newSalt = RandomNumberGenerator.GetBytes(SaltSizeBytes);
                    byte[] newPassBytes = Encoding.UTF8.GetBytes(newPassphrase);
                    byte[] newKey;
                    try
                    {
                        newKey = DeriveKey(newPassBytes, newSalt, oldVault.MemorySizeKb, oldVault.Iterations, oldVault.DegreeOfParallelism);
                    }
                    finally
                    {
                        CryptographicOperations.ZeroMemory(newPassBytes);
                    }

                    VaultFileModel newVault = CreateVaultModel(newKey, newSalt, oldVault.MemorySizeKb, oldVault.Iterations, oldVault.DegreeOfParallelism);
                    foreach (var item in decryptedEntries)
                    {
                        byte[] nonce = RandomNumberGenerator.GetBytes(NonceSizeBytes);
                        byte[] ciphertext = new byte[item.Plaintext.Length];
                        byte[] tag = new byte[TagSizeBytes];
                        byte[] aad = BuildEntryAad(newVault.SchemaVersion, item.RefId);
                        using var aes = new AesGcm(newKey, TagSizeBytes);
                        aes.Encrypt(nonce, item.Plaintext, ciphertext, tag, aad);

                        newVault.Entries[item.RefId] = new VaultEntryRecord
                        {
                            Kind = item.Kind.ToString(),
                            NonceBase64 = Convert.ToBase64String(nonce),
                            CiphertextBase64 = Convert.ToBase64String(ciphertext),
                            TagBase64 = Convert.ToBase64String(tag),
                            UpdatedUtc = item.UpdatedUtc
                        };
                    }

                    ZeroKeyUnlocked();
                    _masterKey = newKey;
                    _vault = newVault;
                    PersistUnlocked();
                    return true;
                }
                finally
                {
                    foreach (var item in decryptedEntries)
                    {
                        CryptographicOperations.ZeroMemory(item.Plaintext);
                    }
                }
            }
        }

        public void ExportBackupCopy(string destinationPath)
        {
            if (string.IsNullOrWhiteSpace(destinationPath))
                throw new ArgumentException("Backup destination path is required.", nameof(destinationPath));
            if (!File.Exists(_vaultFilePath))
                throw new FileNotFoundException("Vault file does not exist yet.", _vaultFilePath);

            string? dir = Path.GetDirectoryName(destinationPath);
            if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir)) Directory.CreateDirectory(dir);
            File.Copy(_vaultFilePath, destinationPath, overwrite: true);
        }

        public void Lock()
        {
            lock (_sync)
            {
                ZeroKeyUnlocked();
                _vault = null;
            }
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            Lock();
        }

        private void EnsureUnlocked()
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            if (_masterKey == null || _vault == null)
            {
                throw new InvalidOperationException("Credential vault is locked.");
            }
        }

        private void ZeroKeyUnlocked()
        {
            if (_masterKey != null)
            {
                CryptographicOperations.ZeroMemory(_masterKey);
                _masterKey = null;
            }
        }

        private VaultFileModel? LoadVaultFile()
        {
            string json = File.ReadAllText(_vaultFilePath);
            return JsonSerializer.Deserialize<VaultFileModel>(json, JsonOptions);
        }

        private void PersistUnlocked()
        {
            string? dir = Path.GetDirectoryName(_vaultFilePath);
            if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir))
            {
                Directory.CreateDirectory(dir);
            }

            string json = JsonSerializer.Serialize(_vault, JsonOptions);
            string tempPath = _vaultFilePath + "." + Guid.NewGuid().ToString("N") + ".tmp";
            File.WriteAllText(tempPath, json);

            if (File.Exists(_vaultFilePath))
            {
                File.Replace(tempPath, _vaultFilePath, _vaultFilePath + ".bak", ignoreMetadataErrors: true);
            }
            else
            {
                File.Move(tempPath, _vaultFilePath);
            }
        }

        private static VaultFileModel CreateVaultModel(byte[] key, byte[] salt, int memorySizeKb, int iterations, int parallelism)
        {
            byte[] nonce = RandomNumberGenerator.GetBytes(NonceSizeBytes);
            byte[] ciphertext = new byte[KeyCheckPlaintext.Length];
            byte[] tag = new byte[TagSizeBytes];

            using (var aesGcm = new AesGcm(key, TagSizeBytes))
            {
                aesGcm.Encrypt(nonce, KeyCheckPlaintext, ciphertext, tag, Encoding.UTF8.GetBytes(KeyCheckAad));
            }

            return new VaultFileModel
            {
                SchemaVersion = 1,
                Kdf = "Argon2id",
                MemorySizeKb = memorySizeKb,
                Iterations = iterations,
                DegreeOfParallelism = parallelism,
                SaltBase64 = Convert.ToBase64String(salt),
                KeyCheckNonceBase64 = Convert.ToBase64String(nonce),
                KeyCheckCiphertextBase64 = Convert.ToBase64String(ciphertext),
                KeyCheckTagBase64 = Convert.ToBase64String(tag)
            };
        }

        private static bool VerifyKeyCheck(VaultFileModel vault, byte[] key)
        {
            try
            {
                byte[] nonce = Convert.FromBase64String(vault.KeyCheckNonceBase64);
                byte[] ciphertext = Convert.FromBase64String(vault.KeyCheckCiphertextBase64);
                byte[] tag = Convert.FromBase64String(vault.KeyCheckTagBase64);
                byte[] plaintext = new byte[ciphertext.Length];

                using (var aesGcm = new AesGcm(key, TagSizeBytes))
                {
                    aesGcm.Decrypt(nonce, ciphertext, tag, plaintext, Encoding.UTF8.GetBytes(KeyCheckAad));
                }

                return CryptographicOperations.FixedTimeEquals(plaintext, KeyCheckPlaintext);
            }
            catch (CryptographicException)
            {
                return false;
            }
        }

        private static byte[] DeriveKey(byte[] passphraseUtf8, byte[] salt, int memorySizeKb, int iterations, int parallelism)
        {
            using var argon2 = new Argon2id(passphraseUtf8)
            {
                Salt = salt,
                DegreeOfParallelism = Math.Max(1, parallelism),
                MemorySize = Math.Max(8192, memorySizeKb),
                Iterations = Math.Max(1, iterations)
            };
            return argon2.GetBytes(KeySizeBytes);
        }

        private static byte[] BuildEntryAad(int schemaVersion, string referenceId)
        {
            return Encoding.UTF8.GetBytes($"v{schemaVersion}:{referenceId}");
        }
    }
}
