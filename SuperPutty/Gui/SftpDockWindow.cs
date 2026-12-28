#nullable enable
/*
 * Copyright (c) 2009 - 2023 Jim Radford https://www.jimradford.com/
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
    /// Document-tab FileZilla-style SFTP browser window (opens as a full-width tab alongside
    /// terminal tabs, and can also be dragged to dock left/right if desired). Features a responsive,
    /// collapsible 2-row connection bar, Vault key/password support (in-memory PrivateKeyContent
    /// blobs — zero temp files written to disk), and automatic remote home directory opening.
    /// </summary>
    public sealed class SftpDockWindow : ToolWindowDocument
    {
        private readonly TableLayoutPanel _connFields;
        private readonly TextBox _hostBox;
        private readonly NumericUpDown _portBox;
        private readonly TextBox _userBox;
        private readonly TextBox _keyBox;
        private readonly TextBox _passwordBox;
        private readonly ComboBox _vaultBox;
        private readonly Button _btnUnlockVault;
        private readonly Button _btnConnect;
        private readonly Button _btnToggleConn;
        private readonly Panel _statusDot;
        private readonly Label _statusLabel;
        private readonly SftpSidePanel _sftpPanel;

        private AesGcmArgon2Vault? _vault;
        private SshNetSftpSession? _session;
        private string? _initialLocalDir;
        private string? _initialRemoteDir;
        private string? _sessionDisplayName;
        private string? _vaultPopulatedKeyPath;

        public Func<Task<bool>>? UnlockVaultRequested { get; set; }

        public string? SessionDisplayName
        {
            get => _sessionDisplayName;
            set
            {
                _sessionDisplayName = string.IsNullOrWhiteSpace(value) ? null : value.Trim();
                UpdateTabTitle();
            }
        }

        private void UpdateTabTitle()
        {
            string label = !string.IsNullOrWhiteSpace(_sessionDisplayName)
                ? _sessionDisplayName!
                : _hostBox.Text.Trim();
            this.TabText = string.IsNullOrWhiteSpace(label) ? "SFTP" : $"SFTP: {label}";
            this.Text = string.IsNullOrWhiteSpace(label) ? "SFTP Browser" : $"SFTP — {label}";
        }

        public SftpDockWindow()
        {
            ModernPalette p = ModernTheme.Palette;
            this.DoubleBuffered = true;
            this.Text = "SFTP Browser";
            this.TabText = "SFTP";
            this.BackColor = p.SurfaceBg;
            this.ForeColor = p.TextPrimary;

            var header = new Panel
            {
                Dock = DockStyle.Top,
                AutoSize = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink,
                BackColor = p.SurfaceAltBg,
                Padding = new Padding(8, 6, 8, 6)
            };

            var stack = new TableLayoutPanel
            {
                Dock = DockStyle.Top,
                AutoSize = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink,
                ColumnCount = 1,
                RowCount = 2,
                Margin = Padding.Empty
            };
            stack.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            stack.RowStyles.Add(new RowStyle(SizeType.AutoSize));

            // Row A: Responsive 2-row connection fields (never clips at sidebar width)
            _connFields = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                AutoSize = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink,
                ColumnCount = 1,
                RowCount = 2,
                Margin = new Padding(0, 0, 0, 4)
            };

            // Sub-row 1: Host | Port | User | Connect
            var rowHost = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                AutoSize = true,
                ColumnCount = 4,
                Margin = new Padding(0, 0, 0, 4)
            };
            rowHost.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 58F));
            rowHost.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 62F));
            rowHost.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 42F));
            rowHost.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));

            _hostBox = new TextBox { Dock = DockStyle.Fill, PlaceholderText = "SSH host / IP", Margin = new Padding(0, 2, 4, 2) };
            _portBox = new NumericUpDown { Dock = DockStyle.Fill, Minimum = 1, Maximum = 65535, Value = 22, Margin = new Padding(0, 2, 4, 2) };
            _userBox = new TextBox { Dock = DockStyle.Fill, PlaceholderText = "Username", Margin = new Padding(0, 2, 4, 2) };
            _btnConnect = new Button
            {
                Text = "Connect",
                Tag = "primary",
                AutoSize = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink,
                MinimumSize = new Size(76, 26),
                Padding = new Padding(8, 1, 8, 1),
                FlatStyle = FlatStyle.Flat,
                BackColor = p.Accent,
                ForeColor = p.AccentText,
                Margin = new Padding(0, 1, 0, 1)
            };
            _btnConnect.FlatAppearance.BorderSize = 0;
            _btnConnect.Click += async (s, e) => await ToggleConnectAsync();

            rowHost.Controls.Add(_hostBox, 0, 0);
            rowHost.Controls.Add(_portBox, 1, 0);
            rowHost.Controls.Add(_userBox, 2, 0);
            rowHost.Controls.Add(_btnConnect, 3, 0);

            // Sub-row 2: Labeled Auth controls — Vault | Unlock | Key + Browse | Pass
            var rowAuth = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                AutoSize = true,
                ColumnCount = 6,
                Margin = Padding.Empty
            };
            rowAuth.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 32F));
            rowAuth.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            rowAuth.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            rowAuth.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 36F));
            rowAuth.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            rowAuth.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 32F));

            _vaultBox = new ComboBox { Dock = DockStyle.Fill, DropDownStyle = ComboBoxStyle.DropDownList, Margin = new Padding(0, 2, 4, 2) };
            _vaultBox.SelectedIndexChanged += OnVaultSelectionChanged;

            _btnUnlockVault = new Button
            {
                Text = "Unlock",
                AutoSize = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink,
                FlatStyle = FlatStyle.Flat,
                Font = new Font("Segoe UI", 8F, FontStyle.Bold),
                Cursor = Cursors.Hand,
                BackColor = p.IsDark ? Color.FromArgb(46, 40, 20) : Color.FromArgb(254, 243, 199),
                ForeColor = p.IsDark ? Color.FromArgb(251, 191, 36) : Color.FromArgb(146, 64, 14),
                Padding = new Padding(6, 0, 6, 0),
                Margin = new Padding(0, 1, 8, 1),
                Visible = false
            };
            _btnUnlockVault.FlatAppearance.BorderSize = 1;
            _btnUnlockVault.FlatAppearance.BorderColor = Color.FromArgb(217, 119, 6);
            _btnUnlockVault.Click += async (s, e) => await UnlockVaultInlineAsync();

            var lblKey = new Label { Text = "Key:", AutoSize = true, Anchor = AnchorStyles.Left, ForeColor = p.TextMuted, Margin = new Padding(0, 5, 3, 2) };
            _keyBox = new TextBox { Dock = DockStyle.Fill, PlaceholderText = "OpenSSH key (opt.)", Margin = new Padding(0, 2, 2, 2) };
            var btnBrowse = new Button
            {
                Text = "Browse",
                AutoSize = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink,
                FlatStyle = FlatStyle.Flat,
                Font = new Font("Segoe UI", 8F),
                Cursor = Cursors.Hand,
                BackColor = p.SurfaceBg,
                ForeColor = p.TextPrimary,
                Padding = new Padding(6, 0, 6, 0),
                Margin = new Padding(0, 1, 10, 1)
            };
            btnBrowse.FlatAppearance.BorderSize = 1;
            btnBrowse.FlatAppearance.BorderColor = p.BorderSoft;
            btnBrowse.FlatAppearance.MouseOverBackColor = p.HoverBg;
            btnBrowse.Click += (s, e) => BrowseKey();
            _passwordBox = new TextBox { Dock = DockStyle.Fill, UseSystemPasswordChar = true, PlaceholderText = "Password / passphrase", Margin = new Padding(0, 2, 0, 2) };

            rowAuth.Controls.Add(_vaultBox, 0, 0);
            rowAuth.Controls.Add(_btnUnlockVault, 1, 0);
            rowAuth.Controls.Add(lblKey, 2, 0);
            rowAuth.Controls.Add(_keyBox, 3, 0);
            rowAuth.Controls.Add(btnBrowse, 4, 0);
            rowAuth.Controls.Add(_passwordBox, 5, 0);

            _connFields.Controls.Add(rowHost, 0, 0);
            _connFields.Controls.Add(rowAuth, 0, 1);

            // Row B: Status bar with colored indicator dot + collapse/expand connection toggle
            var statusRow = new Panel
            {
                Dock = DockStyle.Fill,
                Height = 26,
                Margin = Padding.Empty,
                Padding = Padding.Empty
            };

            _statusDot = new Panel
            {
                Width = 8,
                Height = 8,
                BackColor = p.TextMuted,
                Location = new Point(2, 9)
            };
            _btnToggleConn = new Button
            {
                Text = "▴ Hide",
                Dock = DockStyle.Right,
                AutoSize = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink,
                MinimumSize = new Size(68, 22),
                Padding = new Padding(6, 0, 6, 0),
                Font = new Font("Segoe UI", 7.75F),
                FlatStyle = FlatStyle.Flat,
                Cursor = Cursors.Hand,
                BackColor = p.SurfaceBg,
                ForeColor = p.TextSecondary,
                Margin = Padding.Empty
            };
            _btnToggleConn.FlatAppearance.BorderColor = p.BorderSoft;
            _btnToggleConn.FlatAppearance.MouseOverBackColor = p.HoverBg;
            _btnToggleConn.Click += (s, e) =>
            {
                _connFields.Visible = !_connFields.Visible;
                _btnToggleConn.Text = _connFields.Visible ? "▴ Hide" : "▾ Connection";
            };
            _statusLabel = new Label
            {
                Text = "Disconnected",
                Dock = DockStyle.Fill,
                ForeColor = p.TextSecondary,
                TextAlign = ContentAlignment.MiddleLeft,
                AutoEllipsis = true,
                Padding = new Padding(16, 0, 8, 0)
            };

            statusRow.Controls.Add(_statusDot);
            statusRow.Controls.Add(_statusLabel);
            statusRow.Controls.Add(_btnToggleConn);

            stack.Controls.Add(_connFields, 0, 0);
            stack.Controls.Add(statusRow, 0, 1);
            header.Controls.Add(stack);

            _sftpPanel = new SftpSidePanel { Dock = DockStyle.Fill };

            this.Controls.Add(_sftpPanel);
            this.Controls.Add(header);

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
            bool unlocked = _vault != null && _vault.IsUnlocked;
            _btnUnlockVault.Visible = _vault != null && !unlocked;
            _vaultBox.Items.Add(unlocked ? "(No Vault entry)" : "(Vault locked)");
            if (unlocked)
            {
                foreach (VaultEntrySummary entry in _vault!.ListEntries())
                {
                    _vaultBox.Items.Add(entry.ReferenceId);
                }
            }
            if (selected != null && _vaultBox.Items.Contains(selected))
                _vaultBox.SelectedItem = selected;
            else
                _vaultBox.SelectedIndex = 0;
        }

        private async Task UnlockVaultInlineAsync()
        {
            if (UnlockVaultRequested == null) return;
            if (await UnlockVaultRequested())
            {
                RefreshVaultEntries();
                if (_session == null)
                {
                    SetConnectionVisual(false, "Vault unlocked — pick an entry or click Connect.", Color.FromArgb(16, 185, 129));
                }
            }
        }

        private void OnVaultSelectionChanged(object? sender, EventArgs e)
        {
            if (_vault == null || !_vault.IsUnlocked || _vaultBox.SelectedIndex <= 0)
            {
                if (_vaultPopulatedKeyPath != null &&
                    string.Equals(_keyBox.Text, _vaultPopulatedKeyPath, StringComparison.Ordinal))
                {
                    _keyBox.Text = string.Empty;
                }
                _vaultPopulatedKeyPath = null;
                _keyBox.PlaceholderText = "OpenSSH key (opt.)";
                _passwordBox.PlaceholderText = "Password / passphrase";
                return;
            }

            string? refId = _vaultBox.SelectedItem?.ToString();
            if (string.IsNullOrEmpty(refId)) return;

            var summary = System.Linq.Enumerable.FirstOrDefault(_vault.ListEntries(), x => string.Equals(x.ReferenceId, refId, StringComparison.OrdinalIgnoreCase));
            if (summary == null) return;

            // Never place decrypted secrets into a visible TextBox — populate non-secret paths directly
            // and show crystal-clear placeholder & status indicators for encrypted keys and passwords.
            if (summary.Kind == CredentialKind.PrivateKeyPath)
            {
                string? keyPath = _vault.GetSecretString(refId);
                if (!string.IsNullOrWhiteSpace(keyPath))
                {
                    _keyBox.Text = keyPath;
                    _vaultPopulatedKeyPath = keyPath;
                }
                _passwordBox.PlaceholderText = "Passphrase (optional)";
                if (_session == null)
                    SetConnectionVisual(false, $"Vault key path loaded from '{refId}' — click Connect.", Color.FromArgb(16, 185, 129));
            }
            else if (summary.Kind == CredentialKind.PrivateKeyContent)
            {
                if (_vaultPopulatedKeyPath != null &&
                    string.Equals(_keyBox.Text, _vaultPopulatedKeyPath, StringComparison.Ordinal))
                {
                    _keyBox.Text = string.Empty;
                }
                _vaultPopulatedKeyPath = null;
                _keyBox.PlaceholderText = $"(encrypted Vault key: {refId})";
                _passwordBox.PlaceholderText = "Key passphrase (if any)";
                if (_session == null)
                    SetConnectionVisual(false, $"Ready — encrypted Vault key '{refId}' will authenticate in memory.", Color.FromArgb(16, 185, 129));
            }
            else
            {
                if (_vaultPopulatedKeyPath != null &&
                    string.Equals(_keyBox.Text, _vaultPopulatedKeyPath, StringComparison.Ordinal))
                {
                    _keyBox.Text = string.Empty;
                }
                _vaultPopulatedKeyPath = null;
                _keyBox.PlaceholderText = "OpenSSH key (opt.)";
                _passwordBox.PlaceholderText = $"••••• (from Vault: {refId})";
                if (_session == null)
                {
                    bool hasKey = !string.IsNullOrWhiteSpace(_keyBox.Text);
                    string msg = hasKey
                        ? $"Ready — Vault '{refId}' will be used as passphrase for the Key above (clear Key box to use as SSH password)."
                        : $"Ready — Vault secret '{refId}' will authenticate on Connect.";
                    SetConnectionVisual(false, msg, Color.FromArgb(16, 185, 129));
                }
            }
        }

        public void SelectVaultEntry(string? referenceId)
        {
            if (IsDisposed || string.IsNullOrWhiteSpace(referenceId)) return;
            RefreshVaultEntries();
            if (_vaultBox.Items.Contains(referenceId))
                _vaultBox.SelectedItem = referenceId;
        }

        public void PrefillConnection(string? host, int port, string? username, string? localPath = null, string? remotePath = null)
        {
            LoadFromSession(host, port, username, keyPath: null, localPath: localPath, remotePath: remotePath, vaultRefId: null, autoConnect: false);
        }

        /// <summary>
        /// Loads a saved session (including PuTTY registry profile values) into the SFTP Browser,
        /// replacing stale values when switching sessions, and automatically connects whenever
        /// credentials (an unlocked Vault entry or a usable key file) are available.
        /// </summary>
        public void LoadFromSession(
            string? host,
            int port,
            string? username,
            string? keyPath,
            string? localPath,
            string? remotePath,
            string? vaultRefId,
            bool autoConnect)
        {
            bool alreadySameConnected = _session != null &&
                _session.IsConnected &&
                string.Equals(_hostBox.Text.Trim(), (host ?? string.Empty).Trim(), StringComparison.OrdinalIgnoreCase) &&
                string.Equals(_userBox.Text.Trim(), (username ?? string.Empty).Trim(), StringComparison.Ordinal);

            if (alreadySameConnected) return;

            if (!string.IsNullOrWhiteSpace(host)) _hostBox.Text = host.Trim();
            UpdateTabTitle();
            _portBox.Value = (port >= 1 && port <= 65535) ? port : 22;
            if (!string.IsNullOrWhiteSpace(username)) _userBox.Text = username.Trim();
            if (!string.IsNullOrWhiteSpace(keyPath)) _keyBox.Text = keyPath.Trim();
            _initialLocalDir = !string.IsNullOrWhiteSpace(localPath) ? localPath : null;
            _initialRemoteDir = !string.IsNullOrWhiteSpace(remotePath) ? remotePath : null;

            RefreshVaultEntries();
            if (!string.IsNullOrWhiteSpace(vaultRefId) && _vaultBox.Items.Contains(vaultRefId))
            {
                _vaultBox.SelectedItem = vaultRefId;
            }

            if (!autoConnect || _session != null) return;

            bool hasVaultReady = _vault != null && _vault.IsUnlocked && _vaultBox.SelectedIndex > 0;
            bool hasKeyFile = !string.IsNullOrWhiteSpace(_keyBox.Text) && System.IO.File.Exists(_keyBox.Text.Trim());

            if (string.IsNullOrWhiteSpace(_hostBox.Text) || string.IsNullOrWhiteSpace(_userBox.Text))
            {
                _connFields.Visible = true;
                _btnToggleConn.Text = "▴ Hide";
                SetConnectionVisual(false, "Saved session has no host/username — enter details to connect.", ModernTheme.Palette.TextSecondary);
                return;
            }

            if (hasVaultReady)
            {
                _ = ToggleConnectAsync();
                return;
            }

            if (hasKeyFile)
            {
                string kp = _keyBox.Text.Trim();
                if (kp.EndsWith(".ppk", StringComparison.OrdinalIgnoreCase))
                {
                    _connFields.Visible = true;
                    _btnToggleConn.Text = "▴ Hide";
                    SetConnectionVisual(false, "PuTTY .ppk key detected — pick an OpenSSH key, unlock Vault, or enter password.", Color.FromArgb(217, 119, 6));
                    return;
                }
                _ = ToggleConnectAsync();
                return;
            }

            if (!string.IsNullOrWhiteSpace(vaultRefId) && (_vault == null || !_vault.IsUnlocked))
            {
                _connFields.Visible = true;
                _btnToggleConn.Text = "▴ Hide";
                SetConnectionVisual(false, $"Unlock Vault to auto-connect using '{vaultRefId}'.", Color.FromArgb(217, 119, 6));
                return;
            }

            _connFields.Visible = true;
            _btnToggleConn.Text = "▴ Hide";
            SetConnectionVisual(false, $"Loaded {_userBox.Text}@{_hostBox.Text}:{_portBox.Value} — select Vault / key / password to connect.", ModernTheme.Palette.TextSecondary);
        }

        private void BrowseKey()
        {
            using var dlg = new OpenFileDialog
            {
                Title = "Select OpenSSH Private Key",
                Filter = "Key Files (*.pem;*.key;id_*;*.ppk)|*.pem;*.key;id_*;*.ppk|All Files (*.*)|*.*"
            };
            if (dlg.ShowDialog(this) == DialogResult.OK)
                _keyBox.Text = dlg.FileName;
        }

        private void SetConnectionVisual(bool connected, string message, Color color)
        {
            ModernPalette p = ModernTheme.Palette;
            _statusDot.BackColor = color;
            _statusLabel.Text = message;
            _statusLabel.ForeColor = connected ? Color.FromArgb(16, 185, 129) : color;
            UpdateTabTitle();
            _btnConnect.Text = connected ? "Disconnect" : "Connect";
            if (connected)
            {
                _btnConnect.BackColor = p.SurfaceBg;
                _btnConnect.ForeColor = Color.FromArgb(220, 53, 69);
                _btnConnect.FlatAppearance.BorderSize = 1;
                _btnConnect.FlatAppearance.BorderColor = Color.FromArgb(220, 53, 69);
                _btnConnect.FlatAppearance.MouseOverBackColor = p.IsDark ? Color.FromArgb(68, 28, 32) : Color.FromArgb(254, 242, 242);
                _btnConnect.FlatAppearance.MouseDownBackColor = p.IsDark ? Color.FromArgb(88, 32, 38) : Color.FromArgb(254, 226, 226);
            }
            else
            {
                _btnConnect.BackColor = p.Accent;
                _btnConnect.ForeColor = p.AccentText;
                _btnConnect.FlatAppearance.BorderSize = 0;
                _btnConnect.FlatAppearance.MouseOverBackColor = p.AccentHover;
                _btnConnect.FlatAppearance.MouseDownBackColor = p.Accent;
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
                                vaultKeyBytes = cred.AsSpan().ToArray();
                            else if (cred.Kind == CredentialKind.PrivateKeyPath && keyPath == null)
                                keyPath = cred.CopyAsUtf8String();
                            else
                                vaultSecret = cred.CopyAsUtf8String();
                        }
                    }
                }

                if (string.IsNullOrWhiteSpace(host) || string.IsNullOrWhiteSpace(user))
                {
                    SetConnectionVisual(false, "Enter SSH host and username.", Color.FromArgb(248, 113, 113));
                    return;
                }

                _btnConnect.Enabled = false;
                SetConnectionVisual(false, $"Connecting to {user}@{host}:{port}...", ModernTheme.Palette.TextSecondary);

                string? secret = manualSecret ?? vaultSecret;
                bool hasKey = (vaultKeyBytes != null && vaultKeyBytes.Length > 0) || !string.IsNullOrWhiteSpace(keyPath);
                string? password = hasKey ? null : secret;
                string? passphrase = hasKey ? secret : null;

                var session = SshNetSftpSession.Create(host, port, user, keyPath, password, passphrase, vaultKeyBytes);
                await session.ConnectAsync();
                _session = session;
                _passwordBox.Clear();
                SetConnectionVisual(true, $"Connected: {user}@{host}:{port}", Color.FromArgb(16, 185, 129));
                _connFields.Visible = false;
                _btnToggleConn.Text = "▾ Connection";
                _sftpPanel.SetAuditContext($"{host}:{port}", _sessionDisplayName ?? host, string.Empty, user);
                await _sftpPanel.AttachAsync(session, _initialRemoteDir, _initialLocalDir);
            }
            catch (Exception ex)
            {
                SetConnectionVisual(false, "Failed: " + SensitiveDataRedactor.Redact(ex.Message), Color.FromArgb(248, 113, 113));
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
                if (old != null) await old.DisposeAsync();
                SetConnectionVisual(false, "Disconnected", ModernTheme.Palette.TextMuted);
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
