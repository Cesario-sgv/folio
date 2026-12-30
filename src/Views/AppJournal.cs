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
        // butterfly
        float spread, spreadTarget;
        bool bfPressed, bfDragging, bfMoved, bfVerticalClose;
        int bfPressedPage = -1; bool bfPressedAdd;
        float bfDragStartSpread, bfDragLastX, bfDragLastT, bfVel;
        RectangleF bfRectL, bfRectR, bfAddRect;
        int bfIdxL = -1, bfIdxR = -1, bfSpreadShown = -1;
        float bfSpreadPitch;
        int bfHoverPage = -1; bool bfHoverAdd;

        // grid
        bool gridLifting, gridPressed, gridScrolling, gridCloseSwipe;
        float gridLiftT, gridPressStartTime, gridScrollDragStart, gridSpacing;
        int gridPressedIdx = -1, gridDragIdx = -1, gridInsertIdx = -1, gridHoverIdx = -1;
        Point gridPressStart, gridDragPoint;
        float gridCardW, gridCardH, gridGap = 22f;
        List<RectangleF> gridRects = new List<RectangleF>();

        bool StepButterflyHover(float dt) { return false; }

        void EnterButterfly(Journal j)
        {
            if (j == null) return;
            journal = j; view = ViewKind.Butterfly;
            int total = ButterflySlotCount();
            spreadTarget = Math.Max(0, Math.Min(MaxSpread, (int)Math.Round(spread)));
            spread = Math.Min(spread, Math.Max(0, MaxSpread));
            if (j.pages.Count > 0) EnsureRuntimeFor(j, j.pages[0]);
            if (j.pages.Count > 1) EnsureRuntimeFor(j, j.pages[1]);
            Invalidate();
        }

        bool BfCompact { get { return Compact; } }
        int ButterflySlotCount()
        {
            if (journal == null) return 0;
            return BfCompact ? journal.pages.Count + 1 : Math.Max(1, (int)Math.Ceiling(journal.pages.Count / 2.0));
        }
        int MaxSpread { get { return Math.Max(0, ButterflySlotCount() - 1); } }

        void ButterflyMetrics(out float pageW, out float pageH, out float gap, out float top, out float cx)
        {
            float W = ClientSize.Width, H = ClientSize.Height;
            top = 76f; float bottomPad = 58f;
            float availH = H - top - bottomPad;
            if (BfCompact)
            {
                pageW = Math.Min(W - 70f, availH * 4f / 3f);
                pageH = pageW * 0.75f;
                gap = 0;
            }
            else
            {
                float availW = W - 110f;
                pageW = Math.Min(availW / 2f - 8f, availH * 4f / 3f);
                pageH = pageW * 0.75f;
                gap = 4f;
            }
            cx = W / 2f;
            top = top + Math.Max(0, (availH - pageH) / 2f);
        }

        void PaintButterfly(Graphics g)
        {
            float W = ClientSize.Width, H = ClientSize.Height;
            Ui.Backdrop(g, ClientSize.Width, ClientSize.Height, 0.07f, false);
            if (journal == null) { GoShelf(); return; }

            float pageW, pageH, gap, top, cx;
            ButterflyMetrics(out pageW, out pageH, out gap, out top, out cx);
            bfSpreadPitch = (BfCompact ? pageW : pageW * 2 + gap) + 86f;

            int count = journal.pages.Count;
            int slotCount = ButterflySlotCount();
            int centerSpread = (int)Math.Round(spread);
            bfIdxL = bfIdxR = -1; bfHoverPage = -1; bfHoverAdd = false;

            // desk shadow under the book
            float shadowW = (BfCompact ? pageW : pageW * 2 + gap) + 80;
            using (var sb = new SolidBrush(Color.FromArgb(26, 0, 0, 0)))
                g.FillEllipse(sb, cx - shadowW / 2, top + pageH - 16, shadowW, 46);

            // opening animation: book grows in
            float grow = ReduceMotion ? 1f : Geo.EaseOut(openT);
            float scale = 0.9f + 0.1f * grow;
            var state = g.Save();
            g.TranslateTransform(cx, top + pageH / 2f);
            g.ScaleTransform(scale, scale);
            g.TranslateTransform(-cx, -(top + pageH / 2f));

            for (int k = Math.Max(0, centerSpread - 1); k <= Math.Min(slotCount - 1, centerSpread + 1); k++)
            {
                float offX = (k - spread) * bfSpreadPitch;
                if (Math.Abs(offX) > W * 1.2f + pageW) continue;
                bool isCenter = k == centerSpread;
                if (BfCompact)
                {
                    var r = new RectangleF(cx - pageW / 2f + offX, top, pageW, pageH);
                    if (!isCenter && (r.Right < 0 || r.X > W)) continue;
                    bool isAdd = k >= count;
                    if (isAdd)
                    {
                        if (isCenter) bfAddRect = r;
                        DrawGridAddCard(g, r, 4.5f, isCenter && bfHoverAdd, "Nova página");
                    }
                    else
                    {
                        if (isCenter) { bfRectL = r; bfIdxL = k; }
                        DrawButterflyPage(g, journal.pages[k], r, pageW, pageH, 4.5f, true, isCenter && bfHoverPage == k);
                    }
                }
                else
                {
                    var rl = new RectangleF(cx - pageW - gap / 2f + offX, top, pageW, pageH);
                    var rr = new RectangleF(cx + gap / 2f + offX, top, pageW, pageH);
                    int li = k * 2, ri = k * 2 + 1;
                    if (isCenter) { bfRectL = rl; bfRectR = rr; bfIdxL = li; bfIdxR = ri; bfSpreadShown = k; bfAddRect = RectangleF.Empty; }
                    if (!isCenter && (rl.Right < 0 || rl.X > W)) { /* left page off-screen */ }
                    else if (li < count) DrawButterflyPage(g, journal.pages[li], rl, pageW, pageH, 3.5f, false, isCenter && bfHoverPage == li);
                    else { if (isCenter) bfAddRect = rl; if (isCenter || (rl.Right >= 0 && rl.X <= W)) DrawGridAddCard(g, rl, 3.5f, isCenter && bfHoverAdd, "Nova página"); }
                    if (!isCenter && (rr.Right < 0 || rr.X > W)) { /* right page off-screen */ }
                    else if (ri < count) DrawButterflyPage(g, journal.pages[ri], rr, pageW, pageH, 3.5f, false, isCenter && bfHoverPage == ri);
                    else { if (isCenter) bfAddRect = rr; if (isCenter || (rr.Right >= 0 && rr.X <= W)) DrawGridAddCard(g, rr, 3.5f, isCenter && bfHoverAdd, "Nova página"); }
                    // gutter shadow
                    if (isCenter && li < count && ri < count)
                    {
                        using (var l = new LinearGradientBrush(new RectangleF(0, 0, 22, pageH), Color.FromArgb(0, 0, 0, 0), Color.FromArgb(34, 0, 0, 0), 0f)) g.FillRectangle(l, cx - 22, top, 22, pageH);
                        using (var r = new LinearGradientBrush(new RectangleF(0, 0, 22, pageH), Color.FromArgb(34, 0, 0, 0), Color.FromArgb(0, 0, 0, 0), 0f)) g.FillRectangle(r, cx, top, 22, pageH);
                    }
                }
            }
            g.Restore(state);

            // page numbers of the shown spread
            if (ReduceMotion || openT >= 1f)
            {
                Color lc = Theme.TextMuted;
                if (BfCompact) { if (centerSpread < count) Ui.DrawTextAligned(g, (centerSpread + 1).ToString(), Ui.Small, lc, new RectangleF(cx - 60, top + pageH + 12, 120, 20), StringAlignment.Center, StringAlignment.Center); }
                else
                {
                    if (centerSpread * 2 < count) Ui.DrawTextAligned(g, (centerSpread * 2 + 1).ToString(), Ui.Small, lc, new RectangleF(cx - pageW - 60, top + pageH + 12, 120, 20), StringAlignment.Center, StringAlignment.Center);
                    if (centerSpread * 2 + 1 < count) Ui.DrawTextAligned(g, (centerSpread * 2 + 2).ToString(), Ui.Small, lc, new RectangleF(cx + 60 - 60, top + pageH + 12, 120, 20), StringAlignment.Center, StringAlignment.Center);
                }
            }

            // header
            var backR = new RectangleF(12, 8, 104, 36);
            bool bh = Hov("bf-back");
            if (bh || Prs("bf-back")) Ui.FillRound(g, backR, 10, Color.FromArgb(Theme.Dark ? 30 : 18, Theme.Dark ? 255 : 0, Theme.Dark ? 255 : 0, Theme.Dark ? 255 : 0));
            Ui.Icon(g, "back", new RectangleF(backR.X + 10, backR.Y + 8, 20, 20), Theme.Text, 2f);
            Ui.DrawText(g, "Diários", Ui.BodyBold, Theme.Text, backR.X + 36, backR.Y + 9);
            Hot("bf-back", backR, GoShelf);

            float ctrlLeft = W - 122f;
            float hx = ctrlLeft - 8f;
            var moreR = new RectangleF(hx - 40, 9, 40, 38); hx -= 46;
            var gridR = new RectangleF(hx - 40, 9, 40, 38); hx -= 46;
            var newR = new RectangleF(hx - 40, 9, 40, 38); hx -= 46;
            Ui.DrawIconButton(g, newR, "plus", Hov("bf-new"), Prs("bf-new"));
            Ui.DrawIconButton(g, gridR, "grid", Hov("bf-grid"), Prs("bf-grid"));
            Ui.DrawIconButton(g, moreR, "more", Hov("bf-more"), Prs("bf-more"));
            Hot("bf-new", newR, AddPageAndOpen);
            Hot("bf-grid", gridR, OpenGrid);
            Hot("bf-more", moreR, () => OpenJournalOptions(journal));

            var titleRect = new RectangleF(128, 8, Math.Max(80, newR.X - 128 - 10), 22);
            Ui.DrawTextAligned(g, journal.name, Ui.H2, Theme.Text, titleRect, StringAlignment.Near, StringAlignment.Center);
            Ui.DrawText(g, count + (count == 1 ? " página" : " páginas"), Ui.Small, Theme.TextMuted, 129, 30);

            // footer hint + pager
            string hint = BfCompact ? "Toca numa página para abrir  ·  Desliza para virar" :
                "Toca numa página para abrir  ·  Desliza na horizontal para virar  ·  Desliza para baixo no centro para fechar";
            Ui.DrawTextAligned(g, hint, Ui.Caption, Theme.TextMuted, new RectangleF(0, H - 26, W, 18), StringAlignment.Center, StringAlignment.Center);

            PaintWindowControls(g);
        }

        void DrawButterflyPage(Graphics g, Page p, RectangleF r, float pageW, float pageH, float radius, bool roundedAll, bool hover)
        {
            EnsureRuntimeFor(journal, p);
            var rt = p.rt;
            if (rt == null) return;
            float lift = hover ? -2f : 0f;
            var rr = new RectangleF(r.X, r.Y + lift, r.Width, r.Height);
            bool fast = bfDragging || openT < 1f || Math.Abs(spread - spreadTarget) > 0.002f;
            Ui.Shadow(g, rr, radius, hover ? 12f : 8f, hover ? 42 : 30, hover ? 6f : 4f, fast ? 3 : 5);
            int tw = Math.Max(64, (int)Math.Round(pageW)), th = Math.Max(48, (int)Math.Round(pageH));
            var thumb = rt.GetThumb(tw, th);
            using (var path = PageRenderer.RoundRect(rr, radius))
            {
                var st = g.Save();
                g.SetClip(path);
                g.InterpolationMode = fast ? InterpolationMode.Bilinear : InterpolationMode.HighQualityBicubic;
                g.PixelOffsetMode = fast ? PixelOffsetMode.Half : PixelOffsetMode.HighQuality;
                if (roundedAll) g.DrawImage(thumb, rr);
                else if (p != null && r.X < ClientSize.Width / 2f) g.DrawImage(thumb, rr);
                else g.DrawImage(thumb, rr);
                if (!fast)
                    using (var sheen = new LinearGradientBrush(rr, Color.FromArgb(18, 255, 255, 255), Color.FromArgb(0, 255, 255, 255), 90f)) g.FillRectangle(sheen, rr);
                g.Restore(st);
            }
            using (var path = PageRenderer.RoundRect(rr, radius))
            using (var pen = new Pen(hover ? ColorMath.WithAlpha(Theme.Accent, 160) : Theme.Border, hover ? 2f : 1f)) g.DrawPath(pen, path);
        }

        void DrawGridAddCard(Graphics g, RectangleF r, float radius, bool hover, string label)
        {
            Color fill = Theme.Dark ? Color.FromArgb(hover ? 52 : 30, 255, 255, 255) : Color.FromArgb(hover ? 210 : 150, 255, 255, 255);
            Ui.FillRound(g, r, radius, fill);
            using (var path = PageRenderer.RoundRect(RectangleF.Inflate(r, -1.5f, -1.5f), radius))
            using (var pen = new Pen(ColorMath.WithAlpha(hover ? Theme.Accent : Theme.TextMuted, hover ? 200 : 120), 1.8f) { DashStyle = DashStyle.Dash })
                g.DrawPath(pen, path);
            float s = Math.Min(54, r.Width * 0.2f);
            var cr = new RectangleF(r.X + r.Width / 2f - s / 2, r.Y + r.Height / 2f - s / 2 - 12, s, s);
            Ui.FillRound(g, cr, s / 2, ColorMath.WithAlpha(Theme.Accent, hover ? 56 : 36));
            Ui.Icon(g, "plus", new RectangleF(cr.X + s * 0.24f, cr.Y + s * 0.24f, s * 0.52f, s * 0.52f), Theme.Accent, 2.4f);
            if (label != null) Ui.DrawTextAligned(g, label, Ui.BodyBold, Theme.TextMuted, new RectangleF(r.X, cr.Bottom + 10, r.Width, 24), StringAlignment.Center, StringAlignment.Center);
        }

        // ------------------------------------------------------------ butterfly interactions
        void ButterflyMouseDown(MouseEventArgs e)
        {
            if (journal == null) return;
            PointF p = e.Location;
            bfPressed = true; bfMoved = false; bfDragging = false; bfVerticalClose = false;
            bfPressedPage = -1; bfPressedAdd = false;
            if (bfIdxL >= 0 && bfRectL.Contains(p) && bfIdxL < journal.pages.Count) bfPressedPage = bfIdxL;
            else if (!BfCompact && bfIdxR >= 0 && bfRectR.Contains(p) && bfIdxR < journal.pages.Count) bfPressedPage = bfIdxR;
            if (!bfAddRect.IsEmpty && bfAddRect.Contains(p)) bfPressedAdd = true;
            bfDragStartSpread = spread; bfDragLastX = e.X; bfDragLastT = NowMs; bfVel = 0;
            viewDragging = true;
        }

        void ButterflyMouseMove(MouseEventArgs e)
        {
            if (!viewDragging || !bfPressed) return;
            float dx = e.X - dragStartScreen.X, dy = e.Y - dragStartScreen.Y;
            if (!bfMoved && (Math.Abs(dx) > 12 || Math.Abs(dy) > 14)) bfMoved = true;
            if (!bfDragging && !bfVerticalClose && bfMoved)
            {
                if (dy > 40 && dy > Math.Abs(dx) * 1.4f && dragStartScreen.X > ClientSize.Width * 0.28f && dragStartScreen.X < ClientSize.Width * 0.72f)
                {
                    bfVerticalClose = true;
                }
                else if (Math.Abs(dx) > 12 && Math.Abs(dx) >= Math.Abs(dy) * 0.8f)
                {
                    bfDragging = true;
                }
            }
            if (bfDragging)
            {
                float np = bfDragStartSpread - dx / bfSpreadPitch;
                spread = Math.Max(-0.3f, Math.Min(MaxSpread + 0.3f, np));
                spreadTarget = spread;
                float dt = Math.Max(0.001f, (NowMs - bfDragLastT) / 1000f);
                bfVel = -(e.X - bfDragLastX) / dt / bfSpreadPitch;
                bfDragLastX = e.X; bfDragLastT = NowMs;
                Invalidate();
            }
        }

        void ButterflyMouseUp(MouseEventArgs e)
        {
            if (!viewDragging) return;
            viewDragging = false;
            if (!bfPressed) return;
            bfPressed = false;
            if (bfVerticalClose) { GoShelf(); return; }
            if (bfDragging)
            {
                bfDragging = false;
                float t = spread + Math.Max(-1.2f, Math.Min(1.2f, bfVel * 0.16f));
                int target = Math.Max(0, Math.Min(MaxSpread, (int)Math.Round(t)));
                if (target != (int)Math.Round(bfDragStartSpread)) Sound.Tick(S.sound);
                spreadTarget = target;
                if (journal.pages.Count > 0 && journal.pages.Count > target * (BfCompact ? 1 : 2))
                    EnsureRuntimeFor(journal, journal.pages[target * (BfCompact ? 1 : 2)]);
                Invalidate();
                return;
            }
            if (!bfMoved)
            {
                if (bfPressedPage >= 0 && bfPressedPage < journal.pages.Count) OpenCanvas(journal, journal.pages[bfPressedPage], false);
                else if (bfPressedAdd) AddPageAndOpen();
            }
        }

        void ButterflyHover(Point p)
        {
            if (journal == null) return;
            int hp = -1; bool ha = false;
            if (bfIdxL >= 0 && bfRectL.Contains(p) && bfIdxL < journal.pages.Count) hp = bfIdxL;
            else if (!BfCompact && bfIdxR >= 0 && bfRectR.Contains(p) && bfIdxR < journal.pages.Count) hp = bfIdxR;
            if (!bfAddRect.IsEmpty && bfAddRect.Contains(p)) ha = true;
            if (hp != bfHoverPage || ha != bfHoverAdd) { bfHoverPage = hp; bfHoverAdd = ha; Invalidate(); }
            Cursor = hp >= 0 || ha ? Cursors.Hand : Cursors.Default;
        }

        bool ButterflyKeyDown(KeyEventArgs e)
        {
            switch (e.KeyCode)
            {
                case Keys.Left: spreadTarget = Math.Max(0, (int)Math.Round(spreadTarget) - 1); EnsureSpreadRuntime(); return true;
                case Keys.Right: spreadTarget = Math.Min(MaxSpread, (int)Math.Round(spreadTarget) + 1); EnsureSpreadRuntime(); return true;
                case Keys.Enter:
                    if (journal.pages.Count > 0)
                    {
                        int idx = BfCompact ? (int)Math.Round(spreadTarget) : (int)Math.Round(spreadTarget) * 2;
                        if (idx < journal.pages.Count) OpenCanvas(journal, journal.pages[idx], false);
                    }
                    return true;
                case Keys.N: AddPageAndOpen(); return true;
                case Keys.G: OpenGrid(); return true;
            }
            return false;
        }

        void EnsureSpreadRuntime()
        {
            if (journal == null) return;
            int k = (int)Math.Round(spreadTarget);
            int li = BfCompact ? k : k * 2, ri = li + 1;
            if (li < journal.pages.Count) EnsureRuntimeFor(journal, journal.pages[li]);
            if (ri < journal.pages.Count) EnsureRuntimeFor(journal, journal.pages[ri]);
        }

        void ButterflyWheel(MouseEventArgs e)
        {
            if (BfCompact)
            {
                if (e.Delta > 0) spreadTarget = Math.Max(0, (int)Math.Round(spreadTarget) - 1);
                else if (e.Delta < 0) spreadTarget = Math.Min(MaxSpread, (int)Math.Round(spreadTarget) + 1);
            }
            else spreadTarget = Math.Max(0, Math.Min(MaxSpread, (int)Math.Round(spreadTarget) + (e.Delta < 0 ? 1 : -1)));
            EnsureSpreadRuntime();
        }

        void AddPageAndOpen()
        {
            if (journal == null) return;
            var p = Storage.CreatePage(journal.defaultTemplate);
            journal.pages.Add(p);
            EnsureRuntimeFor(journal, p);
            MarkPageDirty(p);
            Storage.TouchJournal(journal);
            OpenCanvas(journal, p, false);
        }

        // ------------------------------------------------------------ grid view
        void OpenGrid()
        {
            if (journal == null) return;
            view = ViewKind.Grid;
            gridScroll = 0; gridScrollTarget = 0;
            gridLifting = false; gridLiftT = 0; gridPressed = false; gridDragIdx = -1; gridInsertIdx = -1;
            foreach (var p in journal.pages) EnsureRuntimeFor(journal, p);
            Sound.Pop(S.sound);
            Invalidate();
        }

        void GridLayout(out float startX, out float top)
        {
            float W = ClientSize.Width;
            int cols = W >= 1120 ? 3 : (W >= 800 ? 2 : 2);
            gridGap = 24f;
            float avail = Math.Min(W - 120f, cols * 330f + (cols - 1) * gridGap);
            gridCardW = (avail - (cols - 1) * gridGap) / cols;
            gridCardH = gridCardW * 0.75f;
            gridSpacing = gridCardH + 52f;
            startX = (W - avail) / 2f;
            top = 78f;
        }

        int GridCols()
        {
            return ClientSize.Width >= 1120 ? 3 : 2;
        }

        void PaintGrid(Graphics g)
        {
            float W = ClientSize.Width, H = ClientSize.Height;
            Ui.Backdrop(g, ClientSize.Width, ClientSize.Height, 0.07f, false);
            if (journal == null) { GoShelf(); return; }
            bool gridMoving = gridLifting || Math.Abs(gridScroll - gridScrollTarget) > 0.05f;

            float startX, top; GridLayout(out startX, out top);
            int cols = GridCols();
            int n = journal.pages.Count;
            int rows = (int)Math.Ceiling(n / (double)cols);
            float contentH = rows * gridSpacing + 40;
            float minScroll = Math.Min(0, H - top - contentH - 20);
            gridScrollTarget = Math.Max(minScroll, Math.Min(0, gridScrollTarget));
            gridScroll = Math.Max(minScroll, Math.Min(0, gridScroll));

            // tiles (non-lifted first)
            gridRects.Clear();
            for (int i = 0; i < n; i++) gridRects.Add(RectangleF.Empty);
            int dragIdx = gridDragIdx;
            for (int i = 0; i < n; i++)
            {
                if (i == dragIdx && gridLifting) { gridRects[i] = RectangleF.Empty; continue; }
                int r = i / cols, c = i % cols;
                var rect = new RectangleF(startX + c * (gridCardW + gridGap), top + r * gridSpacing + gridScroll, gridCardW, gridCardH);
                gridRects[i] = rect;
                if (rect.Bottom < 58 || rect.Top > H + 30) continue;
                DrawGridTile(g, journal.pages[i], i, rect, false, gridHoverIdx == i, gridMoving);
            }
            // insertion indicator
            if (gridLifting && gridInsertIdx >= 0 && n > 0)
            {
                int ir = gridInsertIdx / cols, ic = gridInsertIdx % cols;
                var irr = new RectangleF(startX + ic * (gridCardW + gridGap), top + ir * gridSpacing + gridScroll, gridCardW, gridCardH);
                using (var pen = new Pen(Theme.Accent, 3f))
                {
                    pen.DashStyle = DashStyle.Dash;
                    var r = RectangleF.Inflate(irr, 7, 7);
                    using (var path = PageRenderer.RoundRect(r, 10)) g.DrawPath(pen, path);
                }
            }
            // lifted tile following pointer
            if (gridLifting && dragIdx >= 0 && dragIdx < n)
            {
                float sc = 1.04f;
                float w = gridCardW * sc, h = gridCardH * sc;
                var lr = new RectangleF(gridDragPoint.X - w / 2f, gridDragPoint.Y - h / 2f, w, h);
                using (var b = new SolidBrush(Color.FromArgb(40, 0, 0, 0)))
                    Ui.Shadow(g, lr, 8, 22, 56, 10);
                DrawGridTile(g, journal.pages[dragIdx], dragIdx, lr, true, true, true);
            }

            // header
            var backR = new RectangleF(12, 8, 104, 36);
            if (Hov("grid-back") || Prs("grid-back")) Ui.FillRound(g, backR, 10, Color.FromArgb(Theme.Dark ? 30 : 18, Theme.Dark ? 255 : 0, Theme.Dark ? 255 : 0, Theme.Dark ? 255 : 0));
            Ui.Icon(g, "back", new RectangleF(backR.X + 10, backR.Y + 8, 20, 20), Theme.Text, 2f);
            Ui.DrawText(g, "Diário", Ui.BodyBold, Theme.Text, backR.X + 36, backR.Y + 9);
            Hot("grid-back", backR, () => EnterJournal(journal));

            float ctrlLeft = W - 122f;
            var newR = new RectangleF(ctrlLeft - 8 - 140, 8, 140, 38);
            Ui.DrawButton(g, newR, "Nova página", BtnStyle.Primary, Hov("grid-new"), Prs("grid-new"), true, "plus");
            Hot("grid-new", newR, AddPageAndOpen);

            var titleRect = new RectangleF(128, 6, Math.Max(80, newR.X - 128 - 12), 24);
            Ui.DrawTextAligned(g, journal.name, Ui.H2, Theme.Text, titleRect, StringAlignment.Near, StringAlignment.Center);
            Ui.DrawText(g, "Grelha  ·  " + n + (n == 1 ? " página" : " páginas") + "  ·  arrasta um cartão para reordenar", Ui.Small, Theme.TextMuted, 129, 29);

            if (n == 0)
            {
                var r = new RectangleF(W / 2f - 170, H / 2f - 120, 340, 240);
                DrawGridAddCard(g, r, 10, Hov("grid-empty-new"), "Nova página");
                Hot("grid-empty-new", r, AddPageAndOpen);
            }

            string hint = "Desliza para cima/baixo para percorrer  ·  Mantém premido um cartão para o mover  ·  Desliza para a direita para voltar";
            Ui.DrawTextAligned(g, hint, Ui.Caption, Theme.TextMuted, new RectangleF(0, H - 24, W, 18), StringAlignment.Center, StringAlignment.Center);
            PaintWindowControls(g);
        }

        void DrawGridTile(Graphics g, Page p, int idx, RectangleF rect, bool lifted, bool hover, bool fast = false)
        {
            EnsureRuntimeFor(journal, p);
            var rt = p.rt;
            if (rt == null) return;
            Ui.Shadow(g, rect, 6f, lifted ? 20f : 8f, lifted ? 50 : 28, lifted ? 8f : 4f, fast ? 3 : 5);
            int tw = Math.Max(64, (int)Math.Round(rect.Width)), th = Math.Max(48, (int)Math.Round(rect.Height));
            var thumb = rt.GetThumb(tw, th);
            using (var path = PageRenderer.RoundRect(rect, 6f))
            {
                var st = g.Save();
                g.SetClip(path);
                g.InterpolationMode = fast ? InterpolationMode.Bilinear : InterpolationMode.HighQualityBicubic;
                g.PixelOffsetMode = fast ? PixelOffsetMode.Half : PixelOffsetMode.HighQuality;
                g.DrawImage(thumb, rect);
                if (hover && !lifted)
                {
                    using (var b = new SolidBrush(Color.FromArgb(Theme.Dark ? 16 : 10, 255, 255, 255))) g.FillRectangle(b, rect);
                }
                g.Restore(st);
            }
            using (var path = PageRenderer.RoundRect(rect, 6f))
            using (var pen = new Pen(lifted || hover ? ColorMath.WithAlpha(Theme.Accent, lifted ? 230 : 150) : Theme.Border, lifted ? 2.5f : (hover ? 2f : 1f)))
                g.DrawPath(pen, path);
            var labelR = new RectangleF(rect.X, rect.Bottom + 8, rect.Width, 22);
            bool hasText = p.objects.Any(o => o.type == "text");
            string label = "Página " + (idx + 1) + (hasText ? "  ·  nota" : "");
            Ui.DrawTextAligned(g, label, Ui.Small, lifted ? Theme.Accent : (hover ? Theme.Text : Theme.TextMuted), labelR, StringAlignment.Center, StringAlignment.Center);
            if (lifted)
            {
                var badge = new RectangleF(rect.X + rect.Width / 2f - 44, rect.Y - 36, 88, 26);
                Ui.FillRound(g, badge, 13, Theme.Accent);
                Ui.DrawTextAligned(g, "a mover", Ui.Caption, Color.White, badge, StringAlignment.Center, StringAlignment.Center);
            }
        }

        // ------------------------------------------------------------ grid interactions
        int GridSlotAt(PointF p, bool includeAdd = false)
        {
            for (int i = 0; i < gridRects.Count; i++)
                if (!gridRects[i].IsEmpty && gridRects[i].Contains(p)) return i;
            return -1;
        }

        void GridMouseDown(MouseEventArgs e)
        {
            if (journal == null) return;
            int idx = GridSlotAt(e.Location);
            gridPressed = true; gridScrolling = false; gridCloseSwipe = false;
            gridPressedIdx = idx; gridDragIdx = -1; gridDragPoint = e.Location;
            gridPressStart = e.Location; gridPressStartTime = NowMs; gridScrollDragStart = gridScroll;
            viewDragging = true;
            if (idx >= 0) { gridHoverIdx = idx; gridLiftT = 0; }
        }

        void GridMouseMove(MouseEventArgs e)
        {
            if (!viewDragging || !gridPressed) return;
            gridDragPoint = e.Location;
            float dx = e.X - gridPressStart.X, dy = e.Y - gridPressStart.Y;
            if (gridLifting)
            {
                float startX, top; GridLayout(out startX, out top);
                int cols = GridCols();
                int n = journal.pages.Count;
                // nearest insertion slot in grid coordinates
                float gy = e.Y - gridScroll;
                int ins = -1; float best = float.MaxValue;
                for (int i = 0; i <= n; i++)
                {
                    float cx = startX + (i % cols) * (gridCardW + gridGap) + gridCardW / 2f;
                    float cy = top + (i / cols) * gridSpacing + gridCardH / 2f;
                    float d = (e.X - cx) * (e.X - cx) + (gy - cy) * (gy - cy) * 0.7f;
                    if (d < best) { best = d; ins = i; }
                }
                gridInsertIdx = ins;
                Invalidate();
                return;
            }
            if (!gridScrolling && !gridCloseSwipe)
            {
                if (dx > 14 && Math.Abs(dx) > Math.Abs(dy) * 1.4f && gridPressedIdx >= 0) { gridCloseSwipe = true; }
            }
            if (gridCloseSwipe)
            {
                Invalidate();
                return;
            }
            if (Math.Abs(dy) > 6 || Math.Abs(dx) > 6)
            {
                if (gridScrolling || Math.Abs(dy) > Math.Abs(dx) * 0.8f)
                {
                    if (gridPressedIdx >= 0 && Math.Abs(dy) < 18 && !gridScrolling) return; // still might be a long press
                    gridScrolling = true;
                    float startX, top; GridLayout(out startX, out top);
                    int cols = GridCols(); int rows = (int)Math.Ceiling(journal.pages.Count / (double)cols);
                    float contentH = rows * gridSpacing + 40;
                    float minScroll = Math.Min(0, ClientSize.Height - top - contentH - 20);
                    gridScrollTarget = Math.Max(minScroll, Math.Min(0, gridScrollDragStart + dy));
                    gridScroll = gridScrollTarget;
                    Invalidate();
                }
            }
        }

        void GridMouseUp(MouseEventArgs e)
        {
            if (!viewDragging) return;
            viewDragging = false;
            if (!gridPressed) return;
            gridPressed = false; gridScrolling = false;
            if (gridLifting)
            {
                gridLifting = false;
                int from = gridDragIdx, to = gridInsertIdx;
                if (from >= 0 && to >= 0)
                {
                    if (to > from) to--;
                    to = Math.Max(0, Math.Min(journal.pages.Count - 1, to));
                    if (from != to && from >= 0 && from < journal.pages.Count)
                    {
                        var pg = journal.pages[from];
                        journal.pages.RemoveAt(from);
                        journal.pages.Insert(to, pg);
                        Storage.TouchJournal(journal);
                        Sound.Pop(S.sound);
                        ShowToast("Página movida para a posição " + (to + 1));
                    }
                }
                gridDragIdx = -1; gridInsertIdx = -1;
                gridHoverIdx = -1;
                SaveNow();
                Invalidate();
                return;
            }
            if (gridCloseSwipe)
            {
                if (e.X - gridPressStart.X > 90) EnterJournal(journal);
                gridCloseSwipe = false;
                Invalidate();
                return;
            }
            if (gridPressedIdx >= 0 && Math.Abs(e.X - gridPressStart.X) < 8 && Math.Abs(e.Y - gridPressStart.Y) < 8)
            {
                if (gridPressedIdx < journal.pages.Count) OpenCanvas(journal, journal.pages[gridPressedIdx], true);
            }
            gridPressedIdx = -1;
            gridLiftT = 0;
            Invalidate();
        }

        void GridHover(Point p)
        {
            int idx = GridSlotAt(p);
            if (idx != gridHoverIdx) { gridHoverIdx = idx; Invalidate(); }
            Cursor = idx >= 0 ? Cursors.Hand : Cursors.Default;
        }

        void GridWheel(MouseEventArgs e)
        {
            gridScrollTarget += -e.Delta * 0.55f;
            Invalidate();
        }

        void GridTick()
        {
            if (!gridPressed || gridLifting || gridScrolling || gridCloseSwipe) return;
            if (gridPressedIdx < 0) return;
            if (NowMs - gridPressStartTime > 420)
            {
                gridLifting = true; gridDragIdx = gridPressedIdx; gridInsertIdx = gridPressedIdx;
                Sound.Tick(S.sound);
                Invalidate();
            }
        }

        bool GridKeyDown(KeyEventArgs e)
        {
            switch (e.KeyCode)
            {
                case Keys.Up: gridScrollTarget -= 120; return true;
                case Keys.Down: gridScrollTarget += 120; return true;
                case Keys.PageUp: gridScrollTarget -= ClientSize.Height * 0.7f; return true;
                case Keys.PageDown: gridScrollTarget += ClientSize.Height * 0.7f; return true;
                case Keys.N: AddPageAndOpen(); return true;
                case Keys.Left: EnterJournal(journal); return true;
            }
            return false;
        }

        void OpenCanvasFromGrid(int idx)
        {
            if (journal == null || idx < 0 || idx >= journal.pages.Count) return;
            OpenCanvas(journal, journal.pages[idx], true);
        }

        void ButterflyRightClick(MouseEventArgs e) { }
        void GridRightClick(MouseEventArgs e) { }
        void ButterflyDoubleClick(MouseEventArgs e) { }
        void GridDoubleClick(MouseEventArgs e) { }
    }
}
