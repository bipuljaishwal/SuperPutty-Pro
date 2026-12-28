/*
 * Copyright (c) 2009 - 2023 Jim Radford https://www.jimradford.com/
 * Copyright (c) 2026 Bipul Jaishwal (SuperPutty Pro)
 * Licensed under the MIT License (see License.txt).
 */

using System;
using System.Drawing;
using System.Text;
using System.Text.Json;
using System.Threading.Tasks;
using System.Windows.Forms;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;
using SuperPutty.Core.Abstractions;
using SuperPutty.Core.Models;
using SuperPutty.Core.Security;
using SuperPutty.Windows.ConPty;

namespace SuperPutty.Gui
{
    /// <summary>
    /// Tabbed terminal host backed by native Windows ConPTY and WebView2 (zero external CDN).
    /// Supports OpenSSH (with ProxyJump / Agent / FIDO2), PowerShell 7, WSL2, and Git Bash.
    /// </summary>
    public sealed class ConPtyTerminalPanel : ToolWindowDocument
    {
        private readonly SessionRecord _sessionRecord;
        private readonly ConPtyTerminalSession _terminalSession;
        private readonly WebView2 _webView;
        private readonly Panel _envAccentBar;
        private readonly Label _fallbackLabel;
        private bool _webViewReady;
        private readonly System.Text.StringBuilder _cmdBuffer = new System.Text.StringBuilder();
        private string _recentOutputTail = string.Empty;
        private bool _suppressNextCommandAudit;
        private bool _acceptBroadcast = true;

        public SessionRecord SessionRecord => _sessionRecord;
        public string CustomTitle { get; set; } = string.Empty;
        public bool IsDisconnected { get; private set; }
        public event EventHandler? BroadcastStateChanged;

        public bool AcceptBroadcast
        {
            get => _acceptBroadcast;
            set
            {
                if (_acceptBroadcast != value)
                {
                    _acceptBroadcast = value;
                    BroadcastStateChanged?.Invoke(this, EventArgs.Empty);
                }
            }
        }

        public async Task<bool> SendCommandAsync(string payload, System.Threading.CancellationToken cancellationToken = default)
        {
            if (IsDisposed || IsDisconnected || string.IsNullOrEmpty(payload)) return false;
            try
            {
                await _terminalSession.SendTextAsync(payload, cancellationToken).ConfigureAwait(false);
                return true;
            }
            catch
            {
                return false;
            }
        }

        public event EventHandler? SnippetPaletteRequested;

        public ConPtyTerminalPanel(SessionRecord sessionRecord, TerminalBackendKind backendKind)
        {
            _sessionRecord = sessionRecord ?? throw new ArgumentNullException(nameof(sessionRecord));
            _terminalSession = new ConPtyTerminalSession(sessionRecord, backendKind);

            ModernPalette p = ModernTheme.Palette;
            this.Text = sessionRecord.SessionName;
            this.TabText = FormatTabTitle(sessionRecord);
            this.BackColor = p.WindowBg;

            _envAccentBar = new Panel
            {
                Dock = DockStyle.Top,
                Height = EnvironmentVisuals.GetAccentColor(sessionRecord.Environment).HasValue ? 3 : 0,
                BackColor = EnvironmentVisuals.GetAccentColor(sessionRecord.Environment) ?? Color.Transparent
            };

            _webView = new WebView2
            {
                Dock = DockStyle.Fill,
                DefaultBackgroundColor = ModernTheme.EffectiveTerminalBackground
            };

            _fallbackLabel = new Label
            {
                Dock = DockStyle.Fill,
                Visible = false,
                ForeColor = ModernTheme.EffectiveTerminalForeground,
                BackColor = ModernTheme.EffectiveTerminalBackground,
                TextAlign = ContentAlignment.MiddleCenter,
                Text = "WebView2 Runtime is required to render ConPTY tabs.\nInstall Microsoft Edge WebView2 Evergreen Runtime and reopen this tab."
            };

            this.Controls.Add(_webView);
            this.Controls.Add(_fallbackLabel);
            this.Controls.Add(_envAccentBar);

            _terminalSession.OutputReceived += OnTerminalOutput;
            _terminalSession.Exited += OnTerminalExited;
            ModernTheme.ThemeChanged += OnModernThemeChanged;

            this.Load += async (s, e) => await InitializeAsync();
        }

        private void OnModernThemeChanged(object? sender, EventArgs e)
        {
            if (this.IsDisposed) return;
            if (this.InvokeRequired)
            {
                this.BeginInvoke(new Action(() => OnModernThemeChanged(sender, e)));
                return;
            }

            Color bg = ModernTheme.EffectiveTerminalBackground;
            Color fg = ModernTheme.EffectiveTerminalForeground;
            _webView.DefaultBackgroundColor = bg;
            _fallbackLabel.BackColor = bg;
            _fallbackLabel.ForeColor = fg;
            if (_webViewReady && _webView.CoreWebView2 != null)
            {
                string json = JsonSerializer.Serialize(new
                {
                    type = "theme",
                    bg = ColorTranslator.ToHtml(bg),
                    fg = ColorTranslator.ToHtml(fg)
                });
                _webView.CoreWebView2.PostWebMessageAsJson(json);
            }
        }

        public ITerminalSession TerminalSession => _terminalSession;

        private async Task InitializeAsync()
        {
            try
            {
                await _webView.EnsureCoreWebView2Async();
                _webView.CoreWebView2.Settings.AreDevToolsEnabled = false;
                _webView.CoreWebView2.Settings.IsStatusBarEnabled = false;
                _webView.CoreWebView2.WebMessageReceived += OnWebMessageReceived;

                _webView.NavigateToString(BuildLocalTerminalHtml(ModernTheme.Palette));
                _webViewReady = true;

                await _terminalSession.StartAsync(new TerminalLaunchOptions(
                    _sessionRecord,
                    _terminalSession.BackendKind,
                    Columns: 120,
                    Rows: 32));
                Utils.ActivityAudit.Log(
                    SuperPutty.Core.Abstractions.AuditEventType.SessionConnect,
                    _sessionRecord.SessionId,
                    _sessionRecord.SessionName,
                    EnvironmentVisuals.GetBadgeText(_sessionRecord.Environment),
                    _sessionRecord.Username,
                    $"Connected ConPTY ({_terminalSession.BackendKind})",
                    $"{_sessionRecord.Host}:{_sessionRecord.Port}",
                    success: true);
            }
            catch (WebView2RuntimeNotFoundException)
            {
                _webView.Visible = false;
                _fallbackLabel.Visible = true;
            }
        }

        private async void OnWebMessageReceived(object? sender, CoreWebView2WebMessageReceivedEventArgs e)
        {
            try
            {
                using var doc = JsonDocument.Parse(e.WebMessageAsJson);
                string? type = doc.RootElement.TryGetProperty("type", out var t) ? t.GetString() : null;
                if (type == "input" && doc.RootElement.TryGetProperty("data", out var data))
                {
                    string text = data.GetString() ?? string.Empty;
                    SafetyDecision decision = SafetyGuardService.EvaluatePaste(_sessionRecord.Environment, text);
                    if (!EnvironmentVisuals.ConfirmIfRequired(this, decision, "Confirm Multi-Line Paste — PROD"))
                    {
                        return;
                    }
                    await _terminalSession.SendTextAsync(text);
                    TrackTypedInputForAudit(text);
                }
                else if (type == "resize" &&
                         doc.RootElement.TryGetProperty("cols", out var cols) &&
                         doc.RootElement.TryGetProperty("rows", out var rows))
                {
                    await _terminalSession.ResizeAsync(cols.GetInt32(), rows.GetInt32());
                }
                else if (type == "snippet_palette")
                {
                    SnippetPaletteRequested?.Invoke(this, EventArgs.Empty);
                }
            }
            catch
            {
            }
        }

        private void TrackTypedInputForAudit(string text)
        {
            if (string.IsNullOrEmpty(text)) return;

            bool isPasswordPrompt = IsLikelyPasswordPrompt(_recentOutputTail);
            foreach (char ch in text)
            {
                if (ch == '\x03')
                {
                    _cmdBuffer.Clear();
                    _suppressNextCommandAudit = false;
                }
                else if (ch == '\x7f' || ch == '\b')
                {
                    if (_cmdBuffer.Length > 0) _cmdBuffer.Length--;
                }
                else if (ch == '\r' || ch == '\n')
                {
                    string cmd = _cmdBuffer.ToString().Trim();
                    _cmdBuffer.Clear();
                    bool suppress = _suppressNextCommandAudit || isPasswordPrompt;
                    _suppressNextCommandAudit = false;
                    if (!suppress && cmd.Length > 0)
                    {
                        string summary = cmd.Length > 80 ? cmd.Substring(0, 77) + "..." : cmd;
                        Utils.ActivityAudit.Log(
                            SuperPutty.Core.Abstractions.AuditEventType.Command,
                            _sessionRecord.SessionId,
                            _sessionRecord.SessionName,
                            EnvironmentVisuals.GetBadgeText(_sessionRecord.Environment),
                            _sessionRecord.Username,
                            summary,
                            cmd,
                            success: true);
                    }
                }
                else if (!char.IsControl(ch))
                {
                    if (isPasswordPrompt)
                    {
                        _suppressNextCommandAudit = true;
                        _cmdBuffer.Clear();
                    }
                    else if (_cmdBuffer.Length < 4096)
                    {
                        _cmdBuffer.Append(ch);
                    }
                }
            }
        }

        private static bool IsLikelyPasswordPrompt(string tail)
        {
            if (string.IsNullOrWhiteSpace(tail)) return false;
            return tail.IndexOf("password:", StringComparison.OrdinalIgnoreCase) >= 0 ||
                   tail.IndexOf("passphrase", StringComparison.OrdinalIgnoreCase) >= 0 ||
                   tail.IndexOf("enter pin", StringComparison.OrdinalIgnoreCase) >= 0 ||
                   tail.IndexOf("verification code", StringComparison.OrdinalIgnoreCase) >= 0 ||
                   tail.IndexOf("[sudo] password", StringComparison.OrdinalIgnoreCase) >= 0;
        }

        private void OnTerminalOutput(object? sender, ReadOnlyMemory<byte> bytes)
        {
            if (!_webViewReady || this.IsDisposed) return;
            string text = Encoding.UTF8.GetString(bytes.Span);
            string combined = _recentOutputTail + text;
            _recentOutputTail = combined.Length > 200 ? combined.Substring(combined.Length - 200) : combined;
            string json = JsonSerializer.Serialize(new { type = "output", data = text });

            if (this.InvokeRequired)
            {
                this.BeginInvoke(new Action(() =>
                {
                    if (!this.IsDisposed && _webView.CoreWebView2 != null)
                    {
                        _webView.CoreWebView2.PostWebMessageAsJson(json);
                    }
                }));
            }
            else if (_webView.CoreWebView2 != null)
            {
                _webView.CoreWebView2.PostWebMessageAsJson(json);
            }
        }

        private void OnTerminalExited(object? sender, TerminalExitedEventArgs e)
        {
            IsDisconnected = true;
            string notice = $"\r\n[Process exited (code {e.ExitCode?.ToString() ?? "?"}). Press Enter to reconnect.]\r\n";
            OnTerminalOutput(sender, Encoding.UTF8.GetBytes(notice));
        }

        private static string FormatTabTitle(SessionRecord session)
        {
            string badge = EnvironmentVisuals.GetBadgeText(session.Environment);
            return string.IsNullOrEmpty(badge) ? session.SessionName : $"[{badge}] {session.SessionName}";
        }

        private static string BuildLocalTerminalHtml(ModernPalette p)
        {
            string bg = ColorTranslator.ToHtml(ModernTheme.EffectiveTerminalBackground);
            string fg = ColorTranslator.ToHtml(ModernTheme.EffectiveTerminalForeground);
            return $@"<!doctype html>
<html>
<head>
<meta charset='utf-8'>
<style>
  html, body {{ margin: 0; padding: 0; height: 100%; background: {bg}; color: {fg}; overflow: hidden; font-family: 'Cascadia Mono', Consolas, monospace; font-size: 13px; }}
  #term {{ box-sizing: border-box; height: 100%; width: 100%; padding: 8px 10px; overflow-y: auto; white-space: pre-wrap; word-break: break-all; outline: none; }}
</style>
</head>
<body>
  <div id='term' tabindex='0'></div>
  <script>
    const term = document.getElementById('term');
    const stripAnsi = s => s.replace(/\x1b\[[0-9;?]*[ -/]*[@-~]/g, '').replace(/\x1b\][^\x07]*\x07/g, '');
    window.chrome.webview.addEventListener('message', ev => {{
      if (ev.data && ev.data.type === 'output') {{
        term.textContent += stripAnsi(ev.data.data);
        term.scrollTop = term.scrollHeight;
      }} else if (ev.data && ev.data.type === 'theme') {{
        document.documentElement.style.background = ev.data.bg;
        document.body.style.background = ev.data.bg;
        document.body.style.color = ev.data.fg;
      }}
    }});
    term.addEventListener('keydown', e => {{
      if (e.ctrlKey && e.code === 'Space') {{
        e.preventDefault();
        window.chrome.webview.postMessage({{ type: 'snippet_palette' }});
        return;
      }}
      if (e.ctrlKey && e.key.toLowerCase() === 'v') return;
      if (e.ctrlKey && e.key.toLowerCase() === 'c' && window.getSelection().toString()) return;
      let data = null;
      if (e.key === 'Enter') data = '\r';
      else if (e.key === 'Backspace') data = '\x7f';
      else if (e.key === 'Tab') data = '\t';
      else if (e.key === 'Escape') data = '\x1b';
      else if (e.ctrlKey && e.key.length === 1) data = String.fromCharCode(e.key.toUpperCase().charCodeAt(0) - 64);
      else if (e.key.length === 1 && !e.ctrlKey && !e.altKey) data = e.key;
      if (data !== null) {{
        e.preventDefault();
        window.chrome.webview.postMessage({{ type: 'input', data }});
      }}
    }});
    term.addEventListener('paste', e => {{
      e.preventDefault();
      const text = (e.clipboardData || window.clipboardData).getData('text');
      if (text) window.chrome.webview.postMessage({{ type: 'input', data: text }});
    }});
    term.focus();
  </script>
</body>
</html>";
        }

        protected override async void OnFormClosing(FormClosingEventArgs e)
        {
            ModernTheme.ThemeChanged -= OnModernThemeChanged;
            Utils.ActivityAudit.Log(
                SuperPutty.Core.Abstractions.AuditEventType.SessionDisconnect,
                _sessionRecord.SessionId,
                _sessionRecord.SessionName,
                EnvironmentVisuals.GetBadgeText(_sessionRecord.Environment),
                _sessionRecord.Username,
                "Disconnected ConPTY tab",
                $"{_sessionRecord.Host}:{_sessionRecord.Port}",
                success: true);
            await _terminalSession.DisposeAsync();
            base.OnFormClosing(e);
        }
    }
}
