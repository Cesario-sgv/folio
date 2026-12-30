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
        int shelfIndex;
        float shelfPos, shelfTarget;
        bool shelfDragging;
        int shelfPressedCard = -1;
        int shelfDownIndex = -1;
        float shelfDragStartPos, shelfDragLastX, shelfDragLastT, shelfDragVel;
        float shelfSpacing = 300f;
        List<RectangleF> shelfCardRects = new List<RectangleF>();
        RectangleF shelfNewCardRect;

        public Journal SelectedJournal
        {
            get
            {
                if (lib.journals.Count == 0) return null;
                return lib.journals[Math.Max(0, Math.Min(lib.journals.Count - 1, shelfIndex))];
            }
        }

        bool StepShelfAnimations(float dt)
        {
            if (shelfDragging) return false;
            return false; // shelfPos is stepped by StepAnimations
        }

        void ShelfLayout(out float coverW, out float coverH, out float cx, out float cy)
        {
            float W = ClientSize.Width, H = ClientSize.Height;
            float top = 86f, info = 176f, bottomPad = 18f;
            float avail = Math.Max(190f, H - top - info - bottomPad);
            coverH = Math.Min(338f, Math.Min(avail * 0.98f, (W - 140f) * 0.5f));
            coverW = coverH * 0.75f;
            cx = W / 2f;
            cy = top + avail / 2f;
            shelfSpacing = coverW + Math.Max(40f, coverW * 0.2f);
        }

        RectangleF ShelfCardRect(int i, float coverW, float coverH, float cx, float cy, out float scale)
        {
            float off = i - shelfPos;
            scale = 1f - 0.17f * Math.Min(1.7f, Math.Abs(off));
            float w = coverW * scale, h = coverH * scale;
            float x = cx + off * shelfSpacing - w / 2f;
            float y = cy - h / 2f + Math.Abs(off) * 6f;
            return new RectangleF(x, y, w, h);
        }

        void PaintShelf(Graphics g)
        {
            float W = ClientSize.Width, H = ClientSize.Height;
            Ui.Backdrop(g, ClientSize.Width, ClientSize.Height, 0.06f, true);
            bool moving = shelfDragging || Math.Abs(shelfPos - shelfTarget) > 0.002f;

            // --- header ---
            var brand = new RectangleF(28, 20, 34, 34);
            Ui.FillRound(g, brand, 10, Theme.Accent);
            using (var pen = new Pen(Color.White, 2.4f))
            {
                pen.StartCap = pen.EndCap = LineCap.Round;
                g.DrawBezier(pen, brand.X + 8, brand.Y + 24, brand.X + 12, brand.Y + 7, brand.X + 18, brand.Y + 27, brand.X + 26, brand.Y + 9);
            }
            Ui.DrawText(g, "Folio", Ui.F(21, true), Theme.Text, 72, 24);
            Ui.DrawText(g, "cadernos de esboço", Ui.Small, Theme.TextMuted, 128, 32);
            float ctrlLeft = W - 122f;
            var impR = new RectangleF(ctrlLeft - 6 - 42 * 3, 16, 40, 40);
            var helpR = new RectangleF(ctrlLeft - 6 - 42 - 42, 16, 40, 40);
            var setR = new RectangleF(ctrlLeft - 6 - 42, 16, 40, 40);
            Ui.DrawIconButton(g, impR, "upload", Hov("shelf-import"), Prs("shelf-import"));
            Ui.DrawIconButton(g, helpR, "help", Hov("shelf-help"), Prs("shelf-help"));
            Ui.DrawIconButton(g, setR, "settings", Hov("shelf-settings"), Prs("shelf-settings"));
            Hot("shelf-import", impR, () => ImportJournalFromFile(null));
            Hot("shelf-help", helpR, () => OpenHelp());
            Hot("shelf-settings", setR, () => OpenSettings());

            if (lib.journals.Count == 0)
            {
                PaintShelfEmpty(g);
                PaintWindowControls(g);
                return;
            }

            float coverW, coverH, cx, cy;
            ShelfLayout(out coverW, out coverH, out cx, out cy);
            shelfCardRects.Clear();
            for (int i = 0; i < lib.journals.Count; i++) shelfCardRects.Add(RectangleF.Empty);

            // draw farthest first for natural overlap
            var order = Enumerable.Range(0, lib.journals.Count + 1)
                .OrderByDescending(i => Math.Abs(i - shelfPos))
                .ToList();
            foreach (int i in order)
            {
                float sc;
                RectangleF r;
                if (i < lib.journals.Count)
                {
                    r = ShelfCardRect(i, coverW, coverH, cx, cy, out sc);
                    shelfCardRects[i] = r;
                }
                else
                {
                    float off = i - shelfPos;
                    sc = 1f - 0.17f * Math.Min(1.7f, Math.Abs(off));
                    float w = coverW * sc, h = coverH * sc;
                    r = new RectangleF(cx + off * shelfSpacing - w / 2f, cy - h / 2f + Math.Abs(off) * 6f, w, h);
                    shelfNewCardRect = r;
                }
                float dist = Math.Abs(i - shelfPos);
                if (r.Right < -120 || r.X > W + 120) continue; // off-screen, skip work

                float alpha = (float)Math.Max(0.28, 1.0 - dist * 0.20);
                int ai = (int)(255 * alpha);
                float tilt = (float)Math.Max(-10.0, Math.Min(10.0, (i - shelfPos) * -5.2));
                float lift = (float)(-6.0 * Math.Max(0.0, 1.0 - Math.Min(1.0, dist)));

                var state = g.Save();
                float cxCard = r.X + r.Width / 2f;
                float cyCard = r.Y + r.Height / 2f;
                g.TranslateTransform(cxCard, cyCard + lift);
                g.RotateTransform(tilt);
                g.TranslateTransform(-cxCard, -cyCard);

                if (i == lib.journals.Count)
                {
                    DrawNewJournalCard(g, r, sc, ai);
                }
                else
                {
                    var j = lib.journals[i];
                    // shadow only for near cards (fewer layers while sliding keeps the frame light)
                    if (dist < 1.6f)
                        Ui.Shadow(g, r, r.Width * 0.04f, i == shelfIndex ? 14f : 7f, i == shelfIndex ? 40 : 22, 5f, moving ? 3 : 5);
                    PageRenderer.DrawCover(g, j, r, moving);
                    if (dist > 0.25f)
                    {
                        int veilA = (int)(Math.Min(95, 75 * dist));
                        using (var veil = new SolidBrush(Color.FromArgb(veilA, Theme.Dark ? 10 : 237, Theme.Dark ? 10 : 235, Theme.Dark ? 10 : 230)))
                        using (var p = PageRenderer.RoundRect(r, r.Width * 0.035f)) g.FillPath(veil, p);
                    }
                    // subtle rim highlight on focused card
                    if (dist < 0.35f)
                    {
                        using (var p = PageRenderer.RoundRect(RectangleF.Inflate(r, -1, -1), r.Width * 0.035f))
                        using (var pen = new Pen(Color.FromArgb(55, 255, 255, 255), 1.2f)) g.DrawPath(pen, p);
                    }
                    if (sc > 0.84f)
                    {
                        string nm = Ui.Truncate(j.name, 22);
                        var nr = new RectangleF(r.X - 40, r.Bottom + 10, r.Width + 80, 22);
                        Ui.DrawTextAligned(g, nm, Ui.SmallBold, Color.FromArgb((int)(220 * alpha), Theme.Text), nr, StringAlignment.Center, StringAlignment.Center);
                    }
                }
                g.Restore(state);
            }

            // --- info for selected journal ---
            var sel = SelectedJournal;
            var cardRect = shelfCardRects[Math.Max(0, Math.Min(lib.journals.Count - 1, shelfIndex))];
            float infoY = Math.Min(H - 128, cardRect.Bottom + 44);
            infoY = Math.Max(infoY, cy + coverH / 2f + 30);
            infoY = Math.Min(infoY, H - 152);
            Ui.DrawTextAligned(g, sel.name, Ui.F(21, true), Theme.Text, new RectangleF(80, infoY, W - 160, 30), StringAlignment.Center, StringAlignment.Center);
            Ui.DrawTextAligned(g, sel.pages.Count + (sel.pages.Count == 1 ? " página" : " páginas") + "  ·  Capa " + Covers.Label(sel.cover),
                Ui.Small, Theme.TextMuted, new RectangleF(80, infoY + 30, W - 160, 20), StringAlignment.Center, StringAlignment.Center);

            float by = infoY + 62;
            float totalW = 122 + 12 + 3 * 44 + 2 * 10;
            float bx = cx - totalW / 2f;
            var openR = new RectangleF(bx, by, 122, 42);
            Ui.DrawButton(g, openR, "Abrir", BtnStyle.Primary, Hov("shelf-open"), Prs("shelf-open"));
            Hot("shelf-open", openR, () => OpenJournal(sel));
            float ix = bx + 122 + 12;
            var editR = new RectangleF(ix, by, 44, 42); ix += 54;
            var coverR = new RectangleF(ix, by, 44, 42); ix += 54;
            var moreR = new RectangleF(ix, by, 44, 42);
            Ui.DrawIconButton(g, editR, "edit", Hov("shelf-edit"), Prs("shelf-edit"));
            Ui.DrawIconButton(g, coverR, "palette", Hov("shelf-cover"), Prs("shelf-cover"));
            Ui.DrawIconButton(g, moreR, "more", Hov("shelf-more"), Prs("shelf-more"));
            Hot("shelf-edit", editR, () => RenameJournal(sel));
            Hot("shelf-cover", coverR, () => OpenCoverSheet(sel));
            Hot("shelf-more", moreR, () => OpenJournalMenu(sel));

            // --- hint / pager ---
            string hint = "Arrasta para navegar  ·  Clica para abrir";
            Ui.DrawTextAligned(g, hint, Ui.Caption, Theme.TextMuted, new RectangleF(0, H - 30, W, 18), StringAlignment.Center, StringAlignment.Center);
            // dots
            if (lib.journals.Count > 1 && lib.journals.Count <= 12)
            {
                float dw = 8, gap = 8; float total = lib.journals.Count * dw + (lib.journals.Count - 1) * gap;
                float dx = cx - total / 2f + 0; float dy = H - 46;
                float prog = Math.Max(0, Math.Min(lib.journals.Count - 1, shelfPos));
                for (int i = 0; i < lib.journals.Count; i++)
                {
                    float active = Math.Max(0f, 1f - Math.Abs(i - prog));
                    using (var b = new SolidBrush(Color.FromArgb((int)(60 + 160 * active), Theme.Text)))
                        g.FillEllipse(b, dx + i * (dw + gap) - (active > 0.5f ? 1 : 0), dy - (active > 0.5f ? 1 : 0), dw + (active > 0.5f ? 2 : 0), dw + (active > 0.5f ? 2 : 0));
                }
            }
            PaintWindowControls(g);
        }

        void DrawNewJournalCard(Graphics g, RectangleF r, float sc, int alpha)
        {
            bool hov = Hov("shelf-new") || shelfPressedCard == lib.journals.Count;
            Color fill = Color.FromArgb(hov || shelfPressedCard == lib.journals.Count ? 190 : 120, Theme.Surface);
            Ui.FillRound(g, r, r.Width * 0.035f, fill);
            using (var p = PageRenderer.RoundRect(RectangleF.Inflate(r, -1, -1), r.Width * 0.035f))
            using (var pen = new Pen(Color.FromArgb(120, Theme.TextMuted), 1.6f) { DashStyle = DashStyle.Dash })
                g.DrawPath(pen, p);
            float c = r.Width * 0.22f;
            var cr = new RectangleF(r.X + r.Width / 2f - c, r.Y + r.Height / 2f - c - 12, c * 2, c * 2);
            Ui.FillRound(g, cr, c, Color.FromArgb(50, Theme.Accent));
            Ui.Icon(g, "plus", new RectangleF(cr.X + c * 0.5f, cr.Y + c * 0.5f, c, c), Theme.Accent, 2.4f);
            Ui.DrawTextAligned(g, "Novo diário", Ui.BodyBold, Theme.Text, new RectangleF(r.X, cr.Bottom + 12, r.Width, 24), StringAlignment.Center, StringAlignment.Center);
            Ui.DrawTextAligned(g, "Cria um caderno", Ui.Caption, Theme.TextMuted, new RectangleF(r.X, cr.Bottom + 34, r.Width, 18), StringAlignment.Center, StringAlignment.Center);
        }

        void PaintShelfEmpty(Graphics g)
        {
            float W = ClientSize.Width, H = ClientSize.Height;
            float cw = 250, ch = 330; float cx = W / 2f, cy = H * 0.44f;
            var r = new RectangleF(cx - cw / 2, cy - ch / 2, cw, ch);
            Ui.Shadow(g, r, 12, 18, 38);
            using (var b = new SolidBrush(Theme.Surface))
            using (var p = PageRenderer.RoundRect(r, 12)) g.FillPath(b, p);
            using (var p = PageRenderer.RoundRect(RectangleF.Inflate(r, -1, -1), 12))
            using (var pen = new Pen(Color.FromArgb(110, Theme.TextMuted), 1.6f) { DashStyle = DashStyle.Dash }) g.DrawPath(pen, p);
            Ui.Icon(g, "plus", new RectangleF(cx - 26, cy - 66, 52, 52), Theme.Accent, 2.6f);
            Ui.DrawTextAligned(g, "Cria o teu primeiro diário", Ui.H2, Theme.Text, new RectangleF(cx - 220, cy + 2, 440, 28), StringAlignment.Center, StringAlignment.Center);
            Ui.DrawTextAligned(g, "Um caderno para desenhar, escrever e pensar.", Ui.Body, Theme.TextMuted, new RectangleF(cx - 240, cy + 32, 480, 24), StringAlignment.Center, StringAlignment.Center);
            var br = new RectangleF(cx - 172, cy + 74, 164, 44);
            Ui.DrawButton(g, br, "Novo diário", BtnStyle.Primary, Hov("shelf-empty-new"), Prs("shelf-empty-new"), true, "plus");
            Hot("shelf-empty-new", br, () => CreateNewJournal());
            var ir = new RectangleF(cx + 8, cy + 74, 164, 44);
            Ui.DrawButton(g, ir, "Carregar diário", BtnStyle.Secondary, Hov("shelf-empty-import"), Prs("shelf-empty-import"), true, "upload");
            Hot("shelf-empty-import", ir, () => ImportJournalFromFile(null));
        }

        // ------------------------------------------------------------ shelf interactions
        void ShelfMouseDown(MouseEventArgs e)
        {
            shelfPressedCard = -1;
            PointF p = e.Location;
            for (int i = 0; i < shelfCardRects.Count; i++)
                if (!shelfCardRects[i].IsEmpty && RectangleF.Inflate(shelfCardRects[i], 6, 6).Contains(p)) { shelfPressedCard = i; break; }
            if (shelfPressedCard < 0 && lib.journals.Count > 0 && !shelfNewCardRect.IsEmpty && RectangleF.Inflate(shelfNewCardRect, 6, 6).Contains(p))
                shelfPressedCard = lib.journals.Count;
            float coverW, coverH, cx, cy; ShelfLayout(out coverW, out coverH, out cx, out cy);
            shelfDragStartPos = shelfPos; shelfDragLastX = e.X; shelfDragLastT = NowMs; shelfDragVel = 0;
            shelfDragging = false; viewDragging = true;
            shelfDownIndex = shelfIndex;
            // pressing another diary starts the slide right away (feels immediate, not stuck)
            if (shelfPressedCard >= 0 && shelfPressedCard < lib.journals.Count && shelfPressedCard != shelfIndex)
                SetShelfIndex(shelfPressedCard);
        }

        void ShelfMouseMove(MouseEventArgs e)
        {
            if (!viewDragging) return;
            float dx = e.X - dragStartScreen.X;
            if (!shelfDragging && Math.Abs(dx) > 8) shelfDragging = true;
            if (shelfDragging)
            {
                float coverW, coverH, cx, cy; ShelfLayout(out coverW, out coverH, out cx, out cy);
                float np = shelfDragStartPos - dx / shelfSpacing;
                float maxP = Math.Max(0, lib.journals.Count - 1);
                shelfPos = Math.Max(-0.25f, Math.Min(maxP + 0.25f, np));
                shelfTarget = shelfPos;
                float dt = Math.Max(0.001f, (NowMs - shelfDragLastT) / 1000f);
                shelfDragVel = -(e.X - shelfDragLastX) / dt / shelfSpacing; // index units per second
                shelfDragLastX = e.X; shelfDragLastT = NowMs;
                Invalidate();
            }
        }

        void ShelfMouseUp(MouseEventArgs e)
        {
            if (!viewDragging) return;
            viewDragging = false;
            if (lib.journals.Count == 0) { shelfPressedCard = -1; return; }
            if (shelfDragging)
            {
                shelfDragging = false;
                float inertia = Math.Max(-1.6f, Math.Min(1.6f, shelfDragVel * 0.18f));
                float target = shelfPos + inertia;
                int idx = Math.Max(0, Math.Min(lib.journals.Count - 1, (int)Math.Round(target)));
                // if the flick was strong, allow jumping one extra card in that direction
                if (Math.Abs(inertia) > 0.55f)
                {
                    int dir = Math.Sign(inertia);
                    int flickIdx = Math.Max(0, Math.Min(lib.journals.Count - 1, shelfIndex + dir));
                    if (Math.Abs(flickIdx - shelfPos) < Math.Abs(idx - shelfPos) + 0.6f) idx = flickIdx;
                }
                SetShelfIndex(idx);
                if (lib.journals.Count > 0) lib.settings.lastJournalId = lib.journals[idx].id;
                return;
            }
            int card = shelfPressedCard; shelfPressedCard = -1;
            int downIdx = shelfDownIndex; shelfDownIndex = -1;
            if (card == lib.journals.Count) { CreateNewJournal(); return; }
            if (card >= 0 && card < lib.journals.Count)
            {
                if (card == downIdx) OpenJournal(lib.journals[card]);
                else SetShelfIndex(card);
            }
        }

        void SetShelfIndex(int idx)
        {
            if (lib.journals.Count == 0) return;
            idx = Math.Max(0, Math.Min(lib.journals.Count - 1, idx));
            if (idx != shelfIndex) Sound.Tick(S.sound);
            shelfIndex = idx; shelfTarget = idx;
            lib.selectedJournalId = lib.journals[idx].id;
            saveDueAt = NowSec + 0.4f;
            Invalidate();
        }

        bool ShelfKeyDown(KeyEventArgs e)
        {
            switch (e.KeyCode)
            {
                case Keys.Left: SetShelfIndex(shelfIndex - 1); return true;
                case Keys.Right: SetShelfIndex(shelfIndex + 1); return true;
                case Keys.Home: SetShelfIndex(0); return true;
                case Keys.End: SetShelfIndex(lib.journals.Count - 1); return true;
                case Keys.Enter:
                    if (SelectedJournal != null) OpenJournal(SelectedJournal); return true;
                case Keys.N: CreateNewJournal(); return true;
                case Keys.E: if (SelectedJournal != null) RenameJournal(SelectedJournal); return true;
                case Keys.Delete: if (SelectedJournal != null) DeleteJournalFlow(SelectedJournal); return true;
            }
            return false;
        }

        void ShelfMouseWheel(MouseEventArgs e)
        {
            if (e.Delta == 0) return;
            int step = Math.Abs(e.Delta) >= 120 ? Math.Sign(e.Delta) : Math.Sign(e.Delta);
            if (shelfTarget == shelfIndex) SetShelfIndex(shelfIndex - step);
            else SetShelfIndex((int)Math.Round(shelfTarget) - step);
        }

        void ShelfCursor(Point p)
        {
            bool over = false;
            foreach (var r in shelfCardRects) if (!r.IsEmpty && RectangleF.Inflate(r, 6, 6).Contains(p)) { over = true; break; }
            if (!shelfNewCardRect.IsEmpty && RectangleF.Inflate(shelfNewCardRect, 6, 6).Contains(p)) over = true;
            Cursor = over ? Cursors.Hand : Cursors.Default;
        }

        // ------------------------------------------------------------ shelf actions
        void CreateNewJournal()
        {
            int n = lib.journals.Count + 1;
            string name = Prompt("Novo diário", "Nome do diário", "Diário " + n);
            if (name == null) return;
            var j = Storage.CreateJournal(lib, name, Covers.Names[(n - 1) % Covers.Names.Length]);
            var p = Storage.CreatePage(j.defaultTemplate);
            j.pages.Add(p);
            EnsureRuntimeFor(j, p);
            MarkPageDirty(p);
            shelfIndex = lib.journals.Count - 1;
            shelfPos = shelfIndex; shelfTarget = shelfIndex;
            lib.settings.lastJournalId = j.id;
            SaveNow();
            Sound.Pop(S.sound);
            ShowToast("Diário criado");
            Invalidate();
        }

        void RenameJournal(Journal j)
        {
            string name = Prompt("Renomear diário", "Nome", j.name);
            if (name == null || name.Trim().Length == 0) return;
            j.name = name.Trim();
            Storage.TouchJournal(j);
            SaveNow();
            Invalidate();
        }

        void DeleteJournalFlow(Journal j)
        {
            string extra = j.pages.Count > 0 ? " As " + j.pages.Count + " páginas vão com ele." : "";
            bool ok = Confirm("Eliminar diário", "Eliminar «" + j.name + "»?" + extra + " Podes recuperá-lo durante 30 dias em Definições › Eliminados recentemente.", "Eliminar", true);
            if (!ok) return;
            dirtyPages.Clear();
            foreach (var p in j.pages) if (p.rt != null) dirtyPages[p] = j;
            SaveNow(false);
            dirtyPages.Clear();
            Storage.DeleteJournal(lib, j);
            if (journal == j) journal = null;
            int idx = Math.Max(0, Math.Min(lib.journals.Count - 1, shelfIndex));
            shelfIndex = lib.journals.Count == 0 ? 0 : idx;
            shelfPos = shelfTarget = shelfIndex;
            SaveNow();
            Sound.Tock(S.sound);
            ShowToast("Diário movido para Eliminados recentemente");
            Invalidate();
        }

        void DuplicateJournal(Journal j)
        {
            var copy = Storage.DuplicateJournal(lib, j);
            shelfIndex = lib.journals.IndexOf(copy);
            shelfTarget = shelfIndex;
            SaveNow();
            ShowToast("Diário duplicado");
            Invalidate();
        }

        void MoveJournal(Journal j, int dir)
        {
            int i = lib.journals.IndexOf(j);
            int t = i + dir;
            if (i < 0 || t < 0 || t >= lib.journals.Count) return;
            lib.journals.RemoveAt(i);
            lib.journals.Insert(t, j);
            shelfIndex = t; shelfTarget = t;
            Sound.Tick(S.sound);
            SaveNow();
            Invalidate();
        }

        void OpenJournal(Journal j)
        {
            if (j == null) return;
            journal = j;
            lib.settings.lastJournalId = j.id;
            lib.selectedJournalId = j.id;
            view = ViewKind.Butterfly;
            spread = 0; spreadTarget = 0; openT = ReduceMotion ? 1f : 0f;
            Sound.Pop(S.sound);
            if (j.pages.Count == 0) { var np = Storage.CreatePage(j.defaultTemplate); j.pages.Add(np); EnsureRuntimeFor(j, np); MarkPageDirty(np); }
            EnsureRuntimeFor(j, j.pages[0]);
            if (j.pages.Count > 1) EnsureRuntimeFor(j, j.pages[1]);
            saveDueAt = NowSec + 0.3f;
            Invalidate();
        }

        void GoShelf()
        {
            if (view == ViewKind.Canvas) { SavePageNow(); }
            view = ViewKind.Shelf;
            if (journal != null)
            {
                int i = lib.journals.IndexOf(journal);
                if (i >= 0) { shelfIndex = i; shelfTarget = i; shelfPos = i; }
            }
            SaveNow();
            Invalidate();
        }

        void ShelfRightClick(MouseEventArgs e) { }
    }
}
