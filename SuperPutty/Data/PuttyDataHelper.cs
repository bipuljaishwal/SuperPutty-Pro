using System;
using System.Collections.Generic;
using Microsoft.Win32;
using System.Web;
using log4net;
using System.Xml;
using System.IO;
using System.Linq;
using SuperPutty.Utils;

namespace SuperPutty.Data
{
    /// <summary>Helper methods used mostly for importing settings and session data from other applications</summary>
    public class PuttyDataHelper
    {
        public static readonly ILog Log = LogManager.GetLogger(typeof(PuttyDataHelper));

        public const string SessionDefaultSettings = "Default Settings";
        public const string SessionEmptySettings = "";

        public static RegistryKey RootAppKey
        {
            get
            {
                RegistryKey key = SuperPuTTY.IsKiTTY
                    ? Registry.CurrentUser.OpenSubKey(@"Software\9bis.com\KiTTY\Sessions")
                    : Registry.CurrentUser.OpenSubKey(@"Software\SimonTatham\PuTTY\Sessions");
                return key;
            }
        }
        public static List<string> GetSessionNames()
        {
            List<string> names = new List<string> {SessionEmptySettings};
            RegistryKey key = RootAppKey;
            if (key != null)
            {
                string[] savedSessionNames = key.GetSubKeyNames();
                names.AddRange(savedSessionNames.Select(HttpUtility.UrlDecode));
            }

            if (!names.Contains(SessionDefaultSettings))
            {
                names.Insert(1, SessionDefaultSettings);
            }

            return names;
        }

        /// <summary>
        /// Writes PuTTY/KiTTY Colour2 (Default Background) and Colour0 (Default Foreground) in "R,G,B" format.
        /// Passing null for either color resets that slot to PuTTY's standard default (black bg / light-gray fg).
        /// Returns the number of registry profiles updated.
        /// </summary>
        public static int ApplyColorsToPuttyProfiles(System.Drawing.Color? background, System.Drawing.Color? foreground, bool allProfiles)
        {
            string rootPath = SuperPuTTY.IsKiTTY
                ? @"Software\9bis.com\KiTTY\Sessions"
                : @"Software\SimonTatham\PuTTY\Sessions";

            string bgVal = background.HasValue
                ? $"{background.Value.R},{background.Value.G},{background.Value.B}"
                : "0,0,0";
            string fgVal = foreground.HasValue
                ? $"{foreground.Value.R},{foreground.Value.G},{foreground.Value.B}"
                : "187,187,187";

            int updated = 0;
            using (RegistryKey root = Registry.CurrentUser.CreateSubKey(rootPath))
            {
                if (root == null) return 0;

                string[] targets = allProfiles
                    ? root.GetSubKeyNames()
                    : new[] { HttpUtility.UrlEncode(SessionDefaultSettings).Replace("+", "%20") };

                foreach (string subName in targets)
                {
                    using (RegistryKey sk = allProfiles ? root.OpenSubKey(subName, writable: true) : root.CreateSubKey(subName))
                    {
                        if (sk == null) continue;
                        sk.SetValue("Colour2", bgVal, RegistryValueKind.String);
                        sk.SetValue("Colour3", bgVal, RegistryValueKind.String);
                        sk.SetValue("Colour0", fgVal, RegistryValueKind.String);
                        updated++;
                    }
                }
            }
            return updated;
        }

        public static List<SessionData> GetAllSessionsFromPuTTY()
        {
            List<SessionData> sessions = new List<SessionData>();

            RegistryKey key = RootAppKey;
            if (key != null)
            {
                string[] savedSessionNames = key.GetSubKeyNames();
                foreach (string keyName in savedSessionNames)
                {
                    RegistryKey sessionKey = key.OpenSubKey(keyName);
                    if (sessionKey != null)
                    {
                        SessionData session = new SessionData
                        {
                            Host = (string) sessionKey.GetValue("HostName", ""),
                            Port = (int) sessionKey.GetValue("PortNumber", 22),
                            Proto =
                                (ConnectionProtocol)
                                    Enum.Parse(typeof (ConnectionProtocol),
                                        (string) sessionKey.GetValue("Protocol", "SSH"), true),
                            PuttySession = (string) sessionKey.GetValue("PuttySession", HttpUtility.UrlDecode(keyName)),
                            SessionName = HttpUtility.UrlDecode(keyName),
                            Username = (string) sessionKey.GetValue("UserName", "")
                        };
                        sessions.Add(session);
                    }
                }
            }

            return sessions;
        }

        public static List<SessionData> GetAllSessionsFromPuTTYCM(string fileExport)
        {
            List<SessionData> sessions = new List<SessionData>();

            if (fileExport == null || !File.Exists(fileExport))
            {
                return sessions;
            }

            XmlDocument doc = SafeXml.LoadDocument(fileExport);


            XmlNodeList connections = doc.DocumentElement.SelectNodes("//connection[@type='PuTTY']");
            foreach (XmlElement connection in connections)
            {
                List<string> folders = new List<string>();
                XmlElement node = connection.ParentNode as XmlElement;
                while (node != null && node.Name != "root")
                {
                    if (node.Name == "container" && node.GetAttribute("type") == "folder")
                    {
                        folders.Add(node.GetAttribute("name"));
                    }
                    node = node.ParentNode as XmlElement;
                }
                folders.Reverse();
                string parentPath = string.Join("/", folders.ToArray());

                XmlElement info = (XmlElement)connection.SelectSingleNode("connection_info");
                XmlElement login = (XmlElement)connection.SelectSingleNode("login");

                SessionData session = new SessionData
                {
                    SessionName = info.SelectSingleNode("name").InnerText,
                    Host = info.SelectSingleNode("host").InnerText,
                    Port = Convert.ToInt32(info.SelectSingleNode("port").InnerText),
                    Proto =
                        (ConnectionProtocol)
                            Enum.Parse(typeof (ConnectionProtocol), info.SelectSingleNode("protocol").InnerText),
                    PuttySession = info.SelectSingleNode("session").InnerText
                };
                session.SessionId = string.IsNullOrEmpty(parentPath) 
                    ? session.SessionName 
                    : SessionData.CombineSessionIds(parentPath, session.SessionName);
                session.Username = login.SelectSingleNode("login").InnerText;

                sessions.Add(session);
            }

            return sessions;
        }
    }
}
