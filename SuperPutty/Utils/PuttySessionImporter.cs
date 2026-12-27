/*
 * Copyright (c) 2026 Bipul Jaishwal
 * Licensed under the MIT License (see License.txt).
 */

using System;
using System.Collections.Generic;
using Microsoft.Win32;
using SuperPutty.Data;

namespace SuperPutty.Utils
{
    /// <summary>
    /// Reads saved sessions directly from PuTTY's Windows Registry key
    /// (HKCU\Software\SimonTatham\PuTTY\Sessions) for one-click import into SuperPutty Pro.
    /// </summary>
    public static class PuttySessionImporter
    {
        private const string PuttySessionsKey = @"Software\SimonTatham\PuTTY\Sessions";

        public static List<SessionData> ReadPuttySessions()
        {
            List<SessionData> results = new List<SessionData>();

            try
            {
                using (RegistryKey root = Registry.CurrentUser.OpenSubKey(PuttySessionsKey))
                {
                    if (root == null)
                    {
                        return results;
                    }

                    foreach (string encodedName in root.GetSubKeyNames())
                    {
                        string decodedName = Uri.UnescapeDataString(encodedName ?? string.Empty);
                        if (string.IsNullOrWhiteSpace(decodedName) ||
                            string.Equals(decodedName, "Default Settings", StringComparison.OrdinalIgnoreCase))
                        {
                            continue;
                        }

                        using (RegistryKey itemKey = root.OpenSubKey(encodedName))
                        {
                            if (itemKey == null)
                            {
                                continue;
                            }

                            string host = Convert.ToString(itemKey.GetValue("HostName", string.Empty)) ?? string.Empty;
                            string user = Convert.ToString(itemKey.GetValue("UserName", string.Empty)) ?? string.Empty;
                            string protoRaw = Convert.ToString(itemKey.GetValue("Protocol", "ssh")) ?? "ssh";

                            int port = 22;
                            object portObj = itemKey.GetValue("PortNumber");
                            if (portObj != null)
                            {
                                int parsedPort;
                                if (int.TryParse(portObj.ToString(), out parsedPort) && parsedPort > 0 && parsedPort <= 65535)
                                {
                                    port = parsedPort;
                                }
                            }

                            ConnectionProtocol proto = MapProtocol(protoRaw);

                            SessionData session = new SessionData
                            {
                                SessionName = decodedName,
                                SessionId = decodedName,
                                Host = host,
                                Port = port,
                                Proto = proto,
                                Username = user,
                                PuttySession = decodedName,
                                ImageKey = "computer"
                            };

                            results.Add(session);
                        }
                    }
                }
            }
            catch
            {
                // Return any sessions read before the error.
            }

            results.Sort((a, b) => string.Compare(a.SessionName, b.SessionName, StringComparison.OrdinalIgnoreCase));
            return results;
        }

        private static ConnectionProtocol MapProtocol(string protoRaw)
        {
            string p = (protoRaw ?? string.Empty).Trim().ToLowerInvariant();
            switch (p)
            {
                case "telnet":
                    return ConnectionProtocol.Telnet;
                case "rlogin":
                    return ConnectionProtocol.Rlogin;
                case "raw":
                    return ConnectionProtocol.Raw;
                case "serial":
                    return ConnectionProtocol.Serial;
                default:
                    return ConnectionProtocol.SSH;
            }
        }
    }
}
