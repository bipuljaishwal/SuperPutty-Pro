/*
 * Copyright (c) 2009 - 2023 Jim Radford https://www.jimradford.com/
 * Copyright (c) 2026 Bipul Jaishwal (SuperPutty Pro)
 * Licensed under the MIT License (see License.txt).
 */

using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using SuperPutty.Core.Models;

namespace SuperPutty.Windows.ConPty
{
    public sealed record ResolvedLaunchCommand(string ExecutablePath, IReadOnlyList<string> Arguments)
    {
        public string ToCommandLine()
        {
            var sb = new StringBuilder();
            sb.Append(QuoteArgument(ExecutablePath));
            foreach (string arg in Arguments)
            {
                sb.Append(' ').Append(QuoteArgument(arg));
            }
            return sb.ToString();
        }

        private static string QuoteArgument(string arg)
        {
            if (string.IsNullOrEmpty(arg))
            {
                return "\"\"";
            }

            bool needsQuotes = arg.IndexOfAny(new[] { ' ', '\t', '"' }) >= 0;
            if (!needsQuotes)
            {
                return arg;
            }

            var sb = new StringBuilder();
            sb.Append('"');
            int backslashes = 0;
            foreach (char c in arg)
            {
                if (c == '\\')
                {
                    backslashes++;
                }
                else if (c == '"')
                {
                    sb.Append('\\', backslashes * 2 + 1).Append('"');
                    backslashes = 0;
                }
                else
                {
                    if (backslashes > 0)
                    {
                        sb.Append('\\', backslashes);
                        backslashes = 0;
                    }
                    sb.Append(c);
                }
            }
            if (backslashes > 0)
            {
                sb.Append('\\', backslashes * 2);
            }
            sb.Append('"');
            return sb.ToString();
        }
    }

    /// <summary>
    /// Builds safe ConPTY launch commands for OpenSSH (with ProxyJump, OpenSSH Agent, and FIDO2 keys),
    /// PowerShell 7, WSL2, and Git Bash. Never emits password CLI arguments.
    /// </summary>
    public static class ProfileCommandBuilder
    {
        public static ResolvedLaunchCommand Build(SessionRecord session, TerminalBackendKind backend)
        {
            if (session == null) throw new ArgumentNullException(nameof(session));

            return backend switch
            {
                TerminalBackendKind.ConPtyOpenSsh => BuildOpenSshCommand(session),
                TerminalBackendKind.ConPtyPowerShell => BuildPowerShellCommand(),
                TerminalBackendKind.ConPtyWsl => BuildWslCommand(session),
                TerminalBackendKind.ConPtyGitBash => BuildGitBashCommand(),
                _ => throw new NotSupportedException($"Backend {backend} is not a ConPTY profile.")
            };
        }

        public static ResolvedLaunchCommand BuildOpenSshCommand(SessionRecord session)
        {
            string sshExe = ResolveOpenSshPath();
            var args = new List<string>();

            if (session.Port > 0 && session.Port != 22)
            {
                args.Add("-p");
                args.Add(session.Port.ToString());
            }

            if (!string.IsNullOrWhiteSpace(session.SshAuth.ProxyJump))
            {
                args.Add("-J");
                args.Add(session.SshAuth.ProxyJump.Trim());
            }

            if (!string.IsNullOrWhiteSpace(session.SshAuth.IdentityFilePath))
            {
                args.Add("-i");
                args.Add(session.SshAuth.IdentityFilePath.Trim());
                args.Add("-o");
                args.Add("IdentitiesOnly=yes");
            }
            else if (session.SshAuth.PreferFido2Key)
            {
                string defaultSk = Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
                    ".ssh",
                    "id_ed25519_sk");
                args.Add("-i");
                args.Add(defaultSk);
            }

            if (session.SshAuth.UseOpenSshAgent)
            {
                args.Add("-o");
                args.Add("AddKeysToAgent=no");
            }

            // Append configured tunnels (-L / -R / -D)
            if (session.Tunnels != null)
            {
                foreach (TunnelDefinition tunnel in session.Tunnels)
                {
                    if (!tunnel.AutoStart) continue;
                    string bind = string.IsNullOrWhiteSpace(tunnel.BindAddress) ? "127.0.0.1" : tunnel.BindAddress.Trim();
                    switch (tunnel.Direction)
                    {
                        case TunnelDirection.Local when !string.IsNullOrWhiteSpace(tunnel.TargetHost) && tunnel.TargetPort.HasValue:
                            args.Add("-L");
                            args.Add($"{bind}:{tunnel.BindPort}:{tunnel.TargetHost}:{tunnel.TargetPort.Value}");
                            break;
                        case TunnelDirection.Remote when !string.IsNullOrWhiteSpace(tunnel.TargetHost) && tunnel.TargetPort.HasValue:
                            args.Add("-R");
                            args.Add($"{bind}:{tunnel.BindPort}:{tunnel.TargetHost}:{tunnel.TargetPort.Value}");
                            break;
                        case TunnelDirection.Dynamic:
                            args.Add("-D");
                            args.Add($"{bind}:{tunnel.BindPort}");
                            break;
                    }
                }
            }

            string target = string.IsNullOrWhiteSpace(session.Username)
                ? session.Host.Trim()
                : $"{session.Username.Trim()}@{session.Host.Trim()}";
            args.Add(target);

            return new ResolvedLaunchCommand(sshExe, args);
        }

        public static ResolvedLaunchCommand BuildPowerShellCommand()
        {
            string? pwsh = FindExecutable("pwsh.exe", new[]
            {
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "PowerShell", "7", "pwsh.exe")
            });

            if (pwsh != null)
            {
                return new ResolvedLaunchCommand(pwsh, new[] { "-NoLogo" });
            }

            string winPs = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), "WindowsPowerShell", "v1.0", "powershell.exe");
            return new ResolvedLaunchCommand(winPs, new[] { "-NoLogo" });
        }

        public static ResolvedLaunchCommand BuildWslCommand(SessionRecord session)
        {
            string wslExe = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), "wsl.exe");
            var args = new List<string>();
            if (!string.IsNullOrWhiteSpace(session.Host) &&
                !string.Equals(session.Host, "localhost", StringComparison.OrdinalIgnoreCase))
            {
                args.Add("-d");
                args.Add(session.Host.Trim());
            }
            return new ResolvedLaunchCommand(wslExe, args);
        }

        public static ResolvedLaunchCommand BuildGitBashCommand()
        {
            string? bash = FindExecutable("bash.exe", new[]
            {
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "Git", "bin", "bash.exe"),
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86), "Git", "bin", "bash.exe")
            });

            return new ResolvedLaunchCommand(bash ?? "bash.exe", new[] { "--login", "-i" });
        }

        public static string ResolveOpenSshPath()
        {
            string systemSsh = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), "OpenSSH", "ssh.exe");
            if (File.Exists(systemSsh))
            {
                return systemSsh;
            }
            return FindExecutable("ssh.exe", Array.Empty<string>()) ?? "ssh.exe";
        }

        private static string? FindExecutable(string name, IReadOnlyList<string> preferredPaths)
        {
            foreach (string path in preferredPaths)
            {
                if (File.Exists(path)) return path;
            }

            string? pathEnv = Environment.GetEnvironmentVariable("PATH");
            if (!string.IsNullOrEmpty(pathEnv))
            {
                foreach (string dir in pathEnv.Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries))
                {
                    string candidate = Path.Combine(dir.Trim(), name);
                    if (File.Exists(candidate)) return candidate;
                }
            }
            return null;
        }
    }
}
