#nullable enable
/*
 * Copyright (c) 2009 - 2023 Jim Radford https://www.jimradford.com/
 * Copyright (c) 2026 Bipul Jaishwal (SuperPutty Pro)
 * Licensed under the MIT License (see License.txt).
 */

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Forms;
using Renci.SshNet.Common;
using SuperPutty.Core.Abstractions;
using SuperPutty.Core.Sftp;
using SuperPutty.Utils;
using SuperPutty.Windows.Sftp;

namespace SuperPutty.Gui
{
    /// <summary>
    /// Modern FileZilla-style dual-pane SFTP browser with home-directory auto-navigation,
    /// crisp folder/file icons, bidirectional drag-and-drop with visual highlight,
    /// graphical transfer queue (progress bar, speed, ETA, cancel, retry),
    /// chmod editor, conflict resolution, remote edit-and-save, SHA-256 verification,
    /// and complete error handling (never throws unhandled async exceptions).
    /// </summary>
    public sealed class SftpSidePanel : UserControl
    {
        private readonly SplitContainer _mainSplit;
        private readonly SplitContainer _paneSplit;
        private readonly Panel _localPaneHost;
        private readonly Panel _remotePaneHost;
        private readonly ListView _localList;
        private readonly ListView _remoteList;
        private readonly TextBox _localPathBox;
        private readonly TextBox _remotePathBox;
        private readonly ListView _queueList;
        private readonly Label _queueTitleLabel;
        private readonly Label _statusLabel;
        private readonly Panel _statusBar;
        private readonly ImageList _icons;
        private readonly ToolTip _toolTip;
        private readonly SftpTransferQueue _queue;
        private readonly Dictionary<string, TransferJobSnapshot> _jobCache = new Dictionary<string, TransferJobSnapshot>(StringComparer.Ordinal);
        private readonly HashSet<string> _auditedJobIds = new HashSet<string>(StringComparer.Ordinal);
        private readonly Stack<string> _remoteBackHistory = new Stack<string>();
        private ISftpClientSession? _sftp;
        private string _auditServerKey = string.Empty;
        private string _auditServerName = "SFTP";
        private string _auditEnv = string.Empty;
        private string _auditRemoteUser = string.Empty;
        private string _currentLocalDir;
        private string _currentRemoteDir = "/";
        private string _remoteHomeDir = "/";
        private bool _splitInitialized;
        private FileSystemWatcher? _editWatcher;
        private OverwritePolicy? _batchConflictPolicy;

        private const int IconParent = 0;
        private const int IconFolder = 1;
        private const int IconFile = 2;

        public SftpSidePanel()
        {
            ModernPalette p = ModernTheme.Palette;
            _currentLocalDir = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            _queue = new SftpTransferQueue(maxConcurrency: 2);
            _queue.JobUpdated += (s, job) => UpdateQueueRow(job);
            _toolTip = new ToolTip();
            _icons = BuildFileIcons(p);

            this.BackColor = p.SurfaceBg;
            this.ForeColor = p.TextPrimary;
            this.Font = new Font("Segoe UI", 8.75F);
            this.MinimumSize = new Size(320, 320);

            _mainSplit = new SplitContainer
            {
                Dock = DockStyle.Fill,
                Orientation = Orientation.Horizontal,
                SplitterWidth = 5,
                BackColor = p.BorderSoft,
                Panel1MinSize = 160,
                Panel2MinSize = 95
            };

            _paneSplit = new SplitContainer
            {
                Dock = DockStyle.Fill,
                Orientation = Orientation.Horizontal,
                SplitterWidth = 5,
                BackColor = p.BorderSoft,
                Panel1MinSize = 75,
                Panel2MinSize = 75
            };

            // ================= LOCAL PANE =================
            _localPaneHost = new Panel { Dock = DockStyle.Fill, Padding = new Padding(1), BackColor = p.BorderSoft };
            var localInner = new Panel { Dock = DockStyle.Fill, BackColor = p.SurfaceBg };

            var localBar = MakePaneHeader(p);
            var btnLocalHome = MakeToolBtn("⌂ Home", "Go to Windows user home folder", p);
            btnLocalHome.Click += (s, e) => LoadLocalDirectory(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile));
            var btnLocalUp = MakeToolBtn("↑ Up", "Parent local folder", p);
            btnLocalUp.Click += (s, e) =>
            {
                var parent = Directory.GetParent(_currentLocalDir);
                if (parent != null) LoadLocalDirectory(parent.FullName);
            };
            var btnLocalRefresh = MakeToolBtn("⟳ Refresh", "Refresh local folder (F5)", p);
            btnLocalRefresh.Click += (s, e) => LoadLocalDirectory(_currentLocalDir);
            var btnUploadSel = MakeAccentToolBtn("↑ Upload", "Upload selected files/folders to remote", p);
            btnUploadSel.Click += async (s, e) => await RunSafeAsync("Upload", UploadSelectedLocalAsync);

            localBar.Controls.AddRange(new Control[]
            {
                MakeSectionLabel("LOCAL", p),
                btnLocalHome, btnLocalUp, btnLocalRefresh, btnUploadSel
            });

            _localPathBox = MakePathBox(_currentLocalDir, p);
            _localPathBox.KeyDown += (s, e) =>
            {
                if (e.KeyCode == Keys.Enter)
                {
                    e.SuppressKeyPress = true;
                    string candidate = _localPathBox.Text.Trim();
                    if (Directory.Exists(candidate)) LoadLocalDirectory(candidate);
                    else SetStatus($"Local folder not found: {candidate}", isError: true);
                }
            };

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
                    _localPaneHost.BackColor = ModernTheme.Palette.Accent;
                }
            };
            _localList.DragLeave += (s, e) => _localPaneHost.BackColor = ModernTheme.Palette.BorderSoft;
            _localList.DragDrop += async (s, e) =>
            {
                _localPaneHost.BackColor = ModernTheme.Palette.BorderSoft;
                if (e.Data?.GetData("SuperPuttyRemoteEntries") is List<RemoteFileEntry> entries)
                {
                    await RunSafeAsync("Download", () => DownloadEntriesAsync(entries));
                }
            };
            _localList.DoubleClick += (s, e) =>
            {
                if (_localList.SelectedItems.Count > 0 && _localList.SelectedItems[0].Tag is string path && Directory.Exists(path))
                {
                    LoadLocalDirectory(path);
                }
            };
            _localList.KeyDown += async (s, e) =>
            {
                if (e.KeyCode == Keys.F5) LoadLocalDirectory(_currentLocalDir);
                else if (e.KeyCode == Keys.Back)
                {
                    var parent = Directory.GetParent(_currentLocalDir);
                    if (parent != null) LoadLocalDirectory(parent.FullName);
                }
                else if (e.KeyCode == Keys.Enter && _localList.SelectedItems.Count > 0 && _localList.SelectedItems[0].Tag is string path)
                {
                    if (Directory.Exists(path)) LoadLocalDirectory(path);
                    else if (File.Exists(path)) await RunSafeAsync("Upload", () => UploadPathsAsync(new[] { path }));
                }
            };
            _localList.Resize += (s, e) => ResizeFileColumns(_localList, includePerms: false);

            var localCtx = new ContextMenuStrip();
            localCtx.Items.Add("Upload Selected to Remote", null, async (s, e) => await RunSafeAsync("Upload", UploadSelectedLocalAsync));
            localCtx.Items.Add("Open in Explorer", null, (s, e) =>
            {
                try { Process.Start(new ProcessStartInfo(_currentLocalDir) { UseShellExecute = true }); }
                catch (Exception ex) { SetStatus("Could not open Explorer: " + ex.Message, isError: true); }
            });
            localCtx.Items.Add(new ToolStripSeparator());
            localCtx.Items.Add("Refresh Local", null, (s, e) => LoadLocalDirectory(_currentLocalDir));
            _localList.ContextMenuStrip = localCtx;

            localInner.Controls.Add(_localList);
            localInner.Controls.Add(_localPathBox);
            localInner.Controls.Add(localBar);
            _localPaneHost.Controls.Add(localInner);

            // ================= REMOTE PANE =================
            _remotePaneHost = new Panel { Dock = DockStyle.Fill, Padding = new Padding(1), BackColor = p.BorderSoft };
            var remoteInner = new Panel { Dock = DockStyle.Fill, BackColor = p.SurfaceBg };

            var remoteBar = MakePaneHeader(p);
            var btnRemBack = MakeToolBtn("← Back", "Back in remote history", p);
            btnRemBack.Click += async (s, e) =>
            {
                if (_remoteBackHistory.Count > 0)
                {
                    string prev = _remoteBackHistory.Pop();
                    await LoadRemoteDirectoryAsync(prev, pushHistory: false);
                }
            };
            var btnRemHome = MakeToolBtn("⌂ Home", "Go to remote home directory", p);
            btnRemHome.Click += async (s, e) => await LoadRemoteDirectoryAsync(_remoteHomeDir);
            var btnRemUp = MakeToolBtn("↑ Up", "Parent remote folder", p);
            btnRemUp.Click += async (s, e) =>
            {
                string trimmed = _currentRemoteDir.TrimEnd('/');
                int idx = trimmed.LastIndexOf('/');
                string parent = idx <= 0 ? "/" : trimmed.Substring(0, idx);
                await LoadRemoteDirectoryAsync(parent);
            };
            var btnRemRefresh = MakeToolBtn("⟳ Refresh", "Refresh remote folder (F5)", p);
            btnRemRefresh.Click += async (s, e) => await LoadRemoteDirectoryAsync(_currentRemoteDir, pushHistory: false);
            var btnNewDir = MakeToolBtn("+ Folder", "Create new remote folder", p);
            btnNewDir.Click += async (s, e) => await RunSafeAsync("Create folder", CreateRemoteDirectoryPromptAsync);
            var btnNewFile = MakeToolBtn("+ File", "Create new empty remote file", p);
            btnNewFile.Click += async (s, e) => await RunSafeAsync("Create file", CreateRemoteFilePromptAsync);
            var btnDownSel = MakeAccentToolBtn("↓ Download", "Download selected remote items", p);
            btnDownSel.Click += async (s, e) => await RunSafeAsync("Download", DownloadSelectedRemoteAsync);
            var btnDelSel = MakeDangerToolBtn("Delete", "Delete selected remote items (Del)", p);
            btnDelSel.Click += async (s, e) => await RunSafeAsync("Delete", DeleteSelectedRemoteAsync);

            remoteBar.Controls.AddRange(new Control[]
            {
                MakeSectionLabel("REMOTE", p),
                btnRemBack, btnRemHome, btnRemUp, btnRemRefresh, btnNewDir, btnNewFile, btnDownSel, btnDelSel
            });

            _remotePathBox = MakePathBox(_currentRemoteDir, p);
            _remotePathBox.KeyDown += async (s, e) =>
            {
                if (e.KeyCode == Keys.Enter)
                {
                    e.SuppressKeyPress = true;
                    string target = _remotePathBox.Text.Trim();
                    if (!string.IsNullOrEmpty(target))
                        await LoadRemoteDirectoryAsync(target);
                }
            };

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
                    _remotePaneHost.BackColor = ModernTheme.Palette.Accent;
                }
            };
            _remoteList.DragLeave += (s, e) => _remotePaneHost.BackColor = ModernTheme.Palette.BorderSoft;
            _remoteList.DragDrop += async (s, e) =>
            {
                _remotePaneHost.BackColor = ModernTheme.Palette.BorderSoft;
                if (_sftp == null || !_sftp.IsConnected)
                {
                    SetStatus("Connect SFTP first before uploading files.", isError: true);
                    return;
                }
                if (e.Data?.GetData(DataFormats.FileDrop) is string[] items)
                {
                    await RunSafeAsync("Upload", () => UploadPathsAsync(items));
                }
            };
            _remoteList.DoubleClick += async (s, e) =>
            {
                if (_remoteList.SelectedItems.Count > 0 && _remoteList.SelectedItems[0].Tag is RemoteFileEntry entry)
                {
                    if (entry.IsDirectory) await LoadRemoteDirectoryAsync(entry.FullPath);
                    else await RunSafeAsync("Edit remote file", () => EditRemoteFileAsync(entry));
                }
            };
            _remoteList.KeyDown += async (s, e) =>
            {
                if (e.KeyCode == Keys.F5) await LoadRemoteDirectoryAsync(_currentRemoteDir, pushHistory: false);
                else if (e.KeyCode == Keys.Delete) await RunSafeAsync("Delete", DeleteSelectedRemoteAsync);
                else if (e.KeyCode == Keys.F2) await RunSafeAsync("Rename", RenameSelectedRemoteAsync);
                else if (e.KeyCode == Keys.Back)
                {
                    string trimmed = _currentRemoteDir.TrimEnd('/');
                    int idx = trimmed.LastIndexOf('/');
                    await LoadRemoteDirectoryAsync(idx <= 0 ? "/" : trimmed.Substring(0, idx));
                }
            };
            _remoteList.Resize += (s, e) => ResizeFileColumns(_remoteList, includePerms: true);

            var remoteCtx = new ContextMenuStrip();
            remoteCtx.Items.Add("Download to Local Folder", null, async (s, e) => await RunSafeAsync("Download", DownloadSelectedRemoteAsync));
            remoteCtx.Items.Add("Edit Locally & Auto-Upload", null, async (s, e) =>
            {
                if (GetSingleSelectedRemote() is RemoteFileEntry entry && !entry.IsDirectory)
                    await RunSafeAsync("Edit remote file", () => EditRemoteFileAsync(entry));
            });
            remoteCtx.Items.Add(new ToolStripSeparator());
            remoteCtx.Items.Add("New Folder...", null, async (s, e) => await RunSafeAsync("Create folder", CreateRemoteDirectoryPromptAsync));
            remoteCtx.Items.Add("New Empty File...", null, async (s, e) => await RunSafeAsync("Create file", CreateRemoteFilePromptAsync));
            remoteCtx.Items.Add("Rename... (F2)", null, async (s, e) => await RunSafeAsync("Rename", RenameSelectedRemoteAsync));
            remoteCtx.Items.Add("Permissions (chmod)...", null, async (s, e) => await RunSafeAsync("chmod", ChmodSelectedRemoteAsync));
            remoteCtx.Items.Add("Copy Remote Path", null, (s, e) =>
            {
                if (GetSingleSelectedRemote() is RemoteFileEntry entry)
                {
                    try { Clipboard.SetText(entry.FullPath); SetStatus($"Copied path: {entry.FullPath}"); }
                    catch (Exception ex) { SetStatus("Clipboard error: " + ex.Message, isError: true); }
                }
            });
            remoteCtx.Items.Add("Verify SHA-256", null, async (s, e) =>
            {
                if (GetSingleSelectedRemote() is RemoteFileEntry entry && !entry.IsDirectory)
                    await RunSafeAsync("SHA-256 verification", () => VerifyRemoteFileSha256Async(entry));
            });
            remoteCtx.Items.Add(new ToolStripSeparator());
            remoteCtx.Items.Add("Delete... (Del)", null, async (s, e) => await RunSafeAsync("Delete", DeleteSelectedRemoteAsync));
            _remoteList.ContextMenuStrip = remoteCtx;

            remoteInner.Controls.Add(_remoteList);
            remoteInner.Controls.Add(_remotePathBox);
            remoteInner.Controls.Add(remoteBar);
            _remotePaneHost.Controls.Add(remoteInner);

            // ================= TRANSFER QUEUE =================
            var queueHeader = MakePaneHeader(p);
            _queueTitleLabel = MakeSectionLabel("TRANSFERS", p);
            var btnCancelJob = MakeToolBtn("Cancel", "Cancel selected transfer", p);
            btnCancelJob.Click += (s, e) =>
            {
                if (_queueList.SelectedItems.Count > 0 && _queueList.SelectedItems[0].Tag is string id) _queue.CancelJob(id);
            };
            var btnRetryJob = MakeToolBtn("Retry", "Retry selected failed/cancelled transfer", p);
            btnRetryJob.Click += (s, e) =>
            {
                if (_queueList.SelectedItems.Count > 0 && _queueList.SelectedItems[0].Tag is string id) _queue.RetryJob(id);
            };
            var btnClearDone = MakeToolBtn("Clear Done", "Remove completed transfers from queue", p);
            btnClearDone.Click += (s, e) =>
            {
                _queue.ClearCompleted();
                RefreshQueueFromStore();
            };
            queueHeader.Controls.AddRange(new Control[] { _queueTitleLabel, btnCancelJob, btnRetryJob, btnClearDone });

            _queueList = new ListView
            {
                Dock = DockStyle.Fill,
                View = View.Details,
                FullRowSelect = true,
                BorderStyle = BorderStyle.None,
                OwnerDraw = true,
                BackColor = p.SurfaceBg,
                ForeColor = p.TextPrimary,
                HeaderStyle = ColumnHeaderStyle.Nonclickable
            };
            _queueList.Columns.Add("Dir", 34);
            _queueList.Columns.Add("File", 140);
            _queueList.Columns.Add("Progress", 86);
            _queueList.Columns.Add("Speed", 76);
            _queueList.Columns.Add("ETA", 52);
            _queueList.Columns.Add("Status", 120);
            _queueList.DrawColumnHeader += OnQueueDrawColumnHeader;
            _queueList.DrawItem += (s, e) => { };
            _queueList.DrawSubItem += OnQueueDrawSubItem;
            _queueList.Resize += (s, e) => ResizeQueueColumns();
            EnableDoubleBuffering(_queueList);

            _paneSplit.Panel1.Controls.Add(_localPaneHost);
            _paneSplit.Panel2.Controls.Add(_remotePaneHost);
            _mainSplit.Panel1.Controls.Add(_paneSplit);
            _mainSplit.Panel2.Controls.Add(_queueList);
            _mainSplit.Panel2.Controls.Add(queueHeader);

            _statusBar = new Panel { Dock = DockStyle.Bottom, Height = 24, BackColor = p.StatusBg, Padding = new Padding(8, 0, 8, 0) };
            _statusLabel = new Label
            {
                Dock = DockStyle.Fill,
                Text = "Ready — connect above to browse remote files.",
                ForeColor = p.StatusText,
                TextAlign = ContentAlignment.MiddleLeft,
                AutoEllipsis = true
            };
            _statusBar.Controls.Add(_statusLabel);

            this.Controls.Add(_mainSplit);
            this.Controls.Add(_statusBar);

            this.Resize += (s, e) => ApplyResponsiveLayout();
            this.HandleCreated += (s, e) =>
            {
                ApplyResponsiveLayout();
                ResizeFileColumns(_localList, includePerms: false);
                ResizeFileColumns(_remoteList, includePerms: true);
                ResizeQueueColumns();
            };

            LoadLocalDirectory(_currentLocalDir);
        }

        private void ApplyResponsiveLayout()
        {
            if (this.Height < 280 || this.Width < 320) return;
            try
            {
                // Side-by-side FileZilla layout when opened as a wide Document tab; stacked when narrow.
                Orientation desired = this.Width >= 760 ? Orientation.Vertical : Orientation.Horizontal;
                bool orientationChanged = _paneSplit.Orientation != desired;

                if (!_splitInitialized || orientationChanged)
                {
                    this.SuspendLayout();
                    int mainRatio = desired == Orientation.Vertical ? (int)(this.Height * 0.72) : (int)(this.Height * 0.74);
                    int mainDist = Math.Clamp(mainRatio, _mainSplit.Panel1MinSize, Math.Max(_mainSplit.Panel1MinSize, this.Height - _mainSplit.Panel2MinSize - _mainSplit.SplitterWidth));
                    _mainSplit.SplitterDistance = mainDist;

                    if (orientationChanged)
                    {
                        _paneSplit.Orientation = desired;
                    }

                    if (desired == Orientation.Vertical)
                    {
                        int half = Math.Clamp(_paneSplit.Width / 2, _paneSplit.Panel1MinSize, Math.Max(_paneSplit.Panel1MinSize, _paneSplit.Width - _paneSplit.Panel2MinSize - _paneSplit.SplitterWidth));
                        _paneSplit.SplitterDistance = half;
                    }
                    else
                    {
                        int half = Math.Clamp((int)(mainDist * 0.48), _paneSplit.Panel1MinSize, Math.Max(_paneSplit.Panel1MinSize, mainDist - _paneSplit.Panel2MinSize - _paneSplit.SplitterWidth));
                        _paneSplit.SplitterDistance = half;
                    }

                    _splitInitialized = true;
                    this.ResumeLayout(true);
                }
            }
            catch
            {
                // Ignore transient layout heights before docking completes.
            }
        }

        public void SetAuditContext(string? serverKey, string? serverName, string? environment, string? remoteUser)
        {
            _auditServerKey = serverKey ?? string.Empty;
            _auditServerName = !string.IsNullOrWhiteSpace(serverName) ? serverName : (_auditServerKey.Length > 0 ? _auditServerKey : "SFTP");
            _auditEnv = environment ?? string.Empty;
            _auditRemoteUser = remoteUser ?? string.Empty;
        }

        public async Task AttachAsync(ISftpClientSession session, string? initialRemoteDir = null, string? initialLocalDir = null)
        {
            _sftp = session;
            _queue.AttachSession(session);
            if (!string.IsNullOrWhiteSpace(initialLocalDir) && Directory.Exists(initialLocalDir))
            {
                LoadLocalDirectory(initialLocalDir);
            }

            string home = await session.GetWorkingDirectoryAsync();
            _remoteHomeDir = string.IsNullOrWhiteSpace(home) ? "/" : home;

            string dir = !string.IsNullOrWhiteSpace(initialRemoteDir) && initialRemoteDir != "/"
                ? initialRemoteDir
                : _remoteHomeDir;

            await LoadRemoteDirectoryAsync(dir, pushHistory: false);
        }

        public void Detach()
        {
            _sftp = null;
            _queue.AttachSession(null);
            _remoteBackHistory.Clear();
            _remoteList.Items.Clear();
            _remoteHomeDir = "/";
            _currentRemoteDir = "/";
            _remotePathBox.Text = "/";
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
                _localList.Items.Add(new ListViewItem(new[] { "..", string.Empty, string.Empty }, IconParent) { Tag = parent.FullName });
            }

            try
            {
                foreach (string dir in Directory.EnumerateDirectories(path).OrderBy(x => x, StringComparer.OrdinalIgnoreCase))
                {
                    var di = new DirectoryInfo(dir);
                    _localList.Items.Add(new ListViewItem(new[] { di.Name, "<DIR>", di.LastWriteTime.ToString("yyyy-MM-dd HH:mm") }, IconFolder) { Tag = dir });
                }
                foreach (string file in Directory.EnumerateFiles(path).OrderBy(x => x, StringComparer.OrdinalIgnoreCase))
                {
                    var fi = new FileInfo(file);
                    _localList.Items.Add(new ListViewItem(new[] { fi.Name, SafeSftpPath.FormatBytes(fi.Length), fi.LastWriteTime.ToString("yyyy-MM-dd HH:mm") }, IconFile) { Tag = file });
                }
            }
            catch (Exception ex)
            {
                SetStatus("Local dir error: " + ex.Message, isError: true);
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
                SetStatus(FormatSftpError("Open folder", remotePath, ex), isError: true);
            }
        }

        private void PopulateRemoteList(string remotePath, IReadOnlyList<RemoteFileEntry> entries)
        {
            _remotePathBox.Text = remotePath;
            _remoteList.BeginUpdate();
            _remoteList.Items.Clear();
            foreach (RemoteFileEntry entry in entries)
            {
                int img = entry.Name == ".." ? IconParent : (entry.IsDirectory ? IconFolder : IconFile);
                string size = entry.Name == ".." ? string.Empty : (entry.IsDirectory ? "<DIR>" : SafeSftpPath.FormatBytes(entry.SizeBytes));
                string perms = entry.Name == ".." ? string.Empty : (entry.PermissionsMode.HasValue ? SftpPermissions.ToOctal(entry.PermissionsMode.Value) : string.Empty);
                string modified = entry.Name == ".." ? string.Empty : entry.LastModifiedUtc.LocalDateTime.ToString("yyyy-MM-dd HH:mm");
                _remoteList.Items.Add(new ListViewItem(new[] { entry.Name, size, modified, perms }, img) { Tag = entry });
            }
            _remoteList.EndUpdate();
            int count = entries.Count(e => e.Name != "..");
            SetStatus($"Listed {count} item(s) in {remotePath}");
        }

        private async Task RunSafeAsync(string operation, Func<Task> action)
        {
            try
            {
                await action();
            }
            catch (Exception ex)
            {
                string friendly = FormatSftpError(operation, _currentRemoteDir, ex);
                SetStatus(friendly, isError: true);
            }
        }

        private string FormatSftpError(string operation, string targetPath, Exception ex)
        {
            if (ex is SftpPermissionDeniedException)
            {
                string hint = string.Equals(_currentRemoteDir, "/", StringComparison.Ordinal) && _remoteHomeDir != "/"
                    ? $" — click Home (⌂) to switch to {_remoteHomeDir}."
                    : " — check write permissions on the remote folder.";
                return $"{operation} denied on '{targetPath}'{hint}";
            }
            if (ex is SftpPathNotFoundException)
            {
                return $"{operation} failed: path not found ({targetPath}).";
            }
            if (ex is SshConnectionException || ex is SshException)
            {
                return $"{operation} SSH error: {SensitiveDataRedactor.Redact(ex.Message)}";
            }
            if (ex is UnauthorizedAccessException)
            {
                return $"{operation} denied locally: {ex.Message}";
            }
            return $"{operation} failed: {SensitiveDataRedactor.Redact(ex.Message)}";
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
            if (_sftp == null || !_sftp.IsConnected)
            {
                SetStatus("Connect SFTP first before uploading.", isError: true);
                return;
            }
            _batchConflictPolicy = null;

            int queued = 0;
            int errors = 0;
            string? firstError = null;

            foreach (string path in localPaths)
            {
                try
                {
                    if (Directory.Exists(path))
                    {
                        queued += await EnqueueDirectoryUploadAsync(path, SafeSftpPath.CombineRemote(_currentRemoteDir, Path.GetFileName(path)));
                    }
                    else if (File.Exists(path))
                    {
                        if (await EnqueueFileUploadWithConflictCheckAsync(path, SafeSftpPath.CombineRemote(_currentRemoteDir, Path.GetFileName(path))))
                            queued++;
                    }
                }
                catch (Exception ex)
                {
                    errors++;
                    firstError ??= FormatSftpError("Upload", SafeSftpPath.CombineRemote(_currentRemoteDir, Path.GetFileName(path)), ex);
                }
            }

            if (errors > 0 && firstError != null)
            {
                SetStatus(queued > 0 ? $"Queued {queued} file(s); {errors} failed — {firstError}" : firstError, isError: true);
            }
            else if (queued > 0)
            {
                SetStatus($"Queued {queued} upload(s) to {_currentRemoteDir}.");
            }
            await LoadRemoteDirectoryAsync(_currentRemoteDir, pushHistory: false);
        }

        private async Task<int> EnqueueDirectoryUploadAsync(string localDir, string remoteDir)
        {
            if (_sftp == null) return 0;
            int count = 0;
            if (!await _sftp.ExistsAsync(remoteDir))
            {
                await _sftp.CreateDirectoryAsync(remoteDir);
            }
            foreach (string subDir in Directory.EnumerateDirectories(localDir))
            {
                count += await EnqueueDirectoryUploadAsync(subDir, SafeSftpPath.CombineRemote(remoteDir, Path.GetFileName(subDir)));
            }
            foreach (string file in Directory.EnumerateFiles(localDir))
            {
                if (await EnqueueFileUploadWithConflictCheckAsync(file, SafeSftpPath.CombineRemote(remoteDir, Path.GetFileName(file))))
                    count++;
            }
            return count;
        }

        private async Task<bool> EnqueueFileUploadWithConflictCheckAsync(string localFile, string remoteTarget)
        {
            if (_sftp == null) return false;
            RemoteFileEntry? existing = await _sftp.GetEntryAsync(remoteTarget);
            if (existing != null)
            {
                OverwritePolicy decision = ResolveConflict(Path.GetFileName(localFile), new FileInfo(localFile).Length, existing.SizeBytes);
                if (decision == OverwritePolicy.Skip) return false;
                if (decision == OverwritePolicy.Rename)
                {
                    remoteTarget = remoteTarget + "." + DateTime.Now.ToString("yyyyMMddHHmmss");
                }
            }
            _queue.EnqueueUpload(localFile, remoteTarget);
            return true;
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
            if (_sftp == null || !_sftp.IsConnected)
            {
                SetStatus("Connect SFTP first before downloading.", isError: true);
                return;
            }
            _batchConflictPolicy = null;

            int queued = 0;
            foreach (RemoteFileEntry entry in entries)
            {
                string safeLocal = SafeSftpPath.ResolveSafeLocalChildPath(_currentLocalDir, entry.Name);
                if (entry.IsDirectory) queued += await EnqueueDirectoryDownloadAsync(entry.FullPath, safeLocal);
                else if (await EnqueueFileDownloadWithConflictCheckAsync(entry, safeLocal)) queued++;
            }
            if (queued > 0) SetStatus($"Queued {queued} download(s) to {_currentLocalDir}.");
        }

        private async Task<int> EnqueueDirectoryDownloadAsync(string remoteDir, string localDir)
        {
            if (_sftp == null) return 0;
            int count = 0;
            Directory.CreateDirectory(localDir);
            IReadOnlyList<RemoteFileEntry> children = await _sftp.ListDirectoryAsync(remoteDir);
            foreach (RemoteFileEntry child in children)
            {
                if (child.Name == "." || child.Name == "..") continue;
                string safeTarget = SafeSftpPath.ResolveSafeLocalChildPath(localDir, child.Name);
                if (child.IsDirectory) count += await EnqueueDirectoryDownloadAsync(child.FullPath, safeTarget);
                else if (await EnqueueFileDownloadWithConflictCheckAsync(child, safeTarget)) count++;
            }
            return count;
        }

        private Task<bool> EnqueueFileDownloadWithConflictCheckAsync(RemoteFileEntry entry, string localTarget)
        {
            if (File.Exists(localTarget))
            {
                OverwritePolicy decision = ResolveConflict(entry.Name, entry.SizeBytes, new FileInfo(localTarget).Length);
                if (decision == OverwritePolicy.Skip) return Task.FromResult(false);
                if (decision == OverwritePolicy.Rename)
                {
                    string dir = Path.GetDirectoryName(localTarget) ?? _currentLocalDir;
                    string baseName = Path.GetFileNameWithoutExtension(localTarget);
                    string ext = Path.GetExtension(localTarget);
                    localTarget = Path.Combine(dir, $"{baseName}_{DateTime.Now:yyyyMMddHHmmss}{ext}");
                }
            }
            _queue.EnqueueDownload(entry.FullPath, localTarget, entry.SizeBytes);
            return Task.FromResult(true);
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
            if (_sftp == null || !_sftp.IsConnected) { SetStatus("Connect SFTP first.", isError: true); return; }
            string? name = PromptInput("New Remote Folder", "Folder name:", "new-folder");
            if (string.IsNullOrWhiteSpace(name)) return;
            await _sftp.CreateDirectoryAsync(SafeSftpPath.CombineRemote(_currentRemoteDir, name));
            SuperPutty.Utils.ActivityAudit.Log(
                SuperPutty.Core.Abstractions.AuditEventType.SftpMkdir,
                _auditServerKey, _auditServerName, _auditEnv, _auditRemoteUser,
                $"mkdir {name}", SafeSftpPath.CombineRemote(_currentRemoteDir, name), success: true);
            SetStatus($"Created folder '{name}'.");
            await LoadRemoteDirectoryAsync(_currentRemoteDir, pushHistory: false);
        }

        private async Task CreateRemoteFilePromptAsync()
        {
            if (_sftp == null || !_sftp.IsConnected) { SetStatus("Connect SFTP first.", isError: true); return; }
            string? name = PromptInput("New Remote File", "File name:", "new-file.txt");
            if (string.IsNullOrWhiteSpace(name)) return;
            await _sftp.CreateEmptyFileAsync(SafeSftpPath.CombineRemote(_currentRemoteDir, name));
            SetStatus($"Created file '{name}'.");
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
            SuperPutty.Utils.ActivityAudit.Log(
                SuperPutty.Core.Abstractions.AuditEventType.SftpRename,
                _auditServerKey, _auditServerName, _auditEnv, _auditRemoteUser,
                $"rename {entry.Name} → {newName}", $"{entry.FullPath} -> {newPath}", success: true);
            SetStatus($"Renamed '{entry.Name}' → '{newName}'.");
            await LoadRemoteDirectoryAsync(_currentRemoteDir, pushHistory: false);
        }

        private async Task ChmodSelectedRemoteAsync()
        {
            if (_sftp == null || GetSingleSelectedRemote() is not RemoteFileEntry entry || entry.Name == "..") return;
            using var dlg = new dlgChmod(entry.Name, entry.PermissionsMode ?? (entry.IsDirectory ? 0x1ED : 0x1A4), entry.IsDirectory);
            if (dlg.ShowDialog(this) != DialogResult.OK) return;
            await _sftp.SetPermissionsAsync(entry.FullPath, dlg.Mode, dlg.Recursive);
            SuperPutty.Utils.ActivityAudit.Log(
                SuperPutty.Core.Abstractions.AuditEventType.SftpChmod,
                _auditServerKey, _auditServerName, _auditEnv, _auditRemoteUser,
                $"chmod {SftpPermissions.ToOctal(dlg.Mode)} {entry.Name}", $"{entry.FullPath} (mode={SftpPermissions.ToOctal(dlg.Mode)}, recursive={dlg.Recursive})", success: true);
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
                SuperPutty.Utils.ActivityAudit.Log(
                    SuperPutty.Core.Abstractions.AuditEventType.SftpDelete,
                    _auditServerKey, _auditServerName, _auditEnv, _auditRemoteUser,
                    $"delete {entry.Name}", $"{entry.FullPath} (dir={entry.IsDirectory})", success: true);
            }
            SetStatus($"Deleted {selected.Count} item(s).");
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
                string hex = await IntegrityVerifier.ComputeSha256HexAsync(tmp);
                try { Clipboard.SetText(hex); } catch { }
                MessageBox.Show(this, $"SHA-256 (copied to clipboard):\n\n{hex}", $"SHA-256 — {entry.Name}",
                    MessageBoxButtons.OK, MessageBoxIcon.Information);
                SetStatus($"SHA-256 verified for {entry.Name}");
            }
            finally
            {
                if (File.Exists(tmp)) try { File.Delete(tmp); } catch { }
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
                    SetStatus(FormatSftpError("Auto-upload", entry.FullPath, ex), isError: true);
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

            _jobCache[job.Id] = job;

            string dirGlyph = job.Direction == TransferDirection.Upload ? "↑" : "↓";
            string fileName = Path.GetFileName(job.Direction == TransferDirection.Upload ? job.LocalPath : job.RemotePath);
            string pct = $"{job.ProgressFraction * 100:0}%";
            string speed = job.BytesPerSecond > 0 ? SafeSftpPath.FormatBytes((long)job.BytesPerSecond) + "/s" : "-";
            string eta = job.EstimatedRemaining.HasValue ? job.EstimatedRemaining.Value.ToString(@"mm\:ss") : "-";
            string status = job.State == TransferState.Completed && job.VerifiedSha256
                ? "Done (SHA-256 ✓)"
                : (job.State == TransferState.Failed
                    ? (string.Equals(job.ErrorMessage, "Failure", StringComparison.OrdinalIgnoreCase)
                        ? "Failed (symlink or restricted folder)"
                        : $"Failed: {job.ErrorMessage}")
                    : job.State.ToString());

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
                _queueList.Invalidate(row.Bounds);
            }

            UpdateQueueSummaryHeader();

            if (job.State == TransferState.Completed)
            {
                if (_auditedJobIds.Add(job.Id))
                {
                    SuperPutty.Utils.ActivityAudit.Log(
                        job.Direction == TransferDirection.Upload
                            ? SuperPutty.Core.Abstractions.AuditEventType.SftpUpload
                            : SuperPutty.Core.Abstractions.AuditEventType.SftpDownload,
                        _auditServerKey, _auditServerName, _auditEnv, _auditRemoteUser,
                        $"{(job.Direction == TransferDirection.Upload ? "Upload" : "Download")} {fileName}",
                        $"{job.LocalPath} {(job.Direction == TransferDirection.Upload ? "->" : "<-")} {job.RemotePath}",
                        success: true,
                        bytes: job.TotalBytes > 0 ? job.TotalBytes : job.TransferredBytes,
                        sha256: job.VerifiedSha256 ? "verified" : null);
                }
                if (job.Direction == TransferDirection.Download) LoadLocalDirectory(_currentLocalDir);
                else _ = LoadRemoteDirectoryAsync(_currentRemoteDir, pushHistory: false);
            }
            else if (job.State == TransferState.Failed && _auditedJobIds.Add(job.Id))
            {
                SuperPutty.Utils.ActivityAudit.Log(
                    job.Direction == TransferDirection.Upload
                        ? SuperPutty.Core.Abstractions.AuditEventType.SftpUpload
                        : SuperPutty.Core.Abstractions.AuditEventType.SftpDownload,
                    _auditServerKey, _auditServerName, _auditEnv, _auditRemoteUser,
                    $"{(job.Direction == TransferDirection.Upload ? "Upload" : "Download")} failed: {fileName}",
                    $"{job.LocalPath} {(job.Direction == TransferDirection.Upload ? "->" : "<-")} {job.RemotePath} ({job.ErrorMessage})",
                    success: false);
            }
        }

        private void UpdateQueueSummaryHeader()
        {
            int active = _jobCache.Values.Count(j => j.State == TransferState.Running || j.State == TransferState.Queued);
            int failed = _jobCache.Values.Count(j => j.State == TransferState.Failed);
            if (active == 0 && failed == 0)
                _queueTitleLabel.Text = _jobCache.Count > 0 ? $"TRANSFERS ({_jobCache.Count})" : "TRANSFERS";
            else
                _queueTitleLabel.Text = failed > 0 ? $"TRANSFERS ({active} active, {failed} err)" : $"TRANSFERS ({active} active)";
        }

        private void RefreshQueueFromStore()
        {
            _queueList.Items.Clear();
            _jobCache.Clear();
            foreach (var job in _queue.GetSnapshots())
            {
                UpdateQueueRow(job);
            }
            UpdateQueueSummaryHeader();
        }

        private void OnQueueDrawColumnHeader(object? sender, DrawListViewColumnHeaderEventArgs e)
        {
            ModernPalette p = ModernTheme.Palette;
            using var bg = new SolidBrush(p.SurfaceAltBg);
            using var pen = new Pen(p.BorderSoft);
            e.Graphics.FillRectangle(bg, e.Bounds);
            e.Graphics.DrawLine(pen, e.Bounds.Left, e.Bounds.Bottom - 1, e.Bounds.Right, e.Bounds.Bottom - 1);
            TextRenderer.DrawText(e.Graphics, e.Header?.Text ?? string.Empty, new Font("Segoe UI", 8F, FontStyle.Bold),
                Rectangle.Inflate(e.Bounds, -4, 0), p.TextSecondary,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
        }

        private void OnQueueDrawSubItem(object? sender, DrawListViewSubItemEventArgs e)
        {
            ModernPalette p = ModernTheme.Palette;
            bool selected = e.Item != null && e.Item.Selected;
            using (var bg = new SolidBrush(selected ? p.SelectedBg : p.SurfaceBg))
            {
                e.Graphics.FillRectangle(bg, e.Bounds);
            }

            if (e.ColumnIndex == 2 && e.Item?.Tag is string id && _jobCache.TryGetValue(id, out var job))
            {
                Rectangle bar = Rectangle.Inflate(e.Bounds, -5, -4);
                using (var track = new SolidBrush(p.SurfaceAltBg))
                {
                    e.Graphics.FillRectangle(track, bar);
                }
                int fillW = Math.Max(0, (int)(bar.Width * Math.Clamp(job.ProgressFraction, 0.0, 1.0)));
                Color fillColor = job.State switch
                {
                    TransferState.Completed => Color.FromArgb(16, 185, 129),
                    TransferState.Failed => Color.FromArgb(239, 68, 68),
                    TransferState.Cancelled => Color.FromArgb(156, 163, 175),
                    _ => p.Accent
                };
                if (fillW > 0)
                {
                    using var fill = new SolidBrush(fillColor);
                    e.Graphics.FillRectangle(fill, bar.Left, bar.Top, fillW, bar.Height);
                }
                TextRenderer.DrawText(e.Graphics, e.SubItem?.Text ?? string.Empty, new Font("Segoe UI", 7.5F, FontStyle.Bold),
                    bar, job.ProgressFraction > 0.45 ? Color.White : p.TextPrimary,
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
                return;
            }

            Color textColor = p.TextPrimary;
            if (e.ColumnIndex == 5 && e.Item?.Tag is string sid && _jobCache.TryGetValue(sid, out var sjob))
            {
                if (sjob.State == TransferState.Completed) textColor = Color.FromArgb(16, 185, 129);
                else if (sjob.State == TransferState.Failed) textColor = Color.FromArgb(239, 68, 68);
                else if (sjob.State == TransferState.Running) textColor = p.Accent;
            }
            TextRenderer.DrawText(e.Graphics, e.SubItem?.Text ?? string.Empty, _queueList.Font,
                Rectangle.Inflate(e.Bounds, -4, 0), textColor,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
        }

        private void ResizeFileColumns(ListView lv, bool includePerms)
        {
            if (lv.Columns.Count < (includePerms ? 4 : 3)) return;
            int sb = SystemInformation.VerticalScrollBarWidth + 4;
            int avail = Math.Max(280, lv.ClientSize.Width - sb);
            int sizeW = 68;
            int modW = 128;
            int modeW = includePerms ? 52 : 0;
            int nameW = Math.Max(90, avail - sizeW - modW - modeW);
            lv.Columns[0].Width = nameW;
            lv.Columns[1].Width = sizeW;
            lv.Columns[2].Width = modW;
            if (includePerms) lv.Columns[3].Width = modeW;
        }

        private void ResizeQueueColumns()
        {
            if (_queueList.Columns.Count < 6) return;
            int sb = SystemInformation.VerticalScrollBarWidth + 4;
            int avail = Math.Max(340, _queueList.ClientSize.Width - sb);
            int dirW = 38;
            int progW = 84;
            int spdW = 72;
            int etaW = 50;
            int rem = Math.Max(110, avail - dirW - progW - spdW - etaW);
            _queueList.Columns[0].Width = dirW;
            _queueList.Columns[1].Width = (int)(rem * 0.46);
            _queueList.Columns[2].Width = progW;
            _queueList.Columns[3].Width = spdW;
            _queueList.Columns[4].Width = etaW;
            _queueList.Columns[5].Width = rem - _queueList.Columns[1].Width;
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

        private void SetStatus(string text, bool isError = false)
        {
            if (IsDisposed) return;
            if (InvokeRequired)
            {
                BeginInvoke(new Action<string, bool>(SetStatus), text, isError);
                return;
            }
            ModernPalette p = ModernTheme.Palette;
            _statusLabel.Text = text;
            _statusLabel.ForeColor = isError ? Color.FromArgb(248, 113, 113) : p.StatusText;
            _toolTip.SetToolTip(_statusLabel, text);
        }

        private FlowLayoutPanel MakePaneHeader(ModernPalette p) => new FlowLayoutPanel
        {
            Dock = DockStyle.Top,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            MinimumSize = new Size(0, 30),
            WrapContents = true,
            BackColor = p.SurfaceAltBg,
            Padding = new Padding(6, 3, 4, 2)
        };

        private static Label MakeSectionLabel(string text, ModernPalette p) => new Label
        {
            Text = text,
            AutoSize = true,
            Font = new Font("Segoe UI", 7.5F, FontStyle.Bold),
            ForeColor = p.TextMuted,
            Margin = new Padding(2, 6, 6, 0)
        };

        private static TextBox MakePathBox(string text, ModernPalette p) => new TextBox
        {
            Dock = DockStyle.Top,
            Text = text,
            Font = new Font("Consolas", 8.75F),
            BorderStyle = BorderStyle.FixedSingle,
            BackColor = p.InputBg,
            ForeColor = p.TextPrimary
        };

        private Button MakeToolBtn(string text, string tooltip, ModernPalette p)
        {
            var b = new Button
            {
                Text = text,
                AutoSize = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink,
                MinimumSize = new Size(28, 24),
                Padding = new Padding(5, 1, 5, 1),
                FlatStyle = FlatStyle.Flat,
                Font = new Font("Segoe UI", 8F),
                Cursor = Cursors.Hand,
                BackColor = p.SurfaceAltBg,
                ForeColor = p.TextPrimary,
                Margin = new Padding(1, 1, 3, 1)
            };
            b.FlatAppearance.BorderSize = 0;
            b.FlatAppearance.MouseOverBackColor = p.HoverBg;
            b.FlatAppearance.MouseDownBackColor = p.PressedBg;
            _toolTip.SetToolTip(b, tooltip);
            return b;
        }

        private Button MakeAccentToolBtn(string text, string tooltip, ModernPalette p)
        {
            var b = MakeToolBtn(text, tooltip, p);
            b.BackColor = p.IsDark ? Color.FromArgb(30, 58, 95) : Color.FromArgb(224, 238, 255);
            b.ForeColor = p.IsDark ? Color.FromArgb(147, 197, 253) : Color.FromArgb(29, 78, 216);
            b.Font = new Font("Segoe UI", 8F, FontStyle.Bold);
            b.FlatAppearance.MouseOverBackColor = p.IsDark ? Color.FromArgb(37, 72, 118) : Color.FromArgb(199, 224, 255);
            b.FlatAppearance.MouseDownBackColor = p.IsDark ? Color.FromArgb(25, 50, 84) : Color.FromArgb(174, 210, 255);
            return b;
        }

        private Button MakeDangerToolBtn(string text, string tooltip, ModernPalette p)
        {
            var b = MakeToolBtn(text, tooltip, p);
            b.ForeColor = Color.FromArgb(220, 53, 69);
            b.FlatAppearance.MouseOverBackColor = p.IsDark ? Color.FromArgb(68, 28, 32) : Color.FromArgb(254, 226, 226);
            b.FlatAppearance.MouseDownBackColor = p.IsDark ? Color.FromArgb(88, 32, 38) : Color.FromArgb(252, 199, 199);
            return b;
        }

        private ListView CreateFileListView(ModernPalette p, bool includePerms)
        {
            var lv = new ListView
            {
                Dock = DockStyle.Fill,
                View = View.Details,
                FullRowSelect = true,
                MultiSelect = true,
                SmallImageList = _icons,
                BorderStyle = BorderStyle.None,
                BackColor = p.SurfaceBg,
                ForeColor = p.TextPrimary
            };
            lv.Columns.Add("Name", 200);
            lv.Columns.Add("Size", 72);
            lv.Columns.Add("Modified", 114);
            if (includePerms) lv.Columns.Add("Mode", 48);
            EnableDoubleBuffering(lv);
            return lv;
        }

        private static void EnableDoubleBuffering(Control ctrl)
        {
            var prop = typeof(Control).GetProperty("DoubleBuffered", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
            prop?.SetValue(ctrl, true, null);
        }

        private static ImageList BuildFileIcons(ModernPalette p)
        {
            var list = new ImageList { ImageSize = new Size(16, 16), ColorDepth = ColorDepth.Depth32Bit };

            // 0: Parent folder arrow
            var up = new Bitmap(16, 16);
            using (Graphics g = Graphics.FromImage(up))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                using var pen = new Pen(p.TextSecondary, 1.8f);
                g.DrawLine(pen, 8, 13, 8, 4);
                g.DrawLine(pen, 4, 8, 8, 4);
                g.DrawLine(pen, 12, 8, 8, 4);
            }
            list.Images.Add(up);

            // 1: Crisp amber folder
            var folder = new Bitmap(16, 16);
            using (Graphics g = Graphics.FromImage(folder))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                using var body = new SolidBrush(Color.FromArgb(245, 185, 66));
                using var tab = new SolidBrush(Color.FromArgb(217, 150, 32));
                g.FillRectangle(tab, 2, 3, 5, 3);
                g.FillRectangle(body, 2, 5, 12, 8);
            }
            list.Images.Add(folder);

            // 2: Crisp slate/blue document
            var file = new Bitmap(16, 16);
            using (Graphics g = Graphics.FromImage(file))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                using var body = new SolidBrush(p.IsDark ? Color.FromArgb(148, 163, 184) : Color.FromArgb(100, 116, 139));
                using var inner = new SolidBrush(p.SurfaceBg);
                g.FillRectangle(body, 3, 2, 10, 12);
                g.FillRectangle(inner, 4, 3, 8, 10);
                using var line = new Pen(p.Accent, 1f);
                g.DrawLine(line, 5, 6, 10, 6);
                g.DrawLine(line, 5, 9, 9, 9);
            }
            list.Images.Add(file);

            return list;
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                _editWatcher?.Dispose();
                _queue.Dispose();
                _icons.Dispose();
                _toolTip.Dispose();
            }
            base.Dispose(disposing);
        }
    }
}
