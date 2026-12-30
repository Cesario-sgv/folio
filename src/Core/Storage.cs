using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Windows.Forms;

namespace Folio.Core
{
    public class DeletedJournal
    {
        public Journal journal;
        public string deletedAt;
    }

    /// <summary>Library persistence: Library.json + Journals/&lt;id&gt;/Pages/&lt;pid&gt;/{page.json, ink.bin, tiles/, thumb.jpg}.</summary>
    public static class Storage
    {
        public static string Root = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Folio");
        static readonly object ioLock = new object();

        public static void Init(string root = null)
        {
            if (!string.IsNullOrEmpty(root)) Root = root;
            Directory.CreateDirectory(Root);
            Directory.CreateDirectory(Path.Combine(Root, "Journals"));
            Directory.CreateDirectory(Path.Combine(Root, "RecentlyDeleted"));
            Directory.CreateDirectory(Path.Combine(Root, "Clips"));
            Directory.CreateDirectory(Path.Combine(Root, "CustomTemplates"));
        }

        public static string LibraryFile { get { return Path.Combine(Root, "Library.json"); } }
        public static string JournalDir(string jid) { return Path.Combine(Root, "Journals", jid); }
        public static string JournalCoverFile(string jid) { return Path.Combine(JournalDir(jid), "cover.jpg"); }
        public static string PageDir(Journal j, Page p) { return Path.Combine(JournalDir(j.id), "Pages", p.id); }
        public static string CustomTemplateFile(string id) { return Path.Combine(Root, "CustomTemplates", id + ".png"); }
        public static string ClipFile(string file) { return Path.Combine(Root, "Clips", file); }
        public static string DeletedDir(string jid) { return Path.Combine(Root, "RecentlyDeleted", jid); }

        public static void AtomicWrite(string path, Action<string> write)
        {
            string dir = Path.GetDirectoryName(path);
            if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
            string tmp = path + "." + Guid.NewGuid().ToString("N").Substring(0, 8) + ".tmp";
            try
            {
                write(tmp);
                try
                {
                    if (File.Exists(path)) File.Replace(tmp, path, null);
                    else File.Move(tmp, path);
                }
                catch (Exception ex) when (ex is IOException || ex is PlatformNotSupportedException || ex is NotSupportedException)
                {
                    // Some file systems (or antivirus holding a transient handle) reject File.Replace;
                    // fall back to a delete + move only when the destination really cannot be replaced.
                    if (!File.Exists(path)) throw;
                    File.Delete(path);
                    File.Move(tmp, path);
                }
            }
            catch
            {
                try { if (File.Exists(tmp)) File.Delete(tmp); } catch { }
                throw;
            }
        }

        public static void WriteAllTextAtomic(string path, string text)
        {
            AtomicWrite(path, tmp => File.WriteAllText(tmp, text, System.Text.Encoding.UTF8));
        }

        // ------------------------------------------------------------ library
        public static LibraryData Load()
        {
            lock (ioLock)
            {
                LibraryData lib = null;
                if (File.Exists(LibraryFile))
                {
                    try { lib = Json.Deserialize<LibraryData>(File.ReadAllText(LibraryFile)); }
                    catch { lib = null; }
                }
                if (lib == null)
                {
                    lib = new LibraryData();
                    lib.settings.welcomeCreated = false;
                }
                if (lib.settings == null) lib.settings = new Settings();
                if (lib.settings.palette == null) lib.settings.palette = new Settings().palette;
                if (lib.settings.toolColors == null) lib.settings.toolColors = new Dictionary<string, string>();
                if (lib.clips == null) lib.clips = new List<ClipItem>();
                if (lib.journals == null) lib.journals = new List<Journal>();
                lib.journals.RemoveAll(j => j == null);
                foreach (var j in lib.journals)
                {
                    if (j.pages == null) j.pages = new List<Page>();
                    j.pages.RemoveAll(p => p == null);
                    foreach (var p in j.pages)
                    {
                        p.id = string.IsNullOrEmpty(p.id) ? Guid.NewGuid().ToString("N") : p.id;
                        if (p.objects == null) p.objects = new List<PageObject>();
                        p.rt = null;
                    }
                }
                LoadDeletedList(lib);
                PurgeOldDeleted(lib);
                return lib;
            }
        }

        public static void SaveLibrary(LibraryData lib)
        {
            lock (ioLock)
            {
                lib.version = 1;
                WriteAllTextAtomic(LibraryFile, Json.Serialize(lib));
            }
        }

        // ------------------------------------------------------------ journals and pages
        public static Journal CreateJournal(LibraryData lib, string name, string cover = "terracotta")
        {
            var j = new Journal { name = string.IsNullOrWhiteSpace(name) ? "Novo diário" : name.Trim(), cover = cover };
            Directory.CreateDirectory(JournalDir(j.id));
            lib.journals.Add(j);
            return j;
        }

        public static Page CreatePage(string template = "blank", string background = "#FBF9F4")
        {
            return new Page { template = string.IsNullOrEmpty(template) ? "blank" : template, background = background };
        }

        public static void TouchJournal(Journal j) { j.modified = DateTime.Now.ToString("o"); }

        public static int IndexOfJournal(LibraryData lib, string id)
        {
            for (int i = 0; i < lib.journals.Count; i++) if (lib.journals[i].id == id) return i;
            return -1;
        }

        public static Journal FindJournal(LibraryData lib, string id)
        {
            int i = IndexOfJournal(lib, id); return i < 0 ? null : lib.journals[i];
        }

        public static void EnsureRuntime(Journal j, Page p)
        {
            if (p.rt != null) return;
            var rt = new PageRuntime(p);
            try
            {
                string dir = PageDir(j, p);
                string tiles = Path.Combine(dir, "tiles");
                if (Directory.Exists(tiles))
                {
                    for (int r = 0; r < PageRuntime.Rows; r++)
                        for (int c = 0; c < PageRuntime.Cols; c++)
                        {
                            var tr = rt.TileRect(r * PageRuntime.Cols + c);
                            string f = Path.Combine(tiles, "tile_" + r + "_" + c + ".bin");
                            if (!File.Exists(f)) continue;
                            PageRuntime.RestorePatchData(rt.Art, tr, File.ReadAllBytes(f));
                        }
                }
                string ink = Path.Combine(dir, "ink.bin");
                if (File.Exists(ink))
                {
                    try
                    {
                        using (var fs = new FileStream(ink, FileMode.Open, FileAccess.Read, FileShare.Read))
                        using (var br = new BinaryReader(fs))
                        {
                            string magic = System.Text.Encoding.ASCII.GetString(br.ReadBytes(4));
                            if (magic == "FINK") PageRuntime.LoadHistory(br, rt);
                        }
                    }
                    catch { rt.History.Clear(); rt.HistIndex = 0; }
                }
                rt.Dirty = false;
            }
            catch { /* keep empty runtime on read failure */ }
            p.rt = rt;
            rt.MarkAllDirty();
            rt.Dirty = false;
        }

        public static void SavePage(Journal j, Page p, bool withHistory = true)
        {
            if (p.rt == null) return;
            var rt = p.rt;
            lock (ioLock)
            {
                string dir = PageDir(j, p);
                string tilesDir = Path.Combine(dir, "tiles");
                Directory.CreateDirectory(tilesDir);
                p.modified = DateTime.Now.ToString("o");
                WriteAllTextAtomic(Path.Combine(dir, "page.json"), Json.Serialize(p));
                // tiles of the raster artwork
                for (int r = 0; r < PageRuntime.Rows; r++)
                {
                    for (int c = 0; c < PageRuntime.Cols; c++)
                    {
                        var tr = rt.TileRect(r * PageRuntime.Cols + c);
                        string file = Path.Combine(tilesDir, "tile_" + r + "_" + c + ".bin");
                        byte[] tileData = PageRuntime.CapturePatch(rt.Art, tr);
                        if (tileData != null) AtomicWrite(file, tmp => File.WriteAllBytes(tmp, tileData));
                        try { string oldPng = Path.Combine(tilesDir, "tile_" + r + "_" + c + ".png"); if (File.Exists(oldPng)) File.Delete(oldPng); } catch { }
                    }
                }
                // thumbnail
                rt.EnsureComposite();
                AtomicWrite(Path.Combine(dir, "thumb.jpg"), tmp =>
                {
                    using (var th = rt.GetThumb(384, 288))
                        th.Save(tmp, ImageFormat.Jpeg);
                });
                // operation log
                if (withHistory)
                {
                    AtomicWrite(Path.Combine(dir, "ink.bin"), tmp =>
                    {
                        using (var fs = new FileStream(tmp, FileMode.Create, FileAccess.Write, FileShare.None))
                        using (var bw = new BinaryWriter(fs))
                        {
                            bw.Write(System.Text.Encoding.ASCII.GetBytes("FINK"));
                            rt.SaveHistory(bw);
                        }
                    });
                }
                rt.Dirty = false;
            }
        }

        /// <summary>
        /// Writes a page from an immutable snapshot taken on the UI thread (used by the background autosave,
        /// so the interface never stalls while tiles and history are compressed on disk).
        /// </summary>
        public static void SavePageSnapshot(Journal j, Page p, string pageJson, Bitmap art, byte[] thumbJpg, List<Op> history, int histIndex)
        {
            lock (ioLock)
            {
                string dir = PageDir(j, p);
                string tilesDir = Path.Combine(dir, "tiles");
                Directory.CreateDirectory(tilesDir);
                WriteAllTextAtomic(Path.Combine(dir, "page.json"), pageJson);
                for (int r = 0; r < PageRuntime.Rows; r++)
                {
                    for (int c = 0; c < PageRuntime.Cols; c++)
                    {
                        var tr = new Rectangle(c * PageRuntime.TileSize, r * PageRuntime.TileSize,
                            Math.Min(PageRuntime.TileSize, PageRuntime.PW - c * PageRuntime.TileSize),
                            Math.Min(PageRuntime.TileSize, PageRuntime.PH - r * PageRuntime.TileSize));
                        string file = Path.Combine(tilesDir, "tile_" + r + "_" + c + ".bin");
                        byte[] tileData = art != null ? PageRuntime.CapturePatch(art, tr) : null;
                        if (tileData != null) AtomicWrite(file, tmp => File.WriteAllBytes(tmp, tileData));
                        try { string oldPng = Path.Combine(tilesDir, "tile_" + r + "_" + c + ".png"); if (File.Exists(oldPng)) File.Delete(oldPng); } catch { }
                    }
                }
                if (thumbJpg != null) AtomicWrite(Path.Combine(dir, "thumb.jpg"), tmp => File.WriteAllBytes(tmp, thumbJpg));
                if (history != null)
                {
                    AtomicWrite(Path.Combine(dir, "ink.bin"), tmp =>
                    {
                        using (var fs = new FileStream(tmp, FileMode.Create, FileAccess.Write, FileShare.None))
                        using (var bw = new BinaryWriter(fs))
                        {
                            bw.Write(System.Text.Encoding.ASCII.GetBytes("FINK"));
                            PageRuntime.WriteHistory(bw, history, histIndex);
                        }
                    });
                }
            }
        }

        public static void DeletePageFiles(Journal j, Page p)
        {
            try
            {
                string dir = PageDir(j, p);
                if (Directory.Exists(dir)) Directory.Delete(dir, true);
            }
            catch { }
        }

        public static void WriteJournalMetadata(Journal j)
        {
            try
            {
                Directory.CreateDirectory(JournalDir(j.id));
                WriteAllTextAtomic(Path.Combine(JournalDir(j.id), "journal.json"), Json.Serialize(j));
            }
            catch { }
        }

        public static void SaveJournal(LibraryData lib, Journal j)
        {
            TouchJournal(j);
            SaveLibrary(lib);
            WriteJournalMetadata(j);
        }

        // ------------------------------------------------------------ duplicate / reorder / delete
        public static Page DuplicatePage(Journal j, Page src, int insertAt = -1)
        {
            EnsureRuntime(j, src);
            var copy = src.DeepClone(true);
            copy.template = src.template; copy.background = src.background;
            if (insertAt < 0 || insertAt > j.pages.Count) insertAt = j.pages.Count;
            j.pages.Insert(insertAt, copy);
            try { SavePage(j, copy); } catch { }
            return copy;
        }

        public static Journal DuplicateJournal(LibraryData lib, Journal src)
        {
            var copy = new Journal { name = src.name + " (cópia)", cover = src.cover, defaultTemplate = src.defaultTemplate };
            Directory.CreateDirectory(JournalDir(copy.id));
            foreach (var p in src.pages)
            {
                EnsureRuntime(src, p);
                var np = p.DeepClone(true);
                copy.pages.Add(np);
            }
            if (src.cover == "photo")
            {
                try { File.Copy(JournalCoverFile(src.id), JournalCoverFile(copy.id), true); } catch { }
            }
            lib.journals.Add(copy);
            foreach (var p in copy.pages) { try { SavePage(copy, p); } catch { } }
            return copy;
        }

        public static void DeleteJournal(LibraryData lib, Journal j)
        {
            // make sure everything is on disk, then move the folder to RecentlyDeleted
            try { SaveJournal(lib, j); } catch { }
            foreach (var p in j.pages) { if (p.rt != null) { try { SavePage(j, p); } catch { } } }
            string src = JournalDir(j.id);
            string dst = DeletedDir(j.id);
            try
            {
                if (Directory.Exists(dst)) Directory.Delete(dst, true);
                Directory.CreateDirectory(Path.Combine(Root, "RecentlyDeleted"));
                if (Directory.Exists(src)) Directory.Move(src, dst);
            }
            catch { try { CopyDir(src, dst); if (Directory.Exists(src)) Directory.Delete(src, true); } catch { } }
            lib.journals.Remove(j);
            var del = new DeletedJournal { journal = j, deletedAt = DateTime.Now.ToString("o") };
            var all = LoadDeletedListRaw();
            all.Add(del);
            SaveDeletedList(all);
        }

        public static bool RestoreJournal(LibraryData lib, DeletedJournal d)
        {
            string src = DeletedDir(d.journal.id);
            string dst = JournalDir(d.journal.id);
            try
            {
                Directory.CreateDirectory(Path.Combine(Root, "Journals"));
                if (Directory.Exists(src))
                {
                    if (Directory.Exists(dst)) Directory.Delete(dst, true);
                    Directory.Move(src, dst);
                }
            }
            catch { try { CopyDir(src, dst); } catch { return false; } }
            foreach (var p in d.journal.pages) { p.rt = null; EnsureRuntime(d.journal, p); }
            lib.journals.Add(d.journal);
            var all = LoadDeletedListRaw();
            all.RemoveAll(x => x.journal.id == d.journal.id);
            SaveDeletedList(all);
            SaveJournal(lib, d.journal);
            return true;
        }

        public static void PurgeDeleted(DeletedJournal d)
        {
            try { string dir = DeletedDir(d.journal.id); if (Directory.Exists(dir)) Directory.Delete(dir, true); } catch { }
            var all = LoadDeletedListRaw();
            all.RemoveAll(x => x.journal.id == d.journal.id);
            SaveDeletedList(all);
        }

        public static string DeletedFile { get { return Path.Combine(Root, "RecentlyDeleted", "recently_deleted.json"); } }

        static List<DeletedJournal> LoadDeletedListRaw()
        {
            try
            {
                if (File.Exists(DeletedFile)) return Json.Deserialize<List<DeletedJournal>>(File.ReadAllText(DeletedFile)) ?? new List<DeletedJournal>();
            }
            catch { }
            return new List<DeletedJournal>();
        }

        static void SaveDeletedList(List<DeletedJournal> list)
        {
            try { WriteAllTextAtomic(DeletedFile, Json.Serialize(list)); } catch { }
        }

        public static List<DeletedJournal> LoadDeletedList()
        {
            var list = LoadDeletedListRaw();
            foreach (var d in list) if (d.journal != null) foreach (var p in d.journal.pages) p.rt = null;
            return list;
        }

        static void LoadDeletedList(LibraryData lib) { /* list kept in its own file */ }

        static void PurgeOldDeleted(LibraryData lib)
        {
            try
            {
                var list = LoadDeletedListRaw();
                bool changed = false;
                for (int i = list.Count - 1; i >= 0; i--)
                {
                    DateTime dt;
                    if (!DateTime.TryParse(list[i].deletedAt, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out dt)) dt = DateTime.Now;
                    if ((DateTime.Now - dt).TotalDays > 30)
                    {
                        try { string dir = DeletedDir(list[i].journal.id); if (Directory.Exists(dir)) Directory.Delete(dir, true); } catch { }
                        list.RemoveAt(i); changed = true;
                    }
                }
                if (changed) SaveDeletedList(list);
            }
            catch { }
        }

        static void CopyDir(string src, string dst)
        {
            Directory.CreateDirectory(dst);
            foreach (string f in Directory.GetFiles(src)) File.Copy(f, Path.Combine(dst, Path.GetFileName(f)), true);
            foreach (string d in Directory.GetDirectories(src)) CopyDir(d, Path.Combine(dst, Path.GetFileName(d)));
        }

        // ------------------------------------------------------------ cover, templates, clips, images
        public static void SetCoverPhoto(Journal j, string imagePath)
        {
            using (var src = LoadImageDownsampled(imagePath, 2400))
            using (var bmp = new Bitmap(480, 640, PixelFormat.Format32bppPArgb))
            {
                using (var g = Graphics.FromImage(bmp))
                {
                    g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                    g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                    float sc = Math.Max(480f / src.Width, 640f / src.Height);
                    float w = src.Width * sc, h = src.Height * sc;
                    g.DrawImage(src, new RectangleF((480 - w) / 2f, (640 - h) / 2f, w, h));
                }
                Directory.CreateDirectory(JournalDir(j.id));
                AtomicWrite(JournalCoverFile(j.id), tmp => bmp.Save(tmp, ImageFormat.Jpeg));
            }
            j.cover = "photo";
        }

        public static string SaveCustomTemplate(Bitmap pagePng)
        {
            string id = Guid.NewGuid().ToString("N").Substring(0, 10);
            Directory.CreateDirectory(Path.Combine(Root, "CustomTemplates"));
            using (var bmp = new Bitmap(PageRuntime.PW, PageRuntime.PH, PixelFormat.Format32bppPArgb))
            {
                using (var g = Graphics.FromImage(bmp))
                {
                    g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                    g.DrawImage(pagePng, 0, 0, PageRuntime.PW, PageRuntime.PH);
                }
                AtomicWrite(CustomTemplateFile(id), tmp => bmp.Save(tmp, ImageFormat.Png));
            }
            PageRenderer.ClearTemplateCache();
            return id;
        }

        public static ClipItem SaveClip(Bitmap bmp, string name)
        {
            var item = new ClipItem { name = string.IsNullOrWhiteSpace(name) ? "Clip" : name.Trim() };
            item.file = item.id + ".png";
            Directory.CreateDirectory(Path.Combine(Root, "Clips"));
            AtomicWrite(ClipFile(item.file), tmp => bmp.Save(tmp, ImageFormat.Png));
            return item;
        }

        public static Bitmap LoadClip(ClipItem c)
        {
            try
            {
                using (var fs = new FileStream(ClipFile(c.file), FileMode.Open, FileAccess.Read, FileShare.Read))
                using (var src = new Bitmap(fs))
                    return new Bitmap(src, src.Width, src.Height);
            }
            catch { return null; }
        }

        public static Bitmap LoadImageDownsampled(string path, int maxDim = 4096)
        {
            using (var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
            using (var src = new Bitmap(fs))
            {
                int w = src.Width, h = src.Height;
                if (Math.Max(w, h) <= maxDim)
                {
                    var copy = new Bitmap(w, h, PixelFormat.Format32bppPArgb);
                    using (var g = Graphics.FromImage(copy))
                    {
                        g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                        g.DrawImage(src, 0, 0, w, h);
                    }
                    return copy;
                }
                float sc = maxDim / (float)Math.Max(w, h);
                int nw = Math.Max(1, (int)(w * sc)), nh = Math.Max(1, (int)(h * sc));
                var res = new Bitmap(nw, nh, PixelFormat.Format32bppPArgb);
                using (var g = Graphics.FromImage(res))
                {
                    g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                    g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                    g.DrawImage(src, 0, 0, nw, nh);
                }
                return res;
            }
        }

        public static string Timestamp() { return DateTime.Now.ToString("yyyyMMdd-HHmm"); }
    }
}
