/*
 * Copyright (c) 2009 - 2023 Jim Radford https://www.jimradford.com/
 * Copyright (c) 2026 Bipul Jaishwal (SuperPutty Pro)
 * Licensed under the MIT License (see License.txt).
 */

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using SuperPutty.Core.Abstractions;
using SuperPutty.Core.Models;

namespace SuperPutty.Security.Providers
{
    /// <summary>
    /// Base class for read-only external secret-manager CLI adapters.
    /// Passes arguments exclusively via ProcessStartInfo.ArgumentList (never shell strings)
    /// and returns disposable zeroable CredentialSecret buffers.
    /// </summary>
    public abstract class ExternalCliCredentialProviderBase : ICredentialProvider
    {
        protected ExternalCliCredentialProviderBase(string executableName, TimeSpan? commandTimeout = null)
        {
            ExecutableName = executableName;
            CommandTimeout = commandTimeout ?? TimeSpan.FromSeconds(15);
        }

        public string ExecutableName { get; }
        public TimeSpan CommandTimeout { get; }

        public abstract string ProviderId { get; }
        public abstract string DisplayName { get; }
        public bool IsReadOnly => true;
        public virtual bool IsUnlocked => true;

        protected abstract IReadOnlyList<string> BuildLookupArguments(CredentialRequest request);

        public Task<bool> CheckAvailabilityAsync(CancellationToken cancellationToken = default)
        {
            string? resolved = FindOnPath(ExecutableName);
            return Task.FromResult(resolved != null);
        }

        public Task<bool> UnlockAsync(IntPtr ownerWindowHandle, CancellationToken cancellationToken = default)
        {
            return CheckAvailabilityAsync(cancellationToken);
        }

        public virtual void Lock()
        {
        }

        public async Task<CredentialSecret?> GetSecretAsync(CredentialRequest request, CancellationToken cancellationToken = default)
        {
            if (request == null) throw new ArgumentNullException(nameof(request));
            if (string.IsNullOrWhiteSpace(request.ReferenceId)) return null;

            string? exePath = FindOnPath(ExecutableName);
            if (exePath == null)
            {
                return null;
            }

            IReadOnlyList<string> args = BuildLookupArguments(request);
            var psi = new ProcessStartInfo
            {
                FileName = exePath,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false,
                CreateNoWindow = true,
                StandardOutputEncoding = Encoding.UTF8
            };
            foreach (string arg in args)
            {
                psi.ArgumentList.Add(arg);
            }

            using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            timeoutCts.CancelAfter(CommandTimeout);

            using var proc = new Process { StartInfo = psi };
            proc.Start();

            string output = await proc.StandardOutput.ReadToEndAsync(timeoutCts.Token).ConfigureAwait(false);
            await proc.WaitForExitAsync(timeoutCts.Token).ConfigureAwait(false);

            if (proc.ExitCode != 0)
            {
                return null;
            }

            string trimmed = output.TrimEnd('\r', '\n');
            return CredentialSecret.FromString(trimmed, request.Kind);
        }

        public Task SetSecretAsync(CredentialRequest request, ReadOnlyMemory<byte> secretUtf8, CancellationToken cancellationToken = default)
        {
            throw new NotSupportedException($"{DisplayName} is a read-only external provider.");
        }

        public Task<bool> DeleteSecretAsync(string referenceId, CancellationToken cancellationToken = default)
        {
            throw new NotSupportedException($"{DisplayName} is a read-only external provider.");
        }

        protected static string? FindOnPath(string exeName)
        {
            if (File.Exists(exeName))
            {
                return exeName;
            }

            string? pathEnv = Environment.GetEnvironmentVariable("PATH");
            if (string.IsNullOrEmpty(pathEnv))
            {
                return null;
            }

            foreach (string dir in pathEnv.Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries))
            {
                string candidate = Path.Combine(dir.Trim(), exeName);
                if (File.Exists(candidate))
                {
                    return candidate;
                }
                if (!exeName.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) && File.Exists(candidate + ".exe"))
                {
                    return candidate + ".exe";
                }
            }
            return null;
        }
    }

    public sealed class KeePassXcProvider : ExternalCliCredentialProviderBase
    {
        private readonly string _databasePath;

        public KeePassXcProvider(string databasePath, string executableName = "keepassxc-cli")
            : base(executableName)
        {
            _databasePath = databasePath;
        }

        public override string ProviderId => "keepassxc-cli";
        public override string DisplayName => "KeePassXC CLI";

        protected override IReadOnlyList<string> BuildLookupArguments(CredentialRequest request)
        {
            return new[] { "show", "-q", "-a", "Password", _databasePath, request.ReferenceId };
        }
    }

    public sealed class BitwardenProvider : ExternalCliCredentialProviderBase
    {
        public BitwardenProvider(string executableName = "bw") : base(executableName) { }
        public override string ProviderId => "bitwarden-cli";
        public override string DisplayName => "Bitwarden CLI";

        protected override IReadOnlyList<string> BuildLookupArguments(CredentialRequest request)
        {
            return new[] { "get", "password", request.ReferenceId };
        }
    }

    public sealed class OnePasswordProvider : ExternalCliCredentialProviderBase
    {
        public OnePasswordProvider(string executableName = "op") : base(executableName) { }
        public override string ProviderId => "1password-cli";
        public override string DisplayName => "1Password CLI";

        protected override IReadOnlyList<string> BuildLookupArguments(CredentialRequest request)
        {
            // ReferenceId expected as op://vault/item/field
            return new[] { "read", request.ReferenceId };
        }
    }

    public sealed class HashiCorpVaultProvider : ExternalCliCredentialProviderBase
    {
        public HashiCorpVaultProvider(string executableName = "vault") : base(executableName) { }
        public override string ProviderId => "hashicorp-vault";
        public override string DisplayName => "HashiCorp Vault CLI";

        protected override IReadOnlyList<string> BuildLookupArguments(CredentialRequest request)
        {
            // ReferenceId expected as secret/path#field or secret/path
            int hashIdx = request.ReferenceId.IndexOf('#');
            string path = hashIdx >= 0 ? request.ReferenceId.Substring(0, hashIdx) : request.ReferenceId;
            string field = hashIdx >= 0 ? request.ReferenceId.Substring(hashIdx + 1) : "password";
            return new[] { "kv", "get", $"-field={field}", path };
        }
    }
}
