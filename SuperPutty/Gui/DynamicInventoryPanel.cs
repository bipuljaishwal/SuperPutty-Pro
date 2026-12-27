#nullable enable
/*
 * Copyright (c) 2009 - 2023 Jim Radford https://www.jimradford.com/
 * Copyright (c) 2026 Bipul Jaishwal (SuperPutty Pro)
 * Licensed under the MIT License (see License.txt).
 */

using System;
using System.Collections.Generic;
using System.Drawing;
using System.Threading.Tasks;
using System.Windows.Forms;
using SuperPutty.Core.Abstractions;

namespace SuperPutty.Gui
{
    /// <summary>
    /// Read-only, refreshable dock panel aggregating dynamic inventory sources
    /// (Docker, Kubernetes, Tailscale, AWS SSM, Azure VMs, OCI, and trusted plugins).
    /// </summary>
    public sealed class DynamicInventoryPanel : ToolWindow
    {
        private readonly List<IInventorySource> _sources = new List<IInventorySource>();
        private readonly TreeView _tree;
        private readonly Label _status;
        private readonly Button _btnRefresh;

        public event EventHandler<InventoryItem>? ItemActivated;

        public DynamicInventoryPanel(IEnumerable<IInventorySource>? sources = null)
        {
            if (sources != null)
            {
                _sources.AddRange(sources);
            }

            ModernPalette p = ModernTheme.Palette;
            this.Text = "Dynamic Inventory";
            this.TabText = "Inventory";
            this.BackColor = p.SurfaceBg;
            this.ForeColor = p.TextPrimary;

            var topBar = new Panel { Dock = DockStyle.Top, Height = 36, BackColor = p.SurfaceAltBg, Padding = new Padding(8, 5, 8, 5) };
            _btnRefresh = new Button
            {
                Text = "Refresh All",
                Dock = DockStyle.Left,
                Width = 96,
                FlatStyle = FlatStyle.Flat,
                BackColor = p.Accent,
                ForeColor = p.AccentText
            };
            _btnRefresh.FlatAppearance.BorderSize = 0;
            _btnRefresh.Click += async (s, e) => await RefreshAllAsync();
            topBar.Controls.Add(_btnRefresh);

            _tree = new TreeView
            {
                Dock = DockStyle.Fill,
                BorderStyle = BorderStyle.None,
                BackColor = p.SurfaceBg,
                ForeColor = p.TextPrimary,
                ShowLines = false
            };
            _tree.NodeMouseDoubleClick += (s, e) =>
            {
                if (e.Node?.Tag is InventoryItem item)
                {
                    ItemActivated?.Invoke(this, item);
                }
            };

            _status = new Label
            {
                Dock = DockStyle.Bottom,
                Height = 22,
                Text = "Read-only inventory. Click Refresh All to discover targets.",
                BackColor = p.StatusBg,
                ForeColor = p.StatusText,
                TextAlign = ContentAlignment.MiddleLeft
            };

            this.Controls.Add(_tree);
            this.Controls.Add(topBar);
            this.Controls.Add(_status);
        }

        public void RegisterSource(IInventorySource source)
        {
            if (source == null) throw new ArgumentNullException(nameof(source));
            _sources.Add(source);
        }

        public async Task RefreshAllAsync()
        {
            _btnRefresh.Enabled = false;
            _status.Text = "Discovering targets...";

            try
            {
                _tree.BeginUpdate();
                _tree.Nodes.Clear();

                int total = 0;
                foreach (IInventorySource source in _sources)
                {
                    var root = new TreeNode(source.DisplayName);
                    bool available = await source.CheckAvailabilityAsync();
                    if (!available)
                    {
                        root.Text = $"{source.DisplayName} (CLI unavailable)";
                        _tree.Nodes.Add(root);
                        continue;
                    }

                    InventoryRefreshResult result = await source.RefreshAsync();
                    if (!result.Succeeded)
                    {
                        root.Text = $"{source.DisplayName} (error: {result.ErrorMessage})";
                        _tree.Nodes.Add(root);
                        continue;
                    }

                    root.Text = $"{source.DisplayName} ({result.Items.Count})";
                    foreach (InventoryItem item in result.Items)
                    {
                        var node = new TreeNode($"{item.DisplayName} [{item.Protocol}]") { Tag = item };
                        root.Nodes.Add(node);
                        total++;
                    }
                    root.Expand();
                    _tree.Nodes.Add(root);
                }

                _status.Text = $"Discovered {total} targets across {_sources.Count} sources.";
            }
            finally
            {
                _tree.EndUpdate();
                _btnRefresh.Enabled = true;
            }
        }
    }
}
