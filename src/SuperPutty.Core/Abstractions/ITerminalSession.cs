/*
 * Copyright (c) 2009 - 2023 Jim Radford https://www.jimradford.com/
 * Copyright (c) 2026 Bipul Jaishwal (SuperPutty Pro)
 * Licensed under the MIT License (see License.txt).
 */

using System;
using System.Threading;
using System.Threading.Tasks;
using SuperPutty.Core.Models;

namespace SuperPutty.Core.Abstractions
{
    public enum TerminalSessionState
    {
        Idle,
        Connecting,
        Connected,
        Disconnected,
        Failed,
        Disposed
    }

    public sealed record TerminalLaunchOptions(
        SessionRecord Session,
        TerminalBackendKind Backend,
        int Columns = 120,
        int Rows = 32,
        string? WorkingDirectory = null);

    public sealed record TerminalExitedEventArgs(int? ExitCode, bool UserInitiated, string? Reason);

    public interface ITerminalSession : IAsyncDisposable
    {
        string SessionId { get; }
        TerminalBackendKind BackendKind { get; }
        TerminalSessionState State { get; }
        IntPtr NativeHandle { get; }
        bool SupportsRawStreamIO { get; }

        event EventHandler<TerminalSessionState>? StateChanged;
        event EventHandler<ReadOnlyMemory<byte>>? OutputReceived;
        event EventHandler<string>? TitleChanged;
        event EventHandler<TerminalExitedEventArgs>? Exited;

        Task StartAsync(TerminalLaunchOptions options, CancellationToken cancellationToken = default);
        Task SendInputAsync(ReadOnlyMemory<byte> utf8Bytes, CancellationToken cancellationToken = default);
        Task SendTextAsync(string text, CancellationToken cancellationToken = default);
        Task ResizeAsync(int columns, int rows, CancellationToken cancellationToken = default);
        Task ReconnectAsync(CancellationToken cancellationToken = default);
        void Focus();
    }

    public interface ITerminalBackend
    {
        TerminalBackendKind Kind { get; }
        string DisplayName { get; }
        bool IsAvailable(out string? unavailableReason);
        ITerminalSession CreateSession(SessionRecord session);
    }
}
