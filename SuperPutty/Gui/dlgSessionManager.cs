/*
 * Copyright (c) 2026 Bipul Jaishwal
 * Licensed under the MIT License (see License.txt).
 */

using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;
using SuperPutty.Data;
using SuperPutty.Utils;

namespace SuperPutty.Gui
{
    /// <summary>
    /// Modern Session Manager dialog with live search, quick actions, and one-click Import from PuTTY.
    /// </summary>
    public class dlgSessionManager : Form
    {
        private TextBox txtSearch;
        private DataGridView gridSessions;
        private Label lblCount;
        private List<SessionData> allSessions = new List<SessionData>();

        public dlgSessionManager()
        {
            BuildUi();
            ModernTheme.ApplyTheme(this);
            LoadSessions();
        }

        private void BuildUi()
        {
            ModernPalette p = ModernTheme.Palette;

            this.Text = "Session Manager — SuperPutty Pro";
            this.Size = new Size(860, 540);
            this.MinimumSize = new Size(680, 420);
            this.StartPosition = FormStartPosition.CenterParent;
            this.ShowIcon = false;
            this.KeyPreview = true;
            this.KeyDown += (s, e) =>
            {
                if (e.KeyCode == Keys.Escape)
                {
                    this.Close();
                }
            };

            // Top Header & Search Bar
            Panel header = new Panel
            {
                Dock = DockStyle.Top,
                Height = 68,
                Padding = new Padding(18, 12, 18, 10),
                BackColor = p.SurfaceBg
            };

            Label title = new Label
            {
                Text = "Session Manager",
                Font = new Font("Segoe UI", 13.5F, FontStyle.Bold),
                AutoSize = true,
                Location = new Point(18, 10),
                ForeColor = p.TextPrimary
            };

            lblCount = new Label
            {
                Text = "0 sessions",
                Font = new Font("Segoe UI", 8.75F),
                AutoSize = true,
                Location = new Point(20, 38),
                ForeColor = p.TextMuted
            };

            PictureBox searchIcon = new PictureBox
            {
                Size = new Size(18, 18),
                SizeMode = PictureBoxSizeMode.Zoom,
                Image = ModernIcons.CreateSearchIcon(36, p.TextMuted),
                Anchor = AnchorStyles.Top | AnchorStyles.Right,
                Location = new Point(header.Width - 280, 24)
            };

            txtSearch = new TextBox
            {
                Width = 248,
                Font = new Font("Segoe UI", 9.5F),
                Anchor = AnchorStyles.Top | AnchorStyles.Right,
                Location = new Point(header.Width - 256, 20)
            };
            txtSearch.TextChanged += (s, e) => ApplyFilter();

            header.Controls.Add(title);
            header.Controls.Add(lblCount);
            header.Controls.Add(searchIcon);
            header.Controls.Add(txtSearch);

            // Action Toolbar
            Panel toolbar = new Panel
            {
                Dock = DockStyle.Top,
                Height = 52,
                Padding = new Padding(16, 9, 16, 9),
                BackColor = p.WindowBg
            };

            FlowLayoutPanel buttons = new FlowLayoutPanel
            {
                Dock = DockStyle.Fill,
                FlowDirection = FlowDirection.LeftToRight,
                WrapContents = false,
                AutoSize = false
            };

            Button btnConnect = MakeButton("Connect", true, ModernIcons.CreateConnectIcon(28, p.AccentText));
            btnConnect.Click += (s, e) => ConnectSelected();

            Button btnNew = MakeButton("New Session", false, ModernIcons.CreatePlusIcon(28, p.TextPrimary));
            btnNew.Click += (s, e) => CreateNewSession();

            Button btnEdit = MakeButton("Edit", false, ModernIcons.CreateSettingsIcon(28, p.TextPrimary));
            btnEdit.Click += (s, e) => EditSelected();

            Button btnDelete = MakeButton("Delete", false, ModernIcons.CreateCloseIcon(28, p.TextPrimary));
            btnDelete.Click += (s, e) => DeleteSelected();

            Button btnImport = MakeButton("Import from PuTTY", false, ModernIcons.CreateImportIcon(28, p.Accent));
            btnImport.Click += (s, e) => ImportFromPutty();

            buttons.Controls.Add(btnConnect);
            buttons.Controls.Add(btnNew);
            buttons.Controls.Add(btnEdit);
            buttons.Controls.Add(btnDelete);
            buttons.Controls.Add(btnImport);
            toolbar.Controls.Add(buttons);

            // Sessions Grid wrapper (generous margin so headers/rows are never clipped)
            Panel gridHost = new Panel
            {
                Dock = DockStyle.Fill,
                Padding = new Padding(16, 2, 16, 8),
                BackColor = p.WindowBg
            };

            gridSessions = new DataGridView
            {
                Dock = DockStyle.Fill,
                ReadOnly = true,
                AllowUserToAddRows = false,
                AllowUserToDeleteRows = false,
                AllowUserToResizeRows = false,
                MultiSelect = false,
                RowHeadersVisible = false,
                SelectionMode = DataGridViewSelectionMode.FullRowSelect,
                AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill,
                ColumnHeadersHeightSizeMode = DataGridViewColumnHeadersHeightSizeMode.DisableResizing,
                ColumnHeadersHeight = 38,
                RowTemplate = { Height = 34 }
            };
            gridSessions.Columns.Add(new DataGridViewTextBoxColumn { Name = "SessionName", HeaderText = "Name", FillWeight = 24 });
            gridSessions.Columns.Add(new DataGridViewTextBoxColumn { Name = "SessionId", HeaderText = "Folder / ID", FillWeight = 24 });
            gridSessions.Columns.Add(new DataGridViewTextBoxColumn { Name = "Host", HeaderText = "Host", FillWeight = 22 });
            gridSessions.Columns.Add(new DataGridViewTextBoxColumn { Name = "Port", HeaderText = "Port", FillWeight = 8 });
            gridSessions.Columns.Add(new DataGridViewTextBoxColumn { Name = "Proto", HeaderText = "Protocol", FillWeight = 10 });
            gridSessions.Columns.Add(new DataGridViewTextBoxColumn { Name = "Username", HeaderText = "Username", FillWeight = 12 });

            gridSessions.CellDoubleClick += (s, e) =>
            {
                if (e.RowIndex >= 0) ConnectSelected();
            };
            gridHost.Controls.Add(gridSessions);

            // Bottom Close Bar
            Panel footer = new Panel
            {
                Dock = DockStyle.Bottom,
                Height = 52,
                Padding = new Padding(16, 10, 18, 10),
                BackColor = p.SurfaceBg
            };

            Label hint = new Label
            {
                Text = "Double-click any session to connect • Esc to close",
                ForeColor = p.TextMuted,
                Font = new Font("Segoe UI", 8.5F),
                AutoSize = true,
                Location = new Point(18, 18)
            };

            Button btnClose = new Button
            {
                Text = "Close",
                Width = 90,
                Height = 30,
                Anchor = AnchorStyles.Bottom | AnchorStyles.Right,
                Location = new Point(footer.Width - 108, 11)
            };
            btnClose.Click += (s, e) => this.Close();

            footer.Controls.Add(hint);
            footer.Controls.Add(btnClose);

            this.Controls.Add(gridHost);
            this.Controls.Add(toolbar);
            this.Controls.Add(header);
            this.Controls.Add(footer);

            this.Shown += (s, e) => txtSearch.Focus();
        }

        private Button MakeButton(string text, bool primary, Bitmap icon)
        {
            Button b = new Button
            {
                Text = "  " + text,
                AutoSize = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink,
                MinimumSize = new Size(88, 34),
                Height = 34,
                Padding = new Padding(10, 0, 12, 0),
                Margin = new Padding(0, 0, 8, 0),
                TextImageRelation = TextImageRelation.ImageBeforeText,
                ImageAlign = ContentAlignment.MiddleLeft,
                TextAlign = ContentAlignment.MiddleCenter,
                Image = new Bitmap(icon, new Size(14, 14)),
                Cursor = Cursors.Default
            };
            if (primary)
            {
                b.Tag = "primary";
            }
            return b;
        }

        private void LoadSessions()
        {
            allSessions = SuperPuTTY.GetAllSessions()
                .OrderBy(s => s.SessionId, StringComparer.OrdinalIgnoreCase)
                .ToList();
            ApplyFilter();
        }

        private void ApplyFilter()
        {
            string query = (txtSearch.Text ?? string.Empty).Trim().ToLowerInvariant();
            var filtered = string.IsNullOrEmpty(query)
                ? allSessions
                : allSessions.Where(s =>
                    Contains(s.SessionName, query) ||
                    Contains(s.SessionId, query) ||
                    Contains(s.Host, query) ||
                    Contains(s.Username, query) ||
                    Contains(s.Proto.ToString(), query)).ToList();

            gridSessions.Rows.Clear();
            foreach (SessionData s in filtered)
            {
                int idx = gridSessions.Rows.Add(
                    s.SessionName,
                    s.SessionId,
                    s.Host,
                    s.Port,
                    s.Proto.ToString(),
                    s.Username);
                gridSessions.Rows[idx].Tag = s;
            }

            lblCount.Text = string.Format("{0} of {1} session{2}",
                filtered.Count,
                allSessions.Count,
                allSessions.Count == 1 ? "" : "s");
        }

        private static bool Contains(string value, string lowerQuery)
        {
            return !string.IsNullOrEmpty(value) && value.ToLowerInvariant().Contains(lowerQuery);
        }

        private SessionData SelectedSession()
        {
            if (gridSessions.SelectedRows.Count == 0)
            {
                return null;
            }
            return gridSessions.SelectedRows[0].Tag as SessionData;
        }

        private void ConnectSelected()
        {
            SessionData session = SelectedSession();
            if (session == null)
            {
                return;
            }
            SuperPuTTY.OpenSession(new SessionDataStartInfo { Session = session });
            this.Close();
        }

        private void CreateNewSession()
        {
            SessionData newSession = new SessionData
            {
                Port = 22,
                Proto = ConnectionProtocol.SSH,
                PuttySession = "Default Settings"
            };

            using (dlgEditSession dlg = new dlgEditSession(newSession, SuperPuTTY.Images))
            {
                if (dlg.ShowDialog(this) == DialogResult.OK)
                {
                    SuperPuTTY.AddSession(newSession);
                    SuperPuTTY.SaveSessions();
                    LoadSessions();
                }
            }
        }

        private void EditSelected()
        {
            SessionData session = SelectedSession();
            if (session == null)
            {
                return;
            }
            using (dlgEditSession dlg = new dlgEditSession(session, SuperPuTTY.Images))
            {
                if (dlg.ShowDialog(this) == DialogResult.OK)
                {
                    SuperPuTTY.SaveSessions();
                    LoadSessions();
                }
            }
        }

        private void DeleteSelected()
        {
            SessionData session = SelectedSession();
            if (session == null)
            {
                return;
            }
            DialogResult confirm = MessageBox.Show(
                this,
                "Delete session '" + session.SessionName + "'?",
                "Confirm Delete",
                MessageBoxButtons.YesNo,
                MessageBoxIcon.Question);
            if (confirm == DialogResult.Yes)
            {
                SuperPuTTY.RemoveSession(session.SessionId);
                SuperPuTTY.SaveSessions();
                LoadSessions();
            }
        }

        public void ImportFromPutty()
        {
            List<SessionData> puttySessions = PuttySessionImporter.ReadPuttySessions();
            if (puttySessions.Count == 0)
            {
                MessageBox.Show(
                    this,
                    "No saved sessions were found in PuTTY's registry\n(HKCU\\Software\\SimonTatham\\PuTTY\\Sessions).",
                    "Import from PuTTY",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Information);
                return;
            }

            using (Form picker = new Form())
            {
                picker.Text = "Import Sessions from PuTTY";
                picker.Size = new Size(460, 420);
                picker.StartPosition = FormStartPosition.CenterParent;
                picker.ShowIcon = false;

                Label intro = new Label
                {
                    Text = "Select the PuTTY sessions to import into SuperPutty Pro:",
                    Dock = DockStyle.Top,
                    Height = 36,
                    Padding = new Padding(14, 10, 14, 0)
                };

                CheckedListBox list = new CheckedListBox
                {
                    Dock = DockStyle.Fill,
                    CheckOnClick = true,
                    BorderStyle = BorderStyle.None
                };

                foreach (SessionData ps in puttySessions)
                {
                    string display = string.IsNullOrEmpty(ps.Host)
                        ? ps.SessionName
                        : string.Format("{0}  ({1}:{2})", ps.SessionName, ps.Host, ps.Port);
                    int idx = list.Items.Add(display, true);
                }

                Panel bottom = new Panel { Dock = DockStyle.Bottom, Height = 52, Padding = new Padding(12) };
                Button btnAll = new Button { Text = "All", Width = 60, Height = 28, Location = new Point(12, 12) };
                btnAll.Click += (s, e) => { for (int i = 0; i < list.Items.Count; i++) list.SetItemChecked(i, true); };

                Button btnNone = new Button { Text = "None", Width = 60, Height = 28, Location = new Point(78, 12) };
                btnNone.Click += (s, e) => { for (int i = 0; i < list.Items.Count; i++) list.SetItemChecked(i, false); };

                Button btnOk = new Button { Text = "Import", DialogResult = DialogResult.OK, Width = 86, Height = 30, Anchor = AnchorStyles.Right | AnchorStyles.Bottom, Location = new Point(260, 11) };
                Button btnCancel = new Button { Text = "Cancel", DialogResult = DialogResult.Cancel, Width = 86, Height = 30, Anchor = AnchorStyles.Right | AnchorStyles.Bottom, Location = new Point(352, 11) };

                bottom.Controls.Add(btnAll);
                bottom.Controls.Add(btnNone);
                bottom.Controls.Add(btnOk);
                bottom.Controls.Add(btnCancel);

                picker.Controls.Add(list);
                picker.Controls.Add(intro);
                picker.Controls.Add(bottom);
                picker.AcceptButton = btnOk;
                picker.CancelButton = btnCancel;
                ModernTheme.ApplyTheme(picker);

                if (picker.ShowDialog(this) == DialogResult.OK)
                {
                    int imported = 0;
                    int skipped = 0;
                    for (int i = 0; i < list.Items.Count; i++)
                    {
                        if (!list.GetItemChecked(i)) continue;
                        SessionData s = puttySessions[i];
                        string folderId = "PuTTY/" + s.SessionName;
                        s.SessionId = folderId;
                        if (SuperPuTTY.AddSession(s))
                        {
                            imported++;
                        }
                        else
                        {
                            skipped++;
                        }
                    }

                    if (imported > 0)
                    {
                        SuperPuTTY.SaveSessions();
                        LoadSessions();
                    }

                    MessageBox.Show(
                        this,
                        string.Format("Imported {0} session(s).{1}",
                            imported,
                            skipped > 0 ? string.Format(" Skipped {0} duplicate(s).", skipped) : string.Empty),
                        "Import Complete",
                        MessageBoxButtons.OK,
                        MessageBoxIcon.Information);
                }
            }
        }
    }
}
