using System;
using System.Collections.Generic;
using System.Drawing;

namespace Folio.Core
{
    public struct Pt
    {
        public float X, Y;
        public Pt(float x, float y) { X = x; Y = y; }
        public static Pt operator +(Pt a, Pt b) { return new Pt(a.X + b.X, a.Y + b.Y); }
        public static Pt operator -(Pt a, Pt b) { return new Pt(a.X - b.X, a.Y - b.Y); }
        public static Pt operator *(Pt a, float k) { return new Pt(a.X * k, a.Y * k); }
        public static Pt operator /(Pt a, float k) { return new Pt(a.X / k, a.Y / k); }
        public float Length { get { return (float)Math.Sqrt(X * X + Y * Y); } }
        public Pt Normalized { get { float l = Length; return l < 1e-6f ? new Pt(0, 0) : new Pt(X / l, Y / l); } }
        public PointF ToPointF() { return new PointF(X, Y); }
        public static Pt From(PointF p) { return new Pt(p.X, p.Y); }
    }

    public static class Geo
    {
        public static float Clamp(float v, float a, float b) { return v < a ? a : (v > b ? b : v); }
        public static float Lerp(float a, float b, float t) { return a + (b - a) * t; }
        public static Pt Lerp(Pt a, Pt b, float t) { return new Pt(a.X + (b.X - a.X) * t, a.Y + (b.Y - a.Y) * t); }
        public static float SmoothStep(float e0, float e1, float x)
        {
            if (e0 == e1) return x < e0 ? 0 : 1;
            float t = Clamp((x - e0) / (e1 - e0), 0, 1);
            return t * t * (3 - 2 * t);
        }
        public static float EaseOut(float t) { t = Clamp(t, 0, 1); return 1 - (1 - t) * (1 - t); }
        public static float EaseInOut(float t) { t = Clamp(t, 0, 1); return t < 0.5f ? 2 * t * t : 1 - (float)Math.Pow(-2 * t + 2, 2) / 2; }
        public static float Spring(float t)
        {
            t = Clamp(t, 0, 1);
            return 1 - (float)(Math.Exp(-6 * t) * Math.Cos(10 * t) * (1 - t));
        }
        public static float Dist(Pt a, Pt b) { float dx = a.X - b.X, dy = a.Y - b.Y; return (float)Math.Sqrt(dx * dx + dy * dy); }
        public static float Dist(PointF a, PointF b) { float dx = a.X - b.X, dy = a.Y - b.Y; return (float)Math.Sqrt(dx * dx + dy * dy); }
        public static float Dist2(Pt a, Pt b) { float dx = a.X - b.X, dy = a.Y - b.Y; return dx * dx + dy * dy; }

        public static float PathLength(IList<Pt> pts)
        {
            float len = 0;
            for (int i = 1; i < pts.Count; i++) len += Dist(pts[i - 1], pts[i]);
            return len;
        }

        public static RectangleF Bounds(IList<Pt> pts)
        {
            if (pts.Count == 0) return RectangleF.Empty;
            float minX = pts[0].X, maxX = pts[0].X, minY = pts[0].Y, maxY = pts[0].Y;
            for (int i = 1; i < pts.Count; i++)
            {
                if (pts[i].X < minX) minX = pts[i].X; if (pts[i].X > maxX) maxX = pts[i].X;
                if (pts[i].Y < minY) minY = pts[i].Y; if (pts[i].Y > maxY) maxY = pts[i].Y;
            }
            return new RectangleF(minX, minY, maxX - minX, maxY - minY);
        }

        public static Rectangle Rect(IList<Pt> pts)
        {
            if (pts == null || pts.Count == 0) return Rectangle.Empty;
            var b = Bounds(pts);
            return new Rectangle((int)Math.Floor(b.Left), (int)Math.Floor(b.Top), (int)Math.Ceiling(b.Width) + 1, (int)Math.Ceiling(b.Height) + 1);
        }

        public static Pt Centroid(IList<Pt> pts)
        {
            if (pts.Count == 0) return new Pt(0, 0);
            float sx = 0, sy = 0;
            for (int i = 0; i < pts.Count; i++) { sx += pts[i].X; sy += pts[i].Y; }
            return new Pt(sx / pts.Count, sy / pts.Count);
        }

        public static List<Pt> Resample(IList<Pt> pts, int count)
        {
            var res = new List<Pt>();
            if (pts == null || pts.Count == 0) return res;
            if (pts.Count == 1) { for (int i = 0; i < count; i++) res.Add(pts[0]); return res; }
            float total = PathLength(pts);
            if (total < 1e-5f) { for (int i = 0; i < count; i++) res.Add(pts[0]); return res; }
            float step = total / (count - 1);
            res.Add(pts[0]);
            float acc = 0; int idx = 1;
            float segStart = 0;
            while (res.Count < count && idx < pts.Count)
            {
                float segLen = Dist(pts[idx - 1], pts[idx]);
                if (segLen < 1e-7f) { idx++; continue; }
                float target = res.Count * step;
                if (segStart + segLen >= target - 1e-5f)
                {
                    float f = Clamp((target - segStart) / segLen, 0, 1);
                    res.Add(Lerp(pts[idx - 1], pts[idx], f));
                }
                else { segStart += segLen; idx++; }
                acc += segLen;
            }
            while (res.Count < count) res.Add(pts[pts.Count - 1]);
            return res;
        }

        /// <summary>Even arc-length resampling; returns points and their distance from the start.</summary>
        public static List<Pt> ResampleSpacing(IList<Pt> pts, float spacing, out List<float> arc)
        {
            arc = new List<float>();
            var res = new List<Pt>();
            if (pts == null || pts.Count == 0) return res;
            float total = PathLength(pts);
            if (total < 1e-5f) { res.Add(pts[0]); arc.Add(0); return res; }
            float step = Math.Max(spacing, 0.2f);
            int n = (int)Math.Floor(total / step);
            res.Add(pts[0]); arc.Add(0);
            float segStart = 0; int idx = 1;
            for (int k = 1; k <= n; k++)
            {
                float target = k * step;
                while (idx < pts.Count)
                {
                    float segLen = Dist(pts[idx - 1], pts[idx]);
                    if (segStart + segLen >= target - 1e-6f)
                    {
                        float f = segLen < 1e-7f ? 0 : Clamp((target - segStart) / segLen, 0, 1);
                        res.Add(Lerp(pts[idx - 1], pts[idx], f)); arc.Add(target);
                        break;
                    }
                    segStart += segLen; idx++;
                }
                if (idx >= pts.Count) break;
            }
            if (res.Count == 0 || Dist(res[res.Count - 1], pts[pts.Count - 1]) > 1e-3f)
            {
                res.Add(pts[pts.Count - 1]); arc.Add(total);
            }
            return res;
        }

        /// <summary>Centripetal Catmull-Rom spline through the points (dense polyline).</summary>
        public static List<Pt> CatmullRom(IList<Pt> pts, float spacing, bool centripetal = true)
        {
            var output = new List<Pt>();
            if (pts == null || pts.Count == 0) return output;
            if (pts.Count == 1) { output.Add(pts[0]); return output; }
            if (pts.Count == 2)
            {
                int n = Math.Max(1, (int)(Dist(pts[0], pts[1]) / Math.Max(0.3f, spacing)));
                for (int i = 0; i <= n; i++) output.Add(Lerp(pts[0], pts[1], i / (float)n));
                return output;
            }
            // Subdivide each segment with its own Catmull-Rom curve.
            for (int i = 0; i < pts.Count - 1; i++)
            {
                Pt p0 = i > 0 ? pts[i - 1] : pts[i] + (pts[i] - pts[i + 1]);
                Pt p1 = pts[i];
                Pt p2 = pts[i + 1];
                Pt p3 = i + 2 < pts.Count ? pts[i + 2] : pts[i + 1] + (pts[i + 1] - pts[i]);
                float d1 = Dist(p0, p1), d2 = Dist(p1, p2), d3 = Dist(p2, p3);
                float t0 = 0, t1, t2, t3;
                if (centripetal)
                {
                    t1 = t0 + (float)Math.Sqrt(Math.Max(d1, 1e-4f));
                    t2 = t1 + (float)Math.Sqrt(Math.Max(d2, 1e-4f));
                    t3 = t2 + (float)Math.Sqrt(Math.Max(d3, 1e-4f));
                }
                else { t1 = t0 + Math.Max(d1, 1e-4f); t2 = t1 + Math.Max(d2, 1e-4f); t3 = t2 + Math.Max(d3, 1e-4f); }
                int n = Math.Max(2, (int)Math.Ceiling(d2 / Math.Max(0.4f, spacing)));
                for (int k = 0; k < n; k++)
                {
                    float t = t1 + (t2 - t1) * (k / (float)n);
                    output.Add(CatmullRomPoint(p0, p1, p2, p3, t0, t1, t2, t3, t));
                }
            }
            output.Add(pts[pts.Count - 1]);
            return output;
        }

        static Pt CatmullRomPoint(Pt p0, Pt p1, Pt p2, Pt p3, float t0, float t1, float t2, float t3, float t)
        {
            Pt a1 = p0 * ((t1 - t) / (t1 - t0)) + p1 * ((t - t0) / (t1 - t0));
            Pt a2 = p1 * ((t2 - t) / (t2 - t1)) + p2 * ((t - t1) / (t2 - t1));
            Pt a3 = p2 * ((t3 - t) / (t3 - t2)) + p3 * ((t - t2) / (t3 - t2));
            Pt b1 = a1 * ((t2 - t) / (t2 - t0)) + a2 * ((t - t0) / (t2 - t0));
            Pt b2 = a2 * ((t3 - t) / (t3 - t1)) + a3 * ((t - t1) / (t3 - t1));
            return b1 * ((t2 - t) / (t2 - t1)) + b2 * ((t - t1) / (t2 - t1));
        }

        /// <summary>Ramer-Douglas-Peucker simplification.</summary>
        public static List<Pt> Rdp(IList<Pt> pts, float eps)
        {
            if (pts.Count < 3) return new List<Pt>(pts);
            var keep = new bool[pts.Count];
            keep[0] = keep[pts.Count - 1] = true;
            RdpRec(pts, 0, pts.Count - 1, eps, keep);
            var res = new List<Pt>();
            for (int i = 0; i < pts.Count; i++) if (keep[i]) res.Add(pts[i]);
            return res;
        }

        static void RdpRec(IList<Pt> pts, int a, int b, float eps, bool[] keep)
        {
            if (b <= a + 1) return;
            float maxD = -1; int idx = -1;
            for (int i = a + 1; i < b; i++)
            {
                float d = PointSegmentDistance(pts[i], pts[a], pts[b]);
                if (d > maxD) { maxD = d; idx = i; }
            }
            if (maxD > eps && idx > a)
            {
                keep[idx] = true;
                RdpRec(pts, a, idx, eps, keep);
                RdpRec(pts, idx, b, eps, keep);
            }
        }

        public static float PointSegmentDistance(Pt p, Pt a, Pt b)
        {
            float dx = b.X - a.X, dy = b.Y - a.Y;
            float l2 = dx * dx + dy * dy;
            if (l2 < 1e-9f) return Dist(p, a);
            float t = Clamp(((p.X - a.X) * dx + (p.Y - a.Y) * dy) / l2, 0, 1);
            return Dist(p, new Pt(a.X + t * dx, a.Y + t * dy));
        }

        public static float SignedArea(IList<Pt> poly)
        {
            float a = 0;
            for (int i = 0; i < poly.Count; i++)
            {
                Pt p = poly[i], q = poly[(i + 1) % poly.Count];
                a += p.X * q.Y - q.X * p.Y;
            }
            return a * 0.5f;
        }

        public static bool PointInPolygon(Pt p, IList<Pt> poly)
        {
            bool inside = false;
            int n = poly.Count;
            for (int i = 0, j = n - 1; i < n; j = i++)
            {
                if (((poly[i].Y > p.Y) != (poly[j].Y > p.Y)) &&
                    (p.X < (poly[j].X - poly[i].X) * (p.Y - poly[i].Y) / (poly[j].Y - poly[i].Y + 1e-12f) + poly[i].X))
                    inside = !inside;
            }
            return inside;
        }

        /// <summary>Snap a direction to the nearest multiple of 45° if within tolDeg, else to 0/90 if within tolDeg.</summary>
        public static Pt SnapDirection(Pt dir, float tolDeg)
        {
            float len = dir.Length; if (len < 1e-5f) return dir;
            float ang = (float)(Math.Atan2(dir.Y, dir.X) * 180 / Math.PI);
            float best = float.MaxValue, bestAng = ang;
            for (int k = 0; k < 8; k++)
            {
                float a = k * 45f;
                float d = Math.Abs(NormalizeAngle(ang - a));
                if (d < best) { best = d; bestAng = a; }
            }
            if (best <= tolDeg)
            {
                float r = bestAng * (float)Math.PI / 180f;
                return new Pt((float)Math.Cos(r) * len, (float)Math.Sin(r) * len);
            }
            return dir;
        }

        public static float NormalizeAngle(float deg)
        {
            while (deg > 180) deg -= 360;
            while (deg < -180) deg += 360;
            return deg;
        }

        public static PointF[] ToPolygon(IList<Pt> pts)
        {
            var arr = new PointF[pts.Count];
            for (int i = 0; i < pts.Count; i++) arr[i] = new PointF(pts[i].X, pts[i].Y);
            return arr;
        }
    }

    /// <summary>One Euro filter for pointer jitter (2D).</summary>
    public class OneEuroFilter
    {
        public float MinCutoff = 1.2f, Beta = 0.02f, DCutoff = 1.0f;
        bool hasPrev;
        float prevX, prevY, prevDx, prevDy, prevTime;
        public bool Enabled = true;

        public void Reset() { hasPrev = false; prevDx = 0; prevDy = 0; }
        float Alpha(float cutoff, float dt)
        {
            float tau = 1f / (2f * (float)Math.PI * cutoff);
            return 1f / (1f + tau / Math.Max(dt, 1e-4f));
        }
        float Fc(float d, float dt)
        {
            float edc = Alpha(DCutoff, dt);
            float dx = edc * d + (1 - edc) * prevDx;
            return MinCutoff + Beta * Math.Abs(dx) / Math.Max(dt, 1e-4f);
        }
        public Pt Filter(Pt p, float tSec)
        {
            if (!Enabled) return p;
            if (!hasPrev) { hasPrev = true; prevX = p.X; prevY = p.Y; prevTime = tSec; return p; }
            float dt = Math.Max(tSec - prevTime, 1e-4f);
            float dx = (p.X - prevX) / dt, dy = (p.Y - prevY) / dt;
            float a = Alpha(Fc((float)Math.Sqrt(dx * dx + dy * dy), dt), dt);
            float x = a * p.X + (1 - a) * prevX;
            float y = a * p.Y + (1 - a) * prevY;
            prevDx = Alpha(DCutoff, dt) * dx + (1 - Alpha(DCutoff, dt)) * prevDx;
            prevDy = Alpha(DCutoff, dt) * dy + (1 - Alpha(DCutoff, dt)) * prevDy;
            prevX = x; prevY = y; prevTime = tSec;
            return new Pt(x, y);
        }
    }
}
