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
using SuperPutty.Core.Productivity;
using SuperPutty.Core.Snippets;

namespace SuperPutty.Gui
{
    /// <summary>
    /// Modern toggleable Broadcast Command Bar (Ctrl+Shift+B) supporting simultaneous
    /// multi-tab execution across PuTTY & ConPTY tabs with environment filters,
    /// per-tab toggle integration, and 2-character snippet autocomplete.
    /// </summary>
    public sealed class BroadcastBarControl : Panel
    {
        private readonly Button _btnArm;
        private readonly ComboBox _comboScope;
        private readonly Button _btnAllOn;
        private readonly Button _btnAllOff;
        private readonly Button _btnInvert;
        private readonly Button _btnHelp;
        private readonly TextBox _txtCommand;
        private readonly Button _btnSend;
        private readonly Label _lblCount;
        private readonly Label _lblStatus;
        private readonly Panel _accentEdge;
        private readonly ToolTip _toolTip;
        private readonly SnippetPopupControl _autocomplete;
        private bool _armed;
        private bool _suppressAutocomplete;

        public event EventHandler ArmedChanged;
        public event EventHandler ScopeChanged;
        public event EventHandler<string> SendCommandRequested;
        public event EventHandler<SnippetDefinition> SnippetExecuteRequested;
        public event EventHandler EnableAllRequested;
        public event EventHandler DisableAllRequested;
        public event EventHandler InvertRequested;

        public bool IsArmed
        {
            get => _armed;
            set
            {
                if (_armed == value) return;
                _armed = value;
                UpdateVisualState(0, 0, 0);
                ArmedChanged?.Invoke(this, EventArgs.Empty);
            }
        }

        public BroadcastFilterScope SelectedScope => _comboScope.SelectedIndex switch
        {
            1 => BroadcastFilterScope.Dev,
            2 => BroadcastFilterScope.Staging,
            3 => BroadcastFilterScope.Prod,
            _ => BroadcastFilterScope.All
        };

        public BroadcastBarControl()
        {
            this.DoubleBuffered = true;
            this.Dock = DockStyle.Top;
            this.AutoSize = true;
            this.AutoSizeMode = AutoSizeMode.GrowAndShrink;
            this.MinimumSize = new Size(0, 44);
            this.Padding = new Padding(0);
            this.Visible = false;
            _toolTip = new ToolTip();

            _accentEdge = new Panel { Dock = DockStyle.Left, Width = 4, BackColor = ModernTheme.Palette.Border };

            // Clean 2-column TableLayoutPanel guarantees ZERO button clipping at 100%, 125%, 150%, or 200% DPI.
            var container = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                AutoSize = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink,
                ColumnCount = 1,
                RowCount = 2,
                Padding = new Padding(8, 4, 8, 4),
                Margin = Padding.Empty
            };
            container.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            container.RowStyles.Add(new RowStyle(SizeType.AutoSize));

            // Row 1: Controls + scope filter + quick actions + target count + help '?'
            var rowControls = new FlowLayoutPanel
            {
                Dock = DockStyle.Fill,
                AutoSize = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink,
                WrapContents = true,
                FlowDirection = FlowDirection.LeftToRight,
                Margin = new Padding(0, 0, 0, 3)
            };

            _btnArm = MakeActionButton("Broadcast: OFF", new Padding(10, 2, 10, 2));
            _btnArm.Click += (s, e) => IsArmed = !IsArmed;
            _toolTip.SetToolTip(_btnArm, "Turn Broadcast ON or OFF. When ON, clicking a tab's green/gray dot toggles that tab individually.");

            var lblFilter = new Label
            {
                Text = "Filter:",
                AutoSize = true,
                Margin = new Padding(8, 6, 2, 0)
            };

            _comboScope = new ComboBox
            {
                DropDownStyle = ComboBoxStyle.DropDownList,
                Width = 128,
                Margin = new Padding(0, 2, 8, 2)
            };
            _comboScope.Items.AddRange(new object[] { "All Tabs", "DEV only", "STAGING only", "PROD only" });
            _comboScope.SelectedIndex = 0;
            _comboScope.SelectedIndexChanged += (s, e) => ScopeChanged?.Invoke(this, EventArgs.Empty);
            _toolTip.SetToolTip(_comboScope,
                "Choose which environment tabs receive the broadcast command.\nSet a server's environment (DEV / STAGING / PROD) in Edit Session, or use keywords like -prod- / -staging- / -dev- in the session name.");

            _btnAllOn = MakeActionButton("All ON", new Padding(8, 2, 8, 2));
            _btnAllOff = MakeActionButton("All OFF", new Padding(8, 2, 8, 2));
            _btnInvert = MakeActionButton("Invert", new Padding(8, 2, 8, 2));
            _btnAllOn.Click += (s, e) => EnableAllRequested?.Invoke(this, EventArgs.Empty);
            _btnAllOff.Click += (s, e) => DisableAllRequested?.Invoke(this, EventArgs.Empty);
            _btnInvert.Click += (s, e) => InvertRequested?.Invoke(this, EventArgs.Empty);
            _toolTip.SetToolTip(_btnAllOn, "Enable Broadcast on all open tabs.");
            _toolTip.SetToolTip(_btnAllOff, "Disable Broadcast on all open tabs.");
            _toolTip.SetToolTip(_btnInvert, "Flip each tab's Broadcast ON/OFF state.");

            _btnHelp = MakeActionButton("?", new Padding(6, 2, 6, 2));
            _btnHelp.Click += (s, e) => ShowBroadcastHelp();
            _toolTip.SetToolTip(_btnHelp, "How Broadcast & DEV / STAGING / PROD filtering work");

            _lblCount = new Label { AutoSize = true, Text = "Target: 0/0", Margin = new Padding(10, 6, 6, 0) };
            _lblStatus = new Label { AutoSize = true, Text = string.Empty, Font = new Font("Segoe UI", 8.25F, FontStyle.Italic), Margin = new Padding(4, 6, 4, 0) };

            rowControls.Controls.AddRange(new Control[]
            {
                _btnArm, lblFilter, _comboScope, _btnAllOn, _btnAllOff, _btnInvert, _btnHelp, _lblCount, _lblStatus
            });

            // Row 2: Full-width command input + Send button
            var rowInput = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                AutoSize = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink,
                ColumnCount = 2,
                RowCount = 1,
                Margin = Padding.Empty
            };
            rowInput.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
            rowInput.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));

            _txtCommand = new TextBox
            {
                Dock = DockStyle.Fill,
                PlaceholderText = "Type command to broadcast (2+ chars for snippet autocomplete, Ctrl+Space for all)...",
                Font = new Font("Consolas", 9.5F),
                Margin = new Padding(0, 2, 8, 2)
            };
            _txtCommand.TextChanged += OnCommandTextChanged;
            _txtCommand.PreviewKeyDown += (s, e) =>
            {
                if (e.KeyCode == Keys.Tab && _autocomplete.HasSuggestions)
                {
                    e.IsInputKey = true;
                }
            };
            _txtCommand.KeyDown += OnCommandKeyDown;
            _txtCommand.LostFocus += (s, e) =>
            {
                if (!_autocomplete.Visible) return;
                // Because SnippetPopupControl uses MA_NOACTIVATE, clicking a suggestion never steals focus;
                // any LostFocus event means the user genuinely left the input box (e.g. clicked PuTTY or another control).
                var timer = new Timer { Interval = 80 };
                timer.Tick += (ts, te) =>
                {
                    timer.Stop();
                    timer.Dispose();
                    if (!_txtCommand.Focused)
                    {
                        _autocomplete.Dismiss();
                    }
                };
                timer.Start();
            };

            _btnSend = MakeActionButton("Send", new Padding(14, 2, 14, 2));
            _btnSend.Tag = "primary";
            _btnSend.Margin = new Padding(0, 1, 0, 1);
            _btnSend.Click += (s, e) => SubmitCommand();

            rowInput.Controls.Add(_txtCommand, 0, 0);
            rowInput.Controls.Add(_btnSend, 1, 0);

            container.Controls.Add(rowControls, 0, 0);
            container.Controls.Add(rowInput, 0, 1);

            _autocomplete = new SnippetPopupControl();
            _autocomplete.SnippetAccepted += (s, snippet) => InsertSnippetText(snippet);
            _autocomplete.SnippetRunRequested += (s, snippet) =>
            {
                _suppressAutocomplete = true;
                _txtCommand.Text = string.Empty;
                _suppressAutocomplete = false;
                SnippetExecuteRequested?.Invoke(this, snippet);
            };

            this.Controls.Add(container);
            this.Controls.Add(_accentEdge);

            this.VisibleChanged += (s, e) =>
            {
                if (!this.Visible)
                {
                    _autocomplete.Dismiss();
                }
            };

            ApplyPalette();
        }

        private static Button MakeActionButton(string text, Padding padding)
        {
            return new Button
            {
                Text = text,
                AutoSize = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink,
                Padding = padding,
                MinimumSize = new Size(0, 26),
                Margin = new Padding(0, 1, 6, 1)
            };
        }

        private void ShowBroadcastHelp()
        {
            ModernPalette p = ModernTheme.Palette;
            using var dlg = new Form
            {
                Text = "Broadcast Command & Environments Guide",
                FormBorderStyle = FormBorderStyle.Sizable,
                StartPosition = FormStartPosition.CenterParent,
                MaximizeBox = false,
                MinimizeBox = false,
                ShowInTaskbar = false,
                MinimumSize = new Size(500, 420),
                ClientSize = new Size(560, 500),
                Font = new Font("Segoe UI", 9F)
            };

            // Header banner
            var header = new Panel
            {
                Dock = DockStyle.Top,
                Height = 68,
                BackColor = p.IsDark ? Color.FromArgb(24, 34, 52) : Color.FromArgb(236, 244, 255),
                Padding = new Padding(20, 12, 20, 10)
            };
            var lblTitle = new Label
            {
                Text = "Broadcast Command & Environments",
                Font = new Font("Segoe UI", 13F, FontStyle.Bold),
                ForeColor = p.Accent,
                AutoSize = true,
                Location = new Point(20, 12)
            };
            var lblSubtitle = new Label
            {
                Text = "Run one command across multiple PuTTY & ConPTY tabs safely.",
                Font = new Font("Segoe UI", 9F),
                ForeColor = p.TextSecondary,
                AutoSize = true,
                Location = new Point(21, 39)
            };
            header.Controls.Add(lblTitle);
            header.Controls.Add(lblSubtitle);

            // Scrollable card body
            var body = new Panel
            {
                Dock = DockStyle.Fill,
                AutoScroll = true,
                Padding = new Padding(18, 12, 18, 12)
            };
            var stack = new TableLayoutPanel
            {
                Dock = DockStyle.Top,
                AutoSize = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink,
                ColumnCount = 1,
                Margin = Padding.Empty
            };

            AddHelpCard(stack, p, Color.FromArgb(16, 185, 129), "1. Per-Tab Toggle (Tab Bar Dots)",
                "● Green dot  —  Tab WILL receive broadcast commands.\n" +
                "○ Gray circle  —  Tab is skipped.\n" +
                "Click any tab's dot directly to toggle it without switching tabs.");

            AddHelpCard(stack, p, Color.FromArgb(59, 130, 246), "2. Environment Filter",
                "Use the Filter dropdown (All Tabs / DEV only / STAGING only / PROD only) to target a safe subset even when production tabs are open.");

            AddHelpCard(stack, p, Color.FromArgb(245, 158, 11), "3. How Environments Are Detected",
                "• Explicit: Right-click session → Edit Session → Environment dropdown.\n" +
                "• Automatic: Detects words like prod, staging, uat, dev in session names & folders (e.g., heavy-prod-Server → PROD).\n" +
                "• Visual badges: Red = PROD   ·   Amber = STAGING   ·   Green = DEV");

            AddHelpCard(stack, p, Color.FromArgb(220, 53, 69), "4. Production Safety Guard",
                "• Simple single-line commands (ls, uptime, df -h) let you check \"Don't ask again while Broadcast stays ON\".\n" +
                "• Multi-line pastes and high-risk commands (rm -rf, reboot, systemctl restart, etc.) ALWAYS ask for confirmation.");

            AddHelpCard(stack, p, p.Accent, "5. Keyboard Shortcuts & Autocomplete",
                "Ctrl+Shift+B   Toggle Broadcast Bar from anywhere\n" +
                "2+ chars / Ctrl+Space   Open snippet autocomplete\n" +
                "↑ / ↓   Navigate     ·     Tab / Click   Insert     ·     Shift+Enter   Run     ·     Esc   Close");

            body.Controls.Add(stack);

            // Pinned footer
            var footer = new Panel
            {
                Dock = DockStyle.Bottom,
                Height = 50,
                Padding = new Padding(18, 10, 18, 10)
            };
            var div = new Panel { Dock = DockStyle.Top, Height = 1, BackColor = p.BorderSoft };
            var btnOk = new Button
            {
                Text = "Got it",
                Tag = "primary",
                DialogResult = DialogResult.OK,
                Size = new Size(92, 30),
                Dock = DockStyle.Right
            };
            footer.Controls.Add(btnOk);

            dlg.Controls.Add(body);
            dlg.Controls.Add(div);
            dlg.Controls.Add(footer);
            dlg.Controls.Add(header);
            dlg.AcceptButton = btnOk;
            dlg.CancelButton = btnOk;

            ModernTheme.ApplyTheme(dlg);
            // Preserve subtle header tint after ApplyTheme.
            header.BackColor = p.IsDark ? Color.FromArgb(24, 34, 52) : Color.FromArgb(236, 244, 255);
            lblTitle.ForeColor = p.Accent;
            lblSubtitle.ForeColor = p.TextSecondary;
            ModernTheme.FadeInWindow(dlg, 110);
            dlg.ShowDialog(this.FindForm());
        }

        private static void AddHelpCard(TableLayoutPanel stack, ModernPalette p, Color accentBar, string heading, string content)
        {
            var card = new Panel
            {
                Dock = DockStyle.Top,
                AutoSize = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink,
                BackColor = p.SurfaceAltBg,
                Margin = new Padding(0, 0, 0, 9),
                Padding = new Padding(0)
            };
            var stripe = new Panel { Dock = DockStyle.Left, Width = 4, BackColor = accentBar };
            var inner = new Panel
            {
                Dock = DockStyle.Fill,
                AutoSize = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink,
                Padding = new Padding(12, 8, 12, 9)
            };
            var lblHead = new Label
            {
                Text = heading,
                Font = new Font("Segoe UI", 9.5F, FontStyle.Bold),
                ForeColor = p.TextPrimary,
                AutoSize = true,
                Dock = DockStyle.Top,
                Padding = new Padding(0, 0, 0, 4)
            };
            var lblBody = new Label
            {
                Text = content,
                Font = new Font("Segoe UI", 8.75F),
                ForeColor = p.TextSecondary,
                AutoSize = true,
                MaximumSize = new Size(475, 0),
                Dock = DockStyle.Top
            };
            inner.Controls.Add(lblBody);
            inner.Controls.Add(lblHead);
            card.Controls.Add(inner);
            card.Controls.Add(stripe);
            stack.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            stack.Controls.Add(card);
        }

        public void ApplyPalette()
        {
            ModernPalette p = ModernTheme.Palette;
            this.BackColor = p.ChromeBg;
            _txtCommand.BackColor = p.InputBg;
            _txtCommand.ForeColor = p.TextPrimary;
            _comboScope.BackColor = p.InputBg;
            _comboScope.ForeColor = p.TextPrimary;
            _lblCount.ForeColor = p.TextPrimary;
            _lblStatus.ForeColor = p.TextMuted;
            UpdateVisualState(0, 0, 0);
        }

        public void UpdateTargetSummary(int targetedCount, int totalConnected, int prodTargeted)
        {
            if (IsDisposed) return;
            string prodText = prodTargeted > 0 ? $" [{prodTargeted} PROD]" : string.Empty;
            _lblCount.Text = $"Target: {targetedCount}/{totalConnected}{prodText}";
            UpdateVisualState(targetedCount, totalConnected, prodTargeted);
        }

        public void SetLastResultText(string text)
        {
            if (IsDisposed) return;
            _lblStatus.Text = text ?? string.Empty;
        }

        public void FocusCommandInput()
        {
            _txtCommand.Focus();
            _txtCommand.SelectAll();
        }

        public void DismissAutocomplete() => _autocomplete?.Dismiss();

        public void ClearCommandInput()
        {
            _suppressAutocomplete = true;
            _txtCommand.Text = string.Empty;
            _suppressAutocomplete = false;
            _autocomplete.Dismiss();
        }

        private void UpdateVisualState(int targetedCount, int totalConnected, int prodTargeted)
        {
            ModernPalette p = ModernTheme.Palette;
            _btnArm.FlatStyle = FlatStyle.Flat;
            if (!_armed)
            {
                _btnArm.Text = "Broadcast: OFF";
                _btnArm.BackColor = p.SurfaceBg;
                _btnArm.ForeColor = p.TextSecondary;
                _btnArm.FlatAppearance.BorderSize = 1;
                _btnArm.FlatAppearance.BorderColor = p.Border;
                _btnArm.FlatAppearance.MouseOverBackColor = p.HoverBg;
                _btnArm.FlatAppearance.MouseDownBackColor = p.PressedBg;
                _accentEdge.BackColor = p.Border;
                return;
            }

            bool hasProd = prodTargeted > 0;
            _btnArm.Text = "Broadcast: ON";
            _btnArm.ForeColor = Color.White;
            _btnArm.FlatAppearance.BorderSize = 0;
            if (hasProd)
            {
                _btnArm.BackColor = Color.FromArgb(196, 54, 54);
                _btnArm.FlatAppearance.MouseOverBackColor = Color.FromArgb(165, 38, 38);
                _btnArm.FlatAppearance.MouseDownBackColor = Color.FromArgb(136, 28, 28);
                _accentEdge.BackColor = Color.FromArgb(239, 68, 68);
            }
            else
            {
                _btnArm.BackColor = Color.FromArgb(202, 138, 4);
                _btnArm.FlatAppearance.MouseOverBackColor = Color.FromArgb(168, 112, 0);
                _btnArm.FlatAppearance.MouseDownBackColor = Color.FromArgb(138, 92, 0);
                _accentEdge.BackColor = Color.FromArgb(245, 158, 11);
            }
        }

        private void OnCommandTextChanged(object sender, EventArgs e)
        {
            if (_suppressAutocomplete) return;
            ShowSuggestions(forceAll: false);
        }

        private void ShowSuggestions(bool forceAll)
        {
            var snippets = (SuperPuTTY.AppConfig?.Snippets ?? new List<SavedSnippet>())
                .Select(s => s.ToDefinition())
                .ToList();
            var matches = SnippetSuggestionEngine.Suggest(snippets, _txtCommand.Text, forceAll: forceAll, maxResults: 8);
            if (matches.Count > 0)
            {
                _autocomplete.ShowSuggestions(_txtCommand, matches);
            }
            else
            {
                _autocomplete.Dismiss();
            }
        }

        private void OnCommandKeyDown(object sender, KeyEventArgs e)
        {
            if (e.Control && e.KeyCode == Keys.Space)
            {
                e.SuppressKeyPress = true;
                ShowSuggestions(forceAll: true);
                return;
            }

            if (_autocomplete.HasSuggestions)
            {
                if (e.KeyCode == Keys.Down) { _autocomplete.MoveSelection(1); e.SuppressKeyPress = true; return; }
                if (e.KeyCode == Keys.Up) { _autocomplete.MoveSelection(-1); e.SuppressKeyPress = true; return; }
                if (e.KeyCode == Keys.Tab) { _autocomplete.AcceptCurrent(runImmediately: false); e.SuppressKeyPress = true; return; }
                if (e.KeyCode == Keys.Escape) { _autocomplete.Dismiss(); e.SuppressKeyPress = true; return; }
                if (e.KeyCode == Keys.Enter && e.Shift) { _autocomplete.AcceptCurrent(runImmediately: true); e.SuppressKeyPress = true; return; }
            }

            if (e.KeyCode == Keys.Enter)
            {
                e.SuppressKeyPress = true;
                _autocomplete.Dismiss();
                SubmitCommand();
            }
            else if (e.KeyCode == Keys.Escape)
            {
                _autocomplete.Dismiss();
                this.Visible = false;
                ArmedChanged?.Invoke(this, EventArgs.Empty);
                e.SuppressKeyPress = true;
            }
        }

        private void InsertSnippetText(SnippetDefinition snippet)
        {
            if (snippet == null) return;
            _autocomplete.Dismiss();
            _suppressAutocomplete = true;
            _txtCommand.Text = snippet.CommandText ?? string.Empty;
            _txtCommand.SelectionStart = _txtCommand.Text.Length;
            _suppressAutocomplete = false;
            _txtCommand.Focus();
        }

        private void SubmitCommand()
        {
            _autocomplete.Dismiss();
            string cmd = _txtCommand.Text;
            if (string.IsNullOrEmpty(cmd)) return;
            if (!_armed)
            {
                // Auto-arm prompt makes intent unmistakable when clicking Send while OFF.
                IsArmed = true;
            }
            SendCommandRequested?.Invoke(this, cmd);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                _autocomplete?.Dispose();
            }
            base.Dispose(disposing);
        }
    }
}
