/*
 * Copyright (c) 2009 - 2023 Jim Radford https://www.jimradford.com/
 * Copyright (c) 2026 Bipul Jaishwal (SuperPutty Pro)
 * Licensed under the MIT License (see License.txt).
 */

using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Windows.Forms;
using SuperPutty.Config;
using SuperPutty.Core.Snippets;

namespace SuperPutty.Gui
{
    /// <summary>
    /// Full CRUD manager for saved terminal snippets with alias, category, {{variable}} hints,
    /// dangerous flag, and JSON Import/Export.
    /// </summary>
    public sealed class SnippetManagerDialog : Form
    {
        private readonly ListView _list;
        private readonly TextBox _txtName;
        private readonly TextBox _txtAlias;
        private readonly TextBox _txtCategory;
        private readonly TextBox _txtTags;
        private readonly TextBox _txtDescription;
        private readonly TextBox _txtCommand;
        private readonly CheckBox _chkNewline;
        private readonly CheckBox _chkDangerous;
        private readonly List<SnippetDefinition> _working;
        private int _selectedIndex = -1;
        private bool _suppressSelection;

        public event EventHandler SnippetsChanged;

        public SnippetManagerDialog()
        {
            _working = (SuperPuTTY.AppConfig?.Snippets ?? new List<SavedSnippet>())
                .Select(s => s.ToDefinition())
                .ToList();

            this.Text = "Manage Saved Commands & Snippets — SuperPutty Pro";
            this.Size = new Size(860, 560);
            this.MinimumSize = new Size(760, 480);
            this.StartPosition = FormStartPosition.CenterParent;
            this.Font = new Font("Segoe UI", 9F);

            var split = new SplitContainer
            {
                Dock = DockStyle.Fill,
                SplitterDistance = 320,
                Padding = new Padding(10)
            };

            // Left: list + toolbar
            var leftTop = new FlowLayoutPanel
            {
                Dock = DockStyle.Top,
                Height = 34,
                FlowDirection = FlowDirection.LeftToRight,
                WrapContents = false
            };
            var btnAdd = new Button { Text = "+ New", Size = new Size(68, 26), Margin = new Padding(0, 2, 4, 2) };
            var btnDup = new Button { Text = "Duplicate", Size = new Size(74, 26), Margin = new Padding(0, 2, 4, 2) };
            var btnDel = new Button { Text = "Delete", Size = new Size(62, 26), Margin = new Padding(0, 2, 4, 2) };
            var btnImport = new Button { Text = "Import", Size = new Size(60, 26), Margin = new Padding(0, 2, 4, 2) };
            var btnExport = new Button { Text = "Export", Size = new Size(60, 26), Margin = new Padding(0, 2, 0, 2) };
            leftTop.Controls.AddRange(new Control[] { btnAdd, btnDup, btnDel, btnImport, btnExport });

            _list = new ListView
            {
                Dock = DockStyle.Fill,
                View = View.Details,
                FullRowSelect = true,
                HideSelection = false,
                MultiSelect = false
            };
            _list.Columns.Add("Name", 150);
            _list.Columns.Add("Alias", 52);
            _list.Columns.Add("Category", 95);
            _list.SelectedIndexChanged += (s, e) =>
            {
                if (_suppressSelection) return;
                if (_list.SelectedIndices.Count > 0)
                {
                    LoadIntoEditor(_list.SelectedIndices[0]);
                }
            };

            split.Panel1.Controls.Add(_list);
            split.Panel1.Controls.Add(leftTop);

            // Right: editor form
            var editor = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 2,
                Padding = new Padding(12, 4, 4, 4)
            };
            editor.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            editor.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));

            _txtName = new TextBox { Dock = DockStyle.Fill };
            _txtAlias = new TextBox { Dock = DockStyle.Fill };
            _txtCategory = new TextBox { Dock = DockStyle.Fill };
            _txtTags = new TextBox { Dock = DockStyle.Fill };
            _txtDescription = new TextBox { Dock = DockStyle.Fill };
            _txtCommand = new TextBox
            {
                Dock = DockStyle.Fill,
                Multiline = true,
                ScrollBars = ScrollBars.Vertical,
                Font = new Font("Consolas", 9.5F),
                AcceptsReturn = true
            };
            _chkNewline = new CheckBox { Text = "Append Enter (newline) when executed", AutoSize = true, Checked = true };
            _chkDangerous = new CheckBox { Text = "Mark as Dangerous (always ask confirmation)", AutoSize = true };

            var lblHint = new Label
            {
                AutoSize = true,
                MaximumSize = new Size(420, 0),
                Text = "Tip: Use {{variable}} placeholders (e.g., sudo systemctl restart {{service}}). Typing the first 2 characters of an Alias, Name, or Command shows autocomplete suggestions.",
                Padding = new Padding(0, 4, 0, 6)
            };

            AddRow(editor, 0, "Name:", _txtName);
            AddRow(editor, 1, "Alias (2+ chars):", _txtAlias);
            AddRow(editor, 2, "Category:", _txtCategory);
            AddRow(editor, 3, "Tags (CSV):", _txtTags);
            AddRow(editor, 4, "Description:", _txtDescription);

            editor.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));
            var lblCmd = new Label { Text = "Command:", AutoSize = true, Anchor = AnchorStyles.Top | AnchorStyles.Left, Margin = new Padding(0, 8, 8, 4) };
            editor.Controls.Add(lblCmd, 0, 5);
            editor.Controls.Add(_txtCommand, 1, 5);

            editor.Controls.Add(_chkNewline, 1, 6);
            editor.Controls.Add(_chkDangerous, 1, 7);
            editor.Controls.Add(lblHint, 1, 8);

            var btnApply = new Button { Text = "Apply Changes to Snippet", AutoSize = true, MinimumSize = new Size(170, 28) };
            btnApply.Click += (s, e) => CommitCurrentEditorToWorking();
            editor.Controls.Add(btnApply, 1, 9);

            split.Panel2.Controls.Add(editor);

            // Footer
            var footer = new FlowLayoutPanel
            {
                Dock = DockStyle.Bottom,
                Height = 46,
                FlowDirection = FlowDirection.RightToLeft,
                Padding = new Padding(10, 8, 12, 8)
            };
            var btnSave = new Button { Text = "Save", Tag = "primary", Size = new Size(88, 28) };
            var btnCancel = new Button { Text = "Close", DialogResult = DialogResult.Cancel, Size = new Size(88, 28) };
            footer.Controls.Add(btnSave);
            footer.Controls.Add(btnCancel);

            btnAdd.Click += (s, e) =>
            {
                var created = new SnippetDefinition
                {
                    Name = "New Snippet",
                    Category = "General",
                    CommandText = string.Empty,
                    AppendNewLine = true
                };
                _working.Add(created);
                RefreshList(_working.Count - 1);
                _txtName.Focus();
                _txtName.SelectAll();
            };

            btnDup.Click += (s, e) =>
            {
                if (_selectedIndex < 0 || _selectedIndex >= _working.Count) return;
                CommitCurrentEditorToWorking();
                SnippetDefinition src = _working[_selectedIndex];
                _working.Add(new SnippetDefinition
                {
                    Name = src.Name + " (Copy)",
                    Alias = string.Empty,
                    Category = src.Category,
                    Description = src.Description,
                    CommandText = src.CommandText,
                    Tags = src.Tags,
                    AppendNewLine = src.AppendNewLine,
                    IsDangerous = src.IsDangerous
                });
                RefreshList(_working.Count - 1);
            };

            btnDel.Click += (s, e) =>
            {
                if (_selectedIndex < 0 || _selectedIndex >= _working.Count) return;
                _working.RemoveAt(_selectedIndex);
                _selectedIndex = -1;
                RefreshList(_working.Count > 0 ? 0 : -1);
            };

            btnImport.Click += (s, e) =>
            {
                using var ofd = new OpenFileDialog
                {
                    Filter = "JSON files (*.json)|*.json|All files (*.*)|*.*",
                    Title = "Import Snippets JSON"
                };
                if (ofd.ShowDialog(this) != DialogResult.OK) return;
                try
                {
                    string json = File.ReadAllText(ofd.FileName);
                    List<SnippetDefinition> imported = SnippetSuggestionEngine.ImportJson(json);
                    foreach (SnippetDefinition item in imported)
                    {
                        if (!string.IsNullOrWhiteSpace(item.CommandText))
                        {
                            _working.Add(item);
                        }
                    }
                    RefreshList(_working.Count > 0 ? _working.Count - 1 : -1);
                    MessageBox.Show(this, $"Imported {imported.Count} snippet(s).", "Import Complete",
                        MessageBoxButtons.OK, MessageBoxIcon.Information);
                }
                catch (Exception ex)
                {
                    MessageBox.Show(this, "Could not import snippets:\n" + ex.Message, "Import Error",
                        MessageBoxButtons.OK, MessageBoxIcon.Warning);
                }
            };

            btnExport.Click += (s, e) =>
            {
                CommitCurrentEditorToWorking();
                using var sfd = new SaveFileDialog
                {
                    Filter = "JSON files (*.json)|*.json",
                    FileName = "superputty-pro-snippets.json",
                    Title = "Export Snippets JSON"
                };
                if (sfd.ShowDialog(this) != DialogResult.OK) return;
                try
                {
                    File.WriteAllText(sfd.FileName, SnippetSuggestionEngine.ExportJson(_working));
                    MessageBox.Show(this, $"Exported {_working.Count} snippet(s).", "Export Complete",
                        MessageBoxButtons.OK, MessageBoxIcon.Information);
                }
                catch (Exception ex)
                {
                    MessageBox.Show(this, "Could not export snippets:\n" + ex.Message, "Export Error",
                        MessageBoxButtons.OK, MessageBoxIcon.Warning);
                }
            };

            btnSave.Click += (s, e) =>
            {
                CommitCurrentEditorToWorking();
                SuperPuTTY.AppConfig.Snippets = _working
                    .Where(x => !string.IsNullOrWhiteSpace(x.CommandText))
                    .Select(SavedSnippet.FromDefinition)
                    .ToList();
                SuperPuTTY.SaveAppConfig();
                SnippetsChanged?.Invoke(this, EventArgs.Empty);
                DialogResult = DialogResult.OK;
                Close();
            };

            this.Controls.Add(split);
            this.Controls.Add(footer);
            this.CancelButton = btnCancel;

            RefreshList(_working.Count > 0 ? 0 : -1);
            ModernTheme.ApplyTheme(this);
        }

        private static void AddRow(TableLayoutPanel table, int row, string labelText, Control input)
        {
            table.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            var lbl = new Label
            {
                Text = labelText,
                AutoSize = true,
                Anchor = AnchorStyles.Left,
                Margin = new Padding(0, 6, 8, 6)
            };
            input.Margin = new Padding(0, 4, 0, 4);
            table.Controls.Add(lbl, 0, row);
            table.Controls.Add(input, 1, row);
        }

        private void RefreshList(int selectIndex)
        {
            _suppressSelection = true;
            _list.BeginUpdate();
            _list.Items.Clear();
            foreach (SnippetDefinition s in _working)
            {
                var item = new ListViewItem(string.IsNullOrWhiteSpace(s.Name) ? "(unnamed)" : s.Name);
                item.SubItems.Add(s.Alias ?? string.Empty);
                item.SubItems.Add(string.IsNullOrWhiteSpace(s.Category) ? "General" : s.Category);
                _list.Items.Add(item);
            }
            _list.EndUpdate();

            if (selectIndex >= 0 && selectIndex < _list.Items.Count)
            {
                _list.Items[selectIndex].Selected = true;
                _list.Items[selectIndex].EnsureVisible();
                LoadIntoEditor(selectIndex);
            }
            else
            {
                _selectedIndex = -1;
                ClearEditor();
            }
            _suppressSelection = false;
        }

        private void LoadIntoEditor(int index)
        {
            if (index < 0 || index >= _working.Count) return;
            _selectedIndex = index;
            SnippetDefinition s = _working[index];
            _txtName.Text = s.Name ?? string.Empty;
            _txtAlias.Text = s.Alias ?? string.Empty;
            _txtCategory.Text = string.IsNullOrWhiteSpace(s.Category) ? "General" : s.Category;
            _txtTags.Text = s.Tags ?? string.Empty;
            _txtDescription.Text = s.Description ?? string.Empty;
            _txtCommand.Text = s.CommandText ?? string.Empty;
            _chkNewline.Checked = s.AppendNewLine;
            _chkDangerous.Checked = s.IsDangerous;
        }

        private void ClearEditor()
        {
            _txtName.Text = string.Empty;
            _txtAlias.Text = string.Empty;
            _txtCategory.Text = "General";
            _txtTags.Text = string.Empty;
            _txtDescription.Text = string.Empty;
            _txtCommand.Text = string.Empty;
            _chkNewline.Checked = true;
            _chkDangerous.Checked = false;
        }

        private void CommitCurrentEditorToWorking()
        {
            if (_selectedIndex < 0 || _selectedIndex >= _working.Count) return;
            SnippetDefinition s = _working[_selectedIndex];
            s.Name = _txtName.Text.Trim();
            s.Alias = _txtAlias.Text.Trim();
            s.Category = string.IsNullOrWhiteSpace(_txtCategory.Text) ? "General" : _txtCategory.Text.Trim();
            s.Tags = _txtTags.Text.Trim();
            s.Description = _txtDescription.Text.Trim();
            s.CommandText = _txtCommand.Text;
            s.AppendNewLine = _chkNewline.Checked;
            s.IsDangerous = _chkDangerous.Checked;

            if (_selectedIndex < _list.Items.Count)
            {
                _list.Items[_selectedIndex].Text = string.IsNullOrWhiteSpace(s.Name) ? "(unnamed)" : s.Name;
                _list.Items[_selectedIndex].SubItems[1].Text = s.Alias;
                _list.Items[_selectedIndex].SubItems[2].Text = s.Category;
            }
        }
    }
}
