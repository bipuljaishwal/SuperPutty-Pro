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
using System.ComponentModel;
using System.Drawing;
using System.Windows.Forms;
using SuperPutty.Data;
using SuperPutty.Utils;
using SuperPutty.Gui;
using log4net;
using System.IO;

namespace SuperPutty
{
    public partial class dlgEditSession : Form
    {
        private static readonly ILog Log = LogManager.GetLogger(typeof(dlgEditSession));

        public delegate bool SessionNameValidationHandler(string name, out string error);

        /// <summary>
        /// Supplied by the main form so Edit Session lists available Reference IDs when the Vault is unlocked.
        /// </summary>
        public static Func<System.Collections.Generic.IReadOnlyList<string>> VaultReferenceProvider { get; set; }

        private ComboBox comboVaultRef;
        private ComboBox comboEnvironment;
        private CheckBox checkExcludeDashboard;
        private SessionData Session;
        private String OldHostname;
        private bool isInitialized = false;
        private ImageListPopup imgPopup = null;
        private System.Collections.Hashtable protoTypesMap;

        public dlgEditSession(SessionData session, ImageList iconList)
        {
            Session = session;
            InitializeComponent();
            SuperPutty.Gui.ModernTheme.ApplyTheme(this);

            // get putty saved settings from the registry to populate
            // the dropdown
            PopulatePuttySettings();
            PopulateProtoList();

            if (!String.IsNullOrEmpty(Session.SessionName))
            {
                this.Text = "Edit session: " + session.SessionName;
                this.textBoxSessionName.Text = Session.SessionName;
                this.textBoxHostname.Text = Session.Host;
                this.textBoxPort.Text = Session.Port.ToString();
                this.textBoxExtraArgs.Text = Session.ExtraArgs;
                this.textBoxUsername.Text = Session.Username;
                this.textBoxSPSLScriptFile.Text = Session.SPSLFileName;
                this.textBoxRemotePathSesion.Text = Session.RemotePath;
                this.textBoxLocalPathSesion.Text = Session.LocalPath;
                this.textBoxNote.Text = Session.Note;

                foreach (System.Collections.DictionaryEntry protoEntry in this.protoTypesMap)
                {
                    if ((int)protoEntry.Value == (int)Session.Proto)
                        comboBoxProto.SelectedItem = (string)protoEntry.Key;
                }

                comboBoxPuttyProfile.DropDownStyle = ComboBoxStyle.DropDownList;
                foreach(String settings in this.comboBoxPuttyProfile.Items){
                    if (settings == session.PuttySession)
                    {
                        this.comboBoxPuttyProfile.SelectedItem = settings;
                        break;
                    }
                }

                this.buttonSave.Enabled = true;
            }
            else
            {
                this.Text = "Create new session";
                comboBoxProto.SelectedItem = "SSH";
                this.buttonSave.Enabled = false;
            }


            // Setup icon chooser
            this.buttonImageSelect.ImageList = iconList;
            this.buttonImageSelect.ImageKey = string.IsNullOrEmpty(Session.ImageKey)
                ? SessionTreeview.ImageKeySession
                : Session.ImageKey;
            this.toolTip.SetToolTip(this.buttonImageSelect, buttonImageSelect.ImageKey);

            // Build Vault Secret & Environment selectors, then re-host all controls in a compact,
            // responsive, resizable 2-column TableLayoutPanel with a scrollable body and pinned footer
            // so Save/Cancel never disappear off-screen at any resolution or DPI scaling factor.
            comboVaultRef = new ComboBox
            {
                DropDownStyle = ComboBoxStyle.DropDown,
                Dock = DockStyle.Fill,
                Margin = new Padding(0, 2, 0, 2)
            };
            comboVaultRef.Items.Add(string.Empty);
            try
            {
                var refs = VaultReferenceProvider?.Invoke();
                if (refs != null)
                {
                    foreach (string r in refs)
                    {
                        comboVaultRef.Items.Add(r);
                    }
                }
            }
            catch { }
            comboVaultRef.Text = Session.VaultReferenceId ?? string.Empty;
            this.toolTip.SetToolTip(comboVaultRef,
                "Optional Vault Reference ID (non-sensitive name only). Used by SSH Tunnel Manager, SFTP, and Telemetry. Never stores plaintext passwords.");
            this.toolTip.SetToolTip(this.textBoxExtraArgs,
                "Note: -pw is blocked by default for security (enable in Options -> GUI -> Security only if needed). Prefer SSH keys / Pageant or a Vault Secret.");

            comboEnvironment = new ComboBox
            {
                DropDownStyle = ComboBoxStyle.DropDownList,
                Dock = DockStyle.Fill,
                Margin = new Padding(0, 2, 0, 2)
            };
            comboEnvironment.Items.AddRange(new object[] { "Auto-detect", "DEV", "STAGING", "PROD" });
            var curEnv = EnvironmentVisuals.GetEnvironment(Session);
            comboEnvironment.SelectedIndex = !string.IsNullOrWhiteSpace(Session.Tags)
                ? (curEnv == SuperPutty.Core.Models.EnvironmentTag.Dev ? 1
                    : curEnv == SuperPutty.Core.Models.EnvironmentTag.Staging ? 2
                    : curEnv == SuperPutty.Core.Models.EnvironmentTag.Prod ? 3 : 0)
                : 0;
            this.toolTip.SetToolTip(comboEnvironment,
                "Controls Broadcast Bar filtering (DEV / STAGING / PROD), colored tab bars, and PROD safety confirmations.");

            checkExcludeDashboard = new CheckBox
            {
                Text = "Exclude from Server Dashboard (recommended for jump / tunnel hosts)",
                AutoSize = true,
                Checked = Session.ExcludeFromDashboard,
                Margin = new Padding(0, 4, 0, 2)
            };
            this.toolTip.SetToolTip(checkExcludeDashboard,
                "Prevents the Server Dashboard and Telemetry Bar from opening a background telemetry SSH channel to this host.");

            BuildResponsiveEditSessionLayout();
            SuperPutty.Gui.ModernTheme.ApplyTheme(this);
            UpdateExtraArgsHighlight();

            this.isInitialized = true;
        }

        private void BuildResponsiveEditSessionLayout()
        {
            this.SuspendLayout();

            // Clear legacy GroupBox hierarchy (controls are re-parented, keeping all event handlers & ErrorProvider intact).
            this.Controls.Clear();
            this.groupBox1.Controls.Clear();
            this.groupBox2.Controls.Clear();
            this.groupBoxFileTransferOptions.Controls.Clear();

            this.FormBorderStyle = FormBorderStyle.Sizable;
            this.MaximizeBox = false;
            this.MinimizeBox = false;
            this.StartPosition = FormStartPosition.CenterParent;
            this.MinimumSize = new Size(520, 438);
            this.ClientSize = new Size(600, 496);
            this.Font = new Font("Segoe UI", 9F);

            // Pinned Footer (ALWAYS visible — never scrolls off-screen)
            var footer = new Panel
            {
                Dock = DockStyle.Bottom,
                Height = 48,
                Padding = new Padding(14, 9, 14, 9)
            };
            var divider = new Panel { Dock = DockStyle.Top, Height = 1, BackColor = ModernTheme.Palette.BorderSoft };

            this.buttonSave.Text = "Save";
            this.buttonSave.Tag = "primary";
            this.buttonSave.Anchor = AnchorStyles.Top | AnchorStyles.Right;
            this.buttonSave.AutoSize = false;
            this.buttonSave.Size = new Size(88, 29);

            this.buttonCancel.Text = "Cancel";
            this.buttonCancel.Tag = null;
            this.buttonCancel.Anchor = AnchorStyles.Top | AnchorStyles.Right;
            this.buttonCancel.AutoSize = false;
            this.buttonCancel.Size = new Size(82, 29);

            var footerBtns = new FlowLayoutPanel
            {
                Dock = DockStyle.Right,
                AutoSize = true,
                WrapContents = false,
                FlowDirection = FlowDirection.RightToLeft,
                Margin = Padding.Empty,
                Padding = Padding.Empty
            };
            this.buttonCancel.Margin = new Padding(6, 0, 0, 0);
            this.buttonSave.Margin = new Padding(6, 0, 0, 0);
            footerBtns.Controls.Add(this.buttonCancel);
            footerBtns.Controls.Add(this.buttonSave);
            footer.Controls.Add(footerBtns);

            // Scrollable responsive body
            var scrollHost = new Panel
            {
                Dock = DockStyle.Fill,
                AutoScroll = true,
                Padding = new Padding(14, 10, 14, 8)
            };

            var grid = new TableLayoutPanel
            {
                Dock = DockStyle.Top,
                AutoSize = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink,
                ColumnCount = 4,
                RowCount = 11,
                Margin = Padding.Empty
            };
            grid.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));     // Label Col 1
            grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 58F)); // Field Col 1
            grid.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));     // Label Col 2
            grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 42F)); // Field Col 2

            // Row 0: Session Name + Icon Picker
            var nameHost = new TableLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, ColumnCount = 2, Margin = Padding.Empty };
            nameHost.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
            nameHost.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            PrepField(this.textBoxSessionName);
            this.buttonImageSelect.Dock = DockStyle.None;
            this.buttonImageSelect.Size = new Size(32, 26);
            this.buttonImageSelect.Margin = new Padding(6, 1, 0, 1);
            this.buttonImageSelect.Anchor = AnchorStyles.Right;
            nameHost.Controls.Add(this.textBoxSessionName, 0, 0);
            nameHost.Controls.Add(this.buttonImageSelect, 1, 0);
            AddFullRow(grid, 0, "Session Name", nameHost);

            // Row 1: Host / IP | Port
            PrepField(this.textBoxHostname);
            PrepField(this.textBoxPort);
            AddPairRow(grid, 1, "Host / IP", this.textBoxHostname, "Port", this.textBoxPort);

            // Row 2: Protocol | Environment
            PrepField(this.comboBoxProto);
            AddPairRow(grid, 2, "Protocol", this.comboBoxProto, "Environment", comboEnvironment);

            // Row 3: PuTTY Profile | Username
            PrepField(this.comboBoxPuttyProfile);
            PrepField(this.textBoxUsername);
            AddPairRow(grid, 3, "PuTTY Profile", this.comboBoxPuttyProfile, "Username", this.textBoxUsername);

            // Row 4: Vault Secret (full width)
            AddFullRow(grid, 4, "Vault Secret", comboVaultRef);

            // Row 5: Exclude from Server Dashboard (full width)
            grid.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            grid.Controls.Add(checkExcludeDashboard, 1, 5);
            grid.SetColumnSpan(checkExcludeDashboard, 3);

            // Row 6: Extra Arguments (full width)
            PrepField(this.textBoxExtraArgs);
            AddFullRow(grid, 6, "Extra Args", this.textBoxExtraArgs);

            // Row 7: SPSL Script + Browse + Clear
            var spslHost = new TableLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, ColumnCount = 3, Margin = Padding.Empty };
            spslHost.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
            spslHost.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            spslHost.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            PrepField(this.textBoxSPSLScriptFile);
            this.buttonBrowse.AutoSize = false;
            this.buttonBrowse.Size = new Size(70, 25);
            this.buttonBrowse.Margin = new Padding(6, 1, 0, 1);
            this.buttonClearSPSLFile.AutoSize = false;
            this.buttonClearSPSLFile.Size = new Size(58, 25);
            this.buttonClearSPSLFile.Margin = new Padding(4, 1, 0, 1);
            spslHost.Controls.Add(this.textBoxSPSLScriptFile, 0, 0);
            spslHost.Controls.Add(this.buttonBrowse, 1, 0);
            spslHost.Controls.Add(this.buttonClearSPSLFile, 2, 0);
            AddFullRow(grid, 7, "SPSL Script", spslHost);

            // Row 8: SFTP Local Path + Browse
            var localHost = new TableLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, ColumnCount = 2, Margin = Padding.Empty };
            localHost.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
            localHost.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            PrepField(this.textBoxLocalPathSesion);
            this.buttonBrowseLocalPath.AutoSize = false;
            this.buttonBrowseLocalPath.Size = new Size(70, 25);
            this.buttonBrowseLocalPath.Margin = new Padding(6, 1, 0, 1);
            localHost.Controls.Add(this.textBoxLocalPathSesion, 0, 0);
            localHost.Controls.Add(this.buttonBrowseLocalPath, 1, 0);
            AddFullRow(grid, 8, "Local Path", localHost);

            // Row 9: SFTP Remote Path
            PrepField(this.textBoxRemotePathSesion);
            AddFullRow(grid, 9, "Remote Path", this.textBoxRemotePathSesion);

            // Row 10: Note (compact 2-3 line multiline box)
            this.textBoxNote.Dock = DockStyle.Fill;
            this.textBoxNote.Multiline = true;
            this.textBoxNote.ScrollBars = ScrollBars.Vertical;
            this.textBoxNote.MinimumSize = new Size(0, 56);
            this.textBoxNote.Height = 60;
            this.textBoxNote.Margin = new Padding(0, 4, 0, 2);
            AddFullRow(grid, 10, "Note", this.textBoxNote, alignTop: true);

            scrollHost.Controls.Add(grid);
            this.Controls.Add(scrollHost);
            this.Controls.Add(divider);
            this.Controls.Add(footer);

            this.ResumeLayout(true);
        }

        private static void PrepField(Control c)
        {
            c.Dock = DockStyle.Fill;
            c.Anchor = AnchorStyles.Left | AnchorStyles.Right;
            c.Margin = new Padding(0, 3, 0, 3);
        }

        private static Label MakeRowLabel(string text, bool alignTop = false) => new Label
        {
            Text = text,
            AutoSize = true,
            Anchor = alignTop ? (AnchorStyles.Top | AnchorStyles.Left) : AnchorStyles.Left,
            Margin = new Padding(0, alignTop ? 8 : 5, 10, 4)
        };

        private static void AddFullRow(TableLayoutPanel grid, int row, string labelText, Control field, bool alignTop = false)
        {
            grid.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            grid.Controls.Add(MakeRowLabel(labelText, alignTop), 0, row);
            grid.Controls.Add(field, 1, row);
            grid.SetColumnSpan(field, 3);
        }

        private static void AddPairRow(TableLayoutPanel grid, int row, string label1, Control field1, string label2, Control field2)
        {
            grid.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            field1.Margin = new Padding(0, 3, 14, 3);
            grid.Controls.Add(MakeRowLabel(label1), 0, row);
            grid.Controls.Add(field1, 1, row);
            grid.Controls.Add(MakeRowLabel(label2), 2, row);
            grid.Controls.Add(field2, 3, row);
        }

        protected override void OnLoad(EventArgs e)
        {
            base.OnLoad(e);

            this.BeginInvoke(new MethodInvoker(delegate { this.textBoxSessionName.Focus(); }));
        }

        private void PopulatePuttySettings()
        {
            foreach (String sessionName in PuttyDataHelper.GetSessionNames())
            {
                comboBoxPuttyProfile.Items.Add(sessionName);
            }
            comboBoxPuttyProfile.SelectedItem = PuttyDataHelper.SessionDefaultSettings;
        }

        private void PopulateProtoList()
        {
            this.protoTypesMap = new System.Collections.Hashtable();
            this.protoTypesMap["Raw"] = ConnectionProtocol.Raw;
            this.protoTypesMap["Telnet"] = ConnectionProtocol.Telnet;  
            this.protoTypesMap["Rlogin"] = ConnectionProtocol.Rlogin;
            this.protoTypesMap["SSH"] = ConnectionProtocol.SSH;
            this.protoTypesMap["Serial"] = ConnectionProtocol.Serial;
            this.protoTypesMap["CygTerm"] = ConnectionProtocol.Cygterm;
            this.protoTypesMap["MinTTY"] = ConnectionProtocol.Mintty;
            this.protoTypesMap["VNC"] = ConnectionProtocol.VNC;
            this.protoTypesMap["RDP"] = ConnectionProtocol.RDP;
            this.protoTypesMap["Win CMD"] = ConnectionProtocol.WINCMD;
            this.protoTypesMap["PowerShell"] = ConnectionProtocol.PS;
            this.protoTypesMap["SSH.Net"] = ConnectionProtocol.SSHNet;

            foreach (System.Collections.DictionaryEntry protoEntry in this.protoTypesMap)
                comboBoxProto.Items.Add(protoEntry.Key);
            comboBoxProto.SelectedItem = "SSH";
            comboBoxProto.DropDownStyle = ComboBoxStyle.DropDownList;
        }

        private void buttonCancel_Click(object sender, EventArgs e)
        {
            DialogResult = DialogResult.Cancel;
        }

        private void buttonSave_Click(object sender, EventArgs e)
        {

            int val = 0;
            if (!String.IsNullOrEmpty(CommandLineOptions.getcommand(textBoxExtraArgs.Text, "-pw")))
            {
                if (MessageBox.Show("SuperPutty saves the extra arguments Sessions.xml file in plain text.\nUse of -pw password in 'Extra Arguments' is very insecure.\nFor a secure connection use SSH authentication with Pageant. \nSelect yes, if you want save the password", "Are you sure that you want to save the password?",
                        MessageBoxButtons.OKCancel,
                        MessageBoxIcon.Warning,
                        MessageBoxDefaultButton.Button1)==DialogResult.Cancel){
                            return;                
                }
            }
            Session.SessionName  = textBoxSessionName.Text.Trim();
            Session.PuttySession = comboBoxPuttyProfile.Text.Trim();
            Session.Host         = textBoxHostname.Text.Trim();
            Session.ExtraArgs    = textBoxExtraArgs.Text.Trim();
            if (!Int32.TryParse(this.textBoxPort.Text, out val))
                Session.Port     = 0;
            else
                Session.Port     = int.Parse(textBoxPort.Text.Trim());
            Session.Username     = textBoxUsername.Text.Trim();
            Session.SessionId    = SessionData.CombineSessionIds(SessionData.GetSessionParentId(Session.SessionId), Session.SessionName);
            Session.ImageKey     = buttonImageSelect.ImageKey;
            Session.SPSLFileName = textBoxSPSLScriptFile.Text.Trim();
            Session.RemotePath = textBoxRemotePathSesion.Text.Trim();
            Session.LocalPath = textBoxLocalPathSesion.Text.Trim();
            Session.Note = textBoxNote.Text.Trim();
            Session.VaultReferenceId = comboVaultRef != null && !string.IsNullOrWhiteSpace(comboVaultRef.Text)
                ? comboVaultRef.Text.Trim()
                : null;
            if (checkExcludeDashboard != null)
            {
                Session.ExcludeFromDashboard = checkExcludeDashboard.Checked;
            }
            if (comboEnvironment != null)
            {
                Session.Tags = comboEnvironment.SelectedIndex switch
                {
                    1 => "DEV",
                    2 => "STAGING",
                    3 => "PROD",
                    _ => null
                };
            }

            if (this.protoTypesMap.ContainsKey(comboBoxProto.SelectedItem))
                Session.Proto = (ConnectionProtocol)this.protoTypesMap[comboBoxProto.SelectedItem];
            
            DialogResult = DialogResult.OK;
        }

        /// <summary>
        /// Special UI handling for cygterm or mintty sessions
        /// </summary>
        /// <param name="sender"></param>
        /// <param name="e"></param>
        private void comboBoxProto_SelectedIndexChanged(object sender, EventArgs e)
        {
            string host = this.textBoxHostname.Text;
            if (!this.isInitialized)
                return;

            ConnectionProtocol proto = this.protoTypesMap.ContainsKey(comboBoxProto.SelectedItem) ? (ConnectionProtocol)this.protoTypesMap[comboBoxProto.SelectedItem] : ConnectionProtocol.SSH;
            if (proto == ConnectionProtocol.Cygterm || proto == ConnectionProtocol.Mintty || proto == ConnectionProtocol.WINCMD || proto == ConnectionProtocol.PS)
            {
                this.textBoxPort.Enabled = false;
                this.textBoxUsername.Enabled = false;
                if (String.IsNullOrEmpty(host) || !host.StartsWith(CygtermStartInfo.LocalHost))
                {
                    OldHostname = this.textBoxHostname.Text;
                    this.textBoxHostname.Text = CygtermStartInfo.LocalHost;
                }
            }
            else
            {
                this.textBoxPort.Enabled = true;
                this.textBoxUsername.Enabled = true;
                if (!string.IsNullOrEmpty(OldHostname))
                {
                    this.textBoxHostname.Text = OldHostname;
                    OldHostname = null;
                }
                if (proto != ConnectionProtocol.Raw)
                    this.textBoxPort.Text = dlgEditSession.GetDefaultPort(proto).ToString(System.Globalization.CultureInfo.InvariantCulture);
            }
        }

        public static int GetDefaultPort(ConnectionProtocol protocol)
        {
            int port = 22;
            switch (protocol)
            {
                case ConnectionProtocol.Raw:
                    break;
                case ConnectionProtocol.Rlogin:
                    port = 513;
                    break;
                case ConnectionProtocol.Serial:
                    break;
                case ConnectionProtocol.Telnet:
                    port = 23;
                    break;
                case ConnectionProtocol.VNC:
                    port = 5900;
                    break;
                case ConnectionProtocol.RDP:
                    port = 3389;
                    break;
                case ConnectionProtocol.WINCMD:
                case ConnectionProtocol.PS:
                    port = 0;
                    break;
            }
            return port;
        }

        #region Icon
        private void buttonImageSelect_Click(object sender, EventArgs e)
        {
            if (this.imgPopup == null)
            {
                // TODO: ImageList is null on initial installation and will throw a nullreference exception when creating a new session and trying to select an image.

                int n = buttonImageSelect.ImageList.Images.Count;
                int x = (int) Math.Floor(Math.Sqrt(n)) + 1;
                int cols = x;
                int rows = x;

                imgPopup = new ImageListPopup
                {
                    BackgroundColor = Color.FromArgb(241, 241, 241),
                    BackgroundOverColor = Color.FromArgb(102, 154, 204)
                };
                imgPopup.Init(this.buttonImageSelect.ImageList, 8, 8, cols, rows);
                imgPopup.ItemClick += new ImageListPopupEventHandler(this.OnItemClicked);
            }

            Point pt = PointToScreen(new Point(buttonImageSelect.Left, buttonImageSelect.Bottom));
            imgPopup.Show(pt.X + 2, pt.Y);
        }


        private void OnItemClicked(object sender, ImageListPopupEventArgs e)
        {
            if (imgPopup == sender)
            {
                buttonImageSelect.ImageKey = e.SelectedItem;
                this.toolTip.SetToolTip(this.buttonImageSelect, buttonImageSelect.ImageKey);
            }
        } 
        #endregion

        #region Validation Logic

        public SessionNameValidationHandler SessionNameValidator { get; set; }

        private void textBoxSessionName_Validating(object sender, CancelEventArgs e)
        {
            if (this.SessionNameValidator != null)
            {
                string error;
                if (!this.SessionNameValidator(this.textBoxSessionName.Text, out error))
                {
                    e.Cancel = true;
                    this.SetError(this.textBoxSessionName, error ?? "Invalid Session Name");
                }
            }
        }

        private void textBoxSessionName_Validated(object sender, EventArgs e)
        {
            this.SetError(this.textBoxSessionName, String.Empty);
        }

        private void textBoxPort_Validating(object sender, CancelEventArgs e)
        {
            int val;
            ConnectionProtocol proto = this.protoTypesMap.ContainsKey(comboBoxProto.SelectedItem) ? (ConnectionProtocol)this.protoTypesMap[comboBoxProto.SelectedItem] : ConnectionProtocol.SSH;
            if (!Int32.TryParse(this.textBoxPort.Text, out val))
            {
                if (this.textBoxPort.Text == "")
                    if (proto == ConnectionProtocol.Mintty || proto == ConnectionProtocol.Cygterm || proto == ConnectionProtocol.RDP || proto == ConnectionProtocol.WINCMD || proto == ConnectionProtocol.PS)
                        return;

                e.Cancel = true;
                this.SetError(this.textBoxPort, "Invalid Port");
            }
        }

        private void textBoxPort_Validated(object sender, EventArgs e)
        {
            this.SetError(this.textBoxPort, String.Empty);
        }

        private void textBoxHostname_Validating(object sender, CancelEventArgs e)
        {
            if (string.IsNullOrEmpty((string)this.comboBoxPuttyProfile.SelectedItem) &&
                string.IsNullOrEmpty(this.textBoxHostname.Text.Trim()))
            {
                if (sender == this.textBoxHostname)
                {
                    this.SetError(this.textBoxHostname, "A host name must be specified if a Putty Session Profile is not selected");
                }
                else if (sender == this.comboBoxPuttyProfile)
                {
                    this.SetError(this.comboBoxPuttyProfile, "A Putty Session Profile must be selected if a Host Name is not provided");
                }
            }
            else
            {
                this.SetError(this.textBoxHostname, String.Empty);
                this.SetError(this.comboBoxPuttyProfile, String.Empty);
            }
        }

        private void comboBoxPuttyProfile_Validating(object sender, CancelEventArgs e)
        {
            this.textBoxHostname_Validating(sender, e);
        }

        private void comboBoxPuttyProfile_SelectedIndexChanged(object sender, EventArgs e)
        {
            this.ValidateChildren(ValidationConstraints.ImmediateChildren);    
        }

        void SetError(Control control, string error)
        {
            this.errorProvider.SetError(control, error);
            this.EnableDisableSaveButton();
        }

        void EnableDisableSaveButton()
        {
            this.buttonSave.Enabled = this.errorProvider.GetError(this.textBoxSessionName) == String.Empty &&
                                      this.errorProvider.GetError(this.textBoxHostname) == String.Empty &&
                                      this.errorProvider.GetError(this.textBoxPort) == String.Empty &&
                                      this.errorProvider.GetError(this.comboBoxPuttyProfile) == String.Empty &&
                                      this.errorProvider.GetError(this.comboBoxProto) == String.Empty;
        }

        #endregion

        private void buttonBrowse_Click(object sender, EventArgs e)
        {

            DialogResult dlgResult = this.openFileDialog1.ShowDialog();
            if (dlgResult == DialogResult.OK)
            {
                textBoxSPSLScriptFile.Text = this.openFileDialog1.FileName;
            }
        }

        private void buttonClearSPSLFile_Click(object sender, EventArgs e)
        {
            Session.SPSLFileName = textBoxSPSLScriptFile.Text = String.Empty;
            
        }

        private void buttonBrowseLocalPath_Click(object sender, EventArgs e)
        {            
            if (Directory.Exists(textBoxLocalPathSesion.Text))
            {
                folderBrowserDialog1.SelectedPath = textBoxLocalPathSesion.Text;
            }
            if (folderBrowserDialog1.ShowDialog(this) == DialogResult.OK)
            {
                if (!String.IsNullOrEmpty(folderBrowserDialog1.SelectedPath))
                    textBoxLocalPathSesion.Text = folderBrowserDialog1.SelectedPath;
            }


        }


       private void textBoxExtraArgs_TextChanged(object sender, EventArgs e)
       {
           UpdateExtraArgsHighlight();
       }

       private void UpdateExtraArgsHighlight()
       {
           bool hasPw = !String.IsNullOrEmpty(CommandLineOptions.getcommand(textBoxExtraArgs.Text, "-pw"));
           ModernPalette p = ModernTheme.Palette;
           if (!hasPw)
           {
               textBoxExtraArgs.BackColor = p.InputBg;
               textBoxExtraArgs.ForeColor = p.TextPrimary;
           }
           else if (p.IsDark)
           {
               textBoxExtraArgs.BackColor = Color.FromArgb(95, 36, 36);
               textBoxExtraArgs.ForeColor = Color.FromArgb(255, 224, 224);
           }
           else
           {
               textBoxExtraArgs.BackColor = Color.FromArgb(255, 224, 224);
               textBoxExtraArgs.ForeColor = Color.FromArgb(120, 20, 20);
           }
       }
    }
}
