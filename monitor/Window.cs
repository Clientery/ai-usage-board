using System;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;

internal sealed partial class PanelWindow : Form {
    internal const string WindowTitle = "用量看板";
    [DllImport("user32.dll")] static extern bool SetProcessDpiAwarenessContext(IntPtr value);
    [DllImport("user32.dll")] static extern IntPtr FindWindow(string cls, string name);
    [DllImport("user32.dll")] static extern bool ShowWindow(IntPtr h, int mode);
    [DllImport("user32.dll")] static extern bool SetForegroundWindow(IntPtr h);
    [DllImport("user32.dll")] static extern bool ReleaseCapture();
    [DllImport("user32.dll")] static extern IntPtr SendMessage(IntPtr h, int message, IntPtr w, IntPtr l);

    [STAThread]
    static void Main() {
        SetProcessDpiAwarenessContext(new IntPtr(-4));
        bool first;
        using (var mutex = new Mutex(true, @"Local\AiLedgerDesktop3_31867", out first)) {
            if (!first) {
                IntPtr hwnd = FindWindow(null, WindowTitle);
                if (hwnd != IntPtr.Zero) { ShowWindow(hwnd, 9); SendMessage(hwnd, 0x8051, IntPtr.Zero, IntPtr.Zero); SetForegroundWindow(hwnd); }
                return;
            }
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            using (var window = new PanelWindow()) {
                if (Array.IndexOf(Environment.GetCommandLineArgs(), "--topmost") >= 0) window.TopMost = true;
                Application.Run(window);
            }
        }
    }

    static Rectangle Position() {
        Screen pick = null;
        foreach (Screen screen in Screen.AllScreens) {
            if (screen.Primary) continue;
            var a = screen.WorkingArea;
            if (a.Left < 0 && a.Height > a.Width) { pick = screen; break; }
            if (pick == null || a.Height > a.Width) pick = screen;
        }
        var rect = (pick ?? Screen.PrimaryScreen).WorkingArea;
        if (rect.Height > rect.Width) {
            rect.Height = rect.Height / 2;
            return rect;
        }
        int h = Math.Min(rect.Height - 36, 1000), w = (int)(h * 1440.0 / 1256);
        return new Rectangle(rect.Right - w - 14, rect.Top + 14, w, h);
    }

    [StructLayout(LayoutKind.Sequential)]
    struct NativeRect {
        public int Left, Top, Right, Bottom;
    }
    const int SnapThreshold = 24;
    const int WM_MOVING = 0x0216;

    internal static Rectangle SnapRect(Rectangle raw, Rectangle[] areas, int threshold) {
        if (areas == null || areas.Length == 0 || threshold <= 0) return raw;
        int x = raw.Left;
        int y = raw.Top;
        int bestDx = 0;
        int bestDxAbs = threshold + 1;
        for (int i = 0; i < areas.Length; i++) {
            var a = areas[i];
            if (raw.Bottom > a.Top && raw.Top < a.Bottom) {
                int dl = a.Left - raw.Left;
                int dlAbs = Math.Abs(dl);
                if (dlAbs <= threshold && dlAbs < bestDxAbs) { bestDx = dl; bestDxAbs = dlAbs; }
                int dr = a.Right - raw.Right;
                int drAbs = Math.Abs(dr);
                if (drAbs <= threshold && drAbs < bestDxAbs) { bestDx = dr; bestDxAbs = drAbs; }
            }
        }
        x += bestDx;

        int bestDy = 0;
        int bestDyAbs = threshold + 1;
        for (int i = 0; i < areas.Length; i++) {
            var a = areas[i];
            if (x + raw.Width > a.Left && x < a.Right) {
                int dt = a.Top - raw.Top;
                int dtAbs = Math.Abs(dt);
                if (dtAbs <= threshold && dtAbs < bestDyAbs) { bestDy = dt; bestDyAbs = dtAbs; }
                int db = a.Bottom - raw.Bottom;
                int dbAbs = Math.Abs(db);
                if (dbAbs <= threshold && dbAbs < bestDyAbs) { bestDy = db; bestDyAbs = dbAbs; }
            }
        }
        y += bestDy;
        return new Rectangle(x, y, raw.Width, raw.Height);
    }

    protected override void WndProc(ref Message m) {
        if (m.Msg == 0x8051) { RestoreFromTray(true); return; }
        if (m.Msg == WM_MOVING && (Control.ModifierKeys & Keys.Alt) == 0 && m.LParam != IntPtr.Zero) {
            var nr = (NativeRect)Marshal.PtrToStructure(m.LParam, typeof(NativeRect));
            var raw = Rectangle.FromLTRB(nr.Left, nr.Top, nr.Right, nr.Bottom);
            var screens = Screen.AllScreens;
            var areas = new Rectangle[screens.Length];
            for (int i = 0; i < screens.Length; i++) areas[i] = screens[i].WorkingArea;
            var snapped = SnapRect(raw, areas, SnapThreshold);
            var snappedNr = new NativeRect {
                Left = snapped.Left,
                Top = snapped.Top,
                Right = snapped.Right,
                Bottom = snapped.Bottom
            };
            Marshal.StructureToPtr(snappedNr, m.LParam, false);
            m.Result = new IntPtr(1);
            return;
        }
        base.WndProc(ref m);
    }

    readonly Sensors hw = new Sensors();
    readonly Ledger ledger = new Ledger();
    readonly System.Windows.Forms.Timer timer = new System.Windows.Forms.Timer();
    Packet codex, worker, agy;
    const int RefreshUsageAction = 16, RefreshQuotaAction = 17, RefreshGoogleAction = 18, RefreshHwAction = 19;
    bool busy, error, paused, stopping;
    DateTime quickDue = DateTime.MinValue, fullDue = DateTime.MinValue;
    int paintedMinute = -1;
    int hover = -1;
    int hoverQuotaRow = -1;
    int focusedAction = -1;
    int activeRefreshAction = -1;
    int hwTickCount;
    int scrollY;
    readonly Rectangle[] buttons = {
        new Rectangle(1004, 26, 126, 44), new Rectangle(1148, 26, 122, 44),
        new Rectangle(1312, 26, 46, 44), new Rectangle(1366, 26, 46, 44),
        new Rectangle(1236, 1180, 168, 52), new Rectangle(36, 96, 1368, 62),
        new Rectangle(990, 206, 91, 40), new Rectangle(1081, 206, 95, 40),
        new Rectangle(1176, 206, 110, 40), new Rectangle(1286, 206, 84, 40)
    };

    BoardLayout CurrentLayout() {
        return BoardLayout.Compute(Math.Max(1, ClientSize.Width), Math.Max(1, ClientSize.Height), activeSource >= 0);
    }

    public PanelWindow() {
        Text = WindowTitle;
        ShowInTaskbar = false;
        AutoScaleMode = AutoScaleMode.None;
        FormBorderStyle = FormBorderStyle.None;
        StartPosition = FormStartPosition.Manual;
        Bounds = Position();
        BackColor = Col("0B0E13");
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        DoubleBuffered = true;
        KeyPreview = true;
        timer.Interval = 1000;
        timer.Tick += delegate { Poll(); };
        Shown += delegate { InstallTray(); LoadAnnouncements(); Poll(); timer.Start(); };
        Resize += delegate {
            if (WindowState == FormWindowState.Minimized) {
                if (!trayFailed && tray != null) { HideToTray(); }
                else { paused = true; timer.Stop(); }
            } else {
                var L = CurrentLayout();
                if (scrollY > L.ScrollMax) scrollY = L.ScrollMax;
                if (paused && !hiddenToTray) { paused = false; quickDue = DateTime.MinValue; Poll(); timer.Start(); }
            }
        };
        FormClosed += delegate {
            stopping = true; timer.Stop(); DisposeTray(); timer.Dispose(); ledger.Dispose(); hw.Dispose();
            if (toast != null) toast.Close();
            foreach (var f in fonts.Values) f.Dispose();
            alignLeft.Dispose(); alignRight.Dispose(); alignCenter.Dispose();
        };
    }

    void Poll() {
        if (stopping || paused) return;
        if (hwTickCount++ % 2 == 0) hw.Tick();
        var now = DateTime.UtcNow;
        if (now >= quickDue || now >= fullDue) {
            RefreshStats(now >= fullDue);
        } else if (!busy && TryConsumeExpiredRefresh(Now())) {
            RefreshStats(true);
        }
        NoticeTick();
        if (paintedMinute != now.Minute) {
            paintedMinute = now.Minute;
        }
        Invalidate();
    }

    void OnUi(Action a) {
        if (!stopping && IsHandleCreated) try { BeginInvoke(a); } catch (InvalidOperationException) { }
    }

    void RefreshStats(bool full) {
        if (stopping || busy) return;
        busy = true;
        var now = DateTime.UtcNow;
        quickDue = now.AddMinutes(1);
        if (full) fullDue = now.AddMinutes(5);
        Invalidate();
        ledger.Read(full, delegate(Packet p) {
            OnUi(delegate {
                if (p.name == "agy") agy = p;
                else if (p.name == "codex") codex = p;
                else if (p.name == "worker") worker = p;
                Invalidate(AIRegion());
            });
        }, delegate(bool ok) {
            OnUi(delegate { busy = false; error = !ok; activeRefreshAction = -1; Invalidate(); });
        });
    }

    Rectangle AIRegion() {
        var L = CurrentLayout();
        int h = (int)Math.Ceiling(L.HwTitleY * (L.Scale > 0 ? L.Scale : 1f));
        return new Rectangle(0, 0, ClientSize.Width, Math.Min(ClientSize.Height, Math.Max(1, h)));
    }

    void ActionAt(int i) {
        switch (i) {
            case 0: try { Process.Start(new ProcessStartInfo(Ledger.Home) { UseShellExecute = true }); } catch { } break;
            case 1: TopMost = !TopMost; SyncTrayMenu(); Invalidate(); break;
            case 2: HideToTray(); break;
            case 3: Close(); break;
            case 4: RefreshStats(true); break;
            case 5: NoticeMenu(); break;
            case 6: case 7: case 8: case 9: rangeIndex = i - 6; modelPage = 0; Invalidate(); break;
            case PrevAction: modelPage = Math.Max(0, modelPage - 1); Invalidate(); break;
            case NextAction: modelPage = Math.Min(Pages() - 1, modelPage + 1); Invalidate(); break;
            case ReturnAction: SetSource(-1); break;
            case 10: ShowQuotas(); break;
            case CodexAction: SetSource(0); break;
            case AntigravityAction: SetSource(1); break;
            case RefreshUsageAction: activeRefreshAction = RefreshUsageAction; RefreshStats(false); break;
            case RefreshQuotaAction: activeRefreshAction = RefreshQuotaAction; RefreshStats(true); break;
            case RefreshGoogleAction: activeRefreshAction = RefreshGoogleAction; RefreshStats(false); break;
            case RefreshHwAction: hw.Tick(); activeRefreshAction = RefreshHwAction; RefreshStats(false); Invalidate(); break;
        }
    }

    Point ToLogicalPoint(Point p, BoardLayout L) {
        int sy = Math.Max(0, Math.Min(L.ScrollMax, scrollY));
        float s = L.Scale > 0 ? L.Scale : 1f;
        return new Point((int)(p.X / s), (int)(p.Y / s) + sy);
    }

    int Hit(Point p) {
        var L = CurrentLayout();
        Point cp = ToLogicalPoint(p, L);

        for (int i = 0; i < 4; i++) if (L.HeaderBtns[i].Contains(cp)) return i;
        if (L.NoticeRect.Contains(cp)) return 5;
        for (int i = 0; i < 4; i++) if (L.DateBtns[i].Contains(cp)) return 6 + i;
        if (L.UsageRefreshBtn.Contains(cp)) return RefreshUsageAction;
        if (L.HwRefreshBtn.Contains(cp)) return RefreshHwAction;

        if (activeSource >= 0) {
            if (L.ReturnBtn.Contains(cp)) return ReturnAction;
            if (L.CodexTab.Contains(cp)) return CodexAction;
            if (L.AgTab.Contains(cp)) return AntigravityAction;
            if (L.PrevBtn.Contains(cp) && modelPage > 0) return PrevAction;
            if (L.NextBtn.Contains(cp) && modelPage + 1 < Pages()) return NextAction;
            return -1;
        }

        if (L.ChannelRows[0].Contains(cp)) return CodexAction;
        if (L.ChannelRows[1].Contains(cp)) return AntigravityAction;
        if (L.QuotaRefreshBtn.Contains(cp)) return RefreshQuotaAction;
        if (L.GoogleRefreshBtn.Contains(cp)) return RefreshGoogleAction;
        return -1;
    }

    int HitQuotaRow(Point p) {
        if (activeSource >= 0) return -1;
        var L = CurrentLayout();
        Point cp = ToLogicalPoint(p, L);
        if (L.QuotaRows[0].Contains(cp)) return 0;
        if (L.QuotaRows[1].Contains(cp)) return 1;
        if (L.GoogleRows[2].Contains(cp)) return 2;
        return -1;
    }

    int[] FocusOrder() {
        if (activeSource >= 0) {
            return Pages() > 1
                ? new int[] { 0, 1, 2, 3, 5, 6, 7, 8, 9, CodexAction, AntigravityAction, RefreshUsageAction, ReturnAction, PrevAction, NextAction, RefreshHwAction }
                : new int[] { 0, 1, 2, 3, 5, 6, 7, 8, 9, CodexAction, AntigravityAction, RefreshUsageAction, ReturnAction, RefreshHwAction };
        }
        return new int[] { 0, 1, 2, 3, 5, RefreshUsageAction, 6, 7, 8, 9, CodexAction, AntigravityAction, RefreshQuotaAction, 20, 21, RefreshGoogleAction, RefreshHwAction };
    }

    Rectangle FocusRect(int action, BoardLayout L) {
        if (action >= 0 && action <= 3) return L.HeaderBtns[action];
        if (action == 4) return L.RefreshBtn;
        if (action == 5) return L.NoticeRect;
        if (action >= 6 && action <= 9) return L.DateBtns[action - 6];
        if (action == 10) return L.ResetDetailBtn;
        if (action == CodexAction) return activeSource >= 0 ? L.CodexTab : L.ChannelRows[0];
        if (action == AntigravityAction) return activeSource >= 0 ? L.AgTab : L.ChannelRows[1];
        if (action == ReturnAction) return L.ReturnBtn;
        if (action == PrevAction) return L.PrevBtn;
        if (action == NextAction) return L.NextBtn;
        if (action == RefreshUsageAction) return L.UsageRefreshBtn;
        if (action == RefreshQuotaAction) return activeSource < 0 ? L.QuotaRefreshBtn : Rectangle.Empty;
        if (action == RefreshGoogleAction) return activeSource < 0 ? L.GoogleRefreshBtn : Rectangle.Empty;
        if (action == RefreshHwAction) return L.HwRefreshBtn;
        if (action == 20) return L.QuotaRows[0];
        if (action == 21) return L.QuotaRows[1];
        return Rectangle.Empty;
    }

    void EnsureVisible(Rectangle r, BoardLayout L) {
        if (L.ScrollMax <= 0 || r.IsEmpty) return;
        if (r.Top < scrollY + 12) scrollY = Math.Max(0, r.Top - 16);
        else if (r.Bottom > scrollY + L.Height - 12) scrollY = Math.Min(L.ScrollMax, r.Bottom - L.Height + 16);
    }

    protected override void OnMouseDown(MouseEventArgs e) {
        base.OnMouseDown(e);
        var L = CurrentLayout();
        float ly = e.Y / (L.Scale > 0 ? L.Scale : 1f) + scrollY;
        if (e.Button == MouseButtons.Left && Hit(e.Location) < 0 && ly < L.HeaderH) {
            if (e.Clicks > 1) { Bounds = Position(); return; }
            ReleaseCapture(); SendMessage(Handle, 0xA1, new IntPtr(2), IntPtr.Zero);
        }
    }

    protected override void OnMouseClick(MouseEventArgs e) {
        if (e.Button == MouseButtons.Left) {
            focusedAction = -1;
            ActionAt(Hit(e.Location));
        }
        base.OnMouseClick(e);
    }

    protected override void OnMouseWheel(MouseEventArgs e) {
        var L = CurrentLayout();
        if (L.ScrollMax > 0) {
            int next = Math.Max(0, Math.Min(L.ScrollMax, scrollY - e.Delta / 2));
            if (next != scrollY) {
                scrollY = next;
                Invalidate();
            }
        }
        base.OnMouseWheel(e);
    }

    protected override bool ProcessDialogKey(Keys keyData) {
        if ((keyData & Keys.KeyCode) == Keys.Tab) {
            CycleFocus((keyData & Keys.Shift) != 0 ? -1 : 1);
            return true;
        }
        return base.ProcessDialogKey(keyData);
    }

    void CycleFocus(int dir) {
        var order = FocusOrder();
        int idx = Array.IndexOf(order, focusedAction);
        idx = idx < 0 ? (dir > 0 ? 0 : order.Length - 1) : (idx + dir + order.Length) % order.Length;
        focusedAction = order[idx];
        var L = CurrentLayout();
        EnsureVisible(FocusRect(focusedAction, L), L);
        Invalidate();
    }

    protected override void OnKeyDown(KeyEventArgs e) {
        var L = CurrentLayout();
        if (e.KeyCode == Keys.F5) RefreshStats(true);
        else if (e.KeyCode == Keys.Escape) {
            if (activeSource >= 0) SetSource(-1);
            else if (focusedAction >= 0) { focusedAction = -1; Invalidate(); }
        }
        else if (e.Control && e.KeyCode == Keys.T) ActionAt(1);
        else if (e.Control && e.KeyCode == Keys.Home) Bounds = Position();
        else if (e.KeyCode == Keys.Tab) { CycleFocus(e.Shift ? -1 : 1); e.Handled = true; }
        else if ((e.KeyCode == Keys.Enter || e.KeyCode == Keys.Space) && focusedAction >= 0) {
            if (focusedAction == 20 || focusedAction == 21) ShowQuotas();
            else ActionAt(focusedAction);
            e.Handled = true;
        } else if (L.ScrollMax > 0) {
            int delta = e.KeyCode == Keys.Down ? 64 : e.KeyCode == Keys.Up ? -64 :
                        e.KeyCode == Keys.PageDown ? L.Height / 2 : e.KeyCode == Keys.PageUp ? -L.Height / 2 : 0;
            if (delta != 0) {
                scrollY = Math.Max(0, Math.Min(L.ScrollMax, scrollY + delta));
                Invalidate();
            }
        }
        base.OnKeyDown(e);
    }

    void SetHover(int i, int qRow) {
        if (hover == i && hoverQuotaRow == qRow) return;
        hover = i;
        hoverQuotaRow = qRow;
        Cursor = i < 0 ? Cursors.Default : Cursors.Hand;
        Invalidate();
    }

    protected override void OnMouseMove(MouseEventArgs e) {
        SetHover(Hit(e.Location), HitQuotaRow(e.Location));
        base.OnMouseMove(e);
    }

    protected override void OnMouseLeave(EventArgs e) {
        SetHover(-1, -1);
        base.OnMouseLeave(e);
    }

    protected override void OnPaintBackground(PaintEventArgs e) { }

    protected override void OnPaint(PaintEventArgs e) {
        if (stopping || ClientSize.Width == 0 || ClientSize.Height == 0) return;
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;
        var L = CurrentLayout();
        Rectangle hwClient = L.ToClientRect(L.HardwareSection, 0);
        bool hardwareOnly = scrollY == 0 && activeSource < 0 &&
            e.ClipRectangle.Width > 0 && e.ClipRectangle.Height > 0 &&
            e.ClipRectangle.Top >= hwClient.Top &&
            e.ClipRectangle.Bottom <= hwClient.Bottom;
        PaintBoard(g, hardwareOnly);
    }
}

