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
    /// Prompts user to Overwrite, Skip, or Rename when a target file already exists during SFTP transfer.
    /// </summary>
    public sealed class dlgTransferConflict : Form
    {
        private readonly CheckBox _chkApplyAll;

        public OverwritePolicy Policy { get; private set; } = OverwritePolicy.Skip;
        public bool ApplyToAll => _chkApplyAll.Checked;

        public dlgTransferConflict(string fileName, long sourceBytes, long targetBytes)
        {
            Text = "File Already Exists";
            FormBorderStyle = FormBorderStyle.FixedDialog;
            StartPosition = FormStartPosition.CenterParent;
            MaximizeBox = false;
            MinimizeBox = false;
            ShowInTaskbar = false;
            Font = new Font("Segoe UI", 9F);
            ClientSize = new Size(440, 190);

            var lbl = new Label
            {
                Location = new Point(16, 16),
                Size = new Size(408, 66),
                Text = $"'{fileName}' already exists at the destination.\n\n" +
                       $"Source size: {SafeSftpPath.FormatBytes(sourceBytes)}\n" +
                       $"Existing size: {SafeSftpPath.FormatBytes(targetBytes)}"
            };
            Controls.Add(lbl);

            _chkApplyAll = new CheckBox
            {
                Text = "Apply choice to all remaining conflicts in this batch",
                Location = new Point(16, 94),
                AutoSize = true
            };
            Controls.Add(_chkApplyAll);

            var btns = new FlowLayoutPanel
            {
                Location = new Point(16, 134),
                Size = new Size(408, 38),
                FlowDirection = FlowDirection.RightToLeft
            };

            var btnCancel = new Button { Text = "Cancel", DialogResult = DialogResult.Cancel, Size = new Size(76, 28) };
            var btnSkip = new Button { Text = "Skip", Size = new Size(72, 28) };
            var btnRename = new Button { Text = "Rename", Size = new Size(78, 28) };
            var btnOverwrite = new Button { Text = "Overwrite", Tag = "primary", Size = new Size(88, 28) };

            btnSkip.Click += (s, e) => { Policy = OverwritePolicy.Skip; DialogResult = DialogResult.OK; Close(); };
            btnRename.Click += (s, e) => { Policy = OverwritePolicy.Rename; DialogResult = DialogResult.OK; Close(); };
            btnOverwrite.Click += (s, e) => { Policy = OverwritePolicy.Overwrite; DialogResult = DialogResult.OK; Close(); };

            btns.Controls.Add(btnCancel);
            btns.Controls.Add(btnSkip);
            btns.Controls.Add(btnRename);
            btns.Controls.Add(btnOverwrite);
            Controls.Add(btns);

            AcceptButton = btnOverwrite;
            CancelButton = btnCancel;
            ModernTheme.ApplyTheme(this);
        }
    }
}
