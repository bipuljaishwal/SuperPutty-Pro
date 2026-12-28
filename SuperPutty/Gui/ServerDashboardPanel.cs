/*
 * Copyright (c) 2009 - 2023 Jim Radford https://www.jimradford.com/
 * Copyright (c) 2026 Bipul Jaishwal (SuperPutty Pro)
 * Licensed under the MIT License (see License.txt).
 */

#nullable enable
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Linq;
using System.Text;
using System.Windows.Forms;
using SuperPutty.Core.Telemetry;
using WeifenLuo.WinFormsUI.Docking;

namespace SuperPutty.Gui
{
    /// <summary>
    /// Dockable Sidebar Server Dashboard rendering live CPU %, RAM %, Disk %, Uptime,
    /// and Network RX/TX sparkline cards for every connected SSH server with Green / Yellow / Red health.
    /// </summary>
    public sealed class ServerDashboardPanel : ToolWindow
    {
        private readonly FlowLayoutPanel _cardsHost;
        private readonly Label _emptyLabel;
        private readonly Label _summaryLabel;
        private readonly ComboBox _intervalCombo;
        private readonly Button _btnPause;
        private readonly Button[] _filterButtons;
        private readonly Dictionary<string, ServerHealthCard> _cards = new Dictionary<string, ServerHealthCard>(StringComparer.OrdinalIgnoreCase);
        private readonly ToolTip _toolTip;
        private readonly ContextMenuStrip _cardMenu;

        private string? _contextServerKey;
        private ServerHealthSnapshot? _contextSnapshot;
        private ServerHealthState? _activeFilter;
        private IReadOnlyList<ServerHealthSnapshot> _lastSnapshots = Array.Empty<ServerHealthSnapshot>();

        public bool IsPaused { get; private set; }
        public int PollingIntervalSeconds { get; private set; } = 5;

        public event EventHandler<string>? FocusServerRequested;
        public event EventHandler<string>? OpenSftpRequested;
        public event EventHandler<string>? OpenTunnelRequested;
        public event EventHandler<string>? ReconnectRequested;
        public event EventHandler? RefreshNowRequested;
        public event EventHandler<int>? IntervalChanged;
        public event EventHandler<bool>? PausedChanged;

        public ServerDashboardPanel()
        {
            Text = "Server Dashboard";
            TabText = "Dashboard";
            HideOnClose = true;
            AutoScaleMode = AutoScaleMode.Dpi;

            ModernPalette p = ModernTheme.Palette;
            BackColor = p.WindowBg;
            ForeColor = p.TextPrimary;

            _toolTip = new ToolTip
            {
                InitialDelay = 250,
                ReshowDelay = 120,
                AutoPopDelay = 12000,
                ShowAlways = true
            };

            _cardMenu = BuildCardContextMenu();

            // Header / filter bar
            var headerPanel = new TableLayoutPanel
            {
                Dock = DockStyle.Top,
                AutoSize = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink,
                ColumnCount = 1,
                RowCount = 2,
                Padding = new Padding(8, 8, 8, 6),
                BackColor = p.SurfaceAltBg
            };

            var rowControls = new FlowLayoutPanel
            {
                Dock = DockStyle.Fill,
                AutoSize = true,
                WrapContents = true,
                FlowDirection = FlowDirection.LeftToRight,
                Margin = Padding.Empty
            };

            _summaryLabel = new Label
            {
                Text = "0 servers",
                AutoSize = true,
                Font = new Font("Segoe UI", 8.25F, FontStyle.Bold),
                ForeColor = p.TextSecondary,
                Margin = new Padding(2, 5, 8, 2)
            };

            _btnPause = MakeToolbarButton("Pause", p);
            _btnPause.Click += (s, e) =>
            {
                IsPaused = !IsPaused;
                _btnPause.Text = IsPaused ? "Resume" : "Pause";
                PausedChanged?.Invoke(this, IsPaused);
            };

            var btnRefresh = MakeToolbarButton("Refresh", p);
            btnRefresh.Click += (s, e) => RefreshNowRequested?.Invoke(this, EventArgs.Empty);

            _intervalCombo = new ComboBox
            {
                DropDownStyle = ComboBoxStyle.DropDownList,
                Width = 58,
                Font = new Font("Segoe UI", 8F),
                Margin = new Padding(4, 2, 0, 2)
            };
            _intervalCombo.Items.AddRange(new object[] { "5s", "10s", "30s" });
            _intervalCombo.SelectedIndex = 0;
            _intervalCombo.SelectedIndexChanged += (s, e) =>
            {
                int secs = _intervalCombo.SelectedIndex switch
                {
                    1 => 10,
                    2 => 30,
                    _ => 5
                };
                PollingIntervalSeconds = secs;
                IntervalChanged?.Invoke(this, secs);
            };

            rowControls.Controls.Add(_summaryLabel);
            rowControls.Controls.Add(_btnPause);
            rowControls.Controls.Add(btnRefresh);
            rowControls.Controls.Add(_intervalCombo);

            var rowFilters = new FlowLayoutPanel
            {
                Dock = DockStyle.Fill,
                AutoSize = true,
                WrapContents = true,
                FlowDirection = FlowDirection.LeftToRight,
                Margin = new Padding(0, 4, 0, 0)
            };

            var btnAll = MakeFilterButton("All", null, p);
            var btnOk = MakeFilterButton("Healthy", ServerHealthState.Healthy, p);
            var btnWarn = MakeFilterButton("Warning", ServerHealthState.Warning, p);
            var btnCrit = MakeFilterButton("Critical", ServerHealthState.Critical, p);
            _filterButtons = new[] { btnAll, btnOk, btnWarn, btnCrit };

            foreach (Button b in _filterButtons)
            {
                rowFilters.Controls.Add(b);
            }

            headerPanel.Controls.Add(rowControls, 0, 0);
            headerPanel.Controls.Add(rowFilters, 0, 1);

            var divider = new Panel { Dock = DockStyle.Top, Height = 1, BackColor = p.BorderSoft };

            _cardsHost = new FlowLayoutPanel
            {
                Dock = DockStyle.Fill,
                AutoScroll = true,
                FlowDirection = FlowDirection.TopDown,
                WrapContents = false,
                Padding = new Padding(8, 8, 8, 12),
                BackColor = p.WindowBg
            };
            _cardsHost.Resize += (s, e) => ResizeCardsToFit();

            _emptyLabel = new Label
            {
                Text = "No active SSH servers monitored yet.\n\nOpen an SSH tab with plink.exe beside putty.exe (or a saved Vault Secret) to see live CPU, RAM, Disk & Network graphs here.",
                ForeColor = p.TextMuted,
                Font = new Font("Segoe UI", 8.75F),
                AutoSize = false,
                Size = new Size(260, 110),
                TextAlign = ContentAlignment.MiddleCenter,
                Margin = new Padding(8, 24, 8, 8)
            };
            _cardsHost.Controls.Add(_emptyLabel);

            Controls.Add(_cardsHost);
            Controls.Add(divider);
            Controls.Add(headerPanel);

            UpdateFilterStyles();
            ModernTheme.ApplyTheme(this);
            ModernTheme.ThemeChanged += OnThemeChanged;
        }

        public void UpdateServers(IReadOnlyList<ServerHealthSnapshot> snapshots)
        {
            if (IsDisposed) return;
            if (InvokeRequired)
            {
                BeginInvoke(new Action<IReadOnlyList<ServerHealthSnapshot>>(UpdateServers), snapshots);
                return;
            }

            _lastSnapshots = snapshots ?? Array.Empty<ServerHealthSnapshot>();
            RenderCards();
        }

        private void RenderCards()
        {
            if (IsDisposed) return;

            int healthy = _lastSnapshots.Count(s => s.Health == ServerHealthState.Healthy);
            int warn = _lastSnapshots.Count(s => s.Health == ServerHealthState.Warning);
            int crit = _lastSnapshots.Count(s => s.Health == ServerHealthState.Critical);
            string summary = _lastSnapshots.Count == 0
                ? "0 servers"
                : crit > 0
                    ? $"{_lastSnapshots.Count} ({crit} crit, {warn} warn)"
                    : warn > 0
                        ? $"{_lastSnapshots.Count} ({warn} warn)"
                        : $"{_lastSnapshots.Count} online";
            _summaryLabel.Text = summary;
            _summaryLabel.ForeColor = crit > 0
                ? Color.FromArgb(239, 68, 68)
                : warn > 0
                    ? Color.FromArgb(245, 158, 11)
                    : healthy > 0
                        ? Color.FromArgb(16, 185, 129)
                        : ModernTheme.Palette.TextSecondary;

            var filtered = _activeFilter.HasValue
                ? _lastSnapshots.Where(s => s.Health == _activeFilter.Value).ToList()
                : _lastSnapshots.ToList();

            var activeKeys = new HashSet<string>(filtered.Select(s => s.ServerKey), StringComparer.OrdinalIgnoreCase);

            _cardsHost.SuspendLayout();
            try
            {
                // Remove stale cards
                foreach (string existingKey in _cards.Keys.ToList())
                {
                    if (!activeKeys.Contains(existingKey))
                    {
                        ServerHealthCard stale = _cards[existingKey];
                        _cardsHost.Controls.Remove(stale);
                        _cards.Remove(existingKey);
                        stale.Dispose();
                    }
                }

                if (filtered.Count == 0)
                {
                    _emptyLabel.Text = _lastSnapshots.Count == 0
                        ? "No active SSH servers monitored yet.\n\nOpen an SSH tab with plink.exe beside putty.exe (or a saved Vault Secret) to see live CPU, RAM, Disk & Network graphs here."
                        : $"No servers match filter '{_activeFilter}'.";
                    if (!_cardsHost.Controls.Contains(_emptyLabel))
                    {
                        _cardsHost.Controls.Add(_emptyLabel);
                    }
                    _emptyLabel.Visible = true;
                    _emptyLabel.Width = Math.Max(180, _cardsHost.ClientSize.Width - 28);
                    return;
                }

                _emptyLabel.Visible = false;
                if (_cardsHost.Controls.Contains(_emptyLabel))
                {
                    _cardsHost.Controls.Remove(_emptyLabel);
                }

                int targetWidth = GetCardWidth();
                int idx = 0;
                foreach (ServerHealthSnapshot snap in filtered)
                {
                    if (!_cards.TryGetValue(snap.ServerKey, out ServerHealthCard? card))
                    {
                        card = new ServerHealthCard(snap.ServerKey)
                        {
                            Width = targetWidth,
                            Height = 114,
                            Margin = new Padding(0, 0, 0, 8),
                            Cursor = Cursors.Hand
                        };
                        card.Click += (s, e) => FocusServerRequested?.Invoke(this, ((ServerHealthCard)s!).ServerKey);
                        card.MouseUp += (s, e) =>
                        {
                            if (e.Button == MouseButtons.Right && s is ServerHealthCard c)
                            {
                                _contextServerKey = c.ServerKey;
                                _contextSnapshot = c.Snapshot;
                                _cardMenu.Show(c, e.Location);
                            }
                        };
                        _cards[snap.ServerKey] = card;
                        _cardsHost.Controls.Add(card);
                    }
                    else
                    {
                        card.Width = targetWidth;
                    }

                    card.SetSnapshot(snap);
                    _toolTip.SetToolTip(card, BuildTooltipText(snap));
                    if (_cardsHost.Controls.GetChildIndex(card) != idx)
                    {
                        _cardsHost.Controls.SetChildIndex(card, idx);
                    }
                    idx++;
                }
            }
            finally
            {
                _cardsHost.ResumeLayout(true);
            }
        }

        private int GetCardWidth()
        {
            int scrollbar = _cardsHost.VerticalScroll.Visible ? SystemInformation.VerticalScrollBarWidth : 4;
            return Math.Max(220, _cardsHost.ClientSize.Width - _cardsHost.Padding.Horizontal - scrollbar - 4);
        }

        private void ResizeCardsToFit()
        {
            int w = GetCardWidth();
            foreach (ServerHealthCard card in _cards.Values)
            {
                if (card.Width != w) card.Width = w;
            }
            if (_emptyLabel.Visible)
            {
                _emptyLabel.Width = Math.Max(180, _cardsHost.ClientSize.Width - 28);
            }
        }

        private ContextMenuStrip BuildCardContextMenu()
        {
            var menu = new ContextMenuStrip();
            menu.Items.Add("Focus Tab", null, (s, e) =>
            {
                if (_contextServerKey != null) FocusServerRequested?.Invoke(this, _contextServerKey);
            });
            menu.Items.Add("Open SFTP Browser", null, (s, e) =>
            {
                if (_contextServerKey != null) OpenSftpRequested?.Invoke(this, _contextServerKey);
            });
            menu.Items.Add("Open Tunnel Manager", null, (s, e) =>
            {
                if (_contextServerKey != null) OpenTunnelRequested?.Invoke(this, _contextServerKey);
            });
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add("Copy Metrics", null, (s, e) =>
            {
                if (_contextSnapshot != null)
                {
                    try { Clipboard.SetText(BuildTooltipText(_contextSnapshot)); } catch { }
                }
            });
            menu.Items.Add("Reconnect", null, (s, e) =>
            {
                if (_contextServerKey != null) ReconnectRequested?.Invoke(this, _contextServerKey);
            });
            return menu;
        }

        private Button MakeToolbarButton(string text, ModernPalette p)
        {
            var btn = new Button
            {
                Text = text,
                AutoSize = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink,
                FlatStyle = FlatStyle.Flat,
                Font = new Font("Segoe UI", 7.75F),
                BackColor = p.SurfaceBg,
                ForeColor = p.TextPrimary,
                Padding = new Padding(5, 1, 5, 1),
                Margin = new Padding(2, 1, 2, 1),
                Cursor = Cursors.Hand
            };
            btn.FlatAppearance.BorderSize = 1;
            btn.FlatAppearance.BorderColor = p.BorderSoft;
            return btn;
        }

        private Button MakeFilterButton(string text, ServerHealthState? state, ModernPalette p)
        {
            var btn = new Button
            {
                Text = text,
                Tag = state,
                AutoSize = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink,
                FlatStyle = FlatStyle.Flat,
                Font = new Font("Segoe UI", 7.5F, FontStyle.Bold),
                BackColor = p.SurfaceBg,
                ForeColor = p.TextSecondary,
                Padding = new Padding(5, 1, 5, 1),
                Margin = new Padding(0, 1, 4, 1),
                Cursor = Cursors.Hand
            };
            btn.FlatAppearance.BorderSize = 1;
            btn.FlatAppearance.BorderColor = p.BorderSoft;
            btn.Click += (s, e) =>
            {
                _activeFilter = state;
                UpdateFilterStyles();
                RenderCards();
            };
            return btn;
        }

        private void UpdateFilterStyles()
        {
            ModernPalette p = ModernTheme.Palette;
            foreach (Button btn in _filterButtons)
            {
                var st = btn.Tag as ServerHealthState?;
                bool active = st == _activeFilter;
                Color accent = st switch
                {
                    ServerHealthState.Healthy => Color.FromArgb(16, 185, 129),
                    ServerHealthState.Warning => Color.FromArgb(245, 158, 11),
                    ServerHealthState.Critical => Color.FromArgb(239, 68, 68),
                    _ => p.Accent
                };
                btn.BackColor = active ? accent : p.SurfaceBg;
                btn.ForeColor = active ? Color.White : p.TextSecondary;
                btn.FlatAppearance.BorderColor = active ? accent : p.BorderSoft;
                btn.FlatAppearance.MouseOverBackColor = active ? accent : p.HoverBg;
            }
        }

        private static string BuildTooltipText(ServerHealthSnapshot snap)
        {
            var sb = new StringBuilder();
            sb.AppendLine($"{snap.DisplayName} ({snap.Endpoint})");
            sb.AppendLine($"Health: {snap.Health}  |  Source: {snap.SourceLabel}");
            if (!string.IsNullOrWhiteSpace(snap.Environment))
                sb.AppendLine($"Environment: {snap.Environment}");
            if (snap.Latest != null)
            {
                TelemetrySample s = snap.Latest;
                string cpu = s.CpuUsagePercent.HasValue ? $"{s.CpuUsagePercent.Value:0.0}%" : "warming up";
                string load = s.Load1m.HasValue
                    ? $"{s.Load1m.Value:0.00} / {(s.Load5m ?? 0):0.00} / {(s.Load15m ?? 0):0.00}"
                    : "--";
                sb.AppendLine($"CPU: {cpu}  |  Load (1/5/15m): {load}");
                if (s.MemoryUsedBytes.HasValue && s.MemoryTotalBytes.HasValue && s.MemoryTotalBytes.Value > 0)
                {
                    double usedGb = s.MemoryUsedBytes.Value / (1024.0 * 1024.0 * 1024.0);
                    double totalGb = s.MemoryTotalBytes.Value / (1024.0 * 1024.0 * 1024.0);
                    sb.AppendLine($"RAM: {usedGb:0.00} / {totalGb:0.00} GB ({s.RamUsagePercent:0.0}%)");
                }
                if (s.DiskUsagePercent.HasValue)
                    sb.AppendLine($"Disk (/): {s.DiskUsagePercent.Value:0.0}%");
                if (s.NetRxKBps.HasValue || s.NetTxKBps.HasValue)
                    sb.AppendLine($"Net RX/TX: {s.NetRxKBps ?? 0:0.0} / {s.NetTxKBps ?? 0:0.0} KB/s");
                if (!string.IsNullOrWhiteSpace(s.UptimeDisplay))
                    sb.AppendLine($"Uptime: {s.UptimeDisplay}");
            }
            if (!string.IsNullOrWhiteSpace(snap.LastError))
            {
                sb.AppendLine($"Last error: {snap.LastError}");
            }
            return sb.ToString().TrimEnd();
        }

        private void OnThemeChanged(object? sender, EventArgs e)
        {
            if (IsDisposed) return;
            ModernTheme.ApplyTheme(this);
            BackColor = ModernTheme.Palette.WindowBg;
            _cardsHost.BackColor = ModernTheme.Palette.WindowBg;
            UpdateFilterStyles();
            foreach (ServerHealthCard card in _cards.Values)
            {
                card.Invalidate();
            }
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                ModernTheme.ThemeChanged -= OnThemeChanged;
                _toolTip.Dispose();
                _cardMenu.Dispose();
            }
            base.Dispose(disposing);
        }

        /// <summary>
        /// Custom double-buffered GDI+ card showing server health stripe, env badge,
        /// CPU/RAM sparklines with translucent fill, and Disk progress bar.
        /// </summary>
        private sealed class ServerHealthCard : Control
        {
            private bool _hover;

            public string ServerKey { get; }
            public ServerHealthSnapshot? Snapshot { get; private set; }

            public ServerHealthCard(string serverKey)
            {
                ServerKey = serverKey;
                DoubleBuffered = true;
                SetStyle(
                    ControlStyles.OptimizedDoubleBuffer |
                    ControlStyles.AllPaintingInWmPaint |
                    ControlStyles.UserPaint |
                    ControlStyles.ResizeRedraw,
                    true);
            }

            public void SetSnapshot(ServerHealthSnapshot snapshot)
            {
                Snapshot = snapshot;
                Invalidate();
            }

            protected override void OnMouseEnter(EventArgs e)
            {
                _hover = true;
                Invalidate();
                base.OnMouseEnter(e);
            }

            protected override void OnMouseLeave(EventArgs e)
            {
                _hover = false;
                Invalidate();
                base.OnMouseLeave(e);
            }

            protected override void OnPaint(PaintEventArgs e)
            {
                Graphics g = e.Graphics;
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;

                ModernPalette p = ModernTheme.Palette;
                Rectangle rect = new Rectangle(0, 0, Width - 1, Height - 1);

                Color cardBg = _hover ? p.HoverBg : p.SurfaceBg;
                using (GraphicsPath path = CreateRoundedRect(rect, 6))
                {
                    using (var bgBrush = new SolidBrush(cardBg))
                        g.FillPath(bgBrush, path);
                    using (var borderPen = new Pen(_hover ? p.Accent : p.BorderSoft, 1))
                        g.DrawPath(borderPen, path);
                }

                ServerHealthSnapshot? snap = Snapshot;
                Color healthColor = GetHealthColor(snap?.Health ?? ServerHealthState.Offline);

                // Left health stripe
                using (var stripeBrush = new SolidBrush(healthColor))
                {
                    g.FillRectangle(stripeBrush, 1, 5, 4, Height - 10);
                }

                if (snap == null) return;

                using var titleFont = new Font("Segoe UI", 8.75F, FontStyle.Bold);
                using var metaFont = new Font("Segoe UI", 7.25F, FontStyle.Regular);
                using var badgeFont = new Font("Segoe UI", 6.75F, FontStyle.Bold);
                using var textBrush = new SolidBrush(p.TextPrimary);
                using var mutedBrush = new SolidBrush(p.TextMuted);

                int left = 12;
                int right = Width - 10;

                // Row 1: Server name + Environment badge
                int badgeWidth = 0;
                string envUpper = (snap.Environment ?? string.Empty).Trim().ToUpperInvariant();
                if (!string.IsNullOrEmpty(envUpper) && envUpper != "AUTO")
                {
                    Size bSize = TextRenderer.MeasureText(g, envUpper, badgeFont, new Size(100, 16), TextFormatFlags.NoPadding);
                    badgeWidth = bSize.Width + 10;
                    Rectangle bRect = new Rectangle(right - badgeWidth, 7, badgeWidth, 16);
                    Color bColor = envUpper == "PROD"
                        ? Color.FromArgb(220, 38, 38)
                        : envUpper == "STAGING"
                            ? Color.FromArgb(217, 119, 6)
                            : Color.FromArgb(16, 185, 129);
                    using var bPath = CreateRoundedRect(bRect, 3);
                    using var bBrush = new SolidBrush(bColor);
                    g.FillPath(bBrush, bPath);
                    TextRenderer.DrawText(g, envUpper, badgeFont, bRect, Color.White,
                        TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
                    badgeWidth += 6;
                }

                Rectangle titleRect = new Rectangle(left, 6, Math.Max(40, right - left - badgeWidth), 18);
                TextRenderer.DrawText(g, snap.DisplayName, titleFont, titleRect, p.TextPrimary,
                    TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);

                // Row 1b: Uptime / error line
                string subText = !string.IsNullOrWhiteSpace(snap.LastError)
                    ? snap.LastError
                    : snap.Latest?.UptimeDisplay ?? (snap.IsConnected ? "polling..." : "offline");
                Rectangle subRect = new Rectangle(left, 24, right - left, 14);
                TextRenderer.DrawText(g, subText, metaFont, subRect,
                    !string.IsNullOrWhiteSpace(snap.LastError) ? Color.FromArgb(239, 68, 68) : p.TextMuted,
                    TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);

                // Row 2: Side-by-side CPU % and RAM % sparklines
                int gap = 8;
                int halfW = Math.Max(60, (right - left - gap) / 2);
                int sparkY = 43;
                int sparkH = 40;

                double? cpuVal = snap.Latest?.CpuUsagePercent;
                string cpuLabel = cpuVal.HasValue
                    ? $"CPU {cpuVal.Value:0}%"
                    : snap.Latest?.Load1m.HasValue == true
                        ? $"LD {snap.Latest.Load1m.Value:0.00}"
                        : "CPU --";
                Color cpuColor = GetMetricColor(cpuVal, 70, 90, Color.FromArgb(56, 189, 248));
                DrawSparkline(g, new Rectangle(left, sparkY, halfW, sparkH),
                    snap.History.Select(h => h.CpuUsagePercent).ToList(),
                    cpuLabel, cpuColor, p, metaFont);

                double? ramVal = snap.Latest?.RamUsagePercent;
                string ramLabel = ramVal.HasValue ? $"RAM {ramVal.Value:0}%" : "RAM --";
                Color ramColor = GetMetricColor(ramVal, 75, 90, Color.FromArgb(168, 85, 247));
                DrawSparkline(g, new Rectangle(left + halfW + gap, sparkY, halfW, sparkH),
                    snap.History.Select(h => h.RamUsagePercent).ToList(),
                    ramLabel, ramColor, p, metaFont);

                // Row 3: Disk bar + Net throughput
                int barY = 92;
                double diskVal = snap.Latest?.DiskUsagePercent ?? 0;
                bool hasDisk = snap.Latest?.DiskUsagePercent.HasValue == true;
                Color diskColor = hasDisk ? GetMetricColor(diskVal, 80, 90, Color.FromArgb(16, 185, 129)) : p.BorderSoft;

                string netText = (snap.Latest?.NetRxKBps.HasValue == true || snap.Latest?.NetTxKBps.HasValue == true)
                    ? $"↓{snap.Latest?.NetRxKBps ?? 0:0.#} ↑{snap.Latest?.NetTxKBps ?? 0:0.#} KB/s"
                    : string.Empty;
                int netW = string.IsNullOrEmpty(netText) ? 0 : 96;

                string diskLabel = hasDisk ? $"Disk {diskVal:0}%" : "Disk --";
                TextRenderer.DrawText(g, diskLabel, metaFont, new Rectangle(left, barY - 2, 54, 14), p.TextSecondary,
                    TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);

                int barX = left + 54;
                int barW = Math.Max(30, right - barX - netW - (netW > 0 ? 6 : 0));
                Rectangle track = new Rectangle(barX, barY + 2, barW, 7);
                using (var trackPath = CreateRoundedRect(track, 3))
                using (var trackBrush = new SolidBrush(p.IsDark ? Color.FromArgb(45, 50, 62) : Color.FromArgb(226, 232, 240)))
                {
                    g.FillPath(trackBrush, trackPath);
                }
                if (hasDisk)
                {
                    int fillW = Math.Max(4, (int)Math.Round(barW * Math.Clamp(diskVal / 100.0, 0.0, 1.0)));
                    Rectangle fill = new Rectangle(barX, barY + 2, fillW, 7);
                    using (var fillPath = CreateRoundedRect(fill, 3))
                    using (var fillBrush = new SolidBrush(diskColor))
                    {
                        g.FillPath(fillBrush, fillPath);
                    }
                }

                if (netW > 0)
                {
                    TextRenderer.DrawText(g, netText, metaFont, new Rectangle(right - netW, barY - 2, netW, 14), p.TextMuted,
                        TextFormatFlags.Right | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
                }
            }

            private static void DrawSparkline(
                Graphics g,
                Rectangle bounds,
                IReadOnlyList<double?> values,
                string label,
                Color lineColor,
                ModernPalette p,
                Font labelFont)
            {
                using (var bgBrush = new SolidBrush(p.IsDark ? Color.FromArgb(28, 32, 42) : Color.FromArgb(241, 245, 249)))
                using (var borderPen = new Pen(p.BorderSoft, 1))
                using (var path = CreateRoundedRect(bounds, 4))
                {
                    g.FillPath(bgBrush, path);
                    g.DrawPath(borderPen, path);
                }

                TextRenderer.DrawText(g, label, labelFont,
                    new Rectangle(bounds.X + 4, bounds.Y + 2, bounds.Width - 8, 13),
                    p.TextSecondary, TextFormatFlags.Left | TextFormatFlags.Top | TextFormatFlags.NoPrefix);

                var valid = new List<(int Index, double Value)>();
                for (int i = 0; i < values.Count; i++)
                {
                    if (values[i].HasValue)
                    {
                        valid.Add((i, Math.Clamp(values[i]!.Value, 0.0, 100.0)));
                    }
                }

                if (valid.Count < 2)
                {
                    if (valid.Count == 1)
                    {
                        float y = bounds.Bottom - 4 - (float)(valid[0].Value / 100.0 * (bounds.Height - 20));
                        using var dotBrush = new SolidBrush(lineColor);
                        g.FillEllipse(dotBrush, bounds.Right - 8, y - 2, 4, 4);
                    }
                    return;
                }

                int plotLeft = bounds.X + 3;
                int plotRight = bounds.Right - 3;
                int plotTop = bounds.Y + 16;
                int plotBottom = bounds.Bottom - 3;
                float plotW = Math.Max(1, plotRight - plotLeft);
                float plotH = Math.Max(1, plotBottom - plotTop);

                int span = Math.Max(1, values.Count - 1);
                var pts = valid.Select(v => new PointF(
                    plotLeft + (v.Index * plotW / span),
                    plotBottom - (float)(v.Value / 100.0 * plotH))).ToArray();

                using (var areaPath = new GraphicsPath())
                {
                    areaPath.AddLines(pts);
                    areaPath.AddLine(pts[pts.Length - 1].X, plotBottom, pts[0].X, plotBottom);
                    areaPath.CloseFigure();
                    using var fillBrush = new SolidBrush(Color.FromArgb(p.IsDark ? 55 : 40, lineColor));
                    g.FillPath(fillBrush, areaPath);
                }

                using var pen = new Pen(lineColor, 1.6f) { LineJoin = LineJoin.Round };
                g.DrawLines(pen, pts);
            }

            private static Color GetHealthColor(ServerHealthState state) => state switch
            {
                ServerHealthState.Healthy => Color.FromArgb(16, 185, 129),
                ServerHealthState.Warning => Color.FromArgb(245, 158, 11),
                ServerHealthState.Critical => Color.FromArgb(239, 68, 68),
                _ => Color.FromArgb(107, 114, 128)
            };

            private static Color GetMetricColor(double? value, double warn, double crit, Color healthyFallback)
            {
                if (!value.HasValue) return healthyFallback;
                if (value.Value > crit) return Color.FromArgb(239, 68, 68);
                if (value.Value >= warn) return Color.FromArgb(245, 158, 11);
                return healthyFallback;
            }

            private static GraphicsPath CreateRoundedRect(Rectangle rect, int radius)
            {
                int d = radius * 2;
                var path = new GraphicsPath();
                path.AddArc(rect.X, rect.Y, d, d, 180, 90);
                path.AddArc(rect.Right - d, rect.Y, d, d, 270, 90);
                path.AddArc(rect.Right - d, rect.Bottom - d, d, d, 0, 90);
                path.AddArc(rect.X, rect.Bottom - d, d, d, 90, 90);
                path.CloseFigure();
                return path;
            }
        }
    }
}
