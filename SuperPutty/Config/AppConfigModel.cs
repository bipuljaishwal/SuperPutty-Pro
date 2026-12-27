/*
 * Copyright (c) 2009 - 2023 Jim Radford https://www.jimradford.com/
 * Copyright (c) 2026 Bipul Jaishwal (SuperPutty Pro)
 * Licensed under the MIT License (see License.txt).
 */

using System;
using System.Collections.Generic;

namespace SuperPutty.Config
{
    /// <summary>
    /// Versioned JSON configuration schema for SuperPutty Pro.
    /// </summary>
    public sealed class AppConfigModel
    {
        public const int CurrentSchemaVersion = 1;

        public int SchemaVersion { get; set; } = CurrentSchemaVersion;
        public string ThemeMode { get; set; } = "System";
        public bool AutoReconnectEnabled { get; set; } = false;
        public int ReconnectMaxAttempts { get; set; } = 5;
        public int ReconnectBaseDelayMs { get; set; } = 1000;
        public int ReconnectMaxDelayMs { get; set; } = 30000;
        public bool ConfirmMultiLinePasteToProd { get; set; } = true;
        public bool LegacyImportCompleted { get; set; } = false;
        public DateTimeOffset? LegacyImportTimestampUtc { get; set; }
        public string LegacyImportSource { get; set; }
        public Dictionary<string, string> Preferences { get; set; } = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        public List<SavedSnippet> Snippets { get; set; } = new List<SavedSnippet>();
        public List<SessionConfigEntry> Sessions { get; set; } = new List<SessionConfigEntry>();
    }

    public sealed class SavedSnippet
    {
        public string Name { get; set; } = string.Empty;
        public string Description { get; set; } = string.Empty;
        public string CommandText { get; set; } = string.Empty;
        public string Tags { get; set; } = string.Empty;
        public bool AppendNewLine { get; set; } = true;
    }

    public sealed class SessionConfigEntry
    {
        public string SessionId { get; set; } = string.Empty;
        public string SessionName { get; set; } = string.Empty;
        public string Host { get; set; } = string.Empty;
        public int Port { get; set; } = 22;
        public string Protocol { get; set; } = "SSH";
        public string Username { get; set; } = string.Empty;
        public string PuttySession { get; set; } = string.Empty;
        public string ExtraArgs { get; set; } = string.Empty;
        public string ImageKey { get; set; } = string.Empty;
        public string Note { get; set; } = string.Empty;
        public string Tags { get; set; } = string.Empty;
        public string RemotePath { get; set; } = string.Empty;
        public string LocalPath { get; set; } = string.Empty;
        public int SortOrder { get; set; }
    }
}
