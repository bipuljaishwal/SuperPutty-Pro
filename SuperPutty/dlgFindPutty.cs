/*
 * Copyright (c) 2009 Jim Radford http://www.jimradford.com
 * Permission is hereby granted, free of charge, to any person obtaining a copy
 * of this software and associated documentation files (the "Software"), to deal
 * in the Software without restriction, including without limitation the rights
 * to use, copy, modify, merge, publish, distribute, sublicense, and/or sell
 * copies of the Software, and to permit persons to whom the Software is
 * furnished to do so, subject to the following conditions: 
 * 
 * The above copyright notice and this permission notice shall be included in
 * all copies or substantial portions of the Software.
 * 
 * THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR
 * IMPLIED, INCLUDING BUT NOT LIMITED TO THE WARRANTIES OF MERCHANTABILITY,
 * FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT. IN NO EVENT SHALL THE
 * AUTHORS OR COPYRIGHT HOLDERS BE LIABLE FOR ANY CLAIM, DAMAGES OR OTHER
 * LIABILITY, WHETHER IN AN ACTION OF CONTRACT, TORT OR OTHERWISE, ARISING FROM,
 * OUT OF OR IN CONNECTION WITH THE SOFTWARE OR THE USE OR OTHER DEALINGS IN
 * THE SOFTWARE.
 */

using System;
using System.IO;
using System.Collections.Generic;
using System.ComponentModel;
using System.Drawing;
using System.Linq;
using System.Text;
using System.Windows.Forms;
using log4net;
using SuperPutty.Data;
using SuperPutty.Utils;
using SuperPutty.Gui;

namespace SuperPutty
{
    public partial class dlgFindPutty : Form
    {
        private static readonly ILog Log = LogManager.GetLogger(typeof(dlgFindPutty));

        private string OrigSettingsFolder { get; set; }
        private string OrigDefaultLayoutName { get; set; }

        private BindingList<KeyboardShortcut> Shortcuts { get; set; }
        private bool suppressPwWarning;
        private Color? pendingTerminalBg;
        private Color? pendingTerminalFg;
        private Panel swatchTerminalBg;
        private Panel swatchTerminalFg;
        private Label lblTerminalBgHex;
        private Label lblTerminalFgHex;
        private GroupBox groupTerminalColors;
        private CheckBox chkCrashRecovery;
        private NumericUpDown numRecoveryInterval;

        public dlgFindPutty()
        {
            this.Font = new System.Drawing.Font("Segoe UI", 8.25F, System.Drawing.FontStyle.Regular, System.Drawing.GraphicsUnit.Point, ((byte)(0)));

            InitializeComponent();
            InitTerminalColorsGroup();
            InitCrashRecoveryGroup();
            SuperPutty.Gui.ModernTheme.ApplyTheme(this);
            RefreshColorSwatches();

            FixDpiScalingIssues();

            string puttyExe = SuperPuTTY.Settings.PuttyExe;
            string pscpExe = SuperPuTTY.Settings.PscpExe;

            bool firstExecution = String.IsNullOrEmpty(puttyExe);
            textBoxFilezillaLocation.Text = getPathExe(@"\FileZilla FTP Client\filezilla.exe", SuperPuTTY.Settings.FileZillaExe, firstExecution);
            textBoxWinSCPLocation.Text = getPathExe(@"\WinSCP\WinSCP.exe", SuperPuTTY.Settings.WinSCPExe, firstExecution);
            textBoxVNCLocation.Text = getPathExe(@"\TightVNC\tvnviewer.exe", SuperPuTTY.Settings.VNCExe, firstExecution);
            textBoxRDPLocation.Text = getPathExe(Environment.ExpandEnvironmentVariables("%systemroot%\\system32\\mstsc.exe"), SuperPuTTY.Settings.RDPExe, firstExecution);

            // Check configured putty/pscp location, otherwise look in standard user-installed locations.
            if (!String.IsNullOrEmpty(puttyExe) && File.Exists(puttyExe))
            {
                textBoxPuttyLocation.Text = puttyExe;
                if (!String.IsNullOrEmpty(pscpExe) && File.Exists(pscpExe))
                {
                    textBoxPscpLocation.Text = pscpExe;
                }
            }
            else if(!String.IsNullOrEmpty(Environment.GetEnvironmentVariable("ProgramFiles(x86)")))
            {
                if (File.Exists(Environment.GetEnvironmentVariable("ProgramFiles(x86)") + @"\PuTTY\putty.exe"))
                {
                    textBoxPuttyLocation.Text = Environment.GetEnvironmentVariable("ProgramFiles(x86)") + @"\PuTTY\putty.exe";
                    openFileDialog1.InitialDirectory = Environment.GetEnvironmentVariable("ProgramFiles(x86)");
                }

                if (File.Exists(Environment.GetEnvironmentVariable("ProgramFiles(x86)") + @"\PuTTY\pscp.exe"))
                {

                    textBoxPscpLocation.Text = Environment.GetEnvironmentVariable("ProgramFiles(x86)") + @"\PuTTY\pscp.exe";
                }
            }
            else if (!String.IsNullOrEmpty(Environment.GetEnvironmentVariable("ProgramFiles")))
            {
                if (File.Exists(Environment.GetEnvironmentVariable("ProgramFiles") + @"\PuTTY\putty.exe"))
                {
                    textBoxPuttyLocation.Text = Environment.GetEnvironmentVariable("ProgramFiles") + @"\PuTTY\putty.exe";
                    openFileDialog1.InitialDirectory = Environment.GetEnvironmentVariable("ProgramFiles");
                }

                if (File.Exists(Environment.GetEnvironmentVariable("ProgramFiles") + @"\PuTTY\pscp.exe"))
                {
                    textBoxPscpLocation.Text = Environment.GetEnvironmentVariable("ProgramFiles") + @"\PuTTY\pscp.exe";
                }
            }            
            else
            {
                openFileDialog1.InitialDirectory = Application.StartupPath;
            }

            if (String.IsNullOrEmpty(SuperPuTTY.Settings.MinttyExe))
            {
                if (File.Exists(@"C:\cygwin\bin\mintty.exe"))
                {
                    this.textBoxMinttyLocation.Text = @"C:\cygwin\bin\mintty.exe";
                }
                if (File.Exists(@"C:\cygwin64\bin\mintty.exe"))
                {
                    this.textBoxMinttyLocation.Text = @"C:\cygwin64\bin\mintty.exe";
                }
            }
            else
            {
                this.textBoxMinttyLocation.Text = SuperPuTTY.Settings.MinttyExe;
            }
            
            // super putty settings (sessions and layouts)
            if (String.IsNullOrEmpty(SuperPuTTY.Settings.SettingsFolder))
            {
                // Set a default
                string dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "SuperPuTTY");
                if (!Directory.Exists(dir))
                {
                    Log.InfoFormat("Creating default settings dir: {0}", dir);
                    Directory.CreateDirectory(dir);
                }
                this.textBoxSettingsFolder.Text = dir;
            }
            else
            {
                this.textBoxSettingsFolder.Text = SuperPuTTY.Settings.SettingsFolder;
            }
            this.OrigSettingsFolder = SuperPuTTY.Settings.SettingsFolder;

            // tab text
            foreach(String s in Enum.GetNames(typeof(frmSuperPutty.TabTextBehavior)))
            {
                this.comboBoxTabText.Items.Add(s);
            }
            this.comboBoxTabText.SelectedItem = SuperPuTTY.Settings.TabTextBehavior;

            // tab switcher
            ITabSwitchStrategy selectedItem = null;
            foreach (ITabSwitchStrategy strat in TabSwitcher.Strategies)
            {
                this.comboBoxTabSwitching.Items.Add(strat);
                if (strat.GetType().FullName == SuperPuTTY.Settings.TabSwitcher)
                {
                    selectedItem = strat;
                }
            }
            this.comboBoxTabSwitching.SelectedItem = selectedItem ?? TabSwitcher.Strategies[0];

            // activator types
            this.comboBoxActivatorType.Items.Add(typeof(KeyEventWindowActivator).FullName);
            this.comboBoxActivatorType.Items.Add(typeof(CombinedWindowActivator).FullName);
            this.comboBoxActivatorType.Items.Add(typeof(SetFGWindowActivator).FullName);
            this.comboBoxActivatorType.Items.Add(typeof(RestoreWindowActivator).FullName);
            this.comboBoxActivatorType.Items.Add(typeof(SetFGAttachThreadWindowActivator).FullName);
            this.comboBoxActivatorType.SelectedItem = SuperPuTTY.Settings.WindowActivator;

            // search types
            foreach (string name in Enum.GetNames(typeof(SessionTreeview.SearchMode)))
            {
                this.comboSearchMode.Items.Add(name);
            }
            this.comboSearchMode.SelectedItem = SuperPuTTY.Settings.SessionsSearchMode;

            // default layouts
            InitLayouts();

            this.checkSingleInstanceMode.Checked = SuperPuTTY.Settings.SingleInstanceMode;
            this.checkConstrainPuttyDocking.Checked = SuperPuTTY.Settings.RestrictContentToDocumentTabs;
            this.checkRestoreWindow.Checked = SuperPuTTY.Settings.RestoreWindowLocation;
            this.checkExitConfirmation.Checked = SuperPuTTY.Settings.ExitConfirmation;
            this.checkKillChildProcessesOnExit.Checked = SuperPuTTY.Settings.KillChildProcessesOnExit;
            this.checkExpandTree.Checked = SuperPuTTY.Settings.ExpandSessionsTreeOnStartup;
            this.checkMinimizeToTray.Checked = SuperPuTTY.Settings.MinimizeToTray;
            this.checkSessionsTreeShowLines.Checked = SuperPuTTY.Settings.SessionsTreeShowLines;
            this.checkConfirmTabClose.Checked = SuperPuTTY.Settings.MultipleTabCloseConfirmation;
            this.checkEnableControlTabSwitching.Checked = SuperPuTTY.Settings.EnableControlTabSwitching;
            this.checkEnableKeyboardShortcuts.Checked = SuperPuTTY.Settings.EnableKeyboadShortcuts;
            this.btnFont.Font = SuperPuTTY.Settings.SessionsTreeFont;
            this.btnFont.Text = ToShortString(SuperPuTTY.Settings.SessionsTreeFont);
            this.numericUpDownOpacity.Value = (decimal) SuperPuTTY.Settings.Opacity * 100;
            this.checkQuickSelectorCaseSensitiveSearch.Checked = SuperPuTTY.Settings.QuickSelectorCaseSensitiveSearch;
            this.checkShowDocumentIcons.Checked = SuperPuTTY.Settings.ShowDocumentIcons;
            this.checkRestrictFloatingWindows.Checked = SuperPuTTY.Settings.DockingRestrictFloatingWindows;
            this.checkSessionsShowSearch.Checked = SuperPuTTY.Settings.SessionsShowSearch;
            this.checkFilterWhileTyping.Checked = SuperPuTTY.Settings.FilterSessionsOnChange;
            this.checkPuttyEnableNewSessionMenu.Checked = SuperPuTTY.Settings.PuttyPanelShowNewSessionMenu;
            this.checkBoxCheckForUpdates.Checked = SuperPuTTY.Settings.AutoUpdateCheck;
            this.textBoxHomeDirPrefix.Text = SuperPuTTY.Settings.PscpHomePrefix;
            this.textBoxRootDirPrefix.Text = SuperPuTTY.Settings.PscpRootHomePrefix;
            this.checkSessionTreeFoldersFirst.Checked = SuperPuTTY.Settings.SessiontreeShowFoldersFirst;
            this.checkBoxPersistTsHistory.Checked = SuperPuTTY.Settings.PersistCommandBarHistory;
            this.numericUpDown1.Value = SuperPuTTY.Settings.SaveCommandHistoryDays;
            this.suppressPwWarning = true;
            this.checkBoxAllowPuttyPWArg.Enabled = true;
            this.checkBoxAllowPuttyPWArg.Checked = SuperPuTTY.Settings.AllowPlainTextPuttyPasswordArg;
            this.checkBoxAllowPuttyPWArg.Text = "Allow -pw password arg (insecure — prefer keys)";
            this.checkBoxAllowPuttyPWArg.CheckedChanged += CheckBoxAllowPuttyPWArg_CheckedChanged;
            this.suppressPwWarning = false;
            this.textBoxPuttyDefaultParameters.Text = SuperPuTTY.Settings.PuttyDefaultParameters;

            if (SuperPuTTY.IsFirstRun)
            {
                this.ShowIcon = true;
                this.ShowInTaskbar = true;
            }

            // shortcuts
            this.Shortcuts = new BindingList<KeyboardShortcut>();
            foreach (KeyboardShortcut ks in SuperPuTTY.Settings.LoadShortcuts())
            {
                this.Shortcuts.Add(ks);
            }
            this.dataGridViewShortcuts.RowTemplate.Height = 34;
            this.dataGridViewShortcuts.ColumnHeadersHeightSizeMode = DataGridViewColumnHeadersHeightSizeMode.DisableResizing;
            this.dataGridViewShortcuts.ColumnHeadersHeight = 36;
            this.dataGridViewShortcuts.DataSource = this.Shortcuts;
            foreach (DataGridViewRow row in this.dataGridViewShortcuts.Rows)
            {
                row.Height = 34;
            }
            this.colEdit.DefaultCellStyle.Padding = new Padding(2, 3, 2, 3);
            this.colClear.DefaultCellStyle.Padding = new Padding(2, 3, 2, 3);
        }

        private void FixDpiScalingIssues()
        {
            this.colEdit.Width = DpiUtils.ScaleWidth(this.colEdit.Width);
            this.colClear.Width = DpiUtils.ScaleWidth(this.colClear.Width);
        }


        /// <summary>
        /// return the path of the exe. 
        /// return settingValue if it is a valid path, or if searchPath is false, else search and return the default location of pathInProgramFile.
        /// </summary>
        /// <param name="pathInProgramFile">relative path of file (in ProgramFiles or ProgramFiles(x86))</param>
        /// <param name="settingValue">path stored in settings </param>
        /// <param name="searchPath">boolean </param>
        /// <returns>The path of the exe</returns>
        private String getPathExe(String pathInProgramFile, String settingValue, Boolean searchPath)
        {
            if ((!String.IsNullOrEmpty(settingValue) && File.Exists(settingValue)) || !searchPath)
            {
                return settingValue;
            }
            
            if (pathInProgramFile.StartsWith("\\", StringComparison.CurrentCulture))
            {
                if (!String.IsNullOrEmpty(Environment.GetEnvironmentVariable("ProgramFiles(x86)")))
                {
                    if (File.Exists(Environment.GetEnvironmentVariable("ProgramFiles(x86)") + pathInProgramFile))
                    {
                        return Environment.GetEnvironmentVariable("ProgramFiles(x86)") + pathInProgramFile;
                    }
                }

                if (!String.IsNullOrEmpty(Environment.GetEnvironmentVariable("ProgramFiles")))
                {
                    if (File.Exists(Environment.GetEnvironmentVariable("ProgramFiles") + pathInProgramFile))
                    {
                        return Environment.GetEnvironmentVariable("ProgramFiles") + pathInProgramFile;
                    }
                }
            }
            else if (File.Exists(pathInProgramFile)) /* Absolute path */
            {
                return pathInProgramFile;
            }

            return "";
        }


        private void InitLayouts()
        {
            String defaultLayout;
            List<String> layouts = new List<string>();
            if (SuperPuTTY.IsFirstRun)
            {
                layouts.Add(String.Empty);
                // HACK: first time so layouts directory not set yet so layouts don't exist...
                //       preload <AutoRestore> so we can set it as default
                layouts.Add(LayoutData.AutoRestore);

                defaultLayout = LayoutData.AutoRestore;
            }
            else
            {
                layouts.Add(String.Empty);
                // auto restore is in the layouts collection already
                layouts.AddRange(SuperPuTTY.Layouts.Select(layout => layout.Name));

                defaultLayout = SuperPuTTY.Settings.DefaultLayoutName;
            }
            this.comboBoxLayouts.DataSource = layouts;
            this.comboBoxLayouts.SelectedItem = defaultLayout;
            this.OrigDefaultLayoutName = defaultLayout;
        }

        protected override void OnLoad(EventArgs e)
        {
            base.OnLoad(e);
            PositionTerminalColorsGroup();

            this.BeginInvoke(new MethodInvoker(delegate { this.textBoxPuttyLocation.Focus(); }));
        }
       
        private void buttonOk_Click(object sender, EventArgs e)
        {
            List<String> errors = new List<string>();

            if (String.IsNullOrEmpty(textBoxFilezillaLocation.Text) || File.Exists(textBoxFilezillaLocation.Text))
            {
                SuperPuTTY.Settings.FileZillaExe = textBoxFilezillaLocation.Text;
            }

            if (String.IsNullOrEmpty(textBoxWinSCPLocation.Text) || File.Exists(textBoxWinSCPLocation.Text))
            {
                SuperPuTTY.Settings.WinSCPExe = textBoxWinSCPLocation.Text;
            }

            if (String.IsNullOrEmpty(textBoxPscpLocation.Text) || File.Exists(textBoxPscpLocation.Text))
            {
                SuperPuTTY.Settings.PscpExe = textBoxPscpLocation.Text;
            }

            if (String.IsNullOrEmpty(textBoxVNCLocation.Text) || File.Exists(textBoxVNCLocation.Text))
            {
                SuperPuTTY.Settings.VNCExe = textBoxVNCLocation.Text;
            }

            if (String.IsNullOrEmpty(textBoxRDPLocation.Text) || File.Exists(textBoxRDPLocation.Text))
            {
                SuperPuTTY.Settings.RDPExe = textBoxRDPLocation.Text;
            }

            string settingsDir = textBoxSettingsFolder.Text;
            if (String.IsNullOrEmpty(settingsDir) || !Directory.Exists(settingsDir))
            {
                errors.Add("Settings Folder must be set to valid directory");
            }
            else
            {
                SuperPuTTY.Settings.SettingsFolder = settingsDir;
            }

            if (this.comboBoxLayouts.SelectedValue != null)
            {
                SuperPuTTY.Settings.DefaultLayoutName = (string) comboBoxLayouts.SelectedValue;
            }

            if (!String.IsNullOrEmpty(textBoxPuttyLocation.Text) && File.Exists(textBoxPuttyLocation.Text))
            {
                SuperPuTTY.Settings.PuttyExe = textBoxPuttyLocation.Text;
            }
            else
            {
                errors.Insert(0, "PuTTY is required to properly use this application.");
            }

            string mintty = this.textBoxMinttyLocation.Text;
            if (!string.IsNullOrEmpty(mintty) && File.Exists(mintty))
            {
                SuperPuTTY.Settings.MinttyExe = mintty;
            }

            if (errors.Count == 0)
            {
                SuperPuTTY.Settings.SingleInstanceMode = this.checkSingleInstanceMode.Checked;
                SuperPuTTY.Settings.RestrictContentToDocumentTabs = this.checkConstrainPuttyDocking.Checked;
                SuperPuTTY.Settings.MultipleTabCloseConfirmation= this.checkConfirmTabClose.Checked;
                SuperPuTTY.Settings.RestoreWindowLocation = this.checkRestoreWindow.Checked;
                SuperPuTTY.Settings.ExitConfirmation = this.checkExitConfirmation.Checked;
                SuperPuTTY.Settings.KillChildProcessesOnExit = this.checkKillChildProcessesOnExit.Checked;
                SuperPuTTY.Settings.ExpandSessionsTreeOnStartup = this.checkExpandTree.Checked;
                SuperPuTTY.Settings.EnableControlTabSwitching = this.checkEnableControlTabSwitching.Checked;
                SuperPuTTY.Settings.EnableKeyboadShortcuts = this.checkEnableKeyboardShortcuts.Checked;
                SuperPuTTY.Settings.MinimizeToTray = this.checkMinimizeToTray.Checked;
                SuperPuTTY.Settings.TabTextBehavior = (string) this.comboBoxTabText.SelectedItem;
                SuperPuTTY.Settings.TabSwitcher = (string)this.comboBoxTabSwitching.SelectedItem.GetType().FullName;
                SuperPuTTY.Settings.SessionsTreeShowLines = this.checkSessionsTreeShowLines.Checked;
                SuperPuTTY.Settings.SessionsTreeFont = this.btnFont.Font;
                SuperPuTTY.Settings.WindowActivator = (string) this.comboBoxActivatorType.SelectedItem;
                SuperPuTTY.Settings.Opacity = (double) this.numericUpDownOpacity.Value / 100.0;
                SuperPuTTY.Settings.SessionsSearchMode = (string) this.comboSearchMode.SelectedItem;
                SuperPuTTY.Settings.QuickSelectorCaseSensitiveSearch = this.checkQuickSelectorCaseSensitiveSearch.Checked;
                SuperPuTTY.Settings.ShowDocumentIcons = this.checkShowDocumentIcons.Checked;
                SuperPuTTY.Settings.DockingRestrictFloatingWindows = this.checkRestrictFloatingWindows.Checked;
                SuperPuTTY.Settings.SessionsShowSearch = this.checkSessionsShowSearch.Checked;
                SuperPuTTY.Settings.FilterSessionsOnChange = this.checkFilterWhileTyping.Checked;
                SuperPuTTY.Settings.PuttyPanelShowNewSessionMenu = this.checkPuttyEnableNewSessionMenu.Checked;
                SuperPuTTY.Settings.AutoUpdateCheck = this.checkBoxCheckForUpdates.Checked;
                SuperPuTTY.Settings.PscpHomePrefix = this.textBoxHomeDirPrefix.Text;
                SuperPuTTY.Settings.PscpRootHomePrefix = this.textBoxRootDirPrefix.Text;
                SuperPuTTY.Settings.SessiontreeShowFoldersFirst = this.checkSessionTreeFoldersFirst.Checked;
                SuperPuTTY.Settings.PersistCommandBarHistory = this.checkBoxPersistTsHistory.Checked;
                SuperPuTTY.Settings.SaveCommandHistoryDays = (int)this.numericUpDown1.Value;
                bool terminalColorsChanged =
                    pendingTerminalBg != ModernTheme.TerminalBackgroundOverride ||
                    pendingTerminalFg != ModernTheme.TerminalForegroundOverride;

                SuperPuTTY.Settings.AllowPlainTextPuttyPasswordArg = this.checkBoxAllowPuttyPWArg.Checked;
                SuperPuTTY.Settings.PuttyDefaultParameters = this.textBoxPuttyDefaultParameters.Text;
                if (SuperPuTTY.AppConfig != null && chkCrashRecovery != null)
                {
                    SuperPuTTY.AppConfig.CrashRecoveryEnabled = chkCrashRecovery.Checked;
                    SuperPuTTY.AppConfig.CrashRecoveryIntervalSeconds = (int)numRecoveryInterval.Value;
                    SuperPuTTY.SaveAppConfig();
                }
                ModernTheme.SetTerminalColors(pendingTerminalBg, pendingTerminalFg, persist: true);

                if (terminalColorsChanged)
                {
                    try
                    {
                        int updated = PuttyDataHelper.ApplyColorsToPuttyProfiles(pendingTerminalBg, pendingTerminalFg, allProfiles: true);
                        SuperPuTTY.ReportStatus($"Terminal colors updated across {updated} PuTTY profile(s) — reconnect or open a new tab to apply.");
                    }
                    catch (Exception ex)
                    {
                        Log.Warn("Failed to sync terminal colors to PuTTY profiles.", ex);
                    }
                }

                // save shortcuts
                KeyboardShortcut[] shortcuts = new KeyboardShortcut[this.Shortcuts.Count];
                this.Shortcuts.CopyTo(shortcuts, 0);
                SuperPuTTY.Settings.UpdateFromShortcuts(shortcuts);

                SuperPuTTY.Settings.Save();

                // @TODO - move this to a better place...maybe event handler after opening
                if (OrigSettingsFolder != SuperPuTTY.Settings.SettingsFolder)
                {
                    SuperPuTTY.LoadLayouts();
                    SuperPuTTY.LoadSessions();
                }
                else if (OrigDefaultLayoutName != SuperPuTTY.Settings.DefaultLayoutName)
                {
                    SuperPuTTY.LoadLayouts();
                }

                DialogResult = DialogResult.OK;
            }
            else
            {
                StringBuilder sb = new StringBuilder();
                foreach (string s in errors)
                {
                    sb.Append(s).AppendLine().AppendLine();
                }
                if (MessageBox.Show(sb.ToString(), "Errors", MessageBoxButtons.RetryCancel, MessageBoxIcon.Question) == DialogResult.Cancel)
                {
                    DialogResult = DialogResult.Cancel;
                }
            }
        }

        private void buttonBrowse_Click(object sender, EventArgs e)
        {
            openFileDialog1.Filter = "PuTTY|putty.exe|KiTTY|kitty*.exe";
            openFileDialog1.FileName = "putty.exe";
            if (File.Exists(textBoxPuttyLocation.Text))
            {
                openFileDialog1.FileName = Path.GetFileName(textBoxPuttyLocation.Text);
                openFileDialog1.InitialDirectory = Path.GetDirectoryName(textBoxPuttyLocation.Text);
                openFileDialog1.FilterIndex = openFileDialog1.FileName.ToLower().StartsWith("putty") ? 1 : 2;
            }
            if (openFileDialog1.ShowDialog(this) == DialogResult.OK)
            {
                if (!String.IsNullOrEmpty(openFileDialog1.FileName))
                    textBoxPuttyLocation.Text = openFileDialog1.FileName;
            }            
        }

        private void buttonBrowsePscp_Click(object sender, EventArgs e)
        {
            dialogBrowseExe("PScp|pscp.exe;kscp.exe", "pscp.exe", textBoxPscpLocation);
        }

        private void btnBrowseMintty_Click(object sender, EventArgs e)
        {
            dialogBrowseExe("MinTTY|mintty.exe", "mintty.exe", textBoxMinttyLocation);
        }

        private void buttonBrowseFilezilla_Click(object sender, EventArgs e)
        {
            dialogBrowseExe("filezilla|filezilla.exe", "filezilla.exe", textBoxFilezillaLocation);
        }

        private void buttonBrowseWinSCP_Click(object sender, EventArgs e)
        {
            dialogBrowseExe("WinSCP|WinSCP.exe", "WinSCP.exe", textBoxWinSCPLocation);
        }

        private void btnBrowseVNC_Click(object sender, EventArgs e)
        {
            dialogBrowseExe("tvnviewer|tvnviewer.exe;vncviewer.exe;vncviewer64.exe", "tvnviewer.exe", textBoxVNCLocation);
        }

        private void btnBrowseRDP_Click(object sender, EventArgs e)
        {
            dialogBrowseExe("RDP Client|mstsc.exe;wfreerdp.exe", "mstsc.exe", textBoxRDPLocation);
        }

        private void dialogBrowseExe(String filter, string filename, TextBox textbox)
        {
            openFileDialog1.Filter = filter;
            openFileDialog1.FileName = filename;

            if (File.Exists(textbox.Text))
            {
                openFileDialog1.InitialDirectory = Path.GetDirectoryName(textbox.Text);
            }
            if (openFileDialog1.ShowDialog(this) == DialogResult.OK)
            {
                if (!String.IsNullOrEmpty(openFileDialog1.FileName))
                    textbox.Text = openFileDialog1.FileName;
            }

        }

        //Search automatically the path of FileZilla when doubleClick when it is empty
        private void textBoxFilezillaLocation_DoubleClick(object sender, EventArgs e)
        {
            textBoxFilezillaLocation.Text = getPathExe(@"\FileZilla FTP Client\filezilla.exe", SuperPuTTY.Settings.FileZillaExe, true);
        }

        //Search automatically the path of WinSCP when doubleClick when it is empty
        private void textBoxWinSCPLocation_DoubleClick(object sender, EventArgs e)
        {
            textBoxWinSCPLocation.Text = getPathExe(@"\WinSCP\WinSCP.exe", SuperPuTTY.Settings.WinSCPExe, true);
        }

        //Search automatically the path of VNC when doubleClick when it is empty
        private void textBoxVNCLocation_DoubleClick(object sender, EventArgs e)
        {
            textBoxVNCLocation.Text = getPathExe(@"\TightVNC\tvnviewer.exe", SuperPuTTY.Settings.VNCExe, true);
        }

        //Search automatically the path of RDP when doubleClick when it is empty
        private void textBoxRDPLocation_DoubleClick(object sender, EventArgs e)
        {
            textBoxRDPLocation.Text = getPathExe(Environment.ExpandEnvironmentVariables("%systemroot%\\system32\\mstsc.exe"), SuperPuTTY.Settings.RDPExe, true);
        }


        /// <summary>
        /// Check that putty.exe is configured by the user. If not, prompt the user to install/select it.
        /// </summary>
        public static void PuttyCheck()
        {
            if (String.IsNullOrEmpty(SuperPuTTY.Settings.PuttyExe) || !File.Exists(SuperPuTTY.Settings.PuttyExe))
            {
                // Try importing existing PuTTY path from legacy registry settings first
                SuperPuTTY.Settings.ImportFromRegistry();
                dlgFindPutty dialog = new dlgFindPutty();
                if (dialog.ShowDialog(SuperPuTTY.MainForm) == DialogResult.Cancel)
                {
                    System.Environment.Exit(1);
                }
            }

            if (String.IsNullOrEmpty(SuperPuTTY.Settings.PuttyExe))
            {
                MessageBox.Show("Cannot find PuTTY installation. Please install PuTTY from https://www.chiark.greenend.org.uk/~sgtatham/putty/latest.html (or run `winget install PuTTY.PuTTY`) and select putty.exe in Options.",
                    "PuTTY Not Found", MessageBoxButtons.OK, MessageBoxIcon.Error);
                Application.Exit();
                System.Environment.Exit(1);
            }

            if (SuperPuTTY.IsFirstRun && SuperPuTTY.Sessions.Count == 0)
            {
                // first run, got nothing...try to import from registry
                SuperPuTTY.ImportSessionsFromSuperPutty1030();
            }
        }

        private void buttonBrowseLayoutsFolder_Click(object sender, EventArgs e)
        {
            if (this.folderBrowserDialog.ShowDialog(this) == DialogResult.OK) 
            {
                this.textBoxSettingsFolder.Text = this.folderBrowserDialog.SelectedPath;
            }
        }

        private void buttonCancel_Click(object sender, EventArgs e)
        {
            this.Close();
        }

        private void btnFont_Click(object sender, EventArgs e)
        {
            this.fontDialog.Font = this.btnFont.Font;
            if (this.fontDialog.ShowDialog(this) == DialogResult.OK)
            {
                this.btnFont.Font = this.fontDialog.Font;
                this.btnFont.Text = ToShortString(this.fontDialog.Font);
            }
        }

        private void dataGridViewShortcuts_CellClick(object sender, DataGridViewCellEventArgs e)
        {
            if (e.RowIndex == -1 || e.ColumnIndex == -1) { return; }

            Log.InfoFormat("Shortcuts grid click: row={0}, col={1}", e.RowIndex, e.ColumnIndex);
            DataGridViewColumn col = this.dataGridViewShortcuts.Columns[e.ColumnIndex];
            DataGridViewRow row = this.dataGridViewShortcuts.Rows[e.RowIndex];
            KeyboardShortcut ks = (KeyboardShortcut) row.DataBoundItem;

            if (col == colEdit)
            {
                KeyboardShortcutEditor editor = new KeyboardShortcutEditor
                {
                    StartPosition = FormStartPosition.CenterParent
                };
                if (DialogResult.OK == editor.ShowDialog(this, ks))
                {
                    this.Shortcuts.ResetItem(this.Shortcuts.IndexOf(ks));
                    Log.InfoFormat("Edited shortcut: {0}", ks);
                }
            }
            else if (col == colClear)
            {
                ks.Clear();
                this.Shortcuts.ResetItem(this.Shortcuts.IndexOf(ks));
                Log.InfoFormat("Cleared shortcut: {0}", ks);
            }
        }

        private void CheckBoxAllowPuttyPWArg_CheckedChanged(object sender, EventArgs e)
        {
            if (suppressPwWarning || !this.checkBoxAllowPuttyPWArg.Checked)
            {
                return;
            }

            DialogResult confirm = MessageBox.Show(
                this,
                "Enabling -pw allows plaintext passwords to be passed on the PuTTY command line (and stored in Sessions.XML if saved in Extra Arguments).\n\n" +
                "Other local processes can inspect command-line arguments. Logs inside SuperPutty Pro will remain redacted.\n\n" +
                "Enable -pw password arguments anyway?",
                "Security Warning — Allow -pw",
                MessageBoxButtons.YesNo,
                MessageBoxIcon.Warning,
                MessageBoxDefaultButton.Button2);

            if (confirm != DialogResult.Yes)
            {
                suppressPwWarning = true;
                this.checkBoxAllowPuttyPWArg.Checked = false;
                suppressPwWarning = false;
            }
        }

        private void InitCrashRecoveryGroup()
        {
            var groupRecovery = new GroupBox
            {
                Text = "Crash Recovery",
                Location = new Point(3, 276),
                Size = new Size(610, 68),
                Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right,
                Padding = new Padding(10, 6, 10, 6)
            };

            var flow = new FlowLayoutPanel
            {
                Dock = DockStyle.Fill,
                FlowDirection = FlowDirection.LeftToRight,
                WrapContents = true
            };

            chkCrashRecovery = new CheckBox
            {
                Text = "Enable Crash Recovery journal (reopen tabs after crash / OS restart)",
                AutoSize = true,
                Checked = SuperPuTTY.AppConfig?.CrashRecoveryEnabled ?? true,
                Margin = new Padding(2, 6, 16, 2)
            };

            var lblInterval = new Label
            {
                Text = "Heartbeat (sec):",
                AutoSize = true,
                Margin = new Padding(2, 8, 4, 2)
            };

            numRecoveryInterval = new NumericUpDown
            {
                Minimum = 10,
                Maximum = 300,
                Value = Math.Clamp(SuperPuTTY.AppConfig?.CrashRecoveryIntervalSeconds ?? 30, 10, 300),
                Width = 60,
                Margin = new Padding(0, 4, 2, 2)
            };

            flow.Controls.Add(chkCrashRecovery);
            flow.Controls.Add(lblInterval);
            flow.Controls.Add(numRecoveryInterval);
            groupRecovery.Controls.Add(flow);
            this.tabPageAdvanced.Controls.Add(groupRecovery);
        }

        private bool terminalColorsPositioned;

        private void InitTerminalColorsGroup()
        {
            pendingTerminalBg = ModernTheme.TerminalBackgroundOverride;
            pendingTerminalFg = ModernTheme.TerminalForegroundOverride;

            groupTerminalColors = new GroupBox
            {
                Text = "Terminal Colors",
                Name = "groupTerminalColors",
                TabIndex = 45,
                Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right,
                Padding = new Padding(8, 4, 8, 6)
            };

            var flow = new FlowLayoutPanel
            {
                Dock = DockStyle.Fill,
                FlowDirection = FlowDirection.LeftToRight,
                WrapContents = true,
                AutoScroll = false,
                Margin = Padding.Empty
            };

            var lblBg = new Label { AutoSize = true, Text = "Background:", Margin = new Padding(2, 7, 4, 2) };
            swatchTerminalBg = new Panel
            {
                Size = new Size(24, 22),
                BorderStyle = BorderStyle.FixedSingle,
                Cursor = Cursors.Hand,
                Margin = new Padding(2, 3, 4, 2)
            };
            lblTerminalBgHex = new Label { AutoSize = true, MinimumSize = new Size(56, 0), Margin = new Padding(2, 7, 4, 2) };
            var btnPickBg = new Button { Text = "Pick...", AutoSize = true, MinimumSize = new Size(56, 26), Margin = new Padding(2, 1, 3, 2) };
            var btnResetBg = new Button { Text = "Reset", AutoSize = true, MinimumSize = new Size(54, 26), Margin = new Padding(2, 1, 14, 2) };

            var lblFg = new Label { AutoSize = true, Text = "Text:", Margin = new Padding(2, 7, 4, 2) };
            swatchTerminalFg = new Panel
            {
                Size = new Size(24, 22),
                BorderStyle = BorderStyle.FixedSingle,
                Cursor = Cursors.Hand,
                Margin = new Padding(2, 3, 4, 2)
            };
            lblTerminalFgHex = new Label { AutoSize = true, MinimumSize = new Size(56, 0), Margin = new Padding(2, 7, 4, 2) };
            var btnPickFg = new Button { Text = "Pick...", AutoSize = true, MinimumSize = new Size(56, 26), Margin = new Padding(2, 1, 3, 2) };
            var btnResetFg = new Button { Text = "Reset", AutoSize = true, MinimumSize = new Size(54, 26), Margin = new Padding(2, 1, 14, 2) };

            var btnApplyPutty = new Button { Text = "Apply to PuTTY...", AutoSize = true, MinimumSize = new Size(124, 26), Margin = new Padding(2, 1, 2, 2) };

            EventHandler pickBg = (s, e) =>
            {
                using var cd = new ColorDialog { FullOpen = true, Color = pendingTerminalBg ?? ModernTheme.EffectiveTerminalBackground };
                if (cd.ShowDialog(this) == DialogResult.OK)
                {
                    pendingTerminalBg = cd.Color;
                    RefreshColorSwatches();
                }
            };
            EventHandler pickFg = (s, e) =>
            {
                using var cd = new ColorDialog { FullOpen = true, Color = pendingTerminalFg ?? ModernTheme.EffectiveTerminalForeground };
                if (cd.ShowDialog(this) == DialogResult.OK)
                {
                    pendingTerminalFg = cd.Color;
                    RefreshColorSwatches();
                }
            };

            swatchTerminalBg.Click += pickBg;
            btnPickBg.Click += pickBg;
            btnResetBg.Click += (s, e) => { pendingTerminalBg = null; RefreshColorSwatches(); };

            swatchTerminalFg.Click += pickFg;
            btnPickFg.Click += pickFg;
            btnResetFg.Click += (s, e) => { pendingTerminalFg = null; RefreshColorSwatches(); };

            btnApplyPutty.Click += (s, e) =>
            {
                DialogResult choice = MessageBox.Show(
                    this,
                    "Apply these Background / Text colors to PuTTY's saved registry profiles (Colour2 / Colour0)?\n\n" +
                    "• Yes = Apply to ALL saved PuTTY profiles\n" +
                    "• No = Apply to 'Default Settings' only\n" +
                    "• Cancel = Do not modify PuTTY profiles\n\n" +
                    "Note: New or reconnected PuTTY tabs will display the updated colors.",
                    "Apply Terminal Colors to PuTTY",
                    MessageBoxButtons.YesNoCancel,
                    MessageBoxIcon.Question);

                if (choice == DialogResult.Cancel) return;

                try
                {
                    bool all = choice == DialogResult.Yes;
                    int count = PuttyDataHelper.ApplyColorsToPuttyProfiles(pendingTerminalBg, pendingTerminalFg, all);
                    ModernTheme.SetTerminalColors(pendingTerminalBg, pendingTerminalFg, persist: true);
                    MessageBox.Show(this, $"Updated {count} PuTTY profile(s).\nReconnect or open a new PuTTY tab to see the new colors.",
                        "Terminal Colors Applied", MessageBoxButtons.OK, MessageBoxIcon.Information);
                }
                catch (Exception ex)
                {
                    MessageBox.Show(this, "Could not update PuTTY profiles:\n" + ex.Message,
                        "Terminal Colors Error", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                }
            };

            this.toolTip.SetToolTip(btnApplyPutty, "Writes Colour2 (Background) and Colour0 (Foreground) to PuTTY/KiTTY registry profiles for new or reconnected tabs.");
            flow.Controls.AddRange(new Control[]
            {
                lblBg, swatchTerminalBg, lblTerminalBgHex, btnPickBg, btnResetBg,
                lblFg, swatchTerminalFg, lblTerminalFgHex, btnPickFg, btnResetFg,
                btnApplyPutty
            });

            groupTerminalColors.Controls.Add(flow);
            this.tabPageGUI.Controls.Add(groupTerminalColors);
            this.tabControl.SelectedIndexChanged += (s, e) =>
            {
                if (!terminalColorsPositioned && this.tabControl.SelectedTab == this.tabPageGUI)
                {
                    PositionTerminalColorsGroup();
                }
            };
            groupTerminalColors.BringToFront();
            RefreshColorSwatches();
        }

        private void PositionTerminalColorsGroup()
        {
            if (groupTerminalColors == null || this.tabPageGUI.IsDisposed) return;

            int left = this.groupBox9.Left;
            int right = Math.Max(this.groupBox3.Right, this.tabPageGUI.ClientSize.Width - 6);
            int width = Math.Max(300, right - left);
            int top = Math.Max(this.groupBox9.Bottom, this.groupBox3.Bottom) + 10;

            // Measure wrapped FlowLayoutPanel height at final post-DPI width.
            Control flow = groupTerminalColors.Controls[0];
            int contentHeight = flow.GetPreferredSize(new Size(Math.Max(200, width - 20), 0)).Height;
            int height = Math.Max(64, contentHeight + 30);

            groupTerminalColors.SetBounds(left, top, width, height);
            groupTerminalColors.BringToFront();

            int requiredTabPageHeight = groupTerminalColors.Bottom + 12;
            int currentTabPageHeight = this.tabPageGUI.ClientSize.Height;
            if (requiredTabPageHeight > currentTabPageHeight)
            {
                this.ClientSize = new Size(
                    this.ClientSize.Width,
                    this.ClientSize.Height + (requiredTabPageHeight - currentTabPageHeight));
            }

            // Re-apply right edge and height once dialog has resized.
            groupTerminalColors.Width = Math.Max(300, this.tabPageGUI.ClientSize.Width - left - 6);
            int finalContentH = flow.GetPreferredSize(new Size(Math.Max(200, groupTerminalColors.Width - 20), 0)).Height;
            groupTerminalColors.Height = Math.Max(64, finalContentH + 30);
            terminalColorsPositioned = true;
            RefreshColorSwatches();
        }

        private void RefreshColorSwatches()
        {
            if (swatchTerminalBg == null) return;
            Color bg = pendingTerminalBg ?? ModernTheme.EffectiveTerminalBackground;
            Color fg = pendingTerminalFg ?? ModernTheme.EffectiveTerminalForeground;
            swatchTerminalBg.BackColor = bg;
            swatchTerminalFg.BackColor = fg;
            lblTerminalBgHex.Text = pendingTerminalBg.HasValue ? ColorTranslator.ToHtml(bg) : "Theme";
            lblTerminalFgHex.Text = pendingTerminalFg.HasValue ? ColorTranslator.ToHtml(fg) : "Theme";
        }

        static string ToShortString(Font font)
        {
            return String.Format("{0}, {1} pt, {2}", font.FontFamily.Name, font.Size, font.Style);
        }       
    }

}
