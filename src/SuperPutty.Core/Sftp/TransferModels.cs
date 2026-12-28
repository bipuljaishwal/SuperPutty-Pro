/*
 * Copyright (c) 2009 - 2023 Jim Radford https://www.jimradford.com/
 * Copyright (c) 2026 Bipul Jaishwal (SuperPutty Pro)
 * Licensed under the MIT License (see License.txt).
 */

using System;
using System.IO;
using System.Text;

namespace SuperPutty.Core.Sftp
{
    public enum TransferDirection
    {
        Upload,
        Download
    }

    public enum TransferState
    {
        Queued,
        Running,
        Completed,
        Failed,
        Cancelled,
        Skipped
    }

    public enum OverwritePolicy
    {
        Ask,
        Overwrite,
        Skip,
        Rename
    }

    public sealed record TransferJobSnapshot(
        string Id,
        TransferDirection Direction,
        string LocalPath,
        string RemotePath,
        long TotalBytes,
        long TransferredBytes,
        double BytesPerSecond,
        TransferState State,
        bool VerifiedSha256,
        string? ErrorMessage)
    {
        public double ProgressFraction => TotalBytes > 0
            ? Math.Clamp((double)TransferredBytes / TotalBytes, 0.0, 1.0)
            : (State == TransferState.Completed ? 1.0 : 0.0);

        public TimeSpan? EstimatedRemaining =>
            State == TransferState.Running && BytesPerSecond > 1 && TotalBytes > TransferredBytes
                ? TimeSpan.FromSeconds((TotalBytes - TransferredBytes) / BytesPerSecond)
                : null;
    }

    /// <summary>
    /// Converts Unix POSIX permission bitmasks between octal (e.g. "0755" / "755")
    /// and symbolic strings (e.g. "rwxr-xr-x").
    /// </summary>
    public static class SftpPermissions
    {
        public static bool TryParseOctal(string? octal, out int mode)
        {
            mode = 0;
            if (string.IsNullOrWhiteSpace(octal)) return false;

            string clean = octal.Trim();
            if (clean.Length < 3 || clean.Length > 4) return false;
            foreach (char c in clean)
            {
                if (c < '0' || c > '7') return false;
            }

            mode = Convert.ToInt32(clean, 8);
            return mode >= 0 && mode <= 0x1FF; // 0000..0777
        }

        public static string ToOctal(int mode)
        {
            int masked = mode & 0x1FF;
            return Convert.ToString(masked, 8).PadLeft(4, '0');
        }

        public static string ToSymbolic(int mode)
        {
            int m = mode & 0x1FF;
            var sb = new StringBuilder(9);
            sb.Append((m & 0x100) != 0 ? 'r' : '-');
            sb.Append((m & 0x080) != 0 ? 'w' : '-');
            sb.Append((m & 0x040) != 0 ? 'x' : '-');
            sb.Append((m & 0x020) != 0 ? 'r' : '-');
            sb.Append((m & 0x010) != 0 ? 'w' : '-');
            sb.Append((m & 0x008) != 0 ? 'x' : '-');
            sb.Append((m & 0x004) != 0 ? 'r' : '-');
            sb.Append((m & 0x002) != 0 ? 'w' : '-');
            sb.Append((m & 0x001) != 0 ? 'x' : '-');
            return sb.ToString();
        }

        public static int FromBooleans(
            bool ownerRead, bool ownerWrite, bool ownerExec,
            bool groupRead, bool groupWrite, bool groupExec,
            bool otherRead, bool otherWrite, bool otherExec)
        {
            int m = 0;
            if (ownerRead) m |= 0x100;
            if (ownerWrite) m |= 0x080;
            if (ownerExec) m |= 0x040;
            if (groupRead) m |= 0x020;
            if (groupWrite) m |= 0x010;
            if (groupExec) m |= 0x008;
            if (otherRead) m |= 0x004;
            if (otherWrite) m |= 0x002;
            if (otherExec) m |= 0x001;
            return m;
        }
    }

    public static class SafeSftpPath
    {
        public static string CombineRemote(string baseDir, string name)
        {
            string b = (baseDir ?? "/").Replace('\\', '/').TrimEnd('/');
            string n = (name ?? string.Empty).Replace('\\', '/').Trim('/');
            if (string.IsNullOrEmpty(b)) return "/" + n;
            if (string.IsNullOrEmpty(n)) return b;
            return b + "/" + n;
        }

        /// <summary>
        /// Resolves a remote file name safely inside a local base directory, rejecting any
        /// path traversal sequences ("..", rooted paths, or separators escaping baseDir).
        /// </summary>
        public static string ResolveSafeLocalChildPath(string localBaseDir, string childName)
        {
            if (string.IsNullOrWhiteSpace(localBaseDir))
                throw new ArgumentException("Base directory is required.", nameof(localBaseDir));
            if (string.IsNullOrWhiteSpace(childName))
                throw new ArgumentException("Child name is required.", nameof(childName));

            string baseFull = Path.GetFullPath(localBaseDir);
            string safeLeaf = Path.GetFileName(childName.Replace('/', Path.DirectorySeparatorChar).Replace('\\', Path.DirectorySeparatorChar));
            if (string.IsNullOrEmpty(safeLeaf) || safeLeaf == "." || safeLeaf == "..")
                throw new InvalidOperationException($"Unsafe SFTP entry name rejected: '{childName}'.");

            string combined = Path.GetFullPath(Path.Combine(baseFull, safeLeaf));
            string baseWithSep = baseFull.EndsWith(Path.DirectorySeparatorChar)
                ? baseFull
                : baseFull + Path.DirectorySeparatorChar;
            if (!combined.StartsWith(baseWithSep, StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException($"Path traversal blocked for SFTP entry: '{childName}'.");

            return combined;
        }

        public static string FormatBytes(long bytes)
        {
            if (bytes < 1024) return $"{bytes} B";
            double kb = bytes / 1024.0;
            if (kb < 1024) return $"{kb:0.0} KB";
            double mb = kb / 1024.0;
            if (mb < 1024) return $"{mb:0.0} MB";
            return $"{mb / 1024.0:0.00} GB";
        }
    }
}
