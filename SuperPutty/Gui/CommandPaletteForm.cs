/*
 * Copyright (c) 2009 - 2023 Jim Radford https://www.jimradford.com/
 * Copyright (c) 2026 Bipul Jaishwal (SuperPutty Pro)
 * Licensed under the MIT License (see License.txt).
 */

using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;
using SuperPutty.Utils;

namespace SuperPutty.Gui
{
    public sealed class CommandPaletteItem
    {
        public string Category { get; set; } = string.Empty;
        public string Title { get; set; } = string.Empty;
        public string Subtitle { get; set; } = string.Empty;
        public string Tags { get; set; } = string.Empty;
        public int PriorityBonus { get; set; }
        public Action Execute { get; set; }
    }

    /// <summary>
    /// Non-modal, double-buffered, keyboard-driven fuzzy-search Command Palette (Ctrl+K).
    /// Caches GDI fonts to avoid leaks/stutter and dismisses cleanly when clicking another app.
    /// </summary>
    public sealed class CommandPaletteForm : Form
    {
        private sealed class SmoothListBox : ListBox
        {
            public SmoothListBox()
            {
                DoubleBuffered = true;
                SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint, true);
            }
        }

        private readonly List<CommandPaletteItem> allItems;
        private readonly List<CommandPaletteItem> filteredItems = new List<CommandPaletteItem>();
        private readonly TextBox searchBox;
        private readonly SmoothListBox resultsList;
        private readonly Label hintLabel;
        private readonly ModernPalette palette;
        private readonly Font searchFont;
        private readonly Font titleFont;
        private readonly Font subFont;
        private readonly Font badgeFont;
        private readonly Font hintFont;
        private bool closing;

        public CommandPaletteForm(IEnumerable<CommandPaletteItem> items)
        {
            this.allItems = (items ?? Enumerable.Empty<CommandPaletteItem>()).ToList();
            this.palette = ModernTheme.Palette;

            this.searchFont = new Font("Segoe UI", 12F, FontStyle.Regular);
            this.titleFont = new Font("Segoe UI", 9.75F, FontStyle.Bold);
            this.subFont = new Font("Segoe UI", 8.5F, FontStyle.Regular);
            this.badgeFont = new Font("Segoe UI", 7.5F, FontStyle.Bold);
            this.hintFont = new Font("Segoe UI", 8.5F, FontStyle.Regular);

            this.FormBorderStyle = FormBorderStyle.None;
            this.StartPosition = FormStartPosition.Manual;
            this.ShowInTaskbar = false;
            this.KeyPreview = true;
            this.DoubleBuffered = true;
            this.Size = new Size(640, 420);
            this.BackColor = palette.SurfaceBg;
            this.Padding = new Padding(1);

            var outerBorder = new Panel
            {
                Dock = DockStyle.Fill,
                BackColor = palette.SurfaceBg,
                Padding = new Padding(12)
            };
            outerBorder.Paint += (s, e) =>
            {
                using (var pen = new Pen(palette.Border, 1))
                {
                    e.Graphics.DrawRectangle(pen, 0, 0, outerBorder.Width - 1, outerBorder.Height - 1);
                }
            };

            var searchContainer = new Panel
            {
                Dock = DockStyle.Top,
                Height = 42,
                BackColor = palette.InputBg,
                Padding = new Padding(10, 9, 10, 8)
            };
            searchContainer.Paint += (s, e) =>
            {
                using (var pen = new Pen(palette.Accent, 1))
                {
                    e.Graphics.DrawRectangle(pen, 0, 0, searchContainer.Width - 1, searchContainer.Height - 1);
                }
            };

            searchBox = new TextBox
            {
                Dock = DockStyle.Fill,
                BorderStyle = BorderStyle.None,
                BackColor = palette.InputBg,
                ForeColor = palette.TextPrimary,
                Font = searchFont,
                PlaceholderText = "Search sessions, #tags, open tabs, snippets, or actions..."
            };
            searchBox.TextChanged += (s, e) => ApplyFilter();
            searchBox.KeyDown += SearchBox_KeyDown;
            searchContainer.Controls.Add(searchBox);

            resultsList = new SmoothListBox
            {
                Dock = DockStyle.Fill,
                BorderStyle = BorderStyle.None,
                BackColor = palette.SurfaceBg,
                ForeColor = palette.TextPrimary,
                DrawMode = DrawMode.OwnerDrawFixed,
                ItemHeight = 48,
                IntegralHeight = false,
                TabStop = false
            };
            resultsList.DrawItem += ResultsList_DrawItem;
            resultsList.MouseDoubleClick += (s, e) => ExecuteSelected();
            resultsList.MouseClick += (s, e) =>
            {
                int idx = resultsList.IndexFromPoint(e.Location);
                if (idx >= 0)
                {
                    resultsList.SelectedIndex = idx;
                }
            };

            hintLabel = new Label
            {
                Dock = DockStyle.Bottom,
                Height = 24,
                Text = "↑/↓ navigate  •  Enter run  •  #tag filter  •  Esc / Ctrl+K close",
                ForeColor = palette.TextMuted,
                Font = hintFont,
                TextAlign = ContentAlignment.MiddleLeft
            };

            var spacer = new Panel { Dock = DockStyle.Top, Height = 8, BackColor = palette.SurfaceBg };

            outerBorder.Controls.Add(resultsList);
            outerBorder.Controls.Add(spacer);
            outerBorder.Controls.Add(searchContainer);
            outerBorder.Controls.Add(hintLabel);
            this.Controls.Add(outerBorder);

            // Non-modal Deactivate safely closes asynchronously so clicking another app never freezes focus.
            this.Deactivate += (s, e) => RequestClose();

            ApplyFilter();
        }

        public void PositionOverOwner(Form owner)
        {
            if (owner == null) return;
            int x = owner.Left + Math.Max(0, (owner.Width - this.Width) / 2);
            int y = owner.Top + Math.Max(40, Math.Min(120, (owner.Height - this.Height) / 4));
            Rectangle workArea = Screen.FromControl(owner).WorkingArea;
            x = Math.Clamp(x, workArea.Left + 8, Math.Max(workArea.Left + 8, workArea.Right - this.Width - 8));
            y = Math.Clamp(y, workArea.Top + 8, Math.Max(workArea.Top + 8, workArea.Bottom - this.Height - 8));
            this.Location = new Point(x, y);
        }

        public void RequestClose()
        {
            if (closing || this.IsDisposed)
            {
                return;
            }
            closing = true;
            if (this.IsHandleCreated)
            {
                this.BeginInvoke(new Action(() =>
                {
                    if (!this.IsDisposed)
                    {
                        this.Close();
                    }
                }));
            }
            else
            {
                this.Close();
            }
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            ModernTheme.ApplyDwmWindowStyle(this, palette.IsDark);
        }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            searchBox.Focus();
            this.Activate();
        }

        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            if (keyData == Keys.Escape || keyData == (Keys.Control | Keys.K))
            {
                RequestClose();
                return true;
            }
            return base.ProcessCmdKey(ref msg, keyData);
        }

        private void SearchBox_KeyDown(object sender, KeyEventArgs e)
        {
            if (e.KeyCode == Keys.Down)
            {
                if (filteredItems.Count > 0)
                {
                    resultsList.SelectedIndex = Math.Min(resultsList.SelectedIndex + 1, filteredItems.Count - 1);
                }
                e.Handled = true;
            }
            else if (e.KeyCode == Keys.Up)
            {
                if (filteredItems.Count > 0)
                {
                    resultsList.SelectedIndex = Math.Max(resultsList.SelectedIndex - 1, 0);
                }
                e.Handled = true;
            }
            else if (e.KeyCode == Keys.Enter)
            {
                e.SuppressKeyPress = true;
                ExecuteSelected();
            }
            else if (e.KeyCode == Keys.Escape)
            {
                e.SuppressKeyPress = true;
                RequestClose();
            }
        }

        private void ApplyFilter()
        {
            ParsedPaletteQuery parsed = FuzzyMatcher.ParseQuery(searchBox.Text);
            filteredItems.Clear();

            var scored = new List<(CommandPaletteItem item, int score)>();
            foreach (CommandPaletteItem item in allItems)
            {
                if (!FuzzyMatcher.MatchesTags(item.Tags, parsed.RequiredTags))
                {
                    continue;
                }

                if (string.IsNullOrWhiteSpace(parsed.TextQuery))
                {
                    scored.Add((item, item.PriorityBonus));
                    continue;
                }

                int titleScore = FuzzyMatcher.Score(item.Title, parsed.TextQuery);
                int subScore = FuzzyMatcher.Score(item.Subtitle, parsed.TextQuery);
                int catScore = FuzzyMatcher.Score(item.Category, parsed.TextQuery);
                int tagScore = FuzzyMatcher.Score(item.Tags, parsed.TextQuery);

                int best = Math.Max(
                    titleScore >= 0 ? titleScore + 200 : -1,
                    Math.Max(
                        subScore,
                        Math.Max(catScore >= 0 ? catScore - 200 : -1, tagScore)));

                if (best >= 0)
                {
                    scored.Add((item, best + item.PriorityBonus));
                }
            }

            foreach (var entry in scored.OrderByDescending(x => x.score).ThenBy(x => x.item.Title, StringComparer.OrdinalIgnoreCase).Take(60))
            {
                filteredItems.Add(entry.item);
            }

            resultsList.BeginUpdate();
            resultsList.Items.Clear();
            foreach (CommandPaletteItem item in filteredItems)
            {
                resultsList.Items.Add(item);
            }
            if (resultsList.Items.Count > 0)
            {
                resultsList.SelectedIndex = 0;
            }
            resultsList.EndUpdate();
        }

        private void ExecuteSelected()
        {
            int idx = resultsList.SelectedIndex;
            if (idx < 0 || idx >= filteredItems.Count)
            {
                return;
            }

            Action action = filteredItems[idx].Execute;
            Form owner = this.Owner;
            closing = true;
            this.Close();

            if (action != null)
            {
                if (owner != null && owner.IsHandleCreated && !owner.IsDisposed)
                {
                    owner.BeginInvoke(action);
                }
                else
                {
                    action();
                }
            }
        }

        private void ResultsList_DrawItem(object sender, DrawItemEventArgs e)
        {
            if (e.Index < 0 || e.Index >= filteredItems.Count)
            {
                return;
            }

            CommandPaletteItem item = filteredItems[e.Index];
            bool selected = (e.State & DrawItemState.Selected) == DrawItemState.Selected;

            Color bg = selected ? palette.SelectedBg : palette.SurfaceBg;
            using (var bgBrush = new SolidBrush(bg))
            {
                e.Graphics.FillRectangle(bgBrush, e.Bounds);
            }

            if (selected)
            {
                using (var accentBrush = new SolidBrush(palette.Accent))
                {
                    e.Graphics.FillRectangle(accentBrush, e.Bounds.X, e.Bounds.Y + 4, 3, e.Bounds.Height - 8);
                }
            }

            var badgeRect = new Rectangle(e.Bounds.Right - 90, e.Bounds.Y + 13, 80, 22);
            using (var badgeBrush = new SolidBrush(selected ? palette.HoverBg : palette.SurfaceAltBg))
            {
                e.Graphics.FillRectangle(badgeBrush, badgeRect);
            }
            TextRenderer.DrawText(
                e.Graphics,
                item.Category,
                badgeFont,
                badgeRect,
                palette.TextSecondary,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);

            var titleRect = new Rectangle(e.Bounds.X + 12, e.Bounds.Y + 5, e.Bounds.Width - 114, 20);
            TextRenderer.DrawText(
                e.Graphics,
                item.Title,
                titleFont,
                titleRect,
                palette.TextPrimary,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);

            string detail = string.IsNullOrWhiteSpace(item.Tags)
                ? item.Subtitle
                : $"{item.Subtitle}  [{item.Tags}]";
            var subRect = new Rectangle(e.Bounds.X + 12, e.Bounds.Y + 25, e.Bounds.Width - 114, 18);
            TextRenderer.DrawText(
                e.Graphics,
                detail,
                subFont,
                subRect,
                palette.TextSecondary,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                searchFont.Dispose();
                titleFont.Dispose();
                subFont.Dispose();
                badgeFont.Dispose();
                hintFont.Dispose();
            }
            base.Dispose(disposing);
        }
    }
}
