/*
 * Copyright (c) 2009 - 2023 Jim Radford https://www.jimradford.com/
 * Copyright (c) 2026 Bipul Jaishwal (SuperPutty Pro)
 * Licensed under the MIT License (see License.txt).
 */

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using SuperPutty.Core.Abstractions;
using SuperPutty.Core.Models;
using SuperPutty.Core.Security;

namespace SuperPutty.Windows.Inventory
{
    public static class CliInventoryRunner
    {
        public static string? FindExecutable(string exeName)
        {
            if (File.Exists(exeName)) return exeName;

            string? pathEnv = Environment.GetEnvironmentVariable("PATH");
            if (string.IsNullOrEmpty(pathEnv)) return null;

            foreach (string dir in pathEnv.Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries))
            {
                string candidate = Path.Combine(dir.Trim(), exeName);
                if (File.Exists(candidate)) return candidate;
                if (!exeName.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) && File.Exists(candidate + ".exe"))
                    return candidate + ".exe";
            }
            return null;
        }

        public static async Task<(bool Ok, string StdOut, string Error)> RunAsync(
            string executable,
            IReadOnlyList<string> args,
            TimeSpan? timeout = null,
            CancellationToken cancellationToken = default)
        {
            string? resolved = FindExecutable(executable);
            if (resolved == null)
            {
                return (false, string.Empty, $"CLI '{executable}' not found on PATH.");
            }

            var psi = new ProcessStartInfo
            {
                FileName = resolved,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false,
                CreateNoWindow = true,
                StandardOutputEncoding = Encoding.UTF8,
                StandardErrorEncoding = Encoding.UTF8
            };
            foreach (string arg in args)
            {
                psi.ArgumentList.Add(arg);
            }

            using var cts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            cts.CancelAfter(timeout ?? TimeSpan.FromSeconds(15));

            try
            {
                using var proc = new Process { StartInfo = psi };
                proc.Start();

                Task<string> outTask = proc.StandardOutput.ReadToEndAsync(cts.Token);
                Task<string> errTask = proc.StandardError.ReadToEndAsync(cts.Token);
                await proc.WaitForExitAsync(cts.Token).ConfigureAwait(false);

                string stdout = await outTask.ConfigureAwait(false);
                string stderr = await errTask.ConfigureAwait(false);

                if (proc.ExitCode != 0)
                {
                    return (false, stdout, CoreSecretRedactor.Redact(string.IsNullOrWhiteSpace(stderr) ? $"Exit code {proc.ExitCode}" : stderr.Trim()));
                }
                return (true, stdout, string.Empty);
            }
            catch (Exception ex)
            {
                return (false, string.Empty, CoreSecretRedactor.Redact(ex.Message));
            }
        }
    }

    public sealed class DockerInventorySource : IInventorySource
    {
        public string SourceId => "docker";
        public string DisplayName => "Docker Containers";
        public InventorySourceKind Kind => InventorySourceKind.Docker;
        public bool IsReadOnly => true;

        public Task<bool> CheckAvailabilityAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult(CliInventoryRunner.FindExecutable("docker") != null);

        public async Task<InventoryRefreshResult> RefreshAsync(CancellationToken cancellationToken = default)
        {
            var res = await CliInventoryRunner.RunAsync("docker", new[] { "ps", "--format", "{{json .}}" }, null, cancellationToken).ConfigureAwait(false);
            if (!res.Ok)
            {
                return new InventoryRefreshResult(SourceId, DateTimeOffset.UtcNow, false, Array.Empty<InventoryItem>(), res.Error);
            }
            return new InventoryRefreshResult(SourceId, DateTimeOffset.UtcNow, true, ParseDockerLines(res.StdOut));
        }

        public static IReadOnlyList<InventoryItem> ParseDockerLines(string ndjson)
        {
            var items = new List<InventoryItem>();
            if (string.IsNullOrWhiteSpace(ndjson)) return items;

            foreach (string line in ndjson.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries))
            {
                try
                {
                    using var doc = JsonDocument.Parse(line);
                    string id = doc.RootElement.TryGetProperty("ID", out var idEl) ? idEl.GetString() ?? "" : "";
                    string name = doc.RootElement.TryGetProperty("Names", out var nEl) ? nEl.GetString() ?? id : id;
                    string image = doc.RootElement.TryGetProperty("Image", out var imgEl) ? imgEl.GetString() ?? "" : "";
                    if (string.IsNullOrWhiteSpace(id)) continue;

                    items.Add(new InventoryItem(
                        ExternalId: id,
                        DisplayName: name,
                        FolderPath: "Docker",
                        Host: name,
                        Port: 0,
                        Protocol: "DockerExec",
                        Username: null,
                        Environment: SafetyGuardService.InferEnvironment(null, name),
                        Tags: new[] { "docker", image }.Where(t => !string.IsNullOrWhiteSpace(t)).ToList(),
                        PreferredBackend: TerminalBackendKind.ConPtyPowerShell,
                        LaunchExecutable: "docker",
                        LaunchArguments: new[] { "exec", "-it", id, "sh" }));
                }
                catch (JsonException)
                {
                }
            }
            return items;
        }
    }

    public sealed class KubernetesInventorySource : IInventorySource
    {
        public string SourceId => "kubernetes";
        public string DisplayName => "Kubernetes Pods";
        public InventorySourceKind Kind => InventorySourceKind.Kubernetes;
        public bool IsReadOnly => true;

        public Task<bool> CheckAvailabilityAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult(CliInventoryRunner.FindExecutable("kubectl") != null);

        public async Task<InventoryRefreshResult> RefreshAsync(CancellationToken cancellationToken = default)
        {
            var res = await CliInventoryRunner.RunAsync("kubectl", new[] { "get", "pods", "-A", "-o", "json" }, null, cancellationToken).ConfigureAwait(false);
            if (!res.Ok)
            {
                return new InventoryRefreshResult(SourceId, DateTimeOffset.UtcNow, false, Array.Empty<InventoryItem>(), res.Error);
            }
            return new InventoryRefreshResult(SourceId, DateTimeOffset.UtcNow, true, ParseKubernetesPodsJson(res.StdOut));
        }

        public static IReadOnlyList<InventoryItem> ParseKubernetesPodsJson(string json)
        {
            var items = new List<InventoryItem>();
            if (string.IsNullOrWhiteSpace(json)) return items;

            using var doc = JsonDocument.Parse(json);
            if (!doc.RootElement.TryGetProperty("items", out var pods) || pods.ValueKind != JsonValueKind.Array)
                return items;

            foreach (JsonElement pod in pods.EnumerateArray())
            {
                if (!pod.TryGetProperty("metadata", out var meta)) continue;
                string ns = meta.TryGetProperty("namespace", out var nsEl) ? nsEl.GetString() ?? "default" : "default";
                string name = meta.TryGetProperty("name", out var nEl) ? nEl.GetString() ?? "" : "";
                if (string.IsNullOrWhiteSpace(name)) continue;

                items.Add(new InventoryItem(
                    ExternalId: $"{ns}/{name}",
                    DisplayName: name,
                    FolderPath: $"Kubernetes/{ns}",
                    Host: name,
                    Port: 0,
                    Protocol: "KubectlExec",
                    Username: null,
                    Environment: SafetyGuardService.InferEnvironment(ns, $"{ns}/{name}"),
                    Tags: new[] { "k8s", ns },
                    PreferredBackend: TerminalBackendKind.ConPtyPowerShell,
                    LaunchExecutable: "kubectl",
                    LaunchArguments: new[] { "exec", "-it", "-n", ns, name, "--", "sh" }));
            }
            return items;
        }
    }

    public sealed class TailscaleInventorySource : IInventorySource
    {
        public string SourceId => "tailscale";
        public string DisplayName => "Tailscale MagicDNS";
        public InventorySourceKind Kind => InventorySourceKind.Tailscale;
        public bool IsReadOnly => true;

        public Task<bool> CheckAvailabilityAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult(CliInventoryRunner.FindExecutable("tailscale") != null);

        public async Task<InventoryRefreshResult> RefreshAsync(CancellationToken cancellationToken = default)
        {
            var res = await CliInventoryRunner.RunAsync("tailscale", new[] { "status", "--json" }, null, cancellationToken).ConfigureAwait(false);
            if (!res.Ok)
            {
                return new InventoryRefreshResult(SourceId, DateTimeOffset.UtcNow, false, Array.Empty<InventoryItem>(), res.Error);
            }
            return new InventoryRefreshResult(SourceId, DateTimeOffset.UtcNow, true, ParseTailscaleStatusJson(res.StdOut));
        }

        public static IReadOnlyList<InventoryItem> ParseTailscaleStatusJson(string json)
        {
            var items = new List<InventoryItem>();
            if (string.IsNullOrWhiteSpace(json)) return items;

            using var doc = JsonDocument.Parse(json);
            if (!doc.RootElement.TryGetProperty("Peer", out var peers) || peers.ValueKind != JsonValueKind.Object)
                return items;

            foreach (JsonProperty prop in peers.EnumerateObject())
            {
                JsonElement peer = prop.Value;
                string dns = peer.TryGetProperty("DNSName", out var dEl) ? (dEl.GetString() ?? "").TrimEnd('.') : "";
                string hostName = peer.TryGetProperty("HostName", out var hEl) ? hEl.GetString() ?? dns : dns;
                string os = peer.TryGetProperty("OS", out var osEl) ? osEl.GetString() ?? "" : "";
                if (string.IsNullOrWhiteSpace(dns) && string.IsNullOrWhiteSpace(hostName)) continue;

                string target = !string.IsNullOrWhiteSpace(dns) ? dns : hostName;
                items.Add(new InventoryItem(
                    ExternalId: prop.Name,
                    DisplayName: hostName,
                    FolderPath: "Tailscale",
                    Host: target,
                    Port: 22,
                    Protocol: "SSH",
                    Username: null,
                    Environment: SafetyGuardService.InferEnvironment(null, hostName),
                    Tags: new[] { "tailscale", os }.Where(t => !string.IsNullOrWhiteSpace(t)).ToList(),
                    PreferredBackend: TerminalBackendKind.ConPtyOpenSsh,
                    LaunchExecutable: "ssh",
                    LaunchArguments: new[] { target }));
            }
            return items;
        }
    }

    public sealed class AwsSsmInventorySource : IInventorySource
    {
        private readonly string? _profile;
        private readonly string? _region;

        public AwsSsmInventorySource(string? profile = null, string? region = null)
        {
            _profile = profile;
            _region = region;
        }

        public string SourceId => "aws-ssm";
        public string DisplayName => "AWS SSM Instances";
        public InventorySourceKind Kind => InventorySourceKind.AwsSsm;
        public bool IsReadOnly => true;

        public Task<bool> CheckAvailabilityAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult(CliInventoryRunner.FindExecutable("aws") != null);

        public async Task<InventoryRefreshResult> RefreshAsync(CancellationToken cancellationToken = default)
        {
            var args = new List<string> { "ssm", "describe-instance-information", "--output", "json" };
            if (!string.IsNullOrWhiteSpace(_profile)) { args.Add("--profile"); args.Add(_profile); }
            if (!string.IsNullOrWhiteSpace(_region)) { args.Add("--region"); args.Add(_region); }

            var res = await CliInventoryRunner.RunAsync("aws", args, null, cancellationToken).ConfigureAwait(false);
            if (!res.Ok)
            {
                return new InventoryRefreshResult(SourceId, DateTimeOffset.UtcNow, false, Array.Empty<InventoryItem>(), res.Error);
            }
            return new InventoryRefreshResult(SourceId, DateTimeOffset.UtcNow, true, ParseAwsSsmJson(res.StdOut));
        }

        public static IReadOnlyList<InventoryItem> ParseAwsSsmJson(string json)
        {
            var items = new List<InventoryItem>();
            if (string.IsNullOrWhiteSpace(json)) return items;

            using var doc = JsonDocument.Parse(json);
            if (!doc.RootElement.TryGetProperty("InstanceInformationList", out var list) || list.ValueKind != JsonValueKind.Array)
                return items;

            foreach (JsonElement inst in list.EnumerateArray())
            {
                string id = inst.TryGetProperty("InstanceId", out var idEl) ? idEl.GetString() ?? "" : "";
                string name = inst.TryGetProperty("ComputerName", out var cEl) ? cEl.GetString() ?? id : id;
                if (string.IsNullOrWhiteSpace(id)) continue;

                items.Add(new InventoryItem(
                    ExternalId: id,
                    DisplayName: $"{name} ({id})",
                    FolderPath: "Cloud/AWS-SSM",
                    Host: id,
                    Port: 0,
                    Protocol: "AwsSsm",
                    Username: null,
                    Environment: SafetyGuardService.InferEnvironment(null, name),
                    Tags: new[] { "aws", "ssm" },
                    PreferredBackend: TerminalBackendKind.ConPtyPowerShell,
                    LaunchExecutable: "aws",
                    LaunchArguments: new[] { "ssm", "start-session", "--target", id }));
            }
            return items;
        }
    }

    public sealed class AzureVmInventorySource : IInventorySource
    {
        public string SourceId => "azure-vm";
        public string DisplayName => "Azure VMs";
        public InventorySourceKind Kind => InventorySourceKind.AzureVm;
        public bool IsReadOnly => true;

        public Task<bool> CheckAvailabilityAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult(CliInventoryRunner.FindExecutable("az") != null);

        public async Task<InventoryRefreshResult> RefreshAsync(CancellationToken cancellationToken = default)
        {
            var res = await CliInventoryRunner.RunAsync("az", new[] { "vm", "list", "-d", "-o", "json" }, null, cancellationToken).ConfigureAwait(false);
            if (!res.Ok)
            {
                return new InventoryRefreshResult(SourceId, DateTimeOffset.UtcNow, false, Array.Empty<InventoryItem>(), res.Error);
            }
            return new InventoryRefreshResult(SourceId, DateTimeOffset.UtcNow, true, ParseAzureVmsJson(res.StdOut));
        }

        public static IReadOnlyList<InventoryItem> ParseAzureVmsJson(string json)
        {
            var items = new List<InventoryItem>();
            if (string.IsNullOrWhiteSpace(json)) return items;

            using var doc = JsonDocument.Parse(json);
            if (doc.RootElement.ValueKind != JsonValueKind.Array) return items;

            foreach (JsonElement vm in doc.RootElement.EnumerateArray())
            {
                string name = vm.TryGetProperty("name", out var nEl) ? nEl.GetString() ?? "" : "";
                string rg = vm.TryGetProperty("resourceGroup", out var rgEl) ? rgEl.GetString() ?? "default" : "default";
                string ip = vm.TryGetProperty("publicIps", out var ipEl) ? ipEl.GetString() ?? "" : "";
                if (string.IsNullOrWhiteSpace(ip))
                {
                    ip = vm.TryGetProperty("privateIps", out var privEl) ? privEl.GetString() ?? "" : "";
                }
                if (string.IsNullOrWhiteSpace(name) || string.IsNullOrWhiteSpace(ip)) continue;

                items.Add(new InventoryItem(
                    ExternalId: $"{rg}/{name}",
                    DisplayName: name,
                    FolderPath: $"Cloud/Azure/{rg}",
                    Host: ip,
                    Port: 22,
                    Protocol: "SSH",
                    Username: null,
                    Environment: SafetyGuardService.InferEnvironment(rg, name),
                    Tags: new[] { "azure", rg },
                    PreferredBackend: TerminalBackendKind.ConPtyOpenSsh,
                    LaunchExecutable: "ssh",
                    LaunchArguments: new[] { ip }));
            }
            return items;
        }
    }

    public sealed class OciComputeInventorySource : IInventorySource
    {
        private readonly string _compartmentId;

        public OciComputeInventorySource(string compartmentId)
        {
            _compartmentId = compartmentId;
        }

        public string SourceId => "oci-compute";
        public string DisplayName => "OCI Compute Instances";
        public InventorySourceKind Kind => InventorySourceKind.OciCompute;
        public bool IsReadOnly => true;

        public Task<bool> CheckAvailabilityAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult(!string.IsNullOrWhiteSpace(_compartmentId) && CliInventoryRunner.FindExecutable("oci") != null);

        public async Task<InventoryRefreshResult> RefreshAsync(CancellationToken cancellationToken = default)
        {
            var res = await CliInventoryRunner.RunAsync(
                "oci",
                new[] { "compute", "instance", "list", "--compartment-id", _compartmentId, "--all" },
                null,
                cancellationToken).ConfigureAwait(false);
            if (!res.Ok)
            {
                return new InventoryRefreshResult(SourceId, DateTimeOffset.UtcNow, false, Array.Empty<InventoryItem>(), res.Error);
            }
            return new InventoryRefreshResult(SourceId, DateTimeOffset.UtcNow, true, ParseOciInstancesJson(res.StdOut));
        }

        public static IReadOnlyList<InventoryItem> ParseOciInstancesJson(string json)
        {
            var items = new List<InventoryItem>();
            if (string.IsNullOrWhiteSpace(json)) return items;

            using var doc = JsonDocument.Parse(json);
            if (!doc.RootElement.TryGetProperty("data", out var list) || list.ValueKind != JsonValueKind.Array)
                return items;

            foreach (JsonElement inst in list.EnumerateArray())
            {
                string id = inst.TryGetProperty("id", out var idEl) ? idEl.GetString() ?? "" : "";
                string name = inst.TryGetProperty("display-name", out var nEl) ? nEl.GetString() ?? id : id;
                if (string.IsNullOrWhiteSpace(id)) continue;

                items.Add(new InventoryItem(
                    ExternalId: id,
                    DisplayName: name,
                    FolderPath: "Cloud/OCI",
                    Host: name,
                    Port: 22,
                    Protocol: "SSH",
                    Username: "opc",
                    Environment: SafetyGuardService.InferEnvironment(null, name),
                    Tags: new[] { "oci" },
                    PreferredBackend: TerminalBackendKind.ConPtyOpenSsh,
                    LaunchExecutable: "ssh",
                    LaunchArguments: new[] { $"opc@{name}" }));
            }
            return items;
        }
    }
}
