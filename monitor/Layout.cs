using System;
using System.Drawing;

internal struct BoardLayout {
    public int ClientWidth;
    public int ClientHeight;
    public int Width;       // Logical width
    public int Height;      // Logical viewport height
    public float Scale;     // Uniform render/hit scale (Client = Logical * Scale)
    public int Pad;
    public int Gap;
    public bool Narrow;
    public bool Compact;    // LogicalWidth < 680
    public int ContentHeight;
    public int ScrollMax;   // In logical pixels

    // Sections
    public int HeaderH;
    public Rectangle NoticeRect;
    public Rectangle OverviewRect;
    public int OverviewSplitX;
    public bool OverviewStacked;

    // Date segmented control
    public Rectangle DatePillRect;
    public Rectangle[] DateBtns;

    // Channel rows in Overview (0=Codex, 1=Antigravity)
    public Rectangle[] ChannelRows;
    public int TableHeaderY;
    public int TableDividerY;
    public int TableLeft;
    public int TableRight;

    // Models view controls
    public Rectangle ModelCardRect;
    public Rectangle CodexTab;
    public Rectangle AgTab;
    public Rectangle ReturnBtn;
    public Rectangle PrevBtn;
    public Rectangle NextBtn;

    // Quota & Google Usage cards
    public Rectangle QuotaCard;
    public Rectangle GoogleCard;
    public Rectangle ResetDetailBtn;
    public Rectangle[] QuotaRows; // 0=Codex, 1=Antigravity
    public Rectangle[] GoogleRows; // 0=Main, 1=Small, 2=Flow

    // Hardware section
    public Rectangle HardwareSection;
    public int HwTitleY;
    public Rectangle[] HwCards; // 0=CPU, 1=RAM, 2=GPU, 3=VRAM

    // Footer
    public int FooterTop;
    public int FooterH;
    public Rectangle RefreshBtn;

    // Section refresh buttons
    public Rectangle UsageRefreshBtn;
    public Rectangle QuotaRefreshBtn;
    public Rectangle GoogleRefreshBtn;
    public Rectangle HwRefreshBtn;

    // Header buttons (0=dashboard, 1=pin, 2=min, 3=close)
    public Rectangle[] HeaderBtns;

    public static BoardLayout Compute(int clientWidth, int clientHeight, bool modelsView) {
        var L = new BoardLayout();
        L.ClientWidth = Math.Max(320, clientWidth);
        L.ClientHeight = Math.Max(260, clientHeight);
        L.DateBtns = new Rectangle[4];
        L.ChannelRows = new Rectangle[2];
        L.QuotaRows = new Rectangle[2];
        L.GoogleRows = new Rectangle[3];
        L.HwCards = new Rectangle[4];
        L.HeaderBtns = new Rectangle[4];

        if (L.ClientWidth >= 1020) {
            // Wide desktop mode: exact 1440 logical layout with uniform scaling
            L.Width = 1440;
            L.Scale = L.ClientWidth / 1440f;
            L.Height = (int)Math.Ceiling(L.ClientHeight / L.Scale);
            L.Narrow = false;
            L.Compact = false;
            ComputeReference1440(ref L, modelsView);
        } else {
            // Narrow reflow mode: 1:1 down to 540px, uniform scale below 540px
            L.Narrow = true;
            if (L.ClientWidth < 540) {
                L.Width = 540;
                L.Scale = L.ClientWidth / 540f;
            } else {
                L.Width = L.ClientWidth;
                L.Scale = 1f;
            }
            L.Height = (int)Math.Ceiling(L.ClientHeight / L.Scale);
            L.Compact = L.Width < 680;
            ComputeNarrow(ref L, modelsView);
        }
        L.ScrollMax = Math.Max(0, L.ContentHeight - L.Height);
        return L;
    }

    public Rectangle ToClientRect(Rectangle logicalRect, int scrollLogicalY) {
        int x = (int)Math.Floor(logicalRect.X * Scale);
        int y = (int)Math.Floor((logicalRect.Y - scrollLogicalY) * Scale);
        int r = (int)Math.Ceiling(logicalRect.Right * Scale);
        int b = (int)Math.Ceiling((logicalRect.Bottom - scrollLogicalY) * Scale);
        return new Rectangle(x, y, Math.Max(1, r - x), Math.Max(1, b - y));
    }

    static void ComputeReference1440(ref BoardLayout L, bool modelsView) {
        L.Pad = 36;
        L.Gap = 20;
        L.HeaderH = 96;
        L.HeaderBtns[0] = new Rectangle(1004, 26, 126, 44);
        L.HeaderBtns[1] = new Rectangle(1148, 26, 122, 44);
        L.HeaderBtns[2] = new Rectangle(1312, 26, 46, 44);
        L.HeaderBtns[3] = new Rectangle(1366, 26, 46, 44);

        L.NoticeRect = new Rectangle(36, 96, 1368, 62);

        if (modelsView) {
            L.OverviewRect = new Rectangle(36, 178, 1368, 686);
            L.ModelCardRect = L.OverviewRect;
            L.DatePillRect = new Rectangle(986, 202, 388, 48);
            L.DateBtns[0] = new Rectangle(990, 206, 91, 40);
            L.DateBtns[1] = new Rectangle(1081, 206, 95, 40);
            L.DateBtns[2] = new Rectangle(1176, 206, 110, 40);
            L.DateBtns[3] = new Rectangle(1286, 206, 84, 40);

            L.CodexTab = new Rectangle(66, 282, 132, 42);
            L.AgTab = new Rectangle(208, 282, 168, 42);
            L.UsageRefreshBtn = new Rectangle(1178, 285, 36, 36);
            L.ReturnBtn = new Rectangle(1224, 282, 150, 42);
            L.PrevBtn = new Rectangle(1018, 764, 118, 42);
            L.NextBtn = new Rectangle(1254, 764, 120, 42);
        } else {
            L.OverviewRect = new Rectangle(36, 178, 1368, 320);
            L.OverviewSplitX = 488;
            L.OverviewStacked = false;
            L.UsageRefreshBtn = new Rectangle(430, 204, 34, 34);
            L.DatePillRect = new Rectangle(986, 202, 388, 48);
            L.DateBtns[0] = new Rectangle(990, 206, 91, 40);
            L.DateBtns[1] = new Rectangle(1081, 206, 95, 40);
            L.DateBtns[2] = new Rectangle(1176, 206, 110, 40);
            L.DateBtns[3] = new Rectangle(1286, 206, 84, 40);

            L.TableLeft = 522;
            L.TableRight = 1370;
            L.TableHeaderY = 301;
            L.TableDividerY = 319;
            L.ChannelRows[0] = new Rectangle(512, 320, 870, 75);
            L.ChannelRows[1] = new Rectangle(512, 396, 870, 76);

            L.QuotaCard = new Rectangle(36, 518, 674, 346);
            L.GoogleCard = new Rectangle(730, 518, 674, 346);
            L.ResetDetailBtn = Rectangle.Empty;
            L.QuotaRefreshBtn = new Rectangle(648, 545, 34, 34);
            L.GoogleRefreshBtn = new Rectangle(1342, 545, 34, 34);
            L.QuotaRows[0] = new Rectangle(52, 646, 642, 96);
            L.QuotaRows[1] = new Rectangle(52, 754, 642, 96);
            L.GoogleRows[0] = new Rectangle(746, 642, 642, 78);
            L.GoogleRows[1] = new Rectangle(746, 726, 642, 78);
            L.GoogleRows[2] = new Rectangle(746, 810, 642, 48);
        }

        L.HardwareSection = new Rectangle(0, 884, 1440, 256);
        L.HwTitleY = 884;
        L.HwRefreshBtn = new Rectangle(1370, 898, 34, 34);
        L.HwCards[0] = new Rectangle(36, 950, 330, 182);
        L.HwCards[1] = new Rectangle(382, 950, 330, 182);
        L.HwCards[2] = new Rectangle(728, 950, 330, 182);
        L.HwCards[3] = new Rectangle(1074, 950, 330, 182);

        L.FooterTop = 1159;
        L.FooterH = 97;
        L.RefreshBtn = Rectangle.Empty;
        L.ContentHeight = 1256;
    }

    static void ComputeNarrow(ref BoardLayout L, bool modelsView) {
        L.Pad = L.Compact ? 16 : 22;
        L.Gap = L.Compact ? 14 : 18;
        int innerW = L.Width - L.Pad * 2;
        L.HeaderH = L.Compact ? 72 : 80;

        // Right-aligned header controls with comfortable widths
        int btnH = 38;
        int btnY = (L.HeaderH - btnH) / 2;
        int winW = 36;
        int closeX = L.Width - L.Pad - winW;
        int minX = closeX - winW - 6;
        int pinW = L.Compact ? 96 : 108;
        int pinX = minX - 16 - pinW;
        int dashW = L.Compact ? 104 : 116;
        int dashX = pinX - 8 - dashW;
        L.HeaderBtns[0] = new Rectangle(dashX, btnY, dashW, btnH);
        L.HeaderBtns[1] = new Rectangle(pinX, btnY, pinW, btnH);
        L.HeaderBtns[2] = new Rectangle(minX, btnY, winW, btnH);
        L.HeaderBtns[3] = new Rectangle(closeX, btnY, winW, btnH);

        int y = L.HeaderH;
        int noticeH = 54;
        L.NoticeRect = new Rectangle(L.Pad, y, innerW, noticeH);
        y += noticeH + L.Gap;

        int pillW = L.Compact ? Math.Min(300, Math.Max(252, innerW - 220)) : Math.Min(340, Math.Max(272, innerW - 210));
        if (modelsView) {
            bool stackPill = L.Width < 720;
            int modelH = stackPill ? 600 : 570;
            L.OverviewRect = new Rectangle(L.Pad, y, innerW, modelH);
            L.ModelCardRect = L.OverviewRect;
            if (stackPill) {
                int pw = Math.Min(innerW - 36, 360);
                L.DatePillRect = new Rectangle(L.OverviewRect.X + 18, y + 66, pw, 42);
            } else {
                L.DatePillRect = new Rectangle(L.OverviewRect.Right - 20 - pillW, y + 18, pillW, 42);
            }
            LayoutDateButtons(ref L);

            int tabY = y + (stackPill ? 124 : 88);
            L.CodexTab = new Rectangle(L.Pad + 20, tabY, 114, 38);
            L.AgTab = new Rectangle(L.Pad + 142, tabY, 148, 38);
            L.ReturnBtn = new Rectangle(L.OverviewRect.Right - 20 - 130, tabY, 130, 38);
            L.UsageRefreshBtn = new Rectangle(L.ReturnBtn.X - 8 - 32, tabY + 3, 32, 32);

            int pageY = L.OverviewRect.Bottom - 84;
            L.NextBtn = new Rectangle(L.OverviewRect.Right - 20 - 104, pageY, 104, 36);
            L.PrevBtn = new Rectangle(L.NextBtn.X - 104 - 84, pageY, 104, 36);
            y += modelH + L.Gap;
        } else {
            L.OverviewStacked = true;
            int ovH = L.Compact ? 454 : 444;
            L.OverviewRect = new Rectangle(L.Pad, y, innerW, ovH);
            L.OverviewSplitX = L.Pad;
            L.DatePillRect = new Rectangle(L.OverviewRect.Right - 18 - pillW, y + 16, pillW, 42);
            L.UsageRefreshBtn = new Rectangle(L.DatePillRect.X - 8 - 32, y + 21, 32, 32);
            LayoutDateButtons(ref L);

            L.TableLeft = L.Pad + 18;
            L.TableRight = L.OverviewRect.Right - 18;
            L.TableHeaderY = y + (L.Compact ? 256 : 248);
            L.TableDividerY = L.TableHeaderY + 18;
            L.ChannelRows[0] = new Rectangle(L.Pad + 10, L.TableDividerY + 2, innerW - 20, 72);
            L.ChannelRows[1] = new Rectangle(L.Pad + 10, L.TableDividerY + 76, innerW - 20, 72);
            y += ovH + L.Gap;

            // Quota & Google cards stacked 1-column
            int qH = 336;
            L.QuotaCard = new Rectangle(L.Pad, y, innerW, qH);
            L.QuotaRefreshBtn = new Rectangle(L.QuotaCard.Right - 18 - 32, y + 23, 32, 32);
            L.ResetDetailBtn = Rectangle.Empty;
            L.QuotaRows[0] = new Rectangle(L.QuotaCard.X + 14, y + 124, innerW - 28, 94);
            L.QuotaRows[1] = new Rectangle(L.QuotaCard.X + 14, y + 228, innerW - 28, 94);
            y += qH + L.Gap;

            int gH = 336;
            L.GoogleCard = new Rectangle(L.Pad, y, innerW, gH);
            L.GoogleRefreshBtn = new Rectangle(L.GoogleCard.Right - 18 - 32, y + 23, 32, 32);
            L.GoogleRows[0] = new Rectangle(L.GoogleCard.X + 14, y + 120, innerW - 28, 76);
            L.GoogleRows[1] = new Rectangle(L.GoogleCard.X + 14, y + 202, innerW - 28, 76);
            L.GoogleRows[2] = new Rectangle(L.GoogleCard.X + 14, y + 284, innerW - 28, 44);
            y += gH + L.Gap;
        }

        // Hardware section: 2x2 grid
        L.HwTitleY = y;
        int hwHeaderH = 56;
        L.HwRefreshBtn = new Rectangle(L.Width - L.Pad - 32, y + (hwHeaderH - 32) / 2, 32, 32);
        int hwCardY = y + hwHeaderH;
        int hwGap = 14;
        int cw = (innerW - hwGap) / 2;
        int ch = 166;
        L.HwCards[0] = new Rectangle(L.Pad, hwCardY, cw, ch);
        L.HwCards[1] = new Rectangle(L.Pad + cw + hwGap, hwCardY, innerW - cw - hwGap, ch);
        L.HwCards[2] = new Rectangle(L.Pad, hwCardY + ch + hwGap, cw, ch);
        L.HwCards[3] = new Rectangle(L.Pad + cw + hwGap, hwCardY + ch + hwGap, innerW - cw - hwGap, ch);
        int hwTotalH = hwHeaderH + ch * 2 + hwGap;
        L.HardwareSection = new Rectangle(0, y, L.Width, hwTotalH + 8);
        y += hwTotalH + L.Gap;

        L.FooterTop = y;
        L.FooterH = 82;
        L.RefreshBtn = Rectangle.Empty;
        L.ContentHeight = L.FooterTop + L.FooterH;
    }

    static void LayoutDateButtons(ref BoardLayout L) {
        int x = L.DatePillRect.X + 4;
        int y = L.DatePillRect.Y + 4;
        int w = L.DatePillRect.Width - 8;
        int h = L.DatePillRect.Height - 8;
        int[] weights = { 88, 96, 112, 84 };
        int sum = 380;
        int cur = x;
        for (int i = 0; i < 4; i++) {
            int bw = i == 3 ? (x + w - cur) : (w * weights[i] / sum);
            L.DateBtns[i] = new Rectangle(cur, y, bw, h);
            cur += bw;
        }
    }
}

