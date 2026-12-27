/*
 * Copyright (c) 2026 Bipul Jaishwal (SuperPutty Pro)
 * Licensed under the MIT License (see License.txt).
 */

using System;
using System.Windows.Forms;

namespace SuperPutty.Gui
{
    /// <summary>
    /// MenuStrip that accepts the very first mouse click immediately even when an embedded
    /// Win32 child terminal (putty.exe) previously held keyboard focus.
    /// </summary>
    public class ClickThroughMenuStrip : MenuStrip
    {
        private const int WM_MOUSEACTIVATE = 0x0021;
        private const int MA_ACTIVATE = 1;
        private const int MA_ACTIVATEANDEAT = 2;
        private const int MA_NOACTIVATEANDEAT = 4;

        protected override void WndProc(ref Message m)
        {
            base.WndProc(ref m);
            if (m.Msg == WM_MOUSEACTIVATE &&
                (m.Result == (IntPtr)MA_ACTIVATEANDEAT || m.Result == (IntPtr)MA_NOACTIVATEANDEAT))
            {
                m.Result = (IntPtr)MA_ACTIVATE;
            }
        }
    }

    /// <summary>
    /// ToolStrip that accepts the very first mouse click immediately after returning from
    /// an embedded Win32 child terminal (putty.exe).
    /// </summary>
    public class ClickThroughToolStrip : ToolStrip
    {
        private const int WM_MOUSEACTIVATE = 0x0021;
        private const int MA_ACTIVATE = 1;
        private const int MA_ACTIVATEANDEAT = 2;
        private const int MA_NOACTIVATEANDEAT = 4;

        protected override void WndProc(ref Message m)
        {
            base.WndProc(ref m);
            if (m.Msg == WM_MOUSEACTIVATE &&
                (m.Result == (IntPtr)MA_ACTIVATEANDEAT || m.Result == (IntPtr)MA_NOACTIVATEANDEAT))
            {
                m.Result = (IntPtr)MA_ACTIVATE;
            }
        }
    }
}
