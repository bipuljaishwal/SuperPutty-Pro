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
    /// Full-page tabbed Server Dashboard (Document Tab) powered by a 100% offline, GPU-accelerated
    /// WebView2 HTML5 + SVG + HiDPI Canvas observability view (radial arc gauges, smooth Bezier
    /// area charts with interactive hover crosshairs, KPI strip, and responsive grid).
    /// Falls back cleanly to a native message if WebView2 Runtime is missing.
    /// </summary>
    public sealed class ServerDashboardPanel : ToolWindowDocument
    {
        private readonly WebView2 _webView;
        private readonly Label _fallbackLabel;
        private bool _webViewReady;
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
                await _webView.EnsureCoreWebView2Async(env);
                if (IsDisposed) return;

                CoreWebView2Settings settings = _webView.CoreWebView2.Settings;
                settings.AreDevToolsEnabled = false;
                settings.IsStatusBarEnabled = false;
                settings.AreDefaultContextMenusEnabled = false;
                settings.IsZoomControlEnabled = false;

                // Strictly offline — cancel any navigation away from our embedded dashboard.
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
            catch (WebView2RuntimeNotFoundException)
            {
                if (!IsDisposed)
                {
                    _webView.Visible = false;
                    _fallbackLabel.Visible = true;
                }
            }
            catch
            {
                if (!IsDisposed)
                {
                    _webView.Visible = false;
                    _fallbackLabel.Visible = true;
                }
            }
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
                        PushSnapshotUpdate();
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
                            if (secs == 5 || secs == 10 || secs == 30)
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
                // Ignore malformed WebView IPC payloads.
            }
        }

        private void DispatchAction(string serverKey, string? action)
        {
            switch (action)
            {
                case "sftp":
                    OpenSftpRequested?.Invoke(this, serverKey);
                    break;
                case "tunnel":
                    OpenTunnelRequested?.Invoke(this, serverKey);
                    break;
                case "reconnect":
                    ReconnectRequested?.Invoke(this, serverKey);
                    break;
                default:
                    FocusServerRequested?.Invoke(this, serverKey);
                    break;
            }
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
            PushSnapshotUpdate();
        }

        private void PushSnapshotUpdate()
        {
            if (!_webViewReady || IsDisposed || _webView.CoreWebView2 == null) return;

            try
            {
                ModernPalette p = ModernTheme.Palette;
                var payload = new
                {
                    type = "update",
                    paused = IsPaused,
                    intervalSeconds = PollingIntervalSeconds,
                    theme = new
                    {
                        isDark = p.IsDark,
                        bg = ColorTranslator.ToHtml(p.WindowBg),
                        surface = ColorTranslator.ToHtml(p.SurfaceBg),
                        surfaceAlt = ColorTranslator.ToHtml(p.SurfaceAltBg),
                        hover = ColorTranslator.ToHtml(p.HoverBg),
                        border = p.IsDark ? "rgba(148,163,184,0.16)" : "rgba(15,23,42,0.11)",
                        text = ColorTranslator.ToHtml(p.TextPrimary),
                        textSecondary = ColorTranslator.ToHtml(p.TextSecondary),
                        muted = ColorTranslator.ToHtml(p.TextMuted),
                        accent = ColorTranslator.ToHtml(p.Accent)
                    },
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

                string json = JsonSerializer.Serialize(payload);
                _webView.CoreWebView2.PostWebMessageAsJson(json);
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
            _webView.DefaultBackgroundColor = p.WindowBg;
            PushSnapshotUpdate();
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
