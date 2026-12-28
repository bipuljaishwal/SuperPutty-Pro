#nullable enable
/*
 * Copyright (c) 2009 - 2023 Jim Radford https://www.jimradford.com/
 * Copyright (c) 2026 Bipul Jaishwal (SuperPutty Pro)
 * Licensed under the MIT License (see License.txt).
 */

using System;
using System.Collections.Generic;
using System.Drawing;
using System.Threading.Tasks;
using System.Windows.Forms;
using SuperPutty.Core.Abstractions;
using SuperPutty.Core.Models;
using SuperPutty.Security.Vault;
using SuperPutty.Utils;
using SuperPutty.Windows.Ssh;

namespace SuperPutty.Gui
{
    /// <summary>
    /// Visual dock panel to configure, start/stop, and monitor Local (-L), Remote (-R), and Dynamic SOCKS (-D) SSH tunnels.
    /// </summary>
    public sealed class TunnelManagerPanel : ToolWindow
    {
        private readonly ListView _listView;
        private readonly TextBox _sshHostBox;
        private readonly NumericUpDown _sshPortBox;
        private readonly TextBox _sshUserBox;
        private readonly TextBox _sshKeyBox;
        private readonly TextBox _sshPasswordBox;
        private readonly ComboBox _vaultBox;
        private readonly Button _btnConnect;
        private readonly Label _lblConnStatus;

        private readonly ComboBox _directionBox;
        private readonly TextBox _bindAddressBox;
        private readonly NumericUpDown _bindPortBox;
        private readonly TextBox _targetHostBox;
        private readonly NumericUpDown _targetPortBox;
        private readonly List<TunnelDefinition> _definitions = new List<TunnelDefinition>();

        private AesGcmArgon2Vault? _vault;
        private ISshTunnelManager? _tunnelManager;
        private bool _ownsManager;

        public TunnelManagerPanel()
        {
            ModernPalette p = ModernTheme.Palette;
            this.Text = "SSH Tunnel Manager";
            this.TabText = "SSH Tunnels";
            this.BackColor = p.SurfaceBg;
            this.ForeColor = p.TextPrimary;

            // Row 1: SSH Bastion / Host connection controls (in-memory auth only; never logged or passed via CLI).
            var connBar = new FlowLayoutPanel
            {
                Dock = DockStyle.Top,
                AutoSize = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink,
                Padding = new Padding(8, 6, 8, 4),
                BackColor = p.SurfaceAltBg,
                WrapContents = true
            };

            _sshHostBox = new TextBox { Width = 140, PlaceholderText = "SSH host" };
            _sshPortBox = new NumericUpDown { Width = 62, Minimum = 1, Maximum = 65535, Value = 22 };
            _sshUserBox = new TextBox { Width = 90, PlaceholderText = "username" };
            _sshKeyBox = new TextBox { Width = 160, PlaceholderText = "OpenSSH key file (optional)" };
            var btnBrowseKey = new Button { Text = "...", Width = 30, FlatStyle = FlatStyle.Flat, BackColor = p.SurfaceBg, ForeColor = p.TextPrimary };
            btnBrowseKey.Click += (s, e) => BrowseKeyFile();

            _sshPasswordBox = new TextBox { Width = 110, UseSystemPasswordChar = true, PlaceholderText = "Password / key pass" };
            _vaultBox = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = 120 };
            _btnConnect = new Button { Text = "Connect", AutoSize = true, FlatStyle = FlatStyle.Flat, BackColor = p.Accent, ForeColor = p.AccentText };
            _btnConnect.FlatAppearance.BorderSize = 0;
            _btnConnect.Click += async (s, e) => await ToggleConnectionAsync();

            _lblConnStatus = new Label
            {
                Text = "Disconnected",
                AutoSize = true,
                ForeColor = p.TextSecondary,
                Margin = new Padding(8, 6, 0, 0)
            };

            connBar.Controls.Add(new Label { Text = "SSH:", AutoSize = true, Margin = new Padding(0, 6, 4, 0), ForeColor = p.TextSecondary });
            connBar.Controls.Add(_sshHostBox);
            connBar.Controls.Add(_sshPortBox);
            connBar.Controls.Add(_sshUserBox);
            connBar.Controls.Add(_sshKeyBox);
            connBar.Controls.Add(btnBrowseKey);
            connBar.Controls.Add(_sshPasswordBox);
            connBar.Controls.Add(_vaultBox);
            connBar.Controls.Add(_btnConnect);
            connBar.Controls.Add(_lblConnStatus);

            // Row 2: Tunnel definition & Start/Stop/Remove controls.
            var topBar = new FlowLayoutPanel
            {
                Dock = DockStyle.Top,
                AutoSize = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink,
                Padding = new Padding(8, 4, 8, 6),
                BackColor = p.SurfaceAltBg,
                WrapContents = true
            };

            _directionBox = new ComboBox
            {
                DropDownStyle = ComboBoxStyle.DropDownList,
                Width = 88,
                Items = { TunnelDirection.Local, TunnelDirection.Remote, TunnelDirection.Dynamic }
            };
            _directionBox.SelectedIndex = 0;

            _bindAddressBox = new TextBox { Width = 92, Text = "127.0.0.1" };
            _bindPortBox = new NumericUpDown { Width = 68, Minimum = 1, Maximum = 65535, Value = 8080 };
            _targetHostBox = new TextBox { Width = 120, Text = "127.0.0.1" };
            _targetPortBox = new NumericUpDown { Width = 68, Minimum = 1, Maximum = 65535, Value = 80 };

            _directionBox.SelectedIndexChanged += (s, e) =>
            {
                bool isDynamic = (TunnelDirection)_directionBox.SelectedItem! == TunnelDirection.Dynamic;
                _targetHostBox.Enabled = !isDynamic;
                _targetPortBox.Enabled = !isDynamic;
            };

            var btnAdd = new Button { Text = "Add", AutoSize = true, FlatStyle = FlatStyle.Flat, BackColor = p.Accent, ForeColor = p.AccentText };
            btnAdd.FlatAppearance.BorderSize = 0;
            btnAdd.Click += (s, e) => AddTunnel();

            var btnStart = new Button { Text = "Start", AutoSize = true, FlatStyle = FlatStyle.Flat, BackColor = p.SurfaceBg, ForeColor = p.TextPrimary };
            btnStart.Click += async (s, e) => await StartSelectedAsync();

            var btnStop = new Button { Text = "Stop", AutoSize = true, FlatStyle = FlatStyle.Flat, BackColor = p.SurfaceBg, ForeColor = p.TextPrimary };
            btnStop.Click += async (s, e) => await StopSelectedAsync();

            var btnRemove = new Button { Text = "Remove", AutoSize = true, FlatStyle = FlatStyle.Flat, BackColor = p.SurfaceBg, ForeColor = p.TextPrimary };
            btnRemove.Click += async (s, e) => await RemoveSelectedAsync();

            topBar.Controls.Add(_directionBox);
            topBar.Controls.Add(_bindAddressBox);
            topBar.Controls.Add(_bindPortBox);
            topBar.Controls.Add(new Label { Text = "→", AutoSize = true, Margin = new Padding(2, 6, 2, 0), ForeColor = p.TextSecondary });
            topBar.Controls.Add(_targetHostBox);
            topBar.Controls.Add(_targetPortBox);
            topBar.Controls.Add(btnAdd);
            topBar.Controls.Add(btnStart);
            topBar.Controls.Add(btnStop);
            topBar.Controls.Add(btnRemove);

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
            _listView.Columns.Add("Type", 70);
            _listView.Columns.Add("Local Bind", 130);
            _listView.Columns.Add("Target", 150);
            _listView.Columns.Add("Status", 90);
            _listView.Columns.Add("Error", 260);

            this.Controls.Add(_listView);
            this.Controls.Add(topBar);
            this.Controls.Add(connBar);

            RefreshVaultEntries();
        }

        public void AttachVault(AesGcmArgon2Vault vault)
        {
            _vault = vault;
            RefreshVaultEntries();
        }

        public void RefreshVaultEntries()
        {
            if (IsDisposed) return;
            string? selected = _vaultBox.SelectedIndex > 0 ? _vaultBox.SelectedItem?.ToString() : null;
            _vaultBox.Items.Clear();
            _vaultBox.Items.Add("(No Vault entry)");
            if (_vault != null && _vault.IsUnlocked)
            {
                foreach (VaultEntrySummary entry in _vault.ListEntries())
                {
                    _vaultBox.Items.Add(entry.ReferenceId);
                }
            }
            if (selected != null && _vaultBox.Items.Contains(selected))
            {
                _vaultBox.SelectedItem = selected;
            }
            else
            {
                _vaultBox.SelectedIndex = 0;
            }
        }

        public void SelectVaultEntry(string? referenceId)
        {
            if (IsDisposed || string.IsNullOrWhiteSpace(referenceId)) return;
            RefreshVaultEntries();
            if (_vaultBox.Items.Contains(referenceId))
            {
                _vaultBox.SelectedItem = referenceId;
            }
        }

        public void PrefillConnection(string? host, int port, string? username)
        {
            if (string.IsNullOrWhiteSpace(_sshHostBox.Text) && !string.IsNullOrWhiteSpace(host))
            {
                _sshHostBox.Text = host;
            }
            if (port >= 1 && port <= 65535 && _sshPortBox.Value == 22)
            {
                _sshPortBox.Value = port;
            }
            if (string.IsNullOrWhiteSpace(_sshUserBox.Text) && !string.IsNullOrWhiteSpace(username))
            {
                _sshUserBox.Text = username;
            }
        }

        public void AttachManager(ISshTunnelManager manager)
        {
            DetachCurrentManager(disposeOwned: true);
            _tunnelManager = manager;
            _ownsManager = false;
            _tunnelManager.StatusChanged += OnTunnelStatusChanged;
            SetConnectionState("Connected (external)", isError: false, connected: true);
        }

        private void BrowseKeyFile()
        {
            using var dlg = new OpenFileDialog
            {
                Title = "Select OpenSSH Private Key",
                Filter = "Key Files (*.pem;*.key;id_*)|*.pem;*.key;id_*|All Files (*.*)|*.*"
            };
            if (dlg.ShowDialog(this) == DialogResult.OK)
            {
                _sshKeyBox.Text = dlg.FileName;
            }
        }

        private async Task ToggleConnectionAsync()
        {
            if (_tunnelManager != null)
            {
                await DisconnectAsync();
                return;
            }

            await EnsureConnectedAsync();
        }

        private async Task<bool> EnsureConnectedAsync()
        {
            if (_tunnelManager != null)
            {
                return true;
            }

            string host = _sshHostBox.Text.Trim();
            int port = (int)_sshPortBox.Value;
            string user = _sshUserBox.Text.Trim();
            string? keyPath = string.IsNullOrWhiteSpace(_sshKeyBox.Text) ? null : _sshKeyBox.Text.Trim();
            string? secret = string.IsNullOrEmpty(_sshPasswordBox.Text) ? null : _sshPasswordBox.Text;

            if (string.IsNullOrEmpty(secret) && _vault != null && _vault.IsUnlocked && _vaultBox.SelectedIndex > 0)
            {
                string? refId = _vaultBox.SelectedItem?.ToString();
                if (!string.IsNullOrEmpty(refId))
                {
                    secret = _vault.GetSecretString(refId);
                }
            }

            if (string.IsNullOrWhiteSpace(host) || string.IsNullOrWhiteSpace(user))
            {
                SetConnectionState("Enter SSH host and username first.", isError: true, connected: false);
                return false;
            }

            _btnConnect.Enabled = false;
            SetConnectionState($"Connecting to {user}@{host}:{port}...", isError: false, connected: false);

            try
            {
                string? password = keyPath == null ? secret : null;
                string? passphrase = keyPath != null ? secret : null;

                var manager = SshNetTunnelManager.Create(host, port, user, keyPath, password, passphrase);
                await manager.ConnectAsync();

                _tunnelManager = manager;
                _ownsManager = true;
                _tunnelManager.StatusChanged += OnTunnelStatusChanged;
                _sshPasswordBox.Clear();
                SetConnectionState($"Connected to {user}@{host}:{port}", isError: false, connected: true);
                return true;
            }
            catch (Exception ex)
            {
                SetConnectionState("Connect failed: " + SensitiveDataRedactor.Redact(ex.Message), isError: true, connected: false);
                return false;
            }
            finally
            {
                _btnConnect.Enabled = true;
            }
        }

        private async Task DisconnectAsync()
        {
            _btnConnect.Enabled = false;
            try
            {
                ISshTunnelManager? mgr = _tunnelManager;
                _tunnelManager = null;
                if (mgr != null)
                {
                    mgr.StatusChanged -= OnTunnelStatusChanged;
                    await mgr.StopAllAsync();
                    if (_ownsManager)
                    {
                        await mgr.DisposeAsync();
                    }
                }
                _ownsManager = false;
                SetConnectionState("Disconnected", isError: false, connected: false);
            }
            catch (Exception ex)
            {
                SetConnectionState("Disconnect error: " + SensitiveDataRedactor.Redact(ex.Message), isError: true, connected: false);
            }
            finally
            {
                _btnConnect.Enabled = true;
            }
        }

        private void DetachCurrentManager(bool disposeOwned)
        {
            if (_tunnelManager == null) return;
            ISshTunnelManager old = _tunnelManager;
            old.StatusChanged -= OnTunnelStatusChanged;
            _tunnelManager = null;
            if (disposeOwned && _ownsManager)
            {
                _ = Task.Run(async () =>
                {
                    try { await old.DisposeAsync(); } catch { }
                });
            }
            _ownsManager = false;
        }

        private void SetConnectionState(string message, bool isError, bool connected)
        {
            if (IsDisposed) return;
            _lblConnStatus.Text = message;
            _lblConnStatus.ForeColor = isError
                ? Color.IndianRed
                : (connected ? Color.MediumSeaGreen : ModernTheme.Palette.TextSecondary);
            _btnConnect.Text = connected ? "Disconnect" : "Connect";
            _sshHostBox.Enabled = !connected;
            _sshPortBox.Enabled = !connected;
            _sshUserBox.Enabled = !connected;
            _sshKeyBox.Enabled = !connected;
            _sshPasswordBox.Enabled = !connected;
        }

        private void AddTunnel()
        {
            var dir = (TunnelDirection)_directionBox.SelectedItem!;
            string bindAddr = string.IsNullOrWhiteSpace(_bindAddressBox.Text) ? "127.0.0.1" : _bindAddressBox.Text.Trim();
            int bindPort = (int)_bindPortBox.Value;
            string? targetHost = dir == TunnelDirection.Dynamic ? null : _targetHostBox.Text.Trim();
            int? targetPort = dir == TunnelDirection.Dynamic ? null : (int)_targetPortBox.Value;

            var def = new TunnelDefinition(
                Id: Guid.NewGuid().ToString("N"),
                Name: $"{dir}-{bindPort}",
                Direction: dir,
                BindAddress: bindAddr,
                BindPort: bindPort,
                TargetHost: targetHost,
                TargetPort: targetPort);

            _definitions.Add(def);

            var item = new ListViewItem(dir.ToString()) { Tag = def };
            item.SubItems.Add($"{bindAddr}:{bindPort}");
            item.SubItems.Add(dir == TunnelDirection.Dynamic ? "SOCKS5" : $"{targetHost}:{targetPort}");
            item.SubItems.Add(TunnelState.Stopped.ToString());
            item.SubItems.Add(string.Empty);
            _listView.Items.Add(item);
            item.Selected = true;
        }

        private async Task StartSelectedAsync()
        {
            if (_listView.SelectedItems.Count == 0)
            {
                SetConnectionState("Select a tunnel row to start.", isError: true, connected: _tunnelManager != null);
                return;
            }

            var def = (TunnelDefinition)_listView.SelectedItems[0].Tag!;
            if (!await EnsureConnectedAsync())
            {
                UpdateRowStatus(new TunnelStatus(def.Id, TunnelState.Failed, "Not connected to an SSH host."));
                return;
            }

            try
            {
                await _tunnelManager!.StartTunnelAsync(def);
                ActivityAudit.Log(
                    AuditEventType.TunnelStart,
                    _sshHostBox.Text.Trim(),
                    _sshHostBox.Text.Trim(),
                    string.Empty,
                    _sshUserBox.Text.Trim(),
                    $"Started {def.Direction} tunnel ({def.BindAddress}:{def.BindPort} -> {def.TargetHost}:{def.TargetPort})",
                    def.Name,
                    success: true);
            }
            catch (Exception ex)
            {
                string redacted = SensitiveDataRedactor.Redact(ex.Message);
                ActivityAudit.Log(
                    AuditEventType.TunnelStart,
                    _sshHostBox.Text.Trim(),
                    _sshHostBox.Text.Trim(),
                    string.Empty,
                    _sshUserBox.Text.Trim(),
                    $"Failed to start {def.Direction} tunnel ({def.BindPort})",
                    redacted,
                    success: false);
                UpdateRowStatus(new TunnelStatus(def.Id, TunnelState.Failed, redacted));
            }
        }

        private async Task StopSelectedAsync()
        {
            if (_listView.SelectedItems.Count == 0) return;
            var def = (TunnelDefinition)_listView.SelectedItems[0].Tag!;
            if (_tunnelManager == null)
            {
                UpdateRowStatus(new TunnelStatus(def.Id, TunnelState.Stopped, null));
                return;
            }
            await _tunnelManager.StopTunnelAsync(def.Id);
            ActivityAudit.Log(
                AuditEventType.TunnelStop,
                _sshHostBox.Text.Trim(),
                _sshHostBox.Text.Trim(),
                string.Empty,
                _sshUserBox.Text.Trim(),
                $"Stopped {def.Direction} tunnel ({def.BindPort})",
                def.Name,
                success: true);
        }

        private async Task RemoveSelectedAsync()
        {
            if (_listView.SelectedItems.Count == 0) return;
            ListViewItem item = _listView.SelectedItems[0];
            var def = (TunnelDefinition)item.Tag!;
            if (_tunnelManager != null)
            {
                try { await _tunnelManager.StopTunnelAsync(def.Id); } catch { }
            }
            _definitions.RemoveAll(d => d.Id == def.Id);
            _listView.Items.Remove(item);
        }

        private void OnTunnelStatusChanged(object? sender, TunnelStatus status)
        {
            if (this.IsDisposed) return;
            if (this.InvokeRequired)
            {
                this.BeginInvoke(new Action<TunnelStatus>(UpdateRowStatus), status);
            }
            else
            {
                UpdateRowStatus(status);
            }
        }

        private void UpdateRowStatus(TunnelStatus status)
        {
            foreach (ListViewItem item in _listView.Items)
            {
                if (item.Tag is TunnelDefinition def && def.Id == status.TunnelId)
                {
                    item.SubItems[3].Text = status.State.ToString();
                    item.SubItems[4].Text = status.ErrorMessage ?? string.Empty;
                    break;
                }
            }
        }

        protected override void OnFormClosed(FormClosedEventArgs e)
        {
            DetachCurrentManager(disposeOwned: true);
            base.OnFormClosed(e);
        }
    }
}
