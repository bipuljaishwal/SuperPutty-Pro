/*
 * Copyright (c) 2009 - 2023 Jim Radford https://www.jimradford.com/
 * Copyright (c) 2026 Bipul Jaishwal (SuperPutty Pro)
 * Licensed under the MIT License (see License.txt).
 */

using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using SuperPutty.Core.Abstractions;
using SuperPutty.Core.Models;

namespace SuperPutty.Windows.ConPty
{
    /// <summary>
    /// Native Windows ConPTY implementation of ITerminalSession for OpenSSH, PowerShell 7, WSL2, and Git Bash.
    /// </summary>
    public sealed class ConPtyTerminalSession : ITerminalSession
    {
        private const uint EXTENDED_STARTUPINFO_PRESENT = 0x00080000;
        private const uint WAIT_OBJECT_0 = 0x00000000;
        private const uint INFINITE = 0xFFFFFFFF;

        private readonly SessionRecord _session;
        private PseudoConsole? _pseudoConsole;
        private FileStream? _inputStream;
        private FileStream? _outputStream;
        private IntPtr _processHandle;
        private CancellationTokenSource? _pumpCts;
        private Task? _readTask;
        private Task? _waitTask;
        private TerminalLaunchOptions? _lastOptions;
        private bool _userInitiatedClose;
        private bool _disposed;

        public ConPtyTerminalSession(SessionRecord session, TerminalBackendKind backendKind)
        {
            _session = session ?? throw new ArgumentNullException(nameof(session));
            BackendKind = backendKind;
            State = TerminalSessionState.Idle;
        }

        public string SessionId => _session.SessionId;
        public TerminalBackendKind BackendKind { get; }
        public TerminalSessionState State { get; private set; }
        public IntPtr NativeHandle => _pseudoConsole?.Handle ?? IntPtr.Zero;
        public bool SupportsRawStreamIO => true;

        public event EventHandler<TerminalSessionState>? StateChanged;
        public event EventHandler<ReadOnlyMemory<byte>>? OutputReceived;
        public event EventHandler<string>? TitleChanged;
        public event EventHandler<TerminalExitedEventArgs>? Exited;

        public Task StartAsync(TerminalLaunchOptions options, CancellationToken cancellationToken = default)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            if (options == null) throw new ArgumentNullException(nameof(options));

            _lastOptions = options;
            _userInitiatedClose = false;
            SetState(TerminalSessionState.Connecting);

            ResolvedLaunchCommand command = ProfileCommandBuilder.Build(options.Session, options.Backend);
            string commandLine = command.ToCommandLine();

            _pseudoConsole = PseudoConsole.Create((short)Math.Clamp(options.Columns, 10, 500), (short)Math.Clamp(options.Rows, 5, 200));
            _processHandle = SpawnProcessInConPty(commandLine, options.WorkingDirectory, _pseudoConsole.Handle);

            _inputStream = new FileStream(_pseudoConsole.InputWriteHandle, FileAccess.Write, bufferSize: 4096, isAsync: false);
            _outputStream = new FileStream(_pseudoConsole.OutputReadHandle, FileAccess.Read, bufferSize: 4096, isAsync: false);

            _pumpCts = new CancellationTokenSource();
            CancellationToken pumpToken = _pumpCts.Token;

            SetState(TerminalSessionState.Connected);
            TitleChanged?.Invoke(this, options.Session.SessionName);

            _readTask = Task.Run(() => ReadOutputLoop(pumpToken), pumpToken);
            _waitTask = Task.Run(() => WaitForExitLoop(pumpToken), pumpToken);

            return Task.CompletedTask;
        }

        public async Task SendInputAsync(ReadOnlyMemory<byte> utf8Bytes, CancellationToken cancellationToken = default)
        {
            if (_inputStream == null || State != TerminalSessionState.Connected)
            {
                return;
            }

            await _inputStream.WriteAsync(utf8Bytes, cancellationToken).ConfigureAwait(false);
            await _inputStream.FlushAsync(cancellationToken).ConfigureAwait(false);
        }

        public Task SendTextAsync(string text, CancellationToken cancellationToken = default)
        {
            if (string.IsNullOrEmpty(text)) return Task.CompletedTask;
            return SendInputAsync(Encoding.UTF8.GetBytes(text), cancellationToken);
        }

        public Task ResizeAsync(int columns, int rows, CancellationToken cancellationToken = default)
        {
            if (_pseudoConsole != null && State == TerminalSessionState.Connected)
            {
                _pseudoConsole.Resize((short)Math.Clamp(columns, 10, 500), (short)Math.Clamp(rows, 5, 200));
            }
            return Task.CompletedTask;
        }

        public async Task ReconnectAsync(CancellationToken cancellationToken = default)
        {
            if (_lastOptions == null)
            {
                throw new InvalidOperationException("Cannot reconnect before StartAsync has been called.");
            }

            CleanupResources(userInitiated: true);
            await StartAsync(_lastOptions, cancellationToken).ConfigureAwait(false);
        }

        public void Focus()
        {
            // Managed by the hosting WebView2 / xterm.js UI control.
        }

        private void ReadOutputLoop(CancellationToken token)
        {
            byte[] buffer = new byte[4096];
            try
            {
                while (!token.IsCancellationRequested && _outputStream != null)
                {
                    int read = _outputStream.Read(buffer, 0, buffer.Length);
                    if (read <= 0)
                    {
                        break;
                    }
                    byte[] copy = new byte[read];
                    Buffer.BlockCopy(buffer, 0, copy, 0, read);
                    OutputReceived?.Invoke(this, copy);
                }
            }
            catch (IOException)
            {
            }
            catch (ObjectDisposedException)
            {
            }
        }

        private void WaitForExitLoop(CancellationToken token)
        {
            IntPtr hProc = _processHandle;
            if (hProc == IntPtr.Zero) return;

            uint waitResult = WaitForSingleObject(hProc, INFINITE);
            int? exitCode = null;
            if (waitResult == WAIT_OBJECT_0 && GetExitCodeProcess(hProc, out uint code))
            {
                exitCode = unchecked((int)code);
            }

            if (!token.IsCancellationRequested)
            {
                SetState(TerminalSessionState.Disconnected);
                Exited?.Invoke(this, new TerminalExitedEventArgs(exitCode, _userInitiatedClose, null));
            }
        }

        private void SetState(TerminalSessionState state)
        {
            State = state;
            StateChanged?.Invoke(this, state);
        }

        private void CleanupResources(bool userInitiated)
        {
            _userInitiatedClose = userInitiated;
            _pumpCts?.Cancel();

            if (_processHandle != IntPtr.Zero)
            {
                TerminateProcess(_processHandle, 0);
                CloseHandle(_processHandle);
                _processHandle = IntPtr.Zero;
            }

            _inputStream?.Dispose();
            _inputStream = null;
            _outputStream?.Dispose();
            _outputStream = null;

            _pseudoConsole?.Dispose();
            _pseudoConsole = null;

            _pumpCts?.Dispose();
            _pumpCts = null;
        }

        public ValueTask DisposeAsync()
        {
            if (_disposed) return ValueTask.CompletedTask;
            _disposed = true;
            CleanupResources(userInitiated: true);
            SetState(TerminalSessionState.Disposed);
            return ValueTask.CompletedTask;
        }

        private static IntPtr SpawnProcessInConPty(string commandLine, string? workingDirectory, IntPtr hPC)
        {
            IntPtr attrListSize = IntPtr.Zero;
            InitializeProcThreadAttributeList(IntPtr.Zero, 1, 0, ref attrListSize);

            IntPtr attrList = Marshal.AllocHGlobal(attrListSize);
            try
            {
                if (!InitializeProcThreadAttributeList(attrList, 1, 0, ref attrListSize))
                {
                    throw new IOException($"InitializeProcThreadAttributeList failed: {Marshal.GetLastWin32Error()}");
                }

                try
                {
                    if (!UpdateProcThreadAttribute(
                        attrList,
                        0,
                        PseudoConsole.PROC_THREAD_ATTRIBUTE_PSEUDOCONSOLE,
                        hPC,
                        (IntPtr)IntPtr.Size,
                        IntPtr.Zero,
                        IntPtr.Zero))
                    {
                        throw new IOException($"UpdateProcThreadAttribute failed: {Marshal.GetLastWin32Error()}");
                    }

                    var siEx = new STARTUPINFOEX
                    {
                        StartupInfo = new STARTUPINFO { cb = Marshal.SizeOf<STARTUPINFOEX>() },
                        lpAttributeList = attrList
                    };

                    var cmdBuilder = new StringBuilder(commandLine);
                    if (!CreateProcessW(
                        null,
                        cmdBuilder,
                        IntPtr.Zero,
                        IntPtr.Zero,
                        false,
                        EXTENDED_STARTUPINFO_PRESENT,
                        IntPtr.Zero,
                        workingDirectory,
                        ref siEx,
                        out PROCESS_INFORMATION pi))
                    {
                        throw new IOException($"CreateProcessW failed: {Marshal.GetLastWin32Error()}");
                    }

                    CloseHandle(pi.hThread);
                    return pi.hProcess;
                }
                finally
                {
                    DeleteProcThreadAttributeList(attrList);
                }
            }
            finally
            {
                Marshal.FreeHGlobal(attrList);
            }
        }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        private struct STARTUPINFO
        {
            public int cb;
            public string? lpReserved;
            public string? lpDesktop;
            public string? lpTitle;
            public int dwX;
            public int dwY;
            public int dwXSize;
            public int dwYSize;
            public int dwXCountChars;
            public int dwYCountChars;
            public int dwFillAttribute;
            public int dwFlags;
            public short wShowWindow;
            public short cbReserved2;
            public IntPtr lpReserved2;
            public IntPtr hStdInput;
            public IntPtr hStdOutput;
            public IntPtr hStdError;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct STARTUPINFOEX
        {
            public STARTUPINFO StartupInfo;
            public IntPtr lpAttributeList;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct PROCESS_INFORMATION
        {
            public IntPtr hProcess;
            public IntPtr hThread;
            public int dwProcessId;
            public int dwThreadId;
        }

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool InitializeProcThreadAttributeList(IntPtr lpAttributeList, int dwAttributeCount, int dwFlags, ref IntPtr lpSize);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool UpdateProcThreadAttribute(IntPtr lpAttributeList, uint dwFlags, IntPtr Attribute, IntPtr lpValue, IntPtr cbSize, IntPtr lpPreviousValue, IntPtr lpReturnSize);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern void DeleteProcThreadAttributeList(IntPtr lpAttributeList);

        [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
        private static extern bool CreateProcessW(
            string? lpApplicationName,
            StringBuilder lpCommandLine,
            IntPtr lpProcessAttributes,
            IntPtr lpThreadAttributes,
            bool bInheritHandles,
            uint dwCreationFlags,
            IntPtr lpEnvironment,
            string? lpCurrentDirectory,
            ref STARTUPINFOEX lpStartupInfo,
            out PROCESS_INFORMATION lpProcessInformation);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern uint WaitForSingleObject(IntPtr hHandle, uint dwMilliseconds);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool GetExitCodeProcess(IntPtr hProcess, out uint lpExitCode);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool TerminateProcess(IntPtr hProcess, uint uExitCode);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool CloseHandle(IntPtr hObject);
    }
}
