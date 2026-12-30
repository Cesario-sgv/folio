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
    // ===================================================================== Text editor
    public class TextEditorSheet : Sheet
    {
        readonly PageObject o; readonly bool isNew;
        readonly TextBox tb;
        string style; Color color; string error;
        public bool Saved;
        static readonly string[] Styles = { "Title", "Body", "Bullet", "Checkbox" };

        public TextEditorSheet(MainForm app, PageObject o, bool isNew) : base(app, isNew ? "Novo texto" : "Editar texto", 640, 500)
        {
            this.o = o; this.isNew = isNew;
            style = string.IsNullOrEmpty(o.style) ? "Body" : o.style;
            if (Array.IndexOf(Styles, style) < 0) style = "Body";
            color = ColorMath.Hex(string.IsNullOrEmpty(o.color) ? "#2B2B2E" : o.color);
            tb = MakeTextBox(o.text ?? "", true, 4000);
            tb.Location = new Point(36, 134);
            tb.Size = new Size(568, 180);
            tb.ShortcutsEnabled = true;
            Shown += (s, e) => { tb.Focus(); tb.Select(tb.TextLength, 0); };
        }

        protected override bool OnSheetKeyDown(KeyEventArgs e)
        {
            if (e.KeyCode == Keys.Enter && e.Control) { Accept(); return true; }
            return false;
        }

        protected override bool OnSheetMouseDown(MouseEventArgs e) { return false; }

        protected override void PaintContent(Graphics g)
        {
            int y = (int)tb.Top;
            // style pills
            Ui.DrawText(g, "Estilo", Ui.SmallBold, Theme.TextMuted, 28, 70);
            float x = 28;
            for (int i = 0; i < Styles.Length; i++)
            {
                string st = Styles[i];
                float w = Ui.Measure(g, MainForm.StyleLabel(st), Ui.SmallBold).Width + 28f;
                var r = new RectangleF(x, 92, w, 32);
                bool sel = style == st;
                string id = "te-style-" + i;
                Ui.FillRound(g, r, 16, sel ? Theme.Accent : (Hov(id) || Prs(id) ? Theme.SurfaceAlt : ColorMath.Mix(Theme.SurfaceAlt, Theme.Surface, 0.4f)));
                Ui.DrawTextAligned(g, MainForm.StyleLabel(st), Ui.SmallBold, sel ? Color.White : Theme.Text, r, StringAlignment.Center, StringAlignment.Center);
                AddHot(id, r, () => { style = st; tb.Focus(); Invalidate(); });
                x += w + 8;
            }
            // colour dots
            Ui.DrawText(g, "Cor", Ui.SmallBold, Theme.TextMuted, 446, 70);
            var pal = App.Palette();
            for (int i = 0; i < pal.Count && i < 6; i++)
            {
                var r = new RectangleF(446 + i * 28, 96, 22, 22);
                string id = "te-col-" + i;
                if (Hov(id) || Prs(id)) { using (var b = new SolidBrush(Color.FromArgb(36, Theme.Text))) g.FillEllipse(b, r.X - 4, r.Y - 4, 30, 30); }
                using (var b = new SolidBrush(pal[i])) g.FillEllipse(b, r);
                using (var pen = new Pen(Color.FromArgb(80, Theme.Text), 1.2f)) g.DrawEllipse(pen, r);
                bool sel = pal[i].ToArgb() == color.ToArgb();
                if (sel) { using (var pen = new Pen(Theme.Accent, 2.4f)) g.DrawEllipse(pen, r.X - 3, r.Y - 3, r.Width + 6, r.Height + 6); }
                var c = pal[i];
                AddHot(id, r, () => { color = c; tb.Focus(); Invalidate(); });
            }

            // text box frame
            var frame = new RectangleF(24, 128, 592, 192);
            Ui.FillRound(g, frame, 12, Theme.Dark ? Color.FromArgb(0x15, 0x14, 0x13) : Color.White);
            Ui.StrokeRound(g, frame, 12, Theme.Accent, 1.8f);
            if (string.IsNullOrEmpty(tb.Text) && !tb.Focused)
                Ui.DrawText(g, "Escreve aqui…", Ui.Body, ColorMath.WithAlpha(Theme.TextMuted, 140), 40, 138);

            Ui.DrawText(g, StyleHint(style), Ui.Caption, error != null ? Theme.Destructive : Theme.TextMuted, 28, 334);
            if (error != null) Ui.DrawText(g, error, Ui.Caption, Theme.Destructive, 28, 354);
            else Ui.DrawText(g, "Ctrl+Enter para concluir  ·  Esc para cancelar", Ui.Caption, Theme.TextMuted, 28, 354);

            // preview strip
            var pv = new RectangleF(24, 384, 592, 50);
            Ui.FillRound(g, pv, 10, Theme.Dark ? Color.FromArgb(0xFB, 0xF9, 0xF4) : Color.FromArgb(0xFB, 0xF9, 0xF4));
            PageObject tmp = o.Clone();
            tmp.text = string.IsNullOrWhiteSpace(tb.Text) ? "Pré-visualização do texto" : tb.Text;
            tmp.style = style; tmp.color = ColorMath.ToHex(color);
            tmp.x = 40; tmp.y = 391; tmp.w = 560;
            PageRenderer.DrawText(g, tmp);

            var cancelR = new RectangleF(Width - 28 - 112 - 10 - 112, Height - 56, 112, 38);
            var doneR = new RectangleF(Width - 28 - 112, Height - 56, 112, 38);
            Ui.DrawButton(g, cancelR, "Cancelar", BtnStyle.Secondary, Hov("te-cancel"), Prs("te-cancel"));
            Ui.DrawButton(g, doneR, "Concluir", BtnStyle.Primary, Hov("te-done"), Prs("te-done"), true, "check");
            AddHot("te-cancel", cancelR, Close);
            AddHot("te-done", doneR, Accept);
        }

        static string StyleHint(string st)
        {
            switch (st)
            {
                case "Title": return "Título: letra grande e forte, ideal para o início de uma página.";
                case "Bullet": return "Lista: cada linha começa com um marcador.";
                case "Checkbox": return "Caixa de tarefas: cada linha ganha uma caixa para marcar (toca na caixa, na página).";
            }
            return "Corpo: texto normal, confortável de ler.";
        }

        void Accept()
        {
            string text = (tb.Text ?? "").Replace("\r\n", "\n").Trim();
            if (text.Length == 0)
            {
                error = "Escreve algum texto antes de concluir.";
                tb.Focus();
                Invalidate();
                return;
            }
            error = null;
            o.text = text;
            o.style = style;
            o.color = ColorMath.ToHex(color);
            if (o.w <= 0) o.w = 420f;
            Saved = true;
            Close();
        }
    }

    public partial class MainForm
    {
        bool OpenTextEditor(PageObject o, bool isNew)
        {
            if (o == null) return false;
            using (var d = new TextEditorSheet(this, o, isNew))
            {
                d.ShowDialog(this);
                if (d.Saved) Sound.Pop(S.sound);
                if (!IsDisposed) Invalidate();
                return d.Saved;
            }
        }
    }
}
