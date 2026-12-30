using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;

namespace Folio.Core
{
    public class RecognizedShape
    {
        public string Kind;          // Line, Arc, Circle, Ellipse, Triangle, Rect, Diamond, Polygon, Star, Arrow
        public bool Closed;
        public List<Pt> Points;      // clean shape, ordered like the input (64 pts; arrow: tail, tip, barb1, barb2)
        public float Score;
    }

    /// <summary>
    /// Intention-Engine style shape recogniser: resample to 64 points, detect closure, find corners,
    /// fit candidates, score by mean distance / diagonal, accept below 0.04.
    /// </summary>
    public static class Recognizer
    {
        public const float AcceptScore = 0.04f;

        public static RecognizedShape Recognize(IList<Pt> raw)
        {
            if (raw == null || raw.Count < 2) return null;
            var s = Geo.Resample(raw, 64);
            if (s.Count < 64) return null;
            float pathLen = Geo.PathLength(s);
            RectangleF bb = Geo.Bounds(s);
            float diag = (float)Math.Sqrt(bb.Width * bb.Width + bb.Height * bb.Height);
            if (diag < 12 || pathLen < 20) return null;

            bool closed = Geo.Dist(s[0], s[63]) <= 0.12f * pathLen;
            if (closed) s[63] = s[0];

            var candidates = new List<RecognizedShape>();

            // --- corners ---
            List<Pt> cornerInput = closed ? s.Take(63).ToList() : new List<Pt>(s);
            var corners = Geo.Rdp(cornerInput, 0.03f * diag);

            // Line
            if (!closed)
            {
                Pt a = s[0], b = s[63];
                Pt dir = Geo.SnapDirection(b - a, 5f);
                b = a + dir;
                AddCandidate(candidates, "Line", false, new List<Pt> { a, b }, s, diag);
            }

            if (closed)
            {
                // Circle
                Pt c = Geo.Centroid(s.Take(63).ToList());
                float r = 0; for (int i = 0; i < 63; i++) r += Geo.Dist(s[i], c); r /= 63f;
                if (r > 0.12f * diag)
                {
                    float a0 = (float)Math.Atan2(s[0].Y - c.Y, s[0].X - c.X);
                    var pts = new List<Pt>();
                    for (int i = 0; i < 64; i++) { float a = a0 + i * 2 * (float)Math.PI / 64f; pts.Add(new Pt(c.X + (float)Math.Cos(a) * r, c.Y + (float)Math.Sin(a) * r)); }
                    AddCandidate(candidates, "Circle", true, pts, s, diag);
                }

                // Ellipse via PCA
                {
                    double sxx = 0, sxy = 0, syy = 0;
                    for (int i = 0; i < 63; i++) { double dx = s[i].X - c.X, dy = s[i].Y - c.Y; sxx += dx * dx; sxy += dx * dy; syy += dy * dy; }
                    double theta = 0.5 * Math.Atan2(2 * sxy, sxx - syy);
                    float ux = (float)Math.Cos(theta), uy = (float)Math.Sin(theta);
                    float aMax = 0, bMax = 0;
                    for (int i = 0; i < 63; i++)
                    {
                        float dx = s[i].X - c.X, dy = s[i].Y - c.Y;
                        float pu = Math.Abs(dx * ux + dy * uy), pv = Math.Abs(-dx * uy + dy * ux);
                        if (pu > aMax) aMax = pu; if (pv > bMax) bMax = pv;
                    }
                    if (aMax > 0.1f * diag && bMax > 0.06f * diag && aMax / Math.Max(1f, bMax) < 4f && Math.Abs(aMax - bMax) > 0.03f * diag)
                    {
                        float start = (float)Math.Atan2(s[0].Y - c.Y, s[0].X - c.X);
                        var pts = new List<Pt>();
                        for (int i = 0; i < 64; i++)
                        {
                            float t = start + i * 2 * (float)Math.PI / 64f;
                            float lu = (float)Math.Cos(t) * aMax, lv = (float)Math.Sin(t) * bMax;
                            pts.Add(new Pt(c.X + lu * ux - lv * uy, c.Y + lu * uy + lv * ux));
                        }
                        AddCandidate(candidates, "Ellipse", true, pts, s, diag);
                    }
                }

                // Polygon candidates from corners
                if (corners.Count >= 3 && corners.Count <= 8)
                {
                    // Triangle
                    if (corners.Count == 3 && Math.Abs(Geo.SignedArea(corners)) > 0.015f * diag * diag)
                        AddPolygonCandidate(candidates, "Triangle", true, corners, s, diag);
                    // Rectangle: axis-aligned bbox
                    if (corners.Count == 4 || corners.Count == 5)
                    {
                        float cx = bb.Left + bb.Width / 2, cy = bb.Top + bb.Height / 2;
                        var rect = new List<Pt> { new Pt(bb.Left, bb.Top), new Pt(bb.Right, bb.Top), new Pt(bb.Right, bb.Bottom), new Pt(bb.Left, bb.Bottom) };
                        AddPolygonCandidate(candidates, "Rect", true, OrderLike(rect, s), s, diag);
                        // Diamond
                        var dia = new List<Pt> { new Pt(cx, bb.Top), new Pt(bb.Right, cy), new Pt(cx, bb.Bottom), new Pt(bb.Left, cy) };
                        AddPolygonCandidate(candidates, "Diamond", true, OrderLike(dia, s), s, diag);
                    }
                    if (corners.Count == 4)
                    {
                        // Rotated rectangle (not axis aligned) as polygon
                        AddPolygonCandidate(candidates, "Polygon", true, corners, s, diag);
                    }
                    if (corners.Count >= 5)
                    {
                        AddPolygonCandidate(candidates, "Polygon", true, corners, s, diag);
                        if (corners.Count >= 9 && corners.Count <= 11)
                            AddPolygonCandidate(candidates, "Star", true, corners, s, diag);
                    }
                }
                // Ideal five-point star from radial extents
                {
                    float[] radii = new float[63];
                    for (int i = 0; i < 63; i++) radii[i] = Geo.Dist(s[i], c);
                    var sorted = radii.OrderBy(v => v).ToArray();
                    float inner = 0, outer = 0;
                    for (int i = 0; i < 31; i++) inner += sorted[i];
                    for (int i = 37; i < 63; i++) outer += sorted[i];
                    inner /= 31f; outer /= 26f;
                    if (outer > 0.15f * diag && inner < outer * 0.72f && inner > outer * 0.2f)
                    {
                        int far = 0; float best = -1;
                        for (int i = 0; i < 63; i++) if (radii[i] > best) { best = radii[i]; far = i; }
                        float rot = (float)Math.Atan2(s[far].Y - c.Y, s[far].X - c.X);
                        var star = new List<Pt>();
                        for (int k = 0; k < 10; k++)
                        {
                            float ang = rot + k * (float)Math.PI / 5f;
                            float rr = (k % 2 == 0) ? outer : inner;
                            star.Add(new Pt(c.X + (float)Math.Cos(ang) * rr, c.Y + (float)Math.Sin(ang) * rr));
                        }
                        AddPolygonCandidate(candidates, "Star", true, star, s, diag);
                    }
                }
            }
            else
            {
                // Arc: Kasa circle fit
                Pt c; float r;
                if (FitCircle(s, out c, out r) && r > 0.08f * diag)
                {
                    float[] ang = new float[s.Count];
                    for (int i = 0; i < s.Count; i++) ang[i] = (float)Math.Atan2(s[i].Y - c.Y, s[i].X - c.X);
                    float start = ang[0], acc = 0, prev = ang[0];
                    for (int i = 1; i < ang.Length; i++)
                    {
                        float d = ang[i] - prev;
                        while (d > Math.PI) d -= 2 * (float)Math.PI;
                        while (d < -Math.PI) d += 2 * (float)Math.PI;
                        acc += d; prev = ang[i];
                    }
                    float sweep = acc;
                    if (Math.Abs(sweep) >= 0.35f && Math.Abs(sweep) <= 5.76f)
                    {
                        var pts = new List<Pt>();
                        for (int i = 0; i < 64; i++)
                        {
                            float a = start + sweep * i / 63f;
                            pts.Add(new Pt(c.X + (float)Math.Cos(a) * r, c.Y + (float)Math.Sin(a) * r));
                        }
                        AddCandidate(candidates, "Arc", false, pts, s, diag);
                    }
                }

                // Arrow: tail = start, tip = farthest point, symmetric barbs
                {
                    Pt tail = s[0]; int far = 0; float best = -1;
                    for (int i = 0; i < s.Count; i++) { float d = Geo.Dist(s[i], tail); if (d > best) { best = d; far = i; } }
                    if (best > 0.35f * diag && far > 6)
                    {
                        Pt tip = s[far];
                        Pt dir = (tail - tip).Normalized;
                        float head = Math.Min(best * 0.22f, 0.35f * diag);
                        float ang = 30f * (float)Math.PI / 180f;
                        Pt b1 = tip + Rotate(dir, ang) * head, b2 = tip + Rotate(dir, -ang) * head;
                        var arrow = new List<Pt> { tail, tip, b1, b2 };
                        float sc = ScoreSpecial(s, new List<List<Pt>> { new List<Pt> { tail, tip }, new List<Pt> { b1, tip, b2 } }, diag);
                        if (sc < AcceptScore)
                            candidates.Add(new RecognizedShape { Kind = "Arrow", Closed = false, Points = arrow, Score = sc });
                    }
                }
            }

            if (candidates.Count == 0) return null;
            var bestCand = candidates.OrderBy(c => c.Score).First();
            return bestCand.Score < AcceptScore ? bestCand : null;
        }

        static Pt Rotate(Pt p, float ang)
        {
            float c = (float)Math.Cos(ang), s = (float)Math.Sin(ang);
            return new Pt(p.X * c - p.Y * s, p.X * s + p.Y * c);
        }

        /// <summary>Rotate a corner list so it starts at the corner nearest the input's start, and follow its direction.</summary>
        static List<Pt> OrderLike(List<Pt> poly, List<Pt> input)
        {
            int n = poly.Count;
            if (Geo.SignedArea(input.Take(63).ToList()) * Geo.SignedArea(poly) < 0) poly = Enumerable.Reverse(poly).ToList();
            int best = 0; float bd = float.MaxValue;
            for (int i = 0; i < n; i++) { float d = Geo.Dist2(poly[i], input[0]); if (d < bd) { bd = d; best = i; } }
            var res = new List<Pt>();
            for (int i = 0; i < n; i++) res.Add(poly[(best + i) % n]);
            return res;
        }

        static void AddPolygonCandidate(List<RecognizedShape> list, string kind, bool closed, List<Pt> corners, List<Pt> s, float diag)
        {
            if (corners.Count < 2) return;
            var raw = new List<Pt>(corners);
            if (closed) raw.Add(corners[0]);
            var pts = Geo.Resample(raw, 64);
            AddCandidate(list, kind, closed, pts, s, diag, true);
        }

        static void AddCandidate(List<RecognizedShape> list, string kind, bool closed, List<Pt> pts, List<Pt> s, float diag, bool alreadyResampled = false)
        {
            if (pts.Count < 2) return;
            var poly = alreadyResampled ? pts : Geo.Resample(pts, 64);
            float score = Score(poly, s, closed, diag);
            list.Add(new RecognizedShape { Kind = kind, Closed = closed, Points = poly, Score = score });
        }

        /// <summary>Mean distance from the input samples to the candidate polyline, divided by the bounding diagonal.</summary>
        static float Score(List<Pt> poly, List<Pt> s, bool closed, float diag)
        {
            if (poly.Count < 2 || diag <= 0) return 1;
            double sum = 0;
            for (int i = 0; i < s.Count; i++)
            {
                float best = float.MaxValue;
                int segs = closed ? poly.Count : poly.Count - 1;
                for (int k = 0; k < segs; k++)
                {
                    Pt a = poly[k], b = poly[(k + 1) % poly.Count];
                    float d = Geo.PointSegmentDistance(s[i], a, b);
                    if (d < best) best = d;
                }
                sum += best;
            }
            return (float)(sum / s.Count) / diag;
        }

        static float ScoreSpecial(List<Pt> s, List<List<Pt>> polylines, float diag)
        {
            double sum = 0;
            for (int i = 0; i < s.Count; i++)
            {
                float best = float.MaxValue;
                foreach (var pl in polylines)
                    for (int k = 0; k < pl.Count - 1; k++)
                    {
                        float d = Geo.PointSegmentDistance(s[i], pl[k], pl[k + 1]);
                        if (d < best) best = d;
                    }
                sum += best;
            }
            return (float)(sum / s.Count) / diag;
        }

        static bool FitCircle(List<Pt> pts, out Pt center, out float radius)
        {
            center = new Pt(0, 0); radius = 0;
            double sx = 0, sy = 0, sxx = 0, syy = 0, sxy = 0, sz = 0, sxz = 0, syz = 0;
            int n = pts.Count; if (n < 3) return false;
            for (int i = 0; i < n; i++)
            {
                double x = pts[i].X, y = pts[i].Y, z = x * x + y * y;
                sx += x; sy += y; sxx += x * x; syy += y * y; sxy += x * y; sz += z; sxz += x * z; syz += y * z;
            }
            // Solve [sxx sxy sx; sxy syy sy; sx sy n] [D E F]^T = -[sxz syz sz]
            double[,] m = { { sxx, sxy, sx, -sxz }, { sxy, syy, sy, -syz }, { sx, sy, n, -sz } };
            double det = Det3(m);
            if (Math.Abs(det) < 1e-6) return false;
            double D = Det3(Replace(m, 0)) / det, E = Det3(Replace(m, 1)) / det, F = Det3(Replace(m, 2)) / det;
            double cx = -D / 2, cy = -E / 2;
            double r2 = cx * cx + cy * cy - F;
            if (r2 <= 0 || double.IsNaN(r2) || double.IsInfinity(r2)) return false;
            center = new Pt((float)cx, (float)cy); radius = (float)Math.Sqrt(r2);
            return true;
        }

        static double Det3(double[,] a)
        {
            return a[0, 0] * (a[1, 1] * a[2, 2] - a[1, 2] * a[2, 1])
                 - a[0, 1] * (a[1, 0] * a[2, 2] - a[1, 2] * a[2, 0])
                 + a[0, 2] * (a[1, 0] * a[2, 1] - a[1, 1] * a[2, 0]);
        }

        static double[,] Replace(double[,] m, int col)
        {
            var r = (double[,])m.Clone();
            for (int i = 0; i < 3; i++) r[i, col] = m[i, 3];
            return r;
        }
    }
}
