/*
 * Copyright (c) 2009 - 2023 Jim Radford https://www.jimradford.com/
 * Copyright (c) 2026 Bipul Jaishwal (SuperPutty Pro)
 * Licensed under the MIT License (see License.txt).
 */

using System;
using System.Collections.Generic;
using System.Linq;
using SuperPutty.Core.Models;
using SuperPutty.Core.Security;

namespace SuperPutty.Core.Sync
{
    /// <summary>
    /// Outer zero-knowledge encrypted envelope (.spbundle.enc).
    /// Contains zero readable hostnames, usernames, sessions, snippets, or secrets.
    /// </summary>
    public sealed class SyncBundleEnvelope
    {
        public const string ExpectedFormat = "superputty-pro-sync";
        public const int CurrentVersion = 1;
        public const string ExpectedKdf = "argon2id";

        public string Format { get; set; } = ExpectedFormat;
        public int Version { get; set; } = CurrentVersion;
        public string Kdf { get; set; } = ExpectedKdf;
        public int MemorySizeKb { get; set; } = 65536;
        public int Iterations { get; set; } = 3;
        public int Parallelism { get; set; } = 4;
        public string SaltBase64 { get; set; } = string.Empty;
        public string NonceBase64 { get; set; } = string.Empty;
        public string CiphertextBase64 { get; set; } = string.Empty;
        public string TagBase64 { get; set; } = string.Empty;
        public string DeviceId { get; set; } = string.Empty;
        public DateTimeOffset CreatedUtc { get; set; } = DateTimeOffset.UtcNow;
    }

    /// <summary>
    /// Decrypted inner sync payload holding sessions, folders, tombstones, snippets,
    /// tunnels, layouts, optional server map, and opt-in encrypted vault file JSON.
    /// </summary>
    public sealed class SyncBundlePayload
    {
        public const int CurrentSchemaVersion = 1;

        public int SchemaVersion { get; set; } = CurrentSchemaVersion;
        public DateTimeOffset UpdatedUtc { get; set; } = DateTimeOffset.UtcNow;
        public string DeviceName { get; set; } = string.Empty;
        public List<string> Folders { get; set; } = new List<string>();
        public List<SyncSessionItem> Sessions { get; set; } = new List<SyncSessionItem>();
        public List<SessionTombstone> Tombstones { get; set; } = new List<SessionTombstone>();
        public List<SyncSnippetItem> Snippets { get; set; } = new List<SyncSnippetItem>();
        public List<TunnelDefinition> Tunnels { get; set; } = new List<TunnelDefinition>();
        public Dictionary<string, string> Layouts { get; set; } = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        public string? ServerMapJson { get; set; }

        /// <summary>
        /// Strictly opt-in (off by default). Holds the already-encrypted vault.spvault.json blob,
        /// never decrypted plaintext secrets.
        /// </summary>
        public string? EncryptedVaultFileJson { get; set; }
    }

    public sealed class SyncSessionItem
    {
        public string SessionId { get; set; } = string.Empty;
        public string SessionName { get; set; } = string.Empty;
        public string Host { get; set; } = string.Empty;
        public int Port { get; set; } = 22;
        public string Protocol { get; set; } = "SSH";
        public string Username { get; set; } = string.Empty;
        public string PuttySession { get; set; } = string.Empty;
        public string Environment { get; set; } = string.Empty;
        public string Tags { get; set; } = string.Empty;
        public string VaultReferenceId { get; set; } = string.Empty;
        public string ImageKey { get; set; } = string.Empty;
        public string Note { get; set; } = string.Empty;
        public string ExtraArgs { get; set; } = string.Empty;
        public string LocalPath { get; set; } = string.Empty;
        public string RemotePath { get; set; } = string.Empty;
        public string SpslFileName { get; set; } = string.Empty;
        public int SortOrder { get; set; }
        public bool AutoStartSession { get; set; }
        public DateTimeOffset UpdatedUtc { get; set; } = DateTimeOffset.UtcNow;

        public SyncSessionItem CloneWithId(string newSessionId, string newName)
        {
            return new SyncSessionItem
            {
                SessionId = newSessionId,
                SessionName = newName,
                Host = Host,
                Port = Port,
                Protocol = Protocol,
                Username = Username,
                PuttySession = PuttySession,
                Environment = Environment,
                Tags = Tags,
                VaultReferenceId = VaultReferenceId,
                ImageKey = ImageKey,
                Note = Note,
                ExtraArgs = CoreSecretRedactor.StripCliPasswordFlags(ExtraArgs),
                LocalPath = LocalPath,
                RemotePath = RemotePath,
                SpslFileName = SpslFileName,
                SortOrder = SortOrder,
                AutoStartSession = AutoStartSession,
                UpdatedUtc = DateTimeOffset.UtcNow
            };
        }
    }

    public sealed class SessionTombstone
    {
        public string SessionId { get; set; } = string.Empty;
        public DateTimeOffset DeletedUtc { get; set; } = DateTimeOffset.UtcNow;
    }

    public sealed class SyncSnippetItem
    {
        public string Name { get; set; } = string.Empty;
        public string Alias { get; set; } = string.Empty;
        public string Category { get; set; } = "General";
        public string Description { get; set; } = string.Empty;
        public string CommandText { get; set; } = string.Empty;
        public string Tags { get; set; } = string.Empty;
        public bool AppendNewLine { get; set; } = true;
        public bool IsDangerous { get; set; }
        public int UseCount { get; set; }
        public DateTimeOffset? LastUsedUtc { get; set; }
        public DateTimeOffset UpdatedUtc { get; set; } = DateTimeOffset.UtcNow;
    }

    public enum SyncConflictKind
    {
        SessionModifiedBothDevices,
        SessionDeletedVsModified
    }

    public enum SyncConflictResolution
    {
        KeepLocal,
        KeepCloud,
        KeepBoth
    }

    public sealed class SyncSessionConflict
    {
        public string SessionId { get; set; } = string.Empty;
        public SyncConflictKind Kind { get; set; }
        public SyncSessionItem? Local { get; set; }
        public SyncSessionItem? Remote { get; set; }
        public DateTimeOffset? TombstoneUtc { get; set; }
        public string Description { get; set; } = string.Empty;
    }

    public sealed class SyncMergeResult
    {
        public SyncBundlePayload Merged { get; set; } = new SyncBundlePayload();
        public List<SyncSessionConflict> Conflicts { get; set; } = new List<SyncSessionConflict>();
    }

    /// <summary>
    /// Deterministic multi-device merge engine supporting non-overlapping adds,
    /// newer-wins updates, delete tombstones (no resurrection), and true offline conflict detection.
    /// </summary>
    public static class SyncMergeEngine
    {
        public static SyncMergeResult Merge(
            SyncBundlePayload local,
            SyncBundlePayload remote,
            DateTimeOffset? lastSyncUtc = null)
        {
            if (local == null) throw new ArgumentNullException(nameof(local));
            if (remote == null) throw new ArgumentNullException(nameof(remote));

            var result = new SyncMergeResult();
            var merged = result.Merged;
            merged.SchemaVersion = SyncBundlePayload.CurrentSchemaVersion;
            merged.UpdatedUtc = local.UpdatedUtc >= remote.UpdatedUtc ? local.UpdatedUtc : remote.UpdatedUtc;
            merged.DeviceName = !string.IsNullOrWhiteSpace(local.DeviceName) ? local.DeviceName : remote.DeviceName;

            // 1. Merge tombstones (latest deletion timestamp wins per SessionId)
            var tombstones = new Dictionary<string, SessionTombstone>(StringComparer.OrdinalIgnoreCase);
            foreach (SessionTombstone t in local.Tombstones.Concat(remote.Tombstones))
            {
                if (string.IsNullOrWhiteSpace(t.SessionId)) continue;
                if (!tombstones.TryGetValue(t.SessionId, out SessionTombstone? existing) || t.DeletedUtc > existing.DeletedUtc)
                {
                    tombstones[t.SessionId] = new SessionTombstone { SessionId = t.SessionId, DeletedUtc = t.DeletedUtc };
                }
            }

            // 2. Merge sessions deterministically
            var localMap = local.Sessions
                .Where(s => !string.IsNullOrWhiteSpace(s.SessionId))
                .GroupBy(s => s.SessionId, StringComparer.OrdinalIgnoreCase)
                .ToDictionary(g => g.Key, g => Sanitize(g.OrderByDescending(x => x.UpdatedUtc).First()), StringComparer.OrdinalIgnoreCase);

            var remoteMap = remote.Sessions
                .Where(s => !string.IsNullOrWhiteSpace(s.SessionId))
                .GroupBy(s => s.SessionId, StringComparer.OrdinalIgnoreCase)
                .ToDictionary(g => g.Key, g => Sanitize(g.OrderByDescending(x => x.UpdatedUtc).First()), StringComparer.OrdinalIgnoreCase);

            var allIds = new SortedSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (string id in localMap.Keys) allIds.Add(id);
            foreach (string id in remoteMap.Keys) allIds.Add(id);

            foreach (string id in allIds)
            {
                localMap.TryGetValue(id, out SyncSessionItem? loc);
                remoteMap.TryGetValue(id, out SyncSessionItem? rem);
                tombstones.TryGetValue(id, out SessionTombstone? tomb);

                if (loc != null && rem == null)
                {
                    if (tomb != null)
                    {
                        if (tomb.DeletedUtc >= loc.UpdatedUtc)
                        {
                            // Deleted on another device after local edit -> propagate deletion (no resurrection)
                            continue;
                        }
                        // Local edited AFTER remote delete -> conflict!
                        merged.Sessions.Add(loc);
                        result.Conflicts.Add(new SyncSessionConflict
                        {
                            SessionId = id,
                            Kind = SyncConflictKind.SessionDeletedVsModified,
                            Local = loc,
                            Remote = null,
                            TombstoneUtc = tomb.DeletedUtc,
                            Description = $"'{loc.SessionName}' was modified locally ({loc.UpdatedUtc:g}) after being deleted in cloud ({tomb.DeletedUtc:g})."
                        });
                    }
                    else
                    {
                        merged.Sessions.Add(loc);
                    }
                }
                else if (loc == null && rem != null)
                {
                    if (tomb != null)
                    {
                        if (tomb.DeletedUtc >= rem.UpdatedUtc)
                        {
                            // Deleted locally after cloud edit -> propagate deletion (no resurrection)
                            continue;
                        }
                        // Cloud edited AFTER local delete -> conflict!
                        merged.Sessions.Add(rem);
                        result.Conflicts.Add(new SyncSessionConflict
                        {
                            SessionId = id,
                            Kind = SyncConflictKind.SessionDeletedVsModified,
                            Local = null,
                            Remote = rem,
                            TombstoneUtc = tomb.DeletedUtc,
                            Description = $"'{rem.SessionName}' was modified in cloud ({rem.UpdatedUtc:g}) after being deleted locally ({tomb.DeletedUtc:g})."
                        });
                    }
                    else
                    {
                        merged.Sessions.Add(rem);
                    }
                }
                else if (loc != null && rem != null)
                {
                    if (AreSessionsEqual(loc, rem))
                    {
                        merged.Sessions.Add(loc.UpdatedUtc >= rem.UpdatedUtc ? loc : rem);
                    }
                    else if (lastSyncUtc.HasValue && loc.UpdatedUtc > lastSyncUtc.Value && rem.UpdatedUtc > lastSyncUtc.Value)
                    {
                        // Both devices edited the same session offline since the last sync!
                        merged.Sessions.Add(loc);
                        result.Conflicts.Add(new SyncSessionConflict
                        {
                            SessionId = id,
                            Kind = SyncConflictKind.SessionModifiedBothDevices,
                            Local = loc,
                            Remote = rem,
                            Description = $"'{loc.SessionName}' was edited on both this device and in the cloud since the last sync."
                        });
                    }
                    else
                    {
                        merged.Sessions.Add(rem.UpdatedUtc > loc.UpdatedUtc ? rem : loc);
                    }
                }
            }

            // 3. Rebuild deterministic folder list from merged sessions + explicit empty folders
            var folders = new SortedSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (string f in local.Folders.Concat(remote.Folders))
            {
                if (!string.IsNullOrWhiteSpace(f)) folders.Add(f.Trim('/'));
            }
            foreach (SyncSessionItem s in merged.Sessions)
            {
                int slash = s.SessionId.LastIndexOf('/');
                if (slash > 0) folders.Add(s.SessionId.Substring(0, slash));
            }
            merged.Folders = folders.ToList();
            merged.Tombstones = tombstones.Values.OrderBy(t => t.SessionId, StringComparer.OrdinalIgnoreCase).ToList();

            // 4. Merge snippets (by Name, newer UpdatedUtc wins, sums nothing — keeps higher UseCount if tied)
            var snippets = new Dictionary<string, SyncSnippetItem>(StringComparer.OrdinalIgnoreCase);
            foreach (SyncSnippetItem sn in local.Snippets.Concat(remote.Snippets))
            {
                if (string.IsNullOrWhiteSpace(sn.Name)) continue;
                if (!snippets.TryGetValue(sn.Name, out SyncSnippetItem? ex) ||
                    sn.UpdatedUtc > ex.UpdatedUtc ||
                    (sn.UpdatedUtc == ex.UpdatedUtc && sn.UseCount > ex.UseCount))
                {
                    snippets[sn.Name] = sn;
                }
            }
            merged.Snippets = snippets.Values.OrderBy(s => s.Name, StringComparer.OrdinalIgnoreCase).ToList();

            // 5. Merge tunnels (by Id)
            var tunnels = new Dictionary<string, TunnelDefinition>(StringComparer.OrdinalIgnoreCase);
            foreach (TunnelDefinition t in local.Tunnels)
            {
                if (!string.IsNullOrWhiteSpace(t.Id)) tunnels[t.Id] = t;
            }
            foreach (TunnelDefinition t in remote.Tunnels)
            {
                if (!string.IsNullOrWhiteSpace(t.Id) && (!tunnels.ContainsKey(t.Id) || remote.UpdatedUtc >= local.UpdatedUtc))
                    tunnels[t.Id] = t;
            }
            merged.Tunnels = tunnels.Values.OrderBy(t => t.Name, StringComparer.OrdinalIgnoreCase).ToList();

            // 6. Merge layouts (by name, prefer newer bundle on collision)
            var layouts = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (var kvp in local.Layouts) layouts[kvp.Key] = kvp.Value;
            foreach (var kvp in remote.Layouts)
            {
                if (!layouts.ContainsKey(kvp.Key) || remote.UpdatedUtc > local.UpdatedUtc)
                    layouts[kvp.Key] = kvp.Value;
            }
            merged.Layouts = layouts;

            // 7. ServerMap JSON & opt-in encrypted vault blob (prefer newer, never silently wipe with null)
            merged.ServerMapJson = remote.UpdatedUtc > local.UpdatedUtc
                ? (remote.ServerMapJson ?? local.ServerMapJson)
                : (local.ServerMapJson ?? remote.ServerMapJson);

            merged.EncryptedVaultFileJson = remote.UpdatedUtc > local.UpdatedUtc
                ? (remote.EncryptedVaultFileJson ?? local.EncryptedVaultFileJson)
                : (local.EncryptedVaultFileJson ?? remote.EncryptedVaultFileJson);

            return result;
        }

        public static void ApplyConflictResolutions(
            SyncMergeResult mergeResult,
            IReadOnlyDictionary<string, SyncConflictResolution> resolutions)
        {
            if (mergeResult == null) throw new ArgumentNullException(nameof(mergeResult));
            if (resolutions == null) return;

            foreach (SyncSessionConflict conflict in mergeResult.Conflicts)
            {
                if (!resolutions.TryGetValue(conflict.SessionId, out SyncConflictResolution choice))
                    continue;

                mergeResult.Merged.Sessions.RemoveAll(s => string.Equals(s.SessionId, conflict.SessionId, StringComparison.OrdinalIgnoreCase));

                if (conflict.Kind == SyncConflictKind.SessionModifiedBothDevices)
                {
                    if (choice == SyncConflictResolution.KeepLocal && conflict.Local != null)
                    {
                        mergeResult.Merged.Sessions.Add(conflict.Local);
                    }
                    else if (choice == SyncConflictResolution.KeepCloud && conflict.Remote != null)
                    {
                        mergeResult.Merged.Sessions.Add(conflict.Remote);
                    }
                    else if (choice == SyncConflictResolution.KeepBoth)
                    {
                        if (conflict.Local != null) mergeResult.Merged.Sessions.Add(conflict.Local);
                        if (conflict.Remote != null)
                        {
                            string copyId = conflict.Remote.SessionId + " (cloud)";
                            string copyName = conflict.Remote.SessionName + " (cloud)";
                            mergeResult.Merged.Sessions.Add(conflict.Remote.CloneWithId(copyId, copyName));
                        }
                    }
                }
                else // SessionDeletedVsModified
                {
                    bool localHasItem = conflict.Local != null;
                    if (choice == SyncConflictResolution.KeepLocal)
                    {
                        if (localHasItem)
                        {
                            mergeResult.Merged.Sessions.Add(conflict.Local!);
                            mergeResult.Merged.Tombstones.RemoveAll(t => string.Equals(t.SessionId, conflict.SessionId, StringComparison.OrdinalIgnoreCase));
                        }
                        // Else local deleted it -> keep deleted (tombstone remains).
                    }
                    else if (choice == SyncConflictResolution.KeepCloud)
                    {
                        if (!localHasItem && conflict.Remote != null)
                        {
                            mergeResult.Merged.Sessions.Add(conflict.Remote);
                            mergeResult.Merged.Tombstones.RemoveAll(t => string.Equals(t.SessionId, conflict.SessionId, StringComparison.OrdinalIgnoreCase));
                        }
                        // Else cloud deleted it -> keep deleted.
                    }
                    else if (choice == SyncConflictResolution.KeepBoth)
                    {
                        SyncSessionItem? survivor = conflict.Local ?? conflict.Remote;
                        if (survivor != null)
                        {
                            mergeResult.Merged.Sessions.Add(survivor);
                            mergeResult.Merged.Tombstones.RemoveAll(t => string.Equals(t.SessionId, conflict.SessionId, StringComparison.OrdinalIgnoreCase));
                        }
                    }
                }
            }

            mergeResult.Merged.Sessions = mergeResult.Merged.Sessions
                .OrderBy(s => s.SessionId, StringComparer.OrdinalIgnoreCase)
                .ToList();
        }

        private static SyncSessionItem Sanitize(SyncSessionItem s)
        {
            s.ExtraArgs = CoreSecretRedactor.StripCliPasswordFlags(s.ExtraArgs);
            return s;
        }

        public static bool AreSessionsEqual(SyncSessionItem a, SyncSessionItem b)
        {
            return string.Equals(a.SessionId, b.SessionId, StringComparison.OrdinalIgnoreCase) &&
                   string.Equals(a.SessionName, b.SessionName, StringComparison.Ordinal) &&
                   string.Equals(a.Host, b.Host, StringComparison.OrdinalIgnoreCase) &&
                   a.Port == b.Port &&
                   string.Equals(a.Protocol, b.Protocol, StringComparison.OrdinalIgnoreCase) &&
                   string.Equals(a.Username, b.Username, StringComparison.Ordinal) &&
                   string.Equals(a.PuttySession, b.PuttySession, StringComparison.Ordinal) &&
                   string.Equals(a.Environment, b.Environment, StringComparison.OrdinalIgnoreCase) &&
                   string.Equals(a.Tags, b.Tags, StringComparison.Ordinal) &&
                   string.Equals(a.VaultReferenceId, b.VaultReferenceId, StringComparison.Ordinal) &&
                   string.Equals(a.ImageKey, b.ImageKey, StringComparison.Ordinal) &&
                   string.Equals(a.Note, b.Note, StringComparison.Ordinal) &&
                   string.Equals(a.ExtraArgs, b.ExtraArgs, StringComparison.Ordinal) &&
                   string.Equals(a.LocalPath, b.LocalPath, StringComparison.Ordinal) &&
                   string.Equals(a.RemotePath, b.RemotePath, StringComparison.Ordinal) &&
                   string.Equals(a.SpslFileName, b.SpslFileName, StringComparison.Ordinal) &&
                   a.SortOrder == b.SortOrder &&
                   a.AutoStartSession == b.AutoStartSession;
        }
    }
}
