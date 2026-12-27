/*
 * Copyright (c) 2026 Bipul Jaishwal (SuperPutty Pro)
 * Licensed under the MIT License (see License.txt).
 */

using System;
using System.Diagnostics;
using System.Runtime.InteropServices;
using log4net;

namespace SuperPutty.Utils
{
    /// <summary>
    /// Optional Win32 Job Object that terminates child terminal processes (e.g. putty.exe)
    /// when SuperPutty Pro exits, crashes, or is force-closed, preventing orphaned tunnel processes.
    /// Controlled dynamically by <c>SuperPuTTY.Settings.KillChildProcessesOnExit</c>.
    /// </summary>
    public static class ChildProcessJob
    {
        private static readonly ILog Log = LogManager.GetLogger(typeof(ChildProcessJob));
        private static readonly object SyncLock = new object();

        private static IntPtr _jobHandle = IntPtr.Zero;
        private static bool _killOnCloseEnabled = true;

        private const int JobObjectExtendedLimitInformation = 9;
        private const uint JOB_OBJECT_LIMIT_KILL_ON_JOB_CLOSE = 0x00002000;

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern IntPtr CreateJobObject(IntPtr lpJobAttributes, string lpName);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool SetInformationJobObject(
            IntPtr hJob,
            int infoType,
            ref JOBOBJECT_EXTENDED_LIMIT_INFORMATION lpJobObjectInfo,
            int cbJobObjectInfoLength);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool AssignProcessToJobObject(IntPtr hJob, IntPtr hProcess);

        [StructLayout(LayoutKind.Sequential)]
        private struct IO_COUNTERS
        {
            public ulong ReadOperationCount;
            public ulong WriteOperationCount;
            public ulong OtherOperationCount;
            public ulong ReadTransferCount;
            public ulong WriteTransferCount;
            public ulong OtherTransferCount;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct JOBOBJECT_BASIC_LIMIT_INFORMATION
        {
            public long PerProcessUserTimeLimit;
            public long PerJobUserTimeLimit;
            public uint LimitFlags;
            public UIntPtr MinimumWorkingSetSize;
            public UIntPtr MaximumWorkingSetSize;
            public uint ActiveProcessLimit;
            public UIntPtr Affinity;
            public uint PriorityClass;
            public uint SchedulingClass;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct JOBOBJECT_EXTENDED_LIMIT_INFORMATION
        {
            public JOBOBJECT_BASIC_LIMIT_INFORMATION BasicLimitInformation;
            public IO_COUNTERS IoInfo;
            public UIntPtr ProcessMemoryLimit;
            public UIntPtr JobMemoryLimit;
            public UIntPtr PeakProcessMemoryUsed;
            public UIntPtr PeakJobMemoryUsed;
        }

        public static bool IsKillOnCloseEnabled
        {
            get
            {
                lock (SyncLock)
                {
                    return _killOnCloseEnabled;
                }
            }
        }

        /// <summary>
        /// Enables or disables automatic termination of tracked child processes on exit/crash.
        /// Takes effect immediately for all processes assigned to the job.
        /// </summary>
        public static bool SetKillOnClose(bool enabled)
        {
            lock (SyncLock)
            {
                _killOnCloseEnabled = enabled;
                if (_jobHandle == IntPtr.Zero)
                {
                    if (!enabled)
                    {
                        return true;
                    }
                    if (!EnsureJobCreatedLocked())
                    {
                        return false;
                    }
                }

                return ApplyLimitFlagsLocked(enabled ? JOB_OBJECT_LIMIT_KILL_ON_JOB_CLOSE : 0u);
            }
        }

        /// <summary>
        /// Assigns a started child process to the shared Job Object when kill-on-close is enabled.
        /// Returns false safely without throwing if the OS denies assignment.
        /// </summary>
        public static bool Attach(Process process)
        {
            if (process == null)
            {
                return false;
            }

            lock (SyncLock)
            {
                if (!_killOnCloseEnabled)
                {
                    return false;
                }

                try
                {
                    if (process.HasExited)
                    {
                        return false;
                    }

                    if (!EnsureJobCreatedLocked())
                    {
                        return false;
                    }

                    if (!ApplyLimitFlagsLocked(JOB_OBJECT_LIMIT_KILL_ON_JOB_CLOSE))
                    {
                        return false;
                    }

                    if (!AssignProcessToJobObject(_jobHandle, process.Handle))
                    {
                        int err = Marshal.GetLastWin32Error();
                        Log.WarnFormat("AssignProcessToJobObject failed for PID {0} (Win32 error {1}).", process.Id, err);
                        return false;
                    }

                    Log.DebugFormat("Attached child process PID {0} to kill-on-close Job Object.", process.Id);
                    return true;
                }
                catch (Exception ex)
                {
                    Log.WarnFormat("Unable to attach child process to Job Object: {0}", ex.Message);
                    return false;
                }
            }
        }

        private static bool EnsureJobCreatedLocked()
        {
            if (_jobHandle != IntPtr.Zero)
            {
                return true;
            }

            _jobHandle = CreateJobObject(IntPtr.Zero, null);
            if (_jobHandle == IntPtr.Zero)
            {
                int err = Marshal.GetLastWin32Error();
                Log.WarnFormat("CreateJobObject failed (Win32 error {0}).", err);
                return false;
            }

            return true;
        }

        private static bool ApplyLimitFlagsLocked(uint flags)
        {
            var info = new JOBOBJECT_EXTENDED_LIMIT_INFORMATION
            {
                BasicLimitInformation = new JOBOBJECT_BASIC_LIMIT_INFORMATION
                {
                    LimitFlags = flags
                }
            };

            int size = Marshal.SizeOf<JOBOBJECT_EXTENDED_LIMIT_INFORMATION>();
            if (!SetInformationJobObject(_jobHandle, JobObjectExtendedLimitInformation, ref info, size))
            {
                int err = Marshal.GetLastWin32Error();
                Log.WarnFormat("SetInformationJobObject failed (flags=0x{0:X}, Win32 error {1}).", flags, err);
                return false;
            }

            return true;
        }
    }
}
