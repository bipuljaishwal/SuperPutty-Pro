/*
 * Copyright (c) 2009 - 2023 Jim Radford https://www.jimradford.com/
 * Copyright (c) 2026 Bipul Jaishwal (SuperPutty Pro)
 * Licensed under the MIT License (see License.txt).
 */

using System;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Threading.Tasks;
using NUnit.Framework;
using SuperPutty.Core.Abstractions;
using SuperPutty.Core.Models;
using SuperPutty.Core.Security;
using SuperPutty.Core.Sftp;
using SuperPutty.Core.Storage;
using SuperPutty.Core.Telemetry;
using SuperPutty.Security.Vault;
using SuperPutty.Windows.ConPty;

namespace SuperPuttyUnitTests
{
    [TestFixture]
    public class Phase2ArchitectureTests
    {
        private string tempDir;

        [SetUp]
        public void SetUp()
        {
            tempDir = Path.Combine(Path.GetTempPath(), "SuperPuttyPro2_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(tempDir);
        }

        [TearDown]
        public void TearDown()
        {
            try
            {
                if (Directory.Exists(tempDir))
                {
                    Directory.Delete(tempDir, true);
                }
            }
            catch
            {
            }
        }

        [Test]
        public void AesGcmArgon2Vault_RoundTripWrongPasswordLockAndAadTamperProtection()
        {
            string vaultPath = Path.Combine(tempDir, "test.spvault.json");
            using (var vault = new AesGcmArgon2Vault(vaultPath))
            {
                // Lower Argon2 memory slightly for fast unit test execution while keeping real Argon2id + AES-256-GCM.
                vault.InitializeNew("CorrectHorseBatteryStaple!", memorySizeKb: 8192, iterations: 1, parallelism: 1);
                vault.SetSecret("prod/db", CredentialKind.Password, Encoding.UTF8.GetBytes("SuperDbSecret#1"));
                vault.SetSecret("staging/app", CredentialKind.ApiToken, Encoding.UTF8.GetBytes("TokenXYZ"));

                using CredentialSecret fetched = vault.GetSecret("prod/db");
                Assert.IsNotNull(fetched);
                Assert.AreEqual("SuperDbSecret#1", fetched.CopyAsUtf8String());
                Assert.AreEqual("SuperDbSecret#1", vault.GetSecretString("prod/db"));
                Assert.AreEqual("[REDACTED CredentialSecret]", fetched.ToString());

                var entries = vault.ListEntries();
                Assert.AreEqual(2, entries.Count);
                Assert.AreEqual("prod/db", entries[0].ReferenceId);
                Assert.AreEqual("staging/app", entries[1].ReferenceId);

                byte[] exportedKey = vault.ExportMasterKeyCopy();
                vault.Lock();
                Assert.IsFalse(vault.IsUnlocked);
                Assert.Throws<InvalidOperationException>(() => vault.GetSecret("prod/db"));

                // Wrong passphrase rejected
                Assert.IsFalse(vault.UnlockWithPassphrase("WrongPassphrase"));

                // Master key unlock succeeds (Windows Hello DPAPI path)
                Assert.IsTrue(vault.UnlockWithMasterKey(exportedKey));
                CryptographicOperations.ZeroMemory(exportedKey);

                using CredentialSecret refetched = vault.GetSecret("staging/app");
                Assert.AreEqual("TokenXYZ", refetched.CopyAsUtf8String());
                Assert.AreEqual(CredentialKind.ApiToken, refetched.Kind);

                Assert.IsTrue(vault.DeleteSecret("staging/app"));
                Assert.IsNull(vault.GetSecret("staging/app"));
            }

            // Tamper test: swap ciphertext/nonce/tag from entry A into entry B -> AAD mismatch must fail decryption.
            var model = JsonSerializer.Deserialize<VaultFileModel>(
                File.ReadAllText(vaultPath),
                new JsonSerializerOptions { PropertyNameCaseInsensitive = true });
            model.Entries["prod/swapped"] = model.Entries["prod/db"];
            File.WriteAllText(vaultPath, JsonSerializer.Serialize(model, new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.CamelCase }));

            using (var tamperedVault = new AesGcmArgon2Vault(vaultPath))
            {
                Assert.IsTrue(tamperedVault.UnlockWithPassphrase("CorrectHorseBatteryStaple!"));
                Assert.Throws<AuthenticationTagMismatchException>(() => tamperedVault.GetSecret("prod/swapped"));
            }
        }

        [Test]
        public void CredentialSecret_DisposeZeroesAndBlocksAccess()
        {
            var raw = Encoding.UTF8.GetBytes("TopSecretValue");
            var secret = new CredentialSecret(raw, CredentialKind.Passphrase);
            Assert.AreEqual("TopSecretValue", secret.CopyAsUtf8String());
            secret.Dispose();
            Assert.IsTrue(Array.TrueForAll(raw, b => b == 0));
            Assert.Throws<ObjectDisposedException>(() => secret.CopyAsUtf8String());
        }

        [Test]
        public async Task JsonSessionRepository_CrudAndTagSearch()
        {
            string repoPath = Path.Combine(tempDir, "sessions.repo.json");
            var repo = new JsonSessionRepository(repoPath);

            var session = new SessionRecord(
                SessionId: "Prod/Web01",
                SessionName: "Web01",
                Host: "web01.example.com",
                Port: 2222,
                Protocol: "SSH",
                Username: "deploy",
                Environment: EnvironmentTag.Prod,
                Tags: new[] { "prod", "web" },
                PreferredBackend: TerminalBackendKind.ConPtyOpenSsh,
                SshAuth: new SshAuthOptions(ProxyJump: "bastion.example.com", UseOpenSshAgent: true, PreferFido2Key: true),
                Tunnels: new[] { new TunnelDefinition("t1", "HTTP", TunnelDirection.Local, "127.0.0.1", 8080, "127.0.0.1", 80, AutoStart: true) });

            await repo.UpsertAsync(session);

            var loaded = await repo.GetByIdAsync("Prod/Web01");
            Assert.IsNotNull(loaded);
            Assert.AreEqual(EnvironmentTag.Prod, loaded.Environment);
            Assert.AreEqual("bastion.example.com", loaded.SshAuth.ProxyJump);
            Assert.AreEqual(1, loaded.Tunnels.Count);

            var tagged = await repo.SearchByTagAsync("#web");
            Assert.AreEqual(1, tagged.Count);

            await repo.DeleteAsync("Prod/Web01");
            Assert.IsNull(await repo.GetByIdAsync("Prod/Web01"));
        }

        [Test]
        public void ProfileCommandBuilder_BuildsOpenSshProxyJumpTunnelsAndProfilesWithoutPassword()
        {
            var session = new SessionRecord(
                SessionId: "Prod/Api01",
                SessionName: "Api01",
                Host: "api01.internal",
                Port: 2222,
                Protocol: "SSH",
                Username: "ops",
                Environment: EnvironmentTag.Prod,
                Tags: new[] { "prod" },
                PreferredBackend: TerminalBackendKind.ConPtyOpenSsh,
                SshAuth: new SshAuthOptions(ProxyJump: "jump.example.com", UseOpenSshAgent: true, PreferFido2Key: true),
                Tunnels: new[]
                {
                    new TunnelDefinition("l1", "DB", TunnelDirection.Local, "127.0.0.1", 5432, "db.internal", 5432, AutoStart: true),
                    new TunnelDefinition("d1", "SOCKS", TunnelDirection.Dynamic, "127.0.0.1", 1080, null, null, AutoStart: true)
                });

            ResolvedLaunchCommand ssh = ProfileCommandBuilder.Build(session, TerminalBackendKind.ConPtyOpenSsh);
            string cmd = ssh.ToCommandLine();
            StringAssert.Contains("-p 2222", cmd);
            StringAssert.Contains("-J jump.example.com", cmd);
            StringAssert.Contains("id_ed25519_sk", cmd);
            StringAssert.Contains("-L 127.0.0.1:5432:db.internal:5432", cmd);
            StringAssert.Contains("-D 127.0.0.1:1080", cmd);
            StringAssert.Contains("ops@api01.internal", cmd);
            Assert.IsFalse(cmd.Contains("-pw"));

            var wslSession = session with { Host = "Ubuntu-24.04" };
            ResolvedLaunchCommand wsl = ProfileCommandBuilder.Build(wslSession, TerminalBackendKind.ConPtyWsl);
            StringAssert.Contains("-d Ubuntu-24.04", wsl.ToCommandLine());

            ResolvedLaunchCommand gitBash = ProfileCommandBuilder.Build(session, TerminalBackendKind.ConPtyGitBash);
            StringAssert.Contains("--login -i", gitBash.ToCommandLine());
        }

        [Test]
        public void SafetyGuardService_ProtectsProdSessions()
        {
            Assert.AreEqual(EnvironmentTag.Prod, SafetyGuardService.InferEnvironment("web, prod"));
            Assert.AreEqual(EnvironmentTag.Staging, SafetyGuardService.InferEnvironment("uat"));
            Assert.AreEqual(EnvironmentTag.Dev, SafetyGuardService.InferEnvironment(null, "dev/local-box"));

            Assert.IsTrue(SafetyGuardService.EvaluatePaste(EnvironmentTag.Prod, "line1\nline2").RequiresConfirmation);
            Assert.IsFalse(SafetyGuardService.EvaluatePaste(EnvironmentTag.Prod, "uptime").RequiresConfirmation);
            Assert.IsFalse(SafetyGuardService.EvaluatePaste(EnvironmentTag.Dev, "line1\nline2").RequiresConfirmation);

            Assert.IsTrue(SafetyGuardService.EvaluateBroadcast(new[] { EnvironmentTag.Dev, EnvironmentTag.Prod }, 2).RequiresConfirmation);
            Assert.IsFalse(SafetyGuardService.EvaluateBroadcast(new[] { EnvironmentTag.Dev, EnvironmentTag.Staging }, 2).RequiresConfirmation);
            Assert.IsFalse(SafetyGuardService.EvaluateBroadcast(new[] { EnvironmentTag.Prod }, 1).RequiresConfirmation);
        }

        [Test]
        public async Task IntegrityVerifier_And_LinuxTelemetryParser_WorkCorrectly()
        {
            string filePath = Path.Combine(tempDir, "payload.bin");
            await File.WriteAllBytesAsync(filePath, Encoding.UTF8.GetBytes("hello-superputty-pro"));
            string hashA = await IntegrityVerifier.ComputeSha256HexAsync(filePath);
            using var ms = new MemoryStream(Encoding.UTF8.GetBytes("hello-superputty-pro"));
            string hashB = IntegrityVerifier.ComputeSha256Hex(ms);
            Assert.IsTrue(IntegrityVerifier.ConstantTimeEqualsHex(hashA, hashB));
            Assert.IsFalse(IntegrityVerifier.ConstantTimeEqualsHex(hashA, new string('0', 64)));

            const string sample = "CPU: 0.42\nMEM: 2147483648 8589934592\nDISK: 67%\nUP: up 5 days, 3 hours\n";
            TelemetrySnapshot snap = LinuxTelemetryParser.Parse(sample);
            Assert.IsTrue(snap.HasAnyMetric);
            Assert.AreEqual(0.42, snap.CpuPercent.Value, 0.001);
            Assert.AreEqual(2147483648L, snap.MemoryUsedBytes.Value);
            Assert.AreEqual(8589934592L, snap.MemoryTotalBytes.Value);
            Assert.AreEqual(67.0, snap.DiskUsedPercent.Value, 0.001);
            Assert.AreEqual("up 5 days, 3 hours", snap.UptimeDisplay);

            TelemetrySnapshot empty = LinuxTelemetryParser.Parse("CPU:\nMEM:\nDISK:\nUP:   \n");
            Assert.IsFalse(empty.HasAnyMetric);
            Assert.IsNull(empty.UptimeDisplay);
            Assert.IsFalse(LinuxTelemetryParser.ProbeScript.Contains("sh -c"));
            Assert.IsFalse(LinuxTelemetryParser.ProbeCommand.Contains("sh -c"));
        }
    }
}
