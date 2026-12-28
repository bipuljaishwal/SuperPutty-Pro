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
        private readonly TextBox _txtCommand;
        private readonly Button _btnSend;
        private readonly Label _lblCount;
        private readonly Label _lblStatus;
        private readonly Panel _accentEdge;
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
            this.Dock = DockStyle.Top;
            this.Height = 40;
            this.Padding = new Padding(8, 5, 8, 5);
            this.Visible = false;

            _accentEdge = new Panel { Dock = DockStyle.Left, Width = 4, BackColor = ModernTheme.Palette.Border };

            var flow = new FlowLayoutPanel
            {
                Dock = DockStyle.Left,
                AutoSize = true,
                WrapContents = false,
                FlowDirection = FlowDirection.LeftToRight,
                Margin = Padding.Empty
            };

            _btnArm = new Button
            {
                Text = "Broadcast: OFF",
                Size = new Size(116, 26),
                Margin = new Padding(4, 1, 6, 1)
            };
            _btnArm.Click += (s, e) => IsArmed = !IsArmed;

            _comboScope = new ComboBox
            {
                DropDownStyle = ComboBoxStyle.DropDownList,
                Width = 86,
                Margin = new Padding(0, 2, 6, 1)
            };
            _comboScope.Items.AddRange(new object[] { "All Tabs", "DEV", "STAGING", "PROD" });
            _comboScope.SelectedIndex = 0;
            _comboScope.SelectedIndexChanged += (s, e) => ScopeChanged?.Invoke(this, EventArgs.Empty);

            var btnAllOn = new Button { Text = "All ON", Size = new Size(56, 26), Margin = new Padding(0, 1, 3, 1) };
            var btnAllOff = new Button { Text = "All OFF", Size = new Size(58, 26), Margin = new Padding(0, 1, 3, 1) };
            var btnInvert = new Button { Text = "Invert", Size = new Size(50, 26), Margin = new Padding(0, 1, 6, 1) };
            btnAllOn.Click += (s, e) => EnableAllRequested?.Invoke(this, EventArgs.Empty);
            btnAllOff.Click += (s, e) => DisableAllRequested?.Invoke(this, EventArgs.Empty);
            btnInvert.Click += (s, e) => InvertRequested?.Invoke(this, EventArgs.Empty);

            flow.Controls.AddRange(new Control[] { _btnArm, _comboScope, btnAllOn, btnAllOff, btnInvert });

            var rightPanel = new FlowLayoutPanel
            {
                Dock = DockStyle.Right,
                AutoSize = true,
                WrapContents = false,
                FlowDirection = FlowDirection.LeftToRight,
                Margin = Padding.Empty
            };

            _btnSend = new Button { Text = "Send", Tag = "primary", Size = new Size(64, 26), Margin = new Padding(6, 1, 6, 1) };
            _btnSend.Click += (s, e) => SubmitCommand();

            _lblCount = new Label { AutoSize = true, Text = "0/0 tabs", Margin = new Padding(2, 6, 8, 1) };
            _lblStatus = new Label { AutoSize = true, Text = string.Empty, Font = new Font("Segoe UI", 8.25F, FontStyle.Italic), Margin = new Padding(2, 6, 4, 1) };
            rightPanel.Controls.AddRange(new Control[] { _btnSend, _lblCount, _lblStatus });

            _txtCommand = new TextBox
            {
                Dock = DockStyle.Fill,
                PlaceholderText = "Type command to broadcast (2+ chars for snippet autocomplete, Ctrl+Space for all)...",
                Font = new Font("Consolas", 9.5F),
                Margin = new Padding(6, 3, 6, 3)
            };
            _txtCommand.TextChanged += OnCommandTextChanged;
            _txtCommand.KeyDown += OnCommandKeyDown;
            _txtCommand.LostFocus += (s, e) =>
            {
                var timer = new Timer { Interval = 160 };
                timer.Tick += (ts, te) =>
                {
                    timer.Stop();
                    timer.Dispose();
                    if (!_txtCommand.Focused && !_autocomplete.Focused)
                    {
                        _autocomplete.Hide();
                    }
                };
                timer.Start();
            };

            _autocomplete = new SnippetPopupControl();
            _autocomplete.SnippetAccepted += (s, snippet) => InsertSnippetText(snippet);
            _autocomplete.SnippetRunRequested += (s, snippet) =>
            {
                _suppressAutocomplete = true;
                _txtCommand.Text = string.Empty;
                _suppressAutocomplete = false;
                SnippetExecuteRequested?.Invoke(this, snippet);
            };

            // Add Fill control first in WinForms docking order
            this.Controls.Add(_txtCommand);
            this.Controls.Add(rightPanel);
            this.Controls.Add(flow);
            this.Controls.Add(_accentEdge);

            ApplyPalette();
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

        public void ClearCommandInput()
        {
            _suppressAutocomplete = true;
            _txtCommand.Text = string.Empty;
            _suppressAutocomplete = false;
            _autocomplete.Hide();
        }

        private void UpdateVisualState(int targetedCount, int totalConnected, int prodTargeted)
        {
            ModernPalette p = ModernTheme.Palette;
            if (!_armed)
            {
                _btnArm.Text = "Broadcast: OFF";
                _btnArm.BackColor = p.SurfaceBg;
                _btnArm.ForeColor = p.TextSecondary;
                _accentEdge.BackColor = p.Border;
                return;
            }

            bool hasProd = prodTargeted > 0;
            _btnArm.Text = "Broadcast: ON";
            _btnArm.BackColor = hasProd ? Color.FromArgb(196, 54, 54) : Color.FromArgb(202, 138, 4);
            _btnArm.ForeColor = Color.White;
            _accentEdge.BackColor = hasProd ? Color.FromArgb(239, 68, 68) : Color.FromArgb(245, 158, 11);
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
                _autocomplete.Hide();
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
                if (e.KeyCode == Keys.Escape) { _autocomplete.Hide(); e.SuppressKeyPress = true; return; }
                if (e.KeyCode == Keys.Enter && e.Shift) { _autocomplete.AcceptCurrent(runImmediately: true); e.SuppressKeyPress = true; return; }
            }

            if (e.KeyCode == Keys.Enter)
            {
                e.SuppressKeyPress = true;
                _autocomplete.Hide();
                SubmitCommand();
            }
            else if (e.KeyCode == Keys.Escape)
            {
                _autocomplete.Hide();
                this.Visible = false;
                ArmedChanged?.Invoke(this, EventArgs.Empty);
                e.SuppressKeyPress = true;
            }
        }

        private void InsertSnippetText(SnippetDefinition snippet)
        {
            if (snippet == null) return;
            _suppressAutocomplete = true;
            _txtCommand.Text = snippet.CommandText ?? string.Empty;
            _txtCommand.SelectionStart = _txtCommand.Text.Length;
            _suppressAutocomplete = false;
            _txtCommand.Focus();
        }

        private void SubmitCommand()
        {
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
