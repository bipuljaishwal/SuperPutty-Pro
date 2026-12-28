/*
 * Copyright (c) 2009 - 2015 Jim Radford http://www.jimradford.com
 * Copyright (c) 2012 John Peterson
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
using System.Linq;
using System.Windows.Forms;
using log4net;
using System.Diagnostics;
using System.Web;
using System.Collections.Specialized;
using SuperPutty.Data;
using WeifenLuo.WinFormsUI.Docking;
using SuperPutty.Utils;
using System.Threading;
using System.Configuration;
using SuperPutty.Gui;
using log4net.Core;


namespace SuperPutty
{
    /// <summary>A control that hosts a putty window</summary>
    public partial class ctlPuttyPanel : ToolWindowDocument
    {
        private static readonly ILog Log = LogManager.GetLogger(typeof(ctlPuttyPanel));

        private static int RefocusAttempts = Convert.ToInt32(ConfigurationManager.AppSettings["SuperPuTTY.RefocusAttempts"] ?? "5");
        private static int RefocusIntervalMs = Convert.ToInt32(ConfigurationManager.AppSettings["SuperPuTTY.RefocusIntervalMs"] ?? "80");

        private PuttyStartInfo m_puttyStartInfo;
        private PuttyClosedCallback m_ApplicationExit;
        private Panel disconnectedOverlay;
        private Label lblDisconnectedTitle;
        private Label lblDisconnectedDetail;
        private Button btnReconnectNow;
        private Button btnCloseDisconnectedTab;
        private CheckBox chkAutoReconnect;
        private System.Windows.Forms.Timer reconnectCountdownTimer;
        private int reconnectAttempt;
        private int reconnectRemainingSeconds;
        private bool isUserClosing;

        public bool IsDisconnected { get; private set; }
        public bool IsUserClosing { get { return isUserClosing; } }

        public ctlPuttyPanel(SessionData session, PuttyClosedCallback callback)
        {
            Session = session;
            m_ApplicationExit = callback;
            m_puttyStartInfo = new PuttyStartInfo(session);

            InitializeComponent();
            this.KeyPreview = true;

            this.Text = session.SessionName;
            this.TabText = session.SessionName;
            this.TextOverride = session.SessionName;

            CreatePanel();
            AdjustMenu();
            this.acceptCommandsToolStripMenuItem.CheckedChanged += (s, e) => BroadcastStateChanged?.Invoke(this, EventArgs.Empty);
        }

        /// <summary>Gets or sets the text displayed on a tab.</summary>
        public override string Text
        {
            get
            {
                return base.Text;
            }
            set
            {
                this.TabText = value != null ? value.Replace("&", "&&") : null;
                base.Text = value;

                if (Log.Logger.IsEnabledFor(Level.Trace))
                {
                    Log.DebugFormat("SetText: text={0}", value);
                }
            }
        }

        protected override void OnTextChanged(EventArgs e)
        {
            base.OnTextChanged(e);
            this.ToolTipText = this.Text;
        }

        private void CreatePanel()
        {
            this.AppPanel = new ApplicationPanel(this.Session.Proto);
            this.SuspendLayout();            
            this.BackColor = ModernTheme.EffectiveTerminalBackground;
            this.AppPanel.BackColor = ModernTheme.EffectiveTerminalBackground;
            this.AppPanel.Dock = System.Windows.Forms.DockStyle.Fill;
            this.AppPanel.ApplicationName = this.m_puttyStartInfo.Executable;
            this.AppPanel.ApplicationParameters = this.m_puttyStartInfo.Args;
            this.AppPanel.ApplicationWorkingDirectory = this.m_puttyStartInfo.WorkingDir;
            this.AppPanel.ApplicationCloseWithDestroy = this.Session.Proto == ConnectionProtocol.Mintty ? false : true;
            this.AppPanel.Location = new System.Drawing.Point(0, 0);
            this.AppPanel.Name = this.Session.SessionId; // "applicationControl1";
            this.AppPanel.Size = new System.Drawing.Size(this.Width, this.Height);
            this.AppPanel.TabIndex = 0;            
            this.AppPanel.m_CloseCallback = this.m_ApplicationExit;
            this.Controls.Add(this.AppPanel);

            var env = EnvironmentVisuals.GetEnvironment(this.Session);
            System.Drawing.Color? envColor = EnvironmentVisuals.GetAccentColor(env);
            if (envColor.HasValue)
            {
                var envStrip = new Panel
                {
                    Dock = DockStyle.Top,
                    Height = 3,
                    BackColor = envColor.Value
                };
                this.Controls.Add(envStrip);
                string badge = EnvironmentVisuals.GetBadgeText(env);
                if (!string.IsNullOrEmpty(badge) && !this.TabText.StartsWith("["))
                {
                    this.TabText = $"[{badge}] {this.TabText}";
                }
            }

            this.ResumeLayout();
        }

        public void HandleProcessDisconnected(int? exitCode = null)
        {
            if (isUserClosing || this.IsDisposed)
            {
                return;
            }

            if (this.InvokeRequired)
            {
                this.BeginInvoke(new Action<int?>(HandleProcessDisconnected), exitCode);
                return;
            }

            IsDisconnected = true;
            EnsureDisconnectedOverlay();

            if (this.AppPanel != null)
            {
                this.AppPanel.Visible = false;
            }

            string hostSummary = string.IsNullOrWhiteSpace(Session?.Host)
                ? (Session?.SessionName ?? "session")
                : $"{Session.Host}:{Session.Port}";
            string exitText = exitCode.HasValue ? $" (exit code {exitCode.Value})" : string.Empty;

            lblDisconnectedTitle.Text = "Session Disconnected";
            lblDisconnectedDetail.Text = $"{hostSummary}{exitText}\r\nPress Enter to reconnect immediately, or Escape to stop auto-reconnect.";

            disconnectedOverlay.Visible = true;
            disconnectedOverlay.BringToFront();
            btnReconnectNow.Focus();

            ScheduleAutoReconnectIfEnabled();
        }

        public void ReconnectNow()
        {
            if (isUserClosing || this.IsDisposed)
            {
                return;
            }

            CancelAutoReconnect();
            IsDisconnected = false;
            reconnectAttempt = 0;

            if (disconnectedOverlay != null)
            {
                disconnectedOverlay.Visible = false;
            }

            this.SuspendLayout();
            try
            {
                if (this.AppPanel != null)
                {
                    ApplicationPanel oldPanel = this.AppPanel;
                    oldPanel.SuppressExitCallback();
                    this.Controls.Remove(oldPanel);
                    oldPanel.Dispose();
                    this.AppPanel = null;
                }

                m_puttyStartInfo = new PuttyStartInfo(Session);
                CreatePanel();
                this.AppPanel.Visible = true;
            }
            finally
            {
                this.ResumeLayout(true);
            }

            SuperPuTTY.ReportStatus($"Reconnected session: {Session.SessionId} [{Session.Proto}]");
        }

        private void EnsureDisconnectedOverlay()
        {
            if (disconnectedOverlay != null)
            {
                return;
            }

            ModernPalette p = ModernTheme.Palette;

            disconnectedOverlay = new Panel
            {
                Dock = DockStyle.Fill,
                BackColor = p.WindowBg,
                Visible = false
            };

            var card = new TableLayoutPanel
            {
                AutoSize = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink,
                BackColor = p.SurfaceBg,
                Padding = new Padding(28, 22, 28, 22),
                ColumnCount = 1,
                RowCount = 4
            };

            lblDisconnectedTitle = new Label
            {
                Text = "Session Disconnected",
                Font = new System.Drawing.Font("Segoe UI", 14F, System.Drawing.FontStyle.Bold),
                ForeColor = p.TextPrimary,
                AutoSize = true,
                Margin = new Padding(0, 0, 0, 8)
            };

            lblDisconnectedDetail = new Label
            {
                Text = "Press Enter to reconnect.",
                Font = new System.Drawing.Font("Segoe UI", 9.5F),
                ForeColor = p.TextSecondary,
                AutoSize = true,
                MaximumSize = new System.Drawing.Size(460, 0),
                Margin = new Padding(0, 0, 0, 16)
            };

            var btnFlow = new FlowLayoutPanel
            {
                AutoSize = true,
                FlowDirection = FlowDirection.LeftToRight,
                WrapContents = false,
                Margin = new Padding(0, 0, 0, 12)
            };

            btnReconnectNow = new Button
            {
                Text = "Reconnect (Enter)",
                AutoSize = true,
                Padding = new Padding(12, 5, 12, 5),
                BackColor = p.Accent,
                ForeColor = p.AccentText,
                FlatStyle = FlatStyle.Flat,
                Cursor = Cursors.Hand,
                Margin = new Padding(0, 0, 10, 0)
            };
            btnReconnectNow.FlatAppearance.BorderSize = 0;
            btnReconnectNow.Click += (s, e) => ReconnectNow();

            btnCloseDisconnectedTab = new Button
            {
                Text = "Close Tab",
                AutoSize = true,
                Padding = new Padding(12, 5, 12, 5),
                BackColor = p.SurfaceAltBg,
                ForeColor = p.TextPrimary,
                FlatStyle = FlatStyle.Flat,
                Cursor = Cursors.Hand
            };
            btnCloseDisconnectedTab.FlatAppearance.BorderColor = p.Border;
            btnCloseDisconnectedTab.Click += (s, e) =>
            {
                isUserClosing = true;
                CancelAutoReconnect();
                this.Close();
            };

            btnFlow.Controls.Add(btnReconnectNow);
            btnFlow.Controls.Add(btnCloseDisconnectedTab);

            chkAutoReconnect = new CheckBox
            {
                Text = "Auto-reconnect with exponential backoff",
                AutoSize = true,
                ForeColor = p.TextSecondary,
                Checked = SuperPuTTY.AppConfig != null && SuperPuTTY.AppConfig.AutoReconnectEnabled
            };
            chkAutoReconnect.CheckedChanged += (s, e) =>
            {
                if (SuperPuTTY.AppConfig != null)
                {
                    SuperPuTTY.AppConfig.AutoReconnectEnabled = chkAutoReconnect.Checked;
                    SuperPuTTY.SaveJsonConfig();
                }

                if (chkAutoReconnect.Checked && IsDisconnected)
                {
                    ScheduleAutoReconnectIfEnabled();
                }
                else
                {
                    CancelAutoReconnect();
                }
            };

            card.Controls.Add(lblDisconnectedTitle, 0, 0);
            card.Controls.Add(lblDisconnectedDetail, 0, 1);
            card.Controls.Add(btnFlow, 0, 2);
            card.Controls.Add(chkAutoReconnect, 0, 3);

            disconnectedOverlay.Controls.Add(card);
            disconnectedOverlay.Resize += (s, e) =>
            {
                card.Left = Math.Max(12, (disconnectedOverlay.ClientSize.Width - card.Width) / 2);
                card.Top = Math.Max(12, (disconnectedOverlay.ClientSize.Height - card.Height) / 2);
            };
            disconnectedOverlay.Layout += (s, e) =>
            {
                card.Left = Math.Max(12, (disconnectedOverlay.ClientSize.Width - card.Width) / 2);
                card.Top = Math.Max(12, (disconnectedOverlay.ClientSize.Height - card.Height) / 2);
            };

            this.Controls.Add(disconnectedOverlay);
        }

        private void ScheduleAutoReconnectIfEnabled()
        {
            CancelAutoReconnect();

            var cfg = SuperPuTTY.AppConfig;
            if (cfg == null || !cfg.AutoReconnectEnabled || (chkAutoReconnect != null && !chkAutoReconnect.Checked))
            {
                return;
            }

            var policy = new ReconnectPolicy(
                baseDelayMs: cfg.ReconnectBaseDelayMs,
                maxDelayMs: cfg.ReconnectMaxDelayMs,
                maxAttempts: cfg.ReconnectMaxAttempts);

            int nextAttempt = reconnectAttempt + 1;
            if (!policy.ShouldRetry(nextAttempt))
            {
                lblDisconnectedDetail.Text = $"{Session.Host}:{Session.Port}\r\nAuto-reconnect stopped after {cfg.ReconnectMaxAttempts} attempts. Press Enter to retry manually.";
                return;
            }

            reconnectAttempt = nextAttempt;
            TimeSpan delay = policy.GetDelay(reconnectAttempt);
            reconnectRemainingSeconds = Math.Max(1, (int)Math.Ceiling(delay.TotalSeconds));

            UpdateCountdownText(cfg.ReconnectMaxAttempts);

            reconnectCountdownTimer = new System.Windows.Forms.Timer { Interval = 1000 };
            reconnectCountdownTimer.Tick += (s, e) =>
            {
                if (!IsDisconnected || isUserClosing || this.IsDisposed)
                {
                    CancelAutoReconnect();
                    return;
                }

                reconnectRemainingSeconds--;
                if (reconnectRemainingSeconds <= 0)
                {
                    CancelAutoReconnect();
                    ReconnectNow();
                }
                else
                {
                    UpdateCountdownText(cfg.ReconnectMaxAttempts);
                }
            };
            reconnectCountdownTimer.Start();
        }

        private void UpdateCountdownText(int maxAttempts)
        {
            if (lblDisconnectedDetail != null)
            {
                lblDisconnectedDetail.Text =
                    $"{Session.Host}:{Session.Port}\r\n" +
                    $"Reconnecting in {reconnectRemainingSeconds}s (attempt {reconnectAttempt} of {maxAttempts})...\r\n" +
                    "Press Enter to reconnect now, or Escape to cancel auto-reconnect.";
            }
        }

        private void CancelAutoReconnect()
        {
            if (reconnectCountdownTimer != null)
            {
                reconnectCountdownTimer.Stop();
                reconnectCountdownTimer.Dispose();
                reconnectCountdownTimer = null;
            }
        }

        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            if (IsDisconnected)
            {
                if (keyData == Keys.Enter)
                {
                    ReconnectNow();
                    return true;
                }
                if (keyData == Keys.Escape)
                {
                    CancelAutoReconnect();
                    if (lblDisconnectedDetail != null)
                    {
                        lblDisconnectedDetail.Text = $"{Session.Host}:{Session.Port}\r\nAuto-reconnect paused. Press Enter to reconnect.";
                    }
                    return true;
                }
            }
            return base.ProcessCmdKey(ref msg, keyData);
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            isUserClosing = true;
            CancelAutoReconnect();
            if (this.AppPanel != null)
            {
                this.AppPanel.SuppressExitCallback();
            }
            base.OnFormClosing(e);
        }

        void AdjustMenu()
        {
            // for mintty, disable the putty menu items
            if (this.Session.Proto == ConnectionProtocol.Mintty)
            {
                this.toolStripPuttySep1.Visible = false;
                this.eventLogToolStripMenuItem.Visible = false;
                this.toolStripPuttySep2.Visible = false;
                this.changeSettingsToolStripMenuItem.Visible = false;
                this.copyAllToClipboardToolStripMenuItem.Visible = false;
                this.restartSessionToolStripMenuItem.Visible = false;
                this.clearScrollbackToolStripMenuItem.Visible = false;
                this.resetTerminalToolStripMenuItem.Visible = false;
            }
        }

        private void InitNewSessionToolStripMenuItems()
        {
            List<ToolStripMenuItem> tsmi = new List<ToolStripMenuItem>();
            foreach (SessionData session in SuperPuTTY.GetAllSessions())
            {
                ToolStripMenuItem tsmiParent = null;
                foreach (string part in SessionData.GetSessionNameParts(session.SessionId))
                {
                    if (part == session.SessionName)
                    {
                        ToolStripMenuItem newSessionTSMI = new ToolStripMenuItem
                        {
                            Tag = session,
                            Text = session.SessionName
                        };
                        newSessionTSMI.Click += new System.EventHandler(newSessionTSMI_Click);
                        newSessionTSMI.ToolTipText = session.ToString();
                        if (tsmiParent == null)
                            tsmi.Add(newSessionTSMI);
                        else
                            tsmiParent.DropDownItems.Add(newSessionTSMI);
                    }
                    else
                    {
                        if (tsmiParent == null)
                        {
                            tsmiParent = tsmi.FirstOrDefault((item) => string.Equals(item.Name, part));
                            if (tsmiParent == null)
                            {
                                tsmiParent = new ToolStripMenuItem(part) { Name = part };
                                tsmi.Add(tsmiParent);
                            }
                        }
                        else
                        {
                            if (tsmiParent.DropDownItems.ContainsKey(part))
                            {
                                tsmiParent = (ToolStripMenuItem)tsmiParent.DropDownItems[part];
                            }
                            else
                            {
                                ToolStripMenuItem newSessionFolder = new ToolStripMenuItem(part) { Name = part };
                                tsmiParent.DropDownItems.Add(newSessionFolder);
                                tsmiParent = newSessionFolder;
                            }
                        }
                    }
                }
            }

            if (InvokeRequired)
                Invoke(new Action(() => {
                    if (newSessionToolStripMenuItem.DropDownItems.Count == 0)
                        newSessionToolStripMenuItem.DropDownItems.AddRange(tsmi.ToArray());
                }));
            else
                if (newSessionToolStripMenuItem.DropDownItems.Count == 0)
                    newSessionToolStripMenuItem.DropDownItems.AddRange(tsmi.ToArray());
        }

        void CreateMenu()
        {
            this.newSessionToolStripMenuItem.Enabled = SuperPuTTY.Settings.PuttyPanelShowNewSessionMenu;
            if (SuperPuTTY.Settings.PuttyPanelShowNewSessionMenu)
            {
                newSessionToolStripMenuItem.DropDownItems.Clear();

                System.Threading.Tasks.Task.Run(InitNewSessionToolStripMenuItems);
            }

            DockPane pane = GetDockPane();
            if (pane != null)
            {
                this.closeOthersToTheRightToolStripMenuItem.Enabled =
                    pane.Contents.IndexOf(this) != pane.Contents.Count - 1;
            }
            this.closeOthersToolStripMenuItem.Enabled = this.DockPanel.DocumentsCount > 1;
            this.closeAllToolStripMenuItem.Enabled = this.DockPanel.DocumentsCount > 1;
        }

        private void closeSessionToolStripMenuItem_Click(object sender, EventArgs e)
        {
            this.Close();
        }

        private void closeOthersToolStripMenuItem_Click(object sender, EventArgs e)
        {
            var docs = from doc in this.DockPanel.DocumentsToArray()
                       where doc is ToolWindowDocument && doc != this
                       select doc as ToolWindowDocument;
            CloseDocs("Close Others", docs);
        }

        private void closeAllToolStripMenuItem_Click(object sender, EventArgs e)
        {
            var docs = from doc in this.DockPanel.DocumentsToArray()
                       where doc is ToolWindowDocument
                       select doc as ToolWindowDocument;
            CloseDocs("Close All", docs);
        }

        private void closeOthersToTheRightToolStripMenuItem_Click(object sender, EventArgs e)
        {
            // find the dock pane with this window
            DockPane pane = GetDockPane();
            if (pane != null)
            {
                // found the pane
                List<ToolWindowDocument> docsToClose = new List<ToolWindowDocument>();
                bool close = false;
                foreach (IDockContent content in new List<IDockContent>(pane.Contents))
                {
                    if (content == this)
                    {
                        close = true;
                        continue;
                    }
                    if (close)
                    {
                        ToolWindowDocument win = content as ToolWindowDocument;
                        if (win != null)
                        {
                            docsToClose.Add(win);
                        }
                    }
                }
                if (docsToClose.Count > 0)
                {
                    CloseDocs("Close Other To the Right", docsToClose);
                }
            }
        }

        void CloseDocs(string source, IEnumerable<ToolWindowDocument> docsToClose)
        {
            int n = docsToClose.Count();
            Log.InfoFormat("Closing mulitple docs: source={0}, count={1}, conf={2}", source, n, SuperPuTTY.Settings.MultipleTabCloseConfirmation);

            bool okToClose = true;
            if (SuperPuTTY.Settings.MultipleTabCloseConfirmation && n > 1)
            {
                okToClose = DialogResult.Yes == MessageBox.Show(this, string.Format("Close {0} Tabs?", n), source, MessageBoxButtons.YesNo);
            }

            if (okToClose)
            {
                foreach (ToolWindowDocument doc in docsToClose)
                {
                    doc.Close();
                }
            }
        }

        DockPane GetDockPane()
        {
            return this.DockPanel.Panes.FirstOrDefault(pane => pane.Contents.Contains(this));
        }

        /// <summary>
        /// Reset the focus to the child application window
        /// </summary>
        internal void SetFocusToChildApplication(string caller)
        {
            if (!this.AppPanel.ExternalProcessCaptured) { return; }

            bool success = false;
            for (int i = 0; i < RefocusAttempts; i++)
            {
                Thread.Sleep(RefocusIntervalMs);
                if (this.AppPanel.ReFocusPuTTY(caller))
                {
                    if (i > 0)
                    {
                        Log.DebugFormat("SetFocusToChildApplication success after {0} attempts", i + 1);
                    }
                    success = true;
                    break;
                }
            }

            if (!success)
            {
                Log.WarnFormat("Unable to SetFocusToChildApplication, {0}", this.Text);
            }
        }

        protected override string GetPersistString()
        {
            string str = String.Format("{0}?SessionId={1}&TabName={2}", 
                this.GetType().FullName, 
                HttpUtility.UrlEncode(this.Session.SessionId), 
                HttpUtility.UrlEncode(this.TextOverride));
            return str;
        }

        /// <summary>Restore sessions from a string containing previous sessions</summary>
        /// <param name="persistString">A string containing the sessions to restore</param>
        /// <returns>The <seealso cref="ctlPuttyPanel"/> object which is the parent of the hosted putty application, null if unable to start session</returns>
        public static ctlPuttyPanel FromPersistString(String persistString)
        {
            ctlPuttyPanel panel = null;
            if (persistString.StartsWith(typeof(ctlPuttyPanel).FullName))
            {
                int idx = persistString.IndexOf("?");
                if (idx != -1)
                {
                    NameValueCollection data = HttpUtility.ParseQueryString(persistString.Substring(idx + 1));
                    string sessionId = data["SessionId"] ?? data["SessionName"];
                    string tabName = data["TabName"];

                    Log.InfoFormat("Restoring putty session, sessionId={0}, tabName={1}", sessionId, tabName);

                    SessionData session = SuperPuTTY.GetSessionById(sessionId);
                    if (session != null)
                    {
                        panel = SuperPuTTY.OpenProtoSession(session);
                        if (panel == null)
                        {
                            Log.WarnFormat("Could not restore putty session, sessionId={0}", sessionId);
                        }
                        else
                        {
                            panel.Icon = SuperPuTTY.GetIconForSession(session);
                            panel.Text = tabName;
                            panel.TextOverride = tabName;
                        }
                    }
                    else
                    {
                        Log.WarnFormat("Session not found, sessionId={0}", sessionId);
                    }
                }
                else
                {
                    idx = persistString.IndexOf(":");
                    if (idx != -1)
                    {
                        string sessionId = persistString.Substring(idx + 1);
                        Log.InfoFormat("Restoring putty session, sessionId={0}", sessionId);
                        SessionData session = SuperPuTTY.GetSessionById(sessionId);
                        if (session != null)
                        {
                            panel = SuperPuTTY.OpenProtoSession(session);
                        }
                        else
                        {
                            Log.WarnFormat("Session not found, sessionId={0}", sessionId);
                        }
                    }
                }
            }
            return panel;
        }

        private void aboutPuttyToolStripMenuItem_Click(object sender, EventArgs e)
        {
            SafeProcessLauncher.OpenUrlOrFile(this, "https://www.chiark.greenend.org.uk/~sgtatham/putty/", "PuTTY Website");
        }

 
        private void duplicateSessionToolStripMenuItem_Click(object sender, EventArgs e)
        {
            SuperPuTTY.OpenProtoSession(this.Session);
        }

        private void renameTabToolStripMenuItem_Click(object sender, EventArgs e)
        {
            dlgRenameItem dialog = new dlgRenameItem
            {
                ItemName = this.Text,
                DetailName = this.Session.SessionId
            };

            if (dialog.ShowDialog(this) == DialogResult.OK)
            {
                this.Text = dialog.ItemName;
                this.TextOverride = dialog.ItemName;
            }
        }

        private void refreshToolStripMenuItem_Click(object sender, EventArgs e)
        {
            if (this.AppPanel != null)
            {
                this.AppPanel.RefreshAppWindow();
            }
        }

        public SessionData Session { get; set; }
        public ApplicationPanel AppPanel { get; private set; }
        public ctlPuttyPanel previousPanel { get; set; }
        public ctlPuttyPanel nextPanel { get; set; }

        private void contextMenuStrip1_Opening(object sender, CancelEventArgs e)
        {
            CreateMenu();
        }

        private void newSessionTSMI_Click(object sender, EventArgs e)
        {
            ToolStripMenuItem menuItem = (ToolStripMenuItem) sender;
            SessionData session = menuItem.Tag as SessionData;
            if (session != null)
            {
                SuperPuTTY.OpenProtoSession(session);
            }
        }

        private void puTTYMenuTSMI_Click(object sender, EventArgs e)
        {
            ToolStripMenuItem menuItem = (ToolStripMenuItem) sender;
            string[] tags = ((ToolStripMenuItem)sender).Tag.ToString().Split(';');
            uint[] commands = new uint[tags.Length];
            for (int i = 0; i < tags.Length; ++i)
            {
                commands[i] = Convert.ToUInt32(tags[i], 16);
                Log.DebugFormat("Sending Putty Command: menu={2}, tag={0}, command={1}", tags[i], commands[i], menuItem.Text);
            }

            ThreadPool.QueueUserWorkItem(delegate
            {
                try
                {
                    this.SetFocusToChildApplication("MenuHandler");
                    for (int i = 0; i < commands.Length; ++i)
                    {
                        NativeMethods.SendMessage(AppPanel.AppWindowHandle, (uint)NativeMethods.WM.SYSCOMMAND, commands[i], 0);
                    }
                }
                catch (Exception ex)
                {
                    Log.ErrorFormat("Error sending command menu command to embedded putty", ex);
                }
            });
        }

        public bool AcceptCommands
        {
            get { return this.acceptCommandsToolStripMenuItem.Checked;  }
            set
            {
                if (this.acceptCommandsToolStripMenuItem.Checked != value)
                {
                    this.acceptCommandsToolStripMenuItem.Checked = value;
                    BroadcastStateChanged?.Invoke(this, EventArgs.Empty);
                }
            }
        }

        public bool AcceptBroadcast
        {
            get => AcceptCommands;
            set => AcceptCommands = value;
        }

        public event EventHandler BroadcastStateChanged;

        public System.Threading.Tasks.Task<bool> SendCommandAsync(string payload, System.Threading.CancellationToken cancellationToken = default)
        {
            if (IsDisposed || IsDisconnected || AppPanel == null || AppPanel.AppWindowHandle == IntPtr.Zero || string.IsNullOrEmpty(payload))
            {
                return System.Threading.Tasks.Task.FromResult(false);
            }

            try
            {
                var cmd = new CommandData(payload, new KeyEventArgs(Keys.None));
                if (payload.EndsWith("\r") || payload.EndsWith("\n"))
                {
                    string trimmed = payload.TrimEnd('\r', '\n');
                    cmd = new CommandData(trimmed, new KeyEventArgs(Keys.Enter));
                }
                cmd.SendToTerminal(AppPanel.AppWindowHandle);
                return System.Threading.Tasks.Task.FromResult(true);
            }
            catch
            {
                return System.Threading.Tasks.Task.FromResult(false);
            }
        }

        public string TextOverride { get; set; }

    }
}
