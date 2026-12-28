#nullable enable
/*
 * Copyright (c) 2026 Bipul Jaishwal (SuperPutty Pro)
 * Licensed under the MIT License (see License.txt).
 */

using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;
using SuperPutty.Core.Updates;
using SuperPutty.Utils;
using SuperPutty.Windows.Updates;

namespace SuperPutty.Gui
{
    /// <summary>
    /// Theme-aware update UI shared by manual checks, update downloads, and checksum verification.
    /// </summary>
    public sealed class UpdateDialog : Form
    {
        private enum DialogKind
        {
            Checking,
            Latest,
            Available,
            Downloading,
            Verified,
            ReadyToInstall,
            Error
        }

        private readonly DialogKind _kind;
        private readonly string? _releaseUrl;
        private readonly SlimProgressBar _progressBar;
        private readonly Label _progressStage;
        private readonly Label _progressDetail;
        private bool _allowClose;
        private bool _cancelRaised;

        public event EventHandler? CancelRequested;

        private UpdateDialog(
            DialogKind kind,
            string title,
            string subtitle,
            string currentVersion,
            string? targetVersion,
            string? releaseUrl,
            UpdateVerificationResult? verification,
            string? verifiedPath,
            string? errorMessage)
        {
            _kind = kind;
            _releaseUrl = releaseUrl;

            Text = title;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            StartPosition = FormStartPosition.CenterParent;
            MaximizeBox = false;
            MinimizeBox = false;
            ShowInTaskbar = false;
            AutoScaleMode = AutoScaleMode.Dpi;
            ClientSize = new Size(620, 470);
            MinimumSize = new Size(560, 430);
            Font = new Font("Segoe UI", 9F);
            DoubleBuffered = true;

            ModernPalette p = ModernTheme.Palette;

            var hero = new Panel
            {
                Dock = DockStyle.Top,
                Height = 142,
                Padding = new Padding(24, 20, 24, 16),
                BackColor = p.ChromeBg
            };
            hero.Paint += (sender, e) => PaintHero(e.Graphics, hero.ClientRectangle, kind);

            var glyph = new Panel
            {
                Location = new Point(24, 28),
                Size = new Size(72, 72),
                BackColor = Color.Transparent
            };
            glyph.Paint += (sender, e) => PaintStatusGlyph(e.Graphics, glyph.ClientRectangle, kind);

            var titleLabel = new Label
            {
                Text = title,
                AutoSize = true,
                Font = new Font("Segoe UI", 17F, FontStyle.Bold),
                ForeColor = Color.White,
                BackColor = Color.Transparent,
                Location = new Point(116, 24)
            };
            var subtitleLabel = new Label
            {
                Text = subtitle,
                AutoSize = false,
                AutoEllipsis = true,
                Font = new Font("Segoe UI", 9.25F),
                ForeColor = Color.FromArgb(214, 226, 243),
                BackColor = Color.Transparent,
                Location = new Point(117, 63),
                Size = new Size(460, 46)
            };
            var eyebrow = new Label
            {
                Text = GetEyebrow(kind),
                AutoSize = true,
                Font = new Font("Segoe UI", 7.75F, FontStyle.Bold),
                ForeColor = Color.FromArgb(126, 190, 255),
                BackColor = Color.Transparent,
                Location = new Point(118, 111)
            };
            hero.Controls.Add(eyebrow);
            hero.Controls.Add(subtitleLabel);
            hero.Controls.Add(titleLabel);
            hero.Controls.Add(glyph);

            var body = new Panel
            {
                Dock = DockStyle.Fill,
                AutoScroll = true,
                Padding = new Padding(22, 18, 22, 12),
                BackColor = p.WindowBg
            };
            var stack = new TableLayoutPanel
            {
                Dock = DockStyle.Top,
                AutoSize = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink,
                ColumnCount = 1,
                Margin = Padding.Empty
            };
            stack.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));

            if (kind == DialogKind.Checking || kind == DialogKind.Downloading)
            {
                var progressCard = CreateCard(p);
                progressCard.Padding = new Padding(18, 16, 18, 16);
                _progressStage = new Label
                {
                    Dock = DockStyle.Top,
                    Height = 28,
                    Font = new Font("Segoe UI", 10.25F, FontStyle.Bold),
                    ForeColor = p.TextPrimary,
                    Text = kind == DialogKind.Checking
                        ? "Connecting to GitHub Releases"
                        : "Preparing secure download"
                };
                _progressDetail = new Label
                {
                    Dock = DockStyle.Top,
                    Height = 36,
                    Font = new Font("Segoe UI", 8.75F),
                    ForeColor = p.TextSecondary,
                    Text = kind == DialogKind.Checking
                        ? $"Checking for a release newer than {currentVersion}."
                        : $"SuperPutty Pro {targetVersion} will not run until its SHA-256 checksum is verified."
                };
                _progressBar = new SlimProgressBar(p.Accent, p.SurfaceAltBg)
                {
                    Dock = DockStyle.Top,
                    Height = 10,
                    Margin = new Padding(0, 8, 0, 0),
                    Indeterminate = true
                };
                progressCard.Controls.Add(_progressBar);
                progressCard.Controls.Add(_progressDetail);
                progressCard.Controls.Add(_progressStage);
                AddStackCard(stack, progressCard);

                AddStackCard(stack, CreateAssuranceCard(
                    p,
                    "Secure by default",
                    "HTTPS-only download · Release SHA-256 verification · Failed downloads are removed"));
            }
            else
            {
                _progressStage = new Label();
                _progressDetail = new Label();
                _progressBar = new SlimProgressBar(p.Accent, p.SurfaceAltBg);

                if (kind != DialogKind.Error)
                {
                    AddStackCard(stack, CreateVersionCard(p, currentVersion, targetVersion, kind));
                }

                if (kind == DialogKind.Verified || kind == DialogKind.ReadyToInstall)
                {
                    AddStackCard(stack, CreateVerificationCard(
                        p,
                        verification?.ExpectedSha256,
                        verification?.ActualSha256,
                        succeeded: true));
                    if (!string.IsNullOrWhiteSpace(verifiedPath))
                    {
                        AddStackCard(stack, CreateLocationCard(p, verifiedPath));
                    }
                }
                else if (kind == DialogKind.Error)
                {
                    AddStackCard(stack, CreateErrorCard(p, errorMessage));
                    if (verification != null &&
                        (!string.IsNullOrWhiteSpace(verification.ExpectedSha256) ||
                         !string.IsNullOrWhiteSpace(verification.ActualSha256)))
                    {
                        AddStackCard(stack, CreateVerificationCard(
                            p,
                            verification.ExpectedSha256,
                            verification.ActualSha256,
                            succeeded: false));
                    }
                }
                else if (kind == DialogKind.Available)
                {
                    AddStackCard(stack, CreateAssuranceCard(
                        p,
                        "Verified before installation",
                        "The installer will be checked against SHA256SUMS.txt. It is removed immediately if the hashes do not match."));
                }
                else if (kind == DialogKind.Latest)
                {
                    AddStackCard(stack, CreateAssuranceCard(
                        p,
                        "Everything is current",
                        "Your version matches the latest stable GitHub release. Microsoft Store installations receive updates through the Store."));
                }
            }

            body.Controls.Add(stack);

            var footer = new Panel
            {
                Dock = DockStyle.Bottom,
                Height = 68,
                Padding = new Padding(20, 14, 20, 14),
                BackColor = p.ChromeBg
            };
            var releaseLink = new LinkLabel
            {
                Text = "View release on GitHub",
                AutoSize = true,
                Location = new Point(20, 24),
                LinkColor = p.Accent,
                ActiveLinkColor = p.AccentHover,
                VisitedLinkColor = p.Accent,
                Visible = !string.IsNullOrWhiteSpace(releaseUrl)
            };
            releaseLink.LinkClicked += (sender, e) =>
            {
                if (!string.IsNullOrWhiteSpace(_releaseUrl))
                {
                    SafeProcessLauncher.OpenUrlOrFile(this, _releaseUrl, "Open Release");
                }
            };

            var primary = new Button
            {
                Text = GetPrimaryText(kind),
                Tag = "primary",
                Size = new Size(156, 36),
                Dock = DockStyle.Right
            };
            var secondary = new Button
            {
                Text = GetSecondaryText(kind),
                Size = new Size(114, 36),
                Dock = DockStyle.Right,
                Visible = HasSecondaryAction(kind)
            };
            StyleButton(primary, p, isPrimary: true);
            StyleButton(secondary, p, isPrimary: false);

            if (kind == DialogKind.Available || kind == DialogKind.Verified || kind == DialogKind.ReadyToInstall)
            {
                primary.DialogResult = DialogResult.Yes;
                secondary.DialogResult = DialogResult.No;
            }
            else if (IsOperation(kind))
            {
                primary.Enabled = false;
                secondary.Click += (sender, e) => RequestCancellation();
                secondary.DialogResult = DialogResult.None;
            }
            else
            {
                primary.DialogResult = DialogResult.OK;
            }

            var buttonHost = new TableLayoutPanel
            {
                Dock = DockStyle.Right,
                AutoSize = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink,
                ColumnCount = 2,
                RowCount = 1,
                Margin = Padding.Empty
            };
            buttonHost.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            buttonHost.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            if (secondary.Visible)
            {
                secondary.Margin = new Padding(0, 0, 10, 0);
                buttonHost.Controls.Add(secondary, 0, 0);
            }
            buttonHost.Controls.Add(primary, 1, 0);

            footer.Controls.Add(buttonHost);
            footer.Controls.Add(releaseLink);

            Controls.Add(body);
            Controls.Add(footer);
            Controls.Add(hero);
            AcceptButton = primary.Enabled ? primary : null;
            CancelButton = secondary.Visible ? secondary : primary.Enabled ? primary : null;

            ModernTheme.ApplyDwmWindowStyle(this, p.IsDark);
            ModernTheme.EnsureDialogFitsScreen(this);
            ModernTheme.FadeInWindow(this, 120);

            hero.BackColor = p.ChromeBg;
            body.BackColor = p.WindowBg;
            footer.BackColor = p.ChromeBg;
            titleLabel.ForeColor = Color.White;
            subtitleLabel.ForeColor = Color.FromArgb(214, 226, 243);
            eyebrow.ForeColor = Color.FromArgb(126, 190, 255);
            releaseLink.LinkColor = p.Accent;
        }

        public static UpdateDialog ShowChecking(IWin32Window owner, string currentVersion)
        {
            var dialog = new UpdateDialog(
                DialogKind.Checking,
                "Checking for updates",
                "Contacting GitHub Releases over HTTPS and comparing stable versions.",
                currentVersion,
                null,
                null,
                null,
                null,
                null);
            dialog.Show(owner);
            return dialog;
        }

        public static UpdateDialog ShowDownload(IWin32Window owner, ReleaseMetadata release, string currentVersion)
        {
            var dialog = new UpdateDialog(
                DialogKind.Downloading,
                $"Downloading {release.TagName}",
                "A secure installer is being downloaded. It will not launch until checksum verification completes.",
                currentVersion,
                release.TagName,
                release.HtmlUrl,
                null,
                null,
                null);
            dialog.Show(owner);
            return dialog;
        }

        public static bool ConfirmDownload(IWin32Window owner, ReleaseMetadata release, string currentVersion)
        {
            using var dialog = new UpdateDialog(
                DialogKind.Available,
                "A new release is available",
                "A newer stable version is ready for SuperPutty Pro.",
                currentVersion,
                release.TagName,
                release.HtmlUrl,
                null,
                null,
                null);
            return dialog.ShowDialog(owner) == DialogResult.Yes;
        }

        public static void ShowLatest(IWin32Window owner, string currentVersion, string latestVersion)
        {
            using var dialog = new UpdateDialog(
                DialogKind.Latest,
                "You're up to date",
                "SuperPutty Pro is running the latest stable release available.",
                currentVersion,
                latestVersion,
                GitHubHttpsUpdater.DefaultLatestReleaseApiUrl.Replace("api.github.com/repos/", "github.com/").Replace("/releases/latest", "/releases"),
                null,
                null,
                null);
            dialog.ShowDialog(owner);
        }

        public static bool ConfirmInstall(
            IWin32Window owner,
            ReleaseMetadata release,
            string currentVersion,
            UpdateVerificationResult? verification,
            string verifiedPath,
            bool alreadyDownloaded)
        {
            using var dialog = new UpdateDialog(
                alreadyDownloaded ? DialogKind.ReadyToInstall : DialogKind.Verified,
                alreadyDownloaded ? "Update ready to install" : "Checksum verified",
                alreadyDownloaded
                    ? "The previously downloaded installer is still valid and ready to launch."
                    : "The downloaded installer matches the release SHA-256 checksum exactly.",
                currentVersion,
                release.TagName,
                release.HtmlUrl,
                verification,
                verifiedPath,
                null);
            return dialog.ShowDialog(owner) == DialogResult.Yes;
        }

        public static void ShowError(
            IWin32Window owner,
            string title,
            string message,
            UpdateVerificationResult? verification = null,
            string? releaseUrl = null)
        {
            using var dialog = new UpdateDialog(
                DialogKind.Error,
                title,
                "No installer was launched. Review the details below and try again.",
                SuperPuTTY.Version,
                null,
                releaseUrl,
                verification,
                null,
                message);
            dialog.ShowDialog(owner);
        }

        public void SetDownloadProgress(long bytesRead, long? totalBytes)
        {
            if (IsDisposed || !IsHandleCreated)
            {
                return;
            }
            if (InvokeRequired)
            {
                BeginInvoke(new Action<long, long?>(SetDownloadProgress), bytesRead, totalBytes);
                return;
            }

            _progressBar.Indeterminate = false;
            double readMb = bytesRead / (1024.0 * 1024.0);
            if (totalBytes.HasValue && totalBytes.Value > 0)
            {
                int percent = (int)Math.Clamp(bytesRead * 100.0 / totalBytes.Value, 0, 100);
                double totalMb = totalBytes.Value / (1024.0 * 1024.0);
                _progressBar.Value = percent;
                _progressStage.Text = $"Downloading installer  ·  {percent}%";
                _progressDetail.Text = $"{readMb:0.0} MB of {totalMb:0.0} MB received over HTTPS.";
            }
            else
            {
                _progressBar.Indeterminate = true;
                _progressStage.Text = "Downloading installer";
                _progressDetail.Text = $"{readMb:0.0} MB received over HTTPS.";
            }
        }

        public void SetVerifying()
        {
            if (IsDisposed || !IsHandleCreated)
            {
                return;
            }
            if (InvokeRequired)
            {
                BeginInvoke(new Action(SetVerifying));
                return;
            }

            _progressBar.Value = 100;
            _progressBar.Indeterminate = true;
            _progressStage.Text = "Verifying SHA-256 checksum";
            _progressDetail.Text = "Comparing the downloaded installer with the published release checksum manifest.";
        }

        public void Dismiss()
        {
            if (IsDisposed)
            {
                return;
            }
            if (InvokeRequired)
            {
                BeginInvoke(new Action(Dismiss));
                return;
            }

            _allowClose = true;
            Close();
        }

        private void RequestCancellation()
        {
            if (_cancelRaised || !IsOperation(_kind))
            {
                return;
            }
            _cancelRaised = true;
            CancelRequested?.Invoke(this, EventArgs.Empty);
            if (!IsDisposed && IsHandleCreated && !InvokeRequired)
            {
                _progressStage.Text = "Cancelling safely…";
                _progressDetail.Text = "Removing any partial download and waiting for the secure updater to stop.";
                CancelButton = null;
            }
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            if (!_allowClose && IsOperation(_kind) && e.CloseReason == CloseReason.UserClosing)
            {
                e.Cancel = true;
                RequestCancellation();
                return;
            }
            base.OnFormClosing(e);
        }

        private static Panel CreateCard(ModernPalette palette)
        {
            var card = new Panel
            {
                AutoSize = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink,
                BackColor = palette.SurfaceBg,
                Margin = new Padding(0, 0, 0, 10),
                Padding = Padding.Empty
            };
            card.Paint += (sender, e) =>
            {
                e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
                Rectangle bounds = Rectangle.Inflate(card.ClientRectangle, -1, -1);
                using var path = ModernIcons.RoundedRect(bounds, 8);
                using var pen = new Pen(palette.BorderSoft);
                e.Graphics.DrawPath(pen, path);
            };
            return card;
        }

        private static void AddStackCard(TableLayoutPanel stack, Panel card)
        {
            card.Dock = DockStyle.Top;
            stack.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            stack.Controls.Add(card);
        }

        private static Panel CreateVersionCard(ModernPalette p, string currentVersion, string? targetVersion, DialogKind kind)
        {
            var card = CreateCard(p);
            card.Padding = new Padding(16, 13, 16, 13);

            var table = new TableLayoutPanel
            {
                Dock = DockStyle.Top,
                AutoSize = true,
                ColumnCount = 3,
                RowCount = 2,
                Margin = Padding.Empty
            };
            table.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50F));
            table.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 42F));
            table.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50F));

            var currentTitle = new Label
            {
                Text = "INSTALLED",
                AutoSize = true,
                Font = new Font("Segoe UI", 7.5F, FontStyle.Bold),
                ForeColor = p.TextMuted,
                Margin = new Padding(0, 0, 0, 4)
            };
            var currentValue = new Label
            {
                Text = "v" + currentVersion.TrimStart('v', 'V'),
                AutoSize = true,
                Font = new Font("Segoe UI Semibold", 12F, FontStyle.Bold),
                ForeColor = p.TextPrimary
            };
            var arrow = new Label
            {
                Text = kind == DialogKind.Latest ? "=" : "→",
                Dock = DockStyle.Fill,
                TextAlign = ContentAlignment.MiddleCenter,
                Font = new Font("Segoe UI", 15F),
                ForeColor = p.Accent
            };
            string targetTitleText = kind == DialogKind.Latest ? "LATEST STABLE" : "AVAILABLE";
            var targetTitle = new Label
            {
                Text = targetTitleText,
                AutoSize = true,
                Font = new Font("Segoe UI", 7.5F, FontStyle.Bold),
                ForeColor = p.Accent,
                Margin = new Padding(8, 0, 0, 4)
            };
            var targetValue = new Label
            {
                Text = targetVersion == null
                    ? currentVersion
                    : targetVersion,
                AutoSize = true,
                Font = new Font("Segoe UI Semibold", 12F, FontStyle.Bold),
                ForeColor = p.TextPrimary,
                Margin = new Padding(8, 0, 0, 0)
            };

            table.Controls.Add(currentTitle, 0, 0);
            table.Controls.Add(arrow, 1, 0);
            table.SetRowSpan(arrow, 2);
            table.Controls.Add(targetTitle, 2, 0);
            table.Controls.Add(currentValue, 0, 1);
            table.Controls.Add(targetValue, 2, 1);
            card.Controls.Add(table);
            return card;
        }

        private static Panel CreateAssuranceCard(ModernPalette p, string title, string text)
        {
            var card = CreateCard(p);
            Color accent = Color.FromArgb(40, 167, 111);
            card.BackColor = Blend(p.SurfaceBg, accent, p.IsDark ? 0.15 : 0.08);
            card.Padding = new Padding(16, 13, 16, 13);

            var layout = new TableLayoutPanel
            {
                Dock = DockStyle.Top,
                AutoSize = true,
                ColumnCount = 2,
                RowCount = 2,
                Margin = Padding.Empty
            };
            layout.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 34F));
            layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));

            var shield = new Panel { Size = new Size(28, 28), BackColor = Color.Transparent, Margin = Padding.Empty };
            shield.Paint += (sender, e) => PaintShield(e.Graphics, shield.ClientRectangle, accent);
            var heading = new Label
            {
                Text = title,
                AutoSize = true,
                Font = new Font("Segoe UI", 9.5F, FontStyle.Bold),
                ForeColor = p.TextPrimary,
                Margin = new Padding(0, 0, 0, 3)
            };
            var description = new Label
            {
                Text = text,
                AutoSize = true,
                MaximumSize = new Size(490, 0),
                Font = new Font("Segoe UI", 8.5F),
                ForeColor = p.TextSecondary
            };
            layout.Controls.Add(shield, 0, 0);
            layout.SetRowSpan(shield, 2);
            layout.Controls.Add(heading, 1, 0);
            layout.Controls.Add(description, 1, 1);
            card.Controls.Add(layout);
            return card;
        }

        private static Panel CreateVerificationCard(
            ModernPalette p,
            string? expectedHash,
            string? actualHash,
            bool succeeded)
        {
            var card = CreateCard(p);
            card.Padding = new Padding(16, 13, 16, 15);

            Color statusColor = succeeded ? Color.FromArgb(34, 166, 104) : Color.FromArgb(220, 65, 74);
            var heading = new Label
            {
                Dock = DockStyle.Top,
                Height = 25,
                Text = succeeded ? "✓  SHA-256 CHECKSUM MATCHED" : "!  SHA-256 VERIFICATION FAILED",
                Font = new Font("Segoe UI", 8.5F, FontStyle.Bold),
                ForeColor = statusColor
            };

            var hashes = new TableLayoutPanel
            {
                Dock = DockStyle.Top,
                AutoSize = true,
                ColumnCount = 2,
                RowCount = 2,
                Margin = new Padding(0, 4, 0, 0)
            };
            hashes.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 86F));
            hashes.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
            AddHashRow(hashes, 0, "Expected", expectedHash, p);
            AddHashRow(hashes, 1, "Downloaded", actualHash, p);

            card.Controls.Add(hashes);
            card.Controls.Add(heading);
            return card;
        }

        private static void AddHashRow(TableLayoutPanel table, int row, string label, string? hash, ModernPalette p)
        {
            var key = new Label
            {
                Text = label + ":",
                AutoSize = true,
                Font = new Font("Segoe UI", 8F, FontStyle.Bold),
                ForeColor = p.TextMuted,
                Margin = new Padding(0, 8, 8, 4)
            };
            var value = new TextBox
            {
                Text = string.IsNullOrWhiteSpace(hash) ? "Not available" : hash,
                ReadOnly = true,
                BorderStyle = BorderStyle.None,
                BackColor = p.SurfaceBg,
                ForeColor = p.TextSecondary,
                Font = new Font("Consolas", 8.1F),
                Dock = DockStyle.Fill,
                Margin = new Padding(0, 5, 0, 2),
                TabStop = false
            };
            table.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            table.Controls.Add(key, 0, row);
            table.Controls.Add(value, 1, row);
        }

        private static Panel CreateLocationCard(ModernPalette p, string path)
        {
            var card = CreateCard(p);
            card.Padding = new Padding(16, 11, 16, 12);
            var title = new Label
            {
                Text = "VERIFIED FILE",
                Dock = DockStyle.Top,
                Height = 20,
                Font = new Font("Segoe UI", 7.5F, FontStyle.Bold),
                ForeColor = p.TextMuted
            };
            var value = new TextBox
            {
                Text = path,
                Dock = DockStyle.Top,
                Height = 26,
                ReadOnly = true,
                BorderStyle = BorderStyle.None,
                BackColor = p.SurfaceBg,
                ForeColor = p.TextSecondary,
                Font = new Font("Consolas", 8.25F),
                Margin = Padding.Empty,
                TabStop = false
            };
            card.Controls.Add(value);
            card.Controls.Add(title);
            return card;
        }

        private static Panel CreateErrorCard(ModernPalette p, string? message)
        {
            var card = CreateCard(p);
            card.Padding = new Padding(16, 14, 16, 15);
            Color danger = Color.FromArgb(220, 65, 74);
            card.BackColor = Blend(p.SurfaceBg, danger, p.IsDark ? 0.14 : 0.07);
            var heading = new Label
            {
                Text = "The update was not trusted",
                Dock = DockStyle.Top,
                Height = 26,
                Font = new Font("Segoe UI", 10.25F, FontStyle.Bold),
                ForeColor = p.TextPrimary
            };
            var detail = new Label
            {
                Text = string.IsNullOrWhiteSpace(message)
                    ? "The update could not be completed safely."
                    : message,
                Dock = DockStyle.Top,
                AutoSize = true,
                MaximumSize = new Size(530, 0),
                Font = new Font("Segoe UI", 8.75F),
                ForeColor = p.TextSecondary,
                Padding = new Padding(0, 4, 0, 0)
            };
            card.Controls.Add(detail);
            card.Controls.Add(heading);
            return card;
        }

        private static string GetEyebrow(DialogKind kind)
        {
            return kind switch
            {
                DialogKind.Checking => "SECURE UPDATE CHECK",
                DialogKind.Available => "NEW STABLE RELEASE",
                DialogKind.Downloading => "HTTPS + SHA-256",
                DialogKind.Verified => "INTEGRITY CONFIRMED",
                DialogKind.ReadyToInstall => "VERIFIED INSTALLER",
                DialogKind.Error => "UPDATE STOPPED SAFELY",
                _ => "CURRENT RELEASE"
            };
        }

        private static string GetPrimaryText(DialogKind kind)
        {
            return kind switch
            {
                DialogKind.Available => "Download & verify",
                DialogKind.Verified or DialogKind.ReadyToInstall => "Install & restart",
                DialogKind.Checking or DialogKind.Downloading => "Working…",
                _ => "Done"
            };
        }

        private static string GetSecondaryText(DialogKind kind)
        {
            if (kind == DialogKind.Available || kind == DialogKind.Verified || kind == DialogKind.ReadyToInstall)
            {
                return "Later";
            }
            return "Cancel";
        }

        private static bool HasSecondaryAction(DialogKind kind)
        {
            return kind == DialogKind.Available ||
                   kind == DialogKind.Verified ||
                   kind == DialogKind.ReadyToInstall ||
                   IsOperation(kind);
        }

        private static bool IsOperation(DialogKind kind)
        {
            return kind == DialogKind.Checking || kind == DialogKind.Downloading;
        }

        private static void StyleButton(Button button, ModernPalette p, bool isPrimary)
        {
            button.FlatStyle = FlatStyle.Flat;
            button.Cursor = Cursors.Hand;
            button.BackColor = isPrimary ? p.Accent : p.SurfaceBg;
            button.ForeColor = isPrimary ? p.AccentText : p.TextPrimary;
            button.FlatAppearance.BorderSize = isPrimary ? 0 : 1;
            button.FlatAppearance.BorderColor = p.Border;
            button.FlatAppearance.MouseOverBackColor = isPrimary ? p.AccentHover : p.HoverBg;
            button.FlatAppearance.MouseDownBackColor = isPrimary ? p.Accent : p.PressedBg;
        }

        private static void PaintHero(Graphics g, Rectangle bounds, DialogKind kind)
        {
            Color start = Color.FromArgb(22, 31, 45);
            Color end = kind == DialogKind.Error
                ? Color.FromArgb(70, 34, 43)
                : kind == DialogKind.Verified || kind == DialogKind.ReadyToInstall
                    ? Color.FromArgb(24, 65, 57)
                    : Color.FromArgb(28, 68, 112);
            using var brush = new LinearGradientBrush(bounds, start, end, LinearGradientMode.Horizontal);
            g.FillRectangle(brush, bounds);
            using var accent = new Pen(Color.FromArgb(95, 255, 255, 255), 1F);
            g.DrawLine(accent, 0, bounds.Bottom - 1, bounds.Right, bounds.Bottom - 1);
        }

        private static void PaintStatusGlyph(Graphics g, Rectangle bounds, DialogKind kind)
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            Color accent = kind == DialogKind.Error
                ? Color.FromArgb(241, 93, 105)
                : kind == DialogKind.Verified || kind == DialogKind.ReadyToInstall || kind == DialogKind.Latest
                    ? Color.FromArgb(48, 201, 134)
                    : Color.FromArgb(75, 156, 255);
            Rectangle circle = Rectangle.Inflate(bounds, -3, -3);
            using var fill = new SolidBrush(Color.FromArgb(38, accent.R, accent.G, accent.B));
            using var border = new Pen(accent, 1.5F);
            g.FillEllipse(fill, circle);
            g.DrawEllipse(border, circle);

            using var pen = new Pen(accent, 4F)
            {
                StartCap = LineCap.Round,
                EndCap = LineCap.Round,
                LineJoin = LineJoin.Round
            };
            int cx = bounds.Left + bounds.Width / 2;
            int cy = bounds.Top + bounds.Height / 2;
            if (kind == DialogKind.Error)
            {
                g.DrawLine(pen, cx, cy - 16, cx, cy + 6);
                using var dot = new SolidBrush(accent);
                g.FillEllipse(dot, cx - 3, cy + 13, 6, 6);
            }
            else if (kind == DialogKind.Verified || kind == DialogKind.ReadyToInstall || kind == DialogKind.Latest)
            {
                g.DrawLines(pen, new[]
                {
                    new Point(cx - 17, cy + 1),
                    new Point(cx - 4, cy + 14),
                    new Point(cx + 19, cy - 13)
                });
            }
            else
            {
                g.DrawLine(pen, cx, cy - 18, cx, cy + 10);
                g.DrawLines(pen, new[]
                {
                    new Point(cx - 12, cy - 2),
                    new Point(cx, cy + 12),
                    new Point(cx + 12, cy - 2)
                });
                g.DrawLine(pen, cx - 17, cy + 20, cx + 17, cy + 20);
            }
        }

        private static void PaintShield(Graphics g, Rectangle bounds, Color accent)
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using var path = new GraphicsPath();
            float cx = bounds.Left + bounds.Width / 2F;
            path.AddLine(cx, bounds.Top + 2, bounds.Right - 4, bounds.Top + 7);
            path.AddLine(bounds.Right - 4, bounds.Top + 7, bounds.Right - 5, bounds.Bottom - 10);
            path.AddLine(bounds.Right - 5, bounds.Bottom - 10, cx, bounds.Bottom - 2);
            path.AddLine(cx, bounds.Bottom - 2, bounds.Left + 5, bounds.Bottom - 10);
            path.AddLine(bounds.Left + 5, bounds.Bottom - 10, bounds.Left + 4, bounds.Top + 7);
            path.CloseFigure();
            using var fill = new SolidBrush(Color.FromArgb(35, accent.R, accent.G, accent.B));
            using var border = new Pen(accent, 1.4F);
            g.FillPath(fill, path);
            g.DrawPath(border, path);
            using var check = new Pen(accent, 1.8F)
            {
                StartCap = LineCap.Round,
                EndCap = LineCap.Round
            };
            g.DrawLines(check, new[]
            {
                new PointF(cx - 6, bounds.Top + bounds.Height * 0.48F),
                new PointF(cx - 1, bounds.Top + bounds.Height * 0.63F),
                new PointF(cx + 8, bounds.Top + bounds.Height * 0.36F)
            });
        }

        private static Color Blend(Color baseColor, Color overlay, double opacity)
        {
            opacity = Math.Clamp(opacity, 0, 1);
            return Color.FromArgb(
                (int)(baseColor.R + (overlay.R - baseColor.R) * opacity),
                (int)(baseColor.G + (overlay.G - baseColor.G) * opacity),
                (int)(baseColor.B + (overlay.B - baseColor.B) * opacity));
        }

        private sealed class SlimProgressBar : Control
        {
            private readonly Color _accent;
            private readonly Color _track;
            private readonly Timer _timer;
            private int _value;
            private bool _indeterminate;
            private int _phase;

            public SlimProgressBar(Color accent, Color track)
            {
                _accent = accent;
                _track = track;
                SetStyle(
                    ControlStyles.AllPaintingInWmPaint |
                    ControlStyles.OptimizedDoubleBuffer |
                    ControlStyles.ResizeRedraw |
                    ControlStyles.UserPaint,
                    true);
                _timer = new Timer { Interval = 28 };
                _timer.Tick += (sender, e) =>
                {
                    _phase = (_phase + 3) % Math.Max(1, Width);
                    Invalidate();
                };
            }

            public bool Indeterminate
            {
                get => _indeterminate;
                set
                {
                    _indeterminate = value;
                    if (value)
                    {
                        if (!_timer.Enabled) _timer.Start();
                    }
                    else
                    {
                        _timer.Stop();
                    }
                    Invalidate();
                }
            }

            public int Value
            {
                get => _value;
                set
                {
                    _value = Math.Clamp(value, 0, 100);
                    Invalidate();
                }
            }

            protected override void OnPaint(PaintEventArgs e)
            {
                base.OnPaint(e);
                e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
                using var trackBrush = new SolidBrush(_track);
                using var trackPath = ModernIcons.RoundedRect(ClientRectangle, Math.Max(2, Height / 2));
                e.Graphics.FillPath(trackBrush, trackPath);

                Rectangle fillBounds;
                if (_indeterminate)
                {
                    int width = Math.Max(42, Width / 3);
                    int x = (_phase + width) % (Width + width) - width;
                    fillBounds = new Rectangle(x, 0, width, Height);
                }
                else
                {
                    fillBounds = new Rectangle(0, 0, (int)(Width * (_value / 100.0)), Height);
                }
                if (fillBounds.Width <= 0)
                {
                    return;
                }
                using var brush = new LinearGradientBrush(
                    fillBounds,
                    _accent,
                    Color.FromArgb(120, 190, 255),
                    LinearGradientMode.Horizontal);
                using var fillPath = ModernIcons.RoundedRect(fillBounds, Math.Max(2, Height / 2));
                e.Graphics.FillPath(brush, fillPath);
            }

            protected override void Dispose(bool disposing)
            {
                if (disposing)
                {
                    _timer.Stop();
                    _timer.Dispose();
                }
                base.Dispose(disposing);
            }
        }
    }
}
