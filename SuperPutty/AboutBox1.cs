/*
 * Copyright (c) 2009 - 2023 Jim Radford
 * Copyright (c) 2026 Bipul Jaishwal
 * Licensed under the MIT License (see License.txt).
 */

using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Reflection;
using System.Text;
using System.Windows.Forms;
using SuperPutty.Gui;

namespace SuperPutty
{
    partial class AboutBox1 : Form
    {
        private const string ProRepoUrl = "https://github.com/bipuljaishwal/SuperPutty-Pro";

        public AboutBox1()
        {
            InitializeComponent();
            ModernTheme.ApplyTheme(this);
            ModernTheme.ApplyDwmWindowStyle(this, ModernTheme.Palette.IsDark);
            ModernPalette p = ModernTheme.Palette;

            this.Text = "About " + AssemblyProduct;
            this.FormBorderStyle = FormBorderStyle.Sizable;
            this.MaximizeBox = false;
            this.MinimizeBox = false;
            this.ShowInTaskbar = false;
            this.AutoScaleMode = AutoScaleMode.Dpi;
            this.ClientSize = new Size(800, 610);
            this.MinimumSize = new Size(700, 520);
            this.Padding = new Padding(0);
            this.Font = new Font("Segoe UI", 9F);

            var headerPanel = new Panel
            {
                Dock = DockStyle.Top,
                Height = 164,
                BackColor = p.IsDark ? Color.FromArgb(24, 34, 52) : Color.FromArgb(238, 244, 252),
                Padding = Padding.Empty
            };
            headerPanel.Paint += (s, e) =>
            {
                using var gradient = new System.Drawing.Drawing2D.LinearGradientBrush(
                    headerPanel.ClientRectangle,
                    Color.FromArgb(18, 27, 40),
                    p.IsDark ? Color.FromArgb(27, 62, 96) : Color.FromArgb(32, 78, 126),
                    System.Drawing.Drawing2D.LinearGradientMode.Horizontal);
                e.Graphics.FillRectangle(gradient, headerPanel.ClientRectangle);
                using var line = new Pen(Color.FromArgb(96, 255, 255, 255));
                e.Graphics.DrawLine(line, 0, headerPanel.Height - 1, headerPanel.Width, headerPanel.Height - 1);
            };

            this.logoPictureBox.SizeMode = PictureBoxSizeMode.Zoom;
            this.logoPictureBox.Size = new Size(98, 98);
            this.logoPictureBox.Location = new Point(28, 28);
            this.logoPictureBox.BackColor = Color.Transparent;
            this.logoPictureBox.Image = ModernIcons.CreateAppLogo(196);

            int headerX = 148;
            this.labelProductName.Text = AssemblyProduct;
            this.labelProductName.AutoSize = true;
            this.labelProductName.Font = new Font("Segoe UI", 22F, FontStyle.Bold);
            this.labelProductName.Location = new Point(headerX, 22);
            this.labelProductName.ForeColor = Color.White;
            this.labelProductName.BackColor = Color.Transparent;

            var tagline = new Label
            {
                Text = "A premium Windows workspace for SSH, ConPTY, SFTP, RDP and modern infrastructure.",
                AutoSize = true,
                Font = new Font("Segoe UI", 9.5F),
                ForeColor = Color.FromArgb(211, 225, 242),
                BackColor = Color.Transparent,
                Location = new Point(headerX + 2, 66)
            };
            this.labelVersion.Visible = false;

            this.labelCopyright.Text = AssemblyCopyright;
            this.labelCopyright.AutoSize = true;
            this.labelCopyright.Font = new Font("Segoe UI", 8.5F, FontStyle.Regular);
            this.labelCopyright.Location = new Point(headerX + 2, 137);
            this.labelCopyright.ForeColor = Color.FromArgb(161, 182, 207);
            this.labelCopyright.BackColor = Color.Transparent;

            this.linkLabelCompany.Text = "Open source on GitHub";
            this.linkLabelCompany.Tag = ProRepoUrl;
            this.linkLabelCompany.AutoSize = true;
            this.linkLabelCompany.Font = new Font("Segoe UI", 8.75F, FontStyle.Underline);
            this.linkLabelCompany.Location = new Point(550, 137);
            this.linkLabelCompany.LinkColor = Color.FromArgb(133, 198, 255);
            this.linkLabelCompany.ActiveLinkColor = Color.White;
            this.linkLabelCompany.VisitedLinkColor = Color.FromArgb(133, 198, 255);
            this.linkLabelCompany.BackColor = Color.Transparent;
            this.linkLabelCompany2.Visible = false;

            var versionBadge = CreateHeroBadge(
                $"v{AssemblyVersion}",
                Color.FromArgb(38, 112, 183),
                new Point(headerX + 2, 94));
            var architectureBadge = CreateHeroBadge(
                Environment.Is64BitProcess ? "64-bit native" : "32-bit native",
                Color.FromArgb(34, 148, 104),
                new Point(headerX + 108, 94));
            var assuranceBadge = CreateHeroBadge(
                "SHA-256 updates",
                Color.FromArgb(101, 91, 179),
                new Point(headerX + 230, 94));

            headerPanel.Controls.Add(this.logoPictureBox);
            headerPanel.Controls.Add(this.labelProductName);
            headerPanel.Controls.Add(tagline);
            headerPanel.Controls.Add(this.labelCopyright);
            headerPanel.Controls.Add(this.linkLabelCompany);
            headerPanel.Controls.Add(versionBadge);
            headerPanel.Controls.Add(architectureBadge);
            headerPanel.Controls.Add(assuranceBadge);

            var bodyPanel = new Panel
            {
                Dock = DockStyle.Fill,
                Padding = new Padding(18, 14, 18, 12),
                BackColor = p.WindowBg
            };

            this.tabControl1.Dock = DockStyle.Fill;
            this.tabControl1.SizeMode = TabSizeMode.Fixed;
            this.tabControl1.ItemSize = new Size(150, 38);
            this.tabControl1.Padding = new Point(14, 8);
            this.tabControl1.DrawMode = TabDrawMode.OwnerDrawFixed;
            this.tabControl1.DrawItem += TabControl1_DrawItem;
            this.tabControl1.BackColor = p.WindowBg;
            this.tabControl1.ForeColor = p.TextPrimary;
            bool updatingTabWidths = false;
            void UpdateTabWidths()
            {
                if (updatingTabWidths || this.IsDisposed || this.tabControl1.IsDisposed || this.tabControl1.TabCount == 0) return;
                updatingTabWidths = true;
                try
                {
                    int w = Math.Max(90, (this.tabControl1.Width - 12) / this.tabControl1.TabCount);
                    if (this.tabControl1.ItemSize.Width != w || this.tabControl1.ItemSize.Height != 38)
                    {
                        this.tabControl1.ItemSize = new Size(w, 38);
                    }
                }
                finally
                {
                    updatingTabWidths = false;
                }
            }
            this.Shown += (s, e) => UpdateTabWidths();
            this.Resize += (s, e) => UpdateTabWidths();

            this.tabPage1.Text = "About";
            this.tabPage2.Text = "License";
            this.tabPage3.Text = "Acknowledgements";
            this.tabPage4.Text = "Diagnostics";

            BuildAboutContent(tabPage1, p);

            this.textBox2.Dock = DockStyle.Fill;
            this.textBox2.BackColor = p.SurfaceBg;
            this.textBox2.ForeColor = p.TextPrimary;
            this.textBox2.BorderStyle = BorderStyle.None;
            this.textBox2.ScrollBars = ScrollBars.Vertical;
            this.textBox2.ReadOnly = true;
            this.textBox2.Font = new Font("Consolas", 8.75F);
            this.textBox2.Text = LoadLicenseText();

            this.richTextBox1.Dock = DockStyle.Fill;
            this.richTextBox1.BackColor = p.SurfaceBg;
            this.richTextBox1.ForeColor = p.TextPrimary;
            this.richTextBox1.BorderStyle = BorderStyle.None;
            this.richTextBox1.ReadOnly = true;
            this.richTextBox1.Font = new Font("Segoe UI", 9F);
            this.richTextBox1.Text =
                "Third-party open-source components (see License tab for MIT license notice):\r\n\r\n" +
                "• PuTTY — Simon Tatham (MIT License)\r\n" +
                "• DockPanel Suite — Weifen Luo & contributors (MIT License)\r\n" +
                "• SSH.NET (Renci.SshNet) — MIT License\r\n" +
                "• Apache log4net — Apache License 2.0\r\n" +
                "• Konscious.Security.Cryptography.Argon2 — MIT License\r\n" +
                "• Microsoft Edge WebView2 SDK — BSD-style License";

            this.textBoxSupportText.Dock = DockStyle.Fill;
            this.textBoxSupportText.BackColor = p.SurfaceBg;
            this.textBoxSupportText.ForeColor = p.TextPrimary;
            this.textBoxSupportText.BorderStyle = BorderStyle.None;
            this.textBoxSupportText.ScrollBars = ScrollBars.Vertical;
            this.textBoxSupportText.ReadOnly = true;
            this.textBoxSupportText.Font = new Font("Consolas", 8.6F);
            this.textBoxSupportText.Text = BuildDiagnosticsText();

            foreach (TabPage page in this.tabControl1.TabPages)
            {
                page.BackColor = p.SurfaceBg;
                page.ForeColor = p.TextPrimary;
                page.Padding = new Padding(12);
            }
            bodyPanel.Controls.Add(this.tabControl1);

            var footer = new Panel
            {
                Dock = DockStyle.Bottom,
                Height = 62,
                Padding = new Padding(18, 13, 18, 13),
                BackColor = p.ChromeBg
            };
            var divider = new Panel { Dock = DockStyle.Bottom, Height = 1, BackColor = p.BorderSoft };

            var btnGitHub = new Button
            {
                Text = "GitHub",
                Size = new Size(94, 34),
                Dock = DockStyle.Left,
                Margin = new Padding(0, 0, 8, 0),
                FlatStyle = FlatStyle.Flat,
                BackColor = p.SurfaceBg,
                ForeColor = p.TextPrimary,
                Cursor = Cursors.Hand
            };
            btnGitHub.FlatAppearance.BorderColor = p.Border;
            btnGitHub.FlatAppearance.MouseOverBackColor = p.HoverBg;
            btnGitHub.Click += (s, e) => OpenUrlSafely(ProRepoUrl);
            var btnCopyDiag = new Button
            {
                Text = "Copy Diagnostics",
                Size = new Size(138, 34),
                Dock = DockStyle.Left,
                FlatStyle = FlatStyle.Flat,
                BackColor = p.SurfaceBg,
                ForeColor = p.TextPrimary,
                Cursor = Cursors.Hand
            };
            btnCopyDiag.FlatAppearance.BorderColor = p.Border;
            btnCopyDiag.FlatAppearance.MouseOverBackColor = p.HoverBg;
            btnCopyDiag.Click += (s, e) =>
            {
                try
                {
                    Clipboard.SetText(this.textBoxSupportText.Text);
                    btnCopyDiag.Text = "Copied ✓";
                    var reset = new Timer { Interval = 1600 };
                    reset.Tick += (timerSender, timerArgs) =>
                    {
                        reset.Stop();
                        reset.Dispose();
                        if (!btnCopyDiag.IsDisposed) btnCopyDiag.Text = "Copy Diagnostics";
                    };
                    reset.Start();
                }
                catch (System.Runtime.InteropServices.ExternalException ex)
                {
                    MessageBox.Show(
                        this,
                        "Diagnostics could not be copied to the clipboard.\n\n" + ex.Message,
                        "Copy Diagnostics",
                        MessageBoxButtons.OK,
                        MessageBoxIcon.Warning);
                }
            };

            this.okButton.Text = "Close";
            this.okButton.Tag = "primary";
            this.okButton.Size = new Size(96, 34);
            this.okButton.Dock = DockStyle.Right;
            this.okButton.BackColor = p.Accent;
            this.okButton.ForeColor = p.AccentText;
            this.okButton.FlatStyle = FlatStyle.Flat;
            this.okButton.FlatAppearance.BorderSize = 0;
            this.okButton.FlatAppearance.MouseOverBackColor = p.AccentHover;
            this.okButton.Cursor = Cursors.Hand;

            footer.Controls.Add(this.okButton);
            footer.Controls.Add(btnCopyDiag);
            footer.Controls.Add(btnGitHub);

            this.Controls.Clear();
            this.Controls.Add(bodyPanel);
            this.Controls.Add(divider);
            this.Controls.Add(footer);
            this.Controls.Add(headerPanel);
            this.AcceptButton = this.okButton;
            this.CancelButton = this.okButton;
            ModernTheme.EnsureDialogFitsScreen(this);
            ModernTheme.FadeInWindow(this, 120);
        }

        private static Label CreateHeroBadge(string text, Color accent, Point location)
        {
            return new Label
            {
                Text = text,
                AutoSize = true,
                Font = new Font("Segoe UI", 8F, FontStyle.Bold),
                ForeColor = Color.White,
                BackColor = accent,
                Padding = new Padding(9, 5, 9, 5),
                Location = location,
                TextAlign = ContentAlignment.MiddleCenter
            };
        }

        private static void BuildAboutContent(TabPage page, ModernPalette p)
        {
            page.Controls.Clear();

            var scroller = new Panel
            {
                Dock = DockStyle.Fill,
                AutoScroll = true,
                Padding = new Padding(2),
                BackColor = p.SurfaceBg
            };
            var stack = new TableLayoutPanel
            {
                Dock = DockStyle.Top,
                AutoSize = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink,
                ColumnCount = 1,
                Margin = Padding.Empty
            };
            stack.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));

            var intro = CreateAboutCard(
                p,
                p.Accent,
                "One workspace. Every remote connection.",
                "SuperPutty Pro brings PuTTY, native ConPTY shells, SFTP, RDP, snippets and infrastructure tools into one high-DPI Windows workspace. Saved sessions and layouts remain compatible with the classic SuperPuTTY workflow.");
            AddAboutCard(stack, intro);

            var featureGrid = new TableLayoutPanel
            {
                Dock = DockStyle.Top,
                AutoSize = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink,
                ColumnCount = 2,
                Margin = Padding.Empty
            };
            featureGrid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50F));
            featureGrid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50F));
            featureGrid.Controls.Add(CreateAboutCard(
                p,
                Color.FromArgb(37, 131, 255),
                "Modern terminal shell",
                "Clean tab bar, PerMonitorV2 scaling, System/Light/Dark/Slate themes, Command Palette, crash recovery and native OpenSSH, PowerShell, WSL and PuTTY sessions."), 0, 0);
            featureGrid.Controls.Add(CreateAboutCard(
                p,
                Color.FromArgb(35, 174, 111),
                "Secure by default",
                "AES-256-GCM credential vault, Argon2id protection, Windows Hello unlock, secret redaction and HTTPS updates verified against SHA-256 release checksums."), 1, 0);
            featureGrid.Controls.Add(CreateAboutCard(
                p,
                Color.FromArgb(242, 154, 48),
                "Productive operations",
                "Broadcast with DEV/STAGING/PROD guards, saved snippets, variables, autocomplete, SSH tunnels, server telemetry, dynamic inventory and activity history."), 0, 1);
            featureGrid.Controls.Add(CreateAboutCard(
                p,
                Color.FromArgb(134, 93, 214),
                "Reliable file transfer",
                "Multi-tab dual-pane SFTP with queue progress, drag and drop, remote editing, chmod, symlink handling and SHA-256 integrity checks."), 1, 1);

            stack.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            stack.Controls.Add(featureGrid);
            scroller.Controls.Add(stack);
            page.Controls.Add(scroller);
        }

        private static Panel CreateAboutCard(ModernPalette p, Color accent, string title, string text)
        {
            var card = new Panel
            {
                Dock = DockStyle.Top,
                AutoSize = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink,
                MinimumSize = new Size(0, 94),
                Margin = new Padding(0, 0, 8, 10),
                Padding = new Padding(14, 11, 13, 11),
                BackColor = p.SurfaceAltBg
            };
            var accentBar = new Panel
            {
                Dock = DockStyle.Left,
                Width = 4,
                BackColor = accent,
                Margin = Padding.Empty
            };
            var titleLabel = new Label
            {
                Text = title,
                Dock = DockStyle.Top,
                AutoSize = true,
                Font = new Font("Segoe UI", 9.75F, FontStyle.Bold),
                ForeColor = p.TextPrimary,
                Padding = new Padding(0, 0, 0, 5)
            };
            var textLabel = new Label
            {
                Text = text,
                Dock = DockStyle.Top,
                AutoSize = true,
                MaximumSize = new Size(330, 0),
                Font = new Font("Segoe UI", 8.75F),
                ForeColor = p.TextSecondary
            };
            card.Controls.Add(textLabel);
            card.Controls.Add(titleLabel);
            card.Controls.Add(accentBar);
            return card;
        }

        private static void AddAboutCard(TableLayoutPanel stack, Panel card)
        {
            stack.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            stack.Controls.Add(card);
        }

        private void TabControl1_DrawItem(object sender, DrawItemEventArgs e)
        {
            TabControl tc = (TabControl)sender;
            ModernPalette p = ModernTheme.Palette;
            bool selected = (e.Index == tc.SelectedIndex);
            Rectangle bounds = tc.GetTabRect(e.Index);

            using (SolidBrush bg = new SolidBrush(selected ? p.SurfaceBg : p.SurfaceAltBg))
            {
                e.Graphics.FillRectangle(bg, bounds);
            }

            if (selected)
            {
                using (SolidBrush accentBar = new SolidBrush(p.Accent))
                {
                    e.Graphics.FillRectangle(accentBar, bounds.X, bounds.Bottom - 3, bounds.Width, 3);
                }
            }

            string text = tc.TabPages[e.Index].Text;
            TextFormatFlags flags = TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine;
            using (Font tabFont = selected ? new Font("Segoe UI", 9F, FontStyle.Bold) : new Font("Segoe UI", 9F, FontStyle.Regular))
            {
                TextRenderer.DrawText(e.Graphics, text, tabFont, bounds, selected ? p.TextPrimary : p.TextSecondary, flags);
            }
        }

        private static string LoadLicenseText()
        {
            try
            {
                string path = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "License.txt");
                if (File.Exists(path))
                {
                    return File.ReadAllText(path);
                }
            }
            catch { }

            return
                "MIT License\r\n\r\n" +
                "Copyright (c) 2009 - 2023 Jim Radford https://www.jimradford.com/\r\n" +
                "Copyright (c) 2026 Bipul Jaishwal (SuperPutty Pro modifications and modern installer)\r\n\r\n" +
                "Permission is hereby granted, free of charge, to any person obtaining a copy of this software\r\n" +
                "and associated documentation files (the \"Software\"), to deal in the Software without restriction,\r\n" +
                "including without limitation the rights to use, copy, modify, merge, publish, distribute,\r\n" +
                "sublicense, and/or sell copies of the Software, subject to the MIT License conditions.";
        }

        private string BuildDiagnosticsText()
        {
            StringBuilder sb = new StringBuilder();
            sb.AppendLine("SuperPutty Pro Version : " + SuperPuTTY.Version);
            sb.AppendLine("Active Theme           : " + ModernTheme.GetDisplayName(ModernTheme.CurrentMode));
            sb.AppendLine("Registry Key           : HKCU\\Software\\BJ\\SuperPuttyPro");
            sb.AppendLine("PuTTY Executable       : " + (string.IsNullOrEmpty(SuperPuTTY.Settings.PuttyExe) ? "(not configured)" : SuperPuTTY.Settings.PuttyExe));
            sb.AppendLine("PSCP Executable        : " + (string.IsNullOrEmpty(SuperPuTTY.Settings.PscpExe) ? "(not configured)" : SuperPuTTY.Settings.PscpExe));
            sb.AppendLine("Operating System       : " + Environment.OSVersion.VersionString + (Environment.Is64BitOperatingSystem ? " (64-bit)" : " (32-bit)"));
            sb.AppendLine(".NET Runtime           : " + System.Runtime.InteropServices.RuntimeInformation.FrameworkDescription);
            sb.AppendLine();
            sb.AppendLine("Loaded Assemblies:");
            foreach (Assembly a in AppDomain.CurrentDomain.GetAssemblies())
            {
                sb.AppendLine("  " + a.FullName);
            }
            return sb.ToString();
        }

        private static void OpenUrlSafely(string url)
        {
            if (string.IsNullOrWhiteSpace(url))
            {
                return;
            }
            try
            {
                Process.Start(new ProcessStartInfo(url) { UseShellExecute = true });
            }
            catch (Exception ex)
            {
                MessageBox.Show("Unable to open link:\n" + url + "\n\n" + ex.Message,
                    "Open Link Error", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
        }

        #region Assembly Attribute Accessors

        public string AssemblyTitle
        {
            get
            {
                object[] attributes = Assembly.GetExecutingAssembly().GetCustomAttributes(typeof(AssemblyTitleAttribute), false);
                if (attributes.Length > 0)
                {
                    AssemblyTitleAttribute titleAttribute = (AssemblyTitleAttribute)attributes[0];
                    if (titleAttribute.Title != "")
                    {
                        return titleAttribute.Title;
                    }
                }
                return Assembly.GetExecutingAssembly().GetName().Name ?? "SuperPutty Pro";
            }
        }

        public string AssemblyVersion { get { return Assembly.GetExecutingAssembly().GetName().Version.ToString(); } }

        public string AssemblyDescription
        {
            get
            {
                object[] attributes = Assembly.GetExecutingAssembly().GetCustomAttributes(typeof(AssemblyDescriptionAttribute), false);
                return attributes.Length == 0 ? "" : ((AssemblyDescriptionAttribute)attributes[0]).Description;
            }
        }

        public string AssemblyProduct
        {
            get
            {
                object[] attributes = Assembly.GetExecutingAssembly().GetCustomAttributes(typeof(AssemblyProductAttribute), false);
                return attributes.Length == 0 ? "" : ((AssemblyProductAttribute)attributes[0]).Product;
            }
        }

        public string AssemblyCopyright
        {
            get
            {
                object[] attributes = Assembly.GetExecutingAssembly().GetCustomAttributes(typeof(AssemblyCopyrightAttribute), false);
                return attributes.Length == 0 ? "" : ((AssemblyCopyrightAttribute)attributes[0]).Copyright;
            }
        }

        public string AssemblyCompany
        {
            get
            {
                object[] attributes = Assembly.GetExecutingAssembly().GetCustomAttributes(typeof(AssemblyCompanyAttribute), false);
                return attributes.Length == 0 ? "" : ((AssemblyCompanyAttribute)attributes[0]).Company;
            }
        }

        #endregion

        private void richTextBox1_LinkClicked(object sender, LinkClickedEventArgs e)
        {
            OpenUrlSafely(e.LinkText);
        }

        private void linkLabelCompany2_LinkClicked(object sender, LinkLabelLinkClickedEventArgs e)
        {
            LinkLabel link = (LinkLabel)sender;
            string url = (link.Tag as string) ?? link.Text;
            OpenUrlSafely(url);
        }
    }
}
