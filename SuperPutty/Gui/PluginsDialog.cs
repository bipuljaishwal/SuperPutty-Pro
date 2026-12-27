#nullable enable
/*
 * Copyright (c) 2026 Bipul Jaishwal (SuperPutty Pro)
 * Licensed under the MIT License (see License.txt).
 */

using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Text.Json;
using System.Threading.Tasks;
using System.Windows.Forms;
using SuperPutty.Core.Models;
using SuperPutty.Core.Sftp;
using SuperPutty.Core.Sync;
using SuperPutty.PluginSdk;
using SuperPutty.Windows.Plugins;

namespace SuperPutty.Gui
{
    /// <summary>
    /// Plugin Manager dialog implementing disabled-by-default opt-in and TOFU SHA-256 hash pinning
    /// stored strictly in user-local local-bindings.json (never synced via team-inventory.json).
    /// </summary>
    public sealed class PluginsDialog : Form
    {
        private readonly string _pluginsDir;
        private readonly string _localBindingsPath;
        private readonly ListView _listView;
        private readonly Label _statusLabel;
        private LocalBindingsFile _bindings;

        private sealed record DiscoveredPlugin(string Id, string Name, string Version, string AssemblyPath, string Sha256);

        public PluginsDialog(string pluginsDir, string localBindingsPath)
        {
            _pluginsDir = pluginsDir;
            _localBindingsPath = localBindingsPath;
            _bindings = TeamInventorySyncService.LoadOrCreateLocalBindings(localBindingsPath);

            ModernPalette p = ModernTheme.Palette;
            this.Text = "Plugins (TOFU SHA-256 Trust)";
            this.FormBorderStyle = FormBorderStyle.Sizable;
            this.StartPosition = FormStartPosition.CenterParent;
            this.ClientSize = new Size(700, 380);
            this.BackColor = p.SurfaceBg;
            this.ForeColor = p.TextPrimary;

            var topBar = new FlowLayoutPanel
            {
                Dock = DockStyle.Top,
                AutoSize = true,
                Padding = new Padding(8),
                BackColor = p.SurfaceAltBg
            };

            var btnTrust = new Button { Text = "Trust & Pin Selected", AutoSize = true, FlatStyle = FlatStyle.Flat, BackColor = p.Accent, ForeColor = p.AccentText };
            btnTrust.FlatAppearance.BorderSize = 0;
            btnTrust.Click += async (s, e) => await TrustSelectedAsync();

            var btnDisable = new Button { Text = "Disable Selected", AutoSize = true, FlatStyle = FlatStyle.Flat, BackColor = p.SurfaceBg, ForeColor = p.TextPrimary };
            btnDisable.Click += (s, e) => DisableSelected();

            var btnRefresh = new Button { Text = "Refresh", AutoSize = true, FlatStyle = FlatStyle.Flat, BackColor = p.SurfaceBg, ForeColor = p.TextPrimary };
            btnRefresh.Click += async (s, e) => await RefreshListAsync();

            var btnOpenDir = new Button { Text = "Open /plugins Folder", AutoSize = true, FlatStyle = FlatStyle.Flat, BackColor = p.SurfaceBg, ForeColor = p.TextPrimary };
            btnOpenDir.Click += (s, e) =>
            {
                Directory.CreateDirectory(_pluginsDir);
                System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(_pluginsDir) { UseShellExecute = true });
            };

            topBar.Controls.Add(btnTrust);
            topBar.Controls.Add(btnDisable);
            topBar.Controls.Add(btnRefresh);
            topBar.Controls.Add(btnOpenDir);

            _listView = new ListView
            {
                Dock = DockStyle.Fill,
                View = View.Details,
                FullRowSelect = true,
                GridLines = true,
                BackColor = p.SurfaceBg,
                ForeColor = p.TextPrimary,
                BorderStyle = BorderStyle.None
            };
            _listView.Columns.Add("Plugin ID", 150);
            _listView.Columns.Add("Name", 150);
            _listView.Columns.Add("Version", 70);
            _listView.Columns.Add("Status", 130);
            _listView.Columns.Add("SHA-256", 170);

            _statusLabel = new Label
            {
                Dock = DockStyle.Bottom,
                Height = 26,
                Padding = new Padding(8, 0, 8, 0),
                TextAlign = ContentAlignment.MiddleLeft,
                BackColor = p.StatusBg,
                ForeColor = p.StatusText
            };

            this.Controls.Add(_listView);
            this.Controls.Add(topBar);
            this.Controls.Add(_statusLabel);

            this.Shown += async (s, e) => await RefreshListAsync();
        }

        private async Task RefreshListAsync()
        {
            _bindings = TeamInventorySyncService.LoadOrCreateLocalBindings(_localBindingsPath);
            _listView.BeginUpdate();
            _listView.Items.Clear();

            if (!Directory.Exists(_pluginsDir))
            {
                _listView.EndUpdate();
                _statusLabel.Text = $"No plugins found in {_pluginsDir} (disabled by default).";
                return;
            }

            int count = 0;
            foreach (string manifestPath in Directory.EnumerateFiles(_pluginsDir, "plugin.json", SearchOption.AllDirectories))
            {
                try
                {
                    PluginManifest? manifest = JsonSerializer.Deserialize<PluginManifest>(
                        await File.ReadAllTextAsync(manifestPath),
                        new JsonSerializerOptions { PropertyNameCaseInsensitive = true });
                    if (manifest == null || string.IsNullOrWhiteSpace(manifest.Id) || string.IsNullOrWhiteSpace(manifest.EntryAssembly))
                    {
                        continue;
                    }

                    string assemblyPath = Path.Combine(Path.GetDirectoryName(manifestPath)!, manifest.EntryAssembly);
                    if (!File.Exists(assemblyPath)) continue;

                    string sha = await IntegrityVerifier.ComputeSha256HexAsync(assemblyPath);
                    string status = "Disabled";
                    if (_bindings.EnabledPlugins.TryGetValue(manifest.Id, out PluginTrustEntry? trust) && trust.Enabled)
                    {
                        status = !string.IsNullOrEmpty(trust.PinnedSha256) &&
                                 IntegrityVerifier.ConstantTimeEqualsHex(trust.PinnedSha256, sha)
                            ? "Trusted & Pinned"
                            : "HASH MISMATCH (Blocked)";
                    }

                    var item = new ListViewItem(manifest.Id) { Tag = new DiscoveredPlugin(manifest.Id, manifest.Name ?? manifest.Id, manifest.Version ?? "", assemblyPath, sha) };
                    item.SubItems.Add(manifest.Name ?? manifest.Id);
                    item.SubItems.Add(manifest.Version ?? "");
                    item.SubItems.Add(status);
                    item.SubItems.Add(sha.Length > 16 ? sha.Substring(0, 16) + "..." : sha);
                    if (status.StartsWith("HASH MISMATCH")) item.ForeColor = Color.IndianRed;
                    else if (status.StartsWith("Trusted")) item.ForeColor = Color.MediumSeaGreen;

                    _listView.Items.Add(item);
                    count++;
                }
                catch
                {
                }
            }

            _listView.EndUpdate();
            _statusLabel.Text = $"Discovered {count} plugin(s) in {_pluginsDir}. Trust pins are saved locally in local-bindings.json.";
        }

        private async Task TrustSelectedAsync()
        {
            if (_listView.SelectedItems.Count == 0 || _listView.SelectedItems[0].Tag is not DiscoveredPlugin plugin)
            {
                return;
            }

            DialogResult confirm = MessageBox.Show(
                this,
                $"Trust and pin plugin '{plugin.Name}' ({plugin.Id})?\n\nSHA-256: {plugin.Sha256}\n\nOnly trust plugins from sources you verify.",
                "Trust Plugin — SHA-256 Pin",
                MessageBoxButtons.YesNo,
                MessageBoxIcon.Warning,
                MessageBoxDefaultButton.Button2);
            if (confirm != DialogResult.Yes) return;

            await PluginLoader.TrustAndPinPluginAsync(_bindings, plugin.Id, plugin.AssemblyPath);
            TeamInventorySyncService.SaveLocalBindings(_bindings, _localBindingsPath);
            await RefreshListAsync();
        }

        private void DisableSelected()
        {
            if (_listView.SelectedItems.Count == 0 || _listView.SelectedItems[0].Tag is not DiscoveredPlugin plugin)
            {
                return;
            }

            if (_bindings.EnabledPlugins.TryGetValue(plugin.Id, out PluginTrustEntry? trust))
            {
                trust.Enabled = false;
                TeamInventorySyncService.SaveLocalBindings(_bindings, _localBindingsPath);
            }
            _ = RefreshListAsync();
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            ModernTheme.ApplyDwmWindowStyle(this, ModernTheme.Palette.IsDark);
        }
    }
}
