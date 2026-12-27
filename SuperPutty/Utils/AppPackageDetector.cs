/*
 * Copyright (c) 2026 Bipul Jaishwal (SuperPutty Pro)
 * Licensed under the MIT License (see License.txt).
 */

using System;
using System.Runtime.InteropServices;
using System.Text;

namespace SuperPutty.Utils
{
    /// <summary>
    /// Detects whether SuperPutty Pro is running as a Microsoft Store / MSIX package
    /// so GitHub-release update notifications are shown only for standalone GitHub builds.
    /// </summary>
    public static class AppPackageDetector
    {
        private const int APPMODEL_ERROR_NO_PACKAGE = 15700;
        private const int ERROR_INSUFFICIENT_BUFFER = 122;

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = false)]
        private static extern int GetCurrentPackageFullName(ref int packageFullNameLength, StringBuilder packageFullName);

        public static bool IsStorePackaged()
        {
            try
            {
                int length = 0;
                int result = GetCurrentPackageFullName(ref length, null);
                if (result == APPMODEL_ERROR_NO_PACKAGE)
                {
                    return false;
                }
                return result == ERROR_INSUFFICIENT_BUFFER || result == 0;
            }
            catch
            {
                return false;
            }
        }
    }
}
