/*
 * Copyright (c) 2026 Bipul Jaishwal
 * Licensed under the MIT License (see License.txt).
 */

using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Linq;
using System.Windows.Forms;
using SuperPutty.Data;
using WeifenLuo.WinFormsUI.Docking;

namespace SuperPutty.Gui
{
    /// <summary>
    /// Windows Terminal-style modern tab bar synchronized with DockPanel document sessions.
    /// Supports rounded active tabs, hover states, close buttons, middle-click close,
    /// drag-to-reorder, '+' new tab button, and '∨' quick-launch dropdown menu.
    /// </summary>
    public sealed class TerminalTabBar : Control
    {
        private sealed class TabItem
        {
            public ToolWindowDocument Document { get; set; }
            public Rectangle Bounds { get; set; }
            public Rectangle CloseBounds { get; set; }
            public Rectangle BroadcastBounds { get; set; }
        }

        private bool showBroadcastToggles;
        public bool ShowBroadcastToggles
        {
            get => showBroadcastToggles;
            set
            {
                if (showBroadcastToggles == value) return;
                showBroadcastToggles = value;
                RecalcLayout();
                Invalidate();
            }
        }

        public event EventHandler<ToolWindowDocument> BroadcastToggleClicked;

        private readonly DockPanel dockPanel;
        private readonly List<TabItem> tabs = new List<TabItem>();
        private readonly ToolTip tabToolTip = new ToolTip { InitialDelay = 350, ReshowDelay = 120, AutoPopDelay = 8000 };
        private string lastTooltipText = string.Empty;
        private Rectangle plusBounds;
        private Rectangle dropBounds;

        private int hoverTabIndex = -1;
        private int hoverCloseIndex = -1;
        private bool hoverPlus;
        private bool hoverDrop;

        private int dragIndex = -1;
        private Point dragStart;
        private bool isDragging;

        // Cached GDI resources to prevent per-frame allocations and handle churn.
        private Font boldFont;
        private ModernThemeMode cachedIconMode = (ModernThemeMode)(-1);
        private Bitmap cachedTermActive;
        private Bitmap cachedTermInactive;
        private Bitmap cachedCloseNormal;
        private Bitmap cachedCloseHot;
        private Bitmap cachedPlus;

        public event EventHandler NewTabRequested;
        public event EventHandler OpenSessionManagerRequested;
        public event EventHandler ImportFromPuttyRequested;
        public event EventHandler ToggleSessionsPaneRequested;

        public TerminalTabBar(DockPanel dockPanel)
        {
            this.dockPanel = dockPanel;
            this.Height = 40;
            this.Dock = DockStyle.Top;
            this.DoubleBuffered = true;
            this.Cursor = Cursors.Default;
            this.Font = new Font("Segoe UI", 9F, FontStyle.Regular);

            SetStyle(ControlStyles.AllPaintingInWmPaint |
                     ControlStyles.OptimizedDoubleBuffer |
                     ControlStyles.UserPaint |
                     ControlStyles.ResizeRedraw, true);

            if (dockPanel != null)
            {
                dockPanel.ContentAdded += DockPanel_ContentAdded;
                dockPanel.ContentRemoved += DockPanel_ContentRemoved;
                dockPanel.ActiveDocumentChanged += DockPanel_ActiveDocumentChanged;
            }

            ModernTheme.ThemeChanged += ModernTheme_ThemeChanged;
            SyncFromDockPanel();
        }

        private void ModernTheme_ThemeChanged(object sender, EventArgs e)
        {
            if (!IsDisposed)
            {
                Invalidate();
            }
        }

        private void DockPanel_ContentAdded(object sender, DockContentEventArgs e)
        {
            ToolWindowDocument doc = e.Content as ToolWindowDocument;
            if (doc != null)
            {
                doc.TextChanged += Document_TextChanged;
                if (!tabs.Any(t => t.Document == doc))
                {
                    tabs.Add(new TabItem { Document = doc });
                }
                RecalcLayout();
                Invalidate();
            }
        }

        private void DockPanel_ContentRemoved(object sender, DockContentEventArgs e)
        {
            ToolWindowDocument doc = e.Content as ToolWindowDocument;
            if (doc != null)
            {
                doc.TextChanged -= Document_TextChanged;
                tabs.RemoveAll(t => t.Document == doc);
                RecalcLayout();
                Invalidate();
            }
        }

        private void DockPanel_ActiveDocumentChanged(object sender, EventArgs e)
        {
            Invalidate();
        }

        private void Document_TextChanged(object sender, EventArgs e)
        {
            Invalidate();
        }

        public void SyncFromDockPanel()
        {
            tabs.Clear();
            if (dockPanel != null)
            {
                foreach (IDockContent content in dockPanel.Documents)
                {
                    ToolWindowDocument doc = content as ToolWindowDocument;
                    if (doc != null)
                    {
                        doc.TextChanged -= Document_TextChanged;
                        doc.TextChanged += Document_TextChanged;
                        tabs.Add(new TabItem { Document = doc });
                    }
                }
            }
            RecalcLayout();
            Invalidate();
        }

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            RecalcLayout();
        }

        private void RecalcLayout()
        {
            int leftMargin = 8;
            int rightReserve = 82; // '+' and '∨' buttons
            int topPad = 6;
            int tabH = Height - topPad;
            int available = Math.Max(80, Width - leftMargin - rightReserve);

            int count = tabs.Count;
            int tabW = count > 0 ? Math.Min(210, Math.Max(92, available / count)) : 0;

            int x = leftMargin;
            for (int i = 0; i < count; i++)
            {
                Rectangle r = new Rectangle(x, topPad, tabW - 2, tabH);
                tabs[i].Bounds = r;
                tabs[i].CloseBounds = new Rectangle(r.Right - 26, r.Y + (r.Height - 20) / 2, 20, 20);
                tabs[i].BroadcastBounds = showBroadcastToggles
                    ? new Rectangle(r.X + 8, r.Y + (r.Height - 16) / 2, 16, 16)
                    : Rectangle.Empty;
                x += tabW;
            }

            int btnY = topPad + (tabH - 26) / 2;
            plusBounds = new Rectangle(x + 4, btnY, 28, 26);
            dropBounds = new Rectangle(plusBounds.Right + 2, btnY, 24, 26);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;

            ModernPalette p = ModernTheme.Palette;
            bool darkChrome = p.IsDark || p.Mode == ModernThemeMode.SlateBlue;

            Color barBg = darkChrome ? Color.FromArgb(20, 25, 32) : Color.FromArgb(232, 237, 243);
            if (p.Mode == ModernThemeMode.SlateBlue)
            {
                barBg = Color.FromArgb(35, 50, 72);
            }

            Color activeTabBg = p.SurfaceBg;
            Color inactiveTabText = darkChrome ? Color.FromArgb(182, 194, 210) : p.TextSecondary;
            Color hoverTabBg = darkChrome ? Color.FromArgb(34, 43, 56) : Color.FromArgb(218, 226, 236);
            Color chromeIcon = darkChrome ? Color.FromArgb(220, 230, 244) : p.TextPrimary;

            using (SolidBrush bg = new SolidBrush(barBg))
            {
                g.FillRectangle(bg, ClientRectangle);
            }

            // Bottom hairline separator under inactive area
            using (Pen hairline = new Pen(p.BorderSoft, 1f))
            {
                g.DrawLine(hairline, 0, Height - 1, Width, Height - 1);
            }

            ToolWindowDocument activeDoc = dockPanel != null ? dockPanel.ActiveDocument as ToolWindowDocument : null;

            if (tabs.Count == 0)
            {
                Rectangle emptyHint = new Rectangle(14, 0, Math.Max(0, plusBounds.Left - 20), Height);
                using (SolidBrush dot = new SolidBrush(p.Accent))
                {
                    g.FillEllipse(dot, 14, Height / 2 - 3, 6, 6);
                }
                TextRenderer.DrawText(
                    g,
                    "No active sessions — click + to connect",
                    Font,
                    new Rectangle(28, 0, Math.Max(0, Width - 120), Height),
                    inactiveTabText,
                    TextFormatFlags.VerticalCenter | TextFormatFlags.Left | TextFormatFlags.EndEllipsis);
            }

            if (boldFont == null || boldFont.FontFamily.Name != Font.FontFamily.Name || Math.Abs(boldFont.Size - Font.Size) > 0.01f)
            {
                boldFont?.Dispose();
                boldFont = new Font(Font, FontStyle.Bold);
            }

            if (cachedIconMode != p.Mode)
            {
                DisposeCachedIcons();
                cachedTermActive = ModernIcons.CreateTerminalIcon(14, p.TextPrimary, p.Accent);
                cachedTermInactive = ModernIcons.CreateTerminalIcon(14, inactiveTabText, p.Accent);
                cachedCloseNormal = ModernIcons.CreateCloseIcon(10, p.TextSecondary);
                cachedCloseHot = ModernIcons.CreateCloseIcon(10, Color.White);
                cachedPlus = ModernIcons.CreatePlusIcon(12, chromeIcon);
                cachedIconMode = p.Mode;
            }

            for (int i = 0; i < tabs.Count; i++)
            {
                TabItem item = tabs[i];
                bool isActive = (item.Document == activeDoc);
                bool isHover = (i == hoverTabIndex);
                Rectangle r = item.Bounds;

                if (isActive)
                {
                    using (GraphicsPath path = TopRoundedRect(new Rectangle(r.X, r.Y, r.Width, r.Height + 1), 7))
                    using (SolidBrush tb = new SolidBrush(activeTabBg))
                    {
                        g.FillPath(tb, path);
                    }
                    // Accent top highlight pill (subtle modern Windows Terminal touch)
                    using (SolidBrush accent = new SolidBrush(p.Accent))
                    {
                        g.FillRectangle(accent, r.X + 10, r.Y, Math.Max(0, r.Width - 20), 2);
                    }
                }
                else if (isHover)
                {
                    using (GraphicsPath path = TopRoundedRect(new Rectangle(r.X, r.Y + 2, r.Width, r.Height - 2), 6))
                    using (SolidBrush hb = new SolidBrush(hoverTabBg))
                    {
                        g.FillPath(hb, path);
                    }
                }

                // Cached terminal icon OR clickable Broadcast ON/OFF dot
                if (showBroadcastToggles && (item.Document is ctlPuttyPanel || item.Document is ConPtyTerminalPanel))
                {
                    bool accepted = item.Document is ctlPuttyPanel pp
                        ? pp.AcceptBroadcast
                        : ((ConPtyTerminalPanel)item.Document).AcceptBroadcast;
                    Rectangle br = item.BroadcastBounds;
                    if (accepted)
                    {
                        using (SolidBrush dotBrush = new SolidBrush(Color.FromArgb(34, 197, 94)))
                        {
                            g.FillEllipse(dotBrush, br.X + 3, br.Y + 3, 10, 10);
                        }
                    }
                    else
                    {
                        using (Pen ringPen = new Pen(p.TextMuted, 1.5f))
                        {
                            g.DrawEllipse(ringPen, br.X + 3, br.Y + 3, 10, 10);
                        }
                    }
                }
                else
                {
                    g.DrawImage(isActive ? cachedTermActive : cachedTermInactive, r.X + 10, r.Y + (r.Height - 14) / 2, 14, 14);
                }

                // Tab text using cached font
                string title = item.Document.Text ?? "Terminal";
                Rectangle textRect = new Rectangle(r.X + 30, r.Y, Math.Max(10, r.Width - 60), r.Height);
                TextRenderer.DrawText(
                    g,
                    title,
                    isActive ? boldFont : Font,
                    textRect,
                    isActive ? p.TextPrimary : inactiveTabText,
                    TextFormatFlags.VerticalCenter | TextFormatFlags.Left | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);

                // Close '×' button
                if (isActive || isHover)
                {
                    Rectangle cb = item.CloseBounds;
                    bool closeHot = (i == hoverCloseIndex);
                    if (closeHot)
                    {
                        using (GraphicsPath cp = ModernIcons.RoundedRect(cb, 4))
                        using (SolidBrush cbg = new SolidBrush(Color.FromArgb(220, 72, 72)))
                        {
                            g.FillPath(cbg, cp);
                        }
                    }
                    g.DrawImage(closeHot ? cachedCloseHot : cachedCloseNormal, cb.X + 5, cb.Y + 5, 10, 10);
                }
            }

            // '+' New Tab button
            DrawActionButton(g, plusBounds, hoverPlus, hoverTabBg);
            g.DrawImage(cachedPlus, plusBounds.X + (plusBounds.Width - 12) / 2, plusBounds.Y + (plusBounds.Height - 12) / 2, 12, 12);

            // '∨' Dropdown button
            DrawActionButton(g, dropBounds, hoverDrop, hoverTabBg);
            using (Pen dp = new Pen(chromeIcon, 1.6f))
            {
                dp.StartCap = LineCap.Round;
                dp.EndCap = LineCap.Round;
                dp.LineJoin = LineJoin.Round;
                float cx = dropBounds.X + dropBounds.Width / 2f;
                float cy = dropBounds.Y + dropBounds.Height / 2f;
                g.DrawLines(dp, new[]
                {
                    new PointF(cx - 4, cy - 2),
                    new PointF(cx, cy + 2),
                    new PointF(cx + 4, cy - 2)
                });
            }
        }

        private static void DrawActionButton(Graphics g, Rectangle bounds, bool hot, Color hoverBg)
        {
            if (!hot) return;
            using (GraphicsPath path = ModernIcons.RoundedRect(bounds, 5))
            using (SolidBrush b = new SolidBrush(hoverBg))
            {
                g.FillPath(b, path);
            }
        }

        private static GraphicsPath TopRoundedRect(Rectangle r, int radius)
        {
            int d = radius * 2;
            GraphicsPath path = new GraphicsPath();
            path.AddArc(r.X, r.Y, d, d, 180, 90);
            path.AddArc(r.Right - d, r.Y, d, d, 270, 90);
            path.AddLine(r.Right, r.Bottom, r.X, r.Bottom);
            path.CloseFigure();
            return path;
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);

            if (isDragging && dragIndex >= 0 && dragIndex < tabs.Count)
            {
                for (int i = 0; i < tabs.Count; i++)
                {
                    if (i != dragIndex && tabs[i].Bounds.Contains(e.Location))
                    {
                        TabItem moving = tabs[dragIndex];
                        tabs.RemoveAt(dragIndex);
                        tabs.Insert(i, moving);
                        dragIndex = i;
                        RecalcLayout();
                        Invalidate();
                        break;
                    }
                }
                return;
            }
            else if (dragIndex >= 0 && e.Button == MouseButtons.Left &&
                     (Math.Abs(e.X - dragStart.X) > 6 || Math.Abs(e.Y - dragStart.Y) > 6))
            {
                isDragging = true;
            }

            int oldTab = hoverTabIndex;
            int oldClose = hoverCloseIndex;
            bool oldPlus = hoverPlus;
            bool oldDrop = hoverDrop;

            hoverTabIndex = -1;
            hoverCloseIndex = -1;
            hoverPlus = plusBounds.Contains(e.Location);
            hoverDrop = dropBounds.Contains(e.Location);

            for (int i = 0; i < tabs.Count; i++)
            {
                if (tabs[i].Bounds.Contains(e.Location))
                {
                    hoverTabIndex = i;
                    if (tabs[i].CloseBounds.Contains(e.Location))
                    {
                        hoverCloseIndex = i;
                    }
                    break;
                }
            }

            Cursor = Cursors.Default;

            // Show full untruncated tab title (plus host/session info) as hover tooltip.
            string tip = string.Empty;
            if (hoverTabIndex >= 0 && hoverTabIndex < tabs.Count)
            {
                ToolWindowDocument doc = tabs[hoverTabIndex].Document;
                if (doc != null && !doc.IsDisposed)
                {
                    if (doc is ctlPuttyPanel pp && pp.Session != null)
                    {
                        string hostPart = !string.IsNullOrWhiteSpace(pp.Session.Host) ? $" ({pp.Session.Host}:{pp.Session.Port})" : string.Empty;
                        tip = $"{doc.Text}{hostPart}";
                    }
                    else if (doc is SftpDockWindow sftp)
                    {
                        tip = string.IsNullOrWhiteSpace(sftp.Text) ? doc.TabText : sftp.Text;
                    }
                    else
                    {
                        tip = !string.IsNullOrWhiteSpace(doc.TabText) ? doc.TabText : doc.Text;
                    }
                }
            }
            else if (hoverPlus)
            {
                tip = "New Session Tab";
            }
            else if (hoverDrop)
            {
                tip = "Quick Launch & Sessions";
            }

            if (!string.Equals(tip, lastTooltipText, StringComparison.Ordinal))
            {
                lastTooltipText = tip;
                tabToolTip.SetToolTip(this, tip);
            }

            if (oldTab != hoverTabIndex || oldClose != hoverCloseIndex || oldPlus != hoverPlus || oldDrop != hoverDrop)
            {
                Invalidate();
            }
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            hoverTabIndex = -1;
            hoverCloseIndex = -1;
            hoverPlus = false;
            hoverDrop = false;
            lastTooltipText = string.Empty;
            tabToolTip.SetToolTip(this, string.Empty);
            Invalidate();
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);

            if (plusBounds.Contains(e.Location) && e.Button == MouseButtons.Left)
            {
                if (NewTabRequested != null) NewTabRequested(this, EventArgs.Empty);
                return;
            }

            if (dropBounds.Contains(e.Location) && e.Button == MouseButtons.Left)
            {
                ShowQuickMenu();
                return;
            }

            for (int i = 0; i < tabs.Count; i++)
            {
                if (!tabs[i].Bounds.Contains(e.Location)) continue;

                if (showBroadcastToggles && e.Button == MouseButtons.Left &&
                    !tabs[i].BroadcastBounds.IsEmpty && tabs[i].BroadcastBounds.Contains(e.Location))
                {
                    ToolWindowDocument doc = tabs[i].Document;
                    if (doc is ctlPuttyPanel pp)
                    {
                        pp.AcceptBroadcast = !pp.AcceptBroadcast;
                        BroadcastToggleClicked?.Invoke(this, doc);
                    }
                    else if (doc is ConPtyTerminalPanel cp)
                    {
                        cp.AcceptBroadcast = !cp.AcceptBroadcast;
                        BroadcastToggleClicked?.Invoke(this, doc);
                    }
                    Invalidate();
                    return;
                }

                if (e.Button == MouseButtons.Right)
                {
                    ShowTabContextMenu(i, e.Location);
                    return;
                }

                if (e.Button == MouseButtons.Middle ||
                    (e.Button == MouseButtons.Left && tabs[i].CloseBounds.Contains(e.Location)))
                {
                    ToolWindowDocument doc = tabs[i].Document;
                    if (doc != null && !doc.IsDisposed)
                    {
                        doc.Close();
                    }
                    return;
                }

                if (e.Button == MouseButtons.Left)
                {
                    dragIndex = i;
                    dragStart = e.Location;
                    isDragging = false;
                    ToolWindowDocument doc = tabs[i].Document;
                    if (doc != null && !doc.IsDisposed)
                    {
                        doc.Activate();
                    }
                    Invalidate();
                    return;
                }
            }

            if (e.Button == MouseButtons.Right)
            {
                ShowEmptyBarContextMenu(e.Location);
            }
        }

        private void ShowTabContextMenu(int tabIndex, Point location)
        {
            if (tabIndex < 0 || tabIndex >= tabs.Count) return;
            ToolWindowDocument target = tabs[tabIndex].Document;
            if (target == null || target.IsDisposed) return;

            ModernPalette p = ModernTheme.Palette;
            var menu = new ContextMenuStrip
            {
                Renderer = new ModernToolStripRenderer(p, isChrome: false, isStatusBar: false)
            };

            ctlPuttyPanel pp = target as ctlPuttyPanel;
            ConPtyTerminalPanel cp = target as ConPtyTerminalPanel;

            // Classic SuperPuTTY tab management
            var miClose = new ToolStripMenuItem("Close");
            miClose.ShortcutKeyDisplayString = "Middle-click";
            miClose.Click += (s, e) => { if (!target.IsDisposed) target.Close(); };
            menu.Items.Add(miClose);

            var miCloseOthers = new ToolStripMenuItem("Close Others") { Enabled = tabs.Count > 1 };
            miCloseOthers.Click += (s, e) =>
            {
                var toClose = tabs.Select(t => t.Document).Where(d => d != null && d != target && !d.IsDisposed).ToList();
                foreach (var d in toClose) d.Close();
            };
            menu.Items.Add(miCloseOthers);

            var miCloseRight = new ToolStripMenuItem("Close Tabs to the Right") { Enabled = tabIndex < tabs.Count - 1 };
            miCloseRight.Click += (s, e) =>
            {
                var toClose = tabs.Skip(tabIndex + 1).Select(t => t.Document).Where(d => d != null && !d.IsDisposed).ToList();
                foreach (var d in toClose) d.Close();
            };
            menu.Items.Add(miCloseRight);

            var miCloseAll = new ToolStripMenuItem("Close All") { Enabled = tabs.Count > 0 };
            miCloseAll.Click += (s, e) =>
            {
                var toClose = tabs.Select(t => t.Document).Where(d => d != null && !d.IsDisposed).ToList();
                foreach (var d in toClose) d.Close();
            };
            menu.Items.Add(miCloseAll);

            menu.Items.Add(new ToolStripSeparator());

            // Rename Tab
            var miRename = new ToolStripMenuItem("Rename Tab...");
            miRename.Click += (s, e) =>
            {
                if (target.IsDisposed) return;
                string detail = pp?.Session?.SessionId ?? cp?.SessionRecord?.SessionId ?? target.Text;
                using var dlg = new dlgRenameItem { ItemName = target.Text, DetailName = detail };
                if (dlg.ShowDialog(this.FindForm()) == DialogResult.OK && !string.IsNullOrWhiteSpace(dlg.ItemName))
                {
                    target.Text = dlg.ItemName;
                    if (pp != null) pp.TextOverride = dlg.ItemName;
                    if (cp != null) cp.CustomTitle = dlg.ItemName;
                    Invalidate();
                }
            };
            menu.Items.Add(miRename);

            // Duplicate Session
            if (pp?.Session != null)
            {
                var miDup = new ToolStripMenuItem("Duplicate Session");
                miDup.Click += (s, e) =>
                {
                    if (!pp.IsDisposed && pp.Session != null)
                        SuperPuTTY.OpenProtoSession(pp.Session);
                };
                menu.Items.Add(miDup);

                var miSftp = new ToolStripMenuItem("Open SFTP Browser");
                miSftp.Click += (s, e) =>
                {
                    if (!pp.IsDisposed && pp.Session != null && SuperPuTTY.MainForm != null)
                        SuperPuTTY.MainForm.OpenSftpForSession(pp.Session);
                };
                menu.Items.Add(miSftp);

                var miRefresh = new ToolStripMenuItem(pp.IsDisconnected ? "Reconnect Session" : "Refresh Window");
                miRefresh.Click += (s, e) =>
                {
                    if (pp.IsDisposed) return;
                    if (pp.IsDisconnected) pp.ReconnectNow();
                    else pp.AppPanel?.RefreshAppWindow();
                };
                menu.Items.Add(miRefresh);
            }

            // Broadcast toggle
            if (pp != null || cp != null)
            {
                bool currentAccept = pp != null ? pp.AcceptBroadcast : cp.AcceptBroadcast;
                var miBroadcast = new ToolStripMenuItem("Accept Broadcast Commands") { Checked = currentAccept };
                miBroadcast.Click += (s, e) =>
                {
                    if (target.IsDisposed) return;
                    if (pp != null) pp.AcceptBroadcast = !pp.AcceptBroadcast;
                    else if (cp != null) cp.AcceptBroadcast = !cp.AcceptBroadcast;
                    BroadcastToggleClicked?.Invoke(this, target);
                    Invalidate();
                };
                menu.Items.Add(miBroadcast);
            }

            menu.Items.Add(new ToolStripSeparator());

            var miCopyName = new ToolStripMenuItem("Copy Tab Title");
            miCopyName.Click += (s, e) =>
            {
                try { Clipboard.SetText(target.Text ?? string.Empty); } catch { }
            };
            menu.Items.Add(miCopyName);

            menu.Show(this, location);
        }

        private void ShowEmptyBarContextMenu(Point location)
        {
            ModernPalette p = ModernTheme.Palette;
            var menu = new ContextMenuStrip
            {
                Renderer = new ModernToolStripRenderer(p, isChrome: false, isStatusBar: false)
            };

            var miNew = new ToolStripMenuItem("New Session Tab", ModernIcons.CreatePlusIcon(16, p.TextPrimary));
            miNew.Click += (s, e) => NewTabRequested?.Invoke(this, EventArgs.Empty);
            menu.Items.Add(miNew);

            var miMgr = new ToolStripMenuItem("Session Manager...", ModernIcons.CreateSearchIcon(16, p.TextPrimary));
            miMgr.Click += (s, e) => OpenSessionManagerRequested?.Invoke(this, EventArgs.Empty);
            menu.Items.Add(miMgr);

            if (tabs.Count > 0)
            {
                menu.Items.Add(new ToolStripSeparator());
                var miCloseAll = new ToolStripMenuItem("Close All Tabs");
                miCloseAll.Click += (s, e) =>
                {
                    var toClose = tabs.Select(t => t.Document).Where(d => d != null && !d.IsDisposed).ToList();
                    foreach (var d in toClose) d.Close();
                };
                menu.Items.Add(miCloseAll);
            }

            menu.Show(this, location);
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            dragIndex = -1;
            isDragging = false;
        }

        private void ShowQuickMenu()
        {
            ModernPalette p = ModernTheme.Palette;
            ContextMenuStrip menu = new ContextMenuStrip();
            menu.Renderer = new ModernToolStripRenderer(p, isChrome: false, isStatusBar: false);

            ToolStripMenuItem miNew = new ToolStripMenuItem("New Session Tab", ModernIcons.CreatePlusIcon(16, p.TextPrimary));
            miNew.Click += (s, e) => { if (NewTabRequested != null) NewTabRequested(this, EventArgs.Empty); };
            menu.Items.Add(miNew);

            ToolStripMenuItem miManager = new ToolStripMenuItem("Session Manager (Search)...", ModernIcons.CreateSearchIcon(16, p.TextPrimary));
            miManager.Click += (s, e) => { if (OpenSessionManagerRequested != null) OpenSessionManagerRequested(this, EventArgs.Empty); };
            menu.Items.Add(miManager);

            ToolStripMenuItem miImport = new ToolStripMenuItem("Import from PuTTY...", ModernIcons.CreateImportIcon(16, p.Accent));
            miImport.Click += (s, e) => { if (ImportFromPuttyRequested != null) ImportFromPuttyRequested(this, EventArgs.Empty); };
            menu.Items.Add(miImport);

            ToolStripMenuItem miSidebar = new ToolStripMenuItem("Toggle Sessions Sidebar", ModernIcons.CreateSessionsIcon(16, p.TextPrimary));
            miSidebar.Click += (s, e) => { if (ToggleSessionsPaneRequested != null) ToggleSessionsPaneRequested(this, EventArgs.Empty); };
            menu.Items.Add(miSidebar);

            // Quick-launch top saved sessions
            List<SessionData> sessions = SuperPuTTY.GetAllSessions()
                .OrderBy(x => x.SessionName, StringComparer.OrdinalIgnoreCase)
                .Take(12)
                .ToList();

            if (sessions.Count > 0)
            {
                menu.Items.Add(new ToolStripSeparator());
                foreach (SessionData s in sessions)
                {
                    SessionData captured = s;
                    ToolStripMenuItem mi = new ToolStripMenuItem(
                        string.Format("{0}  ({1})", s.SessionName, s.Host),
                        ModernIcons.CreateTerminalIcon(14, p.TextSecondary, p.Accent));
                    mi.Click += (sender, args) => SuperPuTTY.OpenSession(new SessionDataStartInfo { Session = captured });
                    menu.Items.Add(mi);
                }
            }

            menu.Show(this, new Point(dropBounds.Left, dropBounds.Bottom + 2));
        }

        private void DisposeCachedIcons()
        {
            cachedTermActive?.Dispose(); cachedTermActive = null;
            cachedTermInactive?.Dispose(); cachedTermInactive = null;
            cachedCloseNormal?.Dispose(); cachedCloseNormal = null;
            cachedCloseHot?.Dispose(); cachedCloseHot = null;
            cachedPlus?.Dispose(); cachedPlus = null;
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                ModernTheme.ThemeChanged -= ModernTheme_ThemeChanged;
                if (dockPanel != null)
                {
                    dockPanel.ContentAdded -= DockPanel_ContentAdded;
                    dockPanel.ContentRemoved -= DockPanel_ContentRemoved;
                    dockPanel.ActiveDocumentChanged -= DockPanel_ActiveDocumentChanged;
                }
                boldFont?.Dispose();
                tabToolTip?.Dispose();
                DisposeCachedIcons();
            }
            base.Dispose(disposing);
        }
    }
}
