/*
 * Copyright (c) 2009 - 2023 Jim Radford https://www.jimradford.com/
 * Copyright (c) 2026 Bipul Jaishwal (SuperPutty Pro)
 * Licensed under the MIT License (see License.txt).
 */

#nullable enable
using System;
using SuperPutty.Core.Abstractions;
using SuperPutty.Core.Security;

namespace SuperPutty.Utils
{
    /// <summary>
    /// Lightweight static facade allowing UI panels to record redacted activity audit events
    /// without tight coupling to frmSuperPutty or SQLite.
    /// </summary>
    public static class ActivityAudit
    {
        public static IAuditLogStore? Store { get; set; }

        public static void Log(
            AuditEventType eventType,
            string? serverKey,
            string? serverName,
            string? environment,
            string? remoteUser,
            string summary,
            string payload,
            bool success = true,
            long? bytes = null,
            string? sha256 = null)
        {
            IAuditLogStore? store = Store;
            if (store == null) return;

            try
            {
                var record = new AuditEventRecord(
                    Id: 0,
                    TimestampUtc: DateTimeOffset.UtcNow,
                    EventType: eventType,
                    ServerKey: CoreSecretRedactor.Redact(serverKey ?? string.Empty),
                    ServerName: CoreSecretRedactor.Redact(serverName ?? string.Empty),
                    Environment: environment ?? string.Empty,
                    RemoteUser: CoreSecretRedactor.Redact(remoteUser ?? string.Empty),
                    LocalUser: Environment.UserName,
                    Summary: CoreSecretRedactor.Redact(summary ?? string.Empty),
                    Payload: CoreSecretRedactor.Redact(payload ?? string.Empty),
                    Success: success,
                    Bytes: bytes,
                    Sha256: sha256);

                _ = System.Threading.Tasks.Task.Run(() =>
                {
                    try { store.Record(record); } catch { }
                });
            }
            catch
            {
                // Audit logging must never disrupt interactive workflows.
            }
        }
    }
}
