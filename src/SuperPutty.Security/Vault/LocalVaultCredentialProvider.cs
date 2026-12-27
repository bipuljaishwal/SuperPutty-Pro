/*
 * Copyright (c) 2009 - 2023 Jim Radford https://www.jimradford.com/
 * Copyright (c) 2026 Bipul Jaishwal (SuperPutty Pro)
 * Licensed under the MIT License (see License.txt).
 */

using System;
using System.Threading;
using System.Threading.Tasks;
using SuperPutty.Core.Abstractions;
using SuperPutty.Core.Models;

namespace SuperPutty.Security.Vault
{
    public sealed class LocalVaultCredentialProvider : ICredentialProvider, IDisposable
    {
        public const string DefaultProviderId = "local-vault";

        private readonly AesGcmArgon2Vault _vault;
        private readonly Func<IntPtr, CancellationToken, Task<byte[]?>>? _helloUnlockDelegate;
        private readonly Func<IntPtr, CancellationToken, Task<string?>>? _passphrasePromptDelegate;

        public LocalVaultCredentialProvider(
            AesGcmArgon2Vault vault,
            Func<IntPtr, CancellationToken, Task<byte[]?>>? helloUnlockDelegate = null,
            Func<IntPtr, CancellationToken, Task<string?>>? passphrasePromptDelegate = null)
        {
            _vault = vault ?? throw new ArgumentNullException(nameof(vault));
            _helloUnlockDelegate = helloUnlockDelegate;
            _passphrasePromptDelegate = passphrasePromptDelegate;
        }

        public string ProviderId => DefaultProviderId;
        public string DisplayName => "Local Encrypted Vault (AES-256-GCM + Argon2id)";
        public bool IsReadOnly => false;
        public bool IsUnlocked => _vault.IsUnlocked;

        public Task<bool> CheckAvailabilityAsync(CancellationToken cancellationToken = default)
        {
            return Task.FromResult(true);
        }

        public async Task<bool> UnlockAsync(IntPtr ownerWindowHandle, CancellationToken cancellationToken = default)
        {
            if (_vault.IsUnlocked)
            {
                return true;
            }

            if (_vault.VaultExists && _helloUnlockDelegate != null)
            {
                byte[]? helloKey = await _helloUnlockDelegate(ownerWindowHandle, cancellationToken).ConfigureAwait(false);
                if (helloKey != null)
                {
                    try
                    {
                        if (_vault.UnlockWithMasterKey(helloKey))
                        {
                            return true;
                        }
                    }
                    finally
                    {
                        System.Security.Cryptography.CryptographicOperations.ZeroMemory(helloKey);
                    }
                }
            }

            if (_passphrasePromptDelegate != null)
            {
                string? passphrase = await _passphrasePromptDelegate(ownerWindowHandle, cancellationToken).ConfigureAwait(false);
                if (!string.IsNullOrEmpty(passphrase))
                {
                    if (!_vault.VaultExists)
                    {
                        _vault.InitializeNew(passphrase);
                        return true;
                    }
                    return _vault.UnlockWithPassphrase(passphrase);
                }
            }

            return false;
        }

        public void Lock() => _vault.Lock();

        public Task<CredentialSecret?> GetSecretAsync(CredentialRequest request, CancellationToken cancellationToken = default)
        {
            if (request == null) throw new ArgumentNullException(nameof(request));
            return Task.FromResult(_vault.GetSecret(request.ReferenceId));
        }

        public Task SetSecretAsync(CredentialRequest request, ReadOnlyMemory<byte> secretUtf8, CancellationToken cancellationToken = default)
        {
            if (request == null) throw new ArgumentNullException(nameof(request));
            _vault.SetSecret(request.ReferenceId, request.Kind, secretUtf8.Span);
            return Task.CompletedTask;
        }

        public Task<bool> DeleteSecretAsync(string referenceId, CancellationToken cancellationToken = default)
        {
            return Task.FromResult(_vault.DeleteSecret(referenceId));
        }

        public void Dispose()
        {
            _vault.Dispose();
        }
    }
}
