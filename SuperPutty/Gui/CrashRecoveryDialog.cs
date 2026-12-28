/*
 * Copyright (c) 2009 - 2023 Jim Radford https://www.jimradford.com/
 * Copyright (c) 2026 Bipul Jaishwal (SuperPutty Pro)
 * Licensed under the MIT License (see License.txt).
 */

using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;
using SuperPutty.Core.Storage;

namespace SuperPutty.Gui
{
    public enum CrashRecoveryChoice
    {
        Discard,
        RestoreSelected
    }

    /// <summary>
    /// Themed recovery dialog presented after an unexpected exit, Task Manager kill, or OS restart.
    /// Allows restoring all tabs, picking specific tabs, or discarding the snapshot.
    /// </summary>
    public sealed class CrashRecoveryDialog : Form
    {
        private readonly CheckedListBox _tabList;
        private readonly List<WorkspaceTabSnapshot> _tabs;

        public CrashRecoveryChoice Choice { get; private set; } = CrashRecoveryChoice.Discard;
        public HashSet<int> SelectedOrderIndices { get; private set; } = new HashSet<int>();

        public CrashRecoveryDialog(RecoveryCandidate candidate)
        {
            if (candidate == null) throw new ArgumentNullException(nameof(candidate));
            _tabs = candidate.Snapshot.Tabs.OrderBy(t => t.OrderIndex).ToList();

            this.Text = "Recover Previous Workspace — SuperPutty Pro";
            this.FormBorderStyle = FormBorderStyle.Sizable;
            this.StartPosition = FormStartPosition.CenterParent;
            this.MinimizeBox = false;
            this.MaximizeBox = false;
            this.ShowInTaskbar = false;
            this.MinimumSize = new Size(560, 380);
            this.Size = new Size(620, 440);
            this.Font = new Font("Segoe UI", 9F);

            var root = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                Padding = new Padding(16),
                ColumnCount = 1,
                RowCount = 4
            };
            root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            root.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));
            root.RowStyles.Add(new RowStyle(SizeType.AutoSize));

            string localTime = candidate.Snapshot.SavedUtc.ToLocalTime().ToString("yyyy-MM-dd HH:mm:ss");
            string reason = candidate.WasStaleLock
                ? "SuperPutty Pro closed unexpectedly or Windows restarted."
                : "Your previous session did not shut down cleanly.";

            var lblHeader = new Label
            {
                AutoSize = true,
                Text = "Restore Your Previous Tabs?",
                Font = new Font("Segoe UI", 13F, FontStyle.Bold),
                Margin = new Padding(0, 0, 0, 4)
            };

            var lblSub = new Label
            {
                AutoSize = true,
                MaximumSize = new Size(560, 0),
                Text = $"{reason}\nFound {_tabs.Count} tab(s) saved at {localTime}. Select the sessions you want to reopen:",
                Margin = new Padding(0, 0, 0, 10)
            };

            _tabList = new CheckedListBox
            {
                Dock = DockStyle.Fill,
                CheckOnClick = true,
                IntegralHeight = false,
                BorderStyle = BorderStyle.FixedSingle
            };
            foreach (WorkspaceTabSnapshot t in _tabs)
            {
                string title = !string.IsNullOrWhiteSpace(t.CustomTitle) ? t.CustomTitle : t.SessionName;
                string host = !string.IsNullOrWhiteSpace(t.Host) ? $"{t.Host}:{t.Port}" : t.SessionId;
                string flags = t.IsActive ? " [active]" : string.Empty;
                if (!t.AcceptsBroadcast) flags += " [broadcast OFF]";
                _tabList.Items.Add($"{title}  —  {host}  ({t.Backend}){flags}", isChecked: true);
            }

            var footer = new FlowLayoutPanel
            {
                Dock = DockStyle.Fill,
                FlowDirection = FlowDirection.RightToLeft,
                AutoSize = true,
                WrapContents = true,
                Padding = new Padding(0, 10, 0, 0)
            };

            var btnRestoreAll = new Button
            {
                Text = "Restore All",
                Tag = "primary",
                AutoSize = true,
                MinimumSize = new Size(106, 30),
                Margin = new Padding(6, 0, 0, 0)
            };
            btnRestoreAll.Click += (s, e) =>
            {
                SelectedOrderIndices = _tabs.Select(t => t.OrderIndex).ToHashSet();
                Choice = CrashRecoveryChoice.RestoreSelected;
                DialogResult = DialogResult.OK;
                Close();
            };

            var btnRestoreSelected = new Button
            {
                Text = "Restore Selected",
                AutoSize = true,
                MinimumSize = new Size(124, 30),
                Margin = new Padding(6, 0, 0, 0)
            };
            btnRestoreSelected.Click += (s, e) =>
            {
                SelectedOrderIndices = new HashSet<int>();
                for (int i = 0; i < _tabList.Items.Count; i++)
                {
                    if (_tabList.GetItemChecked(i))
                    {
                        SelectedOrderIndices.Add(_tabs[i].OrderIndex);
                    }
                }
                if (SelectedOrderIndices.Count == 0)
                {
                    Choice = CrashRecoveryChoice.Discard;
                    DialogResult = DialogResult.Cancel;
                }
                else
                {
                    Choice = CrashRecoveryChoice.RestoreSelected;
                    DialogResult = DialogResult.OK;
                }
                Close();
            };

            var btnDiscard = new Button
            {
                Text = "Discard",
                AutoSize = true,
                MinimumSize = new Size(88, 30),
                Margin = new Padding(6, 0, 0, 0)
            };
            btnDiscard.Click += (s, e) =>
            {
                Choice = CrashRecoveryChoice.Discard;
                DialogResult = DialogResult.Cancel;
                Close();
            };

            var btnToggleAll = new Button
            {
                Text = "Toggle All",
                AutoSize = true,
                MinimumSize = new Size(88, 30),
                Margin = new Padding(6, 0, 12, 0)
            };
            btnToggleAll.Click += (s, e) =>
            {
                bool anyUnchecked = false;
                for (int i = 0; i < _tabList.Items.Count; i++)
                {
                    if (!_tabList.GetItemChecked(i)) { anyUnchecked = true; break; }
                }
                for (int i = 0; i < _tabList.Items.Count; i++)
                {
                    _tabList.SetItemChecked(i, anyUnchecked);
                }
            };

            footer.Controls.Add(btnRestoreAll);
            footer.Controls.Add(btnRestoreSelected);
            footer.Controls.Add(btnDiscard);
            footer.Controls.Add(btnToggleAll);

            root.Controls.Add(lblHeader, 0, 0);
            root.Controls.Add(lblSub, 0, 1);
            root.Controls.Add(_tabList, 0, 2);
            root.Controls.Add(footer, 0, 3);
            this.Controls.Add(root);

            this.AcceptButton = btnRestoreAll;
            this.CancelButton = btnDiscard;

            ModernTheme.ApplyTheme(this);
        }
    }
}
