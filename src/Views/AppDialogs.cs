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
    public class MenuItem
    {
        public string Id, Label, Icon;
        public bool Danger, Enabled = true;
        public Action Click;
    }

    /// <summary>Base for modal sheets shown over the main window.</summary>
    public class ModalSheet : Sheet
    {
        public ModalSheet(MainForm app, string title, int w, int h) : base(app, title, w, h) { }
    }

    // ===================================================================== Prompt
    public class PromptSheet : Sheet
    {
        readonly string label; readonly TextBox tb; string error;

        public PromptSheet(MainForm app, string title, string label, string initial) : base(app, title, 470, 222)
        {
            this.label = label;
            tb = MakeTextBox(initial ?? "", false, 90);
            tb.Location = new Point(31, 95);
            tb.Size = new Size(408, 26);
            Shown += (s, e) => { tb.Focus(); tb.SelectAll(); };
        }

        protected override void PaintContent(Graphics g)
        {
            Ui.DrawText(g, label, Ui.Body, Theme.Text, 28, 68);
            var r = new RectangleF(24, 90, 422, 38);
            Ui.FillRound(g, r, 10, Theme.Dark ? Color.FromArgb(0x15, 0x14, 0x13) : Color.White);
            Ui.StrokeRound(g, r, 10, error != null ? Theme.Destructive : ColorMath.WithAlpha(Theme.Accent, 160), error != null ? 1.8f : 1.4f);
            if (error != null) Ui.DrawText(g, error, Ui.Caption, Theme.Destructive, 28, 133);
            else Ui.DrawText(g, "Enter para confirmar  ·  Esc para cancelar", Ui.Caption, Theme.TextMuted, 28, 133);
            var cancel = new RectangleF(232, 166, 102, 38);
            var ok = new RectangleF(342, 166, 104, 38);
            Ui.DrawButton(g, cancel, "Cancelar", BtnStyle.Secondary, Hov("p-cancel"), Prs("p-cancel"));
            Ui.DrawButton(g, ok, "OK", BtnStyle.Primary, Hov("p-ok"), Prs("p-ok"));
            AddHot("p-cancel", cancel, Close);
            AddHot("p-ok", ok, Accept);
        }

        void Accept()
        {
            string t = tb.Text.Trim();
            if (t.Length == 0) { error = "Escreve um nome."; Invalidate(); return; }
            Result = t;
            Close();
        }

        public string Result;
        protected override bool OnSheetKeyDown(KeyEventArgs e)
        {
            if (e.KeyCode == Keys.Enter) { Accept(); return true; }
            return false;
        }
    }

    // ===================================================================== Confirm
    public class ConfirmSheet : Sheet
    {
        readonly string msg, yes; readonly bool danger;
        public bool Ok;

        public ConfirmSheet(MainForm app, string title, string msg, string yes, bool danger) : base(app, title, 500, 248)
        {
            this.msg = msg ?? ""; this.yes = string.IsNullOrEmpty(yes) ? "Confirmar" : yes; this.danger = danger;
        }

        protected override void PaintContent(Graphics g)
        {
            Ui.DrawTextAligned(g, msg, Ui.Body, Theme.Text, new RectangleF(28, 70, Width - 56, 92), StringAlignment.Near, StringAlignment.Near, true, false);
            var cancel = new RectangleF(Width - 266, Height - 56, 108, 38);
            var ok = new RectangleF(Width - 150, Height - 56, 122, 38);
            Ui.DrawButton(g, cancel, "Cancelar", BtnStyle.Secondary, Hov("c-cancel"), Prs("c-cancel"));
            Ui.DrawButton(g, ok, yes, danger ? BtnStyle.Danger : BtnStyle.Primary, Hov("c-ok"), Prs("c-ok"));
            AddHot("c-cancel", cancel, Close);
            AddHot("c-ok", ok, () => { Ok = true; Close(); });
        }
    }

    // ===================================================================== Menu
    public class MenuSheet : Sheet
    {
        readonly List<MenuItem> items; readonly string subtitle;

        public MenuSheet(MainForm app, string title, string subtitle, List<MenuItem> items)
            : base(app, title, 470, HeightFor(items.Count, !string.IsNullOrEmpty(subtitle)))
        {
            this.items = items; this.subtitle = subtitle;
        }

        static int HeightFor(int n, bool hasSub)
        {
            return 60 + (hasSub ? 30 : 8) + n * 50 + 62;
        }

        protected override void PaintContent(Graphics g)
        {
            float y = 70;
            if (!string.IsNullOrEmpty(subtitle))
            {
                Ui.DrawTextAligned(g, subtitle, Ui.Small, Theme.TextMuted, new RectangleF(24, 64, Width - 48, 20), StringAlignment.Near, StringAlignment.Center);
                y = 96;
            }
            foreach (var it in items)
            {
                var r = new RectangleF(14, y, Width - 28, 44);
                bool hov = Hov(it.Id) || Prs(it.Id);
                if (hov && it.Enabled) Ui.FillRound(g, r, 10, it.Danger ? ColorMath.WithAlpha(Theme.Destructive, 26) : Theme.AccentSoft);
                Color fg = !it.Enabled ? ColorMath.WithAlpha(Theme.TextMuted, 140) : (it.Danger ? Theme.Destructive : Theme.Text);
                if (!string.IsNullOrEmpty(it.Icon)) Ui.Icon(g, it.Icon, new RectangleF(r.X + 12, r.Y + 11, 22, 22), fg, 1.9f);
                Ui.DrawText(g, it.Label, Ui.Body, fg, r.X + 46, r.Y + 12);
                var item = it;
                AddHot(it.Id, r, () => { Close(); if (item.Click != null) item.Click(); }, it.Enabled);
                y += 50;
            }
            var cancel = new RectangleF(Width - 140, Height - 52, 118, 36);
            Ui.DrawButton(g, cancel, "Fechar", BtnStyle.Secondary, Hov("m-cancel"), Prs("m-cancel"));
            AddHot("m-cancel", cancel, Close);
        }
    }

    // ===================================================================== Dialog helpers on MainForm
    public partial class MainForm
    {
        public string Prompt(string title, string label, string initial)
        {
            using (var d = new PromptSheet(this, title, label, initial))
            {
                d.ShowDialog(this);
                return d.Result;
            }
        }

        public bool Confirm(string title, string message, string yesLabel = "Confirmar", bool danger = false)
        {
            using (var d = new ConfirmSheet(this, title, message, yesLabel, danger))
            {
                d.ShowDialog(this);
                return d.Ok;
            }
        }

        void OpenMenu(string title, string subtitle, params MenuItem[] items)
        {
            using (var d = new MenuSheet(this, title, subtitle, items.ToList()))
                d.ShowDialog(this);
            if (!IsDisposed) Invalidate();
        }

        void SavePageNow()
        {
            if (page == null || journal == null) return;
            try { Storage.SavePage(journal, page); dirtyPages.Remove(page); }
            catch { }
        }

        float CanvasHitTol(float screenPx) { return screenPx; }

        void EnterJournal(Journal j)
        {
            if (j == null) return;
            journal = j;
            bool fromGrid = view == ViewKind.Grid;
            view = ViewKind.Butterfly;
            bfPressed = false; bfDragging = false;
            if (fromGrid)
            {
                openT = ReduceMotion ? 1f : 0.45f;
                spreadTarget = 0; spread = ReduceMotion ? 0 : 0.35f;
            }
            else
            {
                openT = 1f;
                spreadTarget = Math.Max(0, Math.Min(MaxSpread, (int)Math.Round(spreadTarget)));
                spread = spreadTarget;
            }
            if (j.pages.Count == 0)
            {
                var np = Storage.CreatePage(j.defaultTemplate);
                j.pages.Add(np); EnsureRuntimeFor(j, np); MarkPageDirty(np);
            }
            EnsureSpreadRuntime();
            Sound.Tick(S.sound);
            Invalidate();
        }

        // ------------------------------------------------------------ menus
        void OpenJournalMenu(Journal j)
        {
            if (j == null) return;
            OpenMenu("Diário", j.name,
                new MenuItem { Id = "jm-rename", Label = "Renomear diário…", Icon = "edit", Click = () => RenameJournal(j) },
                new MenuItem { Id = "jm-cover", Label = "Mudar capa…", Icon = "photo", Click = () => OpenCoverSheet(j) },
                new MenuItem { Id = "jm-download", Label = "Descarregar diário (.folio)…", Icon = "download", Click = () => ExportJournalToFile(j) },
                new MenuItem { Id = "jm-upload", Label = "Carregar diário (.folio)…", Icon = "upload", Click = () => ImportJournalFromFile(null) },
                new MenuItem { Id = "jm-dup", Label = "Duplicar diário", Icon = "copy", Click = () => { DuplicateJournal(j); } },
                new MenuItem { Id = "jm-left", Label = "Mover para a esquerda", Icon = "chevronL", Enabled = lib.journals.IndexOf(j) > 0, Click = () => MoveJournal(j, -1) },
                new MenuItem { Id = "jm-right", Label = "Mover para a direita", Icon = "chevronR", Enabled = lib.journals.IndexOf(j) >= 0 && lib.journals.IndexOf(j) < lib.journals.Count - 1, Click = () => MoveJournal(j, 1) },
                new MenuItem { Id = "jm-opts", Label = "Opções do diário…", Icon = "settings", Click = () => OpenJournalOptions(j) },
                new MenuItem { Id = "jm-del", Label = "Eliminar diário…", Icon = "trash", Danger = true, Click = () => DeleteJournalFlow(j) });
        }

        void OpenJournalOptions(Journal j)
        {
            if (j == null) return;
            var items = new List<MenuItem>();
            items.Add(new MenuItem { Id = "jo-rename", Label = "Renomear diário…", Icon = "edit", Click = () => RenameJournal(j) });
            items.Add(new MenuItem { Id = "jo-cover", Label = "Capa: " + Covers.Label(j.cover) + " — mudar…", Icon = "photo", Click = () => OpenCoverSheet(j) });
            items.Add(new MenuItem { Id = "jo-download", Label = "Descarregar diário (.folio)…", Icon = "download", Click = () => ExportJournalToFile(j) });
            items.Add(new MenuItem { Id = "jo-upload", Label = "Carregar diário (.folio)…", Icon = "upload", Click = () => ImportJournalFromFile(null) });
            items.Add(new MenuItem { Id = "jo-tpl", Label = "Modelo das novas páginas: " + Templates.Label(j.defaultTemplate) + " — escolher…", Icon = "template", Click = () => OpenTemplatesSheet(j) });
            items.Add(new MenuItem { Id = "jo-clips", Label = "Clips guardados (" + lib.clips.Count + ")…", Icon = "clip", Click = () => OpenClipsSheet() });
            items.Add(new MenuItem { Id = "jo-dup", Label = "Duplicar diário", Icon = "copy", Click = () => { DuplicateJournal(j); } });
            items.Add(new MenuItem { Id = "jo-left", Label = "Mover para a esquerda", Icon = "chevronL", Enabled = lib.journals.IndexOf(j) > 0, Click = () => MoveJournal(j, -1) });
            items.Add(new MenuItem { Id = "jo-right", Label = "Mover para a direita", Icon = "chevronR", Enabled = lib.journals.IndexOf(j) < lib.journals.Count - 1, Click = () => MoveJournal(j, 1) });
            items.Add(new MenuItem { Id = "jo-del", Label = "Eliminar diário…", Icon = "trash", Danger = true, Click = () => { DeleteJournalFlow(j); } });
            using (var d = new MenuSheet(this, "Opções do diário", j.name + "  ·  " + j.pages.Count + (j.pages.Count == 1 ? " página" : " páginas"), items))
                d.ShowDialog(this);
            if (!IsDisposed) Invalidate();
        }

        void OpenCanvasMenu()
        {
            OpenMenu("Página", journal != null ? journal.name + "  ·  Página " + (journal.pages.IndexOf(page) + 1) + " de " + journal.pages.Count : "",
                new MenuItem { Id = "cm-text", Label = "Escrever texto", Icon = "text", Click = () => { SelectTool(Tool.Text); } },
                new MenuItem { Id = "cm-photo", Label = "Inserir foto…", Icon = "photo", Click = () => { SelectTool(Tool.Photo); } },
                new MenuItem { Id = "cm-paste", Label = "Colar imagem (Ctrl+V)", Icon = "clip", Click = () => { if (!PasteImageFromClipboard()) ShowToast("Não há imagens no clipboard", 2f); } },
                new MenuItem { Id = "cm-spot", Label = "Destaque (holofote)", Icon = "spot", Click = () => { SelectTool(Tool.Spotlight); } },
                new MenuItem { Id = "cm-tpl", Label = "Modelos de página…", Icon = "template", Click = () => OpenTemplatesSheet(journal) },
                new MenuItem { Id = "cm-clips", Label = "Clips guardados…", Icon = "clip", Click = () => OpenClipsSheet() },
                new MenuItem { Id = "cm-bg", Label = "Cor de fundo da página…", Icon = "palette", Click = OpenPageBackgroundSheet },
                new MenuItem { Id = "cm-present", Label = "Apresentação (F11)", Icon = "present", Click = StartPresentation },
                new MenuItem { Id = "cm-help", Label = "Ajuda e atalhos", Icon = "help", Click = OpenHelp });
        }
    }
}
