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

        /// <summary>
        /// Broadcast confirmation dialog that lets users opt out of repeated prompts for
        /// simple single-line commands while Broadcast stays ON. Multi-line and high-risk
        /// commands ALWAYS prompt regardless of session preference.
        /// </summary>
        public static bool ConfirmBroadcast(
            IWin32Window owner,
            SafetyDecision decision,
            string title,
            string commandText,
            bool isHighRisk,
            out bool suppressSimpleForSession)
        {
            suppressSimpleForSession = false;
            if (!decision.RequiresConfirmation)
            {
                return true;
            }

            using var dlg = new Form
            {
                Text = title,
                FormBorderStyle = FormBorderStyle.FixedDialog,
                StartPosition = FormStartPosition.CenterParent,
                MaximizeBox = false,
                MinimizeBox = false,
                ShowInTaskbar = false,
                ClientSize = new Size(460, isHighRisk ? 185 : 210),
                Font = new Font("Segoe UI", 9F)
            };

            string preview = (commandText ?? string.Empty).Replace("\r", " ").Replace("\n", " ↵ ");
            if (preview.Length > 72) preview = preview.Substring(0, 72) + "…";

            var lblReason = new Label
            {
                Text = (decision.Reason ?? "This operation targets a protected environment.") +
                       $"\n\nCommand:  {preview}" +
                       (isHighRisk ? "\n(High-risk / multi-line commands always require confirmation.)" : string.Empty),
                Location = new Point(18, 16),
                Size = new Size(424, isHighRisk ? 96 : 86)
            };

            CheckBox? chkSuppress = null;
            if (!isHighRisk)
            {
                chkSuppress = new CheckBox
                {
                    Text = "Don't ask again for simple single-line commands while Broadcast stays ON",
                    Location = new Point(18, 112),
                    Size = new Size(424, 24),
                    AutoSize = false
                };
                dlg.Controls.Add(chkSuppress);
            }

            var btnYes = new Button
            {
                Text = "Run Broadcast",
                DialogResult = DialogResult.Yes,
                Size = new Size(116, 30),
                Location = new Point(236, isHighRisk ? 136 : 160),
                FlatStyle = FlatStyle.Flat,
                BackColor = Color.FromArgb(196, 54, 54),
                ForeColor = Color.White
            };
            btnYes.FlatAppearance.BorderSize = 0;
            btnYes.FlatAppearance.MouseOverBackColor = Color.FromArgb(165, 38, 38);
            btnYes.FlatAppearance.MouseDownBackColor = Color.FromArgb(136, 28, 28);

            var btnNo = new Button
            {
                Text = "Cancel",
                DialogResult = DialogResult.No,
                Size = new Size(84, 30),
                Location = new Point(358, isHighRisk ? 136 : 160)
            };

            dlg.Controls.Add(lblReason);
            dlg.Controls.Add(btnYes);
            dlg.Controls.Add(btnNo);
            dlg.AcceptButton = btnNo;
            dlg.CancelButton = btnNo;
            ModernTheme.ApplyTheme(dlg);
            // Re-assert high-contrast crimson hover on the destructive confirm button after ApplyTheme.
            btnYes.BackColor = Color.FromArgb(196, 54, 54);
            btnYes.ForeColor = Color.White;
            btnYes.FlatAppearance.BorderSize = 0;
            btnYes.FlatAppearance.MouseOverBackColor = Color.FromArgb(165, 38, 38);
            btnYes.FlatAppearance.MouseDownBackColor = Color.FromArgb(136, 28, 28);

            bool ok = dlg.ShowDialog(owner) == DialogResult.Yes;
            if (ok && chkSuppress != null && chkSuppress.Checked)
            {
                suppressSimpleForSession = true;
            }
            return ok;
        }
    }
}
