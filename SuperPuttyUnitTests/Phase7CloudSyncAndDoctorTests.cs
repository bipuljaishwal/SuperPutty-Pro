/*
 * Copyright (c) 2009 - 2023 Jim Radford https://www.jimradford.com/
 * Copyright (c) 2026 Bipul Jaishwal (SuperPutty Pro)
 * Licensed under the MIT License (see License.txt).
 */

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Threading.Tasks;
using NUnit.Framework;
using SuperPutty.Core.Models;
using SuperPutty.Core.Sync;
using SuperPutty.Security.Sync;
using SuperPutty.Windows.Sync;

namespace SuperPuttyUnitTests
{
    [TestFixture]
    public class Phase7CloudSyncAndDoctorTests
    {
        private string _tempDir;

        [SetUp]
        public void SetUp()
        {
            _tempDir = Path.Combine(Path.GetTempPath(), "sp_phase7_sync_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(_tempDir);
        }

        [TearDown]
        public void TearDown()
        {
            try
            {
                if (Directory.Exists(_tempDir)) Directory.Delete(_tempDir, recursive: true);
            }
            catch
            {
            }
        }

        [Test]
        public void SyncBundleCrypto_RoundTrip_WrongPassphrase_AndTamperFail()
        {
            var payload = new SyncBundlePayload
            {
                DeviceName = "Laptop-A",
                Folders = new List<string> { "Prod/Web" },
                Sessions = new List<SyncSessionItem>
                {
                    new SyncSessionItem
                    {
                        SessionId = "Prod/Web/web-01",
                        SessionName = "web-01",
                        Host = "secret-prod.internal.example",
                        Port = 22,
                        Username = "deploy",
                        Environment = "PROD"
                    }
                },
                Snippets = new List<SyncSnippetItem>
                {
                    new SyncSnippetItem { Name = "Docker PS", CommandText = "docker ps" }
                },
                Tunnels = new List<TunnelDefinition>
                {
                    new TunnelDefinition("t1", "DB Tunnel", TunnelDirection.Local, "127.0.0.1", 5432, "db.internal", 5432)
                },
                Layouts = new Dictionary<string, string> { ["default.xml"] = "<DockPanel />" }
            };

            // Use minimal valid Argon2id settings for fast unit test execution.
            byte[] encrypted = SyncBundleCrypto.Encrypt(payload, "StrongPassphrase!2026", "dev-a", memorySizeKb: 8192, iterations: 1, parallelism: 1);
            string rawText = Encoding.UTF8.GetString(encrypted);

            // Outer envelope must contain zero readable hostnames/usernames/commands.
            Assert.That(rawText, Does.Contain("superputty-pro-sync"));
            Assert.That(rawText, Does.Contain("argon2id"));
            Assert.That(rawText, Does.Not.Contain("secret-prod.internal.example"));
            Assert.That(rawText, Does.Not.Contain("docker ps"));
            Assert.That(rawText, Does.Not.Contain("deploy"));

            // Round-trip decrypt
            SyncBundlePayload decrypted = SyncBundleCrypto.Decrypt(encrypted, "StrongPassphrase!2026");
            Assert.That(decrypted.Sessions.Count, Is.EqualTo(1));
            Assert.That(decrypted.Sessions[0].Host, Is.EqualTo("secret-prod.internal.example"));
            Assert.That(decrypted.Snippets[0].Name, Is.EqualTo("Docker PS"));
            Assert.That(decrypted.Tunnels[0].BindPort, Is.EqualTo(5432));
            Assert.That(decrypted.Layouts["default.xml"], Is.EqualTo("<DockPanel />"));

            // Wrong passphrase fails
            Assert.Throws<CryptographicException>(() => SyncBundleCrypto.Decrypt(encrypted, "WrongPassphrase!"));

            // 1-bit tamper in ciphertext fails GCM authentication
            int ctIndex = rawText.IndexOf("\"ciphertextBase64\"", StringComparison.Ordinal);
            Assert.That(ctIndex, Is.GreaterThan(0));
            int colon = rawText.IndexOf(':', ctIndex);
            int q1 = rawText.IndexOf('"', colon + 1);
            char original = rawText[q1 + 1];
            char flipped = original == 'A' ? 'B' : 'A';
            string tamperedText = rawText.Substring(0, q1 + 1) + flipped + rawText.Substring(q1 + 2);
            Assert.Throws<CryptographicException>(() => SyncBundleCrypto.Decrypt(Encoding.UTF8.GetBytes(tamperedText), "StrongPassphrase!2026"));

            // Header version tamper fails AAD/version check
            string versionTampered = rawText.Replace("\"version\": 1", "\"version\": 2");
            Assert.Throws<CryptographicException>(() => SyncBundleCrypto.Decrypt(Encoding.UTF8.GetBytes(versionTampered), "StrongPassphrase!2026"));
        }

        [Test]
        public void SyncMergeEngine_NonOverlapping_NewerWins_AndTombstoneNoResurrection()
        {
            DateTimeOffset t0 = DateTimeOffset.UtcNow.AddMinutes(-30);
            DateTimeOffset t1 = DateTimeOffset.UtcNow.AddMinutes(-20);
            DateTimeOffset t2 = DateTimeOffset.UtcNow.AddMinutes(-10);

            var local = new SyncBundlePayload
            {
                UpdatedUtc = t2,
                Sessions = new List<SyncSessionItem>
                {
                    new SyncSessionItem { SessionId = "local-only", SessionName = "Local", Host = "l.local", UpdatedUtc = t1 },
                    new SyncSessionItem { SessionId = "shared", SessionName = "Shared", Host = "old.local", UpdatedUtc = t1 },
                    new SyncSessionItem { SessionId = "deleted-remote", SessionName = "Gone", Host = "gone.local", UpdatedUtc = t0 }
                }
            };

            var remote = new SyncBundlePayload
            {
                UpdatedUtc = t2,
                Sessions = new List<SyncSessionItem>
                {
                    new SyncSessionItem { SessionId = "remote-only", SessionName = "Remote", Host = "r.local", UpdatedUtc = t1 },
                    new SyncSessionItem { SessionId = "shared", SessionName = "Shared", Host = "new.local", UpdatedUtc = t2 }
                },
                Tombstones = new List<SessionTombstone>
                {
                    new SessionTombstone { SessionId = "deleted-remote", DeletedUtc = t2 }
                }
            };

            SyncMergeResult result = SyncMergeEngine.Merge(local, remote);
            Assert.That(result.Conflicts, Is.Empty);
            Assert.That(result.Merged.Sessions.Select(s => s.SessionId), Is.EquivalentTo(new[] { "local-only", "remote-only", "shared" }));
            Assert.That(result.Merged.Sessions.Single(s => s.SessionId == "shared").Host, Is.EqualTo("new.local"));
            Assert.That(result.Merged.Sessions.Any(s => s.SessionId == "deleted-remote"), Is.False);
        }

        [Test]
        public void SyncMergeEngine_DetectsTrueOfflineConflicts_AndAppliesResolutions()
        {
            DateTimeOffset lastSync = DateTimeOffset.UtcNow.AddMinutes(-20);
            DateTimeOffset tLoc = DateTimeOffset.UtcNow.AddMinutes(-10);
            DateTimeOffset tRem = DateTimeOffset.UtcNow.AddMinutes(-5);

            var local = new SyncBundlePayload
            {
                Sessions = new List<SyncSessionItem>
                {
                    new SyncSessionItem { SessionId = "srv/app", SessionName = "App", Host = "local.example", UpdatedUtc = tLoc }
                }
            };

            var remote = new SyncBundlePayload
            {
                Sessions = new List<SyncSessionItem>
                {
                    new SyncSessionItem { SessionId = "srv/app", SessionName = "App", Host = "remote.example", UpdatedUtc = tRem }
                }
            };

            SyncMergeResult merge = SyncMergeEngine.Merge(local, remote, lastSync);
            Assert.That(merge.Conflicts.Count, Is.EqualTo(1));
            Assert.That(merge.Conflicts[0].Kind, Is.EqualTo(SyncConflictKind.SessionModifiedBothDevices));

            SyncMergeEngine.ApplyConflictResolutions(merge, new Dictionary<string, SyncConflictResolution>
            {
                ["srv/app"] = SyncConflictResolution.KeepBoth
            });

            Assert.That(merge.Merged.Sessions.Count, Is.EqualTo(2));
            Assert.That(merge.Merged.Sessions.Any(s => s.Host == "local.example"), Is.True);
            Assert.That(merge.Merged.Sessions.Any(s => s.Host == "remote.example" && s.SessionId.EndsWith("(cloud)")), Is.True);
        }

        [Test]
        public void SyncMergeEngine_StripsCliPasswordFlags_DuringMerge()
        {
            var local = new SyncBundlePayload
            {
                Sessions = new List<SyncSessionItem>
                {
                    new SyncSessionItem { SessionId = "s1", SessionName = "S1", Host = "h", ExtraArgs = "-pw MySecret -X" }
                }
            };
            SyncMergeResult result = SyncMergeEngine.Merge(local, new SyncBundlePayload());
            Assert.That(result.Merged.Sessions[0].ExtraArgs, Does.Not.Contain("MySecret"));
            Assert.That(result.Merged.Sessions[0].ExtraArgs, Does.Not.Contain("-pw"));
        }

        [Test]
        public async Task LocalFolderSyncProvider_EndToEnd_UploadMetadataDownload()
        {
            var provider = new LocalFolderSyncProvider(_tempDir);
            Assert.That(await provider.SignInAsync(), Is.True);

            var initialMeta = await provider.GetRemoteMetadataAsync();
            Assert.That(initialMeta.Exists, Is.False);
            Assert.That(await provider.DownloadLatestAsync(), Is.Null);

            byte[] bundle = Encoding.UTF8.GetBytes("{\"format\":\"superputty-pro-sync\",\"ciphertextBase64\":\"opaque\"}");
            await provider.UploadBundleAsync(bundle);

            var meta = await provider.GetRemoteMetadataAsync();
            Assert.That(meta.Exists, Is.True);
            Assert.That(meta.SizeBytes, Is.EqualTo(bundle.Length));
            Assert.That(meta.ETag, Is.Not.Null.And.Not.Empty);

            byte[] downloaded = await provider.DownloadLatestAsync();
            Assert.That(downloaded, Is.EqualTo(bundle));

            // Confirm no iCloud or Dropbox providers are offered
            var detected = LocalFolderSyncProvider.DetectDefaultSyncedFolders();
            Assert.That(detected.Any(d => d.Label.Contains("iCloud", StringComparison.OrdinalIgnoreCase)), Is.False);
            Assert.That(detected.Any(d => d.Label.Contains("Dropbox", StringComparison.OrdinalIgnoreCase)), Is.False);
        }

        [Test]
        public void OAuthPkceLoopbackClient_MatchesRfc7636S256Spec()
        {
            // Official RFC 7636 Appendix B test vector
            const string rfcVerifier = "dBjftJeZ4CVP-mB92K27uhbUJU1p1r_wW1gFWFOEjXk";
            const string expectedChallenge = "E9Melhoa2OwvFrEMTJguCHaoeK1t8URWbuGJSstw-cM";

            string computed = OAuthPkceLoopbackClient.ComputeCodeChallengeS256(rfcVerifier);
            Assert.That(computed, Is.EqualTo(expectedChallenge));

            string generated = OAuthPkceLoopbackClient.GenerateCodeVerifier();
            Assert.That(generated.Length, Is.InRange(43, 128));
            Assert.That(generated, Does.Not.Contain("="));
            Assert.That(generated, Does.Not.Contain("+"));
            Assert.That(generated, Does.Not.Contain("/"));
        }
    }
}
