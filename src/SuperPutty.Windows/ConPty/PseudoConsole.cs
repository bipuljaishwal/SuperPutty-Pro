/*
 * Copyright (c) 2009 - 2023 Jim Radford https://www.jimradford.com/
 * Copyright (c) 2026 Bipul Jaishwal (SuperPutty Pro)
 * Licensed under the MIT License (see License.txt).
 */

using System;
using System.IO;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace SuperPutty.Windows.ConPty
{
    /// <summary>
    /// Managed wrapper around Windows ConPTY (CreatePseudoConsole / ResizePseudoConsole / ClosePseudoConsole).
    /// </summary>
    public sealed class PseudoConsole : IDisposable
    {
        public static readonly IntPtr PROC_THREAD_ATTRIBUTE_PSEUDOCONSOLE = (IntPtr)0x00020016;

        public IntPtr Handle { get; private set; }
        public SafeFileHandle InputWriteHandle { get; private set; }
        public SafeFileHandle OutputReadHandle { get; private set; }

        private bool _disposed;

        private PseudoConsole(IntPtr handle, SafeFileHandle inputWriteHandle, SafeFileHandle outputReadHandle)
        {
            Handle = handle;
            InputWriteHandle = inputWriteHandle;
            OutputReadHandle = outputReadHandle;
        }

        public static PseudoConsole Create(short columns, short rows)
        {
            var sec = new SECURITY_ATTRIBUTES { nLength = Marshal.SizeOf<SECURITY_ATTRIBUTES>(), bInheritHandle = true };

            if (!CreatePipe(out SafeFileHandle inputRead, out SafeFileHandle inputWrite, ref sec, 0))
            {
                throw new IOException($"CreatePipe(input) failed with Win32 error {Marshal.GetLastWin32Error()}.");
            }

            if (!CreatePipe(out SafeFileHandle outputRead, out SafeFileHandle outputWrite, ref sec, 0))
            {
                inputRead.Dispose();
                inputWrite.Dispose();
                throw new IOException($"CreatePipe(output) failed with Win32 error {Marshal.GetLastWin32Error()}.");
            }

            var size = new COORD { X = columns, Y = rows };
            int hr = CreatePseudoConsole(size, inputRead, outputWrite, 0, out IntPtr hPC);

            // Pseudo console duplicates the child-facing pipe ends internally.
            inputRead.Dispose();
            outputWrite.Dispose();

            if (hr != 0)
            {
                inputWrite.Dispose();
                outputRead.Dispose();
                Marshal.ThrowExceptionForHR(hr);
            }

            return new PseudoConsole(hPC, inputWrite, outputRead);
        }

        public void Resize(short columns, short rows)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            var size = new COORD { X = Math.Max((short)1, columns), Y = Math.Max((short)1, rows) };
            int hr = ResizePseudoConsole(Handle, size);
            if (hr != 0)
            {
                Marshal.ThrowExceptionForHR(hr);
            }
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;

            if (Handle != IntPtr.Zero)
            {
                ClosePseudoConsole(Handle);
                Handle = IntPtr.Zero;
            }

            InputWriteHandle.Dispose();
            OutputReadHandle.Dispose();
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct COORD
        {
            public short X;
            public short Y;
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct SECURITY_ATTRIBUTES
        {
            public int nLength;
            public IntPtr lpSecurityDescriptor;
            public bool bInheritHandle;
        }

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool CreatePipe(
            out SafeFileHandle hReadPipe,
            out SafeFileHandle hWritePipe,
            ref SECURITY_ATTRIBUTES lpPipeAttributes,
            int nSize);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern int CreatePseudoConsole(
            COORD size,
            SafeFileHandle hInput,
            SafeFileHandle hOutput,
            uint dwFlags,
            out IntPtr phPC);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern int ResizePseudoConsole(IntPtr hPC, COORD size);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern void ClosePseudoConsole(IntPtr hPC);
    }
}
