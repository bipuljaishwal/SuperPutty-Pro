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
            this.HandleCreated += (s, e) => ModernTheme.ApplyDwmWindowStyle(this, ModernTheme.Palette.IsDark);
            ModernPalette p = ModernTheme.Palette;

            this.Text = "About " + AssemblyTitle;
            this.FormBorderStyle = FormBorderStyle.Sizable;
            this.MaximizeBox = false;
            this.MinimizeBox = false;
            this.ClientSize = new Size(680, 520);
            this.MinimumSize = new Size(580, 440);
            this.Padding = new Padding(0);

            // Re-layout cleanly using TableLayoutPanel + pinned footer so ZERO text ever clips
            // and resizing stays smooth at 100%, 125%, 150%, and 200% DPI.
            var headerPanel = new Panel
            {
                Dock = DockStyle.Top,
                Height = 122,
                BackColor = p.IsDark ? Color.FromArgb(24, 34, 52) : Color.FromArgb(238, 244, 252),
                Padding = new Padding(22, 18, 22, 14)
            };

            // Modern crisp vector logo
            this.logoPictureBox.SizeMode = PictureBoxSizeMode.Zoom;
            this.logoPictureBox.Size = new Size(76, 76);
            this.logoPictureBox.Location = new Point(22, 22);
            this.logoPictureBox.BackColor = Color.Transparent;
            this.logoPictureBox.Image = ModernIcons.CreateAppLogo(152);

            int headerX = 118;
            this.labelProductName.Text = AssemblyProduct;
            this.labelProductName.AutoSize = true;
            this.labelProductName.Font = new Font("Segoe UI", 17F, FontStyle.Bold);
            this.labelProductName.Location = new Point(headerX, 14);
            this.labelProductName.ForeColor = p.TextPrimary;
            this.labelProductName.BackColor = Color.Transparent;

            var lblVerPill = new Label
            {
                Text = $"v{AssemblyVersion}  ·  Modern Windows Terminal Edition",
                AutoSize = true,
                Font = new Font("Segoe UI", 8.75F, FontStyle.Bold),
                ForeColor = p.Accent,
                BackColor = Color.Transparent,
                Location = new Point(headerX + 2, 48)
            };
            this.labelVersion.Visible = false;

            this.labelCopyright.Text = AssemblyCopyright;
            this.labelCopyright.AutoSize = true;
            this.labelCopyright.Font = new Font("Segoe UI", 8.5F, FontStyle.Regular);
            this.labelCopyright.Location = new Point(headerX + 2, 70);
            this.labelCopyright.ForeColor = p.TextSecondary;
            this.labelCopyright.BackColor = Color.Transparent;

            this.linkLabelCompany.Text = "SuperPutty Pro on GitHub  (MIT License)";
            this.linkLabelCompany.Tag = ProRepoUrl;
            this.linkLabelCompany.AutoSize = true;
            this.linkLabelCompany.Font = new Font("Segoe UI", 8.75F, FontStyle.Regular);
            this.linkLabelCompany.Location = new Point(headerX + 2, 90);
            this.linkLabelCompany.LinkColor = p.Accent;
            this.linkLabelCompany.ActiveLinkColor = p.AccentHover;
            this.linkLabelCompany.BackColor = Color.Transparent;
            this.linkLabelCompany2.Visible = false;

            headerPanel.Controls.Add(this.logoPictureBox);
            headerPanel.Controls.Add(this.labelProductName);
            headerPanel.Controls.Add(lblVerPill);
            headerPanel.Controls.Add(this.labelCopyright);
            headerPanel.Controls.Add(this.linkLabelCompany);

            var bodyPanel = new Panel
            {
                Dock = DockStyle.Fill,
                Padding = new Padding(20, 14, 20, 12),
                BackColor = p.WindowBg
            };

            // Spacious, non-clipping owner-drawn modern TabControl
            this.tabControl1.Dock = DockStyle.Fill;
            this.tabControl1.SizeMode = TabSizeMode.Fixed;
            this.tabControl1.ItemSize = new Size(156, 34);
            this.tabControl1.Padding = new Point(12, 6);
            this.tabControl1.DrawMode = TabDrawMode.OwnerDrawFixed;
            this.tabControl1.DrawItem += TabControl1_DrawItem;
            bool updatingTabWidths = false;
            void UpdateTabWidths()
            {
                if (updatingTabWidths || this.IsDisposed || this.tabControl1.IsDisposed || this.tabControl1.TabCount == 0) return;
                updatingTabWidths = true;
                try
                {
                    int w = Math.Max(90, (this.tabControl1.Width - 12) / this.tabControl1.TabCount);
                    if (this.tabControl1.ItemSize.Width != w || this.tabControl1.ItemSize.Height != 34)
                    {
                        this.tabControl1.ItemSize = new Size(w, 34);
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

            this.textBox1.Dock = DockStyle.Fill;
            this.textBox1.BackColor = p.SurfaceBg;
            this.textBox1.ForeColor = p.TextPrimary;
            this.textBox1.BorderStyle = BorderStyle.None;
            this.textBox1.ScrollBars = ScrollBars.Vertical;
            this.textBox1.ReadOnly = true;
            this.textBox1.Font = new Font("Segoe UI", 9.25F);
            this.textBox1.Text =
                "SuperPutty Pro is a modern tabbed SSH, ConPTY, Telnet, SCP, SFTP, and RDP session manager for Windows.\r\n\r\n" +
                "Highlights:\r\n" +
                "  • Built on .NET 10 (x64 & ARM64) with PerMonitorV2 High-DPI support\r\n" +
                "  • Crash Recovery journal & Windows Restart Manager (--recover)\r\n" +
                "  • Broadcast Command Bar (Ctrl+Shift+B) with per-tab dots & DEV/STAGING/PROD guards\r\n" +
                "  • Saved Snippets, {{variable}} templates & 2-character autocomplete\r\n" +
                "  • Command Palette (Ctrl+K) for sessions, #tags, open tabs, snippets & tools\r\n" +
                "  • Native Windows ConPTY tabs (OpenSSH, PowerShell 7, WSL2, Git Bash)\r\n" +
                "  • Encrypted Credential Vault (AES-256-GCM + Argon2id + Windows Hello + .ppk/.pem keys)\r\n" +
                "  • Multi-tab FileZilla-style SFTP Browser with transfer queue, chmod & SHA-256\r\n" +
                "  • Dynamic Inventory (Docker, Kubernetes, Tailscale, AWS SSM, Azure VMs)\r\n" +
                "  • SSH Tunnel Manager (-L / -R / -D), Remote Telemetry & opt-in AI Helper\r\n" +
                "  • System, Soft Light, Modern Dark & Slate Blue themes (View → Theme)\r\n" +
                "  • SHA-256 verified HTTPS updates & modern installer (SuperPuttySetup)";

            this.textBox2.Dock = DockStyle.Fill;
            this.textBox2.BackColor = p.SurfaceBg;
            this.textBox2.ForeColor = p.TextPrimary;
            this.textBox2.BorderStyle = BorderStyle.None;
            this.textBox2.ScrollBars = ScrollBars.Vertical;
            this.textBox2.ReadOnly = true;
            this.textBox2.Font = new Font("Consolas", 8.5F);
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
            this.textBoxSupportText.Font = new Font("Consolas", 8.5F);
            this.textBoxSupportText.Text = BuildDiagnosticsText();

            foreach (TabPage page in this.tabControl1.TabPages)
            {
                page.BackColor = p.SurfaceBg;
                page.Padding = new Padding(14);
            }
            bodyPanel.Controls.Add(this.tabControl1);

            // Pinned footer bar (Copy Diagnostics + Close)
            var footer = new Panel
            {
                Dock = DockStyle.Bottom,
                Height = 52,
                Padding = new Padding(20, 10, 20, 10),
                BackColor = p.ChromeBg
            };
            var divider = new Panel { Dock = DockStyle.Top, Height = 1, BackColor = p.BorderSoft };

            var btnCopyDiag = new Button
            {
                Text = "Copy Diagnostics",
                AutoSize = true,
                MinimumSize = new Size(124, 32),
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
                }
                catch { }
            };

            this.okButton.Text = "Close";
            this.okButton.Tag = "primary";
            this.okButton.Size = new Size(92, 32);
            this.okButton.Dock = DockStyle.Right;
            this.okButton.Anchor = AnchorStyles.None;
            this.okButton.BackColor = p.Accent;
            this.okButton.ForeColor = p.AccentText;
            this.okButton.FlatStyle = FlatStyle.Flat;
            this.okButton.FlatAppearance.BorderSize = 0;
            this.okButton.FlatAppearance.MouseOverBackColor = p.AccentHover;
            this.okButton.Cursor = Cursors.Hand;

            footer.Controls.Add(this.okButton);
            footer.Controls.Add(btnCopyDiag);

            this.Controls.Clear();
            this.Controls.Add(bodyPanel);
            this.Controls.Add(divider);
            this.Controls.Add(footer);
            this.Controls.Add(headerPanel);
            this.AcceptButton = this.okButton;
            this.CancelButton = this.okButton;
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
