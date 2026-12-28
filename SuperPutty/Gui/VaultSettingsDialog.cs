/*
 * Copyright (c) 2009 - 2023 Jim Radford https://www.jimradford.com/
 * Copyright (c) 2026 Bipul Jaishwal (SuperPutty Pro)
 * Licensed under the MIT License (see License.txt).
 */

using System;
using System.Drawing;
using System.IO;
using System.Security.Cryptography;
using System.Windows.Forms;
using SuperPutty.Config;
using SuperPutty.Security.Vault;
using SuperPutty.Windows.Hello;
using SuperPutty.Windows.Vault;

namespace SuperPutty.Gui
{
    /// <summary>
    /// Configures Credential Vault unlock mode (Master Password, Windows Hello DPAPI, or opt-in
    /// Login Auto-Unlock DPAPI), idle/lock/sleep auto-lock timeouts, Master Password rotation, and backup/restore.
    /// </summary>
    public sealed class VaultSettingsDialog : Form
    {
        private readonly AesGcmArgon2Vault _vault;
        private readonly string _helloKeyPath;
        private readonly string _autoUnlockKeyPath;
        private readonly ComboBox _comboMode;
        private readonly ComboBox _comboIdle;
        private readonly CheckBox _chkLockOnScreen;
        private readonly CheckBox _chkLockOnSleep;

        public event EventHandler SettingsApplied;

        public VaultSettingsDialog(AesGcmArgon2Vault vault, string helloKeyPath, string autoUnlockKeyPath)
        {
            _vault = vault ?? throw new ArgumentNullException(nameof(vault));
            _helloKeyPath = helloKeyPath;
            _autoUnlockKeyPath = autoUnlockKeyPath;

            Text = "Credential Vault Settings";
            FormBorderStyle = FormBorderStyle.Sizable;
            StartPosition = FormStartPosition.CenterParent;
            MaximizeBox = false;
            MinimizeBox = false;
            ShowInTaskbar = false;
            Font = new Font("Segoe UI", 9F);
            MinimumSize = new Size(520, 345);
            ClientSize = new Size(560, 370);

            var layout = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                Padding = new Padding(16),
                ColumnCount = 2,
                AutoSize = true
            };
            layout.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));

            _comboMode = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Dock = DockStyle.Fill };
            _comboMode.Items.AddRange(new object[]
            {
                "Master Password Only (most strict)",
                "Windows Hello Quick-Unlock (DPAPI + PIN/Biometric)",
                "Auto-Unlock on Windows Login (DPAPI CurrentUser — opt-in)"
            });

            string currentMode = GetPref("VaultUnlockMode", VaultUnlockMode.WindowsHelloDpapi.ToString());
            _comboMode.SelectedIndex = currentMode switch
            {
                nameof(VaultUnlockMode.MasterPasswordOnly) => 0,
                nameof(VaultUnlockMode.AutoUnlockOnLoginDpapi) => 2,
                _ => 1
            };

            _comboIdle = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = 140 };
            _comboIdle.Items.AddRange(new object[] { "1 minute", "5 minutes", "15 minutes", "30 minutes", "Never" });
            int idleMins = int.TryParse(GetPref("VaultIdleLockMinutes", "15"), out int m) ? m : 15;
            _comboIdle.SelectedIndex = idleMins switch
            {
                1 => 0,
                5 => 1,
                30 => 3,
                0 => 4,
                _ => 2
            };

            _chkLockOnScreen = new CheckBox
            {
                Text = "Lock immediately when Windows locks (Win+L) or logs off",
                AutoSize = true,
                Checked = !string.Equals(GetPref("VaultLockOnSessionLock", "true"), "false", StringComparison.OrdinalIgnoreCase)
            };
            _chkLockOnSleep = new CheckBox
            {
                Text = "Lock immediately when PC sleeps / suspends",
                AutoSize = true,
                Checked = !string.Equals(GetPref("VaultLockOnSleep", "true"), "false", StringComparison.OrdinalIgnoreCase)
            };

            AddRow(layout, 0, "Unlock Mode:", _comboMode);
            AddRow(layout, 1, "Auto-Lock Idle:", _comboIdle);
            layout.Controls.Add(_chkLockOnScreen, 1, 2);
            layout.Controls.Add(_chkLockOnSleep, 1, 3);

            var lblSecurityNote = new Label
            {
                AutoSize = true,
                MaximumSize = new Size(470, 0),
                Text = "Note: SuperPutty Pro never stores your Master Password in plaintext. DPAPI quick-unlock seals the 32-byte key strictly to your Windows user profile.",
                Padding = new Padding(0, 6, 0, 10)
            };
            layout.Controls.Add(lblSecurityNote, 0, 4);
            layout.SetColumnSpan(lblSecurityNote, 2);

            var actionsBar = new FlowLayoutPanel
            {
                Dock = DockStyle.Fill,
                AutoSize = true,
                FlowDirection = FlowDirection.LeftToRight,
                WrapContents = true,
                Padding = new Padding(0, 4, 0, 10)
            };
            var btnChangePass = new Button
            {
                Text = _vault.VaultExists ? "Change Master Password..." : "Set Master Password...",
                AutoSize = true,
                MinimumSize = new Size(165, 28)
            };
            var btnBackup = new Button { Text = "Backup Vault...", AutoSize = true, MinimumSize = new Size(110, 28) };
            var btnRestore = new Button { Text = "Restore Vault...", AutoSize = true, MinimumSize = new Size(110, 28) };

            btnChangePass.Click += (s, e) => ChangeMasterPassword();
            btnBackup.Click += (s, e) => BackupVault();
            btnRestore.Click += (s, e) => RestoreVault();

            actionsBar.Controls.AddRange(new Control[] { btnChangePass, btnBackup, btnRestore });
            layout.Controls.Add(actionsBar, 0, 5);
            layout.SetColumnSpan(actionsBar, 2);

            var footer = new FlowLayoutPanel
            {
                Dock = DockStyle.Fill,
                AutoSize = true,
                FlowDirection = FlowDirection.RightToLeft,
                Padding = new Padding(0, 8, 0, 0)
            };
            var btnSave = new Button { Text = "Save", Tag = "primary", Size = new Size(88, 28) };
            var btnCancel = new Button { Text = "Cancel", DialogResult = DialogResult.Cancel, Size = new Size(84, 28) };
            btnSave.Click += (s, e) => SaveAndClose();
            footer.Controls.Add(btnSave);
            footer.Controls.Add(btnCancel);
            layout.Controls.Add(footer, 0, 6);
            layout.SetColumnSpan(footer, 2);

            Controls.Add(layout);
            AcceptButton = btnSave;
            CancelButton = btnCancel;
            ModernTheme.ApplyTheme(this);
        }

        private static void AddRow(TableLayoutPanel table, int row, string label, Control ctrl)
        {
            var lbl = new Label
            {
                Text = label,
                AutoSize = true,
                MinimumSize = new Size(110, 0),
                Anchor = AnchorStyles.Left,
                Margin = new Padding(0, 6, 12, 6)
            };
            ctrl.Margin = new Padding(0, 4, 0, 4);
            table.Controls.Add(lbl, 0, row);
            table.Controls.Add(ctrl, 1, row);
        }

        private static string GetPref(string key, string fallback)
        {
            if (SuperPuTTY.AppConfig?.Preferences != null &&
                SuperPuTTY.AppConfig.Preferences.TryGetValue(key, out string val) &&
                !string.IsNullOrWhiteSpace(val))
            {
                return val;
            }
            return fallback;
        }

        private static void SetPref(string key, string value)
        {
            if (SuperPuTTY.AppConfig?.Preferences == null) return;
            SuperPuTTY.AppConfig.Preferences[key] = value;
        }

        private void SaveAndClose()
        {
            VaultUnlockMode mode = _comboMode.SelectedIndex switch
            {
                0 => VaultUnlockMode.MasterPasswordOnly,
                2 => VaultUnlockMode.AutoUnlockOnLoginDpapi,
                _ => VaultUnlockMode.WindowsHelloDpapi
            };
            int idleMins = _comboIdle.SelectedIndex switch
            {
                0 => 1,
                1 => 5,
                3 => 30,
                4 => 0,
                _ => 15
            };

            // Lockout protection: NEVER switch to Master Password Only without ensuring a Master Password
            // actually exists (for new vaults) and is verified (before clearing DPAPI quick-unlock keys).
            if (mode == VaultUnlockMode.MasterPasswordOnly)
            {
                if (!_vault.VaultExists)
                {
                    DialogResult setNow = MessageBox.Show(
                        this,
                        "You haven't created a Vault Master Password yet.\n\n" +
                        "Set a Master Password now before enabling 'Master Password Only' mode?",
                        "Set Master Password First",
                        MessageBoxButtons.YesNo,
                        MessageBoxIcon.Warning,
                        MessageBoxDefaultButton.Button1);
                    if (setNow != DialogResult.Yes || !PromptCreateMasterPassword())
                    {
                        return;
                    }
                }
                else
                {
                    bool hasDpapiKey = new WindowsHelloVaultUnlock(_helloKeyPath).HasSealedKey || File.Exists(_autoUnlockKeyPath);
                    if (hasDpapiKey && !PromptVerifyCurrentMasterPassword())
                    {
                        return;
                    }
                }
            }

            SetPref("VaultUnlockMode", mode.ToString());
            SetPref("VaultIdleLockMinutes", idleMins.ToString());
            SetPref("VaultLockOnSessionLock", _chkLockOnScreen.Checked ? "true" : "false");
            SetPref("VaultLockOnSleep", _chkLockOnSleep.Checked ? "true" : "false");

            try
            {
                if (mode == VaultUnlockMode.MasterPasswordOnly)
                {
                    new WindowsHelloVaultUnlock(_helloKeyPath).ClearSealedKey();
                    VaultAutoLockMonitor.ClearAutoUnlockKey(_autoUnlockKeyPath);
                }
                else if (mode == VaultUnlockMode.WindowsHelloDpapi)
                {
                    VaultAutoLockMonitor.ClearAutoUnlockKey(_autoUnlockKeyPath);
                    if (_vault.IsUnlocked)
                    {
                        byte[] key = _vault.ExportMasterKeyCopy();
                        try { new WindowsHelloVaultUnlock(_helloKeyPath).SealMasterKey(key); }
                        finally { CryptographicOperations.ZeroMemory(key); }
                    }
                }
                else if (mode == VaultUnlockMode.AutoUnlockOnLoginDpapi)
                {
                    if (_vault.IsUnlocked)
                    {
                        byte[] key = _vault.ExportMasterKeyCopy();
                        try { VaultAutoLockMonitor.SealAutoUnlockKey(_autoUnlockKeyPath, key); }
                        finally { CryptographicOperations.ZeroMemory(key); }
                    }
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, "Could not update DPAPI key seal:\n" + ex.Message, "Vault Settings Warning",
                    MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }

            SuperPuTTY.SaveAppConfig();
            SettingsApplied?.Invoke(this, EventArgs.Empty);
            DialogResult = DialogResult.OK;
            Close();
        }

        private bool PromptCreateMasterPassword()
        {
            using var dlg = new Form
            {
                Text = "Set Vault Master Password",
                FormBorderStyle = FormBorderStyle.Sizable,
                StartPosition = FormStartPosition.CenterParent,
                MaximizeBox = false,
                MinimizeBox = false,
                ShowInTaskbar = false,
                MinimumSize = new Size(420, 250),
                ClientSize = new Size(440, 260),
                Font = new Font("Segoe UI", 9F)
            };
            var layout = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                Padding = new Padding(16),
                ColumnCount = 1,
                AutoSize = true
            };
            var lblInfo = new Label
            {
                Text = "Create a strong Master Password (min 8 chars). Store it safely — SuperPutty Pro cannot recover a lost Master Password.",
                AutoSize = true,
                MaximumSize = new Size(396, 0),
                Margin = new Padding(0, 0, 0, 10)
            };
            var lblNew = new Label { Text = "Master Password:", AutoSize = true, Margin = new Padding(0, 2, 0, 2) };
            var txtNew = new TextBox { UseSystemPasswordChar = true, Dock = DockStyle.Fill, Margin = new Padding(0, 0, 0, 8) };
            var lblCfg = new Label { Text = "Confirm Password:", AutoSize = true, Margin = new Padding(0, 2, 0, 2) };
            var txtCfg = new TextBox { UseSystemPasswordChar = true, Dock = DockStyle.Fill, Margin = new Padding(0, 0, 0, 12) };

            var btns = new FlowLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, FlowDirection = FlowDirection.RightToLeft, Margin = Padding.Empty };
            var btnCancel = new Button { Text = "Cancel", DialogResult = DialogResult.Cancel, Size = new Size(84, 30) };
            var btnOk = new Button { Text = "Create Vault", Tag = "primary", Size = new Size(104, 30) };

            btnOk.Click += (s, e) =>
            {
                if (txtNew.Text.Length < 8)
                {
                    MessageBox.Show(dlg, "Master Password must be at least 8 characters.", "Weak Password", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    return;
                }
                if (txtNew.Text != txtCfg.Text)
                {
                    MessageBox.Show(dlg, "Passwords do not match.", "Mismatch", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    return;
                }
                try
                {
                    _vault.InitializeNew(txtNew.Text);
                    MessageBox.Show(dlg, "Vault created and unlocked with your new Master Password.", "Vault Ready", MessageBoxButtons.OK, MessageBoxIcon.Information);
                    dlg.DialogResult = DialogResult.OK;
                    dlg.Close();
                }
                catch (Exception ex)
                {
                    MessageBox.Show(dlg, "Could not create vault: " + ex.Message, "Vault Error", MessageBoxButtons.OK, MessageBoxIcon.Error);
                }
            };

            btns.Controls.Add(btnCancel);
            btns.Controls.Add(btnOk);
            layout.Controls.Add(lblInfo);
            layout.Controls.Add(lblNew);
            layout.Controls.Add(txtNew);
            layout.Controls.Add(lblCfg);
            layout.Controls.Add(txtCfg);
            layout.Controls.Add(btns);
            dlg.Controls.Add(layout);
            dlg.AcceptButton = btnOk;
            dlg.CancelButton = btnCancel;
            ModernTheme.ApplyTheme(dlg);
            return dlg.ShowDialog(this) == DialogResult.OK;
        }

        private bool PromptVerifyCurrentMasterPassword()
        {
            using var dlg = new Form
            {
                Text = "Verify Master Password",
                FormBorderStyle = FormBorderStyle.Sizable,
                StartPosition = FormStartPosition.CenterParent,
                MaximizeBox = false,
                MinimizeBox = false,
                ShowInTaskbar = false,
                MinimumSize = new Size(420, 195),
                ClientSize = new Size(450, 210),
                Font = new Font("Segoe UI", 9F)
            };
            var layout = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                Padding = new Padding(16),
                ColumnCount = 1,
                AutoSize = true
            };
            var lblInfo = new Label
            {
                Text = "Before removing Windows Hello / Auto-Unlock, enter your current Master Password to confirm you will NOT be locked out.",
                AutoSize = true,
                MaximumSize = new Size(406, 0),
                Margin = new Padding(0, 0, 0, 12)
            };
            var txtPass = new TextBox { UseSystemPasswordChar = true, Dock = DockStyle.Fill, Margin = new Padding(0, 0, 0, 14) };
            var btns = new FlowLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, FlowDirection = FlowDirection.RightToLeft, Margin = Padding.Empty };
            var btnCancel = new Button { Text = "Cancel", DialogResult = DialogResult.Cancel, Size = new Size(84, 30) };
            var btnOk = new Button { Text = "Verify && Save", Tag = "primary", Size = new Size(110, 30) };

            btnOk.Click += (s, e) =>
            {
                // Probe with a separate read-only vault instance so the live unlocked vault is never disturbed.
                var probe = new AesGcmArgon2Vault(_vault.VaultFilePath);
                bool ok = probe.UnlockWithPassphrase(txtPass.Text);
                probe.Lock();
                if (!ok)
                {
                    MessageBox.Show(dlg, "Incorrect Master Password. Quick-unlock was NOT removed so you stay safe from lockout.",
                        "Verification Failed", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    return;
                }
                dlg.DialogResult = DialogResult.OK;
                dlg.Close();
            };

            btns.Controls.Add(btnCancel);
            btns.Controls.Add(btnOk);
            layout.Controls.Add(lblInfo);
            layout.Controls.Add(txtPass);
            layout.Controls.Add(btns);
            dlg.Controls.Add(layout);
            dlg.AcceptButton = btnOk;
            dlg.CancelButton = btnCancel;
            ModernTheme.ApplyTheme(dlg);
            return dlg.ShowDialog(this) == DialogResult.OK;
        }

        private void ChangeMasterPassword()
        {
            if (!_vault.VaultExists)
            {
                PromptCreateMasterPassword();
                return;
            }

            using var dlg = new Form
            {
                Text = "Change Vault Master Password",
                FormBorderStyle = FormBorderStyle.FixedDialog,
                StartPosition = FormStartPosition.CenterParent,
                MaximizeBox = false,
                MinimizeBox = false,
                ClientSize = new Size(380, 210)
            };
            var lblOld = new Label { Text = "Current Master Password:", Location = new Point(16, 16), AutoSize = true };
            var txtOld = new TextBox { UseSystemPasswordChar = true, Location = new Point(16, 36), Size = new Size(346, 24) };
            var lblNew = new Label { Text = "New Master Password:", Location = new Point(16, 68), AutoSize = true };
            var txtNew = new TextBox { UseSystemPasswordChar = true, Location = new Point(16, 88), Size = new Size(346, 24) };
            var lblCfg = new Label { Text = "Confirm New Password:", Location = new Point(16, 118), AutoSize = true };
            var txtCfg = new TextBox { UseSystemPasswordChar = true, Location = new Point(16, 138), Size = new Size(346, 24) };
            var btnOk = new Button { Text = "Update", Tag = "primary", Location = new Point(190, 172), Size = new Size(82, 28) };
            var btnCancel = new Button { Text = "Cancel", DialogResult = DialogResult.Cancel, Location = new Point(280, 172), Size = new Size(82, 28) };

            btnOk.Click += (s, e) =>
            {
                if (txtNew.Text.Length < 8)
                {
                    MessageBox.Show(dlg, "New password must be at least 8 characters.", "Weak Password", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    return;
                }
                if (txtNew.Text != txtCfg.Text)
                {
                    MessageBox.Show(dlg, "New passwords do not match.", "Mismatch", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    return;
                }
                if (!_vault.ChangeMasterPassphrase(txtOld.Text, txtNew.Text))
                {
                    MessageBox.Show(dlg, "Current Master Password is incorrect.", "Authentication Failed", MessageBoxButtons.OK, MessageBoxIcon.Error);
                    return;
                }

                // Re-seal DPAPI wrappers if configured.
                byte[] newKey = _vault.ExportMasterKeyCopy();
                try
                {
                    var hello = new WindowsHelloVaultUnlock(_helloKeyPath);
                    if (hello.HasSealedKey) hello.SealMasterKey(newKey);
                    if (File.Exists(_autoUnlockKeyPath)) VaultAutoLockMonitor.SealAutoUnlockKey(_autoUnlockKeyPath, newKey);
                }
                finally { CryptographicOperations.ZeroMemory(newKey); }

                MessageBox.Show(dlg, "Master Password updated and all entries re-encrypted.", "Success", MessageBoxButtons.OK, MessageBoxIcon.Information);
                dlg.DialogResult = DialogResult.OK;
                dlg.Close();
            };

            dlg.Controls.AddRange(new Control[] { lblOld, txtOld, lblNew, txtNew, lblCfg, txtCfg, btnOk, btnCancel });
            dlg.AcceptButton = btnOk;
            dlg.CancelButton = btnCancel;
            ModernTheme.ApplyTheme(dlg);
            dlg.ShowDialog(this);
        }

        private void BackupVault()
        {
            if (!_vault.VaultExists)
            {
                MessageBox.Show(this, "No vault file exists yet.", "Backup Vault", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }
            using var sfd = new SaveFileDialog
            {
                Filter = "Encrypted Vault (*.spvault.json)|*.spvault.json|All files (*.*)|*.*",
                FileName = $"superputty-vault-backup-{DateTime.Now:yyyyMMdd}.spvault.json"
            };
            if (sfd.ShowDialog(this) != DialogResult.OK) return;
            _vault.ExportBackupCopy(sfd.FileName);
            MessageBox.Show(this, "Encrypted vault backup saved.", "Backup Complete", MessageBoxButtons.OK, MessageBoxIcon.Information);
        }

        private void RestoreVault()
        {
            using var ofd = new OpenFileDialog
            {
                Filter = "Encrypted Vault (*.spvault.json)|*.spvault.json|All files (*.*)|*.*"
            };
            if (ofd.ShowDialog(this) != DialogResult.OK) return;
            DialogResult warn = MessageBox.Show(this,
                "Replace your current local vault file with this backup?\n(Current vault will be saved as .bak.)",
                "Confirm Vault Restore", MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2);
            if (warn != DialogResult.Yes) return;

            _vault.Lock();
            if (File.Exists(_vault.VaultFilePath))
            {
                File.Copy(_vault.VaultFilePath, _vault.VaultFilePath + ".bak", overwrite: true);
            }
            File.Copy(ofd.FileName, _vault.VaultFilePath, overwrite: true);
            new WindowsHelloVaultUnlock(_helloKeyPath).ClearSealedKey();
            VaultAutoLockMonitor.ClearAutoUnlockKey(_autoUnlockKeyPath);
            MessageBox.Show(this, "Vault restored. Unlock using that backup's Master Password.", "Restore Complete", MessageBoxButtons.OK, MessageBoxIcon.Information);
            SettingsApplied?.Invoke(this, EventArgs.Empty);
        }
    }
}
