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
    // ===================================================================== Settings
    public class SettingsSheet : Sheet
    {
        public SettingsSheet(MainForm app) : base(app, "Definições", 580, 640) { }

        protected override void PaintContent(Graphics g)
        {
            float y = 68;
            var S = App.S;
            DrawToggleRow(g, "set-dark", ref y, "Tema escuro", "Fundo escuro confortável para pouca luz", S.dark, () => { S.dark = !S.dark; App.OnSettingsChanged(); });
            DrawToggleRow(g, "set-lefthand", ref y, "Modo canhoto", "Barra de ferramentas à esquerda e botões ao alcance do polegar", S.leftHanded, () => { S.leftHanded = !S.leftHanded; App.OnSettingsChanged(); });
            DrawToggleRow(g, "set-motion", ref y, "Reduzir movimento", "Desliga animações de páginas, gaveta e zoom", S.reduceMotion, () => { S.reduceMotion = !S.reduceMotion; App.OnSettingsChanged(); });
            DrawToggleRow(g, "set-sound", ref y, "Sons de feedback", "Pequenos estalidos ao escolher ferramentas e concluir traços", S.sound, () => { S.sound = !S.sound; App.OnSettingsChanged(); });
            DrawToggleRow(g, "set-exportbg", ref y, "Exportar com fundo", "Inclui papel, modelo e grão nas exportações (PNG/PDF/PowerPoint)", S.exportWithBackground, () => { S.exportWithBackground = !S.exportWithBackground; App.OnSettingsChanged(); });
            DrawToggleRow(g, "set-tray", ref y, "Mostrar barra de ferramentas", "Ferramentas na base do ecrã (tecla T mostra/oculta)", S.trayVisible, () => { S.trayVisible = !S.trayVisible; App.OnSettingsChanged(); });

            // reset palette row
            var pr = new RectangleF(20, y, Width - 40, 50);
            if (Hov("set-reset-palette")) Ui.FillRound(g, pr, 10, Color.FromArgb(Theme.Dark ? 18 : 10, Theme.Text));
            Ui.DrawText(g, "Repor paleta predefinida", Ui.Body, Theme.Text, pr.X + 10, pr.Y + 7);
            Ui.DrawText(g, "Volta às 9 cores originais (as cores de cada ferramenta mantêm-se)", Ui.Caption, Theme.TextMuted, pr.X + 10, pr.Y + 28);
            AddHot("set-reset-palette", pr, () =>
            {
                S.palette = new Settings().palette;
                App.OnSettingsChanged();
                App.ShowToast("Paleta reposta", 1.6f);
                Invalidate();
            });
            y += 54;

            var dr = new RectangleF(20, y, Width - 40, 50);
            if (Hov("set-deleted")) Ui.FillRound(g, dr, 10, Theme.AccentSoft);
            Ui.Icon(g, "trash", new RectangleF(dr.X + 10, dr.Y + 14, 22, 22), Theme.Text, 1.9f);
            Ui.DrawText(g, "Eliminados recentemente…", Ui.Body, Theme.Text, dr.X + 42, dr.Y + 7);
            Ui.DrawText(g, "Recupera ou elimina definitivamente diários apagados (30 dias)", Ui.Caption, Theme.TextMuted, dr.X + 42, dr.Y + 28);
            AddHot("set-deleted", dr, () => App.OpenRecentlyDeleted());
            y += 58;

            Ui.DrawText(g, "Dados guardados em:", Ui.Caption, Theme.TextMuted, 30, y);
            Ui.DrawText(g, Storage.Root, Ui.Caption, Theme.TextMuted, 30, y + 16);
            Ui.DrawText(g, "Guardar é automático: cada alteração fica no disco em menos de meio segundo.", Ui.Caption, Theme.TextMuted, 30, y + 36);
        }

        void DrawToggleRow(Graphics g, string id, ref float y, string label, string sub, bool on, Action toggle)
        {
            var r = new RectangleF(20, y, Width - 40, 50);
            if (Hov(id)) Ui.FillRound(g, r, 10, Color.FromArgb(Theme.Dark ? 18 : 10, Theme.Text));
            Ui.DrawText(g, label, Ui.Body, Theme.Text, r.X + 10, r.Y + 7);
            Ui.DrawText(g, sub, Ui.Caption, Theme.TextMuted, r.X + 10, r.Y + 28);
            var tr = new RectangleF(r.Right - 62, r.Y + 12, 46, 26);
            Ui.FillRound(g, tr, 13, on ? Theme.Accent : Color.FromArgb(90, Theme.TextMuted));
            using (var b = new SolidBrush(Color.White)) g.FillEllipse(b, on ? tr.Right - 23 : tr.X + 3, tr.Y + 3, 20, 20);
            AddHot(id, r, toggle);
            y += 54;
        }
    }

    // ===================================================================== Help
    public class HelpSheet : Sheet
    {
        static readonly string[][] Sections =
        {
            new[] { "Caneta, Lápis, Marcador, Escrita e Aguarela", "Arrasta o rato (ou o dedo) na página. Quanto mais depressa, mais grosso o traço. O lápis mantém o grão do papel mesmo por cima de outro traço; a aguarela mistura pigmentos e nunca escurece ao cruzar-se." },
            new[] { "Borracha e Esmagar", "Arrasta para apagar (volta ao papel) ou para esmagar e misturar a tinta já existente." },
            new[] { "Diagrama", "Desenha uma forma e larga: linhas, arcos, círculos, elipses, triângulos, retângulos, losangos, polígonos, estrelas e setas são reconhecidos. Rascunhos ficam como traço livre. Shift enquanto desenhas trava em ângulos. Arrasta uma forma para mover; Shift+arrastar duplica." },
            new[] { "Preencher", "Toca dentro de uma forma para a encher com a cor da ferramenta, ou arrasta à volta de uma área livre para a preencher." },
            new[] { "Recortar", "Arrasta um laço à volta do que queres levantar (Shift = retângulo). Depois arrasta para mover, usa os cantos para redimensionar e a pega redonda para rodar (Shift trava a 15°). Guarda o recorte em Clips, duplica-o (Ctrl+D) ou conclui (Enter)." },
            new[] { "Texto", "Toca na página para escrever. Arrasta para mover. Shift+toque muda o estilo: Título → Corpo → Lista → Caixa. Nas caixas, toca no quadrado para marcar como concluída. Enter edita o texto selecionado." },
            new[] { "Foto, Destaque e Clips", "Foto abre uma ou várias imagens (ficam em fila) e coloca-as na página — também podes arrastar ficheiros para a página, colar do clipboard (Ctrl+V) ou usar «Substituir…» e «Duplicar». Arrasta para mover (guias ajudam a centrar; Alt ignora), cantos/bordas redimensionam (Shift = livre), a pega redonda roda (Shift = 15°), [ e ] rodam 1° e as setas deslocam. Destaque escurece tudo menos a área arrastada. Clips guarda recortes para reutilizar noutras páginas." },
            new[] { "Zoom e deslocação", "Roda do rato para ampliar em torno do cursor, + e − para zoom, Ctrl+0 repõe 100%. Com zoom, usa as setas, o botão do meio do rato ou Espaço+arrastar para deslocar a página." },
            new[] { "Atalhos", "Ctrl+Z desfazer · Ctrl+Shift+Z ou Ctrl+Y refazer · Delete elimina · Ctrl+D duplica · Ctrl+S guarda recorte · 1–0 escolhe ferramentas · T mostra/oculta a barra · Alt+clique (ou I) conta-gotas · PageUp/PageDown mudam de página · F11 apresentação · Esc volta atrás." },
            new[] { "Diários e páginas", "Desliza ou usa as setas para folhear. Na grelha (G) arrasta cartões para reordenar e desliza para a direita para voltar. O botão ⋯ do diário permite renomear, mudar a capa, escolher modelos, duplicar, mover e eliminar (recuperável 30 dias em Definições › Eliminados recentemente). Em ⋯ ou no menu do diário podes descarregar o diário para um ficheiro .folio e carregá-lo noutro computador (também na folha Exportar, no botão de carregar da estante ou arrastando o ficheiro para a janela)." },
        };

        readonly float[] secY; float totalH;

        public HelpSheet(MainForm app) : base(app, "Ajuda e atalhos", 720, 640)
        {
            secY = new float[Sections.Length];
            float y = 96;
            using (var bmp = new Bitmap(1, 1))
            using (var g = Graphics.FromImage(bmp))
            {
                for (int i = 0; i < Sections.Length; i++)
                {
                    secY[i] = y;
                    float th = Ui.Measure(g, Sections[i][1], Ui.Small).Width;
                    float bh = Wrapped(g, Sections[i][1], Ui.Small, Width - 72).Height;
                    y += 26 + bh + 14;
                }
            }
            totalH = y + 10;
            maxScroll = Math.Max(0f, totalH - (Height - 20));
            Scrollable = maxScroll > 0;
        }

        bool Scrollable; float scroll, maxScroll;

        static RectangleF Wrapped(Graphics g, string text, Font font, float w)
        {
            using (var sf = new StringFormat(StringFormat.GenericTypographic) { FormatFlags = 0 })
            {
                var proposed = new SizeF(w, 2000);
                var sz = g.MeasureString(text, font, proposed, sf);
                return new RectangleF(0, 0, w, sz.Height);
            }
        }

        protected override void PaintContent(Graphics g)
        {
            var st = g.Save();
            g.SetClip(new RectangleF(0, 60, Width, Height - 60));
            for (int i = 0; i < Sections.Length; i++)
            {
                float y = secY[i] - scroll;
                if (y > Height + 40 || y + 160 < 60) continue;
                using (var dot = new SolidBrush(Theme.Accent)) g.FillEllipse(dot, 30, y + 6, 7, 7);
                Ui.DrawText(g, Sections[i][0], Ui.BodyBold, Theme.Text, 46, y);
                float bh = Wrapped(g, Sections[i][1], Ui.Small, Width - 72).Height;
                Ui.DrawTextAligned(g, Sections[i][1], Ui.Small, Theme.TextMuted, new RectangleF(46, y + 24, Width - 72, bh + 4), StringAlignment.Near, StringAlignment.Near, true, false);
            }
            g.Restore(st);
            if (maxScroll > 0)
            {
                float barH = (Height - 60) * (Height - 60) / Math.Max(Height - 60, totalH);
                float barY = 60 + (Height - 60 - barH) * (scroll / maxScroll);
                Ui.FillRound(g, new RectangleF(Width - 7, barY, 4, barH), 2, Color.FromArgb(90, Theme.TextMuted));
            }
        }

        protected override void OnSheetWheel(MouseEventArgs e)
        {
            if (maxScroll <= 0) return;
            scroll = Math.Max(0, Math.Min(maxScroll, scroll - e.Delta * 0.6f));
            Invalidate();
        }
    }

    // ===================================================================== Recently deleted
    public class RecentlyDeletedSheet : Sheet
    {
        List<DeletedJournal> list;
        string error;

        public RecentlyDeletedSheet(MainForm app) : base(app, "Eliminados recentemente", 620, 520)
        {
            ReloadList();
        }

        void ReloadList()
        {
            try { list = Storage.LoadDeletedList(); } catch { list = new List<DeletedJournal>(); }
        }

        protected override void PaintContent(Graphics g)
        {
            Ui.DrawText(g, "Os diários eliminados ficam aqui durante 30 dias. Restaura-os ou elimina-os definitivamente.", Ui.Small, Theme.TextMuted, 26, 68);
            if (error != null) Ui.DrawText(g, error, Ui.Small, Theme.Destructive, 26, 88);
            if (list == null || list.Count == 0)
            {
                Ui.Icon(g, "trash", new RectangleF(Width / 2f - 22, 170, 44, 44), ColorMath.WithAlpha(Theme.TextMuted, 120), 1.8f);
                Ui.DrawTextAligned(g, "Não há diários eliminados.", Ui.Body, Theme.TextMuted, new RectangleF(0, 226, Width, 24), StringAlignment.Center, StringAlignment.Center);
                return;
            }
            float y = 108;
            for (int i = 0; i < list.Count; i++)
            {
                var d = list[i]; if (d == null || d.journal == null) continue;
                var r = new RectangleF(20, y, Width - 40, 76);
                Ui.FillRound(g, r, 12, Theme.Surface);
                Ui.StrokeRound(g, r, 12, Theme.Border, 1f);
                // mini cover
                var cr = new RectangleF(r.X + 12, r.Y + 10, 42, 56);
                PageRenderer.DrawCover(g, d.journal, cr);
                Ui.DrawText(g, Ui.Truncate(d.journal.name, 30), Ui.BodyBold, Theme.Text, r.X + 68, r.Y + 13);
                DateTime dt;
                if (!DateTime.TryParse(d.deletedAt, out dt)) dt = DateTime.Now;
                string meta = "Eliminado em " + dt.ToString("dd/MM/yyyy HH:mm") + "  ·  " + d.journal.pages.Count + (d.journal.pages.Count == 1 ? " página" : " páginas");
                Ui.DrawText(g, meta, Ui.Caption, Theme.TextMuted, r.X + 68, r.Y + 38);
                var restoreR = new RectangleF(r.Right - 250, r.Y + 21, 112, 34);
                var purgeR = new RectangleF(r.Right - 130, r.Y + 21, 118, 34);
                Ui.DrawButton(g, restoreR, "Restaurar", BtnStyle.Primary, Hov("rd-r-" + i), Prs("rd-r-" + i), true, "restore2");
                Ui.DrawButton(g, purgeR, "Eliminar", BtnStyle.Danger, Hov("rd-p-" + i), Prs("rd-p-" + i), true, "trash");
                var item = d; int idx = i;
                AddHot("rd-r-" + idx, restoreR, () => Restore(item));
                AddHot("rd-p-" + idx, purgeR, () => Purge(item));
                y += 86;
                if (y > Height - 70) break;
            }
        }

        void Restore(DeletedJournal d)
        {
            bool ok = Storage.RestoreJournal(App.lib, d);
            if (ok)
            {
                error = null;
                App.SaveNow();
                App.ShowToast("«" + d.journal.name + "» restaurado");
                Sound.Pop(App.S.sound);
            }
            else error = "Não foi possível restaurar «" + d.journal.name + "».";
            ReloadList();
            App.Invalidate();
            Invalidate();
        }

        void Purge(DeletedJournal d)
        {
            string msg = "Eliminar «" + d.journal.name + "» definitivamente? Esta ação não pode ser anulada.";
            using (var c = new ConfirmSheet(App, "Eliminar definitivamente", msg, "Eliminar", true))
            {
                c.ShowDialog(App);
                if (!c.Ok) return;
            }
            Storage.PurgeDeleted(d);
            error = null;
            App.ShowToast("«" + d.journal.name + "» eliminado definitivamente");
            ReloadList();
            Invalidate();
        }
    }

    public partial class MainForm
    {
        void OpenSettings()
        {
            using (var d = new SettingsSheet(this)) d.ShowDialog(this);
            if (!IsDisposed) { hoverId = ""; pressedId = ""; Invalidate(); }
        }

        void OpenHelp()
        {
            using (var d = new HelpSheet(this)) d.ShowDialog(this);
            if (!IsDisposed) Invalidate();
        }

        public void OpenRecentlyDeleted()
        {
            using (var d = new RecentlyDeletedSheet(this)) d.ShowDialog(this);
            if (!IsDisposed) Invalidate();
        }

        public void OnSettingsChanged()
        {
            Theme.Dark = S.dark;
            BackColor = Theme.BgShelf;
            saveDueAt = NowSec + 0.25f;
            trayTarget = (S.trayVisible && !trayHidden) ? 1f : 0f;
            if (ReduceMotion)
            {
                shelfPos = shelfTarget;
                spread = Math.Max(0, Math.Min(MaxSpread, (float)Math.Round(spreadTarget)));
                spreadTarget = spread;
                gridScroll = gridScrollTarget;
                zoom = zoomTarget; pan = panTarget;
                trayT = trayTarget;
                openT = 1f;
            }
            Invalidate();
        }
    }
}
