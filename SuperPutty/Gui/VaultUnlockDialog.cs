/*
 * Copyright (c) 2009 - 2023 Jim Radford https://www.jimradford.com/
 * Copyright (c) 2026 Bipul Jaishwal (SuperPutty Pro)
 * Licensed under the MIT License (see License.txt).
 */

using System;
using System.Drawing;
using System.Windows.Forms;

namespace SuperPutty.Gui
{
    public sealed class VaultUnlockDialog : Form
    {
        private readonly TextBox _passphraseBox;
        private readonly CheckBox _enableHelloCheck;

        public string Passphrase => _passphraseBox.Text;
        public bool EnableWindowsHelloQuickUnlock => _enableHelloCheck.Checked;

        public VaultUnlockDialog(bool isNewVault, bool helloAvailable)
        {
            ModernPalette p = ModernTheme.Palette;

            this.Text = isNewVault ? "Create Local Credential Vault" : "Unlock Local Credential Vault";
            this.FormBorderStyle = FormBorderStyle.FixedDialog;
            this.StartPosition = FormStartPosition.CenterParent;
            this.MaximizeBox = false;
            this.MinimizeBox = false;
            this.ClientSize = new Size(420, helloAvailable ? 210 : 180);
            this.BackColor = p.SurfaceBg;
            this.ForeColor = p.TextPrimary;

            var lblTitle = new Label
            {
                Text = isNewVault
                    ? "Create a master passphrase (AES-256-GCM + Argon2id):"
                    : "Enter master passphrase to unlock the encrypted vault:",
                Location = new Point(20, 18),
                Size = new Size(380, 36),
                ForeColor = p.TextPrimary,
                Font = new Font("Segoe UI", 9.5F, FontStyle.Bold)
            };

            _passphraseBox = new TextBox
            {
                Location = new Point(20, 62),
                Size = new Size(380, 28),
                UseSystemPasswordChar = true,
                BackColor = p.InputBg,
                ForeColor = p.TextPrimary,
                BorderStyle = BorderStyle.FixedSingle
            };

            _enableHelloCheck = new CheckBox
            {
                Text = "Enable Windows Hello quick-unlock (DPAPI-sealed master key)",
                Location = new Point(20, 100),
                Size = new Size(380, 24),
                ForeColor = p.TextSecondary,
                Visible = helloAvailable,
                Checked = helloAvailable && isNewVault
            };

            int btnY = helloAvailable ? 152 : 122;
            var btnOk = new Button
            {
                Text = isNewVault ? "Create Vault" : "Unlock",
                DialogResult = DialogResult.OK,
                Location = new Point(220, btnY),
                Size = new Size(92, 32),
                BackColor = p.Accent,
                ForeColor = p.AccentText,
                FlatStyle = FlatStyle.Flat
            };
            btnOk.FlatAppearance.BorderSize = 0;

            var btnCancel = new Button
            {
                Text = "Cancel",
                DialogResult = DialogResult.Cancel,
                Location = new Point(318, btnY),
                Size = new Size(82, 32),
                BackColor = p.SurfaceAltBg,
                ForeColor = p.TextPrimary,
                FlatStyle = FlatStyle.Flat
            };
            btnCancel.FlatAppearance.BorderColor = p.Border;

            this.Controls.Add(lblTitle);
            this.Controls.Add(_passphraseBox);
            this.Controls.Add(_enableHelloCheck);
            this.Controls.Add(btnOk);
            this.Controls.Add(btnCancel);

            this.AcceptButton = btnOk;
            this.CancelButton = btnCancel;
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            ModernTheme.ApplyDwmWindowStyle(this, ModernTheme.Palette.IsDark);
        }
    }
}
