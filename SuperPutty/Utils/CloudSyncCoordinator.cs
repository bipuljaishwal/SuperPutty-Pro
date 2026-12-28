/*
 * Copyright (c) 2009 - 2023 Jim Radford https://www.jimradford.com/
 * Copyright (c) 2026 Bipul Jaishwal (SuperPutty Pro)
 * Licensed under the MIT License (see License.txt).
 */

#nullable enable
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using SuperPutty.Config;
using SuperPutty.Core.Security;
using SuperPutty.Core.Sync;
using SuperPutty.Data;
using SuperPutty.Gui;

namespace SuperPutty.Utils
{
    public sealed class CloudSyncSettings
    {
        public string ProviderId { get; set; } = "local-folder"; // "onedrive" | "google-drive" | "local-folder"
        public string LocalFolderPath { get; set; } = string.Empty;
        public string OneDriveClientId { get; set; } = string.Empty;
        public string GoogleDriveClientId { get; set; } = string.Empty;
        public bool IncludeVaultKeys { get; set; }
        public bool AutoSyncOnSave { get; set; }
        public string DeviceId { get; set; } = string.Empty;
        public DateTimeOffset? LastSyncUtc { get; set; }
    }

    /// <summary>
    /// Bridges SuperPutty Pro's live session/snippet/layout/vault state with SyncBundlePayload.
    /// Never exports plaintext SessionData.Password or CLI -pw flags; Vault JSON inclusion is strictly opt-in.
    /// </summary>
    public static class CloudSyncCoordinator
    {
        private const string PrefPrefix = "CloudSync.";
        private static readonly JsonSerializerOptions JsonOpts = new JsonSerializerOptions { WriteIndented = true };

        public static string? SessionSyncPassphrase { get; set; }

        private static string TombstonePath =>
            Path.Combine(SuperPuTTY.Settings.SettingsFolder ?? AppDomain.CurrentDomain.BaseDirectory, "sync-tombstones.json");

        private static string VaultPath =>
            Path.Combine(SuperPuTTY.Settings.SettingsFolder ?? AppDomain.CurrentDomain.BaseDirectory, "vault.spvault.json");

        public static CloudSyncSettings LoadSettings()
        {
            var prefs = SuperPuTTY.AppConfig?.Preferences ?? new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            string Get(string k, string def = "") => prefs.TryGetValue(PrefPrefix + k, out string? v) && v != null ? v : def;

            string deviceId = Get("DeviceId");
            if (string.IsNullOrWhiteSpace(deviceId))
            {
                deviceId = Guid.NewGuid().ToString("N").Substring(0, 12);
                prefs[PrefPrefix + "DeviceId"] = deviceId;
            }

            DateTimeOffset? lastSync = null;
            if (DateTimeOffset.TryParse(Get("LastSyncUtc"), out DateTimeOffset parsed))
                lastSync = parsed;

            return new CloudSyncSettings
            {
                ProviderId = Get("ProviderId", "local-folder"),
                LocalFolderPath = Get("LocalFolderPath"),
                OneDriveClientId = Get("OneDriveClientId"),
                GoogleDriveClientId = Get("GoogleDriveClientId"),
                IncludeVaultKeys = string.Equals(Get("IncludeVaultKeys"), "true", StringComparison.OrdinalIgnoreCase),
                AutoSyncOnSave = string.Equals(Get("AutoSyncOnSave"), "true", StringComparison.OrdinalIgnoreCase),
                DeviceId = deviceId,
                LastSyncUtc = lastSync
            };
        }

        public static void SaveSettings(CloudSyncSettings settings)
        {
            if (SuperPuTTY.AppConfig == null) return;
            var prefs = SuperPuTTY.AppConfig.Preferences;
            prefs[PrefPrefix + "ProviderId"] = settings.ProviderId ?? "local-folder";
            prefs[PrefPrefix + "LocalFolderPath"] = settings.LocalFolderPath ?? string.Empty;
            prefs[PrefPrefix + "OneDriveClientId"] = settings.OneDriveClientId ?? string.Empty;
            prefs[PrefPrefix + "GoogleDriveClientId"] = settings.GoogleDriveClientId ?? string.Empty;
            prefs[PrefPrefix + "IncludeVaultKeys"] = settings.IncludeVaultKeys ? "true" : "false";
            prefs[PrefPrefix + "AutoSyncOnSave"] = settings.AutoSyncOnSave ? "true" : "false";
            prefs[PrefPrefix + "DeviceId"] = string.IsNullOrWhiteSpace(settings.DeviceId) ? Guid.NewGuid().ToString("N").Substring(0, 12) : settings.DeviceId;
            prefs[PrefPrefix + "LastSyncUtc"] = settings.LastSyncUtc.HasValue ? settings.LastSyncUtc.Value.ToUniversalTime().ToString("O") : string.Empty;
            SuperPuTTY.SaveAppConfig();
        }

        public static void RecordTombstone(string? sessionId)
        {
            if (string.IsNullOrWhiteSpace(sessionId)) return;
            try
            {
                List<SessionTombstone> list = LoadTombstones();
                list.RemoveAll(t => string.Equals(t.SessionId, sessionId, StringComparison.OrdinalIgnoreCase));
                list.Add(new SessionTombstone { SessionId = sessionId, DeletedUtc = DateTimeOffset.UtcNow });
                SaveTombstones(list);
            }
            catch
            {
            }
        }

        public static List<SessionTombstone> LoadTombstones()
        {
            try
            {
                if (!File.Exists(TombstonePath)) return new List<SessionTombstone>();
                string json = File.ReadAllText(TombstonePath);
                return JsonSerializer.Deserialize<List<SessionTombstone>>(json, JsonOpts) ?? new List<SessionTombstone>();
            }
            catch
            {
                return new List<SessionTombstone>();
            }
        }

        public static void SaveTombstones(IEnumerable<SessionTombstone> tombstones)
        {
            try
            {
                string? dir = Path.GetDirectoryName(TombstonePath);
                if (!string.IsNullOrWhiteSpace(dir)) Directory.CreateDirectory(dir);
                File.WriteAllText(TombstonePath, JsonSerializer.Serialize(tombstones.ToList(), JsonOpts));
            }
            catch
            {
            }
        }

        public static SyncBundlePayload BuildLocalPayload(bool includeVaultKeys)
        {
            var payload = new SyncBundlePayload
            {
                SchemaVersion = SyncBundlePayload.CurrentSchemaVersion,
                UpdatedUtc = DateTimeOffset.UtcNow,
                DeviceName = Environment.MachineName,
                Tombstones = LoadTombstones()
            };

            var folders = new SortedSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (SessionData s in SuperPuTTY.GetAllSessions())
            {
                if (string.IsNullOrWhiteSpace(s.SessionId)) continue;
                int slash = s.SessionId.LastIndexOf('/');
                if (slash > 0) folders.Add(s.SessionId.Substring(0, slash));

                payload.Sessions.Add(new SyncSessionItem
                {
                    SessionId = s.SessionId,
                    SessionName = s.SessionName ?? string.Empty,
                    Host = s.Host ?? string.Empty,
                    Port = s.Port > 0 ? s.Port : 22,
                    Protocol = s.Proto.ToString(),
                    Username = s.Username ?? string.Empty,
                    PuttySession = s.PuttySession ?? string.Empty,
                    Environment = EnvironmentVisuals.GetBadgeText(EnvironmentVisuals.GetEnvironment(s)),
                    Tags = s.Tags ?? string.Empty,
                    VaultReferenceId = s.VaultReferenceId ?? string.Empty,
                    ImageKey = s.ImageKey ?? string.Empty,
                    Note = s.Note ?? string.Empty,
                    ExtraArgs = CoreSecretRedactor.StripCliPasswordFlags(s.ExtraArgs),
                    LocalPath = s.LocalPath ?? string.Empty,
                    RemotePath = s.RemotePath ?? string.Empty,
                    SpslFileName = s.SPSLFileName ?? string.Empty,
                    SortOrder = s.SortOrder,
                    AutoStartSession = s.AutoStartSession,
                    UpdatedUtc = DateTimeOffset.UtcNow
                });
            }
            payload.Folders = folders.ToList();

            if (SuperPuTTY.AppConfig?.Snippets != null)
            {
                foreach (SavedSnippet sn in SuperPuTTY.AppConfig.Snippets)
                {
                    payload.Snippets.Add(new SyncSnippetItem
                    {
                        Name = sn.Name ?? string.Empty,
                        Alias = sn.Alias ?? string.Empty,
                        Category = string.IsNullOrWhiteSpace(sn.Category) ? "General" : sn.Category,
                        Description = sn.Description ?? string.Empty,
                        CommandText = sn.CommandText ?? string.Empty,
                        Tags = sn.Tags ?? string.Empty,
                        AppendNewLine = sn.AppendNewLine,
                        IsDangerous = sn.IsDangerous,
                        UseCount = sn.UseCount,
                        LastUsedUtc = sn.LastUsedUtc,
                        UpdatedUtc = sn.LastUsedUtc ?? DateTimeOffset.UtcNow
                    });
                }
            }

            // Capture saved layout XMLs (skipping very large files > 1 MB)
            string settingsDir = SuperPuTTY.Settings.SettingsFolder ?? string.Empty;
            if (!string.IsNullOrWhiteSpace(settingsDir) && Directory.Exists(settingsDir))
            {
                string layoutsDir = Path.Combine(settingsDir, "layouts");
                if (Directory.Exists(layoutsDir))
                {
                    foreach (string xml in Directory.GetFiles(layoutsDir, "*.xml", SearchOption.TopDirectoryOnly))
                    {
                        try
                        {
                            var fi = new FileInfo(xml);
                            if (fi.Length > 0 && fi.Length <= 1024 * 1024)
                            {
                                payload.Layouts[Path.GetFileName(xml)] = File.ReadAllText(xml);
                            }
                        }
                        catch { }
                    }
                }
            }

            // Opt-in only: copies the already AES-256-GCM-encrypted vault.spvault.json blob.
            if (includeVaultKeys && File.Exists(VaultPath))
            {
                try
                {
                    payload.EncryptedVaultFileJson = File.ReadAllText(VaultPath);
                }
                catch { }
            }

            return payload;
        }

        public static void ApplyPayloadToLocal(SyncBundlePayload payload, bool restoreVaultKeys)
        {
            if (payload == null) throw new ArgumentNullException(nameof(payload));

            // 1. Rebuild sessions (never carrying plaintext passwords)
            var restoredSessions = new List<SessionData>();
            foreach (SyncSessionItem item in payload.Sessions)
            {
                ConnectionProtocol proto = Enum.TryParse(item.Protocol, ignoreCase: true, out ConnectionProtocol p)
                    ? p
                    : ConnectionProtocol.SSH;

                string tags = item.Tags ?? string.Empty;
                if (!string.IsNullOrWhiteSpace(item.Environment) &&
                    tags.IndexOf(item.Environment, StringComparison.OrdinalIgnoreCase) < 0)
                {
                    tags = string.IsNullOrWhiteSpace(tags) ? item.Environment.ToLowerInvariant() : $"{tags}, {item.Environment.ToLowerInvariant()}";
                }

                restoredSessions.Add(new SessionData
                {
                    SessionId = item.SessionId,
                    SessionName = item.SessionName,
                    Host = item.Host,
                    Port = item.Port > 0 ? item.Port : 22,
                    Proto = proto,
                    Username = item.Username,
                    PuttySession = item.PuttySession,
                    Tags = tags,
                    VaultReferenceId = item.VaultReferenceId,
                    ImageKey = item.ImageKey,
                    Note = item.Note,
                    ExtraArgs = CoreSecretRedactor.StripCliPasswordFlags(item.ExtraArgs),
                    LocalPath = item.LocalPath,
                    RemotePath = item.RemotePath,
                    SPSLFileName = item.SpslFileName,
                    SortOrder = item.SortOrder,
                    AutoStartSession = item.AutoStartSession
                });
            }

            string settingsDir = SuperPuTTY.Settings.SettingsFolder ?? AppDomain.CurrentDomain.BaseDirectory;
            Directory.CreateDirectory(settingsDir);
            string sessionsXml = Path.Combine(settingsDir, "Sessions.XML");
            if (File.Exists(sessionsXml))
            {
                try { File.Copy(sessionsXml, sessionsXml + ".presync.bak", overwrite: true); } catch { }
            }
            SessionData.SaveSessionsToFile(restoredSessions, sessionsXml);
            SuperPuTTY.LoadSessions();

            // 2. Persist merged tombstones
            SaveTombstones(payload.Tombstones);

            // 3. Restore snippets
            if (SuperPuTTY.AppConfig != null)
            {
                SuperPuTTY.AppConfig.Snippets = payload.Snippets.Select(s => new SavedSnippet
                {
                    Name = s.Name,
                    Alias = s.Alias,
                    Category = s.Category,
                    Description = s.Description,
                    CommandText = s.CommandText,
                    Tags = s.Tags,
                    AppendNewLine = s.AppendNewLine,
                    IsDangerous = s.IsDangerous,
                    UseCount = s.UseCount,
                    LastUsedUtc = s.LastUsedUtc
                }).ToList();
                SuperPuTTY.SaveAppConfig();
            }

            // 4. Restore layouts safely (strip directory traversal from filenames)
            if (payload.Layouts.Count > 0)
            {
                string layoutsDir = Path.Combine(settingsDir, "layouts");
                Directory.CreateDirectory(layoutsDir);
                foreach (var kvp in payload.Layouts)
                {
                    string safeName = Path.GetFileName(kvp.Key);
                    if (string.IsNullOrWhiteSpace(safeName) || !safeName.EndsWith(".xml", StringComparison.OrdinalIgnoreCase))
                        continue;
                    File.WriteAllText(Path.Combine(layoutsDir, safeName), kvp.Value);
                }
            }

            // 5. Restore encrypted vault blob (strictly opt-in)
            if (restoreVaultKeys && !string.IsNullOrWhiteSpace(payload.EncryptedVaultFileJson))
            {
                if (File.Exists(VaultPath))
                {
                    try { File.Copy(VaultPath, VaultPath + ".presync.bak", overwrite: true); } catch { }
                }
                File.WriteAllText(VaultPath, payload.EncryptedVaultFileJson);
            }
        }
    }
}
