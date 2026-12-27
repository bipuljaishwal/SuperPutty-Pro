using System;
using log4net;
using SuperPutty.Data;
using System.Diagnostics;

namespace SuperPutty.Utils
{
    public static class ExternalApplications
    {
        private static readonly ILog Log = LogManager.GetLogger(typeof(ExternalApplications));

        /// <summary>
        /// Open FileZilla with the session data for SFTP connection (never passes passwords via CLI).
        /// </summary>
        public static void openFileZilla(SessionData session)
        {
            if (!String.IsNullOrEmpty(session.Password))
            {
                Log.Warn("Passing passwords via CLI URLs is disabled in SuperPutty Pro. Configure SSH keys or authenticate interactively in FileZilla.");
            }

            string user = Uri.EscapeDataString(session.Username ?? string.Empty);
            string userPrefix = !String.IsNullOrEmpty(user) ? user + "@" : "";
            string rp = String.IsNullOrEmpty(session.RemotePath) ? "" : session.RemotePath;
            string lp = String.IsNullOrEmpty(session.LocalPath) ? "" : " --local=\"" + session.LocalPath + "\" ";
            string param = "sftp://" + userPrefix + session.Host + ":" + session.Port + rp + lp;

            Log.Debug("Send to FileZilla: " + SuperPuTTY.Settings.FileZillaExe + " params=" + SensitiveDataRedactor.Redact(param));
            Process.Start(new ProcessStartInfo
            {
                FileName = SuperPuTTY.Settings.FileZillaExe,
                Arguments = param,
                UseShellExecute = false
            });
        }

        /// <summary>
        /// Open WinSCP with the session data for SFTP connection (never passes passwords via CLI).
        /// </summary>
        public static void openWinSCP(SessionData session)
        {
            if (!String.IsNullOrEmpty(session.Password))
            {
                Log.Warn("Passing passwords via CLI URLs is disabled in SuperPutty Pro. Configure SSH keys or authenticate interactively in WinSCP.");
            }

            string user = Uri.EscapeDataString(session.Username ?? string.Empty);
            string userPrefix = !String.IsNullOrEmpty(user) ? user + "@" : "";
            string rp = String.IsNullOrEmpty(session.RemotePath) ? "/" : session.RemotePath;
            if (!rp.EndsWith("/", StringComparison.Ordinal))
            {
                rp += "/";
            }
            string lp = String.IsNullOrEmpty(session.LocalPath) ? "" : " -rawsettings localDirectory=\"" + session.LocalPath + "\" ";
            string param = "sftp://" + userPrefix + session.Host + ":" + session.Port + rp + lp;

            Log.Debug("Send to WinSCP: " + SuperPuTTY.Settings.WinSCPExe + " params=" + SensitiveDataRedactor.Redact(param));
            Process.Start(new ProcessStartInfo
            {
                FileName = SuperPuTTY.Settings.WinSCPExe,
                Arguments = param,
                UseShellExecute = false
            });
        }
    }
}
