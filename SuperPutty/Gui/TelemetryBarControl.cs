/*
 * Copyright (c) 2009 - 2023 Jim Radford https://www.jimradford.com/
 * Copyright (c) 2026 Bipul Jaishwal (SuperPutty Pro)
 * Licensed under the MIT License (see License.txt).
 */

using System;
using System.Drawing;
using System.Windows.Forms;
using SuperPutty.Core.Models;

namespace SuperPutty.Gui
{
    /// <summary>
    /// Optional, toggleable bottom telemetry bar showing remote CPU, RAM, disk, and uptime.
    /// </summary>
    public sealed class TelemetryBarControl : Panel
    {
        private readonly Label _lblCpu;
        private readonly Label _lblRam;
        private readonly Label _lblDisk;
        private readonly Label _lblUptime;
        private readonly Label _lblSource;

        public TelemetryBarControl()
        {
            ModernPalette p = ModernTheme.Palette;

            this.Dock = DockStyle.Bottom;
            this.Height = 24;
            this.BackColor = p.StatusBg;
            this.Padding = new Padding(8, 0, 8, 0);

            var layout = new FlowLayoutPanel
            {
                Dock = DockStyle.Fill,
                FlowDirection = FlowDirection.LeftToRight,
                WrapContents = false,
                BackColor = p.StatusBg
            };

            _lblCpu = CreateMetricLabel("CPU: --", p);
            _lblRam = CreateMetricLabel("RAM: --", p);
            _lblDisk = CreateMetricLabel("Disk: --", p);
            _lblUptime = CreateMetricLabel("Uptime: --", p);
            _lblSource = new Label
            {
                Text = string.Empty,
                AutoSize = true,
                ForeColor = p.TextMuted,
                Font = new Font("Segoe UI", 8.0F, FontStyle.Italic),
                Margin = new Padding(14, 4, 4, 0)
            };

            layout.Controls.Add(_lblCpu);
            layout.Controls.Add(CreateSeparator(p));
            layout.Controls.Add(_lblRam);
            layout.Controls.Add(CreateSeparator(p));
            layout.Controls.Add(_lblDisk);
            layout.Controls.Add(CreateSeparator(p));
            layout.Controls.Add(_lblUptime);
            layout.Controls.Add(_lblSource);

            this.Controls.Add(layout);
        }

        public void UpdateSnapshot(TelemetrySnapshot? snapshot, double? trueCpuPercent = null)
        {
            if (this.IsDisposed) return;
            if (this.InvokeRequired)
            {
                this.BeginInvoke(new Action<TelemetrySnapshot?, double?>(UpdateSnapshot), snapshot, trueCpuPercent);
                return;
            }

            if (snapshot == null)
            {
                _lblCpu.Text = "CPU: --";
                _lblRam.Text = "RAM: --";
                _lblDisk.Text = "Disk: --";
                _lblUptime.Text = "Uptime: --";
                return;
            }

            double? load = snapshot.Load1m ?? snapshot.CpuPercent;
            if (trueCpuPercent.HasValue)
            {
                _lblCpu.Text = load.HasValue
                    ? $"CPU: {trueCpuPercent.Value:0.0}% (Load {load.Value:0.00})"
                    : $"CPU: {trueCpuPercent.Value:0.0}%";
            }
            else
            {
                _lblCpu.Text = load.HasValue
                    ? $"Load: {load.Value:0.00}"
                    : "CPU: --";
            }

            if (snapshot.MemoryUsedBytes.HasValue && snapshot.MemoryTotalBytes.HasValue && snapshot.MemoryTotalBytes.Value > 0)
            {
                double usedMb = snapshot.MemoryUsedBytes.Value / (1024.0 * 1024.0);
                double totalMb = snapshot.MemoryTotalBytes.Value / (1024.0 * 1024.0);
                double pct = snapshot.MemoryUsedBytes.Value * 100.0 / snapshot.MemoryTotalBytes.Value;
                _lblRam.Text = $"RAM: {usedMb:0}/{totalMb:0} MB ({pct:0}%)";
            }
            else
            {
                _lblRam.Text = "RAM: --";
            }

            _lblDisk.Text = snapshot.DiskUsedPercent.HasValue
                ? $"Disk (/): {snapshot.DiskUsedPercent.Value:0}%"
                : "Disk: --";

            _lblUptime.Text = !string.IsNullOrWhiteSpace(snapshot.UptimeDisplay)
                ? snapshot.UptimeDisplay
                : "Uptime: --";
        }

        public void SetSourceText(string text)
        {
            if (this.IsDisposed) return;
            if (this.InvokeRequired)
            {
                this.BeginInvoke(new Action<string>(SetSourceText), text);
                return;
            }
            _lblSource.Text = text ?? string.Empty;
        }

        private static Label CreateMetricLabel(string text, ModernPalette p)
        {
            return new Label
            {
                Text = text,
                AutoSize = true,
                ForeColor = p.StatusText,
                Font = new Font("Segoe UI", 8.25F),
                Margin = new Padding(4, 4, 4, 0)
            };
        }

        private static Label CreateSeparator(ModernPalette p)
        {
            return new Label
            {
                Text = "|",
                AutoSize = true,
                ForeColor = p.Border,
                Font = new Font("Segoe UI", 8.25F),
                Margin = new Padding(4, 4, 4, 0)
            };
        }
    }
}
