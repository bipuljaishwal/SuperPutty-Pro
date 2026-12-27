/*
 * Copyright (c) 2009 - 2023 Jim Radford https://www.jimradford.com/
 * Copyright (c) 2026 Bipul Jaishwal (SuperPutty Pro)
 * Licensed under the MIT License (see License.txt).
 */

using System;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using NUnit.Framework;
using SuperPutty.Core.Abstractions;
using SuperPutty.Core.Models;
using SuperPutty.Core.Security;
using SuperPutty.Core.Sync;
using SuperPutty.PluginSdk;
using SuperPutty.Windows.Ai;
using SuperPutty.Windows.Inventory;
using SuperPutty.Windows.Plugins;

namespace SuperPuttyUnitTests
{
    [TestFixture]
    public class Phase3CloudAndPluginTests
    {
        private string tempDir;

        [SetUp]
        public void SetUp()
        {
            tempDir = Path.Combine(Path.GetTempPath(), "SuperPuttyPro3_" + Guid.NewGuid().ToString("N"));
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
        public void OpenSshConfigDocument_RoundTripPreservesCommentsWildcardsAndDirectives()
        {
            const string original =
                "# Global settings\n" +
                "Host *\n" +
                "    ServerAliveInterval 60\n\n" +
                "Host prod-api\n" +
                "    HostName 10.0.1.10\n" +
                "    Port 2222\n" +
                "    User deploy\n" +
                "    IdentityFile ~/.ssh/id_ed25519_sk\n" +
                "    ProxyJump bastion.internal\n" +
                "    ForwardAgent yes\n";

            var doc = OpenSshConfigDocument.Parse(original);
            var sessions = doc.ToSessionRecords("OpenSSH");

            Assert.AreEqual(1, sessions.Count);
            Assert.AreEqual("OpenSSH/prod-api", sessions[0].SessionId);
            Assert.AreEqual("10.0.1.10", sessions[0].Host);
            Assert.AreEqual(2222, sessions[0].Port);
            Assert.AreEqual("deploy", sessions[0].Username);
            Assert.AreEqual("~/.ssh/id_ed25519_sk", sessions[0].SshAuth.IdentityFilePath);
            Assert.AreEqual("bastion.internal", sessions[0].SshAuth.ProxyJump);

            doc.UpsertHost("staging-web", "10.0.2.20", 22, "ubuntu", null, "bastion.internal");
            string rendered = doc.Render();
            StringAssert.Contains("# Global settings", rendered);
            StringAssert.Contains("ServerAliveInterval 60", rendered);
            StringAssert.Contains("ForwardAgent yes", rendered);
            StringAssert.Contains("Host staging-web", rendered);

            string cfgPath = Path.Combine(tempDir, "config");
            doc.SaveAtomically(cfgPath);
            Assert.IsTrue(File.Exists(cfgPath));
        }

        [Test]
        public void TeamInventorySync_IsDeterministicStripsSecretsAndKeepsLocalBindingsSeparate()
        {
            var s1 = new SessionRecord(
                "Staging/Web01", "Web01", "web01.staging", 22, "SSH", "ubuntu",
                EnvironmentTag.Staging, new[] { "web", "staging" }, TerminalBackendKind.ConPtyOpenSsh,
                new SshAuthOptions(ProxyJump: "jump.local", IdentityFilePath: "C:\\Users\\alice\\.ssh\\id_rsa", CredentialReferenceId: "vault/web01"),
                Array.Empty<TunnelDefinition>(), ExtraArgs: "-pw InlineSecret -v");

            var s2 = new SessionRecord(
                "Prod/Api01", "Api01", "api01.prod", 22, "SSH", "deploy",
                EnvironmentTag.Prod, new[] { "prod", "api" }, TerminalBackendKind.ConPtyOpenSsh,
                new SshAuthOptions(CredentialReferenceId: "vault/api01"),
                Array.Empty<TunnelDefinition>());

            TeamInventoryFile exportA = TeamInventorySyncService.ExportSanitizedTeamInventory(new[] { s1, s2 });
            TeamInventoryFile exportB = TeamInventorySyncService.ExportSanitizedTeamInventory(new[] { s2, s1 });

            string jsonA = TeamInventorySyncService.SerializeTeamInventory(exportA);
            string jsonB = TeamInventorySyncService.SerializeTeamInventory(exportB);

            // Deterministic ordering regardless of input order -> clean Git diffs.
            Assert.AreEqual(jsonA, jsonB);
            Assert.IsFalse(jsonA.Contains("-pw"));
            Assert.IsFalse(jsonA.Contains("InlineSecret"));
            Assert.IsFalse(jsonA.Contains("credentialReferenceId"));
            Assert.IsFalse(jsonA.Contains("vault/api01"));
            Assert.IsFalse(jsonA.Contains("id_rsa"));

            // Merge with user-local bindings cleanly at runtime.
            var bindings = new LocalBindingsFile();
            bindings.SessionBindings["Prod/Api01"] = new LocalSessionBinding
            {
                CredentialProviderId = "local-vault",
                CredentialReferenceId = "vault/api01",
                PreferFido2Key = true
            };

            var materialized = TeamInventorySyncService.MaterializeSessions(exportA, bindings);
            var prod = materialized[0];
            Assert.AreEqual("Prod/Api01", prod.SessionId);
            Assert.AreEqual("local-vault", prod.SshAuth.CredentialProviderId);
            Assert.AreEqual("vault/api01", prod.SshAuth.CredentialReferenceId);
            Assert.IsTrue(prod.SshAuth.PreferFido2Key);
        }

        [Test]
        public void DynamicInventoryParsers_ParseDockerK8sTailscaleAwsAzureAndOci()
        {
            var docker = DockerInventorySource.ParseDockerLines("{\"ID\":\"abc123\",\"Names\":\"redis\",\"Image\":\"redis:7\"}\n");
            Assert.AreEqual(1, docker.Count);
            Assert.AreEqual("redis", docker[0].DisplayName);

            var k8s = KubernetesInventorySource.ParseKubernetesPodsJson("{\"items\":[{\"metadata\":{\"namespace\":\"prod\",\"name\":\"api-pod-1\"}}]}");
            Assert.AreEqual(1, k8s.Count);
            Assert.AreEqual(EnvironmentTag.Prod, k8s[0].Environment);
            Assert.AreEqual("Kubernetes/prod", k8s[0].FolderPath);

            var ts = TailscaleInventorySource.ParseTailscaleStatusJson("{\"Peer\":{\"node1\":{\"DNSName\":\"box.ts.net.\",\"HostName\":\"box\",\"OS\":\"linux\"}}}");
            Assert.AreEqual(1, ts.Count);
            Assert.AreEqual("box.ts.net", ts[0].Host);

            var aws = AwsSsmInventorySource.ParseAwsSsmJson("{\"InstanceInformationList\":[{\"InstanceId\":\"i-012345\",\"ComputerName\":\"app01\"}]}");
            Assert.AreEqual(1, aws.Count);
            Assert.AreEqual("i-012345", aws[0].Host);

            var azure = AzureVmInventorySource.ParseAzureVmsJson("[{\"name\":\"vm-dev-1\",\"resourceGroup\":\"rg-dev\",\"publicIps\":\"20.1.2.3\"}]");
            Assert.AreEqual(1, azure.Count);
            Assert.AreEqual("20.1.2.3", azure[0].Host);

            var oci = OciComputeInventorySource.ParseOciInstancesJson("{\"data\":[{\"id\":\"ocid1.instance.1\",\"display-name\":\"oci-node\"}]}");
            Assert.AreEqual(1, oci.Count);
            Assert.AreEqual("opc", oci[0].Username);
        }

        [Test]
        public async Task PluginLoader_BlocksDisabledAndHashMismatchedPlugins()
        {
            string pluginsDir = Path.Combine(tempDir, "plugins");
            string pluginFolder = Path.Combine(pluginsDir, "sample.plugin");
            Directory.CreateDirectory(pluginFolder);

            string fakeDll = Path.Combine(pluginFolder, "SamplePlugin.dll");
            await File.WriteAllBytesAsync(fakeDll, Encoding.UTF8.GetBytes("fake-dll-v1"));

            var manifest = new PluginManifest(
                "sample.plugin", "Sample Plugin", "1.0.0", "Author",
                "SamplePlugin.dll", "Sample.Entry", "1.0.0", new[] { "inventory" });
            await File.WriteAllTextAsync(Path.Combine(pluginFolder, "plugin.json"), JsonSerializer.Serialize(manifest));

            var bindings = new LocalBindingsFile();
            using var loader = new PluginLoader();

            // 1. Disabled by default
            var disabledReport = await loader.LoadTrustedPluginsAsync(pluginsDir, bindings, null);
            Assert.AreEqual(1, disabledReport.Count);
            Assert.AreEqual(PluginLoadStatus.BlockedDisabled, disabledReport[0].Status);

            // 2. TOFU pin recorded -> tamper DLL -> must block with BlockedHashMismatch
            await PluginLoader.TrustAndPinPluginAsync(bindings, "sample.plugin", fakeDll);
            await File.WriteAllBytesAsync(fakeDll, Encoding.UTF8.GetBytes("tampered-dll-v2"));

            var mismatchReport = await loader.LoadTrustedPluginsAsync(pluginsDir, bindings, null);
            Assert.AreEqual(1, mismatchReport.Count);
            Assert.AreEqual(PluginLoadStatus.BlockedHashMismatch, mismatchReport[0].Status);
        }

        [Test]
        public async Task OpenAiCompatibleClient_DisabledByDefaultRedactsSecretsAndSendsOptionalBearer()
        {
            string capturedBody = null;
            string capturedAuth = null;

            var handler = new StubHttpMessageHandler((req, ct) =>
            {
                capturedAuth = req.Headers.Authorization?.ToString();
                capturedBody = req.Content.ReadAsStringAsync(ct).GetAwaiter().GetResult();
                var resp = new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = new StringContent(
                        "{\"choices\":[{\"message\":{\"content\":\"Lists disk usage.\"}}]}",
                        Encoding.UTF8,
                        "application/json")
                };
                return Task.FromResult(resp);
            });

            // 1. Disabled by default
            var disabledSettings = new AiAssistantSettings { Enabled = false };
            using (var disabledClient = new OpenAiCompatibleClient(disabledSettings, null, handler))
            {
                var blocked = await disabledClient.CompleteAsync(new AiPromptRequest("sys", "df -h"));
                Assert.IsFalse(blocked.Succeeded);
                Assert.IsNull(capturedBody);
            }

            // 2. Enabled with redaction + optional Bearer token
            var enabledSettings = new AiAssistantSettings
            {
                Enabled = true,
                EndpointUrl = "http://localhost:11434/v1/chat/completions",
                Model = "qwen2.5-coder:7b",
                RedactBeforeSend = true
            };
            using (var enabledClient = new OpenAiCompatibleClient(
                enabledSettings,
                ct => Task.FromResult(CredentialSecret.FromString("sk-test-key", CredentialKind.ApiToken)),
                handler))
            {
                var res = await enabledClient.CompleteAsync(
                    new AiPromptRequest("Explain", "ssh -pw SuperSecret123 deploy@host && df -h"));
                Assert.IsTrue(res.Succeeded);
                Assert.AreEqual("Lists disk usage.", res.Content);
                Assert.AreEqual("Bearer sk-test-key", capturedAuth);
                Assert.IsFalse(capturedBody.Contains("SuperSecret123"));
                StringAssert.Contains(CoreSecretRedactor.RedactedValue, capturedBody);
            }
        }

        private sealed class StubHttpMessageHandler : HttpMessageHandler
        {
            private readonly Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> _handler;
            public StubHttpMessageHandler(Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> handler) => _handler = handler;
            protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
                _handler(request, cancellationToken);
        }
    }
}
