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
    public partial class MainForm
    {
        Journal presJournal;
        int presIdx;
        Rectangle presRestoreBounds, presRestoreNormal;
        bool presWasMax;

        // ------------------------------------------------------------ presentation mode
        public void StartPresentation() { BeginPresentation(); }

        public void TogglePresentation()
        {
            if (presentation) EndPresentation();
            else BeginPresentation();
        }

        void BeginPresentation()
        {
            if (presentation) return;
            var j = journal;
            if (j == null || j.pages.Count == 0)
            {
                var sel = SelectedJournal;
                if (sel != null && sel.pages.Count > 0) j = sel;
                else j = lib.journals.FirstOrDefault(x => x.pages.Count > 0);
            }
            if (j == null) { ShowToast("Cria um diário e uma página para iniciares a apresentação"); return; }
            if (floating != null) FloatCommit();
            if (strokeActive) { engine.End(NowMs); strokeActive = false; viewDragging = false; }
            presJournal = j;
            presIdx = Math.Max(0, j.pages.IndexOf(page));
            if (presIdx >= j.pages.Count) presIdx = 0;
            presRestoreBounds = Bounds; presRestoreNormal = restoreBounds; presWasMax = maximized;
            presentation = true;
            maximized = true;
            restoreBounds = Screen.FromControl(this).Bounds;
            Bounds = Screen.FromControl(this).Bounds;
            hoverId = ""; pressedId = "";
            Cursor = Cursors.Default;
            Sound.Pop(S.sound);
            Invalidate();
        }

        void EndPresentation()
        {
            if (!presentation) return;
            presentation = false;
            maximized = presWasMax;
            if (!presWasMax) restoreBounds = presRestoreNormal;
            Bounds = presRestoreBounds;
            hoverId = ""; pressedId = "";
            Cursor = Cursors.Default;
            Sound.Tick(S.sound);
            Invalidate();
        }

        void StepPresentation(int dir)
        {
            if (presJournal == null || presJournal.pages.Count == 0) return;
            int ni = presIdx + dir;
            if (ni < 0) { Sound.Tock(S.sound); ShowToast("Início da apresentação", 1.2f); return; }
            if (ni >= presJournal.pages.Count) { Sound.Tock(S.sound); ShowToast("Fim da apresentação", 1.2f); return; }
            presIdx = ni;
            Sound.Tick(S.sound);
            Invalidate();
        }

        void PresentationKeyDown(KeyEventArgs e)
        {
            switch (e.KeyCode)
            {
                case Keys.Escape:
                case Keys.F11:
                    EndPresentation(); e.Handled = true; return;
                case Keys.Right:
                case Keys.Down:
                case Keys.Space:
                case Keys.PageDown:
                case Keys.Enter:
                    StepPresentation(1); e.Handled = true; return;
                case Keys.Left:
                case Keys.Up:
                case Keys.PageUp:
                case Keys.Back:
                    StepPresentation(-1); e.Handled = true; return;
                case Keys.Home:
                    if (presJournal != null && presJournal.pages.Count > 0) { presIdx = 0; Invalidate(); }
                    e.Handled = true; return;
                case Keys.End:
                    if (presJournal != null && presJournal.pages.Count > 0) { presIdx = presJournal.pages.Count - 1; Invalidate(); }
                    e.Handled = true; return;
            }
        }

        void PaintPresentation(Graphics g)
        {
            float W = ClientSize.Width, H = ClientSize.Height;
            using (var bg = new LinearGradientBrush(new RectangleF(0, 0, W, H + 1), Color.FromArgb(0x12, 0x12, 0x15), Color.FromArgb(0x24, 0x24, 0x29), 90f))
                g.FillRectangle(bg, 0, 0, W, H);
            if (presJournal == null || presJournal.pages.Count == 0) return;
            if (presIdx < 0) presIdx = 0;
            if (presIdx >= presJournal.pages.Count) presIdx = presJournal.pages.Count - 1;
            var pg = presJournal.pages[presIdx];
            EnsureRuntimeFor(presJournal, pg);
            var rt = pg.rt;
            if (rt == null) return;
            rt.EnsureComposite();

            float padX = Math.Max(64f, W * 0.07f), padTop = 34f, padBot = 72f;
            float availW = Math.Max(100f, W - padX * 2), availH = Math.Max(100f, H - padTop - padBot);
            float sc = Math.Min(availW / PageRuntime.PW, availH / PageRuntime.PH);
            float pw = PageRuntime.PW * sc, ph = PageRuntime.PH * sc;
            var pr = new RectangleF((W - pw) / 2f, padTop + (availH - ph) / 2f, pw, ph);

            Ui.Shadow(g, pr, 4f, 26f, 110, 14f);
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            g.CompositingQuality = CompositingQuality.HighQuality;
            g.DrawImage(rt.Composite, pr);
            using (var pen = new Pen(Color.FromArgb(36, 255, 255, 255), 1f)) g.DrawRectangle(pen, pr.X, pr.Y, pr.Width, pr.Height);
            if (zoom > 1.001f)
            {
                // never show canvas overlays in presentation
            }

            // bottom info
            Ui.DrawText(g, Ui.Truncate(presJournal.name, 40), Ui.Small, Color.FromArgb(170, 255, 255, 255), padX, H - 42);
            string counter = (presIdx + 1) + " / " + presJournal.pages.Count;
            Ui.DrawTextAligned(g, counter, Ui.SmallBold, Color.FromArgb(220, 255, 255, 255), new RectangleF(W / 2f - 80, H - 44, 160, 22), StringAlignment.Center, StringAlignment.Center);
            Ui.DrawTextAligned(g, "← → ou Espaço para mudar de página  ·  Esc ou F11 para sair", Ui.Caption, Color.FromArgb(130, 255, 255, 255), new RectangleF(W - padX - 420, H - 44, 420, 22), StringAlignment.Far, StringAlignment.Center);

            bool hasPrev = presIdx > 0, hasNext = presIdx < presJournal.pages.Count - 1;
            var prevR = new RectangleF(18, H / 2f - 30, 46, 60);
            var nextR = new RectangleF(W - 64, H / 2f - 30, 46, 60);
            DrawPresArrow(g, prevR, "chevronL", hasPrev, "pres-prev", () => StepPresentation(-1));
            DrawPresArrow(g, nextR, "chevronR", hasNext, "pres-next", () => StepPresentation(1));

            var exitR = new RectangleF(W - 52, 14, 36, 36);
            if (Hov("pres-exit")) Ui.FillRound(g, exitR, 10, Color.FromArgb(70, 255, 255, 255));
            Ui.Icon(g, "close", new RectangleF(exitR.X + 9, exitR.Y + 9, 18, 18), Color.FromArgb(230, 255, 255, 255), 2f);
            Hot("pres-exit", exitR, EndPresentation);
        }

        void DrawPresArrow(Graphics g, RectangleF r, string icon, bool enabled, string id, Action click)
        {
            bool hov = enabled && (Hov(id) || Prs(id));
            Ui.FillRound(g, r, 14, Color.FromArgb(hov ? 84 : (enabled ? 46 : 18), 255, 255, 255));
            Ui.Icon(g, icon, new RectangleF(r.X + 13, r.Y + 18, 20, 24), Color.FromArgb(enabled ? (hov ? 255 : 220) : 80, 255, 255, 255), 2.2f);
            Hot(id, r, click, enabled);
        }
    }
}
