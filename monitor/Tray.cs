using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Windows.Forms;

internal sealed partial class PanelWindow {
    NotifyIcon tray;
    ContextMenuStrip trayMenu;
    Font trayMenuFont;
    ToolStripMenuItem trayToggleItem;
    ToolStripMenuItem trayTopMostItem;
    Icon trayIcon;
    bool hiddenToTray;
    bool trayFailed;

    static Icon BuildTrayIcon() {
        const int size = 32;
        using (var bmp = new Bitmap(size, size, PixelFormat.Format32bppArgb)) {
            using (var ig = Graphics.FromImage(bmp)) {
                ig.SmoothingMode = SmoothingMode.AntiAlias;
                ig.Clear(Color.Transparent);

                // Dark rounded badge so mint-green mark stays crisp on light and dark taskbars
                using (var badge = Round(1.5f, 1.5f, size - 3f, size - 3f, 7f)) {
                    using (var fill = new SolidBrush(Col("0E151B"))) ig.FillPath(fill, badge);
                    using (var rim = new Pen(Col("264942"), 1.25f)) ig.DrawPath(rim, badge);
                }

                // Brand mint-green slash mark matching DrawLogo proportions (43.13 x 33.75)
                float s = 22f / 43.13f;
                float ox = 5f;
                float oy = 7.4f;
                using (var path = new GraphicsPath()) {
                    path.AddPolygon(new PointF[] {
                        new PointF(ox + 0f * s, oy + 33.75f * s),
                        new PointF(ox + 16.88f * s, oy + 0f * s),
                        new PointF(ox + 28.13f * s, oy + 0f * s),
                        new PointF(ox + 11.25f * s, oy + 33.75f * s)
                    });
                    path.AddPolygon(new PointF[] {
                        new PointF(ox + 18.75f * s, oy + 33.75f * s),
                        new PointF(ox + 30.75f * s, oy + 9.37f * s),
                        new PointF(ox + 36.38f * s, oy + 20.62f * s),
                        new PointF(ox + 30f * s, oy + 33.75f * s)
                    });
                    path.AddPolygon(new PointF[] {
                        new PointF(ox + 35.63f * s, oy + 33.75f * s),
                        new PointF(ox + 39.38f * s, oy + 26.25f * s),
                        new PointF(ox + 43.13f * s, oy + 33.75f * s)
                    });
                    using (var br = new LinearGradientBrush(
                        new PointF(ox, oy), new PointF(ox + 35f * s, oy + 34f * s),
                        Col("ACFCE1"), Col("36D6AA"))) {
                        ig.FillPath(br, path);
                    }
                }
            }

            byte[] png;
            using (var pngMs = new MemoryStream()) {
                bmp.Save(pngMs, ImageFormat.Png);
                png = pngMs.ToArray();
            }

            // Standard 22-byte ICO header wrapping 32bpp PNG (100% managed, zero HICON leak)
            using (var icoMs = new MemoryStream(22 + png.Length))
            using (var bw = new BinaryWriter(icoMs)) {
                bw.Write((ushort)0);        // reserved
                bw.Write((ushort)1);        // type = ICO
                bw.Write((ushort)1);        // image count = 1
                bw.Write((byte)size);       // width
                bw.Write((byte)size);       // height
                bw.Write((byte)0);          // palette colors
                bw.Write((byte)0);          // reserved
                bw.Write((ushort)1);        // color planes
                bw.Write((ushort)32);       // bits per pixel
                bw.Write((uint)png.Length); // image data bytes
                bw.Write((uint)22);         // offset to image data
                bw.Write(png);
                bw.Flush();
                icoMs.Position = 0;
                return new Icon(icoMs);
            }
        }
    }

    ContextMenuStrip BuildTrayMenu() {
        var menu = new ContextMenuStrip();
        if (trayMenuFont == null) trayMenuFont = new Font("Microsoft YaHei UI", 11f);
        menu.Font = trayMenuFont;

        trayToggleItem = new ToolStripMenuItem("隐藏到托盘");
        trayToggleItem.Click += delegate {
            if (hiddenToTray) RestoreFromTray(false);
            else HideToTray();
        };

        var resetPosItem = new ToolStripMenuItem("回到默认位置");
        resetPosItem.Click += delegate { RestoreFromTray(true); };

        trayTopMostItem = new ToolStripMenuItem("窗口置顶");
        trayTopMostItem.Click += delegate { ActionAt(1); };

        var refreshItem = new ToolStripMenuItem("立即刷新");
        refreshItem.Click += delegate { ActionAt(4); };

        var exitItem = new ToolStripMenuItem("退出");
        exitItem.Click += delegate { ActionAt(3); };

        menu.Items.Add(trayToggleItem);
        menu.Items.Add(resetPosItem);
        menu.Items.Add(trayTopMostItem);
        menu.Items.Add(refreshItem);
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add(exitItem);
        menu.Opening += delegate { SyncTrayMenu(); };
        return menu;
    }

    void InstallTray() {
        if (stopping || tray != null) return;
        try {
            trayFailed = false;
            trayIcon = BuildTrayIcon();
            trayMenu = BuildTrayMenu();
            SyncTrayMenu();
            tray = new NotifyIcon();
            tray.Text = WindowTitle;
            tray.Icon = trayIcon;
            tray.ContextMenuStrip = trayMenu;
            tray.MouseDoubleClick += delegate(object sender, MouseEventArgs e) {
                if (e.Button == MouseButtons.Left) RestoreFromTray(false);
            };
            tray.Visible = true;
        } catch {
            DisposeTray();
            trayFailed = true;
            ShowInTaskbar = true;
        }
    }

    void SyncTrayMenu() {
        if (trayToggleItem != null) {
            trayToggleItem.Text = hiddenToTray ? "显示监控窗" : "隐藏到托盘";
        }
        if (trayTopMostItem != null) {
            trayTopMostItem.Checked = TopMost;
        }
    }

    internal void HideToTray() {
        if (stopping) return;
        hiddenToTray = true;
        paused = true;
        timer.Stop();
        hover = -1;
        hoverQuotaRow = -1;
        if (trayFailed) {
            if (IsHandleCreated) WindowState = FormWindowState.Minimized;
        } else {
            ShowInTaskbar = false;
            if (IsHandleCreated) Hide();
        }
        SyncTrayMenu();
    }

    internal void RestoreFromTray(bool reposition) {
        if (stopping) return;
        bool wasPaused = paused;
        hiddenToTray = false;
        paused = false;
        if (!trayFailed) ShowInTaskbar = false;
        if (reposition) Bounds = Position();
        if (IsHandleCreated) {
            if (WindowState == FormWindowState.Minimized) WindowState = FormWindowState.Normal;
            if (!Visible) Show();
            Activate();
            BringToFront();
        }
        if (wasPaused) {
            quickDue = DateTime.MinValue;
            if (IsHandleCreated) {
                Poll();
                timer.Start();
            }
        }
        SyncTrayMenu();
        if (IsHandleCreated) Invalidate();
    }

    void DisposeTray() {
        if (tray != null) {
            try { tray.Visible = false; } catch { }
            try { tray.Icon = null; } catch { }
            try { tray.ContextMenuStrip = null; } catch { }
            try { tray.Dispose(); } catch { }
            tray = null;
        }
        if (trayMenu != null) {
            try { trayMenu.Dispose(); } catch { }
            trayMenu = null;
            trayToggleItem = null;
            trayTopMostItem = null;
        }
        if (trayMenuFont != null) {
            try { trayMenuFont.Dispose(); } catch { }
            trayMenuFont = null;
        }
        if (trayIcon != null) {
            try { trayIcon.Dispose(); } catch { }
            trayIcon = null;
        }
    }
}
