#nullable enable
/*
 * Copyright (c) 2026 Bipul Jaishwal (SuperPutty Pro)
 * Licensed under the MIT License (see License.txt).
 */

using System;
using System.Drawing;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Windows.Forms;
using SuperPutty.Core.Models;
using SuperPutty.Security.Vault;
using SuperPutty.Windows.Vault;

namespace SuperPutty.Gui
{
    /// <summary>
    /// Full Credential Vault Manager dock panel: unlock/lock (Argon2id + Windows Hello + optional DPAPI login auto-unlock),
    /// store passwords/passphrases/API tokens AND full encrypted .ppk/.pem private key blobs,
    /// drag-drop key import, edit/rename, copy Ref ID/Secret, and Vault Settings (auto-lock/password rotation/backup).
    /// </summary>
    public sealed class CredentialVaultPanel : ToolWindow
    {
        private readonly AesGcmArgon2Vault _vault;
        private readonly Func<System.Threading.Tasks.Task<bool>> _unlockAction;
        private readonly Action? _openSettingsAction;
        private readonly Label _statusLabel;
        private readonly Button _btnUnlockLock;
        private readonly Button _btnSettings;
        private readonly Button _btnImportKey;
        private readonly Button _btnExportKey;
        private readonly TextBox _refIdBox;
        private readonly ComboBox _kindBox;
        private readonly TextBox _secretBox;
        private readonly Button _btnSave;
        private readonly Button _btnEdit;
        private readonly Button _btnCopyRef;
        private readonly Button _btnCopy;
        private readonly Button _btnDelete;
        private readonly ListView _listView;

        public event EventHandler? VaultStateChanged;

        public CredentialVaultPanel(
            AesGcmArgon2Vault vault,
            Func<System.Threading.Tasks.Task<bool>> unlockAction,
            Action? openSettingsAction = null)
        {
            _vault = vault ?? throw new ArgumentNullException(nameof(vault));
            _unlockAction = unlockAction ?? throw new ArgumentNullException(nameof(unlockAction));
            _openSettingsAction = openSettingsAction;

            ModernPalette p = ModernTheme.Palette;
            this.Text = "Credential Vault";
            this.TabText = "Vault";
            this.BackColor = p.SurfaceBg;
            this.ForeColor = p.TextPrimary;

            // Row 1: Lock/Unlock + Settings + Key Import/Export header
            var headerBar = new FlowLayoutPanel
            {
                Dock = DockStyle.Top,
                AutoSize = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink,
                Padding = new Padding(8, 6, 8, 4),
                BackColor = p.SurfaceAltBg,
                WrapContents = true
            };

            _btnUnlockLock = new Button
            {
                Text = "Unlock Vault",
                AutoSize = true,
                FlatStyle = FlatStyle.Flat,
                BackColor = p.Accent,
                ForeColor = p.AccentText
            };
            _btnUnlockLock.FlatAppearance.BorderSize = 0;
            _btnUnlockLock.Click += async (s, e) => await ToggleUnlockLockAsync();

            _btnImportKey = new Button { Text = "Import Key (.ppk/.pem)...", AutoSize = true, FlatStyle = FlatStyle.Flat, BackColor = p.SurfaceBg, ForeColor = p.TextPrimary };
            _btnImportKey.Click += (s, e) => ImportPrivateKeyFile();

            _btnExportKey = new Button { Text = "Export Key...", AutoSize = true, FlatStyle = FlatStyle.Flat, BackColor = p.SurfaceBg, ForeColor = p.TextPrimary };
            _btnExportKey.Click += (s, e) => ExportSelectedKey();

            _btnSettings = new Button { Text = "Vault Settings...", AutoSize = true, FlatStyle = FlatStyle.Flat, BackColor = p.SurfaceBg, ForeColor = p.TextPrimary };
            _btnSettings.Click += (s, e) => _openSettingsAction?.Invoke();

            _statusLabel = new Label
            {
                AutoSize = true,
                ForeColor = p.TextSecondary,
                Margin = new Padding(8, 6, 0, 0)
            };

            headerBar.Controls.Add(_btnUnlockLock);
            headerBar.Controls.Add(_btnImportKey);
            headerBar.Controls.Add(_btnExportKey);
            headerBar.Controls.Add(_btnSettings);
            headerBar.Controls.Add(_statusLabel);

            // Row 2: Add / Edit / Copy Ref ID / Copy Secret / Delete controls
            var editBar = new FlowLayoutPanel
            {
                Dock = DockStyle.Top,
                AutoSize = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink,
                Padding = new Padding(8, 4, 8, 6),
                BackColor = p.SurfaceAltBg,
                WrapContents = true
            };

            _refIdBox = new TextBox { Width = 136, PlaceholderText = "Entry ID (e.g. prod-ssh)" };
            _kindBox = new ComboBox
            {
                DropDownStyle = ComboBoxStyle.DropDownList,
                Width = 128,
                Items =
                {
                    CredentialKind.Password,
                    CredentialKind.Passphrase,
                    CredentialKind.PrivateKeyPath,
                    CredentialKind.PrivateKeyContent,
                    CredentialKind.ApiToken
                }
            };
            _kindBox.SelectedIndex = 0;
            _secretBox = new TextBox { Width = 140, UseSystemPasswordChar = true, PlaceholderText = "Secret value" };

            _btnSave = new Button { Text = "Save", AutoSize = true, FlatStyle = FlatStyle.Flat, BackColor = p.Accent, ForeColor = p.AccentText };
            _btnSave.FlatAppearance.BorderSize = 0;
            _btnSave.Click += (s, e) => SaveEntry();

            _btnEdit = new Button { Text = "Edit...", AutoSize = true, FlatStyle = FlatStyle.Flat, BackColor = p.SurfaceBg, ForeColor = p.TextPrimary };
            _btnEdit.Click += (s, e) => EditSelectedEntry();

            _btnCopyRef = new Button { Text = "Copy Ref ID", AutoSize = true, FlatStyle = FlatStyle.Flat, BackColor = p.SurfaceBg, ForeColor = p.TextPrimary };
            _btnCopyRef.Click += (s, e) => CopySelectedReferenceId();

            _btnCopy = new Button { Text = "Copy Secret", AutoSize = true, FlatStyle = FlatStyle.Flat, BackColor = p.SurfaceBg, ForeColor = p.TextPrimary };
            _btnCopy.Click += (s, e) => CopySelectedSecret();

            _btnDelete = new Button { Text = "Delete", AutoSize = true, FlatStyle = FlatStyle.Flat, BackColor = p.SurfaceBg, ForeColor = p.TextPrimary };
            _btnDelete.Click += (s, e) => DeleteSelectedEntry();

            editBar.Controls.Add(_refIdBox);
            editBar.Controls.Add(_kindBox);
            editBar.Controls.Add(_secretBox);
            editBar.Controls.Add(_btnSave);
            editBar.Controls.Add(_btnEdit);
            editBar.Controls.Add(_btnCopyRef);
            editBar.Controls.Add(_btnCopy);
            editBar.Controls.Add(_btnDelete);

            var ctxMenu = new ContextMenuStrip();
            ctxMenu.Items.Add("Edit Entry...", null, (s, e) => EditSelectedEntry());
            ctxMenu.Items.Add("Copy Reference ID", null, (s, e) => CopySelectedReferenceId());
            ctxMenu.Items.Add("Copy Secret", null, (s, e) => CopySelectedSecret());
            ctxMenu.Items.Add("Export Encrypted Key...", null, (s, e) => ExportSelectedKey());
            ctxMenu.Items.Add(new ToolStripSeparator());
            ctxMenu.Items.Add("Delete Entry", null, (s, e) => DeleteSelectedEntry());

            _listView = new ListView
            {
                Dock = DockStyle.Fill,
                View = View.Details,
                FullRowSelect = true,
                GridLines = true,
                AllowDrop = true,
                BackColor = p.SurfaceBg,
                ForeColor = p.TextPrimary,
                BorderStyle = BorderStyle.None,
                ContextMenuStrip = ctxMenu
            };
            _listView.Columns.Add("Reference ID", 220);
            _listView.Columns.Add("Kind", 150);
            _listView.Columns.Add("Updated (UTC)", 160);
            _listView.DragEnter += (s, e) =>
            {
                if (_vault.IsUnlocked && e.Data != null && e.Data.GetDataPresent(DataFormats.FileDrop))
                {
                    e.Effect = DragDropEffects.Copy;
                }
            };
            _listView.DragDrop += (s, e) =>
            {
                if (_vault.IsUnlocked && e.Data?.GetData(DataFormats.FileDrop) is string[] files)
                {
                    foreach (string f in files)
                    {
                        if (File.Exists(f)) ImportKeyFromPath(f);
                    }
                }
            };
            _listView.SelectedIndexChanged += (s, e) =>
            {
                if (_listView.SelectedItems.Count > 0 && _listView.SelectedItems[0].Tag is VaultEntrySummary summary)
                {
                    _refIdBox.Text = summary.ReferenceId;
                    _kindBox.SelectedItem = summary.Kind;
                }
            };
            _listView.DoubleClick += (s, e) => EditSelectedEntry();

            this.Controls.Add(_listView);
            this.Controls.Add(editBar);
            this.Controls.Add(headerBar);

            RefreshUi();
        }

        public void RefreshUi()
        {
            if (IsDisposed) return;

            bool unlocked = _vault.IsUnlocked;
            _btnUnlockLock.Text = unlocked ? "Lock Vault" : (_vault.VaultExists ? "Unlock Vault" : "Create Vault");
            _statusLabel.Text = unlocked
                ? $"Unlocked ({Path.GetFileName(_vault.VaultFilePath)}) — drop .ppk/.pem onto list to encrypt"
                : (_vault.VaultExists ? "Locked — unlock to manage or use secrets." : "No vault yet — click Create Vault.");
            _statusLabel.ForeColor = unlocked ? Color.MediumSeaGreen : ModernTheme.Palette.TextSecondary;

            if (!unlocked)
            {
                _secretBox.Clear();
            }

            _btnImportKey.Enabled = unlocked;
            _btnExportKey.Enabled = unlocked;
            _refIdBox.Enabled = unlocked;
            _kindBox.Enabled = unlocked;
            _secretBox.Enabled = unlocked;
            _btnSave.Enabled = unlocked;
            _btnEdit.Enabled = unlocked;
            _btnCopyRef.Enabled = unlocked;
            _btnCopy.Enabled = unlocked;
            _btnDelete.Enabled = unlocked;

            _listView.BeginUpdate();
            _listView.Items.Clear();
            if (unlocked)
            {
                foreach (VaultEntrySummary entry in _vault.ListEntries())
                {
                    var item = new ListViewItem(entry.ReferenceId) { Tag = entry };
                    item.SubItems.Add(entry.Kind.ToString());
                    item.SubItems.Add(entry.UpdatedUtc.UtcDateTime.ToString("yyyy-MM-dd HH:mm"));
                    _listView.Items.Add(item);
                }
            }
            _listView.EndUpdate();
        }

        private void ImportPrivateKeyFile()
        {
            if (!_vault.IsUnlocked) return;
            using var ofd = new OpenFileDialog
            {
                Title = "Import Private Key into Encrypted Vault",
                Filter = "SSH Private Keys (*.pem;*.ppk;*.key;id_*)|*.pem;*.ppk;*.key;id_*|All Files (*.*)|*.*"
            };
            if (ofd.ShowDialog(this) != DialogResult.OK) return;
            ImportKeyFromPath(ofd.FileName);
        }

        private void ImportKeyFromPath(string filePath)
        {
            byte[] keyBytes;
            try
            {
                keyBytes = File.ReadAllBytes(filePath);
            }
            catch (Exception ex)
            {
                _statusLabel.Text = "Cannot read key file: " + ex.Message;
                _statusLabel.ForeColor = Color.IndianRed;
                return;
            }
            if (keyBytes.Length == 0 || keyBytes.Length > 512 * 1024)
            {
                CryptographicOperations.ZeroMemory(keyBytes);
                _statusLabel.Text = "Key file is empty or exceeds 512 KB limit.";
                _statusLabel.ForeColor = Color.IndianRed;
                return;
            }

            string refId = Path.GetFileNameWithoutExtension(filePath);
            if (string.IsNullOrWhiteSpace(refId)) refId = "imported-key";

            try
            {
                _vault.StorePrivateKeyBytes(refId, keyBytes);
                using CredentialSecret? verify = _vault.GetPrivateKeyBytes(refId);
                bool verified = verify != null && verify.AsSpan().SequenceEqual(keyBytes);
                if (!verified)
                {
                    _statusLabel.Text = "Round-trip verification failed; plaintext file untouched.";
                    _statusLabel.ForeColor = Color.IndianRed;
                    return;
                }

                RefreshUi();
                VaultStateChanged?.Invoke(this, EventArgs.Empty);
                _statusLabel.Text = $"Encrypted key '{refId}' stored inside Vault (AES-256-GCM).";
                _statusLabel.ForeColor = Color.MediumSeaGreen;

                DialogResult delPlaintext = MessageBox.Show(
                    this,
                    $"'{Path.GetFileName(filePath)}' is now encrypted inside your Vault as '{refId}' (verified).\n\n" +
                    "Securely wipe and delete the original plaintext key file from disk?\n(Choose No if other tools still need it.)",
                    "Remove Original Plaintext Key?",
                    MessageBoxButtons.YesNo,
                    MessageBoxIcon.Question,
                    MessageBoxDefaultButton.Button2);
                if (delPlaintext == DialogResult.Yes)
                {
                    VaultKeyMaterializer.SecureDeleteTempFile(filePath);
                }
            }
            finally
            {
                CryptographicOperations.ZeroMemory(keyBytes);
            }
        }

        private void ExportSelectedKey()
        {
            if (!_vault.IsUnlocked || _listView.SelectedItems.Count == 0) return;
            if (_listView.SelectedItems[0].Tag is not VaultEntrySummary summary) return;
            if (summary.Kind != CredentialKind.PrivateKeyContent)
            {
                MessageBox.Show(this, "Select a PrivateKeyContent entry to export as a key file.", "Export Key",
                    MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }

            DialogResult warn = MessageBox.Show(this,
                $"Export decrypted private key '{summary.ReferenceId}' to disk?\nProtect the exported file with strict permissions.",
                "Confirm Key Export", MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2);
            if (warn != DialogResult.Yes) return;

            using var sfd = new SaveFileDialog
            {
                FileName = summary.ReferenceId + ".pem",
                Filter = "Private Key (*.pem;*.ppk;*.key)|*.pem;*.ppk;*.key|All Files (*.*)|*.*"
            };
            if (sfd.ShowDialog(this) != DialogResult.OK) return;

            using CredentialSecret? secret = _vault.GetPrivateKeyBytes(summary.ReferenceId);
            if (secret == null) return;
            byte[] data = secret.AsSpan().ToArray();
            try
            {
                File.WriteAllBytes(sfd.FileName, data);
                VaultKeyMaterializer.ApplyCurrentUserOnlyAcl(sfd.FileName);
                _statusLabel.Text = $"Exported key '{summary.ReferenceId}' (current-user ACL applied).";
            }
            finally
            {
                CryptographicOperations.ZeroMemory(data);
            }
        }

        private async System.Threading.Tasks.Task ToggleUnlockLockAsync()
        {
            if (_vault.IsUnlocked)
            {
                _vault.Lock();
                _secretBox.Clear();
                RefreshUi();
                VaultStateChanged?.Invoke(this, EventArgs.Empty);
                return;
            }

            if (await _unlockAction())
            {
                RefreshUi();
                VaultStateChanged?.Invoke(this, EventArgs.Empty);
            }
        }

        private void SaveEntry()
        {
            if (!_vault.IsUnlocked) return;
            string refId = _refIdBox.Text.Trim();
            string secretText = _secretBox.Text;

            if (string.IsNullOrWhiteSpace(refId) || string.IsNullOrEmpty(secretText))
            {
                _statusLabel.Text = "Enter both Reference ID and Secret value.";
                _statusLabel.ForeColor = Color.IndianRed;
                return;
            }

            CredentialKind kind = _kindBox.SelectedItem is CredentialKind k ? k : CredentialKind.Password;
            byte[] utf8 = Encoding.UTF8.GetBytes(secretText);
            try
            {
                _vault.SetSecret(refId, kind, utf8);
            }
            finally
            {
                CryptographicOperations.ZeroMemory(utf8);
                _secretBox.Clear();
            }

            RefreshUi();
            _statusLabel.Text = $"Saved '{refId}' (encrypted with AES-256-GCM).";
            _statusLabel.ForeColor = Color.MediumSeaGreen;
            VaultStateChanged?.Invoke(this, EventArgs.Empty);
        }

        private void EditSelectedEntry()
        {
            if (!_vault.IsUnlocked || _listView.SelectedItems.Count == 0) return;
            if (_listView.SelectedItems[0].Tag is not VaultEntrySummary summary) return;

            string? currentSecret = _vault.GetSecretString(summary.ReferenceId);
            using var dlg = new EditVaultEntryDialog(summary.ReferenceId, summary.Kind, currentSecret ?? string.Empty);
            if (dlg.ShowDialog(this) != DialogResult.OK) return;

            string newRefId = dlg.ReferenceId;
            if (string.IsNullOrWhiteSpace(newRefId) || string.IsNullOrEmpty(dlg.SecretValue))
            {
                _statusLabel.Text = "Reference ID and Secret value cannot be empty.";
                _statusLabel.ForeColor = Color.IndianRed;
                return;
            }

            byte[] utf8 = Encoding.UTF8.GetBytes(dlg.SecretValue);
            try
            {
                _vault.SetSecret(newRefId, dlg.Kind, utf8);
                if (!string.Equals(newRefId, summary.ReferenceId, StringComparison.OrdinalIgnoreCase))
                {
                    _vault.DeleteSecret(summary.ReferenceId);
                }
            }
            finally
            {
                CryptographicOperations.ZeroMemory(utf8);
            }

            RefreshUi();
            _statusLabel.Text = $"Updated '{newRefId}'.";
            _statusLabel.ForeColor = Color.MediumSeaGreen;
            VaultStateChanged?.Invoke(this, EventArgs.Empty);
        }

        private void CopySelectedReferenceId()
        {
            if (!_vault.IsUnlocked || _listView.SelectedItems.Count == 0) return;
            if (_listView.SelectedItems[0].Tag is not VaultEntrySummary summary) return;

            try
            {
                Clipboard.SetText(summary.ReferenceId);
                _statusLabel.Text = $"Copied Reference ID '{summary.ReferenceId}' to clipboard.";
                _statusLabel.ForeColor = Color.MediumSeaGreen;
            }
            catch (Exception ex)
            {
                _statusLabel.Text = "Clipboard unavailable: " + ex.Message;
                _statusLabel.ForeColor = Color.IndianRed;
            }
        }

        private void CopySelectedSecret()
        {
            if (!_vault.IsUnlocked || _listView.SelectedItems.Count == 0) return;
            if (_listView.SelectedItems[0].Tag is not VaultEntrySummary summary) return;

            string? value = _vault.GetSecretString(summary.ReferenceId);
            if (value == null) return;

            try
            {
                Clipboard.SetText(value);
                _statusLabel.Text = $"Copied secret for '{summary.ReferenceId}' to clipboard.";
                _statusLabel.ForeColor = Color.MediumSeaGreen;
            }
            catch (Exception ex)
            {
                _statusLabel.Text = "Clipboard unavailable: " + ex.Message;
                _statusLabel.ForeColor = Color.IndianRed;
            }
        }

        private void DeleteSelectedEntry()
        {
            if (!_vault.IsUnlocked || _listView.SelectedItems.Count == 0) return;
            if (_listView.SelectedItems[0].Tag is not VaultEntrySummary summary) return;

            DialogResult confirm = MessageBox.Show(
                this,
                $"Delete vault entry '{summary.ReferenceId}'?",
                "Confirm Delete",
                MessageBoxButtons.YesNo,
                MessageBoxIcon.Warning,
                MessageBoxDefaultButton.Button2);
            if (confirm != DialogResult.Yes) return;

            _vault.DeleteSecret(summary.ReferenceId);
            RefreshUi();
            VaultStateChanged?.Invoke(this, EventArgs.Empty);
        }

        private sealed class EditVaultEntryDialog : Form
        {
            private readonly TextBox _refBox;
            private readonly ComboBox _kindBox;
            private readonly TextBox _secretBox;

            public string ReferenceId => _refBox.Text.Trim();
            public CredentialKind Kind => _kindBox.SelectedItem is CredentialKind k ? k : CredentialKind.Password;
            public string SecretValue => _secretBox.Text;

            public EditVaultEntryDialog(string refId, CredentialKind kind, string secretValue)
            {
                ModernPalette p = ModernTheme.Palette;
                Text = "Edit Vault Entry";
                FormBorderStyle = FormBorderStyle.FixedDialog;
                StartPosition = FormStartPosition.CenterParent;
                MaximizeBox = false;
                MinimizeBox = false;
                ClientSize = new Size(440, 260);
                BackColor = p.SurfaceBg;
                ForeColor = p.TextPrimary;

                Controls.Add(new Label { Text = "Reference ID", Location = new Point(20, 18), AutoSize = true, ForeColor = p.TextSecondary });
                _refBox = new TextBox { Text = refId, Location = new Point(20, 38), Size = new Size(400, 26), BackColor = p.InputBg, ForeColor = p.TextPrimary };
                Controls.Add(_refBox);

                Controls.Add(new Label { Text = "Kind", Location = new Point(20, 72), AutoSize = true, ForeColor = p.TextSecondary });
                _kindBox = new ComboBox
                {
                    DropDownStyle = ComboBoxStyle.DropDownList,
                    Location = new Point(20, 92),
                    Size = new Size(400, 26),
                    Items =
                    {
                        CredentialKind.Password,
                        CredentialKind.Passphrase,
                        CredentialKind.PrivateKeyPath,
                        CredentialKind.PrivateKeyContent,
                        CredentialKind.ApiToken
                    }
                };
                _kindBox.SelectedItem = kind;
                Controls.Add(_kindBox);

                Controls.Add(new Label { Text = "Secret Value", Location = new Point(20, 126), AutoSize = true, ForeColor = p.TextSecondary });
                _secretBox = new TextBox
                {
                    Text = secretValue,
                    Multiline = kind == CredentialKind.PrivateKeyContent,
                    ScrollBars = kind == CredentialKind.PrivateKeyContent ? ScrollBars.Vertical : ScrollBars.None,
                    UseSystemPasswordChar = kind != CredentialKind.PrivateKeyContent,
                    Location = new Point(20, 146),
                    Size = new Size(330, kind == CredentialKind.PrivateKeyContent ? 56 : 26),
                    BackColor = p.InputBg,
                    ForeColor = p.TextPrimary
                };
                Controls.Add(_secretBox);

                var chkShow = new CheckBox { Text = "Show", Location = new Point(358, 149), AutoSize = true, ForeColor = p.TextSecondary, Checked = kind == CredentialKind.PrivateKeyContent };
                chkShow.CheckedChanged += (s, e) => _secretBox.UseSystemPasswordChar = !chkShow.Checked;
                Controls.Add(chkShow);

                var btnSave = new Button { Text = "Save", DialogResult = DialogResult.OK, Location = new Point(242, 214), Size = new Size(88, 32), BackColor = p.Accent, ForeColor = p.AccentText, FlatStyle = FlatStyle.Flat };
                btnSave.FlatAppearance.BorderSize = 0;
                var btnCancel = new Button { Text = "Cancel", DialogResult = DialogResult.Cancel, Location = new Point(338, 214), Size = new Size(82, 32), BackColor = p.SurfaceAltBg, ForeColor = p.TextPrimary, FlatStyle = FlatStyle.Flat };
                btnCancel.FlatAppearance.BorderColor = p.Border;

                Controls.Add(btnSave);
                Controls.Add(btnCancel);
                AcceptButton = btnSave;
                CancelButton = btnCancel;
            }

            protected override void OnHandleCreated(EventArgs e)
            {
                base.OnHandleCreated(e);
                ModernTheme.ApplyDwmWindowStyle(this, ModernTheme.Palette.IsDark);
            }
        }
    }
}
