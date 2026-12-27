/*
 * Copyright (c) 2009 - 2023 Jim Radford https://www.jimradford.com/
 * Copyright (c) 2026 Bipul Jaishwal (SuperPutty Pro)
 * Licensed under the MIT License (see License.txt).
 */

using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Threading.Tasks;
using System.Windows.Forms;
using SuperPutty.Core.Abstractions;
using SuperPutty.Core.Sftp;

namespace SuperPutty.Gui
{
    /// <summary>
    /// Collapsible dual-pane SFTP side panel supporting drag-and-drop upload/download,
    /// remote temp-file edit-and-save with FileSystemWatcher, and SHA-256 verification.
    /// </summary>
    public sealed class SftpSidePanel : UserControl
    {
        private readonly ListView _localList;
        private readonly ListView _remoteList;
        private readonly TextBox _localPathBox;
        private readonly TextBox _remotePathBox;
        private readonly Label _statusLabel;
        private ISftpClientSession? _sftp;
        private string _currentLocalDir;
        private string _currentRemoteDir = "/";
        private FileSystemWatcher? _editWatcher;

        public SftpSidePanel()
        {
            ModernPalette p = ModernTheme.Palette;
            _currentLocalDir = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);

            this.BackColor = p.SurfaceBg;
            this.ForeColor = p.TextPrimary;
            this.Width = 420;

            var split = new SplitContainer
            {
                Dock = DockStyle.Fill,
                Orientation = Orientation.Horizontal,
                BackColor = p.BorderSoft
            };

            // Local pane
            var localHeader = new Panel { Dock = DockStyle.Top, Height = 28, BackColor = p.SurfaceAltBg };
            _localPathBox = new TextBox { Dock = DockStyle.Fill, Text = _currentLocalDir, BackColor = p.InputBg, ForeColor = p.TextPrimary };
            _localPathBox.KeyDown += (s, e) => { if (e.KeyCode == Keys.Enter) LoadLocalDirectory(_localPathBox.Text); };
            localHeader.Controls.Add(_localPathBox);

            _localList = CreateFileListView(p);
            _localList.AllowDrop = true;
            _localList.ItemDrag += (s, e) =>
            {
                if (e.Item is ListViewItem item && item.Tag is string path && File.Exists(path))
                {
                    DoDragDrop(new DataObject(DataFormats.FileDrop, new[] { path }), DragDropEffects.Copy);
                }
            };
            _localList.DoubleClick += (s, e) =>
            {
                if (_localList.SelectedItems.Count > 0 && _localList.SelectedItems[0].Tag is string path && Directory.Exists(path))
                {
                    LoadLocalDirectory(path);
                }
            };

            split.Panel1.Controls.Add(_localList);
            split.Panel1.Controls.Add(localHeader);

            // Remote pane
            var remoteHeader = new Panel { Dock = DockStyle.Top, Height = 28, BackColor = p.SurfaceAltBg };
            _remotePathBox = new TextBox { Dock = DockStyle.Fill, Text = _currentRemoteDir, BackColor = p.InputBg, ForeColor = p.TextPrimary };
            _remotePathBox.KeyDown += async (s, e) => { if (e.KeyCode == Keys.Enter) await LoadRemoteDirectoryAsync(_remotePathBox.Text); };
            remoteHeader.Controls.Add(_remotePathBox);

            _remoteList = CreateFileListView(p);
            _remoteList.AllowDrop = true;
            _remoteList.DragEnter += (s, e) =>
            {
                if (e.Data != null && e.Data.GetDataPresent(DataFormats.FileDrop))
                {
                    e.Effect = DragDropEffects.Copy;
                }
            };
            _remoteList.DragDrop += async (s, e) =>
            {
                if (e.Data?.GetData(DataFormats.FileDrop) is string[] files)
                {
                    foreach (string localFile in files)
                    {
                        if (File.Exists(localFile))
                        {
                            await UploadWithVerifyAsync(localFile);
                        }
                    }
                }
            };
            _remoteList.DoubleClick += async (s, e) =>
            {
                if (_remoteList.SelectedItems.Count > 0 && _remoteList.SelectedItems[0].Tag is RemoteFileEntry entry)
                {
                    if (entry.IsDirectory)
                    {
                        await LoadRemoteDirectoryAsync(entry.FullPath);
                    }
                    else
                    {
                        await EditRemoteFileAsync(entry);
                    }
                }
            };

            var remoteCtx = new ContextMenuStrip();
            remoteCtx.Items.Add("Download to Local Folder", null, async (s, e) =>
            {
                if (_remoteList.SelectedItems.Count > 0 && _remoteList.SelectedItems[0].Tag is RemoteFileEntry entry && !entry.IsDirectory)
                {
                    await DownloadWithVerifyAsync(entry);
                }
            });
            remoteCtx.Items.Add("Edit Locally & Auto-Upload", null, async (s, e) =>
            {
                if (_remoteList.SelectedItems.Count > 0 && _remoteList.SelectedItems[0].Tag is RemoteFileEntry entry && !entry.IsDirectory)
                {
                    await EditRemoteFileAsync(entry);
                }
            });
            _remoteList.ContextMenuStrip = remoteCtx;

            split.Panel2.Controls.Add(_remoteList);
            split.Panel2.Controls.Add(remoteHeader);

            _statusLabel = new Label
            {
                Dock = DockStyle.Bottom,
                Height = 22,
                Text = "SFTP ready (attach an SSH tab to browse).",
                BackColor = p.StatusBg,
                ForeColor = p.StatusText,
                TextAlign = ContentAlignment.MiddleLeft
            };

            this.Controls.Add(split);
            this.Controls.Add(_statusLabel);

            LoadLocalDirectory(_currentLocalDir);
        }

        public async Task AttachAsync(ISftpClientSession session, string initialRemoteDir = "/")
        {
            _sftp = session;
            await LoadRemoteDirectoryAsync(initialRemoteDir);
        }

        public void LoadLocalDirectory(string path)
        {
            if (!Directory.Exists(path)) return;
            _currentLocalDir = path;
            _localPathBox.Text = path;

            _localList.BeginUpdate();
            _localList.Items.Clear();

            DirectoryInfo? parent = Directory.GetParent(path);
            if (parent != null)
            {
                _localList.Items.Add(new ListViewItem(new[] { "..", "<DIR>" }) { Tag = parent.FullName });
            }

            foreach (string dir in Directory.EnumerateDirectories(path))
            {
                _localList.Items.Add(new ListViewItem(new[] { Path.GetFileName(dir), "<DIR>" }) { Tag = dir });
            }
            foreach (string file in Directory.EnumerateFiles(path))
            {
                var fi = new FileInfo(file);
                _localList.Items.Add(new ListViewItem(new[] { fi.Name, $"{fi.Length:N0}" }) { Tag = file });
            }
            _localList.EndUpdate();
        }

        public async Task LoadRemoteDirectoryAsync(string remotePath)
        {
            if (_sftp == null) return;
            try
            {
                var entries = await _sftp.ListDirectoryAsync(remotePath);
                _currentRemoteDir = remotePath;
                if (this.InvokeRequired)
                {
                    this.BeginInvoke(new Action(() => PopulateRemoteList(remotePath, entries)));
                }
                else
                {
                    PopulateRemoteList(remotePath, entries);
                }
            }
            catch (Exception ex)
            {
                SetStatus("SFTP list failed: " + ex.Message);
            }
        }

        private void PopulateRemoteList(string remotePath, System.Collections.Generic.IReadOnlyList<RemoteFileEntry> entries)
        {
            _remotePathBox.Text = remotePath;
            _remoteList.BeginUpdate();
            _remoteList.Items.Clear();
            foreach (RemoteFileEntry entry in entries)
            {
                string size = entry.IsDirectory ? "<DIR>" : $"{entry.SizeBytes:N0}";
                _remoteList.Items.Add(new ListViewItem(new[] { entry.Name, size }) { Tag = entry });
            }
            _remoteList.EndUpdate();
            SetStatus($"Listed {entries.Count} items in {remotePath}");
        }

        private async Task UploadWithVerifyAsync(string localPath)
        {
            if (_sftp == null) return;
            string fileName = Path.GetFileName(localPath);
            string remotePath = _currentRemoteDir.TrimEnd('/') + "/" + fileName;
            string localHash = await IntegrityVerifier.ComputeSha256HexAsync(localPath);

            var progress = new Progress<double>(pct => SetStatus($"Uploading {fileName}: {pct * 100:0}%"));
            await _sftp.UploadFileAsync(localPath, remotePath, progress);

            // Download back to verify SHA-256 when size is reasonable (<= 64 MB).
            var fi = new FileInfo(localPath);
            if (fi.Length <= 64L * 1024 * 1024)
            {
                string verifyTmp = Path.GetTempFileName();
                try
                {
                    await _sftp.DownloadFileAsync(remotePath, verifyTmp);
                    string remoteHash = await IntegrityVerifier.ComputeSha256HexAsync(verifyTmp);
                    bool match = IntegrityVerifier.ConstantTimeEqualsHex(localHash, remoteHash);
                    SetStatus(match
                        ? $"Uploaded & SHA-256 verified: {fileName}"
                        : $"WARNING: SHA-256 mismatch for {fileName}!");
                }
                finally
                {
                    if (File.Exists(verifyTmp)) File.Delete(verifyTmp);
                }
            }
            else
            {
                SetStatus($"Uploaded {fileName} (SHA-256 {localHash.Substring(0, 12)}...)");
            }

            await LoadRemoteDirectoryAsync(_currentRemoteDir);
        }

        private async Task DownloadWithVerifyAsync(RemoteFileEntry entry)
        {
            if (_sftp == null) return;
            string localPath = Path.Combine(_currentLocalDir, entry.Name);
            var progress = new Progress<double>(pct => SetStatus($"Downloading {entry.Name}: {pct * 100:0}%"));
            await _sftp.DownloadFileAsync(entry.FullPath, localPath, progress);
            string hash = await IntegrityVerifier.ComputeSha256HexAsync(localPath);
            LoadLocalDirectory(_currentLocalDir);
            SetStatus($"Downloaded {entry.Name} (SHA-256 {hash.Substring(0, 12)}...)");
        }

        private async Task EditRemoteFileAsync(RemoteFileEntry entry)
        {
            if (_sftp == null) return;
            string editDir = Path.Combine(Path.GetTempPath(), "SuperPuttyProSftpEdit", Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(editDir);
            string localTemp = Path.Combine(editDir, entry.Name);

            await _sftp.DownloadFileAsync(entry.FullPath, localTemp);

            _editWatcher?.Dispose();
            _editWatcher = new FileSystemWatcher(editDir, entry.Name)
            {
                NotifyFilter = NotifyFilters.LastWrite | NotifyFilters.Size,
                EnableRaisingEvents = true
            };
            _editWatcher.Changed += async (s, e) =>
            {
                await Task.Delay(350);
                try
                {
                    if (_sftp != null && File.Exists(localTemp))
                    {
                        await _sftp.UploadFileAsync(localTemp, entry.FullPath);
                        SetStatus($"Saved remote edit: {entry.Name}");
                    }
                }
                catch (Exception ex)
                {
                    SetStatus($"Auto-upload failed: {ex.Message}");
                }
            };

            Process.Start(new ProcessStartInfo(localTemp) { UseShellExecute = true });
            SetStatus($"Editing {entry.Name} (changes auto-upload on save)");
        }

        private void SetStatus(string text)
        {
            if (this.IsDisposed) return;
            if (this.InvokeRequired)
            {
                this.BeginInvoke(new Action<string>(SetStatus), text);
            }
            else
            {
                _statusLabel.Text = text;
            }
        }

        private static ListView CreateFileListView(ModernPalette p)
        {
            var lv = new ListView
            {
                Dock = DockStyle.Fill,
                View = View.Details,
                FullRowSelect = true,
                BorderStyle = BorderStyle.None,
                BackColor = p.SurfaceBg,
                ForeColor = p.TextPrimary
            };
            lv.Columns.Add("Name", 240);
            lv.Columns.Add("Size", 100);
            return lv;
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                _editWatcher?.Dispose();
            }
            base.Dispose(disposing);
        }
    }
}
