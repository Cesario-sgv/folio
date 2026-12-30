using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Windows.Forms;
using Folio.Core;

namespace Folio.UI
{
    public static class Theme
    {
        public static bool Dark = false;

        public static Color BgShelf { get { return Dark ? Color.FromArgb(0x1C, 0x1B, 0x1A) : Color.FromArgb(0xED, 0xEB, 0xE6); } }
        public static Color Page { get { return Color.FromArgb(0xFB, 0xF9, 0xF4); } }
        public static Color Tray { get { return Dark ? Color.FromArgb(0x2A, 0x29, 0x27) : Color.FromArgb(0xF4, 0xF2, 0xEE); } }
        public static Color Surface { get { return Dark ? Color.FromArgb(0x24, 0x23, 0x22) : Color.FromArgb(0xFF, 0xFF, 0xFD); } }
        public static Color SurfaceAlt { get { return Dark ? Color.FromArgb(0x31, 0x30, 0x2E) : Color.FromArgb(0xE9, 0xE6, 0xDF); } }
        public static Color Text { get { return Dark ? Color.FromArgb(0xF1, 0xEF, 0xEA) : Color.FromArgb(0x2B, 0x2B, 0x2E); } }
        public static Color TextMuted { get { return Dark ? Color.FromArgb(0xA6, 0xA3, 0x9D) : Color.FromArgb(0x78, 0x75, 0x7A); } }
        public static Color Accent { get { return Dark ? Color.FromArgb(0x4F, 0xB3, 0xAE) : Color.FromArgb(0x2F, 0x8F, 0x8B); } }
        public static Color AccentSoft { get { return Color.FromArgb(Dark ? 48 : 34, Accent); } }
        public static Color Destructive { get { return Dark ? Color.FromArgb(0xE2, 0x68, 0x5B) : Color.FromArgb(0xC8, 0x48, 0x3B); } }
        public static Color Border { get { return Dark ? Color.FromArgb(34, 255, 255, 255) : Color.FromArgb(28, 0, 0, 0); } }
        public static Color BorderStrong { get { return Dark ? Color.FromArgb(60, 255, 255, 255) : Color.FromArgb(46, 0, 0, 0); } }
        public static Color PageLabel { get { return Dark ? Color.FromArgb(0x1D, 0x1C, 0x1B) : Color.FromArgb(0xE6, 0xE3, 0xDD); } }
        public static Color Hover(Color baseCol) { return ColorMath.Mix(baseCol, Dark ? Color.White : Color.Black, 0.08f); }
    }

    public enum BtnStyle { Primary, Secondary, Ghost, Danger, Tray }

    public static class Ui
    {
        static readonly Dictionary<string, Font> fontCache = new Dictionary<string, Font>();

        public static Font F(float px, bool bold = false, bool italic = false)
        {
            string key = px.ToString("0.##") + (bold ? "b" : "") + (italic ? "i" : "");
            Font f;
            if (!fontCache.TryGetValue(key, out f))
            {
                f = new Font("Segoe UI", px, (bold ? FontStyle.Bold : FontStyle.Regular) | (italic ? FontStyle.Italic : 0), GraphicsUnit.Pixel);
                fontCache[key] = f;
            }
            return f;
        }
        public static Font Title { get { return F(24, true); } }
        public static Font H2 { get { return F(18, true); } }
        public static Font Body { get { return F(15); } }
        public static Font BodyBold { get { return F(15, true); } }
        public static Font Small { get { return F(12.5f); } }
        public static Font SmallBold { get { return F(12.5f, true); } }
        public static Font Caption { get { return F(11.5f); } }

        public static void Quality(Graphics g)
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
        }

        public static GraphicsPath RoundPath(RectangleF r, float radius)
        {
            return PageRenderer.RoundRect(r, radius);
        }

        public static void FillRound(Graphics g, RectangleF r, float radius, Color c)
        {
            if (r.Width <= 0 || r.Height <= 0) return;
            using (var p = PageRenderer.RoundRect(r, radius))
            using (var b = new SolidBrush(c)) g.FillPath(b, p);
        }

        public static void FillRoundGradient(Graphics g, RectangleF r, float radius, Color top, Color bottom)
        {
            if (r.Width <= 0 || r.Height <= 0) return;
            using (var p = PageRenderer.RoundRect(r, radius))
            using (var b = new LinearGradientBrush(new RectangleF(r.X, r.Y - 1, r.Width, r.Height + 2), top, bottom, 90f)) g.FillPath(b, p);
        }

        public static void StrokeRound(Graphics g, RectangleF r, float radius, Color c, float width = 1f)
        {
            using (var p = PageRenderer.RoundRect(r, radius))
            using (var pen = new Pen(c, width)) { pen.Alignment = PenAlignment.Center; g.DrawPath(pen, p); }
        }

        /// <summary>Soft layered shadow (approximates the design system's 0 2 8 / 0 12 32 shadows).</summary>
        public static void Shadow(Graphics g, RectangleF r, float radius, float elevation = 8f, int strength = 30, float dy = 3f, int layers = 7)
        {
            layers = Math.Max(1, Math.Min(10, layers));
            for (int i = layers; i >= 1; i--)
            {
                float grow = i * (elevation / layers) * 0.9f;
                int a = Math.Max(1, (int)(strength * (1f - i / (float)(layers + 1)) / 2.2f));
                var rr = RectangleF.Inflate(r, grow, grow);
                rr.Y += dy + i * 0.6f;
                FillRound(g, rr, radius + grow, Color.FromArgb(a, 0, 0, 0));
            }
        }

        // Cached full-window backdrops (gradient + optional warm glow + grain). Rebuilding these per
        // frame costs ~55 ms on software GDI+, which is what made shelf/journal transitions feel frozen.
        static readonly Dictionary<string, Bitmap> backdropCache = new Dictionary<string, Bitmap>();

        public static void Backdrop(Graphics g, int w, int h, float darkMix, bool glow)
        {
            if (w <= 0 || h <= 0) return;
            string key = w + "x" + h + "|" + (Theme.Dark ? "d" : "l") + "|" + (int)Math.Round(darkMix * 1000f) + "|" + (glow ? "g" : "n");
            Bitmap bmp = null;
            lock (backdropCache)
            {
                if (!backdropCache.TryGetValue(key, out bmp) || bmp == null)
                {
                    if (backdropCache.Count >= 8)
                    {
                        foreach (var v in backdropCache.Values) { try { if (v != null) v.Dispose(); } catch { } }
                        backdropCache.Clear();
                    }
                    bmp = new Bitmap(w, h, System.Drawing.Imaging.PixelFormat.Format32bppPArgb);
                    using (var bg = Graphics.FromImage(bmp))
                    {
                        using (var lg = new LinearGradientBrush(new RectangleF(0, 0, w, h + 1), Theme.BgShelf, ColorMath.Mix(Theme.BgShelf, Color.Black, darkMix), 90f))
                            bg.FillRectangle(lg, 0, 0, w, h);
                        if (glow)
                        {
                            using (var path = new GraphicsPath())
                            {
                                path.AddEllipse(w / 2f - w * 0.42f, -h * 0.2f, w * 0.84f, h * 1.05f);
                                using (var pgb = new PathGradientBrush(path))
                                {
                                    pgb.CenterColor = Color.FromArgb(Theme.Dark ? 18 : 44, 255, 255, 255);
                                    pgb.SurroundColors = new[] { Color.FromArgb(0, 255, 255, 255) };
                                    bg.FillRectangle(pgb, 0, 0, w, h);
                                }
                            }
                        }
                        Grain(bg, new Rectangle(0, 0, w, h), 7);
                    }
                    backdropCache[key] = bmp;
                }
            }
            var oldMode = g.PixelOffsetMode;
            var oldComp = g.CompositingMode;
            g.PixelOffsetMode = System.Drawing.Drawing2D.PixelOffsetMode.None;
            g.CompositingMode = System.Drawing.Drawing2D.CompositingMode.SourceCopy;
            g.DrawImageUnscaled(bmp, 0, 0);
            g.CompositingMode = oldComp;
            g.PixelOffsetMode = oldMode;
        }

        public static void DrawText(Graphics g, string text, Font font, Color color, float x, float y)
        {
            using (var b = new SolidBrush(color))
            using (var sf = new StringFormat(StringFormat.GenericTypographic) { FormatFlags = StringFormatFlags.NoWrap })
                g.DrawString(text, font, b, x, y, sf);
        }

        public static SizeF Measure(Graphics g, string text, Font font)
        {
            using (var sf = new StringFormat(StringFormat.GenericTypographic) { FormatFlags = StringFormatFlags.NoWrap })
                return g.MeasureString(text ?? "", font, 10000, sf);
        }

        public static void DrawTextAligned(Graphics g, string text, Font font, Color color, RectangleF rect,
            StringAlignment h = StringAlignment.Near, StringAlignment v = StringAlignment.Center, bool wrap = false, bool ellipsis = true)
        {
            if (string.IsNullOrEmpty(text)) return;
            using (var b = new SolidBrush(color))
            using (var sf = new StringFormat(StringFormat.GenericTypographic))
            {
                sf.Alignment = h; sf.LineAlignment = v;
                sf.Trimming = ellipsis ? StringTrimming.EllipsisCharacter : StringTrimming.None;
                if (wrap) sf.FormatFlags = 0; else sf.FormatFlags = StringFormatFlags.NoWrap;
                if (wrap) { sf.Trimming = StringTrimming.Word; }
                g.DrawString(text, font, b, rect, sf);
            }
        }

        public static void DrawButton(Graphics g, RectangleF r, string label, BtnStyle style, bool hover, bool down, bool enabled = true, string icon = null)
        {
            Color bg, fg, border;
            switch (style)
            {
                case BtnStyle.Primary: bg = Theme.Accent; fg = Color.White; border = Color.Transparent; break;
                case BtnStyle.Danger: bg = Theme.Destructive; fg = Color.White; border = Color.Transparent; break;
                case BtnStyle.Secondary: bg = Theme.Surface; fg = Theme.Text; border = Theme.Border; break;
                case BtnStyle.Ghost: bg = Color.Transparent; fg = Theme.Text; border = Color.Transparent; break;
                default: bg = Theme.Tray; fg = Theme.Text; border = Theme.Border; break;
            }
            if (!enabled) { bg = Color.FromArgb(70, bg); fg = Color.FromArgb(90, fg); }
            if (hover && enabled) bg = Theme.Hover(bg);
            if (down && enabled) bg = ColorMath.Mix(bg, Color.Black, 0.12f);
            if (bg.A > 0) FillRound(g, r, 10f, bg);
            if (border.A > 0) StrokeRound(g, r, 10f, border, 1f);
            float tw = string.IsNullOrEmpty(label) ? 0 : Measure(g, label, BodyBold).Width;
            float iw = string.IsNullOrEmpty(icon) ? 0 : 18f;
            float gap = tw > 0 && iw > 0 ? 7f : 0;
            float startX = r.X + (r.Width - tw - iw - gap) / 2f;
            if (iw > 0) Icon(g, icon, new RectangleF(startX, r.Y + (r.Height - 18) / 2f, 18, 18), fg, 1.9f);
            if (tw > 0) DrawTextAligned(g, label, BodyBold, fg, new RectangleF(startX + iw + gap, r.Y, tw + 4, r.Height), StringAlignment.Near, StringAlignment.Center);
        }

        public static void DrawIconButton(Graphics g, RectangleF r, string icon, bool hover, bool down, bool active = false, float iconSize = 20f, Color? fg = null)
        {
            if (active) FillRound(g, r, 10f, Theme.AccentSoft);
            else if (hover || down) FillRound(g, r, 10f, down ? Color.FromArgb(Darkness(), 255, 255, 255) : Color.FromArgb(Theme.Dark ? 26 : 18, Theme.Dark ? 255 : 0, Theme.Dark ? 255 : 0, Theme.Dark ? 255 : 0));
            Color c = fg ?? (active ? Theme.Accent : Theme.Text);
            float s = Math.Min(iconSize, Math.Min(r.Width, r.Height));
            Icon(g, icon, new RectangleF(r.X + (r.Width - s) / 2f, r.Y + (r.Height - s) / 2f, s, s), c, Math.Max(1.7f, s * 0.09f));
        }

        static int Darkness() { return Theme.Dark ? 34 : 16; }

        // ------------------------------------------------------------ vector icons (24x24 viewbox)
        public static void Icon(Graphics g, string name, RectangleF r, Color color, float width = 2f)
        {
            var gs = g.Save();
            g.TranslateTransform(r.X, r.Y);
            g.ScaleTransform(r.Width / 24f, r.Height / 24f);
            using (var pen = new Pen(color, width))
            {
                pen.StartCap = LineCap.Round; pen.EndCap = LineCap.Round; pen.LineJoin = LineJoin.Round;
                using (var brush = new SolidBrush(color))
                {
                    switch (name)
                    {
                        case "back": g.DrawLines(pen, new[] { P(15, 5), P(8, 12), P(15, 19) }); break;
                        case "forward": g.DrawLines(pen, new[] { P(9, 5), P(16, 12), P(9, 19) }); break;
                        case "down": g.DrawLines(pen, new[] { P(5, 9), P(12, 16), P(19, 9) }); break;
                        case "up": g.DrawLines(pen, new[] { P(5, 15), P(12, 8), P(19, 15) }); break;
                        case "plus": g.DrawLine(pen, 12, 5, 12, 19); g.DrawLine(pen, 5, 12, 19, 12); break;
                        case "minus": g.DrawLine(pen, 5, 12, 19, 12); break;
                        case "close": g.DrawLine(pen, 6, 6, 18, 18); g.DrawLine(pen, 18, 6, 6, 18); break;
                        case "check": g.DrawLines(pen, new[] { P(5, 12.5f), P(10, 17.5f), P(19, 7) }); break;
                        case "more":
                            g.FillEllipse(brush, 4.2f, 10.5f, 3f, 3f); g.FillEllipse(brush, 10.5f, 10.5f, 3f, 3f); g.FillEllipse(brush, 16.8f, 10.5f, 3f, 3f); break;
                        case "grid":
                            g.DrawRoundedRectLocal(pen, 4, 4, 6.6f, 6.6f, 1.6f); g.DrawRoundedRectLocal(pen, 13.4f, 4, 6.6f, 6.6f, 1.6f);
                            g.DrawRoundedRectLocal(pen, 4, 13.4f, 6.6f, 6.6f, 1.6f); g.DrawRoundedRectLocal(pen, 13.4f, 13.4f, 6.6f, 6.6f, 1.6f); break;
                        case "undo":
                            {
                                g.DrawLines(pen, new[] { P(8.5f, 6.5f), P(4.5f, 10.5f), P(8.5f, 14.5f) });
                                using (var p = new GraphicsPath())
                                {
                                    p.AddLine(4.5f, 10.5f, 14f, 10.5f);
                                    p.AddArc(9.5f, 10.5f, 9.5f, 9.5f, -90, 180);
                                    p.AddLine(14f, 20f, 9f, 20f);
                                    g.DrawPath(pen, p);
                                }
                            }
                            break;
                        case "redo":
                            {
                                g.DrawLines(pen, new[] { P(15.5f, 6.5f), P(19.5f, 10.5f), P(15.5f, 14.5f) });
                                using (var p = new GraphicsPath())
                                {
                                    p.AddLine(19.5f, 10.5f, 10f, 10.5f);
                                    p.AddArc(5f, 10.5f, 9.5f, 9.5f, -90, -180);
                                    p.AddLine(10f, 20f, 15f, 20f);
                                    g.DrawPath(pen, p);
                                }
                            }
                            break;
                        case "settings":
                            g.DrawEllipse(pen, 8.2f, 8.2f, 7.6f, 7.6f);
                            for (int i = 0; i < 8; i++)
                            {
                                double a = i * Math.PI / 4 + Math.PI / 8;
                                g.DrawLine(pen, 12 + (float)Math.Cos(a) * 5.6f, 12 + (float)Math.Sin(a) * 5.6f, 12 + (float)Math.Cos(a) * 8.6f, 12 + (float)Math.Sin(a) * 8.6f);
                            }
                            break;
                        case "help":
                            g.DrawEllipse(pen, 3.5f, 3.5f, 17, 17);
                            g.DrawLines(pen, new[] { P(9.3f, 9.2f), P(12, 7.2f), P(14.8f, 9.2f), P(12.3f, 12.4f), P(12.3f, 13.8f) });
                            g.FillEllipse(brush, 11.2f, 16f, 2.2f, 2.2f);
                            break;
                        case "trash":
                            g.DrawLine(pen, 4.5f, 7, 19.5f, 7); g.DrawLine(pen, 9.5f, 4.2f, 14.5f, 4.2f);
                            g.DrawLines(pen, new[] { P(6.5f, 7), P(7.5f, 19.5f), P(16.5f, 19.5f), P(17.5f, 7) });
                            g.DrawLine(pen, 10, 10.5f, 10, 16.5f); g.DrawLine(pen, 14, 10.5f, 14, 16.5f); break;
                        case "edit":
                            g.DrawLines(pen, new[] { P(4.5f, 19.5f), P(5.5f, 15f), P(15.5f, 5f), P(19f, 8.5f), P(9f, 18.5f), P(4.5f, 19.5f) });
                            g.DrawLine(pen, 13.5f, 7f, 17f, 10.5f); break;
                        case "copy":
                            g.DrawRoundedRectLocal(pen, 4, 8, 11, 12, 2.2f); g.DrawRoundedRectLocal(pen, 9, 4, 11, 12, 2.2f); break;
                        case "palette":
                            g.DrawEllipse(pen, 3.5f, 4, 17, 16);
                            g.FillEllipse(brush, 7.5f, 8f, 2.4f, 2.4f); g.FillEllipse(brush, 12f, 6.8f, 2.4f, 2.4f); g.FillEllipse(brush, 15.5f, 10f, 2.4f, 2.4f); g.FillEllipse(brush, 9f, 14.5f, 2.4f, 2.4f); break;
                        case "photo":
                            g.DrawRoundedRectLocal(pen, 3.5f, 5, 17, 14, 2.5f);
                            g.DrawLines(pen, new[] { P(5.5f, 16f), P(10f, 11.5f), P(13f, 14.2f), P(15.5f, 11.8f), P(19f, 15.2f) });
                            g.FillEllipse(brush, 7.2f, 7.6f, 2.2f, 2.2f); break;
                        case "zoom":
                            g.DrawEllipse(pen, 4, 4, 11.5f, 11.5f); g.DrawLine(pen, 14.2f, 14.2f, 20, 20);
                            g.DrawLine(pen, 8f, 9.8f, 11.6f, 9.8f); g.DrawLine(pen, 9.8f, 8f, 9.8f, 11.6f); break;
                        case "present":
                            g.DrawRoundedRectLocal(pen, 3.5f, 4.5f, 17, 12, 2.2f);
                            g.DrawLines(pen, new[] { P(8.5f, 20), P(12, 16.5f), P(15.5f, 20) });
                            using (var b = new SolidBrush(color)) g.FillPolygon(b, new[] { P(10.2f, 7.7f), P(15.2f, 10.5f), P(10.2f, 13.3f) }); break;
                        case "export":
                        case "upload":
                            g.DrawLine(pen, 12, 15, 12, 4); g.DrawLines(pen, new[] { P(8f, 8f), P(12, 4f), P(16, 8f) });
                            g.DrawLines(pen, new[] { P(5f, 13f), P(5f, 19.5f), P(19f, 19.5f), P(19f, 13f) }); break;
                        case "download":
                            g.DrawLine(pen, 12, 4, 12, 15); g.DrawLines(pen, new[] { P(8f, 11f), P(12f, 15f), P(16f, 11f) });
                            g.DrawLines(pen, new[] { P(5f, 13f), P(5f, 19.5f), P(19f, 19.5f), P(19f, 13f) }); break;
                        case "eye":
                            using (var p = new GraphicsPath())
                            {
                                p.AddBezier(3f, 12, 7.5f, 5.2f, 16.5f, 5.2f, 21f, 12);
                                p.AddBezier(21f, 12, 16.5f, 18.8f, 7.5f, 18.8f, 3f, 12);
                                g.DrawPath(pen, p);
                            }
                            g.DrawEllipse(pen, 9.6f, 9.6f, 4.8f, 4.8f); break;
                        case "text":
                            g.DrawLine(pen, 5, 5.5f, 19, 5.5f); g.DrawLine(pen, 12, 5.5f, 12, 19); g.DrawLine(pen, 9, 19, 15, 19); break;
                        case "star":
                            {
                                var pts = new PointF[10];
                                for (int i = 0; i < 10; i++)
                                {
                                    double a = -Math.PI / 2 + i * Math.PI / 5; float rr = i % 2 == 0 ? 9f : 4f;
                                    pts[i] = new PointF(12 + (float)Math.Cos(a) * rr, 12 + (float)Math.Sin(a) * rr);
                                }
                                g.DrawPolygon(pen, pts);
                            }
                            break;
                        case "layers":
                            g.DrawLines(pen, new[] { P(12, 3.5f), P(21, 8f), P(12, 12.5f), P(3, 8f), P(12, 3.5f) });
                            g.DrawLines(pen, new[] { P(3, 12.5f), P(12, 17f), P(21, 12.5f) });
                            g.DrawLines(pen, new[] { P(3, 16.5f), P(12, 21f), P(21, 16.5f) }); break;
                        case "minimize": g.DrawLine(pen, 5, 12, 19, 12); break;
                        case "maximize": g.DrawRectangle(pen, 5.5f, 5.5f, 13, 13); break;
                        case "restore":
                            g.DrawRectangle(pen, 5.5f, 8.5f, 10, 10); g.DrawLines(pen, new[] { P(8.5f, 8.5f), P(8.5f, 5.5f), P(18.5f, 5.5f), P(18.5f, 15.5f), P(15.5f, 15.5f) }); break;
                        case "restore2":
                            g.DrawArc(pen, 4, 7, 16, 13, 20, 140); g.DrawLines(pen, new[] { P(8, 9), P(4.5f, 6), P(4.8f, 10.2f) }); break;
                        case "menu": g.DrawLine(pen, 5, 7, 19, 7); g.DrawLine(pen, 5, 12, 19, 12); g.DrawLine(pen, 5, 17, 19, 17); break;
                        case "chevronL": g.DrawLines(pen, new[] { P(14.5f, 6), P(8.5f, 12), P(14.5f, 18) }); break;
                        case "chevronR": g.DrawLines(pen, new[] { P(9.5f, 6), P(15.5f, 12), P(9.5f, 18) }); break;
                        case "flip": g.DrawLines(pen, new[] { P(4, 9), P(20, 9) }); g.DrawLines(pen, new[] { P(7, 6), P(4, 9), P(7, 12) }); g.DrawLines(pen, new[] { P(20, 15), P(4, 15) }); g.DrawLines(pen, new[] { P(17, 12), P(20, 15), P(17, 18) }); break;
                        case "template":
                            g.DrawRoundedRectLocal(pen, 4, 3.5f, 16, 17, 2.2f);
                            for (int i = 0; i < 4; i++) g.DrawLine(pen, 7.5f, 8 + i * 3.2f, 16.5f, 8 + i * 3.2f); break;
                        case "clip":
                            g.DrawRoundedRectLocal(pen, 5, 5, 14, 14, 2.5f); g.DrawLines(pen, new[] { P(8.5f, 15.5f), P(12, 11.5f), P(13.8f, 13.3f), P(15.6f, 11.5f), P(16.5f, 12.5f) });
                            g.DrawLine(pen, 12, 12, 12, 12.2f); break;
                        case "eraser":
                            g.DrawLines(pen, new[] { P(4, 15.5f), P(13f, 6.5f), P(19.5f, 13f), P(12.5f, 20f), P(7f, 20f), P(4, 15.5f) });
                            g.DrawLine(pen, 8.5f, 11f, 15f, 17.5f); break;
                        case "pen":
                            // caneta-tinteiro: corpo e bico
                            g.DrawLines(pen, new[] { P(18.5f, 4.5f), P(20f, 6f), P(9.5f, 16.5f), P(4f, 20.5f), P(7.5f, 15f), P(17.5f, 5f), P(18.5f, 4.5f) });
                            g.DrawLine(pen, 15.5f, 7f, 17.5f, 9f); g.DrawLine(pen, 8.2f, 14.2f, 10.4f, 16.4f); break;
                        case "pencil":
                            g.DrawLines(pen, new[] { P(4.5f, 19.5f), P(5.5f, 15f), P(15.5f, 5f), P(19f, 8.5f), P(9f, 18.5f), P(4.5f, 19.5f) });
                            g.DrawLine(pen, 13.5f, 7f, 17f, 10.5f); g.DrawLine(pen, 5.5f, 15f, 9f, 18.5f); break;
                        case "marker":
                            g.DrawLines(pen, new[] { P(14f, 3.5f), P(20.5f, 10f), P(17.5f, 13f), P(11f, 6.5f), P(14f, 3.5f) });
                            g.DrawLines(pen, new[] { P(11f, 6.5f), P(7f, 10.5f), P(13.5f, 17f), P(17.5f, 13f) });
                            g.DrawLines(pen, new[] { P(7f, 10.5f), P(4f, 17f), P(10.5f, 20f), P(13.5f, 17f) }); break;
                        case "nib":
                            g.DrawLines(pen, new[] { P(12f, 3.5f), P(17f, 13f), P(12f, 20.5f), P(7f, 13f), P(12f, 3.5f) });
                            g.DrawLine(pen, 12f, 9.5f, 12f, 15f); g.FillEllipse(brush, 10.8f, 14f, 2.4f, 2.4f); break;
                        case "brush":
                            g.DrawLines(pen, new[] { P(19f, 4f), P(10f, 13f) });
                            using (var p = new GraphicsPath())
                            {
                                p.AddBezier(10f, 13f, 5f, 12f, 3.5f, 16f, 5f, 20f);
                                p.AddBezier(5f, 20f, 9f, 21f, 12f, 19f, 10f, 13f);
                                g.DrawPath(pen, p);
                            }
                            break;
                        case "finger":
                            g.DrawLines(pen, new[] { P(9f, 20f), P(9f, 10f), P(9f, 6.5f), P(10.5f, 5f), P(12f, 6.5f), P(12f, 11f), P(12f, 5.5f), P(13.5f, 4.5f), P(15f, 6f), P(15f, 11.5f), P(15f, 7f), P(16.5f, 6.2f), P(18f, 7.8f), P(18f, 15f), P(17f, 20f) });
                            g.DrawLine(pen, 9f, 14f, 6.5f, 12.5f); g.DrawLine(pen, 6.5f, 12.5f, 5.5f, 14f); g.DrawLine(pen, 5.5f, 14f, 8.5f, 17f); break;
                        case "shapes":
                            g.DrawRectangle(pen, 3.5f, 11f, 9f, 9f);
                            g.DrawEllipse(pen, 11.5f, 3.5f, 9f, 9f);
                            g.DrawPolygon(pen, new[] { P(15f, 13.5f), P(20.5f, 20.5f), P(9.5f, 20.5f) }); break;
                        case "bucket":
                            g.DrawLines(pen, new[] { P(4.5f, 11.5f), P(11f, 5f), P(18.5f, 12.5f), P(12f, 19f), P(4.5f, 11.5f) });
                            g.DrawLine(pen, 11f, 5f, 9f, 3.2f);
                            using (var p = new GraphicsPath()) { p.AddBezier(19f, 12f, 16.5f, 16f, 17f, 19f, 19f, 19f); p.AddBezier(19f, 19f, 21f, 19f, 21.5f, 16f, 19f, 12f); g.FillPath(brush, p); }
                            break;
                        case "scissors":
                            g.DrawEllipse(pen, 3.5f, 14f, 5.5f, 5.5f); g.DrawEllipse(pen, 3.5f, 4.5f, 5.5f, 5.5f);
                            g.DrawLine(pen, 8.5f, 8f, 20.5f, 18.5f); g.DrawLine(pen, 8.5f, 16f, 20.5f, 5.5f); break;
                        case "spot":
                            using (var p = new GraphicsPath())
                            {
                                p.AddPolygon(new[] { P(9.5f, 11f), P(3f, 20.5f), P(20.5f, 20.5f), P(13.5f, 11f) });
                                g.FillPath(brush, p);
                            }
                            g.DrawEllipse(pen, 8f, 3f, 7f, 8f); break;
                        case "loupe":
                            g.DrawEllipse(pen, 4f, 4f, 12f, 12f); g.DrawLine(pen, 15f, 15f, 20f, 20f); break;
                    }
                }
            }
            g.Restore(gs);
        }

        static PointF P(float x, float y) { return new PointF(x, y); }

        static void DrawRoundedRectLocal(this Graphics g, Pen pen, float x, float y, float w, float h, float r)
        {
            using (var p = PageRenderer.RoundRect(new RectangleF(x, y, w, h), r)) g.DrawPath(pen, p);
        }

        public static void Grain(Graphics g, Rectangle bounds, int alpha = 8)
        {
            var tile = PageRenderer.GrainTile;
            using (var attrs = new System.Drawing.Imaging.ImageAttributes())
            {
                float strength = alpha / 255f;
                attrs.SetColorMatrix(new System.Drawing.Imaging.ColorMatrix { Matrix33 = strength });
                for (int y = bounds.Top; y < bounds.Bottom; y += 512)
                    for (int x = bounds.Left; x < bounds.Right; x += 512)
                        g.DrawImage(tile, new Rectangle(x, y, 512, 512), 0, 0, 512, 512, GraphicsUnit.Pixel, attrs);
            }
        }

        public static string Truncate(string s, int max)
        {
            if (string.IsNullOrEmpty(s)) return "";
            return s.Length <= max ? s : s.Substring(0, max - 1) + "…";
        }
    }
}
