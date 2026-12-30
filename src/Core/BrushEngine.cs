using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Threading.Tasks;

namespace Folio.Core
{
    /// <summary>
    /// Brush stamper + stroke pipeline: One Euro filter, variable-width stamping, tapered ends,
    /// per-stroke watercolour mask, pencil grain fixed to the page, eraser, finger blend, fills and spotlight.
    /// </summary>
    public class StrokeEngine
    {
        const int PW = PageRuntime.PW, PH = PageRuntime.PH;
        struct Stamp { public float X, Y, R, Arc, Pressure, Speed, Strength; }

        PageRuntime rt;
        Tool tool;
        Color color, bg;
        bool active;
        float[] cov, tailCov;
        byte[] overlayBuf;
        OneEuroFilter filter = new OneEuroFilter();
        Rectangle covBBox, allBBox, tailRegion;
        readonly List<Stamp> pending = new List<Stamp>();
        Pt last, prevStampPoint;
        float lastTime, lastWidth, prevPointWidth, pressurePrev;
        float arc, nextStampArc, speedSmooth, pressureMean; int pressureCount;
        float tailLen, taperStart, taperEnd, tipMin;

        // blend
        bool blend;
        Bitmap blendBackup;
        byte[] artBuf;
        Rectangle blendBounds;
        float cR, cG, cB, cA; bool carriedHas;
        int dabAlt;
        static float[] grainField, lowNoise;

        public bool Active { get { return active; } }
        public bool IsBlend { get { return blend; } }
        public Rectangle DirtyRect { get { return active ? Rectangle.Union(Rectangle.Union(covBBox, tailRegion), new Rectangle((int)(last.X - 40), (int)(last.Y - 40), 80, 80)) : Rectangle.Empty; } }

        // ------------------------------------------------------------ noise fields
        static float[] GrainField
        {
            get
            {
                EnsureNoise();
                return grainField;
            }
        }

        static void EnsureNoise()
        {
            if (grainField != null) return;
            var g = new float[PW * PH];
            var n = new float[PW * PH];
            Parallel.For(0, PH, y =>
            {
                for (int x = 0; x < PW; x++)
                {
                    float a = ValueNoise(x / 1.6f, y / 1.6f, 11);
                    float b = ValueNoise(x / 4.5f, y / 4.5f, 29);
                    g[y * PW + x] = Math.Min(1f, 0.5f * a + 0.5f * b);
                    n[y * PW + x] = ValueNoise(x / 46f, y / 46f, 53);
                }
            });
            grainField = g; lowNoise = n;
        }

        static float Hash(int x, int y, int seed)
        {
            unchecked
            {
                uint h = (uint)(x * 374761393 + y * 668265263 + seed * 1274126177);
                h = (h ^ (h >> 13)) * 1274126177u;
                h ^= h >> 16;
                return (h & 0xFFFFFF) / 16777215f;
            }
        }

        static float ValueNoise(float x, float y, int seed)
        {
            int xi = (int)Math.Floor(x), yi = (int)Math.Floor(y);
            float fx = x - xi, fy = y - yi;
            fx = fx * fx * (3 - 2 * fx); fy = fy * fy * (3 - 2 * fy);
            float a = Hash(xi, yi, seed), b = Hash(xi + 1, yi, seed), c = Hash(xi, yi + 1, seed), d = Hash(xi + 1, yi + 1, seed);
            return a + (b - a) * fx + (c - a) * fy + (a - b - c + d) * fx * fy;
        }

        // ------------------------------------------------------------ lifecycle
        public void Begin(PageRuntime runtime, Tool t, Color col, Pt p, float timeMs, float pressure)
        {
            rt = runtime; tool = t; color = col; bg = PageRenderer.PageBackground(rt.Page);
            active = true; dabAlt = 0;
            cov = new float[PW * PH];
            overlayBuf = new byte[PW * PH * 4];
            covBBox = Rectangle.Empty; allBBox = Rectangle.Empty; tailRegion = Rectangle.Empty;
            pending.Clear();
            filter.Reset(); filter.MinCutoff = t == Tool.Write ? 3.0f : (t == Tool.Draw ? 1.4f : 1.1f);
            filter.Beta = t == Tool.Write ? 0.04f : 0.012f;
            last = p; prevStampPoint = p; lastTime = timeMs;
            arc = 0; nextStampArc = 0; speedSmooth = 0;
            pressureMean = pressure; pressureCount = 1; pressurePrev = pressure;

            switch (t)
            {
                case Tool.Draw: tailLen = 20; taperStart = 16; taperEnd = 20; tipMin = 0.3f; break;
                case Tool.Write: tailLen = 12; taperStart = 5; taperEnd = 12; tipMin = 0.45f; break;
                default: tailLen = 0; taperStart = 0; taperEnd = 0; tipMin = 1f; break;
            }
            blend = t == Tool.Blend;
            if (blend)
            {
                blendBackup = (Bitmap)rt.Art.Clone();
                artBuf = PageRuntime.ReadPremul(rt.Art);
                blendBounds = Rectangle.Empty; carriedHas = false;
                float r = 26f + 10f * pressure;
                BlendDab(p, r, 0.7f);
                return;
            }
            tailCov = tailLen > 0 ? new float[PW * PH] : null;
            float w0 = InitialWidth(pressure);
            lastWidth = w0; prevPointWidth = w0;
            Stamp st = new Stamp { X = p.X, Y = p.Y, R = w0 * 0.5f, Arc = 0, Pressure = pressure, Speed = 0, Strength = 1f };
            nextStampArc = Spacing(w0, 0);
            AddStamp(st);
        }

        float InitialWidth(float pressure)
        {
            switch (tool)
            {
                case Tool.Draw: return 2.2f;
                case Tool.Sketch: return 2.4f + 2f * pressure;
                case Tool.Outline: return 9f;
                case Tool.Write: return 1.6f;
                case Tool.Colour: return 24f;
                case Tool.Erase: return 12f;
            }
            return 4f;
        }

        float Spacing(float width, float speed)
        {
            switch (tool)
            {
                case Tool.Draw: return Math.Max(0.45f, width * 0.08f);
                case Tool.Sketch: return Math.Max(0.4f, width * 0.15f);
                case Tool.Outline: return 0.65f;
                case Tool.Write: return Math.Max(0.35f, width * 0.12f);
                case Tool.Colour: return Math.Max(1.6f, width * 0.12f);
                case Tool.Erase: return Math.Max(1.2f, width * 0.1f);
            }
            return 1f;
        }

        float TargetWidth(float speed, float pressure, out float lerpFactor)
        {
            switch (tool)
            {
                case Tool.Draw:
                    lerpFactor = 0.25f;
                    return 2f + 12f * Geo.SmoothStep(0, 2.2f, speed);
                case Tool.Outline:
                    lerpFactor = 1f; return 9f;
                case Tool.Write:
                    lerpFactor = 0.5f; return 1.5f + 1.5f * Geo.Clamp(pressure, 0, 1);
                case Tool.Sketch:
                    lerpFactor = 0.3f;
                    return 2.2f + 9.5f * pressure * pressure + 2.5f * (1f - Geo.SmoothStep(0, 1.6f, speed));
                case Tool.Colour:
                    lerpFactor = 0.15f;
                    return 24f + 40f * Geo.Clamp(0.55f * pressure + 0.45f * (1f - Geo.SmoothStep(0, 1.4f, speed)), 0, 1);
                case Tool.Erase:
                    lerpFactor = 0.3f;
                    return 12f + 48f * Geo.SmoothStep(0, 2.2f, speed);
            }
            lerpFactor = 0.3f; return 6f;
        }

        public void Move(Pt raw, float timeMs, float pressure)
        {
            if (!active) return;
            float dtMs = Math.Max(0.5f, timeMs - lastTime);
            Pt p = filter.Filter(raw, timeMs / 1000f);
            float segLen = Geo.Dist(last, p);
            if (segLen < 0.02f) return;
            float instSpeed = segLen / dtMs;      // pixels per millisecond (faster = wider)
            speedSmooth = speedSmooth <= 0 ? instSpeed : Geo.Lerp(speedSmooth, instSpeed, 0.4f);
            pressureMean = (pressureMean * pressureCount + pressure) / (pressureCount + 1); pressureCount++;

            if (blend)
            {
                float r = 26f + 10f * pressure;
                float spacing = Math.Max(4f, r * 0.35f);
                int n = Math.Max(1, (int)Math.Ceiling(segLen / spacing));
                for (int i = 1; i <= n; i++) BlendDab(Geo.Lerp(last, p, i / (float)n), r, 1f);
                last = p; lastTime = timeMs; return;
            }

            float f; float target = TargetWidth(speedSmooth, pressure, out f);
            float newW = Geo.Lerp(lastWidth, target, f);
            float w0 = lastWidth;
            float newArc = arc + segLen;
            Rectangle region = Rectangle.Empty;
            int guard = 0;
            while (nextStampArc <= newArc && guard++ < 4000)
            {
                float t = Geo.Clamp((nextStampArc - arc) / segLen, 0, 1);
                Pt sp = Geo.Lerp(last, p, t);
                float sw = Geo.Lerp(w0, newW, t);
                float spress = Geo.Lerp(pressurePrev, pressure, t);
                Stamp st = new Stamp { X = sp.X, Y = sp.Y, R = sw * 0.5f, Arc = nextStampArc, Pressure = spress, Speed = speedSmooth, Strength = 1f };
                if (tool == Tool.Write && speedSmooth < 0.25f) st.Strength = 1f;
                AddStamp(st);
                if (tool == Tool.Write && speedSmooth < 0.3f) { /* ink pooling: extra soft dot */ }
                nextStampArc += Spacing(sw, speedSmooth);
            }
            // remember overall segment bbox for overlay refresh
            int pad = (int)(Math.Max(newW, 24) * 0.5f) + 8;
            Rectangle segBox = Rectangle.FromLTRB((int)Math.Min(last.X, p.X) - pad, (int)Math.Min(last.Y, p.Y) - pad, (int)Math.Max(last.X, p.X) + pad, (int)Math.Max(last.Y, p.Y) + pad);
            segBox = Rectangle.Intersect(segBox, new Rectangle(0, 0, PW, PH));

            if (tailCov != null)
            {
                // commit stamps that fell outside the taper tail
                while (pending.Count > 0 && pending[0].Arc <= newArc - tailLen)
                {
                    Stamp st = pending[0]; pending.RemoveAt(0);
                    StampCov(cov, st, TaperStart(st.Arc), st.R * 2f);
                }
                Rectangle oldTail = tailRegion;
                ClearRegion(tailCov, oldTail);
                tailRegion = Rectangle.Empty;
                foreach (var st in pending)
                {
                    float distToEnd = newArc - st.Arc;
                    float k = TaperStart(st.Arc) * TaperEnd(distToEnd);
                    StampCov(tailCov, st, k, st.R * 2f);
                }
                region = Rectangle.Union(segBox, Rectangle.Union(oldTail, tailRegion));
            }
            else region = segBox;

            UpdateOverlay(region);
            last = p; lastTime = timeMs; arc = newArc; lastWidth = newW; pressurePrev = pressure;
        }

        float TaperStart(float atArc)
        {
            if (taperStart <= 0) return 1f;
            return Geo.Lerp(tipMin, 1f, Geo.Clamp(atArc / taperStart, 0, 1));
        }

        float TaperEnd(float distToEnd)
        {
            if (taperEnd <= 0) return 1f;
            return Geo.Lerp(tipMin, 1f, Geo.Clamp(distToEnd / taperEnd, 0, 1));
        }

        void AddStamp(Stamp st)
        {
            if (tailCov != null) pending.Add(st);
            else StampCov(cov, st, 1f, st.R * 2f);
        }

        /// <summary>Rasterise a round dab into the coverage buffer with tool-specific falloff.</summary>
        void StampCov(float[] target, Stamp st, float taper, float spacingHint)
        {
            float R = Math.Max(0.35f, st.R * taper);
            float strength = st.Strength;
            int x0 = Math.Max(0, (int)Math.Floor(st.X - R - 1)), x1 = Math.Min(PW - 1, (int)Math.Ceiling(st.X + R + 1));
            int y0 = Math.Max(0, (int)Math.Floor(st.Y - R - 1)), y1 = Math.Min(PH - 1, (int)Math.Ceiling(st.Y + R + 1));
            if (x1 < x0 || y1 < y0) return;
            int alt = ++dabAlt;
            bool sketch = tool == Tool.Sketch, water = tool == Tool.Colour, erase = tool == Tool.Erase;
            bool write = tool == Tool.Write;
            float[] grain = sketch ? GrainField : null;
            for (int y = y0; y <= y1; y++)
            {
                float dy = y + 0.5f - st.Y;
                for (int x = x0; x <= x1; x++)
                {
                    float dx = x + 0.5f - st.X;
                    float d = (float)Math.Sqrt(dx * dx + dy * dy);
                    if (d > R + 1f) continue;
                    int idx = y * PW + x;
                    if (sketch)
                    {
                        float fall = Geo.Clamp((R - d) / Math.Max(0.6f, R * 0.65f), 0, 1);
                        if (fall <= 0) continue;
                        float tip = 0.3f + 0.7f * Hash(x, y, 7 + alt % 5);
                        float dark = 0.085f + 0.2f * st.Pressure + 0.1f * (1f - Geo.SmoothStep(0, 1.8f, st.Speed));
                        float dep = dark * fall * tip * (0.22f + 0.78f * grain[idx]) * strength;
                        float cur = target[idx];
                        target[idx] = Math.Min(0.93f, cur + dep * (1f - cur * 0.55f));
                    }
                    else if (water)
                    {
                        float t = Geo.Clamp((R - d) / Math.Max(1f, R * 0.55f), 0, 1);
                        if (t <= 0) continue;
                        float val = t * t * (3 - 2 * t) * strength;
                        if (val > target[idx]) target[idx] = val;
                    }
                    else
                    {
                        float v = Geo.Clamp((R - d) / 1.3f + 0.5f, 0, 1) * strength;
                        if (v > target[idx]) target[idx] = v;
                    }
                }
            }
            Rectangle b = new Rectangle(x0, y0, x1 - x0 + 1, y1 - y0 + 1);
            if (target == cov) covBBox = covBBox.IsEmpty ? b : Rectangle.Union(covBBox, b);
            else tailRegion = tailRegion.IsEmpty ? b : Rectangle.Union(tailRegion, b);
            allBBox = allBBox.IsEmpty ? b : Rectangle.Union(allBBox, b);

            if (write && st.Pressure > 0) { /* pressure already widens the pen */ }
        }

        static void ClearRegion(float[] buf, Rectangle r)
        {
            if (r.IsEmpty) return;
            r = Rectangle.Intersect(r, new Rectangle(0, 0, PW, PH));
            for (int y = r.Top; y < r.Bottom; y++) Array.Clear(buf, y * PW + r.Left, r.Width);
        }

        /// <summary>Write premultiplied preview pixels for the stroke into the overlay bitmap.</summary>
        void UpdateOverlay(Rectangle r)
        {
            r = Rectangle.Intersect(r, new Rectangle(0, 0, PW, PH));
            if (r.Width <= 0 || r.Height <= 0) return;
            bool water = tool == Tool.Colour;
            for (int y = r.Top; y < r.Bottom; y++)
            {
                for (int x = r.Left; x < r.Right; x++)
                {
                    int i = y * PW + x;
                    float c = cov[i];
                    if (tailCov != null && tailCov[i] > c) c = tailCov[i];
                    int o = i * 4;
                    if (c <= 0.002f) { overlayBuf[o] = overlayBuf[o + 1] = overlayBuf[o + 2] = overlayBuf[o + 3] = 0; continue; }
                    c = Math.Min(1f, c);
                    Color oc;
                    float a;
                    if (tool == Tool.Erase) { oc = bg; a = c; }
                    else if (water)
                    {
                        oc = ColorMath.MixPigment(bg, color, Geo.Clamp(c * 0.95f, 0, 1));
                        a = Geo.Clamp(c * 1.15f, 0, 0.92f);
                    }
                    else { oc = color; a = c; if (tool == Tool.Sketch) a = Math.Min(0.93f, c); }
                    overlayBuf[o] = (byte)Math.Min(255, (int)Math.Round(oc.B * a));
                    overlayBuf[o + 1] = (byte)Math.Min(255, (int)Math.Round(oc.G * a));
                    overlayBuf[o + 2] = (byte)Math.Min(255, (int)Math.Round(oc.R * a));
                    overlayBuf[o + 3] = (byte)Math.Min(255, (int)Math.Round(a * 255));
                }
            }
            PageRuntime.WritePremul(rt.Overlay, overlayBuf);
        }

        public void End(float timeMs)
        {
            if (!active) return;
            if (blend)
            {
                active = false;
                if (!blendBounds.IsEmpty)
                {
                    Rectangle b = Rectangle.Intersect(Rectangle.Inflate(blendBounds, 2, 2), new Rectangle(0, 0, PW, PH));
                    byte[] before = PageRuntime.CapturePatch(blendBackup, b);
                    rt.MarkDirty(b);
                    // push directly without touching Art (it was modified live)
                    rt.PushRaster(b, before, PageRuntime.CapturePatch(rt.Art, b), "Esmagar");
                }
                if (blendBackup != null) { blendBackup.Dispose(); blendBackup = null; }
                return;
            }
            // final stamp exactly at the end point
            Stamp final = new Stamp { X = last.X, Y = last.Y, R = lastWidth * 0.5f, Arc = arc, Pressure = pressurePrev, Speed = speedSmooth, Strength = 1f };
            if (tailCov != null) pending.Add(final); else StampCov(cov, final, 1f, 0);
            if (tailCov != null)
            {
                while (pending.Count > 0)
                {
                    Stamp st = pending[0]; pending.RemoveAt(0);
                    StampCov(cov, st, TaperStart(st.Arc) * TaperEnd(arc - st.Arc), st.R * 2f);
                }
                tailCov = null; tailRegion = Rectangle.Empty;
            }
            Rectangle bbox = Rectangle.Intersect(Rectangle.Inflate(allBBox, 3, 3), new Rectangle(0, 0, PW, PH));
            active = false;
            if (bbox.Width <= 0 || bbox.Height <= 0) { rt.ClearOverlay(); cov = null; return; }
            byte[] beforePng = rt.CaptureArt(bbox);
            byte[] buf = PageRuntime.ReadPremul(rt.Art);
            if (tool == Tool.Erase) FinalizeErase(buf, bbox);
            else if (tool == Tool.Colour) FinalizeWater(buf, bbox);
            else if (tool == Tool.Sketch) FinalizeOver(buf, bbox, 0.95f);
            else FinalizeOver(buf, bbox, 1f);
            PageRuntime.WritePremul(rt.Art, buf);
            byte[] afterPng = rt.CaptureArt(bbox);
            rt.PushRaster(bbox, beforePng, afterPng, Tools.Label(tool));
            rt.ClearOverlay();
            cov = null; overlayBuf = null;
        }

        public void Cancel()
        {
            if (!active) return;
            active = false;
            if (blend)
            {
                if (blendBackup != null)
                {
                    using (var g = Graphics.FromImage(rt.Art))
                    {
                        g.CompositingMode = CompositingMode.SourceCopy;
                        g.DrawImageUnscaled(blendBackup, 0, 0);
                    }
                    blendBackup.Dispose(); blendBackup = null;
                    if (!blendBounds.IsEmpty) rt.MarkDirty(Rectangle.Inflate(blendBounds, 2, 2));
                }
            }
            rt.ClearOverlay();
            cov = null; overlayBuf = null; tailCov = null; pending.Clear();
        }

        // ------------------------------------------------------------ final compositing
        static void OverPremul(byte[] buf, int o, Color c, float a)
        {
            if (a <= 0) return;
            if (a > 1) a = 1;
            float inv = 1f - a;
            buf[o] = (byte)Math.Min(255, (int)Math.Round(c.B * a + buf[o] * inv));
            buf[o + 1] = (byte)Math.Min(255, (int)Math.Round(c.G * a + buf[o + 1] * inv));
            buf[o + 2] = (byte)Math.Min(255, (int)Math.Round(c.R * a + buf[o + 2] * inv));
            buf[o + 3] = (byte)Math.Min(255, (int)Math.Round(255 * a + buf[o + 3] * inv));
        }

        void FinalizeOver(byte[] buf, Rectangle bbox, float alphaScale)
        {
            for (int y = bbox.Top; y < bbox.Bottom; y++)
            {
                for (int x = bbox.Left; x < bbox.Right; x++)
                {
                    int i = y * PW + x;
                    float c = cov[i];
                    if (c <= 0.003f) continue;
                    OverPremul(buf, i * 4, color, Math.Min(1f, c * alphaScale));
                }
            }
        }

        void FinalizeErase(byte[] buf, Rectangle bbox)
        {
            for (int y = bbox.Top; y < bbox.Bottom; y++)
            {
                for (int x = bbox.Left; x < bbox.Right; x++)
                {
                    int i = y * PW + x;
                    float c = cov[i];
                    if (c <= 0.003f) continue;
                    float k = 1f - Math.Min(1f, c);
                    int o = i * 4;
                    buf[o] = (byte)(buf[o] * k); buf[o + 1] = (byte)(buf[o + 1] * k);
                    buf[o + 2] = (byte)(buf[o + 2] * k); buf[o + 3] = (byte)(buf[o + 3] * k);
                }
            }
        }

        void FinalizeWater(byte[] buf, Rectangle bbox)
        {
            EnsureNoise();
            const int R = 6;
            var blur = (float[])cov.Clone();
            Rectangle br = Rectangle.Intersect(Rectangle.Inflate(bbox, R * 2 + 2, R * 2 + 2), new Rectangle(0, 0, PW, PH));
            BoxBlur(blur, br, R, 2);
            float baseOp = 0.35f + 0.25f * Geo.Clamp(pressureMean, 0, 1);
            Color bgC = bg;
            for (int y = bbox.Top; y < bbox.Bottom; y++)
            {
                for (int x = bbox.Left; x < bbox.Right; x++)
                {
                    int i = y * PW + x;
                    float m = Geo.Clamp(cov[i], 0, 1);
                    if (m <= 0.004f) continue;
                    float edge = Geo.Clamp(m - blur[i], 0, 1);
                    float n = lowNoise[i];
                    float density = Geo.Clamp(m * (0.85f + 0.3f * n) + edge * 1.35f, 0, 1);
                    float op = Geo.Clamp(baseOp * density + edge * 0.18f, 0, 0.72f);
                    if (op <= 0.002f) continue;
                    int o = i * 4;
                    float ea = buf[o + 3] / 255f;
                    Color baseC;
                    if (ea > 0.01f)
                    {
                        float eb = buf[o] / 255f / ea, eg = buf[o + 1] / 255f / ea, er = buf[o + 2] / 255f / ea;
                        baseC = Color.FromArgb(255, (int)Math.Min(255, er * 255), (int)Math.Min(255, eg * 255), (int)Math.Min(255, eb * 255));
                    }
                    else baseC = bgC;
                    float effOp = op;
                    if (ea > 0.8f && ColorMath.Luminance(baseC) < 85) effOp *= 0.45f; // keep ink lines visible above washes
                    Color target = ColorMath.MixPigment(baseC, color, effOp);
                    float newA = ea + (1f - ea) * Geo.Clamp(op * 1.25f, 0, 0.9f);
                    buf[o] = (byte)Math.Min(255, (int)Math.Round(target.B * newA));
                    buf[o + 1] = (byte)Math.Min(255, (int)Math.Round(target.G * newA));
                    buf[o + 2] = (byte)Math.Min(255, (int)Math.Round(target.R * newA));
                    buf[o + 3] = (byte)Math.Min(255, (int)Math.Round(255 * newA));
                }
            }
        }

        static void BoxBlur(float[] a, Rectangle r, int radius, int passes)
        {
            int w = PW, h = PH;
            if (r.Width <= 1 || r.Height <= 1) return;
            var tmp = new float[w * h];
            for (int pass = 0; pass < passes; pass++)
            {
                // horizontal a -> tmp
                for (int y = r.Top; y < r.Bottom; y++)
                {
                    int row = y * w;
                    float sum = 0; int count = 0;
                    for (int k = -radius; k <= radius; k++)
                    {
                        int xx = Math.Min(w - 1, Math.Max(0, r.Left + k));
                        sum += a[row + xx]; count++;
                    }
                    for (int x = r.Left; x < r.Right; x++)
                    {
                        tmp[row + x] = sum / count;
                        int addX = Math.Min(w - 1, x + radius + 1);
                        int remX = Math.Max(0, x - radius);
                        sum += a[row + addX] - a[row + remX];
                    }
                }
                // vertical tmp -> a
                for (int x = r.Left; x < r.Right; x++)
                {
                    float sum = 0; int count = 0;
                    for (int k = -radius; k <= radius; k++)
                    {
                        int yy = Math.Min(h - 1, Math.Max(0, r.Top + k));
                        sum += tmp[yy * w + x]; count++;
                    }
                    for (int y = r.Top; y < r.Bottom; y++)
                    {
                        a[y * w + x] = sum / count;
                        int addY = Math.Min(h - 1, y + radius + 1);
                        int remY = Math.Max(0, y - radius);
                        sum += tmp[addY * w + x] - tmp[remY * w + x];
                    }
                }
            }
        }

        // ------------------------------------------------------------ blend (smudge)
        void BlendDab(Pt p, float radius, float strength)
        {
            int x0 = Math.Max(0, (int)(p.X - radius)), x1 = Math.Min(PW - 1, (int)(p.X + radius));
            int y0 = Math.Max(0, (int)(p.Y - radius)), y1 = Math.Min(PH - 1, (int)(p.Y + radius));
            if (x1 < x0 || y1 < y0) return;
            // sample average painted colour under the finger
            float sw = 0, sr = 0, sg = 0, sb = 0;
            float sampleR = radius * 0.8f;
            for (int y = y0; y <= y1; y++)
            {
                for (int x = x0; x <= x1; x++)
                {
                    float dx = x + 0.5f - p.X, dy = y + 0.5f - p.Y;
                    if (dx * dx + dy * dy > sampleR * sampleR) continue;
                    int o = (y * PW + x) * 4;
                    float a = artBuf[o + 3] / 255f;
                    if (a < 0.02f) continue;
                    sw += a; sr += (artBuf[o + 2] / 255f); sg += (artBuf[o + 1] / 255f); sb += (artBuf[o] / 255f);
                }
            }
            if (sw > 0.05f)
            {
                float ar = sr / sw, ag = sg / sw, ab = sb / sw, aa = Math.Min(1f, sw / (sampleR * sampleR * 0.8f));
                if (!carriedHas) { cR = ar; cG = ag; cB = ab; cA = Math.Max(0.25f, aa); carriedHas = true; }
                else
                {
                    const float k = 0.35f;
                    cR = Geo.Lerp(cR, ar, k); cG = Geo.Lerp(cG, ag, k); cB = Geo.Lerp(cB, ab, k); cA = Geo.Lerp(cA, Math.Max(0.15f, aa), k);
                }
            }
            if (!carriedHas) return;
            for (int y = y0; y <= y1; y++)
            {
                for (int x = x0; x <= x1; x++)
                {
                    float dx = x + 0.5f - p.X, dy = y + 0.5f - p.Y;
                    float d = (float)Math.Sqrt(dx * dx + dy * dy);
                    if (d >= radius) continue;
                    float t = 1f - d / radius;
                    float f = t * t * (3 - 2 * t);
                    float k = 0.6f * f * strength;
                    int o = (y * PW + x) * 4;
                    float da = artBuf[o + 3] / 255f;
                    float sa = cA * k;
                    float inv = 1f - sa;
                    artBuf[o] = (byte)Math.Min(255, (int)Math.Round(cB * sa * 255f + artBuf[o] * inv));
                    artBuf[o + 1] = (byte)Math.Min(255, (int)Math.Round(cG * sa * 255f + artBuf[o + 1] * inv));
                    artBuf[o + 2] = (byte)Math.Min(255, (int)Math.Round(cR * sa * 255f + artBuf[o + 2] * inv));
                    artBuf[o + 3] = (byte)Math.Min(255, (int)Math.Round((sa + da * inv) * 255f));
                }
            }
            PageRuntime.WritePremul(rt.Art, artBuf);
            Rectangle b = new Rectangle(x0, y0, x1 - x0 + 1, y1 - y0 + 1);
            blendBounds = blendBounds.IsEmpty ? b : Rectangle.Union(blendBounds, b);
            rt.MarkDirty(b);
        }

        // ------------------------------------------------------------ Fill + Spotlight
        public static bool IsBlockedSeed(PageRuntime rt, Pt seed)
        {
            return AlphaAt(rt.Art, (int)seed.X, (int)seed.Y) > 0.35f;
        }

        static float AlphaAt(Bitmap bmp, int x, int y)
        {
            if (x < 0 || y < 0 || x >= PW || y >= PH) return 0;
            Color c = bmp.GetPixel(x, y);
            return c.A / 255f;
        }

        /// <summary>Smart fill: flood fill bounded by artwork lines, closing gaps by dilating the line mask 3 px.</summary>
        public static Rectangle FloodFill(PageRuntime rt, Pt seed, Color fill)
        {
            byte[] art = PageRuntime.ReadPremul(rt.Art);
            var blocked = new bool[PW * PH];
            for (int i = 0; i < blocked.Length; i++) blocked[i] = art[i * 4 + 3] > 88;
            // dilate mask by 3 px (separable)
            const int D = 3;
            var tmp = new bool[PW * PH];
            for (int y = 0; y < PH; y++)
            {
                int row = y * PW;
                for (int x = 0; x < PW; x++)
                {
                    if (blocked[row + x]) { for (int k = -D; k <= D; k++) { int xx = x + k; if (xx >= 0 && xx < PW) tmp[row + xx] = true; } }
                }
            }
            for (int x = 0; x < PW; x++)
            {
                for (int y = 0; y < PH; y++)
                {
                    if (tmp[y * PW + x]) { for (int k = -D; k <= D; k++) { int yy = y + k; if (yy >= 0 && yy < PH) blocked[yy * PW + x] = true; } }
                }
            }
            int sx = (int)Geo.Clamp(seed.X, 0, PW - 1), sy = (int)Geo.Clamp(seed.Y, 0, PH - 1);
            if (blocked[sy * PW + sx])
            {
                bool found = false;
                for (int rad = 1; rad <= 14 && !found; rad++)
                {
                    for (int dy = -rad; dy <= rad && !found; dy++)
                        for (int dx = -rad; dx <= rad && !found; dx++)
                        {
                            int nx = sx + dx, ny = sy + dy;
                            if (nx < 0 || ny < 0 || nx >= PW || ny >= PH) continue;
                            if (!blocked[ny * PW + nx]) { sx = nx; sy = ny; found = true; }
                        }
                }
                if (!found) return Rectangle.Empty;
            }
            var region = new bool[PW * PH];
            var stack = new int[PW * PH];
            int top = 0; stack[top++] = sy * PW + sx; region[sy * PW + sx] = true;
            int minX = sx, maxX = sx, minY = sy, maxY = sy;
            while (top > 0)
            {
                int i = stack[--top]; int x = i % PW, y = i / PW;
                if (x < minX) minX = x; if (x > maxX) maxX = x; if (y < minY) minY = y; if (y > maxY) maxY = y;
                if (x > 0 && !region[i - 1] && !blocked[i - 1]) { region[i - 1] = true; stack[top++] = i - 1; }
                if (x < PW - 1 && !region[i + 1] && !blocked[i + 1]) { region[i + 1] = true; stack[top++] = i + 1; }
                if (y > 0 && !region[i - PW] && !blocked[i - PW]) { region[i - PW] = true; stack[top++] = i - PW; }
                if (y < PH - 1 && !region[i + PW] && !blocked[i + PW]) { region[i + PW] = true; stack[top++] = i + PW; }
            }
            // grow region back up to the real lines (only over pixels that are not solid ink)
            var grow = new bool[PW * PH];
            for (int k = 0; k < D; k++)
            {
                for (int i = 0; i < region.Length; i++)
                {
                    if (region[i]) grow[i] = true;
                }
                for (int y = 0; y < PH; y++)
                {
                    int row = y * PW;
                    for (int x = 0; x < PW; x++)
                    {
                        int i = row + x;
                        if (!grow[i]) continue;
                        if (x > 0 && !grow[i - 1] && art[(i - 1) * 4 + 3] < 128) region[i - 1] = true;
                        if (x < PW - 1 && !grow[i + 1] && art[(i + 1) * 4 + 3] < 128) region[i + 1] = true;
                        if (y > 0 && !grow[i - PW] && art[(i - PW) * 4 + 3] < 128) region[i - PW] = true;
                        if (y < PH - 1 && !grow[i + PW] && art[(i + PW) * 4 + 3] < 128) region[i + PW] = true;
                    }
                }
            }
            PutFillUnder(art, region, fill);
            return CommitRaster(rt, art, Rectangle.FromLTRB(minX, minY, maxX + 1, maxY + 1), "Preencher");
        }

        public static Rectangle FillPolygon(PageRuntime rt, IList<Pt> polygon, Color fill)
        {
            if (polygon == null || polygon.Count < 3) return Rectangle.Empty;
            byte[] art = PageRuntime.ReadPremul(rt.Art);
            var region = RasterizePolygon(polygon);
            if (region == null) return Rectangle.Empty;
            Rectangle bb = Geo.Rect(polygon);
            PutFillUnder(art, region, fill);
            return CommitRaster(rt, art, bb, "Preencher área");
        }

        public static bool[] RasterizePolygon(IList<Pt> polygon)
        {
            if (polygon == null || polygon.Count < 3) return null;
            var region = new bool[PW * PH];
            var bb = Geo.Bounds(polygon);
            int y0 = Math.Max(0, (int)Math.Floor(bb.Top)), y1 = Math.Min(PH - 1, (int)Math.Ceiling(bb.Bottom));
            var xs = new List<float>();
            for (int y = y0; y <= y1; y++)
            {
                float yc = y + 0.5f;
                xs.Clear();
                for (int i = 0; i < polygon.Count; i++)
                {
                    Pt a = polygon[i], b = polygon[(i + 1) % polygon.Count];
                    if ((a.Y <= yc && b.Y > yc) || (b.Y <= yc && a.Y > yc))
                        xs.Add(a.X + (yc - a.Y) / (b.Y - a.Y) * (b.X - a.X));
                }
                xs.Sort();
                for (int k = 0; k + 1 < xs.Count; k += 2)
                {
                    int xa = Math.Max(0, (int)Math.Ceiling(xs[k] - 0.5f));
                    int xb = Math.Min(PW - 1, (int)Math.Floor(xs[k + 1] - 0.5f));
                    for (int x = xa; x <= xb; x++) region[y * PW + x] = true;
                }
            }
            return region;
        }

        static void PutFillUnder(byte[] art, bool[] region, Color fill)
        {
            float fa = 0.92f;
            float fr = fill.R * fa, fg = fill.G * fa, fb = fill.B * fa;
            for (int i = 0; i < region.Length; i++)
            {
                if (!region[i]) continue;
                int o = i * 4;
                float ea = art[o + 3] / 255f;
                if (ea >= 0.985f) continue;
                float inv = 1f - ea;
                art[o] = (byte)Math.Min(255, (int)Math.Round(art[o] + fb * inv));
                art[o + 1] = (byte)Math.Min(255, (int)Math.Round(art[o + 1] + fg * inv));
                art[o + 2] = (byte)Math.Min(255, (int)Math.Round(art[o + 2] + fr * inv));
                art[o + 3] = (byte)Math.Min(255, (int)Math.Round(art[o + 3] + fa * 255f * inv));
            }
        }

        static Rectangle CommitRaster(PageRuntime rt, byte[] newArt, Rectangle bbox, string label)
        {
            bbox = Rectangle.Intersect(Rectangle.Inflate(bbox, 1, 1), new Rectangle(0, 0, PW, PH));
            byte[] before = rt.CaptureArt(bbox);
            PageRuntime.WritePremul(rt.Art, newArt);
            byte[] after = rt.CaptureArt(bbox);
            rt.PushRaster(bbox, before, after, label);
            return bbox;
        }

        /// <summary>Highlight an area: dim everything outside the region to 45% with a feathered edge.</summary>
        public static Rectangle Spotlight(PageRuntime rt, RectangleF area, float dim = 0.55f, float feather = 24f)
        {
            if (area.Width < 4 || area.Height < 4) return Rectangle.Empty;
            byte[] art = PageRuntime.ReadPremul(rt.Art);
            int x0 = (int)Math.Floor(area.Left - feather), x1 = (int)Math.Ceiling(area.Right + feather);
            int y0 = (int)Math.Floor(area.Top - feather), y1 = (int)Math.Ceiling(area.Bottom + feather);
            x0 = Math.Max(0, x0); y0 = Math.Max(0, y0); x1 = Math.Min(PW, x1); y1 = Math.Min(PH, y1);
            for (int y = 0; y < PH; y++)
            {
                for (int x = 0; x < PW; x++)
                {
                    if (x >= x0 && x < x1 && y >= y0 && y < y1) continue;
                    int o = (y * PW + x) * 4;
                    art[o] = (byte)(art[o] * dim); art[o + 1] = (byte)(art[o + 1] * dim);
                    art[o + 2] = (byte)(art[o + 2] * dim); art[o + 3] = (byte)(art[o + 3] * dim);
                }
            }
            for (int y = y0; y < y1; y++)
            {
                for (int x = x0; x < x1; x++)
                {
                    // signed distance from the rectangle (negative inside)
                    float dx = Math.Max(area.Left - (x + 0.5f), (x + 0.5f) - area.Right);
                    float dy = Math.Max(area.Top - (y + 0.5f), (y + 0.5f) - area.Bottom);
                    float outDist = (float)Math.Sqrt(Math.Max(0, dx) * Math.Max(0, dx) + Math.Max(0, dy) * Math.Max(0, dy));
                    float inside = 1f - Geo.SmoothStep(0, feather, outDist);
                    float k = dim + (1f - dim) * inside;
                    if (k >= 0.999f) continue;
                    int o = (y * PW + x) * 4;
                    art[o] = (byte)(art[o] * k); art[o + 1] = (byte)(art[o + 1] * k);
                    art[o + 2] = (byte)(art[o + 2] * k); art[o + 3] = (byte)(art[o + 3] * k);
                }
            }
            return CommitRaster(rt, art, new Rectangle(0, 0, PW, PH), "Destaque");
        }

        /// <summary>Erase (clear) every pixel inside a rectangle on the art layer (used by Cut lift).</summary>
        public static Rectangle ClearRegionArt(PageRuntime rt, bool[] region, byte[] targetBuf, string label)
        {
            int minX = PW, minY = PH, maxX = 0, maxY = 0;
            byte[] art = PageRuntime.ReadPremul(rt.Art);
            for (int y = 0; y < PH; y++)
                for (int x = 0; x < PW; x++)
                {
                    if (!region[y * PW + x]) continue;
                    int o = (y * PW + x) * 4;
                    if (art[o + 3] == 0) continue;
                    targetBuf[o] = art[o]; targetBuf[o + 1] = art[o + 1]; targetBuf[o + 2] = art[o + 2]; targetBuf[o + 3] = art[o + 3];
                    art[o] = art[o + 1] = art[o + 2] = art[o + 3] = 0;
                    if (x < minX) minX = x; if (x > maxX) maxX = x; if (y < minY) minY = y; if (y > maxY) maxY = y;
                }
            if (minX > maxX) return Rectangle.Empty;
            return CommitRaster(rt, art, Rectangle.FromLTRB(minX, minY, maxX + 1, maxY + 1), label);
        }
    }

    public static class GeoRectExt
    {
    }
}
