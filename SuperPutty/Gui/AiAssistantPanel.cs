#nullable enable
/*
 * Copyright (c) 2009 - 2023 Jim Radford https://www.jimradford.com/
 * Copyright (c) 2026 Bipul Jaishwal (SuperPutty Pro)
 * Licensed under the MIT License (see License.txt).
 */

using System;
using System.Drawing;
using System.Threading.Tasks;
using System.Windows.Forms;
using SuperPutty.Core.Abstractions;
using SuperPutty.Core.Models;
using SuperPutty.Core.Security;
using SuperPutty.Windows.Ai;

namespace SuperPutty.Gui
{
    /// <summary>
    /// Opt-in, disabled-by-default AI assistant side panel supporting local OpenAI-compatible
    /// endpoints (Ollama, LM Studio, vLLM) or BYOK keys. Strictly read-only until explicit user click.
    /// </summary>
    public sealed class AiAssistantPanel : ToolWindow
    {
        private readonly AiAssistantSettings _settings;
        private readonly Func<string, bool> _insertToTerminalCallback;
        private readonly CheckBox _chkEnabled;
        private readonly TextBox _endpointBox;
        private readonly TextBox _modelBox;
        private readonly TextBox _promptBox;
        private readonly TextBox _responseBox;
        private readonly Button _btnAsk;
        private readonly Button _btnInsert;
        private readonly Label _status;
        private IAiClient _client;

        public AiAssistantPanel(AiAssistantSettings settings, Func<string, bool> insertToTerminalCallback)
        {
            _settings = settings ?? throw new ArgumentNullException(nameof(settings));
            _insertToTerminalCallback = insertToTerminalCallback ?? throw new ArgumentNullException(nameof(insertToTerminalCallback));
            _client = new OpenAiCompatibleClient(_settings);

            ModernPalette p = ModernTheme.Palette;
            this.Text = "AI Helper (Read-Only)";
            this.TabText = "AI Helper";
            this.BackColor = p.SurfaceBg;
            this.ForeColor = p.TextPrimary;

            var configPanel = new TableLayoutPanel
            {
                Dock = DockStyle.Top,
                AutoSize = true,
                Padding = new Padding(8),
                BackColor = p.SurfaceAltBg,
                ColumnCount = 2
            };

            _chkEnabled = new CheckBox
            {
                Text = "Enable AI Helper (disabled by default; secrets are redacted before send)",
                Checked = _settings.Enabled,
                AutoSize = true,
                ForeColor = p.TextPrimary
            };
            _chkEnabled.CheckedChanged += (s, e) =>
            {
                _settings.Enabled = _chkEnabled.Checked;
                UpdateEnabledState();
            };
            configPanel.SetColumnSpan(_chkEnabled, 2);
            configPanel.Controls.Add(_chkEnabled, 0, 0);

            configPanel.Controls.Add(new Label { Text = "Endpoint:", AutoSize = true, ForeColor = p.TextSecondary, Margin = new Padding(0, 6, 4, 0) }, 0, 1);
            _endpointBox = new TextBox { Dock = DockStyle.Fill, Text = _settings.EndpointUrl, BackColor = p.InputBg, ForeColor = p.TextPrimary };
            configPanel.Controls.Add(_endpointBox, 1, 1);

            configPanel.Controls.Add(new Label { Text = "Model:", AutoSize = true, ForeColor = p.TextSecondary, Margin = new Padding(0, 6, 4, 0) }, 0, 2);
            _modelBox = new TextBox { Dock = DockStyle.Fill, Text = _settings.Model, BackColor = p.InputBg, ForeColor = p.TextPrimary };
            configPanel.Controls.Add(_modelBox, 1, 2);

            _promptBox = new TextBox
            {
                Dock = DockStyle.Top,
                Height = 90,
                Multiline = true,
                ScrollBars = ScrollBars.Vertical,
                BackColor = p.InputBg,
                ForeColor = p.TextPrimary,
                PlaceholderText = "Paste a command or log snippet to explain..."
            };

            var actionBar = new FlowLayoutPanel
            {
                Dock = DockStyle.Top,
                Height = 38,
                Padding = new Padding(6, 4, 6, 4),
                BackColor = p.SurfaceBg
            };

            _btnAsk = new Button { Text = "Explain (Read-Only)", AutoSize = true, FlatStyle = FlatStyle.Flat, BackColor = p.Accent, ForeColor = p.AccentText };
            _btnAsk.FlatAppearance.BorderSize = 0;
            _btnAsk.Click += async (s, e) => await AskAsync();

            _btnInsert = new Button { Text = "Insert to Terminal", AutoSize = true, FlatStyle = FlatStyle.Flat, BackColor = p.SurfaceAltBg, ForeColor = p.TextPrimary, Enabled = false };
            _btnInsert.Click += (s, e) =>
            {
                if (!string.IsNullOrWhiteSpace(_responseBox.Text))
                {
                    _insertToTerminalCallback(_responseBox.Text);
                }
            };

            actionBar.Controls.Add(_btnAsk);
            actionBar.Controls.Add(_btnInsert);

            _responseBox = new TextBox
            {
                Dock = DockStyle.Fill,
                Multiline = true,
                ReadOnly = true,
                ScrollBars = ScrollBars.Vertical,
                BackColor = p.WindowBg,
                ForeColor = p.TextPrimary,
                Font = new Font("Consolas", 9F)
            };

            _status = new Label
            {
                Dock = DockStyle.Bottom,
                Height = 22,
                Text = "AI Helper is disabled by default.",
                BackColor = p.StatusBg,
                ForeColor = p.StatusText,
                TextAlign = ContentAlignment.MiddleLeft
            };

            this.Controls.Add(_responseBox);
            this.Controls.Add(actionBar);
            this.Controls.Add(_promptBox);
            this.Controls.Add(configPanel);
            this.Controls.Add(_status);

            UpdateEnabledState();
        }

        private void UpdateEnabledState()
        {
            _btnAsk.Enabled = _chkEnabled.Checked;
            _endpointBox.Enabled = _chkEnabled.Checked;
            _modelBox.Enabled = _chkEnabled.Checked;
            _promptBox.Enabled = _chkEnabled.Checked;
            _status.Text = _chkEnabled.Checked
                ? $"Enabled ({_settings.Model}) — Read-only until you click Insert."
                : "AI Helper is disabled by default.";
        }

        private async Task AskAsync()
        {
            if (!_settings.Enabled || string.IsNullOrWhiteSpace(_promptBox.Text))
            {
                return;
            }

            _settings.EndpointUrl = _endpointBox.Text.Trim();
            _settings.Model = _modelBox.Text.Trim();
            (_client as IDisposable)?.Dispose();
            _client = new OpenAiCompatibleClient(_settings);

            _btnAsk.Enabled = false;
            _btnInsert.Enabled = false;
            _status.Text = "Sending redacted prompt...";

            try
            {
                var req = new AiPromptRequest(
                    SystemPrompt: "You are a concise Linux/Windows systems engineer. Explain commands and logs clearly and safely. Never ask for passwords or secrets.",
                    UserPrompt: _promptBox.Text);

                AiCompletionResult result = await _client.CompleteAsync(req);
                if (result.Succeeded)
                {
                    _responseBox.Text = result.Content;
                    _btnInsert.Enabled = !string.IsNullOrWhiteSpace(result.Content);
                    _status.Text = $"Completed ({result.Model}).";
                }
                else
                {
                    _responseBox.Text = result.ErrorMessage ?? "Request failed.";
                    _status.Text = "AI request failed.";
                }
            }
            finally
            {
                _btnAsk.Enabled = _chkEnabled.Checked;
            }
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                (_client as IDisposable)?.Dispose();
            }
            base.Dispose(disposing);
        }
    }
}
