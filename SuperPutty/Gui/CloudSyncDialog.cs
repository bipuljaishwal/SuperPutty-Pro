/*
 * Copyright (c) 2009 - 2023 Jim Radford https://www.jimradford.com/
 * Copyright (c) 2026 Bipul Jaishwal (SuperPutty Pro)
 * Licensed under the MIT License (see License.txt).
 */

#nullable enable
using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Forms;
using SuperPutty.Core.Sync;
using SuperPutty.Security.Sync;
using SuperPutty.Utils;
using SuperPutty.Windows.Sync;

namespace SuperPutty.Gui
{
    /// <summary>
    /// Zero-knowledge Cloud Sync dialog supporting Microsoft OneDrive, Google Drive,
    /// and zero-OAuth local OneDrive / Google Drive synced folders (.spbundle.enc).
    /// </summary>
    public sealed class CloudSyncDialog : Form
    {
        private readonly ComboBox _providerCombo;
        private readonly Panel _localPanel;
        private readonly Panel _oauthPanel;
        private readonly TextBox _folderBox;
        private readonly TextBox _clientIdBox;
        private readonly Label _authBadge;
        private readonly Button _btnSignIn;
        private readonly Button _btnSignOut;
        private readonly TextBox _passphraseBox;
        private readonly CheckBox _chkIncludeVault;
        private readonly CheckBox _chkAutoSync;
        private readonly Label _statusLabel;
        private readonly Label _lastSyncLabel;
        private readonly Button _btnSyncNow;
        private readonly Button _btnRestoreAll;

        private readonly CloudSyncSettings _settings;
        private ICloudSyncProvider? _activeProvider;
        private bool _busy;

        public CloudSyncDialog()
        {
            _settings = CloudSyncCoordinator.LoadSettings();

            Text = "Encrypted Cloud Sync (OneDrive & Google Drive)";
            StartPosition = FormStartPosition.CenterParent;
            FormBorderStyle = FormBorderStyle.Sizable;
            MaximizeBox = false;
            MinimizeBox = false;
            ShowInTaskbar = false;
            AutoScaleMode = AutoScaleMode.Dpi;
            MinimumSize = new Size(580, 470);
            ClientSize = new Size(640, 520);
            Font = new Font("Segoe UI", 9F);

            ModernPalette p = ModernTheme.Palette;

            // Header banner
            var banner = new Panel { Dock = DockStyle.Top, Height = 58, Padding = new Padding(18, 10, 18, 10), BackColor = p.SurfaceAltBg };
            var lblTitle = new Label
            {
                Text = "Zero-Knowledge Encrypted Sync (.spbundle.enc)",
                Font = new Font("Segoe UI", 11F, FontStyle.Bold),
                AutoSize = true,
                Location = new Point(18, 9)
            };
            var lblSub = new Label
            {
                Text = "Encrypted locally with AES-256-GCM + Argon2id before leaving this PC. OneDrive & Google Drive never see hostnames or keys.",
                Font = new Font("Segoe UI", 8.25F),
                ForeColor = p.TextMuted,
                AutoSize = true,
                Location = new Point(18, 32)
            };
            banner.Controls.Add(lblTitle);
            banner.Controls.Add(lblSub);

            // Scrollable body
            var body = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                AutoScroll = true,
                ColumnCount = 1,
                Padding = new Padding(18, 12, 18, 8)
            };
            body.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));

            // Provider picker row
            var provRow = new TableLayoutPanel { Dock = DockStyle.Top, AutoSize = true, ColumnCount = 2, Margin = new Padding(0, 0, 0, 10) };
            provRow.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 110F));
            provRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
            provRow.Controls.Add(new Label { Text = "Provider:", AutoSize = true, Anchor = AnchorStyles.Left, Margin = new Padding(0, 4, 8, 2) }, 0, 0);
            _providerCombo = new ComboBox { Dock = DockStyle.Fill, DropDownStyle = ComboBoxStyle.DropDownList };
            _providerCombo.Items.AddRange(new object[]
            {
                "Local OneDrive / Google Drive Folder (Zero Setup)",
                "Microsoft OneDrive (AppFolder OAuth PKCE)",
                "Google Drive (appDataFolder OAuth PKCE)"
            });
            _providerCombo.SelectedIndex = _settings.ProviderId switch
            {
                "onedrive" => 1,
                "google-drive" => 2,
                _ => 0
            };
            _providerCombo.SelectedIndexChanged += (s, e) => OnProviderChanged();
            provRow.Controls.Add(_providerCombo, 1, 0);

            // Local synced folder panel
            _localPanel = new Panel { Dock = DockStyle.Top, AutoSize = true, Padding = new Padding(0, 0, 0, 8) };
            var localTbl = new TableLayoutPanel { Dock = DockStyle.Top, AutoSize = true, ColumnCount = 3, Margin = Padding.Empty };
            localTbl.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 110F));
            localTbl.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
            localTbl.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            localTbl.Controls.Add(new Label { Text = "Synced Folder:", AutoSize = true, Anchor = AnchorStyles.Left, Margin = new Padding(0, 4, 8, 2) }, 0, 0);
            _folderBox = new TextBox { Dock = DockStyle.Fill, Text = _settings.LocalFolderPath, PlaceholderText = "Select your OneDrive or Google Drive synced folder..." };
            var btnBrowse = new Button { Text = "Browse...", AutoSize = true, FlatStyle = FlatStyle.Flat, Padding = new Padding(8, 2, 8, 2), Margin = new Padding(6, 0, 0, 0) };
            btnBrowse.Click += (s, e) =>
            {
                using var fbd = new FolderBrowserDialog { Description = "Select your OneDrive or Google Drive synced folder" };
                if (fbd.ShowDialog(this) == DialogResult.OK)
                {
                    _folderBox.Text = fbd.SelectedPath;
                    SaveSettingsFromUi();
                    RefreshAuthBadge();
                }
            };
            localTbl.Controls.Add(_folderBox, 1, 0);
            localTbl.Controls.Add(btnBrowse, 2, 0);

            var detectFlow = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true, WrapContents = true, Margin = new Padding(110, 4, 0, 2) };
            foreach (var det in LocalFolderSyncProvider.DetectDefaultSyncedFolders())
            {
                string captured = det.Path;
                var b = new Button { Text = $"Use {det.Label}", AutoSize = true, FlatStyle = FlatStyle.Flat, Font = new Font("Segoe UI", 8F), Padding = new Padding(6, 1, 6, 1), Margin = new Padding(0, 0, 6, 2) };
                b.Click += (s, e) =>
                {
                    _folderBox.Text = captured;
                    SaveSettingsFromUi();
                    RefreshAuthBadge();
                };
                detectFlow.Controls.Add(b);
            }
            _localPanel.Controls.Add(detectFlow);
            _localPanel.Controls.Add(localTbl);

            // OAuth PKCE panel (OneDrive / Google Drive)
            _oauthPanel = new Panel { Dock = DockStyle.Top, AutoSize = true, Padding = new Padding(0, 0, 0, 8) };
            var oaTbl = new TableLayoutPanel { Dock = DockStyle.Top, AutoSize = true, ColumnCount = 2, Margin = Padding.Empty };
            oaTbl.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 110F));
            oaTbl.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
            oaTbl.Controls.Add(new Label { Text = "OAuth Client ID:", AutoSize = true, Anchor = AnchorStyles.Left, Margin = new Padding(0, 4, 8, 2) }, 0, 0);
            _clientIdBox = new TextBox { Dock = DockStyle.Fill, PlaceholderText = "Public Desktop App Client ID (no client secret needed)" };
            oaTbl.Controls.Add(_clientIdBox, 1, 0);

            var authBar = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true, WrapContents = true, Margin = new Padding(110, 6, 0, 2) };
            _btnSignIn = new Button { Text = "Sign In (Browser)", AutoSize = true, FlatStyle = FlatStyle.Flat, Tag = "primary", Padding = new Padding(10, 3, 10, 3), Margin = new Padding(0, 0, 8, 2) };
            _btnSignIn.Click += async (s, e) => await SignInAsync();
            _btnSignOut = new Button { Text = "Sign Out", AutoSize = true, FlatStyle = FlatStyle.Flat, Padding = new Padding(10, 3, 10, 3), Margin = new Padding(0, 0, 10, 2) };
            _btnSignOut.Click += async (s, e) => await SignOutAsync();
            _authBadge = new Label { Text = "Not signed in", AutoSize = true, Font = new Font("Segoe UI", 8.5F, FontStyle.Bold), Margin = new Padding(2, 6, 0, 0) };
            authBar.Controls.AddRange(new Control[] { _btnSignIn, _btnSignOut, _authBadge });

            _oauthPanel.Controls.Add(authBar);
            _oauthPanel.Controls.Add(oaTbl);

            // Passphrase & Options card
            var cryptoTbl = new TableLayoutPanel { Dock = DockStyle.Top, AutoSize = true, ColumnCount = 2, Margin = new Padding(0, 8, 0, 8) };
            cryptoTbl.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 110F));
            cryptoTbl.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
            cryptoTbl.Controls.Add(new Label { Text = "Sync Passphrase:", AutoSize = true, Anchor = AnchorStyles.Left, Margin = new Padding(0, 4, 8, 2) }, 0, 0);
            _passphraseBox = new TextBox
            {
                Dock = DockStyle.Fill,
                UseSystemPasswordChar = true,
                Text = CloudSyncCoordinator.SessionSyncPassphrase ?? string.Empty,
                PlaceholderText = "Strong passphrase (kept only in memory — never saved to disk)"
            };
            cryptoTbl.Controls.Add(_passphraseBox, 1, 0);

            _chkIncludeVault = new CheckBox
            {
                Text = "Include Encrypted Vault Keys (.spvault.json — off by default for extra separation)",
                AutoSize = true,
                Checked = _settings.IncludeVaultKeys,
                Margin = new Padding(110, 8, 0, 2)
            };
            _chkAutoSync = new CheckBox
            {
                Text = "Auto-Sync encrypted bundle on Save (while passphrase stays in memory)",
                AutoSize = true,
                Checked = _settings.AutoSyncOnSave,
                Margin = new Padding(110, 4, 0, 6)
            };

            _lastSyncLabel = new Label
            {
                Text = _settings.LastSyncUtc.HasValue ? $"Last synced: {_settings.LastSyncUtc.Value.ToLocalTime():g}" : "Last synced: Never",
                AutoSize = true,
                ForeColor = p.TextMuted,
                Font = new Font("Segoe UI", 8.25F),
                Margin = new Padding(110, 2, 0, 4)
            };

            _statusLabel = new Label
            {
                Text = "Ready — configure provider and passphrase above.",
                AutoSize = true,
                MaximumSize = new Size(580, 0),
                ForeColor = p.TextSecondary,
                Font = new Font("Segoe UI", 8.5F),
                Margin = new Padding(0, 8, 0, 4)
            };

            body.Controls.Add(provRow);
            body.Controls.Add(_localPanel);
            body.Controls.Add(_oauthPanel);
            body.Controls.Add(cryptoTbl);
            body.Controls.Add(_chkIncludeVault);
            body.Controls.Add(_chkAutoSync);
            body.Controls.Add(_lastSyncLabel);
            body.Controls.Add(_statusLabel);

            // Footer action buttons
            var footer = new FlowLayoutPanel
            {
                Dock = DockStyle.Bottom,
                AutoSize = true,
                FlowDirection = FlowDirection.RightToLeft,
                Padding = new Padding(18, 10, 18, 12),
                BackColor = p.SurfaceAltBg
            };
            var btnClose = new Button { Text = "Close", DialogResult = DialogResult.Cancel, Size = new Size(84, 32), Margin = new Padding(8, 0, 0, 0) };
            _btnSyncNow = new Button { Text = "Sync Now", Tag = "primary", Size = new Size(104, 32), Margin = new Padding(8, 0, 0, 0) };
            _btnSyncNow.Click += async (s, e) => await SyncNowAsync();
            _btnRestoreAll = new Button { Text = "Restore Everything (New Laptop)", Size = new Size(210, 32), Margin = new Padding(8, 0, 0, 0) };
            _btnRestoreAll.Click += async (s, e) => await RestoreEverythingAsync();

            footer.Controls.Add(btnClose);
            footer.Controls.Add(_btnSyncNow);
            footer.Controls.Add(_btnRestoreAll);

            Controls.Add(body);
            Controls.Add(footer);
            Controls.Add(banner);
            CancelButton = btnClose;

            ModernTheme.ApplyTheme(this);
            ModernTheme.EnsureDialogFitsScreen(this);
            OnProviderChanged();
        }

        private string SelectedProviderId => _providerCombo.SelectedIndex switch
        {
            1 => "onedrive",
            2 => "google-drive",
            _ => "local-folder"
        };

        private void OnProviderChanged()
        {
            string pid = SelectedProviderId;
            bool isLocal = pid == "local-folder";
            _localPanel.Visible = isLocal;
            _oauthPanel.Visible = !isLocal;

            if (pid == "onedrive") _clientIdBox.Text = _settings.OneDriveClientId;
            else if (pid == "google-drive") _clientIdBox.Text = _settings.GoogleDriveClientId;

            _activeProvider = BuildProvider();
            RefreshAuthBadge();
        }

        private ICloudSyncProvider BuildProvider()
        {
            string pid = SelectedProviderId;
            return pid switch
            {
                "onedrive" => new OneDriveSyncProvider(_clientIdBox.Text.Trim()),
                "google-drive" => new GoogleDriveSyncProvider(_clientIdBox.Text.Trim()),
                _ => new LocalFolderSyncProvider(_folderBox.Text.Trim())
            };
        }

        private void SaveSettingsFromUi()
        {
            string pid = SelectedProviderId;
            _settings.ProviderId = pid;
            _settings.LocalFolderPath = _folderBox.Text.Trim();
            if (pid == "onedrive") _settings.OneDriveClientId = _clientIdBox.Text.Trim();
            else if (pid == "google-drive") _settings.GoogleDriveClientId = _clientIdBox.Text.Trim();
            _settings.IncludeVaultKeys = _chkIncludeVault.Checked;
            _settings.AutoSyncOnSave = _chkAutoSync.Checked;
            CloudSyncCoordinator.SaveSettings(_settings);
        }

        private void RefreshAuthBadge()
        {
            bool signedIn = _activeProvider?.IsSignedIn == true;
            _authBadge.Text = signedIn
                ? $"● Connected: {_activeProvider?.AccountLabel ?? "Ready"}"
                : "○ Not signed in";
            _authBadge.ForeColor = signedIn ? Color.FromArgb(16, 185, 129) : Color.FromArgb(245, 158, 11);
            _btnSignOut.Enabled = signedIn;
        }

        private async Task SignInAsync()
        {
            if (_busy) return;
            SetBusy(true, "Opening browser for OAuth 2.0 + PKCE sign-in...");
            try
            {
                SaveSettingsFromUi();
                _activeProvider = BuildProvider();
                bool ok = await _activeProvider.SignInAsync();
                RefreshAuthBadge();
                SetStatus(ok ? "Signed in successfully." : "Sign-in cancelled or failed.", !ok);
            }
            catch (Exception ex)
            {
                SetStatus("Sign-in failed: " + ex.Message, isError: true);
            }
            finally
            {
                SetBusy(false);
            }
        }

        private async Task SignOutAsync()
        {
            if (_busy || _activeProvider == null) return;
            await _activeProvider.SignOutAsync();
            RefreshAuthBadge();
            SetStatus("Signed out and DPAPI refresh token cleared.", isError: false);
        }

        private async Task SyncNowAsync()
        {
            if (_busy) return;
            string passphrase = _passphraseBox.Text;
            if (passphrase.Length < 8)
            {
                SetStatus("Enter a sync passphrase (at least 8 characters).", isError: true);
                return;
            }

            SetBusy(true, "Encrypting and syncing...");
            try
            {
                SaveSettingsFromUi();
                CloudSyncCoordinator.SessionSyncPassphrase = passphrase;
                _activeProvider = BuildProvider();

                if (SelectedProviderId == "local-folder")
                {
                    await _activeProvider.SignInAsync();
                }

                SyncBundlePayload local = CloudSyncCoordinator.BuildLocalPayload(_chkIncludeVault.Checked);
                byte[]? remoteBytes = await _activeProvider.DownloadLatestAsync();

                SyncBundlePayload finalPayload = local;
                if (remoteBytes != null && remoteBytes.Length > 0)
                {
                    SyncBundlePayload remote = SyncBundleCrypto.Decrypt(remoteBytes, passphrase);
                    SyncMergeResult merge = SyncMergeEngine.Merge(local, remote, _settings.LastSyncUtc);
                    if (merge.Conflicts.Count > 0)
                    {
                        Dictionary<string, SyncConflictResolution>? choices = PromptConflictResolution(merge.Conflicts);
                        if (choices == null)
                        {
                            SetStatus("Sync cancelled — conflicts were not resolved.", isError: false);
                            return;
                        }
                        SyncMergeEngine.ApplyConflictResolutions(merge, choices);
                    }
                    finalPayload = merge.Merged;
                }

                finalPayload.UpdatedUtc = DateTimeOffset.UtcNow;
                byte[] encrypted = SyncBundleCrypto.Encrypt(finalPayload, passphrase, _settings.DeviceId);
                await _activeProvider.UploadBundleAsync(encrypted);

                CloudSyncCoordinator.ApplyPayloadToLocal(finalPayload, restoreVaultKeys: _chkIncludeVault.Checked);
                _settings.LastSyncUtc = finalPayload.UpdatedUtc;
                CloudSyncCoordinator.SaveSettings(_settings);
                _lastSyncLabel.Text = $"Last synced: {finalPayload.UpdatedUtc.ToLocalTime():g}";
                SetStatus($"Synced {finalPayload.Sessions.Count} session(s), {finalPayload.Snippets.Count} snippet(s), {finalPayload.Layouts.Count} layout(s) ({encrypted.Length:N0} bytes encrypted).", isError: false);
            }
            catch (Exception ex)
            {
                SetStatus("Sync failed: " + ex.Message, isError: true);
            }
            finally
            {
                SetBusy(false);
            }
        }

        private async Task RestoreEverythingAsync()
        {
            if (_busy) return;
            string passphrase = _passphraseBox.Text;
            if (passphrase.Length < 8)
            {
                SetStatus("Enter your sync passphrase to decrypt the cloud backup.", isError: true);
                return;
            }

            if (MessageBox.Show(this,
                "Download and restore all sessions, folders, snippets, layouts" +
                (_chkIncludeVault.Checked ? ", and encrypted Vault keys" : "") +
                " from your cloud bundle?\n\nA .presync.bak backup of your current Sessions.XML will be kept automatically.",
                "Restore Everything (New Laptop)", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes)
            {
                return;
            }

            SetBusy(true, "Downloading and decrypting backup...");
            try
            {
                SaveSettingsFromUi();
                CloudSyncCoordinator.SessionSyncPassphrase = passphrase;
                _activeProvider = BuildProvider();

                byte[]? remoteBytes = await _activeProvider.DownloadLatestAsync();
                if (remoteBytes == null || remoteBytes.Length == 0)
                {
                    SetStatus("No encrypted sync bundle found at the selected location.", isError: true);
                    return;
                }

                SyncBundlePayload payload = SyncBundleCrypto.Decrypt(remoteBytes, passphrase);
                CloudSyncCoordinator.ApplyPayloadToLocal(payload, restoreVaultKeys: _chkIncludeVault.Checked);
                _settings.LastSyncUtc = DateTimeOffset.UtcNow;
                CloudSyncCoordinator.SaveSettings(_settings);
                _lastSyncLabel.Text = $"Last synced: {_settings.LastSyncUtc.Value.ToLocalTime():g}";
                SetStatus($"Restored {payload.Sessions.Count} session(s), {payload.Snippets.Count} snippet(s), {payload.Layouts.Count} layout(s)!", isError: false);
            }
            catch (Exception ex)
            {
                SetStatus("Restore failed: " + ex.Message, isError: true);
            }
            finally
            {
                SetBusy(false);
            }
        }

        private Dictionary<string, SyncConflictResolution>? PromptConflictResolution(List<SyncSessionConflict> conflicts)
        {
            using var dlg = new Form
            {
                Text = $"Resolve {conflicts.Count} Sync Conflict(s)",
                StartPosition = FormStartPosition.CenterParent,
                FormBorderStyle = FormBorderStyle.Sizable,
                MinimumSize = new Size(560, 320),
                ClientSize = new Size(640, 380),
                Font = new Font("Segoe UI", 9F)
            };

            var info = new Label
            {
                Dock = DockStyle.Top,
                Height = 36,
                Padding = new Padding(12, 10, 12, 4),
                Text = "Choose how to resolve each conflicting session before finishing sync:"
            };

            var list = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                AutoScroll = true,
                ColumnCount = 2,
                Padding = new Padding(12, 6, 12, 6)
            };
            list.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 68F));
            list.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 32F));

            var combos = new Dictionary<string, ComboBox>(StringComparer.OrdinalIgnoreCase);
            foreach (SyncSessionConflict c in conflicts)
            {
                var lbl = new Label
                {
                    Text = c.Description,
                    AutoSize = true,
                    MaximumSize = new Size(400, 0),
                    Margin = new Padding(0, 6, 8, 8)
                };
                var cmb = new ComboBox { Dock = DockStyle.Top, DropDownStyle = ComboBoxStyle.DropDownList, Margin = new Padding(0, 4, 0, 8) };
                cmb.Items.AddRange(new object[] { "Keep Local", "Keep Cloud", "Keep Both" });
                cmb.SelectedIndex = 2; // Safest default: never drop either edit silently.
                combos[c.SessionId] = cmb;
                list.Controls.Add(lbl);
                list.Controls.Add(cmb);
            }

            var footer = new FlowLayoutPanel
            {
                Dock = DockStyle.Bottom,
                AutoSize = true,
                FlowDirection = FlowDirection.RightToLeft,
                Padding = new Padding(12, 8, 12, 10)
            };
            var btnCancel = new Button { Text = "Cancel", DialogResult = DialogResult.Cancel, Size = new Size(84, 30) };
            var btnApply = new Button { Text = "Apply & Continue", DialogResult = DialogResult.OK, Tag = "primary", Size = new Size(130, 30) };
            footer.Controls.Add(btnCancel);
            footer.Controls.Add(btnApply);

            dlg.Controls.Add(list);
            dlg.Controls.Add(footer);
            dlg.Controls.Add(info);
            dlg.AcceptButton = btnApply;
            dlg.CancelButton = btnCancel;
            ModernTheme.ApplyTheme(dlg);
            ModernTheme.EnsureDialogFitsScreen(dlg);

            if (dlg.ShowDialog(this) != DialogResult.OK) return null;

            return combos.ToDictionary(
                kvp => kvp.Key,
                kvp => kvp.Value.SelectedIndex switch
                {
                    0 => SyncConflictResolution.KeepLocal,
                    1 => SyncConflictResolution.KeepCloud,
                    _ => SyncConflictResolution.KeepBoth
                },
                StringComparer.OrdinalIgnoreCase);
        }

        private void SetBusy(bool busy, string? msg = null)
        {
            _busy = busy;
            _btnSyncNow.Enabled = !busy;
            _btnRestoreAll.Enabled = !busy;
            _btnSignIn.Enabled = !busy;
            _providerCombo.Enabled = !busy;
            if (!string.IsNullOrWhiteSpace(msg)) SetStatus(msg, isError: false);
        }

        private void SetStatus(string message, bool isError)
        {
            _statusLabel.Text = message;
            _statusLabel.ForeColor = isError ? Color.FromArgb(239, 68, 68) : Color.FromArgb(16, 185, 129);
        }
    }
}
