using System;
using System.Linq;
using SuperPutty.Data;
using log4net;
using System.Diagnostics;
using System.IO;
using System.Text.RegularExpressions;

namespace SuperPutty.Utils
{
    public class PuttyStartInfo
    {
        private static readonly ILog Log = LogManager.GetLogger(typeof(PuttyStartInfo));

        private static readonly Regex regExEnvVars = new Regex(@"(%\w+%)");

        /// <summary>
        /// Gets or sets whether opt-in plaintext -pw arguments are permitted when launching PuTTY.
        /// Defaults to false for security.
        /// </summary>
        public static bool AllowPlainTextPasswordArg
        {
            get => SuperPuTTY.Settings.AllowPlainTextPuttyPasswordArg;
            set => SuperPuTTY.Settings.AllowPlainTextPuttyPasswordArg = value;
        }

        public static String GetExecutable(SessionData session)
        {
            switch (session.Proto)
            {
                case ConnectionProtocol.Mintty:
                    return TryParseEnvVars(SuperPuTTY.Settings.MinttyExe);

                case ConnectionProtocol.VNC:
                    return TryParseEnvVars(SuperPuTTY.Settings.VNCExe);

                case ConnectionProtocol.RDP:
                    return TryParseEnvVars(SuperPuTTY.Settings.RDPExe);

                case ConnectionProtocol.WINCMD:
                    return Environment.ExpandEnvironmentVariables("%systemroot%\\system32\\cmd.exe");
                case ConnectionProtocol.PS:
                    return Environment.ExpandEnvironmentVariables("%systemroot%\\system32\\windowspowershell\\v1.0\\powershell.exe");

                default:
                    return TryParseEnvVars(SuperPuTTY.Settings.PuttyExe);
            }
        }

        public PuttyStartInfo(SessionData session)
        {
            string argsToLog = null;

            this.Executable = GetExecutable(session);

            if (session.Proto == ConnectionProtocol.Cygterm)
            {
                CygtermStartInfo cyg = new CygtermStartInfo(session);
                this.Args = cyg.Args;
                this.WorkingDir = cyg.StartingDir;
            }
            else if (session.Proto == ConnectionProtocol.Mintty)
            {
                MinttyStartInfo mintty = new MinttyStartInfo(session);
                this.Args = mintty.Args;
                this.WorkingDir = mintty.StartingDir;
            }
            else if (session.Proto == ConnectionProtocol.VNC)
            {
                VNCStartInfo vnc = new VNCStartInfo(session);
                this.Args = vnc.Args;
                this.WorkingDir = vnc.StartingDir;
            }
            else if (session.Proto == ConnectionProtocol.RDP)
            {
                RDPStartInfo rdp = new RDPStartInfo(session, this.Executable);
                this.Args = rdp.Args;
                this.WorkingDir = rdp.StartingDir;
            }
            else if (session.Proto == ConnectionProtocol.WINCMD)
            {
                WCMDStartInfo wcmd = new WCMDStartInfo(session);
                this.Args = wcmd.Args;
                this.WorkingDir = wcmd.StartingDir;
            }
            else if (session.Proto == ConnectionProtocol.PS)
            {
                PSStartInfo ps = new PSStartInfo(session);
                this.Args = ps.Args;
                this.WorkingDir = ps.StartingDir;
            }
            else
            {
                this.Args = MakeArgs(session, true);
                argsToLog = MakeArgs(session, false);
            }

            // attempt to parse env vars
            this.Args = this.Args.Contains('%') ? TryParseEnvVars(this.Args) : this.Args;

            Log.InfoFormat("Putty Args: '{0}'", SensitiveDataRedactor.Redact(argsToLog ?? this.Args));
        }

        static string MakeArgs(SessionData session, bool includePassword)
        {
            bool allowPlainTextPw = SuperPuTTY.Settings.AllowPlainTextPuttyPasswordArg;
            bool emitPassword = includePassword && allowPlainTextPw;

            if (!String.IsNullOrEmpty(session.Password) && !allowPlainTextPw)
            {
                Log.Warn("Password CLI argument (-pw) is disabled in SuperPutty Pro. Enable it in Options -> GUI -> Security or use Pageant / SSH keys.");
            }

            string args = "-" + session.Proto.ToString().ToLower() + " ";
            args += "-P " + session.Port + " ";
            args += !String.IsNullOrEmpty(session.PuttySession) ? "-load \"" + session.PuttySession + "\" " : "";

            string defaultParams = emitPassword
                ? (SuperPuTTY.Settings.PuttyDefaultParameters ?? "")
                : CommandLineOptions.replacePassword(SuperPuTTY.Settings.PuttyDefaultParameters, "");
            args += !String.IsNullOrEmpty(defaultParams) ? defaultParams + " " : "";

            string extraArgs = emitPassword
                ? (session.ExtraArgs ?? "")
                : CommandLineOptions.replacePassword(session.ExtraArgs, "");
            args += !String.IsNullOrEmpty(extraArgs) ? extraArgs + " " : "";

            if (emitPassword && !String.IsNullOrEmpty(session.Password))
            {
                args += "-pw \"" + session.Password.Replace("\"", "\\\"") + "\" ";
            }
            else if (!includePassword && allowPlainTextPw && !String.IsNullOrEmpty(session.Password))
            {
                args += "-pw ***** ";
            }

            args += !String.IsNullOrEmpty(session.Username) && session.Username.Length > 0 ? " -l " + session.Username + " " : "";
            args += session.Host;

            return args;
        }

        static string TryParseEnvVars(string args)
        {
            string result = args;
            try
            {
                result = regExEnvVars.Replace(
                    args,
                    m =>
                    {
                        string name = m.Value.Trim('%');
                        return Environment.GetEnvironmentVariable(name) ?? m.Value;
                    });
            }
            catch(Exception ex)
            {
                Log.Warn("Could not parse env vars in args", ex);
            }
            return result;
        }

        /// <summary>
        /// Start of standalone putty process
        /// </summary>
        public void StartStandalone()
        {
            ProcessStartInfo startInfo = new ProcessStartInfo
            {
                FileName = this.Executable,
                Arguments = this.Args
            };
            if (this.WorkingDir != null && Directory.Exists(this.WorkingDir))
            {
                startInfo.WorkingDirectory = this.WorkingDir;
            }
            Process.Start(startInfo);
        }

        public SessionData Session { get; private set; }

        public string Args { get; private set; }
        public string WorkingDir { get; private set; }
        public string Executable { get; private set; }

    }
}
