/*
 * Copyright (c) 2026 Bipul Jaishwal
 * Licensed under the MIT License (see License.txt).
 */

using System;
using System.Drawing;
using System.Drawing.Drawing2D;

namespace SuperPutty.Gui
{
    /// <summary>
    /// Generates crisp, anti-aliased modern vector icons inspired by Fluent / Lucide / Windows Terminal
    /// without requiring external binary assets.
    /// </summary>
    public static class ModernIcons
    {
        private static Bitmap TryLoadEmbeddedLogo(int size)
        {
            try
            {
                var asm = typeof(ModernIcons).Assembly;
                using var stream = asm.GetManifestResourceStream("SuperPutty.Resources.app-logo.png");
                if (stream == null) return null;
                using var src = new Bitmap(stream);
                var scaled = new Bitmap(size, size);
                using (Graphics g = Graphics.FromImage(scaled))
                {
                    g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                    g.SmoothingMode = SmoothingMode.AntiAlias;
                    g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                    g.CompositingQuality = CompositingQuality.HighQuality;
                    g.Clear(Color.Transparent);
                    g.DrawImage(src, new Rectangle(0, 0, size, size));
                }
                return scaled;
            }
            catch
            {
                return null;
            }
        }

        public static Bitmap CreateAppLogo(int size)
        {
            Bitmap embedded = TryLoadEmbeddedLogo(size);
            if (embedded != null) return embedded;

            Bitmap bmp = new Bitmap(size, size);
            using (Graphics g = Graphics.FromImage(bmp))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                g.Clear(Color.Transparent);

                int pad = Math.Max(2, size / 16);
                Rectangle rect = new Rectangle(pad, pad, size - pad * 2, size - pad * 2);
                int radius = Math.Max(8, size / 5);

                using (GraphicsPath bg = RoundedRect(rect, radius))
                using (LinearGradientBrush bgBrush = new LinearGradientBrush(
                    rect,
                    Color.FromArgb(24, 34, 48),
                    Color.FromArgb(14, 19, 27),
                    45f))
                using (Pen borderPen = new Pen(Color.FromArgb(62, 130, 246), Math.Max(1.5f, size / 36f)))
                {
                    g.FillPath(bgBrush, bg);
                    g.DrawPath(borderPen, bg);
                }

                // Subtle top window bar strip
                int barH = Math.Max(6, size / 5);
                float dotR = Math.Max(2f, size / 24f);
                float dotY = pad + barH * 0.62f;
                using (SolidBrush rBrush = new SolidBrush(Color.FromArgb(239, 98, 98)))
                using (SolidBrush yBrush = new SolidBrush(Color.FromArgb(245, 190, 65)))
                using (SolidBrush gBrush = new SolidBrush(Color.FromArgb(88, 204, 118)))
                {
                    g.FillEllipse(rBrush, pad + size * 0.12f, dotY - dotR, dotR * 2, dotR * 2);
                    g.FillEllipse(yBrush, pad + size * 0.22f, dotY - dotR, dotR * 2, dotR * 2);
                    g.FillEllipse(gBrush, pad + size * 0.32f, dotY - dotR, dotR * 2, dotR * 2);
                }

                // Terminal prompt chevron ">_"
                float stroke = Math.Max(2.2f, size / 12f);
                using (Pen promptPen = new Pen(Color.FromArgb(96, 180, 255), stroke))
                {
                    promptPen.StartCap = LineCap.Round;
                    promptPen.EndCap = LineCap.Round;
                    promptPen.LineJoin = LineJoin.Round;

                    float x1 = pad + size * 0.22f;
                    float x2 = pad + size * 0.42f;
                    float yMid = pad + size * 0.56f;
                    float yOff = size * 0.13f;
                    g.DrawLines(promptPen, new[]
                    {
                        new PointF(x1, yMid - yOff),
                        new PointF(x2, yMid),
                        new PointF(x1, yMid + yOff)
                    });
                }

                using (Pen curPen = new Pen(Color.FromArgb(124, 219, 108), stroke))
                {
                    curPen.StartCap = LineCap.Round;
                    curPen.EndCap = LineCap.Round;
                    float cy = pad + size * 0.69f;
                    g.DrawLine(curPen, pad + size * 0.48f, cy, pad + size * 0.72f, cy);
                }
            }
            return bmp;
        }

        public static Bitmap CreateTerminalIcon(int size, Color fg, Color accent)
        {
            Bitmap bmp = new Bitmap(size, size);
            using (Graphics g = Graphics.FromImage(bmp))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.Clear(Color.Transparent);
                float s = size;
                using (Pen pen = new Pen(fg, Math.Max(1.3f, s / 11f)))
                {
                    pen.LineJoin = LineJoin.Round;
                    using (GraphicsPath box = RoundedRect(new Rectangle(1, 2, size - 2, size - 4), 3))
                    {
                        g.DrawPath(pen, box);
                    }
                }
                using (Pen p = new Pen(accent, Math.Max(1.4f, s / 10f)))
                {
                    p.StartCap = LineCap.Round;
                    p.EndCap = LineCap.Round;
                    p.LineJoin = LineJoin.Round;
                    g.DrawLines(p, new[]
                    {
                        new PointF(s * 0.26f, s * 0.36f),
                        new PointF(s * 0.45f, s * 0.52f),
                        new PointF(s * 0.26f, s * 0.68f)
                    });
                    g.DrawLine(p, s * 0.52f, s * 0.68f, s * 0.74f, s * 0.68f);
                }
            }
            return bmp;
        }

        public static Bitmap CreatePlusIcon(int size, Color fg)
        {
            Bitmap bmp = new Bitmap(size, size);
            using (Graphics g = Graphics.FromImage(bmp))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.Clear(Color.Transparent);
                float s = size;
                float m = s * 0.24f;
                using (Pen p = new Pen(fg, Math.Max(1.5f, s / 9f)))
                {
                    p.StartCap = LineCap.Round;
                    p.EndCap = LineCap.Round;
                    g.DrawLine(p, s / 2f, m, s / 2f, s - m);
                    g.DrawLine(p, m, s / 2f, s - m, s / 2f);
                }
            }
            return bmp;
        }

        public static Bitmap CreateFolderIcon(int size, Color fg)
        {
            Bitmap bmp = new Bitmap(size, size);
            using (Graphics g = Graphics.FromImage(bmp))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.Clear(Color.Transparent);
                float s = size;
                using (Pen p = new Pen(fg, Math.Max(1.3f, s / 11f)))
                {
                    p.LineJoin = LineJoin.Round;
                    GraphicsPath path = new GraphicsPath();
                    path.AddLine(s * 0.12f, s * 0.25f, s * 0.40f, s * 0.25f);
                    path.AddLine(s * 0.40f, s * 0.25f, s * 0.50f, s * 0.36f);
                    path.AddLine(s * 0.50f, s * 0.36f, s * 0.88f, s * 0.36f);
                    path.AddLine(s * 0.88f, s * 0.36f, s * 0.88f, s * 0.78f);
                    path.AddLine(s * 0.88f, s * 0.78f, s * 0.12f, s * 0.78f);
                    path.CloseFigure();
                    g.DrawPath(p, path);
                    path.Dispose();
                }
            }
            return bmp;
        }

        public static Bitmap CreateSearchIcon(int size, Color fg)
        {
            Bitmap bmp = new Bitmap(size, size);
            using (Graphics g = Graphics.FromImage(bmp))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.Clear(Color.Transparent);
                float s = size;
                using (Pen p = new Pen(fg, Math.Max(1.4f, s / 10f)))
                {
                    p.StartCap = LineCap.Round;
                    p.EndCap = LineCap.Round;
                    g.DrawEllipse(p, s * 0.15f, s * 0.15f, s * 0.48f, s * 0.48f);
                    g.DrawLine(p, s * 0.57f, s * 0.57f, s * 0.84f, s * 0.84f);
                }
            }
            return bmp;
        }

        public static Bitmap CreateImportIcon(int size, Color fg)
        {
            Bitmap bmp = new Bitmap(size, size);
            using (Graphics g = Graphics.FromImage(bmp))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.Clear(Color.Transparent);
                float s = size;
                using (Pen p = new Pen(fg, Math.Max(1.4f, s / 10f)))
                {
                    p.StartCap = LineCap.Round;
                    p.EndCap = LineCap.Round;
                    p.LineJoin = LineJoin.Round;
                    // Down arrow
                    g.DrawLine(p, s * 0.50f, s * 0.16f, s * 0.50f, s * 0.62f);
                    g.DrawLines(p, new[]
                    {
                        new PointF(s * 0.30f, s * 0.46f),
                        new PointF(s * 0.50f, s * 0.64f),
                        new PointF(s * 0.70f, s * 0.46f)
                    });
                    // Tray
                    g.DrawLines(p, new[]
                    {
                        new PointF(s * 0.16f, s * 0.64f),
                        new PointF(s * 0.16f, s * 0.82f),
                        new PointF(s * 0.84f, s * 0.82f),
                        new PointF(s * 0.84f, s * 0.64f)
                    });
                }
            }
            return bmp;
        }

        public static Bitmap CreateConnectIcon(int size, Color accent)
        {
            Bitmap bmp = new Bitmap(size, size);
            using (Graphics g = Graphics.FromImage(bmp))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.Clear(Color.Transparent);
                float s = size;
                using (SolidBrush b = new SolidBrush(accent))
                {
                    PointF[] tri =
                    {
                        new PointF(s * 0.28f, s * 0.20f),
                        new PointF(s * 0.80f, s * 0.50f),
                        new PointF(s * 0.28f, s * 0.80f)
                    };
                    g.FillPolygon(b, tri);
                }
            }
            return bmp;
        }

        public static Bitmap CreateSettingsIcon(int size, Color fg)
        {
            Bitmap bmp = new Bitmap(size, size);
            using (Graphics g = Graphics.FromImage(bmp))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.Clear(Color.Transparent);
                float s = size;
                float cx = s / 2f;
                float cy = s / 2f;
                using (Pen p = new Pen(fg, Math.Max(1.4f, s / 10f)))
                {
                    p.StartCap = LineCap.Round;
                    p.EndCap = LineCap.Round;
                    g.DrawEllipse(p, cx - s * 0.22f, cy - s * 0.22f, s * 0.44f, s * 0.44f);
                    for (int i = 0; i < 8; i++)
                    {
                        double angle = i * Math.PI / 4.0;
                        float x1 = cx + (float)(Math.Cos(angle) * s * 0.27f);
                        float y1 = cy + (float)(Math.Sin(angle) * s * 0.27f);
                        float x2 = cx + (float)(Math.Cos(angle) * s * 0.39f);
                        float y2 = cy + (float)(Math.Sin(angle) * s * 0.39f);
                        g.DrawLine(p, x1, y1, x2, y2);
                    }
                }
            }
            return bmp;
        }

        public static Bitmap CreateSessionsIcon(int size, Color fg)
        {
            Bitmap bmp = new Bitmap(size, size);
            using (Graphics g = Graphics.FromImage(bmp))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.Clear(Color.Transparent);
                float s = size;
                using (Pen p = new Pen(fg, Math.Max(1.4f, s / 10f)))
                {
                    p.StartCap = LineCap.Round;
                    p.EndCap = LineCap.Round;
                    g.DrawLine(p, s * 0.18f, s * 0.28f, s * 0.82f, s * 0.28f);
                    g.DrawLine(p, s * 0.18f, s * 0.50f, s * 0.82f, s * 0.50f);
                    g.DrawLine(p, s * 0.18f, s * 0.72f, s * 0.62f, s * 0.72f);
                }
            }
            return bmp;
        }

        public static Bitmap CreateCloseIcon(int size, Color fg)
        {
            Bitmap bmp = new Bitmap(size, size);
            using (Graphics g = Graphics.FromImage(bmp))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.Clear(Color.Transparent);
                float s = size;
                float m = s * 0.28f;
                using (Pen p = new Pen(fg, Math.Max(1.4f, s / 10f)))
                {
                    p.StartCap = LineCap.Round;
                    p.EndCap = LineCap.Round;
                    g.DrawLine(p, m, m, s - m, s - m);
                    g.DrawLine(p, s - m, m, m, s - m);
                }
            }
            return bmp;
        }

        public static GraphicsPath RoundedRect(Rectangle bounds, int radius)
        {
            int d = radius * 2;
            GraphicsPath path = new GraphicsPath();
            if (radius <= 0)
            {
                path.AddRectangle(bounds);
                return path;
            }
            path.AddArc(bounds.X, bounds.Y, d, d, 180, 90);
            path.AddArc(bounds.Right - d, bounds.Y, d, d, 270, 90);
            path.AddArc(bounds.Right - d, bounds.Bottom - d, d, d, 0, 90);
            path.AddArc(bounds.X, bounds.Bottom - d, d, d, 90, 90);
            path.CloseFigure();
            return path;
        }
    }
}
