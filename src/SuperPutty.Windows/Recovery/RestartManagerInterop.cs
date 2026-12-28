/*
 * Copyright (c) 2009 - 2023 Jim Radford https://www.jimradford.com/
 * Copyright (c) 2026 Bipul Jaishwal (SuperPutty Pro)
 * Licensed under the MIT License (see License.txt).
 */

using System;
using System.Runtime.InteropServices;

namespace SuperPutty.Windows.Recovery
{
    /// <summary>
    /// Integrates with Windows Restart Manager so OS restarts or crashes automatically
    /// relaunch SuperPutty Pro with --recover to restore the last session journal.
    /// </summary>
    public static class RestartManagerInterop
    {
        private const uint RESTART_NONE = 0x0;

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
        private static extern uint RegisterApplicationRestart(string pwzCommandLine, uint dwFlags);

        [DllImport("kernel32.dll")]
        private static extern uint UnregisterApplicationRestart();

        public static bool RegisterForRecovery(string commandLineArgs = "--recover")
        {
            try
            {
                return RegisterApplicationRestart(commandLineArgs, RESTART_NONE) == 0;
            }
            catch
            {
                return false;
            }
        }

        public static void Unregister()
        {
            try
            {
                UnregisterApplicationRestart();
            }
            catch
            {
            }
        }
    }
}
