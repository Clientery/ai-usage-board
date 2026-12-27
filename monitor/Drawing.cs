using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.Windows.Forms;

internal sealed partial class PanelWindow {
    static Color Col(string s) { return Color.FromArgb(255, Color.FromArgb(Convert.ToInt32(s, 16))); }
    static Color Tint(Color c, int alpha) { return Color.FromArgb(Math.Max(0, Math.Min(255, alpha)), c); }

    static readonly Color
        bg = Col("0B0E13"),
        panel = Col("14181F"),
        edge = Col("2A303A"),
        divider = Col("292F38"),
        dividerSoft = Col("343A44"),
        white = Col("F3F6FA"),
        soft = Col("C6D0DF"),
        muted = Col("A5B2C5"),
        teal = Col("59E2BD"),
        violet = Col("B29AFF"),
        blue = Col("83B5FF"),
        gold = Col("FFCB83"),
        track = Col("313844"),
        pillBg = Col("0D1117"),
        pillEdge = Col("242933"),
        pillActiveBg = Col("2B323D"),
        pillActiveEdge = Col("3C444F"),
        pinBg = Col("142D29"),
        pinEdge = Col("21463E"),
        noticeBg = Col("211E1B"),
        noticeEdge = Col("393127"),
        noticeMain = Col("EDE2D2"),
        noticeSub = Col("CBC0B2"),
        noticeDiv = Col("514435"),
        codexIconBg = Col("173732"),
        agIconBg = Col("2B253F"),
        badgeBg = Col("242B35"),
        refreshInk = Col("08231C");

    static readonly string cjkFontFamily = "Microsoft YaHei UI";
    static readonly string segoeSemiFamily = ResolveFont("Segoe UI Semibold", null);
    static string ResolveFont(string preferred, string fallback) {
        try {
            foreach (var fam in FontFamily.Families) {
                if (string.Equals(fam.Name, preferred, StringComparison.OrdinalIgnoreCase)) return preferred;
            }
        } catch { }
        return fallback;
    }

    readonly Dictionary<string, Font> fonts = new Dictionary<string, Font>();
    static StringFormat Format(StringAlignment a) {
        var sf = new StringFormat(StringFormat.GenericTypographic);
        sf.Alignment = a;
        sf.LineAlignment = StringAlignment.Center;
        sf.FormatFlags = StringFormatFlags.NoWrap | StringFormatFlags.MeasureTrailingSpaces;
        sf.Trimming = StringTrimming.EllipsisCharacter;
        return sf;
    }
    readonly StringFormat alignLeft = Format(StringAlignment.Near),
        alignRight = Format(StringAlignment.Far),
        alignCenter = Format(StringAlignment.Center);
    Graphics g;

    Font GetFont(float size, bool bold, bool digit) {
        string family;
        FontStyle style;
        if (digit) {
            if (bold && segoeSemiFamily != null) {
                family = segoeSemiFamily;
                style = FontStyle.Regular;
            } else {
                family = "Segoe UI";
                style = bold ? FontStyle.Bold : FontStyle.Regular;
            }
        } else {
            family = cjkFontFamily;
            style = bold ? FontStyle.Bold : FontStyle.Regular;
        }
        string key = family + "|" + size.ToString("0.#", CultureInfo.InvariantCulture) + "|" + (int)style;
        Font font;
        if (!fonts.TryGetValue(key, out font)) {
            font = new Font(family, size, style, GraphicsUnit.Pixel);
            fonts.Add(key, font);
        }
        return font;
    }

    float MeasureW(string text, float size, bool bold = false, bool digit = false) {
        if (string.IsNullOrEmpty(text) || g == null) return 0f;
        Font font = GetFont(size, bold, digit);
        return g.MeasureString(text, font, 4096, alignLeft).Width;
    }

    void T(string text, float x, float y, float w, float size, Color color, bool bold = false, int align = 0, bool digit = false) {
        if (string.IsNullOrEmpty(text) || w <= 1) return;
        Font font = GetFont(size, bold, digit);
        using (var b = new SolidBrush(color)) {
            g.DrawString(text, font, b, new RectangleF(x, y - size, w, size * 2),
                align == 0 ? alignLeft : align == 1 ? alignRight : alignCenter);
        }
    }

    void TFit(string text, float x, float y, float maxW, float maxSize, float minSize, Color color, bool bold = false, int align = 0, bool digit = false) {
        if (string.IsNullOrEmpty(text) || maxW <= 1) return;
        float size = maxSize;
        while (size > minSize && MeasureW(text, size, bold, digit) + 2f > maxW) {
            size -= 1f;
        }
        T(text, x, y, maxW, size, color, bold, align, digit);
    }

    static GraphicsPath Round(float x, float y, float w, float h, float r) {
        var p = new GraphicsPath();
        float d = Math.Max(0.5f, Math.Min(r * 2, Math.Min(h, w)));
        p.AddArc(x, y, d, d, 180, 90);
        p.AddArc(x + w - d, y, d, d, 270, 90);
        p.AddArc(x + w - d, y + h - d, d, d, 0, 90);
        p.AddArc(x, y + h - d, d, d, 90, 90);
        p.CloseFigure();
        return p;
    }

    void Box(float x, float y, float w, float h, float r, Color c, bool stroke = false) {
        if (w <= 0 || h <= 0) return;
        using (var p = Round(x, y, w, h, r))
        using (var b = new SolidBrush(c)) {
            g.FillPath(b, p);
            if (stroke) using (var pen = new Pen(edge, 1)) g.DrawPath(pen, p);
        }
    }

    void BoxBorder(float x, float y, float w, float h, float r, Color fill, Color border, float borderWidth = 1f) {
        if (w <= 0 || h <= 0) return;
        using (var p = Round(x + 0.5f, y + 0.5f, Math.Max(1, w - 1), Math.Max(1, h - 1), r))
        using (var b = new SolidBrush(fill))
        using (var pen = new Pen(border, borderWidth)) {
            g.FillPath(b, p);
            g.DrawPath(pen, p);
        }
    }

    void DrawFocusRing(Rectangle r, float radius) {
        using (var p = Round(r.X + 1, r.Y + 1, Math.Max(2, r.Width - 2), Math.Max(2, r.Height - 2), radius))
        using (var pen = new Pen(teal, 1.8f)) {
            g.DrawPath(pen, p);
        }
    }

    void Line(float x, float y, float x2, float y2, Color c, float width = 1) {
        using (var p = new Pen(c, width)) {
            p.StartCap = p.EndCap = LineCap.Round;
            g.DrawLine(p, x, y, x2, y2);
        }
    }

    void Dot(float x, float y, float r, Color color) {
        using (var b = new SolidBrush(color)) g.FillEllipse(b, x - r, y - r, r * 2, r * 2);
    }

    void DrawChevron(float x, float cy, float size, Color c, float width = 1.8f) {
        using (var pen = new Pen(c, width)) {
            pen.StartCap = pen.EndCap = LineCap.Round;
            pen.LineJoin = LineJoin.Round;
            g.DrawLines(pen, new PointF[] {
                new PointF(x, cy - size),
                new PointF(x + size, cy),
                new PointF(x, cy + size)
            });
        }
    }

    void Progress(float x, float y, float w, float h, double amount, Color color) {
        Box(x, y, w, h, h / 2f, track);
        if (double.IsNaN(amount) || double.IsInfinity(amount) || amount <= 0) return;
        float fillW = (float)(Math.Min(1.0, amount) * w);
        if (fillW < h && fillW > 0) fillW = Math.Min(w, Math.Max(h * 0.8f, fillW));
        Box(x, y, fillW, h, h / 2f, color);
    }

    void DrawLogo(float ox, float oy) {
        using (var path = new GraphicsPath()) {
            path.AddPolygon(new PointF[] {
                new PointF(ox + 0f, oy + 33.75f), new PointF(ox + 16.88f, oy),
                new PointF(ox + 28.13f, oy), new PointF(ox + 11.25f, oy + 33.75f)
            });
            path.AddPolygon(new PointF[] {
                new PointF(ox + 18.75f, oy + 33.75f), new PointF(ox + 30.75f, oy + 9.37f),
                new PointF(ox + 36.38f, oy + 20.62f), new PointF(ox + 30f, oy + 33.75f)
            });
            path.AddPolygon(new PointF[] {
                new PointF(ox + 35.63f, oy + 33.75f), new PointF(ox + 39.38f, oy + 26.25f),
                new PointF(ox + 43.13f, oy + 33.75f)
            });
            using (var br = new LinearGradientBrush(
                new PointF(ox, oy), new PointF(ox + 35f, oy + 34f),
                Col("ACFCE1"), Col("36D6AA"))) {
                g.FillPath(br, path);
            }
        }
    }

    void DrawHeroCard(Rectangle r) {
        using (var path = Round(r.X + 0.5f, r.Y + 0.5f, Math.Max(1, r.Width - 1), Math.Max(1, r.Height - 1), 20))
        using (var baseBrush = new SolidBrush(panel)) {
            g.FillPath(baseBrush, path);
            var state = g.Save();
            g.SetClip(path, CombineMode.Intersect);
            float cx = r.X + r.Width * 0.06f;
            float cy = r.Y + r.Height * 0.03f;
            float rad = Math.Max(r.Width, r.Height) * 0.72f;
            using (var ell = new GraphicsPath()) {
                ell.AddEllipse(cx - rad, cy - rad, rad * 2, rad * 2);
                using (var pgb = new PathGradientBrush(ell)) {
                    pgb.CenterPoint = new PointF(cx, cy);
                    var cb = new ColorBlend();
                    cb.Colors = new Color[] { panel, Col("172126"), Col("1B2E2F") };
                    cb.Positions = new float[] { 0f, 0.53f, 1f };
                    pgb.InterpolationColors = cb;
                    g.FillPath(pgb, ell);
                }
            }
            g.Restore(state);
            using (var pen = new Pen(edge, 1)) g.DrawPath(pen, path);
        }
    }

    void DrawDonut(float cx, float cy, float r, float thickness, double share0, double share1) {
        using (var trackPen = new Pen(track, thickness)) {
            g.DrawEllipse(trackPen, cx - r, cy - r, r * 2, r * 2);
        }
        double s0 = double.IsNaN(share0) ? 0 : Math.Max(0, Math.Min(1, share0));
        double s1 = double.IsNaN(share1) ? 0 : Math.Max(0, Math.Min(1, share1));
        double total = s0 + s1;
        if (total > 0) {
            float gapDeg = (s0 > 0 && s1 > 0) ? 14f : 0f;
            float avail = 360f - gapDeg * 2;
            float sweep0 = (float)(avail * (s0 / total));
            float sweep1 = (float)(avail * (s1 / total));
            if (s0 > 0 && sweep0 < 3f) sweep0 = 3f;
            if (s1 > 0 && sweep1 < 3f) sweep1 = 3f;
            float start0 = -90f + gapDeg / 2f;
            if (s0 > 0) {
                using (var p0 = new Pen(teal, thickness)) {
                    p0.StartCap = p0.EndCap = LineCap.Round;
                    g.DrawArc(p0, cx - r, cy - r, r * 2, r * 2, start0, sweep0);
                }
            }
            if (s1 > 0) {
                float start1 = start0 + sweep0 + gapDeg;
                using (var p1 = new Pen(violet, thickness)) {
                    p1.StartCap = p1.EndCap = LineCap.Round;
                    g.DrawArc(p1, cx - r, cy - r, r * 2, r * 2, start1, sweep1);
                }
            }
        }
        // Center layers icon
        using (var pen = new Pen(Col("CFDFDE"), 2.4f)) {
            pen.StartCap = pen.EndCap = LineCap.Round;
            pen.LineJoin = LineJoin.Round;
            g.DrawPolygon(pen, new PointF[] {
                new PointF(cx - 15, cy - 7.5f), new PointF(cx, cy - 15),
                new PointF(cx + 15, cy - 7.5f), new PointF(cx, cy)
            });
            g.DrawLines(pen, new PointF[] {
                new PointF(cx - 15, cy), new PointF(cx, cy + 7.5f), new PointF(cx + 15, cy)
            });
            g.DrawLines(pen, new PointF[] {
                new PointF(cx - 15, cy + 7.5f), new PointF(cx, cy + 15), new PointF(cx + 15, cy + 7.5f)
            });
        }
    }

    void DrawCacheGauge(float cx, float cy, float r, double ratio, Color accent) {
        using (var tp = new Pen(track, 4f)) g.DrawEllipse(tp, cx - r, cy - r, r * 2, r * 2);
        if (!double.IsNaN(ratio) && ratio > 0) {
            float sweep = (float)(Math.Min(1.0, ratio) * 352.0);
            using (var ap = new Pen(accent, 4f)) {
                ap.StartCap = ap.EndCap = LineCap.Round;
                g.DrawArc(ap, cx - r, cy - r, r * 2, r * 2, -84f, sweep);
            }
        }
        using (var cp = new Pen(accent, 2.3f)) {
            cp.StartCap = cp.EndCap = LineCap.Round;
            cp.LineJoin = LineJoin.Round;
            g.DrawLines(cp, new PointF[] {
                new PointF(cx - 5.54f, cy),
                new PointF(cx - 1.58f, cy + 3.96f),
                new PointF(cx + 5.54f, cy - 3.96f)
            });
        }
    }

    void Chart(Queue<float> samples, int x, int y, int w, int h, Color color) {
        var list = new List<PointF>();
        int count = samples.Count;
        int slots = Math.Max(30, count - 1);
        int index = slots + 1 - count;
        foreach (float n in samples) {
            if (float.IsNaN(n) || float.IsInfinity(n)) {
                list.Clear();
            } else {
                float clamped = Math.Max(0f, Math.Min(100f, n));
                float px = x + w * (index / (float)slots);
                float py = y + h - (clamped / 100f * h);
                list.Add(new PointF(px, py));
            }
            index++;
        }
        if (list.Count == 0) {
            Line(x, y + h - 2, x + w, y + h - 2, Tint(color, 45), 1.5f);
            return;
        }
        var end = list[list.Count - 1];
        if (list.Count > 1) {
            using (var fillPath = new GraphicsPath())
            using (var strokePath = new GraphicsPath()) {
                var pts = list.ToArray();
                strokePath.AddLines(pts);
                fillPath.AddLines(pts);
                fillPath.AddLine(end.X, y + h, list[0].X, y + h);
                fillPath.CloseFigure();
                using (var brush = new LinearGradientBrush(new Rectangle(x, y, Math.Max(1, w), Math.Max(2, h + 2)),
                    Tint(color, 60), Tint(color, 0), 90f)) {
                    g.FillPath(brush, fillPath);
                }
                using (var pen = new Pen(color, 2.4f)) {
                    pen.StartCap = pen.EndCap = LineCap.Round;
                    pen.LineJoin = LineJoin.Round;
                    g.DrawPath(pen, strokePath);
                }
            }
        }
        Dot(end.X, end.Y, 7f, Tint(color, 32));
        Dot(end.X, end.Y, 3.4f, color);
    }

    static DateTime Beijing(long t) { return DateTimeOffset.FromUnixTimeMilliseconds(t).UtcDateTime.AddHours(8); }
    static DateTime Now() { return DateTime.UtcNow.AddHours(8); }
    static string F(double n, string format, string unit) {
        return double.IsNaN(n) || double.IsInfinity(n) ? "—" : n.ToString(format, CultureInfo.InvariantCulture) + unit;
    }
    static string N(long n) { return n.ToString("N0", CultureInfo.InvariantCulture); }
    static string Bytes(double n) {
        if (double.IsNaN(n) || double.IsInfinity(n)) return "—";
        if (n >= 1073741824) return F(n / 1073741824, "0.00", " GB");
        if (n >= 1048576) return F(n / 1048576, "0.0", " MB");
        if (n >= 1024) return F(n / 1024, "0.0", " KB");
        return F(n, "0", " B");
    }
    static string Ratio(long n, long d) { return d <= 0 ? "—" : F(100.0 * n / d, "0.#", "%"); }
    static bool Current(Packet p) { return p != null && p.available && Beijing(p.at).Date == Now().Date; }
    static bool Expired(Limit l) { return l != null && l.reset.HasValue && l.reset.Value > 0 && Beijing(l.reset.Value) <= Now(); }
    static string Remaining(Limit l) {
        if (l == null) return "—";
        return Expired(l) ? "更新中" : F(Math.Max(0, Math.Min(100, l.pct)), "0.#", "%");
    }
    static string ClockAt(long? t) { return t.HasValue && t.Value > 0 ? Beijing(t.Value).ToString("MM/dd HH:mm", CultureInfo.InvariantCulture) : "未提供"; }
    static string Until(long? at) {
        if (!at.HasValue || at.Value <= 0) return "未提供";
        var diff = Beijing(at.Value) - Now();
        if (diff.TotalSeconds <= 0) return "已过，更新中";
        if (diff.TotalDays >= 1) return diff.Days + "天" + diff.Hours + "小时";
        if (diff.TotalHours >= 1) return diff.Hours + "小时" + diff.Minutes + "分";
        return Math.Max(1, (int)Math.Ceiling(diff.TotalMinutes)) + "分钟";
    }
    static string SyncAt(long value) {
        if (value <= 0) return "待同步";
        var at = Beijing(value);
        return (at.Date == Now().Date ? at.ToString("HH:mm", CultureInfo.InvariantCulture) : ClockAt(value)) + " 同步";
    }
    static string SyncClock(long value) {
        if (value <= 0) return "—";
        var at = Beijing(value);
        return at.Date == Now().Date ? at.ToString("HH:mm", CultureInfo.InvariantCulture) : ClockAt(value);
    }

    static readonly string[] sources = { "Codex", "Antigravity" };
    static readonly string[] geminiAccounts = { "Gemini Pro 大号", "Gemini Pro 小号" };
    readonly string[] dateOptions = { "今日", "近 7 天", "近 30 天", "全部" };
    static readonly Color[] colors = { teal, violet };
    int rangeIndex;

    Used Selected() {
        return Current(codex) && codex.ranges != null && codex.ranges.Length > rangeIndex ? codex.ranges[rangeIndex] : null;
    }

    void PaintBoard(Graphics graphics, bool hardwareOnly) {
        g = graphics;
        var L = CurrentLayout();
        if (scrollY > L.ScrollMax) scrollY = L.ScrollMax;
        if (scrollY < 0) scrollY = 0;

        var rootState = g.Save();
        if (Math.Abs(L.Scale - 1f) > 0.0005f) {
            g.ScaleTransform(L.Scale, L.Scale);
        }

        if (hardwareOnly && scrollY == 0 && activeSource < 0) {
            using (var fill = new SolidBrush(bg)) g.FillRectangle(fill, L.HardwareSection);
            HardwarePanel(L);
            g.Restore(rootState);
            return;
        }

        g.Clear(bg);
        var state = g.Save();
        if (scrollY > 0) g.TranslateTransform(0, -scrollY);

        DrawHeader(L);
        DrawAnnouncement(L);
        var u = Selected();
        if (activeSource >= 0) {
            DrawModels(u, L);
        } else {
            DrawOverview(u, L);
            DrawQuotaSection(L);
        }
        HardwarePanel(L);

        g.Restore(state);
        if (L.ScrollMax > 0) DrawScrollbar(L);
        g.Restore(rootState);
    }

    void DrawScrollbar(BoardLayout L) {
        int trackX = L.Width - 8;
        int trackH = L.Height - 16;
        if (trackH <= 20) return;
        float ratio = (float)L.Height / L.ContentHeight;
        int thumbH = Math.Max(36, (int)(trackH * ratio));
        int thumbY = 8 + (int)((trackH - thumbH) * (scrollY / (float)Math.Max(1, L.ScrollMax)));
        Box(trackX, 8, 4, trackH, 2, Tint(soft, 24));
        Box(trackX, thumbY, 4, thumbH, 2, Tint(soft, 110));
    }

    void DrawHeader(BoardLayout L) {
        float cy = L.HeaderH / 2f;
        DrawLogo(L.Pad - 2.5f, cy - 17f);
        float brandSize = L.Compact ? 24 : (L.Narrow ? 27 : 31);
        string brand = "用量看板";
        float brandX = L.Pad + 52;
        float brandW = MeasureW(brand, brandSize, true, false) + 8;
        T(brand, brandX, cy + 1, brandW, brandSize, white, true);

        float leftEnd = brandX + brandW;

        // Date & Clock
        var now = Now();
        if (!L.Narrow) {
            int dateRight = 700;
            T(now.ToString("M 月 d 日  ddd", CultureInfo.GetCultureInfo("zh-CN")), dateRight - 220, cy + 1, 220, 20, soft, false, 1);
            T(now.ToString("HH:mm", CultureInfo.InvariantCulture), dateRight + 25, cy + 1, 130, 34, white, true, 0, true);
        } else {
            float gap = L.HeaderBtns[0].X - leftEnd;
            string clock = now.ToString("HH:mm", CultureInfo.InvariantCulture);
            if (gap >= 210) {
                float clockW = MeasureW(clock, 26, true, true) + 6;
                float clockX = L.HeaderBtns[0].X - 18 - clockW;
                T(clock, clockX, cy + 1, clockW, 26, white, true, 0, true);
                string dateStr = now.ToString("M月d日 ddd", CultureInfo.GetCultureInfo("zh-CN"));
                TFit(dateStr, leftEnd + 12, cy + 1, clockX - leftEnd - 24, 17, 13, soft, false, 1);
            } else if (gap >= 76) {
                TFit(clock, leftEnd + 8, cy + 1, gap - 16, 24, 18, white, true, 2, true);
            }
        }

        // 0: 完整看板
        Rectangle r0 = L.HeaderBtns[0];
        if (hover == 0) Box(r0.X, r0.Y, r0.Width, r0.Height, 10, Tint(white, 14));
        if (focusedAction == 0) DrawFocusRing(r0, 10);
        Color c0 = hover == 0 ? white : soft;
        TFit("完整看板", r0.X + 6, r0.Y + r0.Height / 2f + 1, r0.Width - 28, L.Compact ? 16 : 19, 13, c0, false, 2);
        float ax = r0.Right - 20, ay = r0.Y + r0.Height / 2f;
        Line(ax, ay + 5f, ax + 10f, ay - 5f, c0, 2f);
        Line(ax + 1f, ay - 5f, ax + 10f, ay - 5f, c0, 2f);
        Line(ax + 10f, ay - 5f, ax + 10f, ay + 4f, c0, 2f);

        // 1: 置顶
        Rectangle r1 = L.HeaderBtns[1];
        if (TopMost) BoxBorder(r1.X, r1.Y, r1.Width, r1.Height, 10, hover == 1 ? Col("1B3B36") : pinBg, pinEdge);
        else if (hover == 1) Box(r1.X, r1.Y, r1.Width, r1.Height, 10, Tint(white, 14));
        if (focusedAction == 1) DrawFocusRing(r1, 10);
        Color pin = TopMost ? teal : (hover == 1 ? white : soft);
        float px = r1.X + (L.Compact ? 20 : 25), py = r1.Y + r1.Height / 2f;
        DrawPinIcon(px, py, pin);
        TFit(TopMost ? "已置顶" : "置顶", px + 15, py + 1, r1.Right - (px + 15) - 6, L.Compact ? 16 : 18, 13, pin, false, 0);

        // Separator before min/close
        int winSepX = L.HeaderBtns[2].X - 10;
        Line(winSepX, cy - 13, winSepX, cy + 13, Col("353A44"), 1f);

        // 2: Minimize
        Rectangle r2 = L.HeaderBtns[2];
        if (hover == 2) Box(r2.X, r2.Y, r2.Width, r2.Height, 10, Tint(white, 16));
        if (focusedAction == 2) DrawFocusRing(r2, 10);
        Line(r2.X + r2.Width / 2f - 8, r2.Y + r2.Height / 2f, r2.X + r2.Width / 2f + 8, r2.Y + r2.Height / 2f, hover == 2 ? white : soft, 1.9f);

        // 3: Close
        Rectangle r3 = L.HeaderBtns[3];
        if (hover == 3) Box(r3.X, r3.Y, r3.Width, r3.Height, 10, Col("A1414E"));
        if (focusedAction == 3) DrawFocusRing(r3, 10);
        float cx3 = r3.X + r3.Width / 2f, cy3 = r3.Y + r3.Height / 2f;
        Color c3 = hover == 3 ? white : soft;
        Line(cx3 - 7.5f, cy3 - 7.5f, cx3 + 7.5f, cy3 + 7.5f, c3, 1.9f);
        Line(cx3 + 7.5f, cy3 - 7.5f, cx3 - 7.5f, cy3 + 7.5f, c3, 1.9f);
    }

    void DrawPinIcon(float cx, float cy, Color c) {
        using (var pen = new Pen(c, 1.8f)) {
            pen.StartCap = pen.EndCap = LineCap.Round;
            pen.LineJoin = LineJoin.Round;
            g.DrawLine(pen, cx - 4.58f, cy - 8.25f, cx + 4.58f, cy - 8.25f);
            g.DrawLines(pen, new PointF[] {
                new PointF(cx - 3.67f, cy - 8.25f),
                new PointF(cx - 3.67f, cy - 1.83f),
                new PointF(cx - 6.42f, cy + 1.83f),
                new PointF(cx - 6.42f, cy + 2.75f),
                new PointF(cx + 6.42f, cy + 2.75f),
                new PointF(cx + 6.42f, cy + 1.83f),
                new PointF(cx + 3.67f, cy - 1.83f),
                new PointF(cx + 3.67f, cy - 8.25f)
            });
            g.DrawLine(pen, cx, cy + 2.75f, cx, cy + 8.25f);
        }
    }

    void DrawDateSelector(BoardLayout L) {
        BoxBorder(L.DatePillRect.X, L.DatePillRect.Y, L.DatePillRect.Width, L.DatePillRect.Height, 12, pillBg, pillEdge);
        for (int i = 0; i < 4; i++) {
            Rectangle r = L.DateBtns[i];
            bool active = i == rangeIndex;
            bool hot = hover == 6 + i;
            if (active) BoxBorder(r.X, r.Y, r.Width, r.Height, 9, pillActiveBg, pillActiveEdge);
            else if (hot) Box(r.X, r.Y, r.Width, r.Height, 9, Tint(white, 14));
            if (focusedAction == 6 + i) DrawFocusRing(r, 9);
            TFit(dateOptions[i], r.X + 2, r.Y + r.Height / 2f + 1, r.Width - 4, L.Narrow ? 15 : 18, 12,
                active ? white : soft, active, 2);
        }
    }

    void DrawOverview(Used u, BoardLayout L) {
        var total = DisplayTotal(u);
        var row0 = SourceTotal(u, 0);
        var row1 = SourceTotal(u, 1);
        DrawHeroCard(L.OverviewRect);

        int lx = L.OverviewRect.X + (L.Narrow ? 20 : 32);
        int topY = L.OverviewRect.Y;

        if (!L.OverviewStacked) {
            Line(L.OverviewSplitX, topY + 30, L.OverviewSplitX, L.OverviewRect.Bottom - 31, divider, 1f);
            int leftW = L.OverviewSplitX - lx - 18;

            float uTitleW = MeasureW("Token 总量", 23, true, false) + 4;
            T("Token 总量", lx, topY + 42, uTitleW, 23, white, true);
            SectionHealth uh = UsageHealth();
            float uLampX = lx + uTitleW + 10;
            DrawHealthLamp(uLampX, topY + 42, uh);
            float uAfterX = uLampX + 12;
            if (uh == SectionHealth.Fail || uh == SectionHealth.Warn) {
                string uLabel = uh == SectionHealth.Fail ? "同步失败" : "部分异常";
                Color uCol = uh == SectionHealth.Fail ? Col("F87171") : gold;
                float uLblW = MeasureW(uLabel, 14.5f, true, false) + 4;
                TFit(uLabel, uAfterX, topY + 42, Math.Max(40, Math.Min(uLblW, L.UsageRefreshBtn.X - uAfterX - 100)), 14.5f, 12.5f, uCol, true, 0);
                uAfterX += uLblW + 6;
            }
            string usageStatus = UsageStatusText();
            TFit(usageStatus, uAfterX, topY + 42, Math.Max(80, L.UsageRefreshBtn.X - uAfterX - 8), 16, 13, soft, false, 1);
            DrawSectionRefreshBtn(L.UsageRefreshBtn, RefreshUsageAction);
            string totalText = total == null ? "—" : N(total.total);
            TFit(totalText, lx - 4, topY + 101, leftW + 8, 61, 36, white, true, 0, true);

            double s0 = (total != null && total.total > 0 && row0 != null) ? (double)row0.total / total.total : 0;
            double s1 = (total != null && total.total > 0 && row1 != null) ? (double)row1.total / total.total : 0;
            DrawDonut(lx + 66, topY + 224, 54, 13, s0, s1);

            int legX = lx + 167;
            int legRight = L.OverviewSplitX - 34;
            Dot(legX, topY + 203, 5.5f, teal);
            T("Codex", legX + 16, topY + 203, 120, 21, soft, false, 0, true);
            string p0 = total == null ? "—" : row0 == null ? "0%" : Share(row0.total, total.total);
            TFit(p0, legX + 100, topY + 203, Math.Max(70, legRight - legX - 100), 23, 17, teal, true, 1, true);

            Dot(legX, topY + 248, 5.5f, violet);
            T("Antigravity", legX + 16, topY + 248, 126, 21, soft, false, 0, true);
            string p1 = total == null ? "—" : row1 == null ? "0%" : Share(row1.total, total.total);
            TFit(p1, legX + 132, topY + 248, Math.Max(70, legRight - legX - 132), 23, 17, violet, true, 1, true);

            // Right side: Cache hit rate + Date selector
            double hitRatio = (total != null && total.cached.HasValue && total.input > 0) ? (double)total.cached.Value / total.input : double.NaN;
            int gaugeCx = L.OverviewSplitX + 54;
            int gaugeCy = topY + 48;
            DrawCacheGauge(gaugeCx, gaugeCy, 17, hitRatio, teal);
            T("缓存命中率", gaugeCx + 32, gaugeCy + 1, 118, 20, soft);
            string hitText = (total == null || !total.cached.HasValue) ? "—" : Ratio(total.cached.Value, total.input);
            TFit(hitText, gaugeCx + 152, gaugeCy + 1, L.DatePillRect.X - (gaugeCx + 152) - 14, 31, 22, teal, true, 0, true);

            DrawDateSelector(L);
        } else {
            // Stacked narrow overview: top summary + date pill, bottom channel table
            float uTitleW = MeasureW("Token 总量", 20, true, false) + 4;
            T("Token 总量", lx, topY + 37, uTitleW, 20, white, true);
            SectionHealth uh = UsageHealth();
            float uLampX = lx + uTitleW + 9;
            DrawHealthLamp(uLampX, topY + 37, uh);
            if (uh == SectionHealth.Fail || uh == SectionHealth.Warn) {
                string uLabel = uh == SectionHealth.Fail ? "同步失败" : "部分异常";
                Color uCol = uh == SectionHealth.Fail ? Col("F87171") : gold;
                TFit(uLabel, uLampX + 11, topY + 37, Math.Max(40, L.UsageRefreshBtn.X - (uLampX + 11) - 6), 13.5f, 12f, uCol, true, 0);
            }
            DrawSectionRefreshBtn(L.UsageRefreshBtn, RefreshUsageAction);
            DrawDateSelector(L);
            TFit(UsageStatusText(), lx, topY + 62, Math.Max(120, L.OverviewRect.Right - 20 - lx), 14, 12, soft, false, 0);

            string totalText = total == null ? "—" : N(total.total);
            double hitRatio = (total != null && total.cached.HasValue && total.input > 0) ? (double)total.cached.Value / total.input : double.NaN;
            string hitText = (total == null || !total.cached.HasValue) ? "—" : Ratio(total.cached.Value, total.input);

            if (L.Compact) {
                int rightHitW = 162;
                TFit(totalText, lx - 2, topY + 94, L.OverviewRect.Width - 40 - rightHitW, 40, 26, white, true, 0, true);
                int hx = L.OverviewRect.Right - 20 - rightHitW;
                DrawCacheGauge(hx + 16, topY + 94, 14, hitRatio, teal);
                T("缓存命中率", hx + 38, topY + 80, 120, 15, soft);
                TFit(hitText, hx + 38, topY + 106, 120, 22, 16, teal, true, 0, true);

                double s0 = (total != null && total.total > 0 && row0 != null) ? (double)row0.total / total.total : 0;
                double s1 = (total != null && total.total > 0 && row1 != null) ? (double)row1.total / total.total : 0;
                DrawDonut(lx + 42, topY + 176, 35, 9, s0, s1);

                int legX = lx + 104;
                int legR = L.OverviewRect.Right - 24;
                Dot(legX, topY + 160, 5, teal);
                T("Codex", legX + 14, topY + 160, 110, 18, soft, false, 0, true);
                TFit(total == null ? "—" : row0 == null ? "0%" : Share(row0.total, total.total), legX + 124, topY + 160, Math.Max(70, legR - legX - 124), 19, 15, teal, true, 1, true);

                Dot(legX, topY + 192, 5, violet);
                T("Antigravity", legX + 14, topY + 192, 120, 18, soft, false, 0, true);
                TFit(total == null ? "—" : row1 == null ? "0%" : Share(row1.total, total.total), legX + 134, topY + 192, Math.Max(70, legR - legX - 134), 19, 15, violet, true, 1, true);

                Line(L.TableLeft, topY + 232, L.TableRight, topY + 232, divider, 1f);
            } else {
                TFit(totalText, lx - 2, topY + 88, L.OverviewRect.Width - 44, 46, 30, white, true, 0, true);

                double s0 = (total != null && total.total > 0 && row0 != null) ? (double)row0.total / total.total : 0;
                double s1 = (total != null && total.total > 0 && row1 != null) ? (double)row1.total / total.total : 0;
                DrawDonut(lx + 46, topY + 174, 38, 10, s0, s1);

                int legX = lx + 114;
                Dot(legX, topY + 158, 5, teal);
                T("Codex", legX + 14, topY + 158, 100, 18, soft, false, 0, true);
                TFit(total == null ? "—" : row0 == null ? "0%" : Share(row0.total, total.total), legX + 118, topY + 158, 84, 19, 15, teal, true, 1, true);

                Dot(legX, topY + 190, 5, violet);
                T("Antigravity", legX + 14, topY + 190, 112, 18, soft, false, 0, true);
                TFit(total == null ? "—" : row1 == null ? "0%" : Share(row1.total, total.total), legX + 118, topY + 190, 84, 19, 15, violet, true, 1, true);

                int cacheX = Math.Max(legX + 230, L.OverviewRect.Right - 210);
                DrawCacheGauge(cacheX, topY + 174, 15, hitRatio, teal);
                T("缓存命中率", cacheX + 26, topY + 160, 110, 16, soft);
                TFit(hitText, cacheX + 26, topY + 188, 120, 24, 18, teal, true, 0, true);

                Line(L.TableLeft, topY + 226, L.TableRight, topY + 226, divider, 1f);
            }
        }

        DrawChannelTable(u, L);
    }

    void DrawChannelTable(Used u, BoardLayout L) {
        int tl = L.TableLeft;
        int tr = L.TableRight;
        int tw = tr - tl;

        int nameW = 162;
        int remW = tw - nameW;
        bool showInOut = !L.Narrow || remW >= 440;

        int consX, consW, inX = 0, inW = 0, outX = 0, outW = 0, hitX, hitW;
        if (!L.Narrow) {
            // Exact 1440 reference columns
            consX = 695; consW = 184;
            inX = 890; inW = 180;
            outX = 1080; outW = 135;
            hitX = 1230; hitW = 140;
        } else if (showInOut) {
            hitW = Math.Max(96, remW * 20 / 100);
            outW = Math.Max(92, remW * 22 / 100);
            inW = Math.Max(118, remW * 28 / 100);
            consW = Math.Max(120, remW - hitW - outW - inW);
            consX = tl + nameW;
            inX = consX + consW;
            outX = inX + inW;
            hitX = outX + outW;
        } else {
            // Compact 3-column table: 渠道 / 消耗量 / 缓存命中率 (zero overlap)
            hitW = Math.Max(108, remW * 36 / 100);
            consW = Math.Max(140, remW - hitW);
            consX = tl + nameW;
            hitX = consX + consW;
        }

        int hy = L.TableHeaderY - 5;
        T("渠道", tl, hy, nameW, 18, muted);
        T("消耗量", consX, hy, consW, 18, muted, false, 1);
        if (showInOut) {
            T("输入", inX, hy, inW, 18, muted, false, 1);
            T("输出", outX, hy, outW, 18, muted, false, 1);
        }
        T("缓存命中率", hitX, hy, hitW, 18, muted, false, 1);
        Line(tl, L.TableDividerY + 0.5f, tr, L.TableDividerY + 0.5f, divider, 1f);

        for (int i = 0; i < 2; i++) {
            var row = SourceTotal(u, i);
            Rectangle rr = L.ChannelRows[i];
            int action = i == 0 ? CodexAction : AntigravityAction;
            Color c = colors[i];
            bool hot = hover == action;
            if (hot) Box(rr.X, rr.Y + 4, rr.Width, rr.Height - 8, 10, Tint(c, 18));
            if (focusedAction == action) DrawFocusRing(new Rectangle(rr.X, rr.Y + 4, rr.Width, rr.Height - 8), 10);

            float cy = rr.Y + rr.Height / 2f;
            Dot(tl + 6, cy, 5f, c);
            float nameSize = L.Compact ? 19 : 21;
            float nmW = MeasureW(sources[i], nameSize, true, true);
            T(sources[i], tl + 22, cy, nmW + 6, nameSize, white, true, 0, true);
            DrawChevron(tl + 22 + nmW + 10, cy, 4.25f, hot ? c : muted, 1.8f);

            if (row == null) {
                T("暂无记录", consX, cy, consW, 17, muted, false, 1);
                if (showInOut) {
                    T("—", inX, cy, inW, 18, muted, false, 1, true);
                    T("—", outX, cy, outW, 18, muted, false, 1, true);
                }
                T("—", hitX, cy, hitW, 18, muted, false, 1, true);
            } else {
                TFit(N(row.total), consX + 4, cy, consW - 4, L.Narrow ? 20 : 23, 14, white, true, 1, true);
                if (showInOut) {
                    TFit(N(row.input), inX + 4, cy, inW - 4, L.Narrow ? 18 : 21, 13, soft, false, 1, true);
                    TFit(N(row.output), outX + 4, cy, outW - 4, L.Narrow ? 18 : 21, 13, soft, false, 1, true);
                }
                string hitStr = (row.cached.HasValue && row.input > 0) ? Ratio(row.cached.Value, row.input) : "—";
                TFit(hitStr, hitX + 4, cy, hitW - 4, L.Narrow ? 19 : 21, 14, white, true, 1, true);
            }

            if (i == 0) Line(tl, rr.Bottom + 0.5f, tr, rr.Bottom + 0.5f, divider, 1f);
        }
    }

    void HardwarePanel(BoardLayout L) {
        int ty = L.HwTitleY + 32;
        int lx = L.Pad;
        int rx = L.Width - L.Pad;

        float titleSize = L.Compact ? 22 : 25;
        float titleW = MeasureW("本机性能", titleSize, true, false) + 6;
        T("本机性能", lx + 2, ty, titleW, titleSize, white, true);

        float dotX = lx + 2 + titleW + 16;
        SectionHealth hh = HwHealth();
        DrawHealthLamp(dotX, ty, hh);
        string statusText = hh == SectionHealth.Fail ? "采样异常" : "每 2 秒更新";
        Color statusColor = hh == SectionHealth.Fail ? Col("F87171") : muted;
        float statusW = MeasureW(statusText, L.Compact ? 16 : 18, false, false) + 6;
        T(statusText, dotX + 14, ty, statusW, L.Compact ? 16 : 18, statusColor);
        float leftEnd = dotX + 14 + statusW;

        if (!L.Narrow && Current(worker)) {
            float sepX = leftEnd + 18;
            Line(sepX, ty - 10, sepX, ty + 10, dividerSoft, 1f);
            T("GemLatch  今日 " + N(worker.count) + " 单  ·  成功率 " + Ratio(worker.success, worker.count),
                sepX + 26, ty, 420, 18, soft);
        }

        // Network down / up speeds (left of HwRefreshBtn to avoid overlap)
        float netSize = L.Compact ? 15 : 19;
        string downStr = double.IsNaN(hw.down) ? "—" : Bytes(hw.down) + "/s";
        string upStr = double.IsNaN(hw.up) ? "—" : Bytes(hw.up) + "/s";
        if (!L.Narrow) {
            DrawNetArrow(1071, ty, true, teal);
            T(downStr, 1089, ty, 136, 19, soft, true, 0, true);
            DrawNetArrow(1236, ty, false, blue);
            T(upStr, 1254, ty, 104, 19, soft, true, 0, true);
        } else {
            float upW = MeasureW(upStr, netSize, true, true) + 4;
            float downW = MeasureW(downStr, netSize, true, true) + 4;
            float upX = L.HwRefreshBtn.X - 12 - upW;
            float upArrowX = upX - 14;
            float downX = upArrowX - 18 - downW;
            float downArrowX = downX - 14;
            if (downArrowX > leftEnd + 14) {
                DrawNetArrow(downArrowX, ty, true, teal);
                T(downStr, downX, ty, upArrowX - downX - 6, netSize, soft, true, 0, true);
                DrawNetArrow(upArrowX, ty, false, blue);
                T(upStr, upX, ty, upW + 4, netSize, soft, true, 0, true);
            }
        }
        DrawSectionRefreshBtn(L.HwRefreshBtn, RefreshHwAction);

        DrawLoadCard(L.HwCards[0], true);
        DrawMemoryCard(L.HwCards[1], true);
        DrawLoadCard(L.HwCards[2], false);
        DrawMemoryCard(L.HwCards[3], false);
    }

    void DrawNetArrow(float cx, float cy, bool down, Color c) {
        using (var pen = new Pen(c, 2f)) {
            pen.StartCap = pen.EndCap = LineCap.Round;
            pen.LineJoin = LineJoin.Round;
            if (down) {
                g.DrawLine(pen, cx, cy - 7.5f, cx, cy + 7.5f);
                g.DrawLines(pen, new PointF[] { new PointF(cx - 5.25f, cy + 2.25f), new PointF(cx, cy + 7.5f), new PointF(cx + 5.25f, cy + 2.25f) });
            } else {
                g.DrawLine(pen, cx, cy + 7.5f, cx, cy - 7.5f);
                g.DrawLines(pen, new PointF[] { new PointF(cx - 5.25f, cy - 2.25f), new PointF(cx, cy - 7.5f), new PointF(cx + 5.25f, cy - 2.25f) });
            }
        }
    }

    void DrawLoadCard(Rectangle r, bool cpu) {
        double temp = cpu ? hw.cpuTemp : hw.gpuTemp;
        Color c = cpu ? teal : violet;
        BoxBorder(r.X, r.Y, r.Width, r.Height, 20, panel, edge);

        int pad = r.Width < 290 ? 18 : 22;
        DrawHwIcon(r.X + pad + 12, r.Y + 35, cpu ? 0 : 2);
        T(cpu ? "处理器" : "显卡", r.X + pad + 34, r.Y + 35, 90, 20, soft);
        TFit(F(temp, "0", " °C"), r.Right - pad - 92, r.Y + 35, 92, 20, 15, temp >= 85 ? gold : c, true, 1, true);

        string pctStr = F(cpu ? hw.cpu : hw.gpu, "0.#", "%");
        float valSize = r.Width < 290 ? 31 : 38;
        float valW = MeasureW(pctStr, valSize, true, true) + 6;
        T(pctStr, r.X + pad, r.Y + 91, valW, valSize, white, true, 0, true);

        string sub = (cpu ? F(hw.cpuClock / 1000.0, "0.00", " GHz") : F(hw.gpuClock, "0", " MHz")) + " · " + F(cpu ? hw.cpuW : hw.gpuW, "0.#", " W");
        float subX = r.X + pad + valW + 6;
        float subW = r.Right - pad - subX;
        if (subW >= 68) {
            TFit(sub, subX, r.Y + 94, subW, 17, 13, muted, false, 1, true);
        }

        int chartTop = r.Y + 118;
        int chartBottom = r.Bottom - (r.Height >= 200 ? 22 : 14);
        Chart(cpu ? hw.cpuLine : hw.gpuLine, r.X + pad, chartTop, Math.Max(60, r.Width - pad * 2), Math.Max(26, chartBottom - chartTop), c);
    }

    void DrawMemoryCard(Rectangle r, bool main) {
        double used = main ? hw.ram : hw.vram;
        double total = main ? hw.ramMax : hw.vramMax;
        double ratio = (!double.IsNaN(used) && !double.IsNaN(total) && total > 0) ? used / total : double.NaN;
        BoxBorder(r.X, r.Y, r.Width, r.Height, 20, panel, edge);

        int pad = r.Width < 290 ? 18 : 22;
        DrawHwIcon(r.X + pad + 12, r.Y + 35, main ? 1 : 3);
        T(main ? "内存" : "显存", r.X + pad + 34, r.Y + 35, 90, 20, soft);
        TFit(F(ratio * 100.0, "0.#", "%"), r.Right - pad - 92, r.Y + 35, 92, 20, 15, blue, true, 1, true);

        string usedStr = F(used, "0.0", "");
        float valSize = r.Width < 290 ? 31 : 38;
        float usedW = MeasureW(usedStr, valSize, true, true) + 6;
        T(usedStr, r.X + pad, r.Y + 91, usedW, valSize, white, true, 0, true);

        float totX = r.X + pad + usedW + 4;
        float totW = Math.Max(60, r.Right - pad - totX);
        TFit("/ " + F(total, "0.#", " GB"), totX, r.Y + 94, totW, r.Width < 290 ? 19 : 23, 14, soft, false, 0, true);

        int barH = r.Height >= 200 ? 10 : 9;
        int barY = r.Bottom - (r.Height >= 200 ? 52 : 36);
        Progress(r.X + pad, barY, Math.Max(60, r.Width - pad * 2), barH, ratio, blue);
    }

    void DrawHwIcon(float cx, float cy, int kind) {
        using (var pen = new Pen(soft, 1.7f)) {
            pen.StartCap = pen.EndCap = LineCap.Round;
            pen.LineJoin = LineJoin.Round;
            if (kind == 0) { // CPU
                g.DrawRectangle(pen, cx - 7, cy - 7, 14, 14);
                g.DrawRectangle(pen, cx - 3, cy - 3, 6, 6);
                g.DrawLine(pen, cx - 3, cy - 10, cx - 3, cy - 7); g.DrawLine(pen, cx + 3, cy - 10, cx + 3, cy - 7);
                g.DrawLine(pen, cx - 3, cy + 7, cx - 3, cy + 10); g.DrawLine(pen, cx + 3, cy + 7, cx + 3, cy + 10);
                g.DrawLine(pen, cx - 10, cy - 3, cx - 7, cy - 3); g.DrawLine(pen, cx - 10, cy + 3, cx - 7, cy + 3);
                g.DrawLine(pen, cx + 7, cy - 3, cx + 10, cy - 3); g.DrawLine(pen, cx + 7, cy + 3, cx + 10, cy + 3);
            } else if (kind == 1) { // RAM
                g.DrawRectangle(pen, cx - 10, cy - 6, 20, 10);
                for (int i = -6; i <= 6; i += 4) g.DrawLine(pen, cx + i, cy - 2, cx + i, cy);
                for (int i = -7; i <= 5; i += 4) g.DrawLine(pen, cx + i, cy + 4, cx + i, cy + 7);
            } else if (kind == 2) { // GPU
                g.DrawRectangle(pen, cx - 9, cy - 7, 19, 12);
                g.DrawEllipse(pen, cx - 5, cy - 4, 6, 6);
                g.DrawLines(pen, new PointF[] { new PointF(cx - 11, cy - 9), new PointF(cx - 9, cy - 9), new PointF(cx - 9, cy + 8) });
                g.DrawLines(pen, new PointF[] { new PointF(cx - 5, cy + 5), new PointF(cx - 5, cy + 8), new PointF(cx + 4, cy + 8), new PointF(cx + 4, cy + 5) });
                g.DrawLine(pen, cx + 5, cy - 3, cx + 7, cy - 3); g.DrawLine(pen, cx + 5, cy + 1, cx + 7, cy + 1);
            } else { // VRAM
                g.DrawRectangle(pen, cx - 8, cy - 9, 16, 7);
                g.DrawRectangle(pen, cx - 8, cy + 2, 16, 7);
                g.DrawLine(pen, cx - 5, cy - 5.5f, cx - 4, cy - 5.5f);
                g.DrawLine(pen, cx - 5, cy + 5.5f, cx - 4, cy + 5.5f);
            }
        }
    }

    internal static string FormatCountdown(DateTime dueUtc, DateTime nowUtc, bool isBusy) {
        if (isBusy || dueUtc == DateTime.MinValue) return "刷新中";
        int secs = (int)Math.Ceiling((dueUtc - nowUtc).TotalSeconds);
        if (secs <= 0) return "刷新中";
        return secs + "秒后";
    }

    internal static string FormatSyncCountdown(long lastAtMs, DateTime nowBJ) {
        if (lastAtMs <= 0) return "等待同步";
        DateTime lastBJ = Beijing(lastAtMs);
        string clock = lastBJ.ToString("HH:mm", CultureInfo.InvariantCulture);
        double elapsedSec = (nowBJ - lastBJ).TotalSeconds;
        if (elapsedSec >= 900.0) return clock + " · 待同步";
        int remSec = (int)Math.Ceiling(900.0 - Math.Max(0.0, elapsedSec));
        return clock + " · 约" + remSec + "秒后";
    }

    string UsageStatusText() {
        string clk = (codex != null && codex.at > 0) ? Beijing(codex.at).ToString("HH:mm", CultureInfo.InvariantCulture) : Now().ToString("HH:mm", CultureInfo.InvariantCulture);
        bool isBusy = busy && (activeRefreshAction == RefreshUsageAction || activeRefreshAction == -1);
        return clk + " · " + FormatCountdown(quickDue, DateTime.UtcNow, isBusy);
    }

    string QuotaStatusText() {
        long bestAt = 0;
        if (agy != null && agy.balance != null && agy.balance.at > bestAt) bestAt = agy.balance.at;
        if (codex != null && codex.limits != null && codex.limits.five != null && codex.limits.five.at > bestAt) bestAt = codex.limits.five.at;
        if (codex != null && codex.at > bestAt) bestAt = codex.at;
        string clk = bestAt > 0 ? Beijing(bestAt).ToString("HH:mm", CultureInfo.InvariantCulture) : "—";
        bool isBusy = busy && (activeRefreshAction == RefreshQuotaAction || activeRefreshAction == -1);
        return clk + " · " + FormatCountdown(fullDue, DateTime.UtcNow, isBusy);
    }

    void DrawSectionRefreshBtn(Rectangle r, int action) {
        if (r.IsEmpty || r.Width <= 0 || r.Height <= 0) return;
        bool spinning = busy && (activeRefreshAction == action || activeRefreshAction == -1);
        bool hot = hover == action;
        Color bgCol = hot ? Col("242E3D") : Col("1A212C");
        Color borderCol = spinning ? teal : (hot ? Col("4A5A70") : edge);
        BoxBorder(r.X, r.Y, r.Width, r.Height, 9, bgCol, borderCol);
        if (focusedAction == action) DrawFocusRing(r, 9);
        Color ink = spinning ? teal : (hot ? white : soft);
        float cx = r.X + r.Width / 2f;
        float cy = r.Y + r.Height / 2f;
        float rad = Math.Min(r.Width, r.Height) * 0.23f;
        using (var pen = new Pen(ink, 2f)) {
            pen.StartCap = pen.EndCap = LineCap.Round;
            pen.LineJoin = LineJoin.Round;
            g.DrawArc(pen, cx - rad, cy - rad, rad * 2, rad * 2, -135, 290);
            float ax = cx + rad * 0.65f;
            float ay = cy - rad * 0.72f;
            g.DrawLines(pen, new PointF[] {
                new PointF(ax - 4.8f, ay + 0.4f),
                new PointF(ax + 0.4f, ay + 1.4f),
                new PointF(ax + 0.4f, ay - 3.8f)
            });
        }
    }

    internal SectionHealth UsageHealth() {
        if (busy && (activeRefreshAction == RefreshUsageAction || activeRefreshAction == -1)) return SectionHealth.Busy;
        if (error || codex == null || !codex.available) return SectionHealth.Fail;
        if (codex.state != "ok") return SectionHealth.Warn;
        return SectionHealth.Ok;
    }

    internal SectionHealth QuotaHealth() {
        if (busy && (activeRefreshAction == RefreshQuotaAction || activeRefreshAction == -1)) return SectionHealth.Busy;
        if (error || codex == null || !codex.available || agy == null || !agy.available) return SectionHealth.Fail;
        if (agy.stale || agy.state != "ok") return SectionHealth.Warn;
        return SectionHealth.Ok;
    }

    internal SectionHealth GoogleHealth(DateTime nowBJ) {
        if (busy && (activeRefreshAction == RefreshGoogleAction || activeRefreshAction == -1)) return SectionHealth.Busy;
        if (error) return SectionHealth.Fail;
        long lastAt = 0;
        if (codex != null) {
            if (codex.mainWeb != null && codex.mainWeb.at > lastAt) lastAt = codex.mainWeb.at;
            if (codex.smallWeb != null && codex.smallWeb.at > lastAt) lastAt = codex.smallWeb.at;
            if (codex.flow != null && codex.flow.at > lastAt) lastAt = codex.flow.at;
        }
        if (lastAt <= 0 || (nowBJ - Beijing(lastAt)).TotalMinutes > 20.0) return SectionHealth.Warn;
        return SectionHealth.Ok;
    }

    internal SectionHealth HwHealth() {
        if (!hw.live) return SectionHealth.Fail;
        if (busy && activeRefreshAction == RefreshHwAction) return SectionHealth.Busy;
        return SectionHealth.Ok;
    }

    void DrawHealthLamp(float cx, float cy, SectionHealth h) {
        if (h == SectionHealth.Ok) {
            Dot(cx, cy, 4.5f, teal);
        } else if (h == SectionHealth.Busy) {
            Dot(cx, cy, 8.5f, Tint(blue, 42));
            Dot(cx, cy, 4.5f, blue);
        } else if (h == SectionHealth.Warn) {
            Dot(cx, cy, 8.5f, Tint(gold, 42));
            Dot(cx, cy, 4.5f, gold);
        } else {
            Color failCol = Col("F87171");
            Dot(cx, cy, 8.5f, Tint(failCol, 48));
            Dot(cx, cy, 4.5f, failCol);
        }
    }
}

internal enum SectionHealth { Ok, Busy, Warn, Fail }

