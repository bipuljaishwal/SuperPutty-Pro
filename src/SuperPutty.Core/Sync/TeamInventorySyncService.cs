/*
 * Copyright (c) 2009 - 2023 Jim Radford https://www.jimradford.com/
 * Copyright (c) 2026 Bipul Jaishwal (SuperPutty Pro)
 * Licensed under the MIT License (see License.txt).
 */

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;
using SuperPutty.Core.Models;
using SuperPutty.Core.Security;

namespace SuperPutty.Core.Sync
{
    /// <summary>
    /// Deterministic, Git-friendly JSON serializer and merger for team-inventory.json
    /// and local-bindings.json. Strictly forbids secrets inside team-inventory.json.
    /// </summary>
    public static class TeamInventorySyncService
    {
        public static readonly JsonSerializerOptions DeterministicJsonOptions = new JsonSerializerOptions
        {
            WriteIndented = true,
            PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
            DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull
        };

        public static TeamInventoryFile ExportSanitizedTeamInventory(
            IEnumerable<SessionRecord> sessions,
            IEnumerable<TeamSnippetEntry>? sharedSnippets = null)
        {
            var file = new TeamInventoryFile
            {
                SchemaVersion = TeamInventoryFile.CurrentSchemaVersion
            };

            var folders = new SortedSet<string>(StringComparer.OrdinalIgnoreCase);

            foreach (SessionRecord s in sessions.OrderBy(x => x.SessionId, StringComparer.OrdinalIgnoreCase))
            {
                int slash = s.SessionId.LastIndexOf('/');
                if (slash > 0)
                {
                    folders.Add(s.SessionId.Substring(0, slash));
                }

                string sanitizedExtraArgs = CoreSecretRedactor.StripCliPasswordFlags(s.ExtraArgs);

                file.Sessions.Add(new TeamSessionEntry
                {
                    SessionId = s.SessionId,
                    SessionName = s.SessionName,
                    Host = s.Host,
                    Port = s.Port,
                    Protocol = s.Protocol,
                    Username = s.Username,
                    Environment = s.Environment.ToString(),
                    Tags = s.Tags.OrderBy(t => t, StringComparer.OrdinalIgnoreCase).ToList(),
                    PreferredBackend = s.PreferredBackend.ToString(),
                    ProxyJump = s.SshAuth.ProxyJump,
                    ExtraArgs = string.IsNullOrWhiteSpace(sanitizedExtraArgs) ? null : sanitizedExtraArgs,
                    Note = s.Note,
                    Tunnels = s.Tunnels.OrderBy(t => t.Id, StringComparer.OrdinalIgnoreCase).ToList()
                });
            }

            file.Folders = folders.ToList();

            if (sharedSnippets != null)
            {
                file.SharedSnippets = sharedSnippets
                    .OrderBy(sn => sn.Name, StringComparer.OrdinalIgnoreCase)
                    .ToList();
            }

            return file;
        }

        public static string SerializeTeamInventory(TeamInventoryFile file)
        {
            if (file == null) throw new ArgumentNullException(nameof(file));
            file.SchemaVersion = TeamInventoryFile.CurrentSchemaVersion;
            // Re-sort deterministically for minimal Git diffs.
            file.Folders = file.Folders.Distinct(StringComparer.OrdinalIgnoreCase).OrderBy(f => f, StringComparer.OrdinalIgnoreCase).ToList();
            file.Sessions = file.Sessions.OrderBy(s => s.SessionId, StringComparer.OrdinalIgnoreCase).ToList();
            file.SharedSnippets = file.SharedSnippets.OrderBy(s => s.Name, StringComparer.OrdinalIgnoreCase).ToList();
            return JsonSerializer.Serialize(file, DeterministicJsonOptions);
        }

        public static void SaveTeamInventory(TeamInventoryFile file, string filePath)
        {
            string json = SerializeTeamInventory(file);
            WriteAtomic(filePath, json);
        }

        public static TeamInventoryFile LoadTeamInventory(string filePath)
        {
            string json = File.ReadAllText(filePath);
            TeamInventoryFile file = JsonSerializer.Deserialize<TeamInventoryFile>(json, DeterministicJsonOptions)
                ?? new TeamInventoryFile();

            // Defensive strip on inbound team inventory files as well.
            foreach (TeamSessionEntry session in file.Sessions)
            {
                session.ExtraArgs = string.IsNullOrWhiteSpace(session.ExtraArgs)
                    ? null
                    : CoreSecretRedactor.StripCliPasswordFlags(session.ExtraArgs);
            }

            return file;
        }

        public static LocalBindingsFile LoadOrCreateLocalBindings(string filePath)
        {
            if (!File.Exists(filePath))
            {
                return new LocalBindingsFile();
            }

            string json = File.ReadAllText(filePath);
            return JsonSerializer.Deserialize<LocalBindingsFile>(json, DeterministicJsonOptions)
                ?? new LocalBindingsFile();
        }

        public static void SaveLocalBindings(LocalBindingsFile bindings, string filePath)
        {
            if (bindings == null) throw new ArgumentNullException(nameof(bindings));
            bindings.SchemaVersion = LocalBindingsFile.CurrentSchemaVersion;
            string json = JsonSerializer.Serialize(bindings, DeterministicJsonOptions);
            WriteAtomic(filePath, json);
        }

        /// <summary>
        /// Combines shared team inventory with user-only local vault bindings at runtime.
        /// Never mutates local bindings during team sync.
        /// </summary>
        public static IReadOnlyList<SessionRecord> MaterializeSessions(TeamInventoryFile teamFile, LocalBindingsFile localBindings)
        {
            var result = new List<SessionRecord>();
            foreach (TeamSessionEntry entry in teamFile.Sessions)
            {
                localBindings.SessionBindings.TryGetValue(entry.SessionId, out LocalSessionBinding? binding);

                EnvironmentTag env = Enum.TryParse(entry.Environment, ignoreCase: true, out EnvironmentTag parsedEnv)
                    ? parsedEnv
                    : SafetyGuardService.InferEnvironment(string.Join(",", entry.Tags), entry.SessionId);

                TerminalBackendKind backend = Enum.TryParse(entry.PreferredBackend, ignoreCase: true, out TerminalBackendKind parsedBackend)
                    ? parsedBackend
                    : TerminalBackendKind.ConPtyOpenSsh;

                result.Add(new SessionRecord(
                    SessionId: entry.SessionId,
                    SessionName: entry.SessionName,
                    Host: entry.Host,
                    Port: entry.Port,
                    Protocol: entry.Protocol,
                    Username: entry.Username,
                    Environment: env,
                    Tags: entry.Tags,
                    PreferredBackend: backend,
                    SshAuth: new SshAuthOptions(
                        ProxyJump: entry.ProxyJump,
                        UseOpenSshAgent: binding?.UseOpenSshAgent ?? true,
                        IdentityFilePath: binding?.IdentityFilePath,
                        PreferFido2Key: binding?.PreferFido2Key ?? false,
                        CredentialReferenceId: binding?.CredentialReferenceId,
                        CredentialProviderId: binding?.CredentialProviderId),
                    Tunnels: entry.Tunnels ?? new List<TunnelDefinition>(),
                    ExtraArgs: entry.ExtraArgs,
                    Note: entry.Note));
            }
            return result;
        }

        public static string RecommendedGitIgnoreEntries =>
            "local-bindings.json\n*.spvault.json\n*.hello.dpapi\n*.bak\n";

        private static void WriteAtomic(string filePath, string content)
        {
            string? dir = Path.GetDirectoryName(filePath);
            if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir))
            {
                Directory.CreateDirectory(dir);
            }

            string tempPath = filePath + "." + Guid.NewGuid().ToString("N") + ".tmp";
            File.WriteAllText(tempPath, content);

            if (File.Exists(filePath))
            {
                File.Replace(tempPath, filePath, filePath + ".bak", ignoreMetadataErrors: true);
            }
            else
            {
                File.Move(tempPath, filePath);
            }
        }
    }
}
