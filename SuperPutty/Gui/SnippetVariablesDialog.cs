/*
 * Copyright (c) 2009 - 2023 Jim Radford https://www.jimradford.com/
 * Copyright (c) 2026 Bipul Jaishwal (SuperPutty Pro)
 * Licensed under the MIT License (see License.txt).
 */

using System;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;

namespace SuperPutty.Gui
{
    /// <summary>
    /// Prompts for {{variable}} placeholder values before executing a parameterized snippet.
    /// </summary>
    public sealed class SnippetVariablesDialog : Form
    {
        private readonly Dictionary<string, TextBox> _inputs = new Dictionary<string, TextBox>(StringComparer.OrdinalIgnoreCase);

        public Dictionary<string, string> Values { get; } = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        public SnippetVariablesDialog(string snippetName, string commandTemplate, IReadOnlyList<string> variables)
        {
            this.Text = $"Snippet Parameters — {snippetName}";
            this.FormBorderStyle = FormBorderStyle.FixedDialog;
            this.StartPosition = FormStartPosition.CenterParent;
            this.MinimizeBox = false;
            this.MaximizeBox = false;
            this.ShowInTaskbar = false;
            this.Font = new Font("Segoe UI", 9F);
            this.Width = 460;

            var layout = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                Padding = new Padding(16),
                ColumnCount = 2,
                AutoSize = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink
            };
            layout.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));

            var lblPreview = new Label
            {
                AutoSize = true,
                MaximumSize = new Size(410, 0),
                Text = commandTemplate,
                Font = new Font("Consolas", 9F),
                Padding = new Padding(0, 0, 0, 8)
            };
            layout.Controls.Add(lblPreview, 0, 0);
            layout.SetColumnSpan(lblPreview, 2);

            int row = 1;
            foreach (string v in variables)
            {
                var lbl = new Label
                {
                    AutoSize = true,
                    Text = v + ":",
                    Anchor = AnchorStyles.Left,
                    Margin = new Padding(0, 6, 10, 6)
                };
                var tb = new TextBox
                {
                    Dock = DockStyle.Fill,
                    Margin = new Padding(0, 4, 0, 4)
                };
                _inputs[v] = tb;
                layout.Controls.Add(lbl, 0, row);
                layout.Controls.Add(tb, 1, row);
                row++;
            }

            var btns = new FlowLayoutPanel
            {
                Dock = DockStyle.Fill,
                FlowDirection = FlowDirection.RightToLeft,
                AutoSize = true,
                Padding = new Padding(0, 12, 0, 0)
            };
            var btnRun = new Button
            {
                Text = "Run",
                Tag = "primary",
                Size = new Size(84, 28)
            };
            btnRun.Click += (s, e) =>
            {
                Values.Clear();
                foreach (var kv in _inputs)
                {
                    string val = kv.Value.Text.Trim();
                    if (string.IsNullOrEmpty(val))
                    {
                        MessageBox.Show(this, $"Please enter a value for '{kv.Key}'.", "Missing Parameter",
                            MessageBoxButtons.OK, MessageBoxIcon.Warning);
                        kv.Value.Focus();
                        return;
                    }
                    Values[kv.Key] = val;
                }
                DialogResult = DialogResult.OK;
                Close();
            };

            var btnCancel = new Button
            {
                Text = "Cancel",
                DialogResult = DialogResult.Cancel,
                Size = new Size(84, 28)
            };

            btns.Controls.Add(btnRun);
            btns.Controls.Add(btnCancel);
            layout.Controls.Add(btns, 0, row);
            layout.SetColumnSpan(btns, 2);

            this.Controls.Add(layout);
            this.AutoSize = true;
            this.AutoSizeMode = AutoSizeMode.GrowAndShrink;
            this.AcceptButton = btnRun;
            this.CancelButton = btnCancel;

            ModernTheme.ApplyTheme(this);
        }
    }
}
