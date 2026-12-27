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
using System.Threading;
using System.Threading.Tasks;
using SuperPutty.Core.Abstractions;
using SuperPutty.Core.Models;

namespace SuperPutty.Core.Storage
{
    public sealed class JsonSessionRepository : ISessionRepository
    {
        private readonly string _filePath;
        private readonly SemaphoreSlim _gate = new SemaphoreSlim(1, 1);

        private static readonly JsonSerializerOptions JsonOptions = new JsonSerializerOptions
        {
            WriteIndented = true,
            PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
            Converters = { new JsonStringEnumConverter() }
        };

        public JsonSessionRepository(string filePath)
        {
            if (string.IsNullOrWhiteSpace(filePath))
                throw new ArgumentException("File path must not be empty.", nameof(filePath));
            _filePath = filePath;
        }

        public async Task<IReadOnlyList<SessionRecord>> GetAllAsync(CancellationToken cancellationToken = default)
        {
            await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
            try
            {
                return await LoadUnlockedAsync(cancellationToken).ConfigureAwait(false);
            }
            finally
            {
                _gate.Release();
            }
        }

        public async Task<SessionRecord?> GetByIdAsync(string sessionId, CancellationToken cancellationToken = default)
        {
            var all = await GetAllAsync(cancellationToken).ConfigureAwait(false);
            return all.FirstOrDefault(s => string.Equals(s.SessionId, sessionId, StringComparison.OrdinalIgnoreCase));
        }

        public async Task<IReadOnlyList<SessionRecord>> SearchByTagAsync(string tag, CancellationToken cancellationToken = default)
        {
            if (string.IsNullOrWhiteSpace(tag))
            {
                return await GetAllAsync(cancellationToken).ConfigureAwait(false);
            }

            string clean = tag.Trim().TrimStart('#');
            var all = await GetAllAsync(cancellationToken).ConfigureAwait(false);
            return all.Where(s => s.Tags.Any(t => string.Equals(t.Trim().TrimStart('#'), clean, StringComparison.OrdinalIgnoreCase))).ToList();
        }

        public async Task UpsertAsync(SessionRecord session, CancellationToken cancellationToken = default)
        {
            if (session == null) throw new ArgumentNullException(nameof(session));

            await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
            try
            {
                var list = await LoadUnlockedAsync(cancellationToken).ConfigureAwait(false);
                int idx = list.FindIndex(s => string.Equals(s.SessionId, session.SessionId, StringComparison.OrdinalIgnoreCase));
                if (idx >= 0)
                {
                    list[idx] = session;
                }
                else
                {
                    list.Add(session);
                }
                await SaveUnlockedAsync(list, cancellationToken).ConfigureAwait(false);
            }
            finally
            {
                _gate.Release();
            }
        }

        public async Task DeleteAsync(string sessionId, CancellationToken cancellationToken = default)
        {
            await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
            try
            {
                var list = await LoadUnlockedAsync(cancellationToken).ConfigureAwait(false);
                list.RemoveAll(s => string.Equals(s.SessionId, sessionId, StringComparison.OrdinalIgnoreCase));
                await SaveUnlockedAsync(list, cancellationToken).ConfigureAwait(false);
            }
            finally
            {
                _gate.Release();
            }
        }

        private async Task<List<SessionRecord>> LoadUnlockedAsync(CancellationToken cancellationToken)
        {
            if (!File.Exists(_filePath))
            {
                return new List<SessionRecord>();
            }

            string json = await File.ReadAllTextAsync(_filePath, cancellationToken).ConfigureAwait(false);
            return JsonSerializer.Deserialize<List<SessionRecord>>(json, JsonOptions) ?? new List<SessionRecord>();
        }

        private async Task SaveUnlockedAsync(List<SessionRecord> sessions, CancellationToken cancellationToken)
        {
            string? dir = Path.GetDirectoryName(_filePath);
            if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir))
            {
                Directory.CreateDirectory(dir);
            }

            string json = JsonSerializer.Serialize(sessions, JsonOptions);
            string tempPath = _filePath + "." + Guid.NewGuid().ToString("N") + ".tmp";
            await File.WriteAllTextAsync(tempPath, json, cancellationToken).ConfigureAwait(false);

            if (File.Exists(_filePath))
            {
                File.Replace(tempPath, _filePath, _filePath + ".bak", ignoreMetadataErrors: true);
            }
            else
            {
                File.Move(tempPath, _filePath);
            }
        }
    }
}
