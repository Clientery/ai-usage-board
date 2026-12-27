using System;
using System.Drawing;
using System.Windows.Forms;

internal sealed partial class PanelWindow {
    static void Check(bool ok, string name) {
        if (!ok) throw new InvalidOperationException(name);
    }

    static Point Center(BoardLayout L, Rectangle r, int scrollOffset) {
        Rectangle cr = L.ToClientRect(r, scrollOffset);
        return new Point(cr.X + cr.Width / 2, cr.Y + cr.Height / 2);
    }

    static Packet Sample() {
        long now = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        var p = new Packet {
            name = "codex", state = "ok", available = true, at = now, ranges = new Used[4],
            limits = new Quotas {
                five = new Limit { pct = 41, reset = now + 15240000, at = now },
                week = new Limit { pct = 75, reset = now + 189000000, at = now }
            },
            mainWeb = new WebMeter {
                at = now - 300000,
                five = new Limit { pct = 100, reset = now + 5000000, at = now },
                week = new Limit { pct = 80, reset = now + 77700000, at = now }
            },
            smallWeb = new WebMeter {
                at = now - 600000,
                five = new Limit { pct = 0, reset = now + 9000000, at = now },
                week = new Limit { pct = 50, reset = now + 88800000, at = now }
            },
            flow = new FlowInfo { credits = 1050, reset = now + 1060000000, at = now }
        };
        for (int k = 0; k < 4; k++) {
            var c = new[] {
                new Channel { model = "gpt-6.3-astra", input = 90, cached = 81, output = 20, total = 110 },
                new Channel { model = "unattributed", input = 10, cached = 0, output = 1, total = 11 }
            };
            var a = new Channel[k == 3 ? 9 : 2];
            for (int i = 0; i < a.Length; i++) a[i] = new Channel { model = "gemini-" + (i + 1), input = 10, output = 5, cached = 2, total = 15 };
            var spare = new Channel { total = 2000 };
            p.ranges[k] = new Used { rows = new[] { TotalOf(c), TotalOf(a), spare, null }, codexModels = c, models = a, total = 2121 + 15 * a.Length };
        }
        return p;
    }

    static Packet SampleAgy() {
        long now = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        return new Packet {
            name = "agy", state = "ok", available = true, at = now,
            balance = new Quota {
                at = now,
                gemini5 = new Limit { pct = 98.9, reset = null, at = now },
                geminiWeek = new Limit { pct = 47.3, reset = now + 158000000, at = now },
                claude5 = new Limit { pct = 0, reset = now + 3000000, at = now },
                claudeWeek = new Limit { pct = 100, reset = now + 5000000, at = now }
            }
        };
    }

    void PaintInto(Bitmap bmp, Rectangle clip) {
        using (var canvas = Graphics.FromImage(bmp)) {
            OnPaint(new PaintEventArgs(canvas, clip));
        }
    }

    public void VerifyChannels(Action<string, Bitmap> snapshot) {
        using (var bitmap = new Bitmap(ClientSize.Width, ClientSize.Height)) {
            var fullClip = new Rectangle(0, 0, ClientSize.Width, ClientSize.Height);
            for (int k = 0; k < 4; k++) {
                var L = CurrentLayout();
                ActionAt(Hit(Center(L, L.DateBtns[k], scrollY)));
                var u = Selected();
                Check(u != null && rangeIndex == k && activeSource == -1, "选择日期");
                var sum = DisplayTotal(u);
                Check(sum.total == u.rows[0].total + u.rows[1].total &&
                      sum.cached == u.rows[0].cached + u.rows[1].cached &&
                      sum.input == u.rows[0].input + u.rows[1].input, "仅汇总两个渠道并按输入加权");

                PaintInto(bitmap, fullClip);
                PaintInto(bitmap, L.ToClientRect(L.HardwareSection, 0));
                if (snapshot != null && k == 0) snapshot("channels", bitmap);

                // Reset detail button removed, table header miss, title drag miss, external actions hit
                Check(L.ResetDetailBtn.IsEmpty, "查看重置时间按钮已移除");
                Check(Hit(new Point(L.TableLeft + 30, L.TableHeaderY)) < 0, "表头不可点击");
                Check(Hit(new Point(440, 38)) < 0, "标题栏拖拽区不命中控件");
                Check(Hit(Center(L, L.HeaderBtns[0], scrollY)) == 0, "完整看板命中");
                Check(Hit(Center(L, L.HeaderBtns[1], scrollY)) == 1, "置顶命中");
                Check(Hit(Center(L, L.HeaderBtns[2], scrollY)) == 2, "最小化命中");
                Check(Hit(Center(L, L.HeaderBtns[3], scrollY)) == 3, "关闭命中");
                Check(Hit(Center(L, L.UsageRefreshBtn, scrollY)) == RefreshUsageAction, "用量刷新按钮命中");
                Check(Hit(Center(L, L.QuotaRefreshBtn, scrollY)) == RefreshQuotaAction, "余量刷新按钮命中");
                Check(Hit(Center(L, L.GoogleRefreshBtn, scrollY)) == RefreshGoogleAction, "Google刷新按钮命中");
                Check(Hit(Center(L, L.HwRefreshBtn, scrollY)) == RefreshHwAction, "硬件刷新按钮命中");
                Check(L.RefreshBtn.IsEmpty, "底部全局刷新按钮已移除");
                Check(Hit(Center(L, L.NoticeRect, scrollY)) == 5, "公告命中");

                for (int src = 0; src < 2; src++) {
                    L = CurrentLayout();
                    ActionAt(Hit(Center(L, L.ChannelRows[src], scrollY)));
                    Check(activeSource == src && DisplayTotal(u) == u.rows[src], "点击渠道");
                    var data = ModelsFor(u, src);
                    Check(data == (src == 0 ? u.codexModels : u.models) && Reconciles(DisplayTotal(u), data), "只显示当前渠道模型并核对合计");
                    PaintInto(bitmap, fullClip);

                    var Lm = CurrentLayout();
                    Check(Hit(new Point(Lm.ModelCardRect.X + 260, Lm.CodexTab.Bottom + 120)) == -1, "点击明细正文保持当前页");
                    if (snapshot != null && (k == 0 || k == 3 && src == 1)) snapshot("detail-" + k + "-" + src, bitmap);
                    if (Pages() > 1) {
                        ActionAt(Hit(Center(Lm, Lm.NextBtn, scrollY)));
                        Check(modelPage == 1, "下一页");
                        PaintInto(bitmap, fullClip);
                        ActionAt(Hit(Center(Lm, Lm.PrevBtn, scrollY)));
                        Check(modelPage == 0, "上一页");
                    }
                    ActionAt(Hit(Center(Lm, src == 0 ? Lm.AgTab : Lm.CodexTab, scrollY)));
                    Check(activeSource == 1 - src && modelPage == 0, "切换渠道");
                    ActionAt(Hit(Center(Lm, Lm.DateBtns[(k + 1) % 4], scrollY)));
                    Check(rangeIndex == (k + 1) % 4 && activeSource == 1 - src, "切换日期保留渠道");
                    ActionAt(Hit(Center(Lm, Lm.DateBtns[k], scrollY)));
                    if (src == 0) ActionAt(Hit(Center(Lm, Lm.ReturnBtn, scrollY)));
                    else OnKeyDown(new KeyEventArgs(Keys.Escape));
                    Check(activeSource == -1 && rangeIndex == k, "返回概览保留日期");
                }
            }

            // Weighted hit rate & single-channel degradation & offline
            codex = Sample();
            agy = SampleAgy();
            rangeIndex = 0;
            Check(Ratio(DisplayTotal(Selected()).cached.Value, DisplayTotal(Selected()).input) == Ratio(85, 120), "加权命中率");

            // Pool isolation & ResetText boundaries
            Limit c5, cW, a5, aW;
            BalanceData(0, out c5, out cW);
            Check(c5 == codex.limits.five && cW == codex.limits.week, "Codex 配额池");
            BalanceData(1, out a5, out aW);
            Check(a5 == agy.balance.gemini5 && aW == agy.balance.geminiWeek, "AG 仅用 Gemini 配额池");

            var refBJ = new DateTime(2026, 12, 31, 15, 51, 0);
            long refMs = new DateTimeOffset(refBJ, TimeSpan.FromHours(8)).ToUnixTimeMilliseconds();
            Check(ResetText(new Limit { pct = 0, reset = refMs + 15240000, at = refMs }, refBJ) == "20:05", "当日时刻");
            Check(ResetText(new Limit { pct = 100, reset = refMs + 86400000, at = refMs }, refBJ) == "明天 15:51", "跨日明天");
            Check(ResetText(new Limit { pct = 100, reset = refMs + 172800000, at = refMs }, refBJ) == "01/02 15:51", "跨年日期");
            Check(ResetText(new Limit { pct = 0, reset = null, at = refMs }, refBJ) == "待同步", "缺失重置时间");
            Check(ResetText(null, refBJ) == "待同步", "空配额对象");
            Check(ResetText(new Limit { pct = 50, reset = refMs, at = refMs }, refBJ) == "更新中", "到达重置时刻");
            Check(ResetText(new Limit { pct = 30, reset = refMs - 5000, at = refMs }, refBJ) == "更新中", "已过期重置");

            // Per-column CellResetLabel formatting
            Check(CellResetLabel(new Limit { pct = 0, reset = refMs + 15240000, at = refMs }, refBJ) == "重置 20:05", "列重置标签当日时刻");
            Check(CellResetLabel(new Limit { pct = 100, reset = refMs + 86400000, at = refMs }, refBJ) == "重置 明天 15:51", "列重置标签跨日明天");
            Check(CellResetLabel(new Limit { pct = 100, reset = refMs + 172800000, at = refMs }, refBJ) == "重置 01/02 15:51", "列重置标签跨年日期");
            Check(CellResetLabel(new Limit { pct = 50, reset = refMs, at = refMs }, refBJ) == "更新中", "列重置标签更新中");
            Check(CellResetLabel(new Limit { pct = 0, reset = null, at = refMs }, refBJ) == "待同步", "列重置标签缺失时间");
            Check(CellResetLabel(null, refBJ) == "待同步", "列重置标签空对象");

            // Zero, 100%, expired, missing Google accounts (no cross-wiring)
            codex.limits.five.pct = 0;
            codex.limits.week.pct = 100;
            codex.smallWeb = null;
            long exp1 = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() - 60000;
            agy.balance.gemini5.reset = exp1;
            Check(AnyQuotaExpired(Now()), "检测到过期配额");
            triggeredExpiredResets.Clear();
            Check(TryConsumeExpiredRefresh(Now()), "过期配额首次触发立即刷新");
            Check(!TryConsumeExpiredRefresh(Now()), "同一过期时间戳不重复风暴刷新");
            agy.balance.gemini5.reset = exp1 + 15000;
            Check(TryConsumeExpiredRefresh(Now()), "新过期时间戳触发一次刷新");
            Check(!TryConsumeExpiredRefresh(Now()), "新过期时间戳二次不重复触发");
            PaintInto(bitmap, fullClip);

            codex.ranges[0].rows[1] = null;
            codex.ranges[0].models = null;
            Check(DisplayTotal(Selected()).total == 121, "单渠道降级");
            SetSource(1);
            PaintInto(bitmap, fullClip);
            codex = null;
            agy = null;
            PaintInto(bitmap, fullClip);
            SetSource(-1);
            PaintInto(bitmap, fullClip);
        }

        // Multi-width layout, scaling, reflow, scroll & hit mapping across 1440/1280/1080/960/760/580
        int[] widths = { 1440, 1280, 1080, 960, 760, 580 };
        for (int wi = 0; wi < widths.Length; wi++) {
            int w = widths[wi];
            int h = w >= 1080 ? 1256 : 820;
            codex = Sample();
            agy = SampleAgy();
            long nowMs = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
            codex.limits.five.reset = nowMs + 172800000L; // cross-day/cross-year long reset
            agy.balance.gemini5.reset = nowMs + 86400000L; // tomorrow long reset
            codex.ranges[0].rows[0].total = 1234567890L; // 10-digit total stress test
            codex.ranges[0].rows[1].total = 234567890L;
            activeSource = -1;
            scrollY = 0;
            Bounds = new Rectangle(-29000, -29000, w, h);
            var Lw = CurrentLayout();
            Check(w >= 1020 ? !Lw.Narrow : Lw.Narrow, "宽度分段正确-" + w);
            Check(Lw.FooterH == 0, "已移除底部状态栏-" + w);
            if (Lw.Narrow) {
                Check(Lw.QuotaCard.X == Lw.GoogleCard.X && Lw.GoogleCard.Y > Lw.QuotaCard.Bottom, "窄屏余量卡单列堆叠-" + w);
                Check(Lw.HwCards[0].Y == Lw.HwCards[1].Y && Lw.HwCards[2].Y > Lw.HwCards[0].Bottom, "窄屏性能卡两列布局-" + w);
            }
            using (var wb = new Bitmap(ClientSize.Width, ClientSize.Height)) {
                var wClip = new Rectangle(0, 0, ClientSize.Width, ClientSize.Height);
                PaintInto(wb, wClip);
                Check(Hit(Center(Lw, Lw.HeaderBtns[0], 0)) == 0, "完整看板命中-" + w);
                Check(Hit(Center(Lw, Lw.NoticeRect, 0)) == 5, "公告命中-" + w);
                Check(Hit(Center(Lw, Lw.DateBtns[2], 0)) == 8, "日期按钮命中-" + w);
                Check(Hit(Center(Lw, Lw.ChannelRows[0], 0)) == CodexAction, "渠道行命中-" + w);

                scrollY = Lw.ScrollMax;
                PaintInto(wb, wClip);
                Check(Hit(Center(Lw, Lw.HwRefreshBtn, scrollY)) == RefreshHwAction, "滚动后硬件刷新命中一致-" + w);
                Check(Lw.RefreshBtn.IsEmpty, "底部全局刷新按钮已移除-" + w);
                Check(Lw.ResetDetailBtn.IsEmpty, "查看重置时间按钮已移除-" + w);
                Rectangle[] rbtns = { Lw.UsageRefreshBtn, Lw.QuotaRefreshBtn, Lw.GoogleRefreshBtn, Lw.HwRefreshBtn };
                for (int bi = 0; bi < rbtns.Length; bi++) {
                    Check(rbtns[bi].Width >= 26 && rbtns[bi].Height >= 26 && rbtns[bi].Right <= Lw.Width, "独立刷新按钮尺寸与边界有效-" + w + "-" + bi);
                    for (int bj = bi + 1; bj < rbtns.Length; bj++) {
                        Check(!rbtns[bi].IntersectsWith(rbtns[bj]), "独立刷新按钮互不重叠-" + w + "-" + bi + "-" + bj);
                    }
                }

                if (w == 760 || w == 580) {
                    scrollY = 0;
                    SetSource(0);
                    var Lwm = CurrentLayout();
                    PaintInto(wb, wClip);
                    Check(Hit(Center(Lwm, Lwm.ReturnBtn, 0)) == ReturnAction, "窄屏明细返回按钮命中-" + w);
                    SetSource(-1);
                }
            }
        }

        // Keyboard focus regression on narrow 760x820
        Bounds = new Rectangle(-29000, -29000, 760, 820);
        scrollY = 0;
        OnKeyDown(new KeyEventArgs(Keys.Tab));
        Check(focusedAction == 0, "Tab 聚焦首个控件");
        OnKeyDown(new KeyEventArgs(Keys.Escape));
        Check(focusedAction == -1, "Escape 清除焦点");

        // Off-screen tray & hide/restore state regression (no real NotifyIcon or visible window)
        Check(!ShowInTaskbar, "主窗无任务栏图标");
        Check(tray == null, "离屏测试不创建真实托盘图标");
        using (var ic = BuildTrayIcon()) {
            Check(ic != null && ic.Width == 32 && ic.Height == 32, "生成 32x32 品牌托盘图标");
        }
        trayMenu = BuildTrayMenu();
        Check(trayMenu.Items.Count == 6, "托盘右键菜单包含 6 项");
        Check(trayMenu.Items[1].Text == "回到默认位置", "托盘菜单包含回到默认位置");
        SyncTrayMenu();
        Check(trayToggleItem.Text == "隐藏到托盘", "可见时菜单显示隐藏到托盘");
        Check(trayTopMostItem.Checked == TopMost, "托盘置顶勾选与主窗一致");

        // Minimize button hides to tray cleanly without Minimized window state
        quickDue = DateTime.UtcNow.AddMinutes(1);
        ActionAt(2);
        Check(hiddenToTray && paused && !timer.Enabled, "最小化隐藏到托盘并暂停轮询");
        Check(!ShowInTaskbar && WindowState != FormWindowState.Minimized, "隐藏到托盘不残留任务栏或左下角最小化栏");
        Check(trayToggleItem.Text == "显示监控窗", "隐藏后菜单切换为显示监控窗");

        // Restore from tray (double-click / menu)
        RestoreFromTray(false);
        Check(!hiddenToTray && !paused && !ShowInTaskbar, "托盘恢复显示并解除暂停");
        Check(quickDue == DateTime.MinValue, "托盘恢复触发刷新计时重置");
        Check(trayToggleItem.Text == "隐藏到托盘", "恢复后菜单切回隐藏到托盘");

        // Single-instance wake-up (0x8051 / --dock) while hidden
        HideToTray();
        quickDue = DateTime.UtcNow.AddMinutes(1);
        RestoreFromTray(true);
        Check(!hiddenToTray && !paused && !ShowInTaskbar && quickDue == DateTime.MinValue, "隐藏状态下唤醒恢复并重置刷新");

        // TopMost toggle stays in sync between panel button and tray menu
        bool prevTop = TopMost;
        ActionAt(1);
        Check(TopMost == !prevTop && trayTopMostItem.Checked == TopMost, "面板与托盘置顶状态同步");
        ActionAt(1);
        Check(TopMost == prevTop && trayTopMostItem.Checked == TopMost, "恢复原置顶状态");

        DisposeTray();
        Check(tray == null && trayMenu == null && trayIcon == null, "托盘资源完整释放");

        // Rename & dark large-font quota dialog regression
        Check(WindowTitle == "用量看板" && Text == "用量看板", "窗口标题改名为用量看板");
        codex = Sample();
        agy = SampleAgy();
        error = false;
        using (var dlg = BuildQuotasDialog()) {
            Check(dlg != null, "重置时间弹窗非空");
            Check(!dlg.ShowInTaskbar, "重置时间弹窗无任务栏图标");
            Check(dlg.BackColor == Col("12161E"), "重置时间弹窗深色背景");
            bool foundBody = false;
            foreach (Control ctrl in dlg.Controls) {
                var panelCtrl = ctrl as Panel;
                if (panelCtrl == null) continue;
                foreach (Control child in panelCtrl.Controls) {
                    if (child is Label && child.Font != null &&
                        child.Font.Name == "Microsoft YaHei UI" &&
                        child.Font.Unit == GraphicsUnit.Pixel &&
                        child.Font.Size >= 16f &&
                        !string.IsNullOrEmpty(child.Text)) {
                        foundBody = true;
                    }
                }
            }
            Check(foundBody, "重置时间弹窗含 Microsoft YaHei UI 大字号正文控件");
        }
        error = true;
        using (var dlgErr = BuildQuotasDialog()) {
            bool hasRetry = false;
            foreach (Control ctrl in dlgErr.Controls) {
                var btn = ctrl as Button;
                if (btn != null && btn.DialogResult == DialogResult.Retry) hasRetry = true;
            }
            Check(hasRetry, "采集异常时重置时间弹窗包含重试按钮");
        }
        error = false;

        // Per-section countdown formatting & model-page hit isolation
        DateTime baseUtc = new DateTime(2026, 12, 27, 10, 0, 0, DateTimeKind.Utc);
        string cd225 = FormatCountdown(baseUtc.AddSeconds(225), baseUtc, false);
        Check(cd225 == "225秒后" && !cd225.Contains("分"), "倒计时纯秒格式225秒");
        Check(FormatCountdown(baseUtc.AddSeconds(12), baseUtc, false) == "12秒后", "倒计时秒格式");
        Check(FormatCountdown(baseUtc, baseUtc, false) == "刷新中", "倒计时到期显示刷新中");
        Check(FormatCountdown(baseUtc.AddSeconds(30), baseUtc, true) == "刷新中", "忙碌状态显示刷新中");
        Check(FormatCountdown(DateTime.MinValue, baseUtc, false) == "刷新中", "未初始化时间显示刷新中");

        DateTime baseBJ = new DateTime(2026, 12, 27, 18, 0, 0);
        long baseBJMs = new DateTimeOffset(baseBJ, TimeSpan.FromHours(8)).ToUnixTimeMilliseconds();
        Check(FormatSyncCountdown(0, baseBJ) == "等待同步", "无同步时间戳显示等待同步");
        Check(FormatSyncCountdown(baseBJMs - 900000L, baseBJ) == "17:45 · 待同步", "超过15分钟显示待同步");
        string sc840 = FormatSyncCountdown(baseBJMs - 60000L, baseBJ);
        Check(sc840.EndsWith("· 约840秒后") && !sc840.Contains("分"), "同步倒计时纯秒格式840秒");
        Check(FormatSyncCountdown(baseBJMs - 870000L, baseBJ) == "17:45 · 约30秒后", "同步倒计时秒格式");

        SetSource(0);
        var Lmod = CurrentLayout();
        Check(Hit(Center(Lmod, Lmod.UsageRefreshBtn, 0)) == RefreshUsageAction, "二级模型页用量刷新命中");
        Check(Hit(Center(Lmod, Lmod.HwRefreshBtn, 0)) == RefreshHwAction, "二级模型页硬件刷新命中");
        SetSource(-1);

        // Multi-screen edge snapping regression
        Rectangle[] snapScreens = {
            new Rectangle(-1080, 0, 1080, 1872),
            new Rectangle(0, 0, 2560, 1400)
        };
        var sTopLeft = SnapRect(new Rectangle(-1065, 14, 580, 820), snapScreens, SnapThreshold);
        Check(sTopLeft == new Rectangle(-1080, 0, 580, 820), "负坐标竖屏左上吸附并保持宽高");
        var sBottom = SnapRect(new Rectangle(-1070, 1040, 580, 820), snapScreens, SnapThreshold);
        Check(sBottom == new Rectangle(-1080, 1052, 580, 820), "负坐标竖屏底边吸附并保持宽高");
        var sPrimaryTR = SnapRect(new Rectangle(1700, 18, 845, 760), snapScreens, SnapThreshold);
        Check(sPrimaryTR == new Rectangle(1715, 0, 845, 760), "主屏右上吸附并保持宽高");
        var sNoSnap = new Rectangle(300, 200, 760, 820);
        Check(SnapRect(sNoSnap, snapScreens, SnapThreshold) == sNoSnap, "超出阈值不吸附");
        Check(SnapRect(sNoSnap, null, SnapThreshold) == sNoSnap, "空屏幕列表不吸附");
        Check(SnapRect(sNoSnap, snapScreens, 0) == sNoSnap, "零阈值不吸附");

        // Per-section independent health lamp isolation & FooterH == 0
        codex = Sample();
        agy = SampleAgy();
        worker = null;
        error = false;
        busy = false;
        activeRefreshAction = -1;
        hw.live = true;
        DateTime healthNowBJ = Now();
        Check(UsageHealth() == SectionHealth.Ok, "健康基线 UsageHealth 为 Ok");
        Check(QuotaHealth() == SectionHealth.Ok, "健康基线 QuotaHealth 为 Ok");
        Check(GoogleHealth(healthNowBJ) == SectionHealth.Ok, "健康基线 GoogleHealth 为 Ok");
        Check(HwHealth() == SectionHealth.Ok, "worker 为空不误报 HwHealth");

        agy = null;
        Check(UsageHealth() == SectionHealth.Ok, "agy 缺失不影响 UsageHealth");
        Check(QuotaHealth() == SectionHealth.Fail, "agy 缺失仅 QuotaHealth 为 Fail");
        Check(GoogleHealth(healthNowBJ) == SectionHealth.Ok, "agy 缺失不影响 GoogleHealth");
        Check(HwHealth() == SectionHealth.Ok, "agy 缺失不影响 HwHealth");

        agy = SampleAgy();
        hw.live = false;
        Check(UsageHealth() == SectionHealth.Ok && QuotaHealth() == SectionHealth.Ok && GoogleHealth(healthNowBJ) == SectionHealth.Ok, "硬件离线不影响其他三区");
        Check(HwHealth() == SectionHealth.Fail, "硬件离线 HwHealth 为 Fail");
        hw.live = true;

        long staleMs = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() - 25L * 60L * 1000L;
        codex.mainWeb.at = staleMs;
        codex.smallWeb.at = staleMs;
        codex.flow.at = staleMs;
        Check(GoogleHealth(healthNowBJ) == SectionHealth.Warn, "Google 超20分钟为 Warn");
        Check(UsageHealth() == SectionHealth.Ok && QuotaHealth() == SectionHealth.Ok && HwHealth() == SectionHealth.Ok, "Google 超时不波及其他三区");

        codex.state = "stale";
        Check(UsageHealth() == SectionHealth.Warn, "codex state 非 ok 时 UsageHealth 为 Warn");
        codex.state = "ok";
        agy.stale = true;
        Check(QuotaHealth() == SectionHealth.Warn, "agy stale 时 QuotaHealth 为 Warn");
        agy.stale = false;

        busy = true;
        activeRefreshAction = RefreshGoogleAction;
        Check(GoogleHealth(healthNowBJ) == SectionHealth.Busy, "Google 单独刷新中为 Busy");
        Check(UsageHealth() == SectionHealth.Ok && QuotaHealth() == SectionHealth.Ok && HwHealth() == SectionHealth.Ok, "Google 刷新不影响其他三区");
        busy = false;
        activeRefreshAction = -1;
        Check(BoardLayout.Compute(1440, 1256, false).FooterH == 0, "宽屏 FooterH 为 0");
        Check(BoardLayout.Compute(580, 820, false).FooterH == 0, "窄屏 FooterH 为 0");
    }

    public static int ChannelTests() {
        using (var w = new PanelWindow()) {
            w.Bounds = new Rectangle(-29000, -29000, 1440, 1256);
            w.codex = Sample();
            w.agy = SampleAgy();
            w.VerifyChannels(null);
        }
        Console.WriteLine("PASS channel totals / weighted hits / dates / model isolation / switch / pagination / back / quotas / narrow scroll / offline");
        return 0;
    }
}

internal static class ChannelTestRunner {
    [STAThread] public static int Main() { return PanelWindow.ChannelTests(); }
}

