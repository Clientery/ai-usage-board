using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;

internal sealed partial class PanelWindow {
    readonly HashSet<long> triggeredExpiredResets = new HashSet<long>();

    internal static string ResetText(Limit l, DateTime nowBJ) {
        if (l == null || !l.reset.HasValue || l.reset.Value <= 0) return "待同步";
        DateTime target = Beijing(l.reset.Value);
        if (target <= nowBJ) return "更新中";
        if (target.Date == nowBJ.Date) return target.ToString("HH:mm", CultureInfo.InvariantCulture);
        if (target.Date == nowBJ.Date.AddDays(1)) return "明天 " + target.ToString("HH:mm", CultureInfo.InvariantCulture);
        return target.ToString("MM/dd HH:mm", CultureInfo.InvariantCulture);
    }

    internal static string CellResetLabel(Limit l, DateTime nowBJ) {
        if (l == null) return "待同步";
        string r = ResetText(l, nowBJ);
        if (r == "更新中" || r == "待同步") return r;
        return "重置 " + r;
    }

    internal void BalanceData(int channel, out Limit five, out Limit week) {
        five = null;
        week = null;
        if (channel == 0) {
            if (codex != null && codex.limits != null) {
                five = codex.limits.five;
                week = codex.limits.week;
            }
        } else if (channel == 1) {
            if (agy != null && agy.balance != null) {
                five = agy.balance.gemini5;
                week = agy.balance.geminiWeek;
            }
        }
    }

    bool AnyQuotaExpired(DateTime nowBJ) {
        Limit f, w;
        for (int ch = 0; ch < 2; ch++) {
            BalanceData(ch, out f, out w);
            if (IsExpiredAt(f, nowBJ) || IsExpiredAt(w, nowBJ)) return true;
        }
        return false;
    }

    bool TryConsumeExpiredRefresh(DateTime nowBJ) {
        List<long> fresh = null;
        Limit f, w;
        for (int ch = 0; ch < 2; ch++) {
            BalanceData(ch, out f, out w);
            CollectFreshExpired(f, nowBJ, ref fresh);
            CollectFreshExpired(w, nowBJ, ref fresh);
        }
        if (fresh == null || fresh.Count == 0) return false;
        if (triggeredExpiredResets.Count > 64) triggeredExpiredResets.Clear();
        for (int i = 0; i < fresh.Count; i++) triggeredExpiredResets.Add(fresh[i]);
        return true;
    }

    void CollectFreshExpired(Limit l, DateTime nowBJ, ref List<long> fresh) {
        if (!IsExpiredAt(l, nowBJ)) return;
        long ts = l.reset.Value;
        if (triggeredExpiredResets.Contains(ts)) return;
        if (fresh == null) fresh = new List<long>(2);
        fresh.Add(ts);
    }

    static bool IsExpiredAt(Limit l, DateTime nowBJ) {
        return l != null && l.reset.HasValue && l.reset.Value > 0 && Beijing(l.reset.Value) <= nowBJ;
    }

    void DrawQuotaSection(BoardLayout L) {
        var nowBJ = Now();
        DrawChannelQuotaCard(L, nowBJ);
        DrawGoogleUsageCard(L, nowBJ);
    }

    static void ComputeQuotaColumns(Rectangle card, int padX, out int barW, out int col1Center, out int col2Center) {
        if (card.Width == 674) {
            // Exact 1440 reference centers: x=410/596 on left card (x=36), x=1104/1290 on right card (x=730)
            barW = 152;
            col1Center = card.X + 374;
            col2Center = card.X + 560;
            return;
        }
        if (card.Width >= 660) {
            barW = 152;
            col2Center = card.Right - padX - barW / 2 - 4;
            col1Center = col2Center - barW - 34;
            return;
        }
        // Compact narrow card (e.g. 548px at 580 width)
        barW = Math.Max(92, Math.Min(138, (card.Width - padX * 2 - 246) / 2));
        int colGap = card.Width < 580 ? 14 : 22;
        col2Center = card.Right - padX - barW / 2;
        col1Center = col2Center - barW - colGap;
    }

    void DrawChannelQuotaCard(BoardLayout L, DateTime nowBJ) {
        Rectangle card = L.QuotaCard;
        BoxBorder(card.X, card.Y, card.Width, card.Height, 20, panel, edge);

        int padX = card.Width >= 600 ? 30 : 18;
        int leftX = card.X + padX;
        int rightX = card.Right - padX;
        int titleY = card.Y + 41;

        float qTitleSize = card.Width < 580 ? 22 : 25;
        float qTitleW = MeasureW("渠道余量", qTitleSize, true, false) + 4;
        T("渠道余量", leftX, titleY, qTitleW, qTitleSize, white, true);

        SectionHealth qh = QuotaHealth();
        float qLampX = leftX + qTitleW + 10;
        DrawHealthLamp(qLampX, titleY, qh);
        int qStatusX = (int)Math.Ceiling(qLampX + 12);
        if (qh == SectionHealth.Fail || qh == SectionHealth.Warn) {
            string qLbl = qh == SectionHealth.Fail ? "同步失败" : "待更新";
            Color qCol = qh == SectionHealth.Fail ? Col("F87171") : gold;
            float qLblW = MeasureW(qLbl, 14.5f, true, false) + 4;
            TFit(qLbl, qStatusX, titleY + 1, Math.Max(42, Math.Min(qLblW, L.QuotaRefreshBtn.X - qStatusX - 96)), 14.5f, 12f, qCol, true, 0);
            qStatusX += (int)Math.Ceiling(qLblW + 8);
        }

        // Quota last time + countdown (right-aligned beside refresh button, symmetric with Google card)
        string qStatus = QuotaStatusText();
        TFit(qStatus, qStatusX, titleY + 1, Math.Max(80, L.QuotaRefreshBtn.X - qStatusX - 10), 16, 13, soft, false, 1);
        DrawSectionRefreshBtn(L.QuotaRefreshBtn, RefreshQuotaAction);

        int barW, col1Center, col2Center;
        ComputeQuotaColumns(card, padX, out barW, out col1Center, out col2Center);
        int hdrY = card.Y + 95;
        int divY = card.Y + 119;

        T("渠道", leftX + 1, hdrY, 100, 17, muted);
        T("5 小时", col1Center - barW / 2, hdrY, barW, 18, muted, false, 2);
        T("每周", col2Center - barW / 2, hdrY, barW, 18, muted, false, 2);
        Line(leftX, divY + 0.5f, rightX, divY + 0.5f, divider);

        int row1Top = L.Narrow ? card.Y + 142 : card.Y + 150;
        int midDivY = L.Narrow ? card.Y + 222 : card.Y + 228;
        int row2Top = L.Narrow ? card.Y + 244 : card.Y + 258;

        Limit c5, cW, a5, aW;
        BalanceData(0, out c5, out cW);
        BalanceData(1, out a5, out aW);

        DrawChannelQuotaRow(0, "Codex", teal, codexIconBg, leftX, row1Top, col1Center, col2Center, barW, c5, cW, nowBJ, L.QuotaRows[0], card.Y);
        Line(leftX, midDivY + 0.5f, rightX, midDivY + 0.5f, divider);
        DrawChannelQuotaRow(1, "Antigravity", violet, agIconBg, leftX, row2Top, col1Center, col2Center, barW, a5, aW, nowBJ, L.QuotaRows[1], card.Y);
    }

    void DrawChannelQuotaRow(int channel, string name, Color accent, Color iconBg, int leftX, int iconTop,
        int col1Center, int col2Center, int barW, Limit five, Limit week, DateTime nowBJ, Rectangle rowRect, int cardTop) {

        bool rowFocused = (channel == 0 && (hoverQuotaRow == 0 || focusedAction == 20)) ||
                          (channel == 1 && (hoverQuotaRow == 1 || focusedAction == 21));
        if (rowFocused) {
            Box(rowRect.X, rowRect.Y, rowRect.Width, rowRect.Height, 12, Tint(accent, 14));
            if (focusedAction == 20 + channel) DrawFocusRing(rowRect, 12);
        }

        int col1Left = col1Center - barW / 2;
        bool tight = (col1Left - leftX) < 252;
        int iconSize = tight ? 40 : 48;
        float rowCy = rowRect.Y + rowRect.Height / 2f;
        int iconY = (int)Math.Round(rowCy - iconSize / 2f);

        Box(leftX, iconY, iconSize, iconSize, tight ? 12 : 14, iconBg);
        var st = g.Save();
        if (tight) {
            g.TranslateTransform(leftX, iconY);
            g.ScaleTransform(iconSize / 48f, iconSize / 48f);
            if (channel == 0) DrawCodexIcon(0, 0, accent);
            else DrawAntigravityIcon(0, 0, accent);
        } else {
            if (channel == 0) DrawCodexIcon(leftX, iconY, accent);
            else DrawAntigravityIcon(leftX, iconY, accent);
        }
        g.Restore(st);

        int textX = leftX + iconSize + (tight ? 12 : 16);
        int maxTextW = Math.Max(90, col1Left - textX - 10);
        TFit(name, textX, rowCy, maxTextW, tight ? 22 : 25, 16, white, true, 0, true);

        // Right two columns: 5h and weekly (3-layer: pct / bar / per-column reset)
        int valY = rowRect.Y + 24;
        int barY = rowRect.Y + 46;
        int resetY = rowRect.Y + 70;
        DrawQuotaCell(col1Center, valY, barY, resetY, barW, tight ? 23 : 27, 7, five, accent, nowBJ);
        DrawQuotaCell(col2Center, valY, barY, resetY, barW, tight ? 23 : 27, 7, week, accent, nowBJ);

        // Hover / keyboard focus tooltip showing source & sync time
        if (rowFocused) {
            long syncMs = channel == 0
                ? (five != null ? five.at : (week != null ? week.at : (codex != null ? codex.at : 0)))
                : (agy != null && agy.balance != null ? agy.balance.at : (five != null ? five.at : 0));
            string srcLabel = channel == 0 ? "Codex 5h/周配额" : "Antigravity Gemini 配额";
            string tip = srcLabel + "  ·  " + (syncMs > 0 ? SyncAt(syncMs) : "待同步");
            int tipW = Math.Min(rowRect.Width - 12, Math.Max(220, (int)Math.Ceiling(MeasureW(tip, 17, false, false)) + 28));
            int tipX = Math.Max(rowRect.X + 6, Math.Min(rowRect.Right - tipW - 6, textX));
            int tipY = Math.Max(cardTop + 8, rowRect.Y - 40);
            BoxBorder(tipX, tipY, tipW, 38, 9, Col("1D2634"), accent);
            TFit(tip, tipX + 14, tipY + 19, tipW - 28, 17, 15, white, false, 0);
        }
    }

    void DrawQuotaCell(int centerX, int valY, int barY, int resetY, int barW, float fontSize, float barH, Limit l, Color accent, DateTime nowBJ) {
        int left = centerX - barW / 2;
        if (l == null) {
            T("—", left, valY, barW, fontSize, muted, true, 2, true);
            Progress(left, barY, barW, barH, 0, accent);
            TFit("待同步", left - 5, resetY, barW + 10, 14.5f, 12f, muted, false, 2);
            return;
        }
        bool exp = IsExpiredAt(l, nowBJ);
        if (exp) {
            TFit("更新中", left, valY, barW, Math.Min(20, fontSize - 6), 14, gold, true, 2);
            Progress(left, barY, barW, barH, 0, accent);
        } else {
            double pct = Math.Max(0, Math.Min(100, l.pct));
            string text = F(pct, "0.#", "%");
            TFit(text, left, valY, barW, fontSize, 16, white, true, 2, true);
            Progress(left, barY, barW, barH, pct / 100.0, accent);
        }
        string lbl = CellResetLabel(l, nowBJ);
        Color lblCol = lbl == "更新中" ? gold : lbl == "待同步" ? muted : soft;
        float maxResetW = barW + 10;
        if (lbl.StartsWith("重置 ") && MeasureW(lbl, 14.5f, false, false) + 2 > maxResetW) {
            lbl = ResetText(l, nowBJ);
        }
        TFit(lbl, left - 5, resetY, maxResetW, 14.5f, 12f, lblCol, false, 2);
    }

    void DrawGoogleUsageCard(BoardLayout L, DateTime nowBJ) {
        Rectangle card = L.GoogleCard;
        BoxBorder(card.X, card.Y, card.Width, card.Height, 20, panel, edge);

        int padX = card.Width >= 600 ? 30 : 18;
        int leftX = card.X + padX;
        int rightX = card.Right - padX;
        int titleY = card.Y + 41;

        float gTitleSize = card.Width < 580 ? 22 : 25;
        float gTitleW = MeasureW("Google 用量", gTitleSize, true, false) + 4;
        T("Google 用量", leftX, titleY, gTitleW, gTitleSize, white, true);
        SectionHealth gh = GoogleHealth(nowBJ);
        float gLampX = leftX + gTitleW + 10;
        DrawHealthLamp(gLampX, titleY, gh);
        int gStatusX = (int)Math.Ceiling(gLampX + 12);
        if (gh == SectionHealth.Fail) {
            float gLblW = MeasureW("同步失败", 14.5f, true, false) + 4;
            TFit("同步失败", gStatusX, titleY + 1, Math.Max(42, Math.Min(gLblW, L.GoogleRefreshBtn.X - gStatusX - 96)), 14.5f, 12f, Col("F87171"), true, 0);
            gStatusX += (int)Math.Ceiling(gLblW + 8);
        }
        long lastGoogleAt = 0;
        if (codex != null) {
            if (codex.mainWeb != null && codex.mainWeb.at > lastGoogleAt) lastGoogleAt = codex.mainWeb.at;
            if (codex.smallWeb != null && codex.smallWeb.at > lastGoogleAt) lastGoogleAt = codex.smallWeb.at;
            if (codex.flow != null && codex.flow.at > lastGoogleAt) lastGoogleAt = codex.flow.at;
        }
        TFit(FormatSyncCountdown(lastGoogleAt, nowBJ), gStatusX, titleY + 1, Math.Max(80, L.GoogleRefreshBtn.X - gStatusX - 10), 16, 13, soft, false, 1);
        DrawSectionRefreshBtn(L.GoogleRefreshBtn, RefreshGoogleAction);

        int barW, col1Center, col2Center;
        ComputeQuotaColumns(card, padX, out barW, out col1Center, out col2Center);
        int hdrY = card.Y + 95;
        int divY = card.Y + 119;

        T("账号", leftX, hdrY, 100, 17, muted);
        T("当前余量", col1Center - barW / 2, hdrY, barW, 18, muted, false, 2);
        T("每周余量", col2Center - barW / 2, hdrY, barW, 18, muted, false, 2);
        Line(leftX, divY + 0.5f, rightX, divY + 0.5f, divider);

        var q = codex == null ? null : codex.quotas;
        int row1Y = L.Narrow ? card.Y + 158 : card.Y + 162;
        int div1Y = L.Narrow ? card.Y + 198 : card.Y + 203;
        int row2Y = L.Narrow ? card.Y + 239 : card.Y + 246;
        int div2Y = L.Narrow ? card.Y + 279 : card.Y + 287;
        int flowY = L.Narrow ? card.Y + 308 : card.Y + 316;

        DrawGoogleAccountRow(leftX, row1Y, "大号", codex == null ? null : codex.mainWeb, q == null ? null : q.main, col1Center, col2Center, barW, nowBJ);
        Line(leftX, div1Y + 0.5f, rightX, div1Y + 0.5f, divider);
        DrawGoogleAccountRow(leftX, row2Y, "小号", codex == null ? null : codex.smallWeb, q == null ? null : q.small, col1Center, col2Center, barW, nowBJ);
        Line(leftX, div2Y + 0.5f, rightX, div2Y + 0.5f, divider);
        DrawFlowRow(leftX, rightX, flowY, nowBJ, L.GoogleRows[2], card.Y);
    }

    void DrawGoogleAccountRow(int leftX, int centerY, string badge, WebMeter web, Limit fallback,
        int col1Center, int col2Center, int barW, DateTime nowBJ) {

        int col1Left = col1Center - barW / 2;
        bool tight = (col1Left - leftX) < 252;

        DrawGeminiStar(leftX + (tight ? 18 : 23), centerY, tight ? 15f : 18.5f);

        int nameX = leftX + (tight ? 46 : 62);
        float nameSize = tight ? 18f : 21f;
        int badgeW = tight ? 50 : 58;
        int badgeH = tight ? 28 : 30;
        float maxNameW = Math.Max(70, col1Left - nameX - badgeW - 16);
        float nameW = MeasureW("Gemini Pro", nameSize, true, true);
        while (nameSize > 15f && nameW + 2 > maxNameW) {
            nameSize -= 1f;
            nameW = MeasureW("Gemini Pro", nameSize, true, true);
        }
        T("Gemini Pro", nameX, centerY, nameW + 6, nameSize, white, true, 0, true);

        float badgeX = nameX + nameW + 10;
        BoxBorder(badgeX, centerY - badgeH / 2f, badgeW, badgeH, 7, Col("2A3342"), Col("4E5E75"));
        T(badge, badgeX, centerY, badgeW, tight ? 16 : 17, white, true, 2);

        int valY = centerY - 21;
        int barY = centerY - 1;
        int resetY = centerY + 19;
        if (web != null) {
            DrawQuotaCell(col1Center, valY, barY, resetY, barW, tight ? 21 : 25, 6, web.five, blue, nowBJ);
            DrawQuotaCell(col2Center, valY, barY, resetY, barW, tight ? 21 : 25, 6, web.week, blue, nowBJ);
            return;
        }

        DrawQuotaCell(col1Center, valY, barY, resetY, barW, tight ? 21 : 25, 6, fallback, blue, nowBJ);
        DrawQuotaCell(col2Center, valY, barY, resetY, barW, tight ? 21 : 25, 6, null, blue, nowBJ);
    }

    void DrawFlowRow(int leftX, int rightX, int centerY, DateTime nowBJ, Rectangle rowRect, int cardTop) {
        var f = codex == null ? null : codex.flow;
        DrawFlowIcon(leftX + 13, centerY);

        float flowTitleSize = (rightX - leftX) < 540 ? 17 : 19;
        float flowTitleW = MeasureW("Google Flow", flowTitleSize, true, true) + 6;
        T("Google Flow", leftX + 48, centerY, flowTitleW, flowTitleSize, white, true, 0, true);

        bool active = f != null && (!f.reset.HasValue || Beijing(f.reset.Value) > nowBJ);
        string credits = f == null ? "—" : active ? (N(f.credits) + " 积分") : "更新中";
        float credSize = (rightX - leftX) < 540 ? 18 : 20;
        float credW = MeasureW(credits, credSize, true, false) + 8;
        T(credits, rightX - credW, centerY, credW, credSize, active ? blue : muted, true, 1);

        string resetLabel;
        if (f == null) resetLabel = "待同步";
        else if (!f.reset.HasValue || f.reset.Value <= 0) resetLabel = "重置时间待同步";
        else if (Beijing(f.reset.Value) <= nowBJ) resetLabel = "更新中";
        else resetLabel = ClockAt(f.reset) + " 重置";

        float midX = leftX + 48 + flowTitleW + 14;
        float midW = Math.Max(60, (rightX - credW) - midX - 10);
        TFit(resetLabel, midX, centerY, midW, 17, 14, soft);

        if (hoverQuotaRow == 2 && f != null) {
            string tip = "Google Flow  ·  " + (f.at > 0 ? SyncAt(f.at) : "待同步");
            int tipW = Math.Min(rowRect.Width - 12, Math.Max(220, (int)Math.Ceiling(MeasureW(tip, 17, false, false)) + 28));
            int tipX = Math.Max(rowRect.X + 6, Math.Min(rowRect.Right - tipW - 6, (int)midX));
            int tipY = Math.Max(cardTop + 8, rowRect.Y - 40);
            BoxBorder(tipX, tipY, tipW, 38, 9, Col("1D2634"), blue);
            TFit(tip, tipX + 14, tipY + 19, tipW - 28, 17, 15, white, false, 0);
        }
    }

    void DrawCodexIcon(float x, float y, Color c) {
        using (var pen = new Pen(c, 2.9f)) {
            pen.StartCap = pen.EndCap = LineCap.Round;
            pen.LineJoin = LineJoin.Round;
            g.DrawLines(pen, new PointF[] {
                new PointF(x + 15.54f, y + 16.75f),
                new PointF(x + 22.79f, y + 24f),
                new PointF(x + 15.54f, y + 31.25f)
            });
            g.DrawLine(pen, x + 25.21f, y + 31.25f, x + 33.67f, y + 31.25f);
        }
    }

    void DrawAntigravityIcon(float x, float y, Color c) {
        using (var pen = new Pen(c, 2.9f))
        using (var path = new GraphicsPath()) {
            pen.StartCap = pen.EndCap = LineCap.Round;
            pen.LineJoin = LineJoin.Round;
            path.AddBezier(
                new PointF(x + 11.92f, y + 32.46f),
                new PointF(x + 17.96f, y + 31.25f),
                new PointF(x + 19.17f, y + 16.75f),
                new PointF(x + 24f, y + 15.54f));
            path.AddBezier(
                new PointF(x + 24f, y + 15.54f),
                new PointF(x + 28.83f, y + 16.75f),
                new PointF(x + 30.04f, y + 31.25f),
                new PointF(x + 36.08f, y + 32.46f));
            g.DrawPath(pen, path);
        }
    }

    void DrawClockIcon(float cx, float cy, Color c) {
        using (var pen = new Pen(c, 1.6f)) {
            pen.StartCap = pen.EndCap = LineCap.Round;
            pen.LineJoin = LineJoin.Round;
            g.DrawEllipse(pen, cx - 7.41f, cy - 7.41f, 14.82f, 14.82f);
            g.DrawLines(pen, new PointF[] {
                new PointF(cx, cy - 4.75f),
                new PointF(cx, cy),
                new PointF(cx + 3.17f, cy + 1.58f)
            });
        }
    }

    void DrawGeminiStar(float cx, float cy, float r) {
        float k = r / 18.5f;
        using (var path = new GraphicsPath()) {
            path.AddBezier(cx, cy - 18.5f * k, cx + 1.54f * k, cy - 7.71f * k, cx + 7.71f * k, cy - 1.54f * k, cx + 18.5f * k, cy);
            path.AddBezier(cx + 18.5f * k, cy, cx + 7.71f * k, cy + 1.54f * k, cx + 1.54f * k, cy + 7.71f * k, cx, cy + 18.5f * k);
            path.AddBezier(cx, cy + 18.5f * k, cx - 1.54f * k, cy + 7.71f * k, cx - 7.71f * k, cy + 1.54f * k, cx - 18.5f * k, cy);
            path.AddBezier(cx - 18.5f * k, cy, cx - 7.71f * k, cy - 1.54f * k, cx - 1.54f * k, cy - 7.71f * k, cx, cy - 18.5f * k);
            path.CloseFigure();
            using (var br = new LinearGradientBrush(
                new PointF(cx - r, cy - r),
                new PointF(cx, cy + r),
                Col("EC99A9"), Col("74D7FE"))) {
                var cb = new ColorBlend();
                cb.Colors = new Color[] { Col("EC99A9"), Col("B19BFF"), Col("719DFF"), Col("74D7FE") };
                cb.Positions = new float[] { 0f, 0.38f, 0.68f, 1f };
                br.InterpolationColors = cb;
                g.FillPath(br, path);
            }
        }
    }

    void DrawFlowIcon(float x, float cy) {
        float y0 = cy - 10;
        using (var br = new SolidBrush(blue)) {
            g.FillPolygon(br, new PointF[] {
                new PointF(x, y0 + 5), new PointF(x + 6, y0), new PointF(x + 21, y0), new PointF(x + 15, y0 + 5)
            });
            g.FillPolygon(br, new PointF[] {
                new PointF(x, y0 + 12), new PointF(x + 6, y0 + 7), new PointF(x + 17, y0 + 7), new PointF(x + 11, y0 + 12)
            });
            g.FillPolygon(br, new PointF[] {
                new PointF(x, y0 + 19), new PointF(x + 6, y0 + 14), new PointF(x + 12, y0 + 14), new PointF(x + 6, y0 + 19)
            });
        }
    }
}

