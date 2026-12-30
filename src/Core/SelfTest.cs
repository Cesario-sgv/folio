using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Windows.Forms;
using Folio.Core;

namespace Folio
{
    /// <summary>Acceptance self-test (README §25) and storage/export sanity checks. Run with --selftest.</summary>
    public static class SelfTest
    {
        const int PW = PageRuntime.PW, PH = PageRuntime.PH;
        static readonly List<string> log = new List<string>();
        static int pass, fail;
        static LibraryData lib;

        static void Check(string name, bool ok, string detail = "")
        {
            if (ok) pass++; else fail++;
            log.Add((ok ? "[PASSOU] " : "[FALHOU] ") + name + (string.IsNullOrEmpty(detail) ? "" : "  —  " + detail));
        }

        static void Section(string title, Action body)
        {
            log.Add("");
            log.Add("== " + title + " ==");
            try { body(); }
            catch (Exception ex)
            {
                Check(title + ": execução sem exceções", false, ex.GetType().Name + ": " + ex.Message + " @ " + FirstFrame(ex));
            }
        }

        static string FirstFrame(Exception ex)
        {
            try { var t = ex.StackTrace ?? ""; return t.Split(new[] { '\n' }, StringSplitOptions.RemoveEmptyEntries).FirstOrDefault()?.Trim() ?? ""; }
            catch { return ""; }
        }

        public static int Run(string[] args)
        {
            log.Clear(); pass = 0; fail = 0;
            string tmpRoot = Path.Combine(Path.GetTempPath(), "FolioSelfTest-" + Guid.NewGuid().ToString("N").Substring(0, 8));
            string outPath = Path.Combine(Environment.CurrentDirectory, "folio-selftest.txt");
            try
            {
                Directory.CreateDirectory(tmpRoot);
                Storage.Init(tmpRoot);
                lib = new LibraryData();

                Section("Tinta, gestos e página (README §25)", BrushTests);
                Section("Diários, clips, modelos e recuperação", StorageTests);
                Section("Janela principal: dois dedos e gravação automática", MainFormChecks);
                Section("Exportação (PNG, PDF, PowerPoint)", ExportTests);
                Section("Descarregar e carregar diários (.folio)", TransferTests);
            }
            catch (Exception ex)
            {
                Check("Execução geral sem exceções", false, ex.GetType().Name + ": " + ex.Message + " @ " + FirstFrame(ex));
            }

            var sb = new StringBuilder();
            sb.AppendLine("Folio — autoteste de aceitação (README §25)");
            sb.AppendLine("Data: " + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + "   Pasta temporária: " + tmpRoot);
            sb.AppendLine("Resultado: " + pass + " passaram, " + fail + " falharam");
            foreach (var l in log) sb.AppendLine(l);
            try { File.WriteAllText(outPath, sb.ToString(), new UTF8Encoding(false)); }
            catch { }
            try { Console.WriteLine(sb.ToString()); } catch { }
            return fail == 0 && pass > 0 ? 0 : 1;
        }

        // ================================================================== helpers
        static string HashBytes(byte[] b)
        {
            ulong h = 14695981039346656037UL;
            for (int i = 0; i < b.Length; i++) { h ^= b[i]; h *= 1099511628211UL; }
            return h.ToString("X16") + ":" + b.Length;
        }

        static string HashBmp(Bitmap bmp) { return HashBytes(PageRuntime.ReadPremul(bmp)); }

        static bool AllTransparent(Bitmap bmp)
        {
            var b = PageRuntime.ReadPremul(bmp);
            for (int i = 3; i < b.Length; i += 40) if (b[i] != 0) return false;
            return true;
        }

        static byte AlphaAt(byte[] buf, int x, int y) { return buf[(y * PW + x) * 4 + 3]; }

        static int ColumnWidth(byte[] buf, int x, int yc, int half = 70, int threshold = 64)
        {
            int n = 0;
            for (int y = Math.Max(0, yc - half); y <= Math.Min(PH - 1, yc + half); y++) if (AlphaAt(buf, x, y) > threshold) n++;
            return n;
        }

        static float[] AlphasAlongRow(byte[] buf, int y, int x0, int x1)
        {
            var a = new float[Math.Max(0, x1 - x0 + 1)];
            for (int x = x0; x <= x1; x++) a[x - x0] = AlphaAt(buf, x, y);
            return a;
        }

        static float[] HighPass(float[] a, int window)
        {
            var r = new float[a.Length];
            for (int i = 0; i < a.Length; i++)
            {
                float sum = 0; int n = 0;
                for (int k = -window; k <= window; k++) { int j = i + k; if (j >= 0 && j < a.Length) { sum += a[j]; n++; } }
                r[i] = a[i] - sum / n;
            }
            return r;
        }

        static float Corr(float[] a, float[] b)
        {
            int n = Math.Min(a.Length, b.Length); if (n == 0) return 0;
            double ma = 0, mb = 0;
            for (int i = 0; i < n; i++) { ma += a[i]; mb += b[i]; }
            ma /= n; mb /= n;
            double sab = 0, saa = 0, sbb = 0;
            for (int i = 0; i < n; i++) { double da = a[i] - ma, db = b[i] - mb; sab += da * db; saa += da * da; sbb += db * db; }
            if (saa < 1e-9 || sbb < 1e-9) return 0;
            return (float)(sab / Math.Sqrt(saa * sbb));
        }

        static float Mean(float[] a, int from, int to)
        {
            from = Math.Max(0, from); to = Math.Min(a.Length - 1, to);
            if (to < from) return 0;
            float s = 0; for (int i = from; i <= to; i++) s += a[i];
            return s / (to - from + 1);
        }

        // ================================================================== brush + page tests
        static void BrushTests()
        {
            // ---- 1. two-finger gesture never leaves a stray mark (engine level)
            {
                var pg = Storage.CreatePage("blank"); var rt = new PageRuntime(pg);
                var eng = new StrokeEngine();
                eng.Begin(rt, Tool.Draw, Color.FromArgb(0x2B, 0x2B, 0x2E), new Pt(200, 200), 0, 0.55f);
                for (int i = 1; i <= 12; i++) eng.Move(new Pt(200 + i * 12, 200 + i * 5), i * 16, 0.55f);
                bool hadOverlay = !AllTransparent(rt.Overlay);
                eng.Cancel();
                bool clean = rt.History.Count == 0 && AllTransparent(rt.Art) && AllTransparent(rt.Overlay);
                Check("Dois dedos: um gesto cancelado nunca deixa marca", clean && hadOverlay, "histórico=" + rt.History.Count + ", pré-visualização antes=" + hadOverlay);
            }

            // ---- 2. Draw gets thicker with speed, without jumps
            {
                Color ink = Color.FromArgb(0x2B, 0x2B, 0x2E);
                float slowMean, fastMean; int rampMaxJump;
                var p1 = Storage.CreatePage("blank"); var slow = new PageRuntime(p1);
                var eng = new StrokeEngine();
                float t = 0;
                eng.Begin(slow, Tool.Draw, ink, new Pt(100, 200), t, 0.55f);
                for (int i = 1; i <= 150; i++) { t += 16; eng.Move(new Pt(100 + i * 2f, 200), t, 0.55f); }
                t += 16; eng.End(t);
                var bufS = PageRuntime.ReadPremul(slow.Art);
                float sSum = 0; int sN = 0;
                for (int x = 160; x <= 360; x += 2) { sSum += ColumnWidth(bufS, x, 200); sN++; }
                slowMean = sSum / Math.Max(1, sN);
                int slowMaxJump = 0, prev = -1;
                for (int x = 130; x <= 380; x += 3)
                {
                    int w = ColumnWidth(bufS, x, 200);
                    if (prev >= 0) slowMaxJump = Math.Max(slowMaxJump, Math.Abs(w - prev));
                    prev = w;
                }

                var p2 = Storage.CreatePage("blank"); var fast = new PageRuntime(p2);
                t = 0;
                eng.Begin(fast, Tool.Draw, ink, new Pt(100, 430), t, 0.55f);
                for (int i = 1; i <= 40; i++) { t += 16; eng.Move(new Pt(100 + i * 16f, 430), t, 0.55f); }
                t += 16; eng.End(t);
                var bufF = PageRuntime.ReadPremul(fast.Art);
                float fSum = 0; int fN = 0;
                for (int x = 300; x <= 700; x += 4) { fSum += ColumnWidth(bufF, x, 430); fN++; }
                fastMean = fSum / Math.Max(1, fN);
                Check("Caneta: traço rápido fica mais grosso do que traço lento", fastMean > slowMean * 1.35f && fastMean - slowMean > 2.5f,
                    "largura lenta=" + slowMean.ToString("0.0") + "px, rápida=" + fastMean.ToString("0.0") + "px");

                // speed ramp: no sudden jumps in width while the pace changes
                var p3 = Storage.CreatePage("blank"); var ramp = new PageRuntime(p3);
                t = 0; float x3 = 60;
                eng.Begin(ramp, Tool.Draw, ink, new Pt(x3, 300), t, 0.55f);
                for (int i = 1; i <= 70; i++)
                {
                    float dx = 1f + i * 0.28f;
                    for (float k = 0; k < dx; k += 1.5f) { t += 16; x3 += Math.Min(1.5f, dx - k); eng.Move(new Pt(x3, 300), t, 0.55f); }
                }
                t += 16; eng.End(t);
                var bufR = PageRuntime.ReadPremul(ramp.Art);
                rampMaxJump = 0; int prevW = -1;
                for (int x = 110; x <= (int)x3 - 30; x += 2)
                {
                    int w = ColumnWidth(bufR, x, 300);
                    if (prevW >= 0) rampMaxJump = Math.Max(rampMaxJump, Math.Abs(w - prevW));
                    prevW = w;
                }
                Check("Caneta: largura varia suavemente (sem saltos) ao acelerar", rampMaxJump <= 3 && slowMaxJump <= 2,
                    "maior salto entre colunas: rampa=" + rampMaxJump + "px, lento=" + slowMaxJump + "px");
            }

            // ---- 3. pencil grain stays still when drawn over twice
            {
                var pg = Storage.CreatePage("blank"); var rt = new PageRuntime(pg);
                var eng = new StrokeEngine();
                float t = 0; const float y = 300f;
                eng.Begin(rt, Tool.Sketch, Color.FromArgb(0x3A, 0x3A, 0x40), new Pt(150, y), t, 0.55f);
                for (int i = 1; i <= 100; i++) { t += 16; eng.Move(new Pt(150 + i * 5f, y), t, 0.55f); }
                t += 16; eng.End(t);
                var a1 = AlphasAlongRow(PageRuntime.ReadPremul(rt.Art), (int)y, 200, 600);
                t = 0;
                eng.Begin(rt, Tool.Sketch, Color.FromArgb(0x3A, 0x3A, 0x40), new Pt(150, y), t, 0.55f);
                for (int i = 1; i <= 100; i++) { t += 16; eng.Move(new Pt(150 + i * 5f, y), t, 0.55f); }
                t += 16; eng.End(t);
                var a2 = AlphasAlongRow(PageRuntime.ReadPremul(rt.Art), (int)y, 200, 600);
                var r1 = HighPass(a1, 5); var r2 = HighPass(a2, 5);
                // ignore the softer first/last 25 samples
                var s1 = r1.Skip(25).Take(150).ToArray(); var s2 = r2.Skip(25).Take(150).ToArray();
                float corr = Corr(s1, s2);
                float m1 = Mean(a1, 25, 180), m2 = Mean(a2, 25, 180);
                bool hasGrain = s1.Max() - s1.Min() > 4f;
                Check("Lápis: o grão do papel fica no mesmo sítio ao desenhar duas vezes por cima", corr > 0.8f && hasGrain && m2 >= m1 - 1f,
                    "correlação do grão=" + corr.ToString("0.00") + ", alfa médio 1.ª=" + m1.ToString("0.0") + " 2.ª=" + m2.ToString("0.0"));
            }

            // ---- 4. one watercolour stroke does not darken where it crosses itself
            {
                var pg = Storage.CreatePage("blank"); var rt = new PageRuntime(pg);
                Color col = ColorMath.Hex("#3566B0");
                var eng = new StrokeEngine();
                float t = 0;
                var pts = new List<Pt>();
                for (int x = 300; x <= 700; x += 8) pts.Add(new Pt(x, 400));
                for (int y = 392; y >= 330; y -= 8) pts.Add(new Pt(700, y));
                for (int x = 692; x >= 400; x -= 8) pts.Add(new Pt(x, 330));
                for (int y = 338; y <= 560; y += 8) pts.Add(new Pt(400, y));
                eng.Begin(rt, Tool.Colour, col, pts[0], t, 0.55f);
                for (int i = 1; i < pts.Count; i++) { t += 16; eng.Move(pts[i], t, 0.55f); }
                t += 16; eng.End(t);
                var buf = PageRuntime.ReadPremul(rt.Art);
                Color bg = PageRenderer.PageBackground(pg);

                Func<int, int, float[]> patch = (cx, cy) =>
                {
                    // returns {alphaMean, compositeLuminanceMean}
                    float sa = 0, sl = 0; int n = 0;
                    for (int y = cy - 4; y <= cy + 4; y++)
                        for (int x = cx - 4; x <= cx + 4; x++)
                        {
                            int o = (y * PW + x) * 4;
                            float a = buf[o + 3] / 255f;
                            float rr = buf[o + 2] + (1 - a) * bg.R, gg = buf[o + 1] + (1 - a) * bg.G, bb = buf[o] + (1 - a) * bg.B;
                            sa += a; sl += 0.2126f * rr + 0.7152f * gg + 0.0722f * bb; n++;
                        }
                    return new[] { sa / n * 255f, sl / n };
                };
                var cross = patch(400, 400);
                var h1 = patch(305, 400); var h2 = patch(335, 400);
                var v1 = patch(400, 500); var v2 = patch(400, 525);
                float singleA = (h1[0] + h2[0] + v1[0] + v2[0]) / 4f;
                float singleL = (h1[1] + h2[1] + v1[1] + v2[1]) / 4f;
                bool inked = cross[0] > 20f && singleA > 20f;
                Check("Aguarela: um único traço não escurece onde se cruza", inked && cross[0] <= singleA + 1.5f && cross[1] >= singleL - 1.5f,
                    "alfa no cruzamento=" + cross[0].ToString("0.0") + " vs traço simples=" + singleA.ToString("0.0") +
                    "; luminância=" + cross[1].ToString("0.0") + " vs " + singleL.ToString("0.0"));
            }

            // ---- 5. yellow + blue mix to green (pigment, Kubelka–Munk)
            {
                Color yel = ColorMath.Hex("#E5B93C"), blu = ColorMath.Hex("#3566B0");
                Color mix = ColorMath.MixPigment(yel, blu, 0.5f);
                bool green = mix.G > mix.R + 8 && mix.G > mix.B + 8;
                Check("Amarelo + azul misturam-se em verde", green, "resultado RGB=(" + mix.R + "," + mix.G + "," + mix.B + ")");

                // and the same through real watercolour strokes on paper
                var pg = Storage.CreatePage("blank"); var rt = new PageRuntime(pg);
                var eng = new StrokeEngine();
                float t = 0;
                eng.Begin(rt, Tool.Colour, yel, new Pt(200, 300), t, 0.55f);
                for (int i = 1; i <= 50; i++) { t += 16; eng.Move(new Pt(200 + i * 12f, 300), t, 0.55f); }
                t += 16; eng.End(t);
                t = 0;
                eng.Begin(rt, Tool.Colour, blu, new Pt(500, 220), t, 0.55f);
                for (int i = 1; i <= 30; i++) { t += 16; eng.Move(new Pt(500, 220 + i * 8f), t, 0.55f); }
                t += 16; eng.End(t);
                var buf = PageRuntime.ReadPremul(rt.Art);
                int o = (300 * PW + 500) * 4; float a = buf[o + 3] / 255f;
                Color bg = PageRenderer.PageBackground(pg);
                float rr = buf[o + 2] + (1 - a) * bg.R, gg = buf[o + 1] + (1 - a) * bg.G, bb = buf[o] + (1 - a) * bg.B;
                Check("Aguarela: amarelo por baixo de azul resulta em verde", a > 0.05f && gg > rr + 4 && gg > bb + 4,
                    "R=" + rr.ToString("0") + " G=" + gg.ToString("0") + " B=" + bb.ToString("0"));
            }

            // ---- 6. rewind 50 steps and replay gives an identical page
            {
                var pg = Storage.CreatePage("blank"); var rt = new PageRuntime(pg);
                var eng = new StrokeEngine();
                float t = 0;
                for (int i = 0; i < 50; i++)
                {
                    float x0 = 70 + (i % 10) * 92f, y0 = 70 + (i / 10) * 130f;
                    Color col = ColorMath.FromHsb((i * 37) % 360, 0.62f, 0.72f);
                    Tool tool = i % 3 == 0 ? Tool.Draw : (i % 3 == 1 ? Tool.Outline : Tool.Sketch);
                    eng.Begin(rt, tool, col, new Pt(x0, y0), t, 0.55f);
                    for (int k = 1; k <= 12; k++) { t += 16; eng.Move(new Pt(x0 + k * 6f, y0 + 16f + 10f * (float)Math.Sin(k * 0.6 + i)), t, 0.55f); }
                    t += 16; eng.End(t);
                }
                int strokes = rt.History.Count;
                rt.EnsureComposite();
                string artBefore = HashBmp(rt.Art), compBefore = HashBmp(rt.Composite);
                bool allUndone = true;
                for (int i = 0; i < 50; i++) if (!rt.Undo()) { allUndone = false; break; }
                rt.EnsureComposite();
                bool emptyAfterRewind = AllTransparent(rt.Art) && rt.HistIndex == 0;
                string compEmpty = HashBmp(rt.Composite);
                bool allRedone = true;
                for (int i = 0; i < 50; i++) if (!rt.Redo()) { allRedone = false; break; }
                rt.EnsureComposite();
                string artAfter = HashBmp(rt.Art), compAfter = HashBmp(rt.Composite);
                Check("Retroceder 50 passos e repetir dá uma página idêntica", strokes == 50 && allUndone && allRedone && emptyAfterRewind
                    && artBefore == artAfter && compBefore == compAfter,
                    "passos=" + strokes + ", arte igual=" + (artBefore == artAfter) + ", página composta igual=" + (compBefore == compAfter) + ", página em branco no início=" + (compEmpty != compBefore));
            }

            // ---- 8. background colour changes keep all drawings
            {
                var pg = Storage.CreatePage("blank"); var rt = new PageRuntime(pg);
                var eng = new StrokeEngine();
                float t = 0;
                eng.Begin(rt, Tool.Draw, Color.FromArgb(0xC8, 0x48, 0x3B), new Pt(120, 150), t, 0.55f);
                for (int i = 1; i <= 40; i++) { t += 16; eng.Move(new Pt(120 + i * 14, 150 + i * 6 + 20 * (float)Math.Sin(i * 0.3)), t, 0.55f); }
                t += 16; eng.End(t);
                eng.Begin(rt, Tool.Colour, ColorMath.Hex("#3566B0"), new Pt(200, 500), t, 0.55f);
                for (int i = 1; i <= 30; i++) { t += 16; eng.Move(new Pt(200 + i * 16, 500 - i * 3), t, 0.55f); }
                t += 16; eng.End(t);
                rt.EnsureComposite();
                string artBefore = HashBmp(rt.Art);
                Color bgBefore = rt.Composite.GetPixel(8, 8);
                int inkX = 180, inkY = 0; int bestA = 0; // find a fully inked pixel
                var buf = PageRuntime.ReadPremul(rt.Art);
                for (int y = 100; y < 260; y++) for (int x = 100; x < 320; x++)
                    {
                        int a0 = AlphaAt(buf, x, y);
                        if (a0 > bestA) { bestA = a0; inkX = x; inkY = y; }
                    }
                Color inkBefore = rt.Composite.GetPixel(inkX, Math.Max(1, inkY));

                pg.background = "#2B2A28";
                rt.MarkAllDirty(); rt.EnsureComposite();
                string artAfter = HashBmp(rt.Art);
                Color bgAfter = rt.Composite.GetPixel(8, 8);
                Color inkAfter = rt.Composite.GetPixel(inkX, Math.Max(1, inkY));
                bool bgChanged = Math.Abs(bgAfter.R - 0x2B) <= 22 && Math.Abs(bgAfter.G - 0x2A) <= 22 && Math.Abs(bgAfter.B - 0x28) <= 22;
                double inkDelta = Math.Abs(inkAfter.R - inkBefore.R) + Math.Abs(inkAfter.G - inkBefore.G) + Math.Abs(inkAfter.B - inkBefore.B);
                Check("Mudar a cor de fundo mantém todos os desenhos", artBefore == artAfter && bgChanged && bgAfter.ToArgb() != bgBefore.ToArgb() && bestA >= 245 && inkDelta < 24 && inkDelta >= 0,
                    "arte igual=" + (artBefore == artAfter) + ", fundo " + bgBefore.R + "," + bgBefore.G + "," + bgBefore.B + " → " + bgAfter.R + "," + bgAfter.G + "," + bgAfter.B + ", alfa da tinta=" + bestA + ", tinta Δ=" + inkDelta.ToString("0"));
            }

            // ---- 9. rough rectangle snaps, scribble stays a scribble
            {
                var rect = new List<Pt>();
                // slightly wobbly, hand-drawn rectangle with rounded-ish corners, starting bottom-left
                int nPer = 24;
                float x0 = 150, y0 = 160, x1 = 560, y1 = 420;
                var corners = new[] { new Pt(x0, y0), new Pt(x1, y0), new Pt(x1, y1), new Pt(x0, y1) };
                for (int s = 0; s < 4; s++)
                {
                    Pt a = corners[s], b = corners[(s + 1) % 4];
                    for (int i = 0; i < nPer; i++)
                    {
                        float u = i / (float)nPer;
                        float wob = 4.5f * (float)Math.Sin(u * Math.PI) * (float)Math.Sin(u * 13 + s * 1.7);
                        float dx = b.X - a.X, dy = b.Y - a.Y, len = (float)Math.Sqrt(dx * dx + dy * dy);
                        rect.Add(new Pt(a.X + dx * u - dy / len * wob, a.Y + dy * u + dx / len * wob));
                    }
                }
                rect.Add(rect[0]);
                var rec = Recognizer.Recognize(rect);
                bool rectOk = rec != null && rec.Kind == "Rect" && rec.Closed;
                Check("Um retângulo desenhado à mão endireita-se em retângulo", rectOk, rec == null ? "não reconhecido" : "forma=" + rec.Kind + ", erro=" + rec.Score.ToString("0.000"));

                var rnd = new Random(42);
                var scribble = new List<Pt>();
                float sx = 260, sy = 330;
                for (int i = 0; i < 110; i++)
                {
                    double ang = i * 0.41 + rnd.NextDouble() * 0.2;
                    sx += (float)(Math.Cos(ang) * 13 + rnd.NextDouble() * 4 - 2);
                    sy += (float)(Math.Sin(ang * 1.7) * 10 + rnd.NextDouble() * 4 - 2);
                    scribble.Add(new Pt(sx, sy));
                }
                var scrib = Recognizer.Recognize(scribble);
                Check("Um rabisco continua a ser um rabisco (não vira forma)", scrib == null, scrib == null ? "não reconhecido (livre)" : "reconhecido como " + scrib.Kind + " erro=" + scrib.Score.ToString("0.000"));

                // realistic smooth loop scribble as well
                var loop = new List<Pt>();
                for (int i = 0; i < 120; i++)
                {
                    double u = i / 119.0;
                    loop.Add(new Pt(512 + (float)(Math.Cos(u * 13.0) * (90 + 60 * Math.Sin(u * 7.0))), 384 + (float)(Math.Sin(u * 11.0) * (80 + 40 * Math.Cos(u * 5.0)))));
                }
                var scrib2 = Recognizer.Recognize(loop);
                Check("Um rabisco em laço continua livre", scrib2 == null, scrib2 == null ? "não reconhecido (livre)" : "reconhecido como " + scrib2.Kind + " erro=" + scrib2.Score.ToString("0.000"));
            }

            // ---- 10. a page looks the same in regular and compact layouts
            {
                var pg = Storage.CreatePage("grid");
                var rt = new PageRuntime(pg);
                var eng = new StrokeEngine(); float t = 0;
                eng.Begin(rt, Tool.Draw, Color.FromArgb(0x2B, 0x2B, 0x2E), new Pt(120, 140), t, 0.55f);
                for (int i = 1; i <= 40; i++) { t += 16; eng.Move(new Pt(120 + i * 16, 140 + 60 * (float)Math.Sin(i * 0.25)), t, 0.55f); }
                t += 16; eng.End(t);
                pg.objects.Add(new PageObject { type = "text", style = "Title", text = "A mesma página", x = 120, y = 80, w = 700, color = "#2B2B2E" });
                pg.objects.Add(new PageObject { type = "text", style = "Body", text = "O conteúdo vive na página (1024 × 768), não no ecrã.", x = 120, y = 620, w = 700, color = "#3A3A3E" });
                rt.EnsureComposite();
                var dims = new[] { new Size(1280, 760), new Size(900, 640) };
                Bitmap[] norm = new Bitmap[2];
                for (int k = 0; k < 2; k++)
                {
                    float W = dims[k].Width, H = dims[k].Height;
                    float top = 46f, bottomReserve = 86f;
                    float vw = W, vh = Math.Max(120f, H - top - bottomReserve);
                    float fit = Math.Max(0.2f, Math.Min((vw - 90f) / 1024f, (vh - 34f) / 768f));
                    float pw = 1024f * fit, ph = 768f * fit;
                    float px = W / 2f - pw / 2f, py = top + vh / 2f - ph / 2f;
                    using (var screen = new Bitmap((int)W, (int)H, PixelFormat.Format32bppPArgb))
                    {
                        using (var g = Graphics.FromImage(screen))
                        {
                            g.Clear(Color.FromArgb(0x30, 0x30, 0x36));
                            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                            g.DrawImage(rt.Composite, new RectangleF(px, py, pw, ph));
                        }
                        // crop the page area and normalise to 128×96 for comparison at equal scale
                        norm[k] = new Bitmap(128, 96, PixelFormat.Format32bppPArgb);
                        using (var g = Graphics.FromImage(norm[k]))
                        {
                            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                            using (var crop = screen.Clone(new Rectangle((int)Math.Round(px), (int)Math.Round(py), (int)Math.Round(pw), (int)Math.Round(ph)), PixelFormat.Format32bppPArgb))
                                g.DrawImage(crop, new Rectangle(0, 0, 128, 96));
                        }
                    }
                }
                double diff = 0; int nd = 0;
                for (int y = 0; y < 96; y++) for (int x = 0; x < 128; x++)
                    {
                        Color a = norm[0].GetPixel(x, y), b = norm[1].GetPixel(x, y);
                        diff += Math.Abs(a.R - b.R) + Math.Abs(a.G - b.G) + Math.Abs(a.B - b.B); nd += 3;
                    }
                double mad = diff / nd;
                norm[0].Dispose(); norm[1].Dispose();
                Check("A mesma página parece igual em ecrãs grandes e compactos", mad < 4.0, "diferença média=" + mad.ToString("0.00") + "/255");
            }
        }

        // ================================================================== storage tests
        static void StorageTests()
        {
            // ---- Welcome journal
            Welcome.Create(lib);
            var wj = lib.journals.FirstOrDefault(j => j.name == "Bem-vindo ao Folio");
            bool wjOk = wj != null && wj.pages.Count >= 3;
            if (wj != null)
                foreach (var pg in wj.pages) { Storage.EnsureRuntime(wj, pg); wjOk &= pg.rt != null && !AllTransparent(pg.rt.Art); }
            Check("Diário de boas-vindas criado com 3 páginas desenhadas", wjOk, wj == null ? "sem diário" : wj.pages.Count + " páginas");
            if (wj == null) return;
            wj.pages[0].rt.EnsureComposite();
            string wArt = HashBmp(wj.pages[0].rt.Art), wComp = HashBmp(wj.pages[0].rt.Composite);
            int wHist = wj.pages[0].rt.History.Count;

            // ---- duplicate journal keeps content (vector + raster)
            var copy = Storage.DuplicateJournal(lib, wj);
            bool dupOk = copy.pages.Count == wj.pages.Count && copy.id != wj.id;
            for (int i = 0; i < copy.pages.Count && dupOk; i++)
            {
                dupOk &= copy.pages[i].id != wj.pages[i].id && copy.pages[i].rt != null && HashBmp(copy.pages[i].rt.Art) == HashBmp(wj.pages[i].rt.Art);
                dupOk &= copy.pages[i].objects.Count == wj.pages[i].objects.Count;
            }
            Check("Duplicar diário copia todas as páginas, tinta e objetos", dupOk, copy.pages.Count + " páginas na cópia");

            // ---- custom template
            string tplId;
            using (var bmp = new Bitmap(PW, PH, PixelFormat.Format32bppPArgb))
            {
                using (var g = Graphics.FromImage(bmp))
                {
                    g.Clear(Color.FromArgb(0xFB, 0xF9, 0xF4));
                    using (var pen = new Pen(Color.FromArgb(0xC8, 0x48, 0x3B), 3f)) for (int y = 96; y < PH; y += 48) g.DrawLine(pen, 64, y, PW - 64, y);
                    using (var pen = new Pen(Color.FromArgb(0x35, 0x66, 0xB0), 2.5f)) g.DrawRectangle(pen, 64, 48, PW - 128, PH - 96);
                }
                tplId = Storage.SaveCustomTemplate(bmp);
            }
            PageRenderer.ClearTemplateCache();
            var tplBmp = PageRenderer.GetTemplateBitmap("custom:" + tplId);
            bool tplOk = tplBmp != null && File.Exists(Storage.CustomTemplateFile(tplId));
            Check("Modelo personalizado guardado e recarregado", tplOk, "id=" + tplId);
            // built-in templates available
            bool builtins = true;
            foreach (var id in Templates.BuiltIn) if (id != "blank") PageRenderer.ClearTemplateCache();
            var gb = PageRenderer.GetTemplateBitmap("grid"); var gd = PageRenderer.GetTemplateBitmap("dots"); var gr = PageRenderer.GetTemplateBitmap("ruled");
            builtins = gb != null && gd != null && gr != null;
            Check("Modelos integrados (quadrícula, pontos, pautado) desenham-se", builtins);

            // ---- clips
            ClipItem clip;
            using (var bmp = new Bitmap(140, 90, PixelFormat.Format32bppPArgb))
            {
                using (var g = Graphics.FromImage(bmp))
                {
                    g.Clear(Color.FromArgb(0xE8, 0x88, 0x3A));
                    using (var b = new SolidBrush(Color.FromArgb(0x2F, 0x8F, 0x8B))) g.FillEllipse(b, 20, 15, 60, 60);
                    using (var pen = new Pen(Color.White, 4f)) g.DrawLine(pen, 10, 80, 130, 10);
                }
                clip = Storage.SaveClip(bmp, "Clip de teste");
                string h0 = HashBmp(bmp);
                lib.clips.Add(clip);
                using (var back = Storage.LoadClip(clip))
                {
                    bool clipOk = back != null && back.Width == 140 && back.Height == 90 && HashBmp(back) == h0 && File.Exists(Storage.ClipFile(clip.file));
                    Check("Clip guardado no disco e lido de volta idêntico", clipOk);
                }
            }

            // ---- delete + restore (Recently Deleted)
            var dj = Storage.CreateJournal(lib, "Diário a eliminar", "plum");
            var dp = Storage.CreatePage("ruled"); dj.pages.Add(dp);
            var drt = new PageRuntime(dp);
            var eng = new StrokeEngine(); float t = 0;
            eng.Begin(drt, Tool.Draw, Color.FromArgb(0x2B, 0x2B, 0x2E), new Pt(150, 200), t, 0.55f);
            for (int i = 1; i <= 25; i++) { t += 16; eng.Move(new Pt(150 + i * 14, 200 + 30 * (float)Math.Sin(i * 0.4)), t, 0.55f); }
            t += 16; eng.End(t);
            string dHash = HashBmp(drt.Art);
            Storage.DeleteJournal(lib, dj);
            bool gone = !lib.journals.Contains(dj) && !Directory.Exists(Storage.JournalDir(dj.id));
            var del = Storage.LoadDeletedList().FirstOrDefault(x => x.journal != null && x.journal.id == dj.id);
            bool listed = del != null;
            bool restored = listed && Storage.RestoreJournal(lib, del);
            var rj = lib.journals.FirstOrDefault(x => x.id == dj.id);
            bool backOk = restored && rj != null && !rj.pages.Any(pg => pg.id != dp.id) && rj.pages.Count == 1 && rj.pages[0].rt != null && HashBmp(rj.pages[0].rt.Art) == dHash;
            Check("Eliminar diário move-o para «Eliminados recentemente» e restaurar devolve tudo", gone && listed && backOk,
                "removido=" + gone + ", listado=" + listed + ", restaurado=" + restored + ", conteúdo igual=" + (rj != null && rj.pages.Count == 1 && rj.pages[0].rt != null && HashBmp(rj.pages[0].rt.Art) == dHash));

            // ---- save library + reload: simulates a force quit (everything already saved survives)
            Storage.SaveLibrary(lib);
            var lib2 = Storage.Load();
            var wj2 = lib2.journals.FirstOrDefault(j => j.id == wj.id);
            bool reloadOk = lib2.journals.Count == lib.journals.Count && lib2.clips.Count == lib.clips.Count && wj2 != null;
            bool artSame = false, compSame = false; int hist2 = -1;
            if (wj2 != null && wj2.pages.Count > 0)
            {
                Storage.EnsureRuntime(wj2, wj2.pages[0]);
                var rt2 = wj2.pages[0].rt;
                artSame = HashBmp(rt2.Art) == wArt; hist2 = rt2.History.Count;
                rt2.EnsureComposite();
                compSame = HashBmp(rt2.Composite) == wComp;
            }
            Check("Reinício forçado: tudo o que já foi gravado (≤ 0,5 s antes) sobrevive", reloadOk && artSame && wHist == hist2,
                "diários=" + lib2.journals.Count + "/" + lib.journals.Count + ", arte igual=" + artSame + ", histórico=" + hist2 + "/" + wHist);
            Check("Reinício forçado: página recomposta fica idêntica", compSame);

            var copy2 = lib2.journals.FirstOrDefault(j => j.id == copy.id);
            bool copyReload = copy2 != null && copy2.pages.Count == copy.pages.Count;
            if (copy2 != null)
                foreach (var pg in copy2.pages) { Storage.EnsureRuntime(copy2, pg); if (pg.rt == null || AllTransparent(pg.rt.Art)) copyReload = false; }
            Check("Cópia do diário continua completa depois de recarregar do disco", copyReload);
        }

        // ================================================================== MainForm integration
        static void MainFormChecks()
        {
            using (var f = new MainForm())
            {
                f.S.sound = false;
                var j = Storage.CreateJournal(f.lib, "Diário de teste de gestos", "ocean");
                var pg = Storage.CreatePage("blank");
                j.pages.Add(pg);
                f.OpenCanvas(j, pg, false);
                f.tool = Tool.Draw;
                f.S.toolColors["Draw"] = "#2B2B2E";

                var flags = BindingFlags.Instance | BindingFlags.NonPublic;
                var onDown = typeof(MainForm).GetMethod("OnMouseDown", flags);
                var onMove = typeof(MainForm).GetMethod("OnMouseMove", flags);
                var onUp = typeof(MainForm).GetMethod("OnMouseUp", flags);
                var strokeF = typeof(MainForm).GetField("strokeActive", flags);
                var multiF = typeof(MainForm).GetField("touchMulti", flags);
                var blockF = typeof(MainForm).GetField("touchBlock", flags);

                // one finger: put down and draw a bit
                onDown.Invoke(f, new object[] { new MouseEventArgs(MouseButtons.Left, 1, 640, 400, 0) });
                bool started = strokeF != null && (bool)strokeF.GetValue(f);
                for (int i = 1; i <= 4 && started; i++)
                    onMove.Invoke(f, new object[] { new MouseEventArgs(MouseButtons.Left, 0, 640 + i * 8, 400 + i * 3, 0) });
                // second finger lands -> gesture mode (what WM_TOUCH does) -> stroke must vanish
                multiF.SetValue(f, true); blockF.SetValue(f, true);
                f.CancelStrokeForGesture();
                for (int i = 5; i <= 9; i++)
                    onMove.Invoke(f, new object[] { new MouseEventArgs(MouseButtons.Left, 0, 640 + i * 8, 400 + i * 3, 0) });
                onUp.Invoke(f, new object[] { new MouseEventArgs(MouseButtons.Left, 1, 640 + 9 * 8, 400 + 9 * 3, 0) });
                bool clean = started && !(bool)strokeF.GetValue(f) && AllTransparent(pg.rt.Art) && AllTransparent(pg.rt.Overlay) && pg.rt.History.Count == 0;
                Check("Dois dedos (na janela real): o segundo dedo cancela o traço e não fica nenhuma marca", clean,
                    "traço iniciou=" + started + ", histórico=" + pg.rt.History.Count + ", tinta vazia=" + AllTransparent(pg.rt.Art));
                multiF.SetValue(f, false); blockF.SetValue(f, false);

                // after the gesture, a normal mouse stroke still works
                onDown.Invoke(f, new object[] { new MouseEventArgs(MouseButtons.Left, 1, 640, 400, 0) });
                for (int i = 1; i <= 6; i++) onMove.Invoke(f, new object[] { new MouseEventArgs(MouseButtons.Left, 0, 640 + i * 9, 400 + i * 2, 0) });
                onUp.Invoke(f, new object[] { new MouseEventArgs(MouseButtons.Left, 1, 640 + 54, 400 + 12, 0) });
                bool drewAfter = !AllTransparent(pg.rt.Art) && pg.rt.History.Count == 1;
                Check("Depois do gesto, desenhar com um dedo/rato volta a funcionar", drewAfter, "histórico=" + pg.rt.History.Count);

                // autosave debounce: <= 0.5 s after a change
                var dueF = typeof(MainForm).GetField("saveDueAt", flags);
                f.MarkPageDirty(pg);
                float due = (float)dueF.GetValue(f) - f.NowSec;
                Check("Guardar é automático: alterações ficam em disco em ≤ 1 s (0,5 s)", due > 0.05f && due <= 0.6f, "prazo=" + due.ToString("0.00") + " s");
                f.SaveNow();
                bool saved = File.Exists(Path.Combine(Storage.PageDir(j, pg), "tiles", "tile_0_0.bin")) && File.Exists(Path.Combine(Storage.PageDir(j, pg), "ink.bin"));
                Check("Guardar agora escreve a página e o histórico no disco", saved);
                // leaving the canvas writes the page as well and returns to the grid (came from grid)
                var pg2 = Storage.CreatePage("dots"); j.pages.Add(pg2);
                f.OpenCanvas(j, pg2, true);
                f.LeaveCanvas();
                string pg2File = Path.Combine(Storage.PageDir(j, pg2), "page.json");
                bool leftOk = f.view == ViewKind.Grid && File.Exists(pg2File);
                Check("Sair da página guarda-a e volta à grelha", leftOk, "vista=" + f.view + ", página gravada=" + File.Exists(pg2File));
            }
        }

        // ================================================================== export tests
        static void ExportTests()
        {
            string dir = Path.Combine(Storage.Root, "exports");
            Directory.CreateDirectory(dir);
            var pg = Storage.CreatePage("dots");
            var rt = new PageRuntime(pg);
            var eng = new StrokeEngine(); float t = 0;
            eng.Begin(rt, Tool.Draw, Color.FromArgb(0xC8, 0x48, 0x3B), new Pt(120, 200), t, 0.55f);
            for (int i = 1; i <= 30; i++) { t += 16; eng.Move(new Pt(120 + i * 18, 200 + 50 * (float)Math.Sin(i * 0.3)), t, 0.55f); }
            t += 16; eng.End(t);
            pg.objects.Add(new PageObject { type = "text", style = "Title", text = "Exportação", x = 120, y = 80, w = 700, color = "#2B2B2E" });
            rt.EnsureComposite();

            string png = Path.Combine(dir, "pagina.png");
            Export.ExportPng(rt, png, true);
            bool pngOk = false, pngBg = false, pngAlpha = false;
            if (File.Exists(png))
            {
                using (var b = new Bitmap(png))
                {
                    pngOk = b.Width == PW && b.Height == PH;
                    Color corner = b.GetPixel(6, 6);
                    pngBg = corner.A == 255;
                }
            }
            Check("Exportar PNG: ficheiro 1024 × 768 com fundo", pngOk && pngBg && new FileInfo(png).Length > 5000, new FileInfo(png).Length + " bytes");

            string png2 = Path.Combine(dir, "pagina-sem-fundo.png");
            Export.ExportPng(rt, png2, false);
            if (File.Exists(png2)) using (var b = new Bitmap(png2)) pngAlpha = b.GetPixel(6, 6).A == 0;
            Check("Exportar PNG sem fundo: transparente", pngAlpha);

            string pdf = Path.Combine(dir, "pagina.pdf");
            Export.ExportPdf(new List<PageRuntime> { rt }, pdf, true);
            string pdfTxt = File.Exists(pdf) ? Encoding.GetEncoding("ISO-8859-1").GetString(File.ReadAllBytes(pdf)) : "";
            Check("Exportar PDF: cabeçalho %PDF, páginas e fim %%EOF", pdfTxt.StartsWith("%PDF-") && pdfTxt.Contains("/Type /Page") && pdfTxt.Contains("%%EOF") && pdfTxt.Length > 4000,
                File.Exists(pdf) ? new FileInfo(pdf).Length + " bytes" : "sem ficheiro");
            string pdfNoBg = Path.Combine(dir, "pagina-sem-fundo.pdf");
            Export.ExportPdf(new List<PageRuntime> { rt }, pdfNoBg, false);
            Check("Exportar PDF sem fundo", File.Exists(pdfNoBg) && new FileInfo(pdfNoBg).Length > 2000);

            string pptx = Path.Combine(dir, "pagina.pptx");
            Export.ExportPptx(new List<PageRuntime> { rt }, pptx, true);
            bool pptxOk = false; string entries = "";
            if (File.Exists(pptx))
            {
                try
                {
                    using (var zip = ZipFile.OpenRead(pptx))
                    {
                        entries = string.Join(",", zip.Entries.Select(e => e.FullName));
                        pptxOk = zip.Entries.Any(e => e.FullName == "[Content_Types].xml") && zip.Entries.Any(e => e.FullName == "ppt/presentation.xml")
                            && zip.Entries.Any(e => e.FullName == "ppt/slides/slide1.xml") && zip.Entries.Any(e => e.FullName.StartsWith("ppt/media/"));
                    }
                }
                catch (Exception ex) { entries = ex.Message; }
            }
            Check("Exportar PowerPoint: .pptx válido com diapositivo e imagem", pptxOk && new FileInfo(pptx).Length > 8000, (File.Exists(pptx) ? new FileInfo(pptx).Length + " bytes; " : "") + (pptxOk ? "estrutura OOXML ok" : entries));

            // multi-page PDF + PPTX
            var pg2 = Storage.CreatePage("blank"); var rt2 = new PageRuntime(pg2);
            pg2.objects.Add(new PageObject { type = "text", style = "Body", text = "Segunda página", x = 100, y = 100, w = 500, color = "#2B2B2E" });
            rt2.EnsureComposite();
            string pdf2 = Path.Combine(dir, "diario.pdf");
            Export.ExportPdf(new List<PageRuntime> { rt, rt2 }, pdf2, true);
            string ptxt = File.Exists(pdf2) ? Encoding.GetEncoding("ISO-8859-1").GetString(File.ReadAllBytes(pdf2)) : "";
            int pageCount = 0, idx = 0; while ((idx = ptxt.IndexOf("/Type /Page\n", idx, StringComparison.Ordinal)) >= 0) { pageCount++; idx += 5; }
            int pageCount2 = 0; idx = 0; while ((idx = ptxt.IndexOf("/Type /Page ", idx, StringComparison.Ordinal)) >= 0) { pageCount2++; idx += 5; }
            Check("Exportar PDF com várias páginas", pageCount + pageCount2 >= 2 && ptxt.Contains("%%EOF"), "páginas detetadas=" + (pageCount + pageCount2));

            string pptx2 = Path.Combine(dir, "diario.pptx");
            Export.ExportPptx(new List<PageRuntime> { rt, rt2 }, pptx2, true);
            int slides = 0;
            try { using (var zip = ZipFile.OpenRead(pptx2)) slides = zip.Entries.Count(e => e.FullName.StartsWith("ppt/slides/slide") && e.FullName.EndsWith(".xml")); } catch { }
            Check("Exportar PowerPoint com várias páginas", slides == 2, "diapositivos=" + slides);
        }

        // ================================================================== download / upload (.folio)
        static void TransferTests()
        {
            string dir = Path.Combine(Storage.Root, "transfer");
            Directory.CreateDirectory(dir);
            var wj = lib.journals.FirstOrDefault(j => j.name == "Bem-vindo ao Folio");
            if (wj == null) { Check("Diário de boas-vindas disponível para transferência", false); return; }
            wj.pages[0].rt.EnsureComposite();
            string beforeArt = HashBmp(wj.pages[0].rt.Art);
            int beforePages = wj.pages.Count, beforeObjects = wj.pages.Sum(p => p.objects != null ? p.objects.Count : 0);

            string file = Path.Combine(dir, "bem-vindo.folio");
            JournalTransfer.ExportJournal(wj, file);
            bool zipOk = false; int pgEntries = 0;
            if (File.Exists(file))
            {
                try
                {
                    using (var zip = ZipFile.OpenRead(file))
                    {
                        zipOk = zip.Entries.Any(e => e.FullName == "folio-transfer.json") && zip.Entries.Any(e => e.FullName == "journal.json");
                        pgEntries = zip.Entries.Count(e => e.FullName.StartsWith("Pages/"));
                    }
                }
                catch { }
            }
            Check("Descarregar diário: ficheiro .folio (ZIP) com manifesto, journal.json e páginas", zipOk && pgEntries >= 3 && new FileInfo(file).Length > 1000,
                (File.Exists(file) ? new FileInfo(file).Length + " bytes; " : "") + "entradas de páginas=" + pgEntries);

            int beforeCount = lib.journals.Count;
            Journal imp = null;
            string err = "";
            try { imp = JournalTransfer.ImportJournal(lib, file); }
            catch (Exception ex) { err = ex.GetType().Name + ": " + ex.Message; }
            bool impStruct = imp != null && lib.journals.Count == beforeCount + 1 && imp.pages.Count == beforePages
                && imp.pages.Sum(p => p.objects != null ? p.objects.Count : 0) == beforeObjects
                && imp.id != wj.id && imp.name != wj.name && !imp.pages.Any(p => wj.pages.Any(o => o.id == p.id));
            Check("Carregar diário: novo diário com o mesmo número de páginas e objetos e nome único", impStruct, imp == null ? err : "nome=" + imp.name + ", páginas=" + imp.pages.Count);

            bool inkOk = false;
            if (imp != null && imp.pages.Count > 0)
            {
                var p0 = imp.pages[0];
                Storage.EnsureRuntime(imp, p0);
                p0.rt.EnsureComposite();
                inkOk = p0.rt != null && HashBmp(p0.rt.Art) == beforeArt;
            }
            Check("Carregar diário: tinta da primeira página preservada", inkOk);

            string bad = Path.Combine(dir, "mau.folio");
            File.WriteAllText(bad, "isto não é um diário");
            bool rejected = false;
            try { JournalTransfer.ImportJournal(lib, bad); }
            catch (InvalidDataException) { rejected = true; }
            catch (Exception) { rejected = true; }
            Check("Carregar ficheiro inválido é recusado sem estragar a biblioteca", rejected && lib.journals.Count == beforeCount + 1);
        }
    }
}
