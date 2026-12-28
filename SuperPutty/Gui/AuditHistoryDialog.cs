/*
 * Copyright (c) 2009 - 2023 Jim Radford https://www.jimradford.com/
 * Copyright (c) 2026 Bipul Jaishwal (SuperPutty Pro)
 * Licensed under the MIT License (see License.txt).
 */

#nullable enable
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Forms;
using SuperPutty.Core.Abstractions;
using SuperPutty.Windows.Audit;

namespace SuperPutty.Gui
{
    /// <summary>
    /// Searchable Activity Audit History dialog powered by SQLite FTS5.
    /// Captures redacted sessions, commands, broadcasts, snippets, SFTP transfers, tunnels,
    /// and optional sanitized ~/.bash_history imports.
    /// </summary>
    public sealed class AuditHistoryDialog : Form
    {
        private readonly IAuditLogStore _store;
        private readonly TextBox _searchBox;
        private readonly ComboBox _serverCombo;
        private readonly ComboBox _envCombo;
        private readonly ComboBox _datePresetCombo;
        private readonly ComboBox _categoryCombo;
        private readonly DateTimePicker _dtFrom;
        private readonly DateTimePicker _dtTo;
        private readonly Label _customDatesSep;
        private readonly Label _statsLabel;
        private readonly DataGridView _grid;
        private readonly TextBox _detailsBox;
        private readonly Timer _debounceTimer;

        private List<AuditEventRecord> _currentRows = new List<AuditEventRecord>();
        private bool _loading;

        public AuditHistoryDialog(IAuditLogStore store)
        {
            _store = store ?? throw new ArgumentNullException(nameof(store));

            Text = "Activity Audit History";
            StartPosition = FormStartPosition.CenterParent;
            FormBorderStyle = FormBorderStyle.Sizable;
            MinimumSize = new Size(820, 520);
            Size = new Size(1020, 640);
            AutoScaleMode = AutoScaleMode.Dpi;
            Font = new Font("Segoe UI", 9F);

            ModernPalette p = ModernTheme.Palette;

            _debounceTimer = new Timer { Interval = 180 };
            _debounceTimer.Tick += async (s, e) =>
            {
                _debounceTimer.Stop();
                await RefreshResultsAsync();
            };

            // Filter header (2 clean wrapping rows)
            var header = new TableLayoutPanel
            {
                Dock = DockStyle.Top,
                AutoSize = true,
                ColumnCount = 1,
                RowCount = 2,
                Padding = new Padding(12, 10, 12, 8),
                BackColor = p.SurfaceAltBg
            };

            var row1 = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                AutoSize = true,
                ColumnCount = 5,
                Margin = Padding.Empty
            };
            row1.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 44F));
            row1.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 20F));
            row1.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 14F));
            row1.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 12F));
            row1.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 10F));

            _searchBox = new TextBox
            {
                Dock = DockStyle.Fill,
                PlaceholderText = "Search commands, servers, users, files (FTS5)...",
                Margin = new Padding(0, 2, 8, 2)
            };
            _searchBox.TextChanged += (s, e) =>
            {
                _debounceTimer.Stop();
                _debounceTimer.Start();
            };

            _serverCombo = new ComboBox { Dock = DockStyle.Fill, DropDownStyle = ComboBoxStyle.DropDownList, Margin = new Padding(0, 2, 8, 2) };
            _serverCombo.Items.Add("All Servers");
            _serverCombo.SelectedIndex = 0;
            _serverCombo.SelectedIndexChanged += async (s, e) => { if (!_loading) await RefreshResultsAsync(); };

            _categoryCombo = new ComboBox { Dock = DockStyle.Fill, DropDownStyle = ComboBoxStyle.DropDownList, Margin = new Padding(0, 2, 8, 2) };
            _categoryCombo.Items.AddRange(new object[]
            {
                "All Events", "Commands", "Broadcast", "Snippets", "Sessions", "SFTP", "Tunnels", "Doctor", "Undo", "Vault"
            });
            _categoryCombo.SelectedIndex = 0;
            _categoryCombo.SelectedIndexChanged += async (s, e) => { if (!_loading) await RefreshResultsAsync(); };

            _envCombo = new ComboBox { Dock = DockStyle.Fill, DropDownStyle = ComboBoxStyle.DropDownList, Margin = new Padding(0, 2, 8, 2) };
            _envCombo.Items.AddRange(new object[] { "All Envs", "PROD", "STAGING", "DEV" });
            _envCombo.SelectedIndex = 0;
            _envCombo.SelectedIndexChanged += async (s, e) => { if (!_loading) await RefreshResultsAsync(); };

            _datePresetCombo = new ComboBox { Dock = DockStyle.Fill, DropDownStyle = ComboBoxStyle.DropDownList, Margin = new Padding(0, 2, 0, 2) };
            _datePresetCombo.Items.AddRange(new object[] { "All Time", "Today", "Yesterday", "Last 7 Days", "Last 30 Days", "Custom" });
            _datePresetCombo.SelectedIndex = 0;
            _datePresetCombo.SelectedIndexChanged += async (s, e) =>
            {
                bool custom = _datePresetCombo.SelectedIndex == 5;
                _dtFrom.Visible = custom;
                _customDatesSep.Visible = custom;
                _dtTo.Visible = custom;
                if (!_loading) await RefreshResultsAsync();
            };

            row1.Controls.Add(_searchBox, 0, 0);
            row1.Controls.Add(_serverCombo, 1, 0);
            row1.Controls.Add(_categoryCombo, 2, 0);
            row1.Controls.Add(_envCombo, 3, 0);
            row1.Controls.Add(_datePresetCombo, 4, 0);

            var row2 = new FlowLayoutPanel
            {
                Dock = DockStyle.Fill,
                AutoSize = true,
                WrapContents = true,
                FlowDirection = FlowDirection.LeftToRight,
                Margin = new Padding(0, 6, 0, 0)
            };

            _dtFrom = new DateTimePicker { Format = DateTimePickerFormat.Short, Width = 110, Value = DateTime.Today.AddDays(-7), Visible = false };
            _customDatesSep = new Label { Text = "to", AutoSize = true, Margin = new Padding(4, 5, 4, 0), Visible = false };
            _dtTo = new DateTimePicker { Format = DateTimePickerFormat.Short, Width = 110, Value = DateTime.Today, Visible = false };
            _dtFrom.ValueChanged += async (s, e) => { if (!_loading && _dtFrom.Visible) await RefreshResultsAsync(); };
            _dtTo.ValueChanged += async (s, e) => { if (!_loading && _dtTo.Visible) await RefreshResultsAsync(); };

            _statsLabel = new Label
            {
                Text = "Loading audit log...",
                AutoSize = true,
                ForeColor = p.TextMuted,
                Font = new Font("Segoe UI", 8.25F),
                Margin = new Padding(0, 4, 12, 0)
            };

            var btnRefresh = new Button { Text = "Refresh", AutoSize = true, FlatStyle = FlatStyle.Flat, Padding = new Padding(6, 1, 6, 1), Margin = new Padding(0, 0, 8, 0) };
            btnRefresh.Click += async (s, e) => await RefreshResultsAsync();

            var noteLabel = new Label
            {
                Text = "All secrets are redacted before storage. External putty.exe keystrokes are not hooked.",
                AutoSize = true,
                ForeColor = p.TextMuted,
                Font = new Font("Segoe UI", 8F, FontStyle.Italic),
                Margin = new Padding(8, 5, 0, 0)
            };

            row2.Controls.Add(_dtFrom);
            row2.Controls.Add(_customDatesSep);
            row2.Controls.Add(_dtTo);
            row2.Controls.Add(_statsLabel);
            row2.Controls.Add(btnRefresh);
            row2.Controls.Add(noteLabel);

            header.Controls.Add(row1, 0, 0);
            header.Controls.Add(row2, 0, 1);

            // Split grid + payload details
            var split = new SplitContainer
            {
                Dock = DockStyle.Fill,
                Orientation = Orientation.Horizontal,
                SplitterDistance = 350,
                SplitterWidth = 5
            };

            _grid = new DataGridView
            {
                Dock = DockStyle.Fill,
                ReadOnly = true,
                AllowUserToAddRows = false,
                AllowUserToDeleteRows = false,
                AllowUserToResizeRows = false,
                RowHeadersVisible = false,
                SelectionMode = DataGridViewSelectionMode.FullRowSelect,
                MultiSelect = false,
                AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill,
                BorderStyle = BorderStyle.None
            };
            _grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "Time", HeaderText = "Time (Local)", FillWeight = 15 });
            _grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "Event", HeaderText = "Event", FillWeight = 12 });
            _grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "Server", HeaderText = "Server", FillWeight = 16 });
            _grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "Env", HeaderText = "Env", FillWeight = 8 });
            _grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "User", HeaderText = "User", FillWeight = 11 });
            _grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "Summary", HeaderText = "Summary", FillWeight = 30 });
            _grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "Status", HeaderText = "Status", FillWeight = 8 });
            _grid.SelectionChanged += (s, e) => ShowSelectedDetails();

            var detailsHeader = new Label
            {
                Dock = DockStyle.Top,
                Height = 24,
                Text = "  Event Details (Redacted)",
                TextAlign = ContentAlignment.MiddleLeft,
                Font = new Font("Segoe UI", 8.25F, FontStyle.Bold),
                BackColor = p.SurfaceAltBg,
                ForeColor = p.TextSecondary
            };
            _detailsBox = new TextBox
            {
                Dock = DockStyle.Fill,
                Multiline = true,
                ReadOnly = true,
                ScrollBars = ScrollBars.Both,
                WordWrap = false,
                Font = new Font("Consolas", 9F),
                BorderStyle = BorderStyle.None
            };

            split.Panel1.Controls.Add(_grid);
            split.Panel2.Controls.Add(_detailsBox);
            split.Panel2.Controls.Add(detailsHeader);

            // Footer buttons
            var footer = new TableLayoutPanel
            {
                Dock = DockStyle.Bottom,
                AutoSize = true,
                ColumnCount = 2,
                Padding = new Padding(12, 8, 12, 10),
                BackColor = p.SurfaceAltBg
            };
            footer.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 75F));
            footer.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 25F));

            var leftBtns = new FlowLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, WrapContents = true, Margin = Padding.Empty };
            var btnImportBash = new Button { Text = "Import .bash_history...", AutoSize = true, FlatStyle = FlatStyle.Flat, Padding = new Padding(8, 2, 8, 2), Margin = new Padding(0, 0, 6, 0) };
            btnImportBash.Click += async (s, e) => await ImportBashHistoryAsync();
            var btnCopy = new Button { Text = "Copy Payload", AutoSize = true, FlatStyle = FlatStyle.Flat, Padding = new Padding(8, 2, 8, 2), Margin = new Padding(0, 0, 6, 0) };
            btnCopy.Click += (s, e) => CopySelectedPayload();
            var btnCsv = new Button { Text = "Export CSV", AutoSize = true, FlatStyle = FlatStyle.Flat, Padding = new Padding(8, 2, 8, 2), Margin = new Padding(0, 0, 6, 0) };
            btnCsv.Click += async (s, e) => await ExportAsync(isJson: false);
            var btnJson = new Button { Text = "Export JSON", AutoSize = true, FlatStyle = FlatStyle.Flat, Padding = new Padding(8, 2, 8, 2), Margin = new Padding(0, 0, 6, 0) };
            btnJson.Click += async (s, e) => await ExportAsync(isJson: true);
            var btnPrune = new Button { Text = "Prune...", AutoSize = true, FlatStyle = FlatStyle.Flat, Padding = new Padding(8, 2, 8, 2), Margin = new Padding(0, 0, 6, 0) };
            btnPrune.Click += async (s, e) => await PruneOldAsync();
            var btnClear = new Button { Text = "Clear History", AutoSize = true, FlatStyle = FlatStyle.Flat, Padding = new Padding(8, 2, 8, 2) };
            btnClear.ForeColor = Color.FromArgb(220, 53, 69);
            btnClear.Click += async (s, e) => await ClearAllAsync();

            leftBtns.Controls.AddRange(new Control[] { btnImportBash, btnCopy, btnCsv, btnJson, btnPrune, btnClear });

            var rightBtns = new FlowLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, FlowDirection = FlowDirection.RightToLeft, Margin = Padding.Empty };
            var btnClose = new Button { Text = "Close", DialogResult = DialogResult.Cancel, Size = new Size(88, 30), Tag = "primary" };
            rightBtns.Controls.Add(btnClose);

            footer.Controls.Add(leftBtns, 0, 0);
            footer.Controls.Add(rightBtns, 1, 0);

            Controls.Add(split);
            Controls.Add(footer);
            Controls.Add(header);
            CancelButton = btnClose;

            ModernTheme.ApplyTheme(this);
            ModernTheme.EnsureDialogFitsScreen(this);

            Shown += async (s, e) =>
            {
                await LoadServersAsync();
                await RefreshResultsAsync();
            };
        }

        private async Task LoadServersAsync()
        {
            _loading = true;
            try
            {
                string? current = _serverCombo.SelectedIndex > 0 ? _serverCombo.SelectedItem?.ToString() : null;
                IReadOnlyList<string> servers = await _store.GetDistinctServersAsync();
                _serverCombo.Items.Clear();
                _serverCombo.Items.Add("All Servers");
                foreach (string srv in servers)
                {
                    _serverCombo.Items.Add(srv);
                }
                if (current != null && _serverCombo.Items.Contains(current))
                    _serverCombo.SelectedItem = current;
                else
                    _serverCombo.SelectedIndex = 0;
            }
            finally
            {
                _loading = false;
            }
        }

        private AuditQueryFilter BuildFilter()
        {
            var filter = new AuditQueryFilter
            {
                SearchText = _searchBox.Text.Trim(),
                ServerKey = _serverCombo.SelectedIndex > 0 ? _serverCombo.SelectedItem?.ToString() : null,
                Environment = _envCombo.SelectedIndex > 0 ? _envCombo.SelectedItem?.ToString() : null,
                Limit = 1000
            };

            filter.EventTypes = _categoryCombo.SelectedIndex switch
            {
                1 => new[] { AuditEventType.Command },
                2 => new[] { AuditEventType.Broadcast },
                3 => new[] { AuditEventType.Snippet },
                4 => new[] { AuditEventType.SessionConnect, AuditEventType.SessionDisconnect },
                5 => new[] { AuditEventType.SftpUpload, AuditEventType.SftpDownload, AuditEventType.SftpDelete, AuditEventType.SftpChmod, AuditEventType.SftpRename, AuditEventType.SftpMkdir },
                6 => new[] { AuditEventType.TunnelStart, AuditEventType.TunnelStop },
                7 => new[] { AuditEventType.Doctor },
                8 => new[] { AuditEventType.Undo },
                9 => new[] { AuditEventType.Vault },
                _ => null
            };

            DateTime todayLocal = DateTime.Today;
            switch (_datePresetCombo.SelectedIndex)
            {
                case 1: // Today
                    filter.FromUtc = new DateTimeOffset(todayLocal).ToUniversalTime();
                    filter.ToUtc = new DateTimeOffset(todayLocal.AddDays(1).AddTicks(-1)).ToUniversalTime();
                    break;
                case 2: // Yesterday
                    filter.FromUtc = new DateTimeOffset(todayLocal.AddDays(-1)).ToUniversalTime();
                    filter.ToUtc = new DateTimeOffset(todayLocal.AddTicks(-1)).ToUniversalTime();
                    break;
                case 3: // Last 7 Days
                    filter.FromUtc = new DateTimeOffset(todayLocal.AddDays(-6)).ToUniversalTime();
                    break;
                case 4: // Last 30 Days
                    filter.FromUtc = new DateTimeOffset(todayLocal.AddDays(-29)).ToUniversalTime();
                    break;
                case 5: // Custom
                    filter.FromUtc = new DateTimeOffset(_dtFrom.Value.Date).ToUniversalTime();
                    filter.ToUtc = new DateTimeOffset(_dtTo.Value.Date.AddDays(1).AddTicks(-1)).ToUniversalTime();
                    break;
            }

            return filter;
        }

        private async Task RefreshResultsAsync()
        {
            if (IsDisposed) return;
            AuditQueryFilter filter = BuildFilter();
            var sw = Stopwatch.StartNew();
            IReadOnlyList<AuditEventRecord> rows = await _store.QueryAsync(filter);
            sw.Stop();
            if (IsDisposed) return;

            _currentRows = rows.ToList();
            _grid.SuspendLayout();
            try
            {
                _grid.Rows.Clear();
                foreach (AuditEventRecord r in _currentRows)
                {
                    int rowIdx = _grid.Rows.Add(
                        r.TimestampUtc.ToLocalTime().ToString("yyyy-MM-dd HH:mm:ss"),
                        r.EventType.ToString(),
                        r.ServerName,
                        r.Environment,
                        r.RemoteUser,
                        r.Summary,
                        r.Success ? "OK" : "Failed");

                    if (!r.Success)
                    {
                        _grid.Rows[rowIdx].Cells["Status"].Style.ForeColor = Color.FromArgb(239, 68, 68);
                    }
                    if (string.Equals(r.Environment, "PROD", StringComparison.OrdinalIgnoreCase))
                    {
                        _grid.Rows[rowIdx].Cells["Env"].Style.ForeColor = Color.FromArgb(239, 68, 68);
                    }
                }
            }
            finally
            {
                _grid.ResumeLayout();
            }

            _statsLabel.Text = $"{_currentRows.Count} event(s)  •  {sw.ElapsedMilliseconds} ms";
            ShowSelectedDetails();
        }

        private void ShowSelectedDetails()
        {
            if (_grid.SelectedRows.Count == 0)
            {
                _detailsBox.Text = "Select an event above to inspect its full redacted payload and metadata.";
                return;
            }
            int idx = _grid.SelectedRows[0].Index;
            if (idx < 0 || idx >= _currentRows.Count) return;

            AuditEventRecord r = _currentRows[idx];
            string bytesLine = r.Bytes.HasValue ? $"{r.Bytes.Value:N0} bytes" : "-";
            string shaLine = !string.IsNullOrWhiteSpace(r.Sha256) ? r.Sha256 : "-";
            _detailsBox.Text =
                $"Timestamp (UTC) : {r.TimestampUtc:O}\r\n" +
                $"Event           : {r.EventType}  ({(r.Success ? "Success" : "Failed")})\r\n" +
                $"Server          : {r.ServerName} [{r.ServerKey}]  Env: {(string.IsNullOrEmpty(r.Environment) ? "-" : r.Environment)}\r\n" +
                $"Users           : remote={r.RemoteUser}  local={r.LocalUser}\r\n" +
                $"Bytes / SHA-256 : {bytesLine}  |  {shaLine}\r\n" +
                $"Summary         : {r.Summary}\r\n" +
                $"--------------------------------------------------------------------------------\r\n" +
                r.Payload;
        }

        private void CopySelectedPayload()
        {
            if (_grid.SelectedRows.Count == 0) return;
            int idx = _grid.SelectedRows[0].Index;
            if (idx < 0 || idx >= _currentRows.Count) return;
            try
            {
                Clipboard.SetText(_currentRows[idx].Payload);
                _statsLabel.Text = "Payload copied to clipboard.";
            }
            catch { }
        }

        private async Task ExportAsync(bool isJson)
        {
            using var dlg = new SaveFileDialog
            {
                Title = isJson ? "Export Audit History (JSON)" : "Export Audit History (CSV)",
                Filter = isJson ? "JSON Files (*.json)|*.json" : "CSV Files (*.csv)|*.csv",
                FileName = $"superputty-audit-{DateTime.Now:yyyyMMdd}.{(isJson ? "json" : "csv")}"
            };
            if (dlg.ShowDialog(this) != DialogResult.OK) return;

            AuditQueryFilter filter = BuildFilter();
            filter.Limit = 5000;
            string data = isJson ? await _store.ExportJsonAsync(filter) : await _store.ExportCsvAsync(filter);
            await File.WriteAllTextAsync(dlg.FileName, data);
            _statsLabel.Text = $"Exported to {Path.GetFileName(dlg.FileName)}.";
        }

        private async Task ImportBashHistoryAsync()
        {
            if (_store is not SqliteAuditLogStore sqliteStore)
            {
                MessageBox.Show(this, "Bash history import requires the SQLite audit store.", "Import", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }

            using var dlg = new OpenFileDialog
            {
                Title = "Import Sanitized ~/.bash_history",
                Filter = "History / Text Files (*history*;*.txt)|*history*;*.txt|All Files (*.*)|*.*"
            };
            if (dlg.ShowDialog(this) != DialogResult.OK) return;

            string serverName = PromptSimple("Server Name for Imported History", "Server label:", Path.GetFileNameWithoutExtension(dlg.FileName));
            if (string.IsNullOrWhiteSpace(serverName)) return;

            string text = await File.ReadAllTextAsync(dlg.FileName);
            int count = await Task.Run(() => sqliteStore.ImportBashHistory(text, serverName, serverName, string.Empty, Environment.UserName));
            await LoadServersAsync();
            await RefreshResultsAsync();
            _statsLabel.Text = $"Imported {count} sanitized command(s).";
        }

        private async Task PruneOldAsync()
        {
            using var dlg = new Form
            {
                Text = "Prune Audit History",
                StartPosition = FormStartPosition.CenterParent,
                FormBorderStyle = FormBorderStyle.FixedDialog,
                MaximizeBox = false,
                MinimizeBox = false,
                ClientSize = new Size(340, 140),
                Font = new Font("Segoe UI", 9F)
            };
            var lbl = new Label { Text = "Delete audit entries older than:", AutoSize = true, Location = new Point(16, 18) };
            var cmb = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Location = new Point(16, 46), Width = 308 };
            cmb.Items.AddRange(new object[] { "30 days", "90 days", "365 days" });
            cmb.SelectedIndex = 1;
            var btnOk = new Button { Text = "Prune", DialogResult = DialogResult.OK, Tag = "primary", Location = new Point(156, 94), Size = new Size(80, 28) };
            var btnCancel = new Button { Text = "Cancel", DialogResult = DialogResult.Cancel, Location = new Point(244, 94), Size = new Size(80, 28) };
            dlg.Controls.AddRange(new Control[] { lbl, cmb, btnOk, btnCancel });
            dlg.AcceptButton = btnOk;
            dlg.CancelButton = btnCancel;
            ModernTheme.ApplyTheme(dlg);
            if (dlg.ShowDialog(this) != DialogResult.OK) return;

            int days = cmb.SelectedIndex switch { 0 => 30, 2 => 365, _ => 90 };
            int removed = await _store.PruneOlderThanAsync(DateTimeOffset.UtcNow.AddDays(-days));
            await LoadServersAsync();
            await RefreshResultsAsync();
            _statsLabel.Text = $"Pruned {removed} event(s) older than {days} days.";
        }

        private async Task ClearAllAsync()
        {
            if (MessageBox.Show(this, "Permanently delete ALL recorded activity audit events?", "Clear Audit History",
                MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2) != DialogResult.Yes)
            {
                return;
            }
            await _store.ClearAllAsync();
            await LoadServersAsync();
            await RefreshResultsAsync();
        }

        private string PromptSimple(string title, string label, string initial)
        {
            using var dlg = new Form
            {
                Text = title,
                StartPosition = FormStartPosition.CenterParent,
                FormBorderStyle = FormBorderStyle.FixedDialog,
                MaximizeBox = false,
                MinimizeBox = false,
                ClientSize = new Size(360, 128),
                Font = new Font("Segoe UI", 9F)
            };
            var lbl = new Label { Text = label, AutoSize = true, Location = new Point(16, 14) };
            var txt = new TextBox { Text = initial, Location = new Point(16, 38), Width = 328 };
            var btnOk = new Button { Text = "Import", DialogResult = DialogResult.OK, Tag = "primary", Location = new Point(176, 82), Size = new Size(80, 28) };
            var btnCancel = new Button { Text = "Cancel", DialogResult = DialogResult.Cancel, Location = new Point(264, 82), Size = new Size(80, 28) };
            dlg.Controls.AddRange(new Control[] { lbl, txt, btnOk, btnCancel });
            dlg.AcceptButton = btnOk;
            dlg.CancelButton = btnCancel;
            ModernTheme.ApplyTheme(dlg);
            return dlg.ShowDialog(this) == DialogResult.OK ? txt.Text.Trim() : string.Empty;
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                _debounceTimer.Dispose();
            }
            base.Dispose(disposing);
        }
    }
}
