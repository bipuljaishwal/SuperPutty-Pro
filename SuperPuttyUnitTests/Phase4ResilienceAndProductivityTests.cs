/*
 * Copyright (c) 2009 - 2023 Jim Radford https://www.jimradford.com/
 * Copyright (c) 2026 Bipul Jaishwal (SuperPutty Pro)
 * Licensed under the MIT License (see License.txt).
 */

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using NUnit.Framework;
using SuperPutty.Config;
using SuperPutty.Core.Models;
using SuperPutty.Core.Productivity;
using SuperPutty.Core.Snippets;
using SuperPutty.Core.Storage;

namespace SuperPuttyUnitTests
{
    [TestFixture]
    public class Phase4ResilienceAndProductivityTests
    {
        private string tempDir;

        [SetUp]
        public void SetUp()
        {
            tempDir = Path.Combine(Path.GetTempPath(), "SuperPuttyPro_Phase4_" + Guid.NewGuid().ToString("N"));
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

        // ==================== Crash Recovery ====================

        [Test]
        public void WorkspaceSnapshotJournal_DetectsCrashAndFallsBackToBackupOnCorruption()
        {
            var journal = new WorkspaceSnapshotJournal(tempDir);
            var model = new WorkspaceSnapshotModel
            {
                InstanceId = "inst-1",
                ProcessId = 424242,
                CleanShutdown = false,
                ActiveSessionId = "prod/web-1",
                Tabs = new List<WorkspaceTabSnapshot>
                {
                    new WorkspaceTabSnapshot
                    {
                        SessionId = "dev/api",
                        SessionName = "api",
                        Host = "10.0.0.1",
                        Port = 22,
                        Backend = "PuttySetParent",
                        CustomTitle = "API Dev",
                        AcceptsBroadcast = false,
                        IsActive = true
                    },
                    new WorkspaceTabSnapshot
                    {
                        SessionId = "prod/web-1",
                        SessionName = "web-1",
                        Host = "10.0.0.2",
                        Port = 22,
                        Backend = "ConPtyOpenSsh",
                        AcceptsBroadcast = true,
                        IsActive = true // duplicate active flag should normalize to first only
                    }
                }
            };

            journal.SaveSnapshot(model);
            // Save a second time so .bak exists
            journal.SaveSnapshot(model);
            journal.WriteLockFile(424242, "inst-1");

            // Ensure no sensitive terms appear in journal JSON
            string rawJson = File.ReadAllText(journal.JournalFilePath);
            Assert.IsFalse(rawJson.Contains("-pw", StringComparison.OrdinalIgnoreCase));
            Assert.IsFalse(rawJson.Contains("\"password\"", StringComparison.OrdinalIgnoreCase));

            // Simulate corrupted main journal file -> should recover transparently from .bak
            File.WriteAllText(journal.JournalFilePath, "{corrupt json!!!");

            RecoveryCandidate candidate = journal.DetectRecoveryCandidate(
                currentProcessId: 999999,
                isProcessAlive: pid => false);

            Assert.IsNotNull(candidate);
            Assert.IsTrue(candidate.WasStaleLock);
            Assert.IsTrue(candidate.WasUncleanShutdown);
            Assert.AreEqual(journal.BackupFilePath, candidate.SourcePath);
            Assert.AreEqual(2, candidate.Snapshot.Tabs.Count);
            Assert.AreEqual(1, candidate.Snapshot.Tabs.Count(t => t.IsActive));
            Assert.IsFalse(candidate.Snapshot.Tabs[0].AcceptsBroadcast);
        }

        [Test]
        public void WorkspaceSnapshotJournal_CleanShutdownSuppressesRecoveryPrompt()
        {
            var journal = new WorkspaceSnapshotJournal(tempDir);
            journal.WriteLockFile(12345, "inst-clean");
            journal.SaveSnapshot(new WorkspaceSnapshotModel
            {
                CleanShutdown = false,
                Tabs = new List<WorkspaceTabSnapshot>
                {
                    new WorkspaceTabSnapshot { SessionId = "dev/box1", SessionName = "box1" }
                }
            });

            journal.MarkCleanShutdown(12345);

            Assert.IsFalse(File.Exists(journal.LockFilePath));
            Assert.IsNull(journal.DetectRecoveryCandidate(currentProcessId: 67890, isProcessAlive: _ => false));
        }

        [Test]
        public void WorkspaceSnapshotJournal_FilterSelectableTabs_HonorsSelectionAndSessionPredicate()
        {
            var model = new WorkspaceSnapshotModel
            {
                Tabs = new List<WorkspaceTabSnapshot>
                {
                    new WorkspaceTabSnapshot { SessionId = "a", OrderIndex = 0 },
                    new WorkspaceTabSnapshot { SessionId = "b", OrderIndex = 1 },
                    new WorkspaceTabSnapshot { SessionId = "deleted", OrderIndex = 2 }
                }
            };

            var selected = new HashSet<int> { 0, 2 };
            var filtered = WorkspaceSnapshotJournal.FilterSelectableTabs(
                model,
                selected,
                id => id != "deleted");

            Assert.AreEqual(1, filtered.Count);
            Assert.AreEqual("a", filtered[0].SessionId);
        }

        // ==================== Broadcast Dispatcher ====================

        [Test]
        public async Task BroadcastDispatcher_FiltersScopesAndCapsConcurrencyFor50Tabs()
        {
            int currentInFlight = 0;
            int maxObservedInFlight = 0;
            var allTabs = new List<BroadcastTargetDescriptor>();

            for (int i = 0; i < 50; i++)
            {
                var env = i < 20 ? EnvironmentTag.Dev : (i < 35 ? EnvironmentTag.Staging : EnvironmentTag.Prod);
                bool enabled = (i % 5 != 0); // 10 disabled
                bool connected = (i != 1);   // 1 disconnected
                bool shouldFail = (i == 3);  // 1 fails

                allTabs.Add(new BroadcastTargetDescriptor(
                    Id: $"srv-{i}",
                    DisplayName: $"Server-{i}",
                    Environment: env,
                    AcceptBroadcast: enabled,
                    IsConnected: connected,
                    SendAsync: async (payload, ct) =>
                    {
                        int now = Interlocked.Increment(ref currentInFlight);
                        int prev;
                        do
                        {
                            prev = maxObservedInFlight;
                            if (now <= prev) break;
                        } while (Interlocked.CompareExchange(ref maxObservedInFlight, now, prev) != prev);

                        await Task.Delay(5, ct);
                        Interlocked.Decrement(ref currentInFlight);
                        return !shouldFail;
                    }));
            }

            var prodTargets = BroadcastDispatcher.SelectTargets(allTabs, BroadcastFilterScope.Prod);
            Assert.AreEqual(12, prodTargets.Count); // indices 35..49 minus 35,40,45
            Assert.IsTrue(BroadcastDispatcher.EvaluateSafety(prodTargets, "uptime").RequiresConfirmation);

            var devTargets = BroadcastDispatcher.SelectTargets(allTabs, BroadcastFilterScope.Dev);
            Assert.IsFalse(BroadcastDispatcher.EvaluateSafety(devTargets, "uptime").RequiresConfirmation);

            var allTargets = BroadcastDispatcher.SelectTargets(allTabs, BroadcastFilterScope.All);
            Assert.AreEqual(39, allTargets.Count);

            BroadcastResult result = await BroadcastDispatcher.DispatchAsync(allTabs, allTargets, "uptime\r", maxConcurrency: 10);
            Assert.AreEqual(50, result.TotalCandidates);
            Assert.AreEqual(39, result.Attempted);
            Assert.AreEqual(38, result.Succeeded);
            Assert.AreEqual(1, result.Failed);
            Assert.AreEqual(11, result.Skipped);
            Assert.LessOrEqual(maxObservedInFlight, 10);

            // Auto-detect environment tokens from session names without manual tags
            Assert.AreEqual(EnvironmentTag.Prod, SuperPutty.Core.Security.SafetyGuardService.InferEnvironment(null, "2.OCI Servers/heavy-prod-Server"));
            Assert.AreEqual(EnvironmentTag.Staging, SuperPutty.Core.Security.SafetyGuardService.InferEnvironment(null, "app-staging-01"));
            Assert.AreEqual(EnvironmentTag.Dev, SuperPutty.Core.Security.SafetyGuardService.InferEnvironment(null, "sandbox_local_01"));

            // Smart PROD confirmation: simple single-line commands vs high-risk/multi-line
            Assert.IsFalse(BroadcastDispatcher.IsHighRiskCommand("ls -la"));
            Assert.IsFalse(BroadcastDispatcher.IsHighRiskCommand("uptime"));
            Assert.IsFalse(BroadcastDispatcher.IsHighRiskCommand("df -h"));
            Assert.IsTrue(BroadcastDispatcher.IsHighRiskCommand("rm -rf /tmp/foo"));
            Assert.IsTrue(BroadcastDispatcher.IsHighRiskCommand("sudo systemctl restart nginx"));
            Assert.IsTrue(BroadcastDispatcher.IsHighRiskCommand("echo a\necho b"));
        }

        // ==================== Snippets & Autocomplete ====================

        [Test]
        public void SnippetSuggestionEngine_Respects2CharMinimumAliasRankingAndFrecency()
        {
            var now = DateTimeOffset.UtcNow;
            var snippets = new List<SnippetDefinition>
            {
                new SnippetDefinition { Name = "Disk Usage", Alias = "df", CommandText = "df -h", UseCount = 1 },
                new SnippetDefinition { Name = "Docker Containers", Alias = "dp", CommandText = "docker ps", UseCount = 10, LastUsedUtc = now },
                new SnippetDefinition { Name = "Docker Logs", Alias = "dl", CommandText = "docker logs -f {{container}}", UseCount = 2 }
            };

            // 1 char returns empty unless forceAll
            Assert.IsEmpty(SnippetSuggestionEngine.Suggest(snippets, "d"));
            Assert.AreEqual(3, SnippetSuggestionEngine.Suggest(snippets, "d", forceAll: true).Count);

            // Exact alias wins
            var dpMatches = SnippetSuggestionEngine.Suggest(snippets, "dp");
            Assert.IsNotEmpty(dpMatches);
            Assert.AreEqual("Docker Containers", dpMatches[0].Snippet.Name);
            Assert.AreEqual("Alias", dpMatches[0].MatchReason);

            // Command prefix match works at 2+ chars
            var doMatches = SnippetSuggestionEngine.Suggest(snippets, "do");
            Assert.AreEqual(2, doMatches.Count);
            Assert.AreEqual("Docker Containers", doMatches[0].Snippet.Name);
        }

        [Test]
        public void SnippetSuggestionEngine_VariablesAndJsonRoundTripWorkCleanly()
        {
            string template = "sudo systemctl restart {{service}} && systemctl status {{service}} --no-pager";
            var vars = SnippetSuggestionEngine.ExtractVariables(template);
            Assert.AreEqual(1, vars.Count);
            Assert.AreEqual("service", vars[0]);

            string rendered = SnippetSuggestionEngine.RenderCommand(template, new Dictionary<string, string>
            {
                ["service"] = "nginx"
            });
            Assert.AreEqual("sudo systemctl restart nginx && systemctl status nginx --no-pager", rendered);
            Assert.Throws<ArgumentException>(() => SnippetSuggestionEngine.RenderCommand(template, new Dictionary<string, string>()));

            var defaults = SnippetSuggestionEngine.CreateDefaultSnippets();
            string json = SnippetSuggestionEngine.ExportJson(defaults);
            var reimported = SnippetSuggestionEngine.ImportJson(json);
            Assert.AreEqual(defaults.Count, reimported.Count);
            Assert.AreEqual(defaults[0].Alias, reimported[0].Alias);

            // Legacy SavedSnippet mapping round-trip
            var saved = SavedSnippet.FromDefinition(defaults[0]);
            Assert.AreEqual(defaults[0].CommandText, saved.ToDefinition().CommandText);
            Assert.AreEqual(defaults[0].Alias, saved.ToDefinition().Alias);

            // Starter snippets match at 2 chars & Go format template {{.Names}} is NOT treated as a {{var}} placeholder
            Assert.IsNotEmpty(SnippetSuggestionEngine.Suggest(defaults, "dp"));
            Assert.IsNotEmpty(SnippetSuggestionEngine.Suggest(defaults, "df"));
            Assert.IsNotEmpty(SnippetSuggestionEngine.Suggest(defaults, "do"));
            Assert.IsNotEmpty(SnippetSuggestionEngine.Suggest(defaults, "ng"));
            Assert.IsNotEmpty(SnippetSuggestionEngine.Suggest(defaults, "up"));
            Assert.IsEmpty(SnippetSuggestionEngine.ExtractVariables(defaults[0].CommandText));

            // Upgrade config defaults allow one-time starter snippet seeding without altering JsonSettingsStore purity
            Assert.IsFalse(new AppConfigModel().DefaultSnippetsSeeded);
        }
    }
}
