/*
 * Copyright (c) 2009 - 2023 Jim Radford https://www.jimradford.com/
 * Copyright (c) 2026 Bipul Jaishwal (SuperPutty Pro)
 * Licensed under the MIT License (see License.txt).
 */

using System;
using System.Drawing;
using System.Windows.Forms;
using SuperPutty.Core.Models;
using SuperPutty.Core.Security;
using SuperPutty.Data;

namespace SuperPutty.Gui
{
    public static class EnvironmentVisuals
    {
        public static EnvironmentTag GetEnvironment(SessionData? session)
        {
            if (session == null) return EnvironmentTag.Unspecified;
            return SafetyGuardService.InferEnvironment(session.Tags, session.SessionId);
        }

        public static Color? GetAccentColor(EnvironmentTag env)
        {
            return env switch
            {
                EnvironmentTag.Prod => Color.FromArgb(220, 53, 69),     // Red
                EnvironmentTag.Staging => Color.FromArgb(245, 158, 11), // Amber
                EnvironmentTag.Dev => Color.FromArgb(16, 185, 129),     // Green
                _ => null
            };
        }

        public static string GetBadgeText(EnvironmentTag env)
        {
            return env switch
            {
                EnvironmentTag.Prod => "PROD",
                EnvironmentTag.Staging => "STAGING",
                EnvironmentTag.Dev => "DEV",
                _ => string.Empty
            };
        }

        public static bool ConfirmIfRequired(IWin32Window owner, SafetyDecision decision, string title)
        {
            if (!decision.RequiresConfirmation)
            {
                return true;
            }

            DialogResult result = MessageBox.Show(
                owner,
                (decision.Reason ?? "This operation targets a protected environment.") + "\n\nAre you sure you want to continue?",
                title,
                MessageBoxButtons.YesNo,
                MessageBoxIcon.Warning,
                MessageBoxDefaultButton.Button2);
            return result == DialogResult.Yes;
        }
    }
}
