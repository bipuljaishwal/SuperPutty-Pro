/*
 * Copyright (c) 2009 - 2015 Jim Radford http://www.jimradford.com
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
using System.Collections.Generic;
using System.ComponentModel;
using System.Drawing;
using System.Text;
using System.Windows.Forms;
using System.Diagnostics;
using System.IO;
using WeifenLuo.WinFormsUI.Docking;
using SuperPutty.Data;
using log4net;
using System.Runtime.InteropServices;
using SuperPutty.Utils;
using SuperPuTTY.Scripting;
using System.Configuration;
using System.Linq;
using SuperPutty.Gui;
using log4net.Core;
using System.Text.RegularExpressions;
using System.Runtime.Serialization.Json;
using System.Threading;

namespace SuperPutty
{
    public partial class frmSuperPutty : Form
    {
        private static readonly ILog Log = LogManager.GetLogger(typeof(frmSuperPutty));

        private static string XmlEditor = ConfigurationManager.AppSettings["SuperPuTTY.XmlEditor"];

        internal DockPanel DockPanel { get; private set; }

        public ToolWindowDocument CurrentPanel { get; set; }

        private SingletonToolWindowHelper<SessionTreeview> sessions;
        private SingletonToolWindowHelper<LayoutsList> layouts;
        private SingletonToolWindowHelper<Log4netLogViewer> logViewer;
        private SingletonToolWindowHelper<SessionDetail> sessionDetail;

        private TextBoxFocusHelper tbFocusHelperHost;
        private TextBoxFocusHelper tbFocusHelperUserName;
        private TextBoxFocusHelper tbFocusHelperPassword;
        private frmDocumentSelector sendCommandsDocumentSelector;

        private NativeMethods.LowLevelKMProc llkp;
        //private NativeMethods.LowLevelKMProc llmp;
        private static IntPtr kbHookID = IntPtr.Zero;
        private static IntPtr mHookID = IntPtr.Zero;
        private bool forceClose;
        private FormWindowState lastNonMinimizedWindowState = FormWindowState.Normal;
        private Rectangle lastNormalDesktopBounds;
        private ChildWindowFocusHelper focusHelper;
        int commandMRUIndex = -1;

        private readonly TabSwitcher tabSwitcher;
        private readonly ViewState fullscreenViewState;

        private Dictionary<Keys, SuperPuttyAction> shortcuts = new Dictionary<Keys, SuperPuttyAction>();

        private ImageListPopup imgPopup = null;

        /// <summary>A collection containing send command history</summary>
        private SortableBindingList<HistoryEntry> tsCommandHistory = new SortableBindingList<HistoryEntry>();

        /// <summary>The main SuperPuTTY application form</summary>
        public frmSuperPutty()
        {
            // Verify Putty is set; Prompt user if necessary; exit otherwise
            dlgFindPutty.PuttyCheck();

            InitializeComponent();
            ApplyBrandIcon();

            this.DockPanel.Theme = ModernTheme.CreateDockPanelTheme();

            FixDpiScalingIssues();

            // Enforce exact row order: Menu (Row 0) -> Connect (Row 1) -> Commands (Row 2)
            this.EnforceToolbarRowOrder();

            this.DoubleBuffered = true;
            this.SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint, true);
            this.SuspendLayout();

            // Apply modern theme & add View -> Theme submenu
            this.InitializeThemeMenu();
            this.InitializeModernShell();
            ModernTheme.ApplyTheme(this);
            ModernTheme.ThemeChanged += ModernTheme_ThemeChanged;
            this.HandleCreated += (s, e) => ModernTheme.ApplyDwmWindowStyle(this, ModernTheme.Palette.IsDark);
            this.Deactivate += (s, e) =>
            {
                if (!SuperPuTTY.Settings.AlwaysOnTop && this.TopMost)
                {
                    this.TopMost = false;
                }
            };
            this.FormClosed += (s, e) => ModernTheme.ThemeChanged -= ModernTheme_ThemeChanged;
            this.ResumeLayout(false);

            if (this.DesignMode) return;

            // setup connection bar
            this.tbTxtBoxPassword.TextBox.PasswordChar = '*';
            this.RefreshConnectionToolbarData();

            // version in status bar
            this.toolStripStatusLabelVersion.Text = SuperPuTTY.Version;

            // tool windows
            this.sessions = new SingletonToolWindowHelper<SessionTreeview>("Sessions", this.DockPanel, null, x => new SessionTreeview(x.DockPanel));
            this.layouts = new SingletonToolWindowHelper<LayoutsList>("Layouts", this.DockPanel);
            this.logViewer = new SingletonToolWindowHelper<Log4netLogViewer>("Log Viewer", this.DockPanel, null, null, this.showLogViewerToolStripMenuItem);
            this.sessionDetail = new SingletonToolWindowHelper<SessionDetail>("Session Detail", this.DockPanel, this.sessions,
                                                                              x => {
                                                                                  return new SessionDetail(x.InitializerResource as SingletonToolWindowHelper<SessionTreeview>);
                                                                              });

            // for toolbar
            this.tbFocusHelperHost = new TextBoxFocusHelper(this.tbTxtBoxHost.TextBox);
            this.tbFocusHelperUserName = new TextBoxFocusHelper(this.tbTxtBoxLogin.TextBox);
            this.tbFocusHelperPassword = new TextBoxFocusHelper(this.tbTxtBoxPassword.TextBox);
            this.sendCommandsDocumentSelector = new frmDocumentSelector(this.DockPanel) {Owner = this};

            // Send Command toolbar history
            PropertyDescriptor pd = TypeDescriptor.GetProperties(typeof(HistoryEntry))["TimeStamp"];
            ((IBindingList)tsCommandHistory).ApplySort(pd, ListSortDirection.Descending);

            tsSendCommandCombo.ComboBox.DisplayMember = "Command";
            tsSendCommandCombo.ComboBox.ValueMember = "Command";            
            tsSendCommandCombo.ComboBox.DataSource = tsCommandHistory;

            // load saved history
            if(SuperPuTTY.Settings.PersistCommandBarHistory)
                tsCommandHistory.DeserializeXML(SuperPuTTY.Settings.CommandBarHistory);

            tsSendCommandCombo.SelectedIndex = -1;

            tsCommandHistory.ListChanged += TsCommandHistory_ListChanged;
           
            // Hook into status
            SuperPuTTY.StatusEvent += new Action<string>(delegate(String msg) { this.toolStripStatusLabelMessage.Text = msg; });
            SuperPuTTY.ReportStatus("Ready");


            // Wire Edit Session Vault Reference dropdown to the active unlocked Vault.
            dlgEditSession.VaultReferenceProvider = () =>
            {
                var v = GetActiveVault();
                if (!v.IsUnlocked) return Array.Empty<string>();
                return v.ListEntries().Select(e => e.ReferenceId).ToList();
            };

            // Check for updates silently after render — GitHub/standalone builds only (never Microsoft Store/MSIX).
            bool isStoreBuild = AppPackageDetector.IsStorePackaged();
            if (isStoreBuild)
            {
                this.checkForUpdatesToolStripMenuItem.Visible = false;
            }
            else if (SuperPuTTY.Settings.AutoUpdateCheck)
            {
#if DEBUG
                Log.Info("Automatic Update Check Disabled in DEBUG mode");
#else
                this.Shown += (s, e) =>
                {
                    var updateTimer = new System.Windows.Forms.Timer { Interval = 4000 };
                    updateTimer.Tick += async (ts, te) =>
                    {
                        updateTimer.Stop();
                        updateTimer.Dispose();
                        if (!this.IsDisposed)
                        {
                            await CheckForUpdatesSilentlyAsync();
                        }
                    };
                    updateTimer.Start();
                };
#endif
            }
            // Hook into LayoutChanging/Changed
            SuperPuTTY.LayoutChanging += new EventHandler<LayoutChangedEventArgs>(SuperPuTTY_LayoutChanging);

            // Low-Level Mouse and Keyboard hooks
            llkp = KBHookCallback;
            kbHookID = SetKBHook(llkp);
            //llmp = MHookCallback;
            //mHookID = SetMHook(llmp);

            this.focusHelper = new ChildWindowFocusHelper(this);
            this.focusHelper.Start();

            // Restore window location and size
            if (SuperPuTTY.Settings.RestoreWindowLocation)
            {
                FormUtils.RestoreFormPositionAndState(this, SuperPuTTY.Settings.WindowPosition, SuperPuTTY.Settings.WindowState);
            }

            this.ResizeEnd += new EventHandler(frmSuperPutty_ResizeEnd);

            // tab switching
            this.tabSwitcher = new TabSwitcher(this.DockPanel);

            // full screen
            this.fullscreenViewState = new ViewState(this);

            // Apply Settings
            this.ApplySettings();
            this.ApplySettingsToToolbars();

            // Re-enforce exact row order after ApplySettingsToToolbars
            this.EnforceToolbarRowOrder();

            this.DockPanel.ContentAdded += DockPanel_ContentAdded;
            this.DockPanel.ContentRemoved += DockPanel_ContentRemoved;

            this.tsCommands.ImageList = SuperPuTTY.ImagesWithStop;
            this.toolStripButtonChooseIconGroup.ImageKey = "stop";

            // Phase 1: Wire 2-char snippet autocomplete onto legacy Send Commands toolbar combo as well.
            InitializeToolbarSnippetAutocomplete();
            // Phase 1: Initialize crash recovery journal (checked cleanly right after splash layout load).
            InitializeCrashRecovery();
            // Phase 3: Initialize local SQLite FTS5 activity audit history (redacts secrets pre-insert).
            InitializeActivityAudit();
            // Phase 4: Subscribe to session saves for opt-in zero-knowledge Cloud Auto-Sync.
            SuperPuTTY.SessionsSaved += OnSessionsSavedAutoSync;
            // Phase 2: Initialize Vault idle/lock/sleep auto-lock monitor and opt-in DPAPI login auto-unlock.
            InitializeVaultAutoLockAndAutoUnlock();
        }

        private TerminalTabBar terminalTabBar;
        private ToolStripMenuItem themeMenuRoot;
        private ToolStripButton btnModernSessionManager;
        private ToolStripButton btnModernImportPutty;
        private ToolStripButton btnHeaderUpdateAvailable;
        private SuperPutty.Core.Updates.ReleaseMetadata pendingUpdateRelease;

        private void InitializeModernShell()
        {
            // Suppress redundant DockPanel document tab strip in favor of Windows Terminal-style tab bar
            this.DockPanel.DocumentStyle = DocumentStyle.DockingSdi;
            this.DockPanel.ShowDocumentIcon = false;

            // Add Windows Terminal-style Tab Bar at top of ContentPanel
            terminalTabBar = new TerminalTabBar(this.DockPanel);
            terminalTabBar.NewTabRequested += (s, e) => OpenSessionManagerDialog();
            terminalTabBar.OpenSessionManagerRequested += (s, e) => OpenSessionManagerDialog();
            terminalTabBar.ImportFromPuttyRequested += (s, e) => OpenImportFromPuttyDialog();
            terminalTabBar.ToggleSessionsPaneRequested += (s, e) =>
            {
                if (this.sessions != null) this.sessions.ShowWindow(DockState.DockLeft);
            };
            this.toolStripContainer1.ContentPanel.Controls.Add(terminalTabBar);
            terminalTabBar.BringToFront();

            // Phase 1: Modern Broadcast Command Bar (hidden by default; toggle with Ctrl+Shift+B or View menu).
            broadcastBar = new BroadcastBarControl();
            broadcastBar.ArmedChanged += (s, e) =>
            {
                if (!broadcastBar.IsArmed || !broadcastBar.Visible)
                {
                    prodBroadcastConfirmedForSession = false;
                }
                terminalTabBar.ShowBroadcastToggles = broadcastBar.Visible;
                RefreshBroadcastTargetCounts();
            };
            broadcastBar.ScopeChanged += (s, e) => RefreshBroadcastTargetCounts();
            broadcastBar.EnableAllRequested += (s, e) => SetAllTabsBroadcast(true);
            broadcastBar.DisableAllRequested += (s, e) => SetAllTabsBroadcast(false);
            broadcastBar.InvertRequested += (s, e) => InvertAllTabsBroadcast();
            broadcastBar.SendCommandRequested += async (s, cmd) => await ExecuteBroadcastCommandAsync(cmd, appendNewline: true);
            broadcastBar.SnippetExecuteRequested += async (s, snippet) => await ExecuteSnippetAsync(snippet, broadcast: true);
            terminalTabBar.BroadcastToggleClicked += (s, doc) =>
            {
                RefreshBroadcastTargetCounts();
                MarkWorkspaceDirty();
            };
            this.toolStripContainer1.ContentPanel.Controls.Add(broadcastBar);
            this.DockPanel.BringToFront();

            // Add Session Manager & Import from PuTTY to File menu
            ToolStripMenuItem miSessionMgr = new ToolStripMenuItem("Session &Manager...");
            miSessionMgr.ShortcutKeys = Keys.Control | Keys.Shift | Keys.M;
            miSessionMgr.Click += (s, e) => OpenSessionManagerDialog();

            ToolStripMenuItem miImportPutty = new ToolStripMenuItem("&Import from PuTTY...");
            miImportPutty.Click += (s, e) => OpenImportFromPuttyDialog();

            this.fileToolStripMenuItem.DropDownItems.Insert(0, new ToolStripSeparator());
            this.fileToolStripMenuItem.DropDownItems.Insert(0, miImportPutty);
            this.fileToolStripMenuItem.DropDownItems.Insert(0, miSessionMgr);

            // Add crisp modern icon buttons to Connect toolbar
            btnModernSessionManager = new ToolStripButton("Sessions")
            {
                DisplayStyle = ToolStripItemDisplayStyle.ImageAndText,
                ToolTipText = "Open Session Manager (Ctrl+Shift+M)",
                Margin = new Padding(4, 0, 2, 0)
            };
            btnModernSessionManager.Click += (s, e) => OpenSessionManagerDialog();

            btnModernImportPutty = new ToolStripButton("Import PuTTY")
            {
                DisplayStyle = ToolStripItemDisplayStyle.ImageAndText,
                ToolTipText = "Import saved sessions from PuTTY",
                Margin = new Padding(2, 0, 6, 0)
            };
            btnModernImportPutty.Click += (s, e) => OpenImportFromPuttyDialog();

            this.tsConnect.Items.Insert(0, new ToolStripSeparator());
            this.tsConnect.Items.Insert(0, btnModernImportPutty);
            this.tsConnect.Items.Insert(0, btnModernSessionManager);

            ApplyModernToolbarIcons();
        }

        private void EnforceToolbarRowOrder()
        {
            ToolStripPanel top = this.toolStripContainer1.TopToolStripPanel;
            top.SuspendLayout();
            top.Join(this.menuStrip1, 0);
            top.Join(this.tsConnect, 1);
            top.Join(this.tsCommands, 2);
            top.ResumeLayout(true);
        }

        private void ApplyModernToolbarIcons()
        {
            ModernPalette p = ModernTheme.Palette;
            bool darkChrome = p.IsDark || p.Mode == ModernThemeMode.SlateBlue;
            Color iconFg = darkChrome ? Color.FromArgb(228, 236, 248) : p.TextPrimary;

            if (btnModernSessionManager != null)
            {
                btnModernSessionManager.Image = ModernIcons.CreateSearchIcon(16, iconFg);
            }
            if (btnModernImportPutty != null)
            {
                btnModernImportPutty.Image = ModernIcons.CreateImportIcon(16, p.Accent);
            }
            if (this.tbBtnConnect != null)
            {
                this.tbBtnConnect.Image = ModernIcons.CreateConnectIcon(16, p.Accent);
            }
            if (this.toolStripButtonClearFields != null)
            {
                this.toolStripButtonClearFields.Image = ModernIcons.CreateCloseIcon(16, iconFg);
            }
        }

        private DialogResult ShowModalSafely(Func<DialogResult> showModal)
        {
            bool restoreTopMost = this.TopMost;
            if (restoreTopMost)
            {
                // Lower TopMost while any modal dialog is open so the dialog can never hide behind
                // a disabled MainForm (freezing input) or trap other windows behind the app.
                this.TopMost = false;
            }

            try
            {
                return showModal();
            }
            finally
            {
                if (restoreTopMost && !this.IsDisposed && SuperPuTTY.Settings.AlwaysOnTop)
                {
                    this.TopMost = true;
                }
            }
        }

        private DialogResult ShowModalSafely(Form dialog)
        {
            if (dialog == null)
            {
                throw new ArgumentNullException(nameof(dialog));
            }

            dialog.Shown += (s, e) =>
            {
                if (!dialog.IsDisposed)
                {
                    ModernTheme.EnsureDialogFitsScreen(dialog);
                    ModernTheme.FadeInWindow(dialog, 110);
                    dialog.BringToFront();
                    dialog.Activate();
                }
            };

            return ShowModalSafely(() => dialog.ShowDialog(this));
        }

        private void OpenSessionManagerDialog()
        {
            using (dlgSessionManager dlg = new dlgSessionManager())
            {
                ShowModalSafely(dlg);
            }
        }

        private void OpenImportFromPuttyDialog()
        {
            using (dlgSessionManager dlg = new dlgSessionManager())
            {
                dlg.Shown += (s, e) => dlg.ImportFromPutty();
                ShowModalSafely(dlg);
            }
        }

        private void InitializeThemeMenu()
        {
            themeMenuRoot = new ToolStripMenuItem("Theme");
            foreach (ModernThemeMode mode in Enum.GetValues(typeof(ModernThemeMode)))
            {
                ModernThemeMode capturedMode = mode;
                ToolStripMenuItem item = new ToolStripMenuItem(ModernTheme.GetDisplayName(mode));
                item.Tag = mode;
                item.Checked = (ModernTheme.CurrentMode == mode);
                item.Click += (s, e) =>
                {
                    if (ModernTheme.CurrentMode == capturedMode) return;
                    ModernTheme.SetTheme(capturedMode, persist: true);
                    string themeName = ModernTheme.GetDisplayName(capturedMode);
                    SuperPuTTY.ReportStatus("Theme switched to " + themeName);

                    DialogResult res = MessageBox.Show(
                        this,
                        "To apply the full " + themeName + " theme to all docked panels, tabs, and headers, SuperPutty Pro needs to restart.\n\nRestart now?",
                        "Apply Theme — SuperPutty Pro",
                        MessageBoxButtons.YesNo,
                        MessageBoxIcon.Question);
                    if (res == DialogResult.Yes)
                    {
                        try
                        {
                            SuperPuTTY.SaveSessions();
                        }
                        catch { }
                        forceClose = true;
                        Application.Restart();
                    }
                };
                themeMenuRoot.DropDownItems.Add(item);
            }

            this.viewToolStripMenuItem.DropDownItems.Add(new ToolStripSeparator());
            var commandPaletteMenuItem = new ToolStripMenuItem("Command Palette...", null, (s, e) => OpenCommandPalette())
            {
                ShortcutKeyDisplayString = "Ctrl+K"
            };
            this.viewToolStripMenuItem.DropDownItems.Add(commandPaletteMenuItem);

            telemetryMenuItem = new ToolStripMenuItem("Remote Telemetry Bar")
            {
                CheckOnClick = false
            };
            telemetryMenuItem.Click += (s, e) => ToggleTelemetryBar();
            this.viewToolStripMenuItem.DropDownItems.Add(telemetryMenuItem);

            serverDashboardMenuItem = new ToolStripMenuItem("Server &Dashboard")
            {
                CheckOnClick = false
            };
            serverDashboardMenuItem.Click += (s, e) => ToggleServerDashboard();
            this.viewToolStripMenuItem.DropDownItems.Add(serverDashboardMenuItem);

            broadcastMenuItem = new ToolStripMenuItem("Broadcast Command Bar")
            {
                ShortcutKeyDisplayString = "Ctrl+Shift+B"
            };
            broadcastMenuItem.Click += (s, e) => ToggleBroadcastBar();
            this.viewToolStripMenuItem.DropDownItems.Add(broadcastMenuItem);

            this.viewToolStripMenuItem.DropDownItems.Add(new ToolStripMenuItem("Snippets Panel", null, (s, e) => OpenSnippetsPanel()));
            this.viewToolStripMenuItem.DropDownItems.Add(themeMenuRoot);

            // Wire all SuperPutty Pro panels and sync/plugin workflows under Tools menu.
            this.toolsToolStripMenuItem.DropDownItems.Add(new ToolStripSeparator());
            this.toolsToolStripMenuItem.DropDownItems.Add(new ToolStripMenuItem("Manage S&nippets...", null, (s, e) => OpenSnippetManager()));
            this.toolsToolStripMenuItem.DropDownItems.Add(new ToolStripMenuItem("Credential &Vault...", null, (s, e) => OpenVaultManager()));
            this.toolsToolStripMenuItem.DropDownItems.Add(new ToolStripMenuItem("SSH &Tunnel Manager...", null, (s, e) => OpenTunnelManager()));
            this.toolsToolStripMenuItem.DropDownItems.Add(new ToolStripMenuItem("&SFTP Browser...", null, (s, e) => OpenSftpPanel()));
            this.toolsToolStripMenuItem.DropDownItems.Add(new ToolStripMenuItem("Activity Audit &History...", null, (s, e) => OpenAuditHistoryDialog())
            {
                ShortcutKeyDisplayString = "Ctrl+Shift+H"
            });
            this.toolsToolStripMenuItem.DropDownItems.Add(new ToolStripMenuItem("&Dynamic Inventory...", null, (s, e) => OpenDynamicInventory()));
            this.toolsToolStripMenuItem.DropDownItems.Add(new ToolStripMenuItem("&AI Helper (Disabled by Default)...", null, (s, e) => OpenAiAssistant()));

            this.toolsToolStripMenuItem.DropDownItems.Add(new ToolStripSeparator());
            var sshSyncMenu = new ToolStripMenuItem("OpenSSH Config (~/.ssh/config)");
            sshSyncMenu.DropDownItems.Add(new ToolStripMenuItem("Import from ~/.ssh/config", null, (s, e) => ImportFromOpenSshConfig()));
            sshSyncMenu.DropDownItems.Add(new ToolStripMenuItem("Export SSH Sessions to ~/.ssh/config", null, (s, e) => ExportToOpenSshConfig()));
            this.toolsToolStripMenuItem.DropDownItems.Add(sshSyncMenu);

            var teamSyncMenu = new ToolStripMenuItem("Team Sync (JSON)");
            teamSyncMenu.DropDownItems.Add(new ToolStripMenuItem("Export team-inventory.json...", null, (s, e) => ExportTeamInventory()));
            teamSyncMenu.DropDownItems.Add(new ToolStripMenuItem("Import team-inventory.json...", null, (s, e) => ImportTeamInventory()));
            this.toolsToolStripMenuItem.DropDownItems.Add(teamSyncMenu);
            this.toolsToolStripMenuItem.DropDownItems.Add(new ToolStripMenuItem("&Cloud Sync (OneDrive / Google Drive)...", null, (s, e) => OpenCloudSyncDialog()));

            this.toolsToolStripMenuItem.DropDownItems.Add(new ToolStripMenuItem("&Plugins (TOFU Trust)...", null, (s, e) => OpenPluginsDialog()));

            // Subtle, right-aligned header notification shown only when a newer GitHub release is available.
            btnHeaderUpdateAvailable = new ToolStripButton
            {
                Alignment = ToolStripItemAlignment.Right,
                DisplayStyle = ToolStripItemDisplayStyle.Text,
                Font = new Font("Segoe UI", 8.25F, FontStyle.Bold),
                ForeColor = ModernTheme.Palette.Accent,
                Margin = new Padding(4, 1, 8, 1),
                Padding = new Padding(6, 1, 6, 1),
                Visible = false,
                ToolTipText = "Click to download and verify the latest GitHub release (SHA-256)."
            };
            btnHeaderUpdateAvailable.Click += async (s, e) =>
            {
                if (pendingUpdateRelease != null)
                {
                    await PromptAndInstallReleaseAsync(pendingUpdateRelease);
                }
            };
            this.menuStrip1.Items.Add(btnHeaderUpdateAvailable);
        }

        private CommandPaletteForm activePalette;

        private void OpenCommandPalette()
        {
            if (activePalette != null && !activePalette.IsDisposed)
            {
                activePalette.RequestClose();
                return;
            }

            var items = new List<CommandPaletteItem>();
            ctlPuttyPanel activePanel = this.DockPanel.ActiveDocument as ctlPuttyPanel;

            // 1. Open tabs
            foreach (IDockContent doc in this.DockPanel.Documents)
            {
                if (doc is ctlPuttyPanel tabPanel)
                {
                    string status = tabPanel.IsDisconnected ? "Disconnected" : "Open Tab";
                    items.Add(new CommandPaletteItem
                    {
                        Category = "TAB",
                        Title = tabPanel.Text,
                        Subtitle = $"{status} • {tabPanel.Session?.Host}:{tabPanel.Session?.Port}",
                        Tags = tabPanel.Session?.Tags ?? string.Empty,
                        PriorityBonus = 300,
                        Execute = () => tabPanel.Activate()
                    });
                }
            }

            // 2. Active tab quick actions
            if (activePanel != null)
            {
                items.Add(new CommandPaletteItem
                {
                    Category = "ACTION",
                    Title = "Reconnect Active Session",
                    Subtitle = activePanel.Text,
                    PriorityBonus = activePanel.IsDisconnected ? 500 : 100,
                    Execute = () => activePanel.ReconnectNow()
                });
            }

            // 3. Saved sessions
            foreach (SessionData session in SuperPuTTY.GetAllSessions())
            {
                SessionData captured = session;
                items.Add(new CommandPaletteItem
                {
                    Category = "SESSION",
                    Title = captured.SessionId,
                    Subtitle = $"{captured.Proto} • {captured.Username}@{captured.Host}:{captured.Port}".TrimStart('@'),
                    Tags = captured.Tags ?? string.Empty,
                    PriorityBonus = 200,
                    Execute = () => SuperPuTTY.OpenProtoSession(captured)
                });
            }

            // 4. Saved snippets (with production multi-line confirmation gate)
            if (SuperPuTTY.AppConfig?.Snippets != null)
            {
                foreach (var snippet in SuperPuTTY.AppConfig.Snippets)
                {
                    var capturedSnippet = snippet;
                    items.Add(new CommandPaletteItem
                    {
                        Category = "SNIPPET",
                        Title = capturedSnippet.Name,
                        Subtitle = string.IsNullOrWhiteSpace(capturedSnippet.Description)
                            ? capturedSnippet.CommandText.Replace("\r", " ").Replace("\n", " ↵ ")
                            : capturedSnippet.Description,
                        Tags = capturedSnippet.Tags ?? string.Empty,
                        PriorityBonus = 150,
                        Execute = () => ExecuteSnippetOnActiveSession(capturedSnippet)
                    });
                }
            }

            // 5. Phase 2: ConPTY profiles, Tunnel Manager, and Credential Vault
            items.Add(new CommandPaletteItem
            {
                Category = "CONPTY",
                Title = "Open PowerShell 7 (ConPTY)",
                Subtitle = "Native Windows ConPTY tab",
                PriorityBonus = 110,
                Execute = () => OpenConPtyProfile("PowerShell 7", SuperPutty.Core.Models.TerminalBackendKind.ConPtyPowerShell)
            });
            items.Add(new CommandPaletteItem
            {
                Category = "CONPTY",
                Title = "Open WSL2 (ConPTY)",
                Subtitle = "Default Linux distribution via wsl.exe",
                PriorityBonus = 109,
                Execute = () => OpenConPtyProfile("WSL2", SuperPutty.Core.Models.TerminalBackendKind.ConPtyWsl)
            });
            items.Add(new CommandPaletteItem
            {
                Category = "CONPTY",
                Title = "Open Git Bash (ConPTY)",
                Subtitle = "Native Git Bash shell tab",
                PriorityBonus = 108,
                Execute = () => OpenConPtyProfile("Git Bash", SuperPutty.Core.Models.TerminalBackendKind.ConPtyGitBash)
            });
            items.Add(new CommandPaletteItem
            {
                Category = "ACTION",
                Title = "Open SSH Tunnel Manager",
                Subtitle = "Configure Local (-L), Remote (-R), and Dynamic SOCKS (-D) tunnels",
                PriorityBonus = 95,
                Execute = () => OpenTunnelManager()
            });
            items.Add(new CommandPaletteItem
            {
                Category = "VAULT",
                Title = "Open Credential Vault Manager",
                Subtitle = "Create, unlock (Windows Hello / Argon2id), add, copy, and delete secrets",
                PriorityBonus = 96,
                Execute = () => OpenVaultManager()
            });
            items.Add(new CommandPaletteItem
            {
                Category = "SFTP",
                Title = "Open SFTP Browser",
                Subtitle = "Dual-pane upload/download with SHA-256 verification & remote edit",
                PriorityBonus = 94,
                Execute = () => OpenSftpPanel()
            });
            items.Add(new CommandPaletteItem
            {
                Category = "ACTION",
                Title = "Toggle Remote Telemetry Bar",
                Subtitle = "Show/hide bottom CPU, RAM, disk, and uptime bar",
                PriorityBonus = 93,
                Execute = () => ToggleTelemetryBar()
            });
            items.Add(new CommandPaletteItem
            {
                Category = "VIEW",
                Title = "Open Server Dashboard",
                Subtitle = "Full-page tab with KPI strip, radial gauges, CPU/RAM & Network area charts",
                PriorityBonus = 94,
                Execute = () => OpenServerDashboard()
            });
            items.Add(new CommandPaletteItem
            {
                Category = "AUDIT",
                Title = "Open Activity Audit History...",
                Subtitle = "Search redacted commands, SFTP transfers, tunnels & sessions (Ctrl+Shift+H)",
                PriorityBonus = 94,
                Execute = () => OpenAuditHistoryDialog()
            });
            items.Add(new CommandPaletteItem
            {
                Category = "ACTION",
                Title = "Toggle Broadcast Command Bar",
                Subtitle = "Type once and run across targeted PuTTY & ConPTY tabs (Ctrl+Shift+B)",
                PriorityBonus = 97,
                Execute = () => ToggleBroadcastBar()
            });
            items.Add(new CommandPaletteItem
            {
                Category = "SNIPPET",
                Title = "Manage Saved Commands & Snippets...",
                Subtitle = "Create, edit, delete, import, or export reusable commands",
                PriorityBonus = 95,
                Execute = () => OpenSnippetManager()
            });
            items.Add(new CommandPaletteItem
            {
                Category = "VIEW",
                Title = "Open Snippets Panel",
                Subtitle = "Dockable sidebar with 1-click saved command execution",
                PriorityBonus = 92,
                Execute = () => OpenSnippetsPanel()
            });
            items.Add(new CommandPaletteItem
            {
                Category = "SYNC",
                Title = "Cloud Sync (OneDrive / Google Drive)...",
                Subtitle = "Zero-knowledge encrypted .spbundle.enc sync & 1-click new laptop restore",
                PriorityBonus = 93,
                Execute = () => OpenCloudSyncDialog()
            });
            items.Add(new CommandPaletteItem
            {
                Category = "SYNC",
                Title = "Import OpenSSH Config (~/.ssh/config)",
                Subtitle = "Import host aliases, IdentityFile, and ProxyJump rules",
                PriorityBonus = 89,
                Execute = () => ImportFromOpenSshConfig()
            });
            items.Add(new CommandPaletteItem
            {
                Category = "SYNC",
                Title = "Export OpenSSH Config (~/.ssh/config)",
                Subtitle = "Atomically update ~/.ssh/config while preserving comments",
                PriorityBonus = 88,
                Execute = () => ExportToOpenSshConfig()
            });
            items.Add(new CommandPaletteItem
            {
                Category = "SYNC",
                Title = "Export Team Inventory (team-inventory.json)",
                Subtitle = "Deterministic, secret-free JSON export for Git sharing",
                PriorityBonus = 87,
                Execute = () => ExportTeamInventory()
            });
            items.Add(new CommandPaletteItem
            {
                Category = "SYNC",
                Title = "Import Team Inventory (team-inventory.json)",
                Subtitle = "Import shared sessions safely (strips any CLI passwords)",
                PriorityBonus = 86,
                Execute = () => ImportTeamInventory()
            });
            items.Add(new CommandPaletteItem
            {
                Category = "PLUGINS",
                Title = "Manage Plugins (TOFU SHA-256 Trust)",
                Subtitle = "Disabled by default — inspect and pin /plugins assemblies",
                PriorityBonus = 85,
                Execute = () => OpenPluginsDialog()
            });
            items.Add(new CommandPaletteItem
            {
                Category = "CLOUD",
                Title = "Open Dynamic Inventory (Docker / K8s / Tailscale / Cloud)",
                Subtitle = "Read-only refreshable target discovery",
                PriorityBonus = 92,
                Execute = () => OpenDynamicInventory()
            });
            items.Add(new CommandPaletteItem
            {
                Category = "AI",
                Title = "Open AI Helper (Disabled by Default)",
                Subtitle = "Local Ollama / LM Studio / BYOK — read-only with redaction",
                PriorityBonus = 90,
                Execute = () => OpenAiAssistant()
            });

            // 6. Quick actions (Theme, Session Manager, Options)
            foreach (ModernThemeMode mode in Enum.GetValues(typeof(ModernThemeMode)))
            {
                ModernThemeMode capturedMode = mode;
                items.Add(new CommandPaletteItem
                {
                    Category = "THEME",
                    Title = "Switch Theme: " + ModernTheme.GetDisplayName(capturedMode),
                    Subtitle = ModernTheme.CurrentMode == capturedMode ? "Active theme" : "Apply theme preference",
                    PriorityBonus = 50,
                    Execute = () =>
                    {
                        ModernTheme.SetTheme(capturedMode, persist: true);
                        SuperPuTTY.SaveJsonConfig();
                        SuperPuTTY.ReportStatus("Theme switched to " + ModernTheme.GetDisplayName(capturedMode));
                    }
                });
            }

            items.Add(new CommandPaletteItem
            {
                Category = "ACTION",
                Title = "Open Session Manager",
                Subtitle = "Manage, search, and import sessions",
                PriorityBonus = 80,
                Execute = () => OpenSessionManagerDialog()
            });

            items.Add(new CommandPaletteItem
            {
                Category = "ACTION",
                Title = "Open Options / Settings",
                Subtitle = "Configure PuTTY path, shortcuts, and preferences",
                PriorityBonus = 70,
                Execute = () => this.optionsToolStripMenuItem.PerformClick()
            });

            var palette = new CommandPaletteForm(items);
            activePalette = palette;
            palette.FormClosed += (s, e) =>
            {
                if (ReferenceEquals(activePalette, palette))
                {
                    activePalette = null;
                }
                if (!SuperPuTTY.Settings.AlwaysOnTop && this.TopMost)
                {
                    this.TopMost = false;
                }
            };
            palette.TopMost = this.TopMost;
            palette.PositionOverOwner(this);
            ModernTheme.FadeInWindow(palette, 90);
            palette.Show(this);
        }

        private async void ExecuteSnippetOnActiveSession(SuperPutty.Config.SavedSnippet snippet)
        {
            if (snippet == null) return;
            await ExecuteSnippetAsync(snippet.ToDefinition(), broadcast: false);
        }

        private async System.Threading.Tasks.Task ExecuteSnippetAsync(SuperPutty.Core.Snippets.SnippetDefinition snippet, bool broadcast)
        {
            if (snippet == null || string.IsNullOrEmpty(snippet.CommandText)) return;

            string commandText = snippet.CommandText;
            var vars = SuperPutty.Core.Snippets.SnippetSuggestionEngine.ExtractVariables(commandText);
            if (vars.Count > 0)
            {
                using var varDlg = new SnippetVariablesDialog(snippet.Name, commandText, vars);
                if (ShowModalSafely(varDlg) != DialogResult.OK) return;
                commandText = SuperPutty.Core.Snippets.SnippetSuggestionEngine.RenderCommand(commandText, varDlg.Values);
            }

            if (broadcast)
            {
                if (broadcastBar != null && !broadcastBar.IsDisposed)
                {
                    if (!broadcastBar.Visible) ToggleBroadcastBar();
                    broadcastBar.IsArmed = true;
                }
                await ExecuteBroadcastCommandAsync(commandText, snippet.AppendNewLine);
                RecordSnippetUsage(snippet);
                return;
            }

            // Active tab execution (supports BOTH PuTTY and ConPTY tabs!)
            IDockContent activeDoc = this.DockPanel.ActiveDocument;
            bool isProd = activeDoc is ctlPuttyPanel pp && pp.Session != null && pp.Session.IsProductionTagged();
            if (activeDoc is ConPtyTerminalPanel cp && cp.SessionRecord.Environment == SuperPutty.Core.Models.EnvironmentTag.Prod)
            {
                isProd = true;
            }

            if (snippet.IsDangerous || FuzzyMatcher.RequiresProductionConfirmation(isProd, commandText))
            {
                string title = snippet.IsDangerous ? "Confirm Dangerous Snippet" : "Confirm Multi-Line Snippet — Production";
                string targetName = activeDoc is ToolWindowDocument twd ? twd.Text : "active tab";
                string msg = $"Run snippet '{snippet.Name}' on '{targetName}'?\n\n{commandText}";
                DialogResult confirm = MessageBox.Show(this, msg, title,
                    MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2);
                if (confirm != DialogResult.Yes) return;
            }

            string payload = snippet.AppendNewLine && !commandText.EndsWith("\n") && !commandText.EndsWith("\r")
                ? commandText + "\r"
                : commandText;

            bool ok = false;
            if (activeDoc is ctlPuttyPanel activePutty)
            {
                ok = await activePutty.SendCommandAsync(payload);
            }
            else if (activeDoc is ConPtyTerminalPanel activeConPty)
            {
                ok = await activeConPty.SendCommandAsync(payload);
            }

            if (ok)
            {
                RecordSnippetUsage(snippet);
                string tKey = activeDoc is ctlPuttyPanel ap && ap.Session != null ? ap.Session.SessionId : (activeDoc is ToolWindowDocument t1 ? t1.Text : "active");
                string tName = activeDoc is ctlPuttyPanel ap2 && ap2.Session != null ? ap2.Session.SessionName : (activeDoc is ToolWindowDocument t2 ? t2.Text : "active");
                string tEnv = activeDoc is ctlPuttyPanel ap3 ? EnvironmentVisuals.GetBadgeText(EnvironmentVisuals.GetEnvironment(ap3.Session)) : string.Empty;
                string tUser = activeDoc is ctlPuttyPanel ap4 && ap4.Session != null ? ap4.Session.Username : string.Empty;
                ActivityAudit.Log(
                    SuperPutty.Core.Abstractions.AuditEventType.Snippet,
                    tKey, tName, tEnv, tUser,
                    $"Snippet: {snippet.Name}",
                    commandText,
                    success: true);
                SuperPuTTY.ReportStatus($"Executed snippet: {snippet.Name}");
            }
        }

        private void RecordSnippetUsage(SuperPutty.Core.Snippets.SnippetDefinition snippet)
        {
            try
            {
                var match = SuperPuTTY.AppConfig?.Snippets?.FirstOrDefault(s =>
                    string.Equals(s.Name, snippet.Name, StringComparison.OrdinalIgnoreCase) &&
                    string.Equals(s.CommandText, snippet.CommandText, StringComparison.Ordinal));
                if (match != null)
                {
                    match.UseCount++;
                    match.LastUsedUtc = DateTimeOffset.UtcNow;
                    SuperPuTTY.SaveAppConfig();
                    snippetsPanel?.RefreshSnippets();
                }
            }
            catch { }
        }

        private void OpenSnippetManager()
        {
            using var dlg = new SnippetManagerDialog();
            dlg.SnippetsChanged += (s, e) => snippetsPanel?.RefreshSnippets();
            ShowModalSafely(dlg);
        }

        private void OpenSnippetsPanel()
        {
            if (snippetsPanel == null || snippetsPanel.IsDisposed)
            {
                snippetsPanel = new SnippetsPanel();
                snippetsPanel.RunSnippetRequested += async (s, d) => await ExecuteSnippetAsync(d, broadcast: false);
                snippetsPanel.BroadcastSnippetRequested += async (s, d) => await ExecuteSnippetAsync(d, broadcast: true);
                snippetsPanel.ManageSnippetsRequested += (s, e) => OpenSnippetManager();
            }
            snippetsPanel.RefreshSnippets();
            snippetsPanel.Show(this.DockPanel, DockState.DockRight);
        }

        private void ToggleBroadcastBar()
        {
            if (broadcastBar == null || broadcastBar.IsDisposed) return;
            bool show = !broadcastBar.Visible;
            this.toolStripContainer1.ContentPanel.SuspendLayout();
            try
            {
                broadcastBar.Visible = show;
                if (broadcastMenuItem != null) broadcastMenuItem.Checked = show;
                if (terminalTabBar != null) terminalTabBar.ShowBroadcastToggles = show;
                if (show)
                {
                    broadcastBar.BringToFront();
                    terminalTabBar?.BringToFront();
                    this.DockPanel.BringToFront();
                    terminalTabBar?.Invalidate();
                    RefreshBroadcastTargetCounts();
                }
                else
                {
                    prodBroadcastConfirmedForSession = false;
                    terminalTabBar?.Invalidate();
                }
            }
            finally
            {
                this.toolStripContainer1.ContentPanel.ResumeLayout(true);
            }

            if (show)
            {
                if (!this.ContainsFocus)
                {
                    this.Activate();
                }
                broadcastBar.FocusCommandInput();
            }
        }

        private List<SuperPutty.Core.Productivity.BroadcastTargetDescriptor> BuildBroadcastCandidates()
        {
            var list = new List<SuperPutty.Core.Productivity.BroadcastTargetDescriptor>();
            if (this.DockPanel == null) return list;

            foreach (IDockContent doc in VisualOrderTabSwitchStrategy.GetDocuments(this.DockPanel))
            {
                if (doc is ctlPuttyPanel pp && !pp.IsDisposed)
                {
                    var captured = pp;
                    list.Add(new SuperPutty.Core.Productivity.BroadcastTargetDescriptor(
                        Id: captured.Session?.SessionId ?? captured.Text,
                        DisplayName: captured.Text,
                        Environment: EnvironmentVisuals.GetEnvironment(captured.Session),
                        AcceptBroadcast: captured.AcceptBroadcast,
                        IsConnected: !captured.IsDisconnected && captured.AppPanel != null && captured.AppPanel.AppWindowHandle != IntPtr.Zero,
                        SendAsync: (payload, ct) => captured.SendCommandAsync(payload, ct)));
                }
                else if (doc is ConPtyTerminalPanel cp && !cp.IsDisposed)
                {
                    var captured = cp;
                    list.Add(new SuperPutty.Core.Productivity.BroadcastTargetDescriptor(
                        Id: captured.SessionRecord.SessionId,
                        DisplayName: captured.Text,
                        Environment: captured.SessionRecord.Environment,
                        AcceptBroadcast: captured.AcceptBroadcast,
                        IsConnected: !captured.IsDisconnected,
                        SendAsync: (payload, ct) => captured.SendCommandAsync(payload, ct)));
                }
            }
            return list;
        }

        private void RefreshBroadcastTargetCounts()
        {
            if (broadcastBar == null || broadcastBar.IsDisposed) return;
            var all = BuildBroadcastCandidates();
            var targeted = SuperPutty.Core.Productivity.BroadcastDispatcher.SelectTargets(all, broadcastBar.SelectedScope);
            int prodCount = targeted.Count(t => t.Environment == SuperPutty.Core.Models.EnvironmentTag.Prod);
            broadcastBar.UpdateTargetSummary(targeted.Count, all.Count(c => c.IsConnected), prodCount);
        }

        private void SetAllTabsBroadcast(bool enabled)
        {
            foreach (IDockContent doc in this.DockPanel.Documents)
            {
                if (doc is ctlPuttyPanel pp) pp.AcceptBroadcast = enabled;
                else if (doc is ConPtyTerminalPanel cp) cp.AcceptBroadcast = enabled;
            }
            terminalTabBar?.Invalidate();
            RefreshBroadcastTargetCounts();
            MarkWorkspaceDirty();
        }

        private void InvertAllTabsBroadcast()
        {
            foreach (IDockContent doc in this.DockPanel.Documents)
            {
                if (doc is ctlPuttyPanel pp) pp.AcceptBroadcast = !pp.AcceptBroadcast;
                else if (doc is ConPtyTerminalPanel cp) cp.AcceptBroadcast = !cp.AcceptBroadcast;
            }
            terminalTabBar?.Invalidate();
            RefreshBroadcastTargetCounts();
            MarkWorkspaceDirty();
        }

        private async System.Threading.Tasks.Task ExecuteBroadcastCommandAsync(string commandText, bool appendNewline)
        {
            if (string.IsNullOrEmpty(commandText)) return;

            var all = BuildBroadcastCandidates();
            var scope = broadcastBar != null ? broadcastBar.SelectedScope : SuperPutty.Core.Productivity.BroadcastFilterScope.All;
            var targets = SuperPutty.Core.Productivity.BroadcastDispatcher.SelectTargets(all, scope);

            if (targets.Count == 0)
            {
                broadcastBar?.SetLastResultText("No enabled targets");
                SuperPuTTY.ReportStatus("Broadcast skipped: no connected tabs have Broadcast ON for this filter.");
                return;
            }

            var safety = SuperPutty.Core.Productivity.BroadcastDispatcher.EvaluateSafety(targets, commandText);
            bool isHighRisk = SuperPutty.Core.Productivity.BroadcastDispatcher.IsHighRiskCommand(commandText);
            if (safety.RequiresConfirmation && (isHighRisk || !prodBroadcastConfirmedForSession))
            {
                if (!EnvironmentVisuals.ConfirmBroadcast(
                    this, safety, "Confirm Broadcast Command — PROD", commandText, isHighRisk, out bool suppressSimple))
                {
                    return;
                }
                if (suppressSimple)
                {
                    prodBroadcastConfirmedForSession = true;
                }
            }

            string payload = appendNewline && !commandText.EndsWith("\r") && !commandText.EndsWith("\n")
                ? commandText + "\r"
                : commandText;

            var result = await SuperPutty.Core.Productivity.BroadcastDispatcher.DispatchAsync(all, targets, payload, maxConcurrency: 10);
            ActivityAudit.Log(
                SuperPutty.Core.Abstractions.AuditEventType.Broadcast,
                "broadcast",
                $"{targets.Count} tab(s)",
                scope.ToString(),
                Environment.UserName,
                $"Broadcast ({result.Succeeded}/{result.Attempted} OK)",
                commandText,
                success: result.Failed == 0);
            string summary = result.Failed > 0
                ? $"Last: {result.Succeeded} OK, {result.Failed} failed"
                : $"Last: {result.Succeeded} OK";
            broadcastBar?.SetLastResultText(summary);
            broadcastBar?.ClearCommandInput();
            SuperPuTTY.ReportStatus($"Broadcast completed: {result.Succeeded}/{result.Attempted} succeeded ({result.Skipped} skipped).");
        }

        private void InitializeToolbarSnippetAutocomplete()
        {
            toolbarSnippetPopup = new SnippetPopupControl();
            toolbarSnippetPopup.SnippetAccepted += (s, snippet) =>
            {
                suppressToolbarAutocomplete = true;
                tsSendCommandCombo.Text = snippet.CommandText ?? string.Empty;
                tsSendCommandCombo.SelectionStart = tsSendCommandCombo.Text.Length;
                suppressToolbarAutocomplete = false;
                tsSendCommandCombo.Focus();
            };
            toolbarSnippetPopup.SnippetRunRequested += async (s, snippet) =>
            {
                suppressToolbarAutocomplete = true;
                tsSendCommandCombo.Text = string.Empty;
                suppressToolbarAutocomplete = false;
                await ExecuteSnippetAsync(snippet, broadcast: true);
            };

            if (tsSendCommandCombo.ComboBox != null)
            {
                tsSendCommandCombo.ComboBox.TextUpdate += (s, e) =>
                {
                    if (suppressToolbarAutocomplete) return;
                    ShowToolbarSnippetSuggestions(forceAll: false);
                };
                tsSendCommandCombo.ComboBox.PreviewKeyDown += (s, e) =>
                {
                    if (e.KeyCode == Keys.Tab && toolbarSnippetPopup != null && toolbarSnippetPopup.HasSuggestions)
                    {
                        e.IsInputKey = true;
                    }
                };
                tsSendCommandCombo.ComboBox.LostFocus += (s, e) =>
                {
                    if (!toolbarSnippetPopup.Visible) return;
                    var t = new System.Windows.Forms.Timer { Interval = 80 };
                    t.Tick += (ts, te) =>
                    {
                        t.Stop();
                        t.Dispose();
                        if (!tsSendCommandCombo.ComboBox.Focused)
                            toolbarSnippetPopup.Dismiss();
                    };
                    t.Start();
                };
            }
        }

        private void ShowToolbarSnippetSuggestions(bool forceAll)
        {
            if (tsSendCommandCombo.ComboBox == null || toolbarSnippetPopup == null) return;
            var list = (SuperPuTTY.AppConfig?.Snippets ?? new List<SuperPutty.Config.SavedSnippet>())
                .Select(x => x.ToDefinition()).ToList();
            var matches = SuperPutty.Core.Snippets.SnippetSuggestionEngine.Suggest(list, tsSendCommandCombo.Text, forceAll: forceAll, maxResults: 8);
            if (matches.Count > 0)
                toolbarSnippetPopup.ShowSuggestions(tsSendCommandCombo.ComboBox, matches);
            else
                toolbarSnippetPopup.Dismiss();
        }

        // ============================================================
        // Phase 1: Crash Recovery Journal
        // ============================================================
        private SuperPutty.Core.Storage.WorkspaceSnapshotJournal recoveryJournal;
        private SuperPutty.Core.Storage.RecoveryCandidate pendingRecoveryCandidate;
        private System.Windows.Forms.Timer recoveryDebounceTimer;
        private System.Windows.Forms.Timer recoveryHeartbeatTimer;
        private bool recoveryDirty;
        private bool recoveryActive;
        private readonly string instanceId = Guid.NewGuid().ToString("N");

        private void InitializeCrashRecovery()
        {
            if (!(SuperPuTTY.AppConfig?.CrashRecoveryEnabled ?? true))
            {
                return;
            }

            try
            {
                recoveryJournal = new SuperPutty.Core.Storage.WorkspaceSnapshotJournal(
                    SuperPutty.Core.Storage.WorkspaceSnapshotJournal.GetDefaultRecoveryDirectory());

                pendingRecoveryCandidate = recoveryJournal.DetectRecoveryCandidate(Environment.ProcessId);
                recoveryJournal.WriteLockFile(Environment.ProcessId, instanceId);

                recoveryDebounceTimer = new System.Windows.Forms.Timer { Interval = 2000 };
                recoveryDebounceTimer.Tick += (s, e) =>
                {
                    recoveryDebounceTimer.Stop();
                    if (recoveryDirty && recoveryActive) SaveRecoverySnapshotNow();
                };

                int heartbeatMs = Math.Clamp(SuperPuTTY.AppConfig?.CrashRecoveryIntervalSeconds ?? 30, 10, 300) * 1000;
                recoveryHeartbeatTimer = new System.Windows.Forms.Timer { Interval = heartbeatMs };
                recoveryHeartbeatTimer.Tick += (s, e) =>
                {
                    if (recoveryDirty && recoveryActive) SaveRecoverySnapshotNow();
                };
                recoveryHeartbeatTimer.Start();
            }
            catch (Exception ex)
            {
                Log.Warn("Crash recovery init failed: " + SensitiveDataRedactor.Redact(ex.Message));
            }
        }

        private void MarkWorkspaceDirty()
        {
            if (!recoveryActive || recoveryJournal == null) return;
            recoveryDirty = true;
            if (recoveryDebounceTimer != null)
            {
                recoveryDebounceTimer.Stop();
                recoveryDebounceTimer.Start();
            }
        }

        private void SaveRecoverySnapshotNow()
        {
            if (recoveryJournal == null || this.DockPanel == null || IsDisposed) return;
            try
            {
                var model = new SuperPutty.Core.Storage.WorkspaceSnapshotModel
                {
                    InstanceId = instanceId,
                    ProcessId = Environment.ProcessId,
                    CleanShutdown = false
                };

                IDockContent activeDoc = this.DockPanel.ActiveDocument;
                int order = 0;
                foreach (IDockContent doc in VisualOrderTabSwitchStrategy.GetDocuments(this.DockPanel))
                {
                    if (doc is ctlPuttyPanel pp && pp.Session != null && !pp.IsDisposed)
                    {
                        bool isActive = doc == activeDoc;
                        model.Tabs.Add(new SuperPutty.Core.Storage.WorkspaceTabSnapshot
                        {
                            SessionId = pp.Session.SessionId,
                            SessionName = pp.Session.SessionName,
                            Host = pp.Session.Host,
                            Port = pp.Session.Port,
                            Backend = "PuttySetParent",
                            CustomTitle = pp.TextOverride,
                            AcceptsBroadcast = pp.AcceptBroadcast,
                            IsActive = isActive,
                            OrderIndex = order++,
                            Environment = EnvironmentVisuals.GetEnvironment(pp.Session).ToString()
                        });
                        if (isActive) model.ActiveSessionId = pp.Session.SessionId;
                    }
                    else if (doc is ConPtyTerminalPanel cp && !cp.IsDisposed)
                    {
                        bool isActive = doc == activeDoc;
                        model.Tabs.Add(new SuperPutty.Core.Storage.WorkspaceTabSnapshot
                        {
                            SessionId = cp.SessionRecord.SessionId,
                            SessionName = cp.SessionRecord.SessionName,
                            Host = cp.SessionRecord.Host,
                            Port = cp.SessionRecord.Port,
                            Backend = cp.TerminalSession.BackendKind.ToString(),
                            CustomTitle = string.IsNullOrWhiteSpace(cp.CustomTitle) ? cp.Text : cp.CustomTitle,
                            AcceptsBroadcast = cp.AcceptBroadcast,
                            IsActive = isActive,
                            OrderIndex = order++,
                            Environment = cp.SessionRecord.Environment.ToString()
                        });
                        if (isActive) model.ActiveSessionId = cp.SessionRecord.SessionId;
                    }
                }

                recoveryJournal.SaveSnapshot(model);
                recoveryDirty = false;
            }
            catch (Exception ex)
            {
                Log.Warn("Crash recovery snapshot save failed: " + SensitiveDataRedactor.Redact(ex.Message));
            }
        }

        private void OfferCrashRecoveryIfPending()
        {
            var candidate = pendingRecoveryCandidate;
            pendingRecoveryCandidate = null;
            if (candidate == null || IsDisposed)
            {
                recoveryActive = true;
                return;
            }

            using var dlg = new CrashRecoveryDialog(candidate);
            DialogResult res = ShowModalSafely(dlg);
            if (res == DialogResult.OK && dlg.Choice == CrashRecoveryChoice.RestoreSelected && dlg.SelectedOrderIndices.Count > 0)
            {
                var tabsToRestore = SuperPutty.Core.Storage.WorkspaceSnapshotJournal.FilterSelectableTabs(
                    candidate.Snapshot, dlg.SelectedOrderIndices);

                ToolWindowDocument activeToFocus = null;
                foreach (var tab in tabsToRestore)
                {
                    if (tab.Backend != null && tab.Backend.StartsWith("ConPty", StringComparison.OrdinalIgnoreCase))
                    {
                        if (Enum.TryParse<SuperPutty.Core.Models.TerminalBackendKind>(tab.Backend, true, out var kind))
                        {
                            OpenConPtyProfile(string.IsNullOrWhiteSpace(tab.CustomTitle) ? tab.SessionName : tab.CustomTitle, kind, tab.Host);
                            if (this.DockPanel.ActiveDocument is ConPtyTerminalPanel opened)
                            {
                                opened.AcceptBroadcast = tab.AcceptsBroadcast;
                                if (tab.IsActive) activeToFocus = opened;
                            }
                        }
                    }
                    else
                    {
                        SessionData sd = SuperPuTTY.GetSessionById(tab.SessionId);
                        if (sd != null)
                        {
                            SuperPuTTY.OpenSession(new SessionDataStartInfo { Session = sd });
                            if (this.DockPanel.ActiveDocument is ctlPuttyPanel opened)
                            {
                                if (!string.IsNullOrWhiteSpace(tab.CustomTitle))
                                {
                                    opened.Text = tab.CustomTitle;
                                    opened.TextOverride = tab.CustomTitle;
                                }
                                opened.AcceptBroadcast = tab.AcceptsBroadcast;
                                if (tab.IsActive) activeToFocus = opened;
                            }
                        }
                    }
                }
                activeToFocus?.Activate();
                SuperPuTTY.ReportStatus($"Recovered {tabsToRestore.Count} tab(s) from previous workspace snapshot.");
            }
            else
            {
                recoveryJournal?.DiscardPendingRecovery();
            }

            recoveryActive = true;
            MarkWorkspaceDirty();
        }

        private BroadcastBarControl broadcastBar;
        private bool prodBroadcastConfirmedForSession;
        private ToolStripMenuItem broadcastMenuItem;
        private SnippetsPanel snippetsPanel;
        private SnippetPopupControl toolbarSnippetPopup;
        private bool suppressToolbarAutocomplete;

        private TunnelManagerPanel tunnelManagerPanel;
        private DynamicInventoryPanel dynamicInventoryPanel;
        private AiAssistantPanel aiAssistantPanel;
        private CredentialVaultPanel credentialVaultPanel;
        private readonly List<SftpDockWindow> openSftpTabs = new List<SftpDockWindow>();
        private TelemetryBarControl telemetryBar;
        private ToolStripMenuItem telemetryMenuItem;
        private ServerDashboardPanel serverDashboardPanel;
        private ToolStripMenuItem serverDashboardMenuItem;
        private SuperPutty.Windows.Audit.SqliteAuditLogStore auditLogStore;
        private readonly SuperPutty.Core.Telemetry.TelemetryHistoryStore telemetryHistory = new SuperPutty.Core.Telemetry.TelemetryHistoryStore(capacity: 60);
        private readonly Dictionary<string, ServerPollState> serverPollStates = new Dictionary<string, ServerPollState>(StringComparer.OrdinalIgnoreCase);
        private readonly System.Threading.SemaphoreSlim telemetryConcurrency = new System.Threading.SemaphoreSlim(4, 4);
        private SuperPutty.Security.Vault.AesGcmArgon2Vault activeVault;
        private System.Windows.Forms.Timer telemetryTimer;
        private SuperPutty.Windows.Ssh.SshNetTelemetryCollector telemetryCollector;

        private sealed class ServerPollState
        {
            public DateTimeOffset NextPollUtc = DateTimeOffset.MinValue;
            public DateTimeOffset LastUsedUtc = DateTimeOffset.UtcNow;
            public int ConsecutiveFailures;
            public SuperPutty.Windows.Ssh.SshNetTelemetryCollector Collector;
            public string CollectorIdentity = string.Empty;
            public SuperPutty.Windows.Ssh.PersistentPlinkTelemetryCollector PlinkCollector;
            public string PlinkCollectorIdentity = string.Empty;
            public bool InFlight;

            public void DisposeCollectors()
            {
                try { Collector?.Dispose(); } catch { }
                Collector = null;
                CollectorIdentity = string.Empty;
                try { PlinkCollector?.Dispose(); } catch { }
                PlinkCollector = null;
                PlinkCollectorIdentity = string.Empty;
            }
        }

        private void InitializeActivityAudit()
        {
            try
            {
                auditLogStore = new SuperPutty.Windows.Audit.SqliteAuditLogStore();
                ActivityAudit.Store = auditLogStore;
            }
            catch (Exception ex)
            {
                Log.Warn("Activity audit database could not be initialized: " + SensitiveDataRedactor.Redact(ex.Message));
            }
        }

        private void OpenAuditHistoryDialog()
        {
            if (auditLogStore == null)
            {
                InitializeActivityAudit();
            }
            if (auditLogStore == null)
            {
                MessageBox.Show(this, "Activity Audit History database is unavailable on this system.", "Activity Audit History",
                    MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }
            using (var dlg = new AuditHistoryDialog(auditLogStore))
            {
                ShowModalSafely(dlg);
            }
        }

        private void OpenCloudSyncDialog()
        {
            using (var dlg = new CloudSyncDialog())
            {
                ShowModalSafely(dlg);
            }
        }

        private bool cloudAutoSyncInFlight;

        private async void OnSessionsSavedAutoSync(object sender, EventArgs e)
        {
            if (cloudAutoSyncInFlight || this.IsDisposed) return;
            try
            {
                CloudSyncSettings settings = CloudSyncCoordinator.LoadSettings();
                string passphrase = CloudSyncCoordinator.SessionSyncPassphrase;
                if (!settings.AutoSyncOnSave || string.IsNullOrEmpty(passphrase)) return;

                SuperPutty.Core.Sync.ICloudSyncProvider provider = settings.ProviderId switch
                {
                    "onedrive" => new SuperPutty.Windows.Sync.OneDriveSyncProvider(settings.OneDriveClientId),
                    "google-drive" => new SuperPutty.Windows.Sync.GoogleDriveSyncProvider(settings.GoogleDriveClientId),
                    _ => new SuperPutty.Windows.Sync.LocalFolderSyncProvider(settings.LocalFolderPath)
                };
                if (!provider.IsSignedIn) return;

                cloudAutoSyncInFlight = true;
                await System.Threading.Tasks.Task.Run(async () =>
                {
                    var local = CloudSyncCoordinator.BuildLocalPayload(settings.IncludeVaultKeys);
                    byte[] encrypted = SuperPutty.Security.Sync.SyncBundleCrypto.Encrypt(local, passphrase, settings.DeviceId);
                    await provider.UploadBundleAsync(encrypted).ConfigureAwait(false);
                    settings.LastSyncUtc = DateTimeOffset.UtcNow;
                    CloudSyncCoordinator.SaveSettings(settings);
                });
            }
            catch
            {
                // Auto-sync failures never interrupt saving sessions locally.
            }
            finally
            {
                cloudAutoSyncInFlight = false;
            }
        }

        private void ToggleServerDashboard()
        {
            if (serverDashboardPanel != null && !serverDashboardPanel.IsDisposed && !serverDashboardPanel.IsHidden)
            {
                if (this.DockPanel.ActiveDocument == serverDashboardPanel)
                {
                    serverDashboardPanel.Hide();
                    if (serverDashboardMenuItem != null) serverDashboardMenuItem.Checked = false;
                    UpdateTelemetryCoordinatorState();
                }
                else
                {
                    serverDashboardPanel.Activate();
                }
                return;
            }
            OpenServerDashboard();
        }

        private void OpenServerDashboard()
        {
            if (serverDashboardPanel == null || serverDashboardPanel.IsDisposed)
            {
                serverDashboardPanel = new ServerDashboardPanel();
                serverDashboardPanel.FocusServerRequested += (s, key) =>
                {
                    ctlPuttyPanel p = FindPuttyPanelByServerKey(key);
                    if (p != null) p.Activate();
                };
                serverDashboardPanel.OpenSftpRequested += (s, key) =>
                {
                    ctlPuttyPanel p = FindPuttyPanelByServerKey(key);
                    if (p != null && p.Session != null) OpenSftpForSession(p.Session);
                };
                serverDashboardPanel.OpenTunnelRequested += (s, key) =>
                {
                    ctlPuttyPanel p = FindPuttyPanelByServerKey(key);
                    if (p != null) p.Activate();
                    OpenTunnelManager();
                };
                serverDashboardPanel.ReconnectRequested += (s, key) =>
                {
                    ctlPuttyPanel p = FindPuttyPanelByServerKey(key);
                    if (p != null) p.ReconnectNow();
                };
                serverDashboardPanel.RefreshNowRequested += (s, e) =>
                {
                    foreach (var st in serverPollStates.Values) st.NextPollUtc = DateTimeOffset.MinValue;
                    _ = PollAllConnectedServersAsync(force: true);
                };
                serverDashboardPanel.IntervalChanged += (s, secs) =>
                {
                    foreach (var st in serverPollStates.Values) st.NextPollUtc = DateTimeOffset.MinValue;
                };
                serverDashboardPanel.PausedChanged += (s, paused) =>
                {
                    if (paused && !IsTelemetryBarVisible)
                    {
                        DisposeCachedTelemetryCollectors();
                    }
                    else if (!paused)
                    {
                        foreach (var st in serverPollStates.Values) st.NextPollUtc = DateTimeOffset.MinValue;
                        UpdateTelemetryCoordinatorState();
                    }
                };
                serverDashboardPanel.VisibleChanged += (s, e) =>
                {
                    if (serverDashboardMenuItem != null && !serverDashboardPanel.IsDisposed)
                        serverDashboardMenuItem.Checked = serverDashboardPanel.Visible && !serverDashboardPanel.IsHidden;
                    UpdateTelemetryCoordinatorState();
                };
            }

            serverDashboardPanel.Show(this.DockPanel, DockState.Document);
            serverDashboardPanel.Activate();
            if (serverDashboardMenuItem != null) serverDashboardMenuItem.Checked = true;
            serverDashboardPanel.UpdateServers(telemetryHistory.GetAllServers());
            UpdateTelemetryCoordinatorState();
        }

        private ctlPuttyPanel FindPuttyPanelByServerKey(string serverKey)
        {
            if (this.DockPanel == null || string.IsNullOrWhiteSpace(serverKey)) return null;
            foreach (IDockContent doc in VisualOrderTabSwitchStrategy.GetDocuments(this.DockPanel))
            {
                if (doc is ctlPuttyPanel p && p.Session != null)
                {
                    if (string.Equals(GetServerPollKey(p.Session), serverKey, StringComparison.OrdinalIgnoreCase))
                        return p;
                }
            }
            return null;
        }

        private static string GetServerPollKey(SessionData session)
        {
            return !string.IsNullOrWhiteSpace(session.SessionId) ? session.SessionId : (session.SessionName ?? session.Host ?? "unknown");
        }

        private string GetProDataDirectory()
        {
            return !string.IsNullOrWhiteSpace(SuperPuTTY.Settings.SettingsFolder)
                ? SuperPuTTY.Settings.SettingsFolder
                : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "SuperPuttyPro");
        }

        private SuperPutty.Security.Vault.AesGcmArgon2Vault GetActiveVault()
        {
            if (activeVault == null)
            {
                string vaultPath = Path.Combine(GetProDataDirectory(), "vault.spvault.json");
                activeVault = new SuperPutty.Security.Vault.AesGcmArgon2Vault(vaultPath);
            }
            return activeVault;
        }

        private void NotifyVaultStateChanged()
        {
            var vault = GetActiveVault();
            if (!vault.IsUnlocked)
            {
                DisposeCachedTelemetryCollectors();
            }
            ActivityAudit.Log(
                SuperPutty.Core.Abstractions.AuditEventType.Vault,
                "vault",
                "Credential Vault",
                string.Empty,
                Environment.UserName,
                vault.IsUnlocked ? "Vault unlocked" : "Vault locked",
                vault.IsUnlocked ? "Master key active in memory" : "Master key zeroed",
                success: true);
            if (tunnelManagerPanel != null && !tunnelManagerPanel.IsDisposed)
            {
                tunnelManagerPanel.RefreshVaultEntries();
            }
            foreach (SftpDockWindow sftpTab in openSftpTabs.ToArray())
            {
                if (sftpTab != null && !sftpTab.IsDisposed)
                {
                    sftpTab.RefreshVaultEntries();
                }
            }
        }

        private SuperPutty.Windows.Vault.VaultAutoLockMonitor vaultAutoLockMonitor;

        private string GetVaultAutoUnlockPath() => Path.Combine(GetProDataDirectory(), "vault.autounlock.dpapi");
        private string GetVaultHelloPath() => Path.Combine(GetProDataDirectory(), "vault.hello.dpapi");

        private void InitializeVaultAutoLockAndAutoUnlock()
        {
            vaultAutoLockMonitor = new SuperPutty.Windows.Vault.VaultAutoLockMonitor(() =>
            {
                if (IsDisposed) return;
                if (InvokeRequired)
                {
                    BeginInvoke(new Action(LockActiveVaultAndRefresh));
                }
                else
                {
                    LockActiveVaultAndRefresh();
                }
            });
            ApplyVaultAutoLockPreferences();
            vaultAutoLockMonitor.Start();

            // Opt-in DPAPI auto-unlock on Windows login (never stores plaintext passphrase)
            string mode = GetAppPref("VaultUnlockMode", "WindowsHelloDpapi");
            if (string.Equals(mode, nameof(SuperPutty.Windows.Vault.VaultUnlockMode.AutoUnlockOnLoginDpapi), StringComparison.OrdinalIgnoreCase))
            {
                var vault = GetActiveVault();
                if (vault.VaultExists && !vault.IsUnlocked)
                {
                    byte[] unsealed = SuperPutty.Windows.Vault.VaultAutoLockMonitor.TryUnsealAutoUnlockKey(GetVaultAutoUnlockPath());
                    if (unsealed != null)
                    {
                        try
                        {
                            if (vault.UnlockWithMasterKey(unsealed))
                            {
                                SuperPuTTY.ReportStatus("Credential vault auto-unlocked via Windows DPAPI.");
                            }
                        }
                        finally
                        {
                            System.Security.Cryptography.CryptographicOperations.ZeroMemory(unsealed);
                        }
                    }
                }
            }
        }

        private void ApplyVaultAutoLockPreferences()
        {
            if (vaultAutoLockMonitor == null) return;
            vaultAutoLockMonitor.IdleTimeoutMinutes = int.TryParse(GetAppPref("VaultIdleLockMinutes", "15"), out int m) ? m : 15;
            vaultAutoLockMonitor.LockOnSessionLock = !string.Equals(GetAppPref("VaultLockOnSessionLock", "true"), "false", StringComparison.OrdinalIgnoreCase);
            vaultAutoLockMonitor.LockOnSleep = !string.Equals(GetAppPref("VaultLockOnSleep", "true"), "false", StringComparison.OrdinalIgnoreCase);
        }

        private static string GetAppPref(string key, string fallback)
        {
            if (SuperPuTTY.AppConfig?.Preferences != null &&
                SuperPuTTY.AppConfig.Preferences.TryGetValue(key, out string val) &&
                !string.IsNullOrWhiteSpace(val))
            {
                return val;
            }
            return fallback;
        }

        private void LockActiveVaultAndRefresh()
        {
            if (activeVault != null && activeVault.IsUnlocked)
            {
                activeVault.Lock();
                credentialVaultPanel?.RefreshUi();
                NotifyVaultStateChanged();
                SuperPuTTY.ReportStatus("Credential vault auto-locked.");
            }
        }

        private void OpenVaultSettingsDialog()
        {
            using var dlg = new VaultSettingsDialog(GetActiveVault(), GetVaultHelloPath(), GetVaultAutoUnlockPath());
            dlg.SettingsApplied += (s, e) =>
            {
                ApplyVaultAutoLockPreferences();
                credentialVaultPanel?.RefreshUi();
                NotifyVaultStateChanged();
            };
            ShowModalSafely(dlg);
        }

        private void OpenVaultManager()
        {
            var vault = GetActiveVault();
            if (credentialVaultPanel == null || credentialVaultPanel.IsDisposed)
            {
                credentialVaultPanel = new CredentialVaultPanel(vault, OpenVaultUnlockAsync, OpenVaultSettingsDialog);
                credentialVaultPanel.VaultStateChanged += (s, e) => NotifyVaultStateChanged();
            }
            credentialVaultPanel.RefreshUi();
            credentialVaultPanel.Show(this.DockPanel, DockState.DockBottom);
        }

        private void OpenSftpPanel()
        {
            SessionData activeSession = (this.DockPanel.ActiveDocument is ctlPuttyPanel active) ? active.Session : null;
            OpenSftpForSession(activeSession);
        }

        public void OpenSftpForSession(SessionData session)
        {
            SftpDockWindow sftpTab = new SftpDockWindow
            {
                UnlockVaultRequested = OpenVaultUnlockAsync
            };
            sftpTab.FormClosed += (s, e) => openSftpTabs.Remove(sftpTab);
            openSftpTabs.Add(sftpTab);

            if (session != null && !string.IsNullOrWhiteSpace(session.SessionName))
            {
                sftpTab.SessionDisplayName = session.SessionName;
            }

            this.SuspendLayout();
            try
            {
                sftpTab.AttachVault(GetActiveVault());
                sftpTab.Show(this.DockPanel, DockState.Document);
                sftpTab.Activate();
            }
            finally
            {
                this.ResumeLayout(true);
            }

            if (session != null)
            {
                var resolved = ResolveEffectiveEndpoint(session);
                if (string.IsNullOrWhiteSpace(sftpTab.SessionDisplayName) && !string.IsNullOrWhiteSpace(resolved.Host))
                {
                    sftpTab.SessionDisplayName = resolved.Host;
                }
                sftpTab.LoadFromSession(
                    resolved.Host,
                    resolved.Port,
                    resolved.Username,
                    resolved.PublicKeyFile,
                    session.LocalPath,
                    session.RemotePath,
                    session.VaultReferenceId,
                    autoConnect: true);
            }
        }

        private (string Host, int Port, string Username, string PuttyProfile, string PublicKeyFile) ResolveEffectiveEndpoint(SessionData session)
        {
            string host = session?.Host ?? string.Empty;
            int port = session != null && session.Port > 0 ? session.Port : 22;
            string user = session?.Username ?? string.Empty;
            string profile = session?.PuttySession ?? string.Empty;
            string publicKeyFile = string.Empty;

            if (!string.IsNullOrWhiteSpace(profile))
            {
                try
                {
                    Microsoft.Win32.RegistryKey key =
                        Microsoft.Win32.Registry.CurrentUser.OpenSubKey(@"Software\SimonTatham\PuTTY\Sessions\" + profile)
                        ?? Microsoft.Win32.Registry.CurrentUser.OpenSubKey(@"Software\SimonTatham\PuTTY\Sessions\" + Uri.EscapeDataString(profile));
                    using (key)
                    {
                        if (key != null)
                        {
                            if (string.IsNullOrWhiteSpace(host))
                                host = Convert.ToString(key.GetValue("HostName")) ?? string.Empty;
                            if (string.IsNullOrWhiteSpace(user))
                                user = Convert.ToString(key.GetValue("UserName")) ?? string.Empty;
                            object regPort = key.GetValue("PortNumber");
                            if (regPort != null && string.IsNullOrWhiteSpace(session?.Host) && int.TryParse(regPort.ToString(), out int p) && p > 0)
                                port = p;
                            publicKeyFile = Convert.ToString(key.GetValue("PublicKeyFile")) ?? string.Empty;
                        }
                    }
                }
                catch { }
            }

            return (host, port, user, profile, publicKeyFile);
        }

        private readonly record struct PuttyProfileTelemetryMeta(
            string Host,
            int Port,
            string Username,
            string PublicKeyFile,
            string PortForwardings,
            int ProxyMethod);

        private PuttyProfileTelemetryMeta ReadPuttyProfileTelemetryMetadata(string profile)
        {
            if (string.IsNullOrWhiteSpace(profile))
                return new PuttyProfileTelemetryMeta(string.Empty, 22, string.Empty, string.Empty, string.Empty, 0);

            try
            {
                Microsoft.Win32.RegistryKey key =
                    Microsoft.Win32.Registry.CurrentUser.OpenSubKey(@"Software\SimonTatham\PuTTY\Sessions\" + profile)
                    ?? Microsoft.Win32.Registry.CurrentUser.OpenSubKey(@"Software\SimonTatham\PuTTY\Sessions\" + Uri.EscapeDataString(profile));
                using (key)
                {
                    if (key != null)
                    {
                        string host = Convert.ToString(key.GetValue("HostName")) ?? string.Empty;
                        int port = 22;
                        object regPort = key.GetValue("PortNumber");
                        if (regPort != null && int.TryParse(regPort.ToString(), out int parsedPort) && parsedPort > 0 && parsedPort <= 65535)
                            port = parsedPort;
                        string user = Convert.ToString(key.GetValue("UserName")) ?? string.Empty;
                        string keyFile = Convert.ToString(key.GetValue("PublicKeyFile")) ?? string.Empty;
                        string portForwardings = Convert.ToString(key.GetValue("PortForwardings")) ?? string.Empty;
                        int proxyMethod = 0;
                        object regProxy = key.GetValue("ProxyMethod");
                        if (regProxy != null && int.TryParse(regProxy.ToString(), out int parsedProxy))
                            proxyMethod = parsedProxy;
                        return new PuttyProfileTelemetryMeta(host, port, user, keyFile, portForwardings, proxyMethod);
                    }
                }
            }
            catch { }

            return new PuttyProfileTelemetryMeta(string.Empty, 22, string.Empty, string.Empty, string.Empty, 0);
        }

        private string FindPlinkExecutable()
        {
            string puttyExe = SuperPuTTY.Settings.PuttyExe;
            if (!string.IsNullOrWhiteSpace(puttyExe))
            {
                string dir = Path.GetDirectoryName(puttyExe);
                if (!string.IsNullOrEmpty(dir))
                {
                    string sibling = Path.Combine(dir, "plink.exe");
                    if (File.Exists(sibling)) return sibling;
                }
            }
            return null;
        }

        private void ToggleTelemetryBar()
        {
            if (telemetryBar == null || telemetryBar.IsDisposed)
            {
                telemetryBar = new TelemetryBarControl { Visible = false };
                this.toolStripContainer1.ContentPanel.Controls.Add(telemetryBar);
                telemetryBar.BringToFront();
                this.DockPanel.BringToFront();
            }

            bool show = !telemetryBar.Visible;
            telemetryBar.Visible = show;
            if (telemetryMenuItem != null)
            {
                telemetryMenuItem.Checked = show;
            }

            if (show)
            {
                telemetryBar.UpdateSnapshot(null);
                UpdateTelemetryCoordinatorState();
                StartTelemetryPollingIfConfigured();
            }
            else
            {
                telemetryBar.SetSourceText(string.Empty);
                UpdateTelemetryCoordinatorState();
                SuperPuTTY.ReportStatus("Telemetry bar hidden.");
            }
        }

        private bool IsDashboardVisible =>
            serverDashboardPanel != null && !serverDashboardPanel.IsDisposed && !serverDashboardPanel.IsHidden;

        private bool IsDashboardActivelyViewed =>
            IsDashboardVisible && serverDashboardPanel.IsActiveDashboardTab;

        private bool IsTelemetryBarVisible =>
            telemetryBar != null && !telemetryBar.IsDisposed && telemetryBar.Visible;

        private bool HasOpenTelemetryCollectors =>
            serverPollStates.Values.Any(st => st.Collector != null || st.PlinkCollector != null);

        private void UpdateTelemetryCoordinatorState()
        {
            if (!IsDashboardVisible && !IsTelemetryBarVisible)
            {
                StopTelemetryPolling();
                return;
            }

            if (IsDashboardActivelyViewed || IsTelemetryBarVisible)
            {
                if (telemetryTimer == null)
                {
                    telemetryTimer = new System.Windows.Forms.Timer { Interval = 2000 };
                    telemetryTimer.Tick += async (s, e) => await PollAllConnectedServersAsync(force: false);
                    telemetryTimer.Start();
                }

                _ = PollAllConnectedServersAsync(force: false);
            }
            else if (!HasOpenTelemetryCollectors)
            {
                StopTelemetryPolling();
            }
            // Otherwise keep the lightweight timer ticking ONLY to gracefully close idle persistent
            // SSH telemetry sessions after IdleCloseSeconds (zero probes sent while in background).
        }

        private void CloseIdleTelemetryCollectors()
        {
            DateTimeOffset cutoff = DateTimeOffset.UtcNow.AddSeconds(-SuperPutty.Core.Telemetry.PlinkTelemetryHelpers.IdleCloseSeconds);
            foreach (ServerPollState st in serverPollStates.Values)
            {
                if (!st.InFlight && st.LastUsedUtc < cutoff && (st.Collector != null || st.PlinkCollector != null))
                {
                    st.DisposeCollectors();
                }
            }
        }

        private void DisposeCachedTelemetryCollectors()
        {
            foreach (ServerPollState st in serverPollStates.Values)
            {
                st.DisposeCollectors();
            }
        }

        private void StartTelemetryPollingIfConfigured()
        {
            if (!IsTelemetryBarVisible || telemetryBar == null || telemetryBar.IsDisposed)
            {
                return;
            }

            if (!(this.DockPanel.ActiveDocument is ctlPuttyPanel active) || active.Session == null)
            {
                telemetryBar.UpdateSnapshot(null);
                telemetryBar.SetSourceText("No active SSH tab.");
                return;
            }

            string activeKey = GetServerPollKey(active.Session);
            var existing = telemetryHistory.GetServer(activeKey);
            if (existing != null && existing.Latest != null)
            {
                var rawCompat = new SuperPutty.Core.Models.TelemetrySnapshot(
                    existing.Latest.TimestampUtc,
                    existing.Latest.Load1m,
                    existing.Latest.MemoryUsedBytes,
                    existing.Latest.MemoryTotalBytes,
                    existing.Latest.DiskUsagePercent,
                    existing.Latest.UptimeDisplay,
                    Load1m: existing.Latest.Load1m,
                    Load5m: existing.Latest.Load5m,
                    Load15m: existing.Latest.Load15m);
                telemetryBar.UpdateSnapshot(rawCompat, existing.Latest.CpuUsagePercent);
                telemetryBar.SetSourceText($"{existing.SourceLabel} {(existing.IsConnected ? "live" : existing.LastError ?? "offline")}");
            }
            else
            {
                telemetryBar.UpdateSnapshot(null);
                telemetryBar.SetSourceText($"[{active.Session.SessionName}] polling...");
            }

            UpdateTelemetryCoordinatorState();
        }

        private async System.Threading.Tasks.Task PollAllConnectedServersAsync(bool force)
        {
            if (this.IsDisposed || this.DockPanel == null) return;
            if (!IsDashboardVisible && !IsTelemetryBarVisible)
            {
                StopTelemetryPolling();
                return;
            }

            // Suspend ALL background SSH polling when the user is working in a terminal tab
            // (unless the bottom Telemetry Bar is explicitly enabled). Gracefully close idle
            // persistent telemetry sessions after IdleCloseSeconds so switching tabs briefly
            // does not cause reconnect churn.
            bool dashboardActive = IsDashboardActivelyViewed;
            if (!force && !dashboardActive && !IsTelemetryBarVisible)
            {
                CloseIdleTelemetryCollectors();
                if (!HasOpenTelemetryCollectors)
                {
                    StopTelemetryPolling();
                }
                return;
            }
            if (!force && dashboardActive && serverDashboardPanel.IsPaused && !IsTelemetryBarVisible)
            {
                return;
            }

            string plinkExe = FindPlinkExecutable();
            var vault = GetActiveVault();
            int baseIntervalSec = (serverDashboardPanel != null && !serverDashboardPanel.IsDisposed)
                ? serverDashboardPanel.PollingIntervalSeconds
                : SuperPutty.Core.Telemetry.PlinkTelemetryHelpers.DefaultPollingIntervalSeconds;

            var openPanels = new List<ctlPuttyPanel>();
            var activeKeys = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (IDockContent doc in VisualOrderTabSwitchStrategy.GetDocuments(this.DockPanel))
            {
                if (doc is ctlPuttyPanel panel && panel.Session != null)
                {
                    string key = GetServerPollKey(panel.Session);
                    if (panel.Session.ExcludeFromDashboard)
                    {
                        if (serverPollStates.TryGetValue(key, out ServerPollState excludedState))
                        {
                            excludedState.DisposeCollectors();
                            serverPollStates.Remove(key);
                        }
                        telemetryHistory.RemoveServer(key);
                        continue;
                    }
                    openPanels.Add(panel);
                    activeKeys.Add(key);
                }
            }

            foreach (string staleKey in serverPollStates.Keys.Where(k => !activeKeys.Contains(k)).ToList())
            {
                if (serverPollStates.TryGetValue(staleKey, out ServerPollState stale))
                {
                    stale.DisposeCollectors();
                    serverPollStates.Remove(staleKey);
                }
                telemetryHistory.RemoveServer(staleKey);
            }

            DateTimeOffset now = DateTimeOffset.UtcNow;
            var pollTasks = new List<System.Threading.Tasks.Task>();

            foreach (ctlPuttyPanel panel in openPanels)
            {
                SessionData session = panel.Session;
                string key = GetServerPollKey(session);
                if (!serverPollStates.TryGetValue(key, out ServerPollState state))
                {
                    state = new ServerPollState();
                    serverPollStates[key] = state;
                }

                var resolved = ResolveEffectiveEndpoint(session);
                var profileMeta = ReadPuttyProfileTelemetryMetadata(resolved.PuttyProfile);
                string endpoint = !string.IsNullOrWhiteSpace(resolved.Host)
                    ? $"{resolved.Host}:{resolved.Port}"
                    : (resolved.PuttyProfile ?? session.SessionName);
                string env = EnvironmentVisuals.GetBadgeText(EnvironmentVisuals.GetEnvironment(session));

                bool hasPlinkProfile = !string.IsNullOrEmpty(plinkExe) &&
                                       !string.IsNullOrWhiteSpace(resolved.PuttyProfile) &&
                                       !string.Equals(resolved.PuttyProfile, PuttyDataHelper.SessionDefaultSettings, StringComparison.OrdinalIgnoreCase);

                string safeProfileKey = !string.IsNullOrWhiteSpace(profileMeta.PublicKeyFile) && File.Exists(profileMeta.PublicKeyFile)
                    ? profileMeta.PublicKeyFile
                    : null;

                SuperPutty.Core.Telemetry.PlinkLaunchPlan plinkPlan = null;
                bool canUsePlink = false;
                if (hasPlinkProfile)
                {
                    plinkPlan = SuperPutty.Core.Telemetry.PlinkTelemetryHelpers.BuildLaunchPlan(
                        puttyProfile: resolved.PuttyProfile,
                        profilePortForwardings: profileMeta.PortForwardings,
                        profileHost: profileMeta.Host,
                        profilePort: profileMeta.Port,
                        profileUser: profileMeta.Username,
                        profileKeyFile: safeProfileKey,
                        profileProxyMethod: profileMeta.ProxyMethod,
                        sessionHost: session.Host,
                        sessionPort: session.Port,
                        sessionUser: session.Username);
                    canUsePlink = plinkPlan.CanLaunch;
                }

                string regSourceLabel = canUsePlink
                    ? plinkPlan.SourceLabel
                    : (plinkPlan != null && !string.IsNullOrWhiteSpace(plinkPlan.SkipReason)
                        ? plinkPlan.SourceLabel
                        : $"SSH.NET:{endpoint}");

                telemetryHistory.RegisterServer(key, session.SessionName, env, endpoint, regSourceLabel);

                if (state.InFlight) continue;
                if (!force && now < state.NextPollUtc) continue;

                string vaultRef = session.VaultReferenceId;
                byte[] vaultKeyBytes = null;
                string vaultSecret = null;
                string vaultKeyPath = null;
                if (!canUsePlink && vault.IsUnlocked)
                {
                    string lookup = !string.IsNullOrWhiteSpace(vaultRef) ? vaultRef : null;
                    if (lookup == null)
                    {
                        var entries = vault.ListEntries();
                        if (entries.Any(e => string.Equals(e.ReferenceId, session.SessionId, StringComparison.OrdinalIgnoreCase))) lookup = session.SessionId;
                        else if (entries.Any(e => string.Equals(e.ReferenceId, session.SessionName, StringComparison.OrdinalIgnoreCase))) lookup = session.SessionName;
                    }
                    if (lookup != null)
                    {
                        using var cred = vault.GetSecret(lookup);
                        if (cred != null)
                        {
                            if (cred.Kind == SuperPutty.Core.Models.CredentialKind.PrivateKeyContent)
                                vaultKeyBytes = cred.AsSpan().ToArray();
                            else if (cred.Kind == SuperPutty.Core.Models.CredentialKind.PrivateKeyPath)
                                vaultKeyPath = cred.CopyAsUtf8String();
                            else
                                vaultSecret = cred.CopyAsUtf8String();
                        }
                    }
                }

                string effectiveKeyPath = !string.IsNullOrWhiteSpace(vaultKeyPath) ? vaultKeyPath : resolved.PublicKeyFile;
                bool hasSshNetAuth = !string.IsNullOrWhiteSpace(resolved.Host) &&
                                     ((vaultKeyBytes != null && vaultKeyBytes.Length > 0) ||
                                      !string.IsNullOrEmpty(vaultSecret) ||
                                      (!string.IsNullOrWhiteSpace(effectiveKeyPath) && File.Exists(effectiveKeyPath) && !effectiveKeyPath.EndsWith(".ppk", StringComparison.OrdinalIgnoreCase)));

                if (!canUsePlink && !hasSshNetAuth)
                {
                    if (vaultKeyBytes != null) System.Security.Cryptography.CryptographicOperations.ZeroMemory(vaultKeyBytes);
                    state.DisposeCollectors();
                    string reason = plinkPlan != null && !string.IsNullOrWhiteSpace(plinkPlan.SkipReason)
                        ? plinkPlan.SkipReason
                        : "Install plink.exe or bind a Vault Secret";
                    telemetryHistory.RecordError(key, session.SessionName, env, endpoint,
                        plinkPlan != null ? plinkPlan.SourceLabel : "unconfigured",
                        reason, markCritical: false);
                    state.NextPollUtc = now.AddSeconds(Math.Max(30, baseIntervalSec * 3));
                    continue;
                }

                string sourceLabel = canUsePlink
                    ? $"[{plinkPlan.SourceLabel}]"
                    : $"[SSH.NET: {endpoint}]";

                state.InFlight = true;
                state.LastUsedUtc = now;
                pollTasks.Add(PollSingleServerAsync(key, session.SessionName, env, endpoint, sourceLabel, canUsePlink, plinkExe, plinkPlan, resolved, effectiveKeyPath, vaultSecret, vaultKeyBytes, state, baseIntervalSec));
            }

            if (IsDashboardActivelyViewed)
            {
                serverDashboardPanel.UpdateServers(telemetryHistory.GetAllServers());
            }

            if (pollTasks.Count > 0)
            {
                await System.Threading.Tasks.Task.WhenAll(pollTasks);
                if (!this.IsDisposed)
                {
                    if (IsDashboardActivelyViewed)
                    {
                        serverDashboardPanel.UpdateServers(telemetryHistory.GetAllServers());
                    }
                    RefreshActiveTelemetryBarFromHistory();
                }
            }
            else
            {
                RefreshActiveTelemetryBarFromHistory();
            }
        }

        private async System.Threading.Tasks.Task PollSingleServerAsync(
            string key,
            string displayName,
            string env,
            string endpoint,
            string sourceLabel,
            bool canUsePlink,
            string plinkExe,
            SuperPutty.Core.Telemetry.PlinkLaunchPlan plinkPlan,
            (string Host, int Port, string Username, string PuttyProfile, string PublicKeyFile) resolved,
            string effectiveKeyPath,
            string vaultSecret,
            byte[] vaultKeyBytes,
            ServerPollState state,
            int baseIntervalSec)
        {
            await telemetryConcurrency.WaitAsync().ConfigureAwait(false);
            try
            {
                SuperPutty.Core.Models.TelemetrySnapshot snap = null;
                string errorHint = null;
                if (canUsePlink && plinkPlan != null)
                {
                    string planId = plinkPlan.BuildIdentity(plinkExe);
                    if (state.PlinkCollector == null || state.PlinkCollectorIdentity != planId)
                    {
                        try { state.PlinkCollector?.Dispose(); } catch { }
                        state.PlinkCollector = new SuperPutty.Windows.Ssh.PersistentPlinkTelemetryCollector(plinkExe, plinkPlan);
                        state.PlinkCollectorIdentity = planId;
                    }
                    var probe = await state.PlinkCollector.CollectAsync().ConfigureAwait(false);
                    snap = probe.Snapshot;
                    errorHint = probe.ErrorHint;
                }
                else
                {
                    string user = string.IsNullOrWhiteSpace(resolved.Username) ? Environment.UserName : resolved.Username;
                    string collectorId = $"{resolved.Host}:{resolved.Port}:{user}:{effectiveKeyPath}:{vaultKeyBytes?.Length ?? 0}";
                    if (state.Collector == null || state.CollectorIdentity != collectorId)
                    {
                        try { state.Collector?.Dispose(); } catch { }
                        bool hasKey = (vaultKeyBytes != null && vaultKeyBytes.Length > 0) || !string.IsNullOrWhiteSpace(effectiveKeyPath);
                        state.Collector = SuperPutty.Windows.Ssh.SshNetTelemetryCollector.Create(
                            resolved.Host,
                            resolved.Port,
                            user,
                            privateKeyPath: (vaultKeyBytes != null && vaultKeyBytes.Length > 0) ? null : effectiveKeyPath,
                            password: hasKey ? null : vaultSecret,
                            privateKeyPassphrase: hasKey ? vaultSecret : null,
                            privateKeyBytes: vaultKeyBytes);
                        state.CollectorIdentity = collectorId;
                    }
                    snap = await state.Collector.CollectAsync().ConfigureAwait(false);
                    if (snap != null && !snap.HasAnyMetric)
                    {
                        snap = null;
                        errorHint = "no metrics returned";
                    }
                }

                if (snap != null && snap.HasAnyMetric)
                {
                    telemetryHistory.RecordSnapshot(key, displayName, env, endpoint, sourceLabel, snap);
                    state.ConsecutiveFailures = 0;
                    var latest = telemetryHistory.GetServer(key)?.Latest;
                    int nextSec = SuperPutty.Core.Telemetry.PlinkTelemetryHelpers.ComputeRetryBackoffSeconds(
                        consecutiveFailures: 0,
                        baseIntervalSeconds: baseIntervalSec,
                        cpuUsagePercent: latest?.CpuUsagePercent,
                        load1m: latest?.Load1m ?? snap.Load1m);
                    state.NextPollUtc = DateTimeOffset.UtcNow.AddSeconds(nextSec);
                }
                else
                {
                    state.ConsecutiveFailures++;
                    int backoff = SuperPutty.Core.Telemetry.PlinkTelemetryHelpers.ComputeRetryBackoffSeconds(
                        consecutiveFailures: state.ConsecutiveFailures,
                        baseIntervalSeconds: baseIntervalSec);
                    state.NextPollUtc = DateTimeOffset.UtcNow.AddSeconds(backoff);
                    telemetryHistory.RecordError(key, displayName, env, endpoint, sourceLabel, errorHint ?? "no response");
                }
            }
            catch (Exception ex)
            {
                state.ConsecutiveFailures++;
                int backoff = SuperPutty.Core.Telemetry.PlinkTelemetryHelpers.ComputeRetryBackoffSeconds(
                    consecutiveFailures: state.ConsecutiveFailures,
                    baseIntervalSeconds: baseIntervalSec);
                state.NextPollUtc = DateTimeOffset.UtcNow.AddSeconds(backoff);
                telemetryHistory.RecordError(key, displayName, env, endpoint, sourceLabel, SensitiveDataRedactor.Redact(ex.Message));
            }
            finally
            {
                if (vaultKeyBytes != null) System.Security.Cryptography.CryptographicOperations.ZeroMemory(vaultKeyBytes);
                state.LastUsedUtc = DateTimeOffset.UtcNow;
                state.InFlight = false;
                telemetryConcurrency.Release();
            }
        }

        private void RefreshActiveTelemetryBarFromHistory()
        {
            if (!IsTelemetryBarVisible || telemetryBar == null || telemetryBar.IsDisposed) return;
            if (!(this.DockPanel.ActiveDocument is ctlPuttyPanel active) || active.Session == null)
            {
                telemetryBar.UpdateSnapshot(null);
                telemetryBar.SetSourceText("No active SSH tab.");
                return;
            }

            string key = GetServerPollKey(active.Session);
            var h = telemetryHistory.GetServer(key);
            if (h != null && h.Latest != null)
            {
                var snap = new SuperPutty.Core.Models.TelemetrySnapshot(
                    h.Latest.TimestampUtc,
                    h.Latest.Load1m,
                    h.Latest.MemoryUsedBytes,
                    h.Latest.MemoryTotalBytes,
                    h.Latest.DiskUsagePercent,
                    h.Latest.UptimeDisplay,
                    Load1m: h.Latest.Load1m,
                    Load5m: h.Latest.Load5m,
                    Load15m: h.Latest.Load15m);
                telemetryBar.UpdateSnapshot(snap, h.Latest.CpuUsagePercent);
                telemetryBar.SetSourceText($"{h.SourceLabel} {(h.IsConnected ? "live" : h.LastError ?? "offline")}");
            }
            else if (h != null && !string.IsNullOrWhiteSpace(h.LastError))
            {
                telemetryBar.UpdateSnapshot(null);
                telemetryBar.SetSourceText($"{h.SourceLabel} {h.LastError}");
            }
            else
            {
                telemetryBar.UpdateSnapshot(null);
                telemetryBar.SetSourceText($"Telemetry idle — install plink.exe beside putty.exe or bind a Vault Secret on '{active.Session.SessionName}'.");
            }
        }

        private void StopTelemetryPolling()
        {
            if (telemetryTimer != null)
            {
                telemetryTimer.Stop();
                telemetryTimer.Dispose();
                telemetryTimer = null;
            }
            if (telemetryCollector != null)
            {
                telemetryCollector.Dispose();
                telemetryCollector = null;
            }
            DisposeCachedTelemetryCollectors();
        }

        private void ImportFromOpenSshConfig()
        {
            try
            {
                string path = SuperPutty.Core.Sync.OpenSshConfigDocument.DefaultConfigPath;
                if (!File.Exists(path))
                {
                    using (var dlg = new OpenFileDialog { Title = "Select OpenSSH config", Filter = "SSH config (*)|*" })
                    {
                        if (ShowModalSafely(() => dlg.ShowDialog(this)) != DialogResult.OK) return;
                        path = dlg.FileName;
                    }
                }

                var doc = SuperPutty.Core.Sync.OpenSshConfigDocument.ParseFile(path);
                var records = doc.ToSessionRecords("OpenSSH");
                int added = 0;
                foreach (var r in records)
                {
                    if (SuperPuTTY.GetSessionById(r.SessionId) != null) continue;
                    var sd = new SessionData
                    {
                        SessionId = r.SessionId,
                        SessionName = r.SessionName,
                        Host = r.Host,
                        Port = r.Port,
                        Proto = ConnectionProtocol.SSH,
                        Username = r.Username,
                        Tags = "ssh-config"
                    };
                    SuperPuTTY.AddSession(sd);
                    added++;
                }
                SuperPuTTY.SaveSessions();
                MessageBox.Show(this, $"Imported {added} new host(s) from:\n{path}\n({records.Count} total aliases found).",
                    "OpenSSH Config Sync", MessageBoxButtons.OK, MessageBoxIcon.Information);
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, "OpenSSH import failed: " + SensitiveDataRedactor.Redact(ex.Message),
                    "OpenSSH Config Sync", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
        }

        private void ExportToOpenSshConfig()
        {
            try
            {
                string path = SuperPutty.Core.Sync.OpenSshConfigDocument.DefaultConfigPath;
                var doc = SuperPutty.Core.Sync.OpenSshConfigDocument.ParseFile(path);
                int exported = 0;
                foreach (SessionData s in SuperPuTTY.Sessions)
                {
                    if (s.Proto != ConnectionProtocol.SSH || string.IsNullOrWhiteSpace(s.Host)) continue;
                    string alias = string.IsNullOrWhiteSpace(s.SessionName) ? s.Host : s.SessionName.Replace(" ", "-");
                    doc.UpsertHost(alias, s.Host, s.Port > 0 ? s.Port : 22, s.Username);
                    exported++;
                }
                doc.SaveAtomically(path);
                MessageBox.Show(this, $"Updated {exported} SSH host(s) in:\n{path}\n(Comments and existing directives preserved; backup saved as .bak.)",
                    "OpenSSH Config Sync", MessageBoxButtons.OK, MessageBoxIcon.Information);
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, "OpenSSH export failed: " + SensitiveDataRedactor.Redact(ex.Message),
                    "OpenSSH Config Sync", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
        }

        private void ExportTeamInventory()
        {
            using (var dlg = new SaveFileDialog
            {
                Title = "Export Secret-Free Team Inventory",
                Filter = "Team Inventory JSON (*.json)|*.json",
                FileName = "team-inventory.json"
            })
            {
                if (ShowModalSafely(() => dlg.ShowDialog(this)) != DialogResult.OK) return;
                try
                {
                    var records = SuperPuTTY.Sessions.Select(s => new SuperPutty.Core.Models.SessionRecord(
                        SessionId: s.SessionId,
                        SessionName: s.SessionName,
                        Host: s.Host,
                        Port: s.Port,
                        Protocol: s.Proto.ToString(),
                        Username: s.Username,
                        Environment: SuperPutty.Core.Security.SafetyGuardService.InferEnvironment(s.Tags, s.SessionId),
                        Tags: (s.Tags ?? string.Empty).Split(new[] { ',', ';' }, StringSplitOptions.RemoveEmptyEntries).Select(t => t.Trim()).ToArray(),
                        PreferredBackend: SuperPutty.Core.Models.TerminalBackendKind.PuttySetParent,
                        SshAuth: new SuperPutty.Core.Models.SshAuthOptions(),
                        Tunnels: Array.Empty<SuperPutty.Core.Models.TunnelDefinition>(),
                        ExtraArgs: s.ExtraArgs));

                    var inventory = SuperPutty.Core.Sync.TeamInventorySyncService.ExportSanitizedTeamInventory(records);
                    SuperPutty.Core.Sync.TeamInventorySyncService.SaveTeamInventory(inventory, dlg.FileName);
                    MessageBox.Show(this, $"Exported {inventory.Sessions.Count} secret-free session(s) to:\n{dlg.FileName}",
                        "Team Inventory Export", MessageBoxButtons.OK, MessageBoxIcon.Information);
                }
                catch (Exception ex)
                {
                    MessageBox.Show(this, "Export failed: " + SensitiveDataRedactor.Redact(ex.Message),
                        "Team Inventory Export", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                }
            }
        }

        private void ImportTeamInventory()
        {
            using (var dlg = new OpenFileDialog
            {
                Title = "Import Team Inventory",
                Filter = "Team Inventory JSON (*.json)|*.json"
            })
            {
                if (ShowModalSafely(() => dlg.ShowDialog(this)) != DialogResult.OK) return;
                try
                {
                    var inventory = SuperPutty.Core.Sync.TeamInventorySyncService.LoadTeamInventory(dlg.FileName);
                    int added = 0;
                    foreach (var entry in inventory.Sessions)
                    {
                        if (SuperPuTTY.GetSessionById(entry.SessionId) != null) continue;
                        Enum.TryParse(entry.Protocol, true, out ConnectionProtocol proto);
                        var sd = new SessionData
                        {
                            SessionId = entry.SessionId,
                            SessionName = entry.SessionName,
                            Host = entry.Host,
                            Port = entry.Port,
                            Proto = proto,
                            Username = entry.Username,
                            Tags = entry.Tags != null ? string.Join(", ", entry.Tags) : string.Empty,
                            ExtraArgs = entry.ExtraArgs
                        };
                        SuperPuTTY.AddSession(sd);
                        added++;
                    }
                    SuperPuTTY.SaveSessions();
                    MessageBox.Show(this, $"Imported {added} new session(s) from:\n{dlg.FileName}",
                        "Team Inventory Import", MessageBoxButtons.OK, MessageBoxIcon.Information);
                }
                catch (Exception ex)
                {
                    MessageBox.Show(this, "Import failed: " + SensitiveDataRedactor.Redact(ex.Message),
                        "Team Inventory Import", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                }
            }
        }

        private void OpenPluginsDialog()
        {
            string pluginsDir = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "plugins");
            string bindingsPath = Path.Combine(GetProDataDirectory(), "local-bindings.json");
            using (var dlg = new PluginsDialog(pluginsDir, bindingsPath))
            {
                ShowModalSafely(dlg);
            }
        }

        private void OpenDynamicInventory()
        {
            if (dynamicInventoryPanel == null || dynamicInventoryPanel.IsDisposed)
            {
                dynamicInventoryPanel = new DynamicInventoryPanel(new SuperPutty.Core.Abstractions.IInventorySource[]
                {
                    new SuperPutty.Windows.Inventory.DockerInventorySource(),
                    new SuperPutty.Windows.Inventory.KubernetesInventorySource(),
                    new SuperPutty.Windows.Inventory.TailscaleInventorySource(),
                    new SuperPutty.Windows.Inventory.AwsSsmInventorySource(),
                    new SuperPutty.Windows.Inventory.AzureVmInventorySource()
                });
                dynamicInventoryPanel.ItemActivated += (s, item) =>
                {
                    OpenConPtyProfile(item.DisplayName, item.PreferredBackend, item.Host);
                };
            }
            dynamicInventoryPanel.Show(this.DockPanel, DockState.DockLeft);
        }

        private void OpenAiAssistant()
        {
            if (aiAssistantPanel == null || aiAssistantPanel.IsDisposed)
            {
                var aiSettings = new SuperPutty.Core.Models.AiAssistantSettings { Enabled = false };
                aiAssistantPanel = new AiAssistantPanel(aiSettings, text =>
                {
                    ctlPuttyPanel active = this.DockPanel.ActiveDocument as ctlPuttyPanel;
                    if (active == null || active.AppPanel == null)
                    {
                        return false;
                    }

                    var decision = SuperPutty.Core.Security.SafetyGuardService.EvaluatePaste(
                        EnvironmentVisuals.GetEnvironment(active.Session),
                        text);
                    if (!EnvironmentVisuals.ConfirmIfRequired(this, decision, "Confirm AI Text Insert — PROD"))
                    {
                        return false;
                    }

                    var cmd = new CommandData(text);
                    cmd.SendToTerminal(active.AppPanel.AppWindowHandle);
                    return true;
                });
            }
            aiAssistantPanel.Show(this.DockPanel, DockState.DockRight);
        }

        private void OpenConPtyProfile(string title, SuperPutty.Core.Models.TerminalBackendKind backend, string host = "localhost")
        {
            var record = new SuperPutty.Core.Models.SessionRecord(
                SessionId: $"ConPTY/{title}/{Guid.NewGuid():N}",
                SessionName: title,
                Host: host,
                Port: 22,
                Protocol: "ConPTY",
                Username: string.Empty,
                Environment: SuperPutty.Core.Models.EnvironmentTag.Dev,
                Tags: new[] { "conpty" },
                PreferredBackend: backend,
                SshAuth: new SuperPutty.Core.Models.SshAuthOptions(),
                Tunnels: Array.Empty<SuperPutty.Core.Models.TunnelDefinition>());

            var panel = new ConPtyTerminalPanel(record, backend);
            panel.BroadcastStateChanged += (s, e) =>
            {
                RefreshBroadcastTargetCounts();
                MarkWorkspaceDirty();
            };
            panel.SnippetPaletteRequested += (s, e) => OpenCommandPalette();
            SuperPuTTY.ApplyDockRestrictions(panel);
            panel.Show(this.DockPanel, DockState.Document);
            SuperPuTTY.ReportStatus($"Opened ConPTY profile: {title}");
        }

        private void OpenTunnelManager()
        {
            if (tunnelManagerPanel == null || tunnelManagerPanel.IsDisposed)
            {
                tunnelManagerPanel = new TunnelManagerPanel();
            }
            tunnelManagerPanel.AttachVault(GetActiveVault());
            if (this.DockPanel.ActiveDocument is ctlPuttyPanel active && active.Session != null)
            {
                var resolved = ResolveEffectiveEndpoint(active.Session);
                tunnelManagerPanel.PrefillConnection(resolved.Host, resolved.Port, resolved.Username);
                tunnelManagerPanel.SelectVaultEntry(active.Session.VaultReferenceId);
            }
            tunnelManagerPanel.Show(this.DockPanel, DockState.DockBottom);
        }

        private async System.Threading.Tasks.Task<bool> OpenVaultUnlockAsync()
        {
            string baseDir = GetProDataDirectory();
            string helloKeyPath = Path.Combine(baseDir, "vault.hello.dpapi");

            var vault = GetActiveVault();
            var hello = new SuperPutty.Windows.Hello.WindowsHelloVaultUnlock(helloKeyPath);
            bool helloAvailable = await hello.IsWindowsHelloAvailableAsync();

            if (vault.VaultExists && hello.HasSealedKey && helloAvailable)
            {
                byte[] unsealed = await hello.TryUnsealWithHelloAsync(this.Handle);
                if (unsealed != null)
                {
                    try
                    {
                        if (vault.UnlockWithMasterKey(unsealed))
                        {
                            SuperPuTTY.ReportStatus("Credential vault unlocked via Windows Hello.");
                            NotifyVaultStateChanged();
                            return true;
                        }
                    }
                    finally
                    {
                        System.Security.Cryptography.CryptographicOperations.ZeroMemory(unsealed);
                    }
                }
            }

            using (var dlg = new VaultUnlockDialog(!vault.VaultExists, helloAvailable))
            {
                if (ShowModalSafely(dlg) != DialogResult.OK || string.IsNullOrEmpty(dlg.Passphrase))
                {
                    return false;
                }

                bool ok;
                if (!vault.VaultExists)
                {
                    vault.InitializeNew(dlg.Passphrase);
                    ok = true;
                }
                else
                {
                    ok = vault.UnlockWithPassphrase(dlg.Passphrase);
                }

                if (!ok)
                {
                    MessageBox.Show(this, "Invalid master passphrase.", "Vault Unlock Failed", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    return false;
                }

                if (dlg.EnableWindowsHelloQuickUnlock && helloAvailable)
                {
                    byte[] keyCopy = vault.ExportMasterKeyCopy();
                    try
                    {
                        hello.SealMasterKey(keyCopy);
                    }
                    finally
                    {
                        System.Security.Cryptography.CryptographicOperations.ZeroMemory(keyCopy);
                    }
                }

                SuperPuTTY.ReportStatus("Credential vault unlocked.");
                NotifyVaultStateChanged();
                return true;
            }
        }

        private void ModernTheme_ThemeChanged(object sender, EventArgs e)
        {
            if (this.IsDisposed) return;

            if (themeMenuRoot != null)
            {
                foreach (ToolStripItem item in themeMenuRoot.DropDownItems)
                {
                    ToolStripMenuItem mi = item as ToolStripMenuItem;
                    if (mi != null && mi.Tag is ModernThemeMode)
                    {
                        mi.Checked = ((ModernThemeMode)mi.Tag == ModernTheme.CurrentMode);
                    }
                }
            }

            ModernTheme.ApplyTheme(this);
            ApplyModernToolbarIcons();
            broadcastBar?.ApplyPalette();
            foreach (IDockContent doc in this.DockPanel.Documents)
            {
                if (doc is ctlPuttyPanel pp && !pp.IsDisposed)
                {
                    pp.BackColor = ModernTheme.EffectiveTerminalBackground;
                    if (pp.AppPanel != null && !pp.AppPanel.IsDisposed)
                    {
                        pp.AppPanel.BackColor = ModernTheme.EffectiveTerminalBackground;
                    }
                }
            }
            this.Invalidate(true);
        }

        private void ApplyBrandIcon()
        {
            try
            {
                string iconPath = Path.Combine(Application.StartupPath, "Apps-utilities-terminal.ico");
                Icon brandIcon = File.Exists(iconPath)
                    ? new Icon(iconPath)
                    : Icon.ExtractAssociatedIcon(Application.ExecutablePath);
                if (brandIcon != null)
                {
                    this.Icon = brandIcon;
                    if (this.notifyicon != null)
                    {
                        this.notifyicon.Icon = brandIcon;
                    }
                }
            }
            catch (Exception ex)
            {
                Log.Debug("Could not apply brand icon: " + ex.Message);
            }
        }

        private void FixDpiScalingIssues()
        {
            this.tbComboProtocol.Size = DpiUtils.ScaleSize(this.tbComboProtocol.Size);
            this.tbComboProtocol.DropDownWidth = DpiUtils.ScaleWidth(this.tbComboProtocol.DropDownWidth);
            this.tbTxtBoxHost.Size = DpiUtils.ScaleSize(this.tbTxtBoxHost.Size);
            this.tbTxtBoxLogin.Size = DpiUtils.ScaleSize(this.tbTxtBoxLogin.Size);
            this.tbTxtBoxPassword.Size = DpiUtils.ScaleSize(this.tbTxtBoxPassword.Size);
            this.tbComboSession.Size = DpiUtils.ScaleSize(this.tbComboSession.Size);

            this.tsSendCommandCombo.Size = DpiUtils.ScaleSize(this.tsSendCommandCombo.Size);
            this.tsSendCommandCombo.DropDownWidth = DpiUtils.ScaleWidth(this.tsSendCommandCombo.DropDownWidth);
        }

        private void TsCommandHistory_ListChanged(object sender, ListChangedEventArgs e)
        {
            DateTime daysAgo = DateTime.UtcNow.Subtract(TimeSpan.FromDays(SuperPuTTY.Settings.SaveCommandHistoryDays));
            if (e.ListChangedType == ListChangedType.ItemAdded)
            {
                // purge duplicates from history
                HistoryEntry he = tsCommandHistory[e.NewIndex];
                for(int i = 0; i < tsCommandHistory.Count; i++)
                {
                    if(i != e.NewIndex 
                        && tsCommandHistory[i].Command.Equals(he.Command))
                    {
                        tsCommandHistory.RemoveAt(i);
                    }                    
                }
                
                for(int i = 0; i < tsCommandHistory.Count; i++)
                {
                    // purge old entries from history
                    if (tsCommandHistory[i].TimeStamp < daysAgo)
                    {
                        tsCommandHistory.RemoveAt(i);
                    }
                }           
            }
        }       

        void DockPanel_ContentAdded(object sender, DockContentEventArgs e)
        {
            ctlPuttyPanel p = e.Content as ctlPuttyPanel;
            if (p != null)
            {
                p.TextChanged += puttyPanel_TextChanged;
                p.BroadcastStateChanged += puttyPanel_BroadcastStateChanged;
                if (p.Session != null)
                {
                    ActivityAudit.Log(
                        SuperPutty.Core.Abstractions.AuditEventType.SessionConnect,
                        p.Session.SessionId,
                        p.Session.SessionName,
                        EnvironmentVisuals.GetBadgeText(EnvironmentVisuals.GetEnvironment(p.Session)),
                        p.Session.Username,
                        $"Opened {p.Session.Proto} session",
                        $"{p.Session.Host}:{p.Session.Port}",
                        success: true);
                }
            }
            RefreshBroadcastTargetCounts();
            MarkWorkspaceDirty();
        }

        void DockPanel_ContentRemoved(object sender, DockContentEventArgs e)
        {
            ctlPuttyPanel p = e.Content as ctlPuttyPanel;
            if (p != null)
            {
                p.TextChanged -= puttyPanel_TextChanged;
                p.BroadcastStateChanged -= puttyPanel_BroadcastStateChanged;
                if (p.Session != null)
                {
                    ActivityAudit.Log(
                        SuperPutty.Core.Abstractions.AuditEventType.SessionDisconnect,
                        p.Session.SessionId,
                        p.Session.SessionName,
                        EnvironmentVisuals.GetBadgeText(EnvironmentVisuals.GetEnvironment(p.Session)),
                        p.Session.Username,
                        $"Closed {p.Session.Proto} session",
                        $"{p.Session.Host}:{p.Session.Port}",
                        success: true);
                }
            }
            RefreshBroadcastTargetCounts();
            MarkWorkspaceDirty();
        }

        void puttyPanel_BroadcastStateChanged(object sender, EventArgs e)
        {
            terminalTabBar?.Invalidate();
            RefreshBroadcastTargetCounts();
            MarkWorkspaceDirty();
        }

        void puttyPanel_TextChanged(object sender, EventArgs e)
        {
            ctlPuttyPanel p = (ctlPuttyPanel)sender;
            if (p == this.DockPanel.ActiveDocument)
            {
                UpdateWindowText(p.Text);
            }
            MarkWorkspaceDirty();
        }

        void UpdateWindowText(string text)
        {
            this.Text = string.Format("SuperPutty Pro - {0}", text);
        }

        private SplashScreenForm startupSplash;
        private double targetStartupOpacity = 1.0;

        private void frmSuperPutty_Load(object sender, EventArgs e)
        {
            targetStartupOpacity = SuperPuTTY.Settings.Opacity > 0.1 ? SuperPuTTY.Settings.Opacity : 1.0;

            // Keep MainForm invisible (still with a valid Win32 HWND for SetParent) while restoring
            // saved tabs/terminals behind a smooth splash screen so zero connect flicker appears.
            this.Opacity = 0.0;
            startupSplash = new SplashScreenForm();
            startupSplash.Show();
            startupSplash.Refresh();

            this.BeginInvoke(new Action(this.LoadLayoutWithSplash));
        }

        private void LoadLayoutWithSplash()
        {
            try
            {
                startupSplash?.SetStatus("Restoring layout & opening saved sessions...");
                this.SuspendLayout();
                try
                {
                    this.LoadLayout();
                }
                finally
                {
                    this.ResumeLayout(true);
                }
                startupSplash?.SetStatus("Finalizing workspace...");
                Application.DoEvents();
            }
            finally
            {
                // Brief frame settle so child terminals finish their initial paint before reveal.
                var revealTimer = new System.Windows.Forms.Timer { Interval = 180 };
                revealTimer.Tick += (s, e) =>
                {
                    revealTimer.Stop();
                    revealTimer.Dispose();
                    if (!this.IsDisposed)
                    {
                        this.Opacity = targetStartupOpacity;
                        this.Refresh();
                    }
                    if (startupSplash != null && !startupSplash.IsDisposed)
                    {
                        startupSplash.Close();
                        startupSplash.Dispose();
                        startupSplash = null;
                    }
                    if (!this.IsDisposed)
                    {
                        this.Activate();
                        this.OfferCrashRecoveryIfPending();
                    }
                };
                revealTimer.Start();
            }
        }
        
        protected override void OnFormClosed(FormClosedEventArgs e)
        {
            // free hooks
            NativeMethods.UnhookWindowsHookEx(kbHookID);
            //NativeMethods.UnhookWindowsHookEx(mHookID);

            // save window size and location if not maximized or minimized
            if (SuperPuTTY.Settings.RestoreWindowLocation)// && this.WindowState != FormWindowState.Minimized)
            {
                SuperPuTTY.Settings.WindowPosition = this.lastNormalDesktopBounds;
                SuperPuTTY.Settings.WindowState = this.WindowState == FormWindowState.Minimized ? this.WindowState = this.lastNonMinimizedWindowState : this.WindowState;
                SuperPuTTY.Settings.Save();
            }

            // save layout for auto-restore
            if (SuperPuTTY.Settings.DefaultLayoutName == LayoutData.AutoRestore && e.CloseReason != CloseReason.TaskManagerClosing && e.CloseReason != CloseReason.WindowsShutDown)
            {
                SaveLayout(SuperPuTTY.AutoRestoreLayoutPath, "Saving auto-restore layout");
            }

            if(SuperPuTTY.Settings.PersistCommandBarHistory)
            {
                SuperPuTTY.Settings.CommandBarHistory = tsCommandHistory.SerializeXML();
                SuperPuTTY.Settings.Save();
            }

            StopTelemetryPolling();
            SuperPuTTY.SessionsSaved -= OnSessionsSavedAutoSync;
            ActivityAudit.Store = null;
            auditLogStore?.Dispose();
            auditLogStore = null;
            vaultAutoLockMonitor?.Dispose();
            vaultAutoLockMonitor = null;
            recoveryDebounceTimer?.Stop();
            recoveryDebounceTimer?.Dispose();
            recoveryHeartbeatTimer?.Stop();
            recoveryHeartbeatTimer?.Dispose();
            toolbarSnippetPopup?.Dispose();
            if (e.CloseReason != CloseReason.TaskManagerClosing && e.CloseReason != CloseReason.WindowsShutDown)
            {
                recoveryJournal?.MarkCleanShutdown(Environment.ProcessId);
            }
            if (activeVault != null)
            {
                activeVault.Dispose();
                activeVault = null;
            }
            this.focusHelper.Dispose();

            base.OnFormClosed(e);
        }

        void frmSuperPutty_ResizeEnd(object sender, EventArgs e)
        {
            SaveLastWindowBounds();
        }

        private void frmSuperPutty_FormClosing(object sender, FormClosingEventArgs e)
        {
            // Only ask for confirmation if there are still open session tabs
            bool hasOpenDocuments = this.DockPanel != null && this.DockPanel.DocumentsCount > 0;
            if (SuperPuTTY.Settings.ExitConfirmation && !forceClose && hasOpenDocuments)
            {
                if (MessageBox.Show("Exit SuperPuTTY?", "Confirm Exit", MessageBoxButtons.OKCancel, MessageBoxIcon.Exclamation) == DialogResult.Cancel)
                {
                    e.Cancel = true;
                }
            }
        }

        /// <summary>
        /// Handles focusing on tabs/windows which host PuTTY
        /// </summary>
        /// <param name="sender"></param>
        /// <param name="e"></param>
        private void dockPanel1_ActiveDocumentChanged(object sender, EventArgs e)
        {            
            FocusActiveDocument("ActiveDocumentChanged");
            UpdateTelemetryCoordinatorState();
            if (telemetryBar != null && !telemetryBar.IsDisposed && telemetryBar.Visible)
            {
                StartTelemetryPollingIfConfigured();
            }
        }

        public void FocusActiveDocument(string caller)
        {
            if (this.DockPanel.ActiveDocument == null)
            {
                this.Text = "SuperPutty Pro";
            }
            else
            {
                ToolWindowDocument window = this.DockPanel.ActiveDocument as ToolWindowDocument;
                if (window != null)
                {
                    this.tabSwitcher.CurrentDocument = window;

                    ctlPuttyPanel p = window as ctlPuttyPanel;
                    if (p != null)
                    {
                        p.SetFocusToChildApplication(caller);
                        this.UpdateWindowText(p.Text);
                    }
                }
            }
        }

        private void frmSuperPutty_Activated(object sender, EventArgs e)
        {
            Log.DebugFormat("[{0}] Activated", this.Handle);
            //dockPanel1_ActiveDocumentChanged(null, null);
        }

        public void SetActiveDocument(ToolWindow toolWindow)
        {
            if (this.DockPanel.ActiveDocument != toolWindow)
            {
                toolWindow.Show();
            }
        }

        #region File

        private void toolStripMenuItem1_Click(object sender, EventArgs e)
        {
            SaveFileDialog saveDialog = new SaveFileDialog
            {
                Filter = "XML Files|*.xml|All files|*.*",
                FileName = "Sessions.XML",
                InitialDirectory = Application.StartupPath
            };
            if (ShowModalSafely(() => saveDialog.ShowDialog(this)) == DialogResult.OK)
            {
                SessionData.SaveSessionsToFile(SuperPuTTY.GetAllSessions(), saveDialog.FileName);
            }
        }

        private void fromFileToolStripMenuItem_Click(object sender, EventArgs e)
        {
            OpenFileDialog openDialog = new OpenFileDialog
            {
                Filter = "XML Files|*.xml|All files|*.*",
                FileName = "Sessions.XML",
                CheckFileExists = true,
                InitialDirectory = Application.StartupPath
            };
            if (ShowModalSafely(() => openDialog.ShowDialog(this)) == DialogResult.OK)
            {
                SuperPuTTY.ImportSessionsFromFile(openDialog.FileName);
            }
        }


        private void fromPuTTYCMExportToolStripMenuItem_Click(object sender, EventArgs e)
        {
            OpenFileDialog openDialog = new OpenFileDialog
            {
                Filter = "XML Files|*.xml|All files|*.*",
                FileName = "export.xml",
                CheckFileExists = true,
                InitialDirectory = Application.StartupPath
            };
            if (ShowModalSafely(() => openDialog.ShowDialog(this)) == DialogResult.OK)
            {
                SuperPuTTY.ImportSessionsFromPuttyCM(openDialog.FileName);
            }
        }


        private void fromPuTTYSettingsToolStripMenuItem_Click(object sender, EventArgs e)
        {
            DialogResult res = MessageBox.Show(
                "Do you want to copy all sessions from PuTTY/KiTTY?  Duplicates may be created.",
                "SuperPuTTY",
                MessageBoxButtons.YesNo);
            if (res == DialogResult.Yes)
            {
                SuperPuTTY.ImportSessionsFromPuTTY();
            }
        }

        private void fromPuTTYPortableSettingsToolStripMenuItem_Click(object sender, EventArgs e)
        {
            FolderBrowserDialog openDialog = new FolderBrowserDialog
            {
                Description = "Select the portable 'Sessions' folder location",
                ShowNewFolderButton = false,
                RootFolder = Environment.SpecialFolder.MyComputer
            };
            if (ShowModalSafely(() => openDialog.ShowDialog(this)) == DialogResult.OK)
            {
                SuperPuTTY.ImportSessionsFromFolder(openDialog.SelectedPath);
            }
        }

        private void fromWinRDPRegToolStripMenuItem_Click(object sender, EventArgs e)
        {
            DialogResult res = MessageBox.Show(
                "Do you want to copy all RDP sessions from registry cache?  Duplicates may be created.",
                "SuperPuTTY",
                MessageBoxButtons.YesNo);
            if (res == DialogResult.Yes)
            {
                SuperPuTTY.ImportRDPSessionsFromWinReg();
            }
        }

        private void openSessionToolStripMenuItem_Click(object sender, EventArgs e)
        {
            QuickSelector q = new QuickSelector();
            QuickSelectorData data = new QuickSelectorData
            {
                CaseSensitive = SuperPuTTY.Settings.QuickSelectorCaseSensitiveSearch
            };

            foreach (SessionData sd in SuperPuTTY.Sessions)
            {
                data.ItemData.AddItemDataRow(
                    sd.SessionName,
                    sd.SessionId,
                    sd.Proto == ConnectionProtocol.Cygterm || sd.Proto == ConnectionProtocol.Mintty ? Color.Blue : Color.Black,
                    null);
            }

            QuickSelectorOptions opt = new QuickSelectorOptions
            {
                Sort = data.ItemData.DetailColumn.ColumnName,
                BaseText = "Open Session"
            };

            QuickSelector d = new QuickSelector();
            if (ShowModalSafely(() => d.ShowDialog(this, data, opt)) == DialogResult.OK)
            {
                SuperPuTTY.OpenProtoSession(d.SelectedItem.Detail);
            }
        }

        private void switchSessionToolStripMenuItem_Click(object sender, EventArgs e)
        {
            QuickSelector q = new QuickSelector();
            QuickSelectorData data = new QuickSelectorData
            {
                CaseSensitive = SuperPuTTY.Settings.QuickSelectorCaseSensitiveSearch
            };

            foreach (ToolWindow content in this.tabSwitcher.Documents)
            {
                ctlPuttyPanel panel = content as ctlPuttyPanel;
                if (content != null)
                {
                    SessionData sd = panel.Session;
                    data.ItemData.AddItemDataRow(
                        panel.Text,
                        sd.SessionId,
                        sd.Proto == ConnectionProtocol.Cygterm || sd.Proto == ConnectionProtocol.Mintty ? Color.Blue : Color.Black,
                        panel);
                }
            }

            QuickSelectorOptions opt = new QuickSelectorOptions
            {
                Sort = data.ItemData.DetailColumn.ColumnName,
                BaseText = "Switch Session",
                ShowNameColumn = true
            };

            QuickSelector d = new QuickSelector();
            if (ShowModalSafely(() => d.ShowDialog(this, data, opt)) == DialogResult.OK)
            {
                ctlPuttyPanel panel = (ctlPuttyPanel)d.SelectedItem.Tag;
                panel.Activate();
            }
        }

        private void editSessionsInNotepadToolStripMenuItem_Click(object sender, EventArgs e)
        {
            try
            {
                string sessionsFile = Path.Combine(SuperPuTTY.Settings.SettingsFolder, "Sessions.XML");
                Process.Start(new ProcessStartInfo(XmlEditor ?? "notepad", $"\"{sessionsFile}\"") { UseShellExecute = true });
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, "Unable to open Sessions.XML:\n" + SensitiveDataRedactor.Redact(ex.Message),
                    "Edit Sessions", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
        }

        private void reloadSessionsToolStripMenuItem_Click(object sender, EventArgs e)
        {
            SuperPuTTY.LoadSessions();
        }

        private void toolStripMenuItem2_Click(object sender, EventArgs e)
        {
            this.Close();
        }
        #endregion

        #region View Menu

        private void toggleCheckedState(object sender, EventArgs e)
        {
            // toggle
            ToolStripMenuItem mi = (ToolStripMenuItem)sender;
            mi.Checked = !mi.Checked;

            // save
            SuperPuTTY.Settings.ShowStatusBar = this.showStatusBarToolStripMenuItem.Checked;
            SuperPuTTY.Settings.ShowToolBarConnections = this.quickConnectionToolStripMenuItem.Checked;
            SuperPuTTY.Settings.ShowToolBarCommands = this.sendCommandsToolStripMenuItem.Checked;
            SuperPuTTY.Settings.AlwaysOnTop = this.alwaysOnTopToolStripMenuItem.Checked;
            SuperPuTTY.Settings.ShowMenuBar = this.showMenuBarToolStripMenuItem.Checked;
            SuperPuTTY.Settings.ShowLogViewerTool = this.showLogViewerToolStripMenuItem.Checked;

            SuperPuTTY.Settings.Save();

            // apply
            ApplySettingsToToolbars();
        }

        void ApplySettingsToToolbars()
        {
            this.statusStrip1.Visible = SuperPuTTY.Settings.ShowStatusBar;
            this.showStatusBarToolStripMenuItem.Checked = SuperPuTTY.Settings.ShowStatusBar;

            this.tsConnect.Visible = SuperPuTTY.Settings.ShowToolBarConnections;
            this.quickConnectionToolStripMenuItem.Checked = SuperPuTTY.Settings.ShowToolBarConnections;

            this.tsCommands.Visible = SuperPuTTY.Settings.ShowToolBarCommands;
            this.sendCommandsToolStripMenuItem.Checked = SuperPuTTY.Settings.ShowToolBarCommands;

            this.TopMost = SuperPuTTY.Settings.AlwaysOnTop;
            this.alwaysOnTopToolStripMenuItem.Checked = SuperPuTTY.Settings.AlwaysOnTop;
            if (SuperPuTTY.Settings.AlwaysOnTop)
            {
                SuperPuTTY.ReportStatus("Always On Top is enabled (uncheck View → Always On Top to allow other windows in front)");
            }

            this.menuStrip1.Visible = SuperPuTTY.Settings.ShowMenuBar;
            this.showMenuBarToolStripMenuItem.Checked = SuperPuTTY.Settings.ShowMenuBar;

            if (SuperPuTTY.Settings.ShowLogViewerTool)
                this.ShowLogViewer();
            else
                this.logViewer.Hide();
            this.showLogViewerToolStripMenuItem.Checked = SuperPuTTY.Settings.ShowLogViewerTool;
        }

        private void sessionsToolStripMenuItem_Click(object sender, EventArgs e)
        {
            if (this.layouts.IsVisibleAsToolWindow || this.sessionDetail.IsVisibleAsToolWindow)
            {
                DockPane Pane = layouts.IsVisibleAsToolWindow ? layouts.Instance.DockHandler.Pane : sessionDetail.Instance.DockHandler.Pane;
                this.sessions.ShowWindow(Pane, DockAlignment.Top, 0.5);
            }
            else
            {
                this.sessions.ShowWindow(DockState.DockRight);
            }
        }

        private void ShowLogViewer()
        {
            this.logViewer.ShowWindow(DockState.DockBottom);
        }


        private void layoutsToolStripMenuItem_Click(object sender, EventArgs e)
        {
            if (this.sessionDetail.IsVisibleAsToolWindow)
            {
                this.layouts.ShowWindow(this.sessionDetail.Instance.Pane, this.sessionDetail.Instance);
            }
            else if (this.sessions.IsVisibleAsToolWindow)
            {
                this.layouts.ShowWindow(sessions.Instance.DockHandler.Pane, DockAlignment.Bottom, 0.5);
            }
            else
            {
                this.layouts.ShowWindow(DockState.DockRight);
            }
        }

        private void sessionDetailMenuItem_Click(object sender, EventArgs e)
        {
            if (this.layouts.IsVisibleAsToolWindow)
            {
                this.sessionDetail.ShowWindow(this.layouts.Instance.Pane, this.layouts.Instance);
            }
            else if (this.sessions.IsVisibleAsToolWindow)
            {
                this.sessionDetail.ShowWindow(sessions.Instance.DockHandler.Pane, DockAlignment.Bottom, 0.5);
            }
            else
            {
                this.sessionDetail.ShowWindow(DockState.DockRight);
            }
        }


        private void fullScreenToolStripMenuItem_Click(object sender, EventArgs e)
        {
            ToggleFullScreen();
        }

        void ToggleFullScreen()
        {
            if (this.fullScreenToolStripMenuItem.Checked)
            {
                Log.InfoFormat("Restore from Fullscreen");
                this.fullscreenViewState.Restore();
            }
            else
            {
                Log.InfoFormat("Go to Fullscreen");
                this.fullscreenViewState.SaveState();
                this.fullscreenViewState.Hide();
            }
            this.fullScreenToolStripMenuItem.Checked = !this.fullScreenToolStripMenuItem.Checked;

        }

        class ViewState
        {
            public ViewState(frmSuperPutty mainForm)
            {
                this.MainForm = mainForm;
                this.ConnectionBarLocation = this.MainForm.tsConnect.Location;
                this.CommandBarLocation = this.MainForm.tsConnect.Location;
            }

            public frmSuperPutty MainForm { get; set; }
            public bool StatusBar { get; set; }
            public bool MenuBar { get; set; }
            public bool ConnectionBar { get; set; }
            public bool CommandBar { get; set; }
            public bool SessionsWindow { get; set; }
            public bool LogWindow { get; set; }
            public bool LayoutWindow { get; set; }
            public bool SessionDetail { get; set; }

            public FormBorderStyle FormBorderStyle { get; set; }
            public FormWindowState FormWindowState { get; set; }

            public Point ConnectionBarLocation { get; set; }
            public Point CommandBarLocation { get; set; }

            public bool IsFullScreen { get; set; }

            public void SaveState()
            {
                this.StatusBar = this.MainForm.showStatusBarToolStripMenuItem.Checked;
                this.MenuBar = this.MainForm.showMenuBarToolStripMenuItem.Checked;

                this.ConnectionBar = this.MainForm.quickConnectionToolStripMenuItem.Checked;
                this.CommandBar = this.MainForm.sendCommandsToolStripMenuItem.Checked;

                this.LogWindow = this.MainForm.showLogViewerToolStripMenuItem.Checked;

                this.SessionsWindow = this.MainForm.sessions.IsVisible;
                this.LayoutWindow = this.MainForm.layouts.IsVisible;
                this.SessionDetail = this.MainForm.sessionDetail.IsVisible;

                this.FormBorderStyle = this.MainForm.FormBorderStyle;
                this.FormWindowState = this.MainForm.WindowState;

            }

            public void Hide()
            {
                try
                {
                    this.MainForm.DockPanel.Visible = false;

                    // windows
                    this.MainForm.sessions.Hide();
                    this.MainForm.layouts.Hide();
                    this.MainForm.logViewer.Hide();
                    this.MainForm.sessionDetail.Hide();

                    // log window
                    this.MainForm.logViewer.Hide();

                    // status bar
                    this.MainForm.statusStrip1.Hide();

                    // toolbars
                    this.MainForm.tsCommands.Visible = false;
                    this.MainForm.tsConnect.Visible = false;

                    // menubar
                    this.MainForm.menuStrip1.Hide();

                    this.MainForm.FormBorderStyle = FormBorderStyle.None;
                    if (this.MainForm.WindowState == FormWindowState.Maximized)
                    {
                        // if maximized, goto normal first
                        this.MainForm.WindowState = FormWindowState.Normal;
                    }
                    this.MainForm.WindowState = FormWindowState.Maximized;
                    this.MainForm.TopMost = true;

                    this.IsFullScreen = true;
                }
                finally
                {
                    this.MainForm.DockPanel.Visible = true;
                }

            }

            public void Restore()
            {
                try
                {
                    this.MainForm.DockPanel.Visible = false;

                    // windows
                    if (this.SessionsWindow) { this.MainForm.sessions.Restore(); }
                    if (this.LayoutWindow) { this.MainForm.layouts.Restore(); }
                    if (this.SessionDetail) { this.MainForm.sessionDetail.Restore(); }

                    // log window
                    if (this.LogWindow) { this.MainForm.ShowLogViewer(); }

                    // status bar
                    if (this.StatusBar) { this.MainForm.statusStrip1.Show(); }

                    // toolbars
                    if (this.CommandBar && this.ConnectionBar)
                    {
                        // both visible so set locations
                        this.MainForm.tsConnect.Visible = true;
                        this.MainForm.tsConnect.Location = this.ConnectionBarLocation;
                        this.MainForm.tsCommands.Visible = true;
                        this.MainForm.tsCommands.Location = this.CommandBarLocation;
                    }
                    else if (this.CommandBar) { this.MainForm.tsCommands.Visible = true; }
                    else if (this.ConnectionBar) { this.MainForm.tsConnect.Visible = true; }

                    // menubar
                    if (this.MenuBar) { this.MainForm.menuStrip1.Show(); }

                    this.MainForm.TopMost = false;
                    this.MainForm.WindowState = this.FormWindowState;
                    this.MainForm.FormBorderStyle = this.FormBorderStyle;
                    this.IsFullScreen = false;
                }
                finally
                {
                    this.MainForm.DockPanel.Visible = true;

                }
            }
        }

        #endregion

        #region Layout

        void LoadLayout()
        {
            String dir = SuperPuTTY.LayoutsDir;
            if (Directory.Exists(dir))
            {
                this.openFileDialogLayout.InitialDirectory = dir;
                this.saveFileDialogLayout.InitialDirectory = dir;
            }

            if (SuperPuTTY.StartingSession != null)
            {
                // coming from command line, so no don't load any layout
                //SuperPuTTY.LoadLayout(null);
                SuperPuTTY.OpenSession(SuperPuTTY.StartingSession);
            }
            else
            {
                // default layout or null for hard-coded default
                SuperPuTTY.LoadLayout(SuperPuTTY.StartingLayout);
                SuperPuTTY.ApplyDockRestrictions(this.DockPanel);
            }
        }

        void SuperPuTTY_LayoutChanging(object sender, LayoutChangedEventArgs eventArgs)
        {
            if (eventArgs.IsNewLayoutAlreadyActive)
            {
                toolStripStatusLabelLayout.Text = eventArgs.New.Name;
            }
            else
            {
                // reset old layout (close old putty instances)
                foreach (DockContent dockContent in this.DockPanel.DocumentsToArray())
                {
                    Log.Debug("Unhooking document: " + dockContent);
                    dockContent.DockPanel = null;
                    // close old putty
                    if (dockContent.CloseButtonVisible)
                    {
                        dockContent.Close();
                    }
                }
                List<DockContent> contents = this.DockPanel.Contents.Cast<DockContent>().ToList();
                foreach (DockContent dockContent in contents)
                {
                    Log.Debug("Unhooking dock content: " + dockContent);
                    dockContent.DockPanel = null;
                    // close non-persistant windows
                    if (dockContent.CloseButtonVisible)
                    {
                        dockContent.Close();
                    }
                }


                if (eventArgs.New == null)
                {
                    // 1st time or reset
                    Log.Debug("Initializing default layout");
                    this.InitDefaultLayout();
                    toolStripStatusLabelLayout.Text = "";
                    SuperPuTTY.ReportStatus("Initialized default layout");
                }
                else if (!File.Exists(eventArgs.New.FilePath))
                {
                    // file missing
                    Log.WarnFormat("Layout file doesn't exist, file={0}", eventArgs.New.FilePath);
                    this.InitDefaultLayout();
                    toolStripStatusLabelLayout.Text = eventArgs.New.Name;
                    SuperPuTTY.ReportStatus("Could not load layout, file missing: {0}", eventArgs.New.FilePath);
                }
                else
                {
                    // load new one
                    Log.DebugFormat("Loading layout: {0}", eventArgs.New.FilePath);
                    this.DockPanel.LoadFromXml(eventArgs.New.FilePath, RestoreLayoutFromPersistString);
                    toolStripStatusLabelLayout.Text = eventArgs.New.Name;
                    SuperPuTTY.ReportStatus("Loaded layout: {0}", eventArgs.New.FilePath);
                }

                // after all is done, cause a repaint to 
            }
        }

        void InitDefaultLayout()
        {
            this.sessionsToolStripMenuItem_Click(this, EventArgs.Empty);
            this.layoutsToolStripMenuItem_Click(this, EventArgs.Empty);
        }

        private void saveLayoutToolStripMenuItem_Click(object sender, EventArgs e)
        {
            if (SuperPuTTY.CurrentLayout != null)
            {
                String file = SuperPuTTY.CurrentLayout.FilePath;
                SaveLayout(file, string.Format("Saving layout: {0}", file));
            }
            else
            {
                saveLayoutAsToolStripMenuItem_Click(sender, e);
            }
        }

        private void saveLayoutAsToolStripMenuItem_Click(object sender, EventArgs e)
        {
            if (DialogResult.OK == ShowModalSafely(() => this.saveFileDialogLayout.ShowDialog(this)))
            {
                String file = this.saveFileDialogLayout.FileName;
                SaveLayout(file, string.Format("Saving layout as: {0}", file));
                SuperPuTTY.AddLayout(file);
            }
        }

        void SaveLayout(string file, string statusMsg)
        {
            SuperPuTTY.ReportStatus(statusMsg);
            this.DockPanel.SaveAsXml(file);
        }

        private IDockContent RestoreLayoutFromPersistString(String persistString)
        {
            if (typeof(SessionTreeview).FullName == persistString)
            {
                // session tree
                return this.sessions.Instance ?? this.sessions.Initialize();
            }
            else if (typeof(LayoutsList).FullName == persistString)
            {
                // layouts list
                return this.layouts.Instance ?? this.layouts.Initialize();
            }
            else if (typeof(Log4netLogViewer).FullName == persistString)
            {
                return this.logViewer.Instance ?? this.logViewer.Initialize();
            }
            else if (typeof(SessionDetail).FullName == persistString)
            {
                return this.sessionDetail.Instance ?? this.sessionDetail.Initialize();
            }
            else
            {
                // putty session
                ctlPuttyPanel puttyPanel = ctlPuttyPanel.FromPersistString(persistString);
                if (puttyPanel != null)
                {
                    return puttyPanel;
                }                
            }
            return null;
        }


        #endregion

        #region Tools

        private void puTTYConfigurationToolStripMenuItem_Click(object sender, EventArgs e)
        {
            Process p = new Process {StartInfo = {FileName = SuperPuTTY.Settings.PuttyExe}};
            p.Start();

            SuperPuTTY.ReportStatus("Lauched Putty Configuration");
        }

        private void optionsToolStripMenuItem_Click(object sender, EventArgs e)
        {
            SuperPuTTY.ReportStatus("Editing Options");

            dlgFindPutty dialog = new dlgFindPutty();
            if (ShowModalSafely(dialog) == DialogResult.OK)
            {
                ApplySettings();
            }

            SuperPuTTY.ReportStatus("Ready");
        }

        void ApplySettings()
        {
            SuperPuTTY.ApplyDockRestrictions(this.DockPanel);

            // apply tab switching strategy change
            this.tabSwitcher.TabSwitchStrategy = TabSwitcher.StrategyFromTypeName(SuperPuTTY.Settings.TabSwitcher);

            this.SaveLastWindowBounds();
            this.UpdateShortcutsFromSettings();
            this.Opacity = SuperPuTTY.Settings.Opacity;
            this.DockPanel.ShowDocumentIcon = SuperPuTTY.Settings.ShowDocumentIcons;
            ChildProcessJob.SetKillOnClose(SuperPuTTY.Settings.KillChildProcessesOnExit);
        }

        #endregion

        #region Help Menu
        private void aboutSuperPuttyToolStripMenuItem_Click(object sender, EventArgs e)
        {
            using (AboutBox1 about = new AboutBox1())
            {
                ShowModalSafely(about);
            }
        }

        private void superPuttyWebsiteToolStripMenuItem_Click(object sender, EventArgs e)
        {
            SafeProcessLauncher.OpenUrlOrFile(this, "https://github.com/bipuljaishwal/SuperPutty-Pro", "SuperPutty Pro Website");
        }

        private void helpToolStripMenuItem1_Click(object sender, EventArgs e)
        {
            string docsDir = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "docs");
            string pdfPath = Path.Combine(docsDir, "SuperPuttyPro_User_Guide_v_1_0.pdf");
            string mdPath = Path.Combine(docsDir, "USER_GUIDE.md");

            if (File.Exists(pdfPath))
            {
                SafeProcessLauncher.OpenUrlOrFile(this, pdfPath, "SuperPutty Pro User Guide");
            }
            else if (File.Exists(mdPath))
            {
                SafeProcessLauncher.OpenUrlOrFile(this, mdPath, "SuperPutty Pro Documentation");
            }
            else
            {
                DialogResult result = MessageBox.Show(
                    this,
                    "Local documentation could not be found. Would you like to view the documentation wiki online instead?",
                    "Documentation Not Found",
                    MessageBoxButtons.YesNo,
                    MessageBoxIcon.Question);
                if (result == DialogResult.Yes)
                {
                    SafeProcessLauncher.OpenUrlOrFile(this, "https://github.com/bipuljaishwal/SuperPutty-Pro/wiki", "SuperPutty Pro Wiki");
                }
            }
        }

        #endregion

        #region Toolbar


        private string oldHostName;

        private void tbBtnConnect_Click(object sender, EventArgs e)
        {
            TryConnectFromToolbar();
        }

        private void tbItemConnect_KeyPress(object sender, KeyPressEventArgs e)
        {
            if (e.KeyChar == (char)Keys.Enter)
            {
                TryConnectFromToolbar();
                e.Handled = true;
            }
        }

        void TryConnectFromToolbar()
        {
            String host = this.tbTxtBoxHost.Text;
            String protoString = (string)this.tbComboProtocol.SelectedItem;

            if (!String.IsNullOrEmpty(host))
            {
                bool isScp = "SCP" == protoString;
                bool isVnc = "VNC" == protoString;
                HostConnectionString connStr = new HostConnectionString(host, isVnc);
                ConnectionProtocol proto = isScp
                    ? ConnectionProtocol.SSH
                    : connStr.Protocol.GetValueOrDefault((ConnectionProtocol)Enum.Parse(typeof(ConnectionProtocol), protoString));
                SessionData session = new SessionData
                {
                    Host = connStr.Host,
                    SessionName = connStr.Host,
                    SessionId = SuperPuTTY.MakeUniqueSessionId(SessionData.CombineSessionIds("ConnectBar", connStr.Host)),
                    Proto = proto,
                    Port = connStr.Port.GetValueOrDefault(dlgEditSession.GetDefaultPort(proto)),
                    Username = this.tbTxtBoxLogin.Text,
                    Password = this.tbTxtBoxPassword.Text,
                    PuttySession = (string)this.tbComboSession.SelectedItem
                };
                SuperPuTTY.OpenSession(new SessionDataStartInfo { Session = session, UseScp = isScp });
                oldHostName = this.tbTxtBoxHost.Text;
                RefreshConnectionToolbarData();
            }
        }

        void RefreshConnectionToolbarData()
        {
            if (this.tbComboProtocol.Items.Count == 0)
            {
                this.tbComboProtocol.Items.Clear();
                foreach (ConnectionProtocol protocol in Enum.GetValues(typeof(ConnectionProtocol)))
                {
                    this.tbComboProtocol.Items.Add(protocol.ToString());
                }
                this.tbComboProtocol.Items.Add("SCP");
                this.tbComboProtocol.SelectedItem = ConnectionProtocol.SSH.ToString();
            }

            String prevSession = (string)this.tbComboSession.SelectedItem;
            this.tbComboSession.Items.Clear();
            foreach (string sessionName in PuttyDataHelper.GetSessionNames())
            {
                this.tbComboSession.Items.Add(sessionName);
            }
            this.tbComboSession.SelectedItem = prevSession ?? PuttyDataHelper.SessionEmptySettings;
        }

        private void toolStripButtonClearFields_Click(object sender, EventArgs e)
        {
            this.tbComboProtocol.SelectedItem = ConnectionProtocol.SSH.ToString();
            this.tbTxtBoxHost.Clear();
            this.tbTxtBoxLogin.Clear();
            this.tbTxtBoxPassword.Clear();
            this.tbComboSession.SelectedItem = PuttyDataHelper.SessionEmptySettings;
        }

        /// <summary>
        /// Show selector below toolbox
        /// </summary>
        /// <param name="sender"></param>
        /// <param name="e"></param>
        private void tsBtnSelectDocs_Click(object sender, EventArgs e)
        {
            Rectangle rect = this.tbBtnSelectDocs.Bounds;
            int top = this.tsCommands.Top + this.tsCommands.Height + 3;
            int left = rect.Left + rect.Width - this.sendCommandsDocumentSelector.Width + 3;
            this.sendCommandsDocumentSelector.StartPosition = FormStartPosition.Manual;
            this.sendCommandsDocumentSelector.Location = this.PointToScreen(new Point(left, top));
            this.sendCommandsDocumentSelector.Show();
        }

        private void tsSendCommandCombo_KeyDown(object sender, KeyEventArgs e)
        {
            if (Log.Logger.IsEnabledFor(Level.Trace))
            {
                Log.DebugFormat("Keys={0}, control={1}, shift={2}, keyData={3}", e.KeyCode, e.Control, e.Shift, e.KeyData);
            }
            if (e.Control && e.KeyCode == Keys.Space)
            {
                ShowToolbarSnippetSuggestions(forceAll: true);
                e.Handled = true;
                e.SuppressKeyPress = true;
                return;
            }
            if (toolbarSnippetPopup != null && toolbarSnippetPopup.HasSuggestions)
            {
                if (e.KeyCode == Keys.Down) { toolbarSnippetPopup.MoveSelection(1); e.Handled = true; e.SuppressKeyPress = true; return; }
                if (e.KeyCode == Keys.Up) { toolbarSnippetPopup.MoveSelection(-1); e.Handled = true; e.SuppressKeyPress = true; return; }
                if (e.KeyCode == Keys.Tab) { toolbarSnippetPopup.AcceptCurrent(runImmediately: false); e.Handled = true; e.SuppressKeyPress = true; return; }
                if (e.KeyCode == Keys.Escape) { toolbarSnippetPopup.Dismiss(); e.Handled = true; e.SuppressKeyPress = true; return; }
                if (e.KeyCode == Keys.Enter && e.Shift) { toolbarSnippetPopup.AcceptCurrent(runImmediately: true); e.Handled = true; e.SuppressKeyPress = true; return; }
            }
            if (e.KeyCode == Keys.Down)
            {
                if (tsSendCommandCombo.Items.Count > 0)
                {
                    commandMRUIndex--;
                    if (commandMRUIndex < 0)
                    {
                        commandMRUIndex = tsSendCommandCombo.Items.Count - 1;
                    }
                    if (commandMRUIndex >= 0)
                    {
                        tsSendCommandCombo.SelectedIndex = commandMRUIndex;                        
                        tsSendCommandCombo.SelectionStart = tsSendCommandCombo.Text.Length;
                    }
                }
                e.Handled = true;
            }
            else if (e.KeyCode == Keys.Up)
            {
                for(int i = 0; i < tsSendCommandCombo.Items.Count; i++)
                {
                    Console.WriteLine("{0} {1} MRUOld:{2}", i, ((HistoryEntry)tsSendCommandCombo.Items[i]).ToString(), commandMRUIndex);
                }

                if (tsSendCommandCombo.Items.Count > 0)
                {
                    commandMRUIndex++;
                    if (commandMRUIndex >= tsSendCommandCombo.Items.Count)
                    {
                        commandMRUIndex = 0;
                    }
                    if (commandMRUIndex < tsSendCommandCombo.Items.Count)
                    {
                        tsSendCommandCombo.SelectedIndex = commandMRUIndex;
                        tsSendCommandCombo.SelectionStart = tsSendCommandCombo.Text.Length;
                    }
                }
                e.Handled = true;
            }
            else if (e.KeyCode == Keys.Enter)
            {
                // send commands
                toolbarSnippetPopup?.Hide();
                TrySendCommandsFromToolbar(new CommandData(this.tsSendCommandCombo.Text, new KeyEventArgs(Keys.Enter)), !this.tbBtnMaskText.Checked);
                e.Handled = true;
                e.SuppressKeyPress = true;
            }
            else if (e.Control && e.KeyCode != Keys.ControlKey && !e.Alt)
            {
                // special keys
                TrySendCommandsFromToolbar(new CommandData(e), !this.tbBtnMaskText.Checked);
                e.Handled = true;
                e.SuppressKeyPress = true;
            }
        }


        private void tbBtnSendCommand_Click(object sender, EventArgs e)
        {
            TrySendCommandsFromToolbar(new CommandData(this.tsSendCommandCombo.Text, new KeyEventArgs(Keys.Enter)), !this.tbBtnMaskText.Checked);
        }

        private void toggleCommandMaskToolStripMenuItem_Click(object sender, EventArgs e)
        {
            this.tbBtnMaskText.PerformClick();
        }

        private void tbBtnMaskText_Click(object sender, EventArgs e)
        {
            IntPtr handle = NativeMethods.GetWindow(this.tsSendCommandCombo.ComboBox.Handle, NativeMethods.GetWindowCmd.GW_CHILD);
            if (this.tbBtnMaskText.Checked)
            {
                NativeMethods.SendMessage(handle, NativeMethods.EM_SETPASSWORDCHAR, (int)'*', 0);
            }
            else
            {
                NativeMethods.SendMessage(handle, NativeMethods.EM_SETPASSWORDCHAR, 0, 0);
            }
            this.tsSendCommandCombo.ComboBox.Refresh();
        }

        /// <summary>Send command from send command toolbar to open sessions</summary>
        /// <param name="saveHistory">If true, save the history in the command toolbar combobox</param>
        /// <returns>The number of commands sent</returns>
        private int TrySendCommandsFromToolbar(bool saveHistory)
        {
            return TrySendCommandsFromToolbar(new CommandData(this.tsSendCommandCombo.Text), saveHistory);
        }

        /// <summary>Send commands to open sessions</summary>
        /// <param name="command">The <seealso cref="CommandData"/> object containing text and or keyboard commands</param>
        /// <param name="saveHistory">If True, save the history in the command toolbar combobox</param>
        /// <returns>The number terminals commands have been sent to</returns>
        private int TrySendCommandsFromToolbar(CommandData command, bool saveHistory)
        {
            toolbarSnippetPopup?.Hide();
            int sent = 0;

            if(this.DockPanel.Contents.Count > 0)
            {
                var targets = new List<ctlPuttyPanel>();
                foreach (IDockContent doc in VisualOrderTabSwitchStrategy.GetDocuments(this.DockPanel))
                {
                    if (doc is ctlPuttyPanel panel)
                    {
                        if (this.toolStripButtonChooseIconGroup.ImageKey != "" && this.toolStripButtonChooseIconGroup.ImageKey != "stop" && (panel.Session.ImageKey == "" || panel.Session.ImageKey != this.toolStripButtonChooseIconGroup.ImageKey))
                        {
                            continue;
                        }
                        if (this.sendCommandsDocumentSelector.IsDocumentSelected(panel))
                        {
                            targets.Add(panel);
                        }
                    }
                }

                if (targets.Count > 0)
                {
                    var decision = SuperPutty.Core.Security.SafetyGuardService.EvaluateBroadcast(
                        targets.Select(t => EnvironmentVisuals.GetEnvironment(t.Session)),
                        targets.Count);
                    if (!EnvironmentVisuals.ConfirmIfRequired(this, decision, "Confirm Broadcast Command — PROD"))
                    {
                        return 0;
                    }

                    foreach (ctlPuttyPanel panel in targets)
                    {
                        command.SendToTerminal(panel.AppPanel.AppWindowHandle);
                        if (!this.tbBtnMaskText.Checked && command != null && !string.IsNullOrEmpty(command.Command))
                        {
                            ActivityAudit.Log(
                                SuperPutty.Core.Abstractions.AuditEventType.Command,
                                panel.Session?.SessionId,
                                panel.Session?.SessionName,
                                EnvironmentVisuals.GetBadgeText(EnvironmentVisuals.GetEnvironment(panel.Session)),
                                panel.Session?.Username,
                                command.Command.Length > 80 ? command.Command.Substring(0, 77) + "..." : command.Command,
                                command.Command,
                                success: true);
                        }
                        sent++;
                    }
                }

                if (sent > 0)
                {
                    // success...clear text and save in mru                    
                    if (command != null && !string.IsNullOrEmpty(command.Command) && saveHistory)
                    {
                        if (this.InvokeRequired)
                        {
                            this.BeginInvoke((MethodInvoker)delegate {
                                tsCommandHistory.Insert(0, new HistoryEntry() { Command = command.Command });
                            });
                        }
                        else
                        {                            
                            tsCommandHistory.Insert(0, new HistoryEntry() { Command = command.Command });
                        }                       
                    }

                    if (this.InvokeRequired)
                    {
                        this.BeginInvoke((MethodInvoker)delegate {
                            this.tsSendCommandCombo.Text = string.Empty;
                        });
                    }
                    else
                    {
                        this.tsSendCommandCombo.Text = string.Empty;
                    }
                }
            }
            return sent;
        }

        #endregion

        #region Mouse and Keyboard Hooks

        private static IntPtr SetKBHook(NativeMethods.LowLevelKMProc proc)
        {
            using (Process curProcess = Process.GetCurrentProcess())
            using (ProcessModule curModule = curProcess.MainModule)
            {
                return NativeMethods.SetWindowsHookEx(NativeMethods.WH_KEYBOARD_LL, proc, NativeMethods.GetModuleHandle(curModule.ModuleName), 0);
            }
        }

        private IntPtr foregroundBeforeWinDown = IntPtr.Zero;

        private static bool GetKeyDown(Keys keyCode)
        {
            return NativeMethods.GetKeyState((int)keyCode) < 0;
        }

        // Intercept keyboard messages for Ctrl-F4 and Ctrl-Tab handling
        private IntPtr KBHookCallback(int nCode, IntPtr wParam, IntPtr lParam)
        {
            if (nCode >= 0)
            {
                int vkCode = Marshal.ReadInt32(lParam);
                Keys keys = (Keys)vkCode;

                // get key state of control/alt/shift is up/down
                bool isKeyDown = wParam == (IntPtr)NativeMethods.WM_KEYDOWN || wParam == (IntPtr)NativeMethods.WM_SYSKEYDOWN;
                bool isControlDown = GetKeyDown(Keys.LControlKey) || GetKeyDown(Keys.RControlKey);
                bool isShiftDown = GetKeyDown(Keys.LShiftKey) || GetKeyDown(Keys.RShiftKey);
                bool isAltDown = GetKeyDown(Keys.LMenu) || GetKeyDown(Keys.RMenu);
                bool isWinDown = GetKeyDown(Keys.LWin) || GetKeyDown(Keys.RWin);

                if (Log.Logger.IsEnabledFor(Level.Trace))
                {
                    Log.DebugFormat("### KBHook: nCode={0}, wParam={1}, lParam={2} ({4,-4} - {3}) [{5}{6}{7}{8}]",
                        nCode, wParam, vkCode, keys, isKeyDown ? "Down" : "Up",
                        isControlDown ? "Ctrl" : "", isAltDown ? "Alt" : "", isAltDown ? "Shift" : "", isWinDown ? "Win" : "");
                }

                if (IsForegroundWindow(true))
                {
                    // SuperPutty or Putty is the window in front...

                    if (keys == Keys.LControlKey || keys == Keys.RControlKey)
                    {
                        // If Ctrl-Tab has been pressed to move to an older panel then
                        // make it current panel when Ctrl key is finally released.
                        if (SuperPuTTY.Settings.EnableControlTabSwitching && !isControlDown && !isShiftDown)
                        {
                            this.tabSwitcher.CurrentDocument = (ToolWindow)this.DockPanel.ActiveDocument;
                        }
                    }

                    if (keys == Keys.LShiftKey || keys == Keys.RShiftKey)
                    {
                        // If Ctrl-Shift-Tab has been pressed to move to an older panel then
                        // make it current panel when both keys are finally released.
                        if (SuperPuTTY.Settings.EnableControlTabSwitching && !isControlDown && !isShiftDown)
                        {
                            this.tabSwitcher.CurrentDocument = (ToolWindow)this.DockPanel.ActiveDocument;
                        }
                    }

                    if (SuperPuTTY.Settings.EnableControlTabSwitching && isControlDown && !isShiftDown && keys == Keys.Tab)
                    {
                        // Operator has pressed Ctrl-Tab, make next PuTTY panel active
                        if (isKeyDown && this.DockPanel.ActiveDocument is ToolWindowDocument)
                        {
                            if (this.tabSwitcher.MoveToNextDocument())
                            {
                                // Eat the keystroke
                                return (IntPtr)1;
                            }
                        }
                    }

                    if (SuperPuTTY.Settings.EnableControlTabSwitching && isControlDown && isShiftDown && keys == Keys.Tab)
                    {
                        // Operator has pressed Ctrl-Shift-Tab, make previous PuTTY panel active
                        if (isKeyDown && this.DockPanel.ActiveDocument is ToolWindowDocument)
                        {
                            if (this.tabSwitcher.MoveToPrevDocument())
                            {
                                // Eat the keystroke
                                return (IntPtr)1;
                            }
                        }
                    }

                    // Command Palette (Ctrl+K) works even when embedded PuTTY holds focus
                    if (isKeyDown && isControlDown && !isAltDown && !isShiftDown && keys == Keys.K)
                    {
                        this.BeginInvoke(new Action(OpenCommandPalette));
                        return (IntPtr)1;
                    }

                    // Broadcast Command Bar (Ctrl+Shift+B) works even when embedded PuTTY holds focus
                    if (isKeyDown && isControlDown && isShiftDown && !isAltDown && keys == Keys.B)
                    {
                        this.BeginInvoke(new Action(ToggleBroadcastBar));
                        return (IntPtr)1;
                    }

                    // Activity Audit History (Ctrl+Shift+H) works even when embedded PuTTY holds focus
                    if (isKeyDown && isControlDown && isShiftDown && !isAltDown && keys == Keys.H)
                    {
                        this.BeginInvoke(new Action(OpenAuditHistoryDialog));
                        return (IntPtr)1;
                    }

                    // Always allow Escape to dismiss any open autocomplete popup cleanly.
                    if (isKeyDown && keys == Keys.Escape && !isControlDown && !isAltDown && !isShiftDown)
                    {
                        this.BeginInvoke(new Action(() =>
                        {
                            broadcastBar?.DismissAutocomplete();
                            toolbarSnippetPopup?.Dismiss();
                        }));
                    }

                    // misc action handling (eat keyup and down)
                    if (SuperPuTTY.Settings.EnableKeyboadShortcuts &&
                        isKeyDown &&
                        keys != Keys.LControlKey && keys != Keys.RControlKey &&
                        keys != Keys.LMenu && keys != Keys.RMenu &&
                        keys != Keys.LShiftKey && keys != Keys.RShiftKey)
                    {
                        if (isControlDown) keys |= Keys.Control;
                        if (isShiftDown) keys |= Keys.Shift;
                        if (isAltDown) keys |= Keys.Alt;

                        if (Log.Logger.IsEnabledFor(Level.Trace))
                        {
                            Log.DebugFormat("#### TryExecute shortcut: keys={0}", keys);
                        }
                        SuperPuttyAction action;
                        if (this.shortcuts.TryGetValue(keys, out action))
                        {
                            // post action to avoid getting errant keystrokes (e.g. allow current to be eaten)
                            this.BeginInvoke(new Action(() =>
                            {
                                ExecuteSuperPuttyAction(action);
                            }));
                            return (IntPtr)1;
                        }
                    }
                }

                // Let Windows handle Win+Arrow, Win+Shift+Arrow (move across monitors), Win+Tab, and Alt+F4 natively.
            }

            return NativeMethods.CallNextHookEx(kbHookID, nCode, wParam, lParam);
        }

        private static IntPtr SetMHook(NativeMethods.LowLevelKMProc proc)
        {
            using (Process curProcess = Process.GetCurrentProcess())
            using (ProcessModule curModule = curProcess.MainModule)
            {
                return NativeMethods.SetWindowsHookEx(NativeMethods.WH_MOUSE_LL, proc, NativeMethods.GetModuleHandle(curModule.ModuleName), 0);
            }
        }

        private IntPtr MHookCallback(int nCode, IntPtr wParam, IntPtr lParam)
        {
            if (nCode >= 0 && (wParam == (IntPtr)NativeMethods.WM.LBUTTONUP || wParam == (IntPtr)NativeMethods.WM.RBUTTONUP) && IsForegroundWindow(true))
            {
                this.BringToFront();
                //if (!Menu_IsMouseOver()) dockPanel.Focus();
            }
            return NativeMethods.CallNextHookEx(mHookID, nCode, wParam, lParam);
        }

        private bool FindChildControl(Control control, IntPtr hWnd)
        {
            if (control.Handle == hWnd)
                return true;

            ctlPuttyPanel p = control as ctlPuttyPanel;
            if (p != null && p.AppPanel.AppWindowHandle == hWnd)
                return true;

            foreach (Control child in control.Controls)
                if (FindChildControl(child, hWnd))
                    return true;

            return false;
        }

        private bool IsForegroundWindow(bool includeMainForm)
        {
            IntPtr fgWindow = NativeMethods.GetForegroundWindow();
            if (includeMainForm && this.Handle == fgWindow) return true; // main form is FG

            if (FindChildControl(this.DockPanel, fgWindow))
            {
                return true;
            }
            foreach (FloatWindow fw in this.DockPanel.FloatWindows)
            {
                if (FindChildControl(fw, fgWindow))
                {
                    return true;
                }
            }
            return false;

            //foreach (Form f in Application.OpenForms) { if (f.Handle == fgWindow) return true; }
            /*List<IntPtr> result = new List<IntPtr>();
            GCHandle listHandle = GCHandle.Alloc(result);
            try
            {
                NativeMethods.EnumWindowProc childProc = new NativeMethods.EnumWindowProc(EnumWindow);
                NativeMethods.EnumChildWindows(this.Handle, childProc, GCHandle.ToIntPtr(listHandle));
            }
            finally
            {
                if (listHandle.IsAllocated)
                    listHandle.Free();
            }
            return result.Count > 0;*/
        }
        
        /*private static bool EnumWindow(IntPtr handle, IntPtr pointer)
        {
            GCHandle gch = GCHandle.FromIntPtr(pointer);
            StringBuilder sb = new StringBuilder(128);
            NativeMethods.GetWindowText(handle, sb, 127);
            Log.DebugFormat("Enumerated Window: {0} # {1}", handle, sb.ToString());
            List<IntPtr> list = gch.Target as List<IntPtr>;
            if (handle == NativeMethods.GetForegroundWindow()) list.Add(handle);
            if (list.Count == 0) return true; else return false;
        }*/

        void UpdateShortcutsFromSettings()
        {
            // remove old
            this.shortcuts.Clear();
            this.fullScreenToolStripMenuItem.ShortcutKeys = Keys.None;
            this.optionsToolStripMenuItem.ShortcutKeys = Keys.None;

            // reload new definitions
            foreach (KeyboardShortcut ks in SuperPuTTY.Settings.LoadShortcuts())
            {
                try
                {
                    // shortcuts
                    SuperPuttyAction action = (SuperPuttyAction)Enum.Parse(typeof(SuperPuttyAction), ks.Name);
                    Keys keys = ks.Key | ks.Modifiers;
                    if (keys != Keys.None)
                    {
                        this.shortcuts.Add(keys, action);
                    }

                    // sync menu items
                    switch (action)
                    {
                        case SuperPuttyAction.FullScreen:
                            this.fullScreenToolStripMenuItem.ShortcutKeys = keys;
                            break;
                        case SuperPuttyAction.Options:
                            this.optionsToolStripMenuItem.ShortcutKeys = keys;
                            break;
                        case SuperPuttyAction.OpenSession:
                            this.openSessionToolStripMenuItem.ShortcutKeys = keys;
                            break;
                        case SuperPuttyAction.SwitchSession:
                            this.switchSessionToolStripMenuItem.ShortcutKeys = keys;
                            break;
                    }
                }
                catch (Exception ex)
                {
                    Log.ErrorFormat("Error creating shortcut: " + ks + ", disabled.", ex);
                }

            }
        }

        bool ExecuteSuperPuttyAction(SuperPuttyAction action)
        {
            ctlPuttyPanel activePanel = this.DockPanel.ActiveDocument as ctlPuttyPanel;
            bool success = true;

            Log.InfoFormat("Executing action, name={0}", action);
            switch (action)
            {
                case SuperPuttyAction.CloseTab:
                    ToolWindow win = this.DockPanel.ActiveDocument as ToolWindow;
                    if (win != null) { win.Close(); }
                    break;
                case SuperPuttyAction.NextTab:
                    this.tabSwitcher.MoveToNextDocument();
                    break;
                case SuperPuttyAction.PrevTab:
                    this.tabSwitcher.MoveToPrevDocument();
                    break;
                case SuperPuttyAction.FullScreen:
                    this.ToggleFullScreen();
                    break;
                case SuperPuttyAction.OpenSession:
                    KeyEventWindowActivator.ActivateForm(this);
                    this.openSessionToolStripMenuItem.PerformClick();
                    break;
                case SuperPuttyAction.SwitchSession:
                    KeyEventWindowActivator.ActivateForm(this);
                    this.switchSessionToolStripMenuItem.PerformClick();
                    break;
                case SuperPuttyAction.Options:
                    KeyEventWindowActivator.ActivateForm(this);
                    this.optionsToolStripMenuItem.PerformClick();
                    break;
                case SuperPuttyAction.DuplicateSession:
                    if (activePanel != null && activePanel.Session != null)
                        SuperPuTTY.OpenProtoSession(activePanel.Session);
                    break;
                case SuperPuttyAction.GotoCommandBar:
                    if (!this.fullscreenViewState.IsFullScreen)
                    {
                        KeyEventWindowActivator.ActivateForm(this);
                        if (!this.tsCommands.Visible)
                        {
                            this.toggleCheckedState(this.sendCommandsToolStripMenuItem, EventArgs.Empty);
                        }
                        this.tsSendCommandCombo.Focus();
                    }
                    break;
                case SuperPuttyAction.GotoConnectionBar:
                    // perhaps consider allowing this later...need to really have a better approach to the state saving/invoking the toggle.
                    if (!this.fullscreenViewState.IsFullScreen)
                    {
                        KeyEventWindowActivator.ActivateForm(this);
                        if (!this.tsConnect.Visible)
                        {
                            this.toggleCheckedState(this.quickConnectionToolStripMenuItem, EventArgs.Empty);
                        }
                        this.tbTxtBoxHost.Focus();
                    }
                    break;
                case SuperPuttyAction.FocusActiveSession:
                    // focus on current super putty session...or at least try to
                    KeyEventWindowActivator.ActivateForm(this);
                    if (activePanel != null)
                        activePanel.SetFocusToChildApplication("ExecuteAction");
                    break;
                case SuperPuttyAction.OpenScriptEditor:
                    KeyEventWindowActivator.ActivateForm(this);
                    toolStripButtonRunScript_Click(this, EventArgs.Empty);
                    break;
                case SuperPuttyAction.RenameTab:                    
                    if (activePanel != null && activePanel.Session != null)
                    {
                        dlgRenameItem dialog = new dlgRenameItem
                        {
                            ItemName = activePanel.Text,
                            DetailName = activePanel.Session.SessionId
                        };

                        if (ShowModalSafely(dialog) == DialogResult.OK)
                        {
                            activePanel.Text = activePanel.TextOverride = dialog.ItemName;                            
                        }                        
                    }
                    break;
                default:
                    success = false;
                    break;
            }

            return success;
        }


        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            if (keyData == (Keys.Control | Keys.K))
            {
                OpenCommandPalette();
                return true;
            }
            if (keyData == (Keys.Control | Keys.Shift | Keys.B))
            {
                ToggleBroadcastBar();
                return true;
            }
            if (keyData == (Keys.Control | Keys.Shift | Keys.H))
            {
                OpenAuditHistoryDialog();
                return true;
            }

            if ((keyData & Keys.Alt) == Keys.Alt)
            {
                menuStrip1.Visible = true;
            }

            return base.ProcessCmdKey(ref msg, keyData);
        }

        #endregion

        #region Tray
        private void frmSuperPutty_Resize(object sender, EventArgs e)
        {
            if (SuperPuTTY.Settings.MinimizeToTray)
            {
                if (FormWindowState.Minimized == this.WindowState && !notifyicon.Visible)
                {
                    notifyicon.Visible = true;
                    this.ShowInTaskbar = false;

                }
                else if (FormWindowState.Normal == this.WindowState || FormWindowState.Maximized == this.WindowState)
                {
                    notifyicon.Visible = false;
                    this.lastNonMinimizedWindowState = this.WindowState;
                }
            }

            SaveLastWindowBounds();
        }

        private void SaveLastWindowBounds()
        {
            if (this.WindowState == FormWindowState.Normal)
            {
                this.lastNormalDesktopBounds = this.DesktopBounds;
            }
        }

        private void notifyicon_MouseClick(object sender, MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Left)
            {
                this.ShowInTaskbar = true;
                this.WindowState = this.lastNonMinimizedWindowState;
            }
        }

        private void exitSuperPuTTYToolStripMenuItem_Click(object sender, EventArgs e)
        {
            forceClose = true;
            this.Close();
        }

        #endregion

        #region Diagnostics

        private void logWindowLocationsToolStripMenuItem_Click(object sender, EventArgs e)
        {
            foreach (IDockContent c in this.DockPanel.Documents)
            {
                ctlPuttyPanel panel = c as ctlPuttyPanel;
                if (c != null)
                {
                    NativeMethods.RECT rect = new NativeMethods.RECT();
                    NativeMethods.GetWindowRect(panel.AppPanel.AppWindowHandle, ref rect);
                    Point p = panel.PointToScreen(new Point());
                    Log.InfoFormat(
                        "[{0,-20} {1,8}] WindowLocations: panel={2}, putty={3}, x={4}, y={5}",
                        panel.Text + (panel == panel.DockPanel.ActiveDocument ? "*" : ""),
                        panel.AppPanel.AppWindowHandle,
                        panel.DisplayRectangle,
                        rect, p.X, p.Y);
                }
            }
        }

        private void cleanUpStrayProcessesToolStripMenuItem_Click(object sender, EventArgs e)
        {
            try
            {
                Regex regex = new Regex(@"^(putty|pscp|cthelper|bash|mintty)$", RegexOptions.IgnoreCase);
                IDictionary<string, List<Process>> procs = new Dictionary<string, List<Process>>();
                foreach (Process p in Process.GetProcesses())
                {
                    if (regex.IsMatch(p.ProcessName))
                    {
                        List<Process> procList;
                        if (!procs.TryGetValue(p.ProcessName, out procList))
                        {
                            procList = new List<Process>();
                            procs.Add(p.ProcessName, procList);
                        }
                        procList.Add(p);
                    }
                }

                StringBuilder sb = new StringBuilder();
                foreach (KeyValuePair<string, List<Process>> plist in procs)
                {
                    sb.AppendFormat("{0} ({1})", plist.Key, plist.Value.Count).AppendLine();
                }
                if (procs.Count > 0 && DialogResult.OK == MessageBox.Show(this, sb.ToString(), "Kill Processes?", MessageBoxButtons.OKCancel))
                {
                    int success = 0;
                    int error = 0;
                    foreach (KeyValuePair<string, List<Process>> plist in procs)
                    {
                        foreach (Process procToKill in plist.Value)
                        {
                            try
                            {
                                procToKill.Kill();
                                success++;
                            }
                            catch (Exception ex)
                            {
                                Log.ErrorFormat("Error killing proc: {0} ({1})", procToKill.ProcessName, procToKill.Id, ex);
                                error++;
                            }
                        }
                    }
                    MessageBox.Show(this, string.Format("Killed {0} processes, {1} errors", success, error), "Clean Up Complete");
                }
            }
            catch (Exception ex)
            {
                string msg = "";
                Log.Error(msg, ex);
                MessageBox.Show(this, msg, "Error Cleaning Processes");
            }
        }

        private void menuStrip1_MenuDeactivate(object sender, EventArgs e)
        {
            menuStrip1.Visible = SuperPuTTY.Settings.ShowMenuBar;
        }

        /// <summary>Check for a newer version of the SuperPuTTY Application</summary>
        /// <param name="sender"></param>
        /// <param name="e"></param>
        private async System.Threading.Tasks.Task CheckForUpdatesSilentlyAsync()
        {
            if (AppPackageDetector.IsStorePackaged())
            {
                return;
            }

            try
            {
                using var updater = new SuperPutty.Windows.Updates.GitHubHttpsUpdater();
                SuperPutty.Core.Updates.ReleaseMetadata latest = await updater.FetchLatestReleaseAsync();
                if (latest == null || !SuperPutty.Core.Updates.ReleaseUpdateVerifier.IsNewerVersion(SuperPuTTY.Version, latest.TagName))
                {
                    return;
                }

                pendingUpdateRelease = latest;
                if (btnHeaderUpdateAvailable != null && !IsDisposed)
                {
                    btnHeaderUpdateAvailable.Text = $"↑ Update {latest.TagName} available";
                    btnHeaderUpdateAvailable.ForeColor = ModernTheme.Palette.Accent;
                    btnHeaderUpdateAvailable.Visible = true;
                }
                Log.InfoFormat("Update notification shown for GitHub release {0}", latest.TagName);
            }
            catch (Exception ex)
            {
                Log.Warn("Silent update check skipped: " + SensitiveDataRedactor.Redact(ex.Message));
            }
        }

        private string verifiedUpdatePath;
        private string verifiedUpdateTag;
        private SuperPutty.Core.Updates.UpdateVerificationResult verifiedUpdateResult;
        private bool isDownloadingUpdate;

        private void SetHeaderUpdateText(string text, bool enabled = true)
        {
            if (btnHeaderUpdateAvailable == null || IsDisposed) return;
            if (InvokeRequired)
            {
                BeginInvoke(new Action(() => SetHeaderUpdateText(text, enabled)));
                return;
            }
            btnHeaderUpdateAvailable.Text = text;
            btnHeaderUpdateAvailable.Enabled = enabled;
            btnHeaderUpdateAvailable.ForeColor = ModernTheme.Palette.Accent;
            btnHeaderUpdateAvailable.Visible = true;
        }

        private async System.Threading.Tasks.Task PromptAndInstallReleaseAsync(SuperPutty.Core.Updates.ReleaseMetadata latest)
        {
            if (isDownloadingUpdate) return;

            bool cachedUpdateTargetsRelease =
                !string.IsNullOrWhiteSpace(verifiedUpdateTag) &&
                string.Equals(verifiedUpdateTag, latest.TagName, StringComparison.OrdinalIgnoreCase);
            if (!string.IsNullOrEmpty(verifiedUpdatePath) &&
                File.Exists(verifiedUpdatePath) &&
                cachedUpdateTargetsRelease)
            {
                bool cachedFileStillMatches = await CachedUpdateStillMatchesAsync();
                if (cachedFileStillMatches)
                {
                    if (UpdateDialog.ConfirmInstall(
                        this,
                        latest,
                        SuperPuTTY.Version,
                        verifiedUpdateResult,
                        verifiedUpdatePath,
                        alreadyDownloaded: true) &&
                        SafeProcessLauncher.OpenUrlOrFile(this, verifiedUpdatePath, "Launch Installer"))
                    {
                        forceClose = true;
                        Application.Exit();
                    }
                    return;
                }
            }
            else if (!string.IsNullOrWhiteSpace(verifiedUpdatePath) && !cachedUpdateTargetsRelease)
            {
                TryDeleteUnverifiedUpdate();
            }

            string verNoV = latest.TagName.TrimStart('v', 'V');
            string setupAssetName = $"SuperPutty-Pro-Setup-v{verNoV}.exe";

            if (!UpdateDialog.ConfirmDownload(this, latest, SuperPuTTY.Version))
            {
                return;
            }

            isDownloadingUpdate = true;
            SetHeaderUpdateText($"↓ Downloading {latest.TagName}...", enabled: false);
            using var cancellation = new CancellationTokenSource();
            using var progressDialog = UpdateDialog.ShowDownload(this, latest, SuperPuTTY.Version);
            progressDialog.CancelRequested += (s, e) => cancellation.Cancel();

            try
            {
                using var updater = new SuperPutty.Windows.Updates.GitHubHttpsUpdater();
                string updatesDir = Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                    "SuperPuttyPro",
                    "Updates");

                var progress = new Progress<(long BytesRead, long? TotalBytes)>(p =>
                {
                    double readMb = p.BytesRead / (1024.0 * 1024.0);
                    if (p.TotalBytes.HasValue && p.TotalBytes.Value > 0)
                    {
                        int pct = (int)Math.Clamp(p.BytesRead * 100 / p.TotalBytes.Value, 0, 100);
                        double totalMb = p.TotalBytes.Value / (1024.0 * 1024.0);
                        SetHeaderUpdateText($"↓ Downloading {latest.TagName}: {pct}% ({readMb:0.0}/{totalMb:0.0} MB)", enabled: false);
                    }
                    else
                    {
                        SetHeaderUpdateText($"↓ Downloading {latest.TagName}: {readMb:0.0} MB", enabled: false);
                    }
                    progressDialog.SetDownloadProgress(p.BytesRead, p.TotalBytes);
                });

                SuperPutty.Core.Updates.UpdateVerificationResult result =
                    await updater.DownloadAndVerifyAssetAsync(
                        latest,
                        setupAssetName,
                        updatesDir,
                        cancellation.Token,
                        progress: progress,
                        onVerifying: () =>
                        {
                            SetHeaderUpdateText($"Verifying SHA-256 ({latest.TagName})...", enabled: false);
                            progressDialog.SetVerifying();
                        });
                progressDialog.Dismiss();

                if (!result.Succeeded)
                {
                    SetHeaderUpdateText($"↑ Update {latest.TagName} failed — retry", enabled: true);
                    UpdateDialog.ShowError(
                        this,
                        "Update security check failed",
                        "The release did not pass SHA-256 verification, so the downloaded file was removed.\n\n" + result.ErrorMessage,
                        result,
                        latest.HtmlUrl);
                    return;
                }

                verifiedUpdatePath = result.VerifiedFilePath;
                verifiedUpdateTag = latest.TagName;
                verifiedUpdateResult = result;
                SetHeaderUpdateText($"✓ Install {latest.TagName} (verified)", enabled: true);

                if (!string.IsNullOrEmpty(result.VerifiedFilePath) &&
                    UpdateDialog.ConfirmInstall(
                        this,
                        latest,
                        SuperPuTTY.Version,
                        result,
                        result.VerifiedFilePath,
                        alreadyDownloaded: false))
                {
                    if (SafeProcessLauncher.OpenUrlOrFile(this, result.VerifiedFilePath, "Launch Installer"))
                    {
                        forceClose = true;
                        Application.Exit();
                    }
                }
            }
            catch (OperationCanceledException) when (cancellation.IsCancellationRequested)
            {
                progressDialog.Dismiss();
                SetHeaderUpdateText($"↑ Update {latest.TagName} cancelled", enabled: true);
                SuperPuTTY.ReportStatus("Update download cancelled; partial files were removed.");
            }
            catch (Exception ex)
            {
                progressDialog.Dismiss();
                SetHeaderUpdateText($"↑ Update {latest.TagName} failed — retry", enabled: true);
                UpdateDialog.ShowError(
                    this,
                    "Update download failed",
                    SensitiveDataRedactor.Redact(ex.Message),
                    releaseUrl: latest.HtmlUrl);
            }
            finally
            {
                isDownloadingUpdate = false;
            }
        }

        private async System.Threading.Tasks.Task<bool> CachedUpdateStillMatchesAsync()
        {
            if (string.IsNullOrWhiteSpace(verifiedUpdatePath) || !File.Exists(verifiedUpdatePath))
            {
                return false;
            }

            if (verifiedUpdateResult == null ||
                string.IsNullOrWhiteSpace(verifiedUpdateResult.ExpectedSha256))
            {
                Log.Warn("Previously downloaded update lacks verification metadata; refusing to launch it.");
                TryDeleteUnverifiedUpdate();
                return false;
            }

            try
            {
                string currentHash = await SuperPutty.Core.Sftp.IntegrityVerifier.ComputeSha256HexAsync(verifiedUpdatePath);
                bool matches = SuperPutty.Core.Sftp.IntegrityVerifier.ConstantTimeEqualsHex(
                    verifiedUpdateResult.ExpectedSha256,
                    currentHash);
                if (matches)
                {
                    verifiedUpdateResult = new SuperPutty.Core.Updates.UpdateVerificationResult(
                        true,
                        verifiedUpdatePath,
                        verifiedUpdateResult.ExpectedSha256,
                        currentHash,
                        null);
                    return true;
                }

                Log.Warn("Previously verified update changed on disk; refusing to launch it.");
                File.Delete(verifiedUpdatePath);
            }
            catch (Exception ex)
            {
                Log.Warn("Could not re-verify cached update: " + SensitiveDataRedactor.Redact(ex.Message));
            }

            verifiedUpdatePath = null;
            verifiedUpdateTag = null;
            verifiedUpdateResult = null;
            return false;
        }

        private void TryDeleteUnverifiedUpdate()
        {
            try
            {
                if (!string.IsNullOrWhiteSpace(verifiedUpdatePath) && File.Exists(verifiedUpdatePath))
                {
                    File.Delete(verifiedUpdatePath);
                }
            }
            catch (Exception ex)
            {
                Log.Warn("Could not remove unverified cached update: " + SensitiveDataRedactor.Redact(ex.Message));
            }
            verifiedUpdatePath = null;
            verifiedUpdateTag = null;
            verifiedUpdateResult = null;
        }

        private async void checkForUpdatesToolStripMenuItem_Click(object sender, EventArgs e)
        {
            if (AppPackageDetector.IsStorePackaged())
            {
                return;
            }

            Log.Info("Checking for SuperPutty Pro update over HTTPS...");
            using var cancellation = new CancellationTokenSource();
            using var checkingDialog = UpdateDialog.ShowChecking(this, SuperPuTTY.Version);
            checkingDialog.CancelRequested += (s, args) => cancellation.Cancel();
            try
            {
                using var updater = new SuperPutty.Windows.Updates.GitHubHttpsUpdater();
                SuperPutty.Core.Updates.ReleaseMetadata latest =
                    await updater.FetchLatestReleaseAsync(cancellation.Token);
                checkingDialog.Dismiss();
                if (latest == null)
                {
                    UpdateDialog.ShowError(
                        this,
                        "Could not retrieve release information",
                        "GitHub did not return release metadata. Please try again later.");
                    return;
                }

                if (SuperPutty.Core.Updates.ReleaseUpdateVerifier.IsNewerVersion(SuperPuTTY.Version, latest.TagName))
                {
                    pendingUpdateRelease = latest;
                    if (btnHeaderUpdateAvailable != null && !IsDisposed)
                    {
                        btnHeaderUpdateAvailable.Text = $"↑ Update {latest.TagName} available";
                        btnHeaderUpdateAvailable.ForeColor = ModernTheme.Palette.Accent;
                        btnHeaderUpdateAvailable.Visible = true;
                    }
                    await PromptAndInstallReleaseAsync(latest);
                }
                else
                {
                    UpdateDialog.ShowLatest(this, SuperPuTTY.Version, latest.TagName);
                }
            }
            catch (OperationCanceledException) when (cancellation.IsCancellationRequested)
            {
                checkingDialog.Dismiss();
                SuperPuTTY.ReportStatus("Update check cancelled.");
            }
            catch (Exception ex)
            {
                checkingDialog.Dismiss();
                Log.Warn("Update check failed: " + SensitiveDataRedactor.Redact(ex.Message));
                UpdateDialog.ShowError(
                    this,
                    "Update check failed",
                    "The latest release could not be retrieved over HTTPS.\n\n" +
                    SensitiveDataRedactor.Redact(ex.Message));
            }
        }
        #endregion

        protected override void WndProc(ref Message m)
        {
            bool callBase = this.focusHelper.WndProcForFocus(ref m);
            if (callBase)
            {
                base.WndProc(ref m);
            }
        }

        public enum TabTextBehavior
        {
            Static,
            Dynamic,
            Mixed
        }

        /// <summary>Open a window which will allow multiline scripts (commands) to be sent to hosts.</summary>
        /// <param name="sender"></param>
        /// <param name="e"></param>
        private void toolStripButtonRunScript_Click(object sender, EventArgs e)
        {            
            dlgScriptEditor editor = new dlgScriptEditor();
            editor.ScriptReady += Editor_ScriptReady;
            editor.SetDesktopLocation(MousePosition.X, MousePosition.Y);                       
            editor.Show();           
        }
        
        /// <summary>Process the script.</summary>
        /// <param name="sender"></param>
        /// <param name="e"></param>
        private void Editor_ScriptReady(object sender, ExecuteScriptEventArgs e)
        {            
            if (!String.IsNullOrEmpty(e.Script))
            {
                string[] scriptlines = e.Script.Split('\n');
                if (scriptlines.Length > 0 
                    && e.IsSPSL)
                {
                    new Thread(delegate()
                    {
                        foreach (string line in scriptlines)
                        {
                            CommandData command;                                                                                    
                            SPSL.TryParseScriptLine(line, out command);
                            if (command != null)
                            {
                                TrySendCommandsFromToolbar(command, false);
                            }
                        }
                    }).Start();
                }
                else // Not a spsl script
                {
                    foreach (string line in scriptlines)
                    {
                        TrySendCommandsFromToolbar(new CommandData(line.TrimEnd('\n'), new KeyEventArgs(Keys.Enter)), !this.tbBtnMaskText.Checked);
                    }
                }
            }
        }

        #region Icon

        /// <summary>Open an icon selector which allows to force sending only to connections using the same icon.</summary>
        /// <param name="sender"></param>
        /// <param name="e"></param>
        private void toolStripButtonChooseIconGroup_Click(object sender, EventArgs e)
        {            
            if (this.imgPopup == null)
            {
                // TODO: ImageList is null on initial installation and will throw a nullreference exception when creating a new session and trying to select an image.

                int n = tsCommands.ImageList.Images.Count;
                int x = (int) Math.Floor(Math.Sqrt(n)) + 1;
                int cols = x;
                int rows = x;

                imgPopup = new ImageListPopup
                {
                    BackgroundColor = Color.FromArgb(241, 241, 241),
                    BackgroundOverColor = Color.FromArgb(102, 154, 204)
                };
                imgPopup.Init(this.tsCommands.ImageList, 8, 8, cols, rows);
                imgPopup.ItemClick += new ImageListPopupEventHandler(this.OnIconFilterClicked);
            }

            Point pt = PointToScreen(new Point(this.toolStripButtonChooseIconGroup.Bounds.Left, this.toolStripButtonChooseIconGroup.Bounds.Bottom));
            imgPopup.Show(pt.X + 2, pt.Y);       
        }

        private void OnIconFilterClicked(object sender, ImageListPopupEventArgs e)
        {
            if (imgPopup == sender)
            {
                toolStripButtonChooseIconGroup.ImageKey = e.SelectedItem;
                Log.Info("Changed icon filter to: " + this.toolStripButtonChooseIconGroup.ImageKey);
            }
        } 

        #endregion

        private void SnapWindow(Keys direction)
        {
            NativeMethods.SetForegroundWindow(this.Handle);

            NativeMethods.keybd_event((byte)Keys.LWin, 0, 0, 0);
            NativeMethods.keybd_event((byte)direction, 0, 0, 0);
            NativeMethods.keybd_event((byte)direction, 0, NativeMethods.KEYEVENTF_KEYUP, 0);
            NativeMethods.keybd_event((byte)Keys.LWin, 0, NativeMethods.KEYEVENTF_KEYUP, 0);
        }

        private void ShiftWindow(int offset)
        {
/*            Keys direction = (offset < 0) ? Keys.Left : Keys.Right;
            NativeMethods.keybd_event((byte)Keys.LWin, 0, 0, 0);
            NativeMethods.keybd_event((byte)Keys.ShiftKey, 0, 0, 0);
            NativeMethods.keybd_event((byte)direction, 0, 0, 0);
            NativeMethods.keybd_event((byte)direction, 0, NativeMethods.KEYEVENTF_KEYUP, 0);
            NativeMethods.keybd_event((byte)Keys.ShiftKey, 0, NativeMethods.KEYEVENTF_KEYUP, 0);
            NativeMethods.keybd_event((byte)Keys.LWin, 0, NativeMethods.KEYEVENTF_KEYUP, 0);
*/
            if (Screen.AllScreens.Length < 2)
                return;

            Screen currentScreen = Screen.FromControl(this);
            List<Screen> orderedScreens = new List<Screen>(Screen.AllScreens);
            orderedScreens.Sort((screen1, screen2) => (screen1.Bounds.Left < screen2.Bounds.Left) ? -1 : 1);

            int nextScreenIndex = (orderedScreens.IndexOf(currentScreen) + offset + Screen.AllScreens.Length) % Screen.AllScreens.Length;
            Screen nextScreen = orderedScreens[nextScreenIndex];

            if (this.WindowState == FormWindowState.Maximized)
            {
                NativeMethods.SetWindowPos(this.Handle, IntPtr.Zero,
                    nextScreen.Bounds.X, nextScreen.Bounds.Y, nextScreen.Bounds.Width, nextScreen.Bounds.Height,
                    NativeMethods.SWP_NOZORDER | NativeMethods.SWP_ASYNCWINDOWPOS | NativeMethods.SWP_FRAMECHANGED);
            }
            else
            {
                Rectangle newBounds = this.Bounds;
                newBounds.X = Left - currentScreen.Bounds.Left + nextScreen.Bounds.Left;
                newBounds.Y = Top - currentScreen.Bounds.Top + nextScreen.Bounds.Top;
                if (newBounds.Width > nextScreen.Bounds.Width)
                    newBounds.Width = nextScreen.Bounds.Width;
                if (newBounds.Height > nextScreen.Bounds.Height)
                    newBounds.Height = nextScreen.Bounds.Height;
                if (newBounds.Right > nextScreen.Bounds.Right)
                    newBounds.X = nextScreen.Bounds.Right - newBounds.Width;
                if (newBounds.Top > nextScreen.Bounds.Bottom)
                    newBounds.Y = nextScreen.Bounds.Bottom - newBounds.Height;
                this.Bounds = newBounds;
            }
        }
    }
}
