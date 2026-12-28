/*
 * Copyright (c) 2009 - 2023 Jim Radford https://www.jimradford.com/
 * Copyright (c) 2026 Bipul Jaishwal (SuperPutty Pro)
 * Licensed under the MIT License (see License.txt).
 */

using System;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using NUnit.Framework;
using SuperPutty.Core.Updates;
using SuperPutty.Windows.Updates;

namespace SuperPuttyUnitTests
{
    [TestFixture]
    public class UpdateVerificationTests
    {
        private string tempDir;

        [SetUp]
        public void SetUp()
        {
            tempDir = Path.Combine(Path.GetTempPath(), "SuperPuttyProUpdate_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(tempDir);
        }

        [TearDown]
        public void TearDown()
        {
            try
            {
                if (Directory.Exists(tempDir)) Directory.Delete(tempDir, true);
            }
            catch
            {
            }
        }

        [Test]
        public void Updater_RejectsNonHttpsUrls()
        {
            Assert.IsFalse(ReleaseUpdateVerifier.IsHttpsUrl("http://example.com/app.exe", out _));
            Assert.IsTrue(ReleaseUpdateVerifier.IsHttpsUrl("https://github.com/bipuljaishwal/SuperPutty-Pro/releases", out _));
            Assert.Throws<ArgumentException>(() => new GitHubHttpsUpdater("http://api.github.com/repos/x/y/releases/latest"));
        }

        [Test]
        public void ReleaseUpdateVerifier_VersionComparisonAndChecksumParsing()
        {
            Assert.IsTrue(ReleaseUpdateVerifier.IsNewerVersion("1.6.2.0", "v1.7.0.0"));
            Assert.IsFalse(ReleaseUpdateVerifier.IsNewerVersion("1.7.0.0", "v1.7.0.0"));
            Assert.IsFalse(ReleaseUpdateVerifier.IsNewerVersion("1.8.0.0", "v1.7.0.0"));

            string validHash = new string('a', 64);
            var map = ReleaseUpdateVerifier.ParseChecksums($"{validHash}  SuperPutty-Pro-Setup-v1.7.0.0.exe\n# comment\ninvalid line\n");
            Assert.AreEqual(validHash, map["SuperPutty-Pro-Setup-v1.7.0.0.exe"]);
        }

        [Test]
        public async Task GitHubHttpsUpdater_VerifiesValidHashAndDeletesOnMismatchOrMissingChecksums()
        {
            byte[] goodPayload = Encoding.UTF8.GetBytes("verified-installer-bytes");
            string goodHash = Convert.ToHexString(SHA256.HashData(goodPayload)).ToLowerInvariant();
            string badHash = new string('0', 64);

            var releaseJson =
                "{" +
                "\"tag_name\":\"v1.7.0.0\"," +
                "\"html_url\":\"https://github.com/bipuljaishwal/SuperPutty-Pro/releases/tag/v1.7.0.0\"," +
                "\"prerelease\":false," +
                "\"assets\":[" +
                "{\"name\":\"SuperPutty-Pro-Setup-v1.7.0.0.exe\",\"browser_download_url\":\"https://example.com/setup.exe\",\"size\":24}," +
                "{\"name\":\"SHA256SUMS.txt\",\"browser_download_url\":\"https://example.com/SHA256SUMS.txt\",\"size\":100}" +
                "]}";

            string servedChecksums = $"{goodHash}  SuperPutty-Pro-Setup-v1.7.0.0.exe\n";
            var handler = new StubHandler((req, ct) =>
            {
                string url = req.RequestUri.ToString();
                if (url.EndsWith("/latest"))
                    return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(releaseJson, Encoding.UTF8, "application/json") });
                if (url.EndsWith("SHA256SUMS.txt"))
                    return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(servedChecksums, Encoding.UTF8, "text/plain") });
                return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(goodPayload) });
            });

            using var updater = new GitHubHttpsUpdater(GitHubHttpsUpdater.DefaultLatestReleaseApiUrl, handler);
            ReleaseMetadata meta = await updater.FetchLatestReleaseAsync();
            Assert.AreEqual("v1.7.0.0", meta.TagName);

            // 1. Valid checksum -> succeeds and file exists
            var ok = await updater.DownloadAndVerifyAssetAsync(meta, "SuperPutty-Pro-Setup-v1.7.0.0.exe", tempDir);
            Assert.IsTrue(ok.Succeeded);
            Assert.IsTrue(File.Exists(ok.VerifiedFilePath));
            Assert.AreEqual(goodHash, ok.ActualSha256);

            // 2. Mismatched checksum -> fails and removes temp file
            string mismatchDir = Path.Combine(tempDir, "mismatch");
            servedChecksums = $"{badHash}  SuperPutty-Pro-Setup-v1.7.0.0.exe\n";
            var fail = await updater.DownloadAndVerifyAssetAsync(meta, "SuperPutty-Pro-Setup-v1.7.0.0.exe", mismatchDir);
            Assert.IsFalse(fail.Succeeded);
            Assert.AreEqual(badHash, fail.ExpectedSha256);
            Assert.AreNotEqual(badHash, fail.ActualSha256);
            Assert.AreEqual(0, Directory.GetFiles(mismatchDir).Length);

            // 3. Missing SHA256SUMS.txt asset -> refused
            var noSumsRelease = meta with { Assets = new[] { meta.Assets[0] } };
            var missing = await updater.DownloadAndVerifyAssetAsync(noSumsRelease, "SuperPutty-Pro-Setup-v1.7.0.0.exe", Path.Combine(tempDir, "missing"));
            Assert.IsFalse(missing.Succeeded);
        }

        [Test]
        public void GitHubHttpsUpdater_PropagatesCancellation()
        {
            var release = new ReleaseMetadata(
                "v1.7.0.0",
                "https://github.com/example/app/releases/tag/v1.7.0.0",
                false,
                new[]
                {
                    new ReleaseAssetInfo(
                        "SuperPutty-Pro-Setup-v1.7.0.0.exe",
                        "https://example.com/setup.exe",
                        100),
                    new ReleaseAssetInfo(
                        ReleaseUpdateVerifier.ChecksumsFileName,
                        "https://example.com/SHA256SUMS.txt",
                        100)
                });
            var handler = new StubHandler(async (req, ct) =>
            {
                if (req.RequestUri.ToString().EndsWith("SHA256SUMS.txt"))
                {
                    return new HttpResponseMessage(HttpStatusCode.OK)
                    {
                        Content = new StringContent(
                            new string('a', 64) + "  SuperPutty-Pro-Setup-v1.7.0.0.exe\n")
                    };
                }

                await Task.Delay(Timeout.InfiniteTimeSpan, ct);
                return new HttpResponseMessage(HttpStatusCode.OK);
            });
            using var updater = new GitHubHttpsUpdater(GitHubHttpsUpdater.DefaultLatestReleaseApiUrl, handler);
            using var cancellation = new CancellationTokenSource(TimeSpan.FromMilliseconds(80));

            Exception thrown = Assert.CatchAsync(async () =>
                await updater.DownloadAndVerifyAssetAsync(
                    release,
                    "SuperPutty-Pro-Setup-v1.7.0.0.exe",
                    tempDir,
                    cancellation.Token));
            Assert.That(thrown, Is.InstanceOf<OperationCanceledException>());
        }

        private sealed class StubHandler : HttpMessageHandler
        {
            private readonly Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> _fn;
            public StubHandler(Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> fn) => _fn = fn;
            protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) => _fn(request, cancellationToken);
        }
    }
}
