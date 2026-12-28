/*
 * Copyright (c) 2009 - 2023 Jim Radford https://www.jimradford.com/
 * Copyright (c) 2026 Bipul Jaishwal (SuperPutty Pro)
 * Licensed under the MIT License (see License.txt).
 */

#nullable enable
using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;
using System.Windows.Forms;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;
using SuperPutty.Core.Telemetry;

namespace SuperPutty.Gui
{
    /// <summary>
    /// Full-page tabbed Server Dashboard (Document Tab) powered by an optimized, 100% offline
    /// WebView2 HTML5 + SVG + HiDPI Canvas observability view.
    /// Throttles pushes when inactive, handles renderer ProcessFailed gracefully (zero app crashes),
    /// and calibrates colors strictly for Soft Light, Modern Dark, Slate Blue, and System themes.
    /// </summary>
    public sealed class ServerDashboardPanel : ToolWindowDocument
    {
        private readonly WebView2 _webView;
        private readonly Label _fallbackLabel;
        private bool _webViewReady;
        private bool _webViewFailed;
        private bool _dirtyWhileHidden;
        private DateTimeOffset _lastPushUtc = DateTimeOffset.MinValue;
        private IReadOnlyList<ServerHealthSnapshot> _lastSnapshots = Array.Empty<ServerHealthSnapshot>();

        public bool IsPaused { get; private set; }
        public int PollingIntervalSeconds { get; private set; } = PlinkTelemetryHelpers.DefaultPollingIntervalSeconds;
        public bool IsActiveDashboardTab => !IsDisposed && !IsHidden && (DockPanel == null || DockPanel.ActiveDocument == this);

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
            TabText = "Server Dashboard";
            HideOnClose = true;
            AutoScaleMode = AutoScaleMode.Dpi;
            DoubleBuffered = true;

            ModernPalette p = ModernTheme.Palette;
            BackColor = p.WindowBg;
            ForeColor = p.TextPrimary;

            _webView = new WebView2
            {
                Dock = DockStyle.Fill,
                DefaultBackgroundColor = p.WindowBg
            };

            _fallbackLabel = new Label
            {
                Dock = DockStyle.Fill,
                TextAlign = ContentAlignment.MiddleCenter,
                ForeColor = p.TextMuted,
                Font = new Font("Segoe UI", 10F),
                Text = "Microsoft Edge WebView2 Runtime is required for the graphical Server Dashboard.\nInstall WebView2 Runtime from Microsoft to enable live SVG/Canvas charts.",
                Visible = false
            };

            Controls.Add(_webView);
            Controls.Add(_fallbackLabel);

            ModernTheme.ThemeChanged += OnThemeChanged;
            Activated += (s, e) =>
            {
                if (_dirtyWhileHidden)
                {
                    _dirtyWhileHidden = false;
                    PushSnapshotUpdate(force: true);
                }
            };
            _ = InitializeAsync();
        }

        private async Task InitializeAsync()
        {
            try
            {
                string userDataDir = Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                    "SuperPuttyPro",
                    "WebView2",
                    "Dashboard");
                Directory.CreateDirectory(userDataDir);

                CoreWebView2Environment env = await CoreWebView2Environment.CreateAsync(null, userDataDir);
                if (IsDisposed) return;

                await _webView.EnsureCoreWebView2Async(env);
                if (IsDisposed || _webView.CoreWebView2 == null) return;

                CoreWebView2Settings settings = _webView.CoreWebView2.Settings;
                settings.AreDevToolsEnabled = false;
                settings.IsStatusBarEnabled = false;
                settings.AreDefaultContextMenusEnabled = false;
                settings.IsZoomControlEnabled = false;

                // Protect host application from any renderer failure / OOM crash.
                _webView.CoreWebView2.ProcessFailed += (s, e) =>
                {
                    try
                    {
                        if (!IsDisposed)
                        {
                            BeginInvoke(new Action(() =>
                            {
                                _webViewReady = false;
                                if (e.ProcessFailedKind == CoreWebView2ProcessFailedKind.BrowserProcessExited)
                                {
                                    ShowFallback("Dashboard renderer exited unexpectedly. Reopen the tab to reload.");
                                }
                                else
                                {
                                    try { _webView.CoreWebView2?.Reload(); }
                                    catch { ShowFallback("Dashboard renderer crashed and could not reload."); }
                                }
                            }));
                        }
                    }
                    catch { }
                };

                _webView.CoreWebView2.NavigationStarting += (s, e) =>
                {
                    if (!string.IsNullOrEmpty(e.Uri) &&
                        !e.Uri.StartsWith("about:", StringComparison.OrdinalIgnoreCase) &&
                        !e.Uri.StartsWith("data:", StringComparison.OrdinalIgnoreCase))
                    {
                        e.Cancel = true;
                    }
                };

                _webView.CoreWebView2.WebMessageReceived += OnWebMessageReceived;
                _webView.NavigateToString(ServerDashboardTemplate.Html);
            }
            catch
            {
                if (!IsDisposed) ShowFallback("Microsoft Edge WebView2 Runtime is required for the graphical Server Dashboard.\nInstall WebView2 Runtime from Microsoft to enable live SVG/Canvas charts.");
            }
        }

        private void ShowFallback(string message)
        {
            if (IsDisposed) return;
            _webViewFailed = true;
            _webViewReady = false;
            _fallbackLabel.Text = message;
            _webView.Visible = false;
            _fallbackLabel.Visible = true;
        }

        private void OnWebMessageReceived(object? sender, CoreWebView2WebMessageReceivedEventArgs e)
        {
            try
            {
                using var doc = JsonDocument.Parse(e.WebMessageAsJson);
                string? type = doc.RootElement.TryGetProperty("type", out var t) ? t.GetString() : null;
                switch (type)
                {
                    case "ready":
                        _webViewReady = true;
                        PushSnapshotUpdate(force: true);
                        break;
                    case "refresh":
                        RefreshNowRequested?.Invoke(this, EventArgs.Empty);
                        break;
                    case "pause":
                        if (doc.RootElement.TryGetProperty("value", out var pv))
                        {
                            IsPaused = pv.GetBoolean();
                            PausedChanged?.Invoke(this, IsPaused);
                        }
                        break;
                    case "interval":
                        if (doc.RootElement.TryGetProperty("value", out var iv))
                        {
                            int secs = iv.GetInt32();
                            if (secs == 5 || secs == 10 || secs == 15 || secs == 30 || secs == 60)
                            {
                                PollingIntervalSeconds = secs;
                                IntervalChanged?.Invoke(this, secs);
                            }
                        }
                        break;
                    case "action":
                        string? action = doc.RootElement.TryGetProperty("action", out var a) ? a.GetString() : null;
                        string? key = doc.RootElement.TryGetProperty("key", out var k) ? k.GetString() : null;
                        if (!string.IsNullOrWhiteSpace(key))
                        {
                            DispatchAction(key, action);
                        }
                        break;
                }
            }
            catch
            {
            }
        }

        private void DispatchAction(string serverKey, string? action)
        {
            switch (action)
            {
                case "sftp": OpenSftpRequested?.Invoke(this, serverKey); break;
                case "tunnel": OpenTunnelRequested?.Invoke(this, serverKey); break;
                case "reconnect": ReconnectRequested?.Invoke(this, serverKey); break;
                default: FocusServerRequested?.Invoke(this, serverKey); break;
            }
        }

        public void UpdateServers(IReadOnlyList<ServerHealthSnapshot> snapshots)
        {
            if (IsDisposed || _webViewFailed) return;
            if (InvokeRequired)
            {
                try { BeginInvoke(new Action<IReadOnlyList<ServerHealthSnapshot>>(UpdateServers), snapshots); }
                catch { }
                return;
            }

            _lastSnapshots = snapshots ?? Array.Empty<ServerHealthSnapshot>();

            // Avoid wasting Chromium CPU/GPU while the user is focused on another tab.
            bool isActiveTab = DockPanel == null || DockPanel.ActiveDocument == this;
            if (!isActiveTab)
            {
                _dirtyWhileHidden = true;
                return;
            }

            PushSnapshotUpdate(force: false);
        }

        private object BuildThemeObject(ModernPalette p)
        {
            bool isSlate = !p.IsDark && p.Mode == ModernThemeMode.SlateBlue;
            string cpuColor = p.IsDark ? "#38bdf8" : (isSlate ? "#1d4ed8" : "#0284c7");
            string ramColor = p.IsDark ? "#a78bfa" : (isSlate ? "#6d28d9" : "#7c3aed");
            string diskColor = p.IsDark ? "#34d399" : (isSlate ? "#047857" : "#059669");
            string rxColor = p.IsDark ? "#10b981" : (isSlate ? "#047857" : "#059669");
            string txColor = p.IsDark ? "#60a5fa" : "#2563eb";
            string headerBg = isSlate ? ColorTranslator.ToHtml(p.ChromeBg) : ColorTranslator.ToHtml(p.SurfaceBg);
            string headerText = isSlate ? "#f1f5f9" : ColorTranslator.ToHtml(p.TextPrimary);
            string headerMuted = isSlate ? "#cbd5e1" : ColorTranslator.ToHtml(p.TextMuted);

            return new
            {
                sig = $"{p.Mode}|{p.IsDark}|{p.WindowBg.ToArgb():X}|{p.Accent.ToArgb():X}",
                isDark = p.IsDark,
                bg = ColorTranslator.ToHtml(p.WindowBg),
                surface = ColorTranslator.ToHtml(p.SurfaceBg),
                surfaceAlt = ColorTranslator.ToHtml(p.SurfaceAltBg),
                hover = ColorTranslator.ToHtml(p.HoverBg),
                headerBg,
                headerText,
                headerMuted,
                border = p.IsDark ? "rgba(148,163,184,0.16)" : ColorTranslator.ToHtml(p.Border),
                borderStrong = ColorTranslator.ToHtml(p.Accent),
                text = ColorTranslator.ToHtml(p.TextPrimary),
                textSecondary = ColorTranslator.ToHtml(p.TextSecondary),
                muted = ColorTranslator.ToHtml(p.TextMuted),
                accent = ColorTranslator.ToHtml(p.Accent),
                cpu = cpuColor,
                ram = ramColor,
                disk = diskColor,
                rx = rxColor,
                tx = txColor,
                ok = p.IsDark ? "#10b981" : "#059669",
                warn = p.IsDark ? "#f59e0b" : "#d97706",
                crit = p.IsDark ? "#ef4444" : "#dc2626",
                off = p.IsDark ? "#64748b" : "#64748b"
            };
        }

        private void PushSnapshotUpdate(bool force)
        {
            if (!_webViewReady || _webViewFailed || IsDisposed || _webView.CoreWebView2 == null) return;

            // Coalesce high-frequency bursts to max ~1 push / 800ms unless forced (ready/theme/tab switch).
            if (!force && (DateTimeOffset.UtcNow - _lastPushUtc).TotalMilliseconds < 800)
            {
                _dirtyWhileHidden = true;
                return;
            }
            _lastPushUtc = DateTimeOffset.UtcNow;

            try
            {
                ModernPalette p = ModernTheme.Palette;
                var payload = new
                {
                    type = "update",
                    paused = IsPaused,
                    intervalSeconds = PollingIntervalSeconds,
                    theme = BuildThemeObject(p),
                    servers = _lastSnapshots.Select(s => new
                    {
                        key = s.ServerKey,
                        name = s.DisplayName,
                        environment = s.Environment,
                        endpoint = s.Endpoint,
                        source = s.SourceLabel,
                        isConnected = s.IsConnected,
                        health = s.Health.ToString(),
                        lastError = s.LastError,
                        latest = s.Latest == null ? null : new
                        {
                            cpu = s.Latest.CpuUsagePercent,
                            ram = s.Latest.RamUsagePercent,
                            disk = s.Latest.DiskUsagePercent,
                            rx = s.Latest.NetRxKBps,
                            tx = s.Latest.NetTxKBps,
                            load1 = s.Latest.Load1m,
                            load5 = s.Latest.Load5m,
                            load15 = s.Latest.Load15m,
                            memUsed = s.Latest.MemoryUsedBytes,
                            memTotal = s.Latest.MemoryTotalBytes,
                            uptime = s.Latest.UptimeDisplay
                        },
                        history = s.History.Select(h => new
                        {
                            t = h.TimestampUtc.ToLocalTime().ToString("HH:mm:ss"),
                            cpu = h.CpuUsagePercent,
                            ram = h.RamUsagePercent,
                            rx = h.NetRxKBps,
                            tx = h.NetTxKBps
                        }).ToArray()
                    }).ToArray()
                };

                _webView.CoreWebView2.PostWebMessageAsJson(JsonSerializer.Serialize(payload));
            }
            catch
            {
            }
        }

        private void OnThemeChanged(object? sender, EventArgs e)
        {
            if (IsDisposed) return;
            ModernPalette p = ModernTheme.Palette;
            BackColor = p.WindowBg;
            ForeColor = p.TextPrimary;
            if (!_webViewFailed)
            {
                try { _webView.DefaultBackgroundColor = p.WindowBg; } catch { }
                PushSnapshotUpdate(force: true);
            }
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                ModernTheme.ThemeChanged -= OnThemeChanged;
            }
            base.Dispose(disposing);
        }
    }
}
