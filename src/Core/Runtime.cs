using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.IO.Compression;
using System.Runtime.InteropServices;

namespace Folio.Core
{
    public abstract class Op
    {
        public string Label = "";
        public abstract void Undo(PageRuntime rt);
        public abstract void Redo(PageRuntime rt);
        public abstract void Write(BinaryWriter w);
    }

    public class RasterOp : Op
    {
        public Rectangle Rect;
        public byte[] BeforePng, AfterPng;
        public override void Undo(PageRuntime rt) { rt.RestorePatch(Rect, BeforePng); }
        public override void Redo(PageRuntime rt) { rt.RestorePatch(Rect, AfterPng); }
        public override void Write(BinaryWriter w)
        {
            w.Write((byte)1);
            w.Write(Label ?? "");
            w.Write(Rect.X); w.Write(Rect.Y); w.Write(Rect.Width); w.Write(Rect.Height);
            w.Write(BeforePng == null ? 0 : BeforePng.Length); if (BeforePng != null) w.Write(BeforePng);
            w.Write(AfterPng == null ? 0 : AfterPng.Length); if (AfterPng != null) w.Write(AfterPng);
        }
        const int MaxPatchBytes = 32 * 1024 * 1024;

        static byte[] ReadPatch(BinaryReader r)
        {
            int n = r.ReadInt32();
            if (n < 0 || n > MaxPatchBytes) throw new InvalidDataException("Registo de tinta inválido.");
            if (n == 0) return null;
            byte[] data = r.ReadBytes(n);
            if (data.Length != n) throw new EndOfStreamException("Registo de tinta truncado.");
            return data;
        }

        public static RasterOp Read(BinaryReader r)
        {
            var op = new RasterOp();
            op.Label = r.ReadString();
            int x = r.ReadInt32(), y = r.ReadInt32(), w = r.ReadInt32(), h = r.ReadInt32();
            if (w < 0 || h < 0 || w > 4096 || h > 4096 || (long)w * h > 4L * 1024 * 1024)
                throw new InvalidDataException("Área de tinta inválida.");
            op.Rect = new Rectangle(x, y, w, h);
            op.BeforePng = ReadPatch(r);
            op.AfterPng = ReadPatch(r);
            return op;
        }
    }

    public class ObjectsOp : Op
    {
        public string BeforeJson, AfterJson;
        public override void Undo(PageRuntime rt)
        {
            rt.Page.objects = Json.Deserialize<List<PageObject>>(BeforeJson) ?? new List<PageObject>();
            rt.MarkAllDirty();
        }
        public override void Redo(PageRuntime rt)
        {
            rt.Page.objects = Json.Deserialize<List<PageObject>>(AfterJson) ?? new List<PageObject>();
            rt.MarkAllDirty();
        }
        public override void Write(BinaryWriter w)
        {
            w.Write((byte)2);
            w.Write(Label ?? "");
            w.Write(BeforeJson ?? ""); w.Write(AfterJson ?? "");
        }
        public static ObjectsOp Read(BinaryReader r)
        {
            return new ObjectsOp { Label = r.ReadString(), BeforeJson = r.ReadString(), AfterJson = r.ReadString() };
        }
    }

    /// <summary>Per-page runtime: raster layers, composite tiles, history and live overlay.</summary>
    public class PageRuntime
    {
        public const int PW = 1024, PH = 768, TileSize = 256, Cols = 4, Rows = 3, MaxHistory = 250;
        public Page Page;
        public Bitmap Art;          // committed raster artwork (transparent)
        public Bitmap Composite;    // cached composed page (background + template + art + objects + grain)
        public Bitmap Overlay;      // live stroke preview
        readonly bool[] tileDirty = new bool[Cols * Rows];
        public List<Op> History = new List<Op>();
        public int HistIndex;
        public bool Dirty;
        Bitmap thumb; int thumbW, thumbH; bool thumbDirty = true;
        public event Action Changed;

        public PageRuntime(Page page) : this(page, true) { }

        PageRuntime(Page page, bool init)
        {
            Page = page; page.rt = this;
            Art = new Bitmap(PW, PH, PixelFormat.Format32bppPArgb);
            Composite = new Bitmap(PW, PH, PixelFormat.Format32bppPArgb);
            Overlay = new Bitmap(PW, PH, PixelFormat.Format32bppPArgb);
            ClearArt();
            MarkAllDirty();
        }

        public static PageRuntime CloneFrom(PageRuntime src, Page page)
        {
            var rt = new PageRuntime(page);
            using (var g = Graphics.FromImage(rt.Art))
            {
                g.CompositingMode = CompositingMode.SourceCopy;
                g.DrawImageUnscaled(src.Art, 0, 0);
            }
            rt.History = new List<Op>(src.History);
            rt.HistIndex = src.HistIndex;
            rt.MarkAllDirty();
            return rt;
        }

        public void ClearArt()
        {
            using (var g = Graphics.FromImage(Art)) g.Clear(Color.Transparent);
            using (var g = Graphics.FromImage(Overlay)) g.Clear(Color.Transparent);
        }

        public void ClearOverlay()
        {
            using (var g = Graphics.FromImage(Overlay)) g.Clear(Color.Transparent);
        }

        public void ClearHistory() { History.Clear(); HistIndex = 0; }

        // ------------------------------------------------------------ composite tiles
        public void MarkAllDirty()
        {
            for (int i = 0; i < tileDirty.Length; i++) tileDirty[i] = true;
            Dirty = true; thumbDirty = true;
        }

        public void MarkDirty(Rectangle rect)
        {
            rect = Rectangle.Intersect(rect, new Rectangle(0, 0, PW, PH));
            if (rect.Width <= 0 || rect.Height <= 0) return;
            int c0 = (rect.Left) / TileSize, c1 = (rect.Right - 1) / TileSize;
            int r0 = (rect.Top) / TileSize, r1 = (rect.Bottom - 1) / TileSize;
            for (int r = r0; r <= r1; r++) for (int c = c0; c <= c1; c++) tileDirty[r * Cols + c] = true;
            Dirty = true; thumbDirty = true;
        }

        public Rectangle TileRect(int index)
        {
            int r = index / Cols, c = index % Cols;
            return new Rectangle(c * TileSize, r * TileSize, Math.Min(TileSize, PW - c * TileSize), Math.Min(TileSize, PH - r * TileSize));
        }

        public void EnsureComposite()
        {
            bool any = false;
            for (int i = 0; i < tileDirty.Length; i++) if (tileDirty[i]) { any = true; break; }
            if (!any) return;
            Color bg = PageRenderer.PageBackground(Page);
            Bitmap tpl = PageRenderer.GetTemplateBitmap(Page.template);
            using (var g = Graphics.FromImage(Composite))
            {
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
                for (int i = 0; i < tileDirty.Length; i++)
                {
                    if (!tileDirty[i]) continue;
                    var tr = TileRect(i);
                    g.ResetClip();
                    g.SetClip(tr);
                    g.Clear(bg);
                    if (tpl != null) g.DrawImageUnscaled(tpl, 0, 0);
                    g.DrawImageUnscaled(Art, 0, 0);
                    PageRenderer.DrawObjects(g, Page);
                    PageRenderer.DrawGrain(g, 0.9f);
                    tileDirty[i] = false;
                }
                g.ResetClip();
            }
            any = false;
            for (int i = 0; i < tileDirty.Length; i++) if (tileDirty[i]) { any = true; break; }
            if (!any) thumbDirty = true;
        }

        public Bitmap GetThumb(int w, int h)
        {
            EnsureComposite();
            if (thumb != null && thumbW == w && thumbH == h && !thumbDirty) return thumb;
            if (thumb != null) thumb.Dispose();
            thumb = new Bitmap(Math.Max(1, w), Math.Max(1, h), PixelFormat.Format32bppPArgb);
            using (var g = Graphics.FromImage(thumb))
            {
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                g.CompositingQuality = CompositingQuality.HighQuality;
                g.DrawImage(Composite, new Rectangle(0, 0, thumb.Width, thumb.Height));
            }
            thumbW = w; thumbH = h; thumbDirty = false;
            return thumb;
        }

        /// <summary>Flat export image; optionally without background/template/grain (transparent).</summary>
        public Bitmap RenderExport(bool withBackground)
        {
            var bmp = new Bitmap(PW, PH, PixelFormat.Format32bppPArgb);
            using (var g = Graphics.FromImage(bmp))
            {
                g.Clear(Color.Transparent);
                if (withBackground)
                {
                    g.Clear(PageRenderer.PageBackground(Page));
                    var tpl = PageRenderer.GetTemplateBitmap(Page.template);
                    if (tpl != null) g.DrawImageUnscaled(tpl, 0, 0);
                }
                g.DrawImageUnscaled(Art, 0, 0);
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
                PageRenderer.DrawObjects(g, Page);
                if (withBackground) PageRenderer.DrawGrain(g, 0.9f);
            }
            return bmp;
        }

        // ------------------------------------------------------------ patches
        // Undo/redo and on-disk tiles store exact premultiplied pixels (BGRA raw, deflate-compressed),
        // never re-encoded PNGs: replaying history or reloading a page must reproduce it bit for bit.
        public byte[] CaptureArt(Rectangle rect) { return CapturePatch(Art, rect); }

        public static byte[] CapturePatch(Bitmap bmp, Rectangle rect)
        {
            rect = Rectangle.Intersect(rect, new Rectangle(0, 0, bmp.Width, bmp.Height));
            if (rect.Width <= 0 || rect.Height <= 0) return null;
            byte[] raw = new byte[rect.Width * rect.Height * 4];
            var data = bmp.LockBits(rect, ImageLockMode.ReadOnly, PixelFormat.Format32bppPArgb);
            try
            {
                for (int y = 0; y < rect.Height; y++)
                    Marshal.Copy(IntPtr.Add(data.Scan0, y * data.Stride), raw, y * rect.Width * 4, rect.Width * 4);
            }
            finally { bmp.UnlockBits(data); }
            using (var ms = new MemoryStream())
            {
                using (var ds = new DeflateStream(ms, CompressionLevel.Optimal, true)) ds.Write(raw, 0, raw.Length);
                return ms.ToArray();
            }
        }

        public static void RestorePatchData(Bitmap bmp, Rectangle rect, byte[] packed)
        {
            if (packed == null || packed.Length == 0) return;
            rect = Rectangle.Intersect(rect, new Rectangle(0, 0, bmp.Width, bmp.Height));
            if (rect.Width <= 0 || rect.Height <= 0) return;
            int len = rect.Width * rect.Height * 4;
            byte[] raw = new byte[len];
            using (var ms = new MemoryStream(packed))
            using (var ds = new DeflateStream(ms, CompressionMode.Decompress))
            {
                int off = 0;
                while (off < len)
                {
                    int n = ds.Read(raw, off, len - off);
                    if (n <= 0) break;
                    off += n;
                }
            }
            var data = bmp.LockBits(rect, ImageLockMode.WriteOnly, PixelFormat.Format32bppPArgb);
            try
            {
                for (int y = 0; y < rect.Height; y++)
                    Marshal.Copy(raw, y * rect.Width * 4, IntPtr.Add(data.Scan0, y * data.Stride), rect.Width * 4);
            }
            finally { bmp.UnlockBits(data); }
        }

        public void RestorePatch(Rectangle rect, byte[] packed)
        {
            RestorePatchData(Art, rect, packed);
            MarkDirty(rect);
        }

        public void PushRaster(Rectangle rect, byte[] beforePng, byte[] afterPng, string label)
        {
            rect = Rectangle.Intersect(rect, new Rectangle(0, 0, PW, PH));
            if (rect.Width <= 0 || rect.Height <= 0) return;
            PushOp(new RasterOp { Rect = rect, BeforePng = beforePng, AfterPng = afterPng, Label = label });
            MarkDirty(rect);
        }

        public void PushOp(Op op)
        {
            if (HistIndex < History.Count) History.RemoveRange(HistIndex, History.Count - HistIndex);
            History.Add(op);
            HistIndex = History.Count;
            while (History.Count > MaxHistory) { History.RemoveAt(0); HistIndex--; }
            Dirty = true; thumbDirty = true;
            RaiseChanged();
        }

        public bool CanUndo { get { return HistIndex > 0; } }
        public bool CanRedo { get { return HistIndex < History.Count; } }

        public bool Undo()
        {
            if (!CanUndo) return false;
            History[HistIndex - 1].Undo(this);
            HistIndex--;
            Dirty = true; RaiseChanged();
            return true;
        }

        public bool Redo()
        {
            if (!CanRedo) return false;
            History[HistIndex].Redo(this);
            HistIndex++;
            Dirty = true; RaiseChanged();
            return true;
        }

        public string CaptureObjects() { return Json.Serialize(Page.objects); }

        public void PushObjects(string beforeJson, string label)
        {
            string after = CaptureObjects();
            if (beforeJson == after) return;
            PushOp(new ObjectsOp { BeforeJson = beforeJson, AfterJson = after, Label = label });
            MarkAllDirty();
        }

        public void RaiseChanged() { var h = Changed; if (h != null) h(); }

        // ------------------------------------------------------------ ink.bin history
        public void SaveHistory(BinaryWriter w) { WriteHistory(w, History, HistIndex); }

        public static void WriteHistory(BinaryWriter w, List<Op> history, int histIndex)
        {
            if (history == null) history = new List<Op>();
            int keep = 200;
            histIndex = Math.Max(0, Math.Min(history.Count, histIndex));
            int start = Math.Max(0, histIndex - keep);
            // Up to `keep` steps ending at the current position; redo steps are included while they fit.
            int end = Math.Min(history.Count, start + keep);
            w.Write(1); // version
            w.Write(end - start);
            w.Write(histIndex - start);
            for (int i = start; i < end; i++) history[i].Write(w);
        }

        public static void LoadHistory(BinaryReader r, PageRuntime rt)
        {
            int ver = r.ReadInt32();
            if (ver != 1) throw new InvalidDataException("Versão de histórico desconhecida.");
            int count = r.ReadInt32();
            int index = r.ReadInt32();
            if (count < 0 || count > 4096) throw new InvalidDataException("Histórico inválido.");
            rt.History.Clear();
            for (int i = 0; i < count; i++)
            {
                byte t = r.ReadByte();
                if (t == 1) rt.History.Add(RasterOp.Read(r));
                else if (t == 2) rt.History.Add(ObjectsOp.Read(r));
                else throw new InvalidDataException("Operação de histórico desconhecida.");
            }
            rt.HistIndex = Math.Max(0, Math.Min(rt.History.Count, index));
        }

        // ------------------------------------------------------------ fast buffer helpers
        public static byte[] ReadPremul(Bitmap bmp)
        {
            var data = bmp.LockBits(new Rectangle(0, 0, bmp.Width, bmp.Height), ImageLockMode.ReadOnly, PixelFormat.Format32bppPArgb);
            try
            {
                var buf = new byte[bmp.Width * bmp.Height * 4];
                for (int y = 0; y < bmp.Height; y++)
                    Marshal.Copy(IntPtr.Add(data.Scan0, y * data.Stride), buf, y * bmp.Width * 4, bmp.Width * 4);
                return buf;
            }
            finally { bmp.UnlockBits(data); }
        }

        public static void WritePremul(Bitmap bmp, byte[] buf)
        {
            if (buf == null || buf.Length != bmp.Width * bmp.Height * 4) throw new ArgumentException("Tamanho do buffer não corresponde à imagem.", "buf");
            var data = bmp.LockBits(new Rectangle(0, 0, bmp.Width, bmp.Height), ImageLockMode.WriteOnly, PixelFormat.Format32bppPArgb);
            try
            {
                for (int y = 0; y < bmp.Height; y++)
                    Marshal.Copy(buf, y * bmp.Width * 4, IntPtr.Add(data.Scan0, y * data.Stride), bmp.Width * 4);
            }
            finally { bmp.UnlockBits(data); }
        }

        public static void CopyRect(Bitmap src, Rectangle rect, Bitmap dst)
        {
            using (var g = Graphics.FromImage(dst))
            {
                g.CompositingMode = CompositingMode.SourceCopy;
                g.InterpolationMode = InterpolationMode.NearestNeighbor;
                g.PixelOffsetMode = PixelOffsetMode.Half;
                g.DrawImage(src, rect, rect, GraphicsUnit.Pixel);
            }
        }
    }
}
