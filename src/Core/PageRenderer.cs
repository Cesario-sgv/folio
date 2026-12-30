using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.IO;
using System.Linq;

namespace Folio.Core
{
    /// <summary>Vector rendering for templates, shapes, text objects, clips and journal covers.</summary>
    public static class PageRenderer
    {
        public const int PageW = 1024, PageH = 768;
        static readonly Dictionary<string, Bitmap> templateCache = new Dictionary<string, Bitmap>();
        static readonly Dictionary<string, Bitmap> coverCache = new Dictionary<string, Bitmap>();
        static readonly Dictionary<string, string> coverCacheStamp = new Dictionary<string, string>();
        static Bitmap grainTile;
        const int MaxCoverCache = 32;

        public static void ClearTemplateCache()
        {
            lock (templateCache)
            {
                foreach (var b in templateCache.Values) { try { if (b != null) b.Dispose(); } catch { } }
                templateCache.Clear();
            }
        }

        public static Color PageBackground(Page p)
        {
            return ColorMath.Hex(p == null ? "#FBF9F4" : p.background);
        }

        // ------------------------------------------------------------------ Templates
        public static Bitmap GetTemplateBitmap(string id)
        {
            if (string.IsNullOrEmpty(id) || id == "blank") return null;
            lock (templateCache)
            {
                Bitmap cached;
                if (templateCache.TryGetValue(id, out cached)) return cached;
            }
            Bitmap bmp = null;
            if (id.StartsWith("custom:"))
            {
                string file = Storage.CustomTemplateFile(id.Substring(7));
                if (File.Exists(file))
                {
                    try
                    {
                        using (var src = new Bitmap(file))
                        {
                            bmp = new Bitmap(PageW, PageH, PixelFormat.Format32bppPArgb);
                            using (var g = Graphics.FromImage(bmp))
                            {
                                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                                g.DrawImage(src, new Rectangle(0, 0, PageW, PageH));
                            }
                        }
                    }
                    catch { bmp = null; }
                }
            }
            else bmp = RenderBuiltinTemplate(id);
            if (bmp != null) { lock (templateCache) { templateCache[id] = bmp; } }
            return bmp;
        }

        static Bitmap RenderBuiltinTemplate(string id)
        {
            var bmp = new Bitmap(PageW, PageH, PixelFormat.Format32bppPArgb);
            using (var g = Graphics.FromImage(bmp))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                Color ink = Color.FromArgb(58, 92, 120);
                Color red = Color.FromArgb(200, 72, 59);
                if (id == "ruled")
                {
                    using (var pen = new Pen(Color.FromArgb(60, ink), 1.6f))
                        for (float y = 112; y <= 700; y += 38) g.DrawLine(pen, 60, y, 964, y);
                    using (var pen = new Pen(Color.FromArgb(55, red), 1.6f)) g.DrawLine(pen, 96, 44, 96, 724);
                }
                else if (id == "grid")
                {
                    using (var pen = new Pen(Color.FromArgb(42, ink), 1.3f))
                    {
                        for (float x = 32; x < PageW; x += 32) g.DrawLine(pen, x, 0, x, PageH);
                        for (float y = 32; y < PageH; y += 32) g.DrawLine(pen, 0, y, PageW, y);
                    }
                }
                else if (id == "dots")
                {
                    using (var b = new SolidBrush(Color.FromArgb(78, ink)))
                        for (float x = 32; x < PageW; x += 32)
                            for (float y = 32; y < PageH; y += 32) g.FillEllipse(b, x - 1.7f, y - 1.7f, 3.4f, 3.4f);
                }
                else if (id == "planner")
                {
                    using (var pen = new Pen(Color.FromArgb(70, ink), 1.8f))
                    using (var thin = new Pen(Color.FromArgb(46, ink), 1.3f))
                    {
                        g.DrawRoundedRect(pen, 40, 40, 944, 100, 12);
                        g.DrawLine(pen, 40, 164, 984, 164);
                        for (int c = 0; c < 3; c++)
                        {
                            float x = 40 + c * 322;
                            g.DrawRoundedRect(thin, x, 184, 302, 260, 10);
                            g.DrawRoundedRect(thin, x, 464, 302, 264, 10);
                            for (int k = 1; k <= 5; k++) g.DrawLine(thin, x + 16, 184 + k * 43, x + 286, 184 + k * 43);
                            for (int k = 1; k <= 5; k++) g.DrawLine(thin, x + 16, 464 + k * 44, x + 286, 464 + k * 44);
                        }
                    }
                }
                else if (id == "manuscript")
                {
                    using (var pen = new Pen(Color.FromArgb(52, ink), 1.5f))
                        for (float y = 96; y <= 700; y += 34) g.DrawLine(pen, 70, y, 954, y);
                    using (var pen = new Pen(Color.FromArgb(58, red), 1.8f))
                    {
                        g.DrawRectangle(pen, 44, 44, 936, 680);
                        g.DrawLine(pen, 118, 44, 118, 724);
                        g.DrawLine(pen, 906, 44, 906, 724);
                    }
                }
                else return null;
            }
            return bmp;
        }

        // ------------------------------------------------------------------ Grain
        public static Bitmap GrainTile
        {
            get
            {
                if (grainTile != null) return grainTile;
                const int N = 512;
                var bmp = new Bitmap(N, N, PixelFormat.Format32bppPArgb);
                var data = bmp.LockBits(new Rectangle(0, 0, N, N), ImageLockMode.WriteOnly, PixelFormat.Format32bppPArgb);
                try
                {
                    var buf = new byte[data.Stride * N];
                    uint s = 0x9E3779B9u;
                    for (int i = 0; i < buf.Length; i += 4)
                    {
                        s ^= s << 13; s ^= s >> 17; s ^= s << 5;
                        int v = (int)(s & 255);
                        byte c = (byte)(v < 128 ? 40 : 255);
                        byte alpha = (byte)(v < 128 ? 10 + (v & 7) : 6 + (v & 3));
                        buf[i] = c; buf[i + 1] = c; buf[i + 2] = c; buf[i + 3] = alpha;
                    }
                    System.Runtime.InteropServices.Marshal.Copy(buf, 0, data.Scan0, buf.Length);
                }
                finally { bmp.UnlockBits(data); }
                grainTile = bmp;
                return bmp;
            }
        }

        public static void DrawGrain(Graphics g, float opacity)
        {
            var tile = GrainTile;
            using (var attrs = new ImageAttributes())
            {
                attrs.SetColorMatrix(new ColorMatrix { Matrix33 = opacity });
                for (int y = 0; y < PageH; y += 512)
                    for (int x = 0; x < PageW; x += 512)
                        g.DrawImage(tile, new Rectangle(x, y, 512, 512), 0, 0, 512, 512, GraphicsUnit.Pixel, attrs);
            }
        }

        // ------------------------------------------------------------------ Shapes
        public static void DrawShape(Graphics g, PageObject o)
        {
            if (o.pts == null || o.pts.Length < 4) return;
            Color c = ColorMath.Hex(o.color);
            using (var pen = new Pen(c, Math.Max(1f, o.width)))
            {
                pen.StartCap = LineCap.Round; pen.EndCap = LineCap.Round; pen.LineJoin = LineJoin.Round;
                var pts = o.GetPoints();
                if (o.shape == "Arrow" && pts.Count >= 4)
                {
                    g.DrawLine(pen, pts[0].ToPointF(), pts[1].ToPointF());
                    var head = new[] { pts[2].ToPointF(), pts[1].ToPointF(), pts[3].ToPointF() };
                    g.DrawLines(pen, head);
                }
                else if (pts.Count == 2)
                {
                    g.DrawLine(pen, pts[0].ToPointF(), pts[1].ToPointF());
                }
                else
                {
                    var arr = pts.Select(p => p.ToPointF()).ToArray();
                    if (arr.Length < 2) return;
                    if (o.closed && arr.Length >= 3)
                    {
                        // os pontos já incluem o fecho nas formas do recognizer; AddPolygon fecha o contorno
                        using (var path = new GraphicsPath())
                        {
                            path.AddPolygon(arr);
                            g.DrawPath(pen, path);
                        }
                    }
                    else g.DrawLines(pen, arr);
                }
            }
        }

        // ------------------------------------------------------------------ Text
        public const float TitleSize = 33f, BodySize = 19f, CheckSize = 20f;
        static readonly StringFormat TypoFormat = CreateFormat();

        static StringFormat CreateFormat()
        {
            var f = (StringFormat)StringFormat.GenericTypographic.Clone();
            f.FormatFlags |= StringFormatFlags.MeasureTrailingSpaces | StringFormatFlags.NoWrap;
            return f;
        }

        public static Font MakeTextFont(string style)
        {
            float size = style == "Title" ? TitleSize : BodySize;
            return new Font("Segoe UI", size, style == "Title" ? FontStyle.Bold : FontStyle.Regular, GraphicsUnit.Pixel);
        }

        public static List<string> WrapLines(string text, Font font, float maxWidth)
        {
            var lines = new List<string>();
            if (text == null) text = "";
            using (var bmp = new Bitmap(1, 1))
            using (var g = Graphics.FromImage(bmp))
            {
                g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
                foreach (var para in text.Replace("\r", "").Split('\n'))
                {
                    if (para.Length == 0) { lines.Add(""); continue; }
                    var words = para.Split(' ');
                    string cur = "";
                    foreach (var w in words)
                    {
                        string test = cur.Length == 0 ? w : cur + " " + w;
                        if (cur.Length > 0 && g.MeasureString(test, font, 10000, TypoFormat).Width > maxWidth)
                        {
                            lines.Add(cur); cur = w;
                        }
                        else cur = test;
                    }
                    if (cur.Length > 0) lines.Add(cur);
                }
            }
            if (lines.Count == 0) lines.Add("");
            return lines;
        }

        public static float TextIndent(PageObject o)
        {
            if (o.style == "Checkbox") return 32f;
            if (o.style == "Bullet") return 26f;
            return 0f;
        }

        public static float LineHeight(string style) { return style == "Title" ? TitleSize * 1.22f : BodySize * 1.42f; }

        public static float MeasureTextHeight(PageObject o)
        {
            using (var font = MakeTextFont(o.style))
            {
                var lines = WrapLines(o.text, font, Math.Max(40f, o.w - TextIndent(o)));
                return lines.Count * LineHeight(o.style) + 6f;
            }
        }

        public static void DrawText(Graphics g, PageObject o)
        {
            Color col = ColorMath.Hex(o.color);
            using (var font = MakeTextFont(o.style))
            {
                float indent = TextIndent(o);
                var lines = WrapLines(o.text, font, Math.Max(40f, o.w - indent));
                float lh = LineHeight(o.style);
                if (o.style == "Checkbox")
                {
                    var box = new RectangleF(o.x + 1, o.y + 4, 19, 19);
                    using (var path = RoundRect(box, 4.5f))
                    using (var pen = new Pen(col, 2f))
                    {
                        if (o.done)
                        {
                            using (var b = new SolidBrush(Color.FromArgb(0x2F, 0x8F, 0x8B))) g.FillPath(b, path);
                            using (var tick = new Pen(Color.White, 2.4f))
                            {
                                tick.StartCap = tick.EndCap = LineCap.Round; tick.LineJoin = LineJoin.Round;
                                g.DrawLines(tick, new[] { new PointF(o.x + 5.5f, o.y + 14f), new PointF(o.x + 9.5f, o.y + 18f), new PointF(o.x + 16f, o.y + 9f) });
                            }
                        }
                        else g.DrawPath(pen, path);
                    }
                }
                else if (o.style == "Bullet")
                {
                    using (var b = new SolidBrush(col)) g.FillEllipse(b, o.x + 4, o.y + (BodySize * 0.42f), 6.5f, 6.5f);
                }
                Color drawCol = o.style == "Checkbox" && o.done ? Color.FromArgb(140, col) : col;
                using (var brush = new SolidBrush(drawCol))
                {
                    int idx = 0;
                    float y = o.y;
                    bool bulletDone = false;
                    foreach (var line in lines)
                    {
                        float x = o.x + indent;
                        if (o.style == "Bullet" && !bulletDone) { x = o.x + 18; } // first line sits after bullet; wrapped lines align with indent
                        g.DrawString(line, font, brush, x, y, TypoFormat);
                        if (o.style == "Bullet" && !bulletDone) { bulletDone = true; }
                        if (o.style == "Checkbox" && o.done)
                        {
                            float wl = g.MeasureString(line, font, 10000, TypoFormat).Width;
                            using (var sp = new Pen(Color.FromArgb(150, col), 1.5f)) g.DrawLine(sp, x, y + lh * 0.56f, x + wl, y + lh * 0.56f);
                        }
                        y += lh; idx++;
                    }
                }
            }
        }

        public static RectangleF ObjectBounds(PageObject o)
        {
            if (o.type == "text")
                return new RectangleF(o.x, o.y, Math.Max(40f, o.w), MeasureTextHeight(o));
            if (o.pts == null || o.pts.Length < 2) return RectangleF.Empty;
            var pts = o.GetPoints();
            var bb = Geo.Bounds(pts);
            float pad = Math.Max(4f, o.width);
            return RectangleF.Inflate(bb, pad, pad);
        }

        public static bool HitTestObject(PageObject o, Pt p, float tol)
        {
            if (o.type == "text")
            {
                var r = ObjectBounds(o);
                return r.Contains(p.X, p.Y);
            }
            var pts = o.GetPoints();
            if (pts.Count == 0) return false;
            if (o.closed && pts.Count > 2 && Geo.PointInPolygon(p, pts)) return true;
            float best = float.MaxValue;
            int segs = o.closed ? pts.Count : pts.Count - 1;
            if (o.shape == "Arrow" && pts.Count >= 4)
            {
                best = Math.Min(best, Geo.PointSegmentDistance(p, pts[0], pts[1]));
                best = Math.Min(best, Geo.PointSegmentDistance(p, pts[2], pts[1]));
                best = Math.Min(best, Geo.PointSegmentDistance(p, pts[1], pts[3]));
            }
            else for (int i = 0; i < segs; i++) best = Math.Min(best, Geo.PointSegmentDistance(p, pts[i], pts[(i + 1) % pts.Count]));
            return best <= Math.Max(tol, o.width * 0.5f + 6f);
        }

        public static void DrawObjects(Graphics g, Page page)
        {
            if (page == null || page.objects == null) return;
            foreach (var o in page.objects)
            {
                if (o == null) continue;
                if (o.type == "shape") DrawShape(g, o);
                else DrawText(g, o);
            }
        }

        public static GraphicsPath RoundRect(RectangleF r, float radius)
        {
            var path = new GraphicsPath();
            float d = Math.Min(radius * 2, Math.Min(r.Width, r.Height));
            if (d <= 0.1f) { path.AddRectangle(r); return path; }
            path.AddArc(r.X, r.Y, d, d, 180, 90);
            path.AddArc(r.Right - d, r.Y, d, d, 270, 90);
            path.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
            path.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
            path.CloseFigure();
            return path;
        }

        // ------------------------------------------------------------------ Covers
        public static void DrawCover(Graphics g, Journal j, RectangleF r, bool fast = false)
        {
            string stamp = j.cover + "|" + j.modified + "|" + ((int)(r.Width)).ToString();
            Bitmap art = GetCoverArt(j);
            using (var path = RoundRect(r, r.Width * 0.035f))
            {
                var old = g.Save();
                g.SetClip(path);
                if (art != null)
                {
                    g.InterpolationMode = fast ? InterpolationMode.Bilinear : InterpolationMode.HighQualityBicubic;
                    g.DrawImage(art, r);
                }
                else
                {
                    using (var b = new SolidBrush(ColorMath.Hex(Covers.ColorHex(j.cover)))) g.FillRectangle(b, r);
                }
                // Lombada mais escura (esquerda)
                float spine = Math.Max(7f, r.Width * 0.065f);
                using (var b = new SolidBrush(Color.FromArgb(56, 0, 0, 0))) g.FillRectangle(b, r.X, r.Y, spine, r.Height);
                using (var b = new SolidBrush(Color.FromArgb(40, 255, 255, 255))) g.FillRectangle(b, r.X + spine - 1.5f, r.Y, 1.5f, r.Height);
                // realce da borda exterior
                using (var pen = new Pen(Color.FromArgb(50, 255, 255, 255), Math.Max(1f, r.Width * 0.006f)))
                    g.DrawLine(pen, r.X + r.Width * 0.12f, r.Y + r.Height * 0.03f, r.X + r.Width * 0.96f, r.Y + r.Height * 0.03f);
                // empilhamento de páginas à direita
                float stack = Math.Max(2f, r.Width * 0.012f);
                using (var b = new SolidBrush(Color.FromArgb(235, 246, 243, 236)))
                using (var pen = new Pen(Color.FromArgb(60, 0, 0, 0), 1f))
                {
                    var coverRect = new RectangleF(r.X, r.Y, r.Width, r.Height);
                    g.SetClip(RectangleF.Inflate(r, stack * 4, stack * 4));
                    for (int i = 3; i >= 1; i--)
                        g.FillRectangle(b, new RectangleF(r.Right - i * 0.8f + 0.5f, r.Y + i * stack * 0.7f + stack, stack * 0.9f, r.Height - i * stack * 0.7f - stack * 1.4f));
                }
                g.Restore(old);
            }
            // contorno suave
            using (var path = RoundRect(r, r.Width * 0.035f))
            using (var pen = new Pen(Color.FromArgb(34, 0, 0, 0), 1f)) g.DrawPath(pen, path);
        }

        static Bitmap GetCoverArt(Journal j)
        {
            if (j.cover == "photo")
            {
                string file = Storage.JournalCoverFile(j.id);
                if (!File.Exists(file)) return null;
                string stamp;
                try { stamp = File.GetLastWriteTimeUtc(file).Ticks.ToString(); } catch { return null; }
                lock (coverCache)
                {
                    string prev;
                    if (coverCacheStamp.TryGetValue(j.id + "#photo", out prev) && prev == stamp && coverCache.ContainsKey(j.id + "#photo")) return coverCache[j.id + "#photo"];
                }
                try
                {
                    using (var src = new Bitmap(file))
                    {
                        var bmp = MakeCoverBitmap(src);
                        string key = j.id + "#photo";
                        lock (coverCache) { PutCover(key, bmp, stamp); }
                        return bmp;
                    }
                }
                catch { return null; }
            }
            string colorKey = j.id + "#" + j.cover;
            lock (coverCache)
            {
                if (coverCache.ContainsKey(colorKey)) return coverCache[colorKey];
                var bmp = MakeCoverArt(j);
                PutCover(colorKey, bmp, null);
                return bmp;
            }
        }

        // Caller must hold coverCache's lock. Keeps the number of cached cover bitmaps bounded.
        static void PutCover(string key, Bitmap bmp, string stamp)
        {
            Bitmap old;
            if (coverCache.TryGetValue(key, out old) && !ReferenceEquals(old, bmp)) { try { if (old != null) old.Dispose(); } catch { } }
            coverCache[key] = bmp;
            if (stamp != null) coverCacheStamp[key] = stamp;
            if (coverCache.Count <= MaxCoverCache) return;
            var remove = new List<string>();
            foreach (var k in coverCache.Keys)
            {
                if (k == key) continue;
                remove.Add(k);
                if (coverCache.Count - remove.Count <= MaxCoverCache) break;
            }
            foreach (var k in remove)
            {
                if (coverCache.TryGetValue(k, out old)) { coverCache.Remove(k); try { if (old != null) old.Dispose(); } catch { } }
                coverCacheStamp.Remove(k);
            }
        }

        static Bitmap MakeCoverBitmap(Bitmap src)
        {
            var bmp = new Bitmap(480, 640, PixelFormat.Format32bppPArgb);
            using (var g = Graphics.FromImage(bmp))
            {
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                float scale = Math.Max(480f / src.Width, 640f / src.Height);
                float w = src.Width * scale, h = src.Height * scale;
                g.DrawImage(src, new RectangleF((480 - w) / 2f, (640 - h) / 2f, w, h));
                // Véu quente para dar aspeto de capa impressa
                using (var b = new LinearGradientBrush(new Rectangle(0, 0, 480, 640), Color.FromArgb(24, 0, 0, 0), Color.FromArgb(60, 0, 0, 0), 90f)) g.FillRectangle(b, 0, 0, 480, 640);
            }
            return bmp;
        }

        static Bitmap MakeCoverArt(Journal j)
        {
            const int W = 480, H = 640;
            var bmp = new Bitmap(W, H, PixelFormat.Format32bppPArgb);
            Color baseCol = ColorMath.Hex(Covers.ColorHex(j.cover));
            float h0, s0, b0; ColorMath.ToHsb(baseCol, out h0, out s0, out b0);
            Color light = ColorMath.FromHsb(h0, s0 * 0.82f, Math.Min(1f, b0 + 0.18f));
            Color dark = ColorMath.FromHsb(h0 + 8, Math.Min(1f, s0 + 0.08f), Math.Max(0.12f, b0 - 0.24f));
            uint seed = 2166136261u;
            foreach (char ch in (j.cover + "|" + j.id)) { seed ^= ch; seed *= 16777619u; }
            using (var g = Graphics.FromImage(bmp))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                using (var grad = new LinearGradientBrush(new Rectangle(0, 0, W, H), light, dark, 115f))
                    g.FillRectangle(grad, 0, 0, W, H);
                // Padrão geométrico original, determinístico por diário
                int motif = (int)(seed % 5);
                var rnd = new Random((int)(seed & 0x7FFFFFFF));
                Color accent = Color.FromArgb(44, 255, 255, 255);
                Color accentSoft = Color.FromArgb(30, 255, 255, 255);
                Color accentDark = Color.FromArgb(34, 0, 0, 0);
                if (motif == 0) // arcos concêntricos
                {
                    for (int i = 0; i < 7; i++)
                        using (var pen = new Pen(i % 2 == 0 ? accent : accentSoft, 3f + i))
                            g.DrawEllipse(pen, -120 - i * 34, 140 - i * 30, 380 + i * 68, 380 + i * 68);
                }
                else if (motif == 1) // colinas
                {
                    for (int i = 0; i < 5; i++)
                    {
                        using (var b = new SolidBrush(Color.FromArgb(26 + i * 9, i % 2 == 0 ? Color.White : Color.Black)))
                        {
                            float y = H - 70 - i * 46;
                            using (var path = new GraphicsPath())
                            {
                                path.AddBezier(-20, y, W * 0.25f, y - 90 - rnd.Next(30), W * 0.6f, y + 60, W + 20, y - 20);
                                path.AddLine(W + 20, y - 20, W + 20, H + 20); path.AddLine(W + 20, H + 20, -20, H + 20); path.CloseFigure();
                                g.FillPath(b, path);
                            }
                        }
                    }
                }
                else if (motif == 2) // sol e horizonte
                {
                    using (var b = new SolidBrush(Color.FromArgb(70, 255, 240, 210))) g.FillEllipse(b, W * 0.52f, H * 0.17f, 150, 150);
                    using (var pen = new Pen(accent, 3f)) for (int i = 0; i < 3; i++) g.DrawArc(pen, W * 0.52f - 18 - i * 24, H * 0.17f - 18 - i * 24, 186 + i * 48, 186 + i * 48, 200, 140);
                    using (var b = new SolidBrush(accentDark)) g.FillRectangle(b, 0, H * 0.63f, W, H * 0.37f);
                    using (var pen = new Pen(accentSoft, 2f)) for (int i = 0; i < 4; i++) g.DrawLine(pen, 40, H * 0.7f + i * 22, W - 40, H * 0.7f + i * 22);
                }
                else if (motif == 3) // folhas / pétalas
                {
                    for (int i = 0; i < 12; i++)
                    {
                        var st = g.Save();
                        g.TranslateTransform(W * 0.5f, H * 0.44f);
                        g.RotateTransform(i * 30f + (float)(rnd.NextDouble() * 8));
                        using (var b = new SolidBrush(i % 2 == 0 ? accent : accentSoft))
                            g.FillEllipse(b, 24, -22, 130 + rnd.Next(24), 44);
                        g.Restore(st);
                    }
                }
                else // constelação
                {
                    for (int i = 0; i < 42; i++)
                    {
                        float x = rnd.Next(60, W - 30), y = rnd.Next(60, H - 110), sz = 1.5f + (float)rnd.NextDouble() * 4.5f;
                        using (var b = new SolidBrush(Color.FromArgb(30 + rnd.Next(80), 255, 255, 255))) g.FillEllipse(b, x, y, sz, sz);
                    }
                    using (var pen = new Pen(accent, 2f))
                    {
                        var pts = new PointF[5];
                        for (int i = 0; i < 5; i++) pts[i] = new PointF(90 + rnd.Next(260), 160 + rnd.Next(280));
                        g.DrawLines(pen, pts);
                    }
                }
                // Vinheta suave
                using (var b = new LinearGradientBrush(new Rectangle(0, 0, W, H), Color.FromArgb(0, 0, 0, 0), Color.FromArgb(46, 0, 0, 0), 90f)) g.FillRectangle(b, 0, 0, W, H);
            }
            return bmp;
        }
    }

    public static class GraphicsExtensions
    {
        public static void DrawRoundedRect(this Graphics g, Pen pen, float x, float y, float w, float h, float r)
        {
            using (var p = PageRenderer.RoundRect(new RectangleF(x, y, w, h), r)) g.DrawPath(pen, p);
        }
        public static void FillRoundedRect(this Graphics g, Brush b, float x, float y, float w, float h, float r)
        {
            using (var p = PageRenderer.RoundRect(new RectangleF(x, y, w, h), r)) g.FillPath(b, p);
        }
    }
}
