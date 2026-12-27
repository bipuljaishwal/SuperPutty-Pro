#nullable enable
/*
 * Copyright (c) 2026 Bipul Jaishwal (SuperPutty Pro)
 * Licensed under the MIT License (see License.txt).
 */

using System;
using System.Drawing;
using System.Security.Cryptography;
using System.Text;
using System.Windows.Forms;
using SuperPutty.Core.Models;
using SuperPutty.Security.Vault;

namespace SuperPutty.Gui
{
    /// <summary>
    /// Full Credential Vault Manager dock panel: unlock/lock (Argon2id + optional Windows Hello),
    /// list stored entry IDs, add/update secrets, copy a secret to clipboard, and delete entries.
    /// Secrets are never shown in clear text in the table and are zeroed in memory after use.
    /// </summary>
    public sealed class CredentialVaultPanel : ToolWindow
    {
        private readonly AesGcmArgon2Vault _vault;
        private readonly Func<System.Threading.Tasks.Task<bool>> _unlockAction;
        private readonly Label _statusLabel;
        private readonly Button _btnUnlockLock;
        private readonly TextBox _refIdBox;
        private readonly ComboBox _kindBox;
        private readonly TextBox _secretBox;
        private readonly Button _btnSave;
        private readonly Button _btnCopy;
        private readonly Button _btnDelete;
        private readonly ListView _listView;

        public event EventHandler? VaultStateChanged;

        public CredentialVaultPanel(
            AesGcmArgon2Vault vault,
            Func<System.Threading.Tasks.Task<bool>> unlockAction)
        {
            _vault = vault ?? throw new ArgumentNullException(nameof(vault));
            _unlockAction = unlockAction ?? throw new ArgumentNullException(nameof(unlockAction));

            ModernPalette p = ModernTheme.Palette;
            this.Text = "Credential Vault";
            this.TabText = "Vault";
            this.BackColor = p.SurfaceBg;
            this.ForeColor = p.TextPrimary;

            // Row 1: Lock/Unlock header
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

            _statusLabel = new Label
            {
                AutoSize = true,
                ForeColor = p.TextSecondary,
                Margin = new Padding(8, 6, 0, 0)
            };

            headerBar.Controls.Add(_btnUnlockLock);
            headerBar.Controls.Add(_statusLabel);

            // Row 2: Add / Update / Copy / Delete entry controls
            var editBar = new FlowLayoutPanel
            {
                Dock = DockStyle.Top,
                AutoSize = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink,
                Padding = new Padding(8, 4, 8, 6),
                BackColor = p.SurfaceAltBg,
                WrapContents = true
            };

            _refIdBox = new TextBox { Width = 140, PlaceholderText = "Entry ID (e.g. prod-ssh)" };
            _kindBox = new ComboBox
            {
                DropDownStyle = ComboBoxStyle.DropDownList,
                Width = 110,
                Items =
                {
                    CredentialKind.Password,
                    CredentialKind.Passphrase,
                    CredentialKind.PrivateKeyPath,
                    CredentialKind.ApiToken
                }
            };
            _kindBox.SelectedIndex = 0;
            _secretBox = new TextBox { Width = 150, UseSystemPasswordChar = true, PlaceholderText = "Secret value" };

            _btnSave = new Button { Text = "Save", AutoSize = true, FlatStyle = FlatStyle.Flat, BackColor = p.Accent, ForeColor = p.AccentText };
            _btnSave.FlatAppearance.BorderSize = 0;
            _btnSave.Click += (s, e) => SaveEntry();

            _btnCopy = new Button { Text = "Copy Secret", AutoSize = true, FlatStyle = FlatStyle.Flat, BackColor = p.SurfaceBg, ForeColor = p.TextPrimary };
            _btnCopy.Click += (s, e) => CopySelectedSecret();

            _btnDelete = new Button { Text = "Delete", AutoSize = true, FlatStyle = FlatStyle.Flat, BackColor = p.SurfaceBg, ForeColor = p.TextPrimary };
            _btnDelete.Click += (s, e) => DeleteSelectedEntry();

            editBar.Controls.Add(_refIdBox);
            editBar.Controls.Add(_kindBox);
            editBar.Controls.Add(_secretBox);
            editBar.Controls.Add(_btnSave);
            editBar.Controls.Add(_btnCopy);
            editBar.Controls.Add(_btnDelete);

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
            _listView.Columns.Add("Reference ID", 200);
            _listView.Columns.Add("Kind", 140);
            _listView.Columns.Add("Updated (UTC)", 160);
            _listView.SelectedIndexChanged += (s, e) =>
            {
                if (_listView.SelectedItems.Count > 0 && _listView.SelectedItems[0].Tag is VaultEntrySummary summary)
                {
                    _refIdBox.Text = summary.ReferenceId;
                    _kindBox.SelectedItem = summary.Kind;
                }
            };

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
                ? $"Unlocked ({System.IO.Path.GetFileName(_vault.VaultFilePath)})"
                : (_vault.VaultExists ? "Locked — unlock to manage or use secrets." : "No vault yet — click Create Vault.");
            _statusLabel.ForeColor = unlocked ? Color.MediumSeaGreen : ModernTheme.Palette.TextSecondary;

            _refIdBox.Enabled = unlocked;
            _kindBox.Enabled = unlocked;
            _secretBox.Enabled = unlocked;
            _btnSave.Enabled = unlocked;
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

        private void CopySelectedSecret()
        {
            if (!_vault.IsUnlocked || _listView.SelectedItems.Count == 0) return;
            if (_listView.SelectedItems[0].Tag is not VaultEntrySummary summary) return;

            string? value = _vault.GetSecretString(summary.ReferenceId);
            if (value == null) return;

            Clipboard.SetText(value);
            _statusLabel.Text = $"Copied '{summary.ReferenceId}' to clipboard.";
            _statusLabel.ForeColor = Color.MediumSeaGreen;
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
    }
}
