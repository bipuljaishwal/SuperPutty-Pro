/*
 * Copyright (c) 2009 - 2023 Jim Radford https://www.jimradford.com/
 * Copyright (c) 2026 Bipul Jaishwal (SuperPutty Pro)
 * Licensed under the MIT License (see License.txt).
 */

using System;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Windows.Security.Credentials.UI;

namespace SuperPutty.Windows.Hello
{
    /// <summary>
    /// Seals and releases the local vault master key using Windows DPAPI (CurrentUser)
    /// gated by Windows Hello biometric/PIN verification via UserConsentVerifierInterop.
    /// </summary>
    public sealed class WindowsHelloVaultUnlock
    {
        private static readonly byte[] Entropy = Encoding.UTF8.GetBytes("SuperPuttyPro.Vault.HelloDPAPI.v1");
        private readonly string _sealedKeyFilePath;

        public WindowsHelloVaultUnlock(string sealedKeyFilePath)
        {
            if (string.IsNullOrWhiteSpace(sealedKeyFilePath))
                throw new ArgumentException("Sealed key file path must not be empty.", nameof(sealedKeyFilePath));
            _sealedKeyFilePath = sealedKeyFilePath;
        }

        public bool HasSealedKey => File.Exists(_sealedKeyFilePath);

        public async Task<bool> IsWindowsHelloAvailableAsync()
        {
            try
            {
                UserConsentVerifierAvailability availability = await UserConsentVerifier.CheckAvailabilityAsync();
                return availability == UserConsentVerifierAvailability.Available;
            }
            catch
            {
                return false;
            }
        }

        public void SealMasterKey(ReadOnlySpan<byte> masterKeyBytes)
        {
            byte[] keyCopy = masterKeyBytes.ToArray();
            try
            {
                byte[] protectedBytes = ProtectedData.Protect(keyCopy, Entropy, DataProtectionScope.CurrentUser);
                string? dir = Path.GetDirectoryName(_sealedKeyFilePath);
                if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir))
                {
                    Directory.CreateDirectory(dir);
                }
                File.WriteAllBytes(_sealedKeyFilePath, protectedBytes);
            }
            finally
            {
                CryptographicOperations.ZeroMemory(keyCopy);
            }
        }

        public async Task<byte[]?> TryUnsealWithHelloAsync(
            IntPtr ownerWindowHandle,
            string promptMessage = "Verify your identity to unlock the SuperPutty Pro credential vault.",
            CancellationToken cancellationToken = default)
        {
            cancellationToken.ThrowIfCancellationRequested();

            if (!HasSealedKey || !await IsWindowsHelloAvailableAsync().ConfigureAwait(false))
            {
                return null;
            }

            UserConsentVerificationResult verification =
                await UserConsentVerifierInterop.RequestVerificationForWindowAsync(ownerWindowHandle, promptMessage);

            if (verification != UserConsentVerificationResult.Verified)
            {
                return null;
            }

            byte[] protectedBytes = await File.ReadAllBytesAsync(_sealedKeyFilePath, cancellationToken).ConfigureAwait(false);
            return ProtectedData.Unprotect(protectedBytes, Entropy, DataProtectionScope.CurrentUser);
        }

        public void ClearSealedKey()
        {
            if (File.Exists(_sealedKeyFilePath))
            {
                File.Delete(_sealedKeyFilePath);
            }
        }
    }
}
