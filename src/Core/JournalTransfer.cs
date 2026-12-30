using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;

namespace Folio.Core
{
    /// <summary>
    /// Download/upload of one diary as a portable <c>.folio</c> archive (a zip holding journal.json,
    /// the cover, every page folder with ink/tiles/thumb, and any custom templates it uses).
    /// </summary>
    public static class JournalTransfer
    {
        public const string Extension = ".folio";
        const string ManifestName = "folio-transfer.json";
        const string Format = "folio-journal";
        const int Version = 1;
        // Limits that protect the importer against corrupted or malicious archives (zip bombs).
        const long MaxEntryBytes = 128L * 1024 * 1024;
        const long MaxTotalBytes = 1024L * 1024 * 1024;
        const long MaxTextBytes = 4L * 1024 * 1024;
        const int MaxEntries = 100000;
        const int MaxPages = 10000;

        public static string SafeFileName(Journal j)
        {
            string s = j != null ? (j.name ?? "") : "";
            var sb = new StringBuilder();
            foreach (char c in s)
            {
                if (char.IsLetterOrDigit(c) || c == ' ' || c == '-' || c == '_') sb.Append(c);
                else if (c == ':' || c == '/' || c == '\\' || c == '?' || c == '!' || c == '…' || c == ',' || c == '.') sb.Append(' ');
            }
            string name = sb.ToString().Trim();
            while (name.Contains("  ")) name = name.Replace("  ", " ");
            if (name.Length == 0) name = "Diário";
            if (name.Length > 60) name = name.Substring(0, 60).Trim();
            return name + Extension;
        }

        static bool ValidFolderName(string s)
        {
            if (string.IsNullOrEmpty(s) || s.Length > 64) return false;
            foreach (char c in s) if (!char.IsLetterOrDigit(c) && c != '_' && c != '-') return false;
            return true;
        }

        public static List<string> CustomTemplateIds(Journal j)
        {
            var list = new List<string>();
            if (j == null || j.pages == null) return list;
            foreach (var p in j.pages)
            {
                string t = p != null ? (p.template ?? "") : "";
                if (t.StartsWith("custom:", StringComparison.Ordinal))
                {
                    string id = t.Substring(7);
                    if (ValidFolderName(id) && !list.Contains(id)) list.Add(id);
                }
            }
            return list;
        }

        // ------------------------------------------------------------ export (download)
        public static void ExportJournal(Journal j, string path)
        {
            if (j == null) throw new ArgumentNullException("j");
            if (string.IsNullOrEmpty(path)) throw new ArgumentException("Caminho inválido.");
            string dir = Path.GetFullPath(Storage.JournalDir(j.id));
            Directory.CreateDirectory(dir);
            Storage.WriteJournalMetadata(j);
            string full = Path.GetFullPath(path);
            string parent = Path.GetDirectoryName(full);
            if (!string.IsNullOrEmpty(parent)) Directory.CreateDirectory(parent);
            string tmp = full + "." + Guid.NewGuid().ToString("N").Substring(0, 8) + ".tmp";
            try
            {
                using (var zip = ZipFile.Open(tmp, ZipArchiveMode.Create))
                {
                    var manifest = new Dictionary<string, object>
                    {
                        { "format", Format }, { "version", Version }, { "journal", j.id }, { "name", j.name ?? "" },
                        { "pages", j.pages != null ? j.pages.Count : 0 }, { "exported", DateTime.Now.ToString("o") }, { "app", "Folio" }
                    };
                    PutText(zip, ManifestName, Json.Serialize(manifest));
                    string root = dir.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
                    foreach (string file in Directory.GetFiles(root, "*", SearchOption.AllDirectories))
                    {
                        string rel = file.Substring(root.Length).TrimStart(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar).Replace('\\', '/');
                        if (rel.Length == 0 || rel.EndsWith(".tmp", StringComparison.OrdinalIgnoreCase)) continue;
                        zip.CreateEntryFromFile(file, rel, CompressionLevel.Optimal);
                    }
                    foreach (string id in CustomTemplateIds(j))
                    {
                        string f = Storage.CustomTemplateFile(id);
                        if (File.Exists(f)) zip.CreateEntryFromFile(f, "CustomTemplates/" + id + ".png", CompressionLevel.Optimal);
                    }
                }
                MoveIntoPlace(tmp, full);
            }
            catch
            {
                try { if (File.Exists(tmp)) File.Delete(tmp); } catch { }
                throw;
            }
        }

        static void MoveIntoPlace(string tmp, string dest)
        {
            try
            {
                if (File.Exists(dest)) File.Replace(tmp, dest, null);
                else File.Move(tmp, dest);
            }
            catch (Exception ex) when (ex is IOException || ex is PlatformNotSupportedException || ex is NotSupportedException)
            {
                if (!File.Exists(dest)) throw;
                File.Delete(dest);
                File.Move(tmp, dest);
            }
        }

        static void CopyLimited(Stream input, Stream output, long maxBytes)
        {
            byte[] buf = new byte[81920];
            long total = 0;
            int n;
            while ((n = input.Read(buf, 0, buf.Length)) > 0)
            {
                total += n;
                if (total > maxBytes) throw new InvalidDataException("O ficheiro contém dados demasiado grandes.");
                output.Write(buf, 0, n);
            }
        }

        static string ReadTextLimited(ZipArchiveEntry e, long maxBytes)
        {
            if (e.Length > maxBytes) throw new InvalidDataException("O ficheiro contém texto demasiado grande.");
            using (var s = e.Open())
            using (var ms = new MemoryStream())
            {
                CopyLimited(s, ms, maxBytes);
                string text = Encoding.UTF8.GetString(ms.ToArray());
                if (text.Length > 0 && text[0] == '\uFEFF') text = text.Substring(1);
                return text;
            }
        }

        static string SafeTemplate(string t)
        {
            t = (t ?? "").Trim();
            if (t.StartsWith("custom:", StringComparison.Ordinal))
                return ValidFolderName(t.Substring(7)) ? t : "blank";
            foreach (string b in Templates.BuiltIn)
                if (string.Equals(b, t, StringComparison.OrdinalIgnoreCase)) return b;
            return "blank";
        }

        static string SafeCover(string c, bool allowPhoto)
        {
            c = (c ?? "").Trim();
            if (string.Equals(c, "photo", StringComparison.OrdinalIgnoreCase)) return allowPhoto ? "photo" : "terracotta";
            foreach (string n in Covers.Names)
                if (string.Equals(n, c, StringComparison.OrdinalIgnoreCase)) return n;
            return "terracotta";
        }

        static void PutText(ZipArchive zip, string name, string text)
        {
            var e = zip.CreateEntry(name, CompressionLevel.Optimal);
            using (var s = e.Open())
            {
                byte[] b = Encoding.UTF8.GetBytes(text ?? "");
                s.Write(b, 0, b.Length);
            }
        }

        // ------------------------------------------------------------ import (upload)
        public static Journal ImportJournal(LibraryData lib, string path)
        {
            if (lib == null) throw new ArgumentNullException("lib");
            if (string.IsNullOrEmpty(path) || !File.Exists(path)) throw new FileNotFoundException("Ficheiro não encontrado.");
            try
            {
                using (var zip = ZipFile.OpenRead(path))
                {
                    if (zip.Entries.Count > MaxEntries) throw new InvalidDataException("O ficheiro contém demasiadas entradas.");
                    var entries = new Dictionary<string, ZipArchiveEntry>(StringComparer.OrdinalIgnoreCase);
                    long declaredTotal = 0;
                    foreach (var e in zip.Entries)
                    {
                        string n = (e.FullName ?? "").Replace('\\', '/').TrimStart('/');
                        if (n.Length == 0 || n.EndsWith("/")) continue;
                        if (e.Length < 0 || e.Length > MaxEntryBytes) throw new InvalidDataException("O ficheiro contém uma entrada demasiado grande.");
                        declaredTotal += e.Length;
                        if (declaredTotal > MaxTotalBytes) throw new InvalidDataException("O ficheiro é demasiado grande.");
                        if (!entries.ContainsKey(n)) entries[n] = e;
                    }

                    ZipArchiveEntry manE, jE;
                    entries.TryGetValue(ManifestName, out manE);
                    entries.TryGetValue("journal.json", out jE);
                    if (jE == null) throw new InvalidDataException("Não parece um diário Folio (falta o journal.json).");
                    if (manE != null)
                    {
                        try
                        {
                            var man = Json.Deserialize<Dictionary<string, object>>(ReadTextLimited(manE, MaxTextBytes));
                            object fmt, ver;
                            if (man != null && man.TryGetValue("format", out fmt) && fmt != null && !Format.Equals(Convert.ToString(fmt), StringComparison.OrdinalIgnoreCase))
                                throw new InvalidDataException("Formato de ficheiro não reconhecido.");
                            int v = 0;
                            if (man != null && man.TryGetValue("version", out ver) && ver != null && int.TryParse(Convert.ToString(ver), out v) && v > Version)
                                throw new InvalidDataException("Este ficheiro foi criado por uma versão mais recente do Folio.");
                        }
                        catch (InvalidDataException) { throw; }
                        catch { /* ignore a malformed manifest and rely on journal.json */ }
                    }

                    Journal src;
                    try
                    {
                        src = Json.Deserialize<Journal>(ReadTextLimited(jE, MaxTextBytes));
                    }
                    catch (Exception) { throw new InvalidDataException("O diário dentro do ficheiro está corrompido."); }
                    if (src == null) throw new InvalidDataException("O diário dentro do ficheiro está vazio.");

                    var srcPages = src.pages ?? new List<Page>();
                    if (srcPages.Count > MaxPages) throw new InvalidDataException("O diário contém demasiadas páginas.");
                    bool hasPhoto = entries.ContainsKey("cover.jpg");
                    string now = DateTime.Now.ToString("o");
                    var j = new Journal
                    {
                        id = Guid.NewGuid().ToString("N"),
                        name = UniqueName(lib, src.name),
                        cover = SafeCover(src.cover, hasPhoto),
                        defaultTemplate = SafeTemplate(src.defaultTemplate),
                        created = now, modified = now
                    };

                    // Fresh page ids double as the only folder names written on disk (never the archive's raw paths).
                    var map = new Dictionary<string, Page>(StringComparer.OrdinalIgnoreCase);
                    foreach (var sp in srcPages)
                    {
                        if (sp == null) continue;
                        var np = new Page
                        {
                            id = Guid.NewGuid().ToString("N"),
                            template = SafeTemplate(sp.template),
                            background = string.IsNullOrEmpty(sp.background) ? "#FBF9F4" : sp.background,
                            objects = sp.objects ?? new List<PageObject>(),
                            created = string.IsNullOrEmpty(sp.created) ? now : sp.created,
                            modified = now
                        };
                        np.objects.RemoveAll(o => o == null);
                        foreach (var o in np.objects) if (string.IsNullOrEmpty(o.id)) o.id = Guid.NewGuid().ToString("N");
                        j.pages.Add(np);
                        if (!string.IsNullOrEmpty(sp.id) && ValidFolderName(sp.id) && !map.ContainsKey(sp.id)) map[sp.id] = np;
                    }
                    if (j.pages.Count == 0) j.pages.Add(Storage.CreatePage(j.defaultTemplate));

                    string journalDir = Storage.JournalDir(j.id);
                    var newTemplates = new List<string>();
                    bool createdJournalDir = false;
                    try
                    {
                        Directory.CreateDirectory(journalDir);
                        createdJournalDir = true;
                        ZipArchiveEntry coverE;
                        if (hasPhoto && entries.TryGetValue("cover.jpg", out coverE)) ExtractTo(coverE, Storage.JournalCoverFile(j.id));

                        foreach (var kv in entries)
                        {
                            string n = kv.Key;
                            if (!n.StartsWith("Pages/", StringComparison.OrdinalIgnoreCase)) continue;
                            string rest = n.Substring(6);
                            int slash = rest.IndexOf('/');
                            if (slash <= 0) continue;
                            string oldId = rest.Substring(0, slash);
                            string sub = rest.Substring(slash + 1);
                            Page np;
                            if (!map.TryGetValue(oldId, out np)) continue;
                            string rel = AllowedPageRelative(sub);
                            if (rel == null) continue;
                            string pdir = Path.GetFullPath(Storage.PageDir(j, np));
                            string dest = Path.GetFullPath(Path.Combine(pdir, rel));
                            if (!dest.StartsWith(pdir + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)) continue;
                            ExtractTo(kv.Value, dest);
                        }

                        bool tplAdded = false;
                        var needed = new HashSet<string>(CustomTemplateIds(j), StringComparer.OrdinalIgnoreCase);
                        foreach (var kv in entries)
                        {
                            string n = kv.Key;
                            if (!n.StartsWith("CustomTemplates/", StringComparison.OrdinalIgnoreCase) || !n.EndsWith(".png", StringComparison.OrdinalIgnoreCase)) continue;
                            string tid = n.Substring(16, n.Length - 16 - 4);
                            if (!ValidFolderName(tid) || !needed.Contains(tid)) continue;
                            string f = Storage.CustomTemplateFile(tid);
                            if (!File.Exists(f)) { ExtractTo(kv.Value, f); newTemplates.Add(f); tplAdded = true; }
                        }
                        if (tplAdded) PageRenderer.ClearTemplateCache();

                        foreach (var np in j.pages)
                        {
                            Directory.CreateDirectory(Storage.PageDir(j, np));
                            Storage.WriteAllTextAtomic(Path.Combine(Storage.PageDir(j, np), "page.json"), Json.Serialize(np));
                        }
                        Storage.WriteJournalMetadata(j);
                    }
                    catch
                    {
                        // Do not leave a half-imported diary behind (or in the library).
                        if (createdJournalDir) { try { if (Directory.Exists(journalDir)) Directory.Delete(journalDir, true); } catch { } }
                        foreach (string f in newTemplates) { try { if (File.Exists(f)) File.Delete(f); } catch { } }
                        throw;
                    }
                    lib.journals.Add(j);
                    return j;
                }
            }
            catch (InvalidDataException) { throw; }
            catch (IOException) { throw; }
            catch (UnauthorizedAccessException) { throw; }
            catch (Exception ex) { throw new InvalidDataException("Não foi possível ler o ficheiro: " + ex.Message); }
        }

        static string UniqueName(LibraryData lib, string name)
        {
            string b = string.IsNullOrWhiteSpace(name) ? "Diário importado" : name.Trim();
            if (b.Length > 80) b = b.Substring(0, 80).Trim();
            var used = new HashSet<string>(lib.journals.Where(x => x != null).Select(x => (x.name ?? "").Trim()), StringComparer.OrdinalIgnoreCase);
            if (!used.Contains(b)) return b;
            string cand = b + " (importado)";
            int n = 2;
            while (used.Contains(cand)) cand = b + " (importado " + n++ + ")";
            return cand;
        }

        static string AllowedPageRelative(string sub)
        {
            string s = (sub ?? "").Replace('\\', '/');
            if (s.Equals("ink.bin", StringComparison.OrdinalIgnoreCase)) return "ink.bin";
            if (s.Equals("thumb.jpg", StringComparison.OrdinalIgnoreCase)) return "thumb.jpg";
            if (s.StartsWith("tiles/", StringComparison.OrdinalIgnoreCase))
            {
                string f = s.Substring(6);
                if (!f.StartsWith("tile_", StringComparison.OrdinalIgnoreCase) || !f.EndsWith(".bin", StringComparison.OrdinalIgnoreCase)) return null;
                string mid = f.Substring(5, f.Length - 5 - 4);
                string[] parts = mid.Split('_');
                if (parts.Length != 2) return null;
                int r, c;
                if (!int.TryParse(parts[0], out r) || !int.TryParse(parts[1], out c)) return null;
                if (r < 0 || r >= PageRuntime.Rows || c < 0 || c >= PageRuntime.Cols) return null;
                return Path.Combine("tiles", "tile_" + r + "_" + c + ".bin");
            }
            return null;
        }

        static void ExtractTo(ZipArchiveEntry e, string dest)
        {
            if (e.Length < 0 || e.Length > MaxEntryBytes) throw new InvalidDataException("O ficheiro contém uma entrada demasiado grande.");
            string dir = Path.GetDirectoryName(dest);
            if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
            string tmp = dest + "." + Guid.NewGuid().ToString("N").Substring(0, 8) + ".tmp";
            try
            {
                using (var input = e.Open())
                using (var output = new FileStream(tmp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                    CopyLimited(input, output, MaxEntryBytes);
                MoveIntoPlace(tmp, dest);
            }
            catch
            {
                try { if (File.Exists(tmp)) File.Delete(tmp); } catch { }
                throw;
            }
        }
    }
}
