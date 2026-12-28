using System;
using System.Collections.Generic;
using GTA;
using LemonUI;
using LemonUI.Menus;

namespace BlueLineLSPDFR
{
    public static class VulcanMDT
    {
        public static NativeMenu MainMdtMenu;
        private static NativeMenu _pedMenu;
        private static NativeMenu _vehMenu;
        private static NativeMenu _alprMenu;
        private static NativeMenu _reportBuilderMenu;
        private static NativeMenu _chargePickerMenu;
        private static NativeMenu _docketMenu;
        private static NativeMenu _cachedBackupMenu;

        private static bool _mdtWasOpen = false;
        private static bool _pedWasOpen = false;
        private static bool _vehWasOpen = false;
        private static bool _alprWasOpen = false;
        private static bool _docketWasOpen = false;

        private static readonly List<ChargeDef> _draftCharges = new List<ChargeDef>();
        private static ReportOutcome _draftOutcome = ReportOutcome.Citation;

        public static void Initialize(ObjectPool pool, NativeMenu backupMenu)
        {
            _cachedBackupMenu = backupMenu;

            MainMdtMenu = new NativeMenu("Vulcan MDT", PoliceData.Callsign + " | " + PoliceData.AgencyName);
            _pedMenu = new NativeMenu("MDT: Ped Lookup", "Person Records & Flags");
            _vehMenu = new NativeMenu("MDT: Vehicle Lookup", "Plates, Owners & Registration");
            _alprMenu = new NativeMenu("MDT: Recent ALPR Hits", "Flagged Vehicles");
            _reportBuilderMenu = new NativeMenu("MDT: New Report", "California Penal Code Builder");
            _chargePickerMenu = new NativeMenu("MDT: Add Penal Code Charge", "Select Offenses");
            _docketMenu = new NativeMenu("MDT: Reports & Court Docket", "Filed Cases & Verdicts");

            pool.Add(MainMdtMenu);
            pool.Add(_pedMenu);
            pool.Add(_vehMenu);
            pool.Add(_alprMenu);
            pool.Add(_reportBuilderMenu);
            pool.Add(_chargePickerMenu);
            pool.Add(_docketMenu);

            _pedMenu.Parent = MainMdtMenu;
            _vehMenu.Parent = MainMdtMenu;
            _alprMenu.Parent = MainMdtMenu;
            _reportBuilderMenu.Parent = MainMdtMenu;
            _chargePickerMenu.Parent = _reportBuilderMenu;
            _docketMenu.Parent = MainMdtMenu;

            RebuildDashboard();
        }

        public static void Process()
        {
            if (MainMdtMenu.Visible && !_mdtWasOpen) RebuildDashboard();
            _mdtWasOpen = MainMdtMenu.Visible;

            if (_pedMenu.Visible && !_pedWasOpen) RebuildPedLookup();
            _pedWasOpen = _pedMenu.Visible;

            if (_vehMenu.Visible && !_vehWasOpen) RebuildVehLookup();
            _vehWasOpen = _vehMenu.Visible;

            if (_alprMenu.Visible && !_alprWasOpen) RebuildAlpr();
            _alprWasOpen = _alprMenu.Visible;

            if (_docketMenu.Visible && !_docketWasOpen) RebuildDocket();
            _docketWasOpen = _docketMenu.Visible;
        }

        private static void RebuildDashboard()
        {
            MainMdtMenu.Clear();
            MainMdtMenu.Subtitle = string.Format("Stops:{0} | Plates:{1} | ALPR:{2} | Arrests:{3}",
                PoliceData.StopsCount, PoliceData.PlatesRunCount, PoliceData.AlprHitsCount, PoliceData.ArrestsCount);

            NativeItem callStatus = new NativeItem("Active Call: " + Callouts.CallTitle, Callouts.CallDetails);
            MainMdtMenu.Add(callStatus);

            NativeItem pedBtn = new NativeItem("Ped Lookup", "View stopped/searched suspect records.");
            pedBtn.Activated += (s, e) => { MainMdtMenu.Visible = false; RebuildPedLookup(); _pedMenu.Visible = true; };
            MainMdtMenu.Add(pedBtn);

            NativeItem vehBtn = new NativeItem("Vehicle Lookup", "Check plates, owners, insurance & stolen status.");
            vehBtn.Activated += (s, e) => { MainMdtMenu.Visible = false; RebuildVehLookup(); _vehMenu.Visible = true; };
            MainMdtMenu.Add(vehBtn);

            NativeItem alprBtn = new NativeItem("Recent ALPR Alerts (" + PoliceData.RecentAlprHits.Count + ")", "Review flagged vehicles scanned on patrol.");
            alprBtn.Activated += (s, e) => { MainMdtMenu.Visible = false; RebuildAlpr(); _alprMenu.Visible = true; };
            MainMdtMenu.Add(alprBtn);

            NativeItem repBtn = new NativeItem("New Citation / Arrest Report", "Charge subject using California Penal Code.");
            repBtn.Activated += (s, e) => { MainMdtMenu.Visible = false; OpenNewReport(MainMdtMenu); };
            MainMdtMenu.Add(repBtn);

            NativeItem docketBtn = new NativeItem("Reports & Court Docket (" + PoliceData.Reports.Count + ")", "Inspect filed narratives & court sentences.");
            docketBtn.Activated += (s, e) => { MainMdtMenu.Visible = false; RebuildDocket(); _docketMenu.Visible = true; };
            MainMdtMenu.Add(docketBtn);

            if (_cachedBackupMenu != null)
            {
                NativeItem bkpBtn = new NativeItem("Dispatch Backup & Services", "Code 1/2/3 units, EMS, Fire, Coroner, Tow.");
                bkpBtn.Activated += (s, e) => { MainMdtMenu.Visible = false; _cachedBackupMenu.Visible = true; };
                MainMdtMenu.Add(bkpBtn);
            }
        }

        private static void RebuildPedLookup()
        {
            _pedMenu.Clear();

            NativeItem scanNearest = new NativeItem("Run Nearest Ped ID", "Inspect closest civilian/suspect near you.");
            scanNearest.Activated += (s, e) =>
            {
                Ped p = SuspectAndEvidence.FindNearestInteractablePed(10f);
                if (p != null)
                {
                    PoliceData.LastInspectedPed = PoliceData.GetOrCreatePedRecord(p);
                    RebuildPedLookup();
                }
                else
                {
                    PoliceData.Notify("~y~No ped within 10m.");
                }
            };
            _pedMenu.Add(scanNearest);

            if (PoliceData.LastInspectedPed != null)
            {
                AddPedRecordItems(_pedMenu, PoliceData.LastInspectedPed, true);
            }

            foreach (KeyValuePair<int, PedRecord> kv in PoliceData.PedCache)
            {
                if (PoliceData.LastInspectedPed != null && kv.Value == PoliceData.LastInspectedPed) continue;
                AddPedRecordItems(_pedMenu, kv.Value, false);
                if (_pedMenu.Items.Count > 16) break;
            }
        }

        private static void AddPedRecordItems(NativeMenu menu, PedRecord rec, bool expanded)
        {
            string flags = (rec.HasWarrant ? "~r~[WARRANT] " : "") + (rec.OnProbation ? "~o~[PROBATION] " : "") + "~w~" + rec.License;
            string desc = string.Format("DOB: {0} | Addr: {1} | CCW: {2} | {3}", rec.DOB, rec.Address, rec.WeaponPermit, rec.PriorHistory);
            NativeItem item = new NativeItem((expanded ? "> " : "") + rec.FullName + " (" + flags + ")", desc);
            item.Activated += (s, e) =>
            {
                PoliceData.LastInspectedPed = rec;
                menu.Visible = false;
                OpenNewReport(menu);
            };
            menu.Add(item);
        }

        private static void RebuildVehLookup()
        {
            _vehMenu.Clear();

            NativeItem runNearest = new NativeItem("Run Nearest Non-Police Plate", "Check plate of closest civilian vehicle.");
            runNearest.Activated += (s, e) =>
            {
                Vehicle[] vehs = World.GetNearbyVehicles(Game.Player.Character.Position, 16f);
                Vehicle best = null;
                foreach (Vehicle v in vehs)
                {
                    if (v != null && v.Exists() && v.ClassType != VehicleClass.Emergency) { best = v; break; }
                }
                if (best != null)
                {
                    PoliceData.PlatesRunCount++;
                    PoliceData.LastInspectedVehicle = PoliceData.GetOrCreateVehicleRecord(best, best.Driver);
                    RebuildVehLookup();
                }
                else
                {
                    PoliceData.Notify("~y~No vehicle within 16m.");
                }
            };
            _vehMenu.Add(runNearest);

            if (PoliceData.LastInspectedVehicle != null)
            {
                AddVehicleRecordItem(_vehMenu, PoliceData.LastInspectedVehicle, true);
            }

            foreach (KeyValuePair<int, VehicleRecord> kv in PoliceData.VehicleCache)
            {
                if (PoliceData.LastInspectedVehicle != null && kv.Value == PoliceData.LastInspectedVehicle) continue;
                AddVehicleRecordItem(_vehMenu, kv.Value, false);
                if (_vehMenu.Items.Count > 16) break;
            }
        }

        private static void AddVehicleRecordItem(NativeMenu menu, VehicleRecord v, bool expanded)
        {
            string flags = (v.IsStolen ? "~r~STOLEN " : "") + (v.OwnerLicense != LicenseStatus.Valid ? "~o~Owner:" + v.OwnerLicense + " " : "~g~Clear ");
            string desc = string.Format("Owner: {0} ({1}) | Reg: {2} | Ins: {3}",
                v.OwnerName, v.OwnerAddress, v.RegistrationValid ? "Valid" : "EXPIRED", v.InsuranceValid ? "Valid" : "NONE");
            NativeItem item = new NativeItem((expanded ? "> " : "") + v.Plate + " - " + v.ModelName + " [" + flags + "~w~]", desc);
            menu.Add(item);
        }

        private static void RebuildAlpr()
        {
            _alprMenu.Clear();
            if (PoliceData.RecentAlprHits.Count == 0)
            {
                _alprMenu.Add(new NativeItem("No ALPR alerts yet", "Drive your cruiser on patrol to scan nearby plates."));
                return;
            }
            foreach (VehicleRecord v in PoliceData.RecentAlprHits)
            {
                AddVehicleRecordItem(_alprMenu, v, false);
            }
        }

        public static void OpenNewReport(NativeMenu returnMenu)
        {
            if (returnMenu != null) _reportBuilderMenu.Parent = returnMenu;
            if (PoliceData.LastInspectedPed == null)
            {
                Ped p = SuspectAndEvidence.FindNearestInteractablePed(10f);
                if (p != null) PoliceData.LastInspectedPed = PoliceData.GetOrCreatePedRecord(p);
            }
            RebuildReportBuilder();
            _reportBuilderMenu.Visible = true;
        }

        private static void RebuildReportBuilder()
        {
            _reportBuilderMenu.Clear();
            string subName = PoliceData.LastInspectedPed != null ? PoliceData.LastInspectedPed.FullName : "Unknown Subject";
            _reportBuilderMenu.Subtitle = "Subject: " + subName;

            NativeListItem<string> outcomeList = new NativeListItem<string>("Outcome", "Use Left/Right to choose disposition.",
                new string[] { "Warning", "Citation", "Arrest" });
            outcomeList.SelectedIndex = (int)_draftOutcome;
            outcomeList.Activated += (s, e) => _draftOutcome = (ReportOutcome)outcomeList.SelectedIndex;
            _reportBuilderMenu.Add(outcomeList);

            NativeItem addCharge = new NativeItem("+ Add California Penal Code Charge", "Pick violations from VC / PC / HS database.");
            addCharge.Activated += (s, e) =>
            {
                _draftOutcome = (ReportOutcome)outcomeList.SelectedIndex;
                _reportBuilderMenu.Visible = false;
                RebuildChargePicker();
                _chargePickerMenu.Visible = true;
            };
            _reportBuilderMenu.Add(addCharge);

            int totalFine = 0;
            int totalMonths = 0;
            foreach (ChargeDef c in _draftCharges)
            {
                totalFine += c.BaseFine;
                totalMonths += c.MaxMonths;
                string tag = c.IsFelony ? "~r~[FELONY]~w~ " : "~y~[INF/MISD]~w~ ";
                _reportBuilderMenu.Add(new NativeItem(tag + c.Code + " - " + c.Title,
                    string.Format("Fine: ${0} | Max Prison: {1} mo", c.BaseFine, c.MaxMonths)));
            }

            NativeItem clearDraft = new NativeItem("Clear Draft Charges (" + _draftCharges.Count + ")", "Reset selected charges.");
            clearDraft.Activated += (s, e) =>
            {
                _draftOutcome = (ReportOutcome)outcomeList.SelectedIndex;
                _draftCharges.Clear();
                RebuildReportBuilder();
            };
            _reportBuilderMenu.Add(clearDraft);

            NativeItem submitBtn = new NativeItem("~g~[FILE REPORT & SEND TO COURT]",
                string.Format("Submit Report | Est. Fine: ${0:N0} | Max: {1} mo", totalFine, totalMonths));
            submitBtn.Activated += (s, e) =>
            {
                _draftOutcome = (ReportOutcome)outcomeList.SelectedIndex;
                string dob = PoliceData.LastInspectedPed != null ? PoliceData.LastInspectedPed.DOB : "Unknown";
                string loc = PoliceData.GetStreetName(Game.Player.Character.Position);
                string nar = string.Format("On patrol at {0}, {1} contacted {2} ({3}). Resulting disposition: {4} with {5} charge(s).",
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

                PoliceData.Notify("~g~[Vulcan MDT]~w~ Report filed for " + subName + " & sent to Court Docket!");
                _draftCharges.Clear();
                _reportBuilderMenu.Visible = false;
                if (_draftOutcome == ReportOutcome.Warning || _draftOutcome == ReportOutcome.Citation)
                {
                    if (TrafficStopAndALPR.State == StopState.Stopped || TrafficStopAndALPR.State == StopState.PullingOver)
                        TrafficStopAndALPR.DismissTrafficStop();
                }
            };
            _reportBuilderMenu.Add(submitBtn);
        }

        private static void RebuildChargePicker()
        {
            _chargePickerMenu.Clear();
            foreach (ChargeDef c in PoliceData.PenalCode)
            {
                string tag = c.IsFelony ? "~r~[FELONY]~w~ " : "~b~[" + c.Category + "]~w~ ";
                NativeItem item = new NativeItem(tag + c.Code + ": " + c.Title,
                    string.Format("Fine: ${0} | Max: {1} mo", c.BaseFine, c.MaxMonths));
                ChargeDef captured = c;
                item.Activated += (s, e) =>
                {
                    if (!_draftCharges.Contains(captured)) _draftCharges.Add(captured);
                    _chargePickerMenu.Visible = false;
                    RebuildReportBuilder();
                    _reportBuilderMenu.Visible = true;
                };
                _chargePickerMenu.Add(item);
            }
        }

        private static void RebuildDocket()
        {
            _docketMenu.Clear();
            if (PoliceData.Reports.Count == 0)
            {
                _docketMenu.Add(new NativeItem("No filed reports yet", "Issue warnings, citations, or arrests to populate docket."));
                return;
            }
            foreach (CaseReport r in PoliceData.Reports)
            {
                string verdict = r.CourtResolved ? "~g~" + r.CourtVerdict : (r.Outcome == ReportOutcome.Warning ? "~b~Warning Logged" : "~y~Awaiting Court Hearing...");
                string desc = string.Format("By {0} | {1} | Charges: {2} | {3}",
                    r.OfficerName, r.Timestamp, r.Charges.Count, r.Narrative);
                _docketMenu.Add(new NativeItem(r.CaseNumber + " - " + r.SubjectName + " [" + verdict + "~w~]", desc));
            }
        }
    }
}
