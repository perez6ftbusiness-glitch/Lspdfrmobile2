using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using GTA;
using GTA.Native;
using LemonUI;
using LemonUI.Menus;

namespace BlueLineLSPDFR
{
    public static class VulcanMDT
    {
        [DllImport("user32.dll")]
        private static extern short GetAsyncKeyState(int vKey);

        private const int VK_UP = 0x26;
        private const int VK_DOWN = 0x28;
        private const int VK_LEFT = 0x25;
        private const int VK_RIGHT = 0x27;
        private const int VK_RETURN = 0x0D;
        private const int VK_BACK = 0x08;
        private const int VK_ESCAPE = 0x1B;

        public static bool IsVisible = false;
        public static NativeMenu MainMdtMenu; // Compatibility handle for legacy menu links

        private static readonly string[] Tabs = { "OVERVIEW", "PED ID", "VEHICLES", "ALPR HITS", "REPORT", "DOCKET" };
        private static int _activeTab = 0;
        private static int _selectedIndex = 0;
        private static int _lastNavMs = 0;
        private static int _openedAtMs = 0;

        private static readonly List<ChargeDef> _draftCharges = new List<ChargeDef>();
        private static ReportOutcome _draftOutcome = ReportOutcome.Citation;

        // Tablet screen bounds (fits cleanly between Keypad and D-Pad, above Minimap on iPad 4:3)
        private const float TLeft = 0.095f;
        private const float TTop = 0.112f;
        private const float TWidth = 0.495f;
        private const float THeight = 0.638f;

        private const float NavW = 0.092f;
        private const float HeaderH = 0.052f;
        private const float FooterH = 0.032f;

        public static void Initialize(ObjectPool pool, NativeMenu backupMenu)
        {
            MainMdtMenu = new NativeMenu("Vulcan MDT", "Opening Tablet...");
            pool.Add(MainMdtMenu);
        }

        public static void Toggle()
        {
            if (IsVisible) Close();
            else Open(0);
        }

        public static void Open(int tabIndex = 0)
        {
            _activeTab = Math.Max(0, Math.Min(Tabs.Length - 1, tabIndex));
            _selectedIndex = 0;
            _openedAtMs = Game.GameTime;
            _lastNavMs = Game.GameTime;
            IsVisible = true;
            PoliceData.PlayRadioBeep();
        }

        public static void Close()
        {
            IsVisible = false;
            if (MainMdtMenu != null) MainMdtMenu.Visible = false;
        }

        public static void OpenNewReport(NativeMenu returnMenu)
        {
            if (PoliceData.LastInspectedPed == null)
            {
                Ped p = SuspectAndEvidence.FindNearestInteractablePed(10f);
                if (p != null) PoliceData.LastInspectedPed = PoliceData.GetOrCreatePedRecord(p);
            }
            Open(4);
        }

        public static void Process()
        {
            // Redirect any legacy LemonUI menu open straight into our dark-mode tablet
            if (MainMdtMenu != null && MainMdtMenu.Visible)
            {
                MainMdtMenu.Visible = false;
                Open(_activeTab);
            }

            if (!IsVisible) return;

            BlockGameControlsWhileOpen();
            HandleTabletInput();
            DrawTablet();
        }

        private static void BlockGameControlsWhileOpen()
        {
            // Prevent accidental punch/shoot/phone/menu while tapping arrows inside tablet
            Function.Call(Hash.DISABLE_CONTROL_ACTION, 0, (int)Control.Attack, true);
            Function.Call(Hash.DISABLE_CONTROL_ACTION, 0, (int)Control.Aim, true);
            Function.Call(Hash.DISABLE_CONTROL_ACTION, 0, (int)Control.MeleeAttackLight, true);
            Function.Call(Hash.DISABLE_CONTROL_ACTION, 0, (int)Control.MeleeAttackHeavy, true);
            Function.Call(Hash.DISABLE_CONTROL_ACTION, 0, (int)Control.Phone, true);
            Function.Call(Hash.DISABLE_CONTROL_ACTION, 0, (int)Control.FrontendPause, true);
            Function.Call(Hash.DISABLE_CONTROL_ACTION, 0, (int)Control.FrontendPauseAlternate, true);
            Function.Call(Hash.DISABLE_CONTROL_ACTION, 0, (int)Control.CharacterWheel, true);
            Function.Call(Hash.DISABLE_CONTROL_ACTION, 0, (int)Control.WeaponWheelNext, true);
            Function.Call(Hash.DISABLE_CONTROL_ACTION, 0, (int)Control.SelectWeapon, true);
            Function.Call(Hash.DISABLE_CONTROL_ACTION, 0, (int)Control.Reload, true);
            Function.Call(Hash.DISABLE_CONTROL_ACTION, 0, (int)Control.Jump, true);
            Function.Call(Hash.DISABLE_CONTROL_ACTION, 0, (int)Control.Enter, true);
            Function.Call(Hash.DISABLE_CONTROL_ACTION, 0, (int)Control.Cover, true);
        }

        private static bool KeyTap(int vk, Control fallbackCtrl)
        {
            short state = GetAsyncKeyState(vk);
            bool held = (state & 0x8000) != 0;
            bool tapped = (state & 0x0001) != 0;
            if (held || tapped) return true;
            return Function.Call<bool>(Hash.IS_DISABLED_CONTROL_JUST_PRESSED, 0, (int)fallbackCtrl)
                || Function.Call<bool>(Hash.IS_CONTROL_JUST_PRESSED, 0, (int)fallbackCtrl);
        }

        private static void HandleTabletInput()
        {
            int now = Game.GameTime;
            if (now - _openedAtMs < 220 || now - _lastNavMs < 165) return;

            if (KeyTap(VK_ESCAPE, Control.FrontendCancel) || KeyTap(VK_BACK, Control.FrontendCancel))
            {
                _lastNavMs = now;
                Close();
                return;
            }

            if (KeyTap(VK_LEFT, Control.FrontendLeft))
            {
                _lastNavMs = now;
                _activeTab = (_activeTab + Tabs.Length - 1) % Tabs.Length;
                _selectedIndex = 0;
                PoliceData.PlayRadioBeep();
                return;
            }

            if (KeyTap(VK_RIGHT, Control.FrontendRight))
            {
                _lastNavMs = now;
                _activeTab = (_activeTab + 1) % Tabs.Length;
                _selectedIndex = 0;
                PoliceData.PlayRadioBeep();
                return;
            }

            int maxRows = GetRowCountForActiveTab();
            if (KeyTap(VK_UP, Control.FrontendUp))
            {
                _lastNavMs = now;
                if (maxRows > 0) _selectedIndex = (_selectedIndex + maxRows - 1) % maxRows;
                PoliceData.PlayRadioBeep();
                return;
            }

            if (KeyTap(VK_DOWN, Control.FrontendDown))
            {
                _lastNavMs = now;
                if (maxRows > 0) _selectedIndex = (_selectedIndex + 1) % maxRows;
                PoliceData.PlayRadioBeep();
                return;
            }

            if (KeyTap(VK_RETURN, Control.FrontendAccept))
            {
                _lastNavMs = now;
                HandleSelect();
            }
        }

        private static int GetRowCountForActiveTab()
        {
            if (_activeTab == 0) return 3; // Accept call, Run Nearest Ped, Run Nearest Plate
            if (_activeTab == 1) return Math.Max(1, PoliceData.PedCache.Count);
            if (_activeTab == 2) return Math.Max(1, PoliceData.VehicleCache.Count);
            if (_activeTab == 3) return Math.Max(1, PoliceData.RecentAlprHits.Count);
            if (_activeTab == 4) return 2 + PoliceData.PenalCode.Count; // Outcome row + Submit row + Penal Code list
            if (_activeTab == 5) return Math.Max(1, PoliceData.Reports.Count);
            return 1;
        }

        private static void HandleSelect()
        {
            if (_activeTab == 0)
            {
                if (_selectedIndex == 0) Callouts.AcceptPendingCallout();
                else if (_selectedIndex == 1)
                {
                    Ped p = SuspectAndEvidence.FindNearestInteractablePed(12f);
                    if (p != null) { PoliceData.LastInspectedPed = PoliceData.GetOrCreatePedRecord(p); _activeTab = 1; _selectedIndex = 0; }
                    else PoliceData.Notify("~y~No ped within 12m.");
                }
                else
                {
                    RunNearestVehiclePlate();
                    _activeTab = 2;
                    _selectedIndex = 0;
                }
            }
            else if (_activeTab == 1)
            {
                List<PedRecord> list = GetPedList();
                if (list.Count > 0 && _selectedIndex < list.Count)
                {
                    PoliceData.LastInspectedPed = list[_selectedIndex];
                    _activeTab = 4;
                    _selectedIndex = 0;
                    PoliceData.PlayRadioBeep();
                }
            }
            else if (_activeTab == 2)
            {
                List<VehicleRecord> list = GetVehicleList();
                if (list.Count == 0) RunNearestVehiclePlate();
                else if (_selectedIndex < list.Count) PoliceData.LastInspectedVehicle = list[_selectedIndex];
            }
            else if (_activeTab == 4)
            {
                if (_selectedIndex == 0)
                {
                    _draftOutcome = (ReportOutcome)(((int)_draftOutcome + 1) % 3);
                    PoliceData.PlayRadioBeep();
                }
                else if (_selectedIndex == 1)
                {
                    SubmitDraftReport();
                }
                else
                {
                    int idx = _selectedIndex - 2;
                    if (idx >= 0 && idx < PoliceData.PenalCode.Count)
                    {
                        ChargeDef ch = PoliceData.PenalCode[idx];
                        if (_draftCharges.Contains(ch)) _draftCharges.Remove(ch);
                        else _draftCharges.Add(ch);
                        PoliceData.PlayRadioBeep();
                    }
                }
            }
        }

        private static void RunNearestVehiclePlate()
        {
            Vehicle[] vehs = World.GetNearbyVehicles(Game.Player.Character.Position, 18f);
            foreach (Vehicle v in vehs)
            {
                if (v != null && v.Exists() && v.ClassType != VehicleClass.Emergency)
                {
                    PoliceData.PlatesRunCount++;
                    PoliceData.LastInspectedVehicle = PoliceData.GetOrCreateVehicleRecord(v, v.Driver);
                    PoliceData.PlayRadioBeep();
                    return;
                }
            }
            PoliceData.Notify("~y~No vehicle within 18m.");
        }

        private static void SubmitDraftReport()
        {
            string subName = PoliceData.LastInspectedPed != null ? PoliceData.LastInspectedPed.FullName : "Unknown Subject";
            string dob = PoliceData.LastInspectedPed != null ? PoliceData.LastInspectedPed.DOB : "Unknown";
            string loc = PoliceData.GetStreetName(Game.Player.Character.Position);
            string nar = string.Format("On patrol at {0}, {1} contacted {2} ({3}). Disposition: {4} with {5} charge(s).",
                loc, PoliceData.OfficerName, subName, dob, _draftOutcome, _draftCharges.Count);

            PoliceData.FileReport(new CaseReport
            {
                OfficerName = PoliceData.OfficerName,
                SubjectName = subName,
                SubjectDOB = dob,
                Location = loc,
                Outcome = _draftOutcome,
                Charges = new List<ChargeDef>(_draftCharges),
                TaggedEvidence = new List<EvidenceItem>(PoliceData.TrunkEvidenceLocker),
                Narrative = nar
            });

            PoliceData.Notify("~g~[Vulcan MDT]~w~ Case filed for " + subName + " & sent to Court Docket.");
            _draftCharges.Clear();
            _activeTab = 5;
            _selectedIndex = 0;

            if (_draftOutcome == ReportOutcome.Warning || _draftOutcome == ReportOutcome.Citation)
            {
                if (TrafficStopAndALPR.State == StopState.Stopped || TrafficStopAndALPR.State == StopState.PullingOver)
                    TrafficStopAndALPR.DismissTrafficStop();
            }
        }

        private static List<PedRecord> GetPedList()
        {
            List<PedRecord> list = new List<PedRecord>();
            if (PoliceData.LastInspectedPed != null) list.Add(PoliceData.LastInspectedPed);
            foreach (KeyValuePair<int, PedRecord> kv in PoliceData.PedCache)
            {
                if (PoliceData.LastInspectedPed != null && kv.Value == PoliceData.LastInspectedPed) continue;
                list.Add(kv.Value);
            }
            return list;
        }

        private static List<VehicleRecord> GetVehicleList()
        {
            List<VehicleRecord> list = new List<VehicleRecord>();
            if (PoliceData.LastInspectedVehicle != null) list.Add(PoliceData.LastInspectedVehicle);
            foreach (KeyValuePair<int, VehicleRecord> kv in PoliceData.VehicleCache)
            {
                if (PoliceData.LastInspectedVehicle != null && kv.Value == PoliceData.LastInspectedVehicle) continue;
                list.Add(kv.Value);
            }
            return list;
        }

        private static void DrawTablet()
        {
            // Subtle outer tablet bezel + top blue accent bar
            UiRenderer.Card(TLeft, TTop, TWidth, THeight, UiRenderer.BgPanel, UiRenderer.BorderDim);
            UiRenderer.RectTopLeft(TLeft, TTop, TWidth, 0.0045f, UiRenderer.AccentBlue);

            // Header bar
            UiRenderer.RectTopLeft(TLeft, TTop + 0.0045f, TWidth, HeaderH - 0.0045f, UiRenderer.BgBezel);
            UiRenderer.Text("VULCAN MDT", TLeft + 0.012f, TTop + 0.011f, 0.34f, UiRenderer.TextPrimary, 4, 1);
            UiRenderer.Text("//  " + PoliceData.Callsign + "  •  " + PoliceData.OfficerName, TLeft + 0.098f, TTop + 0.016f, 0.24f, UiRenderer.TextMuted, 0, 1);

            string clock = string.Format("{0:D2}:{1:D2}",
                Function.Call<int>(Hash.GET_CLOCK_HOURS),
                Function.Call<int>(Hash.GET_CLOCK_MINUTES));
            UiRenderer.Badge(clock, TLeft + TWidth - 0.056f, TTop + 0.014f, 0.046f, 0.025f, UiRenderer.BadgeBgBlue, UiRenderer.AccentBlue);

            // Left navigation rail
            float bodyTop = TTop + HeaderH;
            float bodyH = THeight - HeaderH - FooterH;
            UiRenderer.RectTopLeft(TLeft, bodyTop, NavW, bodyH, UiRenderer.BgNav);
            UiRenderer.RectTopLeft(TLeft + NavW, bodyTop, 0.0014f, bodyH, UiRenderer.BorderDim);

            for (int i = 0; i < Tabs.Length; i++)
            {
                bool active = i == _activeTab;
                float tabY = bodyTop + 0.012f + i * 0.052f;
                if (active)
                {
                    UiRenderer.RectTopLeft(TLeft + 0.005f, tabY, NavW - 0.010f, 0.041f, UiRenderer.BgNavActive);
                    UiRenderer.RectTopLeft(TLeft + 0.005f, tabY, 0.003f, 0.041f, UiRenderer.AccentBlue);
                }
                UiRenderer.Text(Tabs[i], TLeft + 0.014f, tabY + 0.011f, 0.24f, active ? UiRenderer.TextPrimary : UiRenderer.TextMuted, 4, 1);
            }

            // Content panel area
            float cLeft = TLeft + NavW + 0.010f;
            float cTop = bodyTop + 0.012f;
            float cW = TWidth - NavW - 0.020f;
            float cH = bodyH - 0.024f;

            if (_activeTab == 0) DrawOverviewTab(cLeft, cTop, cW, cH);
            else if (_activeTab == 1) DrawPedTab(cLeft, cTop, cW, cH);
            else if (_activeTab == 2) DrawVehicleTab(cLeft, cTop, cW, cH);
            else if (_activeTab == 3) DrawAlprTab(cLeft, cTop, cW, cH);
            else if (_activeTab == 4) DrawReportTab(cLeft, cTop, cW, cH);
            else if (_activeTab == 5) DrawDocketTab(cLeft, cTop, cW, cH);

            // Footer hint bar
            float fTop = TTop + THeight - FooterH;
            UiRenderer.RectTopLeft(TLeft, fTop, TWidth, FooterH, UiRenderer.BgBezel);
            UiRenderer.RectTopLeft(TLeft, fTop, TWidth, 0.0014f, UiRenderer.BorderDim);
            UiRenderer.Text("LEFT/RIGHT: Tabs   •   UP/DOWN: Select Row   •   CHECK/ENTER: Action   •   X / B / F7: Close",
                TLeft + TWidth * 0.5f, fTop + 0.008f, 0.21f, UiRenderer.TextMuted, 0, 0);
        }

        private static void DrawOverviewTab(float x, float y, float w, float h)
        {
            UiRenderer.Text("SHIFT DASHBOARD", x, y, 0.28f, UiRenderer.TextPrimary, 4, 1);

            // 4 stat tiles
            float gap = 0.008f;
            float tileW = (w - gap * 3f) / 4f;
            float tileY = y + 0.030f;
            float tileH = 0.088f;

            DrawStatTile(x + (tileW + gap) * 0, tileY, tileW, tileH, "STOPS", PoliceData.StopsCount.ToString(), UiRenderer.AccentBlue);
            DrawStatTile(x + (tileW + gap) * 1, tileY, tileW, tileH, "PLATES RUN", PoliceData.PlatesRunCount.ToString(), UiRenderer.StatusGreen);
            DrawStatTile(x + (tileW + gap) * 2, tileY, tileW, tileH, "ALPR HITS", PoliceData.AlprHitsCount.ToString(), UiRenderer.StatusAmber);
            DrawStatTile(x + (tileW + gap) * 3, tileY, tileW, tileH, "ARRESTS", PoliceData.ArrestsCount.ToString(), UiRenderer.StatusRed);

            // Active Callout Card
            float callY = tileY + tileH + 0.016f;
            float callH = 0.138f;
            UiRenderer.Card(x, callY, w, callH, UiRenderer.BgCard, Callouts.ActiveType != CalloutType.None ? UiRenderer.StatusRed : UiRenderer.BorderDim);
            UiRenderer.Text("DISPATCH / ACTIVE 911 CALL", x + 0.010f, callY + 0.010f, 0.22f, UiRenderer.TextMuted, 4, 1);

            if (Callouts.PendingType != CalloutType.None)
                UiRenderer.Badge("PENDING", x + w - 0.072f, callY + 0.008f, 0.062f, 0.024f, UiRenderer.BadgeBgAmber, UiRenderer.StatusAmber);
            else if (Callouts.ActiveType != CalloutType.None)
                UiRenderer.Badge("ACTIVE", x + w - 0.072f, callY + 0.008f, 0.062f, 0.024f, UiRenderer.BadgeBgRed, UiRenderer.StatusRed);
            else
                UiRenderer.Badge("CODE 4", x + w - 0.072f, callY + 0.008f, 0.062f, 0.024f, UiRenderer.BadgeBgGreen, UiRenderer.StatusGreen);

            UiRenderer.Text(UiRenderer.Clip(Callouts.CallTitle, 38), x + 0.010f, callY + 0.038f, 0.28f, UiRenderer.TextPrimary, 4, 1);
            UiRenderer.Text(UiRenderer.Clip(Callouts.CallDetails, 110), x + 0.010f, callY + 0.070f, 0.22f, UiRenderer.TextMuted, 0, 1, x + w - 0.012f);

            // Quick Actions
            float actY = callY + callH + 0.018f;
            UiRenderer.Text("QUICK ACTIONS", x, actY, 0.23f, UiRenderer.TextMuted, 4, 1);
            string[] actions = {
                "Accept / Request New 911 Callout",
                "Run Nearest Pedestrian ID (Open Ped Card)",
                "Run Nearest Vehicle Plate (Open DMV Card)"
            };
            for (int i = 0; i < actions.Length; i++)
            {
                float ry = actY + 0.026f + i * 0.044f;
                bool sel = _selectedIndex == i;
                UiRenderer.Card(x, ry, w, 0.037f, sel ? UiRenderer.BgCardHover : UiRenderer.BgCard, sel ? UiRenderer.AccentBlue : UiRenderer.BorderDim);
                UiRenderer.Text(actions[i], x + 0.012f, ry + 0.008f, 0.24f, UiRenderer.TextPrimary, 0, 1);
                if (sel) UiRenderer.Text("ENTER", x + w - 0.044f, ry + 0.009f, 0.20f, UiRenderer.AccentBlue, 4, 0);
            }
        }

        private static void DrawStatTile(float x, float y, float w, float h, string label, string value, UiColor accent)
        {
            UiRenderer.Card(x, y, w, h, UiRenderer.BgCard, UiRenderer.BorderDim);
            UiRenderer.RectTopLeft(x, y, w, 0.003f, accent);
            UiRenderer.Text(label, x + w * 0.5f, y + 0.013f, 0.20f, UiRenderer.TextMuted, 4, 0);
            UiRenderer.Text(value, x + w * 0.5f, y + 0.036f, 0.42f, UiRenderer.TextPrimary, 4, 0);
        }

        private static void DrawPedTab(float x, float y, float w, float h)
        {
            UiRenderer.Text("PEDESTRIAN RECORDS (NCIC)", x, y, 0.26f, UiRenderer.TextPrimary, 4, 1);
            List<PedRecord> list = GetPedList();
            if (list.Count == 0)
            {
                UiRenderer.Card(x, y + 0.032f, w, 0.08f, UiRenderer.BgCard, UiRenderer.BorderDim);
                UiRenderer.Text("No subjects scanned yet. Stop a car or go to OVERVIEW -> Run Nearest Ped ID.", x + 0.012f, y + 0.060f, 0.23f, UiRenderer.TextMuted, 0, 1);
                return;
            }

            int sel = Math.Min(_selectedIndex, list.Count - 1);
            float listW = w * 0.44f;
            float cardX = x + listW + 0.012f;
            float cardW = w - listW - 0.012f;

            int visible = Math.Min(9, list.Count);
            int start = Math.Max(0, sel - 4);
            if (start + visible > list.Count) start = Math.Max(0, list.Count - visible);

            for (int i = 0; i < visible; i++)
            {
                int idx = start + i;
                PedRecord r = list[idx];
                float ry = y + 0.032f + i * 0.050f;
                bool active = idx == sel;
                UiRenderer.Card(x, ry, listW, 0.043f, active ? UiRenderer.BgCardHover : UiRenderer.BgCard, active ? UiRenderer.AccentBlue : UiRenderer.BorderDim);
                UiRenderer.Text(UiRenderer.Clip(r.FullName, 20), x + 0.008f, ry + 0.005f, 0.23f, UiRenderer.TextPrimary, 4, 1);
                UiRenderer.Text("DOB " + r.DOB, x + 0.008f, ry + 0.023f, 0.19f, UiRenderer.TextMuted, 0, 1);
                if (r.HasWarrant) UiRenderer.Badge("WRT", x + listW - 0.038f, ry + 0.010f, 0.032f, 0.021f, UiRenderer.BadgeBgRed, UiRenderer.StatusRed);
            }

            // Detailed Right-Hand ID Card
            PedRecord d = list[sel];
            UiRenderer.Card(cardX, y + 0.032f, cardW, 0.40f, UiRenderer.BgCard, d.HasWarrant ? UiRenderer.StatusRed : UiRenderer.BorderDim);
            UiRenderer.Text(d.FullName.ToUpper(), cardX + 0.010f, y + 0.045f, 0.30f, UiRenderer.TextPrimary, 4, 1);
            UiRenderer.Text(d.Gender + "  •  DOB: " + d.DOB, cardX + 0.010f, y + 0.078f, 0.22f, UiRenderer.TextMuted, 0, 1);
            UiRenderer.Text("ADDR: " + d.Address, cardX + 0.010f, y + 0.102f, 0.22f, UiRenderer.TextMuted, 0, 1);

            bool licOk = d.License == LicenseStatus.Valid;
            UiRenderer.Badge("LIC: " + d.License.ToString().ToUpper(), cardX + 0.010f, y + 0.140f, cardW - 0.020f, 0.028f,
                licOk ? UiRenderer.BadgeBgGreen : UiRenderer.BadgeBgAmber, licOk ? UiRenderer.StatusGreen : UiRenderer.StatusAmber);

            UiRenderer.Badge(d.HasWarrant ? "ACTIVE WARRANT" : "NO WARRANTS", cardX + 0.010f, y + 0.176f, cardW - 0.020f, 0.028f,
                d.HasWarrant ? UiRenderer.BadgeBgRed : UiRenderer.BadgeBgGreen, d.HasWarrant ? UiRenderer.StatusRed : UiRenderer.StatusGreen);

            UiRenderer.Badge(d.OnProbation ? "ON PROBATION" : "NO PROBATION", cardX + 0.010f, y + 0.212f, cardW - 0.020f, 0.028f,
                d.OnProbation ? UiRenderer.BadgeBgAmber : UiRenderer.BadgeBgBlue, d.OnProbation ? UiRenderer.StatusAmber : UiRenderer.TextMuted);

            UiRenderer.Text("CCW: " + d.WeaponPermit, cardX + 0.010f, y + 0.252f, 0.22f, UiRenderer.TextPrimary, 0, 1);
            if (d.HasWarrant)
                UiRenderer.Text("Warrant: " + UiRenderer.Clip(d.WarrantReason, 32), cardX + 0.010f, y + 0.278f, 0.21f, UiRenderer.StatusRed, 0, 1);
            UiRenderer.Text("History: " + UiRenderer.Clip(d.PriorHistory, 60), cardX + 0.010f, y + 0.308f, 0.20f, UiRenderer.TextMuted, 0, 1, cardX + cardW - 0.010f);

            UiRenderer.Badge("ENTER: CREATE REPORT", cardX + 0.010f, y + 0.388f, cardW - 0.020f, 0.032f, UiRenderer.BgNavActive, UiRenderer.TextPrimary);
        }

        private static void DrawVehicleTab(float x, float y, float w, float h)
        {
            UiRenderer.Text("DMV VEHICLE LOOKUP", x, y, 0.26f, UiRenderer.TextPrimary, 4, 1);
            List<VehicleRecord> list = GetVehicleList();
            if (list.Count == 0)
            {
                UiRenderer.Card(x, y + 0.032f, w, 0.08f, UiRenderer.BgCard, UiRenderer.BorderDim);
                UiRenderer.Text("No vehicles scanned yet. Drive with ALPR ON or go to OVERVIEW -> Run Nearest Plate.", x + 0.012f, y + 0.060f, 0.23f, UiRenderer.TextMuted, 0, 1);
                return;
            }

            int sel = Math.Min(_selectedIndex, list.Count - 1);
            float listW = w * 0.44f;
            float cardX = x + listW + 0.012f;
            float cardW = w - listW - 0.012f;

            int visible = Math.Min(9, list.Count);
            int start = Math.Max(0, sel - 4);
            if (start + visible > list.Count) start = Math.Max(0, list.Count - visible);

            for (int i = 0; i < visible; i++)
            {
                int idx = start + i;
                VehicleRecord v = list[idx];
                float ry = y + 0.032f + i * 0.050f;
                bool active = idx == sel;
                UiRenderer.Card(x, ry, listW, 0.043f, active ? UiRenderer.BgCardHover : UiRenderer.BgCard, active ? UiRenderer.AccentBlue : UiRenderer.BorderDim);
                UiRenderer.Text(v.Plate, x + 0.008f, ry + 0.005f, 0.23f, UiRenderer.TextPrimary, 4, 1);
                UiRenderer.Text(UiRenderer.Clip(v.ModelName, 18), x + 0.008f, ry + 0.023f, 0.19f, UiRenderer.TextMuted, 0, 1);
                if (v.IsStolen) UiRenderer.Badge("STLN", x + listW - 0.040f, ry + 0.010f, 0.034f, 0.021f, UiRenderer.BadgeBgRed, UiRenderer.StatusRed);
            }

            VehicleRecord d = list[sel];
            UiRenderer.Card(cardX, y + 0.032f, cardW, 0.36f, UiRenderer.BgCard, d.IsStolen ? UiRenderer.StatusRed : UiRenderer.BorderDim);
            // Stylized license plate badge
            UiRenderer.Card(cardX + 0.012f, y + 0.048f, cardW - 0.024f, 0.052f, new UiColor(235, 240, 248, 255), UiRenderer.AccentBlue);
            UiRenderer.Text(d.Plate, cardX + cardW * 0.5f, y + 0.057f, 0.38f, new UiColor(18, 42, 92, 255), 4, 0);

            UiRenderer.Text("MODEL: " + d.ModelName.ToUpper(), cardX + 0.010f, y + 0.114f, 0.24f, UiRenderer.TextPrimary, 4, 1);
            UiRenderer.Text("OWNER: " + d.OwnerName, cardX + 0.010f, y + 0.142f, 0.22f, UiRenderer.TextMuted, 0, 1);
            UiRenderer.Text("ADDR: " + d.OwnerAddress, cardX + 0.010f, y + 0.166f, 0.21f, UiRenderer.TextMuted, 0, 1);

            UiRenderer.Badge(d.IsStolen ? "REPORTED STOLEN" : "NOT STOLEN", cardX + 0.010f, y + 0.204f, cardW - 0.020f, 0.028f,
                d.IsStolen ? UiRenderer.BadgeBgRed : UiRenderer.BadgeBgGreen, d.IsStolen ? UiRenderer.StatusRed : UiRenderer.StatusGreen);
            UiRenderer.Badge(d.RegistrationValid ? "REG: VALID" : "REG: EXPIRED", cardX + 0.010f, y + 0.240f, cardW - 0.020f, 0.028f,
                d.RegistrationValid ? UiRenderer.BadgeBgGreen : UiRenderer.BadgeBgAmber, d.RegistrationValid ? UiRenderer.StatusGreen : UiRenderer.StatusAmber);
            UiRenderer.Badge(d.InsuranceValid ? "INS: VALID" : "INS: NONE", cardX + 0.010f, y + 0.276f, cardW - 0.020f, 0.028f,
                d.InsuranceValid ? UiRenderer.BadgeBgGreen : UiRenderer.BadgeBgAmber, d.InsuranceValid ? UiRenderer.StatusGreen : UiRenderer.StatusAmber);
            UiRenderer.Badge("OWNER LIC: " + d.OwnerLicense.ToString().ToUpper(), cardX + 0.010f, y + 0.312f, cardW - 0.020f, 0.028f,
                d.OwnerLicense == LicenseStatus.Valid ? UiRenderer.BadgeBgGreen : UiRenderer.BadgeBgAmber,
                d.OwnerLicense == LicenseStatus.Valid ? UiRenderer.StatusGreen : UiRenderer.StatusAmber);
        }

        private static void DrawAlprTab(float x, float y, float w, float h)
        {
            UiRenderer.Text("RECENT ALPR ALERTS (" + PoliceData.RecentAlprHits.Count + ")", x, y, 0.26f, UiRenderer.TextPrimary, 4, 1);
            if (PoliceData.RecentAlprHits.Count == 0)
            {
                UiRenderer.Card(x, y + 0.032f, w, 0.08f, UiRenderer.BgCard, UiRenderer.BorderDim);
                UiRenderer.Text("No ALPR hits yet. Patrol in a Sheriff/Police cruiser to scan traffic.", x + 0.012f, y + 0.060f, 0.23f, UiRenderer.TextMuted, 0, 1);
                return;
            }

            int visible = Math.Min(9, PoliceData.RecentAlprHits.Count);
            for (int i = 0; i < visible; i++)
            {
                VehicleRecord v = PoliceData.RecentAlprHits[i];
                float ry = y + 0.032f + i * 0.049f;
                bool sel = i == _selectedIndex;
                UiRenderer.Card(x, ry, w, 0.042f, sel ? UiRenderer.BgCardHover : UiRenderer.BgCard, v.IsStolen ? UiRenderer.StatusRed : UiRenderer.StatusAmber);
                UiRenderer.Text(v.Plate + "  •  " + UiRenderer.Clip(v.ModelName, 14), x + 0.010f, ry + 0.008f, 0.24f, UiRenderer.TextPrimary, 4, 1);
                UiRenderer.Text("Owner: " + UiRenderer.Clip(v.OwnerName, 18), x + 0.165f, ry + 0.010f, 0.21f, UiRenderer.TextMuted, 0, 1);

                string tag = v.IsStolen ? "STOLEN" : (v.OwnerLicense != LicenseStatus.Valid ? "SUSP LIC" : "EXP REG");
                UiRenderer.Badge(tag, x + w - 0.072f, ry + 0.009f, 0.064f, 0.023f,
                    v.IsStolen ? UiRenderer.BadgeBgRed : UiRenderer.BadgeBgAmber,
                    v.IsStolen ? UiRenderer.StatusRed : UiRenderer.StatusAmber);
            }
        }

        private static void DrawReportTab(float x, float y, float w, float h)
        {
            string subName = PoliceData.LastInspectedPed != null ? PoliceData.LastInspectedPed.FullName : "Unknown Subject";
            UiRenderer.Text("PENAL CODE REPORT  •  " + subName.ToUpper(), x, y, 0.24f, UiRenderer.TextPrimary, 4, 1);

            // Row 0: Disposition selector
            float r0 = y + 0.028f;
            bool sel0 = _selectedIndex == 0;
            UiRenderer.Card(x, r0, w, 0.038f, sel0 ? UiRenderer.BgCardHover : UiRenderer.BgCard, sel0 ? UiRenderer.AccentBlue : UiRenderer.BorderDim);
            UiRenderer.Text("DISPOSITION (ENTER TO CYCLE):", x + 0.010f, r0 + 0.009f, 0.21f, UiRenderer.TextMuted, 4, 1);
            UiColor outBg = _draftOutcome == ReportOutcome.Arrest ? UiRenderer.BadgeBgRed : (_draftOutcome == ReportOutcome.Citation ? UiRenderer.BadgeBgAmber : UiRenderer.BadgeBgGreen);
            UiColor outFg = _draftOutcome == ReportOutcome.Arrest ? UiRenderer.StatusRed : (_draftOutcome == ReportOutcome.Citation ? UiRenderer.StatusAmber : UiRenderer.StatusGreen);
            UiRenderer.Badge(_draftOutcome.ToString().ToUpper(), x + w - 0.096f, r0 + 0.006f, 0.088f, 0.026f, outBg, outFg);

            // Totals calculation
            int fine = 0; int months = 0;
            foreach (ChargeDef cd in _draftCharges) { fine += cd.BaseFine; months += cd.MaxMonths; }

            // Row 1: Submit to Court
            float r1 = r0 + 0.044f;
            bool sel1 = _selectedIndex == 1;
            UiRenderer.Card(x, r1, w, 0.038f, sel1 ? new UiColor(26, 112, 62, 245) : UiRenderer.BadgeBgGreen, sel1 ? UiRenderer.StatusGreen : UiRenderer.BorderDim);
            UiRenderer.Text(string.Format("SUBMIT TO COURT   |   {0} Charges   •   ${1:N0} Fine   •   {2} Mo Max", _draftCharges.Count, fine, months),
                x + w * 0.5f, r1 + 0.009f, 0.22f, UiRenderer.TextPrimary, 4, 0);

            // Rows 2+: California Penal Code list
            int listRows = 8;
            int totalCh = PoliceData.PenalCode.Count;
            int curCh = Math.Max(0, _selectedIndex - 2);
            int start = Math.Max(0, curCh - 3);
            if (start + listRows > totalCh) start = Math.Max(0, totalCh - listRows);

            for (int i = 0; i < listRows && start + i < totalCh; i++)
            {
                int chIdx = start + i;
                ChargeDef c = PoliceData.PenalCode[chIdx];
                bool sel = (_selectedIndex == chIdx + 2);
                bool added = _draftCharges.Contains(c);
                float ry = r1 + 0.048f + i * 0.044f;

                UiRenderer.Card(x, ry, w, 0.038f, sel ? UiRenderer.BgCardHover : UiRenderer.BgCard, added ? UiRenderer.StatusGreen : (sel ? UiRenderer.AccentBlue : UiRenderer.BorderDim));
                UiRenderer.Text((added ? "[X] " : "[ ] ") + c.Code + " - " + UiRenderer.Clip(c.Title, 28),
                    x + 0.008f, ry + 0.008f, 0.21f, added ? UiRenderer.StatusGreen : UiRenderer.TextPrimary, 0, 1);
                UiRenderer.Badge(c.IsFelony ? "FELONY" : "$" + c.BaseFine, x + w - 0.068f, ry + 0.007f, 0.060f, 0.024f,
                    c.IsFelony ? UiRenderer.BadgeBgRed : UiRenderer.BadgeBgBlue,
                    c.IsFelony ? UiRenderer.StatusRed : UiRenderer.AccentBlue);
            }
        }

        private static void DrawDocketTab(float x, float y, float w, float h)
        {
            UiRenderer.Text("FILED REPORTS & COURT DOCKET (" + PoliceData.Reports.Count + ")", x, y, 0.25f, UiRenderer.TextPrimary, 4, 1);
            if (PoliceData.Reports.Count == 0)
            {
                UiRenderer.Card(x, y + 0.032f, w, 0.08f, UiRenderer.BgCard, UiRenderer.BorderDim);
                UiRenderer.Text("No reports filed yet. Submit a citation/arrest or have Deputy Van write one.", x + 0.012f, y + 0.060f, 0.22f, UiRenderer.TextMuted, 0, 1);
                return;
            }

            int sel = Math.Min(_selectedIndex, PoliceData.Reports.Count - 1);
            int visible = Math.Min(6, PoliceData.Reports.Count);
            int start = Math.Max(0, sel - 2);
            if (start + visible > PoliceData.Reports.Count) start = Math.Max(0, PoliceData.Reports.Count - visible);

            for (int i = 0; i < visible; i++)
            {
                int idx = start + i;
                CaseReport r = PoliceData.Reports[idx];
                float ry = y + 0.032f + i * 0.050f;
                bool active = idx == sel;
                UiRenderer.Card(x, ry, w, 0.043f, active ? UiRenderer.BgCardHover : UiRenderer.BgCard, active ? UiRenderer.AccentBlue : UiRenderer.BorderDim);
                UiRenderer.Text(r.CaseNumber + "  •  " + UiRenderer.Clip(r.SubjectName, 18), x + 0.010f, ry + 0.005f, 0.23f, UiRenderer.TextPrimary, 4, 1);
                UiRenderer.Text("By " + UiRenderer.Clip(r.OfficerName, 18) + "  •  " + r.Charges.Count + " chg", x + 0.010f, ry + 0.023f, 0.19f, UiRenderer.TextMuted, 0, 1);

                string badgeTxt = r.CourtResolved ? "VERDICT" : (r.Outcome == ReportOutcome.Warning ? "WARNING" : "PENDING");
                UiRenderer.Badge(badgeTxt, x + w - 0.072f, ry + 0.010f, 0.064f, 0.023f,
                    r.CourtResolved ? UiRenderer.BadgeBgGreen : (r.Outcome == ReportOutcome.Warning ? UiRenderer.BadgeBgBlue : UiRenderer.BadgeBgAmber),
                    r.CourtResolved ? UiRenderer.StatusGreen : (r.Outcome == ReportOutcome.Warning ? UiRenderer.AccentBlue : UiRenderer.StatusAmber));
            }

            // Narrative & verdict preview card at bottom
            CaseReport cur = PoliceData.Reports[sel];
            float pTop = y + 0.345f;
            UiRenderer.Card(x, pTop, w, 0.130f, UiRenderer.BgCard, UiRenderer.BorderDim);
            string verdictStr = cur.CourtResolved ? cur.CourtVerdict : (cur.Outcome == ReportOutcome.Warning ? "Verbal Warning — Case Closed" : "Awaiting Court Hearing...");
            UiRenderer.Text("VERDICT: " + UiRenderer.Clip(verdictStr, 48), x + 0.010f, pTop + 0.010f, 0.22f,
                cur.CourtResolved ? UiRenderer.StatusGreen : UiRenderer.StatusAmber, 4, 1);
            UiRenderer.Text(UiRenderer.Clip(cur.Narrative, 170), x + 0.010f, pTop + 0.038f, 0.20f, UiRenderer.TextMuted, 0, 1, x + w - 0.010f);
        }
    }
}
