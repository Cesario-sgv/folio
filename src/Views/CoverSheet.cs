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
    // ===================================================================== Cover sheet
    public class CoverSheet : Sheet
    {
        readonly Journal j;
        readonly List<string> names = new List<string>();
        const float CardW = 104f, CardH = 138f, GapX = 16f, GapY = 12f, PadTop = 76f;
        const float LabelH = 20f;

        public CoverSheet(MainForm app, Journal j) : base(app, "Capa do diário", 780, 512)
        {
            this.j = j;
            names.AddRange(Covers.Names);
            names.Add("photo");
        }

        RectangleF CardRect(int i)
        {
            int cols = 6;
            float totalW = cols * CardW + (cols - 1) * GapX;
            float x0 = (Width - totalW) / 2f;
            int r = i / cols, c = i % cols;
            return new RectangleF(x0 + c * (CardW + GapX), PadTop + r * (CardH + LabelH + GapY), CardW, CardH);
        }

        protected override void PaintContent(Graphics g)
        {
            Ui.DrawTextAligned(g, "Escolhe uma capa para «" + j.name + "». A capa aparece na estante.", Ui.Small, Theme.TextMuted, new RectangleF(20, 64, Width - 40, 20), StringAlignment.Center, StringAlignment.Center);
            for (int i = 0; i < names.Count; i++)
            {
                string name = names[i];
                var r = CardRect(i);
                bool selected = j.cover == name;
                bool hov = Hov("cover-" + name);
                if (hov) Ui.Shadow(g, r, 6, 14, 48, 6f);
                else Ui.Shadow(g, r, 6, 8, 26, 4f);
                if (name == "photo")
                {
                    var pp = PageRenderer.RoundRect(r, 6f);
                    Color c1 = Color.FromArgb(0x4A, 0x55, 0x66), c2 = Color.FromArgb(0x23, 0x2B, 0x36);
                    using (var b = new LinearGradientBrush(new RectangleF(r.X, r.Y, r.Width, r.Height + 1), c1, c2, 110f)) g.FillPath(b, pp);
                    pp.Dispose();
                    bool hasPhoto = System.IO.File.Exists(Storage.JournalCoverFile(j.id));
                    if (j.cover == "photo" && hasPhoto) PageRenderer.DrawCover(g, j, r);
                    else
                    {
                        Ui.Icon(g, "photo", new RectangleF(r.X + CardW / 2f - 20, r.Y + CardH / 2f - 30, 40, 40), Color.FromArgb(220, 255, 255, 255), 1.8f);
                        Ui.DrawTextAligned(g, "Escolher foto…", Ui.Caption, Color.FromArgb(230, 255, 255, 255), new RectangleF(r.X, r.Y + CardH / 2f + 16, r.Width, 20), StringAlignment.Center, StringAlignment.Center);
                    }
                }
                else
                {
                    var pj = new Journal { id = "__preview", cover = name };
                    PageRenderer.DrawCover(g, pj, r);
                }
                if (selected || hov)
                {
                    using (var path = PageRenderer.RoundRect(RectangleF.Inflate(r, 2.5f, 2.5f), 8f))
                    using (var pen = new Pen(selected ? Theme.Accent : ColorMath.WithAlpha(Theme.Accent, 120), selected ? 3f : 1.8f)) g.DrawPath(pen, path);
                }
                if (selected)
                {
                    using (var b = new SolidBrush(Theme.Accent)) g.FillEllipse(b, r.Right - 15, r.Y - 8, 24, 24);
                    Ui.Icon(g, "check", new RectangleF(r.Right - 11, r.Y - 4, 16, 16), Color.White, 2.6f);
                }
                Ui.DrawTextAligned(g, name == "photo" ? "A minha foto" : Covers.Label(name), Ui.SmallBold, selected ? Theme.Accent : (hov ? Theme.Text : Theme.TextMuted),
                    new RectangleF(r.X - 10, r.Bottom + 4, r.Width + 20, LabelH), StringAlignment.Center, StringAlignment.Center);
                AddHot("cover-" + name, r, () => Pick(name));
            }
        }

        void Pick(string name)
        {
            if (name == "photo")
            {
                using (var dlg = new OpenFileDialog { Title = "Escolher foto para a capa", Filter = "Imagens|*.png;*.jpg;*.jpeg;*.bmp;*.gif;*.tif;*.tiff|Todos os ficheiros|*.*" })
                {
                    if (dlg.ShowDialog(App) != DialogResult.OK) return;
                    try { Storage.SetCoverPhoto(j, dlg.FileName); }
                    catch (Exception) { App.ShowToast("Não foi possível usar essa imagem como capa."); return; }
                }
            }
            else j.cover = name;
            Storage.TouchJournal(j);
            App.SaveNow();
            Sound.Pop(App.S.sound);
            App.ShowToast("Capa alterada: " + Covers.Label(j.cover));
            Close();
        }
    }

    public partial class MainForm
    {
        void OpenCoverSheet(Journal j)
        {
            if (j == null) return;
            using (var d = new CoverSheet(this, j)) d.ShowDialog(this);
            if (!IsDisposed) Invalidate();
        }
    }
}
