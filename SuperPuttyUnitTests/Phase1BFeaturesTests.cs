/*
 * Copyright (c) 2009 - 2023 Jim Radford https://www.jimradford.com/
 * Copyright (c) 2026 Bipul Jaishwal (SuperPutty Pro)
 * Licensed under the MIT License (see License.txt).
 */

using System;
using System.Collections.Generic;
using System.IO;
using NUnit.Framework;
using SuperPutty.Config;
using SuperPutty.Data;
using SuperPutty.Gui;
using SuperPutty.Utils;

namespace SuperPuttyUnitTests
{
    [TestFixture]
    public class Phase1BFeaturesTests
    {
        private string tempDir;

        [SetUp]
        public void SetUp()
        {
            tempDir = Path.Combine(Path.GetTempPath(), "SuperPuttyPro1B_" + Guid.NewGuid().ToString("N"));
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
        public void JsonSettingsStore_SavesAtomicallyAndCreatesBackup()
        {
            string path = Path.Combine(tempDir, JsonSettingsStore.DefaultConfigFileName);
            var store = new JsonSettingsStore(path);

            var config = JsonSettingsStore.CreateDefaultConfig();
            config.ThemeMode = "ModernDark";
            config.AutoReconnectEnabled = true;
            config.ReconnectMaxAttempts = 4;
            config.Snippets.Add(new SavedSnippet { Name = "Disk Usage", CommandText = "df -h", Tags = "ops,linux" });
            store.Save(config);

            Assert.IsTrue(File.Exists(path));

            config.ThemeMode = "System";
            store.Save(config);

            Assert.IsTrue(File.Exists(path + ".bak"));
            var loaded = store.LoadOrCreate();
            Assert.AreEqual(AppConfigModel.CurrentSchemaVersion, loaded.SchemaVersion);
            Assert.AreEqual("System", loaded.ThemeMode);
            Assert.IsTrue(loaded.AutoReconnectEnabled);
            Assert.AreEqual(4, loaded.ReconnectMaxAttempts);
            Assert.AreEqual(1, loaded.Snippets.Count);
            Assert.AreEqual("Disk Usage", loaded.Snippets[0].Name);
        }

        [Test]
        public void LegacyConfigImporter_ImportsSessionsAndSettingsWithoutSecretsOrMutation()
        {
            string sessionsPath = Path.Combine(tempDir, "Sessions.XML");
            string settingsPath = Path.Combine(tempDir, "SuperPutty.settings");

            var legacySessions = new List<SessionData>
            {
                new SessionData
                {
                    SessionId = "Prod/Db01",
                    SessionName = "Db01",
                    Host = "db01.internal",
                    Port = 22,
                    Proto = ConnectionProtocol.SSH,
                    Username = "dba",
                    ExtraArgs = "-pw InlineSecret -v",
                    Tags = "prod, db"
                }
            };
            SessionData.SaveSessionsToFile(legacySessions, sessionsPath);
            string originalSessionsContent = File.ReadAllText(sessionsPath);

            File.WriteAllText(settingsPath,
                "<?xml version=\"1.0\" encoding=\"utf-8\"?>" +
                "<Settings>" +
                "<ShowStatusBar>True</ShowStatusBar>" +
                "<AllowPlainTextPuttyPasswordArg>True</AllowPlainTextPuttyPasswordArg>" +
                "<CommandBarHistory>secret-cmd</CommandBarHistory>" +
                "</Settings>");

            var config = JsonSettingsStore.CreateDefaultConfig();
            bool imported = LegacyConfigImporter.ImportIfNeeded(config, sessionsPath, settingsPath, readRegistryTheme: false);

            Assert.IsTrue(imported);
            Assert.IsTrue(config.LegacyImportCompleted);
            Assert.AreEqual(1, config.Sessions.Count);
            Assert.AreEqual("Prod/Db01", config.Sessions[0].SessionId);
            Assert.IsFalse(config.Sessions[0].ExtraArgs.Contains("-pw"));
            Assert.IsFalse(config.Sessions[0].ExtraArgs.Contains("InlineSecret"));
            StringAssert.Contains("-v", config.Sessions[0].ExtraArgs);
            Assert.AreEqual("prod, db", config.Sessions[0].Tags);

            Assert.AreEqual("True", config.Preferences["ShowStatusBar"]);
            Assert.IsFalse(config.Preferences.ContainsKey("AllowPlainTextPuttyPasswordArg"));
            Assert.IsFalse(config.Preferences.ContainsKey("CommandBarHistory"));

            // Source file remains untouched.
            Assert.AreEqual(originalSessionsContent, File.ReadAllText(sessionsPath));

            // One-way import runs only once.
            bool secondRun = LegacyConfigImporter.ImportIfNeeded(config, sessionsPath, settingsPath, readRegistryTheme: false);
            Assert.IsFalse(secondRun);
            Assert.AreEqual(1, config.Sessions.Count);
        }

        [Test]
        public void SessionData_TagsAndProductionDetection()
        {
            var prod = new SessionData { SessionId = "A", Tags = "web, PROD, eu-west" };
            var dev = new SessionData { SessionId = "B", Tags = "dev, sandbox" };
            var untagged = new SessionData { SessionId = "C" };

            Assert.IsTrue(prod.HasTag("prod"));
            Assert.IsTrue(prod.HasTag("#web"));
            Assert.IsTrue(prod.IsProductionTagged());
            Assert.IsFalse(dev.IsProductionTagged());
            Assert.IsFalse(untagged.IsProductionTagged());
        }

        [Test]
        public void ReconnectPolicy_ExponentialBackoffRespectsCapAndMaxAttempts()
        {
            var policy = new ReconnectPolicy(baseDelayMs: 1000, maxDelayMs: 5000, maxAttempts: 4, jitterRatio: 0.2);

            Assert.IsTrue(policy.ShouldRetry(1));
            Assert.IsTrue(policy.ShouldRetry(4));
            Assert.IsFalse(policy.ShouldRetry(5));

            // Deterministic midpoint jitter (0.5 => offset 0)
            Assert.AreEqual(1000, policy.GetDelay(1, 0.5).TotalMilliseconds, 0.1);
            Assert.AreEqual(2000, policy.GetDelay(2, 0.5).TotalMilliseconds, 0.1);
            Assert.AreEqual(4000, policy.GetDelay(3, 0.5).TotalMilliseconds, 0.1);
            Assert.AreEqual(5000, policy.GetDelay(4, 0.5).TotalMilliseconds, 0.1);

            // Bounded jitter check
            Assert.AreEqual(800, policy.GetDelay(1, 0.0).TotalMilliseconds, 0.1);
            Assert.AreEqual(1200, policy.GetDelay(1, 1.0).TotalMilliseconds, 0.1);
        }

        [Test]
        public void FuzzyMatcher_ParsesTagsRanksMatchesAndChecksProdConfirmation()
        {
            ParsedPaletteQuery q = FuzzyMatcher.ParseQuery("#prod #db app");
            CollectionAssert.AreEqual(new[] { "prod", "db" }, q.RequiredTags);
            Assert.AreEqual("app", q.TextQuery);

            Assert.IsTrue(FuzzyMatcher.MatchesTags("prod, db, primary", q.RequiredTags));
            Assert.IsFalse(FuzzyMatcher.MatchesTags("staging, db", q.RequiredTags));

            int exact = FuzzyMatcher.Score("app-prod", "app-prod");
            int prefix = FuzzyMatcher.Score("app-production-01", "app-prod");
            int subseq = FuzzyMatcher.Score("application-production", "appprod");
            int miss = FuzzyMatcher.Score("database", "zzz");

            Assert.Greater(exact, prefix);
            Assert.Greater(prefix, subseq);
            Assert.Greater(subseq, 0);
            Assert.AreEqual(-1, miss);

            Assert.IsTrue(FuzzyMatcher.RequiresProductionConfirmation(true, "echo 1\necho 2"));
            Assert.IsFalse(FuzzyMatcher.RequiresProductionConfirmation(true, "uptime"));
            Assert.IsFalse(FuzzyMatcher.RequiresProductionConfirmation(false, "echo 1\necho 2"));
        }

        [Test]
        public void ModernTheme_SystemModeResolvesToConcretePalette()
        {
            ModernThemeMode resolved = ModernTheme.ResolveEffectiveMode(ModernThemeMode.System);
            Assert.IsTrue(resolved == ModernThemeMode.ModernDark || resolved == ModernThemeMode.SoftLight);
            Assert.AreEqual("System (Windows)", ModernTheme.GetDisplayName(ModernThemeMode.System));
        }

        [Test, Apartment(System.Threading.ApartmentState.STA)]
        public void ModernTheme_HidesBuiltInDocumentTabStripWithMultipleTabs()
        {
            using (var form = new System.Windows.Forms.Form { Width = 800, Height = 600 })
            using (var dockPanel = new WeifenLuo.WinFormsUI.Docking.DockPanel { Dock = System.Windows.Forms.DockStyle.Fill })
            {
                dockPanel.Theme = ModernTheme.CreateDockPanelTheme();
                dockPanel.DocumentStyle = WeifenLuo.WinFormsUI.Docking.DocumentStyle.DockingSdi;
                form.Controls.Add(dockPanel);
                form.Show();

                using (var doc1 = new SuperPutty.ToolWindowDocument { Text = "Tab 1" })
                using (var doc2 = new SuperPutty.ToolWindowDocument { Text = "Tab 2" })
                {
                    doc1.Show(dockPanel, WeifenLuo.WinFormsUI.Docking.DockState.Document);
                    doc2.Show(dockPanel, WeifenLuo.WinFormsUI.Docking.DockState.Document);
                    System.Windows.Forms.Application.DoEvents();

                    Assert.IsNotNull(doc1.Pane);
                    foreach (var fi in typeof(WeifenLuo.WinFormsUI.Docking.DockPane).GetFields(
                        System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic))
                    {
                        if (typeof(WeifenLuo.WinFormsUI.Docking.DockPaneStripBase).IsAssignableFrom(fi.FieldType))
                        {
                            NUnit.Framework.TestContext.Out.WriteLine($"DockPane strip field: {fi.Name} ({fi.FieldType.Name})");
                        }
                    }
                    foreach (System.Windows.Forms.Control ctrl in doc1.Pane.Controls)
                    {
                        if (ctrl is WeifenLuo.WinFormsUI.Docking.DockPaneStripBase strip)
                        {
                            Assert.AreEqual(0, strip.Height,
                                $"Built-in document strip '{strip.GetType().FullName}' must stay hidden (Visible={strip.Visible}, Appearance={doc1.Pane.Appearance}, DockState={doc1.Pane.DockState}).");
                            Assert.IsFalse(strip.Visible,
                                $"Built-in document strip '{strip.GetType().FullName}' must not be visible.");
                        }
                    }
                }
            }
        }

        [Test]
        public void ChildProcessJob_TogglesKillOnCloseAndRespectsDisabledSetting()
        {
            Assert.IsTrue(ChildProcessJob.SetKillOnClose(false));
            Assert.IsFalse(ChildProcessJob.IsKillOnCloseEnabled);

            using (var proc = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo
            {
                FileName = "cmd.exe",
                Arguments = "/c exit 0",
                CreateNoWindow = true,
                UseShellExecute = false
            }))
            {
                Assert.IsNotNull(proc);
                Assert.IsFalse(ChildProcessJob.Attach(proc));
                proc.WaitForExit(3000);
            }

            Assert.IsTrue(ChildProcessJob.SetKillOnClose(true));
            Assert.IsTrue(ChildProcessJob.IsKillOnCloseEnabled);
        }
    }
}
