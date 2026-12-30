using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Linq;
using System.Windows.Forms;
using Folio.Core;
using Folio.UI;

namespace Folio
{
    // ===================================================================== Colour studio
    public class ColourStudioSheet : Sheet
    {
        Color current, mixB;
        float h, s, b;
        float mixT = 0.5f, travel = 0.5f;
        int dragSlider;

        static readonly RectangleF HueTrack = new RectangleF(100, 176, 190, 18);
        static readonly RectangleF SatTrack = new RectangleF(100, 220, 190, 18);
        static readonly RectangleF BriTrack = new RectangleF(100, 264, 190, 18);
        static readonly RectangleF MixTrack = new RectangleF(410, 292, 164, 18);
        static readonly RectangleF TravelTrack = new RectangleF(334, 434, 240, 18);

        public ColourStudioSheet(MainForm app) : base(app, "Estúdio de cor", 660, 664)
        {
            current = app.ActiveColour;
            ColorMath.ToHsb(current, out h, out s, out b);
            var pal = app.Palette();
            mixB = pal.Count > 7 ? pal[7] : (pal.Count > 0 ? pal[pal.Count - 1] : Color.FromArgb(0x35, 0x66, 0xB0));
        }

        Tool TargetTool { get { return App.ActiveColourTool; } }

        void SetCurrent(Color c)
        {
            ColorMath.ToHsb(c, out h, out s, out b);
            current = ColorMath.FromHsb(h, s, b);
            App.ActiveColour = current;
        }

        void SyncFromHsb()
        {
            current = ColorMath.FromHsb(h, s, b);
            App.ActiveColour = current;
        }

        protected override void PaintContent(Graphics g)
        {
            // ---------------- left: current colour
            Ui.DrawText(g, "Cor de " + Tools.Label(TargetTool), Ui.SmallBold, Theme.TextMuted, 24, 70);
            var well = new RectangleF(24, 94, 58, 58);
            Ui.FillRound(g, well, 14, current);
            Ui.StrokeRound(g, well, 14, Color.FromArgb(90, Theme.Text), 1.6f);
            Ui.DrawText(g, ColorMath.ToHex(current), Ui.H2, Theme.Text, 94, 100);
            Ui.DrawText(g, "H " + Math.Round(h) + "°  ·  S " + Math.Round(s * 100) + "%  ·  B " + Math.Round(b * 100) + "%", Ui.Small, Theme.TextMuted, 94, 128);

            DrawSlider(g, "sl-h", "Matiz", HueTrack, h / 360f, HueBar(HueTrack), false);
            DrawSlider(g, "sl-s", "Saturação", SatTrack, s, SolidTo(ColorMath.FromHsb(h, 1f, b), SatTrack), false);
            DrawSlider(g, "sl-b", "Brilho", BriTrack, b, BlackTo(ColorMath.FromHsb(h, s, 1f), BriTrack), false);

            // palette
            Ui.DrawText(g, "Paleta", Ui.SmallBold, Theme.TextMuted, 24, 304);
            var pal = App.Palette();
            for (int i = 0; i < pal.Count && i < 12; i++)
            {
                var r = new RectangleF(24 + (i % 9) * 31, 326 + (i / 9) * 32, 27, 27);
                string id = "cs-pal-" + i;
                if (Hov(id) || Prs(id)) Ui.FillRound(g, RectangleF.Inflate(r, 3, 3), 9, Theme.AccentSoft);
                using (var br = new SolidBrush(pal[i])) g.FillEllipse(br, r);
                bool cur = pal[i].ToArgb() == current.ToArgb();
                using (var pen = new Pen(cur ? Theme.Accent : Color.FromArgb(80, Theme.Text), cur ? 2.6f : 1.2f))
                    g.DrawEllipse(pen, cur ? r.X - 2.5f : r.X, cur ? r.Y - 2.5f : r.Y, cur ? r.Width + 5f : r.Width, cur ? r.Height + 5f : r.Height);
                var c = pal[i];
                AddHot(id, r, () => { SetCurrent(c); Sound.Tick(App.S.sound); Invalidate(); });
            }
            var addR = new RectangleF(24, 398, 172, 34);
            var resetR = new RectangleF(204, 398, 104, 34);
            bool canAdd = pal.Count < 12 && !pal.Any(c => c.ToArgb() == current.ToArgb());
            Ui.DrawButton(g, addR, "Adicionar à paleta", BtnStyle.Secondary, Hov("cs-add"), Prs("cs-add"), canAdd, "plus");
            if (canAdd) AddHot("cs-add", addR, AddToPalette);
            Ui.DrawButton(g, resetR, "Repor", BtnStyle.Ghost, Hov("cs-reset"), Prs("cs-reset"));
            AddHot("cs-reset", resetR, () => { App.S.palette = new Settings().palette; App.RefreshPalette(); Invalidate(); });
            Ui.DrawTextAligned(g, "Toca numa cor para a usar. Também podes usar o conta-gotas: Alt+clique na página ou a tecla I.", Ui.Caption, Theme.TextMuted, new RectangleF(24, 446, 286, 52), StringAlignment.Near, StringAlignment.Near, true, false);

            // separator
            using (var pen = new Pen(Theme.Border, 1f)) g.DrawLine(pen, 324, 68, 324, 590);

            // ---------------- right: mixer
            Ui.DrawText(g, "Misturar pigmentos", Ui.BodyBold, Theme.Text, 336, 70);
            var wa = new RectangleF(336, 100, 64, 64);
            var wr = new RectangleF(446, 100, 64, 64);
            var wb = new RectangleF(556, 100, 64, 64);
            Color mixRes = ColorMath.MixPigment(current, mixB, mixT);
            DrawWell(g, wa, current); DrawWell(g, wr, mixRes); DrawWell(g, wb, mixB);
            using (var pen = new Pen(Theme.BorderStrong, 1.6f))
            {
                g.DrawLine(pen, wa.Right + 8, 132, wr.X - 8, 132);
                g.DrawLine(pen, wr.Right + 8, 132, wb.X - 8, 132);
            }
            Ui.DrawTextAligned(g, "A", Ui.Caption, Theme.TextMuted, new RectangleF(wa.X, wa.Bottom + 3, wa.Width, 16), StringAlignment.Center, StringAlignment.Center);
            Ui.DrawTextAligned(g, "Mistura", Ui.Caption, Theme.TextMuted, new RectangleF(wr.X - 10, wr.Bottom + 3, wr.Width + 20, 16), StringAlignment.Center, StringAlignment.Center);
            Ui.DrawTextAligned(g, "B", Ui.Caption, Theme.TextMuted, new RectangleF(wb.X, wb.Bottom + 3, wb.Width, 16), StringAlignment.Center, StringAlignment.Center);
            Ui.DrawText(g, ColorMath.ToHex(mixRes), Ui.Caption, Theme.TextMuted, 404, 104);

            AddHot("cs-bcopy", wb, () => { mixB = current; Sound.Tick(App.S.sound); Invalidate(); });
            Ui.DrawText(g, "Pigmento B (toca nas cores ou em B para copiar A):", Ui.Caption, Theme.TextMuted, 336, 192);
            for (int i = 0; i < pal.Count && i < 12; i++)
            {
                var r = new RectangleF(336 + (i % 9) * 31, 212 + (i / 9) * 30, 25, 25);
                string id = "cs-pb-" + i;
                if (Hov(id) || Prs(id)) Ui.FillRound(g, RectangleF.Inflate(r, 3, 3), 8, Theme.AccentSoft);
                using (var br = new SolidBrush(pal[i])) g.FillEllipse(br, r);
                bool cur = pal[i].ToArgb() == mixB.ToArgb();
                using (var pen = new Pen(cur ? Theme.Accent : Color.FromArgb(70, Theme.Text), cur ? 2.4f : 1.1f))
                    g.DrawEllipse(pen, cur ? r.X - 2.2f : r.X, cur ? r.Y - 2.2f : r.Y, cur ? r.Width + 4.4f : r.Width, cur ? r.Height + 4.4f : r.Height);
                var c = pal[i];
                AddHot(id, r, () => { mixB = c; Sound.Tick(App.S.sound); Invalidate(); });
            }

            DrawSlider(g, "sl-mix", "Mistura", MixTrack, mixT, PigmentBar(MixTrack, current, mixB), true);
            float totalLen;
            ColorMath.TFromOklabTravel(current, mixB, 0f, out totalLen);
            float tT = ColorMath.TFromOklabTravel(current, mixB, travel * totalLen, out totalLen);
            Color travelRes = ColorMath.MixPigment(current, mixB, tT);

            var useMix = new RectangleF(336, 326, 300, 36);
            Ui.DrawButton(g, useMix, "Usar mistura", BtnStyle.Primary, Hov("cs-usemix"), Prs("cs-usemix"), true, "check");
            AddHot("cs-usemix", useMix, () => { SetCurrent(mixRes); App.RefreshPalette(); Invalidate(); });

            using (var pen = new Pen(Theme.Border, 1f)) g.DrawLine(pen, 336, 378, 636, 378);

            Ui.DrawText(g, "Percurso em OKLab", Ui.BodyBold, Theme.Text, 336, 390);
            Ui.DrawText(g, "Distribui os passos da mistura pela cor que percebemos.", Ui.Caption, Theme.TextMuted, 336, 412);
            DrawSlider(g, "sl-travel", null, TravelTrack, travel, PigmentBar(TravelTrack, current, mixB), true);
            var wr2 = new RectangleF(336, 462, 40, 40);
            DrawWell(g, wr2, travelRes);
            Ui.DrawText(g, ColorMath.ToHex(travelRes), Ui.SmallBold, Theme.Text, 386, 466);
            Ui.DrawText(g, "passo " + Math.Round(travel * 100) + "% do percurso", Ui.Caption, Theme.TextMuted, 386, 484);
            var useTravel = new RectangleF(336, 512, 300, 36);
            Ui.DrawButton(g, useTravel, "Usar cor do percurso", BtnStyle.Secondary, Hov("cs-usetravel"), Prs("cs-usetravel"), true, "check");
            AddHot("cs-usetravel", useTravel, () => { SetCurrent(travelRes); App.RefreshPalette(); Invalidate(); });

            Ui.DrawTextAligned(g, "Os pigmentos misturam como tinta (Kubelka–Munk): amarelo + azul dá verde. A aguarela e o marcador usam esta mistura.", Ui.Caption, Theme.TextMuted, new RectangleF(336, 558, 300, 46), StringAlignment.Near, StringAlignment.Near, true, false);

            // close button
            var doneR = new RectangleF(Width - 24 - 120, Height - 52, 120, 38);
            Ui.DrawButton(g, doneR, "Concluir", BtnStyle.Secondary, Hov("cs-done"), Prs("cs-done"));
            AddHot("cs-done", doneR, Close);
        }

        void AddToPalette()
        {
            var pal = App.Palette();
            if (pal.Count >= 12) return;
            if (pal.Any(c => c.ToArgb() == current.ToArgb())) return;
            pal.Add(current);
            App.SavePalette(pal);
            App.RefreshPalette();
            Sound.Pop(App.S.sound);
            Invalidate();
        }

        static void DrawWell(Graphics g, RectangleF r, Color c)
        {
            Ui.FillRound(g, r, 14, c);
            Ui.StrokeRound(g, r, 14, Color.FromArgb(90, Theme.Text), 1.6f);
        }

        static LinearGradientBrush HueBar(RectangleF r)
        {
            var b = new LinearGradientBrush(new RectangleF(r.X - 1, r.Y, r.Width + 2, r.Height), Color.Black, Color.Black, 0f);
            var blend = new ColorBlend(7)
            {
                Colors = new[] { Color.FromArgb(255, 0, 0), Color.FromArgb(255, 255, 0), Color.FromArgb(0, 255, 0), Color.FromArgb(0, 255, 255), Color.FromArgb(0, 0, 255), Color.FromArgb(255, 0, 255), Color.FromArgb(255, 0, 0) },
                Positions = new[] { 0f, 1f / 6f, 2f / 6f, 3f / 6f, 4f / 6f, 5f / 6f, 1f }
            };
            b.InterpolationColors = blend;
            return b;
        }

        static LinearGradientBrush SolidTo(Color c, RectangleF r)
        {
            Color grey = Color.FromArgb(c.R, c.G, c.B);
            float l = (0.2126f * c.R + 0.7152f * c.G + 0.0722f * c.B) / 255f;
            var g = ColorMath.Mix(c, Color.Black, 0f);
            // left = neutral grey of same brightness, right = saturated colour
            int v = (int)Math.Round(l * 255);
            return new LinearGradientBrush(new RectangleF(r.X - 1, r.Y, r.Width + 2, r.Height), Color.FromArgb(255, v, v, v), c, 0f);
        }

        static LinearGradientBrush BlackTo(Color c, RectangleF r)
        {
            return new LinearGradientBrush(new RectangleF(r.X - 1, r.Y, r.Width + 2, r.Height), Color.Black, c, 0f);
        }

        static LinearGradientBrush PigmentBar(RectangleF r, Color a, Color b)
        {
            var br = new LinearGradientBrush(new RectangleF(r.X - 1, r.Y, r.Width + 2, r.Height), Color.Black, Color.Black, 0f);
            var blend = new ColorBlend(9);
            var cols = new Color[9]; var pos = new float[9];
            for (int i = 0; i < 9; i++) { float t = i / 8f; cols[i] = ColorMath.MixPigment(a, b, t); pos[i] = t; }
            br.InterpolationColors = new ColorBlend { Colors = cols, Positions = pos };
            return br;
        }

        void DrawSlider(Graphics g, string id, string label, RectangleF track, float value, LinearGradientBrush bar, bool showPct)
        {
            if (label != null) Ui.DrawTextAligned(g, label, Ui.Small, Theme.Text, new RectangleF(24, track.Y - 4, 72, track.Height + 8), StringAlignment.Near, StringAlignment.Center);
            using (bar) Ui.FillRound(g, track, 9, Color.Gray);
            var old = g.Save();
            using (var gp = PageRenderer.RoundRect(track, 9)) g.SetClip(gp, CombineMode.Intersect);
            using (bar) g.FillRectangle(bar, track);
            g.Restore(old);
            using (var gp = PageRenderer.RoundRect(track, 9f))
            using (var pen = new Pen(Color.FromArgb(60, 0, 0, 0), 1f)) g.DrawPath(pen, gp);
            float kx = track.X + Geo.Clamp(value, 0f, 1f) * track.Width;
            float ky = track.Y + track.Height / 2f;
            using (var sh = new SolidBrush(Color.FromArgb(50, 0, 0, 0))) g.FillEllipse(sh, kx - 8.5f, ky - 6.5f, 19, 19);
            using (var b = new SolidBrush(Color.White)) g.FillEllipse(b, kx - 9, ky - 9, 18, 18);
            using (var pen = new Pen(Theme.Accent, 2.4f)) g.DrawEllipse(pen, kx - 9, ky - 9, 18, 18);
            if (showPct)
                Ui.DrawTextAligned(g, Math.Round(value * 100) + "%", Ui.SmallBold, Theme.Text, new RectangleF(track.Right + 6, track.Y - 4, 44, track.Height + 8), StringAlignment.Near, StringAlignment.Center);
        }

        // ------------------------------------------------------------ slider dragging
        protected override bool OnSheetMouseDown(MouseEventArgs e)
        {
            PointF p = e.Location;
            if (Near(p, HueTrack)) { dragSlider = 1; UpdateSlider(p.X); return true; }
            if (Near(p, SatTrack)) { dragSlider = 2; UpdateSlider(p.X); return true; }
            if (Near(p, BriTrack)) { dragSlider = 3; UpdateSlider(p.X); return true; }
            if (Near(p, MixTrack)) { dragSlider = 4; UpdateSlider(p.X); return true; }
            if (Near(p, TravelTrack)) { dragSlider = 5; UpdateSlider(p.X); return true; }
            return false;
        }

        static bool Near(PointF p, RectangleF track)
        {
            return p.X >= track.Left - 12 && p.X <= track.Right + 12 && p.Y >= track.Top - 12 && p.Y <= track.Bottom + 12;
        }

        protected override void OnSheetMouseMove(MouseEventArgs e, Hot hot)
        {
            if (dragSlider != 0) UpdateSlider(e.X);
        }

        protected override void OnSheetMouseUp(MouseEventArgs e)
        {
            dragSlider = 0;
        }

        void UpdateSlider(float x)
        {
            switch (dragSlider)
            {
                case 1: h = Geo.Clamp((x - HueTrack.X) / HueTrack.Width, 0f, 0.9999f) * 360f; SyncFromHsb(); break;
                case 2: s = Geo.Clamp((x - SatTrack.X) / SatTrack.Width, 0f, 1f); SyncFromHsb(); break;
                case 3: b = Geo.Clamp((x - BriTrack.X) / BriTrack.Width, 0f, 1f); SyncFromHsb(); break;
                case 4: mixT = Geo.Clamp((x - MixTrack.X) / MixTrack.Width, 0f, 1f); break;
                case 5: travel = Geo.Clamp((x - TravelTrack.X) / TravelTrack.Width, 0f, 1f); break;
            }
            Invalidate();
        }
    }

    public partial class MainForm
    {
        void OpenColourStudio()
        {
            using (var d = new ColourStudioSheet(this)) d.ShowDialog(this);
            if (!IsDisposed) Invalidate();
        }
    }
}
