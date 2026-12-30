using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using Folio.Core;

namespace Folio.UI
{
    public class Hot
    {
        public string Id;
        public RectangleF Rect;
        public Action Click;
        public bool Enabled = true;
        public object Tag;
    }

    /// <summary>Base class for borderless modal sheets with custom painting and hot-region hit testing.</summary>
    public class Sheet : Form
    {
        protected readonly MainForm App;
        protected readonly List<Hot> hots = new List<Hot>();
        protected string hoverId, pressId;
        public string SheetTitle;
        protected float HeaderH = 60f;
        protected bool dragging; Point dragOffset;

        public Sheet(MainForm app, string title, int w, int h)
        {
            App = app; SheetTitle = title;
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.Manual;
            ClientSize = new Size(w, h);
            DoubleBuffered = true;
            KeyPreview = true;
            BackColor = Theme.Tray;
            Font = Ui.Body;
            Text = title;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
            try { Icon = app != null ? app.Icon : null; } catch { }
        }

        protected override void OnLoad(EventArgs e)
        {
            base.OnLoad(e);
            try
            {
                using (var p = PageRenderer.RoundRect(new RectangleF(0, 0, Width, Height), 14)) Region = new Region(p);
            }
            catch { }
            if (Owner != null)
            {
                var wa = Owner.Bounds;
                Location = new Point(wa.Left + (wa.Width - Width) / 2, wa.Top + (wa.Height - Height) / 2);
            }
            else
            {
                var wa = Screen.FromPoint(Cursor.Position).WorkingArea;
                Location = new Point(wa.Left + (wa.Width - Width) / 2, wa.Top + (wa.Height - Height) / 2);
            }
        }

        protected virtual bool DrawHeader { get { return true; } }
        protected virtual bool CloseOnEscape { get { return true; } }
        protected virtual bool FooterCloseButton { get { return false; } }
        protected virtual string HeaderTitle { get { return SheetTitle; } }

        protected bool Hov(string id) { return hoverId == id && pressId != id; }
        protected bool Prs(string id) { return pressId == id && hoverId == id; }

        protected void AddHot(string id, RectangleF rect, Action click, bool enabled = true, object tag = null)
        {
            hots.Add(new Hot { Id = id, Rect = rect, Click = click, Enabled = enabled, Tag = tag });
        }

        protected Hot HotAt(PointF p)
        {
            for (int i = hots.Count - 1; i >= 0; i--)
                if (hots[i].Rect.Contains(p)) return hots[i];
            return null;
        }

        protected Hot HotById(string id)
        {
            foreach (var h in hots) if (h.Id == id) return h;
            return null;
        }

        protected Color SheetBg { get { return Theme.Dark ? Color.FromArgb(0x24, 0x23, 0x22) : Color.FromArgb(0xFA, 0xF8, 0xF4); } }

        protected override void OnPaint(PaintEventArgs e)
        {
            hots.Clear();
            var g = e.Graphics;
            Ui.Quality(g);
            g.Clear(SheetBg);
            using (var b = new SolidBrush(SheetBg)) g.FillRectangle(b, 0, 0, Width, Height);
            if (DrawHeader)
            {
                Ui.DrawText(g, HeaderTitle, Ui.H2, Theme.Text, 24, (HeaderH - 24) / 2f - 1);
                var r = new RectangleF(Width - 52, (HeaderH - 36) / 2f, 36, 36);
                bool hov = hoverId == "sheet-close";
                if (hov) Ui.FillRound(g, r, 10, Color.FromArgb(Theme.Dark ? 34 : 20, 0, 0, 0));
                Ui.Icon(g, "close", new RectangleF(r.X + 9, r.Y + 9, 18, 18), Theme.Text, 2f);
                AddHot("sheet-close", r, Close);
                using (var pen = new Pen(Theme.Border, 1f)) g.DrawLine(pen, 0, HeaderH - 1, Width, HeaderH - 1);
            }
            PaintContent(g);
            using (var pen = new Pen(Theme.BorderStrong, 1f)) g.DrawRectangle(pen, 0, 0, Width - 1, Height - 1);
            if (pressId != null)
            {
                var h = HotById(pressId);
                if (h != null && h.Enabled) Ui.DrawIconButton(g, h.Rect, h.Id, false, true, false, 1f, Color.FromArgb(120, Theme.Text));
            }
        }

        protected virtual void PaintContent(Graphics g) { }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            if (dragging && e.Button == MouseButtons.Left)
            {
                Location = new Point(Cursor.Position.X - dragOffset.X, Cursor.Position.Y - dragOffset.Y);
                return;
            }
            var h = HotAt(e.Location);
            string id = h != null && h.Enabled ? h.Id : null;
            if (id != hoverId) { hoverId = id; Cursor = id != null && id != "sheet" ? Cursors.Hand : Cursors.Default; Invalidate(); }
            OnSheetMouseMove(e, h);
        }

        protected virtual void OnSheetMouseMove(MouseEventArgs e, Hot hot) { }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button != MouseButtons.Left) return;
            var h = HotAt(e.Location);
            if (h != null)
            {
                if (!h.Enabled) return;
                pressId = h.Id; Invalidate();
                return;
            }
            if (OnSheetMouseDown(e)) return;
            if (e.Y < HeaderH + 8)
            {
                dragging = true;
                dragOffset = new Point(Cursor.Position.X - Left, Cursor.Position.Y - Top);
                Capture = true;
            }
        }

        protected virtual bool OnSheetMouseDown(MouseEventArgs e) { return false; }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            if (dragging) { dragging = false; Capture = false; return; }
            if (pressId != null)
            {
                string id = pressId; pressId = null;
                var h = HotById(id);
                var up = HotAt(e.Location);
                Invalidate();
                if (h != null && up != null && up.Id == id && h.Enabled)
                {
                    if (OnHotClick(h)) return;
                    if (h.Click != null) h.Click();
                    if (!IsDisposed) Invalidate();
                }
                else OnSheetMouseUp(e);
                return;
            }
            OnSheetMouseUp(e);
        }

        protected virtual bool OnHotClick(Hot h) { return false; }
        protected virtual void OnSheetMouseUp(MouseEventArgs e) { }

        protected override void OnMouseWheel(MouseEventArgs e)
        {
            base.OnMouseWheel(e);
            OnSheetWheel(e);
        }
        protected virtual void OnSheetWheel(MouseEventArgs e) { }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            if (e.KeyCode == Keys.Escape && CloseOnEscape) { e.Handled = true; Close(); return; }
            if (OnSheetKeyDown(e)) { e.Handled = true; }
        }
        protected virtual bool OnSheetKeyDown(KeyEventArgs e) { return false; }

        protected TextBox MakeTextBox(string text, bool multiline, int maxLength = 4000)
        {
            var tb = new TextBox
            {
                Text = text ?? "", Multiline = multiline, BorderStyle = BorderStyle.None, BackColor = Theme.Dark ? Color.FromArgb(0x15, 0x14, 0x13) : Color.White,
                ForeColor = Theme.Text, Font = multiline ? Ui.F(17f) : Ui.F(16f), MaxLength = maxLength
            };
            if (multiline) { tb.AcceptsReturn = true; tb.ScrollBars = ScrollBars.Vertical; }
            Controls.Add(tb);
            return tb;
        }

        protected void SetExactDialogResult(DialogResult r) { DialogResult = r; Close(); }
    }
}
