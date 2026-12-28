/*
 * Copyright (c) 2026 Bipul Jaishwal
 * Licensed under the MIT License (see License.txt).
 */

using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using Microsoft.Win32;
using WeifenLuo.WinFormsUI.Docking;

namespace SuperPutty.Gui
{
    public enum ModernThemeMode
    {
        SoftLight = 0,
        ModernDark = 1,
        SlateBlue = 2,
        System = 3
    }

    public sealed class ModernPalette
    {
        public ModernThemeMode Mode { get; set; }
        public bool IsDark { get; set; }
        public Color WindowBg { get; set; }
        public Color SurfaceBg { get; set; }
        public Color SurfaceAltBg { get; set; }
        public Color ChromeBg { get; set; }
        public Color InputBg { get; set; }
        public Color InputBorder { get; set; }
        public Color InputBorderHover { get; set; }
        public Color HoverBg { get; set; }
        public Color PressedBg { get; set; }
        public Color SelectedBg { get; set; }
        public Color Border { get; set; }
        public Color BorderSoft { get; set; }
        public Color TextPrimary { get; set; }
        public Color TextSecondary { get; set; }
        public Color TextMuted { get; set; }
        public Color Accent { get; set; }
        public Color AccentHover { get; set; }
        public Color AccentText { get; set; }
        public Color HighlightMatch { get; set; }
        public Color StatusBg { get; set; }
        public Color StatusText { get; set; }
    }

    /// <summary>
    /// Centralized modern theming engine for SuperPutty Pro.
    /// Provides soft, clear, high-legibility styling without altering existing controls or behavior.
    /// </summary>
    public static class ModernTheme
    {
        private const string ThemeRegPath = @"Software\BJ\SuperPuttyPro\Settings";
        private const string LegacyThemeRegPath = @"Software\BJ\SuperPuTTY\Settings";
        private const string ThemeRegValue = "UiTheme";
        private const string TerminalBgRegValue = "TerminalBgColor";
        private const string TerminalFgRegValue = "TerminalFgColor";

        private static ModernThemeMode currentMode = LoadSavedTheme();
        private static ModernPalette currentPalette = BuildPalette(ResolveEffectiveMode(currentMode));
        private static Color? terminalBackgroundOverride = LoadSavedColor(TerminalBgRegValue);
        private static Color? terminalForegroundOverride = LoadSavedColor(TerminalFgRegValue);
        private static bool systemEventsSubscribed;

        public static event EventHandler ThemeChanged;

        public static Color? TerminalBackgroundOverride => terminalBackgroundOverride;
        public static Color? TerminalForegroundOverride => terminalForegroundOverride;

        public static Color EffectiveTerminalBackground =>
            terminalBackgroundOverride ?? (currentPalette.IsDark ? Color.FromArgb(20, 24, 30) : Color.FromArgb(248, 250, 252));

        public static Color EffectiveTerminalForeground =>
            terminalForegroundOverride ?? currentPalette.TextPrimary;

        public static void SetTerminalColors(Color? background, Color? foreground, bool persist = true)
        {
            if (terminalBackgroundOverride == background && terminalForegroundOverride == foreground)
            {
                return;
            }

            terminalBackgroundOverride = background;
            terminalForegroundOverride = foreground;

            if (persist)
            {
                SaveColor(TerminalBgRegValue, background);
                SaveColor(TerminalFgRegValue, foreground);
            }

            ThemeChanged?.Invoke(null, EventArgs.Empty);
        }

        public static ModernThemeMode CurrentMode
        {
            get { return currentMode; }
        }

        public static ModernThemeMode EffectiveMode
        {
            get { return ResolveEffectiveMode(currentMode); }
        }

        public static ModernPalette Palette
        {
            get { return currentPalette; }
        }

        public static void EnsureSystemThemeListener()
        {
            if (systemEventsSubscribed)
            {
                return;
            }

            try
            {
                SystemEvents.UserPreferenceChanged += OnUserPreferenceChanged;
                systemEventsSubscribed = true;
            }
            catch
            {
                // Ignore if system events are unavailable.
            }
        }

        public static void DetachSystemThemeListener()
        {
            if (!systemEventsSubscribed)
            {
                return;
            }

            try
            {
                SystemEvents.UserPreferenceChanged -= OnUserPreferenceChanged;
                systemEventsSubscribed = false;
            }
            catch
            {
            }
        }

        private static void OnUserPreferenceChanged(object sender, UserPreferenceChangedEventArgs e)
        {
            if (currentMode != ModernThemeMode.System)
            {
                return;
            }

            ModernThemeMode resolved = ResolveEffectiveMode(currentMode);
            if (resolved == currentPalette.Mode)
            {
                return;
            }

            currentPalette = BuildPalette(resolved);
            EventHandler handler = ThemeChanged;
            if (handler != null)
            {
                handler(null, EventArgs.Empty);
            }
        }

        public static bool IsWindowsDarkMode()
        {
            try
            {
                using (RegistryKey key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize"))
                {
                    if (key != null)
                    {
                        object value = key.GetValue("AppsUseLightTheme");
                        if (value is int intVal)
                        {
                            return intVal == 0;
                        }
                    }
                }
            }
            catch
            {
            }
            return false;
        }

        public static ModernThemeMode ResolveEffectiveMode(ModernThemeMode mode)
        {
            if (mode == ModernThemeMode.System)
            {
                return IsWindowsDarkMode() ? ModernThemeMode.ModernDark : ModernThemeMode.SoftLight;
            }
            return mode;
        }

        public static void SetTheme(ModernThemeMode mode, bool persist = true)
        {
            EnsureSystemThemeListener();

            ModernThemeMode effective = ResolveEffectiveMode(mode);
            if (currentMode == mode && currentPalette.Mode == effective)
            {
                return;
            }

            currentMode = mode;
            currentPalette = BuildPalette(effective);

            if (persist)
            {
                SaveTheme(mode);
            }

            EventHandler handler = ThemeChanged;
            if (handler != null)
            {
                handler(null, EventArgs.Empty);
            }
        }

        public static ThemeBase CreateDockPanelTheme()
        {
            ThemeBase theme;
            switch (ResolveEffectiveMode(currentMode))
            {
                case ModernThemeMode.ModernDark:
                    theme = new VS2015DarkTheme();
                    break;
                case ModernThemeMode.SlateBlue:
                    theme = new VS2015BlueTheme();
                    break;
                default:
                    theme = new VS2015LightTheme();
                    break;
            }

            // Replace ONLY the Document tab strip with a zero-height strip so the
            // Windows Terminal-style TerminalTabBar is the single, clean tab bar.
            theme.Extender.DockPaneStripFactory = new ModernDocumentStripFactory(theme.Extender.DockPaneStripFactory);
            return theme;
        }

        private sealed class ModernDocumentStripFactory : DockPanelExtender.IDockPaneStripFactory
        {
            private static readonly System.Reflection.FieldInfo TabStripField =
                typeof(DockPane).GetField("m_tabStripControl",
                    System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);

            private readonly DockPanelExtender.IDockPaneStripFactory innerFactory;

            public ModernDocumentStripFactory(DockPanelExtender.IDockPaneStripFactory innerFactory)
            {
                this.innerFactory = innerFactory;
            }

            public DockPaneStripBase CreateDockPaneStrip(DockPane pane)
            {
                if (pane != null && (pane.Appearance == DockPane.AppearanceStyle.Document || pane.DockState == DockState.Document))
                {
                    return new HiddenDocumentPaneStrip(pane);
                }

                DockPaneStripBase strip = innerFactory.CreateDockPaneStrip(pane);
                if (pane != null && TabStripField != null)
                {
                    // DockPanelSuite creates the strip inside DockPane's constructor before DockState is finalized.
                    // Swap the strip once the pane enters Document state so TerminalTabBar is always the only tab bar.
                    pane.DockStateChanged += (s, e) => EnsureDocumentStripHidden(pane);
                    pane.HandleCreated += (s, e) => EnsureDocumentStripHidden(pane);
                }
                return strip;
            }

            private static void EnsureDocumentStripHidden(DockPane pane)
            {
                if (pane == null || pane.IsDisposed || TabStripField == null)
                {
                    return;
                }
                if (pane.DockState != DockState.Document && pane.Appearance != DockPane.AppearanceStyle.Document)
                {
                    return;
                }

                DockPaneStripBase current = TabStripField.GetValue(pane) as DockPaneStripBase;
                if (current == null || current is HiddenDocumentPaneStrip)
                {
                    return;
                }

                var hidden = new HiddenDocumentPaneStrip(pane);
                pane.Controls.Remove(current);
                TabStripField.SetValue(pane, hidden);
                pane.Controls.Add(hidden);
                current.Dispose();
                pane.PerformLayout();
            }
        }

        private sealed class HiddenDocumentPaneStrip : DockPaneStripBase
        {
            public HiddenDocumentPaneStrip(DockPane pane) : base(pane)
            {
                this.Height = 0;
                this.Visible = false;
                this.SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint, true);
            }

            protected override int MeasureHeight()
            {
                return 0;
            }

            protected override void OnPaint(PaintEventArgs e)
            {
                // Intentionally empty: TerminalTabBar renders document tabs.
            }

            protected override void OnLayout(LayoutEventArgs levent)
            {
                if (this.Height != 0) this.Height = 0;
                if (this.Visible) this.Visible = false;
                base.OnLayout(levent);
            }

            protected override void EnsureTabVisible(IDockContent content) { }
            protected override int HitTest(Point point) { return -1; }
            public override System.Drawing.Drawing2D.GraphicsPath GetOutline(int index) { return new System.Drawing.Drawing2D.GraphicsPath(); }
            protected override Rectangle GetTabBounds(Tab tab) { return Rectangle.Empty; }
            protected override void OnRefreshChanges() { }
        }

        public static string GetDisplayName(ModernThemeMode mode)
        {
            switch (mode)
            {
                case ModernThemeMode.System:
                    return "System (Windows)";
                case ModernThemeMode.ModernDark:
                    return "Modern Dark";
                case ModernThemeMode.SlateBlue:
                    return "Slate Blue";
                default:
                    return "Soft Light";
            }
        }

        private static ModernThemeMode LoadSavedTheme()
        {
            try
            {
                foreach (string regPath in new[] { ThemeRegPath, LegacyThemeRegPath })
                {
                    using (RegistryKey key = Registry.CurrentUser.OpenSubKey(regPath))
                    {
                        if (key != null)
                        {
                            object val = key.GetValue(ThemeRegValue);
                            if (val != null)
                            {
                                ModernThemeMode parsed;
                                if (Enum.TryParse(val.ToString(), true, out parsed))
                                {
                                    return parsed;
                                }
                            }
                        }
                    }
                }
            }
            catch
            {
                // Fall back to default theme if registry is unavailable.
            }
            return ModernThemeMode.System;
        }

        private static void SaveTheme(ModernThemeMode mode)
        {
            try
            {
                using (RegistryKey key = Registry.CurrentUser.CreateSubKey(ThemeRegPath))
                {
                    if (key != null)
                    {
                        key.SetValue(ThemeRegValue, mode.ToString(), RegistryValueKind.String);
                    }
                }
            }
            catch
            {
                // Ignore persistence errors.
            }
        }

        private static Color? LoadSavedColor(string valueName)
        {
            try
            {
                using (RegistryKey key = Registry.CurrentUser.OpenSubKey(ThemeRegPath))
                {
                    string raw = key?.GetValue(valueName) as string;
                    if (!string.IsNullOrWhiteSpace(raw))
                    {
                        return ColorTranslator.FromHtml(raw.Trim());
                    }
                }
            }
            catch
            {
            }
            return null;
        }

        private static void SaveColor(string valueName, Color? color)
        {
            try
            {
                using (RegistryKey key = Registry.CurrentUser.CreateSubKey(ThemeRegPath))
                {
                    if (key == null) return;
                    if (color.HasValue)
                    {
                        key.SetValue(valueName, ColorTranslator.ToHtml(color.Value), RegistryValueKind.String);
                    }
                    else
                    {
                        key.DeleteValue(valueName, throwOnMissingValue: false);
                    }
                }
            }
            catch
            {
            }
        }

        private static ModernPalette BuildPalette(ModernThemeMode mode)
        {
            switch (mode)
            {
                case ModernThemeMode.ModernDark:
                    return new ModernPalette
                    {
                        Mode = mode,
                        IsDark = true,
                        WindowBg = Color.FromArgb(24, 29, 36),
                        SurfaceBg = Color.FromArgb(30, 36, 44),
                        SurfaceAltBg = Color.FromArgb(37, 44, 54),
                        ChromeBg = Color.FromArgb(22, 27, 34),
                        InputBg = Color.FromArgb(28, 34, 42),
                        InputBorder = Color.FromArgb(46, 54, 66),
                        InputBorderHover = Color.FromArgb(84, 100, 122),
                        HoverBg = Color.FromArgb(46, 56, 70),
                        PressedBg = Color.FromArgb(56, 68, 86),
                        SelectedBg = Color.FromArgb(37, 78, 128),
                        Border = Color.FromArgb(52, 61, 74),
                        BorderSoft = Color.FromArgb(40, 48, 59),
                        TextPrimary = Color.FromArgb(230, 237, 243),
                        TextSecondary = Color.FromArgb(166, 178, 193),
                        TextMuted = Color.FromArgb(118, 131, 148),
                        Accent = Color.FromArgb(74, 144, 226),
                        AccentHover = Color.FromArgb(98, 162, 236),
                        AccentText = Color.White,
                        HighlightMatch = Color.FromArgb(115, 74, 144, 226),
                        StatusBg = Color.FromArgb(19, 24, 30),
                        StatusText = Color.FromArgb(168, 182, 198)
                    };

                case ModernThemeMode.SlateBlue:
                    return new ModernPalette
                    {
                        Mode = mode,
                        IsDark = false,
                        WindowBg = Color.FromArgb(236, 241, 248),
                        SurfaceBg = Color.FromArgb(248, 250, 253),
                        SurfaceAltBg = Color.FromArgb(226, 234, 244),
                        ChromeBg = Color.FromArgb(41, 56, 78),
                        InputBg = Color.FromArgb(50, 67, 92),
                        InputBorder = Color.FromArgb(66, 86, 114),
                        InputBorderHover = Color.FromArgb(112, 142, 182),
                        HoverBg = Color.FromArgb(215, 227, 244),
                        PressedBg = Color.FromArgb(196, 214, 238),
                        SelectedBg = Color.FromArgb(205, 223, 247),
                        Border = Color.FromArgb(191, 204, 220),
                        BorderSoft = Color.FromArgb(216, 225, 236),
                        TextPrimary = Color.FromArgb(26, 36, 51),
                        TextSecondary = Color.FromArgb(76, 92, 114),
                        TextMuted = Color.FromArgb(119, 134, 154),
                        Accent = Color.FromArgb(64, 134, 244),
                        AccentHover = Color.FromArgb(48, 116, 226),
                        AccentText = Color.White,
                        HighlightMatch = Color.FromArgb(90, 37, 99, 235),
                        StatusBg = Color.FromArgb(41, 56, 78),
                        StatusText = Color.FromArgb(220, 231, 245)
                    };

                default: // SoftLight
                    return new ModernPalette
                    {
                        Mode = mode,
                        IsDark = false,
                        WindowBg = Color.FromArgb(245, 247, 250),
                        SurfaceBg = Color.White,
                        SurfaceAltBg = Color.FromArgb(238, 242, 247),
                        ChromeBg = Color.FromArgb(248, 250, 252),
                        InputBg = Color.FromArgb(252, 253, 254),
                        InputBorder = Color.FromArgb(222, 227, 234),
                        InputBorderHover = Color.FromArgb(164, 178, 196),
                        HoverBg = Color.FromArgb(228, 236, 247),
                        PressedBg = Color.FromArgb(212, 226, 244),
                        SelectedBg = Color.FromArgb(220, 234, 252),
                        Border = Color.FromArgb(214, 222, 232),
                        BorderSoft = Color.FromArgb(232, 236, 242),
                        TextPrimary = Color.FromArgb(28, 37, 48),
                        TextSecondary = Color.FromArgb(88, 100, 117),
                        TextMuted = Color.FromArgb(132, 144, 160),
                        Accent = Color.FromArgb(37, 99, 235),
                        AccentHover = Color.FromArgb(29, 78, 216),
                        AccentText = Color.White,
                        HighlightMatch = Color.FromArgb(85, 37, 99, 235),
                        StatusBg = Color.FromArgb(242, 245, 249),
                        StatusText = Color.FromArgb(74, 86, 104)
                    };
            }
        }

        public static void ApplyTheme(Form form)
        {
            if (form == null || form.IsDisposed)
            {
                return;
            }

            ModernPalette p = currentPalette;
            ApplyDwmWindowStyle(form, p.IsDark);

            // Upgrade dated base font to Segoe UI if applicable.
            if (ShouldUpgradeFont(form.Font))
            {
                form.Font = UpgradeFont(form.Font, 9.0f);
            }

            form.BackColor = p.WindowBg;
            form.ForeColor = p.TextPrimary;

            ApplyThemeToControls(form.Controls, p, isRootForm: true);
            AttachDialogViewportGuard(form);
        }

        private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<Form, object> ViewportGuardedForms =
            new System.Runtime.CompilerServices.ConditionalWeakTable<Form, object>();

        private static void AttachDialogViewportGuard(Form form)
        {
            if (form == null || form.IsDisposed || form is frmSuperPutty || form is ToolWindow ||
                form.FormBorderStyle == FormBorderStyle.None || form.TopLevel == false)
            {
                return;
            }

            if (ViewportGuardedForms.TryGetValue(form, out _)) return;
            ViewportGuardedForms.Add(form, new object());

            form.Shown += (s, e) => EnsureDialogFitsScreen(form);
        }

        /// <summary>
        /// Performs a crisp, non-blocking ease-out opacity fade-in for modern popup feel
        /// without affecting embedded child terminal HWNDs.
        /// </summary>
        public static void FadeInWindow(Form form, int durationMs = 110)
        {
            if (form == null || form.IsDisposed || form.FormBorderStyle == FormBorderStyle.None && form is SnippetPopupControl)
            {
                return;
            }

            try
            {
                form.Opacity = 0.0;
                const int tickMs = 16;
                int elapsed = 0;
                var timer = new Timer { Interval = tickMs };
                timer.Tick += (s, e) =>
                {
                    if (form.IsDisposed)
                    {
                        timer.Stop();
                        timer.Dispose();
                        return;
                    }
                    elapsed += tickMs;
                    double t = Math.Min(1.0, (double)elapsed / Math.Max(16, durationMs));
                    // Smooth cubic ease-out
                    double eased = 1.0 - Math.Pow(1.0 - t, 3.0);
                    form.Opacity = eased;
                    if (t >= 1.0)
                    {
                        form.Opacity = 1.0;
                        timer.Stop();
                        timer.Dispose();
                    }
                };
                timer.Start();
            }
            catch
            {
                try { form.Opacity = 1.0; } catch { }
            }
        }

        /// <summary>
        /// Guarantees any popup dialog stays completely inside the active monitor's WorkingArea
        /// (accounting for taskbar and High-DPI scaling), enables scrolling if clamped,
        /// and keeps Save/Cancel buttons reachable on every screen size.
        /// </summary>
        public static void EnsureDialogFitsScreen(Form form)
        {
            if (form == null || form.IsDisposed || form is frmSuperPutty || form is ToolWindow ||
                form.FormBorderStyle == FormBorderStyle.None || form.TopLevel == false)
            {
                return;
            }

            try
            {
                Control refCtrl = form.Owner != null && !form.Owner.IsDisposed ? (Control)form.Owner : form;
                Rectangle wa = Screen.FromControl(refCtrl).WorkingArea;
                int maxW = Math.Max(320, wa.Width - 32);
                int maxH = Math.Max(260, wa.Height - 32);

                int newW = form.Width;
                int newH = form.Height;
                bool clamped = false;

                if (form.MinimumSize.Width > maxW || form.MinimumSize.Height > maxH)
                {
                    form.MinimumSize = new Size(Math.Min(form.MinimumSize.Width, maxW), Math.Min(form.MinimumSize.Height, maxH));
                }

                if (newW > maxW) { newW = maxW; clamped = true; }
                if (newH > maxH) { newH = maxH; clamped = true; }

                if (clamped)
                {
                    if (form.FormBorderStyle == FormBorderStyle.FixedDialog || form.FormBorderStyle == FormBorderStyle.FixedSingle)
                    {
                        form.FormBorderStyle = FormBorderStyle.Sizable;
                    }
                    form.AutoScroll = true;
                    form.Size = new Size(newW, newH);
                }

                int x = form.Left;
                int y = form.Top;
                if (x + form.Width > wa.Right - 8) x = wa.Right - 8 - form.Width;
                if (y + form.Height > wa.Bottom - 8) y = wa.Bottom - 8 - form.Height;
                if (x < wa.Left + 8) x = wa.Left + 8;
                if (y < wa.Top + 8) y = wa.Top + 8;

                if (x != form.Left || y != form.Top)
                {
                    form.Location = new Point(x, y);
                }
            }
            catch
            {
                // Ignore transient handle/screen lookup errors.
            }
        }

        public static void ApplyThemeToControls(Control.ControlCollection controls, ModernPalette p, bool isRootForm)
        {
            if (controls == null)
            {
                return;
            }

            foreach (Control ctrl in controls)
            {
                if (ctrl == null || ctrl.IsDisposed)
                {
                    continue;
                }

                // Never interfere with embedded PuTTY terminal windows.
                if (ctrl is ApplicationPanel)
                {
                    continue;
                }

                DockPanel dp = ctrl as DockPanel;
                if (dp != null)
                {
                    dp.BackColor = p.WindowBg;
                    dp.DockBackColor = p.WindowBg;
                    continue;
                }

                ApplyThemeToSingleControl(ctrl, p);

                if (ctrl.HasChildren && !(ctrl is ToolStrip))
                {
                    ApplyThemeToControls(ctrl.Controls, p, isRootForm: false);
                }
            }
        }

        private static void ApplyThemeToSingleControl(Control ctrl, ModernPalette p)
        {
            // Upgrade legacy fonts while keeping monospace fonts intact.
            if (ShouldUpgradeFont(ctrl.Font))
            {
                ctrl.Font = UpgradeFont(ctrl.Font, ctrl.Font.SizeInPoints < 8.5f ? 9.0f : ctrl.Font.SizeInPoints);
            }

            ToolStripContainer tsc = ctrl as ToolStripContainer;
            if (tsc != null)
            {
                tsc.BackColor = p.WindowBg;
                tsc.TopToolStripPanel.BackColor = p.ChromeBg;
                tsc.BottomToolStripPanel.BackColor = p.WindowBg;
                tsc.LeftToolStripPanel.BackColor = p.WindowBg;
                tsc.RightToolStripPanel.BackColor = p.WindowBg;
                tsc.ContentPanel.BackColor = p.WindowBg;
                return;
            }

            StatusStrip status = ctrl as StatusStrip;
            if (status != null)
            {
                status.Renderer = new ModernToolStripRenderer(p, isChrome: false, isStatusBar: true);
                status.BackColor = p.StatusBg;
                status.ForeColor = p.StatusText;
                status.SizingGrip = false;
                status.Padding = new Padding(8, 3, 8, 3);
                foreach (ToolStripItem item in status.Items)
                {
                    item.ForeColor = p.StatusText;
                    if (ShouldUpgradeFont(item.Font))
                    {
                        item.Font = UpgradeFont(item.Font, 8.75f);
                    }
                }
                return;
            }

            MenuStrip menu = ctrl as MenuStrip;
            if (menu != null)
            {
                bool chromeDark = (p.Mode == ModernThemeMode.SlateBlue) || p.IsDark;
                Color menuText = chromeDark ? Color.FromArgb(236, 242, 249) : p.TextPrimary;
                menu.Renderer = new ModernToolStripRenderer(p, isChrome: true, isStatusBar: false);
                menu.BackColor = p.ChromeBg;
                menu.ForeColor = menuText;
                menu.Padding = new Padding(6, 4, 6, 4);
                StyleToolStripItems(menu.Items, p, menuText);
                return;
            }

            ToolStrip strip = ctrl as ToolStrip;
            if (strip != null)
            {
                bool chromeDark = (p.Mode == ModernThemeMode.SlateBlue) || p.IsDark;
                Color stripText = chromeDark ? Color.FromArgb(232, 239, 248) : p.TextPrimary;
                strip.Renderer = new ModernToolStripRenderer(p, isChrome: true, isStatusBar: false);
                strip.BackColor = p.ChromeBg;
                strip.ForeColor = stripText;
                strip.GripStyle = ToolStripGripStyle.Hidden;
                strip.AutoSize = false;
                strip.Height = 32;
                strip.Padding = new Padding(8, 3, 8, 3);
                StyleToolStripItems(strip.Items, p, stripText);
                AttachSoftInputPainting(strip);
                return;
            }

            Button btn = ctrl as Button;
            if (btn != null)
            {
                StyleButton(btn, p);
                return;
            }

            TextBox tb = ctrl as TextBox;
            if (tb != null)
            {
                tb.BackColor = p.InputBg;
                tb.ForeColor = p.TextPrimary;
                tb.BorderStyle = BorderStyle.FixedSingle;
                ApplyScrollBarTheme(tb, p.IsDark);
                return;
            }

            RichTextBox rtb = ctrl as RichTextBox;
            if (rtb != null)
            {
                rtb.BackColor = p.InputBg;
                rtb.ForeColor = p.TextPrimary;
                rtb.BorderStyle = BorderStyle.FixedSingle;
                ApplyScrollBarTheme(rtb, p.IsDark);
                return;
            }

            ComboBox cb = ctrl as ComboBox;
            if (cb != null)
            {
                cb.BackColor = p.InputBg;
                cb.ForeColor = p.TextPrimary;
                cb.FlatStyle = FlatStyle.Flat;
                ApplyScrollBarTheme(cb, p.IsDark);
                return;
            }

            TreeView tv = ctrl as TreeView;
            if (tv != null)
            {
                tv.BackColor = p.SurfaceBg;
                tv.ForeColor = p.TextPrimary;
                tv.BorderStyle = BorderStyle.None;
                tv.FullRowSelect = true;
                tv.ShowLines = false;
                if (tv.ItemHeight < 24)
                {
                    tv.ItemHeight = 24;
                }
                tv.LineColor = p.BorderSoft;
                ApplyScrollBarTheme(tv, p.IsDark);
                return;
            }

            ListView lv = ctrl as ListView;
            if (lv != null)
            {
                lv.BackColor = p.SurfaceBg;
                lv.ForeColor = p.TextPrimary;
                lv.BorderStyle = BorderStyle.None;
                lv.FullRowSelect = true;
                ApplyScrollBarTheme(lv, p.IsDark);
                return;
            }

            DataGridView dgv = ctrl as DataGridView;
            if (dgv != null)
            {
                StyleDataGridView(dgv, p);
                ApplyScrollBarTheme(dgv, p.IsDark);
                return;
            }

            ListBox lb = ctrl as ListBox;
            if (lb != null)
            {
                lb.BackColor = p.SurfaceBg;
                lb.ForeColor = p.TextPrimary;
                lb.BorderStyle = BorderStyle.FixedSingle;
                ApplyScrollBarTheme(lb, p.IsDark);
                return;
            }

            GroupBox gb = ctrl as GroupBox;
            if (gb != null)
            {
                gb.BackColor = p.WindowBg;
                gb.ForeColor = p.TextPrimary;
                return;
            }

            TabControl tc = ctrl as TabControl;
            if (tc != null)
            {
                StyleTabControl(tc, p);
                return;
            }

            TabPage tp = ctrl as TabPage;
            if (tp != null)
            {
                tp.BackColor = p.SurfaceBg;
                tp.ForeColor = p.TextPrimary;
                return;
            }

            PropertyGrid pg = ctrl as PropertyGrid;
            if (pg != null)
            {
                pg.BackColor = p.SurfaceBg;
                pg.ViewBackColor = p.SurfaceBg;
                pg.ViewForeColor = p.TextPrimary;
                pg.LineColor = p.BorderSoft;
                pg.CategoryForeColor = p.TextPrimary;
                pg.CategorySplitterColor = p.Border;
                pg.HelpBackColor = p.SurfaceAltBg;
                pg.HelpForeColor = p.TextSecondary;
                pg.CommandsBackColor = p.SurfaceAltBg;
                pg.CommandsForeColor = p.TextPrimary;
                return;
            }

            LinkLabel link = ctrl as LinkLabel;
            if (link != null)
            {
                link.LinkColor = p.Accent;
                link.ActiveLinkColor = p.AccentHover;
                link.VisitedLinkColor = p.Accent;
                link.ForeColor = p.TextPrimary;
                return;
            }

            Label lbl = ctrl as Label;
            if (lbl != null)
            {
                lbl.ForeColor = p.TextPrimary;
                return;
            }

            CheckBox chk = ctrl as CheckBox;
            if (chk != null)
            {
                chk.ForeColor = p.TextPrimary;
                return;
            }

            RadioButton rb = ctrl as RadioButton;
            if (rb != null)
            {
                rb.ForeColor = p.TextPrimary;
                return;
            }

            SplitContainer sc = ctrl as SplitContainer;
            if (sc != null)
            {
                sc.BackColor = p.BorderSoft;
                sc.Panel1.BackColor = p.SurfaceBg;
                sc.Panel2.BackColor = p.SurfaceBg;
                return;
            }

            if (ctrl is Panel || ctrl is TableLayoutPanel || ctrl is FlowLayoutPanel)
            {
                ctrl.BackColor = p.WindowBg;
                ctrl.ForeColor = p.TextPrimary;
            }
        }

        private static readonly System.Collections.Generic.HashSet<int> WiredStrips =
            new System.Collections.Generic.HashSet<int>();
        private static readonly System.Collections.Generic.HashSet<int> WiredInputItems =
            new System.Collections.Generic.HashSet<int>();
        private static readonly System.Collections.Generic.HashSet<int> HoveredInputItems =
            new System.Collections.Generic.HashSet<int>();

        private static void AttachSoftInputPainting(ToolStrip strip)
        {
            int stripId = strip.GetHashCode();
            if (!WiredStrips.Contains(stripId))
            {
                WiredStrips.Add(stripId);
                strip.Paint += ToolStrip_PaintSoftInputs;
                strip.Disposed += (s, e) => WiredStrips.Remove(stripId);
            }
        }

        private static void WireInputHoverFocus(ToolStripItem item, Control inner)
        {
            if (inner == null) return;
            int id = item.GetHashCode();
            if (WiredInputItems.Contains(id)) return;
            WiredInputItems.Add(id);

            EventHandler invalidate = (s, e) =>
            {
                if (item.Owner != null && !item.Owner.IsDisposed)
                {
                    item.Owner.Invalidate();
                }
            };

            inner.MouseEnter += (s, e) => { HoveredInputItems.Add(id); invalidate(s, e); };
            inner.MouseLeave += (s, e) => { HoveredInputItems.Remove(id); invalidate(s, e); };
            inner.GotFocus += invalidate;
            inner.LostFocus += invalidate;
            inner.Disposed += (s, e) =>
            {
                WiredInputItems.Remove(id);
                HoveredInputItems.Remove(id);
            };
        }

        private static void ToolStrip_PaintSoftInputs(object sender, PaintEventArgs e)
        {
            ToolStrip strip = sender as ToolStrip;
            if (strip == null) return;

            ModernPalette p = currentPalette;
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;

            foreach (ToolStripItem item in strip.Items)
            {
                bool isInput = (item is ToolStripTextBox) || (item is ToolStripComboBox);
                if (!isInput || !item.Visible) continue;

                Control inner = null;
                ToolStripTextBox tst = item as ToolStripTextBox;
                ToolStripComboBox tscb = item as ToolStripComboBox;
                if (tst != null) inner = tst.TextBox;
                else if (tscb != null) inner = tscb.ComboBox;
                if (inner == null) continue;

                Rectangle r = Rectangle.Inflate(item.Bounds, 3, 2);
                if (r.Width <= 2 || r.Height <= 2) continue;

                bool focused = inner.Focused;
                bool hovered = HoveredInputItems.Contains(item.GetHashCode());

                Color borderColor = focused
                    ? p.Accent
                    : (hovered ? p.InputBorderHover : p.InputBorder);
                float thickness = focused ? 1.5f : 1f;

                using (GraphicsPath path = ModernIcons.RoundedRect(r, 4))
                using (SolidBrush fill = new SolidBrush(p.InputBg))
                using (Pen pen = new Pen(borderColor, thickness))
                {
                    g.FillPath(fill, path);
                    g.DrawPath(pen, path);
                }
            }
        }

        private static void StyleToolStripItems(ToolStripItemCollection items, ModernPalette p, Color fgColor)
        {
            bool chromeDark = (p.Mode == ModernThemeMode.SlateBlue) || p.IsDark;
            Color inputText = chromeDark ? Color.FromArgb(236, 242, 249) : p.TextPrimary;

            foreach (ToolStripItem item in items)
            {
                if (ShouldUpgradeFont(item.Font))
                {
                    item.Font = UpgradeFont(item.Font, 9.0f);
                }

                ToolStripTextBox tst = item as ToolStripTextBox;
                if (tst != null)
                {
                    tst.BackColor = p.InputBg;
                    tst.ForeColor = inputText;
                    tst.BorderStyle = BorderStyle.None;
                    tst.Margin = new Padding(6, 5, 6, 5);
                    if (tst.TextBox != null)
                    {
                        tst.TextBox.BackColor = p.InputBg;
                        tst.TextBox.ForeColor = inputText;
                        tst.TextBox.BorderStyle = BorderStyle.None;
                        WireInputHoverFocus(tst, tst.TextBox);
                    }
                    continue;
                }

                ToolStripComboBox tscb = item as ToolStripComboBox;
                if (tscb != null)
                {
                    tscb.BackColor = p.InputBg;
                    tscb.ForeColor = inputText;
                    tscb.FlatStyle = FlatStyle.Flat;
                    tscb.Margin = new Padding(6, 3, 6, 3);
                    if (tscb.ComboBox != null)
                    {
                        tscb.ComboBox.BackColor = p.InputBg;
                        tscb.ComboBox.ForeColor = inputText;
                        WireInputHoverFocus(tscb, tscb.ComboBox);
                    }
                    continue;
                }

                item.ForeColor = fgColor;

                ToolStripDropDownItem dd = item as ToolStripDropDownItem;
                if (dd != null && dd.HasDropDownItems)
                {
                    dd.DropDown.BackColor = p.SurfaceBg;
                    dd.DropDown.ForeColor = p.TextPrimary;
                    StyleToolStripItems(dd.DropDownItems, p, p.TextPrimary);
                }
            }
        }

        private static void StyleButton(Button btn, ModernPalette p)
        {
            bool isPrimary = IsPrimaryButton(btn);
            btn.FlatStyle = FlatStyle.Flat;
            btn.Cursor = Cursors.Default;

            if (isPrimary)
            {
                btn.BackColor = p.Accent;
                btn.ForeColor = p.AccentText;
                btn.FlatAppearance.BorderSize = 0;
                btn.FlatAppearance.MouseOverBackColor = p.AccentHover;
                btn.FlatAppearance.MouseDownBackColor = p.Accent;
            }
            else
            {
                btn.BackColor = p.SurfaceBg;
                btn.ForeColor = p.TextPrimary;
                btn.FlatAppearance.BorderSize = 1;
                btn.FlatAppearance.BorderColor = p.Border;
                btn.FlatAppearance.MouseOverBackColor = p.HoverBg;
                btn.FlatAppearance.MouseDownBackColor = p.PressedBg;
            }
        }

        private static bool IsPrimaryButton(Button btn)
        {
            if (btn.DialogResult == DialogResult.OK || btn.DialogResult == DialogResult.Yes)
            {
                return true;
            }
            if (string.Equals(btn.Tag as string, "primary", StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
            string txt = (btn.Text ?? string.Empty).Replace("&", string.Empty).Trim().ToLowerInvariant();
            return txt == "ok" || txt == "save" || txt == "connect" || txt == "apply" ||
                   txt == "accept" || txt == "launch" || txt == "send" || txt == "run" || txt == "import";
        }

        private static void StyleDataGridView(DataGridView dgv, ModernPalette p)
        {
            dgv.BackgroundColor = p.SurfaceBg;
            dgv.GridColor = p.BorderSoft;
            dgv.BorderStyle = BorderStyle.None;
            dgv.CellBorderStyle = DataGridViewCellBorderStyle.SingleHorizontal;
            dgv.EnableHeadersVisualStyles = false;
            dgv.RowHeadersBorderStyle = DataGridViewHeaderBorderStyle.None;
            dgv.ColumnHeadersBorderStyle = DataGridViewHeaderBorderStyle.None;
            dgv.ColumnHeadersHeightSizeMode = DataGridViewColumnHeadersHeightSizeMode.DisableResizing;
            dgv.ColumnHeadersHeight = 36;
            dgv.RowTemplate.Height = Math.Max(dgv.RowTemplate.Height, 32);

            dgv.ColumnHeadersDefaultCellStyle.BackColor = p.SurfaceAltBg;
            dgv.ColumnHeadersDefaultCellStyle.ForeColor = p.TextSecondary;
            dgv.ColumnHeadersDefaultCellStyle.SelectionBackColor = p.SurfaceAltBg;
            dgv.ColumnHeadersDefaultCellStyle.SelectionForeColor = p.TextSecondary;
            dgv.ColumnHeadersDefaultCellStyle.Padding = new Padding(6, 4, 6, 4);
            dgv.ColumnHeadersDefaultCellStyle.Alignment = DataGridViewContentAlignment.MiddleLeft;

            dgv.DefaultCellStyle.BackColor = p.SurfaceBg;
            dgv.DefaultCellStyle.ForeColor = p.TextPrimary;
            dgv.DefaultCellStyle.SelectionBackColor = p.SelectedBg;
            dgv.DefaultCellStyle.SelectionForeColor = p.TextPrimary;
            dgv.DefaultCellStyle.Padding = new Padding(6, 2, 6, 2);

            dgv.AlternatingRowsDefaultCellStyle.BackColor = p.IsDark
                ? Color.FromArgb(34, 41, 51)
                : Color.FromArgb(249, 250, 252);

            // Ensure button columns (e.g. Edit / Clear in Shortcuts) never clip vertically
            foreach (DataGridViewColumn col in dgv.Columns)
            {
                if (col is DataGridViewButtonColumn)
                {
                    col.DefaultCellStyle.Padding = new Padding(2, 3, 2, 3);
                    col.DefaultCellStyle.Alignment = DataGridViewContentAlignment.MiddleCenter;
                }
            }
            foreach (DataGridViewRow row in dgv.Rows)
            {
                if (row.Height < 32)
                {
                    row.Height = 32;
                }
            }
        }

        private static bool ShouldUpgradeFont(Font font)
        {
            if (font == null)
            {
                return false;
            }
            string name = font.FontFamily.Name;
            return string.Equals(name, "Microsoft Sans Serif", StringComparison.OrdinalIgnoreCase) ||
                   string.Equals(name, "MS Sans Serif", StringComparison.OrdinalIgnoreCase) ||
                   string.Equals(name, "Tahoma", StringComparison.OrdinalIgnoreCase) ||
                   string.Equals(name, "Arial", StringComparison.OrdinalIgnoreCase);
        }

        private static Font UpgradeFont(Font original, float sizeInPoints)
        {
            try
            {
                return new Font("Segoe UI", sizeInPoints, original.Style, GraphicsUnit.Point);
            }
            catch
            {
                return original;
            }
        }

        #region Windows 10/11 DWM Title Bar Styling

        private const int DWMWA_USE_IMMERSIVE_DARK_MODE_BEFORE_20H1 = 19;
        private const int DWMWA_USE_IMMERSIVE_DARK_MODE = 20;
        private const int DWMWA_WINDOW_CORNER_PREFERENCE = 33;
        private const int DWMWCP_ROUND = 2;

        [DllImport("dwmapi.dll", PreserveSig = true)]
        private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int attrValue, int attrSize);

        [DllImport("uxtheme.dll", CharSet = CharSet.Unicode)]
        private static extern int SetWindowTheme(IntPtr hwnd, string pszSubAppName, string pszSubIdList);

        private static readonly ConditionalWeakTable<Form, object> DwmHookedForms = new ConditionalWeakTable<Form, object>();
        private static readonly ConditionalWeakTable<Control, object> ThemeHookedControls = new ConditionalWeakTable<Control, object>();
        private static readonly ConditionalWeakTable<TabControl, object> DarkTabControls = new ConditionalWeakTable<TabControl, object>();

        private static void StyleTabControl(TabControl tc, ModernPalette p)
        {
            tc.BackColor = p.WindowBg;
            tc.ForeColor = p.TextPrimary;
            tc.DrawMode = TabDrawMode.OwnerDrawFixed;

            if (!DarkTabControls.TryGetValue(tc, out _))
            {
                var painter = new DarkTabStripPainter(tc);
                DarkTabControls.Add(tc, painter);
                tc.DrawItem += (s, e) =>
                {
                    if (!(s is TabControl tab) || e.Index < 0 || e.Index >= tab.TabPages.Count) return;
                    ModernPalette pal = currentPalette;
                    bool selected = e.Index == tab.SelectedIndex;
                    Rectangle bounds = e.Bounds;

                    using (var bgBrush = new SolidBrush(selected ? pal.SurfaceBg : pal.WindowBg))
                    {
                        e.Graphics.FillRectangle(bgBrush, bounds);
                    }
                    if (selected)
                    {
                        using (var accentBrush = new SolidBrush(pal.Accent))
                        {
                            e.Graphics.FillRectangle(accentBrush, bounds.X, bounds.Bottom - 2, bounds.Width, 2);
                        }
                    }

                    TextRenderer.DrawText(
                        e.Graphics,
                        tab.TabPages[e.Index].Text,
                        tab.Font,
                        bounds,
                        selected ? pal.TextPrimary : pal.TextSecondary,
                        TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
                };
            }
            tc.Invalidate();
        }

        private sealed class DarkTabStripPainter : NativeWindow
        {
            private const int WM_PAINT = 0x000F;
            private readonly TabControl _tab;

            public DarkTabStripPainter(TabControl tab)
            {
                _tab = tab;
                if (tab.IsHandleCreated) AssignHandle(tab.Handle);
                tab.HandleCreated += (s, e) => AssignHandle(_tab.Handle);
                tab.HandleDestroyed += (s, e) => ReleaseHandle();
            }

            protected override void WndProc(ref Message m)
            {
                base.WndProc(ref m);
                if (m.Msg == WM_PAINT && _tab.IsHandleCreated && _tab.TabCount > 0 && currentPalette.IsDark)
                {
                    using (Graphics g = Graphics.FromHwnd(_tab.Handle))
                    using (var bgBrush = new SolidBrush(currentPalette.WindowBg))
                    using (var borderPen = new Pen(currentPalette.Border))
                    {
                        Rectangle lastTab = _tab.GetTabRect(_tab.TabCount - 1);
                        Rectangle display = _tab.DisplayRectangle;

                        // Fill empty header strip to the right of the last tab.
                        int stripRight = Math.Max(0, _tab.Width - lastTab.Right);
                        if (stripRight > 0)
                        {
                            g.FillRectangle(bgBrush, lastTab.Right, 0, stripRight, Math.Max(display.Top, lastTab.Bottom));
                        }
                        // Fill thin outer edges around TabPage to remove classic white 3D bevels.
                        g.FillRectangle(bgBrush, 0, display.Top - 2, _tab.Width, 2);
                        g.FillRectangle(bgBrush, 0, display.Bottom, _tab.Width, Math.Max(0, _tab.Height - display.Bottom));
                        g.FillRectangle(bgBrush, 0, display.Top, display.Left, display.Height);
                        g.FillRectangle(bgBrush, display.Right, display.Top, Math.Max(0, _tab.Width - display.Right), display.Height);
                        g.DrawRectangle(borderPen, display.Left - 1, display.Top - 1, display.Width + 1, display.Height + 1);
                    }
                }
            }
        }

        public static void ApplyDwmWindowStyle(Form form, bool darkTitleBar)
        {
            if (form == null || form.IsDisposed)
            {
                return;
            }

            // Ensure dialogs themed inside their constructors still get dark title bars once their HWND is created.
            if (!DwmHookedForms.TryGetValue(form, out _))
            {
                DwmHookedForms.Add(form, new object());
                form.HandleCreated += (s, e) =>
                {
                    if (s is Form f && !f.IsDisposed)
                    {
                        ApplyDwmToHwnd(f.Handle, currentPalette.IsDark);
                    }
                };
            }

            if (form.IsHandleCreated)
            {
                ApplyDwmToHwnd(form.Handle, darkTitleBar);
            }
        }

        public static void ApplyDwmToHwnd(IntPtr hwnd, bool darkTitleBar)
        {
            if (hwnd == IntPtr.Zero)
            {
                return;
            }

            try
            {
                int useDark = darkTitleBar ? 1 : 0;
                int hr = DwmSetWindowAttribute(hwnd, DWMWA_USE_IMMERSIVE_DARK_MODE, ref useDark, sizeof(int));
                if (hr != 0)
                {
                    DwmSetWindowAttribute(hwnd, DWMWA_USE_IMMERSIVE_DARK_MODE_BEFORE_20H1, ref useDark, sizeof(int));
                }

                int cornerPref = DWMWCP_ROUND;
                DwmSetWindowAttribute(hwnd, DWMWA_WINDOW_CORNER_PREFERENCE, ref cornerPref, sizeof(int));
            }
            catch
            {
                // Older Windows versions ignore DWM attributes safely.
            }
        }

        public static void ApplyScrollBarTheme(Control control, bool darkMode)
        {
            if (control == null || control.IsDisposed)
            {
                return;
            }

            if (!ThemeHookedControls.TryGetValue(control, out _))
            {
                ThemeHookedControls.Add(control, new object());
                control.HandleCreated += (s, e) =>
                {
                    if (s is Control c && !c.IsDisposed)
                    {
                        ApplyScrollBarTheme(c.Handle, currentPalette.IsDark);
                    }
                };
            }

            if (control.IsHandleCreated)
            {
                ApplyScrollBarTheme(control.Handle, darkMode);
            }
        }

        public static void ApplyScrollBarTheme(IntPtr hwnd, bool darkMode)
        {
            if (hwnd == IntPtr.Zero)
            {
                return;
            }

            try
            {
                SetWindowTheme(hwnd, darkMode ? "DarkMode_Explorer" : "Explorer", null);
            }
            catch
            {
            }
        }

        #endregion
    }

    /// <summary>
    /// Flat, soft, rounded-hover ToolStrip/MenuStrip/StatusStrip renderer for SuperPutty Pro.
    /// </summary>
    public sealed class ModernToolStripRenderer : ToolStripProfessionalRenderer
    {
        private readonly ModernPalette palette;
        private readonly bool isChrome;
        private readonly bool isStatusBar;

        public ModernToolStripRenderer(ModernPalette palette, bool isChrome, bool isStatusBar)
            : base(new ModernColorTable(palette, isChrome))
        {
            this.palette = palette;
            this.isChrome = isChrome;
            this.isStatusBar = isStatusBar;
            RoundedEdges = false;
        }

        protected override void OnRenderToolStripBackground(ToolStripRenderEventArgs e)
        {
            Color bg = isStatusBar ? palette.StatusBg : (isChrome && !(e.ToolStrip is ToolStripDropDown) ? palette.ChromeBg : palette.SurfaceBg);
            using (SolidBrush brush = new SolidBrush(bg))
            {
                e.Graphics.FillRectangle(brush, e.AffectedBounds);
            }
        }

        protected override void OnRenderToolStripBorder(ToolStripRenderEventArgs e)
        {
            if (e.ToolStrip is ToolStripDropDown)
            {
                using (Pen pen = new Pen(palette.Border, 1f))
                {
                    Rectangle r = new Rectangle(0, 0, e.ToolStrip.Width - 1, e.ToolStrip.Height - 1);
                    e.Graphics.DrawRectangle(pen, r);
                }
            }
            else if (isStatusBar)
            {
                using (Pen pen = new Pen(palette.BorderSoft, 1f))
                {
                    e.Graphics.DrawLine(pen, 0, 0, e.ToolStrip.Width, 0);
                }
            }
            else
            {
                using (Pen pen = new Pen(palette.Mode == ModernThemeMode.SlateBlue ? Color.FromArgb(35, 50, 72) : palette.BorderSoft, 1f))
                {
                    e.Graphics.DrawLine(pen, 0, e.ToolStrip.Height - 1, e.ToolStrip.Width, e.ToolStrip.Height - 1);
                }
            }
        }

        protected override void OnRenderButtonBackground(ToolStripItemRenderEventArgs e)
        {
            DrawItemHighlight(e, e.Item.Selected, e.Item.Pressed);
        }

        protected override void OnRenderMenuItemBackground(ToolStripItemRenderEventArgs e)
        {
            if (!e.Item.Enabled)
            {
                return;
            }
            DrawItemHighlight(e, e.Item.Selected, e.Item.Pressed);
        }

        protected override void OnRenderDropDownButtonBackground(ToolStripItemRenderEventArgs e)
        {
            DrawItemHighlight(e, e.Item.Selected, e.Item.Pressed);
        }

        protected override void OnRenderSplitButtonBackground(ToolStripItemRenderEventArgs e)
        {
            DrawItemHighlight(e, e.Item.Selected, e.Item.Pressed);
        }

        private void DrawItemHighlight(ToolStripItemRenderEventArgs e, bool selected, bool pressed)
        {
            if (!selected && !pressed)
            {
                return;
            }

            bool onDarkChrome = isChrome && !(e.ToolStrip is ToolStripDropDown) &&
                                (palette.IsDark || palette.Mode == ModernThemeMode.SlateBlue);
            Color fill;
            if (onDarkChrome)
            {
                fill = pressed ? Color.FromArgb(65, 255, 255, 255) : Color.FromArgb(38, 255, 255, 255);
            }
            else
            {
                fill = pressed ? palette.PressedBg : palette.HoverBg;
            }

            Rectangle rect = new Rectangle(2, 2, e.Item.Width - 4, e.Item.Height - 4);
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            using (GraphicsPath path = CreateRoundedRect(rect, 4))
            using (SolidBrush brush = new SolidBrush(fill))
            {
                e.Graphics.FillPath(brush, path);
            }
        }

        protected override void OnRenderSeparator(ToolStripSeparatorRenderEventArgs e)
        {
            Color lineColor = (isChrome && !(e.ToolStrip is ToolStripDropDown) && palette.Mode == ModernThemeMode.SlateBlue)
                ? Color.FromArgb(72, 96, 128)
                : palette.BorderSoft;
            using (Pen pen = new Pen(lineColor, 1f))
            {
                if (e.Vertical)
                {
                    int x = e.Item.Width / 2;
                    e.Graphics.DrawLine(pen, x, 5, x, e.Item.Height - 5);
                }
                else
                {
                    int y = e.Item.Height / 2;
                    e.Graphics.DrawLine(pen, 28, y, e.Item.Width - 8, y);
                }
            }
        }

        protected override void OnRenderItemText(ToolStripItemTextRenderEventArgs e)
        {
            if (isStatusBar)
            {
                e.TextColor = palette.StatusText;
            }
            else if (e.ToolStrip is ToolStripDropDown)
            {
                e.TextColor = e.Item.Enabled ? palette.TextPrimary : palette.TextMuted;
            }
            else if (isChrome && (palette.IsDark || palette.Mode == ModernThemeMode.SlateBlue))
            {
                e.TextColor = e.Item.Enabled ? Color.FromArgb(236, 242, 249) : Color.FromArgb(140, 155, 175);
            }
            else
            {
                e.TextColor = e.Item.Enabled ? palette.TextPrimary : palette.TextMuted;
            }

            base.OnRenderItemText(e);
        }

        protected override void OnRenderArrow(ToolStripArrowRenderEventArgs e)
        {
            bool inDropDown = e.Item != null && e.Item.Owner is ToolStripDropDown;
            e.ArrowColor = (inDropDown || (!palette.IsDark && palette.Mode != ModernThemeMode.SlateBlue))
                ? palette.TextSecondary
                : Color.FromArgb(220, 230, 244);
            base.OnRenderArrow(e);
        }

        protected override void OnRenderItemCheck(ToolStripItemImageRenderEventArgs e)
        {
            Rectangle box = new Rectangle(e.ImageRectangle.X, e.ImageRectangle.Y, e.ImageRectangle.Width, e.ImageRectangle.Height);
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            using (GraphicsPath path = CreateRoundedRect(box, 3))
            using (SolidBrush brush = new SolidBrush(Color.FromArgb(40, palette.Accent)))
            using (Pen borderPen = new Pen(palette.Accent, 1f))
            {
                e.Graphics.FillPath(brush, path);
                e.Graphics.DrawPath(borderPen, path);
            }

            using (Pen checkPen = new Pen(palette.Accent, 1.8f))
            {
                checkPen.StartCap = LineCap.Round;
                checkPen.EndCap = LineCap.Round;
                e.Graphics.DrawLine(checkPen, box.X + 3, box.Y + box.Height / 2, box.X + box.Width / 2 - 1, box.Bottom - 4);
                e.Graphics.DrawLine(checkPen, box.X + box.Width / 2 - 1, box.Bottom - 4, box.Right - 3, box.Y + 4);
            }
        }

        private static GraphicsPath CreateRoundedRect(Rectangle bounds, int radius)
        {
            int d = radius * 2;
            GraphicsPath path = new GraphicsPath();
            path.AddArc(bounds.X, bounds.Y, d, d, 180, 90);
            path.AddArc(bounds.Right - d, bounds.Y, d, d, 270, 90);
            path.AddArc(bounds.Right - d, bounds.Bottom - d, d, d, 0, 90);
            path.AddArc(bounds.X, bounds.Bottom - d, d, d, 90, 90);
            path.CloseFigure();
            return path;
        }
    }

    internal sealed class ModernColorTable : ProfessionalColorTable
    {
        private readonly ModernPalette p;
        private readonly bool isChrome;

        public ModernColorTable(ModernPalette palette, bool isChrome)
        {
            this.p = palette;
            this.isChrome = isChrome;
            UseSystemColors = false;
        }

        public override Color MenuBorder { get { return p.Border; } }
        public override Color MenuStripGradientBegin { get { return isChrome ? p.ChromeBg : p.SurfaceBg; } }
        public override Color MenuStripGradientEnd { get { return isChrome ? p.ChromeBg : p.SurfaceBg; } }
        public override Color ToolStripGradientBegin { get { return isChrome ? p.ChromeBg : p.SurfaceBg; } }
        public override Color ToolStripGradientMiddle { get { return isChrome ? p.ChromeBg : p.SurfaceBg; } }
        public override Color ToolStripGradientEnd { get { return isChrome ? p.ChromeBg : p.SurfaceBg; } }
        public override Color ToolStripDropDownBackground { get { return p.SurfaceBg; } }
        public override Color ImageMarginGradientBegin { get { return p.SurfaceBg; } }
        public override Color ImageMarginGradientMiddle { get { return p.SurfaceBg; } }
        public override Color ImageMarginGradientEnd { get { return p.SurfaceBg; } }
        public override Color MenuItemSelected { get { return p.HoverBg; } }
        public override Color MenuItemBorder { get { return Color.Transparent; } }
        public override Color MenuItemSelectedGradientBegin { get { return p.HoverBg; } }
        public override Color MenuItemSelectedGradientEnd { get { return p.HoverBg; } }
        public override Color MenuItemPressedGradientBegin { get { return p.PressedBg; } }
        public override Color MenuItemPressedGradientEnd { get { return p.PressedBg; } }
        public override Color SeparatorDark { get { return p.BorderSoft; } }
        public override Color SeparatorLight { get { return Color.Transparent; } }
        public override Color StatusStripGradientBegin { get { return p.StatusBg; } }
        public override Color StatusStripGradientEnd { get { return p.StatusBg; } }
        public override Color OverflowButtonGradientBegin { get { return p.ChromeBg; } }
        public override Color OverflowButtonGradientMiddle { get { return p.ChromeBg; } }
        public override Color OverflowButtonGradientEnd { get { return p.ChromeBg; } }
    }
}
