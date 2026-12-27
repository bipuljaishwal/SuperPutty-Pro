/*
 * Copyright (c) 2009 - 2023 Jim Radford https://www.jimradford.com/
 * Copyright (c) 2026 Bipul Jaishwal (SuperPutty Pro)
 * Permission is hereby granted, free of charge, to any person obtaining a copy
 * of this software and associated documentation files (the "Software"), to deal
 * in the Software without restriction, including without limitation the rights
 * to use, copy, modify, merge, publish, distribute, sublicense, and/or sell
 * copies of the Software, and to permit persons to whom the Software is
 * furnished to do so, subject to the following conditions:
 *
 * The above copyright notice and this permission notice shall be included in
 * all copies or substantial portions of the Software.
 *
 * THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR
 * IMPLIED, INCLUDING BUT NOT LIMITED TO THE WARRANTIES OF MERCHANTABILITY,
 * FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT. IN NO EVENT SHALL THE
 * AUTHORS OR COPYRIGHT HOLDERS BE LIABLE FOR ANY CLAIM, DAMAGES OR OTHER
 * LIABILITY, WHETHER IN AN ACTION OF CONTRACT, TORT OR OTHERWISE, ARISING FROM,
 * OUT OF OR IN CONNECTION WITH THE SOFTWARE OR THE USE OR OTHER DEALINGS IN
 * THE SOFTWARE.
 */

using System;
using System.Buffers.Binary;
using System.IO;
using System.IO.Pipes;
using System.Security.Cryptography;
using System.Security.Principal;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using log4net;
using SuperPutty.Data;

namespace SuperPutty.Utils
{
    /// <summary>
    /// Single-instance IPC helper backed by current-user-scoped Windows Named Pipes
    /// (replacing legacy .NET Remoting IpcChannel for .NET 10 compatibility and security).
    /// </summary>
    public sealed class SingleInstanceHelper : IDisposable
    {
        private static readonly ILog Log = LogManager.GetLogger(typeof(SingleInstanceHelper));

        public const int MaxPayloadBytes = 64 * 1024;
        private const int DefaultConnectTimeoutMs = 3000;

        private static readonly object ServerSync = new object();
        private static SingleInstanceHelper activeServer;

        private readonly string pipeName;
        private readonly Action<string[]> onArgsReceived;
        private readonly CancellationTokenSource cts = new CancellationTokenSource();
        private Task listenerTask;
        private bool disposed;

        public SingleInstanceHelper(string pipeName, Action<string[]> onArgsReceived)
        {
            if (string.IsNullOrWhiteSpace(pipeName))
                throw new ArgumentException("Pipe name must not be empty.", nameof(pipeName));
            this.pipeName = pipeName;
            this.onArgsReceived = onArgsReceived ?? throw new ArgumentNullException(nameof(onArgsReceived));
        }

        public static string DefaultPipeName
        {
            get { return BuildPerUserPipeName("SuperPuttyPro.SingleInstance"); }
        }

        public static string BuildPerUserPipeName(string prefix)
        {
            string identityKey;
            try
            {
                using (WindowsIdentity current = WindowsIdentity.GetCurrent())
                {
                    identityKey = current?.User?.Value ?? Environment.UserName;
                }
            }
            catch (Exception)
            {
                identityKey = Environment.UserName;
            }

            byte[] hash = SHA256.HashData(Encoding.UTF8.GetBytes(identityKey));
            string shortHash = Convert.ToHexString(hash).Substring(0, 16);
            return prefix + "." + shortHash;
        }

        public void Start()
        {
            if (listenerTask != null)
            {
                return;
            }
            listenerTask = Task.Run(() => ListenLoopAsync(cts.Token));
        }

        public static void RegisterSingleInstanceService()
        {
            lock (ServerSync)
            {
                if (activeServer != null)
                {
                    return;
                }

                try
                {
                    var server = new SingleInstanceHelper(DefaultPipeName, HandleReceivedArgs);
                    server.Start();
                    activeServer = server;
                    Log.InfoFormat("Registered Named Pipe single-instance server: [\\\\.\\pipe\\{0}]", DefaultPipeName);
                }
                catch (Exception ex)
                {
                    Log.Warn("Unable to register single-instance Named Pipe server.", ex);
                }
            }
        }

        public static void StopSingleInstanceService()
        {
            SingleInstanceHelper serverToStop;
            lock (ServerSync)
            {
                serverToStop = activeServer;
                activeServer = null;
            }

            serverToStop?.Dispose();
        }

        public static void LaunchInExistingInstance(string[] args)
        {
            SendArgs(DefaultPipeName, args ?? Array.Empty<string>(), DefaultConnectTimeoutMs);
        }

        public static void SendArgs(string pipeName, string[] args, int timeoutMs = DefaultConnectTimeoutMs)
        {
            if (string.IsNullOrWhiteSpace(pipeName))
                throw new ArgumentException("Pipe name must not be empty.", nameof(pipeName));

            byte[] payload = JsonSerializer.SerializeToUtf8Bytes(args ?? Array.Empty<string>());
            if (payload.Length > MaxPayloadBytes)
            {
                throw new InvalidOperationException("Single-instance IPC payload exceeds maximum allowed size.");
            }

            using (var client = new NamedPipeClientStream(".", pipeName, PipeDirection.Out, PipeOptions.CurrentUserOnly))
            {
                client.Connect(timeoutMs);

                byte[] lengthPrefix = new byte[4];
                BinaryPrimitives.WriteInt32LittleEndian(lengthPrefix, payload.Length);
                client.Write(lengthPrefix, 0, lengthPrefix.Length);
                client.Write(payload, 0, payload.Length);
                client.Flush();
            }
        }

        private async Task ListenLoopAsync(CancellationToken cancellationToken)
        {
            while (!cancellationToken.IsCancellationRequested)
            {
                NamedPipeServerStream server = null;
                try
                {
                    server = new NamedPipeServerStream(
                        pipeName,
                        PipeDirection.In,
                        1,
                        PipeTransmissionMode.Byte,
                        PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);

                    await server.WaitForConnectionAsync(cancellationToken).ConfigureAwait(false);

                    string[] args = await ReadPayloadAsync(server, cancellationToken).ConfigureAwait(false);
                    if (args != null)
                    {
                        onArgsReceived(args);
                    }
                }
                catch (OperationCanceledException)
                {
                    break;
                }
                catch (Exception ex)
                {
                    Log.Warn("Single-instance Named Pipe listener error.", ex);
                    try
                    {
                        await Task.Delay(250, cancellationToken).ConfigureAwait(false);
                    }
                    catch (OperationCanceledException)
                    {
                        break;
                    }
                }
                finally
                {
                    server?.Dispose();
                }
            }
        }

        private static async Task<string[]> ReadPayloadAsync(Stream stream, CancellationToken cancellationToken)
        {
            byte[] lengthBuffer = new byte[4];
            if (!await ReadExactAsync(stream, lengthBuffer, cancellationToken).ConfigureAwait(false))
            {
                return null;
            }

            int payloadLength = BinaryPrimitives.ReadInt32LittleEndian(lengthBuffer);
            if (payloadLength < 0 || payloadLength > MaxPayloadBytes)
            {
                Log.WarnFormat("Rejected single-instance IPC message with invalid length: {0}", payloadLength);
                return null;
            }

            if (payloadLength == 0)
            {
                return Array.Empty<string>();
            }

            byte[] payload = new byte[payloadLength];
            if (!await ReadExactAsync(stream, payload, cancellationToken).ConfigureAwait(false))
            {
                return null;
            }

            return JsonSerializer.Deserialize<string[]>(payload) ?? Array.Empty<string>();
        }

        private static async Task<bool> ReadExactAsync(Stream stream, byte[] buffer, CancellationToken cancellationToken)
        {
            int offset = 0;
            while (offset < buffer.Length)
            {
                int read = await stream.ReadAsync(buffer.AsMemory(offset, buffer.Length - offset), cancellationToken).ConfigureAwait(false);
                if (read == 0)
                {
                    return false;
                }
                offset += read;
            }
            return true;
        }

        private static void HandleReceivedArgs(string[] args)
        {
            Log.InfoFormat("Received remote command: [{0}]", SensitiveDataRedactor.RedactArgs(args));
            CommandLineOptions cmd = new CommandLineOptions(args);
            SessionDataStartInfo ssi = cmd.ToSessionStartInfo();
            SuperPuTTY.OpenSession(ssi);
        }

        public void Dispose()
        {
            if (disposed)
            {
                return;
            }
            disposed = true;
            cts.Cancel();

            if (listenerTask != null)
            {
                try
                {
                    listenerTask.Wait(1000);
                }
                catch (AggregateException)
                {
                    // Expected on cancellation during shutdown.
                }
            }

            cts.Dispose();
        }
    }
}
