/*
 * Copyright (c) 2009 - 2023 Jim Radford https://www.jimradford.com/
 * Copyright (c) 2026 Bipul Jaishwal (SuperPutty Pro)
 * Licensed under the MIT License (see License.txt).
 */

using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;
using SuperPutty.Config;
using SuperPutty.Core.Snippets;

namespace SuperPutty.Gui
{
    /// <summary>
    /// Dockable sidebar panel displaying saved snippets grouped by category
    /// with instant search, 1-click Run (active tab), Broadcast, and Copy.
    /// </summary>
    public sealed class SnippetsPanel : ToolWindow
    {
        private readonly TextBox _searchBox;
        private readonly ListView _list;

        public event EventHandler<SnippetDefinition> RunSnippetRequested;
        public event EventHandler<SnippetDefinition> BroadcastSnippetRequested;
        public event EventHandler ManageSnippetsRequested;

        public SnippetsPanel()
        {
            this.Text = "Snippets";
            this.TabText = "Snippets";

            var topBar = new Panel { Dock = DockStyle.Top, Height = 36, Padding = new Padding(6, 5, 6, 4) };
            _searchBox = new TextBox
            {
                Dock = DockStyle.Fill,
                PlaceholderText = "Search snippets (alias, name, cmd)..."
            };
            _searchBox.TextChanged += (s, e) => RefreshSnippets();

            var btnManage = new Button
            {
                Text = "Manage...",
                Dock = DockStyle.Right,
                Width = 76,
                Margin = new Padding(6, 0, 0, 0)
            };
            btnManage.Click += (s, e) => ManageSnippetsRequested?.Invoke(this, EventArgs.Empty);

            topBar.Controls.Add(_searchBox);
            topBar.Controls.Add(new Panel { Dock = DockStyle.Right, Width = 6 });
            topBar.Controls.Add(btnManage);

            _list = new ListView
            {
                Dock = DockStyle.Fill,
                View = View.Details,
                FullRowSelect = true,
                MultiSelect = false,
                ShowGroups = true,
                HeaderStyle = ColumnHeaderStyle.Nonclickable
            };
            _list.Columns.Add("Snippet", 140);
            _list.Columns.Add("Alias", 46);
            _list.Columns.Add("Command", 220);

            _list.DoubleClick += (s, e) => TriggerSelected(broadcast: false);
            _list.KeyDown += (s, e) =>
            {
                if (e.KeyCode == Keys.Enter)
                {
                    TriggerSelected(broadcast: e.Shift);
                    e.Handled = true;
                }
            };

            var actionsBar = new FlowLayoutPanel
            {
                Dock = DockStyle.Bottom,
                Height = 36,
                Padding = new Padding(6, 4, 6, 4),
                FlowDirection = FlowDirection.LeftToRight,
                WrapContents = false
            };
            var btnRun = new Button { Text = "▶ Run", Tag = "primary", Size = new Size(70, 26) };
            var btnBroadcast = new Button { Text = "Broadcast", Size = new Size(80, 26) };
            var btnCopy = new Button { Text = "Copy", Size = new Size(60, 26) };

            btnRun.Click += (s, e) => TriggerSelected(broadcast: false);
            btnBroadcast.Click += (s, e) => TriggerSelected(broadcast: true);
            btnCopy.Click += (s, e) =>
            {
                SnippetDefinition d = GetSelectedSnippet();
                if (d != null && !string.IsNullOrEmpty(d.CommandText))
                {
                    try { Clipboard.SetText(d.CommandText); } catch { }
                    SuperPuTTY.ReportStatus($"Copied snippet '{d.Name}'.");
                }
            };

            actionsBar.Controls.AddRange(new Control[] { btnRun, btnBroadcast, btnCopy });

            var menu = new ContextMenuStrip();
            menu.Items.Add("Run on Active Tab", null, (s, e) => TriggerSelected(broadcast: false));
            menu.Items.Add("Broadcast to Targeted Tabs", null, (s, e) => TriggerSelected(broadcast: true));
            menu.Items.Add("Copy Command", null, (s, e) =>
            {
                SnippetDefinition d = GetSelectedSnippet();
                if (d != null && !string.IsNullOrEmpty(d.CommandText))
                {
                    try { Clipboard.SetText(d.CommandText); } catch { }
                }
            });
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add("Manage Snippets...", null, (s, e) => ManageSnippetsRequested?.Invoke(this, EventArgs.Empty));
            _list.ContextMenuStrip = menu;

            this.Controls.Add(_list);
            this.Controls.Add(topBar);
            this.Controls.Add(actionsBar);

            ModernTheme.ApplyTheme(this);
            RefreshSnippets();
        }

        public void RefreshSnippets()
        {
            if (IsDisposed) return;

            List<SnippetDefinition> all = (SuperPuTTY.AppConfig?.Snippets ?? new List<SavedSnippet>())
                .Select(s => s.ToDefinition())
                .ToList();

            string query = _searchBox.Text.Trim();
            IReadOnlyList<SnippetDefinition> filtered = string.IsNullOrEmpty(query)
                ? all.OrderBy(s => s.Category, StringComparer.OrdinalIgnoreCase)
                     .ThenByDescending(s => s.UseCount)
                     .ThenBy(s => s.Name, StringComparer.OrdinalIgnoreCase)
                     .ToList()
                : SnippetSuggestionEngine.Suggest(all, query, forceAll: true, maxResults: 100)
                     .Select(x => x.Snippet)
                     .ToList();

            _list.BeginUpdate();
            _list.Items.Clear();
            _list.Groups.Clear();

            var groups = new Dictionary<string, ListViewGroup>(StringComparer.OrdinalIgnoreCase);
            foreach (SnippetDefinition s in filtered)
            {
                string cat = string.IsNullOrWhiteSpace(s.Category) ? "General" : s.Category;
                if (!groups.TryGetValue(cat, out ListViewGroup grp))
                {
                    grp = new ListViewGroup(cat);
                    groups[cat] = grp;
                    _list.Groups.Add(grp);
                }

                string label = s.IsDangerous ? $"⚠ {s.Name}" : s.Name;
                var item = new ListViewItem(label, grp) { Tag = s };
                item.SubItems.Add(s.Alias ?? string.Empty);
                item.SubItems.Add((s.CommandText ?? string.Empty).Replace("\r", " ").Replace("\n", " ↵ "));
                _list.Items.Add(item);
            }
            _list.EndUpdate();
        }

        private SnippetDefinition GetSelectedSnippet()
        {
            return _list.SelectedItems.Count > 0 ? _list.SelectedItems[0].Tag as SnippetDefinition : null;
        }

        private void TriggerSelected(bool broadcast)
        {
            SnippetDefinition d = GetSelectedSnippet();
            if (d == null) return;
            if (broadcast)
                BroadcastSnippetRequested?.Invoke(this, d);
            else
                RunSnippetRequested?.Invoke(this, d);
        }
    }
}
