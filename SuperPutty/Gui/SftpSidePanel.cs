/*
 * Copyright (c) 2009 - 2023 Jim Radford https://www.jimradford.com/
 * Copyright (c) 2026 Bipul Jaishwal (SuperPutty Pro)
 * Licensed under the MIT License (see License.txt).
 */

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Forms;
using SuperPutty.Core.Abstractions;
using SuperPutty.Core.Sftp;
using SuperPutty.Windows.Sftp;

namespace SuperPutty.Gui
{
    /// <summary>
    /// Full FileZilla-style dual-pane SFTP browser with toolbar, bidirectional drag-and-drop
    /// (files & folders), recursive operations, transfer queue (progress, speed, ETA, cancel, retry),
    /// overwrite conflict dialog, chmod editor, rename, delete, remote edit-and-save, and SHA-256 verification.
    /// </summary>
    public sealed class SftpSidePanel : UserControl
    {
        private readonly ListView _localList;
        private readonly ListView _remoteList;
        private readonly TextBox _localPathBox;
        private readonly TextBox _remotePathBox;
        private readonly ListView _queueList;
        private readonly Label _statusLabel;
        private readonly SftpTransferQueue _queue;
        private readonly Stack<string> _remoteBackHistory = new Stack<string>();
        private ISftpClientSession? _sftp;
        private string _currentLocalDir;
        private string _currentRemoteDir = "/";
        private FileSystemWatcher? _editWatcher;
        private OverwritePolicy? _batchConflictPolicy;

        public SftpSidePanel()
        {
            ModernPalette p = ModernTheme.Palette;
            _currentLocalDir = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            _queue = new SftpTransferQueue(maxConcurrency: 2);
            _queue.JobUpdated += (s, job) => UpdateQueueRow(job);

            this.BackColor = p.SurfaceBg;
            this.ForeColor = p.TextPrimary;
            this.Width = 480;

            var mainSplit = new SplitContainer
            {
                Dock = DockStyle.Fill,
                Orientation = Orientation.Horizontal,
                SplitterDistance = 420,
                BackColor = p.BorderSoft
            };

            var paneSplit = new SplitContainer
            {
                Dock = DockStyle.Fill,
                Orientation = Orientation.Horizontal,
                SplitterDistance = 200,
                BackColor = p.BorderSoft
            };

            // ================= LOCAL PANE =================
            var localBar = new FlowLayoutPanel
            {
                Dock = DockStyle.Top,
                Height = 30,
                WrapContents = false,
                BackColor = p.SurfaceAltBg,
                Padding = new Padding(4, 3, 4, 2)
            };
            var btnLocalUp = MakeToolBtn("Up", p);
            btnLocalUp.Click += (s, e) =>
            {
                var parent = Directory.GetParent(_currentLocalDir);
                if (parent != null) LoadLocalDirectory(parent.FullName);
            };
            var btnLocalRefresh = MakeToolBtn("⟳", p);
            btnLocalRefresh.Width = 28;
            btnLocalRefresh.Click += (s, e) => LoadLocalDirectory(_currentLocalDir);
            var btnUploadSel = MakeToolBtn("↑ Upload", p);
            btnUploadSel.Click += async (s, e) => await UploadSelectedLocalAsync();
            localBar.Controls.AddRange(new Control[] { new Label { Text = "Local", AutoSize = true, Margin = new Padding(2, 5, 4, 0), ForeColor = p.TextSecondary }, btnLocalUp, btnLocalRefresh, btnUploadSel });

            _localPathBox = new TextBox { Dock = DockStyle.Top, Text = _currentLocalDir, BackColor = p.InputBg, ForeColor = p.TextPrimary };
            _localPathBox.KeyDown += (s, e) => { if (e.KeyCode == Keys.Enter) LoadLocalDirectory(_localPathBox.Text); };

            _localList = CreateFileListView(p, includePerms: false);
            _localList.AllowDrop = true;
            _localList.ItemDrag += (s, e) =>
            {
                var paths = _localList.SelectedItems
                    .Cast<ListViewItem>()
                    .Select(i => i.Tag as string)
                    .Where(path => !string.IsNullOrEmpty(path) && (File.Exists(path) || Directory.Exists(path)))
                    .ToArray();
                if (paths.Length > 0)
                {
                    DoDragDrop(new DataObject(DataFormats.FileDrop, paths), DragDropEffects.Copy);
                }
            };
            _localList.DragEnter += (s, e) =>
            {
                if (e.Data != null && e.Data.GetDataPresent("SuperPuttyRemoteEntries"))
                {
                    e.Effect = DragDropEffects.Copy;
                }
            };
            _localList.DragDrop += async (s, e) =>
            {
                if (e.Data?.GetData("SuperPuttyRemoteEntries") is List<RemoteFileEntry> entries)
                {
                    await DownloadEntriesAsync(entries);
                }
            };
            _localList.DoubleClick += (s, e) =>
            {
                if (_localList.SelectedItems.Count > 0 && _localList.SelectedItems[0].Tag is string path && Directory.Exists(path))
                {
                    LoadLocalDirectory(path);
                }
            };

            var localCtx = new ContextMenuStrip();
            localCtx.Items.Add("Upload Selected to Remote", null, async (s, e) => await UploadSelectedLocalAsync());
            localCtx.Items.Add("Refresh Local", null, (s, e) => LoadLocalDirectory(_currentLocalDir));
            _localList.ContextMenuStrip = localCtx;

            paneSplit.Panel1.Controls.Add(_localList);
            paneSplit.Panel1.Controls.Add(_localPathBox);
            paneSplit.Panel1.Controls.Add(localBar);

            // ================= REMOTE PANE =================
            var remoteBar = new FlowLayoutPanel
            {
                Dock = DockStyle.Top,
                Height = 32,
                WrapContents = false,
                BackColor = p.SurfaceAltBg,
                Padding = new Padding(4, 3, 4, 2)
            };
            var btnRemBack = MakeToolBtn("←", p);
            btnRemBack.Width = 28;
            btnRemBack.Click += async (s, e) =>
            {
                if (_remoteBackHistory.Count > 0)
                {
                    string prev = _remoteBackHistory.Pop();
                    await LoadRemoteDirectoryAsync(prev, pushHistory: false);
                }
            };
            var btnRemUp = MakeToolBtn("Up", p);
            btnRemUp.Click += async (s, e) =>
            {
                string trimmed = _currentRemoteDir.TrimEnd('/');
                int idx = trimmed.LastIndexOf('/');
                string parent = idx <= 0 ? "/" : trimmed.Substring(0, idx);
                await LoadRemoteDirectoryAsync(parent);
            };
            var btnRemRefresh = MakeToolBtn("⟳", p);
            btnRemRefresh.Width = 28;
            btnRemRefresh.Click += async (s, e) => await LoadRemoteDirectoryAsync(_currentRemoteDir, pushHistory: false);
            var btnNewDir = MakeToolBtn("+Dir", p);
            btnNewDir.Click += async (s, e) => await CreateRemoteDirectoryPromptAsync();
            var btnNewFile = MakeToolBtn("+File", p);
            btnNewFile.Click += async (s, e) => await CreateRemoteFilePromptAsync();
            var btnDownSel = MakeToolBtn("↓ Down", p);
            btnDownSel.Click += async (s, e) => await DownloadSelectedRemoteAsync();
            var btnDelSel = MakeToolBtn("Del", p);
            btnDelSel.Click += async (s, e) => await DeleteSelectedRemoteAsync();

            remoteBar.Controls.AddRange(new Control[]
            {
                new Label { Text = "Remote", AutoSize = true, Margin = new Padding(2, 5, 4, 0), ForeColor = p.TextSecondary },
                btnRemBack, btnRemUp, btnRemRefresh, btnNewDir, btnNewFile, btnDownSel, btnDelSel
            });

            _remotePathBox = new TextBox { Dock = DockStyle.Top, Text = _currentRemoteDir, BackColor = p.InputBg, ForeColor = p.TextPrimary };
            _remotePathBox.KeyDown += async (s, e) => { if (e.KeyCode == Keys.Enter) await LoadRemoteDirectoryAsync(_remotePathBox.Text.Trim()); };

            _remoteList = CreateFileListView(p, includePerms: true);
            _remoteList.AllowDrop = true;
            _remoteList.ItemDrag += (s, e) =>
            {
                var selected = _remoteList.SelectedItems
                    .Cast<ListViewItem>()
                    .Select(i => i.Tag as RemoteFileEntry)
                    .Where(x => x != null && x.Name != "..")
                    .Cast<RemoteFileEntry>()
                    .ToList();
                if (selected.Count > 0)
                {
                    DoDragDrop(new DataObject("SuperPuttyRemoteEntries", selected), DragDropEffects.Copy);
                }
            };
            _remoteList.DragEnter += (s, e) =>
            {
                if (e.Data != null && e.Data.GetDataPresent(DataFormats.FileDrop))
                {
                    e.Effect = DragDropEffects.Copy;
                }
            };
            _remoteList.DragDrop += async (s, e) =>
            {
                if (e.Data?.GetData(DataFormats.FileDrop) is string[] items)
                {
                    await UploadPathsAsync(items);
                }
            };
            _remoteList.DoubleClick += async (s, e) =>
            {
                if (_remoteList.SelectedItems.Count > 0 && _remoteList.SelectedItems[0].Tag is RemoteFileEntry entry)
                {
                    if (entry.IsDirectory) await LoadRemoteDirectoryAsync(entry.FullPath);
                    else await EditRemoteFileAsync(entry);
                }
            };

            var remoteCtx = new ContextMenuStrip();
            remoteCtx.Items.Add("Download to Local Folder", null, async (s, e) => await DownloadSelectedRemoteAsync());
            remoteCtx.Items.Add("Edit Locally & Auto-Upload", null, async (s, e) =>
            {
                if (GetSingleSelectedRemote() is RemoteFileEntry entry && !entry.IsDirectory) await EditRemoteFileAsync(entry);
            });
            remoteCtx.Items.Add(new ToolStripSeparator());
            remoteCtx.Items.Add("New Folder...", null, async (s, e) => await CreateRemoteDirectoryPromptAsync());
            remoteCtx.Items.Add("New Empty File...", null, async (s, e) => await CreateRemoteFilePromptAsync());
            remoteCtx.Items.Add("Rename...", null, async (s, e) => await RenameSelectedRemoteAsync());
            remoteCtx.Items.Add("Permissions (chmod)...", null, async (s, e) => await ChmodSelectedRemoteAsync());
            remoteCtx.Items.Add("Copy Remote Path", null, (s, e) =>
            {
                if (GetSingleSelectedRemote() is RemoteFileEntry entry)
                {
                    try { Clipboard.SetText(entry.FullPath); } catch { }
                    SetStatus($"Copied path: {entry.FullPath}");
                }
            });
            remoteCtx.Items.Add("Verify SHA-256", null, async (s, e) =>
            {
                if (GetSingleSelectedRemote() is RemoteFileEntry entry && !entry.IsDirectory) await VerifyRemoteFileSha256Async(entry);
            });
            remoteCtx.Items.Add(new ToolStripSeparator());
            remoteCtx.Items.Add("Delete...", null, async (s, e) => await DeleteSelectedRemoteAsync());
            _remoteList.ContextMenuStrip = remoteCtx;

            paneSplit.Panel2.Controls.Add(_remoteList);
            paneSplit.Panel2.Controls.Add(_remotePathBox);
            paneSplit.Panel2.Controls.Add(remoteBar);

            // ================= TRANSFER QUEUE =================
            var queueHeader = new FlowLayoutPanel
            {
                Dock = DockStyle.Top,
                Height = 28,
                WrapContents = false,
                BackColor = p.SurfaceAltBg,
                Padding = new Padding(4, 2, 4, 2)
            };
            var btnCancelJob = MakeToolBtn("Cancel", p);
            btnCancelJob.Click += (s, e) =>
            {
                if (_queueList.SelectedItems.Count > 0 && _queueList.SelectedItems[0].Tag is string id) _queue.CancelJob(id);
            };
            var btnRetryJob = MakeToolBtn("Retry", p);
            btnRetryJob.Click += (s, e) =>
            {
                if (_queueList.SelectedItems.Count > 0 && _queueList.SelectedItems[0].Tag is string id) _queue.RetryJob(id);
            };
            var btnClearDone = MakeToolBtn("Clear Done", p);
            btnClearDone.Click += (s, e) =>
            {
                _queue.ClearCompleted();
                RefreshQueueFromStore();
            };
            queueHeader.Controls.AddRange(new Control[]
            {
                new Label { Text = "Transfers", AutoSize = true, Margin = new Padding(2, 5, 8, 0), ForeColor = p.TextSecondary },
                btnCancelJob, btnRetryJob, btnClearDone
            });

            _queueList = new ListView
            {
                Dock = DockStyle.Fill,
                View = View.Details,
                FullRowSelect = true,
                BorderStyle = BorderStyle.None,
                BackColor = p.SurfaceBg,
                ForeColor = p.TextPrimary
            };
            _queueList.Columns.Add("Dir", 40);
            _queueList.Columns.Add("File", 160);
            _queueList.Columns.Add("Progress", 68);
            _queueList.Columns.Add("Speed", 84);
            _queueList.Columns.Add("ETA", 60);
            _queueList.Columns.Add("Status", 140);

            mainSplit.Panel1.Controls.Add(paneSplit);
            mainSplit.Panel2.Controls.Add(_queueList);
            mainSplit.Panel2.Controls.Add(queueHeader);

            _statusLabel = new Label
            {
                Dock = DockStyle.Bottom,
                Height = 22,
                Text = "SFTP ready (attach an SSH tab to browse).",
                BackColor = p.StatusBg,
                ForeColor = p.StatusText,
                TextAlign = ContentAlignment.MiddleLeft
            };

            this.Controls.Add(mainSplit);
            this.Controls.Add(_statusLabel);

            LoadLocalDirectory(_currentLocalDir);
        }

        public async Task AttachAsync(ISftpClientSession session, string initialRemoteDir = "/", string? initialLocalDir = null)
        {
            _sftp = session;
            _queue.AttachSession(session);
            if (!string.IsNullOrWhiteSpace(initialLocalDir) && Directory.Exists(initialLocalDir))
            {
                LoadLocalDirectory(initialLocalDir);
            }
            string dir = string.IsNullOrWhiteSpace(initialRemoteDir) ? "/" : initialRemoteDir;
            await LoadRemoteDirectoryAsync(dir, pushHistory: false);
        }

        public void Detach()
        {
            _sftp = null;
            _queue.AttachSession(null);
            _remoteList.Items.Clear();
            SetStatus("Disconnected.");
        }

        public void LoadLocalDirectory(string path)
        {
            if (string.IsNullOrWhiteSpace(path) || !Directory.Exists(path)) return;
            _currentLocalDir = path;
            _localPathBox.Text = path;

            _localList.BeginUpdate();
            _localList.Items.Clear();

            DirectoryInfo? parent = Directory.GetParent(path);
            if (parent != null)
            {
                _localList.Items.Add(new ListViewItem(new[] { "..", "<DIR>", string.Empty }) { Tag = parent.FullName });
            }

            try
            {
                foreach (string dir in Directory.EnumerateDirectories(path).OrderBy(x => x, StringComparer.OrdinalIgnoreCase))
                {
                    var di = new DirectoryInfo(dir);
                    _localList.Items.Add(new ListViewItem(new[] { di.Name, "<DIR>", di.LastWriteTime.ToString("yyyy-MM-dd HH:mm") }) { Tag = dir });
                }
                foreach (string file in Directory.EnumerateFiles(path).OrderBy(x => x, StringComparer.OrdinalIgnoreCase))
                {
                    var fi = new FileInfo(file);
                    _localList.Items.Add(new ListViewItem(new[] { fi.Name, SafeSftpPath.FormatBytes(fi.Length), fi.LastWriteTime.ToString("yyyy-MM-dd HH:mm") }) { Tag = file });
                }
            }
            catch (Exception ex)
            {
                SetStatus("Local dir error: " + ex.Message);
            }
            _localList.EndUpdate();
        }

        public async Task LoadRemoteDirectoryAsync(string remotePath, bool pushHistory = true)
        {
            if (_sftp == null || !_sftp.IsConnected) return;
            try
            {
                var entries = await _sftp.ListDirectoryAsync(remotePath);
                if (pushHistory && !string.Equals(_currentRemoteDir, remotePath, StringComparison.Ordinal))
                {
                    _remoteBackHistory.Push(_currentRemoteDir);
                }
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

        private void PopulateRemoteList(string remotePath, IReadOnlyList<RemoteFileEntry> entries)
        {
            _remotePathBox.Text = remotePath;
            _remoteList.BeginUpdate();
            _remoteList.Items.Clear();
            foreach (RemoteFileEntry entry in entries)
            {
                string size = entry.IsDirectory ? "<DIR>" : SafeSftpPath.FormatBytes(entry.SizeBytes);
                string perms = entry.PermissionsMode.HasValue ? SftpPermissions.ToOctal(entry.PermissionsMode.Value) : string.Empty;
                string modified = entry.LastModifiedUtc.LocalDateTime.ToString("yyyy-MM-dd HH:mm");
                _remoteList.Items.Add(new ListViewItem(new[] { entry.Name, size, modified, perms }) { Tag = entry });
            }
            _remoteList.EndUpdate();
            SetStatus($"Listed {entries.Count} items in {remotePath}");
        }

        private async Task UploadSelectedLocalAsync()
        {
            var paths = _localList.SelectedItems
                .Cast<ListViewItem>()
                .Select(i => i.Tag as string)
                .Where(p => !string.IsNullOrEmpty(p) && (File.Exists(p) || Directory.Exists(p)))
                .Cast<string>()
                .ToArray();
            if (paths.Length > 0) await UploadPathsAsync(paths);
        }

        private async Task UploadPathsAsync(IEnumerable<string> localPaths)
        {
            if (_sftp == null || !_sftp.IsConnected) return;
            _batchConflictPolicy = null;

            foreach (string path in localPaths)
            {
                if (Directory.Exists(path))
                {
                    await EnqueueDirectoryUploadAsync(path, SafeSftpPath.CombineRemote(_currentRemoteDir, Path.GetFileName(path)));
                }
                else if (File.Exists(path))
                {
                    await EnqueueFileUploadWithConflictCheckAsync(path, SafeSftpPath.CombineRemote(_currentRemoteDir, Path.GetFileName(path)));
                }
            }
            await LoadRemoteDirectoryAsync(_currentRemoteDir, pushHistory: false);
        }

        private async Task EnqueueDirectoryUploadAsync(string localDir, string remoteDir)
        {
            if (_sftp == null) return;
            if (!await _sftp.ExistsAsync(remoteDir))
            {
                await _sftp.CreateDirectoryAsync(remoteDir);
            }
            foreach (string subDir in Directory.EnumerateDirectories(localDir))
            {
                await EnqueueDirectoryUploadAsync(subDir, SafeSftpPath.CombineRemote(remoteDir, Path.GetFileName(subDir)));
            }
            foreach (string file in Directory.EnumerateFiles(localDir))
            {
                await EnqueueFileUploadWithConflictCheckAsync(file, SafeSftpPath.CombineRemote(remoteDir, Path.GetFileName(file)));
            }
        }

        private async Task EnqueueFileUploadWithConflictCheckAsync(string localFile, string remoteTarget)
        {
            if (_sftp == null) return;
            RemoteFileEntry? existing = await _sftp.GetEntryAsync(remoteTarget);
            if (existing != null)
            {
                OverwritePolicy decision = ResolveConflict(Path.GetFileName(localFile), new FileInfo(localFile).Length, existing.SizeBytes);
                if (decision == OverwritePolicy.Skip) return;
                if (decision == OverwritePolicy.Rename)
                {
                    remoteTarget = remoteTarget + "." + DateTime.Now.ToString("yyyyMMddHHmmss");
                }
            }
            _queue.EnqueueUpload(localFile, remoteTarget);
        }

        private async Task DownloadSelectedRemoteAsync()
        {
            var entries = _remoteList.SelectedItems
                .Cast<ListViewItem>()
                .Select(i => i.Tag as RemoteFileEntry)
                .Where(e => e != null && e.Name != "..")
                .Cast<RemoteFileEntry>()
                .ToList();
            if (entries.Count > 0) await DownloadEntriesAsync(entries);
        }

        private async Task DownloadEntriesAsync(IEnumerable<RemoteFileEntry> entries)
        {
            if (_sftp == null || !_sftp.IsConnected) return;
            _batchConflictPolicy = null;

            foreach (RemoteFileEntry entry in entries)
            {
                string safeLocal = SafeSftpPath.ResolveSafeLocalChildPath(_currentLocalDir, entry.Name);
                if (entry.IsDirectory)
                {
                    await EnqueueDirectoryDownloadAsync(entry.FullPath, safeLocal);
                }
                else
                {
                    await EnqueueFileDownloadWithConflictCheckAsync(entry, safeLocal);
                }
            }
        }

        private async Task EnqueueDirectoryDownloadAsync(string remoteDir, string localDir)
        {
            if (_sftp == null) return;
            Directory.CreateDirectory(localDir);
            IReadOnlyList<RemoteFileEntry> children = await _sftp.ListDirectoryAsync(remoteDir);
            foreach (RemoteFileEntry child in children)
            {
                if (child.Name == "." || child.Name == "..") continue;
                string safeTarget = SafeSftpPath.ResolveSafeLocalChildPath(localDir, child.Name);
                if (child.IsDirectory) await EnqueueDirectoryDownloadAsync(child.FullPath, safeTarget);
                else await EnqueueFileDownloadWithConflictCheckAsync(child, safeTarget);
            }
        }

        private Task EnqueueFileDownloadWithConflictCheckAsync(RemoteFileEntry entry, string localTarget)
        {
            if (File.Exists(localTarget))
            {
                OverwritePolicy decision = ResolveConflict(entry.Name, entry.SizeBytes, new FileInfo(localTarget).Length);
                if (decision == OverwritePolicy.Skip) return Task.CompletedTask;
                if (decision == OverwritePolicy.Rename)
                {
                    string dir = Path.GetDirectoryName(localTarget) ?? _currentLocalDir;
                    string baseName = Path.GetFileNameWithoutExtension(localTarget);
                    string ext = Path.GetExtension(localTarget);
                    localTarget = Path.Combine(dir, $"{baseName}_{DateTime.Now:yyyyMMddHHmmss}{ext}");
                }
            }
            _queue.EnqueueDownload(entry.FullPath, localTarget, entry.SizeBytes);
            return Task.CompletedTask;
        }

        private OverwritePolicy ResolveConflict(string fileName, long sourceBytes, long targetBytes)
        {
            if (_batchConflictPolicy.HasValue) return _batchConflictPolicy.Value;
            using var dlg = new dlgTransferConflict(fileName, sourceBytes, targetBytes);
            if (dlg.ShowDialog(this) != DialogResult.OK) return OverwritePolicy.Skip;
            if (dlg.ApplyToAll) _batchConflictPolicy = dlg.Policy;
            return dlg.Policy;
        }

        private async Task CreateRemoteDirectoryPromptAsync()
        {
            if (_sftp == null || !_sftp.IsConnected) return;
            string? name = PromptInput("New Remote Folder", "Folder name:", "new-folder");
            if (string.IsNullOrWhiteSpace(name)) return;
            await _sftp.CreateDirectoryAsync(SafeSftpPath.CombineRemote(_currentRemoteDir, name));
            await LoadRemoteDirectoryAsync(_currentRemoteDir, pushHistory: false);
        }

        private async Task CreateRemoteFilePromptAsync()
        {
            if (_sftp == null || !_sftp.IsConnected) return;
            string? name = PromptInput("New Remote File", "File name:", "new-file.txt");
            if (string.IsNullOrWhiteSpace(name)) return;
            await _sftp.CreateEmptyFileAsync(SafeSftpPath.CombineRemote(_currentRemoteDir, name));
            await LoadRemoteDirectoryAsync(_currentRemoteDir, pushHistory: false);
        }

        private async Task RenameSelectedRemoteAsync()
        {
            if (_sftp == null || GetSingleSelectedRemote() is not RemoteFileEntry entry || entry.Name == "..") return;
            string? newName = PromptInput("Rename Remote Item", "New name:", entry.Name);
            if (string.IsNullOrWhiteSpace(newName) || newName == entry.Name) return;
            string parentDir = entry.FullPath.TrimEnd('/');
            int slash = parentDir.LastIndexOf('/');
            string newPath = SafeSftpPath.CombineRemote(slash <= 0 ? "/" : parentDir.Substring(0, slash), newName);
            await _sftp.RenameAsync(entry.FullPath, newPath);
            await LoadRemoteDirectoryAsync(_currentRemoteDir, pushHistory: false);
        }

        private async Task ChmodSelectedRemoteAsync()
        {
            if (_sftp == null || GetSingleSelectedRemote() is not RemoteFileEntry entry || entry.Name == "..") return;
            using var dlg = new dlgChmod(entry.Name, entry.PermissionsMode ?? (entry.IsDirectory ? 0x1ED : 0x1A4), entry.IsDirectory);
            if (dlg.ShowDialog(this) != DialogResult.OK) return;
            await _sftp.SetPermissionsAsync(entry.FullPath, dlg.Mode, dlg.Recursive);
            SetStatus($"chmod {SftpPermissions.ToOctal(dlg.Mode)} applied to {entry.Name}");
            await LoadRemoteDirectoryAsync(_currentRemoteDir, pushHistory: false);
        }

        private async Task DeleteSelectedRemoteAsync()
        {
            if (_sftp == null) return;
            var selected = _remoteList.SelectedItems
                .Cast<ListViewItem>()
                .Select(i => i.Tag as RemoteFileEntry)
                .Where(e => e != null && e.Name != "..")
                .Cast<RemoteFileEntry>()
                .ToList();
            if (selected.Count == 0) return;

            string msg = selected.Count == 1
                ? $"Delete '{selected[0].Name}'" + (selected[0].IsDirectory ? " and ALL contents?" : "?")
                : $"Delete {selected.Count} selected remote items?";
            if (MessageBox.Show(this, msg, "Confirm SFTP Delete", MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2) != DialogResult.Yes)
                return;

            foreach (RemoteFileEntry entry in selected)
            {
                await _sftp.DeleteAsync(entry.FullPath, entry.IsDirectory);
            }
            await LoadRemoteDirectoryAsync(_currentRemoteDir, pushHistory: false);
        }

        private async Task VerifyRemoteFileSha256Async(RemoteFileEntry entry)
        {
            if (_sftp == null) return;
            string tmp = Path.GetTempFileName();
            try
            {
                SetStatus($"Computing SHA-256 for {entry.Name}...");
                await _sftp.DownloadFileAsync(entry.FullPath, tmp);
                string hex = await SuperPutty.Core.Sftp.IntegrityVerifier.ComputeSha256HexAsync(tmp);
                try { Clipboard.SetText(hex); } catch { }
                MessageBox.Show(this, $"SHA-256 (copied to clipboard):\n\n{hex}", $"SHA-256 — {entry.Name}",
                    MessageBoxButtons.OK, MessageBoxIcon.Information);
                SetStatus($"SHA-256 verified for {entry.Name}");
            }
            finally
            {
                if (File.Exists(tmp)) File.Delete(tmp);
            }
        }

        private async Task EditRemoteFileAsync(RemoteFileEntry entry)
        {
            if (_sftp == null) return;
            string editDir = Path.Combine(Path.GetTempPath(), "SuperPuttyProSftpEdit", Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(editDir);
            string localTemp = SafeSftpPath.ResolveSafeLocalChildPath(editDir, entry.Name);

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
                    if (_sftp != null && _sftp.IsConnected && File.Exists(localTemp))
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

        private void UpdateQueueRow(TransferJobSnapshot job)
        {
            if (IsDisposed) return;
            if (InvokeRequired)
            {
                BeginInvoke(new Action<TransferJobSnapshot>(UpdateQueueRow), job);
                return;
            }

            string dirGlyph = job.Direction == TransferDirection.Upload ? "↑" : "↓";
            string fileName = Path.GetFileName(job.Direction == TransferDirection.Upload ? job.LocalPath : job.RemotePath);
            string pct = $"{job.ProgressFraction * 100:0}%";
            string speed = job.BytesPerSecond > 0 ? SafeSftpPath.FormatBytes((long)job.BytesPerSecond) + "/s" : "-";
            string eta = job.EstimatedRemaining.HasValue ? job.EstimatedRemaining.Value.ToString(@"mm\:ss") : "-";
            string status = job.State == TransferState.Completed && job.VerifiedSha256
                ? "Completed (SHA-256 ✓)"
                : (job.State == TransferState.Failed ? $"Failed: {job.ErrorMessage}" : job.State.ToString());

            ListViewItem? row = _queueList.Items.Cast<ListViewItem>().FirstOrDefault(i => i.Tag as string == job.Id);
            if (row == null)
            {
                row = new ListViewItem(new[] { dirGlyph, fileName, pct, speed, eta, status }) { Tag = job.Id };
                _queueList.Items.Insert(0, row);
            }
            else
            {
                row.SubItems[2].Text = pct;
                row.SubItems[3].Text = speed;
                row.SubItems[4].Text = eta;
                row.SubItems[5].Text = status;
            }

            if (job.State == TransferState.Completed)
            {
                if (job.Direction == TransferDirection.Download) LoadLocalDirectory(_currentLocalDir);
                else _ = LoadRemoteDirectoryAsync(_currentRemoteDir, pushHistory: false);
            }
        }

        private void RefreshQueueFromStore()
        {
            _queueList.Items.Clear();
            foreach (var job in _queue.GetSnapshots())
            {
                UpdateQueueRow(job);
            }
        }

        private RemoteFileEntry? GetSingleSelectedRemote() =>
            _remoteList.SelectedItems.Count > 0 ? _remoteList.SelectedItems[0].Tag as RemoteFileEntry : null;

        private string? PromptInput(string title, string label, string defaultValue)
        {
            using var dlg = new Form
            {
                Text = title,
                FormBorderStyle = FormBorderStyle.FixedDialog,
                StartPosition = FormStartPosition.CenterParent,
                MaximizeBox = false,
                MinimizeBox = false,
                ClientSize = new Size(340, 122)
            };
            var lbl = new Label { Text = label, Location = new Point(14, 14), AutoSize = true };
            var tb = new TextBox { Text = defaultValue, Location = new Point(14, 36), Size = new Size(310, 24) };
            var ok = new Button { Text = "OK", Tag = "primary", DialogResult = DialogResult.OK, Location = new Point(156, 76), Size = new Size(80, 28) };
            var cancel = new Button { Text = "Cancel", DialogResult = DialogResult.Cancel, Location = new Point(244, 76), Size = new Size(80, 28) };
            dlg.Controls.AddRange(new Control[] { lbl, tb, ok, cancel });
            dlg.AcceptButton = ok;
            dlg.CancelButton = cancel;
            ModernTheme.ApplyTheme(dlg);
            return dlg.ShowDialog(this) == DialogResult.OK ? tb.Text.Trim() : null;
        }

        private void SetStatus(string text)
        {
            if (IsDisposed) return;
            if (InvokeRequired) BeginInvoke(new Action<string>(SetStatus), text);
            else _statusLabel.Text = text;
        }

        private static Button MakeToolBtn(string text, ModernPalette p)
        {
            var b = new Button
            {
                Text = text,
                AutoSize = true,
                MinimumSize = new Size(36, 24),
                FlatStyle = FlatStyle.Flat,
                BackColor = p.SurfaceBg,
                ForeColor = p.TextPrimary,
                Margin = new Padding(2, 0, 2, 0)
            };
            b.FlatAppearance.BorderColor = p.Border;
            return b;
        }

        private static ListView CreateFileListView(ModernPalette p, bool includePerms)
        {
            var lv = new ListView
            {
                Dock = DockStyle.Fill,
                View = View.Details,
                FullRowSelect = true,
                MultiSelect = true,
                BorderStyle = BorderStyle.None,
                BackColor = p.SurfaceBg,
                ForeColor = p.TextPrimary
            };
            lv.Columns.Add("Name", 200);
            lv.Columns.Add("Size", 82);
            lv.Columns.Add("Modified", 118);
            if (includePerms) lv.Columns.Add("Mode", 52);
            return lv;
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                _editWatcher?.Dispose();
                _queue.Dispose();
            }
            base.Dispose(disposing);
        }
    }
}
