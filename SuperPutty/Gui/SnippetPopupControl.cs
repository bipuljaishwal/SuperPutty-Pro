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
    /// Native non-activating ToolStripDropDown autocomplete popup anchored beneath the
    /// Broadcast Bar or Send Commands input box. Enforces deterministic dismissal via:
    /// - Win32 GetForegroundWindow() process check (never floats over other apps)
    /// - Unconditional anchor focus check (no mouse-hover trap)
    /// - IMessageFilter click-outside &amp; Escape dismissal
    /// - Owner Form Deactivate / Move / Resize + explicit Close(CloseCalled) teardown.
    /// </summary>
    public sealed class SnippetPopupControl : ToolStripDropDown, IMessageFilter
    {
        private const int WS_EX_NOACTIVATE = 0x08000000;
        private const int WS_EX_TOOLWINDOW = 0x00000080;
        private const int WM_MOUSEACTIVATE = 0x0021;
        private const int MA_NOACTIVATE = 3;
        private const int WM_KEYDOWN = 0x0100;
        private const int WM_ACTIVATEAPP = 0x001C;
        private const int WM_SETFOCUS = 0x0007;
        private const int WM_LBUTTONDOWN = 0x0201;
        private const int WM_RBUTTONDOWN = 0x0204;
        private const int WM_MBUTTONDOWN = 0x0207;
        private const int WM_NCLBUTTONDOWN = 0x00A1;
        private const int WM_NCRBUTTONDOWN = 0x00A4;
        private const int WM_NCMBUTTONDOWN = 0x00A7;

        [DllImport("user32.dll")]
        private static extern IntPtr GetForegroundWindow();

        [DllImport("user32.dll")]
        private static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint lpdwProcessId);

        private readonly Panel _hostPanel;
        private readonly ListBox _list;
        private readonly Label _heading;
        private readonly Label _hint;
        private readonly ToolStripControlHost _host;
        private readonly Timer _focusWatchTimer;
        private readonly Font _nameFont;
        private readonly Font _cmdFont;
        private readonly Font _badgeFont;
        private readonly uint _currentPid = (uint)Environment.ProcessId;

        private IReadOnlyList<SnippetSuggestion> _items = Array.Empty<SnippetSuggestion>();
        private Control? _anchor;
        private Form? _ownerForm;
        private bool _hooksAttached;
        private bool _clickingPopupItem;
        private DateTime? _anchorLostFocusAt;
        private string _lastThemeSig = string.Empty;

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

            _nameFont = new Font("Segoe UI Semibold", 9.25F, FontStyle.Bold);
            _cmdFont = new Font("Consolas", 8.6F, FontStyle.Regular);
            _badgeFont = new Font("Segoe UI", 7.5F, FontStyle.Bold);

            _hostPanel = new Panel
            {
                Size = new Size(520, 210),
                Padding = Padding.Empty,
                Margin = Padding.Empty
            };

            _list = new ListBox
            {
                Dock = DockStyle.Fill,
                BorderStyle = BorderStyle.None,
                DrawMode = DrawMode.OwnerDrawFixed,
                ItemHeight = 46,
                IntegralHeight = false
            };
            _list.DrawItem += OnDrawItem;
            _list.MouseMove += (s, e) =>
            {
                int index = _list.IndexFromPoint(e.Location);
                if (index >= 0 && index < _list.Items.Count && index != _list.SelectedIndex)
                {
                    _list.SelectedIndex = index;
                }
            };
            _list.MouseDown += (s, e) =>
            {
                if (e.Button == MouseButtons.Left)
                {
                    _clickingPopupItem = true;
                }
            };
            _list.MouseUp += (s, e) =>
            {
                bool wasClick = _clickingPopupItem;
                _clickingPopupItem = false;
                if (wasClick && e.Button == MouseButtons.Left)
                {
                    int idx = _list.IndexFromPoint(e.Location);
                    if (idx >= 0 && idx < _items.Count)
                    {
                        _list.SelectedIndex = idx;
                        AcceptCurrent(runImmediately: false);
                    }
                }
            };

            _heading = new Label
            {
                Dock = DockStyle.Top,
                Height = 30,
                Text = "SAVED COMMANDS",
                TextAlign = ContentAlignment.MiddleLeft,
                Padding = new Padding(12, 0, 12, 0),
                Font = new Font("Segoe UI", 7.75F, FontStyle.Bold)
            };

            _hint = new Label
            {
                Dock = DockStyle.Bottom,
                Height = 26,
                Text = "↑↓ Navigate     Tab / Click  Insert     Shift+Enter  Run     Esc  Close",
                TextAlign = ContentAlignment.MiddleLeft,
                Padding = new Padding(12, 0, 12, 0),
                Font = new Font("Segoe UI", 8F, FontStyle.Regular)
            };

            _hostPanel.Controls.Add(_list);
            _hostPanel.Controls.Add(_hint);
            _hostPanel.Controls.Add(_heading);

            _host = new ToolStripControlHost(_hostPanel)
            {
                AutoSize = false,
                Padding = Padding.Empty,
                Margin = Padding.Empty,
                Size = _hostPanel.Size
            };
            this.Items.Add(_host);

            _focusWatchTimer = new Timer { Interval = 80 };
            _focusWatchTimer.Tick += (s, e) => CloseIfAnchorWasAbandoned();
        }

        public bool HasSuggestions => this.Visible && _items.Count > 0;

        public SnippetDefinition? SelectedSnippet =>
            (_list.SelectedIndex >= 0 && _list.SelectedIndex < _items.Count)
                ? _items[_list.SelectedIndex].Snippet
                : null;

        public void ShowSuggestions(Control anchor, IReadOnlyList<SnippetSuggestion> suggestions)
        {
            _items = suggestions ?? Array.Empty<SnippetSuggestion>();
            if (_items.Count == 0 || anchor == null || anchor.IsDisposed || !anchor.IsHandleCreated || !anchor.Visible)
            {
                Dismiss();
                return;
            }

            if (!IsCurrentProcessForeground())
            {
                Dismiss();
                return;
            }

            if (!ReferenceEquals(_anchor, anchor))
            {
                if (_anchor != null)
                {
                    _anchor.LostFocus -= OnAnchorLostFocus;
                    _anchor.Move -= OnAnchorMoved;
                    _anchor.VisibleChanged -= OnAnchorVisibilityChanged;
                }
                _anchor = anchor;
                _anchor.LostFocus += OnAnchorLostFocus;
                _anchor.Move += OnAnchorMoved;
                _anchor.VisibleChanged += OnAnchorVisibilityChanged;
            }

            Form? owner = anchor.FindForm();
            if (!ReferenceEquals(owner, _ownerForm))
            {
                DetachOwnerEvents();
                _ownerForm = owner;
            }

            ModernPalette p = ModernTheme.Palette;
            string themeSig = $"{p.Mode}|{p.IsDark}|{p.Accent.ToArgb():X}";
            if (themeSig != _lastThemeSig)
            {
                _lastThemeSig = themeSig;
                this.BackColor = p.Border;
                _hostPanel.BackColor = p.SurfaceBg;
                _list.BackColor = p.SurfaceBg;
                _list.ForeColor = p.TextPrimary;
                _heading.BackColor = p.SurfaceAltBg;
                _heading.ForeColor = p.Accent;
                _hint.BackColor = p.SurfaceAltBg;
                _hint.ForeColor = p.TextMuted;
                this.Renderer = new ModernToolStripRenderer(p, isChrome: false, isStatusBar: false);
            }
            _heading.Text = $"SAVED COMMANDS   ·   {_items.Count} MATCH{(_items.Count == 1 ? string.Empty : "ES")}";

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
            int innerW = Math.Max(460, Math.Min(680, anchor.Width));
            int innerH = (visibleRows * _list.ItemHeight) + _heading.Height + _hint.Height;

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

            _anchorLostFocusAt = null;
            _clickingPopupItem = false;
            if (!_focusWatchTimer.Enabled)
            {
                _focusWatchTimer.Start();
            }
            _list.Invalidate();
            _hint.Invalidate();
            AttachDismissHooks();
        }

        /// <summary>
        /// Reliably tears down the ToolStripDropDown window, message filter, and watch timer.
        /// Safe to call repeatedly from any UI event or Escape handler.
        /// </summary>
        public void Dismiss()
        {
            _clickingPopupItem = false;
            _anchorLostFocusAt = null;
            _focusWatchTimer.Stop();
            DetachDismissHooks();
            if (IsDisposed) return;
            try
            {
                if (this.Visible)
                {
                    this.Close(ToolStripDropDownCloseReason.CloseCalled);
                }
            }
            catch { }
            try
            {
                if (this.Visible)
                {
                    this.Hide();
                }
            }
            catch { }
        }

        protected override void OnVisibleChanged(EventArgs e)
        {
            base.OnVisibleChanged(e);
            if (this.Visible)
            {
                AttachDismissHooks();
                if (!_focusWatchTimer.Enabled) _focusWatchTimer.Start();
            }
            else
            {
                _clickingPopupItem = false;
                _focusWatchTimer.Stop();
                _anchorLostFocusAt = null;
                DetachDismissHooks();
            }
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
            if (this.Visible) Dismiss();
        }

        private void OnAnchorLostFocus(object? sender, EventArgs e)
        {
            if (!this.Visible || _clickingPopupItem) return;
            _anchorLostFocusAt = DateTime.UtcNow;
            if (!_focusWatchTimer.Enabled) _focusWatchTimer.Start();
        }

        private void OnAnchorMoved(object? sender, EventArgs e)
        {
            if (this.Visible) Dismiss();
        }

        private void OnAnchorVisibilityChanged(object? sender, EventArgs e)
        {
            if (_anchor == null || !_anchor.Visible)
            {
                Dismiss();
            }
        }

        private bool IsCurrentProcessForeground()
        {
            try
            {
                IntPtr fg = GetForegroundWindow();
                if (fg == IntPtr.Zero) return false;
                GetWindowThreadProcessId(fg, out uint pid);
                return pid == _currentPid;
            }
            catch
            {
                return true;
            }
        }

        private void CloseIfAnchorWasAbandoned()
        {
            if (!this.Visible)
            {
                _focusWatchTimer.Stop();
                return;
            }
            if (_anchor == null || _anchor.IsDisposed || !_anchor.IsHandleCreated || !_anchor.Visible)
            {
                Dismiss();
                return;
            }
            if (_ownerForm != null && (_ownerForm.IsDisposed || !_ownerForm.Visible || _ownerForm.WindowState == FormWindowState.Minimized))
            {
                Dismiss();
                return;
            }

            // NEVER float over another application (e.g., VS Code / Antigravity / Chrome).
            if (!IsCurrentProcessForeground())
            {
                Dismiss();
                return;
            }

            // While left mouse button is physically held inside the popup list, let MouseUp finish the click.
            if (_clickingPopupItem && (Control.MouseButtons & MouseButtons.Left) == MouseButtons.Left)
            {
                return;
            }
            _clickingPopupItem = false;

            if (_anchor.Focused || _anchor.ContainsFocus)
            {
                _anchorLostFocusAt = null;
                return;
            }

            _anchorLostFocusAt ??= DateTime.UtcNow;
            if ((DateTime.UtcNow - _anchorLostFocusAt.Value).TotalMilliseconds >= 100)
            {
                Dismiss();
            }
        }

        public bool PreFilterMessage(ref Message m)
        {
            if (!this.Visible) return false;

            if (m.Msg == WM_ACTIVATEAPP && m.WParam == IntPtr.Zero)
            {
                Dismiss();
                return false;
            }

            if (m.Msg == WM_KEYDOWN && (Keys)(int)m.WParam == Keys.Escape)
            {
                Dismiss();
                return false;
            }

            if (m.Msg == WM_SETFOCUS)
            {
                Control? target = Control.FromHandle(m.HWnd);
                if (target != null && !IsAnchorOrDescendant(target) && !IsPopupOrDescendant(target))
                {
                    Dismiss();
                }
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
                    Dismiss();
                }
            }
            return false;
        }

        private bool IsAnchorOrDescendant(Control control)
        {
            for (Control? current = control; current != null; current = current.Parent)
            {
                if (ReferenceEquals(current, _anchor)) return true;
            }
            return false;
        }

        private bool IsPopupOrDescendant(Control control)
        {
            if (ReferenceEquals(control, _hostPanel) ||
                ReferenceEquals(control, _list) ||
                ReferenceEquals(control, _heading) ||
                ReferenceEquals(control, _hint))
            {
                return true;
            }
            for (Control? current = control.Parent; current != null; current = current.Parent)
            {
                if (ReferenceEquals(current, _hostPanel)) return true;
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
            Dismiss();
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

            Color rowBack = selected
                ? p.IsDark ? Color.FromArgb(35, 74, 119) : Color.FromArgb(228, 240, 255)
                : p.SurfaceBg;
            using (var bg = new SolidBrush(rowBack))
            {
                e.Graphics.FillRectangle(bg, e.Bounds);
            }

            if (selected)
            {
                using var accent = new SolidBrush(p.Accent);
                e.Graphics.FillRectangle(accent, e.Bounds.Left, e.Bounds.Top + 5, 3, e.Bounds.Height - 10);
            }

            int x = e.Bounds.Left + 13;
            int y = e.Bounds.Top + 5;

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
            Rectangle titleRect = new Rectangle(x, y, Math.Max(40, e.Bounds.Right - x - 82), 18);
            TextRenderer.DrawText(e.Graphics, title, _nameFont, titleRect, p.TextPrimary,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);

            Rectangle catRect = new Rectangle(e.Bounds.Right - 78, y, 66, 17);
            TextRenderer.DrawText(e.Graphics, s.Category ?? "General", _badgeFont, catRect, p.TextMuted,
                TextFormatFlags.Right | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);

            string cmdPreview = (s.CommandText ?? string.Empty).Replace("\r", " ").Replace("\n", " ↵ ");
            Rectangle cmdRect = new Rectangle(e.Bounds.Left + 13, y + 21, e.Bounds.Width - 26, 17);
            TextRenderer.DrawText(e.Graphics, cmdPreview, _cmdFont, cmdRect, p.TextSecondary,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                Dismiss();
                _focusWatchTimer.Dispose();
                if (_anchor != null)
                {
                    _anchor.LostFocus -= OnAnchorLostFocus;
                    _anchor.Move -= OnAnchorMoved;
                    _anchor.VisibleChanged -= OnAnchorVisibilityChanged;
                }
                _nameFont?.Dispose();
                _cmdFont?.Dispose();
                _badgeFont?.Dispose();
            }
            base.Dispose(disposing);
        }
    }
}
