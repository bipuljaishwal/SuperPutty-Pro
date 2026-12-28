#nullable enable
/*
 * Copyright (c) 2009 - 2023 Jim Radford https://www.jimradford.com/
 * Copyright (c) 2026 Bipul Jaishwal (SuperPutty Pro)
 * Licensed under the MIT License (see License.txt).
 */

using System;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;
using SuperPutty.Core.Snippets;

namespace SuperPutty.Gui
{
    /// <summary>
    /// Native non-activating ToolStripDropDown autocomplete popup anchored beneath the
    /// Broadcast Bar or Send Commands input box. Because it is a ToolStripDropDown with
    /// AutoClose=false and WS_EX_NOACTIVATE (rather than a separate Form), it never triggers
    /// SHELLHOOK, never flashes away, never steals focus from the input box, and always
    /// paints cleanly on top of embedded PuTTY child HWNDs.
    /// </summary>
    public sealed class SnippetPopupControl : ToolStripDropDown, IMessageFilter
    {
        private const int WS_EX_NOACTIVATE = 0x08000000;
        private const int WS_EX_TOOLWINDOW = 0x00000080;
        private const int WM_MOUSEACTIVATE = 0x0021;
        private const int MA_NOACTIVATE = 3;
        private const int WM_KEYDOWN = 0x0100;
        private const int WM_LBUTTONDOWN = 0x0201;
        private const int WM_RBUTTONDOWN = 0x0204;
        private const int WM_MBUTTONDOWN = 0x0207;
        private const int WM_NCLBUTTONDOWN = 0x00A1;
        private const int WM_NCRBUTTONDOWN = 0x00A4;
        private const int WM_NCMBUTTONDOWN = 0x00A7;

        private readonly Panel _hostPanel;
        private readonly ListBox _list;
        private readonly Label _hint;
        private readonly ToolStripControlHost _host;
        private readonly Font _nameFont;
        private readonly Font _cmdFont;
        private readonly Font _badgeFont;
        private IReadOnlyList<SnippetSuggestion> _items = Array.Empty<SnippetSuggestion>();
        private Control? _anchor;
        private Form? _ownerForm;
        private bool _hooksAttached;

        public event EventHandler<SnippetDefinition>? SnippetAccepted;
        public event EventHandler<SnippetDefinition>? SnippetRunRequested;

        protected override CreateParams CreateParams
        {
            get
            {
                CreateParams cp = base.CreateParams;
                cp.ExStyle |= WS_EX_NOACTIVATE | WS_EX_TOOLWINDOW;
                return cp;
            }
        }

        protected override void WndProc(ref Message m)
        {
            if (m.Msg == WM_MOUSEACTIVATE)
            {
                m.Result = (IntPtr)MA_NOACTIVATE;
                return;
            }
            base.WndProc(ref m);
        }

        public SnippetPopupControl()
        {
            this.AutoClose = false;
            this.DropShadowEnabled = true;
            this.Padding = new Padding(1);
            this.Margin = Padding.Empty;
            this.AutoSize = false;

            _nameFont = new Font("Segoe UI", 9F, FontStyle.Bold);
            _cmdFont = new Font("Consolas", 8.5F, FontStyle.Regular);
            _badgeFont = new Font("Segoe UI", 7.25F, FontStyle.Bold);

            _hostPanel = new Panel
            {
                Size = new Size(500, 180),
                Padding = Padding.Empty,
                Margin = Padding.Empty
            };

            _list = new ListBox
            {
                Dock = DockStyle.Fill,
                BorderStyle = BorderStyle.None,
                DrawMode = DrawMode.OwnerDrawFixed,
                ItemHeight = 40,
                IntegralHeight = false
            };
            _list.DrawItem += OnDrawItem;
            _list.MouseClick += (s, e) =>
            {
                int idx = _list.IndexFromPoint(e.Location);
                if (idx >= 0 && idx < _items.Count)
                {
                    _list.SelectedIndex = idx;
                    AcceptCurrent(runImmediately: false);
                }
            };

            _hint = new Label
            {
                Dock = DockStyle.Bottom,
                Height = 22,
                Text = "↑↓ Navigate  ·  Tab / Click Insert  ·  Shift+Enter Run  ·  Esc Close",
                TextAlign = ContentAlignment.MiddleCenter,
                Font = new Font("Segoe UI", 7.5F, FontStyle.Regular)
            };

            _hostPanel.Controls.Add(_list);
            _hostPanel.Controls.Add(_hint);

            _host = new ToolStripControlHost(_hostPanel)
            {
                AutoSize = false,
                Padding = Padding.Empty,
                Margin = Padding.Empty,
                Size = _hostPanel.Size
            };
            this.Items.Add(_host);
        }

        public bool HasSuggestions => this.Visible && _items.Count > 0;

        public SnippetDefinition? SelectedSnippet =>
            (_list.SelectedIndex >= 0 && _list.SelectedIndex < _items.Count)
                ? _items[_list.SelectedIndex].Snippet
                : null;

        public void ShowSuggestions(Control anchor, IReadOnlyList<SnippetSuggestion> suggestions)
        {
            _items = suggestions ?? Array.Empty<SnippetSuggestion>();
            if (_items.Count == 0 || anchor == null || anchor.IsDisposed || !anchor.IsHandleCreated)
            {
                this.Hide();
                return;
            }
            _anchor = anchor;
            Form? owner = anchor.FindForm();
            if (!ReferenceEquals(owner, _ownerForm))
            {
                DetachOwnerEvents();
                _ownerForm = owner;
            }

            ModernPalette p = ModernTheme.Palette;
            this.BackColor = p.Border;
            _hostPanel.BackColor = p.SurfaceBg;
            _list.BackColor = p.SurfaceBg;
            _list.ForeColor = p.TextPrimary;
            _hint.BackColor = p.SurfaceAltBg;
            _hint.ForeColor = p.TextMuted;

            _list.BeginUpdate();
            _list.Items.Clear();
            foreach (SnippetSuggestion s in _items)
            {
                _list.Items.Add(s);
            }
            _list.EndUpdate();

            if (_list.Items.Count > 0)
            {
                _list.SelectedIndex = 0;
            }

            int visibleRows = Math.Min(6, _items.Count);
            int innerW = Math.Max(420, Math.Min(640, anchor.Width));
            int innerH = (visibleRows * _list.ItemHeight) + _hint.Height;

            _hostPanel.Size = new Size(innerW, innerH);
            _host.Size = new Size(innerW, innerH);
            this.Size = new Size(innerW + 2, innerH + 2);

            Point screenPt = anchor.PointToScreen(new Point(0, anchor.Height + 2));
            Screen screen = Screen.FromControl(anchor);
            if (screenPt.Y + this.Height > screen.WorkingArea.Bottom)
            {
                screenPt.Y = anchor.PointToScreen(new Point(0, 0)).Y - this.Height - 2;
            }
            if (screenPt.X + this.Width > screen.WorkingArea.Right)
            {
                screenPt.X = Math.Max(screen.WorkingArea.Left, screen.WorkingArea.Right - this.Width);
            }

            if (!this.Visible)
            {
                this.Show(screenPt);
            }
            else
            {
                this.Location = screenPt;
            }

            _list.Invalidate();
            _hint.Invalidate();
            AttachDismissHooks();
        }

        protected override void OnVisibleChanged(EventArgs e)
        {
            base.OnVisibleChanged(e);
            if (this.Visible) AttachDismissHooks();
            else DetachDismissHooks();
        }

        private void AttachDismissHooks()
        {
            if (_hooksAttached) return;
            _hooksAttached = true;
            Application.AddMessageFilter(this);
            if (_ownerForm != null && !_ownerForm.IsDisposed)
            {
                _ownerForm.Deactivate += OnOwnerDismiss;
                _ownerForm.Move += OnOwnerDismiss;
                _ownerForm.Resize += OnOwnerDismiss;
            }
        }

        private void DetachDismissHooks()
        {
            if (!_hooksAttached) return;
            _hooksAttached = false;
            try { Application.RemoveMessageFilter(this); } catch { }
            DetachOwnerEvents();
        }

        private void DetachOwnerEvents()
        {
            if (_ownerForm != null)
            {
                _ownerForm.Deactivate -= OnOwnerDismiss;
                _ownerForm.Move -= OnOwnerDismiss;
                _ownerForm.Resize -= OnOwnerDismiss;
            }
        }

        private void OnOwnerDismiss(object? sender, EventArgs e)
        {
            if (this.Visible) this.Hide();
        }

        public bool PreFilterMessage(ref Message m)
        {
            if (!this.Visible) return false;

            if (m.Msg == WM_KEYDOWN && (Keys)(int)m.WParam == Keys.Escape)
            {
                this.Hide();
                return false;
            }

            if (m.Msg == WM_LBUTTONDOWN || m.Msg == WM_RBUTTONDOWN || m.Msg == WM_MBUTTONDOWN ||
                m.Msg == WM_NCLBUTTONDOWN || m.Msg == WM_NCRBUTTONDOWN || m.Msg == WM_NCMBUTTONDOWN)
            {
                Point pt = Cursor.Position;
                bool insidePopup = this.Bounds.Contains(pt);
                bool insideAnchor = _anchor != null && !_anchor.IsDisposed && _anchor.IsHandleCreated &&
                                    _anchor.RectangleToScreen(_anchor.ClientRectangle).Contains(pt);
                if (!insidePopup && !insideAnchor)
                {
                    this.Hide();
                }
            }
            return false;
        }

        public void MoveSelection(int delta)
        {
            if (_list.Items.Count == 0) return;
            int next = (_list.SelectedIndex + delta) % _list.Items.Count;
            if (next < 0) next += _list.Items.Count;
            _list.SelectedIndex = next;
        }

        public void AcceptCurrent(bool runImmediately)
        {
            SnippetDefinition? snippet = SelectedSnippet;
            if (snippet == null) return;
            this.Hide();
            if (runImmediately)
            {
                SnippetRunRequested?.Invoke(this, snippet);
            }
            else
            {
                SnippetAccepted?.Invoke(this, snippet);
            }
        }

        private void OnDrawItem(object? sender, DrawItemEventArgs e)
        {
            if (e.Index < 0 || e.Index >= _items.Count) return;

            ModernPalette p = ModernTheme.Palette;
            SnippetSuggestion suggestion = _items[e.Index];
            SnippetDefinition s = suggestion.Snippet;
            bool selected = (e.State & DrawItemState.Selected) == DrawItemState.Selected;

            using (var bg = new SolidBrush(selected ? p.SelectedBg : p.SurfaceBg))
            {
                e.Graphics.FillRectangle(bg, e.Bounds);
            }

            int x = e.Bounds.Left + 10;
            int y = e.Bounds.Top + 4;

            if (!string.IsNullOrWhiteSpace(s.Alias))
            {
                string badge = s.Alias.ToUpperInvariant();
                Size sz = TextRenderer.MeasureText(e.Graphics, badge, _badgeFont);
                var badgeRect = new Rectangle(x, y + 1, sz.Width + 6, 15);
                using (var br = new SolidBrush(selected ? p.Accent : p.SurfaceAltBg))
                {
                    e.Graphics.FillRectangle(br, badgeRect);
                }
                TextRenderer.DrawText(e.Graphics, badge, _badgeFont, badgeRect,
                    selected ? p.AccentText : p.Accent,
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
                x = badgeRect.Right + 6;
            }

            string title = s.IsDangerous ? $"⚠ {s.Name}" : s.Name;
            Rectangle titleRect = new Rectangle(x, y, Math.Max(40, e.Bounds.Right - x - 70), 17);
            TextRenderer.DrawText(e.Graphics, title, _nameFont, titleRect, p.TextPrimary,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);

            Rectangle catRect = new Rectangle(e.Bounds.Right - 68, y, 60, 17);
            TextRenderer.DrawText(e.Graphics, s.Category ?? "General", _badgeFont, catRect, p.TextMuted,
                TextFormatFlags.Right | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);

            string cmdPreview = (s.CommandText ?? string.Empty).Replace("\r", " ").Replace("\n", " ↵ ");
            Rectangle cmdRect = new Rectangle(e.Bounds.Left + 10, y + 18, e.Bounds.Width - 20, 16);
            TextRenderer.DrawText(e.Graphics, cmdPreview, _cmdFont, cmdRect, p.TextSecondary,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                DetachDismissHooks();
                _nameFont?.Dispose();
                _cmdFont?.Dispose();
                _badgeFont?.Dispose();
            }
            base.Dispose(disposing);
        }
    }
}
