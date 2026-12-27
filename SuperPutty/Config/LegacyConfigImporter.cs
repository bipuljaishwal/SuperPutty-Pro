/*
 * Copyright (c) 2009 - 2023 Jim Radford https://www.jimradford.com/
 * Copyright (c) 2026 Bipul Jaishwal (SuperPutty Pro)
 * Licensed under the MIT License (see License.txt).
 */

using System;
using System.Collections.Generic;
using System.IO;
using System.Xml;
using log4net;
using Microsoft.Win32;
using SuperPutty.Data;
using SuperPutty.Utils;

namespace SuperPutty.Config
{
    /// <summary>
    /// Performs a non-destructive, one-way import of legacy SuperPuTTY XML settings,
    /// Sessions.XML, and registry theme preference into the versioned JSON configuration.
    /// </summary>
    public static class LegacyConfigImporter
    {
        private static readonly ILog Log = LogManager.GetLogger(typeof(LegacyConfigImporter));

        private const string LegacyThemeRegPath = @"Software\BJ\SuperPuTTY\Settings";
        private const string LegacyThemeRegValue = "UiTheme";

        /// <summary>
        /// Imports legacy files once into the target JSON config if not already completed.
        /// Never modifies or deletes legacy source files.
        /// </summary>
        public static bool ImportIfNeeded(
            AppConfigModel config,
            string legacySessionsXmlPath,
            string legacySettingsXmlPath,
            bool readRegistryTheme = true)
        {
            if (config == null)
            {
                throw new ArgumentNullException(nameof(config));
            }

            if (config.LegacyImportCompleted)
            {
                return false;
            }

            var sources = new List<string>();

            if (!string.IsNullOrWhiteSpace(legacySessionsXmlPath) && File.Exists(legacySessionsXmlPath))
            {
                int count = ImportSessionsXml(config, legacySessionsXmlPath);
                sources.Add($"Sessions.XML({count})");
            }

            if (!string.IsNullOrWhiteSpace(legacySettingsXmlPath) && File.Exists(legacySettingsXmlPath))
            {
                int count = ImportLegacySettingsXml(config, legacySettingsXmlPath);
                sources.Add($"LegacySettings({count})");
            }

            if (readRegistryTheme)
            {
                string theme = TryReadLegacyRegistryTheme();
                if (!string.IsNullOrWhiteSpace(theme))
                {
                    config.ThemeMode = theme;
                    sources.Add("RegistryTheme");
                }
            }

            config.LegacyImportCompleted = true;
            config.LegacyImportTimestampUtc = DateTimeOffset.UtcNow;
            config.LegacyImportSource = sources.Count > 0 ? string.Join(", ", sources) : "None";
            config.SchemaVersion = AppConfigModel.CurrentSchemaVersion;

            Log.InfoFormat("Completed one-way legacy config import. Sources={0}", config.LegacyImportSource);
            return sources.Count > 0;
        }

        public static int ImportSessionsXml(AppConfigModel config, string sessionsXmlPath)
        {
            List<SessionData> legacySessions = SessionData.LoadSessionsFromFile(sessionsXmlPath);
            int imported = 0;

            foreach (SessionData session in legacySessions)
            {
                if (session == null || string.IsNullOrWhiteSpace(session.SessionId))
                {
                    continue;
                }

                // Never carry inline -pw secrets into the new JSON store.
                string sanitizedExtraArgs = CommandLineOptions.replacePassword(session.ExtraArgs, string.Empty).Trim();

                config.Sessions.Add(new SessionConfigEntry
                {
                    SessionId = session.SessionId,
                    SessionName = session.SessionName ?? SessionData.GetSessionNameFromId(session.SessionId),
                    Host = session.Host ?? string.Empty,
                    Port = session.Port,
                    Protocol = session.Proto.ToString(),
                    Username = session.Username ?? string.Empty,
                    PuttySession = session.PuttySession ?? string.Empty,
                    ExtraArgs = sanitizedExtraArgs,
                    ImageKey = session.ImageKey ?? string.Empty,
                    Note = session.Note ?? string.Empty,
                    Tags = session.Tags ?? string.Empty,
                    RemotePath = session.RemotePath ?? string.Empty,
                    LocalPath = session.LocalPath ?? string.Empty,
                    SortOrder = session.SortOrder
                });
                imported++;
            }

            return imported;
        }

        public static int ImportLegacySettingsXml(AppConfigModel config, string settingsXmlPath)
        {
            XmlDocument doc = SafeXml.LoadDocument(settingsXmlPath);
            XmlElement root = doc.DocumentElement;
            if (root == null)
            {
                return 0;
            }

            int imported = 0;
            foreach (XmlNode node in root.ChildNodes)
            {
                if (node.NodeType != XmlNodeType.Element)
                {
                    continue;
                }

                // Skip sensitive settings and machine-nested blocks; import top-level roaming settings safely.
                if (node.HasChildNodes && node.FirstChild != null && node.FirstChild.NodeType == XmlNodeType.Element)
                {
                    continue;
                }

                string key = node.Name;
                if (SensitiveDataRedactor.IsSensitiveSettingName(key) ||
                    string.Equals(key, "AllowPlainTextPuttyPasswordArg", StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                config.Preferences[key] = node.InnerText ?? string.Empty;
                imported++;
            }

            return imported;
        }

        private static string TryReadLegacyRegistryTheme()
        {
            try
            {
                using (RegistryKey key = Registry.CurrentUser.OpenSubKey(LegacyThemeRegPath))
                {
                    return key?.GetValue(LegacyThemeRegValue)?.ToString();
                }
            }
            catch
            {
                return null;
            }
        }
    }
}
