using System;
using System.Drawing;
using System.Globalization;

namespace Folio.Core
{
    /// <summary>sRGB colour with components in 0..1.</summary>
    public struct Rgb
    {
        public float R, G, B;
        public Rgb(float r, float g, float b) { R = r; G = g; B = b; }
    }

    /// <summary>Pigment mixing (Kubelka-Munk shortcut), OKLab distance, HSB and helpers.</summary>
    public static class ColorMath
    {
        public static float Clamp01(float v) { return v < 0 ? 0 : (v > 1 ? 1 : v); }
        public static float Lerp(float a, float b, float t) { return a + (b - a) * t; }

        public static float SrgbToLinear(float c)
        {
            c = Clamp01(c);
            return c <= 0.04045f ? c / 12.92f : (float)Math.Pow((c + 0.055) / 1.055, 2.4);
        }

        public static float LinearToSrgb(float c)
        {
            c = Clamp01(c);
            return c <= 0.0031308f ? c * 12.92f : (float)(1.055 * Math.Pow(c, 1.0 / 2.4) - 0.055);
        }

        public static float ToKS(float R)
        {
            R = Math.Max(0.01f, Math.Min(0.99f, R));
            return (1 - R) * (1 - R) / (2 * R);
        }

        public static float ToR(float ks)
        {
            return 1 + ks - (float)Math.Sqrt(ks * ks + 2 * ks);
        }

        /// <summary>Kubelka-Munk mix in linear light. a,b are linear RGB.</summary>
        public static Rgb MixPigmentLinear(Rgb a, Rgb b, float t)
        {
            t = Clamp01(t);
            return new Rgb(
                ToR((1 - t) * ToKS(a.R) + t * ToKS(b.R)),
                ToR((1 - t) * ToKS(a.G) + t * ToKS(b.G)),
                ToR((1 - t) * ToKS(a.B) + t * ToKS(b.B)));
        }

        /// <summary>Kubelka-Munk pigment mix. Inputs and output are sRGB.</summary>
        public static Rgb MixPigment(Rgb a, Rgb b, float t)
        {
            Rgb la = new Rgb(SrgbToLinear(a.R), SrgbToLinear(a.G), SrgbToLinear(a.B));
            Rgb lb = new Rgb(SrgbToLinear(b.R), SrgbToLinear(b.G), SrgbToLinear(b.B));
            Rgb m = MixPigmentLinear(la, lb, t);
            return new Rgb(LinearToSrgb(m.R), LinearToSrgb(m.G), LinearToSrgb(m.B));
        }

        public static Color MixPigment(Color a, Color b, float t)
        {
            Rgb m = MixPigment(new Rgb(a.R / 255f, a.G / 255f, a.B / 255f), new Rgb(b.R / 255f, b.G / 255f, b.B / 255f), t);
            return ToColor(m, (int)Math.Round(a.A + (b.A - a.A) * Clamp01(t)));
        }

        public static Color ToColor(Rgb c, int alpha = 255)
        {
            return Color.FromArgb(Math.Max(0, Math.Min(255, alpha)),
                (int)Math.Round(Clamp01(c.R) * 255), (int)Math.Round(Clamp01(c.G) * 255), (int)Math.Round(Clamp01(c.B) * 255));
        }

        public static Rgb FromColor(Color c)
        {
            return new Rgb(c.R / 255f, c.G / 255f, c.B / 255f);
        }

        public static Color Hex(string hex)
        {
            if (string.IsNullOrEmpty(hex)) return Color.FromArgb(0x2B, 0x2B, 0x2E);
            string h = hex.Trim().TrimStart('#');
            if (h.Length == 3) h = new string(new[] { h[0], h[0], h[1], h[1], h[2], h[2] });
            if (h.Length < 6) return Color.FromArgb(0x2B, 0x2B, 0x2E);
            int r = int.Parse(h.Substring(0, 2), NumberStyles.HexNumber);
            int g = int.Parse(h.Substring(2, 2), NumberStyles.HexNumber);
            int b = int.Parse(h.Substring(4, 2), NumberStyles.HexNumber);
            return Color.FromArgb(255, r, g, b);
        }

        public static string ToHex(Color c)
        {
            return string.Format("#{0:X2}{1:X2}{2:X2}", c.R, c.G, c.B);
        }

        public static Color WithAlpha(Color c, int a) { return Color.FromArgb(Math.Max(0, Math.Min(255, a)), c.R, c.G, c.B); }

        public static Color Mix(Color a, Color b, float t)
        {
            t = Clamp01(t);
            return Color.FromArgb(
                (int)Math.Round(a.A + (b.A - a.A) * t),
                (int)Math.Round(a.R + (b.R - a.R) * t),
                (int)Math.Round(a.G + (b.G - a.G) * t),
                (int)Math.Round(a.B + (b.B - a.B) * t));
        }

        // ---- OKLab (perceptual distance) ----
        public static void ToOklab(Rgb srgb, out float L, out float a, out float b)
        {
            float r = SrgbToLinear(srgb.R), g = SrgbToLinear(srgb.G), bl = SrgbToLinear(srgb.B);
            float l = 0.4122214708f * r + 0.5363325363f * g + 0.0514459929f * bl;
            float m = 0.2119034982f * r + 0.6806995451f * g + 0.1073969566f * bl;
            float s = 0.0883024619f * r + 0.2817188376f * g + 0.6299787005f * bl;
            float l_ = Cbrt(l), m_ = Cbrt(m), s_ = Cbrt(s);
            L = 0.2104542553f * l_ + 0.7936177850f * m_ - 0.0040720468f * s_;
            a = 1.9779984951f * l_ - 2.4285922050f * m_ + 0.4505937099f * s_;
            b = 0.0259040371f * l_ + 0.7827717662f * m_ - 0.8086757660f * s_;
        }

        static float Cbrt(float x)
        {
            return x < 0 ? -(float)Math.Pow(-x, 1.0 / 3.0) : (float)Math.Pow(x, 1.0 / 3.0);
        }

        public static float OklabDistance(Rgb x, Rgb y)
        {
            float l1, a1, b1, l2, a2, b2;
            ToOklab(x, out l1, out a1, out b1);
            ToOklab(y, out l2, out a2, out b2);
            float dl = l1 - l2, da = a1 - a2, db = b1 - b2;
            return (float)Math.Sqrt(dl * dl + da * da + db * db);
        }

        public static float OklabDistance(Color x, Color y)
        {
            return OklabDistance(FromColor(x), FromColor(y));
        }

        /// <summary>Mix path sampled 64 times. Returns the t (0..1) reached after the given amount of OKLab travel.</summary>
        public static float TFromOklabTravel(Color a, Color b, float travel, out float totalLen)
        {
            const int N = 64;
            Rgb ra = FromColor(a), rb = FromColor(b);
            float[] cum = new float[N + 1];
            Rgb prev = MixPigment(ra, rb, 0f);
            cum[0] = 0;
            for (int i = 1; i <= N; i++)
            {
                Rgb cur = MixPigment(ra, rb, i / (float)N);
                cum[i] = cum[i - 1] + OklabDistance(prev, cur);
                prev = cur;
            }
            totalLen = cum[N];
            if (totalLen <= 1e-6f) return 0;
            if (travel <= 0) return 0;
            if (travel >= totalLen) return 1;
            for (int i = 1; i <= N; i++)
            {
                if (cum[i] >= travel)
                {
                    float seg = cum[i] - cum[i - 1];
                    float f = seg <= 1e-9f ? 0 : (travel - cum[i - 1]) / seg;
                    return (i - 1 + f) / N;
                }
            }
            return 1;
        }

        // ---- HSB ----
        public static Color FromHsb(float h, float s, float b)
        {
            h = ((h % 360f) + 360f) % 360f;
            s = Clamp01(s); b = Clamp01(b);
            float c = b * s;
            float x = c * (1 - Math.Abs((h / 60f) % 2 - 1));
            float m = b - c;
            float r = 0, g = 0, bl = 0;
            if (h < 60) { r = c; g = x; }
            else if (h < 120) { r = x; g = c; }
            else if (h < 180) { g = c; bl = x; }
            else if (h < 240) { g = x; bl = c; }
            else if (h < 300) { r = x; bl = c; }
            else { r = c; bl = x; }
            return Color.FromArgb(255, (int)Math.Round((r + m) * 255), (int)Math.Round((g + m) * 255), (int)Math.Round((bl + m) * 255));
        }

        public static void ToHsb(Color c, out float h, out float s, out float b)
        {
            float r = c.R / 255f, g = c.G / 255f, bl = c.B / 255f;
            float max = Math.Max(r, Math.Max(g, bl)), min = Math.Min(r, Math.Min(g, bl));
            float d = max - min;
            b = max;
            s = max <= 0 ? 0 : d / max;
            if (d <= 1e-6f) { h = 0; return; }
            if (max == r) h = 60f * (((g - bl) / d) % 6f);
            else if (max == g) h = 60f * (((bl - r) / d) + 2f);
            else h = 60f * (((r - g) / d) + 4f);
            if (h < 0) h += 360f;
        }

        public static float Luminance(Color c)
        {
            return 0.2126f * c.R + 0.7152f * c.G + 0.0722f * c.B;
        }

        public static Color ReadableOn(Color background)
        {
            return Luminance(background) > 150 ? Color.FromArgb(0x2B, 0x2B, 0x2E) : Color.White;
        }
    }
}
