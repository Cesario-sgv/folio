using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.IO.Compression;
using System.Text;

namespace Folio.Core
{
    /// <summary>Exports: PNG (one page), PDF (pages / whole journal), PowerPoint .pptx.</summary>
    public static class Export
    {
        public static void ExportPng(PageRuntime rt, string path, bool withBg)
        {
            using (var bmp = rt.RenderExport(withBg))
                bmp.Save(path, ImageFormat.Png);
        }

        static Bitmap Flatten(PageRuntime rt, bool withBg)
        {
            using (var exp = rt.RenderExport(withBg))
            {
                var rgb = new Bitmap(exp.Width, exp.Height, PixelFormat.Format24bppRgb);
                try
                {
                    using (var g = Graphics.FromImage(rgb))
                    {
                        // PDF/PPTX images have no alpha channel: transparent pages sit on white paper.
                        g.Clear(Color.White);
                        g.DrawImageUnscaled(exp, 0, 0);
                    }
                    return rgb;
                }
                catch
                {
                    rgb.Dispose();
                    throw;
                }
            }
        }

        static byte[] JpegBytes(Bitmap rgb, long quality)
        {
            var enc = ImageCodecInfo.GetImageEncoders();
            ImageCodecInfo jpg = null;
            foreach (var e in enc) if (e.FormatID == ImageFormat.Jpeg.Guid) { jpg = e; break; }
            if (jpg == null) throw new InvalidOperationException("Codificador JPEG indisponível.");
            using (var ep = new EncoderParameters(1))
            {
                ep.Param[0] = new EncoderParameter(System.Drawing.Imaging.Encoder.Quality, quality);
                using (var ms = new MemoryStream())
                {
                    rgb.Save(ms, jpg, ep);
                    return ms.ToArray();
                }
            }
        }

        // ------------------------------------------------------------ PDF
        public static void ExportPdf(IList<PageRuntime> pages, string path, bool withBg)
        {
            if (pages.Count == 0) throw new InvalidOperationException("Sem páginas para exportar.");
            using (var fs = new FileStream(path, FileMode.Create, FileAccess.Write))
            {
                var offsets = new List<long>();
                offsets.Add(0); // object numbering starts at 1
                Action<string> W = s => { var b = Encoding.ASCII.GetBytes(s); fs.Write(b, 0, b.Length); };
                Action<int, string> BeginObj = (num, body) => { offsets.Add(fs.Position); W(num + " 0 obj\n" + body + "\n"); };
                W("%PDF-1.4\n%\u00e2\u00e3\u00cf\u00d3\n");
                int n = pages.Count;
                BeginObj(1, "<< /Type /Catalog /Pages 2 0 R >>");
                BeginObj(2, "<< /Type /Pages /Kids [" + Kids(n) + "] /Count " + n + " >>");
                for (int i = 0; i < n; i++)
                {
                    int pageObj = 3 + i * 3, contentObj = pageObj + 1, imgObj = pageObj + 2;
                    string content = "q 768 0 0 576 0 0 cm /Im0 Do Q";
                    BeginObj(pageObj, "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 768 576] /Resources << /XObject << /Im0 " + imgObj + " 0 R >> >> /Contents " + contentObj + " 0 R >>");
                    BeginObj(contentObj, "<< /Length " + content.Length + " >>\nstream\n" + content + "\nendstream");
                    using (var rgb = Flatten(pages[i], withBg))
                    {
                        byte[] jpg = JpegBytes(rgb, 88);
                        offsets.Add(fs.Position);
                        W(imgObj + " 0 obj\n<< /Type /XObject /Subtype /Image /Width " + rgb.Width + " /Height " + rgb.Height +
                          " /ColorSpace /DeviceRGB /BitsPerComponent 8 /Filter /DCTDecode /Length " + jpg.Length + " >>\nstream\n");
                        fs.Write(jpg, 0, jpg.Length);
                        W("\nendstream\nendobj\n");
                    }
                }
                long xref = fs.Position;
                int total = offsets.Count;
                W("xref\n0 " + total + "\n");
                W("0000000000 65535 f \n");
                for (int i = 1; i < total; i++) W(offsets[i].ToString("0000000000") + " 00000 n \n");
                W("trailer\n<< /Size " + total + " /Root 1 0 R >>\nstartxref\n" + xref + "\n%%EOF\n");
            }
        }

        static string Kids(int n)
        {
            var sb = new StringBuilder();
            for (int i = 0; i < n; i++) { if (i > 0) sb.Append(' '); sb.Append((3 + i * 3) + " 0 R"); }
            return sb.ToString();
        }

        // ------------------------------------------------------------ PowerPoint (.pptx)
        public static void ExportPptx(IList<PageRuntime> pages, string path, bool withBg)
        {
            if (pages.Count == 0) throw new InvalidOperationException("Sem páginas para exportar.");
            if (File.Exists(path)) File.Delete(path);
            using (var zip = ZipFile.Open(path, ZipArchiveMode.Create))
            {
                int n = pages.Count;
                var ct = new StringBuilder();
                ct.Append("<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>\n<Types xmlns=\"http://schemas.openxmlformats.org/package/2006/content-types\">");
                ct.Append("<Default Extension=\"rels\" ContentType=\"application/vnd.openxmlformats-package.relationships+xml\"/>");
                ct.Append("<Default Extension=\"xml\" ContentType=\"application/xml\"/>");
                ct.Append("<Default Extension=\"jpeg\" ContentType=\"image/jpeg\"/>");
                ct.Append("<Override PartName=\"/ppt/presentation.xml\" ContentType=\"application/vnd.openxmlformats-officedocument.presentationml.presentation.main+xml\"/>");
                ct.Append("<Override PartName=\"/ppt/slideMasters/slideMaster1.xml\" ContentType=\"application/vnd.openxmlformats-officedocument.presentationml.slideMaster+xml\"/>");
                ct.Append("<Override PartName=\"/ppt/slideLayouts/slideLayout1.xml\" ContentType=\"application/vnd.openxmlformats-officedocument.presentationml.slideLayout+xml\"/>");
                ct.Append("<Override PartName=\"/ppt/theme/theme1.xml\" ContentType=\"application/vnd.openxmlformats-officedocument.theme+xml\"/>");
                for (int i = 1; i <= n; i++) ct.Append("<Override PartName=\"/ppt/slides/slide" + i + ".xml\" ContentType=\"application/vnd.openxmlformats-officedocument.presentationml.slide+xml\"/>");
                ct.Append("</Types>");
                Put(zip, "[Content_Types].xml", ct.ToString());
                Put(zip, "_rels/.rels", "<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>\n<Relationships xmlns=\"http://schemas.openxmlformats.org/package/2006/relationships\"><Relationship Id=\"rId1\" Type=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships/officeDocument\" Target=\"ppt/presentation.xml\"/></Relationships>");

                var pres = new StringBuilder();
                pres.Append("<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>\n<p:presentation xmlns:a=\"http://schemas.openxmlformats.org/drawingml/2006/main\" xmlns:r=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships\" xmlns:p=\"http://schemas.openxmlformats.org/presentationml/2006/main\" saveSubsetFonts=\"1\">");
                pres.Append("<p:sldMasterIdLst><p:sldMasterId id=\"2147483648\" r:id=\"rId1\"/></p:sldMasterIdLst><p:sldIdLst>");
                for (int i = 1; i <= n; i++) pres.Append("<p:sldId id=\"" + (255 + i) + "\" r:id=\"rId" + (i + 1) + "\"/>");
                pres.Append("</p:sldIdLst><p:sldSz cx=\"9144000\" cy=\"6858000\"/><p:notesSz cx=\"6858000\" cy=\"9144000\"/></p:presentation>");
                Put(zip, "ppt/presentation.xml", pres.ToString());

                var prels = new StringBuilder();
                prels.Append("<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>\n<Relationships xmlns=\"http://schemas.openxmlformats.org/package/2006/relationships\">");
                prels.Append("<Relationship Id=\"rId1\" Type=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships/slideMaster\" Target=\"slideMasters/slideMaster1.xml\"/>");
                for (int i = 1; i <= n; i++) prels.Append("<Relationship Id=\"rId" + (i + 1) + "\" Type=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships/slide\" Target=\"slides/slide" + i + ".xml\"/>");
                prels.Append("</Relationships>");
                Put(zip, "ppt/_rels/presentation.xml.rels", prels.ToString());

                const string grp = "<p:spTree><p:nvGrpSpPr><p:cNvPr id=\"1\" name=\"\"/><p:cNvGrpSpPr/><p:nvPr/></p:nvGrpSpPr><p:grpSpPr><a:xfrm><a:off x=\"0\" y=\"0\"/><a:ext cx=\"0\" cy=\"0\"/><a:chOff x=\"0\" y=\"0\"/><a:chExt cx=\"0\" cy=\"0\"/></a:xfrm></p:grpSpPr>";
                Put(zip, "ppt/slideMasters/slideMaster1.xml",
                    "<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>\n<p:sldMaster xmlns:a=\"http://schemas.openxmlformats.org/drawingml/2006/main\" xmlns:r=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships\" xmlns:p=\"http://schemas.openxmlformats.org/presentationml/2006/main\"><p:cSld>" + grp + "</p:spTree></p:cSld><p:clrMap bg1=\"lt1\" tx1=\"dk1\" bg2=\"lt2\" tx2=\"dk2\" accent1=\"accent1\" accent2=\"accent2\" accent3=\"accent3\" accent4=\"accent4\" accent5=\"accent5\" accent6=\"accent6\" hlink=\"hlink\" folHlink=\"folHlink\"/><p:sldLayoutIdLst><p:sldLayoutId id=\"2147483649\" r:id=\"rId1\"/></p:sldLayoutIdLst></p:sldMaster>");
                Put(zip, "ppt/slideMasters/_rels/slideMaster1.xml.rels",
                    "<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>\n<Relationships xmlns=\"http://schemas.openxmlformats.org/package/2006/relationships\"><Relationship Id=\"rId1\" Type=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships/slideLayout\" Target=\"../slideLayouts/slideLayout1.xml\"/><Relationship Id=\"rId2\" Type=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships/theme\" Target=\"../theme/theme1.xml\"/></Relationships>");
                Put(zip, "ppt/slideLayouts/slideLayout1.xml",
                    "<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>\n<p:sldLayout xmlns:a=\"http://schemas.openxmlformats.org/drawingml/2006/main\" xmlns:r=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships\" xmlns:p=\"http://schemas.openxmlformats.org/presentationml/2006/main\" type=\"blank\" preserve=\"1\"><p:cSld name=\"Blank\">" + grp + "</p:spTree></p:cSld><p:clrMapOvr><a:masterClrMapping/></p:clrMapOvr></p:sldLayout>");
                Put(zip, "ppt/slideLayouts/_rels/slideLayout1.xml.rels",
                    "<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>\n<Relationships xmlns=\"http://schemas.openxmlformats.org/package/2006/relationships\"><Relationship Id=\"rId1\" Type=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships/slideMaster\" Target=\"../slideMasters/slideMaster1.xml\"/></Relationships>");
                Put(zip, "ppt/theme/theme1.xml", ThemeXml());

                for (int i = 1; i <= n; i++)
                {
                    string pic = "<p:pic><p:nvPicPr><p:cNvPr id=\"2\" name=\"Page " + i + "\"/><p:cNvPicPr><a:picLocks noChangeAspect=\"1\"/></p:cNvPicPr><p:nvPr/></p:nvPicPr><p:blipFill><a:blip r:embed=\"rId2\"/><a:stretch><a:fillRect/></a:stretch></p:blipFill><p:spPr><a:xfrm><a:off x=\"0\" y=\"0\"/><a:ext cx=\"9144000\" cy=\"6858000\"/></a:xfrm><a:prstGeom prst=\"rect\"><a:avLst/></a:prstGeom></p:spPr></p:pic>";
                    Put(zip, "ppt/slides/slide" + i + ".xml",
                        "<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>\n<p:sld xmlns:a=\"http://schemas.openxmlformats.org/drawingml/2006/main\" xmlns:r=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships\" xmlns:p=\"http://schemas.openxmlformats.org/presentationml/2006/main\"><p:cSld><p:spTree><p:nvGrpSpPr><p:cNvPr id=\"1\" name=\"\"/><p:cNvGrpSpPr/><p:nvPr/></p:nvGrpSpPr><p:grpSpPr><a:xfrm><a:off x=\"0\" y=\"0\"/><a:ext cx=\"0\" cy=\"0\"/><a:chOff x=\"0\" y=\"0\"/><a:chExt cx=\"0\" cy=\"0\"/></a:xfrm></p:grpSpPr>" + pic + "</p:spTree></p:cSld><p:clrMapOvr><a:masterClrMapping/></p:clrMapOvr></p:sld>");
                    Put(zip, "ppt/slides/_rels/slide" + i + ".xml.rels",
                        "<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>\n<Relationships xmlns=\"http://schemas.openxmlformats.org/package/2006/relationships\"><Relationship Id=\"rId1\" Type=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships/slideLayout\" Target=\"../slideLayouts/slideLayout1.xml\"/><Relationship Id=\"rId2\" Type=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships/image\" Target=\"../media/image" + i + ".jpeg\"/></Relationships>");
                    using (var rgb = Flatten(pages[i - 1], withBg))
                    {
                        byte[] jpg = JpegBytes(rgb, 86);
                        var entry = zip.CreateEntry("ppt/media/image" + i + ".jpeg", CompressionLevel.NoCompression);
                        using (var s = entry.Open()) s.Write(jpg, 0, jpg.Length);
                    }
                }
            }
        }

        static void Put(ZipArchive zip, string name, string text)
        {
            var entry = zip.CreateEntry(name, CompressionLevel.Optimal);
            using (var s = entry.Open())
            {
                var b = new UTF8Encoding(false).GetBytes(text);
                s.Write(b, 0, b.Length);
            }
        }

        static string ThemeXml()
        {
            string[] colors = { "000000", "FFFFFF", "2B2B2E", "FBF9F4", "2F8F8B", "C8483B", "E5B93C", "7FA36B", "6E7F8D", "7A4E86", "3566B0", "E8883A" };
            string[] names = { "dk1", "lt1", "dk2", "lt2", "accent1", "accent2", "accent3", "accent4", "accent5", "accent6", "hlink", "folHlink" };
            var sb = new StringBuilder();
            sb.Append("<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>\n<a:theme xmlns:a=\"http://schemas.openxmlformats.org/drawingml/2006/main\" name=\"Folio\"><a:themeElements><a:clrScheme name=\"Folio\">");
            for (int i = 0; i < names.Length; i++) sb.Append("<a:" + names[i] + "><a:srgbClr val=\"" + colors[i] + "\"/></a:" + names[i] + ">");
            sb.Append("</a:clrScheme><a:fontScheme name=\"Folio\"><a:majorFont><a:latin typeface=\"Segoe UI\"/><a:ea typeface=\"\"/><a:cs typeface=\"\"/></a:majorFont><a:minorFont><a:latin typeface=\"Segoe UI\"/><a:ea typeface=\"\"/><a:cs typeface=\"\"/></a:minorFont></a:fontScheme>");
            sb.Append("<a:fmtScheme name=\"Folio\"><a:fillStyleLst><a:solidFill><a:schemeClr val=\"phClr\"/></a:solidFill><a:solidFill><a:schemeClr val=\"phClr\"/></a:solidFill><a:solidFill><a:schemeClr val=\"phClr\"/></a:solidFill></a:fillStyleLst>");
            sb.Append("<a:lnStyleLst><a:ln w=\"9525\" cap=\"flat\" cmpd=\"sng\" algn=\"ctr\"><a:solidFill><a:schemeClr val=\"phClr\"/></a:solidFill><a:prstDash val=\"solid\"/></a:ln><a:ln w=\"19050\" cap=\"flat\" cmpd=\"sng\" algn=\"ctr\"><a:solidFill><a:schemeClr val=\"phClr\"/></a:solidFill><a:prstDash val=\"solid\"/></a:ln><a:ln w=\"28575\" cap=\"flat\" cmpd=\"sng\" algn=\"ctr\"><a:solidFill><a:schemeClr val=\"phClr\"/></a:solidFill><a:prstDash val=\"solid\"/></a:ln></a:lnStyleLst>");
            sb.Append("<a:effectStyleLst><a:effectStyle><a:effectLst/></a:effectStyle><a:effectStyle><a:effectLst/></a:effectStyle><a:effectStyle><a:effectLst/></a:effectStyle></a:effectStyleLst>");
            sb.Append("<a:bgFillStyleLst><a:solidFill><a:schemeClr val=\"phClr\"/></a:solidFill><a:solidFill><a:schemeClr val=\"phClr\"/></a:solidFill><a:solidFill><a:schemeClr val=\"phClr\"/></a:solidFill></a:bgFillStyleLst></a:fmtScheme></a:themeElements></a:theme>");
            return sb.ToString();
        }
    }
}
