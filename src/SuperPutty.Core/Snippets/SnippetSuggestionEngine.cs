/*
 * Copyright (c) 2009 - 2023 Jim Radford https://www.jimradford.com/
 * Copyright (c) 2026 Bipul Jaishwal (SuperPutty Pro)
 * Licensed under the MIT License (see License.txt).
 */

using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;

namespace SuperPutty.Core.Snippets
{
    public sealed class SnippetDefinition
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
    }

    public sealed record SnippetSuggestion(
        SnippetDefinition Snippet,
        int Score,
        string MatchReason);

    /// <summary>
    /// Pure, unit-testable suggestion, frecency ranking, placeholder extraction,
    /// and JSON serialization engine for saved terminal snippets.
    /// </summary>
    public static class SnippetSuggestionEngine
    {
        public const int DefaultMinPrefixLength = 2;

        private static readonly Regex VariableRegex =
            new Regex(@"\{\{\s*([a-zA-Z_][a-zA-Z0-9_.-]*)\s*\}\}", RegexOptions.Compiled);

        private static readonly JsonSerializerOptions JsonOptions = new JsonSerializerOptions
        {
            WriteIndented = true,
            PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
            DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
            ReadCommentHandling = JsonCommentHandling.Skip,
            AllowTrailingCommas = true
        };

        public static IReadOnlyList<SnippetSuggestion> Suggest(
            IEnumerable<SnippetDefinition> snippets,
            string? query,
            bool forceAll = false,
            int maxResults = 10,
            DateTimeOffset? nowUtc = null)
        {
            if (snippets == null || maxResults <= 0)
            {
                return Array.Empty<SnippetSuggestion>();
            }

            string q = (query ?? string.Empty).Trim();
            DateTimeOffset now = nowUtc ?? DateTimeOffset.UtcNow;

            if (q.Length == 0)
            {
                if (!forceAll) return Array.Empty<SnippetSuggestion>();
                return snippets
                    .Where(s => s != null && !string.IsNullOrWhiteSpace(s.CommandText))
                    .Select(s => new SnippetSuggestion(s, ScoreFrecency(s, now), "Recent"))
                    .OrderByDescending(x => x.Score)
                    .ThenBy(x => x.Snippet.Name, StringComparer.OrdinalIgnoreCase)
                    .Take(maxResults)
                    .ToList();
            }

            if (!forceAll && q.Length < DefaultMinPrefixLength)
            {
                return Array.Empty<SnippetSuggestion>();
            }

            var results = new List<SnippetSuggestion>();
            foreach (SnippetDefinition s in snippets)
            {
                if (s == null || string.IsNullOrWhiteSpace(s.CommandText)) continue;

                int matchScore = 0;
                string reason = string.Empty;

                if (!string.IsNullOrEmpty(s.Alias) && s.Alias.Equals(q, StringComparison.OrdinalIgnoreCase))
                {
                    matchScore = 1000;
                    reason = "Alias";
                }
                else if (!string.IsNullOrEmpty(s.Alias) && s.Alias.StartsWith(q, StringComparison.OrdinalIgnoreCase))
                {
                    matchScore = 850;
                    reason = "Alias";
                }
                else if (!string.IsNullOrEmpty(s.Name) && s.Name.StartsWith(q, StringComparison.OrdinalIgnoreCase))
                {
                    matchScore = 750;
                    reason = "Name";
                }
                else if (s.CommandText.StartsWith(q, StringComparison.OrdinalIgnoreCase))
                {
                    matchScore = 650;
                    reason = "Command";
                }
                else if (!string.IsNullOrEmpty(s.Name) && s.Name.Contains(q, StringComparison.OrdinalIgnoreCase))
                {
                    matchScore = 500;
                    reason = "Name";
                }
                else if (s.CommandText.Contains(q, StringComparison.OrdinalIgnoreCase))
                {
                    matchScore = 400;
                    reason = "Command";
                }
                else if (!string.IsNullOrEmpty(s.Category) && s.Category.Contains(q, StringComparison.OrdinalIgnoreCase))
                {
                    matchScore = 300;
                    reason = "Category";
                }
                else if (!string.IsNullOrEmpty(s.Tags) && s.Tags.Contains(q, StringComparison.OrdinalIgnoreCase))
                {
                    matchScore = 250;
                    reason = "Tag";
                }
                else if (q.Length >= 3)
                {
                    int fuzzy = ScoreSubsequence(q, s.Name) + ScoreSubsequence(q, s.CommandText);
                    if (fuzzy > 0)
                    {
                        matchScore = Math.Min(220, fuzzy);
                        reason = "Fuzzy";
                    }
                }

                if (matchScore > 0)
                {
                    results.Add(new SnippetSuggestion(s, matchScore + ScoreFrecency(s, now), reason));
                }
            }

            return results
                .OrderByDescending(r => r.Score)
                .ThenBy(r => r.Snippet.Name, StringComparer.OrdinalIgnoreCase)
                .Take(maxResults)
                .ToList();
        }

        public static IReadOnlyList<string> ExtractVariables(string commandText)
        {
            if (string.IsNullOrEmpty(commandText)) return Array.Empty<string>();

            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var ordered = new List<string>();
            foreach (Match m in VariableRegex.Matches(commandText))
            {
                string name = m.Groups[1].Value;
                if (seen.Add(name))
                {
                    ordered.Add(name);
                }
            }
            return ordered;
        }

        public static string RenderCommand(string commandText, IDictionary<string, string> values)
        {
            if (string.IsNullOrEmpty(commandText)) return string.Empty;
            if (values == null) values = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

            var lookup = new Dictionary<string, string>(values, StringComparer.OrdinalIgnoreCase);
            var missing = new List<string>();

            string rendered = VariableRegex.Replace(commandText, m =>
            {
                string name = m.Groups[1].Value;
                if (!lookup.TryGetValue(name, out string? val) || string.IsNullOrEmpty(val))
                {
                    if (!missing.Contains(name, StringComparer.OrdinalIgnoreCase))
                    {
                        missing.Add(name);
                    }
                    return m.Value;
                }
                return val;
            });

            if (missing.Count > 0)
            {
                throw new ArgumentException("Missing required snippet variable(s): " + string.Join(", ", missing));
            }

            return rendered;
        }

        public static string ExportJson(IEnumerable<SnippetDefinition> snippets)
        {
            var payload = new
            {
                schemaVersion = 1,
                exportedUtc = DateTimeOffset.UtcNow,
                snippets = (snippets ?? Enumerable.Empty<SnippetDefinition>()).ToList()
            };
            return JsonSerializer.Serialize(payload, JsonOptions);
        }

        public static List<SnippetDefinition> ImportJson(string json)
        {
            if (string.IsNullOrWhiteSpace(json))
            {
                return new List<SnippetDefinition>();
            }

            using JsonDocument doc = JsonDocument.Parse(json, new JsonDocumentOptions
            {
                CommentHandling = JsonCommentHandling.Skip,
                AllowTrailingCommas = true
            });

            if (doc.RootElement.ValueKind == JsonValueKind.Array)
            {
                return JsonSerializer.Deserialize<List<SnippetDefinition>>(json, JsonOptions) ?? new List<SnippetDefinition>();
            }

            if (doc.RootElement.TryGetProperty("snippets", out JsonElement arr) && arr.ValueKind == JsonValueKind.Array)
            {
                return JsonSerializer.Deserialize<List<SnippetDefinition>>(arr.GetRawText(), JsonOptions) ?? new List<SnippetDefinition>();
            }

            return new List<SnippetDefinition>();
        }

        public static IReadOnlyList<SnippetDefinition> CreateDefaultSnippets()
        {
            return new List<SnippetDefinition>
            {
                new SnippetDefinition
                {
                    Name = "Docker Containers",
                    Alias = "dp",
                    Category = "Docker",
                    Description = "List running Docker containers",
                    CommandText = "docker ps --format 'table {{.Names}}\\t{{.Status}}\\t{{.Ports}}'",
                    Tags = "docker,containers"
                },
                new SnippetDefinition
                {
                    Name = "Disk Usage",
                    Alias = "df",
                    Category = "System",
                    Description = "Show mounted filesystem disk usage",
                    CommandText = "df -h",
                    Tags = "disk,system"
                },
                new SnippetDefinition
                {
                    Name = "Memory Usage",
                    Alias = "fr",
                    Category = "System",
                    Description = "Show RAM and swap usage",
                    CommandText = "free -h",
                    Tags = "ram,memory,system"
                },
                new SnippetDefinition
                {
                    Name = "System Uptime",
                    Alias = "up",
                    Category = "System",
                    Description = "Show server uptime and load average",
                    CommandText = "uptime",
                    Tags = "uptime,load,system"
                },
                new SnippetDefinition
                {
                    Name = "Restart Service",
                    Alias = "sr",
                    Category = "Services",
                    Description = "Restart a systemd service",
                    CommandText = "sudo systemctl restart {{service}}",
                    Tags = "systemd,service",
                    IsDangerous = true
                },
                new SnippetDefinition
                {
                    Name = "Service Status",
                    Alias = "ss",
                    Category = "Services",
                    Description = "Check systemd service status",
                    CommandText = "systemctl status {{service}} --no-pager",
                    Tags = "systemd,service"
                },
                new SnippetDefinition
                {
                    Name = "Tail Logs",
                    Alias = "tl",
                    Category = "Logs",
                    Description = "Follow last 100 lines of a log file",
                    CommandText = "tail -n 100 -f {{logfile}}",
                    Tags = "logs,tail"
                },
                new SnippetDefinition
                {
                    Name = "Nginx Test & Reload",
                    Alias = "nr",
                    Category = "Nginx",
                    Description = "Validate nginx config then reload safely",
                    CommandText = "sudo nginx -t && sudo systemctl reload nginx",
                    Tags = "nginx,web",
                    IsDangerous = true
                }
            };
        }

        private static int ScoreFrecency(SnippetDefinition snippet, DateTimeOffset now)
        {
            int useBonus = Math.Min(120, Math.Max(0, snippet.UseCount) * 8);
            int recencyBonus = 0;
            if (snippet.LastUsedUtc.HasValue)
            {
                double hours = Math.Max(0, (now - snippet.LastUsedUtc.Value).TotalHours);
                if (hours <= 24) recencyBonus = 40;
                else if (hours <= 168) recencyBonus = 20;
                else if (hours <= 720) recencyBonus = 10;
            }
            return useBonus + recencyBonus;
        }

        private static int ScoreSubsequence(string query, string? candidate)
        {
            if (string.IsNullOrEmpty(query) || string.IsNullOrEmpty(candidate)) return 0;
            int qi = 0;
            int score = 0;
            for (int ci = 0; ci < candidate.Length && qi < query.Length; ci++)
            {
                if (char.ToLowerInvariant(candidate[ci]) == char.ToLowerInvariant(query[qi]))
                {
                    score += (ci == 0 || !char.IsLetterOrDigit(candidate[ci - 1])) ? 18 : 8;
                    qi++;
                }
            }
            return qi == query.Length ? score : 0;
        }
    }
}
