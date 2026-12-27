/*
 * Copyright (c) 2009 - 2023 Jim Radford https://www.jimradford.com/
 * Copyright (c) 2026 Bipul Jaishwal (SuperPutty Pro)
 * Licensed under the MIT License (see License.txt).
 */

using System;
using System.Threading;
using System.Threading.Tasks;
using SuperPutty.Core.Models;

namespace SuperPutty.Core.Abstractions
{
    public interface ICredentialProvider
    {
        string ProviderId { get; }
        string DisplayName { get; }
        bool IsReadOnly { get; }
        bool IsUnlocked { get; }

        Task<bool> CheckAvailabilityAsync(CancellationToken cancellationToken = default);
        Task<bool> UnlockAsync(IntPtr ownerWindowHandle, CancellationToken cancellationToken = default);
        void Lock();

        Task<CredentialSecret?> GetSecretAsync(CredentialRequest request, CancellationToken cancellationToken = default);
        Task SetSecretAsync(CredentialRequest request, ReadOnlyMemory<byte> secretUtf8, CancellationToken cancellationToken = default);
        Task<bool> DeleteSecretAsync(string referenceId, CancellationToken cancellationToken = default);
    }
}
