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
        private const string UpstreamRepoUrl = "https://github.com/jimradford/superputty";

        public AboutBox1()
        {
            InitializeComponent();
            ModernTheme.ApplyTheme(this);
            ModernPalette p = ModernTheme.Palette;

            this.Text = "About " + AssemblyTitle;
            this.ClientSize = new Size(640, 420);
            this.MinimumSize = new Size(640, 420);
            this.Padding = new Padding(20);

            // Modern crisp vector logo
            this.logoPictureBox.SizeMode = PictureBoxSizeMode.Zoom;
            this.logoPictureBox.Size = new Size(84, 84);
            this.logoPictureBox.Location = new Point(22, 22);
            this.logoPictureBox.Image = ModernIcons.CreateAppLogo(168);

            // Header typography & properly aligned links
            int headerX = 128;
            this.labelProductName.Text = AssemblyProduct;
            this.labelProductName.Font = new Font("Segoe UI", 16F, FontStyle.Bold);
            this.labelProductName.Location = new Point(headerX, 18);
            this.labelProductName.ForeColor = p.TextPrimary;

            this.labelVersion.Text = string.Format("Version {0}  •  Modern Windows Terminal Edition", AssemblyVersion);
            this.labelVersion.Font = new Font("Segoe UI", 9.5F, FontStyle.Regular);
            this.labelVersion.Location = new Point(headerX + 1, 50);
            this.labelVersion.ForeColor = p.TextSecondary;

            this.labelCopyright.Text = AssemblyCopyright;
            this.labelCopyright.Font = new Font("Segoe UI", 8.75F, FontStyle.Regular);
            this.labelCopyright.Location = new Point(headerX + 1, 72);
            this.labelCopyright.ForeColor = p.TextMuted;

            // Fixed clickable links (previously crashed because "Bipul Jaishwal" wasn't a URL!)
            this.linkLabelCompany.Text = "SuperPutty Pro Repository  (Bipul Jaishwal)";
            this.linkLabelCompany.Tag = ProRepoUrl;
            this.linkLabelCompany.Font = new Font("Segoe UI", 9F, FontStyle.Regular);
            this.linkLabelCompany.Location = new Point(headerX + 1, 94);
            this.linkLabelCompany.LinkColor = p.Accent;

            this.linkLabelCompany2.Text = "Original SuperPuTTY  (Jim Radford — Upstream)";
            this.linkLabelCompany2.Tag = UpstreamRepoUrl;
            this.linkLabelCompany2.Font = new Font("Segoe UI", 9F, FontStyle.Regular);
            this.linkLabelCompany2.Location = new Point(headerX + 1, 114);
            this.linkLabelCompany2.LinkColor = p.Accent;

            // Spacious, non-clipping owner-drawn modern TabControl
            this.tabControl1.Location = new Point(22, 148);
            this.tabControl1.Size = new Size(596, 210);
            this.tabControl1.Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right;
            this.tabControl1.SizeMode = TabSizeMode.Fixed;
            this.tabControl1.ItemSize = new Size(146, 32);
            this.tabControl1.Padding = new Point(12, 6);
            this.tabControl1.DrawMode = TabDrawMode.OwnerDrawFixed;
            this.tabControl1.DrawItem += TabControl1_DrawItem;

            this.tabPage1.Text = "About";
            this.tabPage2.Text = "License";
            this.tabPage3.Text = "Acknowledgements";
            this.tabPage4.Text = "Diagnostics";

            this.textBox1.Dock = DockStyle.Fill;
            this.textBox1.BackColor = p.SurfaceBg;
            this.textBox1.ForeColor = p.TextPrimary;
            this.textBox1.BorderStyle = BorderStyle.None;
            this.textBox1.Font = new Font("Segoe UI", 9.25F);
            this.textBox1.Text =
                "SuperPutty Pro is a modern tabbed SSH, Telnet, SCP, and RDP session manager for Windows.\r\n" +
                "Based on SuperPuTTY by Jim Radford (MIT License).\r\n\r\n" +
                "Highlights:\r\n" +
                "  • Built on .NET 10 (Windows) for x64 and ARM64\r\n" +
                "  • Windows Terminal-style tab bar with quick-launch menu & drag-to-reorder\r\n" +
                "  • Built-in Session Manager with instant search & one-click PuTTY session import\r\n" +
                "  • Bundled PuTTY binaries (auto-detected on first launch — zero manual setup)\r\n" +
                "  • Soft Light, Modern Dark, and Slate Blue themes (View → Theme)\r\n" +
                "  • Dynamic NVIDIA-style installer (SuperPuttySetup) & automated CI/CD releases\r\n" +
                "  • Registry settings stored cleanly under HKCU\\Software\\BJ\\SuperPuTTY";

            this.textBox2.Dock = DockStyle.Fill;
            this.textBox2.BackColor = p.SurfaceBg;
            this.textBox2.ForeColor = p.TextPrimary;
            this.textBox2.BorderStyle = BorderStyle.None;
            this.textBox2.Font = new Font("Consolas", 8.5F);
            this.textBox2.Text = LoadLicenseText();

            this.richTextBox1.Dock = DockStyle.Fill;
            this.richTextBox1.BackColor = p.SurfaceBg;
            this.richTextBox1.ForeColor = p.TextPrimary;
            this.richTextBox1.BorderStyle = BorderStyle.None;
            this.richTextBox1.Font = new Font("Segoe UI", 9F);
            this.richTextBox1.Text =
                "SuperPutty Pro builds upon outstanding open-source software:\r\n\r\n" +
                "• SuperPuTTY — Original author: Jim Radford (MIT License)\r\n" +
                "  " + UpstreamRepoUrl + "\r\n\r\n" +
                "• PuTTY — Simon Tatham (MIT License)\r\n" +
                "  https://www.chiark.greenend.org.uk/~sgtatham/putty/\r\n\r\n" +
                "• DockPanel Suite — Weifen Luo & contributors (MIT License)\r\n" +
                "• SSH.NET (Renci.SshNet) — MIT License\r\n" +
                "• Apache log4net — Apache License 2.0\r\n\r\n" +
                "Modified, rebranded, and modernized by Bipul Jaishwal (2026).";

            this.textBoxSupportText.Dock = DockStyle.Fill;
            this.textBoxSupportText.BackColor = p.SurfaceBg;
            this.textBoxSupportText.ForeColor = p.TextPrimary;
            this.textBoxSupportText.BorderStyle = BorderStyle.None;
            this.textBoxSupportText.ReadOnly = true;
            this.textBoxSupportText.Font = new Font("Consolas", 8.5F);
            this.textBoxSupportText.Text = BuildDiagnosticsText();

            foreach (TabPage page in this.tabControl1.TabPages)
            {
                page.BackColor = p.SurfaceBg;
                page.Padding = new Padding(12);
            }

            // Modern OK button bottom-right
            this.okButton.Text = "Close";
            this.okButton.Size = new Size(92, 32);
            this.okButton.Location = new Point(526, 372);
            this.okButton.Anchor = AnchorStyles.Bottom | AnchorStyles.Right;
            this.okButton.BackColor = p.Accent;
            this.okButton.ForeColor = p.AccentText;
            this.okButton.FlatStyle = FlatStyle.Flat;
            this.okButton.FlatAppearance.BorderSize = 0;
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
            Font tabFont = selected ? new Font("Segoe UI", 9F, FontStyle.Bold) : new Font("Segoe UI", 9F, FontStyle.Regular);
            TextRenderer.DrawText(e.Graphics, text, tabFont, bounds, selected ? p.TextPrimary : p.TextSecondary, flags);
            tabFont.Dispose();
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
                "sublicense, and/or sell copies of the Software, subject to the MIT License conditions.\r\n\r\n" +
                "Bundled PuTTY binaries are Copyright (c) 1997-2026 Simon Tatham (MIT License).";
        }

        private string BuildDiagnosticsText()
        {
            StringBuilder sb = new StringBuilder();
            sb.AppendLine("SuperPutty Pro Version : " + SuperPuTTY.Version);
            sb.AppendLine("Maintained By          : Bipul Jaishwal (2026)");
            sb.AppendLine("Original Author        : Jim Radford (MIT License)");
            sb.AppendLine("Active Theme           : " + ModernTheme.GetDisplayName(ModernTheme.CurrentMode));
            sb.AppendLine("Registry Key           : HKCU\\Software\\BJ\\SuperPuTTY");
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
