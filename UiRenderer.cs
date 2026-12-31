using System;
using System.Collections.Generic;
using GTA;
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

        private const ulong HASH_REG_HEADSHOT_TRANS = 0x953563CE563143AF;
        private const ulong HASH_REG_HEADSHOT = 0x4462658788425076;
        private const ulong HASH_UNREG_HEADSHOT = 0x96B1361D9B24C2FF;
        private const ulong HASH_IS_HEADSHOT_VALID = 0xA0A9668F158129A2;
        private const ulong HASH_IS_HEADSHOT_READY = 0x7085228842B13A67;
        private const ulong HASH_GET_HEADSHOT_TXD = 0xDB4EACD4AD0A5D6B;

        private static readonly Dictionary<int, int> _headshotHandles = new Dictionary<int, int>();
        private static readonly List<int> _headshotOrder = new List<int>();

        private static bool _docsVisible = false;
        private static int _docsExpireMs = 0;
        private static PedRecord _docsPed = null;
        private static VehicleRecord _docsVeh = null;

        private static bool _deviceVisible = false;
        private static string _deviceTitle = "";
        private static string _deviceSubject = "";
        private static string _deviceReading = "";
        private static string _deviceSub = "";
        private static int _deviceLevel = 0;
        private static int _deviceAnalyzeUntilMs = 0;
        private static int _deviceExpireMs = 0;
        private static bool _deviceBeepPlayed = false;

        private static bool _dispVisible = false;
        private static string _dispCode = "";
        private static int _dispPriority = 2;
        private static string _dispInc = "";
        private static string _dispTitle = "";
        private static string _dispLoc = "";
        private static string _dispIntel = "";
        private static int _dispStartMs = 0;
        private static int _dispEndMs = 0;

        // End-of-Shift Scorecard
        private static bool _shiftVisible = false;
        private static int _shiftExpireMs = 0;
        private static string _shiftRank = "";
        private static int _shiftXp = 0;
        private static int _shiftCash = 0;
        private static int _shiftStops = 0;
        private static int _shiftCites = 0;
        private static int _shiftArrests = 0;
        private static int _shiftCalls = 0;
        private static int _shiftPay = 0;

        public static void ShowShiftSummary(int durationMs = 11000)
        {
            PoliceData.LoadCareer();
            _shiftRank = PoliceData.GetRankTitle(PoliceData.OfficerXP);
            _shiftXp = PoliceData.OfficerXP;
            _shiftCash = PoliceData.OfficerCash;
            _shiftStops = PoliceData.ShiftStops;
            _shiftCites = PoliceData.ShiftCitations;
            _shiftArrests = PoliceData.ShiftArrests;
            _shiftCalls = PoliceData.ShiftCallouts;
            _shiftPay = PoliceData.ShiftPayEarned;
            _shiftExpireMs = Game.GameTime + durationMs;
            _shiftVisible = true;
        }

        public static void ShowDocuments(PedRecord pedRec, VehicleRecord vehRec, int durationMs = 10000)
        {
            _docsPed = pedRec;
            _docsVeh = vehRec;
            _docsVisible = pedRec != null || vehRec != null;
            _docsExpireMs = Game.GameTime + durationMs;
            if (pedRec != null) EnsureHeadshot(pedRec.Handle);
        }

        public static void HideDocuments() { _docsVisible = false; }

        public static void ShowLabDevice(string title, string subject, string reading, string subtitle, int level, int analyzeMs = 2600, int showAfterMs = 6000)
        {
            _deviceVisible = true;
            _deviceTitle = title;
            _deviceSubject = subject;
            _deviceReading = reading;
            _deviceSub = subtitle;
            _deviceLevel = level;
            _deviceAnalyzeUntilMs = Game.GameTime + analyzeMs;
            _deviceExpireMs = Game.GameTime + analyzeMs + showAfterMs;
            _deviceBeepPlayed = false;
        }

        public static void ShowDispatchCard(string tenCode, int priority, string incidentId, string title, string location, string intel, int timeoutMs = 28000)
        {
            _dispVisible = true;
            _dispCode = tenCode;
            _dispPriority = priority;
            _dispInc = incidentId;
            _dispTitle = title;
            _dispLoc = location;
            _dispIntel = intel;
            _dispStartMs = Game.GameTime;
            _dispEndMs = Game.GameTime + timeoutMs;
        }

        public static void HideDispatchCard() { _dispVisible = false; }

        public static string GetHeadshotTxd(int pedHandle)
        {
            if (pedHandle <= 0) return null;
            int hsHandle = EnsureHeadshot(pedHandle);
            if (hsHandle <= 0) return null;
            if (!Function.Call<bool>((Hash)HASH_IS_HEADSHOT_VALID, hsHandle)) return null;
            if (!Function.Call<bool>((Hash)HASH_IS_HEADSHOT_READY, hsHandle)) return null;
            return Function.Call<string>((Hash)HASH_GET_HEADSHOT_TXD, hsHandle);
        }

        private static int EnsureHeadshot(int pedHandle)
        {
            int existing;
            if (_headshotHandles.TryGetValue(pedHandle, out existing))
            {
                if (Function.Call<bool>((Hash)HASH_IS_HEADSHOT_VALID, existing)) return existing;
                _headshotHandles.Remove(pedHandle);
                _headshotOrder.Remove(pedHandle);
            }
            if (!Function.Call<bool>(Hash.DOES_ENTITY_EXIST, pedHandle)) return 0;

            if (_headshotOrder.Count >= 24)
            {
                int oldest = _headshotOrder[0];
                _headshotOrder.RemoveAt(0);
                int oldHs;
                if (_headshotHandles.TryGetValue(oldest, out oldHs))
                {
                    if (Function.Call<bool>((Hash)HASH_IS_HEADSHOT_VALID, oldHs))
                        Function.Call((Hash)HASH_UNREG_HEADSHOT, oldHs);
                    _headshotHandles.Remove(oldest);
                }
            }

            int hs = Function.Call<int>((Hash)HASH_REG_HEADSHOT_TRANS, pedHandle);
            if (hs <= 0) hs = Function.Call<int>((Hash)HASH_REG_HEADSHOT, pedHandle);
            if (hs > 0) { _headshotHandles[pedHandle] = hs; _headshotOrder.Add(pedHandle); }
            return hs;
        }

        public static void ClearHeadshots()
        {
            foreach (KeyValuePair<int, int> kv in _headshotHandles)
                if (Function.Call<bool>((Hash)HASH_IS_HEADSHOT_VALID, kv.Value))
                    Function.Call((Hash)HASH_UNREG_HEADSHOT, kv.Value);
            _headshotHandles.Clear();
            _headshotOrder.Clear();
        }

        public static void DrawPedMugshot(int pedHandle, float left, float top, float w, float h)
        {
            Card(left, top, w, h, new UiColor(28, 36, 52, 255), BorderDim);
            string txd = GetHeadshotTxd(pedHandle);
            if (!string.IsNullOrEmpty(txd))
                Function.Call((Hash)0xE7FFAE5EBF23D890, txd, txd, left + w * 0.5f, top + h * 0.5f, w, h, 0f, 255, 255, 255, 255);
            else
            {
                bool exists = pedHandle > 0 && Function.Call<bool>(Hash.DOES_ENTITY_EXIST, pedHandle);
                Text(exists ? "SYNC.." : "NO FILE", left + w * 0.5f, top + h * 0.40f, 0.19f, TextMuted, 4, 0);
            }
        }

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
            float bx = 0.0014f, by = 0.0018f;
            RectTopLeft(left - bx, top - by, w + bx * 2f, h + by * 2f, border);
            RectTopLeft(left, top, w, h, fill);
        }

        public static void Text(string text, float x, float y, float scale, UiColor c, int font = 0, int justify = 1, float wrapEnd = 0f)
        {
            if (string.IsNullOrEmpty(text)) return;
            Function.Call((Hash)0x66E0276CC5F6B9DA, font);
            Function.Call((Hash)0x07C837F9A01C34C9, scale, scale);
            Function.Call((Hash)0xBE6B23FFA53FB442, c.R, c.G, c.B, c.A);
            Function.Call((Hash)0x4E096588B13FFECA, justify);
            if (wrapEnd > x && justify == 1) Function.Call((Hash)0x63145D9C883A1A70, x, wrapEnd);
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

        private static void DrawShiftSummaryCard()
        {
            if (!_shiftVisible) return;
            if (Game.GameTime > _shiftExpireMs || VulcanMDT.IsVisible) { _shiftVisible = false; return; }

            float w = 0.275f, h = 0.220f;
            float left = 0.362f, top = 0.190f;

            Card(left, top, w, h, new UiColor(12, 17, 28, 244), AccentBlue);
            RectTopLeft(left, top, w, 0.032f, new UiColor(20, 48, 96, 255));
            Text("END OF SHIFT SUMMARY", left + 0.010f, top + 0.006f, 0.24f, TextPrimary, 4, 1);
            Text("10-42", left + w - 0.010f, top + 0.007f, 0.22f, StatusAmber, 4, 2);

            Text("Rank: " + _shiftRank.ToUpper() + "  (" + _shiftXp + " XP)", left + 0.012f, top + 0.044f, 0.24f, AccentBlue, 4, 1);
            Text("Traffic Stops / Warnings: " + _shiftStops, left + 0.012f, top + 0.074f, 0.21f, TextPrimary, 0, 1);
            Text("Citations Issued: " + _shiftCites, left + 0.012f, top + 0.098f, 0.21f, TextPrimary, 0, 1);
            Text("Arrests Made: " + _shiftArrests, left + 0.012f, top + 0.122f, 0.21f, TextPrimary, 0, 1);
            Text("911 Callouts Resolved: " + _shiftCalls, left + 0.012f, top + 0.146f, 0.21f, TextPrimary, 0, 1);

            RectTopLeft(left + 0.010f, top + 0.175f, w - 0.020f, 0.034f, BadgeBgGreen);
            Text("SHIFT PAY: +$" + _shiftPay.ToString("N0") + "   |   TOTAL: $" + _shiftCash.ToString("N0"),
                left + w * 0.5f, top + 0.181f, 0.23f, StatusGreen, 4, 0);
        }

        private static void DrawLabDevice()
        {
            if (!_deviceVisible) return;
            int now = Game.GameTime;
            if (now > _deviceExpireMs || VulcanMDT.IsVisible) { _deviceVisible = false; return; }

            float w = 0.205f, h = 0.145f;
            float left = 0.397f, top = 0.565f;
            bool analyzing = now < _deviceAnalyzeUntilMs;

            if (!analyzing && !_deviceBeepPlayed)
            {
                _deviceBeepPlayed = true;
                PoliceData.PlayBreathalyzerBeep(_deviceLevel >= 2);
            }

            UiColor accent = analyzing ? AccentBlue : (_deviceLevel == 2 ? StatusRed : (_deviceLevel == 1 ? StatusAmber : StatusGreen));
            Card(left, top, w, h, new UiColor(12, 17, 26, 245), accent);
            RectTopLeft(left, top, w, 0.026f, new UiColor(20, 28, 42, 255));
            Text(_deviceTitle, left + 0.008f, top + 0.004f, 0.21f, TextPrimary, 4, 1);
            Text(Clip(_deviceSubject, 16), left + w - 0.008f, top + 0.006f, 0.18f, TextMuted, 0, 2);

            float lcdL = left + 0.010f, lcdT = top + 0.036f, lcdW = w - 0.020f, lcdH = 0.068f;
            Card(lcdL, lcdT, lcdW, lcdH, new UiColor(8, 20, 24, 255), accent);

            if (analyzing)
            {
                int dots = (now / 350) % 4;
                Text("SAMPLING" + new string('.', dots), lcdL + lcdW * 0.5f, lcdT + 0.018f, 0.34f, AccentBlue, 4, 0);
            }
            else
            {
                Text(_deviceReading, lcdL + lcdW * 0.5f, lcdT + 0.012f, 0.44f, accent, 4, 0);
            }

            Text(analyzing ? "Hold steady — analyzing sample..." : _deviceSub,
                left + w * 0.5f, top + 0.114f, 0.20f, analyzing ? TextMuted : accent, 4, 0);
        }

        private static void DrawDispatchCard()
        {
            if (!_dispVisible) return;
            int now = Game.GameTime;
            if (now >= _dispEndMs || VulcanMDT.IsVisible) { _dispVisible = false; return; }

            float w = 0.310f, h = 0.132f;
            float left = 0.345f, top = 0.098f;

            UiColor prioCol = _dispPriority == 3 ? StatusRed : (_dispPriority == 2 ? StatusAmber : AccentBlue);
            UiColor prioBg = _dispPriority == 3 ? BadgeBgRed : (_dispPriority == 2 ? BadgeBgAmber : BadgeBgBlue);

            Card(left, top, w, h, new UiColor(11, 15, 24, 238), prioCol);
            RectTopLeft(left, top, w, 0.028f, new UiColor(18, 24, 38, 255));
            Badge("CODE " + _dispPriority, left + 0.006f, top + 0.004f, 0.052f, 0.020f, prioBg, prioCol);
            Text(_dispCode + "  •  " + _dispInc, left + 0.064f, top + 0.005f, 0.20f, TextMuted, 4, 1);
            Text("DISPATCH", left + w - 0.008f, top + 0.005f, 0.19f, prioCol, 4, 2);

            Text(Clip(_dispTitle.ToUpper(), 32), left + 0.010f, top + 0.034f, 0.27f, TextPrimary, 4, 1);
            Text(Clip(_dispLoc, 42), left + 0.010f, top + 0.062f, 0.20f, AccentBlue, 0, 1);
            Text(Clip(_dispIntel, 84), left + 0.010f, top + 0.082f, 0.19f, TextMuted, 0, 1, left + w - 0.010f);

            Text("TAP B: ACCEPT + AUTO BACKUP  •  OR CALLOUTS MENU", left + w * 0.5f, top + 0.107f, 0.17f, TextPrimary, 4, 0);

            float total = Math.Max(1f, _dispEndMs - _dispStartMs);
            float frac = Math.Max(0f, Math.Min(1f, (_dispEndMs - now) / total));
            RectTopLeft(left, top + h - 0.004f, w * frac, 0.004f, prioCol);
        }

        public static void DrawActiveDocuments()
        {
            if (!_docsVisible) return;
            if (Game.GameTime > _docsExpireMs || VulcanMDT.IsVisible) { _docsVisible = false; return; }

            float left = 0.425f, top = 0.135f, cardW = 0.245f;

            if (_docsPed != null)
            {
                float cardH = 0.168f;
                Card(left, top, cardW, cardH, new UiColor(238, 244, 252, 248), new UiColor(30, 82, 168, 255));
                RectTopLeft(left, top, cardW, 0.030f, new UiColor(18, 62, 138, 255));
                RectTopLeft(left, top + 0.030f, cardW, 0.004f, new UiColor(218, 165, 32, 255));
                Text("SAN ANDREAS", left + 0.008f, top + 0.005f, 0.23f, TextPrimary, 4, 1);
                Text("DRIVER LICENSE", left + cardW - 0.008f, top + 0.007f, 0.18f, new UiColor(210, 228, 255, 255), 0, 2);
                DrawPedMugshot(_docsPed.Handle, left + 0.008f, top + 0.042f, 0.068f, 0.112f);

                float tx = left + 0.084f;
                UiColor inkDark = new UiColor(18, 24, 38, 255);
                UiColor inkMuted = new UiColor(72, 86, 110, 255);
                UiColor inkRed = new UiColor(185, 28, 28, 255);
                string dlNum = string.Format("DL  S{0:D7}", Math.Abs(_docsPed.FullName.GetHashCode() % 9000000) + 1000000);
                Text(dlNum, tx, top + 0.040f, 0.22f, inkRed, 4, 1);
                Text(_docsPed.FullName.ToUpper(), tx, top + 0.062f, 0.26f, inkDark, 4, 1);
                Text("DOB: " + _docsPed.DOB, tx, top + 0.086f, 0.20f, inkMuted, 0, 1);
                Text("SEX: " + _docsPed.Gender + "  •  CLASS C", tx, top + 0.104f, 0.19f, inkMuted, 0, 1);
                Text(Clip(_docsPed.Address, 24), tx, top + 0.122f, 0.18f, inkMuted, 0, 1);

                bool licOk = _docsPed.License == LicenseStatus.Valid;
                Badge(_docsPed.License.ToString().ToUpper(), tx, top + 0.140f, 0.072f, 0.021f,
                    licOk ? BadgeBgGreen : BadgeBgRed, licOk ? StatusGreen : StatusRed);
                if (_docsPed.HasWarrant)
                    Badge("WARRANT", tx + 0.078f, top + 0.140f, 0.068f, 0.021f, BadgeBgRed, StatusRed);
                else if (_docsPed.OnProbation)
                    Badge("PROBATN", tx + 0.078f, top + 0.140f, 0.068f, 0.021f, BadgeBgAmber, StatusAmber);

                top += cardH + 0.010f;
            }

            if (_docsVeh != null)
            {
                float rH = 0.098f;
                Card(left, top, cardW, rH, new UiColor(246, 248, 250, 244), BorderDim);
                RectTopLeft(left, top, cardW, 0.023f, new UiColor(28, 38, 56, 255));
                Text("REGISTRATION & PROOF OF INSURANCE", left + 0.008f, top + 0.004f, 0.19f, TextPrimary, 4, 1);
                UiColor inkDark = new UiColor(18, 24, 38, 255);
                UiColor inkMuted = new UiColor(72, 86, 110, 255);
                Text(_docsVeh.Plate + "  •  " + Clip(_docsVeh.ModelName.ToUpper(), 14), left + 0.008f, top + 0.029f, 0.23f, inkDark, 4, 1);
                Text("Owner: " + Clip(_docsVeh.OwnerName, 22), left + 0.008f, top + 0.050f, 0.19f, inkMuted, 0, 1);
                Badge(_docsVeh.RegistrationValid ? "REG VALID" : "REG EXPIRED", left + 0.008f, top + 0.070f, 0.074f, 0.021f,
                    _docsVeh.RegistrationValid ? BadgeBgGreen : BadgeBgAmber, _docsVeh.RegistrationValid ? StatusGreen : StatusAmber);
                Badge(_docsVeh.InsuranceValid ? "INS VALID" : "NO INS", left + 0.088f, top + 0.070f, 0.072f, 0.021f,
                    _docsVeh.InsuranceValid ? BadgeBgGreen : BadgeBgAmber, _docsVeh.InsuranceValid ? StatusGreen : StatusAmber);
                if (_docsVeh.IsStolen)
                    Badge("STOLEN", left + 0.166f, top + 0.070f, 0.068f, 0.021f, BadgeBgRed, StatusRed);
            }
        }

        public static void DrawPatrolHud(bool onDuty, string callsign, string callTitle, bool callPending, bool bleeding,
            bool showAlpr, string alprPlate, string alprModel, string alprStatus, int alprAlertLevel)
        {
            float barW = 0.285f, barH = 0.036f, barLeft = 0.358f, barTop = 0.014f;

            DutyStatus ds = PoliceData.CurrentDutyStatus;
            if (!onDuty) ds = DutyStatus.OffDuty;
            else if (ds == DutyStatus.OffDuty) ds = DutyStatus.Available;

            UiColor dotColor = ds == DutyStatus.Available ? StatusGreen
                : (ds == DutyStatus.Busy ? StatusAmber
                : (ds == DutyStatus.Unavailable ? StatusRed : TextMuted));

            string leftLabel = ds == DutyStatus.OffDuty ? "10-42  OFF DUTY"
                : (ds == DutyStatus.Busy ? "10-6   " + callsign
                : (ds == DutyStatus.Unavailable ? "10-7   " + callsign
                : "10-41  " + callsign));

            Card(barLeft, barTop, barW, barH, new UiColor(12, 16, 24, 215), BorderDim);
            RectTopLeft(barLeft + 0.008f, barTop + 0.011f, 0.008f, 0.013f, dotColor);
            Text(leftLabel, barLeft + 0.022f, barTop + 0.006f, 0.26f, TextPrimary, 4, 1);

            float badgeW = 0.092f;
            float badgeX = barLeft + barW - badgeW - 0.008f;

            if (bleeding)
                Badge("BLEEDING", badgeX, barTop + 0.006f, badgeW, 0.024f, BadgeBgRed, StatusRed);
            else if (TrafficStopAndALPR.State == StopState.Pursuit)
                Badge("IN PURSUIT", badgeX, barTop + 0.006f, badgeW, 0.024f, BadgeBgRed, StatusRed);
            else if (TrafficStopAndALPR.State == StopState.FelonyStop)
                Badge("FELONY STOP", badgeX, barTop + 0.006f, badgeW, 0.024f, BadgeBgAmber, StatusAmber);
            else if (TrafficStopAndALPR.State == StopState.PullingOver || TrafficStopAndALPR.State == StopState.Stopped)
                Badge("TRAFFIC STOP", badgeX, barTop + 0.006f, badgeW, 0.024f, BadgeBgBlue, AccentBlue);
            else if (callPending)
                Badge("911 CALL", badgeX, barTop + 0.006f, badgeW, 0.024f, BadgeBgAmber, StatusAmber);
            else if (!string.IsNullOrEmpty(callTitle) && callTitle != "None")
                Badge("ON CALL", badgeX, barTop + 0.006f, badgeW, 0.024f, BadgeBgBlue, AccentBlue);
            else if (ds == DutyStatus.Busy)
                Badge("10-6 BUSY", badgeX, barTop + 0.006f, badgeW, 0.024f, BadgeBgAmber, StatusAmber);
            else if (ds == DutyStatus.Unavailable)
                Badge("10-7 UNAVAIL", badgeX, barTop + 0.006f, badgeW, 0.024f, BadgeBgRed, StatusRed);
            else if (onDuty)
                Badge("AVAILABLE", badgeX, barTop + 0.006f, badgeW, 0.024f, BadgeBgGreen, StatusGreen);

            if (showAlpr && onDuty)
            {
                float aTop = barTop + barH + 0.008f, aH = 0.032f;
                Card(barLeft, aTop, barW, aH, new UiColor(10, 14, 22, 205), alprAlertLevel == 2 ? StatusRed : (alprAlertLevel == 1 ? StatusAmber : BorderDim));
                Text("ALPR", barLeft + 0.008f, aTop + 0.005f, 0.22f, AccentBlue, 4, 1);
                string plateText = string.IsNullOrEmpty(alprPlate) ? "SCANNING..." : alprPlate + "  " + Clip(alprModel, 10);
                Text(plateText, barLeft + 0.042f, aTop + 0.005f, 0.24f, TextPrimary, 0, 1);
                if (!string.IsNullOrEmpty(alprPlate))
                {
                    UiColor bBg = alprAlertLevel == 2 ? BadgeBgRed : (alprAlertLevel == 1 ? BadgeBgAmber : BadgeBgGreen);
                    UiColor bFg = alprAlertLevel == 2 ? StatusRed : (alprAlertLevel == 1 ? StatusAmber : StatusGreen);
                    Badge(Clip(alprStatus, 10), barLeft + barW - 0.080f, aTop + 0.005f, 0.074f, 0.022f, bBg, bFg);
                }
            }

            DrawDispatchCard();
            DrawActiveDocuments();
            DrawLabDevice();
            DrawShiftSummaryCard();
        }
    }
}
