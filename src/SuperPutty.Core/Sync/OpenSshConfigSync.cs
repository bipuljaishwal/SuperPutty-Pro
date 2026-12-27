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
using SuperPutty.Core.Models;

namespace SuperPutty.Core.Sync
{
    public sealed class OpenSshHostEntry
    {
        public string Alias { get; set; } = string.Empty;
        public string? HostName { get; set; }
        public int? Port { get; set; }
        public string? User { get; set; }
        public string? IdentityFile { get; set; }
        public string? ProxyJump { get; set; }
        public List<string> RawLines { get; set; } = new List<string>();
        public bool IsWildcard => Alias.Contains('*') || Alias.Contains('?');
    }

    /// <summary>
    /// Lossless bi-directional parser and updater for OpenSSH ~/.ssh/config.
    /// Preserves comments, blank lines, Include/Match blocks, wildcards, and unmanaged directives.
    /// </summary>
    public sealed class OpenSshConfigDocument
    {
        public List<string> PreambleLines { get; } = new List<string>();
        public List<OpenSshHostEntry> HostBlocks { get; } = new List<OpenSshHostEntry>();

        public static string DefaultConfigPath =>
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".ssh", "config");

        public static OpenSshConfigDocument ParseFile(string path)
        {
            if (!File.Exists(path))
            {
                return new OpenSshConfigDocument();
            }
            return Parse(File.ReadAllText(path));
        }

        public static OpenSshConfigDocument Parse(string content)
        {
            var doc = new OpenSshConfigDocument();
            if (string.IsNullOrEmpty(content))
            {
                return doc;
            }

            string[] lines = content.Replace("\r\n", "\n").Split('\n');
            OpenSshHostEntry? current = null;

            foreach (string line in lines)
            {
                string trimmed = line.Trim();
                if (IsDirective(trimmed, "Host", out string hostValue))
                {
                    current = new OpenSshHostEntry
                    {
                        Alias = hostValue.Trim()
                    };
                    current.RawLines.Add(line);
                    doc.HostBlocks.Add(current);
                    continue;
                }

                if (current == null)
                {
                    doc.PreambleLines.Add(line);
                    continue;
                }

                current.RawLines.Add(line);

                if (IsDirective(trimmed, "HostName", out string hostName))
                {
                    current.HostName = Unquote(hostName);
                }
                else if (IsDirective(trimmed, "Port", out string portStr) && int.TryParse(portStr.Trim(), out int port))
                {
                    current.Port = port;
                }
                else if (IsDirective(trimmed, "User", out string user))
                {
                    current.User = Unquote(user);
                }
                else if (IsDirective(trimmed, "IdentityFile", out string identityFile))
                {
                    current.IdentityFile = Unquote(identityFile);
                }
                else if (IsDirective(trimmed, "ProxyJump", out string proxyJump))
                {
                    current.ProxyJump = Unquote(proxyJump);
                }
            }

            return doc;
        }

        public IReadOnlyList<SessionRecord> ToSessionRecords(string folderPrefix = "OpenSSH")
        {
            var sessions = new List<SessionRecord>();
            foreach (OpenSshHostEntry block in HostBlocks)
            {
                if (block.IsWildcard || string.IsNullOrWhiteSpace(block.Alias))
                {
                    continue;
                }

                // A single Host line can declare multiple aliases; map the first concrete alias cleanly.
                string alias = block.Alias.Split(new[] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries)[0];
                if (alias.Contains('*') || alias.Contains('?'))
                {
                    continue;
                }

                string host = string.IsNullOrWhiteSpace(block.HostName) ? alias : block.HostName!;
                string sessionId = string.IsNullOrWhiteSpace(folderPrefix) ? alias : $"{folderPrefix}/{alias}";

                sessions.Add(new SessionRecord(
                    SessionId: sessionId,
                    SessionName: alias,
                    Host: host,
                    Port: block.Port ?? 22,
                    Protocol: "SSH",
                    Username: block.User ?? string.Empty,
                    Environment: Security.SafetyGuardService.InferEnvironment(null, sessionId),
                    Tags: new[] { "ssh-config" },
                    PreferredBackend: TerminalBackendKind.ConPtyOpenSsh,
                    SshAuth: new SshAuthOptions(
                        ProxyJump: block.ProxyJump,
                        UseOpenSshAgent: true,
                        IdentityFilePath: block.IdentityFile),
                    Tunnels: Array.Empty<TunnelDefinition>()));
            }
            return sessions;
        }

        public void UpsertHost(
            string alias,
            string hostName,
            int port = 22,
            string? user = null,
            string? identityFile = null,
            string? proxyJump = null)
        {
            if (string.IsNullOrWhiteSpace(alias))
                throw new ArgumentException("Host alias must not be empty.", nameof(alias));

            OpenSshHostEntry? existing = HostBlocks.FirstOrDefault(
                b => string.Equals(b.Alias, alias.Trim(), StringComparison.OrdinalIgnoreCase));

            if (existing == null)
            {
                existing = new OpenSshHostEntry { Alias = alias.Trim() };
                existing.RawLines.Add($"Host {alias.Trim()}");
                HostBlocks.Add(existing);
            }

            existing.HostName = hostName;
            existing.Port = port;
            existing.User = user;
            existing.IdentityFile = identityFile;
            existing.ProxyJump = proxyJump;

            SetOrReplaceDirective(existing.RawLines, "HostName", hostName);
            if (port > 0 && port != 22)
            {
                SetOrReplaceDirective(existing.RawLines, "Port", port.ToString());
            }
            if (!string.IsNullOrWhiteSpace(user))
            {
                SetOrReplaceDirective(existing.RawLines, "User", user);
            }
            if (!string.IsNullOrWhiteSpace(identityFile))
            {
                SetOrReplaceDirective(existing.RawLines, "IdentityFile", identityFile);
            }
            if (!string.IsNullOrWhiteSpace(proxyJump))
            {
                SetOrReplaceDirective(existing.RawLines, "ProxyJump", proxyJump);
            }
        }

        public string Render()
        {
            var lines = new List<string>();
            lines.AddRange(PreambleLines);
            foreach (OpenSshHostEntry block in HostBlocks)
            {
                if (lines.Count > 0 && !string.IsNullOrWhiteSpace(lines[^1]))
                {
                    lines.Add(string.Empty);
                }
                lines.AddRange(block.RawLines);
            }
            return string.Join(Environment.NewLine, lines).TrimEnd() + Environment.NewLine;
        }

        public void SaveAtomically(string path)
        {
            string? dir = Path.GetDirectoryName(path);
            if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir))
            {
                Directory.CreateDirectory(dir);
            }

            string rendered = Render();
            string tempPath = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
            File.WriteAllText(tempPath, rendered, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));

            if (File.Exists(path))
            {
                File.Replace(tempPath, path, path + ".bak", ignoreMetadataErrors: true);
            }
            else
            {
                File.Move(tempPath, path);
            }
        }

        private static void SetOrReplaceDirective(List<string> lines, string key, string value)
        {
            for (int i = 1; i < lines.Count; i++)
            {
                string trimmed = lines[i].Trim();
                if (IsDirective(trimmed, key, out _))
                {
                    lines[i] = $"    {key} {value}";
                    return;
                }
            }
            lines.Add($"    {key} {value}");
        }

        private static bool IsDirective(string trimmedLine, string key, out string value)
        {
            value = string.Empty;
            if (string.IsNullOrEmpty(trimmedLine) || trimmedLine.StartsWith('#'))
            {
                return false;
            }

            if (trimmedLine.Length <= key.Length || !trimmedLine.StartsWith(key, StringComparison.OrdinalIgnoreCase))
            {
                return false;
            }

            char sep = trimmedLine[key.Length];
            if (sep != ' ' && sep != '\t' && sep != '=')
            {
                return false;
            }

            value = trimmedLine.Substring(key.Length + 1).Trim();
            return true;
        }

        private static string Unquote(string value)
        {
            string v = value.Trim();
            if (v.Length >= 2 && v.StartsWith('"') && v.EndsWith('"'))
            {
                return v.Substring(1, v.Length - 2);
            }
            return v;
        }
    }
}
