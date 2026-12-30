using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Windows.Forms;
using Folio.Core;
using Folio.UI;

namespace Folio
{
    public class FloatingItem
    {
        public bool isClip;
        public Bitmap bmp;
        public RectangleF rect;   // page coordinates (1024 x 768 space)
        public float rotation;    // degrees
    }

    public class BarBtn
    {
        public string Id, Label, Icon;
        public BtnStyle Style;
        public Action Click;
    }

    public partial class MainForm
    {
        public const int PW = PageRuntime.PW, PH = PageRuntime.PH;

        // ------------------------------------------------------------ canvas state
        public float zoom = 1f, zoomTarget = 1f;
        public PointF pan = PointF.Empty, panTarget = PointF.Empty;
        public float trayT = 0f, trayTarget = 1f;
        public float openT = 1f;
        public bool trayHidden;
        public Tool tool = Tool.Draw;
        Tool previousTool = Tool.Draw, lastColorTool = Tool.Draw;
        readonly List<string> photoQueue = new List<string>();
        float floatGuideX = float.NaN, floatGuideY = float.NaN;
        const string PhotoFilter = "Imagens|*.png;*.jpg;*.jpeg;*.bmp;*.gif;*.tif;*.tiff|Todos os ficheiros|*.*";

        RectangleF canvasPageRect = RectangleF.Empty;
        float canvasScale = 1f;

        readonly StrokeEngine engine = new StrokeEngine();
        bool strokeActive;

        public FloatingItem floating;
        int floatHandle = -1;
        PointF floatStartPointer, floatStartCenter;
        float floatStartW, floatStartH, floatStartAngle, floatStartRot;

        // diagram / object moving
        bool diagActive, diagMoving, diagMoved, diagDup;
        Pt diagStart, diagCur;
        readonly List<Pt> diagRaw = new List<Pt>();
        PageObject diagObj, diagOrig;
        string diagBeforeJson;

        // fill polygon
        bool fillPolyActive;
        readonly List<Pt> fillPts = new List<Pt>();
        Pt fillStartPt;

        // cut
        bool cutActive, cutRectSel;
        readonly List<Pt> cutLasso = new List<Pt>();
        Pt cutStart, cutCur;

        // spotlight
        bool spotActive;
        Pt spotStart, spotCur;

        // text + selection
        public string selectedObjectId;
        public bool eyedropperActive;
        bool textMoved, textNewTap;
        Pt textStartPt;
        PageObject textDragObj, textOrigObj;
        string textBeforeJson;

        // pan drag
        Point panLastMouse;
        [System.Runtime.InteropServices.DllImport("user32.dll")] static extern short GetAsyncKeyState(int vKey);

        // grid scroll (pages grid view)
        float gridScroll, gridScrollTarget;

        // ------------------------------------------------------------ helpers
        static string NextStyle(string s)
        {
            switch (s)
            {
                case "Title": return "Body";
                case "Body": return "Bullet";
                case "Bullet": return "Checkbox";
                default: return "Title";
            }
        }

        public static string StyleLabel(string s)
        {
            switch (s)
            {
                case "Title": return "Título";
                case "Body": return "Corpo";
                case "Bullet": return "Lista";
                case "Checkbox": return "Caixa";
            }
            return s ?? "";
        }

        public static string ShapeLabel(string kind)
        {
            switch (kind)
            {
                case "Line": return "Linha";
                case "Arc": return "Arco";
                case "Circle": return "Círculo";
                case "Ellipse": return "Elipse";
                case "Triangle": return "Triângulo";
                case "Rect": return "Retângulo";
                case "Diamond": return "Losango";
                case "Polygon": return "Polígono";
                case "Star": return "Estrela";
                case "Arrow": return "Seta";
                case "Polyline": return "Traço livre";
            }
            return kind ?? "";
        }

        static bool IsStrokeTool(Tool t)
        {
            return t == Tool.Draw || t == Tool.Sketch || t == Tool.Outline || t == Tool.Write || t == Tool.Colour || t == Tool.Erase || t == Tool.Blend;
        }

        public static string ToolIcon(Tool t)
        {
            switch (t)
            {
                case Tool.Draw: return "pen";
                case Tool.Sketch: return "pencil";
                case Tool.Outline: return "marker";
                case Tool.Write: return "nib";
                case Tool.Colour: return "brush";
                case Tool.Erase: return "eraser";
                case Tool.Blend: return "finger";
                case Tool.Diagram: return "shapes";
                case Tool.Fill: return "bucket";
                case Tool.Cut: return "scissors";
                case Tool.Photo: return "photo";
                case Tool.Text: return "text";
                case Tool.Spotlight: return "spot";
            }
            return "pen";
        }

        public List<Color> Palette()
        {
            var list = new List<Color>();
            foreach (var h in (S.palette ?? "").Split(','))
            {
                string hh = h.Trim();
                if (hh.Length >= 6) { try { list.Add(ColorMath.Hex(hh)); } catch { } }
            }
            if (list.Count == 0) list.Add(Color.FromArgb(0x2B, 0x2B, 0x2E));
            return list;
        }

        public void SavePalette(List<Color> cols)
        {
            var parts = new List<string>();
            foreach (var c in cols) parts.Add(ColorMath.ToHex(c).TrimStart('#'));
            S.palette = string.Join(",", parts.ToArray());
            saveDueAt = NowSec + 0.5f;
        }

        public Color ToolColor(Tool t)
        {
            string key = Tools.ColorKey(t);
            string hex;
            if (key != null && S.toolColors != null && S.toolColors.TryGetValue(key, out hex))
            {
                var c = ColorMath.Hex(hex);
                return Color.FromArgb(255, c.R, c.G, c.B);
            }
            var pal = Palette();
            return pal[0];
        }

        public void SetToolColour(Tool t, Color c)
        {
            string key = Tools.ColorKey(t);
            if (key == null) return;
            if (S.toolColors == null) S.toolColors = new Dictionary<string, string>();
            S.toolColors[key] = ColorMath.ToHex(c);
            lastColorTool = t;
            saveDueAt = NowSec + 0.6f;
            Invalidate();
        }

        public void SetColour(Tool t, Color c) { SetToolColour(t, c); }

        public Tool ActiveColourTool
        {
            get { return Tools.ColorKey(tool) != null ? tool : lastColorTool; }
        }

        public Color ActiveColour
        {
            get { return ToolColor(ActiveColourTool); }
            set { SetToolColour(ActiveColourTool, value); }
        }

        public void RefreshPalette()
        {
            saveDueAt = NowSec + 0.5f;
            Invalidate();
        }

        // ------------------------------------------------------------ layout
        RectangleF ComputePageRect(float z, PointF p, out float scale)
        {
            float W = ClientSize.Width, H = ClientSize.Height;
            float top = 46f, bottomReserve = 86f;
            float vw = W, vh = Math.Max(120f, H - top - bottomReserve);
            float fit = Math.Min((vw - 90f) / 1024f, (vh - 34f) / 768f);
            fit = Math.Max(0.2f, fit);
            scale = fit * z;
            float pw = 1024f * scale, ph = 768f * scale;
            float cx = W / 2f + p.X, cy = top + vh / 2f + p.Y;
            return new RectangleF(cx - pw / 2f, cy - ph / 2f, pw, ph);
        }

        RectangleF CurrentPageRect(out float scale)
        {
            return ComputePageRect(zoom, pan, out scale);
        }

        PointF Map(PointF p, RectangleF pr)
        {
            return new PointF(pr.X + p.X / 1024f * pr.Width, pr.Y + p.Y / 768f * pr.Height);
        }

        PointF MapPt(Pt p, RectangleF pr)
        {
            return new PointF(pr.X + p.X / 1024f * pr.Width, pr.Y + p.Y / 768f * pr.Height);
        }

        public Pt ClientToPage(Point p)
        {
            var pr = canvasPageRect.Width > 1f ? canvasPageRect : CurrentPageRect(out canvasScale);
            return new Pt((p.X - pr.X) / pr.Width * 1024f, (p.Y - pr.Y) / pr.Height * 768f);
        }

        Pt ScreenToPage(PointF p, RectangleF pr)
        {
            return new Pt((p.X - pr.X) / pr.Width * 1024f, (p.Y - pr.Y) / pr.Height * 768f);
        }

        Pt ScreenToPageCurrent(PointF p)
        {
            var pr = CurrentPageRect(out float sc);
            return ScreenToPage(p, pr);
        }

        static bool InPage(Pt p) { return p.X >= 0 && p.Y >= 0 && p.X <= PW && p.Y <= PH; }

        static Pt ClampPage(Pt p) { return new Pt(Geo.Clamp(p.X, 0, PW), Geo.Clamp(p.Y, 0, PH)); }

        static RectangleF RectBetween(Pt a, Pt b)
        {
            return new RectangleF(Math.Min(a.X, b.X), Math.Min(a.Y, b.Y), Math.Abs(a.X - b.X), Math.Abs(a.Y - b.Y));
        }

        static PointF Mid(PointF a, PointF b) { return new PointF((a.X + b.X) / 2f, (a.Y + b.Y) / 2f); }

        static float Dist(PointF a, PointF b) { float dx = a.X - b.X, dy = a.Y - b.Y; return (float)Math.Sqrt(dx * dx + dy * dy); }

        PointF ClampPan(float z, PointF p)
        {
            float W = ClientSize.Width, H = ClientSize.Height;
            float top = 46f, bottomReserve = 86f;
            float vw = W, vh = Math.Max(120f, H - top - bottomReserve);
            float fit = Math.Max(0.2f, Math.Min((vw - 90f) / 1024f, (vh - 34f) / 768f));
            float sc = fit * z;
            float pw = 1024f * sc, ph = 768f * sc;
            float bx = W / 2f - pw / 2f, by = top + vh / 2f - ph / 2f;
            float left, right, topL, botL;
            if (pw <= W - 60f) { left = 24f - bx; right = W - 24f - (bx + pw); }
            else { left = 90f - (bx + pw); right = W - 90f - bx; }
            float viewBottom = H - (trayT > 0.5f ? 104f : 26f);
            if (ph <= viewBottom - top - 16f) { topL = top + 8f - by; botL = viewBottom - 8f - (by + ph); }
            else { topL = (top + 60f) - (by + ph); botL = viewBottom - 60f - by; }
            return new PointF(Geo.Clamp(p.X, Math.Min(left, right), Math.Max(left, right)), Geo.Clamp(p.Y, Math.Min(topL, botL), Math.Max(topL, botL)));
        }

        void ClampCanvasPan()
        {
            if (panTarget != pan)
            {
                panTarget = ClampPan(zoomTarget, panTarget);
                pan = panTarget;
            }
            pan = ClampPan(zoom, pan);
            panTarget = ClampPan(zoomTarget, panTarget);
        }

        void ZoomAt(PointF anchor, float newZoom)
        {
            newZoom = Geo.Clamp(newZoom, 0.4f, 6f);
            var pr0 = CurrentPageRect(out float sc0);
            Pt pp = ScreenToPage(anchor, pr0);
            var b2 = ComputePageRect(newZoom, PointF.Empty, out float sc2);
            var np = new PointF(anchor.X - b2.X - pp.X * sc2, anchor.Y - b2.Y - pp.Y * sc2);
            zoomTarget = newZoom;
            S.lastZoom = newZoom;
            panTarget = ClampPan(newZoom, np);
            if (ReduceMotion) { zoom = zoomTarget; pan = panTarget; }
            Invalidate();
        }

        void ZoomStep(float factor)
        {
            float W = ClientSize.Width, H = ClientSize.Height;
            ZoomAt(new PointF(W / 2f, 46f + Math.Max(120f, H - 46f - 86f) / 2f), zoomTarget * factor);
        }

        bool StepCanvasAnimations(float dt)
        {
            bool anim = false;
            if (StepToward(ref zoom, zoomTarget, 14f, dt)) anim = true;
            float px = pan.X, py = pan.Y;
            if (StepToward(ref px, panTarget.X, 16f, dt)) anim = true;
            if (StepToward(ref py, panTarget.Y, 16f, dt)) anim = true;
            pan = new PointF(px, py);
            if (StepToward(ref trayT, trayTarget, 16f, dt)) anim = true;
            if (openT < 1f) { openT = ReduceMotion ? 1f : Math.Min(1f, openT + dt / 0.32f); anim = true; }
            return anim;
        }

        void StartPan(Point p)
        {
            if (view != ViewKind.Canvas) return;
            coreDrag = CoreDrag.Pan;
            panLastMouse = p;
            mouseLeftDown = false;
            Cursor = Cursors.SizeAll;
            Invalidate();
        }

        void PanMove(MouseEventArgs e)
        {
            float dx = e.X - panLastMouse.X, dy = e.Y - panLastMouse.Y;
            panLastMouse = e.Location;
            pan = ClampPan(zoom, new PointF(pan.X + dx, pan.Y + dy));
            panTarget = pan;
            Invalidate();
        }

        void EndPan()
        {
            if (coreDrag != CoreDrag.Pan) return;
            coreDrag = CoreDrag.None;
            panTarget = ClampPan(zoomTarget, pan);
            Cursor = Cursors.Default;
            Invalidate();
        }

        static string FitText(Graphics g, string s, Font f, float maxW)
        {
            if (string.IsNullOrEmpty(s)) return "";
            if (Ui.Measure(g, s, f).Width <= maxW) return s;
            while (s.Length > 1 && Ui.Measure(g, s + "…", f).Width > maxW) s = s.Substring(0, s.Length - 1);
            return s + "…";
        }

        // ------------------------------------------------------------ navigation
        public void OpenCanvas(Journal j, Page p, bool fromGrid)
        {
            if (j == null || p == null) return;
            if (page != null && page != p && floating != null) FloatCommit();
            if (strokeActive) { engine.Cancel(); strokeActive = false; }
            journal = j; page = p; returnToGrid = fromGrid;
            view = ViewKind.Canvas;
            EnsureRuntimeFor(j, p);
            selectedObjectId = null; floating = null; floatHandle = -1; viewDragging = false;
            photoQueue.Clear(); floatGuideX = floatGuideY = float.NaN;
            eyedropperActive = false; diagActive = false; spotActive = false; cutActive = false; fillPolyActive = false;
            zoom = zoomTarget = 1f; pan = panTarget = PointF.Empty;
            openT = ReduceMotion ? 1f : 0f;
            trayHidden = false;
            trayT = S.trayVisible ? 0.55f : 0f;
            trayTarget = S.trayVisible ? 1f : 0f;
            S.lastJournalId = j.id;
            if (Tools.ColorKey(tool) != null) lastColorTool = tool;
            if (tool == Tool.Photo) tool = previousTool;
            lib.selectedJournalId = j.id;
            saveDueAt = NowSec + 0.4f;
            Invalidate();
        }

        public void LeaveCanvas()
        {
            if (page == null) return;
            if (floating != null) FloatCommit();
            photoQueue.Clear(); floatGuideX = floatGuideY = float.NaN;
            if (strokeActive) { engine.End(NowMs); strokeActive = false; }
            viewDragging = false; floatHandle = -1;
            try { Storage.SavePage(journal, page); } catch { }
            dirtyPages.Remove(page);
            int idx = journal.pages.IndexOf(page);
            view = returnToGrid ? ViewKind.Grid : ViewKind.Butterfly;
            if (!returnToGrid && idx >= 0)
            {
                spreadTarget = BfCompact ? idx : idx / 2;
                spread = ReduceMotion ? spreadTarget : Math.Max(0, Math.Min(spread, spreadTarget > spread ? spreadTarget - 0.5f : spreadTarget + 0.5f));
                EnsureSpreadRuntime();
            }
            if (returnToGrid) { gridLifting = false; gridHoverIdx = -1; gridHoverIdx = -1; }
            Sound.Tick(S.sound);
            saveDueAt = NowSec + 0.3f;
            Invalidate();
        }

        void GotoAdjacentPage(int dir)
        {
            if (journal == null || page == null) return;
            int idx = journal.pages.IndexOf(page);
            int n = idx + dir;
            if (n < 0 || n >= journal.pages.Count) { ShowToast(dir > 0 ? "Já estás na última página" : "Já estás na primeira página"); return; }
            if (floating != null) FloatCommit();
            try { Storage.SavePage(journal, page); } catch { }
            dirtyPages.Remove(page);
            OpenCanvas(journal, journal.pages[n], returnToGrid);
            ShowToast("Página " + (n + 1) + " de " + journal.pages.Count, 1.2f);
        }

        // ------------------------------------------------------------ tool selection
        void SelectTool(Tool t)
        {
            photoQueue.Clear();
            if (floating != null) FloatCommit();
            if (t == Tool.Photo) { if (ImportPhoto()) Invalidate(); return; }
            if (t != tool) { previousTool = Tools.ColorKey(tool) != null ? tool : previousTool; }
            tool = t;
            trayHidden = false; trayTarget = S.trayVisible ? 1 : 0;
            if (Tools.ColorKey(t) != null) lastColorTool = t;
            selectedObjectId = null; eyedropperActive = false;
            Sound.Tick(S.sound);
            Invalidate();
        }

        void ToggleTray()
        {
            trayHidden = !trayHidden;
            trayTarget = (S.trayVisible && !trayHidden) ? 1f : 0f;
            Invalidate();
        }

        // ------------------------------------------------------------ input dispatch
        void CanvasRightClick(MouseEventArgs e)
        {
            if (floating != null) { FloatCommit(); AdvancePhotoQueue(); Invalidate(); }
        }

        void CanvasDoubleClick(MouseEventArgs e)
        {
            if (presentation || floating == null || floating.isClip) return;
            if (FloatHit(e.Location) >= 0) FloatReplacePhoto();
        }

        void CanvasCursor(Point p)
        {
            if (presentation) { Cursor = Cursors.Default; return; }
            if (floating != null)
            {
                int h = FloatHit(p);
                if (h == 5) { Cursor = Cursors.SizeAll; return; }
                if (h == 4) { Cursor = Cursors.Hand; return; }
                if (h == 0 || h == 2) { Cursor = Cursors.SizeNWSE; return; }
                if (h == 1 || h == 3) { Cursor = Cursors.SizeNESW; return; }
                if (h == 6 || h == 7) { Cursor = Cursors.SizeNS; return; }
                if (h == 8 || h == 9) { Cursor = Cursors.SizeWE; return; }
            }
            if (eyedropperActive) { Cursor = Cursors.Cross; return; }
            if (IsStrokeTool(tool) || tool == Tool.Text || tool == Tool.Cut || tool == Tool.Spotlight) { Cursor = Cursors.Cross; return; }
            if (tool == Tool.Fill || tool == Tool.Diagram) { Cursor = Cursors.Hand; return; }
            Cursor = Cursors.Default;
        }

        // ------------------------------------------------------------ canvas input
        void CanvasDown(MouseEventArgs e)
        {
            if (presentation) return;
            if (page == null || journal == null) return;
            if ((GetAsyncKeyState(0x20) & 0x8000) != 0) { StartPan(e.Location); return; }
            var rt = page.rt; if (rt == null) return;
            PointF m = e.Location;
            Pt pp = ScreenToPageCurrent(m);

            if (floating != null)
            {
                int h = FloatHit(m);
                if (h >= 0)
                {
                    floatHandle = h; viewDragging = true; mouseLeftDown = true;
                    floatGuideX = floatGuideY = float.NaN;
                    floatStartPointer = new PointF(pp.X, pp.Y);
                    floatStartCenter = new PointF(floating.rect.X + floating.rect.Width / 2f, floating.rect.Y + floating.rect.Height / 2f);
                    floatStartW = floating.rect.Width; floatStartH = floating.rect.Height; floatStartRot = floating.rotation;
                    floatStartAngle = (float)Math.Atan2(pp.Y - floatStartCenter.Y, pp.X - floatStartCenter.X);
                    return;
                }
                FloatCommit();
                AdvancePhotoQueue();
                Invalidate();
                return;
            }

            if (eyedropperActive || (ModifierKeys & Keys.Alt) != 0)
            {
                PickColorAt(pp); eyedropperActive = false; Invalidate(); return;
            }
            if (!InPage(pp)) return;

            if (tool == Tool.Photo) { ImportPhoto(); return; }
            if (IsStrokeTool(tool)) { BeginStroke(rt, pp); return; }

            mouseLeftDown = true;
            dragStartScreen = e.Location;
            switch (tool)
            {
                case Tool.Diagram: DiagramDown(pp); break;
                case Tool.Fill: FillDown(pp); break;
                case Tool.Cut: CutDown(pp); break;
                case Tool.Spotlight: SpotlightDown(pp); break;
                case Tool.Text: TextDown(pp); break;
            }
        }

        void BeginStroke(PageRuntime rt, Pt pp)
        {
            selectedObjectId = null;
            engine.Begin(rt, tool, ToolColor(tool), pp, NowMs, 0.55f);
            strokeActive = true; viewDragging = true;
            Invalidate();
        }

        void CanvasMove(MouseEventArgs e)
        {
            if (coreDrag == CoreDrag.Pan) { PanMove(e); return; }
            if (!viewDragging) return;
            if (page == null || page.rt == null) return;
            PointF m = e.Location;
            Pt pp = ScreenToPageCurrent(m);

            if (strokeActive) { engine.Move(pp, NowMs, 0.55f); return; }
            if (floating != null && floatHandle != -1) { FloatDrag(pp); Invalidate(); return; }

            switch (tool)
            {
                case Tool.Diagram: DiagramMove(pp); break;
                case Tool.Fill: FillMove(pp); break;
                case Tool.Cut: CutMove(pp); break;
                case Tool.Text: TextMove(pp); break;
                case Tool.Spotlight: spotCur = ClampPage(pp); break;
            }
            Invalidate();
        }

        void CanvasUp(MouseEventArgs e)
        {
            if (page == null || page.rt == null) { viewDragging = false; strokeActive = false; floatHandle = -1; return; }
            if (strokeActive)
            {
                engine.End(NowMs); strokeActive = false; viewDragging = false;
                Invalidate(); return;
            }
            if (floating != null && floatHandle != -1) { floatHandle = -1; viewDragging = false; floatGuideX = floatGuideY = float.NaN; Invalidate(); return; }
            if (!viewDragging) return;
            viewDragging = false;
            Pt pp = ScreenToPageCurrent(e.Location);
            if (!InPage(pp)) pp = ClampPage(pp);
            switch (tool)
            {
                case Tool.Diagram: DiagramUp(pp); break;
                case Tool.Fill: FillUp(pp); break;
                case Tool.Cut: CutUp(pp); break;
                case Tool.Spotlight: SpotlightUp(pp); break;
                case Tool.Text: TextUp(pp); break;
            }
            Invalidate();
        }

        void CanvasHover(Point p)
        {
            CanvasCursor(p);
            if (floating != null || tool == Tool.Diagram || tool == Tool.Text || tool == Tool.Cut || tool == Tool.Fill)
            {
                // no-op: cursor already updated
            }
        }

        void CanvasWheel(MouseEventArgs e)
        {
            if (e.Delta == 0) return;
            if (presentation) { StepPresentation(e.Delta < 0 ? 1 : -1); return; }
            float f = (float)Math.Pow(1.12, e.Delta / 120f);
            ZoomAt(e.Location, zoomTarget * f);
        }

        // ------------------------------------------------------------ undo / redo / selection
        void DoUndo()
        {
            if (page == null || page.rt == null) return;
            if (floating != null) FloatCommit();
            if (page.rt.Undo()) { selectedObjectId = null; Sound.Tock(S.sound); Invalidate(); }
        }

        void DoRedo()
        {
            if (page == null || page.rt == null) return;
            if (floating != null) FloatCommit();
            if (page.rt.Redo()) { selectedObjectId = null; Sound.Tick(S.sound); Invalidate(); }
        }

        PageObject SelObj
        {
            get
            {
                if (selectedObjectId == null || page == null) return null;
                foreach (var o in page.objects) if (o.id == selectedObjectId) return o;
                return null;
            }
        }

        PageObject HitObjectAt(Pt p, float tol)
        {
            if (page == null) return null;
            for (int i = page.objects.Count - 1; i >= 0; i--)
                if (PageRenderer.HitTestObject(page.objects[i], p, tol)) return page.objects[i];
            return null;
        }

        void DeleteSelection()
        {
            var o = SelObj;
            if (o == null) { selectedObjectId = null; return; }
            string before = page.rt.CaptureObjects();
            page.objects.Remove(o);
            page.rt.PushObjects(before, "Eliminar objeto");
            selectedObjectId = null;
            Sound.Tock(S.sound);
            ShowToast("Objeto eliminado", 1.4f);
        }

        void DuplicateObject(PageObject o)
        {
            if (o == null) return;
            string before = page.rt.CaptureObjects();
            var c = o.Clone(); c.id = Guid.NewGuid().ToString("N");
            if (c.type == "text") { c.x += 20; c.y += 20; }
            else if (c.pts != null) for (int i = 0; i + 1 < c.pts.Length; i += 2) { c.pts[i] += 20; c.pts[i + 1] += 20; }
            page.objects.Add(c);
            page.rt.PushObjects(before, "Duplicar objeto");
            selectedObjectId = c.id;
            Sound.Pop(S.sound);
        }

        void CycleSelectedStyle()
        {
            var o = SelObj;
            if (o == null || o.type != "text") return;
            string before = page.rt.CaptureObjects();
            o.style = NextStyle(o.style);
            page.rt.PushObjects(before, "Estilo de texto");
            Sound.Tick(S.sound);
            ShowToast("Estilo: " + StyleLabel(o.style), 1.3f);
        }

        static void ApplyObjectDelta(PageObject o, PageObject orig, Pt d)
        {
            if (o.type == "text" || orig.pts == null) { o.x = orig.x + d.X; o.y = orig.y + d.Y; }
            else
            {
                if (o.pts == null || o.pts.Length != orig.pts.Length) o.pts = (float[])orig.pts.Clone();
                for (int i = 0; i + 1 < orig.pts.Length; i += 2) { o.pts[i] = orig.pts[i] + d.X; o.pts[i + 1] = orig.pts[i + 1] + d.Y; }
            }
        }

        void PickColorAt(Pt pp)
        {
            if (page == null || page.rt == null) return;
            var rt = page.rt; rt.EnsureComposite();
            int x = Math.Max(0, Math.Min(PW - 1, (int)pp.X)), y = Math.Max(0, Math.Min(PH - 1, (int)pp.Y));
            Color c = rt.Composite.GetPixel(x, y);
            Tool target = Tools.ColorKey(tool) != null ? tool : lastColorTool;
            SetToolColour(target, Color.FromArgb(255, c.R, c.G, c.B));
            Sound.Tick(S.sound);
            ShowToast("Cor escolhida: " + ColorMath.ToHex(c), 1.5f);
        }

        // ------------------------------------------------------------ diagram
        void DiagramDown(Pt pp)
        {
            diagActive = true; diagMoving = false; diagMoved = false; diagDup = false;
            diagRaw.Clear(); diagRaw.Add(pp);
            diagStart = diagCur = pp; diagObj = null; diagOrig = null; diagBeforeJson = null;
            var hit = HitObjectAt(pp, 12f);
            if (hit != null)
            {
                diagMoving = true;
                diagBeforeJson = page.rt.CaptureObjects();
                diagDup = (ModifierKeys & Keys.Shift) != 0;
                if (diagDup) { var c = hit.Clone(); c.id = Guid.NewGuid().ToString("N"); page.objects.Add(c); diagObj = c; }
                else diagObj = hit;
                diagOrig = diagObj.Clone();
                selectedObjectId = diagObj.id;
                Sound.Tick(S.sound);
            }
            else selectedObjectId = null;
            viewDragging = true;
        }

        void DiagramMove(Pt pp)
        {
            diagCur = pp;
            if (diagMoving)
            {
                var d = new Pt(pp.X - diagStart.X, pp.Y - diagStart.Y);
                if (Math.Abs(d.X) > 1f || Math.Abs(d.Y) > 1f) diagMoved = true;
                ApplyObjectDelta(diagObj, diagOrig, d);
                page.rt.MarkAllDirty();
            }
            else
            {
                if (diagRaw.Count == 0 || Geo.Dist(diagRaw[diagRaw.Count - 1], pp) >= 2.5f)
                {
                    if (diagRaw.Count >= 2 && (ModifierKeys & Keys.Shift) != 0)
                    {
                        var a = diagRaw[0];
                        var dir = Geo.SnapDirection(pp - a, 15f);
                        pp = new Pt(a.X + dir.X, a.Y + dir.Y);
                    }
                    diagRaw.Add(pp);
                }
            }
        }

        void DiagramUp(Pt pp)
        {
            var rt = page.rt;
            if (diagMoving)
            {
                diagMoving = false; diagActive = false;
                if (diagMoved || diagDup)
                {
                    rt.PushObjects(diagBeforeJson, diagDup ? "Duplicar forma" : "Mover forma");
                    Sound.Pop(S.sound);
                }
                diagObj = null; diagOrig = null;
                return;
            }
            diagActive = false;
            float len = Geo.PathLength(diagRaw);
            float dragDist = Geo.Dist(diagStart, pp);
            if (diagRaw.Count < 2 || dragDist < 7f || len < 14f) { selectedObjectId = null; return; }
            if (Geo.Dist(diagRaw[diagRaw.Count - 1], pp) > 1.5f) diagRaw.Add(pp);
            var rec = Recognizer.Recognize(diagRaw);
            PageObject o; string label;
            if (rec != null)
            {
                o = new PageObject { type = "shape", shape = rec.Kind, closed = rec.Closed, color = ColorMath.ToHex(ToolColor(Tool.Diagram)), width = 3f };
                o.SetPoints(rec.Points); label = "Forma";
            }
            else
            {
                var simp = Geo.Rdp(diagRaw, 0.8f);
                if (simp.Count < 2) simp = new List<Pt>(diagRaw);
                o = new PageObject { type = "shape", shape = "Polyline", closed = false, color = ColorMath.ToHex(ToolColor(Tool.Diagram)), width = 3f };
                o.SetPoints(simp); label = "Traço livre";
            }
            string before = rt.CaptureObjects();
            page.objects.Add(o);
            rt.PushObjects(before, label);
            selectedObjectId = o.id;
            Sound.Pop(S.sound);
            if (rec != null) ShowToast("Forma reconhecida: " + ShapeLabel(rec.Kind), 1.6f);
            else ShowToast("Rascunho mantido como traço livre", 1.5f);
        }

        // ------------------------------------------------------------ fill
        void FillDown(Pt pp)
        {
            fillPolyActive = false; fillPts.Clear(); fillStartPt = pp; fillPts.Add(pp);
            viewDragging = true;
            selectedObjectId = null;
        }

        float HandleLen(float pagePx) { var pr = CurrentPageRect(out float sc); return pagePx / Math.Max(0.05f, sc); }

        void FillMove(Pt pp)
        {
            if (!fillPolyActive)
            {
                if (Geo.Dist(fillStartPt, pp) > Math.Max(5f, HandleLen(6f))) fillPolyActive = true;
                else return;
            }
            if (Geo.Dist(fillPts[fillPts.Count - 1], pp) >= Math.Max(2.5f, HandleLen(3f))) fillPts.Add(pp);
        }

        void FillUp(Pt pp)
        {
            var rt = page.rt;
            if (!fillPolyActive)
            {
                var rr = StrokeEngine.FloodFill(rt, fillStartPt, ToolColor(Tool.Fill));
                if (rr.IsEmpty) ShowToast("Toca dentro de uma forma para a preencher");
                else { Sound.Pop(S.sound); ShowToast("Preenchido", 1.2f); }
                return;
            }
            fillPolyActive = false;
            if (fillPts.Count < 3) return;
            if (Math.Abs(Geo.SignedArea(fillPts)) < 60f) { ShowToast("Área demasiado pequena", 1.3f); return; }
            var r = StrokeEngine.FillPolygon(rt, fillPts, ToolColor(Tool.Fill));
            if (!r.IsEmpty) Sound.Pop(S.sound);
        }

        // ------------------------------------------------------------ cut
        void CutDown(Pt pp)
        {
            cutActive = true; cutRectSel = (ModifierKeys & Keys.Shift) != 0;
            cutLasso.Clear(); cutLasso.Add(pp);
            cutStart = cutCur = pp; viewDragging = true;
            selectedObjectId = null;
        }

        void CutMove(Pt pp)
        {
            cutCur = ClampPage(pp);
            if (!cutRectSel && Geo.Dist(cutLasso[cutLasso.Count - 1], pp) >= Math.Max(2.5f, HandleLen(3f))) cutLasso.Add(pp);
        }

        void CutUp(Pt pp)
        {
            cutActive = false;
            var rt = page.rt;
            List<Pt> poly;
            if (cutRectSel)
            {
                var r = RectBetween(cutStart, cutCur);
                if (r.Width < 8 || r.Height < 8) return;
                poly = new List<Pt> { new Pt(r.Left, r.Top), new Pt(r.Right, r.Top), new Pt(r.Right, r.Bottom), new Pt(r.Left, r.Bottom) };
            }
            else
            {
                if (cutLasso.Count < 4 || Geo.PathLength(cutLasso) < 24f) { ShowToast("Desenha um laço à volta do que queres recortar (Shift = retângulo)", 2.2f); return; }
                var simp = Geo.Rdp(cutLasso, 1.0f);
                if (simp.Count < 3) { ShowToast("Laço demasiado pequeno", 1.4f); return; }
                poly = simp;
            }
            var bb = Geo.Bounds(poly);
            Rectangle bbox = Rectangle.FromLTRB((int)Math.Floor(bb.Left), (int)Math.Floor(bb.Top), (int)Math.Ceiling(bb.Right), (int)Math.Ceiling(bb.Bottom));
            bbox = Rectangle.Intersect(bbox, new Rectangle(0, 0, PW, PH));
            if (bbox.Width < 4 || bbox.Height < 4) return;
            var region = StrokeEngine.RasterizePolygon(poly);
            if (region == null) return;
            byte[] art = PageRuntime.ReadPremul(rt.Art);
            int count = 0, minX = int.MaxValue, minY = int.MaxValue, maxX = -1, maxY = -1;
            for (int y = bbox.Top; y < bbox.Bottom; y++)
                for (int x = bbox.Left; x < bbox.Right; x++)
                {
                    int i = y * PW + x;
                    if (!region[i]) continue;
                    if (art[i * 4 + 3] > 6)
                    {
                        count++;
                        if (x < minX) minX = x; if (x > maxX) maxX = x;
                        if (y < minY) minY = y; if (y > maxY) maxY = y;
                    }
                }
            if (count < 12) { ShowToast("Nada para recortar nessa área (o corte aplica-se à tinta)", 2.2f); return; }
            var target = new byte[PW * PH * 4];
            StrokeEngine.ClearRegionArt(rt, region, target, "Recortar");
            var tight = Rectangle.FromLTRB(minX, minY, maxX + 1, maxY + 1);
            Bitmap lifted;
            using (var full = new Bitmap(PW, PH, PixelFormat.Format32bppPArgb))
            {
                PageRuntime.WritePremul(full, target);
                lifted = full.Clone(tight, PixelFormat.Format32bppPArgb);
            }
            floating = new FloatingItem { isClip = true, bmp = lifted, rect = new RectangleF(tight.X, tight.Y, tight.Width, tight.Height), rotation = 0f };
            Sound.Pop(S.sound);
            ShowToast("Recorte levantado — arrasta, duplica ou guarda em Clips", 2.4f);
        }

        // ------------------------------------------------------------ spotlight
        void SpotlightDown(Pt pp)
        {
            spotActive = true; spotStart = spotCur = ClampPage(pp); viewDragging = true;
            selectedObjectId = null;
        }

        void SpotlightUp(Pt pp)
        {
            if (!spotActive) return;
            spotActive = false;
            var r = RectBetween(spotStart, spotCur);
            if (r.Width < 10 || r.Height < 10) return;
            StrokeEngine.Spotlight(page.rt, r, 0.55f, 24f);
            Sound.Pop(S.sound);
            ShowToast("Destaque aplicado", 1.3f);
        }

        // ------------------------------------------------------------ text
        void TextDown(Pt pp)
        {
            var hit = HitObjectAt(pp, 10f);
            if (hit != null)
            {
                if ((ModifierKeys & Keys.Shift) != 0)
                {
                    if (hit.type == "text")
                    {
                        string before = page.rt.CaptureObjects();
                        hit.style = NextStyle(hit.style);
                        page.rt.PushObjects(before, "Estilo de texto");
                        Sound.Tick(S.sound);
                        selectedObjectId = hit.id;
                        ShowToast("Estilo: " + StyleLabel(hit.style), 1.3f);
                    }
                    return;
                }
                textDragObj = hit; textOrigObj = hit.Clone(); textBeforeJson = page.rt.CaptureObjects();
                textMoved = false; textNewTap = false; textStartPt = pp;
                selectedObjectId = hit.id;
                viewDragging = true;
                return;
            }
            selectedObjectId = null;
            textDragObj = null; textMoved = false; textNewTap = true; textStartPt = pp;
            viewDragging = true;
        }

        void TextMove(Pt pp)
        {
            if (textDragObj == null)
            {
                if (Geo.Dist(textStartPt, pp) > 5f) textMoved = true;
                return;
            }
            var d = new Pt(pp.X - textStartPt.X, pp.Y - textStartPt.Y);
            if (Math.Abs(d.X) > 2f || Math.Abs(d.Y) > 2f)
            {
                if (!textMoved) { textMoved = true; selectedObjectId = null; }
                ApplyObjectDelta(textDragObj, textOrigObj, d);
                page.rt.MarkAllDirty();
            }
        }

        void TextUp(Pt pp)
        {
            if (textDragObj != null)
            {
                var o = textDragObj; textDragObj = null;
                if (textMoved) { page.rt.PushObjects(textBeforeJson, "Mover texto"); selectedObjectId = o.id; Sound.Tick(S.sound); return; }
                if (o.type == "text")
                {
                    if (o.style == "Checkbox" && pp.X >= o.x && pp.X <= o.x + 28f && pp.Y >= o.y && pp.Y <= o.y + 28f)
                    {
                        string before = page.rt.CaptureObjects();
                        o.done = !o.done;
                        page.rt.PushObjects(before, o.done ? "Concluir tarefa" : "Reabrir tarefa");
                        Sound.Pop(S.sound);
                        selectedObjectId = o.id;
                        return;
                    }
                    string b4 = page.rt.CaptureObjects();
                    if (OpenTextEditor(o, false)) page.rt.PushObjects(b4, "Editar texto");
                }
                else selectedObjectId = o.id;
                return;
            }
            if (textNewTap && !textMoved && InPage(textStartPt))
            {
                var o = new PageObject
                {
                    type = "text", x = Math.Max(8f, Math.Min(textStartPt.X, PW - 420f)), y = Math.Max(8f, Math.Min(textStartPt.Y, PH - 70f)),
                    w = 420f, text = "", style = "Title", color = "#2B2B2E"
                };
                if (OpenTextEditor(o, true))
                {
                    if (o.text.Length > 36 && o.style == "Title") o.style = "Body";
                    string before = page.rt.CaptureObjects();
                    page.objects.Add(o);
                    page.rt.PushObjects(before, "Texto");
                    selectedObjectId = o.id;
                    Sound.Pop(S.sound);
                }
            }
            textNewTap = false;
        }

        // ------------------------------------------------------------ floating items (cut / photo)
        static bool IsImageFile(string path)
        {
            if (string.IsNullOrEmpty(path)) return false;
            string ext = Path.GetExtension(path).ToLowerInvariant();
            return ext == ".png" || ext == ".jpg" || ext == ".jpeg" || ext == ".bmp" || ext == ".gif" || ext == ".tif" || ext == ".tiff";
        }

        // Phone photos often carry an EXIF orientation tag: read it before the image is converted.
        static int ReadExifOrientation(string path)
        {
            try
            {
                using (var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
                using (var img = System.Drawing.Image.FromStream(fs, false, false))
                {
                    if (img.PropertyIdList != null && img.PropertyIdList.Contains(0x0112))
                    {
                        var pi = img.GetPropertyItem(0x0112);
                        if (pi != null && pi.Value != null && pi.Value.Length >= 2) return BitConverter.ToUInt16(pi.Value, 0);
                    }
                }
            }
            catch { }
            return 1;
        }

        static Bitmap LoadPhotoBitmap(string path)
        {
            int orient = ReadExifOrientation(path);
            var bmp = Storage.LoadImageDownsampled(path, 4096);
            if (orient >= 2 && orient <= 8)
            {
                switch (orient)
                {
                    case 2: bmp.RotateFlip(RotateFlipType.RotateNoneFlipX); break;
                    case 3: bmp.RotateFlip(RotateFlipType.Rotate180FlipNone); break;
                    case 4: bmp.RotateFlip(RotateFlipType.Rotate180FlipX); break;
                    case 5: bmp.RotateFlip(RotateFlipType.Rotate90FlipX); break;
                    case 6: bmp.RotateFlip(RotateFlipType.Rotate90FlipNone); break;
                    case 7: bmp.RotateFlip(RotateFlipType.Rotate270FlipX); break;
                    case 8: bmp.RotateFlip(RotateFlipType.Rotate270FlipNone); break;
                }
            }
            return bmp;
        }

        static Bitmap ToPremulPhoto(Bitmap raw, int maxDim = 4096)
        {
            float sc = Math.Min(1f, maxDim / (float)Math.Max(raw.Width, raw.Height));
            int nw = Math.Max(1, (int)Math.Round(raw.Width * sc)), nh = Math.Max(1, (int)Math.Round(raw.Height * sc));
            var res = new Bitmap(nw, nh, PixelFormat.Format32bppPArgb);
            using (var g = Graphics.FromImage(res))
            {
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                g.DrawImage(raw, new Rectangle(0, 0, nw, nh), new Rectangle(0, 0, raw.Width, raw.Height), GraphicsUnit.Pixel);
            }
            return res;
        }

        bool ImportPhoto()
        {
            if (page == null) return false;
            using (var dlg = new OpenFileDialog { Title = "Inserir imagem", Filter = PhotoFilter, Multiselect = true })
            {
                if (dlg.ShowDialog(this) != DialogResult.OK) return false;
                var files = dlg.FileNames;
                if (files == null || files.Length == 0) return false;
                photoQueue.Clear();
                if (!PlacePhotoFile(files[0], null)) return false;
                for (int i = 1; i < files.Length; i++) photoQueue.Add(files[i]);
                if (photoQueue.Count > 0) ShowToast("Foto pronta · " + photoQueue.Count + " na fila para colocar", 2.6f);
                return true;
            }
        }

        bool PlacePhotoFile(string path, PointF? center)
        {
            if (page == null || page.rt == null) return false;
            Bitmap bmp;
            try { bmp = LoadPhotoBitmap(path); }
            catch (Exception)
            {
                ShowToast("Não foi possível abrir «" + Path.GetFileName(path) + "». Tenta PNG, JPG ou BMP.", 2.8f);
                return false;
            }
            PlacePhotoBitmap(bmp, center, false);
            return true;
        }

        void PlacePhotoBitmap(Bitmap bmp, PointF? center, bool isClip)
        {
            if (bmp == null) return;
            float maxW = PW * (isClip ? 0.55f : 0.80f), maxH = PH * (isClip ? 0.55f : 0.76f);
            float sc = Math.Min(Math.Min(maxW / bmp.Width, maxH / bmp.Height), 4f);
            float w = bmp.Width * sc, h = bmp.Height * sc;
            float cx = PW / 2f, cy = PH / 2f;
            if (center.HasValue)
            {
                cx = Geo.Clamp(center.Value.X, 24f, PW - 24f);
                cy = Geo.Clamp(center.Value.Y, 24f, PH - 24f);
            }
            if (floating != null) FloatCommit();
            floating = new FloatingItem { isClip = isClip, bmp = bmp, rect = new RectangleF(cx - w / 2f, cy - h / 2f, w, h), rotation = 0f };
            floatHandle = -1; floatGuideX = floatGuideY = float.NaN;
            selectedObjectId = null;
            Sound.Pop(S.sound);
            ShowToast(isClip ? "Recorte colado — move, redimensiona ou guarda" : "Foto pronta: arrasta para mover · cantos/bordas redimensionam · Shift = livre · [ ] roda", 2.8f);
            Invalidate();
        }

        void AdvancePhotoQueue()
        {
            if (photoQueue.Count == 0 || page == null || page.rt == null) return;
            while (photoQueue.Count > 0)
            {
                string next = photoQueue[0]; photoQueue.RemoveAt(0);
                Bitmap bmp;
                try { bmp = LoadPhotoBitmap(next); }
                catch (Exception) { ShowToast("Ignorada «" + Path.GetFileName(next) + "» (formato não suportado)", 2.2f); continue; }
                PlacePhotoBitmap(bmp, null, false);
                if (photoQueue.Count > 0) ShowToast("Foto pronta · " + photoQueue.Count + " na fila", 2.2f);
                return;
            }
        }

        void ImportPhotoFiles(string[] files, PointF? center)
        {
            if (files == null || files.Length == 0 || page == null || page.rt == null) return;
            var valid = files.Where(IsImageFile).ToArray();
            if (valid.Length == 0) { ShowToast("Arrasta imagens PNG, JPG, BMP ou GIF para a página.", 2.4f); return; }
            photoQueue.Clear();
            int start = -1;
            for (int i = 0; i < valid.Length; i++) { if (PlacePhotoFile(valid[i], center)) { start = i; break; } }
            if (start < 0) return;
            for (int i = start + 1; i < valid.Length; i++) photoQueue.Add(valid[i]);
            if (photoQueue.Count > 0) ShowToast("Foto pronta · " + photoQueue.Count + " na fila", 2.4f);
        }

        void DropPhotos(string[] files, Point clientPoint)
        {
            if (page == null || page.rt == null || presentation) return;
            var pr = CurrentPageRect(out float sc);
            Pt pp = ScreenToPage(new PointF(clientPoint.X, clientPoint.Y), pr);
            PointF? where = InPage(pp) ? new PointF(pp.X, pp.Y) : (PointF?)null;
            ImportPhotoFiles(files, where);
        }

        public bool PasteImageFromClipboard()
        {
            if (page == null || page.rt == null || presentation) return false;
            try
            {
                if (Clipboard.ContainsImage())
                {
                    Bitmap bmp = null;
                    try
                    {
                        using (var raw = Clipboard.GetImage())
                        {
                            if (raw != null) { using (var b = new Bitmap(raw)) bmp = ToPremulPhoto(b); }
                        }
                    }
                    catch { bmp = null; }
                    if (bmp != null)
                    {
                        photoQueue.Clear();
                        PlacePhotoBitmap(bmp, null, false);
                        return true;
                    }
                }
                if (Clipboard.ContainsFileDropList())
                {
                    var files = Clipboard.GetFileDropList().Cast<string>().Where(IsImageFile).ToArray();
                    if (files.Length > 0) { ImportPhotoFiles(files, null); return true; }
                }
            }
            catch (Exception) { ShowToast("Não foi possível ler a área de transferência", 2.2f); }
            return false;
        }

        void FloatReplacePhoto()
        {
            var f = floating; if (f == null || f.isClip) return;
            using (var dlg = new OpenFileDialog { Title = "Substituir foto", Filter = PhotoFilter })
            {
                if (dlg.ShowDialog(this) != DialogResult.OK) return;
                Bitmap bmp;
                try { bmp = LoadPhotoBitmap(dlg.FileName); }
                catch (Exception) { ShowToast("Não foi possível abrir essa imagem.", 2.2f); return; }
                float k = Math.Min(f.rect.Width / bmp.Width, f.rect.Height / bmp.Height);
                float w = Math.Max(24f, bmp.Width * k), h = Math.Max(24f, bmp.Height * k);
                float cx = f.rect.X + f.rect.Width / 2f, cy = f.rect.Y + f.rect.Height / 2f;
                f.rect = new RectangleF(cx - w / 2f, cy - h / 2f, w, h);
                var old = f.bmp; f.bmp = bmp; if (old != null) old.Dispose();
                Sound.Pop(S.sound);
                ShowToast("Foto substituída — mantém a posição e a rotação", 2.2f);
                Invalidate();
            }
        }

        class FloatH { public PointF tl, tr, br, bl, rot, t, b, l, r; }

        FloatH FloatHandles(FloatingItem f, RectangleF pr)
        {
            float cx = f.rect.X + f.rect.Width / 2f, cy = f.rect.Y + f.rect.Height / 2f;
            float hw = f.rect.Width / 2f, hh = f.rect.Height / 2f;
            double a = f.rotation * Math.PI / 180.0;
            float cs = (float)Math.Cos(a), sn = (float)Math.Sin(a);
            Func<float, float, PointF> L2S = (lx, ly) =>
            {
                float wx = cx + lx * cs - ly * sn, wy = cy + lx * sn + ly * cs;
                return Map(new PointF(wx, wy), pr);
            };
            var h = new FloatH { tl = L2S(-hw, -hh), tr = L2S(hw, -hh), br = L2S(hw, hh), bl = L2S(-hw, hh) };
            h.t = Mid(h.tl, h.tr); h.b = Mid(h.bl, h.br); h.l = Mid(h.tl, h.bl); h.r = Mid(h.tr, h.br);
            PointF topMid = h.t, botMid = h.b;
            float dx = topMid.X - botMid.X, dy = topMid.Y - botMid.Y;
            float l = (float)Math.Sqrt(dx * dx + dy * dy); if (l < 0.001f) l = 1f;
            h.rot = new PointF(topMid.X + dx / l * 28f, topMid.Y + dy / l * 28f);
            return h;
        }

        int FloatHit(PointF m)
        {
            if (floating == null) return -1;
            var pr = CurrentPageRect(out float sc);
            var h = FloatHandles(floating, pr);
            PointF[] cs = { h.tl, h.tr, h.br, h.bl };
            float tol = 11f;
            for (int i = 0; i < 4; i++) if (Dist(cs[i], m) <= tol) return i;
            if (Dist(h.rot, m) <= tol + 2f) return 4;
            if (Dist(h.t, m) <= tol) return 6;
            if (Dist(h.b, m) <= tol) return 7;
            if (Dist(h.l, m) <= tol) return 8;
            if (Dist(h.r, m) <= tol) return 9;
            Pt pp = ScreenToPage(m, pr);
            float cx = floating.rect.X + floating.rect.Width / 2f, cy = floating.rect.Y + floating.rect.Height / 2f;
            double a = floating.rotation * Math.PI / 180.0;
            float csn = (float)Math.Cos(a), sn = (float)Math.Sin(a);
            float dx = pp.X - cx, dy = pp.Y - cy;
            float lx = dx * csn + dy * sn, ly = -dx * sn + dy * csn;
            if (Math.Abs(lx) <= floating.rect.Width / 2f + 2f && Math.Abs(ly) <= floating.rect.Height / 2f + 2f) return 5;
            return -1;
        }

        void FloatDrag(Pt pt)
        {
            var f = floating; if (f == null) return;
            PointF pp = new PointF(pt.X, pt.Y);
            float cx = floatStartCenter.X, cy = floatStartCenter.Y;
            if (floatHandle == 5)
            {
                float nx = cx + (pp.X - floatStartPointer.X), ny = cy + (pp.Y - floatStartPointer.Y);
                floatGuideX = floatGuideY = float.NaN;
                if ((ModifierKeys & Keys.Alt) == 0)
                {
                    float snap = 9f / Math.Max(0.25f, canvasScale);
                    float hw = f.rect.Width / 2f, hh = f.rect.Height / 2f;
                    if (Math.Abs(nx - PW / 2f) <= snap) { nx = PW / 2f; floatGuideX = PW / 2f; }
                    else if (Math.Abs(nx - hw - 44f) <= snap) { nx = 44f + hw; floatGuideX = 44f; }
                    else if (Math.Abs(nx + hw - (PW - 44f)) <= snap) { nx = PW - 44f - hw; floatGuideX = PW - 44f; }
                    if (Math.Abs(ny - PH / 2f) <= snap) { ny = PH / 2f; floatGuideY = PH / 2f; }
                    else if (Math.Abs(ny - hh - 40f) <= snap) { ny = 40f + hh; floatGuideY = 40f; }
                    else if (Math.Abs(ny + hh - (PH - 40f)) <= snap) { ny = PH - 40f - hh; floatGuideY = PH - 40f; }
                }
                f.rect = new RectangleF(nx - f.rect.Width / 2f, ny - f.rect.Height / 2f, f.rect.Width, f.rect.Height);
            }
            else if (floatHandle == 4)
            {
                float ang = (float)Math.Atan2(pp.Y - cy, pp.X - cx);
                float deg = floatStartRot + (ang - floatStartAngle) * 180f / (float)Math.PI;
                if ((ModifierKeys & Keys.Shift) != 0) deg = (float)Math.Round(deg / 15f) * 15f;
                while (deg > 180f) deg -= 360f; while (deg < -180f) deg += 360f;
                f.rotation = deg;
            }
            else if (floatHandle >= 0)
            {
                // Resize keeping the opposite corner/edge fixed, in the item's rotated axes.
                double a = floatStartRot * Math.PI / 180.0;
                float cs = (float)Math.Cos(a), sn = (float)Math.Sin(a);
                float dx = pp.X - cx, dy = pp.Y - cy;
                float lx = dx * cs + dy * sn, ly = -dx * sn + dy * cs;
                float W0 = Math.Max(8f, floatStartW), H0 = Math.Max(8f, floatStartH);
                float minS = 28f, maxW = PW * 3f, maxH = PH * 3f;
                float nw = W0, nh = H0, ax = 0, ay = 0, sx = 0, sy = 0;
                if (floatHandle >= 6)
                {
                    int ex = floatHandle == 8 ? -1 : (floatHandle == 9 ? 1 : 0);
                    int ey = floatHandle == 6 ? -1 : (floatHandle == 7 ? 1 : 0);
                    if (ex != 0) nw = Math.Max(minS, Math.Min(maxW, ex * lx + W0 / 2f));
                    if (ey != 0) nh = Math.Max(minS, Math.Min(maxH, ey * ly + H0 / 2f));
                    sx = ex; sy = ey;
                    ax = -ex * W0 / 2f; ay = -ey * H0 / 2f;
                }
                else
                {
                    int[] xs = { -1, 1, 1, -1 }, ys = { -1, -1, 1, 1 };
                    sx = xs[floatHandle]; sy = ys[floatHandle];
                    if ((ModifierKeys & Keys.Shift) != 0)
                    {
                        // Shift frees the aspect ratio
                        nw = Math.Max(minS, Math.Min(maxW, sx * lx + W0 / 2f));
                        nh = Math.Max(minS, Math.Min(maxH, sy * ly + H0 / 2f));
                    }
                    else
                    {
                        float hw0 = W0 / 2f, hh0 = H0 / 2f;
                        float k = ((sx * lx) * hw0 + (sy * ly) * hh0) / (hw0 * hw0 + hh0 * hh0);
                        k = Math.Max(k, Math.Max(minS / W0, minS / H0));
                        k = Math.Min(k, Math.Min(maxW / W0, maxH / H0));
                        nw = W0 * k; nh = H0 * k;
                    }
                    ax = -sx * W0 / 2f; ay = -sy * H0 / 2f;
                }
                float ox = ax + sx * nw / 2f, oy = ay + sy * nh / 2f;
                float ncx = cx + ox * cs - oy * sn, ncy = cy + ox * sn + oy * cs;
                f.rect = new RectangleF(ncx - nw / 2f, ncy - nh / 2f, nw, nh);
            }
        }

        public void FloatCommit()
        {
            var f = floating; if (f == null) return;
            floating = null; floatHandle = -1; floatGuideX = floatGuideY = float.NaN;
            if (f.bmp == null) return;
            if (page == null || page.rt == null) { f.bmp.Dispose(); return; }
            var rt = page.rt;
            float cx = f.rect.X + f.rect.Width / 2f, cy = f.rect.Y + f.rect.Height / 2f;
            float hw = f.rect.Width / 2f, hh = f.rect.Height / 2f;
            double a = f.rotation * Math.PI / 180.0;
            float csn = (float)Math.Cos(a), sn = (float)Math.Sin(a);
            float minX = float.MaxValue, minY = float.MaxValue, maxX = float.MinValue, maxY = float.MinValue;
            float[] cxs = { -hw, hw, hw, -hw }, cys = { -hh, -hh, hh, hh };
            for (int i = 0; i < 4; i++)
            {
                float wx = cx + cxs[i] * csn - cys[i] * sn, wy = cy + cxs[i] * sn + cys[i] * csn;
                minX = Math.Min(minX, wx); maxX = Math.Max(maxX, wx); minY = Math.Min(minY, wy); maxY = Math.Max(maxY, wy);
            }
            Rectangle bbox = Rectangle.FromLTRB((int)Math.Floor(minX) - 2, (int)Math.Floor(minY) - 2, (int)Math.Ceiling(maxX) + 2, (int)Math.Ceiling(maxY) + 2);
            bbox = Rectangle.Intersect(bbox, new Rectangle(0, 0, PW, PH));
            if (bbox.Width <= 0 || bbox.Height <= 0) { f.bmp.Dispose(); Invalidate(); return; }
            byte[] before = rt.CaptureArt(bbox);
            using (var g = Graphics.FromImage(rt.Art))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                g.CompositingQuality = CompositingQuality.HighQuality;
                g.CompositingMode = CompositingMode.SourceOver;
                g.TranslateTransform(cx, cy);
                g.RotateTransform(f.rotation);
                g.DrawImage(f.bmp, new RectangleF(-hw, -hh, f.rect.Width, f.rect.Height), new RectangleF(0, 0, f.bmp.Width, f.bmp.Height), GraphicsUnit.Pixel);
            }
            byte[] after = rt.CaptureArt(bbox);
            rt.PushRaster(bbox, before, after, f.isClip ? "Colar recorte" : "Inserir foto");
            f.bmp.Dispose();
            if (!f.isClip)
            {
                if (tool == Tool.Photo) tool = previousTool;
            }
            Sound.Pop(S.sound);
            Invalidate();
        }

        void FloatDiscard()
        {
            var f = floating; floating = null; floatHandle = -1; floatGuideX = floatGuideY = float.NaN;
            if (f != null && f.bmp != null) f.bmp.Dispose();
            selectedObjectId = null;
            Invalidate();
        }

        void FloatDuplicate()
        {
            var f = floating; if (f == null || f.bmp == null) return;
            var copy = new FloatingItem { isClip = f.isClip, bmp = (Bitmap)f.bmp.Clone(), rect = f.rect, rotation = f.rotation };
            FloatCommit();
            copy.rect = new RectangleF(copy.rect.X + 18f, copy.rect.Y + 18f, copy.rect.Width, copy.rect.Height);
            floating = copy;
            if (copy.isClip) tool = Tool.Cut;
            ShowToast(copy.isClip ? "Cópia pronta a colocar" : "Foto duplicada — arrasta a cópia", 1.6f);
            Invalidate();
        }

        void FloatSaveClip()
        {
            if (floating == null || !floating.isClip) return;
            try
            {
                var item = Storage.SaveClip(floating.bmp, "Recorte " + DateTime.Now.ToString("HH:mm"));
                lib.clips.Add(item);
                SaveNow();
                Sound.Pop(S.sound);
                ShowToast("Guardado em Clips (" + lib.clips.Count + ")", 1.8f);
            }
            catch (Exception) { ShowToast("Não foi possível guardar o clip"); }
            Invalidate();
        }

        public void CancelFloating()
        {
            photoQueue.Clear();
            if (floating != null) { FloatCommit(); Invalidate(); }
        }

        // ------------------------------------------------------------ keyboard
        bool CanvasKeyDown(KeyEventArgs e)
        {
            if (page == null) return false;
            bool ctrl = e.Control;
            if (floating != null)
            {
                float step = e.Shift ? 10f : 1f;
                float dx = 0, dy = 0;
                switch (e.KeyCode)
                {
                    case Keys.Left: dx = -step; break;
                    case Keys.Right: dx = step; break;
                    case Keys.Up: dy = -step; break;
                    case Keys.Down: dy = step; break;
                }
                if (dx != 0 || dy != 0)
                {
                    floating.rect = new RectangleF(floating.rect.X + dx, floating.rect.Y + dy, floating.rect.Width, floating.rect.Height);
                    Invalidate();
                    return true;
                }
                if (e.KeyCode == Keys.OemOpenBrackets || e.KeyCode == Keys.OemCloseBrackets)
                {
                    float delta = e.KeyCode == Keys.OemCloseBrackets ? 1f : -1f;
                    if (e.Shift) delta *= 15f;
                    float r = floating.rotation + delta;
                    while (r > 180f) r -= 360f; while (r < -180f) r += 360f;
                    floating.rotation = r;
                    Invalidate();
                    return true;
                }
            }
            switch (e.KeyCode)
            {
                case Keys.Space: return true;
                case Keys.Z: if (ctrl) { if (e.Shift) DoRedo(); else DoUndo(); return true; } break;
                case Keys.Y: if (ctrl) { DoRedo(); return true; } break;
                case Keys.V: if (ctrl) { if (PasteImageFromClipboard()) return true; } break;
                case Keys.Delete:
                case Keys.Back:
                    if (floating != null) { bool photo = !floating.isClip; FloatDiscard(); ShowToast(photo ? "Foto removida" : "Item eliminado", 1.3f); AdvancePhotoQueue(); return true; }
                    if (SelObj != null) { DeleteSelection(); return true; }
                    return false;
                case Keys.Enter:
                    if (floating != null) { FloatCommit(); AdvancePhotoQueue(); return true; }
                    if (SelObj != null && SelObj.type == "text") { string b4 = page.rt.CaptureObjects(); if (OpenTextEditor(SelObj, false)) page.rt.PushObjects(b4, "Editar texto"); return true; }
                    return false;
                case Keys.D: if (ctrl) { if (floating != null) FloatDuplicate(); else if (SelObj != null) DuplicateObject(SelObj); return true; } break;
                case Keys.S: if (ctrl && floating != null && floating.isClip) { FloatSaveClip(); return true; } break;
                case Keys.Oemplus:
                case Keys.Add: ZoomStep(e.Shift ? 1.5f : 1.25f); return true;
                case Keys.OemMinus:
                case Keys.Subtract: ZoomStep(1f / 1.25f); return true;
                case Keys.D0:
                case Keys.NumPad0:
                    if (ctrl) { zoomTarget = 1f; panTarget = PointF.Empty; if (ReduceMotion) { zoom = 1f; pan = PointF.Empty; } Invalidate(); return true; }
                    SelectTrayTool(9); return true;
                case Keys.PageUp: GotoAdjacentPage(-1); return true;
                case Keys.PageDown: GotoAdjacentPage(1); return true;
                case Keys.Left:
                case Keys.Right:
                case Keys.Up:
                case Keys.Down:
                    if (!ctrl && zoomTarget > 1.02f)
                    {
                        float step = 90f;
                        float dx = e.KeyCode == Keys.Left ? step : (e.KeyCode == Keys.Right ? -step : 0);
                        float dy = e.KeyCode == Keys.Up ? step : (e.KeyCode == Keys.Down ? -step : 0);
                        panTarget = ClampPan(zoomTarget, new PointF(panTarget.X + dx, panTarget.Y + dy));
                        if (ReduceMotion) pan = panTarget;
                        Invalidate();
                        return true;
                    }
                    if (ctrl) { GotoAdjacentPage(e.KeyCode == Keys.Left ? -1 : (e.KeyCode == Keys.Right ? 1 : 0)); return true; }
                    break;
                case Keys.T: ToggleTray(); return true;
                case Keys.I: eyedropperActive = !eyedropperActive; Invalidate(); return true;
                case Keys.D1: SelectTrayTool(0); return true;
                case Keys.D2: SelectTrayTool(1); return true;
                case Keys.D3: SelectTrayTool(2); return true;
                case Keys.D4: SelectTrayTool(3); return true;
                case Keys.D5: SelectTrayTool(4); return true;
                case Keys.D6: SelectTrayTool(5); return true;
                case Keys.D7: SelectTrayTool(6); return true;
                case Keys.D8: SelectTrayTool(7); return true;
                case Keys.D9: SelectTrayTool(8); return true;
            }
            return false;
        }

        void SelectTrayTool(int i)
        {
            if (i < 0 || i >= Tools.TrayOrder.Length) return;
            SelectTool(Tools.TrayOrder[i]);
        }

        // ------------------------------------------------------------ painting
        protected void PaintCanvas(Graphics g)
        {
            if (presentation) { PaintPresentation(g); return; }
            float W = ClientSize.Width, H = ClientSize.Height;
            Color d1 = Theme.Dark ? Color.FromArgb(0x17, 0x17, 0x1A) : Color.FromArgb(0x35, 0x35, 0x3B);
            Color d2 = Theme.Dark ? Color.FromArgb(0x0D, 0x0D, 0x0F) : Color.FromArgb(0x25, 0x25, 0x2A);
            using (var bg = new LinearGradientBrush(new RectangleF(0, 0, W, H + 1), d1, d2, 90f)) g.FillRectangle(bg, 0, 0, W, H);
            if (page == null || journal == null) { GoShelf(); return; }
            EnsureRuntimeFor(journal, page);
            var rt = page.rt;

            canvasPageRect = ComputePageRect(zoom, pan, out canvasScale);
            float grow = ReduceMotion ? 1f : Geo.EaseOut(openT);
            float k = 0.94f + 0.06f * grow;
            var pr = new RectangleF(canvasPageRect.X + canvasPageRect.Width * (1 - k) / 2f, canvasPageRect.Y + canvasPageRect.Height * (1 - k) / 2f, canvasPageRect.Width * k, canvasPageRect.Height * k);

            // paper + shadow
            Ui.Shadow(g, pr, 3f, 26f, 70, 12f);
            rt.EnsureComposite();
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            g.DrawImage(rt.Composite, pr);
            g.DrawImage(rt.Overlay, pr);
            using (var pen = new Pen(Color.FromArgb(40, 0, 0, 0), 1f)) g.DrawRectangle(pen, pr.X, pr.Y, pr.Width, pr.Height);

            // previews clipped to the page
            var st = g.Save();
            using (var clip = new GraphicsPath()) { clip.AddRectangle(pr); g.SetClip(clip, CombineMode.Intersect); }

            if (fillPolyActive && fillPts.Count >= 2)
            {
                var pts = fillPts.Select(p => MapPt(p, pr)).ToArray();
                Color fc = ToolColor(Tool.Fill);
                using (var b = new SolidBrush(ColorMath.WithAlpha(fc, 64))) g.FillPolygon(b, pts);
                using (var pen = new Pen(ColorMath.WithAlpha(fc, 230), 2f) { DashStyle = DashStyle.Dash, LineJoin = LineJoin.Round }) g.DrawLines(pen, pts);
            }
            if (cutActive)
            {
                var penCol = ColorMath.WithAlpha(Theme.Accent, 240);
                if (cutRectSel)
                {
                    var r = RectBetween(cutStart, cutCur);
                    var sr = new RectangleF(pr.X + r.X / 1024f * pr.Width, pr.Y + r.Y / 768f * pr.Height, r.Width / 1024f * pr.Width, r.Height / 768f * pr.Height);
                    using (var b = new SolidBrush(Color.FromArgb(24, Theme.Accent))) g.FillRectangle(b, sr);
                    using (var pen = new Pen(penCol, 1.8f) { DashStyle = DashStyle.Dash }) g.DrawRectangle(pen, sr.X, sr.Y, sr.Width, sr.Height);
                }
                else if (cutLasso.Count >= 2)
                {
                    var pts = cutLasso.Select(p => MapPt(p, pr)).ToArray();
                    using (var pen = new Pen(penCol, 2f) { DashStyle = DashStyle.Dash, LineJoin = LineJoin.Round }) g.DrawLines(pen, pts);
                }
            }
            if (spotActive)
            {
                var r = RectBetween(spotStart, spotCur);
                var sr = new RectangleF(pr.X + r.X / 1024f * pr.Width, pr.Y + r.Y / 768f * pr.Height, r.Width / 1024f * pr.Width, r.Height / 768f * pr.Height);
                using (var path = new GraphicsPath(FillMode.Alternate))
                {
                    path.AddRectangle(pr);
                    path.AddRectangle(sr);
                    using (var b = new SolidBrush(Color.FromArgb(118, 0, 0, 0))) g.FillPath(b, path);
                }
                using (var pen = new Pen(Color.FromArgb(235, 255, 255, 255), 1.8f) { DashStyle = DashStyle.Dash }) g.DrawRectangle(pen, sr.X, sr.Y, sr.Width, sr.Height);
            }
            g.Restore(st);

            if (diagActive && !diagMoving && diagRaw.Count >= 2)
            {
                var st2 = g.Save();
                using (var clip = new GraphicsPath()) { clip.AddRectangle(pr); g.SetClip(clip, CombineMode.Intersect); }
                var pts = diagRaw.Select(p => MapPt(p, pr)).ToArray();
                using (var pen = new Pen(ToolColor(Tool.Diagram), Math.Max(1.5f, 3f * canvasScale)) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round })
                    g.DrawLines(pen, pts);
                g.Restore(st2);
            }

            var sel = SelObj;
            if (sel != null && floating == null)
            {
                var bb = PageRenderer.ObjectBounds(sel);
                if (bb.Width > 0 && bb.Height > 0)
                {
                    var sr = new RectangleF(pr.X + bb.X / 1024f * pr.Width, pr.Y + bb.Y / 768f * pr.Height, bb.Width / 1024f * pr.Width, bb.Height / 768f * pr.Height);
                    sr.Inflate(6, 6);
                    using (var pen = new Pen(ColorMath.WithAlpha(Theme.Accent, 220), 1.6f) { DashStyle = DashStyle.Dash })
                    using (var path = PageRenderer.RoundRect(sr, 8f)) g.DrawPath(pen, path);
                    using (var b = new SolidBrush(Color.FromArgb(230, Theme.Accent)))
                    {
                        g.FillEllipse(b, sr.X - 4, sr.Y - 4, 8, 8);
                        g.FillEllipse(b, sr.Right - 4, sr.Y - 4, 8, 8);
                        g.FillEllipse(b, sr.X - 4, sr.Bottom - 4, 8, 8);
                        g.FillEllipse(b, sr.Right - 4, sr.Bottom - 4, 8, 8);
                    }
                }
            }

            if (floating != null) PaintFloating(g, pr);

            PaintCanvasTopBar(g);
            PaintTray(g);

            if (sel != null && floating == null && !viewDragging) PaintSelectionBar(g);
            if (floating != null) PaintFloatingBar(g, pr);
        }

        void PaintCanvasTopBar(Graphics g)
        {
            if (page == null) return;
            float W = ClientSize.Width;
            using (var b = new SolidBrush(Color.FromArgb(246, Theme.Surface))) g.FillRectangle(b, 0, 0, W, 46);
            using (var pen = new Pen(Theme.Border, 1f)) g.DrawLine(pen, 0, 45.5f, W, 45.5f);

            var backR = new RectangleF(8, 5, 38, 36);
            Ui.DrawIconButton(g, backR, "back", Hov("cv-back"), Prs("cv-back"));
            Hot("cv-back", backR, LeaveCanvas);

            var rt = page.rt;
            int idx = journal.pages.IndexOf(page);
            float ux = W / 2f - 42f;
            var undoR = new RectangleF(ux, 5, 38, 36);
            var redoR = new RectangleF(ux + 42, 5, 38, 36);
            bool canU = rt != null && rt.CanUndo, canR = rt != null && rt.CanRedo;
            DrawTopIconBtn(g, undoR, "undo", "cv-undo", canU, DoUndo);
            DrawTopIconBtn(g, redoR, "redo", "cv-redo", canR, DoRedo);

            float edge = W - 122f - 8f;
            RectangleF zoutR, zinR, zoomLabelR, expR, moreR, presR;
            bool compact = Compact;
            float x = edge;
            if (compact)
            {
                moreR = new RectangleF(x - 36, 5, 36, 36); x -= 40;
                expR = new RectangleF(x - 36, 5, 36, 36); x -= 40;
                zinR = new RectangleF(x - 30, 7, 30, 32); x -= 30;
                zoomLabelR = new RectangleF(x - 42, 7, 42, 32); x -= 44;
                zoutR = new RectangleF(x - 30, 7, 30, 32); x -= 34;
                presR = RectangleF.Empty;
            }
            else
            {
                moreR = new RectangleF(x - 38, 5, 38, 36); x -= 42;
                expR = new RectangleF(x - 38, 5, 38, 36); x -= 42;
                presR = new RectangleF(x - 38, 5, 38, 36); x -= 46;
                zinR = new RectangleF(x - 32, 7, 32, 32); x -= 32;
                zoomLabelR = new RectangleF(x - 52, 7, 52, 32); x -= 52;
                zoutR = new RectangleF(x - 32, 7, 32, 32); x -= 36;
            }
            DrawTopIconBtn(g, moreR, "more", "cv-more", true, OpenCanvasMenu);
            DrawTopIconBtn(g, expR, "export", "cv-export", true, OpenExport);
            if (!compact) DrawTopIconBtn(g, presR, "present", "cv-present", true, StartPresentation);
            Ui.DrawIconButton(g, zoutR, "minus", Hov("cv-zoom-out"), Prs("cv-zoom-out"), false, 16f, Theme.Text);
            Ui.DrawIconButton(g, zinR, "plus", Hov("cv-zoom-in"), Prs("cv-zoom-in"), false, 16f, Theme.Text);
            Hot("cv-zoom-out", zoutR, () => ZoomStep(1f / 1.25f));
            Hot("cv-zoom-in", zinR, () => ZoomStep(1.25f));
            Ui.DrawTextAligned(g, (int)Math.Round(zoom * 100f) + "%", Ui.SmallBold, zoomTarget != 1f ? Theme.Accent : Theme.TextMuted, zoomLabelR, StringAlignment.Center, StringAlignment.Center);
            Hot("cv-zoom-reset", zoomLabelR, () => { zoomTarget = 1f; panTarget = PointF.Empty; if (ReduceMotion) { zoom = 1f; pan = PointF.Empty; } Invalidate(); });

            string title = journal.name + "  ·  Página " + (idx + 1) + " de " + journal.pages.Count;
            float titleMax = Math.Min(ux - 12f, zoutR.X - 10f);
            float titleW = Math.Max(40f, titleMax - 54f);
            Ui.DrawText(g, FitText(g, title, Ui.SmallBold, titleW), Ui.SmallBold, Theme.Text, 54, 15);
        }

        void DrawTopIconBtn(Graphics g, RectangleF r, string icon, string id, bool enabled, Action click)
        {
            if (!enabled)
            {
                Ui.Icon(g, icon, new RectangleF(r.X + (r.Width - 20) / 2f, r.Y + (r.Height - 20) / 2f, 20, 20), ColorMath.WithAlpha(Theme.TextMuted, 100), 1.8f);
                Hot(id, r, click, false);
                return;
            }
            Ui.DrawIconButton(g, r, icon, Hov(id), Prs(id), false, 20f, Theme.Text);
            Hot(id, r, click);
        }

        void PaintTray(Graphics g)
        {
            if (trayT <= 0.01f) { PaintToolHint(g, 0f, 0f, ClientSize.Height - 16f); return; }
            float W = ClientSize.Width, H = ClientSize.Height;
            bool compact = Compact;
            int cols = compact ? 7 : Tools.TrayOrder.Length, rows = compact ? 2 : 1;
            const float btn = 44f, btnH = 44f, padX = 8f, padY = 8f, gapY = 4f, sepW = 17f, colorW = 46f;
            var pal = Palette();
            float palW = compact ? 0f : (18f * pal.Count + 4f * (pal.Count - 1) + 6f);
            float trayW = padX + cols * btn + padX + sepW + colorW + palW + (compact ? 0f : 2f);
            float trayH = padY + rows * btnH + (rows - 1) * gapY + padY;
            float slide = (1f - trayT) * (trayH + 46f);
            float x0 = S.leftHanded ? 22f : (W - trayW) / 2f;
            float y0 = H - 14f - trayH + slide;
            var tr = new RectangleF(x0, y0, trayW, trayH);
            Ui.Shadow(g, tr, 18f, 14f, 48, 6f);
            Ui.FillRound(g, tr, 18f, Color.FromArgb(248, Theme.Tray));
            Ui.StrokeRound(g, tr, 18f, Theme.Border, 1f);

            // tool buttons
            for (int i = 0; i < Tools.TrayOrder.Length; i++)
            {
                var t = Tools.TrayOrder[i];
                int col = i % cols, row = i / cols;
                var r = new RectangleF(x0 + padX + col * btn, y0 + padY + row * (btnH + gapY), btn, btnH);
                string id = "tool-" + i;
                bool active = tool == t;
                if (active) Ui.FillRound(g, r, 11f, Theme.AccentSoft);
                else if (Hov(id) || Prs(id)) Ui.FillRound(g, r, 11f, Color.FromArgb(Theme.Dark ? 30 : 18, 0, 0, 0));
                Color ic = active ? Theme.Accent : (Hov(id) || Prs(id) ? Theme.Text : ColorMath.Mix(Theme.Text, Theme.TextMuted, 0.45f));
                Ui.Icon(g, ToolIcon(t), new RectangleF(r.X + (btn - 23) / 2f, r.Y + (btnH - 23) / 2f, 23, 23), ic, 1.8f);
                if (Tools.ColorKey(t) != null)
                {
                    Color dot = ToolColor(t);
                    using (var b = new SolidBrush(dot)) g.FillEllipse(b, r.Right - 14f, r.Bottom - 14f, 7.5f, 7.5f);
                    using (var pen = new Pen(Color.FromArgb(150, Theme.Tray), 1.2f)) g.DrawEllipse(pen, r.Right - 14f, r.Bottom - 14f, 7.5f, 7.5f);
                }
                var tt = t;
                Hot(id, r, () => SelectTool(tt));
            }

            // separator
            float sepX = x0 + padX + cols * btn + 8f;
            using (var pen = new Pen(Theme.Border, 1f)) g.DrawLine(pen, sepX, y0 + 13f, sepX, y0 + trayH - 13f);

            // colour well
            var colR = new RectangleF(sepX + 9f, y0 + (trayH - btnH) / 2f, btn, btnH);
            if (Hov("cv-color") || Prs("cv-color")) Ui.FillRound(g, colR, 11f, Color.FromArgb(Theme.Dark ? 30 : 18, 0, 0, 0));
            Ui.FillRound(g, new RectangleF(colR.X + 9f, colR.Y + 9f, 26f, 26f), 13f, ActiveColour);
            Ui.StrokeRound(g, new RectangleF(colR.X + 9f, colR.Y + 9f, 26f, 26f), 13f, Color.FromArgb(90, Theme.Text), 1.4f);
            // little palette ring
            Ui.StrokeRound(g, new RectangleF(colR.X + 5f, colR.Y + 5f, 34f, 34f), 17f, ColorMath.WithAlpha(Theme.Accent, Hov("cv-color") ? 200 : 0), 1.8f);
            Hot("cv-color", colR, OpenColourStudio);

            // quick palette
            if (!compact && pal.Count > 0)
            {
                float px = sepX + 9f + colorW + 4f;
                for (int j = 0; j < pal.Count; j++)
                {
                    var sr = new RectangleF(px + j * 22f, y0 + (trayH - 20f) / 2f, 20f, 20f);
                    string pid = "pal-" + j;
                    if (Hov(pid) || Prs(pid)) { using (var b = new SolidBrush(Color.FromArgb(30, Theme.Text))) g.FillEllipse(b, sr.X - 3, sr.Y - 3, 26, 26); }
                    using (var b = new SolidBrush(pal[j])) g.FillEllipse(b, sr);
                    using (var pen = new Pen(Color.FromArgb(70, Theme.Text), 1.2f)) g.DrawEllipse(pen, sr);
                    bool cur = pal[j].ToArgb() == ActiveColour.ToArgb();
                    if (cur) { using (var pen = new Pen(Theme.Accent, 2.2f)) g.DrawEllipse(pen, sr.X - 2.6f, sr.Y - 2.6f, sr.Width + 5.2f, sr.Height + 5.2f); }
                    var cj = pal[j];
                    Hot(pid, sr, () => { Tool target = Tools.ColorKey(tool) != null ? tool : lastColorTool; SetToolColour(target, cj); Sound.Tick(S.sound); });
                }
            }

            PaintToolHint(g, trayT, y0, y0 - 22f);
        }

        void PaintToolHint(Graphics g, float trayT, float trayTop, float y)
        {
            if (page == null) return;
            float W = ClientSize.Width, H = ClientSize.Height;
            string hint = Tools.Label(tool) + "  ·  " + Tools.Hint(tool);
            if (floating != null) hint = floating.isClip ? "Recorte: arrasta para mover · cantos/bordas redimensionam (Shift livre) · pega redonda roda · Enter conclui" : "Foto: arrasta para mover · cantos/bordas redimensionam (Shift livre) · pega roda · [ ] roda · Enter conclui";
            else if (eyedropperActive) hint = "Conta-gotas: toca na página para escolher uma cor";
            int alpha = trayT > 0.01f ? (int)(190 * Math.Min(1f, trayT)) : 190;
            Ui.DrawTextAligned(g, hint, Ui.Small, Color.FromArgb(alpha, 240, 236, 228), new RectangleF(20, y, W - 40, 20), StringAlignment.Center, StringAlignment.Center, false, true);
        }

        void PaintFloating(Graphics g, RectangleF pr)
        {
            var f = floating; if (f == null || f.bmp == null) return;
            var h = FloatHandles(f, pr);
            float w = f.rect.Width * canvasScale, hh = f.rect.Height * canvasScale;
            float cx = pr.X + (f.rect.X + f.rect.Width / 2f) / 1024f * pr.Width;
            float cy = pr.Y + (f.rect.Y + f.rect.Height / 2f) / 768f * pr.Height;
            bool fast = viewDragging && floatHandle != -1;
            var state = g.Save();
            using (var clip = new GraphicsPath()) { clip.AddRectangle(pr); g.SetClip(clip, CombineMode.Intersect); }

            // alignment guides while moving
            if (!float.IsNaN(floatGuideX) || !float.IsNaN(floatGuideY))
            {
                using (var pen = new Pen(ColorMath.WithAlpha(Theme.Accent, 190), 1.4f) { DashStyle = DashStyle.Dash })
                {
                    if (!float.IsNaN(floatGuideX)) { float gx = pr.X + floatGuideX / 1024f * pr.Width; g.DrawLine(pen, gx, pr.Top, gx, pr.Bottom); }
                    if (!float.IsNaN(floatGuideY)) { float gy = pr.Y + floatGuideY / 768f * pr.Height; g.DrawLine(pen, pr.Left, gy, pr.Right, gy); }
                }
            }

            g.TranslateTransform(cx, cy);
            g.RotateTransform(f.rotation);
            using (var sb = new SolidBrush(Color.FromArgb(fast ? 26 : 34, 0, 0, 0))) g.FillRectangle(sb, -w / 2f + 6f, -hh / 2f + 9f, w, hh);
            if (!fast)
                using (var sb = new SolidBrush(Color.FromArgb(24, 0, 0, 0))) g.FillRectangle(sb, -w / 2f + 2f, -hh / 2f + 4f, w, hh);
            g.InterpolationMode = fast ? InterpolationMode.Bilinear : InterpolationMode.HighQualityBicubic;
            g.PixelOffsetMode = fast ? PixelOffsetMode.Half : PixelOffsetMode.HighQuality;
            g.DrawImage(f.bmp, new RectangleF(-w / 2f, -hh / 2f, w, hh), new RectangleF(0, 0, f.bmp.Width, f.bmp.Height), GraphicsUnit.Pixel);
            g.Restore(state);

            // outline, corner + edge handles, rotation handle
            PointF[] cs = { h.tl, h.tr, h.br, h.bl, h.tl };
            using (var pen = new Pen(ColorMath.WithAlpha(Theme.Accent, 235), 1.5f) { DashStyle = DashStyle.Dash })
            {
                g.DrawLines(pen, cs);
                g.DrawLine(pen, h.t, h.rot);
            }
            using (var b = new SolidBrush(Color.White)) g.FillEllipse(b, h.rot.X - 6.5f, h.rot.Y - 6.5f, 13, 13);
            using (var pen = new Pen(Theme.Accent, 2.2f)) { g.DrawEllipse(pen, h.rot.X - 6.5f, h.rot.Y - 6.5f, 13, 13); g.DrawArc(pen, h.rot.X - 3f, h.rot.Y - 3f, 6, 6, 30, 260); }
            foreach (var p in new[] { h.tl, h.tr, h.br, h.bl })
            {
                using (var b = new SolidBrush(Color.White)) g.FillRectangle(b, p.X - 5.5f, p.Y - 5.5f, 11, 11);
                using (var pen = new Pen(Theme.Accent, 2.2f)) g.DrawRectangle(pen, p.X - 5.5f, p.Y - 5.5f, 11, 11);
            }
            foreach (var p in new[] { h.t, h.b, h.l, h.r })
            {
                using (var b = new SolidBrush(Color.White)) g.FillEllipse(b, p.X - 4.5f, p.Y - 4.5f, 9, 9);
                using (var pen = new Pen(Theme.Accent, 1.9f)) g.DrawEllipse(pen, p.X - 4.5f, p.Y - 4.5f, 9, 9);
            }
        }

        void PaintFloatingBar(Graphics g, RectangleF pr)
        {
            var f = floating; if (f == null) return;
            var h = FloatHandles(f, pr);
            float minX = Math.Min(Math.Min(h.tl.X, h.tr.X), Math.Min(h.bl.X, h.br.X));
            float maxX = Math.Max(Math.Max(h.tl.X, h.tr.X), Math.Max(h.bl.X, h.br.X));
            float minY = Math.Min(Math.Min(h.tl.Y, h.tr.Y), Math.Min(h.bl.Y, h.br.Y));
            float maxY = Math.Max(Math.Max(h.tl.Y, h.tr.Y), Math.Max(h.bl.Y, h.br.Y));
            var anchor = new RectangleF(minX, minY, maxX - minX, maxY - minY);
            BarBtn[] btns;
            if (f.isClip)
            {
                btns = new[]
                {
                    new BarBtn { Id = "fl-clip", Label = "Guardar clip", Icon = "clip", Style = BtnStyle.Secondary, Click = FloatSaveClip },
                    new BarBtn { Id = "fl-dup", Label = "Duplicar", Icon = "copy", Style = BtnStyle.Secondary, Click = FloatDuplicate },
                    new BarBtn { Id = "fl-del", Label = "Eliminar", Icon = "trash", Style = BtnStyle.Danger, Click = () => { FloatDiscard(); ShowToast("Recorte eliminado", 1.3f); } },
                    new BarBtn { Id = "fl-done", Label = "Concluir", Icon = "check", Style = BtnStyle.Primary, Click = () => { FloatCommit(); } },
                };
            }
            else
            {
                btns = new[]
                {
                    new BarBtn { Id = "fl-replace", Label = "Substituir…", Icon = "photo", Style = BtnStyle.Secondary, Click = FloatReplacePhoto },
                    new BarBtn { Id = "fl-dup", Label = "Duplicar", Icon = "copy", Style = BtnStyle.Secondary, Click = FloatDuplicate },
                    new BarBtn { Id = "fl-del", Label = "Eliminar", Icon = "trash", Style = BtnStyle.Danger, Click = () => { FloatDiscard(); ShowToast("Foto removida", 1.3f); AdvancePhotoQueue(); } },
                    new BarBtn { Id = "fl-done", Label = "Concluir", Icon = "check", Style = BtnStyle.Primary, Click = () => { FloatCommit(); AdvancePhotoQueue(); } },
                };
            }
            DrawActionBar(g, anchor, btns);
        }

        void PaintSelectionBar(Graphics g)
        {
            var o = SelObj; if (o == null) { selectedObjectId = null; return; }
            var bb = PageRenderer.ObjectBounds(o);
            if (bb.Width <= 0) return;
            var pr = canvasPageRect;
            var sr = new RectangleF(pr.X + bb.X / 1024f * pr.Width, pr.Y + bb.Y / 768f * pr.Height, bb.Width / 1024f * pr.Width, bb.Height / 768f * pr.Height);
            sr.Inflate(6, 6);
            var list = new List<BarBtn>();
            if (o.type == "text") list.Add(new BarBtn { Id = "sel-style", Label = "Estilo", Icon = "text", Style = BtnStyle.Secondary, Click = CycleSelectedStyle });
            list.Add(new BarBtn { Id = "sel-dup", Label = "Duplicar", Icon = "copy", Style = BtnStyle.Secondary, Click = () => DuplicateObject(SelObj) });
            list.Add(new BarBtn { Id = "sel-del", Label = "Eliminar", Icon = "trash", Style = BtnStyle.Danger, Click = DeleteSelection });
            DrawActionBar(g, sr, list.ToArray());
        }

        void DrawActionBar(Graphics g, RectangleF anchor, BarBtn[] btns)
        {
            if (btns == null || btns.Length == 0) return;
            var font = Ui.SmallBold;
            const float padX = 12f, bh = 34f, gap = 6f, iconS = 15f;
            float total = padX * 2f;
            var widths = new float[btns.Length];
            for (int i = 0; i < btns.Length; i++)
            {
                float tw = Ui.Measure(g, btns[i].Label, font).Width;
                widths[i] = tw + (string.IsNullOrEmpty(btns[i].Icon) ? 0f : iconS + 5f) + 20f;
                total += widths[i] + (i > 0 ? gap : 0f);
            }
            float W = ClientSize.Width, H = ClientSize.Height;
            float barW = total, barH = bh + 12f;
            float x = Math.Max(8f, Math.Min(W - 8f - barW, anchor.X + anchor.Width / 2f - barW / 2f));
            float y = anchor.Y - barH - 12f;
            if (y < 54f) y = anchor.Bottom + 14f;
            if (y + barH > H - 10f) y = Math.Max(54f, anchor.Y - barH - 12f);
            var bar = new RectangleF(x, y, barW, barH);
            Ui.Shadow(g, bar, 14f, 12f, 42, 5f);
            Ui.FillRound(g, bar, 14f, Color.FromArgb(250, Theme.Surface));
            Ui.StrokeRound(g, bar, 14f, Theme.Border, 1f);
            float bx = x + padX;
            for (int i = 0; i < btns.Length; i++)
            {
                var b = btns[i];
                var br = new RectangleF(bx, y + (barH - bh) / 2f, widths[i], bh);
                bool hov = Hov(b.Id), prs = Prs(b.Id);
                Color bg, fg;
                switch (b.Style)
                {
                    case BtnStyle.Primary: bg = Theme.Accent; fg = Color.White; break;
                    case BtnStyle.Danger:
                        bg = hov ? Theme.Destructive : ColorMath.WithAlpha(Theme.Destructive, 30);
                        fg = hov ? Color.White : Theme.Destructive; break;
                    default:
                        bg = hov ? Theme.SurfaceAlt : ColorMath.Mix(Theme.SurfaceAlt, Theme.Surface, 0.45f);
                        fg = Theme.Text; break;
                }
                if (prs) bg = ColorMath.Mix(bg, Color.Black, 0.12f);
                Ui.FillRound(g, br, 9f, bg);
                float tw = Ui.Measure(g, b.Label, font).Width;
                float hasIcon = string.IsNullOrEmpty(b.Icon) ? 0f : iconS + 5f;
                float startX = br.X + (widths[i] - (tw + hasIcon)) / 2f;
                if (hasIcon > 0) Ui.Icon(g, b.Icon, new RectangleF(startX, br.Y + (bh - iconS) / 2f, iconS, iconS), fg, 1.9f);
                Ui.DrawTextAligned(g, b.Label, font, fg, new RectangleF(startX + hasIcon, br.Y, tw + 6f, bh), StringAlignment.Near, StringAlignment.Center);
                var btn = b;
                Hot(b.Id, br, () => { if (btn.Click != null) btn.Click(); if (!IsDisposed) Invalidate(); });
                bx += widths[i] + gap;
            }
        }
    }
}
