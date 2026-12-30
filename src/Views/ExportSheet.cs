using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Linq;
using System.Windows.Forms;
using Folio.Core;
using Folio.UI;

namespace Folio
{
    // ===================================================================== Export / share
    public class ExportSheet : Sheet
    {
        readonly Journal j; readonly Page p;
        int format; // 0 PNG, 1 PDF, 2 PPTX
        bool allPages, withBg;
        string lastPath, error, info;
        readonly int pageIdx;

        public ExportSheet(MainForm app, Journal j, Page p) : base(app, "Exportar e partilhar", 620, 626)
        {
            this.j = j; this.p = p;
            pageIdx = p != null ? j.pages.IndexOf(p) : 0;
            allPages = p == null;
            withBg = app.S.exportWithBackground;
        }

        static string FmtName(int f) { return f == 0 ? "PNG" : (f == 1 ? "PDF" : "PowerPoint"); }

        protected override void PaintContent(Graphics g)
        {
            float W = Width;
            // ---- format
            Ui.DrawText(g, "Formato", Ui.SmallBold, Theme.TextMuted, 28, 70);
            string[] icons = { "photo", "export", "present" };
            string[] labels = { "PNG", "PDF", "PowerPoint" };
            for (int i = 0; i < 3; i++)
            {
                var r = new RectangleF(28 + i * 190, 92, 178, 46);
                string id = "ex-fmt-" + i;
                bool sel = format == i;
                Ui.FillRound(g, r, 12, sel ? Theme.Accent : (Hov(id) || Prs(id) ? Theme.SurfaceAlt : ColorMath.Mix(Theme.SurfaceAlt, Theme.Surface, 0.35f)));
                Ui.Icon(g, icons[i], new RectangleF(r.X + 14, r.Y + 12, 22, 22), sel ? Color.White : Theme.Text, 1.9f);
                Ui.DrawText(g, labels[i], Ui.BodyBold, sel ? Color.White : Theme.Text, r.X + 46, r.Y + 12);
                Ui.DrawText(g, i == 0 ? ".png" : (i == 1 ? ".pdf" : ".pptx"), Ui.Caption, sel ? Color.FromArgb(220, 255, 255, 255) : Theme.TextMuted, r.Right - 52, r.Y + 16);
                int fi = i;
                AddHot(id, r, () => { format = fi; error = null; Invalidate(); });
            }

            // ---- pages
            Ui.DrawText(g, "Páginas", Ui.SmallBold, Theme.TextMuted, 28, 154);
            var rCur = new RectangleF(28, 176, 230, 44);
            var rAll = new RectangleF(266, 176, 286, 44);
            bool canCur = p != null;
            DrawSeg(g, "ex-scope-cur", rCur, "Página atual" + (p != null ? " (" + (pageIdx + 1) + ")" : ""), !allPages && canCur, () => { allPages = false; error = null; Invalidate(); }, canCur);
            DrawSeg(g, "ex-scope-all", rAll, "Todo o diário (" + j.pages.Count + (j.pages.Count == 1 ? " página" : " páginas") + ")", allPages, () => { allPages = true; error = null; Invalidate(); }, true);

            // ---- background toggle
            Ui.DrawText(g, "Fundo", Ui.SmallBold, Theme.TextMuted, 28, 236);
            var tr = new RectangleF(28, 258, 46, 26);
            var row = new RectangleF(20, 252, W - 40, 38);
            if (Hov("ex-bg")) Ui.FillRound(g, row, 10, Color.FromArgb(Theme.Dark ? 18 : 10, Theme.Text));
            Ui.FillRound(g, tr, 13, withBg ? Theme.Accent : Color.FromArgb(90, Theme.TextMuted));
            using (var b = new SolidBrush(Color.White)) g.FillEllipse(b, withBg ? tr.Right - 23 : tr.X + 3, tr.Y + 3, 20, 20);
            Ui.DrawText(g, "Incluir papel, modelo e grão", Ui.Body, Theme.Text, 88, 258);
            AddHot("ex-bg", row, () => { withBg = !withBg; Invalidate(); });
            Ui.DrawText(g, withBg ? "A página sai tal como a vês, com o papel e o fundo." : "Sem fundo: só a tinta e o texto (PNG/PDF com fundo transparente).", Ui.Caption, Theme.TextMuted, 88, 282);

            // ---- summary card
            var card = new RectangleF(28, 316, W - 56, 96);
            Ui.FillRound(g, card, 14, Theme.Surface);
            Ui.StrokeRound(g, card, 14, Theme.Border, 1f);
            int count = allPages ? j.pages.Count : 1;
            string summary = FmtName(format) + "  ·  " + count + (count == 1 ? " página" : " páginas") + (format == 0 ? "  ·  1024 × 768 px" : (format == 1 ? "  ·  uma página por folha A4" : "  ·  uma diapositiva 4:3 por página"));
            Ui.Icon(g, "export", new RectangleF(card.X + 16, card.Y + 16, 24, 24), Theme.Accent, 1.9f);
            Ui.DrawText(g, summary, Ui.BodyBold, Theme.Text, card.X + 52, card.Y + 14);
            string src = allPages ? "«" + j.name + "» completo" : "«" + j.name + "», página " + (pageIdx + 1);
            Ui.DrawText(g, src, Ui.Small, Theme.TextMuted, card.X + 52, card.Y + 40);
            if (lastPath != null)
                Ui.DrawText(g, "Exportado para: " + lastPath, Ui.Caption, Theme.Accent, card.X + 52, card.Y + 64);
            else if (error != null)
                Ui.DrawTextAligned(g, error, Ui.Caption, Theme.Destructive, new RectangleF(card.X + 52, card.Y + 60, card.Width - 68, 32), StringAlignment.Near, StringAlignment.Near, true, true);
            else
                Ui.DrawText(g, "Escolhe o formato e as páginas, depois toca em «Exportar…».", Ui.Caption, Theme.TextMuted, card.X + 52, card.Y + 62);

            // ---- share + export buttons
            var shareR = new RectangleF(28, 434, 250, 40);
            Ui.DrawButton(g, shareR, "Copiar página para partilhar", BtnStyle.Secondary, Hov("ex-share"), Prs("ex-share"), p != null || j.pages.Count > 0, "copy");
            AddHot("ex-share", shareR, Share);

            var openR = new RectangleF(W - 28 - 128, 434, 128, 40);
            Ui.DrawButton(g, openR, "Abrir pasta", BtnStyle.Ghost, Hov("ex-open"), Prs("ex-open"), lastPath != null, "forward");
            if (lastPath != null) AddHot("ex-open", openR, OpenFolder);

            var expR = new RectangleF(openR.X - 10 - 164, 434, 164, 40);
            Ui.DrawButton(g, expR, "Exportar…", BtnStyle.Primary, Hov("ex-go"), Prs("ex-go"), j.pages.Count > 0, "export");
            AddHot("ex-go", expR, DoExport);

            // ---- whole diary download / upload (.folio)
            var dlR = new RectangleF(28, 492, 250, 38);
            Ui.DrawButton(g, dlR, "Descarregar diário (.folio)…", BtnStyle.Secondary, Hov("ex-dl"), Prs("ex-dl"), j.pages.Count > 0, "download");
            AddHot("ex-dl", dlR, () => App.ExportJournalToFile(j));
            var ulR = new RectangleF(290, 492, 230, 38);
            Ui.DrawButton(g, ulR, "Carregar diário (.folio)…", BtnStyle.Secondary, Hov("ex-ul"), Prs("ex-ul"), true, "upload");
            AddHot("ex-ul", ulR, () => App.ImportJournalFromFile(null));

            Ui.DrawText(g, "O ficheiro .folio guarda o diário completo (páginas, tinta, capa, modelos) para o levares", Ui.Caption, Theme.TextMuted, 28, 540);
            Ui.DrawText(g, "para outro computador ou partilhares; «Carregar» acrescenta um diário a esta biblioteca.", Ui.Caption, Theme.TextMuted, 28, 556);
            if (info != null) Ui.DrawText(g, info, Ui.Caption, Theme.Accent, 28, 584);
        }

        void DrawSeg(Graphics g, string id, RectangleF r, string label, bool sel, Action click, bool enabled)
        {
            bool hov = Hov(id) || Prs(id);
            Ui.FillRound(g, r, 11, sel ? Theme.Accent : (hov && enabled ? Theme.SurfaceAlt : ColorMath.Mix(Theme.SurfaceAlt, Theme.Surface, 0.35f)));
            Ui.DrawTextAligned(g, label, Ui.SmallBold, !enabled ? ColorMath.WithAlpha(Theme.TextMuted, 120) : (sel ? Color.White : Theme.Text), r, StringAlignment.Center, StringAlignment.Center);
            AddHot(id, r, click, enabled);
        }

        List<PageRuntime> Collect()
        {
            var list = new List<PageRuntime>();
            if (allPages)
            {
                foreach (var pg in j.pages) { App.EnsureRuntimeFor(j, pg); if (pg.rt != null) { pg.rt.EnsureComposite(); list.Add(pg.rt); } }
            }
            else if (p != null) { App.EnsureRuntimeFor(j, p); if (p.rt != null) { p.rt.EnsureComposite(); list.Add(p.rt); } }
            return list;
        }

        static string SafeName(string s)
        {
            if (string.IsNullOrWhiteSpace(s)) return "Folio";
            foreach (char c in Path.GetInvalidFileNameChars()) s = s.Replace(c, '_');
            return s.Trim();
        }

        void DoExport()
        {
            error = null; info = null; lastPath = null;
            var rts = Collect();
            if (rts.Count == 0) { error = "Não há páginas para exportar."; Invalidate(); return; }
            string ext = format == 0 ? ".png" : (format == 1 ? ".pdf" : ".pptx");
            string filter = format == 0 ? "Imagem PNG|*.png" : (format == 1 ? "Documento PDF|*.pdf" : "Apresentação PowerPoint|*.pptx");
            string baseName = SafeName(j.name) + (allPages ? "" : "-pagina-" + (pageIdx + 1));
            string path;
            using (var sfd = new SaveFileDialog { Title = "Exportar " + FmtName(format), Filter = filter, FileName = baseName + ext, OverwritePrompt = true, AddExtension = true, DefaultExt = ext.TrimStart('.') })
            {
                if (sfd.ShowDialog(App) != DialogResult.OK) return;
                path = sfd.FileName;
            }
            try
            {
                if (format == 0)
                {
                    if (rts.Count == 1) Export.ExportPng(rts[0], path, withBg);
                    else
                    {
                        string dir = Path.GetDirectoryName(path);
                        string stem = Path.GetFileNameWithoutExtension(path);
                        for (int i = 0; i < rts.Count; i++)
                            Export.ExportPng(rts[i], Path.Combine(dir, stem + "-" + (i + 1).ToString("00") + ".png"), withBg);
                    }
                }
                else if (format == 1) Export.ExportPdf(rts, path, withBg);
                else Export.ExportPptx(rts, path, withBg);
                lastPath = path;
                Sound.Pop(App.S.sound);
                info = format == 0 && rts.Count > 1
                    ? "Exportadas " + rts.Count + " imagens PNG para a pasta escolhida."
                    : "Exportação concluída.";
                App.ShowToast("Exportado: " + Path.GetFileName(path), 2.4f);
            }
            catch (Exception ex)
            {
                error = "Não foi possível exportar: " + ex.Message;
                App.ShowToast("Falhou a exportação");
            }
            Invalidate();
        }

        void Share()
        {
            Page src = p;
            if (src == null && allPages && j.pages.Count > 0) src = j.pages[0];
            if (src == null && j.pages.Count > 0) src = j.pages[0];
            if (src == null) { error = "Não há páginas para copiar."; Invalidate(); return; }
            try
            {
                App.EnsureRuntimeFor(j, src);
                src.rt.EnsureComposite();
                using (var bmp = src.rt.RenderExport(withBg))
                {
                    Clipboard.SetImage((Bitmap)bmp.Clone());
                }
                error = null;
                info = "Página copiada para a área de transferência (" + FmtName(format) + (withBg ? ", com fundo" : ", sem fundo") + "). Cola-a noutra aplicação.";
                Sound.Tick(App.S.sound);
                App.ShowToast("Página copiada — pronta a colar", 2f);
            }
            catch (Exception)
            {
                error = "Não foi possível aceder à área de transferência (pode estar ocupada por outra aplicação). Tenta outra vez.";
            }
            Invalidate();
        }

        void OpenFolder()
        {
            if (lastPath == null) return;
            try { Process.Start("explorer.exe", "/select,\"" + lastPath + "\""); } catch { }
        }
    }

    public partial class MainForm
    {
        void OpenExport()
        {
            if (journal == null) { ShowToast("Abre um diário primeiro"); return; }
            if (floating != null) FloatCommit();
            if (strokeActive) { engine.End(NowMs); strokeActive = false; viewDragging = false; }
            using (var d = new ExportSheet(this, journal, page)) d.ShowDialog(this);
            if (!IsDisposed) Invalidate();
        }
    }
}
