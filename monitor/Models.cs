using System;
using System.Drawing;

internal sealed partial class PanelWindow {
    const int CodexAction = 11, AntigravityAction = 15, ReturnAction = 12, PrevAction = 13, NextAction = 14;
    const int perPage = 7;
    static readonly Channel[] noModels = new Channel[0];
    int activeSource = -1, modelPage;

    static string Share(long part, long total) {
        return part > 0 && total > 0 && (double)part / total < 0.001 ? "<0.1%" : Ratio(part, total);
    }

    static Channel SourceTotal(Used u, int i) {
        return u == null || u.rows == null || i < 0 || i >= u.rows.Length ? null : u.rows[i];
    }

    static Channel TotalOf(params Channel[] rows) {
        Channel sum = null;
        foreach (var r in rows) {
            if (r == null) continue;
            if (sum == null) sum = new Channel { cached = 0 };
            sum.total += r.total;
            sum.input += r.input;
            sum.output += r.output;
            sum.thinking += r.thinking;
            if (r.cached.HasValue) sum.cached = (sum.cached ?? 0) + r.cached.Value;
        }
        return sum;
    }

    Channel DisplayTotal(Used u) {
        return activeSource >= 0 ? SourceTotal(u, activeSource) : TotalOf(SourceTotal(u, 0), SourceTotal(u, 1));
    }

    static Channel[] ModelsFor(Used u, int source) {
        if (u == null) return noModels;
        return (source == 0 ? u.codexModels : source == 1 ? u.models : null) ?? noModels;
    }

    static bool Reconciles(Channel source, Channel[] rows) {
        var sum = TotalOf(rows);
        return source != null && sum != null && sum.total == source.total && sum.input == source.input &&
            sum.output == source.output && sum.cached == source.cached && sum.thinking == source.thinking;
    }

    int Pages() { return Math.Max(1, (ModelsFor(Selected(), activeSource).Length + perPage - 1) / perPage); }

    void SetSource(int source) {
        activeSource = source;
        modelPage = 0;
        hover = -1;
        hoverQuotaRow = -1;
        if (focusedAction == 20 || focusedAction == 21) focusedAction = -1;
        Cursor = System.Windows.Forms.Cursors.Default;
        Invalidate();
    }

    static string ModelLabel(string id) {
        switch (id) {
            case "gpt-6.3-astra": return "GPT-6.3 Astra";
            case "codex-auto-review": return "自动审核";
            case "other":
            case "unattributed": return "未标模型";
            case "gemini-4-neon": return "Gemini 4 Neon";
            case "gemini-4-helium": return "Gemini 4 Helium";
            case "gemini-4-hydrogen": return "Gemini 4 Hydrogen";
            case "gemini-4-hydrogen-tiered-high": return "Gemini 4 Hydrogen（高）";
            case "gemini-pro-orchestrator-neon": return "Gemini Pro Neon（编排）";
            case "gemini-flash-worker-agy": return "Gemini Flash（子任务）";
            case "gemini-4-neon-s": return "Gemini 4 Neon S";
            case "gemini-3.8-flash-n": return "Gemini 3.8 Flash N";
            case "claude-opus-5-5-medium": return "Claude Opus 5.5（中）";
            default: return string.IsNullOrEmpty(id) ? "未标模型" : id;
        }
    }

    void ModelTab(int index, Rectangle r, int action) {
        bool chosen = index == activeSource;
        bool hot = hover == action;
        Color c = colors[index];
        if (chosen) BoxBorder(r.X, r.Y, r.Width, r.Height, 10, Tint(c, 32), Tint(c, 110));
        else if (hot) Box(r.X, r.Y, r.Width, r.Height, 10, Tint(white, 14));
        if (focusedAction == action) DrawFocusRing(r, 10);
        float cy = r.Y + r.Height / 2f;
        Dot(r.X + 16, cy, 4.5f, c);
        TFit(sources[index], r.X + 28, cy, r.Width - 34, 19, 15, chosen ? white : soft, chosen, 0, true);
    }

    void DrawModels(Used u, BoardLayout L) {
        var total = SourceTotal(u, activeSource);
        var rows = ModelsFor(u, activeSource);
        bool ok = Reconciles(total, rows);
        int pages = Pages();
        modelPage = Math.Max(0, Math.Min(pages - 1, modelPage));

        Rectangle card = L.ModelCardRect;
        DrawHeroCard(card);

        int padX = L.Compact ? 16 : L.Narrow ? 20 : 30;
        int lx = card.X + padX;
        int rx = card.Right - padX;
        Color accent = colors[activeSource];
        bool stackPill = L.Narrow && L.Width < 720;

        // Top summary row inside model card
        string totStr = total == null ? "—" : N(total.total);
        string hitStr = total == null || !total.cached.HasValue ? "—" : Ratio(total.cached.Value, total.input);
        SectionHealth uh = UsageHealth();
        if (!L.Narrow) {
            int topCy = card.Y + 48;
            float uTitleW = MeasureW("Token 用量", 22, true, false) + 4;
            T("Token 用量", lx, topCy, uTitleW, 22, white, true);
            float uLampX = lx + uTitleW + 10;
            DrawHealthLamp(uLampX, topCy, uh);
            int totX = (int)Math.Ceiling(uLampX + 16);
            if (uh == SectionHealth.Fail || uh == SectionHealth.Warn) {
                string uLbl = uh == SectionHealth.Fail ? "同步失败" : "部分异常";
                Color uCol = uh == SectionHealth.Fail ? Col("F87171") : gold;
                float uLblW = MeasureW(uLbl, 14.5f, true, false) + 4;
                TFit(uLbl, uLampX + 12, topCy, uLblW, 14.5f, 12.5f, uCol, true, 0);
                totX = (int)Math.Ceiling(uLampX + 12 + uLblW + 12);
            }
            TFit(totStr, totX, topCy, 240, 36, 22, white, true, 0, true);
            int sepX = totX + 250;
            Line(sepX, topCy - 14, sepX, topCy + 14, dividerSoft, 1f);
            double hitRatio = (total != null && total.cached.HasValue && total.input > 0) ? (double)total.cached.Value / total.input : double.NaN;
            DrawCacheGauge(sepX + 34, topCy, 15, hitRatio, accent);
            T("缓存命中率", sepX + 60, topCy, 106, 18, soft);
            TFit(hitStr, sepX + 168, topCy, Math.Max(80, L.DatePillRect.X - (sepX + 168) - 10), 26, 18, accent, true, 0, true);
        } else if (stackPill) {
            int topCy = card.Y + 36;
            float uTitleW = MeasureW("Token 用量", 18, true, false) + 4;
            T("Token 用量", lx, topCy, uTitleW, 18, white, true);
            float uLampX = lx + uTitleW + 9;
            DrawHealthLamp(uLampX, topCy, uh);
            int cacheW = 112;
            int totX = (int)Math.Ceiling(uLampX + 14);
            TFit(totStr, totX, topCy, Math.Max(100, rx - totX - cacheW - 8), 26, 17, white, true, 0, true);
            TFit("缓存 " + hitStr, rx - cacheW, topCy, cacheW, 15, 12, accent, true, 1);
        } else {
            int topCy = card.Y + 34;
            float uTitleW = MeasureW("Token 用量", 19, true, false) + 4;
            T("Token 用量", lx, topCy, uTitleW, 19, white, true);
            float uLampX = lx + uTitleW + 9;
            DrawHealthLamp(uLampX, topCy, uh);
            int totX = (int)Math.Ceiling(uLampX + 14);
            TFit(totStr, totX, topCy, Math.Max(120, L.DatePillRect.X - totX - 12), 28, 18, white, true, 0, true);
            TFit("缓存命中率 " + hitStr, lx, card.Y + 62, L.DatePillRect.X - lx - 12, 15, 12, accent, true);
        }

        DrawDateSelector(L);
        Line(lx, L.CodexTab.Y - 12, rx, L.CodexTab.Y - 12, divider, 1f);

        // Source tabs + title + return button
        ModelTab(0, L.CodexTab, CodexAction);
        ModelTab(1, L.AgTab, AntigravityAction);
        float tabCy = L.CodexTab.Y + L.CodexTab.Height / 2f;
        if (!L.Compact && L.UsageRefreshBtn.X - L.AgTab.Right > 130) {
            int infoX = L.AgTab.Right + 20;
            int statusW = 166;
            int infoW = Math.Max(80, L.UsageRefreshBtn.X - infoX - statusW - 14);
            if (infoW >= 100) {
                TFit("模型明细" + (ok ? "   ·   " + rows.Length + " 项" : ""), infoX, tabCy, infoW, 20, 15, soft, true);
            }
            TFit(UsageStatusText(), L.UsageRefreshBtn.X - statusW - 10, tabCy, statusW, 16, 13, soft, false, 1);
        } else if (stackPill && card.Right - 20 - L.DatePillRect.Right > 120) {
            TFit(UsageStatusText(), L.DatePillRect.Right + 10, L.DatePillRect.Y + 21, card.Right - 20 - L.DatePillRect.Right - 10, 15, 12, soft, false, 1);
        }

        DrawSectionRefreshBtn(L.UsageRefreshBtn, RefreshUsageAction);
        Rectangle ret = L.ReturnBtn;
        if (hover == ReturnAction) Box(ret.X, ret.Y, ret.Width, ret.Height, 10, Tint(white, 16));
        else BoxBorder(ret.X, ret.Y, ret.Width, ret.Height, 10, Col("1A212C"), edge);
        if (focusedAction == ReturnAction) DrawFocusRing(ret, 10);
        TFit("‹  返回概览", ret.X + 4, tabCy, ret.Width - 8, 18, 14, blue, true, 2);

        // Table headers
        int hdrY = L.CodexTab.Bottom + 24;
        int divY = hdrY + 20;
        int tw = rx - lx;
        bool ultraCompact = tw < 620;
        bool compact = !ultraCompact && tw < 860;

        int nameW = ultraCompact ? Math.Max(150, tw * 42 / 100) : compact ? Math.Max(180, tw * 32 / 100) : 290;
        int shareW = ultraCompact ? 60 : compact ? 68 : 88;
        int remW = tw - nameW - shareW;
        int[] colW;
        if (ultraCompact) {
            int totalW = remW * 58 / 100;
            colW = new int[] { totalW, 0, 0, 0, remW - totalW };
        } else if (compact) {
            colW = new int[] { remW * 32 / 100, remW * 24 / 100, remW * 22 / 100, 0, remW - remW * 78 / 100 };
        } else {
            colW = new int[] { remW * 24 / 100, remW * 21 / 100, remW * 18 / 100, remW * 17 / 100, remW - remW * 80 / 100 };
        }
        int[] colX = new int[5];
        int cx = lx + nameW + shareW;
        for (int j = 0; j < 5; j++) {
            colX[j] = cx;
            cx += colW[j];
        }

        T("模型", lx, hdrY, nameW, 18, soft);
        T("占比", lx + nameW, hdrY, shareW, 18, soft, false, 1);
        string[] labels = { "消耗", "输入", "输出", "思考", "缓存命中率" };
        for (int j = 0; j < 5; j++) {
            if (colW[j] > 0) TFit(labels[j], colX[j] + 4, hdrY, colW[j] - 4, 18, 14, soft, false, 1);
        }
        Line(lx, divY + 0.5f, rx, divY + 0.5f, divider, 1f);

        int footDivY = L.PrevBtn.Y - 14;
        int bodyH = Math.Max(120, footDivY - divY - 8);
        if (!ok) {
            string msg = total != null && total.total > 0 ? "该时段只有可靠的渠道合计，暂无可核对的模型明细" : "该时段暂无模型用量";
            TFit(msg, lx, divY + bodyH / 2f, tw, 19, 14, soft, false, 2);
        } else {
            int visible = Math.Min(perPage, Math.Max(1, rows.Length - modelPage * perPage));
            int step = Math.Min(56, bodyH / Math.Max(1, Math.Min(perPage, rows.Length)));
            for (int k = 0; k < perPage && modelPage * perPage + k < rows.Length; k++) {
                var m = rows[modelPage * perPage + k];
                int y = divY + 6 + step / 2 + k * step;
                string label = ModelLabel(m.model);
                Color c = m.model == "unattributed" || m.model == "other" ? muted : accent;
                Dot(lx + 7, y, 4f, c);
                TFit(label, lx + 18, y, nameW - 22, 19, 15, white, true);
                TFit(Share(m.total, total.total), lx + nameW + 4, y, shareW - 4, 17, 14, c, true, 1, true);
                string[] values = {
                    N(m.total), N(m.input), N(m.output), N(m.thinking),
                    m.cached.HasValue && m.input > 0 ? Ratio(m.cached.Value, m.input) : "—"
                };
                for (int j = 0; j < 5; j++) {
                    if (colW[j] <= 0) continue;
                    TFit(values[j], colX[j] + 6, y - (j == 0 ? 4 : 0), colW[j] - 6,
                        j == 0 ? 19 : 18, j == 0 ? 15 : 14,
                        j == 4 ? c : j == 0 ? white : soft, j == 0 || j == 4, 1, true);
                }
                int barW = Math.Min(130, Math.Max(48, colW[0] - 18));
                Progress(colX[0] + colW[0] - barW, y + 13, barW, 5, total.total > 0 ? (double)m.total / total.total : 0, c);
                if (k + 1 < visible) Line(lx, y + step / 2f, rx, y + step / 2f, Tint(divider, 140), 1f);
            }
        }

        // Pagination & notes
        Line(lx, footDivY + 0.5f, rx, footDivY + 0.5f, divider, 1f);
        float pageCy = L.PrevBtn.Y + L.PrevBtn.Height / 2f;
        int hintW = pages > 1 && ok ? Math.Max(120, L.PrevBtn.X - lx - 12) : tw;
        TFit("短条显示该项占本渠道的比例，输入含缓存，输出含思考。", lx, pageCy, hintW, 17, 14, soft);

        if (pages > 1 && ok) {
            Rectangle pv = L.PrevBtn;
            Rectangle nx = L.NextBtn;
            if (modelPage > 0 && hover == PrevAction) Box(pv.X, pv.Y, pv.Width, pv.Height, 9, Tint(white, 14));
            if (focusedAction == PrevAction) DrawFocusRing(pv, 9);
            TFit("‹ 上一页", pv.X + 4, pageCy, pv.Width - 8, 18, 15, modelPage > 0 ? blue : muted, true, 2);

            TFit((modelPage + 1) + " / " + pages, pv.Right, pageCy, nx.X - pv.Right, 18, 15, white, true, 2, true);

            if (modelPage < pages - 1 && hover == NextAction) Box(nx.X, nx.Y, nx.Width, nx.Height, 9, Tint(white, 14));
            if (focusedAction == NextAction) DrawFocusRing(nx, 9);
            TFit("下一页 ›", nx.X + 4, pageCy, nx.Width - 8, 18, 15, modelPage < pages - 1 ? blue : muted, true, 2);
        }

        string note = activeSource == 0
            ? "自动审核单独统计。没有可靠模型名称的用量归入「未标模型」。"
            : "此处仅统计 Antigravity 调用，Gemini Pro 大号和小号的余量在概览中单列。";
        if (activeSource == 1 && codex != null && codex.imported != null && codex.imported.pending > 0) {
            note += "   " + codex.imported.pending + " 个数据库待同步";
        }
        TFit(note, lx, card.Bottom - 22, tw, 17, 14, soft);
    }
}

