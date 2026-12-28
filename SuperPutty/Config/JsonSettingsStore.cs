/*
 * Copyright (c) 2009 - 2023 Jim Radford https://www.jimradford.com/
 * Copyright (c) 2026 Bipul Jaishwal (SuperPutty Pro)
 * Licensed under the MIT License (see License.txt).
 */

using System;
using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;
using log4net;
using SuperPutty.Utils;

namespace SuperPutty.Config
{
    /// <summary>
    /// Atomic, versioned JSON persistence layer for SuperPutty Pro settings.
    /// </summary>
    public sealed class JsonSettingsStore
    {
        private static readonly ILog Log = LogManager.GetLogger(typeof(JsonSettingsStore));

        public const string DefaultConfigFileName = "superputty-pro.config.json";

        private static readonly JsonSerializerOptions SerializerOptions = new JsonSerializerOptions
        {
            WriteIndented = true,
            PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
            DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
            ReadCommentHandling = JsonCommentHandling.Skip,
            AllowTrailingCommas = true
        };

        public string FilePath { get; }

        public JsonSettingsStore(string filePath)
        {
            if (string.IsNullOrWhiteSpace(filePath))
            {
                throw new ArgumentException("Config file path must not be empty.", nameof(filePath));
            }
            this.FilePath = filePath;
        }

        public static string GetDefaultConfigPath(string settingsFolder)
        {
            string baseDir = !string.IsNullOrWhiteSpace(settingsFolder)
                ? settingsFolder
                : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "SuperPuttyPro");
            return Path.Combine(baseDir, DefaultConfigFileName);
        }

        public AppConfigModel LoadOrCreate()
        {
            if (!File.Exists(FilePath))
            {
                return CreateDefaultConfig();
            }

            try
            {
                string json = File.ReadAllText(FilePath);
                AppConfigModel config = JsonSerializer.Deserialize<AppConfigModel>(json, SerializerOptions);
                if (config == null)
                {
                    Log.WarnFormat("JSON settings file was empty, creating defaults: {0}", FilePath);
                    return CreateDefaultConfig();
                }

                NormalizeConfig(config);
                return config;
            }
            catch (Exception ex)
            {
                Log.Error($"Failed to load JSON settings from {FilePath}: {SensitiveDataRedactor.Redact(ex.Message)}");
                return CreateDefaultConfig();
            }
        }

        public void Save(AppConfigModel config)
        {
            if (config == null)
            {
                throw new ArgumentNullException(nameof(config));
            }

            NormalizeConfig(config);

            string directory = Path.GetDirectoryName(FilePath);
            if (!string.IsNullOrEmpty(directory) && !Directory.Exists(directory))
            {
                Directory.CreateDirectory(directory);
            }

            string json = JsonSerializer.Serialize(config, SerializerOptions);
            string tempPath = FilePath + "." + Guid.NewGuid().ToString("N") + ".tmp";
            string backupPath = FilePath + ".bak";

            try
            {
                File.WriteAllText(tempPath, json);
                if (File.Exists(FilePath))
                {
                    File.Replace(tempPath, FilePath, backupPath, ignoreMetadataErrors: true);
                }
                else
                {
                    File.Move(tempPath, FilePath);
                }
            }
            catch
            {
                try
                {
                    if (File.Exists(tempPath))
                    {
                        File.Delete(tempPath);
                    }
                }
                catch
                {
                }
                throw;
            }
        }

        public static AppConfigModel CreateDefaultConfig()
        {
            return new AppConfigModel
            {
                SchemaVersion = AppConfigModel.CurrentSchemaVersion,
                ThemeMode = "System",
                AutoReconnectEnabled = false,
                ReconnectMaxAttempts = 5,
                ReconnectBaseDelayMs = 1000,
                ReconnectMaxDelayMs = 30000,
                ConfirmMultiLinePasteToProd = true,
                CrashRecoveryEnabled = true,
                CrashRecoveryIntervalSeconds = 30
            };
        }

        private static void NormalizeConfig(AppConfigModel config)
        {
            if (config.SchemaVersion <= 0)
            {
                config.SchemaVersion = AppConfigModel.CurrentSchemaVersion;
            }
            if (config.ReconnectMaxAttempts < 0)
            {
                config.ReconnectMaxAttempts = 0;
            }
            if (config.ReconnectBaseDelayMs < 100)
            {
                config.ReconnectBaseDelayMs = 1000;
            }
            if (config.ReconnectMaxDelayMs < config.ReconnectBaseDelayMs)
            {
                config.ReconnectMaxDelayMs = Math.Max(config.ReconnectBaseDelayMs, 30000);
            }
            if (config.CrashRecoveryIntervalSeconds < 5)
            {
                config.CrashRecoveryIntervalSeconds = 30;
            }
            if (config.Preferences == null)
            {
                config.Preferences = new System.Collections.Generic.Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            }
            if (config.Snippets == null)
            {
                config.Snippets = new System.Collections.Generic.List<SavedSnippet>();
            }
            if (config.Sessions == null)
            {
                config.Sessions = new System.Collections.Generic.List<SessionConfigEntry>();
            }
        }
    }
}
