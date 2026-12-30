using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using Folio.Core;
using Folio.UI;

namespace Folio
{
    public enum ViewKind { Shelf, Butterfly, Grid, Canvas }

    public partial class MainForm : Form
    {
        public LibraryData lib;
        public Settings S { get { return lib.settings; } }
        public ViewKind view = ViewKind.Shelf;
        public Journal journal;
        public Page page;
        public bool returnToGrid;
        public bool presentation;
        bool maximized;
        Rectangle restoreBounds;

        public List<Hot> hots = new List<Hot>();
        public string hoverId = "", pressedId = "";
        public Point mousePos;
        public bool mouseLeftDown;
        public Point dragStartScreen;
        public float dragStartTime;
        Stopwatch clock = Stopwatch.StartNew();
        Timer timer;
        public float NowMs { get { return (float)clock.Elapsed.TotalMilliseconds; } }
        public float NowSec { get { return (float)clock.Elapsed.TotalSeconds; } }

        string toastText; float toastStart = -100, toastDur = 2.6f;
        Dictionary<Page, Journal> dirtyPages = new Dictionary<Page, Journal>();
        HashSet<PageRuntime> attached = new HashSet<PageRuntime>();
        float saveDueAt = -1;

        enum CoreDrag { None, Window, Pan }
        CoreDrag coreDrag = CoreDrag.None;
        Point winStartLocation, winStartCursor;

        public bool Compact { get { return ClientSize.Width < 980; } }
        public bool ReduceMotion { get { return S.reduceMotion; } }
        public bool Dark { get { return S.dark; } }

        [DllImport("user32.dll")] static extern bool ReleaseCapture();
        [DllImport("user32.dll")] static extern IntPtr SendMessage(IntPtr hWnd, int msg, int wParam, int lParam);

        public MainForm()
        {
            Storage.Init();
            lib = Storage.Load();
            if (!lib.settings.welcomeCreated)
            {
                Welcome.Create(lib);
                lib.settings.welcomeCreated = true;
                try { Storage.SaveLibrary(lib); } catch { }
            }
            Theme.Dark = lib.settings.dark;
            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.Manual;
            KeyPreview = true;
            DoubleBuffered = true;
            Text = "Folio";
            BackColor = Theme.BgShelf;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
            try { Icon = MakeIcon(); } catch { }
            var wa = Screen.PrimaryScreen.WorkingArea;
            int w = Math.Min(1280, wa.Width - 30), h = Math.Min(760, wa.Height - 20);
            Bounds = new Rectangle(wa.Left + (wa.Width - w) / 2, wa.Top + (wa.Height - h) / 2, w, h);
            restoreBounds = Bounds;
            MinimumSize = new Size(860, 600);
            view = ViewKind.Shelf;
            SelectInitialJournal();
            timer = new Timer { Interval = 16 };
            timer.Tick += (s, e) => Tick();
            timer.Start();
            Shown += (s, e) => Invalidate();
            FormClosing += (s, e) => { SaveNow(true); };
            KeyDown += OnAppKeyDown;
            AllowDrop = true;
        }

        protected override void OnDragEnter(DragEventArgs e)
        {
            base.OnDragEnter(e);
            if (e.Data == null || !e.Data.GetDataPresent(DataFormats.FileDrop)) return;
            string[] files = e.Data.GetData(DataFormats.FileDrop) as string[];
            if (files == null || files.Length == 0) return;
            bool folio = files.Any(f => string.Equals(Path.GetExtension(f), JournalTransfer.Extension, StringComparison.OrdinalIgnoreCase));
            bool img = files.Any(IsImageFile);
            if (folio) e.Effect = DragDropEffects.Copy;
            else if (img && view == ViewKind.Canvas && !presentation) e.Effect = DragDropEffects.Copy;
            else { e.Effect = DragDropEffects.None; if (img) ShowToast("Abre uma página para largar imagens", 1.8f); }
        }

        protected override void OnDragDrop(DragEventArgs e)
        {
            base.OnDragDrop(e);
            if (e.Data == null || !e.Data.GetDataPresent(DataFormats.FileDrop)) return;
            string[] files = e.Data.GetData(DataFormats.FileDrop) as string[];
            if (files == null || files.Length == 0) return;
            string folioFile = files.FirstOrDefault(f => string.Equals(Path.GetExtension(f), JournalTransfer.Extension, StringComparison.OrdinalIgnoreCase));
            if (folioFile != null) { ImportJournalFromFile(folioFile); return; }
            if (view == ViewKind.Canvas && !presentation)
            {
                Point p = PointToClient(new Point(e.X, e.Y));
                DropPhotos(files, p);
            }
        }

        [DllImport("user32.dll", SetLastError = true)] static extern bool DestroyIcon(IntPtr hIcon);

        Icon MakeIcon()
        {
            using (var bmp = new Bitmap(32, 32))
            {
                using (var g = Graphics.FromImage(bmp))
                {
                    Ui.Quality(g);
                    using (var b = new SolidBrush(Theme.Accent)) g.FillEllipse(b, 1, 1, 30, 30);
                    using (var pen = new Pen(Color.White, 2.6f)) { pen.StartCap = pen.EndCap = LineCap.Round; g.DrawBezier(pen, 8, 22, 12, 6, 18, 26, 24, 10); }
                }
                IntPtr hIcon = bmp.GetHicon();
                try
                {
                    using (var tmp = Icon.FromHandle(hIcon)) return (Icon)tmp.Clone();
                }
                finally { DestroyIcon(hIcon); }
            }
        }

        void SelectInitialJournal()
        {
            shelfIndex = 0; shelfPos = 0; shelfTarget = 0;
            if (lib.journals.Count == 0) return;
            int idx = 0;
            if (!string.IsNullOrEmpty(lib.settings.lastJournalId))
            {
                int i = Storage.IndexOfJournal(lib, lib.settings.lastJournalId);
                if (i >= 0) idx = i;
            }
            shelfIndex = idx; shelfPos = idx; shelfTarget = idx;
            lib.selectedJournalId = lib.journals[idx].id;
        }

        // ------------------------------------------------------------ hot regions
        public void Hot(string id, RectangleF r, Action click, bool enabled = true)
        {
            hots.Add(new Hot { Id = id, Rect = r, Click = click, Enabled = enabled });
        }

        public Hot HotAt(Point p)
        {
            for (int i = hots.Count - 1; i >= 0; i--)
                if (hots[i].Rect.Contains(p)) return hots[i];
            return null;
        }

        public Hot HotById(string id)
        {
            foreach (var h in hots) if (h.Id == id) return h;
            return null;
        }

        public bool Hov(string id) { return hoverId == id && pressedId != id; }
        public bool Prs(string id) { return pressedId == id && hoverId == id; }
        public bool IsPressed(string id) { return pressedId == id; }

        public void ShowToast(string msg, float dur = 2.6f)
        {
            toastText = msg; toastStart = NowSec; toastDur = dur; Invalidate();
        }

        // ------------------------------------------------------------ runtime helpers
        public void EnsureRuntimeFor(Journal j, Page p)
        {
            Storage.EnsureRuntime(j, p);
            if (attached.Add(p.rt))
            {
                var pg = p;
                p.rt.Changed += () => { MarkPageDirty(pg); Invalidate(); };
            }
        }

        public Journal JournalOf(Page p)
        {
            if (page == p && journal != null) return journal;
            foreach (var j in lib.journals) if (j.pages.Contains(p)) return j;
            return journal;
        }

        public void MarkPageDirty(Page p)
        {
            if (p == null) return;
            var j = JournalOf(p);
            if (j == null) return;
            dirtyPages[p] = j;
            saveDueAt = NowSec + 0.5f;
            if (j == journal) Storage.TouchJournal(j);
        }

        public void SaveNow(bool includeLibrary = true)
        {
            saveDueAt = -1;
            bool failed = false;
            foreach (var kv in dirtyPages.ToList())
            {
                try
                {
                    PageRuntime rt = kv.Key.rt;
                    if (rt != null) Storage.SavePage(kv.Value, kv.Key);
                    dirtyPages.Remove(kv.Key);
                }
                catch (Exception) { failed = true; break; }
            }
            if (includeLibrary)
            {
                try
                {
                    if (journal != null) lib.selectedJournalId = journal.id;
                    Storage.SaveLibrary(lib);
                }
                catch { failed = true; }
            }
            if (failed) ShowToast("Não foi possível guardar (espaço em disco?). O trabalho mantém-se em memória.");
        }

        float lastTickAt = -1f;

        void Tick()
        {
            // Use real elapsed time so animations finish in the intended wall-clock time even when a
            // frame takes longer than 16 ms (otherwise a heavy frame ran animations in slow motion).
            float now = NowMs;
            float dt = lastTickAt < 0 ? 0.016f : (now - lastTickAt) / 1000f;
            lastTickAt = now;
            if (dt < 0.001f) dt = 0.001f;
            if (dt > 0.05f) dt = 0.05f;
            bool anim = StepAnimations(dt);
            if (saveDueAt > 0 && NowSec >= saveDueAt) { SaveNow(false); }
            if (toastStart > 0 && NowSec - toastStart < toastDur + 0.3f) anim = true;
            if (view == ViewKind.Canvas) anim = StepCanvasAnimations(dt) || anim;
            if (anim || mouseLeftDown) Invalidate();
        }

        bool StepAnimations(float dt)
        {
            bool anim = false;
            if (StepToward(ref shelfPos, shelfTarget, 22f, dt)) anim = true;
            if (StepToward(ref spread, spreadTarget, 15f, dt)) anim = true;
            if (StepToward(ref gridScroll, gridScrollTarget, 16f, dt)) anim = true;
            if (StepToward(ref zoom, zoomTarget, 14f, dt)) anim = true;
            float px = pan.X, py = pan.Y;
            if (StepToward(ref px, panTarget.X, 16f, dt)) anim = true;
            if (StepToward(ref py, panTarget.Y, 16f, dt)) anim = true;
            pan = new PointF(px, py);
            if (StepToward(ref trayT, trayTarget, 16f, dt)) anim = true;
            if (openT < 1f)
            {
                openT = ReduceMotion ? 1f : Math.Min(1f, openT + dt / 0.30f);
                anim = true;
            }
            if (gridLiftT > 0.001f || gridLifting)
            {
                float target = gridLifting ? 1f : 0f;
                if (StepToward(ref gridLiftT, target, 16f, dt)) anim = true;
            }
            anim = StepShelfAnimations(dt) || anim;
            return anim;
        }

        public static bool StepToward(ref float value, float target, float speed, float dt)
        {
            if (Math.Abs(value - target) < 0.0008f) { value = target; return false; }
            value += (target - value) * (1f - (float)Math.Exp(-speed * dt));
            if (Math.Abs(value - target) < 0.0008f) value = target;
            return true;
        }

        // ------------------------------------------------------------ window chrome
        void PaintWindowControls(Graphics g)
        {
            if (presentation) return;
            float w = 38, h = 28, y = 8;
            float x = ClientSize.Width - 8 - w * 3;
            bool dark = Theme.Dark;
            Color fg = Theme.Text;
            for (int i = 0; i < 3; i++)
            {
                string id = i == 0 ? "win-min" : (i == 1 ? "win-max" : "win-close");
                var r = new RectangleF(x + i * w, y, w, h);
                bool hov = Hov(id) || (Prs(id));
                Color bg = Color.Transparent;
                if (id == "win-close" && hov) bg = Theme.Destructive;
                else if (hov) bg = Color.FromArgb(dark ? 34 : 22, dark ? 255 : 0, dark ? 255 : 0, dark ? 255 : 0);
                if (bg.A > 0) Ui.FillRound(g, r, 8, bg);
                Color ic = id == "win-close" && hov ? Color.White : fg;
                string icon = i == 0 ? "minimize" : (i == 1 ? (maximized ? "restore" : "maximize") : "close");
                float s = 15f;
                Ui.Icon(g, icon, new RectangleF(r.X + (w - s) / 2, r.Y + (h - s) / 2, s, s), ic, 1.5f);
            }
            Hot("win-min", new RectangleF(x, y, w, h), () => { WindowState = FormWindowState.Minimized; });
            Hot("win-max", new RectangleF(x + w, y, w, h), ToggleMaximize);
            Hot("win-close", new RectangleF(x + 2 * w, y, w, h), Close);
        }

        public void ToggleMaximize()
        {
            if (!maximized)
            {
                restoreBounds = Bounds; maximized = true;
                Bounds = Screen.FromControl(this).WorkingArea;
            }
            else
            {
                maximized = false; Bounds = restoreBounds;
            }
            Invalidate();
        }

        // ------------------------------------------------------------ multi-touch (WM_TOUCH)
        [StructLayout(LayoutKind.Sequential)]
        struct TOUCHINPUT { public int x, y; public IntPtr hSource; public int dwID, dwFlags, dwMask, dwTime; public IntPtr dwExtraInfo; public int cxContact, cyContact; }
        [DllImport("user32.dll")] static extern bool RegisterTouchWindow(IntPtr hwnd, uint flags);
        [DllImport("user32.dll")] static extern bool UnregisterTouchWindow(IntPtr hwnd);
        [DllImport("user32.dll", SetLastError = true)] static extern bool GetTouchInputInfo(IntPtr hTouchInput, int cInputs, [Out] TOUCHINPUT[] pInputs, int cbSize);
        [DllImport("user32.dll")] static extern bool CloseTouchInputHandle(IntPtr lParam);
        const int WM_TOUCH = 0x0240;
        readonly HashSet<int> touchIds = new HashSet<int>();
        bool touchBlock, touchMulti;
        Point touchLastMouse;

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            try { RegisterTouchWindow(Handle, 0); } catch { }
        }

        protected override void OnHandleDestroyed(EventArgs e)
        {
            try { UnregisterTouchWindow(Handle); } catch { }
            base.OnHandleDestroyed(e);
        }

        void HandleTouchMessage(ref Message m)
        {
            int count = m.WParam.ToInt32();
            if (count <= 0) return;
            int size = Marshal.SizeOf(typeof(TOUCHINPUT));
            var inputs = new TOUCHINPUT[Math.Min(count, 16)];
            int n = Math.Min(count, inputs.Length);
            if (!GetTouchInputInfo(m.LParam, n, inputs, size)) { base.WndProc(ref m); return; }
            try
            {
                for (int i = 0; i < n; i++)
                {
                    if ((inputs[i].dwFlags & 0x0004) != 0) touchIds.Remove(inputs[i].dwID);      // TOUCHINPUT_UP
                    else touchIds.Add(inputs[i].dwID);
                }
                if (touchIds.Count >= 2)
                {
                    if (!touchMulti)
                    {
                        touchMulti = true; touchBlock = true;
                        CancelStrokeForGesture();
                    }
                    touchLastMouse = mousePos;
                }
                else if (touchIds.Count == 0)
                {
                    touchMulti = false; touchLastMouse = mousePos;
                }
            }
            finally { CloseTouchInputHandle(m.LParam); }
            m.Result = IntPtr.Zero;
        }

        /// <summary>Cancels whatever is being drawn/moved when a second finger lands: no stray marks.</summary>
        public void CancelStrokeForGesture()
        {
            if (strokeActive)
            {
                engine.Cancel(); strokeActive = false;
            }
            if (view == ViewKind.Canvas) viewDragging = false;
            diagActive = false; cutActive = false; fillPolyActive = false; spotActive = false;
            floatHandle = -1;
            mouseLeftDown = false;
            coreDrag = coreDrag == CoreDrag.Pan ? CoreDrag.None : coreDrag;
            Cursor = Cursors.Default;
            if (!IsDisposed) Invalidate();
        }

        protected override void WndProc(ref Message m)
        {
            if (m.Msg == WM_TOUCH) { HandleTouchMessage(ref m); return; }
            const int WM_NCHITTEST = 0x84;
            if (m.Msg == WM_NCHITTEST && !maximized && WindowState == FormWindowState.Normal && !presentation)
            {
                base.WndProc(ref m);
                int lp = m.LParam.ToInt32();
                Point sp = new Point((short)(lp & 0xFFFF), (short)((lp >> 16) & 0xFFFF));
                Point p = PointToClient(sp);
                const int border = 6;
                bool left = p.X <= border, right = p.X >= ClientSize.Width - border, top = p.Y <= border, bottom = p.Y >= ClientSize.Height - border;
                int ht = 0;
                if (left && top) ht = 13; else if (right && top) ht = 14; else if (left && bottom) ht = 16; else if (right && bottom) ht = 17;
                else if (left) ht = 10; else if (right) ht = 11; else if (top) ht = 12; else if (bottom) ht = 15;
                if (ht != 0) { m.Result = (IntPtr)ht; return; }
                return;
            }
            base.WndProc(ref m);
        }

        void PaintToast(Graphics g)
        {
            if (toastStart < 0) return;
            float t = NowSec - toastStart;
            if (t > toastDur + 0.3f) return;
            float alpha = t < 0.2f ? t / 0.2f : (t > toastDur ? Math.Max(0f, 1f - (t - toastDur) / 0.3f) : 1f);
            var font = Ui.Body;
            float w = Math.Min(ClientSize.Width - 80, Ui.Measure(g, toastText, font).Width + 44);
            var r = new RectangleF((ClientSize.Width - w) / 2, 66, w, 40);
            Ui.FillRound(g, r, 20, Color.FromArgb((int)(235 * alpha), 0x2B, 0x2B, 0x2E));
            Ui.DrawTextAligned(g, toastText, font, Color.FromArgb((int)(255 * alpha), 255, 255, 255), r, StringAlignment.Center, StringAlignment.Center, false, true);
        }

        // ------------------------------------------------------------ paint + input dispatch
        protected override void OnPaint(PaintEventArgs e)
        {
            hots.Clear();
            var g = e.Graphics;
            Ui.Quality(g);
            g.Clear(Theme.BgShelf);
            switch (view)
            {
                case ViewKind.Shelf: PaintShelf(g); break;
                case ViewKind.Butterfly: PaintButterfly(g); break;
                case ViewKind.Grid: PaintGrid(g); break;
                case ViewKind.Canvas: PaintCanvas(g); break;
            }
            if (view == ViewKind.Shelf) { /* window controls painted in shelf header */ }
            else PaintWindowControls(g);
            PaintToast(g);
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            mousePos = e.Location;
            if (touchMulti)
            {
                if (view == ViewKind.Canvas && !presentation)
                {
                    float tdx = e.X - touchLastMouse.X, tdy = e.Y - touchLastMouse.Y;
                    if (tdx != 0 || tdy != 0)
                    {
                        panTarget = ClampPan(zoomTarget, new PointF(panTarget.X + tdx, panTarget.Y + tdy));
                        pan = panTarget;
                        touchLastMouse = e.Location;
                        Invalidate();
                    }
                }
                return;
            }
            if (touchBlock) return;
            if (coreDrag == CoreDrag.Window)
            {
                Location = new Point(winStartLocation.X + Cursor.Position.X - winStartCursor.X, winStartLocation.Y + Cursor.Position.Y - winStartCursor.Y);
                return;
            }
            if (coreDrag == CoreDrag.Pan) { ViewMouseMove(e); return; }
            if (viewDragging) { ViewMouseMove(e); return; }
            if (pressedId != "")
            {
                string hid = HotAt(e.Location) != null ? HotAt(e.Location).Id : "";
                if (hid != hoverId) { hoverId = hid; Invalidate(); }
                return;
            }
            UpdateHover(e.Location);
            ViewMouseHover(e);
        }

        void UpdateHover(Point p)
        {
            Hot h = HotAt(p);
            string id = h != null && h.Enabled ? h.Id : "";
            if (id != hoverId) { hoverId = id; Invalidate(); }
            if (id == "win-close" || id == "win-max" || id == "win-min") Cursor = Cursors.Default;
            else if (id != "") Cursor = Cursors.Hand;
            else UpdateViewCursor(p);
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            if (!mouseLeftDown && hoverId != "") { hoverId = ""; Invalidate(); }
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            Focus();
            mousePos = e.Location;
            if (touchMulti) return;
            if (touchBlock) touchBlock = false;   // leftover block from a finished gesture: real mouse press starts fresh
            if (coreDrag != CoreDrag.None) return;
            if (e.Button == MouseButtons.Middle)
            {
                if (view == ViewKind.Canvas) StartPan(e.Location);
                return;
            }
            if (e.Button == MouseButtons.Right) { ViewRightClick(e); return; }
            if (e.Button != MouseButtons.Left) return;
            Hot h = HotAt(e.Location);
            if (h != null)
            {
                if (h.Enabled) { pressedId = h.Id; hoverId = h.Id; Invalidate(); }
                return;
            }
            if (!presentation && e.Y < TitleDragHeight())
            {
                if (e.Clicks >= 2) { ToggleMaximize(); return; }
                coreDrag = CoreDrag.Window;
                winStartLocation = Location; winStartCursor = Cursor.Position;
                mouseLeftDown = true;
                return;
            }
            mouseLeftDown = true;
            dragStartScreen = e.Location; dragStartTime = NowMs;
            ViewMouseDown(e);
        }

        protected virtual float TitleDragHeight() { return view == ViewKind.Canvas ? 46 : 44; }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            mousePos = e.Location;
            if (touchMulti) { touchLastMouse = e.Location; return; }
            if (touchBlock) { touchBlock = false; mouseLeftDown = false; return; }
            if (coreDrag == CoreDrag.Window)
            {
                coreDrag = CoreDrag.None; mouseLeftDown = false; return;
            }
            if (coreDrag == CoreDrag.Pan)
            {
                coreDrag = CoreDrag.None; mouseLeftDown = false; EndPan(); UpdateHover(e.Location); return;
            }
            if (pressedId != "")
            {
                string id = pressedId; pressedId = "";
                Hot h = HotById(id);
                Hot up = HotAt(e.Location);
                mouseLeftDown = false;
                if (h != null && up != null && up.Id == id && h.Enabled && h.Click != null) h.Click();
                hoverId = "";
                if (!IsDisposed) { UpdateHover(e.Location); Invalidate(); }
                return;
            }
            mouseLeftDown = false;
            if (viewDragging) ViewMouseUp(e);
            if (!IsDisposed) UpdateHover(e.Location);
        }

        protected override void OnMouseWheel(MouseEventArgs e)
        {
            base.OnMouseWheel(e);
            ViewMouseWheel(e);
        }

        protected override void OnMouseDoubleClick(MouseEventArgs e)
        {
            base.OnMouseDoubleClick(e);
            ViewDoubleClick(e);
        }

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            if (view == ViewKind.Canvas) ClampCanvasPan();
            Invalidate();
        }

        void OnAppKeyDown(object sender, KeyEventArgs e)
        {
            if (presentation) { PresentationKey(e); return; }
            switch (e.KeyCode)
            {
                case Keys.F11:
                    TogglePresentation(); e.Handled = true; return;
                case Keys.F1:
                    if (view != ViewKind.Canvas) { OpenHelp(); e.Handled = true; return; }
                    break;
                case Keys.Escape:
                    HandleEscape(); e.Handled = true; return;
            }
            bool handled = false;
            switch (view)
            {
                case ViewKind.Shelf: handled = ShelfKeyDown(e); break;
                case ViewKind.Butterfly: handled = ButterflyKeyDown(e); break;
                case ViewKind.Grid: handled = GridKeyDown(e); break;
                case ViewKind.Canvas: handled = CanvasKeyDown(e); break;
            }
            if (handled) e.Handled = true;
        }

        void HandleEscape()
        {
            if (view == ViewKind.Canvas)
            {
                if (floating != null) { CancelFloating(); return; }
                if (selectedObjectId != null) { selectedObjectId = null; Invalidate(); return; }
                if (eyedropperActive) { eyedropperActive = false; Invalidate(); return; }
                LeaveCanvas();
            }
            else if (view == ViewKind.Butterfly) GoShelf();
            else if (view == ViewKind.Grid) { EnterJournal(journal); }
        }

        // ------------------------------------------------------------ drag helpers
        public bool viewDragging;
        void ViewMouseDown(MouseEventArgs e)
        {
            switch (view)
            {
                case ViewKind.Canvas: CanvasDown(e); break;
                case ViewKind.Shelf: ShelfMouseDown(e); break;
                case ViewKind.Butterfly: ButterflyMouseDown(e); break;
                case ViewKind.Grid: GridMouseDown(e); break;
            }
        }
        void ViewMouseMove(MouseEventArgs e)
        {
            switch (view)
            {
                case ViewKind.Canvas: CanvasMove(e); break;
                case ViewKind.Shelf: ShelfMouseMove(e); break;
                case ViewKind.Butterfly: ButterflyMouseMove(e); break;
                case ViewKind.Grid: GridMouseMove(e); break;
            }
        }
        void ViewMouseUp(MouseEventArgs e)
        {
            switch (view)
            {
                case ViewKind.Canvas: CanvasUp(e); break;
                case ViewKind.Shelf: ShelfMouseUp(e); break;
                case ViewKind.Butterfly: ButterflyMouseUp(e); break;
                case ViewKind.Grid: GridMouseUp(e); break;
            }
        }
        void ViewMouseHover(MouseEventArgs e)
        {
            switch (view)
            {
                case ViewKind.Canvas: CanvasHover(e.Location); break;
                case ViewKind.Shelf: ShelfCursor(e.Location); break;
                case ViewKind.Butterfly: ButterflyHover(e.Location); break;
                case ViewKind.Grid: GridHover(e.Location); break;
            }
        }
        void ViewMouseWheel(MouseEventArgs e)
        {
            switch (view)
            {
                case ViewKind.Canvas: CanvasWheel(e); break;
                case ViewKind.Shelf: ShelfMouseWheel(e); break;
                case ViewKind.Butterfly: ButterflyWheel(e); break;
                case ViewKind.Grid: GridWheel(e); break;
            }
        }
        void ViewRightClick(MouseEventArgs e)
        {
            if (view == ViewKind.Canvas) CanvasRightClick(e);
            else if (view == ViewKind.Shelf) ShelfRightClick(e);
            else if (view == ViewKind.Butterfly) ButterflyRightClick(e);
            else if (view == ViewKind.Grid) GridRightClick(e);
        }
        void ViewDoubleClick(MouseEventArgs e)
        {
            if (view == ViewKind.Canvas) CanvasDoubleClick(e);
            else if (view == ViewKind.Butterfly) ButterflyDoubleClick(e);
            else if (view == ViewKind.Grid) GridDoubleClick(e);
        }
        void UpdateViewCursor(Point p)
        {
            if (view != ViewKind.Canvas) { Cursor = Cursors.Default; return; }
            CanvasCursor(p);
        }
        void PresentationKey(KeyEventArgs e) { PresentationKeyDown(e); }

        public Pt PageFromMouse(Point p) { return ClientToPage(p); }
    }
}
