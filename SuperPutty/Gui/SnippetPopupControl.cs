#nullable enable
/*
 * Copyright (c) 2009 - 2023 Jim Radford https://www.jimradford.com/
 * Copyright (c) 2026 Bipul Jaishwal (SuperPutty Pro)
 * Licensed under the MIT License (see License.txt).
 */

using System;
using System.Collections.Generic;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using SuperPutty.Core.Snippets;

namespace SuperPutty.Gui
{
    /// <summary>
    /// Borderless, strictly non-activating autocomplete popup (WS_EX_NOACTIVATE + SW_SHOWNOACTIVATE)
    /// anchored beneath the Broadcast Bar or Send Commands input box. Never steals keyboard focus
    /// away from the text box even when embedded PuTTY windows are hosted in the main form.
    /// </summary>
    public sealed class SnippetPopupControl : Form
    {
        private const int WS_EX_NOACTIVATE = 0x08000000;
        private const int WS_EX_TOOLWINDOW = 0x00000080;
        private const int WS_EX_TOPMOST = 0x00000008;
        private const int WM_MOUSEACTIVATE = 0x0021;
        private const int MA_NOACTIVATE = 3;
        private const int SW_SHOWNOACTIVATE = 4;
        private const int SW_HIDE = 0;
        private static readonly IntPtr HWND_TOPMOST = new IntPtr(-1);
        private const uint SWP_NOACTIVATE = 0x0010;
        private const uint SWP_SHOWWINDOW = 0x0040;

        [DllImport("user32.dll")]
        private static extern bool ShowWindow(IntPtr hWnd, int nCmdShow);

        [DllImport("user32.dll")]
        private static extern bool SetWindowPos(IntPtr hWnd, IntPtr hWndInsertAfter, int X, int Y, int cx, int cy, uint uFlags);

        private readonly ListBox _list;
        private readonly Label _hint;
        private readonly Font _nameFont;
        private readonly Font _cmdFont;
        private readonly Font _badgeFont;
        private IReadOnlyList<SnippetSuggestion> _items = Array.Empty<SnippetSuggestion>();
        private bool _isShown;

        public event EventHandler<SnippetDefinition>? SnippetAccepted;
        public event EventHandler<SnippetDefinition>? SnippetRunRequested;

        protected override bool ShowWithoutActivation => true;

        protected override CreateParams CreateParams
        {
            get
            {
                CreateParams cp = base.CreateParams;
                cp.ExStyle |= WS_EX_NOACTIVATE | WS_EX_TOOLWINDOW | WS_EX_TOPMOST;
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
            this.FormBorderStyle = FormBorderStyle.None;
            this.StartPosition = FormStartPosition.Manual;
            this.ShowInTaskbar = false;
            this.TopMost = true;
            this.DoubleBuffered = true;
            this.Padding = new Padding(1);
            this.Width = 520;
            this.Height = 200;

            _nameFont = new Font("Segoe UI", 9F, FontStyle.Bold);
            _cmdFont = new Font("Consolas", 8.5F, FontStyle.Regular);
            _badgeFont = new Font("Segoe UI", 7.25F, FontStyle.Bold);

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

            this.Controls.Add(_list);
            this.Controls.Add(_hint);
        }

        public bool HasSuggestions => _isShown && this.Visible && _items.Count > 0;

        public SnippetDefinition? SelectedSnippet =>
            (_list.SelectedIndex >= 0 && _list.SelectedIndex < _items.Count)
                ? _items[_list.SelectedIndex].Snippet
                : null;

        public void ShowSuggestions(Control anchor, IReadOnlyList<SnippetSuggestion> suggestions)
        {
            _items = suggestions ?? Array.Empty<SnippetSuggestion>();
            if (_items.Count == 0 || anchor == null || anchor.IsDisposed || !anchor.IsHandleCreated)
            {
                HidePopup();
                return;
            }

            ModernPalette p = ModernTheme.Palette;
            this.BackColor = p.Accent;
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
            int width = Math.Max(420, Math.Min(640, anchor.Width + 120));
            int height = (visibleRows * _list.ItemHeight) + _hint.Height + 4;

            Point screenPt = anchor.PointToScreen(new Point(0, anchor.Height + 2));
            Screen screen = Screen.FromControl(anchor);
            if (screenPt.Y + height > screen.WorkingArea.Bottom)
            {
                screenPt.Y = anchor.PointToScreen(new Point(0, 0)).Y - height - 2;
            }
            if (screenPt.X + width > screen.WorkingArea.Right)
            {
                screenPt.X = Math.Max(screen.WorkingArea.Left, screen.WorkingArea.Right - width);
            }

            if (!this.IsHandleCreated)
            {
                this.CreateHandle();
            }

            // Strictly non-activating Win32 positioning + reveal — NEVER steals focus from _txtCommand / PuTTY.
            SetWindowPos(this.Handle, HWND_TOPMOST, screenPt.X, screenPt.Y, width, height, SWP_NOACTIVATE | SWP_SHOWWINDOW);
            if (!_isShown)
            {
                ShowWindow(this.Handle, SW_SHOWNOACTIVATE);
                _isShown = true;
            }
            _list.Invalidate();
        }

        public new void Hide()
        {
            HidePopup();
        }

        private void HidePopup()
        {
            if (this.IsHandleCreated && _isShown)
            {
                ShowWindow(this.Handle, SW_HIDE);
            }
            _isShown = false;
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
            HidePopup();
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
                _nameFont?.Dispose();
                _cmdFont?.Dispose();
                _badgeFont?.Dispose();
            }
            base.Dispose(disposing);
        }
    }
}
