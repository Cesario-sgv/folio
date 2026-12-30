using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;

namespace Folio.Core
{
    /// <summary>Builds the sample journal shown on first launch.</summary>
    public static class Welcome
    {
        public static void Create(LibraryData lib)
        {
            if (lib == null) return;
            if (lib.journals.Any(j => j != null && j.name == "Bem-vindo ao Folio")) return;
            Journal j = Storage.CreateJournal(lib, "Bem-vindo ao Folio", "terracotta");
            j.defaultTemplate = "dots";

            // ---------------------------------------------------------- page 1: ink
            var p1 = Storage.CreatePage("dots");
            var rt1 = new PageRuntime(p1);
            Ink(rt1, Tool.Draw, ColorMath.Hex("#2B2B2E"), 0.62f, new[]
            {
                new[] { 128f, 354f, 170f, 316f, 220f, 304f, 276f, 324f, 318f, 366f, 360f, 354f, 420f, 306f, 492f, 302f, 552f, 334f, 600f, 316f, 650f, 280f }
            });
            Ink(rt1, Tool.Draw, ColorMath.Hex("#2B2B2E"), 0.62f, new[]
            {
                new[] { 160f, 404f, 214f, 376f, 280f, 386f, 338f, 410f, 404f, 384f, 470f, 372f, 540f, 394f, 610f, 372f, 660f, 384f }
            });
            Ink(rt1, Tool.Colour, ColorMath.Hex("#C8483B"), 0.6f, new[]
            {
                Line(150f, 470f, 530f, 445f, 14), Line(560f, 452f, 280f, 486f, 10)
            });
            Ink(rt1, Tool.Colour, ColorMath.Hex("#E5B93C"), 0.6f, new[]
            {
                Line(470f, 470f, 760f, 430f, 12)
            });
            Ink(rt1, Tool.Colour, ColorMath.Hex("#3566B0"), 0.6f, new[]
            {
                Line(700f, 455f, 500f, 440f, 10)
            });
            Ink(rt1, Tool.Sketch, ColorMath.Hex("#5B5B60"), 0.5f, new[]
            {
                Line(620f, 560f, 820f, 520f, 12), Line(820f, 524f, 640f, 586f, 12), Line(650f, 590f, 840f, 566f, 12)
            });
            Ink(rt1, Tool.Outline, ColorMath.Hex("#2F8F8B"), 0.7f, new[]
            {
                Line(160f, 580f, 220f, 545f, 8), Line(220f, 548f, 300f, 570f, 8), Line(300f, 566f, 360f, 548f, 8), Line(360f, 552f, 420f, 584f, 8)
            });
            p1.objects.Add(Text("Title", "Bem-vindo ao Folio", 150f, 96f, 700f, "#2B2B2E"));
            p1.objects.Add(Text("Body", "Este é o teu diário de exemplo. Desenha com o rato ou o dedo: a caneta engrossa com a velocidade, o lápis tem grão de papel e a aguarela mistura pigmentos como tinta de verdade.", 150f, 168f, 700f, "#3A3A3E"));
            p1.objects.Add(Text("Body", "Usa a barra na base para mudar de ferramenta, a roda do rato para ampliar e Ctrl+Z para desfazer. Tudo fica guardado automaticamente.", 150f, 650f, 700f, "#6E6E74"));
            rt1.EnsureComposite();
            Storage.SavePage(j, p1);

            // ---------------------------------------------------------- page 2: shapes
            var p2 = Storage.CreatePage("grid");
            var rt2 = new PageRuntime(p2);
            p2.objects.Add(Text("Title", "Formas, fotos e destaques", 96f, 66f, 760f, "#2B2B2E"));
            p2.objects.Add(Shape("Rect", "#2B2B2E", 4f, true, 120f, 190f, 300f, 190f, 300f, 360f, 120f, 360f));
            var circ = new List<Pt>();
            for (int i = 0; i < 40; i++) { double a = i / 40.0 * Math.PI * 2; circ.Add(new Pt(560f + 88f * (float)Math.Cos(a), 276f + 88f * (float)Math.Sin(a))); }
            var cobj = Shape("Circle", "#3566B0", 4f, true, 0, 0); cobj.SetPoints(circ); p2.objects.Add(cobj);
            p2.objects.Add(Shape("Triangle", "#C8483B", 4f, true, 760f, 350f, 850f, 190f, 930f, 350f));
            p2.objects.Add(Shape("Arrow", "#2B2B2E", 5f, false, 130f, 470f, 230f, 430f, 340f, 450f, 430f, 410f));
            Ink(rt2, Tool.Draw, ColorMath.Hex("#7A4E86"), 0.6f, new[]
            {
                new[] { 470f, 430f, 520f, 400f, 580f, 420f, 640f, 390f, 700f, 430f, 760f, 410f, 830f, 450f }
            });
            Ink(rt2, Tool.Colour, ColorMath.Hex("#7FA36B"), 0.6f, new[]
            {
                Line(500f, 540f, 860f, 500f, 16), Line(840f, 520f, 560f, 560f, 12)
            });
            Ink(rt2, Tool.Draw, ColorMath.Hex("#E8883A"), 0.65f, new[]
            {
                Line(150f, 600f, 390f, 570f, 10), Line(160f, 610f, 400f, 596f, 10)
            });
            p2.objects.Add(Text("Bullet", "Diagrama reconhece formas: retângulo, círculo, triângulo e seta\nPreencher enche áreas fechadas com a cor da ferramenta\nRecortar levanta um laço para moveres, guardares em Clips ou duplicares", 130f, 640f, 760f, "#3A3A3E"));
            rt2.EnsureComposite();
            Storage.SavePage(j, p2);

            // ---------------------------------------------------------- page 3: checklist
            var p3 = Storage.CreatePage("ruled");
            var rt3 = new PageRuntime(p3);
            p3.objects.Add(Text("Title", "Lista de coisas para experimentar", 110f, 84f, 800f, "#2B2B2E"));
            p3.objects.Add(Text("Body", "Toca numa caixa na página para a marcares como concluída. Shift+toque num texto muda-lhe o estilo (Título → Corpo → Lista → Caixa).", 110f, 150f, 780f, "#6E6E74"));
            var cb = Text("Checkbox", "Desenhar um traço rápido com a Caneta\nMisturar amarelo com azul na Aguarela\nRecortar um desenho e guardá-lo em Clips\nExportar esta página em PDF ou PowerPoint\nEntrar em Apresentação com F11", 128f, 250f, 760f, "#2B2B2E");
            p3.objects.Add(cb);
            Ink(rt3, Tool.Sketch, ColorMath.Hex("#3A3A3E"), 0.5f, new[]
            {
                Line(740f, 520f, 800f, 500f, 10), Line(800f, 504f, 760f, 548f, 10)
            });
            rt3.EnsureComposite();
            Storage.SavePage(j, p3);

            j.pages.Add(p1); j.pages.Add(p2); j.pages.Add(p3);
            Storage.TouchJournal(j);
            Storage.WriteJournalMetadata(j);
        }

        static PageObject Text(string style, string text, float x, float y, float w, string color)
        {
            return new PageObject { type = "text", style = style, text = text, x = x, y = y, w = w, color = color };
        }

        static PageObject Shape(string shape, string color, float width, bool closed, params float[] pts)
        {
            var o = new PageObject { type = "shape", shape = shape, color = color, width = width, closed = closed };
            var list = new List<float>();
            for (int i = 0; i + 1 < pts.Length; i += 2) { list.Add(pts[i]); list.Add(pts[i + 1]); }
            o.pts = list.ToArray();
            return o;
        }

        static Pt[] Line(float x0, float y0, float x1, float y1, int n)
        {
            var a = new Pt[n + 1];
            for (int i = 0; i <= n; i++)
            {
                float t = i / (float)n;
                float wob = (float)Math.Sin(t * Math.PI) * 6f * (float)Math.Sin(t * 9f + x0 * 0.01f);
                a[i] = new Pt(x0 + (x1 - x0) * t, y0 + (y1 - y0) * t + wob);
            }
            return a;
        }

        static void Ink(PageRuntime rt, Tool tool, Color col, float pressure, params object[] items)
        {
            var strokes = new List<List<Pt>>();
            Collect(items, strokes);
            float t = 100f;
            foreach (var p in strokes)
            {
                if (p.Count < 2) continue;
                t += 80f;
                var eng = new StrokeEngine();
                eng.Begin(rt, tool, col, p[0], t, pressure);
                for (int i = 1; i < p.Count; i++)
                {
                    t += 22f;
                    eng.Move(p[i], t, pressure);
                }
                t += 16f;
                eng.End(t);
            }
        }

        static void Collect(object item, List<List<Pt>> strokes)
        {
            if (item == null) return;
            if (item is Pt[]) { var a = (Pt[])item; if (a.Length >= 2) strokes.Add(new List<Pt>(a)); return; }
            if (item is float[])
            {
                var f = (float[])item; var l = new List<Pt>();
                for (int i = 0; i + 1 < f.Length; i += 2) l.Add(new Pt(f[i], f[i + 1]));
                if (l.Count >= 2) strokes.Add(l);
                return;
            }
            var en = item as System.Collections.IEnumerable;
            if (en != null) foreach (var sub in en) Collect(sub, strokes);
        }
    }
}
