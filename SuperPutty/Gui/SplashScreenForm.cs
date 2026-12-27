#nullable enable
/*
 * Copyright (c) 2026 Bipul Jaishwal (SuperPutty Pro)
 * Licensed under the MIT License (see License.txt).
 */

using System;
using System.Drawing;
using System.Windows.Forms;

namespace SuperPutty.Gui
{
    /// <summary>
    /// Sleek, borderless, theme-matched loading screen shown while SuperPutty Pro restores
    /// saved layouts and attaches terminal sessions invisibly behind it, eliminating startup flicker.
    /// </summary>
    public sealed class SplashScreenForm : Form
    {
        private readonly Label _statusLabel;
        private readonly ProgressBar _progressBar;

        public SplashScreenForm()
        {
            ModernPalette p = ModernTheme.Palette;

            this.FormBorderStyle = FormBorderStyle.None;
            this.StartPosition = FormStartPosition.CenterScreen;
            this.ShowInTaskbar = false;
            this.ClientSize = new Size(420, 178);
            this.BackColor = p.SurfaceBg;
            this.ForeColor = p.TextPrimary;
            this.DoubleBuffered = true;

            var borderPanel = new Panel
            {
                Dock = DockStyle.Fill,
                BackColor = p.SurfaceBg,
                Padding = new Padding(24, 22, 24, 20)
            };
            borderPanel.Paint += (s, e) =>
            {
                using var pen = new Pen(p.Border, 1f);
                e.Graphics.DrawRectangle(pen, 0, 0, borderPanel.Width - 1, borderPanel.Height - 1);
            };

            var logo = new PictureBox
            {
                Image = ModernIcons.CreateAppLogo(96),
                SizeMode = PictureBoxSizeMode.Zoom,
                Size = new Size(52, 52),
                Location = new Point(24, 26),
                BackColor = Color.Transparent
            };

            var title = new Label
            {
                Text = "SuperPutty Pro",
                Font = new Font("Segoe UI", 16F, FontStyle.Bold),
                ForeColor = p.TextPrimary,
                AutoSize = true,
                Location = new Point(92, 22)
            };

            var version = new Label
            {
                Text = $"Version {SuperPuTTY.Version}  •  Restoring Workspace",
                Font = new Font("Segoe UI", 9F, FontStyle.Regular),
                ForeColor = p.TextSecondary,
                AutoSize = true,
                Location = new Point(94, 54)
            };

            _statusLabel = new Label
            {
                Text = "Loading saved sessions & layouts...",
                Font = new Font("Segoe UI", 8.75F, FontStyle.Regular),
                ForeColor = p.TextMuted,
                Location = new Point(24, 108),
                Size = new Size(372, 22),
                AutoEllipsis = true
            };

            _progressBar = new ProgressBar
            {
                Style = ProgressBarStyle.Marquee,
                MarqueeAnimationSpeed = 24,
                Location = new Point(24, 136),
                Size = new Size(372, 8)
            };

            borderPanel.Controls.Add(logo);
            borderPanel.Controls.Add(title);
            borderPanel.Controls.Add(version);
            borderPanel.Controls.Add(_statusLabel);
            borderPanel.Controls.Add(_progressBar);
            this.Controls.Add(borderPanel);
        }

        public void SetStatus(string text)
        {
            if (IsDisposed) return;
            _statusLabel.Text = text ?? string.Empty;
            _statusLabel.Refresh();
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            ModernTheme.ApplyDwmWindowStyle(this, ModernTheme.Palette.IsDark);
        }
    }
}
