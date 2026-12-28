/*
 * Copyright (c) 2009 - 2023 Jim Radford https://www.jimradford.com/
 * Copyright (c) 2026 Bipul Jaishwal (SuperPutty Pro)
 * Licensed under the MIT License (see License.txt).
 */

using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using NUnit.Framework;
using SuperPutty.Core.Abstractions;
using SuperPutty.Core.Models;
using SuperPutty.Core.Sftp;
using SuperPutty.Security.Vault;
using SuperPutty.Windows.Sftp;
using SuperPutty.Windows.Vault;

namespace SuperPuttyUnitTests
{
    [TestFixture]
    public class Phase5SftpAndVaultTests
    {
        private string tempDir;

        [SetUp]
        public void SetUp()
        {
            tempDir = Path.Combine(Path.GetTempPath(), "SuperPuttyPro_Phase5_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(tempDir);
        }

        [TearDown]
        public void TearDown()
        {
            try
            {
                if (Directory.Exists(tempDir)) Directory.Delete(tempDir, true);
            }
            catch { }
        }

        // ==================== SFTP Models & Safe Paths ====================

        [Test]
        public void SftpPermissions_RoundTripsOctalSymbolicAndBooleans()
        {
            Assert.IsTrue(SftpPermissions.TryParseOctal("0755", out int mode));
            Assert.AreEqual("0755", SftpPermissions.ToOctal(mode));
            Assert.AreEqual("rwxr-xr-x", SftpPermissions.ToSymbolic(mode));

            Assert.IsTrue(SftpPermissions.TryParseOctal("644", out int fileMode));
            Assert.AreEqual("rw-r--r--", SftpPermissions.ToSymbolic(fileMode));

            int built = SftpPermissions.FromBooleans(true, true, false, true, false, false, false, false, false);
            Assert.AreEqual("0640", SftpPermissions.ToOctal(built));

            Assert.IsFalse(SftpPermissions.TryParseOctal("0888", out _));
            Assert.IsFalse(SftpPermissions.TryParseOctal("12", out _));
            Assert.IsFalse(SftpPermissions.TryParseOctal("abcd", out _));
        }

        [Test]
        public void SafeSftpPath_PreventsDirectoryTraversal()
        {
            string ok = SafeSftpPath.ResolveSafeLocalChildPath(tempDir, "report.log");
            StringAssert.StartsWith(Path.GetFullPath(tempDir), ok);
            Assert.AreEqual("report.log", Path.GetFileName(ok));

            // Leaf sanitization strips directory traversal prefix cleanly
            string stripped = SafeSftpPath.ResolveSafeLocalChildPath(tempDir, "../../etc/passwd");
            Assert.AreEqual(Path.GetFullPath(Path.Combine(tempDir, "passwd")), stripped);

            Assert.Throws<InvalidOperationException>(() => SafeSftpPath.ResolveSafeLocalChildPath(tempDir, ".."));
            Assert.AreEqual("/var/log/nginx", SafeSftpPath.CombineRemote("/var/log/", "/nginx/"));
            Assert.AreEqual("1.5 KB", SafeSftpPath.FormatBytes(1536));
        }

        [Test]
        public async Task SftpTransferQueue_UploadsVerifiesSha256AndHandlesFailureRetry()
        {
            string srcFile = Path.Combine(tempDir, "sample.txt");
            byte[] content = Encoding.UTF8.GetBytes("superputty-pro-sftp-queue-payload");
            await File.WriteAllBytesAsync(srcFile, content);

            var fake = new FakeSftpSession();
            using var queue = new SftpTransferQueue(maxConcurrency: 2) { VerifySha256 = true };
            queue.AttachSession(fake);

            string jobId = queue.EnqueueUpload(srcFile, "/remote/sample.txt");
            await WaitForStateAsync(queue, jobId, TransferState.Completed);

            var snap = queue.GetSnapshots()[0];
            Assert.AreEqual(TransferState.Completed, snap.State);
            Assert.IsTrue(snap.VerifiedSha256);

            // Simulate transient upload failure -> Retry succeeds
            fake.FailNextUpload = true;
            string retryJobId = queue.EnqueueUpload(srcFile, "/remote/sample2.txt");
            await WaitForStateAsync(queue, retryJobId, TransferState.Failed);

            queue.RetryJob(retryJobId);
            await WaitForStateAsync(queue, retryJobId, TransferState.Completed);

            queue.ClearCompleted();
            Assert.IsEmpty(queue.GetSnapshots());
        }

        // ==================== Vault Key Blobs, Rotation & Auto-Lock ====================

        [Test]
        public void AesGcmArgon2Vault_StoresPrivateKeyBytesRotatesPasswordAndLocks()
        {
            string vaultPath = Path.Combine(tempDir, "vault.spvault.json");
            byte[] fakeKeyBytes = Encoding.UTF8.GetBytes("-----BEGIN OPENSSH PRIVATE KEY-----\nTEST-KEY-DATA\n-----END OPENSSH PRIVATE KEY-----\n");

            using var vault = new AesGcmArgon2Vault(vaultPath);
            vault.InitializeNew("InitialStrongPass!1", memorySizeKb: 16384, iterations: 1, parallelism: 1);
            vault.StorePrivateKeyBytes("prod-pem", fakeKeyBytes);
            vault.SetSecret("api-tok", CredentialKind.ApiToken, Encoding.UTF8.GetBytes("tok-12345"));

            // Rotate master passphrase atomically
            Assert.IsFalse(vault.ChangeMasterPassphrase("WrongPass", "NewStrongPass!2"));
            Assert.IsTrue(vault.ChangeMasterPassphrase("InitialStrongPass!1", "NewStrongPass!2"));

            vault.Lock();
            Assert.IsFalse(vault.IsUnlocked);
            Assert.Throws<InvalidOperationException>(() => vault.ListEntries());

            // Old passphrase must fail; new passphrase must preserve both key blob and token
            Assert.IsFalse(vault.UnlockWithPassphrase("InitialStrongPass!1"));
            Assert.IsTrue(vault.UnlockWithPassphrase("NewStrongPass!2"));

            using CredentialSecret keySecret = vault.GetPrivateKeyBytes("prod-pem");
            Assert.IsNotNull(keySecret);
            Assert.AreEqual(CredentialKind.PrivateKeyContent, keySecret.Kind);
            Assert.IsTrue(keySecret.AsSpan().SequenceEqual(fakeKeyBytes));
            Assert.AreEqual("tok-12345", vault.GetSecretString("api-tok"));

            string backupPath = Path.Combine(tempDir, "backup.spvault.json");
            vault.ExportBackupCopy(backupPath);
            Assert.IsTrue(File.Exists(backupPath));
        }

        [Test]
        public void VaultAutoLockMonitor_TriggersOnIdleAndDpapiKeySealsRoundTrip()
        {
            int lockCount = 0;
            TimeSpan fakeIdle = TimeSpan.FromMinutes(2);

            using var monitor = new VaultAutoLockMonitor(() => lockCount++, () => fakeIdle)
            {
                IdleTimeoutMinutes = 5
            };

            Assert.IsFalse(monitor.CheckIdleNow());
            Assert.AreEqual(0, lockCount);

            fakeIdle = TimeSpan.FromMinutes(6);
            Assert.IsTrue(monitor.CheckIdleNow());
            Assert.AreEqual(1, lockCount);

            // DPAPI CurrentUser auto-unlock key seal round-trip
            string dpapiPath = Path.Combine(tempDir, "auto.dpapi");
            byte[] masterKey = new byte[32];
            new Random(42).NextBytes(masterKey);
            VaultAutoLockMonitor.SealAutoUnlockKey(dpapiPath, masterKey);
            byte[] unsealed = VaultAutoLockMonitor.TryUnsealAutoUnlockKey(dpapiPath);
            Assert.IsNotNull(unsealed);
            Assert.IsTrue(new ReadOnlySpan<byte>(masterKey).SequenceEqual(unsealed));
            VaultAutoLockMonitor.ClearAutoUnlockKey(dpapiPath);
            Assert.IsNull(VaultAutoLockMonitor.TryUnsealAutoUnlockKey(dpapiPath));

            // Temp key file writes with restricted ACL and zero-deletes on Dispose
            byte[] dummyPem = Encoding.UTF8.GetBytes("DUMMY-PEM-BYTES");
            string tempKeyPath;
            using (VaultTempKeyHandle handle = VaultKeyMaterializer.WriteRestrictedTempKey(dummyPem, ".pem"))
            {
                tempKeyPath = handle.FilePath;
                Assert.IsTrue(File.Exists(tempKeyPath));
            }
            Assert.IsFalse(File.Exists(tempKeyPath));
        }

        private static async Task WaitForStateAsync(SftpTransferQueue queue, string jobId, TransferState expected)
        {
            DateTime deadline = DateTime.UtcNow.AddSeconds(5);
            while (DateTime.UtcNow < deadline)
            {
                foreach (var snap in queue.GetSnapshots())
                {
                    if (snap.Id == jobId && snap.State == expected) return;
                }
                await Task.Delay(25);
            }
            Assert.Fail($"Job {jobId} did not reach state {expected} in time.");
        }

        private sealed class FakeSftpSession : ISftpClientSession
        {
            private readonly Dictionary<string, byte[]> _files = new Dictionary<string, byte[]>(StringComparer.Ordinal);
            public bool FailNextUpload { get; set; }
            public bool IsConnected => true;

            public Task<IReadOnlyList<RemoteFileEntry>> ListDirectoryAsync(string remotePath, CancellationToken cancellationToken = default) =>
                Task.FromResult<IReadOnlyList<RemoteFileEntry>>(Array.Empty<RemoteFileEntry>());

            public Task UploadFileAsync(string localPath, string remotePath, IProgress<double> progress = null, CancellationToken cancellationToken = default)
            {
                if (FailNextUpload)
                {
                    FailNextUpload = false;
                    throw new IOException("Simulated transient network error");
                }
                _files[remotePath] = File.ReadAllBytes(localPath);
                progress?.Report(1.0);
                return Task.CompletedTask;
            }

            public Task DownloadFileAsync(string remotePath, string localPath, IProgress<double> progress = null, CancellationToken cancellationToken = default)
            {
                if (!_files.TryGetValue(remotePath, out byte[] data)) throw new FileNotFoundException(remotePath);
                File.WriteAllBytes(localPath, data);
                progress?.Report(1.0);
                return Task.CompletedTask;
            }

            public ValueTask DisposeAsync() => ValueTask.CompletedTask;
        }
    }
}
