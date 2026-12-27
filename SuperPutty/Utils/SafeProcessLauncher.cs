#nullable enable
/*
 * Copyright (c) 2026 Bipul Jaishwal (SuperPutty Pro)
 * Licensed under the MIT License (see License.txt).
 */

using System;
using System.Diagnostics;
using System.Windows.Forms;
using log4net;

namespace SuperPutty.Utils
{
    /// <summary>
    /// Safely opens HTTPS/HTTP URLs or local documentation files on .NET 10
    /// (where ProcessStartInfo.UseShellExecute defaults to false) without throwing unhandled crashes.
    /// </summary>
    public static class SafeProcessLauncher
    {
        private static readonly ILog Log = LogManager.GetLogger(typeof(SafeProcessLauncher));

        public static bool OpenUrlOrFile(IWin32Window? owner, string target, string? friendlyTitle = null)
        {
            if (string.IsNullOrWhiteSpace(target))
            {
                return false;
            }

            try
            {
                Process.Start(new ProcessStartInfo(target)
                {
                    UseShellExecute = true
                });
                return true;
            }
            catch (Exception ex)
            {
                Log.WarnFormat("Failed to open '{0}': {1}", target, SensitiveDataRedactor.Redact(ex.Message));
                MessageBox.Show(
                    owner,
                    $"Could not open:\n{target}\n\n{SensitiveDataRedactor.Redact(ex.Message)}",
                    friendlyTitle ?? "Unable to Open",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Warning);
                return false;
            }
        }
    }
}
