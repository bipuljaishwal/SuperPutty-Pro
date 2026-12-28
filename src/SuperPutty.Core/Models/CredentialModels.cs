/*
 * Copyright (c) 2009 - 2023 Jim Radford https://www.jimradford.com/
 * Copyright (c) 2026 Bipul Jaishwal (SuperPutty Pro)
 * Licensed under the MIT License (see License.txt).
 */

using System;
using System.Security.Cryptography;
using System.Text;

namespace SuperPutty.Core.Models
{
    public enum CredentialKind
    {
        Password,
        Passphrase,
        PrivateKeyPath,
        ApiToken,
        PrivateKeyContent
    }

    public sealed record CredentialRequest(
        string ReferenceId,
        CredentialKind Kind,
        string? Host = null,
        string? Username = null);

    /// <summary>
    /// Holds a secret byte buffer and zeroes it deterministically on Dispose.
    /// Never exposes secret contents via ToString().
    /// </summary>
    public sealed class CredentialSecret : IDisposable
    {
        private byte[]? _buffer;
        private bool _disposed;

        public CredentialSecret(byte[] utf8Bytes, CredentialKind kind)
        {
            _buffer = utf8Bytes ?? throw new ArgumentNullException(nameof(utf8Bytes));
            Kind = kind;
        }

        public static CredentialSecret FromString(string value, CredentialKind kind)
        {
            if (value == null) throw new ArgumentNullException(nameof(value));
            return new CredentialSecret(Encoding.UTF8.GetBytes(value), kind);
        }

        public CredentialKind Kind { get; }

        public ReadOnlySpan<byte> AsSpan()
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            return _buffer;
        }

        public string CopyAsUtf8String()
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            return Encoding.UTF8.GetString(_buffer!);
        }

        public override string ToString() => "[REDACTED CredentialSecret]";

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            if (_buffer != null)
            {
                CryptographicOperations.ZeroMemory(_buffer);
                _buffer = null;
            }
        }
    }
}
