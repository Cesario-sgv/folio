using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Windows.Forms;
using Folio.Core;
using Folio.UI;

namespace Folio
{
    // ===================================================================== Templates
    public class TemplatesSheet : Sheet
    {
        readonly Journal j;
        readonly List<string> ids = new List<string>();
        string selected;
        float scroll, maxScroll;
        const float CardW = 150f, CardH = 112f, GapX = 18f, GapY = 30f, TopY = 112f, PadX = 73f;
        const int Cols = 4;
        int rows;

        public TemplatesSheet(MainForm app, Journal j) : base(app, "Modelos de página", 800, 600)
        {
            this.j = j;
            selected = j != null ? j.defaultTemplate : "blank";
            Reload();
        }

        void Reload()
        {
            ids.Clear();
            ids.AddRange(Templates.BuiltIn);
            try
            {
                string dir = Path.Combine(Storage.Root, "CustomTemplates");
                if (Directory.Exists(dir))
                    foreach (var f in Directory.GetFiles(dir, "*.png").OrderBy(x => x))
                        ids.Add("custom:" + Path.GetFileNameWithoutExtension(f));
            }
            catch { }
            if (!ids.Contains(selected)) selected = "blank";
            rows = (int)Math.Ceiling(ids.Count / (double)Cols);
            float content = TopY + rows * (CardH + GapY) - GapY + 16;
            maxScroll = Math.Max(0f, content - (Height - 74));
            scroll = Math.Max(0f, Math.Min(maxScroll, scroll));
        }

        static string CustomLabel(string id, int customIndex)
        {
            return "Personalizado " + (customIndex + 1);
        }

        RectangleF CardRect(int i)
        {
            int r = i / Cols, c = i % Cols;
            return new RectangleF(PadX + c * (CardW + GapX), TopY + r * (CardH + GapY) - scroll, CardW, CardH);
        }

        protected override void PaintContent(Graphics g)
        {
            Ui.DrawText(g, "Toca num modelo e escolhe «Usar nas novas páginas» ou «Nova página».", Ui.Small, Theme.TextMuted, 24, 68);
            Ui.DrawText(g, "Predefinido: " + Templates.Label(j != null ? j.defaultTemplate : "blank"), Ui.SmallBold, Theme.Accent, 24, 86);

            var st = g.Save();
            g.SetClip(new RectangleF(0, TopY - 8, Width, Height - TopY - 60));
            int customIdx = 0;
            for (int i = 0; i < ids.Count; i++)
            {
                string id = ids[i];
                bool isCustom = id.StartsWith("custom:");
                string label = isCustom ? CustomLabel(id, customIdx++) : Templates.Label(id);
                var r = CardRect(i);
                if (r.Bottom < TopY - 12 || r.Top > Height - 56) continue;
                bool sel = id == selected;
                bool hov = Hov("tpl-" + i) || Hov("tpl-x-" + i);
                if (sel || hov) Ui.Shadow(g, r, 6, sel ? 12 : 8, sel ? 44 : 26, 4f);
                var oldClip = g.Save();
                using (var gp = PageRenderer.RoundRect(r, 6)) g.SetClip(gp, CombineMode.Intersect);
                using (var b = new SolidBrush(Color.FromArgb(0xFB, 0xF9, 0xF4))) g.FillRectangle(b, r);
                if (id != "blank")
                {
                    var tb = PageRenderer.GetTemplateBitmap(id);
                    if (tb != null)
                    {
                        g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                        g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                        g.DrawImage(tb, r);
                    }
                }
                g.Restore(oldClip);
                if (sel)
                {
                    using (var gp = PageRenderer.RoundRect(RectangleF.Inflate(r, 2f, 2f), 8f))
                    using (var pen = new Pen(Theme.Accent, 3f)) g.DrawPath(pen, gp);
                }
                else
                {
                    using (var gp = PageRenderer.RoundRect(r, 6f))
                    using (var pen = new Pen(hov ? Theme.Accent : Color.FromArgb(60, 0, 0, 0), hov ? 1.8f : 1f)) g.DrawPath(pen, gp);
                }
                if (sel)
                {
                    using (var b = new SolidBrush(Theme.Accent)) g.FillEllipse(b, r.Right - 13, r.Y - 7, 22, 22);
                    Ui.Icon(g, "check", new RectangleF(r.Right - 9, r.Y - 3, 14, 14), Color.White, 2.6f);
                }
                Ui.DrawTextAligned(g, label, Ui.SmallBold, sel ? Theme.Accent : Theme.Text, new RectangleF(r.X - 12, r.Bottom + 5, r.Width + 24, 20), StringAlignment.Center, StringAlignment.Center);
                if (isCustom)
                {
                    var xr = new RectangleF(r.X - 8, r.Y - 8, 26, 26);
                    bool xh = Hov("tpl-x-" + i) || Prs("tpl-x-" + i);
                    using (var b = new SolidBrush(xh ? Theme.Destructive : Color.FromArgb(215, 60, 58, 56))) g.FillEllipse(b, xr);
                    Ui.Icon(g, "trash", new RectangleF(xr.X + 5, xr.Y + 5, 12, 12), Color.White, 1.7f);
                    // deletion handled by id (order may change after reload)
                    string delId = id;
                    AddHot("tpl-x-" + i, xr, () => DeleteCustom(delId));
                }
                int idx = i;
                AddHot("tpl-" + i, r, () => { selected = ids[idx]; Invalidate(); });
            }
            g.Restore(st);
            if (maxScroll > 0.5f)
            {
                float viewH = Height - TopY - 60;
                float barH = viewH * viewH / (viewH + maxScroll);
                float barY = TopY - 8 + (viewH - barH) * (scroll / maxScroll);
                Ui.FillRound(g, new RectangleF(Width - 9, barY, 4, barH), 2, Color.FromArgb(90, Theme.TextMuted));
            }

            // bottom bar
            float by = Height - 58;
            var createR = new RectangleF(24, by, 262, 38);
            bool canCreate = App.journal == j && App.page != null && App.page.rt != null;
            Ui.DrawButton(g, createR, "Criar modelo com o papel atual", BtnStyle.Secondary, Hov("tpl-create"), Prs("tpl-create"), canCreate, "plus");
            if (canCreate) AddHot("tpl-create", createR, CreateCustom);
            var newR = new RectangleF(Width - 24 - 190 - 12 - 200, by, 200, 38);
            var useR = new RectangleF(Width - 24 - 200, by, 200, 38);
            Ui.DrawButton(g, newR, "Nova página com modelo", BtnStyle.Secondary, Hov("tpl-new"), Prs("tpl-new"), true, "template");
            Ui.DrawButton(g, useR, "Usar nas novas páginas", BtnStyle.Primary, Hov("tpl-use"), Prs("tpl-use"), true, "check");
            AddHot("tpl-new", newR, NewPage);
            AddHot("tpl-use", useR, UseForJournal);
        }

        protected override void OnSheetWheel(MouseEventArgs e)
        {
            if (maxScroll <= 0) return;
            scroll = Math.Max(0, Math.Min(maxScroll, scroll - e.Delta * 0.45f));
            Invalidate();
        }

        void UseForJournal()
        {
            if (j == null) return;
            if (selected.StartsWith("custom:") && PageRenderer.GetTemplateBitmap(selected) == null) { selected = "blank"; Invalidate(); return; }
            j.defaultTemplate = selected;
            Storage.TouchJournal(j);
            App.SaveNow();
            Sound.Pop(App.S.sound);
            App.ShowToast("Modelo das novas páginas: " + Templates.Label(selected));
            Close();
        }

        void NewPage()
        {
            if (j == null) return;
            if (selected.StartsWith("custom:") && PageRenderer.GetTemplateBitmap(selected) == null) selected = "blank";
            var p = Storage.CreatePage(selected);
            j.pages.Add(p);
            Storage.TouchJournal(j);
            App.EnsureRuntimeFor(j, p);
            App.MarkPageDirty(p);
            App.SaveNow();
            Sound.Pop(App.S.sound);
            Close();
            App.OpenCanvas(j, p, false);
            App.ShowToast("Nova página com modelo " + Templates.Label(selected));
        }

        void CreateCustom()
        {
            if (App.page == null || App.journal != j) return;
            var pg = App.page;
            string id;
            using (var bmp = new Bitmap(PageRuntime.PW, PageRuntime.PH, PixelFormat.Format32bppPArgb))
            {
                using (var g = Graphics.FromImage(bmp))
                {
                    g.Clear(PageRenderer.PageBackground(pg));
                    var tb = PageRenderer.GetTemplateBitmap(pg.template);
                    if (tb != null)
                    {
                        g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                        g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                        g.DrawImage(tb, new Rectangle(0, 0, PageRuntime.PW, PageRuntime.PH));
                    }
                    PageRenderer.DrawGrain(g, 0.9f);
                }
                id = Storage.SaveCustomTemplate(bmp);
            }
            selected = "custom:" + id;
            Reload();
            scroll = maxScroll;
            App.ShowToast("Modelo personalizado criado com o aspeto desta página");
            Sound.Pop(App.S.sound);
            Invalidate();
        }

        void DeleteCustom(string id)
        {
            if (!id.StartsWith("custom:")) return;
            if (id == j.defaultTemplate)
            {
                using (var c = new ConfirmSheet(App, "Eliminar modelo", "Este modelo é o predefinido deste diário. Eliminar na mesma?", "Eliminar", true))
                {
                    c.ShowDialog(App);
                    if (!c.Ok) return;
                }
                j.defaultTemplate = "blank";
            }
            try { File.Delete(Storage.CustomTemplateFile(id.Substring(7))); } catch { }
            PageRenderer.ClearTemplateCache();
            if (selected == id) selected = "blank";
            Reload();
            App.ShowToast("Modelo eliminado", 1.4f);
            Invalidate();
        }
    }

    // ===================================================================== Clips
    public class ClipsSheet : Sheet
    {
        float scroll, maxScroll; int rows;
        const float CardW = 200f, CardH = 150f, GapX = 20f, GapY = 22f, TopY = 104f, PadX = 40f;
        const int Cols = 3;

        public ClipsSheet(MainForm app) : base(app, "Clips guardados", 720, 560) { ComputeScroll(); }

        void ComputeScroll()
        {
            int n = App.lib.clips.Count;
            rows = (int)Math.Ceiling(n / (double)Cols);
            float content = TopY + rows * (CardH + GapY + 22f) - GapY;
            maxScroll = Math.Max(0f, content - (Height - 70));
            scroll = Math.Max(0f, Math.Min(maxScroll, scroll));
        }

        RectangleF CardRect(int i)
        {
            int r = i / Cols, c = i % Cols;
            return new RectangleF(PadX + c * (CardW + GapX), TopY + r * (CardH + GapY + 22f) - scroll, CardW, CardH);
        }

        protected override void PaintContent(Graphics g)
        {
            var clips = App.lib.clips;
            bool inCanvas = App.view == ViewKind.Canvas && App.page != null;
            Ui.DrawText(g, inCanvas ? "Toca num clip para o colocares na página atual." : "Abre uma página (diário → página) para poderes colar um clip.", Ui.Small, Theme.TextMuted, 24, 66);
            if (clips.Count == 0)
            {
                Ui.Icon(g, "clip", new RectangleF(Width / 2f - 22, 170, 44, 44), ColorMath.WithAlpha(Theme.TextMuted, 120), 1.8f);
                Ui.DrawTextAligned(g, "Ainda não há clips guardados.", Ui.BodyBold, Theme.Text, new RectangleF(0, 226, Width, 24), StringAlignment.Center, StringAlignment.Center);
                Ui.DrawTextAligned(g, "Usa a ferramenta Recortar numa página, desenha um laço à volta do que queres e escolhe «Guardar clip».", Ui.Small, Theme.TextMuted, new RectangleF(60, 256, Width - 120, 44), StringAlignment.Center, StringAlignment.Near, true, false);
                return;
            }
            var st = g.Save();
            g.SetClip(new RectangleF(0, TopY - 10, Width, Height - TopY - 48));
            for (int i = 0; i < clips.Count; i++)
            {
                var c = clips[i];
                var r = CardRect(i);
                if (r.Bottom < TopY - 10 || r.Top > Height - 44) continue;
                bool hov = Hov("clip-" + i) && !Hov("clip-x-" + i);
                if (hov) Ui.Shadow(g, r, 8, 12, 40, 5f);
                // checker-like neutral stage
                var old = g.Save();
                using (var gp = PageRenderer.RoundRect(r, 8)) g.SetClip(gp, CombineMode.Intersect);
                using (var b = new SolidBrush(Theme.Dark ? Color.FromArgb(0x2C, 0x2B, 0x29) : Color.FromArgb(0xE7, 0xE3, 0xDB))) g.FillRectangle(b, r);
                try
                {
                    using (var bmp = Storage.LoadClip(c))
                    {
                        if (bmp != null)
                        {
                            float sc = Math.Min((r.Width - 16) / bmp.Width, (r.Height - 16) / bmp.Height);
                            float w = bmp.Width * sc, h = bmp.Height * sc;
                            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                            g.DrawImage(bmp, new RectangleF(r.X + (r.Width - w) / 2f, r.Y + (r.Height - h) / 2f, w, h));
                        }
                        else Ui.DrawTextAligned(g, "Clip indisponível", Ui.Caption, Theme.TextMuted, r, StringAlignment.Center, StringAlignment.Center);
                    }
                }
                catch { }
                g.Restore(old);
                using (var gp = PageRenderer.RoundRect(r, 8f))
                using (var pen = new Pen(hov ? Theme.Accent : Theme.Border, hov ? 2.2f : 1f)) g.DrawPath(pen, gp);
                Ui.DrawText(g, Ui.Truncate(c.name, 28), Ui.SmallBold, Theme.Text, r.X + 2, r.Bottom + 5);

                var xr = new RectangleF(r.Right - 30, r.Y + 6, 24, 24);
                bool xh = Hov("clip-x-" + i) || Prs("clip-x-" + i);
                using (var b = new SolidBrush(xh ? Theme.Destructive : Color.FromArgb(200, 50, 48, 46))) g.FillEllipse(b, xr);
                Ui.Icon(g, "trash", new RectangleF(xr.X + 5.5f, xr.Y + 5.5f, 13, 13), Color.White, 1.7f);
                var clip = c;
                AddHot("clip-" + i, r, () => InsertClip(clip));
                AddHot("clip-x-" + i, xr, () => DeleteClip(clip));
            }
            g.Restore(st);
            if (maxScroll > 0.5f)
            {
                float viewH = Height - TopY - 48;
                float barH = viewH * viewH / (viewH + maxScroll);
                float barY = TopY - 10 + (viewH - barH) * (scroll / maxScroll);
                Ui.FillRound(g, new RectangleF(Width - 9, barY, 4, barH), 2, Color.FromArgb(90, Theme.TextMuted));
            }
        }

        protected override void OnSheetWheel(MouseEventArgs e)
        {
            if (maxScroll <= 0) return;
            scroll = Math.Max(0, Math.Min(maxScroll, scroll - e.Delta * 0.45f));
            Invalidate();
        }

        void InsertClip(ClipItem c)
        {
            if (App.view != ViewKind.Canvas || App.page == null || App.page.rt == null)
            {
                App.ShowToast("Abre primeiro uma página para colares o clip");
                return;
            }
            var bmp = Storage.LoadClip(c);
            if (bmp == null) { App.ShowToast("Não foi possível abrir esse clip"); return; }
            if (App.floating != null) App.FloatCommit();
            float maxW = PageRuntime.PW * 0.55f, maxH = PageRuntime.PH * 0.55f;
            float sc = Math.Min(Math.Min(maxW / bmp.Width, maxH / bmp.Height), 3f);
            float w = bmp.Width * sc, h = bmp.Height * sc;
            App.floating = new FloatingItem { isClip = true, bmp = bmp, rect = new RectangleF((PageRuntime.PW - w) / 2f, (PageRuntime.PH - h) / 2f, w, h), rotation = 0f };
            App.tool = Tool.Cut;
            App.selectedObjectId = null;
            Close();
            Sound.Pop(App.S.sound);
            App.ShowToast("Clip colado — move, redimensiona ou guarda", 2.2f);
            App.Invalidate();
        }

        void DeleteClip(ClipItem c)
        {
            using (var d = new ConfirmSheet(App, "Eliminar clip", "Eliminar «" + c.name + "» dos clips guardados?", "Eliminar", true))
            {
                d.ShowDialog(App);
                if (!d.Ok) return;
            }
            try { File.Delete(Storage.ClipFile(c.file)); } catch { }
            App.lib.clips.Remove(c);
            App.SaveNow();
            ComputeScroll();
            App.ShowToast("Clip eliminado", 1.4f);
            Invalidate();
        }
    }

    // ===================================================================== Page background
    public class PageBackgroundSheet : Sheet
    {
        static readonly string[][] Colours =
        {
            new[] { "#FBF9F4", "Marfim" }, new[] { "#FFFFFF", "Branco" }, new[] { "#F6EEDF", "Creme" }, new[] { "#F3EFE7", "Areia" },
            new[] { "#EEF2F3", "Névoa" }, new[] { "#F5E9E4", "Pêssego" }, new[] { "#E8EFE9", "Menta" }, new[] { "#2B2A28", "Grafite" },
        };

        public PageBackgroundSheet(MainForm app) : base(app, "Cor de fundo da página", 520, 300) { }

        protected override void PaintContent(Graphics g)
        {
            var pg = App.page;
            string cur = pg != null ? (pg.background ?? "").ToUpperInvariant() : "";
            Ui.DrawText(g, "A tinta e os objetos mantêm-se; só o papel muda.", Ui.Small, Theme.TextMuted, 26, 66);
            for (int i = 0; i < Colours.Length; i++)
            {
                int r = i / 4, c = i % 4;
                var cr = new RectangleF(28 + c * 118, 104 + r * 84, 104, 56);
                string hex = Colours[i][0];
                bool sel = string.Equals(cur, hex, StringComparison.OrdinalIgnoreCase);
                bool hov = Hov("bg-" + i);
                Ui.Shadow(g, cr, 8, hov ? 8 : 4, hov ? 36 : 20, 3f);
                var old = g.Save();
                using (var gp = PageRenderer.RoundRect(cr, 8)) g.SetClip(gp, CombineMode.Intersect);
                using (var b = new SolidBrush(ColorMath.Hex(hex))) g.FillRectangle(b, cr);
                PageRenderer.DrawGrain(g, 0.35f);
                g.Restore(old);
                using (var gp = PageRenderer.RoundRect(cr, 8f))
                using (var pen = new Pen(sel || hov ? Theme.Accent : Theme.Border, sel ? 2.6f : (hov ? 2f : 1f))) g.DrawPath(pen, gp);
                Ui.DrawTextAligned(g, Colours[i][1], Ui.Caption, sel ? Theme.Accent : Theme.TextMuted, new RectangleF(cr.X, cr.Bottom + 3, cr.Width, 16), StringAlignment.Center, StringAlignment.Center);
                if (sel) { using (var b = new SolidBrush(Theme.Accent)) g.FillEllipse(b, cr.Right - 10, cr.Y - 6, 18, 18); Ui.Icon(g, "check", new RectangleF(cr.Right - 7, cr.Y - 3, 12, 12), Color.White, 2.4f); }
                string hx = hex;
                AddHot("bg-" + i, cr, () => Pick(hx));
            }
        }

        void Pick(string hex)
        {
            var pg = App.page; if (pg == null || pg.rt == null) return;
            if (string.Equals(pg.background, hex, StringComparison.OrdinalIgnoreCase)) { Close(); return; }
            pg.background = hex;
            pg.rt.MarkAllDirty();
            App.MarkPageDirty(pg);
            App.SaveNow(false);
            Sound.Tick(App.S.sound);
            App.ShowToast("Fundo da página alterado");
            Close();
            if (!App.IsDisposed) App.Invalidate();
        }
    }

    public partial class MainForm
    {
        void OpenTemplatesSheet(Journal j)
        {
            if (j == null) return;
            using (var d = new TemplatesSheet(this, j)) d.ShowDialog(this);
            if (!IsDisposed) Invalidate();
        }

        void OpenClipsSheet()
        {
            using (var d = new ClipsSheet(this)) d.ShowDialog(this);
            if (!IsDisposed) Invalidate();
        }

        void OpenPageBackgroundSheet()
        {
            if (page == null || page.rt == null) return;
            using (var d = new PageBackgroundSheet(this)) d.ShowDialog(this);
            if (!IsDisposed) Invalidate();
        }
    }
}
