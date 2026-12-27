/*
 * Copyright (c) 2009 - 2023 Jim Radford https://www.jimradford.com/
 * Copyright (c) 2026 Bipul Jaishwal (SuperPutty Pro)
 * Licensed under the MIT License (see License.txt).
 */

using System;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;
using SuperPutty.Core.Abstractions;
using SuperPutty.Core.Models;

namespace SuperPutty.Gui
{
    /// <summary>
    /// Visual dock panel to configure, start/stop, and monitor Local (-L), Remote (-R), and Dynamic SOCKS (-D) SSH tunnels.
    /// </summary>
    public sealed class TunnelManagerPanel : ToolWindow
    {
        private readonly ListView _listView;
        private readonly ComboBox _directionBox;
        private readonly TextBox _bindAddressBox;
        private readonly NumericUpDown _bindPortBox;
        private readonly TextBox _targetHostBox;
        private readonly NumericUpDown _targetPortBox;
        private readonly List<TunnelDefinition> _definitions = new List<TunnelDefinition>();
        private ISshTunnelManager? _tunnelManager;

        public TunnelManagerPanel()
        {
            ModernPalette p = ModernTheme.Palette;
            this.Text = "SSH Tunnel Manager";
            this.TabText = "SSH Tunnels";
            this.BackColor = p.SurfaceBg;
            this.ForeColor = p.TextPrimary;

            var topBar = new FlowLayoutPanel
            {
                Dock = DockStyle.Top,
                Height = 68,
                Padding = new Padding(8, 6, 8, 6),
                BackColor = p.SurfaceAltBg,
                WrapContents = true
            };

            _directionBox = new ComboBox
            {
                DropDownStyle = ComboBoxStyle.DropDownList,
                Width = 96,
                Items = { TunnelDirection.Local, TunnelDirection.Remote, TunnelDirection.Dynamic }
            };
            _directionBox.SelectedIndex = 0;

            _bindAddressBox = new TextBox { Width = 92, Text = "127.0.0.1" };
            _bindPortBox = new NumericUpDown { Width = 72, Minimum = 1, Maximum = 65535, Value = 8080 };
            _targetHostBox = new TextBox { Width = 120, Text = "127.0.0.1" };
            _targetPortBox = new NumericUpDown { Width = 72, Minimum = 1, Maximum = 65535, Value = 80 };

            var btnAdd = new Button { Text = "Add", AutoSize = true, FlatStyle = FlatStyle.Flat, BackColor = p.Accent, ForeColor = p.AccentText };
            btnAdd.FlatAppearance.BorderSize = 0;
            btnAdd.Click += (s, e) => AddTunnel();

            var btnStart = new Button { Text = "Start", AutoSize = true, FlatStyle = FlatStyle.Flat, BackColor = p.SurfaceBg, ForeColor = p.TextPrimary };
            btnStart.Click += async (s, e) => await StartSelectedAsync();

            var btnStop = new Button { Text = "Stop", AutoSize = true, FlatStyle = FlatStyle.Flat, BackColor = p.SurfaceBg, ForeColor = p.TextPrimary };
            btnStop.Click += async (s, e) => await StopSelectedAsync();

            topBar.Controls.Add(_directionBox);
            topBar.Controls.Add(_bindAddressBox);
            topBar.Controls.Add(_bindPortBox);
            topBar.Controls.Add(_targetHostBox);
            topBar.Controls.Add(_targetPortBox);
            topBar.Controls.Add(btnAdd);
            topBar.Controls.Add(btnStart);
            topBar.Controls.Add(btnStop);

            _listView = new ListView
            {
                Dock = DockStyle.Fill,
                View = View.Details,
                FullRowSelect = true,
                GridLines = true,
                BackColor = p.SurfaceBg,
                ForeColor = p.TextPrimary,
                BorderStyle = BorderStyle.None
            };
            _listView.Columns.Add("Type", 70);
            _listView.Columns.Add("Local Bind", 130);
            _listView.Columns.Add("Target", 150);
            _listView.Columns.Add("Status", 90);
            _listView.Columns.Add("Error", 180);

            this.Controls.Add(_listView);
            this.Controls.Add(topBar);
        }

        public void AttachManager(ISshTunnelManager manager)
        {
            if (_tunnelManager != null)
            {
                _tunnelManager.StatusChanged -= OnTunnelStatusChanged;
            }
            _tunnelManager = manager;
            _tunnelManager.StatusChanged += OnTunnelStatusChanged;
        }

        private void AddTunnel()
        {
            var dir = (TunnelDirection)_directionBox.SelectedItem!;
            string bindAddr = string.IsNullOrWhiteSpace(_bindAddressBox.Text) ? "127.0.0.1" : _bindAddressBox.Text.Trim();
            int bindPort = (int)_bindPortBox.Value;
            string? targetHost = dir == TunnelDirection.Dynamic ? null : _targetHostBox.Text.Trim();
            int? targetPort = dir == TunnelDirection.Dynamic ? null : (int)_targetPortBox.Value;

            var def = new TunnelDefinition(
                Id: Guid.NewGuid().ToString("N"),
                Name: $"{dir}-{bindPort}",
                Direction: dir,
                BindAddress: bindAddr,
                BindPort: bindPort,
                TargetHost: targetHost,
                TargetPort: targetPort);

            _definitions.Add(def);

            var item = new ListViewItem(dir.ToString()) { Tag = def };
            item.SubItems.Add($"{bindAddr}:{bindPort}");
            item.SubItems.Add(dir == TunnelDirection.Dynamic ? "SOCKS5" : $"{targetHost}:{targetPort}");
            item.SubItems.Add(TunnelState.Stopped.ToString());
            item.SubItems.Add(string.Empty);
            _listView.Items.Add(item);
        }

        private async System.Threading.Tasks.Task StartSelectedAsync()
        {
            if (_tunnelManager == null || _listView.SelectedItems.Count == 0) return;
            var def = (TunnelDefinition)_listView.SelectedItems[0].Tag!;
            try
            {
                await _tunnelManager.StartTunnelAsync(def);
            }
            catch (Exception ex)
            {
                UpdateRowStatus(new TunnelStatus(def.Id, TunnelState.Failed, ex.Message));
            }
        }

        private async System.Threading.Tasks.Task StopSelectedAsync()
        {
            if (_tunnelManager == null || _listView.SelectedItems.Count == 0) return;
            var def = (TunnelDefinition)_listView.SelectedItems[0].Tag!;
            await _tunnelManager.StopTunnelAsync(def.Id);
        }

        private void OnTunnelStatusChanged(object? sender, TunnelStatus status)
        {
            if (this.IsDisposed) return;
            if (this.InvokeRequired)
            {
                this.BeginInvoke(new Action<TunnelStatus>(UpdateRowStatus), status);
            }
            else
            {
                UpdateRowStatus(status);
            }
        }

        private void UpdateRowStatus(TunnelStatus status)
        {
            foreach (ListViewItem item in _listView.Items)
            {
                if (item.Tag is TunnelDefinition def && def.Id == status.TunnelId)
                {
                    item.SubItems[3].Text = status.State.ToString();
                    item.SubItems[4].Text = status.ErrorMessage ?? string.Empty;
                    break;
                }
            }
        }
    }
}
