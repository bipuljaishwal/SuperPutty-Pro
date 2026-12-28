/*
 * Copyright (c) 2009 - 2023 Jim Radford https://www.jimradford.com/
 * Copyright (c) 2026 Bipul Jaishwal (SuperPutty Pro)
 * Licensed under the MIT License (see License.txt).
 */

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace SuperPutty.Core.Storage
{
    public sealed class WorkspaceTabSnapshot
    {
        public string SessionId { get; set; } = string.Empty;
        public string SessionName { get; set; } = string.Empty;
        public string Host { get; set; } = string.Empty;
        public int Port { get; set; } = 22;
        public string Backend { get; set; } = "PuttySetParent";
        public string? CustomTitle { get; set; }
        public bool AcceptsBroadcast { get; set; } = true;
        public bool IsActive { get; set; }
        public int OrderIndex { get; set; }
        public string? SftpRemoteDir { get; set; }
        public string? WorkingDir { get; set; }
        public string? Environment { get; set; }
    }

    public sealed class WorkspaceSnapshotModel
    {
        public const int CurrentSchemaVersion = 1;

        public int SchemaVersion { get; set; } = CurrentSchemaVersion;
        public string InstanceId { get; set; } = Guid.NewGuid().ToString("N");
        public int ProcessId { get; set; }
        public DateTimeOffset SavedUtc { get; set; } = DateTimeOffset.UtcNow;
        public bool CleanShutdown { get; set; }
        public string? LayoutSnapshotPath { get; set; }
        public string? ActiveSessionId { get; set; }
        public List<WorkspaceTabSnapshot> Tabs { get; set; } = new List<WorkspaceTabSnapshot>();
    }

    public sealed record RecoveryCandidate(
        WorkspaceSnapshotModel Snapshot,
        bool WasStaleLock,
        bool WasUncleanShutdown,
        string SourcePath);

    /// <summary>
    /// Crash-safe, atomic JSON journal for restoring tabs and workspace state after crashes,
    /// Task Manager kills, power loss, or Windows Update restarts.
    /// Never stores passwords, passphrases, API tokens, or raw CLI secrets.
    /// </summary>
    public sealed class WorkspaceSnapshotJournal
    {
        public const string DefaultJournalFileName = "session-journal.json";
        public const string DefaultLockFileName = "running.pid";

        private static readonly JsonSerializerOptions JsonOptions = new JsonSerializerOptions
        {
            WriteIndented = true,
            PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
            DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
            ReadCommentHandling = JsonCommentHandling.Skip,
            AllowTrailingCommas = true
        };

        private readonly object _sync = new object();

        public string RecoveryDirectory { get; }
        public string JournalFilePath { get; }
        public string BackupFilePath { get; }
        public string LockFilePath { get; }

        public WorkspaceSnapshotJournal(string recoveryDirectory)
        {
            if (string.IsNullOrWhiteSpace(recoveryDirectory))
            {
                throw new ArgumentException("Recovery directory must not be empty.", nameof(recoveryDirectory));
            }
            RecoveryDirectory = recoveryDirectory;
            JournalFilePath = Path.Combine(recoveryDirectory, DefaultJournalFileName);
            BackupFilePath = JournalFilePath + ".bak";
            LockFilePath = Path.Combine(recoveryDirectory, DefaultLockFileName);
        }

        public static string GetDefaultRecoveryDirectory()
        {
            return Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "SuperPuttyPro",
                "recovery");
        }

        public void WriteLockFile(int processId, string instanceId)
        {
            EnsureDirectory();
            string payload = $"{processId}\n{instanceId}\n{DateTimeOffset.UtcNow:O}";
            AtomicWriteText(LockFilePath, payload, createBackup: false);
        }

        public void ClearLockFile()
        {
            try
            {
                if (File.Exists(LockFilePath))
                {
                    File.Delete(LockFilePath);
                }
            }
            catch
            {
            }
        }

        public bool HasStaleLockFile(int currentProcessId, Func<int, bool>? isProcessAlive = null)
        {
            if (!File.Exists(LockFilePath))
            {
                return false;
            }

            try
            {
                string[] lines = File.ReadAllLines(LockFilePath);
                if (lines.Length == 0 || !int.TryParse(lines[0].Trim(), out int pid) || pid <= 0)
                {
                    return true;
                }
                if (pid == currentProcessId)
                {
                    return false;
                }
                bool alive = isProcessAlive != null ? isProcessAlive(pid) : DefaultIsProcessAlive(pid);
                return !alive;
            }
            catch
            {
                return true;
            }
        }

        public void SaveSnapshot(WorkspaceSnapshotModel snapshot)
        {
            if (snapshot == null) throw new ArgumentNullException(nameof(snapshot));

            snapshot.SchemaVersion = WorkspaceSnapshotModel.CurrentSchemaVersion;
            snapshot.SavedUtc = DateTimeOffset.UtcNow;

            // Normalize ordering defensively and guarantee zero duplicate active flags.
            bool seenActive = false;
            for (int i = 0; i < snapshot.Tabs.Count; i++)
            {
                WorkspaceTabSnapshot tab = snapshot.Tabs[i];
                tab.OrderIndex = i;
                if (tab.IsActive)
                {
                    if (seenActive) tab.IsActive = false;
                    else seenActive = true;
                }
            }

            string json = JsonSerializer.Serialize(snapshot, JsonOptions);
            lock (_sync)
            {
                EnsureDirectory();
                AtomicWriteText(JournalFilePath, json, createBackup: true);
            }
        }

        public void MarkCleanShutdown(int processId)
        {
            lock (_sync)
            {
                WorkspaceSnapshotModel? existing = TryLoadFile(JournalFilePath) ?? TryLoadFile(BackupFilePath);
                if (existing != null)
                {
                    existing.CleanShutdown = true;
                    existing.ProcessId = processId;
                    existing.SavedUtc = DateTimeOffset.UtcNow;
                    string json = JsonSerializer.Serialize(existing, JsonOptions);
                    EnsureDirectory();
                    AtomicWriteText(JournalFilePath, json, createBackup: false);
                }
                ClearLockFile();
            }
        }

        public RecoveryCandidate? DetectRecoveryCandidate(int currentProcessId, Func<int, bool>? isProcessAlive = null)
        {
            lock (_sync)
            {
                bool staleLock = HasStaleLockFile(currentProcessId, isProcessAlive);

                WorkspaceSnapshotModel? model = TryLoadFile(JournalFilePath);
                string source = JournalFilePath;
                if (model == null)
                {
                    model = TryLoadFile(BackupFilePath);
                    source = BackupFilePath;
                }

                if (model == null || model.Tabs == null || model.Tabs.Count == 0)
                {
                    return null;
                }

                bool unclean = !model.CleanShutdown;
                if (!staleLock && !unclean)
                {
                    return null;
                }

                return new RecoveryCandidate(model, staleLock, unclean, source);
            }
        }

        public void DiscardPendingRecovery()
        {
            lock (_sync)
            {
                WorkspaceSnapshotModel? existing = TryLoadFile(JournalFilePath) ?? TryLoadFile(BackupFilePath);
                if (existing != null)
                {
                    existing.CleanShutdown = true;
                    existing.Tabs.Clear();
                    existing.SavedUtc = DateTimeOffset.UtcNow;
                    string json = JsonSerializer.Serialize(existing, JsonOptions);
                    EnsureDirectory();
                    AtomicWriteText(JournalFilePath, json, createBackup: false);
                }
                ClearLockFile();
            }
        }

        public static List<WorkspaceTabSnapshot> FilterSelectableTabs(
            WorkspaceSnapshotModel snapshot,
            ISet<int>? selectedOrderIndices,
            Func<string, bool>? sessionExistsPredicate = null)
        {
            if (snapshot?.Tabs == null) return new List<WorkspaceTabSnapshot>();

            return snapshot.Tabs
                .OrderBy(t => t.OrderIndex)
                .Where(t => selectedOrderIndices == null || selectedOrderIndices.Contains(t.OrderIndex))
                .Where(t => !string.IsNullOrWhiteSpace(t.SessionId))
                .Where(t => sessionExistsPredicate == null || sessionExistsPredicate(t.SessionId))
                .ToList();
        }

        private WorkspaceSnapshotModel? TryLoadFile(string path)
        {
            if (!File.Exists(path)) return null;
            try
            {
                string json = File.ReadAllText(path, Encoding.UTF8);
                if (string.IsNullOrWhiteSpace(json)) return null;
                var model = JsonSerializer.Deserialize<WorkspaceSnapshotModel>(json, JsonOptions);
                if (model == null) return null;
                model.Tabs ??= new List<WorkspaceTabSnapshot>();
                return model;
            }
            catch
            {
                return null;
            }
        }

        private void EnsureDirectory()
        {
            if (!Directory.Exists(RecoveryDirectory))
            {
                Directory.CreateDirectory(RecoveryDirectory);
            }
        }

        private static void AtomicWriteText(string targetPath, string content, bool createBackup)
        {
            string tempPath = targetPath + "." + Guid.NewGuid().ToString("N") + ".tmp";
            string backupPath = targetPath + ".bak";
            byte[] bytes = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false).GetBytes(content);

            try
            {
                using (var fs = new FileStream(tempPath, FileMode.Create, FileAccess.Write, FileShare.None, 8192, FileOptions.WriteThrough))
                {
                    fs.Write(bytes, 0, bytes.Length);
                    fs.Flush(flushToDisk: true);
                }

                if (File.Exists(targetPath))
                {
                    File.Replace(tempPath, targetPath, createBackup ? backupPath : null, ignoreMetadataErrors: true);
                }
                else
                {
                    File.Move(tempPath, targetPath);
                }
            }
            catch
            {
                try
                {
                    if (File.Exists(tempPath)) File.Delete(tempPath);
                }
                catch
                {
                }
                throw;
            }
        }

        private static bool DefaultIsProcessAlive(int pid)
        {
            try
            {
                using var proc = System.Diagnostics.Process.GetProcessById(pid);
                return !proc.HasExited;
            }
            catch
            {
                return false;
            }
        }
    }
}
