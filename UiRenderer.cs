using System;
using GTA.Native;

namespace BlueLineLSPDFR
{
    public struct UiColor
    {
        public int R, G, B, A;
        public UiColor(int r, int g, int b, int a = 255) { R = r; G = g; B = b; A = a; }
    }

    public static class UiRenderer
    {
        // Dark-Mode Vulcan MDT Palette
        public static readonly UiColor BgBezel = new UiColor(8, 11, 17, 245);
        public static readonly UiColor BgPanel = new UiColor(15, 20, 30, 245);
        public static readonly UiColor BgCard = new UiColor(22, 29, 43, 240);
        public static readonly UiColor BgCardHover = new UiColor(33, 52, 82, 245);
        public static readonly UiColor BgNav = new UiColor(11, 15, 23, 250);
        public static readonly UiColor BgNavActive = new UiColor(28, 86, 175, 245);
        public static readonly UiColor AccentBlue = new UiColor(46, 145, 255, 255);
        public static readonly UiColor BorderDim = new UiColor(45, 58, 82, 210);

        public static readonly UiColor TextPrimary = new UiColor(238, 243, 250, 255);
        public static readonly UiColor TextMuted = new UiColor(148, 163, 184, 255);
        public static readonly UiColor StatusGreen = new UiColor(34, 197, 94, 255);
        public static readonly UiColor StatusAmber = new UiColor(245, 158, 11, 255);
        public static readonly UiColor StatusRed = new UiColor(239, 68, 68, 255);
        public static readonly UiColor BadgeBgGreen = new UiColor(16, 78, 42, 235);
        public static readonly UiColor BadgeBgAmber = new UiColor(92, 58, 8, 235);
        public static readonly UiColor BadgeBgRed = new UiColor(96, 22, 26, 235);
        public static readonly UiColor BadgeBgBlue = new UiColor(20, 56, 108, 235);

        public static void Rect(float x, float y, float w, float h, UiColor c)
        {
            Function.Call(Hash.DRAW_RECT, x, y, w, h, c.R, c.G, c.B, c.A);
        }

        public static void RectTopLeft(float left, float top, float w, float h, UiColor c)
        {
            Function.Call(Hash.DRAW_RECT, left + w * 0.5f, top + h * 0.5f, w, h, c.R, c.G, c.B, c.A);
        }

        public static void Card(float left, float top, float w, float h, UiColor fill, UiColor border)
        {
            float bx = 0.0014f;
            float by = 0.0018f;
            RectTopLeft(left - bx, top - by, w + bx * 2f, h + by * 2f, border);
            RectTopLeft(left, top, w, h, fill);
        }

        public static void Text(string text, float x, float y, float scale, UiColor c, int font = 0, int justify = 1, float wrapEnd = 0f)
        {
            if (string.IsNullOrEmpty(text)) return;
            Function.Call((Hash)0x66E0276CC5F6B9DA, font); // SET_TEXT_FONT (0=ChaletLondon, 4=Condensed Bold)
            Function.Call((Hash)0x07C837F9A01C34C9, scale, scale); // SET_TEXT_SCALE
            Function.Call((Hash)0xBE6B23FFA53FB442, c.R, c.G, c.B, c.A); // SET_TEXT_COLOUR
            Function.Call((Hash)0x4E096588B13FFECA, justify); // 0=center, 1=left, 2=right
            if (wrapEnd > x && justify == 1)
            {
                Function.Call((Hash)0x63145D9C883A1A70, x, wrapEnd); // SET_TEXT_WRAP
            }
            Function.Call((Hash)0x25FBB336DF1804CB, "STRING");
            Function.Call((Hash)0x6C188BE134E074AA, text);
            Function.Call((Hash)0xCD015E5BB0D96A57, x, y);
        }

        public static void Badge(string label, float left, float top, float w, float h, UiColor bg, UiColor fg)
        {
            RectTopLeft(left, top, w, h, bg);
            Text(label, left + w * 0.5f, top + h * 0.14f, 0.22f, fg, 4, 0);
        }

        public static string Clip(string s, int maxLen)
        {
            if (string.IsNullOrEmpty(s)) return "";
            return s.Length <= maxLen ? s : s.Substring(0, maxLen - 2) + "..";
        }

        public static void DrawPatrolHud(bool onDuty, string callsign, string callTitle, bool callPending, bool bleeding,
            bool showAlpr, string alprPlate, string alprModel, string alprStatus, int alprAlertLevel)
        {
            // Slim top-center status bar (clear of all iPad touch buttons)
            float barW = 0.27f;
            float barH = 0.036f;
            float barLeft = 0.365f;
            float barTop = 0.014f;

            Card(barLeft, barTop, barW, barH, new UiColor(12, 16, 24, 210), BorderDim);
            UiColor dotCol = onDuty ? StatusGreen : TextMuted;
            RectTopLeft(barLeft + 0.008f, barTop + 0.011f, 0.008f, 0.013f, dotCol);
            Text(onDuty ? "10-41  " + callsign : "10-42  OFF DUTY", barLeft + 0.022f, barTop + 0.006f, 0.26f, TextPrimary, 4, 1);

            if (bleeding)
            {
                Badge("BLEEDING", barLeft + barW - 0.088f, barTop + 0.006f, 0.080f, 0.024f, BadgeBgRed, StatusRed);
            }
            else if (callPending)
            {
                Badge("911 CALL", barLeft + barW - 0.088f, barTop + 0.006f, 0.080f, 0.024f, BadgeBgAmber, StatusAmber);
            }
            else if (!string.IsNullOrEmpty(callTitle) && callTitle != "None")
            {
                Badge("ON CALL", barLeft + barW - 0.088f, barTop + 0.006f, 0.080f, 0.024f, BadgeBgBlue, AccentBlue);
            }
            else if (onDuty)
            {
                Badge("PATROL", barLeft + barW - 0.088f, barTop + 0.006f, 0.080f, 0.024f, BadgeBgGreen, StatusGreen);
            }

            // Compact live ALPR mini-strip right underneath when driving cruiser
            if (showAlpr && onDuty)
            {
                float aTop = barTop + barH + 0.008f;
                float aH = 0.032f;
                Card(barLeft, aTop, barW, aH, new UiColor(10, 14, 22, 205), alprAlertLevel == 2 ? StatusRed : (alprAlertLevel == 1 ? StatusAmber : BorderDim));
                Text("ALPR", barLeft + 0.008f, aTop + 0.005f, 0.22f, AccentBlue, 4, 1);
                string plateText = string.IsNullOrEmpty(alprPlate) ? "SCANNING..." : alprPlate + "  " + Clip(alprModel, 10);
                Text(plateText, barLeft + 0.042f, aTop + 0.005f, 0.24f, TextPrimary, 0, 1);

                if (!string.IsNullOrEmpty(alprPlate))
                {
                    UiColor bBg = alprAlertLevel == 2 ? BadgeBgRed : (alprAlertLevel == 1 ? BadgeBgAmber : BadgeBgGreen);
                    UiColor bFg = alprAlertLevel == 2 ? StatusRed : (alprAlertLevel == 1 ? StatusAmber : StatusGreen);
                    Badge(Clip(alprStatus, 10), barLeft + barW - 0.078f, aTop + 0.005f, 0.072f, 0.022f, bBg, bFg);
                }
            }
        }
    }
}
