using System;
using System.IO;
using System.Windows.Forms;
using Folio.Core;

namespace Folio
{
    // ===================================================================== diary download / upload (.folio)
    public partial class MainForm
    {
        /// <summary>Download: packs the whole diary (pages, ink, cover, snapshots, custom templates) into a .folio file.</summary>
        public bool ExportJournalToFile(Journal j)
        {
            if (j == null) { ShowToast("Abre um diário primeiro", 1.8f); return false; }
            if (floating != null) FloatCommit();
            if (strokeActive) { engine.End(NowMs); strokeActive = false; }
            SaveNow(false);
            using (var sfd = new SaveFileDialog
            {
                Title = "Descarregar diário",
                Filter = "Diário Folio (*.folio)|*.folio",
                FileName = JournalTransfer.SafeFileName(j),
                OverwritePrompt = true, AddExtension = true, DefaultExt = "folio"
            })
            {
                if (sfd.ShowDialog(this) != DialogResult.OK) return false;
                try
                {
                    JournalTransfer.ExportJournal(j, sfd.FileName);
                    Sound.Pop(S.sound);
                    ShowToast("Diário «" + j.name + "» descarregado · " + j.pages.Count + (j.pages.Count == 1 ? " página" : " páginas"), 2.8f);
                    return true;
                }
                catch (Exception)
                {
                    ShowToast("Não foi possível descarregar o diário. Tenta outra pasta.", 3.2f);
                    return false;
                }
            }
        }

        /// <summary>Upload: adds a diary from a .folio file (or opens the picker when no path is given).</summary>
        public bool ImportJournalFromFile(string path)
        {
            if (string.IsNullOrEmpty(path))
            {
                using (var ofd = new OpenFileDialog
                {
                    Title = "Carregar diário",
                    Filter = "Diário Folio (*.folio)|*.folio|Todos os ficheiros|*.*"
                })
                {
                    if (ofd.ShowDialog(this) != DialogResult.OK) return false;
                    path = ofd.FileName;
                }
            }
            if (!File.Exists(path)) { ShowToast("Ficheiro não encontrado.", 2.2f); return false; }
            if (floating != null) FloatCommit();
            if (strokeActive) { engine.Cancel(); strokeActive = false; }
            SaveNow(false);
            Journal j;
            try { j = JournalTransfer.ImportJournal(lib, path); }
            catch (InvalidDataException)
            {
                ShowToast("Ficheiro inválido — escolhe um diário .folio exportado pelo Folio.", 3.4f);
                return false;
            }
            catch (Exception)
            {
                ShowToast("Não foi possível carregar o diário. Verifica se o ficheiro está acessível.", 3.4f);
                return false;
            }
            int idx = lib.journals.IndexOf(j);
            if (idx < 0) { ShowToast("Não foi possível carregar o diário.", 2.4f); return false; }
            bool wasShelf = view == ViewKind.Shelf;
            if (!wasShelf) shelfPos = idx + 1.2f;
            view = ViewKind.Shelf;
            presentation = false;
            journal = j; page = null;
            selectedObjectId = null; floating = null; floatHandle = -1;
            bfPressed = false; bfDragging = false;
            viewDragging = false; photoQueue.Clear();
            shelfIndex = idx; shelfTarget = idx;
            lib.selectedJournalId = j.id;
            lib.settings.lastJournalId = j.id;
            try { Storage.SaveLibrary(lib); } catch { }
            Sound.Pop(S.sound);
            ShowToast("Diário «" + j.name + "» carregado · " + j.pages.Count + (j.pages.Count == 1 ? " página" : " páginas"), 3f);
            Invalidate();
            return true;
        }
    }
}
