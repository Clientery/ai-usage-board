using System;
using System.IO;
using System.Text;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Diagnostics;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;
using System.Windows.Forms;

internal sealed partial class PanelWindow {
    Announcement notice;
    bool online, checking, offline;
    DateTime nextCheck = DateTime.MaxValue;
    long warned;
    Form toast;
    const string TrackerSite = "https://didcodexreset.com/";
    const string Source = "https://x.com/thsottiaux/status/";
    static readonly string dataDir = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "data");
    static readonly string cache = Path.Combine(dataDir, "tibo-latest.json");
    static readonly string preference = Path.Combine(dataDir, "tibo-auto.txt");

    static bool SafeFile(string f) {
        if (!Directory.Exists(dataDir) || (File.GetAttributes(dataDir) & FileAttributes.ReparsePoint) != 0) return false;
        return !File.Exists(f) || ((File.GetAttributes(f) & FileAttributes.ReparsePoint) == 0 && new FileInfo(f).Length < 8192);
    }

    static bool ValidID(Scheduled s) {
        return s != null && Regex.IsMatch(s.id ?? "", "^[0-9]{15,24}$") && s.at > 0 && s.at < 4102444800000L;
    }

    void LoadAnnouncements() {
        try {
            if (SafeFile(cache) && File.Exists(cache)) {
                var a = new JavaScriptSerializer().Deserialize<Announcement>(File.ReadAllText(cache));
                if (a != null && a.checkedAt > 0 && a.checkedAt < 4102444800000L && (a.next == null || ValidID(a.next)) &&
                   (!a.latest.HasValue || (a.latest.Value > 0 && a.latest.Value < 4102444800000L))) notice = a;
            }
            online = SafeFile(preference) && File.Exists(preference) && File.ReadAllText(preference).Trim() == "on";
        } catch { }
        if (online) nextCheck = DateTime.UtcNow;
    }

    void NoticeTick() {
        if (online && !checking && !busy && DateTime.UtcNow >= nextCheck) CheckNotice();
        var s = notice == null ? null : notice.next;
        if (!ValidID(s)) return;
        double mins = (Beijing(s.at) - Now()).TotalMinutes;
        if (mins > 0 && mins <= 60 && warned != s.at) {
            warned = s.at;
            Popup("Codex 额外重置计划 · " + s.plan, ScheduleText(s) + "，以实际到账为准");
        }
    }

    static string ScheduleText(Scheduled s) {
        return (s.limit ? "预计最晚 " : "预计 ") + ClockAt(s.at) + " 重置（北京时间）";
    }

    void CheckNotice() {
        if (checking) return;
        checking = true;
        Invalidate();
        nextCheck = DateTime.UtcNow.AddMinutes(15);
        ledger.Check(delegate(Announcement a) {
            OnUi(delegate {
                checking = false;
                offline = a == null;
                if (a != null) {
                    var p = notice;
                    notice = a;
                    try { if (SafeFile(cache)) File.WriteAllText(cache, new JavaScriptSerializer().Serialize(a), new UTF8Encoding(false)); } catch { }
                    if (ValidID(a.next) && (p == null || p.next == null || p.next.id != a.next.id || p.next.at != a.next.at)) {
                        if ((Beijing(a.next.at) - Now()).TotalMinutes <= 60) warned = a.next.at;
                        Popup("Tibo 新公告 · " + a.next.plan, ScheduleText(a.next) + "，请核实适用套餐");
                    } else if (a.latest.HasValue && p != null && a.latest > p.latest) {
                        Popup("追踪站新增全局重置记录", ClockAt(a.latest) + "，请核对个人 Codex 余量");
                    }
                }
                Invalidate();
            });
        });
    }

    void DrawAnnouncement(BoardLayout L) {
        Rectangle r = L.NoticeRect;
        var s = notice == null ? null : notice.next;
        bool active = ValidID(s) && Beijing(s.at) > Now();
        Color accent = active ? gold : blue;
        Color fill = active ? (hover == 5 ? Col("28241F") : noticeBg) : (hover == 5 ? Col("1A2433") : Col("141C28"));
        Color border = active ? noticeEdge : edge;

        BoxBorder(r.X, r.Y, r.Width, r.Height, 14, fill, border);
        if (focusedAction == 5) DrawFocusRing(r, 14);

        float cy = r.Y + r.Height / 2f;
        int lx = r.X + (L.Compact ? 14 : L.Narrow ? 18 : 24);

        // Megaphone icon + title
        DrawMegaphoneIcon(lx, cy, accent);
        float titleSize = L.Compact ? 15f : L.Narrow ? 17f : 20f;
        int titleW = (int)Math.Ceiling(MeasureW("Codex 额外重置", titleSize, true)) + 6;
        T("Codex 额外重置", lx + 30, cy, titleW, titleSize, accent, true);

        int divX = lx + 30 + titleW + (L.Compact ? 8 : 14);
        Line(divX, cy - 10, divX, cy + 10, active ? noticeDiv : dividerSoft, 1f);

        // Right action "公告与提醒 ›"
        float actSize = L.Compact ? 14f : L.Narrow ? 16f : 18f;
        int actTextW = (int)Math.Ceiling(MeasureW("公告与提醒", actSize, false)) + 6;
        int actionRight = r.Right - (L.Compact ? 14 : L.Narrow ? 18 : 30);
        T("公告与提醒", actionRight - actTextW - 18, cy, actTextW, actSize, accent, false, 1);
        DrawChevron(actionRight - 10, cy, 4.5f, accent, 1.8f);

        int mainX = divX + (L.Compact ? 10 : L.Narrow ? 14 : 22);
        int availRight = actionRight - actTextW - 28;
        string main = active ? (s.plan + " " + ScheduleText(s)) : s != null ? "公告时限已过，到账情况待核实" : "暂无已核实的下一次安排";

        if (!L.Narrow && availRight - mainX > 760) {
            int mainW = Math.Min(500, (int)Math.Ceiling(MeasureW(main, 19f, false)) + 16);
            TFit(main, mainX, cy, mainW, 19, 15, active ? noticeMain : white);
            string count = notice != null && notice.count.HasValue ? "近 30 天 " + notice.count.Value + " 次全局重置" : "全局重置次数待查";
            string state = checking ? "正在查询" : offline ? "查询失败，保留旧记录" : notice == null ? "暂无记录" : SyncClock(notice.checkedAt) + " 更新";
            string sub = "Tibo 公告  ·  " + count + "  ·  " + state;
            int subX = mainX + mainW + 14;
            if (availRight - subX > 100) {
                TFit(sub, subX, cy, availRight - subX, 17, 13, active ? noticeSub : soft);
            }
        } else {
            TFit(main, mainX, cy, Math.Max(60, availRight - mainX), L.Compact ? 14 : L.Narrow ? 16 : 18, 11, active ? noticeMain : white);
        }
    }

    void DrawMegaphoneIcon(float x, float cy, Color c) {
        using (var pen = new Pen(c, 1.8f)) {
            pen.StartCap = pen.EndCap = LineCap.Round;
            pen.LineJoin = LineJoin.Round;
            g.DrawPolygon(pen, new PointF[] {
                new PointF(x, cy - 3), new PointF(x + 4, cy - 3),
                new PointF(x + 16, cy - 8), new PointF(x + 16, cy + 6),
                new PointF(x + 4, cy + 2), new PointF(x, cy + 2)
            });
            g.DrawLines(pen, new PointF[] {
                new PointF(x + 4, cy + 2), new PointF(x + 6, cy + 8),
                new PointF(x + 9, cy + 8), new PointF(x + 7, cy + 3)
            });
            g.DrawLine(pen, x + 4, cy - 3, x + 4, cy + 2);
            g.DrawLine(pen, x + 19, cy - 3, x + 19, cy + 1);
        }
    }

    void NoticeMenu() {
        var context = new ContextMenuStrip();
        context.Font = new Font("Microsoft YaHei UI", 11f);
        var s = notice == null ? null : notice.next;
        context.Items.Add("公告来自 Did Codex Reset，非个人到账通知").Enabled = false;
        string cycle = checking ? "正在查询公开公告…" : offline ? "上次查询失败，保留旧记录" : online ? "检查周期：每 15 分钟自动检查" : "检查周期：仅本地记录";
        context.Items.Add(cycle).Enabled = false;
        string updated = notice == null ? "最近更新：暂无记录" : "最近更新：" + ClockAt(notice.checkedAt) + (notice.count.HasValue ? "（近 30 天 " + notice.count.Value + " 次全局重置）" : "");
        context.Items.Add(updated).Enabled = false;
        if (notice != null && notice.latest.HasValue) context.Items.Add("上次全局重置记录  " + ClockAt(notice.latest)).Enabled = false;
        if (ValidID(s)) context.Items.Add("查看 Tibo 原帖", null, delegate { Go(Source + s.id); });
        context.Items.Add("查看重置历史", null, delegate { Go(TrackerSite); });
        context.Items.Add(new ToolStripSeparator());
        context.Items.Add(checking ? "正在检查…" : "联网检查一次公开公告", null, delegate { CheckNotice(); }).Enabled = !checking;
        context.Items.Add(online ? "停止每 15 分钟联网检查" : "开启每 15 分钟联网检查", null, delegate {
            online = !online;
            try { if (SafeFile(preference)) File.WriteAllText(preference, online ? "on" : "off"); } catch { }
            if (online) CheckNotice();
            Invalidate();
        });
        context.Items.Add("测试桌面提醒", null, delegate { Popup("提醒测试 · Codex", ValidID(s) && Beijing(s.at) > Now() ? s.plan + "  ·  " + ScheduleText(s) : "新公告和重置前一小时会在这里提醒"); });
        context.Closed += delegate { BeginInvoke(new Action(context.Dispose)); };
        var L = CurrentLayout();
        Rectangle nr = L.ToClientRect(L.NoticeRect, scrollY);
        int mx = Math.Max(16, Math.Min(ClientSize.Width - 260, nr.Right - 240));
        int my = Math.Max(16, Math.Min(ClientSize.Height - 40, nr.Bottom));
        context.Show(this, new Point(mx, my));
    }

    static void Go(string url) { try { Process.Start(new ProcessStartInfo(url) { UseShellExecute = true }); } catch { } }

    class Bubble : Form {
        protected override bool ShowWithoutActivation { get { return true; } }
        protected override CreateParams CreateParams {
            get { var p = base.CreateParams; p.ExStyle |= 0x08000000 | 0x80; return p; }
        }
    }

    void Popup(string title, string body) {
        if (stopping || paused) return;
        if (toast != null) toast.Close();
        var b = new Bubble {
            FormBorderStyle = FormBorderStyle.None, ShowInTaskbar = false, TopMost = true, AutoScaleMode = AutoScaleMode.None,
            StartPosition = FormStartPosition.Manual, BackColor = Col("1C2430")
        };
        toast = b;
        float k = Math.Max(0.75f, Math.Min(1.25f, ClientSize.Width / 1440f));
        int bw = (int)(660 * k), bh = (int)(110 * k);
        b.Bounds = new Rectangle(Left + Math.Max(16, ClientSize.Width - bw - 36), Top + Math.Max(16, ClientSize.Height - bh - 110), bw, bh);
        var heading = new Label {
            Text = title, Font = new Font("Microsoft YaHei UI", 19 * k, FontStyle.Bold, GraphicsUnit.Pixel),
            ForeColor = gold, Bounds = new Rectangle((int)(18 * k), (int)(13 * k), (int)(620 * k), (int)(33 * k))
        };
        var detail = new Label {
            Text = body, Font = new Font("Microsoft YaHei UI", 16 * k, GraphicsUnit.Pixel),
            ForeColor = white, Bounds = new Rectangle((int)(18 * k), (int)(54 * k), (int)(624 * k), (int)(40 * k))
        };
        b.Controls.Add(heading);
        b.Controls.Add(detail);
        var t = new Timer { Interval = 15000 };
        t.Tick += delegate { b.Close(); };
        b.FormClosed += delegate { t.Dispose(); heading.Font.Dispose(); detail.Font.Dispose(); if (toast == b) toast = null; };
        b.Click += delegate { b.Close(); };
        heading.Click += delegate { b.Close(); };
        detail.Click += delegate { b.Close(); };
        b.Show();
        t.Start();
    }

    static string LimitDetail(Limit l, DateTime nowBJ) {
        if (l == null) return "暂无读数（待同步）";
        string pct = Remaining(l);
        string rt = ResetText(l, nowBJ);
        string rem = l.reset.HasValue && l.reset.Value > 0 ? Until(l.reset) : "未提供";
        return pct + "　重置 " + rt + "（剩余 " + rem + "）";
    }

    internal Form BuildQuotasDialog() {
        var nowBJ = Now();
        Limit c5, cW, a5, aW;
        BalanceData(0, out c5, out cW);
        BalanceData(1, out a5, out aW);
        var a = agy == null ? null : agy.balance;
        var f = codex == null ? null : codex.flow;
        var b = new StringBuilder();

        b.AppendLine("Codex　最近同步 " + (c5 != null && c5.at > 0 ? ClockAt(c5.at) : (codex != null ? ClockAt(codex.at) : "未提供")));
        b.AppendLine("5 小时　" + LimitDetail(c5, nowBJ));
        b.AppendLine("每周　　" + LimitDetail(cW, nowBJ));

        b.AppendLine("\nAntigravity（主面板显示 Gemini 配额）　最近同步 " + (a != null && a.at > 0 ? ClockAt(a.at) : "未提供") + (agy != null && agy.stale ? "（上次读数）" : ""));
        b.AppendLine("Gemini 5 小时　" + LimitDetail(a5, nowBJ));
        b.AppendLine("Gemini 每周　　" + LimitDetail(aW, nowBJ));
        if (a != null) {
            b.AppendLine("Claude / GPT 5 小时　" + LimitDetail(a.claude5, nowBJ));
            b.AppendLine("Claude / GPT 每周　　" + LimitDetail(a.claudeWeek, nowBJ));
        }

        if (codex != null) {
            for (int i = 0; i < 2; i++) {
                var web = i == 0 ? codex.mainWeb : codex.smallWeb;
                if (web == null) continue;
                b.AppendLine("\n" + geminiAccounts[i] + "　同步 " + ClockAt(web.at));
                b.AppendLine("当前　" + LimitDetail(web.five, nowBJ));
                b.AppendLine("每周　" + LimitDetail(web.week, nowBJ));
            }
        }

        if (f != null) {
            b.AppendLine("\nGoogle Flow　最近同步 " + ClockAt(f.at) + "，剩余 " + N(f.credits) + " 积分，重置 " + ClockAt(f.reset));
        }
        b.AppendLine("\n浏览器和看板运行时，Gemini Pro 余量约每 15 分钟同步一次。");
        b.AppendLine("时间均为北京时间；过期后自动请求更新并显示「更新中」。");
        if (error) {
            b.AppendLine("\n当前采集连接中断，可点击「重试」立即重新获取。");
        }

        var dlg = new Form {
            Text = "各渠道余量与重置",
            ShowInTaskbar = false,
            FormBorderStyle = FormBorderStyle.FixedDialog,
            MaximizeBox = false,
            MinimizeBox = false,
            StartPosition = FormStartPosition.CenterParent,
            TopMost = TopMost,
            AutoScaleMode = AutoScaleMode.None,
            BackColor = Col("12161E"),
            ForeColor = Col("E2E8F0"),
            ClientSize = new Size(700, 560)
        };

        var titleFont = new Font("Microsoft YaHei UI", 20f, FontStyle.Bold, GraphicsUnit.Pixel);
        var bodyFont = new Font("Microsoft YaHei UI", 16.5f, FontStyle.Regular, GraphicsUnit.Pixel);
        var btnFont = new Font("Microsoft YaHei UI", 16f, FontStyle.Bold, GraphicsUnit.Pixel);

        var header = new Label {
            Text = "各渠道余量与重置",
            Font = titleFont,
            ForeColor = Col("F3F6FA"),
            BackColor = Col("12161E"),
            Bounds = new Rectangle(24, 18, 652, 34),
            TextAlign = ContentAlignment.MiddleLeft
        };

        var topLine = new Panel {
            BackColor = divider,
            Bounds = new Rectangle(24, 58, 652, 1)
        };

        var scrollPanel = new Panel {
            AutoScroll = true,
            BackColor = Col("12161E"),
            Bounds = new Rectangle(24, 70, 652, 412)
        };

        string bodyText = b.ToString().TrimEnd();
        int innerW = 626;
        Size measured = TextRenderer.MeasureText(bodyText, bodyFont, new Size(innerW, int.MaxValue),
            TextFormatFlags.WordBreak | TextFormatFlags.TextBoxControl);
        var bodyLabel = new Label {
            Text = bodyText,
            Font = bodyFont,
            ForeColor = Col("E2E8F0"),
            BackColor = Col("12161E"),
            Location = new Point(0, 4),
            Size = new Size(innerW, Math.Max(scrollPanel.Height - 12, measured.Height + 24)),
            AutoSize = false
        };
        scrollPanel.Controls.Add(bodyLabel);

        var botLine = new Panel {
            BackColor = divider,
            Bounds = new Rectangle(24, 492, 652, 1)
        };

        var closeBtn = new Button {
            Text = "关闭",
            Font = btnFont,
            DialogResult = error ? DialogResult.Cancel : DialogResult.OK,
            BackColor = Col("242E3D"),
            ForeColor = Col("F3F6FA"),
            FlatStyle = FlatStyle.Flat,
            Bounds = new Rectangle(564, 506, 112, 38),
            Cursor = Cursors.Hand
        };
        closeBtn.FlatAppearance.BorderColor = Col("3E4C61");
        closeBtn.FlatAppearance.BorderSize = 1;

        dlg.Controls.Add(header);
        dlg.Controls.Add(topLine);
        dlg.Controls.Add(scrollPanel);
        dlg.Controls.Add(botLine);
        dlg.Controls.Add(closeBtn);
        dlg.CancelButton = closeBtn;

        if (error) {
            var retryBtn = new Button {
                Text = "重试",
                Font = btnFont,
                DialogResult = DialogResult.Retry,
                BackColor = Col("1B3B36"),
                ForeColor = teal,
                FlatStyle = FlatStyle.Flat,
                Bounds = new Rectangle(438, 506, 112, 38),
                Cursor = Cursors.Hand
            };
            retryBtn.FlatAppearance.BorderColor = teal;
            retryBtn.FlatAppearance.BorderSize = 1;
            dlg.Controls.Add(retryBtn);
            dlg.AcceptButton = retryBtn;
        } else {
            dlg.AcceptButton = closeBtn;
        }

        dlg.Disposed += delegate {
            titleFont.Dispose();
            bodyFont.Dispose();
            btnFont.Dispose();
        };
        return dlg;
    }

    void ShowQuotas() {
        using (var dlg = BuildQuotasDialog()) {
            var res = dlg.ShowDialog(this);
            if (res == DialogResult.Retry) RefreshStats(true);
        }
    }
}

