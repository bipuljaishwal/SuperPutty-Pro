using System;
using System.Windows.Forms;
using log4net;
using System.Collections.Generic;
using WeifenLuo.WinFormsUI.Docking;

namespace SuperPutty.Utils
{
    public class ChildWindowFocusHelper : IDisposable
    {
        private static readonly ILog Log = LogManager.GetLogger(typeof(ChildWindowFocusHelper));

        private int m_shellHookNotify;
        private bool m_externalWindow = false;

        private IDictionary<IntPtr, ctlPuttyPanel> childWindows = new Dictionary<IntPtr, ctlPuttyPanel>();

        public ChildWindowFocusHelper(frmSuperPutty form)
        {
            this.MainForm = form;
            this.MainForm.ResizeEnd += HandleResizeEnd;

            foreach (IDockContent doc in this.MainForm.DockPanel.Contents)
            {
                ctlPuttyPanel pp = doc as ctlPuttyPanel;
                if (pp != null)
                {
                    this.childWindows.Add(pp.AppPanel.AppWindowHandle, pp);
                }
            }
            this.MainForm.DockPanel.ContentAdded += DockPanel_ContentAdded;
            this.MainForm.DockPanel.ContentRemoved += DockPanel_ContentRemoved;
        }

        void DockPanel_ContentAdded(object sender, DockContentEventArgs e)
        {
            ctlPuttyPanel pp = e.Content as ctlPuttyPanel;
            if (pp != null && pp.AppPanel != null && pp.AppPanel.AppWindowHandle != IntPtr.Zero)
            {
                this.childWindows[pp.AppPanel.AppWindowHandle] = pp;
            }
        }

        void DockPanel_ContentRemoved(object sender, DockContentEventArgs e)
        {
            ctlPuttyPanel pp = e.Content as ctlPuttyPanel;
            if (pp != null && pp.AppPanel != null && pp.AppPanel.AppWindowHandle != IntPtr.Zero)
            {
                this.childWindows.Remove(pp.AppPanel.AppWindowHandle);
            }
        }

        public void Start()
        {
            this.m_shellHookNotify = NativeMethods.RegisterWindowMessage("SHELLHOOK");
            NativeMethods.RegisterShellHookWindow(this.MainForm.Handle);
        }

        public void Dispose()
        {
            this.MainForm.ResizeEnd -= HandleResizeEnd;
            this.MainForm.DockPanel.ContentAdded -= DockPanel_ContentAdded;
            this.MainForm.DockPanel.ContentRemoved -= DockPanel_ContentRemoved;
        }

        /// <summary>
        /// 
        /// </summary>
        /// <param name="m"></param>
        /// <returns>true if base winproc should be called</returns>
        public bool WndProcForFocus(ref Message m)
        {
            NativeMethods.WM wm = (NativeMethods.WM) m.Msg;

            if (Log.IsDebugEnabled &&
                wm != NativeMethods.WM.GETICON && wm != NativeMethods.WM.NCHITTEST 
                && wm != NativeMethods.WM.NCMOUSEMOVE && wm != NativeMethods.WM.NCMOUSELEAVE
                && wm != NativeMethods.WM.GETTEXT && wm != NativeMethods.WM.GETTEXTLENGTH 
                && wm != NativeMethods.WM.MOUSEMOVE && wm != NativeMethods.WM.SETCURSOR
                && wm != NativeMethods.WM.WINDOWPOSCHANGING && wm != NativeMethods.WM.WINDOWPOSCHANGED
                && wm != NativeMethods.WM.PAINT && wm != NativeMethods.WM.TIMER && wm != NativeMethods.WM.ERASEBKGND)
            {
                // Avoid log4net formatting cost on high-frequency Win32 messages.
                Log.Logger.Log(typeof(ChildWindowFocusHelper), log4net.Core.Level.Trace,
                    $"WndProcForFocus: shellhook={m.Msg == m_shellHookNotify}, wm={wm}", null);
            }
            switch (wm)
            {
                case NativeMethods.WM.ACTIVATE:
                    // http://msdn.microsoft.com/en-us/library/windows/desktop/ms646274(v=vs.85).aspx
                    /*
                    if (m.WParam.ToInt32() > 0)
                    {
                        NativeMethods.BringWindowToTop(this.MainForm.Handle);
                        this.MainForm.FocusActiveDocument("ACTIVATE");
                        return true;
                    }
                     * */
                    break;
                case NativeMethods.WM.ACTIVATEAPP:
                    // Never allow this window to display itself as inactive
                    //NativeMethods.DefWindowProc(this.MainForm.Handle, m.Msg, (IntPtr)1, m.LParam);
                    //m.Result = (IntPtr)1;
                    //return false;
                    //return true;
                    break;
                case NativeMethods.WM.NCACTIVATE:
                    // Let Windows manage active/inactive non-client state normally so focus switching behaves cleanly.
                    return true;
                case NativeMethods.WM.SYSCOMMAND:
                    // Check for maximizing and restoring from maxed.
                    // Removing the last 4 bits. This is necessary because
                    // maximizing by double click gives you 0xF032, not 0xF030.
                    switch ((int)m.WParam & 0xFFF0)
                    {
                        case NativeMethods.SC_MAXIMIZE:
                        case NativeMethods.SC_RESTORE:
                            //Log.InfoFormat("SysCommand: {0}", m.WParam);
                            this.MainForm.BeginInvoke(new Action<string>(this.MainForm.FocusActiveDocument), "SYSCommand-Restore");
                            break;
                    }
                    break;
                default:

                    if (m.Msg == m_shellHookNotify)
                    {
                        //Log.InfoFormat("ShellHook:  param={0}", m.WParam.ToInt32());
                        switch (m.WParam.ToInt32())
                        {
                            case 4:
                            case 32772:
                                IntPtr current = NativeMethods.GetForegroundWindow();
                                if (current != this.MainForm.Handle && !this.ContainsChild(current))
                                {
                                    // Never treat our own in-process popup/dialog windows (e.g., SnippetPopupControl,
                                    // CommandPaletteForm, modal dialogs) as external apps — otherwise returning to
                                    // MainForm trips SHELLHOOK and steals focus out of text boxes into PuTTY.
                                    if (Control.FromHandle(current) is Form)
                                    {
                                        return true;
                                    }
                                    m_externalWindow = true;
                                } 
                                else if (m_externalWindow)
                                {
                                    m_externalWindow = false;
                                    Form activeForm = Form.ActiveForm;
                                    if (activeForm != null && activeForm != this.MainForm)
                                    {
                                        // An owned dialog (About, Settings, Command Palette, etc.) is active; do not pull MainForm over it.
                                        return true;
                                    }
                                    if (IsTextInputFocused(this.MainForm))
                                    {
                                        // Never steal focus away from Broadcast Bar / Send Commands / search boxes into PuTTY.
                                        return true;
                                    }
                                    NativeMethods.BringWindowToTop(this.MainForm.Handle);
                                    this.MainForm.FocusActiveDocument("SHELLHOOK");
                                }
                                else if (current == this.MainForm.Handle)
                                {
                                    // round trip alt-tab or first alt-tab in 2x sequence...also when menus popup
                                    //NativeMethods.SetForegroundWindow(this.MainForm.Handle);
                                    //this.MainForm.FocusActiveDocument("SHELLHOOK2");
                                }
                                //{
                                //    //Log.Info("### hwd=" + this.MainForm.Handle + ", m.h=" + m.HWnd + ", blah=" + DesktopWindow.GetFirstDesktopWindow().Title);
                                //    foreach (DesktopWindow dw in DesktopWindow.GetDesktopWindows())
                                //    {
                                //        //Log.Info("blah=" + dw.Title);
                                //    }
                                //}
                                break;
                            default:
                                break;
                        }
                    }
                    break;
            }

            return true;
        }

        private static bool IsTextInputFocused(Control root)
        {
            Control cur = root is ContainerControl cc ? cc.ActiveControl : null;
            while (cur != null)
            {
                if (cur is TextBoxBase || cur is ComboBox || cur is NumericUpDown)
                {
                    return true;
                }
                if (cur is ToolStrip ts)
                {
                    foreach (ToolStripItem item in ts.Items)
                    {
                        if (item is ToolStripTextBox tb && tb.Focused) return true;
                        if (item is ToolStripComboBox cb && (cb.Focused || (cb.ComboBox != null && cb.ComboBox.Focused))) return true;
                    }
                    return false;
                }
                cur = cur is ContainerControl nested ? nested.ActiveControl : null;
            }
            return false;
        }

        bool ContainsChild(IntPtr childHandle)
        {
            return this.childWindows.ContainsKey(childHandle);
        }

        /// <summary>
        /// Handles resizing of the super putty window AND moving the form from the title bar
        /// </summary>
        /// <param name="sender"></param>
        /// <param name="e"></param>
        private void HandleResizeEnd(Object sender, EventArgs e)
        {
            this.MainForm.FocusActiveDocument("ResizeEnd");
        }

        frmSuperPutty MainForm { get; set; }
    }
}
