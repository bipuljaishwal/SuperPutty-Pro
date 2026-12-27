/*
 * Copyright (c) 2009 - 2023 Jim Radford https://www.jimradford.com/
 * Copyright (c) 2026 Bipul Jaishwal (SuperPutty Pro)
 * Licensed under the MIT License (see License.txt).
 */

using System;
using System.Collections.Generic;
using System.Linq;

namespace SuperPutty.Utils
{
    public sealed class ParsedPaletteQuery
    {
        public List<string> RequiredTags { get; } = new List<string>();
        public string TextQuery { get; set; } = string.Empty;
    }

    /// <summary>
    /// Fast fuzzy string matcher supporting #tag filters for the Ctrl+K Command Palette.
    /// </summary>
    public static class FuzzyMatcher
    {
        public static ParsedPaletteQuery ParseQuery(string rawQuery)
        {
            var parsed = new ParsedPaletteQuery();
            if (string.IsNullOrWhiteSpace(rawQuery))
            {
                return parsed;
            }

            var textTokens = new List<string>();
            string[] tokens = rawQuery.Split(new[] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries);
            foreach (string token in tokens)
            {
                if (token.Length > 1 && token[0] == '#')
                {
                    parsed.RequiredTags.Add(token.Substring(1));
                }
                else
                {
                    textTokens.Add(token);
                }
            }

            parsed.TextQuery = string.Join(" ", textTokens);
            return parsed;
        }

        public static bool MatchesTags(string itemTagsCsv, IReadOnlyList<string> requiredTags)
        {
            if (requiredTags == null || requiredTags.Count == 0)
            {
                return true;
            }

            if (string.IsNullOrWhiteSpace(itemTagsCsv))
            {
                return false;
            }

            string[] itemTags = itemTagsCsv.Split(new[] { ',', ';', ' ' }, StringSplitOptions.RemoveEmptyEntries);
            foreach (string req in requiredTags)
            {
                bool found = false;
                foreach (string tag in itemTags)
                {
                    string cleanTag = tag.Trim().TrimStart('#');
                    if (cleanTag.IndexOf(req, StringComparison.OrdinalIgnoreCase) >= 0)
                    {
                        found = true;
                        break;
                    }
                }
                if (!found)
                {
                    return false;
                }
            }
            return true;
        }

        /// <summary>
        /// Computes a fuzzy match score (&gt;= 0 on match, -1 on no match). Higher is better.
        /// </summary>
        public static int Score(string candidate, string query)
        {
            if (string.IsNullOrWhiteSpace(query))
            {
                return 0;
            }

            if (string.IsNullOrEmpty(candidate))
            {
                return -1;
            }

            string cand = candidate;
            string q = query.Trim();

            if (string.Equals(cand, q, StringComparison.OrdinalIgnoreCase))
            {
                return 10000;
            }

            if (cand.StartsWith(q, StringComparison.OrdinalIgnoreCase))
            {
                return 8000 - Math.Min(cand.Length, 200);
            }

            int substringIdx = cand.IndexOf(q, StringComparison.OrdinalIgnoreCase);
            if (substringIdx >= 0)
            {
                bool atBoundary = substringIdx == 0 || IsBoundary(cand[substringIdx - 1]);
                return (atBoundary ? 6000 : 4000) - substringIdx * 4 - Math.Min(cand.Length, 200);
            }

            // Subsequence fuzzy score
            int qi = 0;
            int score = 1000;
            int consecutive = 0;
            int lastMatchIdx = -2;

            for (int ci = 0; ci < cand.Length && qi < q.Length; ci++)
            {
                if (char.ToUpperInvariant(cand[ci]) == char.ToUpperInvariant(q[qi]))
                {
                    if (ci == lastMatchIdx + 1)
                    {
                        consecutive++;
                        score += 25 * consecutive;
                    }
                    else
                    {
                        consecutive = 0;
                        if (ci == 0 || IsBoundary(cand[ci - 1]))
                        {
                            score += 40;
                        }
                        else if (lastMatchIdx >= 0)
                        {
                            score -= Math.Min((ci - lastMatchIdx - 1) * 3, 40);
                        }
                    }

                    lastMatchIdx = ci;
                    qi++;
                }
            }

            return qi == q.Length ? Math.Max(score - Math.Min(cand.Length, 100), 1) : -1;
        }

        public static bool RequiresProductionConfirmation(bool isProductionSession, string commandText)
        {
            if (string.IsNullOrEmpty(commandText))
            {
                return false;
            }

            bool isMultiLine = commandText.Contains('\n') || commandText.Contains('\r');
            return isProductionSession && isMultiLine;
        }

        private static bool IsBoundary(char c)
        {
            return c == ' ' || c == '/' || c == '\\' || c == '-' || c == '_' || c == '.' || c == ':' || c == '#';
        }
    }
}
