/*
 * Copyright (c) 2009 - 2023 Jim Radford https://www.jimradford.com/
 * Copyright (c) 2026 Bipul Jaishwal (SuperPutty Pro)
 * Licensed under the MIT License (see License.txt).
 */

using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using Microsoft.Win32;

namespace SuperPutty.Windows.Vault
{
    public enum VaultUnlockMode
    {
        MasterPasswordOnly = 0,
        WindowsHelloDpapi = 1,
        AutoUnlockOnLoginDpapi = 2
    }

    /// <summary>
    /// Monitors user idle time (Win32 GetLastInputInfo), screen lock/logoff, and system sleep
    /// to automatically lock the Credential Vault and zero in-memory keys.
    /// Also supports opt-in Windows DPAPI (CurrentUser) auto-unlock on login (never stores plaintext passphrase).
    /// </summary>
    public sealed class VaultAutoLockMonitor : IDisposable
    {
        private static readonly byte[] AutoUnlockEntropy = Encoding.UTF8.GetBytes("SuperPuttyPro.Vault.AutoUnlock.DPAPI.v1");

        [StructLayout(LayoutKind.Sequential)]
        private struct LASTINPUTINFO
        {
            public uint cbSize;
            public uint dwTime;
        }

        [DllImport("user32.dll")]
        private static extern bool GetLastInputInfo(ref LASTINPUTINFO plii);

        private readonly Action _lockCallback;
        private readonly Func<TimeSpan> _idleProvider;
        private System.Threading.Timer? _timer;
        private bool _disposed;

        public int IdleTimeoutMinutes { get; set; } = 15; // 0 = never
        public bool LockOnSessionLock { get; set; } = true;
        public bool LockOnSleep { get; set; } = true;

        public VaultAutoLockMonitor(Action lockCallback, Func<TimeSpan>? idleProvider = null)
        {
            _lockCallback = lockCallback ?? throw new ArgumentNullException(nameof(lockCallback));
            _idleProvider = idleProvider ?? GetSystemIdleDuration;
        }

        public void Start()
        {
            if (_timer != null) return;
            _timer = new System.Threading.Timer(_ => CheckIdleNow(), null, TimeSpan.FromSeconds(15), TimeSpan.FromSeconds(15));
            try
            {
                SystemEvents.SessionSwitch += OnSessionSwitch;
                SystemEvents.PowerModeChanged += OnPowerModeChanged;
            }
            catch
            {
            }
        }

        /// <summary>
        /// Evaluates idle duration against IdleTimeoutMinutes; returns true if lock was triggered.
        /// Exposed for deterministic unit testing.
        /// </summary>
        public bool CheckIdleNow()
        {
            if (_disposed || IdleTimeoutMinutes <= 0) return false;
            if (_idleProvider() >= TimeSpan.FromMinutes(IdleTimeoutMinutes))
            {
                _lockCallback();
                return true;
            }
            return false;
        }

        private void OnSessionSwitch(object sender, SessionSwitchEventArgs e)
        {
            if (LockOnSessionLock &&
                (e.Reason == SessionSwitchReason.SessionLock ||
                 e.Reason == SessionSwitchReason.SessionLogoff ||
                 e.Reason == SessionSwitchReason.ConsoleDisconnect))
            {
                _lockCallback();
            }
        }

        private void OnPowerModeChanged(object sender, PowerModeChangedEventArgs e)
        {
            if (LockOnSleep && e.Mode == PowerModes.Suspend)
            {
                _lockCallback();
            }
        }

        public static TimeSpan GetSystemIdleDuration()
        {
            var info = new LASTINPUTINFO { cbSize = (uint)Marshal.SizeOf<LASTINPUTINFO>() };
            if (!GetLastInputInfo(ref info)) return TimeSpan.Zero;
            uint elapsedMs = unchecked((uint)Environment.TickCount - info.dwTime);
            return TimeSpan.FromMilliseconds(elapsedMs);
        }

        public static void SealAutoUnlockKey(string dpapiFilePath, ReadOnlySpan<byte> masterKeyBytes)
        {
            byte[] copy = masterKeyBytes.ToArray();
            try
            {
                byte[] encrypted = ProtectedData.Protect(copy, AutoUnlockEntropy, DataProtectionScope.CurrentUser);
                string? dir = Path.GetDirectoryName(dpapiFilePath);
                if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir)) Directory.CreateDirectory(dir);
                File.WriteAllBytes(dpapiFilePath, encrypted);
            }
            finally
            {
                CryptographicOperations.ZeroMemory(copy);
            }
        }

        public static byte[]? TryUnsealAutoUnlockKey(string dpapiFilePath)
        {
            if (!File.Exists(dpapiFilePath)) return null;
            try
            {
                byte[] encrypted = File.ReadAllBytes(dpapiFilePath);
                return ProtectedData.Unprotect(encrypted, AutoUnlockEntropy, DataProtectionScope.CurrentUser);
            }
            catch
            {
                return null;
            }
        }

        public static void ClearAutoUnlockKey(string dpapiFilePath)
        {
            try
            {
                if (File.Exists(dpapiFilePath)) File.Delete(dpapiFilePath);
            }
            catch
            {
            }
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            _timer?.Dispose();
            _timer = null;
            try
            {
                SystemEvents.SessionSwitch -= OnSessionSwitch;
                SystemEvents.PowerModeChanged -= OnPowerModeChanged;
            }
            catch
            {
            }
        }
    }
}
