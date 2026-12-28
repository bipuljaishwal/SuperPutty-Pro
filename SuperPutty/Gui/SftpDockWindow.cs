#nullable enable
/*
 * Copyright (c) 2026 Bipul Jaishwal (SuperPutty Pro)
 * Licensed under the MIT License (see License.txt).
 */

using System;
using System.Drawing;
using System.Security.Cryptography;
using System.Threading.Tasks;
using System.Windows.Forms;
using SuperPutty.Core.Models;
using SuperPutty.Security.Vault;
using SuperPutty.Utils;
using SuperPutty.Windows.Ssh;

namespace SuperPutty.Gui
{
    /// <summary>
    /// Dockable right-side window hosting the FileZilla-style SFTP browser with Vault key/password
    /// support (in-memory PrivateKeyContent blobs — zero temp files written to disk!).
    /// </summary>
    public sealed class SftpDockWindow : ToolWindow
    {
        private readonly TextBox _hostBox;
        private readonly NumericUpDown _portBox;
        private readonly TextBox _userBox;
        private readonly TextBox _keyBox;
        private readonly TextBox _passwordBox;
        private readonly ComboBox _vaultBox;
        private readonly Button _btnConnect;
        private readonly Label _statusLabel;
        private readonly SftpSidePanel _sftpPanel;

        private AesGcmArgon2Vault? _vault;
        private SshNetSftpSession? _session;
        private string? _initialLocalDir;
        private string _initialRemoteDir = "/";

        public SftpDockWindow()
        {
            ModernPalette p = ModernTheme.Palette;
            this.Text = "SFTP Browser";
            this.TabText = "SFTP";
            this.BackColor = p.SurfaceBg;
            this.ForeColor = p.TextPrimary;

            var connBar = new FlowLayoutPanel
            {
                Dock = DockStyle.Top,
                AutoSize = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink,
                Padding = new Padding(8, 6, 8, 6),
                BackColor = p.SurfaceAltBg,
                WrapContents = true
            };

            _hostBox = new TextBox { Width = 125, PlaceholderText = "SSH host" };
            _portBox = new NumericUpDown { Width = 58, Minimum = 1, Maximum = 65535, Value = 22 };
            _userBox = new TextBox { Width = 80, PlaceholderText = "user" };
            _keyBox = new TextBox { Width = 110, PlaceholderText = "Key file (opt.)" };
            var btnBrowse = new Button { Text = "...", Width = 28, FlatStyle = FlatStyle.Flat, BackColor = p.SurfaceBg, ForeColor = p.TextPrimary };
            btnBrowse.Click += (s, e) => BrowseKey();

            _passwordBox = new TextBox { Width = 96, UseSystemPasswordChar = true, PlaceholderText = "Pass / passph." };
            _vaultBox = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = 130 };
            _btnConnect = new Button { Text = "Connect", AutoSize = true, FlatStyle = FlatStyle.Flat, BackColor = p.Accent, ForeColor = p.AccentText };
            _btnConnect.FlatAppearance.BorderSize = 0;
            _btnConnect.Click += async (s, e) => await ToggleConnectAsync();

            _statusLabel = new Label
            {
                Text = "Disconnected",
                AutoSize = true,
                ForeColor = p.TextSecondary,
                Margin = new Padding(6, 6, 0, 0)
            };

            connBar.Controls.Add(_hostBox);
            connBar.Controls.Add(_portBox);
            connBar.Controls.Add(_userBox);
            connBar.Controls.Add(_keyBox);
            connBar.Controls.Add(btnBrowse);
            connBar.Controls.Add(_passwordBox);
            connBar.Controls.Add(_vaultBox);
            connBar.Controls.Add(_btnConnect);
            connBar.Controls.Add(_statusLabel);

            _sftpPanel = new SftpSidePanel { Dock = DockStyle.Fill };

            this.Controls.Add(_sftpPanel);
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

        public void PrefillConnection(string? host, int port, string? username, string? localPath = null, string? remotePath = null)
        {
            if (string.IsNullOrWhiteSpace(_hostBox.Text) && !string.IsNullOrWhiteSpace(host))
            {
                _hostBox.Text = host;
            }
            if (port >= 1 && port <= 65535 && _portBox.Value == 22)
            {
                _portBox.Value = port;
            }
            if (string.IsNullOrWhiteSpace(_userBox.Text) && !string.IsNullOrWhiteSpace(username))
            {
                _userBox.Text = username;
            }
            if (!string.IsNullOrWhiteSpace(localPath)) _initialLocalDir = localPath;
            if (!string.IsNullOrWhiteSpace(remotePath)) _initialRemoteDir = remotePath;
        }

        private void BrowseKey()
        {
            using var dlg = new OpenFileDialog
            {
                Title = "Select OpenSSH Private Key",
                Filter = "Key Files (*.pem;*.key;id_*;*.ppk)|*.pem;*.key;id_*;*.ppk|All Files (*.*)|*.*"
            };
            if (dlg.ShowDialog(this) == DialogResult.OK)
            {
                _keyBox.Text = dlg.FileName;
            }
        }

        private async Task ToggleConnectAsync()
        {
            if (_session != null)
            {
                await DisconnectAsync();
                return;
            }

            string host = _hostBox.Text.Trim();
            int port = (int)_portBox.Value;
            string user = _userBox.Text.Trim();
            string? keyPath = string.IsNullOrWhiteSpace(_keyBox.Text) ? null : _keyBox.Text.Trim();
            string? manualSecret = string.IsNullOrEmpty(_passwordBox.Text) ? null : _passwordBox.Text;

            byte[]? vaultKeyBytes = null;
            string? vaultSecret = null;

            try
            {
                if (_vault != null && _vault.IsUnlocked && _vaultBox.SelectedIndex > 0)
                {
                    string? refId = _vaultBox.SelectedItem?.ToString();
                    if (!string.IsNullOrEmpty(refId))
                    {
                        using CredentialSecret? cred = _vault.GetSecret(refId);
                        if (cred != null)
                        {
                            if (cred.Kind == CredentialKind.PrivateKeyContent)
                            {
                                vaultKeyBytes = cred.AsSpan().ToArray();
                            }
                            else if (cred.Kind == CredentialKind.PrivateKeyPath && keyPath == null)
                            {
                                keyPath = cred.CopyAsUtf8String();
                            }
                            else
                            {
                                vaultSecret = cred.CopyAsUtf8String();
                            }
                        }
                    }
                }

                if (string.IsNullOrWhiteSpace(host) || string.IsNullOrWhiteSpace(user))
                {
                    _statusLabel.Text = "Enter SSH host and username.";
                    _statusLabel.ForeColor = Color.IndianRed;
                    return;
                }

                _btnConnect.Enabled = false;
                _statusLabel.Text = "Connecting...";
                _statusLabel.ForeColor = ModernTheme.Palette.TextSecondary;

                string? secret = manualSecret ?? vaultSecret;
                bool hasKey = (vaultKeyBytes != null && vaultKeyBytes.Length > 0) || !string.IsNullOrWhiteSpace(keyPath);
                string? password = hasKey ? null : secret;
                string? passphrase = hasKey ? secret : null;

                var session = SshNetSftpSession.Create(host, port, user, keyPath, password, passphrase, vaultKeyBytes);
                await session.ConnectAsync();
                _session = session;
                _passwordBox.Clear();
                _btnConnect.Text = "Disconnect";
                _statusLabel.Text = $"Connected: {user}@{host}:{port}";
                _statusLabel.ForeColor = Color.MediumSeaGreen;
                await _sftpPanel.AttachAsync(session, _initialRemoteDir, _initialLocalDir);
            }
            catch (Exception ex)
            {
                _statusLabel.Text = "Failed: " + SensitiveDataRedactor.Redact(ex.Message);
                _statusLabel.ForeColor = Color.IndianRed;
            }
            finally
            {
                if (vaultKeyBytes != null) CryptographicOperations.ZeroMemory(vaultKeyBytes);
                _btnConnect.Enabled = true;
            }
        }

        private async Task DisconnectAsync()
        {
            _btnConnect.Enabled = false;
            try
            {
                _sftpPanel.Detach();
                SshNetSftpSession? old = _session;
                _session = null;
                if (old != null)
                {
                    await old.DisposeAsync();
                }
                _btnConnect.Text = "Connect";
                _statusLabel.Text = "Disconnected";
                _statusLabel.ForeColor = ModernTheme.Palette.TextSecondary;
            }
            finally
            {
                _btnConnect.Enabled = true;
            }
        }

        protected override void OnFormClosed(FormClosedEventArgs e)
        {
            SshNetSftpSession? old = _session;
            _session = null;
            if (old != null)
            {
                _ = Task.Run(async () => { try { await old.DisposeAsync(); } catch { } });
            }
            base.OnFormClosed(e);
        }
    }
}
