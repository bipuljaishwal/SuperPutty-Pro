/*
 * Copyright (c) 2009 - 2023 Jim Radford https://www.jimradford.com/
 * Copyright (c) 2026 Bipul Jaishwal (SuperPutty Pro)
 * Licensed under the MIT License (see License.txt).
 */

using System;
using System.Diagnostics;
using System.IO;
using System.Security.AccessControl;
using System.Security.Cryptography;
using System.Security.Principal;
using System.Threading.Tasks;

namespace SuperPutty.Windows.Vault
{
    /// <summary>
    /// Materializes an encrypted private key safely when an external process requires it:
    /// - Prefer pure in-memory bytes for SSH.NET (zero disk I/O).
    /// - Prefer `ssh-add -` stdin pipe for Windows OpenSSH Agent.
    /// - Only as a fallback, creates a current-user-ACL-only temporary file that overwrites
    ///   its bytes with zeros before deletion on Dispose().
    /// </summary>
    public sealed class VaultTempKeyHandle : IDisposable
    {
        public string FilePath { get; }
        private bool _disposed;

        public VaultTempKeyHandle(string filePath)
        {
            FilePath = filePath;
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            VaultKeyMaterializer.SecureDeleteTempFile(FilePath);
        }
    }

    public static class VaultKeyMaterializer
    {
        public static string GetTempKeyDirectory()
        {
            return Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "SuperPuttyPro",
                "tmp");
        }

        /// <summary>
        /// Pipes an OpenSSH private key directly into the running Windows OpenSSH Agent via `ssh-add -`
        /// so no plaintext key ever touches disk.
        /// </summary>
        public static async Task<bool> TryLoadIntoOpenSshAgentAsync(byte[] privateKeyBytes)
        {
            try
            {
                var psi = new ProcessStartInfo
                {
                    FileName = "ssh-add.exe",
                    Arguments = "-",
                    RedirectStandardInput = true,
                    RedirectStandardOutput = true,
                    RedirectStandardError = true,
                    UseShellExecute = false,
                    CreateNoWindow = true
                };
                using var proc = Process.Start(psi);
                if (proc == null) return false;
                await proc.StandardInput.BaseStream.WriteAsync(privateKeyBytes).ConfigureAwait(false);
                proc.StandardInput.Close();
                return await Task.Run(() => proc.WaitForExit(5000)).ConfigureAwait(false) && proc.ExitCode == 0;
            }
            catch
            {
                return false;
            }
        }

        /// <summary>
        /// Writes a short-lived private key file restricted strictly to the current Windows user SID.
        /// Always wrap in `using` so it is zero-overwritten and deleted immediately after use.
        /// </summary>
        public static VaultTempKeyHandle WriteRestrictedTempKey(byte[] privateKeyBytes, string extension = ".pem")
        {
            string dir = GetTempKeyDirectory();
            if (!Directory.Exists(dir))
            {
                Directory.CreateDirectory(dir);
            }

            string ext = string.IsNullOrWhiteSpace(extension) ? ".pem" : (extension.StartsWith('.') ? extension : "." + extension);
            string path = Path.Combine(dir, $"spkey_{Guid.NewGuid():N}{ext}");

            File.WriteAllBytes(path, privateKeyBytes);
            ApplyCurrentUserOnlyAcl(path);
            return new VaultTempKeyHandle(path);
        }

        public static void ApplyCurrentUserOnlyAcl(string filePath)
        {
            try
            {
                SecurityIdentifier? user = WindowsIdentity.GetCurrent().User;
                if (user == null) return;

                var fi = new FileInfo(filePath);
                FileSecurity sec = new FileSecurity();
                sec.SetAccessRuleProtection(isProtected: true, preserveInheritance: false);
                sec.AddAccessRule(new FileSystemAccessRule(
                    user,
                    FileSystemRights.FullControl,
                    AccessControlType.Allow));
                fi.SetAccessControl(sec);
            }
            catch
            {
            }
        }

        public static void SecureDeleteTempFile(string filePath)
        {
            try
            {
                if (!File.Exists(filePath)) return;
                long len = new FileInfo(filePath).Length;
                if (len > 0 && len <= 1024 * 1024)
                {
                    byte[] zeros = new byte[Math.Min(len, 65536)];
                    using (var fs = new FileStream(filePath, FileMode.Open, FileAccess.Write, FileShare.None))
                    {
                        long remaining = len;
                        while (remaining > 0)
                        {
                            int chunk = (int)Math.Min(remaining, zeros.Length);
                            fs.Write(zeros, 0, chunk);
                            remaining -= chunk;
                        }
                        fs.Flush(true);
                    }
                }
                File.Delete(filePath);
            }
            catch
            {
            }
        }
    }
}
