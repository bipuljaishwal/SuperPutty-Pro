using log4net;
using Renci.SshNet;
using SuperPutty.Data;
using SuperPutty.Utils;
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Data;
using System.Drawing;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace SuperPutty
{
    public partial class ctlSshNetPanel : ToolWindowDocument
    {
        private static readonly ILog Log = LogManager.GetLogger(typeof(ctlSshNetPanel));

        public SessionData Session { get; set; }
        private PuttyStartInfo m_puttyStartInfo;
        private PuttyClosedCallback m_ApplicationExit;
        public string TextOverride { get; set; }

        public ctlSshNetPanel(SessionData session, PuttyClosedCallback callback)
        {
            Session = session;
            m_ApplicationExit = callback;
            m_puttyStartInfo = new PuttyStartInfo(session);

            InitializeComponent();

            this.Text = session.SessionName;
            this.TabText = session.SessionName;
            this.TextOverride = session.SessionName;

            CreatePanel();
            //AdjustMenu();           
        }

        private void CreatePanel()
        {
            if (string.IsNullOrEmpty(Session.Host) || string.IsNullOrEmpty(Session.Username))
            {
                Log.Warn("Cannot open SSH.NET panel without host and username.");
                return;
            }

            if (string.IsNullOrEmpty(Session.Password))
            {
                Log.Warn("SSH.NET panel requires interactive credentials or key-based authentication; no hardcoded password is used.");
                return;
            }

            Renci.SshNet.SshClient sshClient = new SshClient(Session.Host, Session.Port > 0 ? Session.Port : 22, Session.Username, Session.Password);
            try
            {
                sshClient.Connect();
            }
            catch (Exception ex)
            {
                Log.Error("SSH.NET connection failed.", ex);
                return;
            }
            var shell = sshClient.CreateShellStream("xterm", 80, 50, 800, 600, 1024);
            shell.DataReceived += Shell_DataReceived;
        }

        private void Shell_DataReceived(object sender, Renci.SshNet.Common.ShellDataEventArgs e)
        {
            Console.WriteLine("Line: {0} Data: {1}", e.Line, Encoding.UTF8.GetString(e.Data));
        }
    }
}
