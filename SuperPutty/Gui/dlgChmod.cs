/*
 * Copyright (c) 2009 - 2023 Jim Radford https://www.jimradford.com/
 * Copyright (c) 2026 Bipul Jaishwal (SuperPutty Pro)
 * Licensed under the MIT License (see License.txt).
 */

using System;
using System.Drawing;
using System.Windows.Forms;
using SuperPutty.Core.Sftp;

namespace SuperPutty.Gui
{
    /// <summary>
    /// Unix permissions (chmod) dialog with Owner/Group/Other checkboxes, live octal input,
    /// symbolic preview, and optional recursive apply for directories.
    /// </summary>
    public sealed class dlgChmod : Form
    {
        private readonly CheckBox _owR, _owW, _owX;
        private readonly CheckBox _grR, _grW, _grX;
        private readonly CheckBox _otR, _otW, _otX;
        private readonly TextBox _txtOctal;
        private readonly Label _lblSymbolic;
        private readonly CheckBox _chkRecursive;
        private bool _updating;

        public int Mode { get; private set; }
        public bool Recursive => _chkRecursive.Checked;

        public dlgChmod(string targetName, int initialMode, bool isDirectory)
        {
            Mode = initialMode & 0x1FF;

            Text = $"Permissions (chmod) — {targetName}";
            FormBorderStyle = FormBorderStyle.FixedDialog;
            StartPosition = FormStartPosition.CenterParent;
            MaximizeBox = false;
            MinimizeBox = false;
            ShowInTaskbar = false;
            Font = new Font("Segoe UI", 9F);
            ClientSize = new Size(380, 270);

            var grid = new TableLayoutPanel
            {
                Location = new Point(16, 16),
                Size = new Size(348, 122),
                ColumnCount = 4,
                RowCount = 4
            };
            grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 34F));
            grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 22F));
            grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 22F));
            grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 22F));

            grid.Controls.Add(new Label { Text = "Scope", Font = new Font("Segoe UI", 9F, FontStyle.Bold), AutoSize = true }, 0, 0);
            grid.Controls.Add(new Label { Text = "Read", AutoSize = true }, 1, 0);
            grid.Controls.Add(new Label { Text = "Write", AutoSize = true }, 2, 0);
            grid.Controls.Add(new Label { Text = "Exec", AutoSize = true }, 3, 0);

            grid.Controls.Add(new Label { Text = "Owner", AutoSize = true }, 0, 1);
            grid.Controls.Add(_owR = MakeBox(), 1, 1);
            grid.Controls.Add(_owW = MakeBox(), 2, 1);
            grid.Controls.Add(_owX = MakeBox(), 3, 1);

            grid.Controls.Add(new Label { Text = "Group", AutoSize = true }, 0, 2);
            grid.Controls.Add(_grR = MakeBox(), 1, 2);
            grid.Controls.Add(_grW = MakeBox(), 2, 2);
            grid.Controls.Add(_grX = MakeBox(), 3, 2);

            grid.Controls.Add(new Label { Text = "Others", AutoSize = true }, 0, 3);
            grid.Controls.Add(_otR = MakeBox(), 1, 3);
            grid.Controls.Add(_otW = MakeBox(), 2, 3);
            grid.Controls.Add(_otX = MakeBox(), 3, 3);

            Controls.Add(grid);

            Controls.Add(new Label { Text = "Octal:", Location = new Point(16, 154), AutoSize = true });
            _txtOctal = new TextBox { Location = new Point(70, 150), Size = new Size(76, 24), Font = new Font("Consolas", 9.5F) };
            _txtOctal.TextChanged += OnOctalChanged;
            Controls.Add(_txtOctal);

            _lblSymbolic = new Label { Location = new Point(164, 154), AutoSize = true, Font = new Font("Consolas", 9.5F) };
            Controls.Add(_lblSymbolic);

            _chkRecursive = new CheckBox
            {
                Text = "Apply recursively to subfolders and files",
                Location = new Point(16, 188),
                AutoSize = true,
                Enabled = isDirectory
            };
            Controls.Add(_chkRecursive);

            var btnOk = new Button { Text = "Apply", Tag = "primary", Location = new Point(188, 224), Size = new Size(84, 28) };
            btnOk.Click += (s, e) =>
            {
                if (!SftpPermissions.TryParseOctal(_txtOctal.Text, out int parsed))
                {
                    MessageBox.Show(this, "Enter a valid 3 or 4 digit octal mode (e.g. 0644 or 0755).", "Invalid Mode",
                        MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    return;
                }
                Mode = parsed;
                DialogResult = DialogResult.OK;
                Close();
            };
            var btnCancel = new Button { Text = "Cancel", DialogResult = DialogResult.Cancel, Location = new Point(280, 224), Size = new Size(84, 28) };
            Controls.Add(btnOk);
            Controls.Add(btnCancel);

            AcceptButton = btnOk;
            CancelButton = btnCancel;

            ApplyModeToControls(Mode);
            ModernTheme.ApplyTheme(this);
        }

        private CheckBox MakeBox()
        {
            var cb = new CheckBox { AutoSize = true };
            cb.CheckedChanged += OnBoxChanged;
            return cb;
        }

        private void OnBoxChanged(object sender, EventArgs e)
        {
            if (_updating) return;
            _updating = true;
            Mode = SftpPermissions.FromBooleans(
                _owR.Checked, _owW.Checked, _owX.Checked,
                _grR.Checked, _grW.Checked, _grX.Checked,
                _otR.Checked, _otW.Checked, _otX.Checked);
            _txtOctal.Text = SftpPermissions.ToOctal(Mode);
            _lblSymbolic.Text = SftpPermissions.ToSymbolic(Mode);
            _updating = false;
        }

        private void OnOctalChanged(object sender, EventArgs e)
        {
            if (_updating) return;
            if (SftpPermissions.TryParseOctal(_txtOctal.Text, out int parsed))
            {
                Mode = parsed;
                ApplyModeToControls(Mode);
            }
        }

        private void ApplyModeToControls(int mode)
        {
            _updating = true;
            _owR.Checked = (mode & 0x100) != 0;
            _owW.Checked = (mode & 0x080) != 0;
            _owX.Checked = (mode & 0x040) != 0;
            _grR.Checked = (mode & 0x020) != 0;
            _grW.Checked = (mode & 0x010) != 0;
            _grX.Checked = (mode & 0x008) != 0;
            _otR.Checked = (mode & 0x004) != 0;
            _otW.Checked = (mode & 0x002) != 0;
            _otX.Checked = (mode & 0x001) != 0;
            _txtOctal.Text = SftpPermissions.ToOctal(mode);
            _lblSymbolic.Text = SftpPermissions.ToSymbolic(mode);
            _updating = false;
        }
    }
}
