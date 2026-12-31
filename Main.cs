using System;
using System.Drawing;
using System.Runtime.InteropServices;
using GTA;
using GTA.Math;
using GTA.Native;
using LemonUI;
using LemonUI.Elements;
using LemonUI.Menus;

namespace BlueLineLSPDFR
{
    public class Main : Script
    {
        [DllImport("user32.dll")]
        private static extern short GetAsyncKeyState(int vKey);

        private const int VK_F7 = 0x76;
        private const int VK_F10 = 0x79;
        private const int VK_B = 0x42;
        private const int VK_C = 0x43;

        private bool _f7WasDown = false;
        private bool _f10WasDown = false;
        private bool _bWasDown = false;
        private bool _cWasDown = false;
        private bool _wasOnCallout = false;

        private readonly ObjectPool _pool = new ObjectPool();
        private NativeMenu _mainMenu;
        private NativeMenu _dutyMenu;
        private NativeMenu _wardrobeMenu;
        private NativeMenu _stopMenu;
        private NativeMenu _suspectMenu;
        private NativeMenu _backupMenu;
        private NativeMenu _calloutMenu;
        private NativeMenu _aiChatMenu;
        private NativeMenu _animMenu;

        private int _lastSlowTick = 0;
        private int _lastInputMs = 0;
        private int _lastDownTapMs = 0;

        private int _ctxHoldStartMs = 0;
        private bool _ctxHoldFired = false;

        public Main()
        {
            Tick += OnTick;
            Aborted += OnAborted;
            Interval = 0;

            PoliceData.LoadCareer();
            DutyAndTrunk.InitializeBlips();

            _mainMenu = new NativeMenu("BLUELINE PATROL", PoliceData.Callsign + " | " + PoliceData.GetRankTitle(PoliceData.OfficerXP) + " | $" + PoliceData.OfficerCash);
            _dutyMenu = DutyAndTrunk.BuildMenu(_pool);
            _wardrobeMenu = AppearanceAndFleet.BuildMenu(_pool);
            _stopMenu = TrafficStopAndALPR.BuildMenu(_pool);
            _suspectMenu = SuspectAndEvidence.BuildMenu(_pool);
            _backupMenu = PartnerAndBackup.BuildMenu(_pool);
            _calloutMenu = Callouts.BuildMenu(_pool);
            _aiChatMenu = AiChat.BuildMenu(_pool);
            _animMenu = OfficerAnimations.BuildMenu(_pool);

            AiChat.OpenStopMenuAction = () => _stopMenu.Visible = true;
            AiChat.OpenSuspectMenuAction = () => _suspectMenu.Visible = true;

            VulcanMDT.Initialize(_pool, _backupMenu);
            _pool.Add(_mainMenu);

            _dutyMenu.Parent = _mainMenu;
            _wardrobeMenu.Parent = _mainMenu;
            _stopMenu.Parent = _mainMenu;
            _suspectMenu.Parent = _mainMenu;
            _backupMenu.Parent = _mainMenu;
            _calloutMenu.Parent = _mainMenu;
            _aiChatMenu.Parent = _mainMenu;
            _animMenu.Parent = _mainMenu;

            StyleMenu(_mainMenu, Color.FromArgb(245, 14, 22, 38));
            StyleMenu(_dutyMenu, Color.FromArgb(245, 22, 62, 132));
            StyleMenu(DutyAndTrunk.ArmoryMenu, Color.FromArgb(245, 128, 28, 32));
            StyleMenu(DutyAndTrunk.GarageMenu, Color.FromArgb(245, 20, 96, 56));
            StyleMenu(DutyAndTrunk.BookingMenu, Color.FromArgb(245, 132, 82, 14));
            StyleMenu(_wardrobeMenu, Color.FromArgb(245, 38, 46, 64));
            StyleMenu(_stopMenu, Color.FromArgb(245, 138, 86, 12));
            StyleMenu(_suspectMenu, Color.FromArgb(245, 42, 52, 92));
            StyleMenu(_backupMenu, Color.FromArgb(245, 142, 24, 34));
            StyleMenu(_calloutMenu, Color.FromArgb(245, 14, 96, 108));
            StyleMenu(_aiChatMenu, Color.FromArgb(245, 18, 102, 64));
            StyleMenu(_animMenu, Color.FromArgb(245, 68, 44, 112));

            NativeListItem<string> quickStatus = new NativeListItem<string>("~b~Status", "Switch Available, Busy, Unavailable, or Off Duty.",
                new string[] { "10-41 Available", "10-6 Busy", "10-7 Unavail", "10-42 Off Duty" });
            quickStatus.Activated += (s, e) =>
            {
                if (quickStatus.SelectedIndex == 0) DutyAndTrunk.SetDutyStatus(DutyStatus.Available);
                else if (quickStatus.SelectedIndex == 1) DutyAndTrunk.SetDutyStatus(DutyStatus.Busy);
                else if (quickStatus.SelectedIndex == 2) DutyAndTrunk.SetDutyStatus(DutyStatus.Unavailable);
                else DutyAndTrunk.SetDutyStatus(DutyStatus.OffDuty);
            };
            _mainMenu.Add(quickStatus);

            NativeItem quickBackup = new NativeItem("~r~Quick Code 3 Backup", "Dispatches LSPD 2-Man Code 3 right now.");
            quickBackup.Activated += (s, e) => { _mainMenu.Visible = false; PartnerAndBackup.DispatchService(ServiceRole.LocalPatrol, 3); };
            _mainMenu.Add(quickBackup);

            NativeItem spikeBtn = new NativeItem("~y~Deploy Spike Strip", "Drops stingers on road to pop fleeing tires.");
            spikeBtn.Activated += (s, e) => { _mainMenu.Visible = false; QuickTouchAndRadar.DeploySpikeStrip(); };
            _mainMenu.Add(spikeBtn);

            NativeItem roadblockBtn = new NativeItem("~o~Call 2-Car Roadblock", "Spawns a police roadblock ahead.");
            roadblockBtn.Activated += (s, e) => { _mainMenu.Visible = false; QuickTouchAndRadar.DeployBackupRoadblock(); };
            _mainMenu.Add(roadblockBtn);

            NativeItem k9Btn = new NativeItem("~w~K9 Attack / Sniff Car", "Orders active K9 to bite runner or sniff car.");
            k9Btn.Activated += (s, e) => { _mainMenu.Visible = false; QuickTouchAndRadar.TriggerK9Action(); };
            _mainMenu.Add(k9Btn);

            NativeItem mdtItem = new NativeItem("~g~Open Vulcan MDT Tablet", "Records, mugshots, reports & court docket.");
            mdtItem.Activated += (s, e) => { _mainMenu.Visible = false; VulcanMDT.Open(0); };
            _mainMenu.Add(mdtItem);

            LinkSubmenu("~b~> Duty & Station HQ", "Status, Station Staff, Armory, Garage & Cells", _dutyMenu);
            LinkSubmenu("~p~> Animations & Stance", "Auto on 10-41 | Override Pose or Walkstyle", _animMenu);
            LinkSubmenu("~y~> Traffic Stop & DUI", "Lights/Siren, Stops, Breathalyzer & Photo ID", _stopMenu);
            LinkSubmenu("~o~> Suspect & Medical", "Cuff, Escort, Search, Red Medic Bag & Load", _suspectMenu);
            LinkSubmenu("~r~> Backup & Tactical", "Code 2/3, Sheriff, SWAT, K9, Air-1, EMS, Tow", _backupMenu);
            LinkSubmenu("~b~> 911 Dispatch & RP", "18 Realistic RP Callouts, Witnesses & De-escalate", _calloutMenu);
            LinkSubmenu("~g~> AI RP Chat & Voice", "Gemini live dialogue, Ped Voice toggle & cache", _aiChatMenu);
            LinkSubmenu("~w~> Wardrobe & Fleet", "EUP Sheriff outfits & 4 add-on patrol cars", _wardrobeMenu);
        }

        private void StyleMenu(NativeMenu menu, Color bannerColor)
        {
            if (menu == null) return;
            menu.Offset = new PointF(140f, 55f);
            menu.Width = 465f;
            menu.Banner = new ScaledRectangle(PointF.Empty, new SizeF(465f, 92f)) { Color = bannerColor };
            if (menu.BannerText != null)
            {
                menu.BannerText.Font = GTA.UI.Font.ChaletComprimeCologne;
            }
        }

        private void LinkSubmenu(string title, string desc, NativeMenu target)
        {
            NativeItem item = new NativeItem(title, desc);
            item.Activated += (s, e) =>
            {
                _mainMenu.Visible = false;
                target.Parent = _mainMenu;
                target.Visible = true;
            };
            _mainMenu.Add(item);
        }

        private void OnTick(object sender, EventArgs e)
        {
            _pool.Process();
            VulcanMDT.Process();

            QuickTouchAndRadar.Tick();
            OfficerAnimations.Tick();

            if (!VulcanMDT.IsVisible)
            {
                Ped pl = Game.Player.Character;
                bool inCruiser = pl.IsInVehicle() && pl.CurrentVehicle != null
                    && pl.CurrentVehicle.ClassType == VehicleClass.Emergency
                    && TrafficStopAndALPR.AlprEnabled;

                UiRenderer.DrawPatrolHud(
                    PoliceData.OnDuty,
                    PoliceData.Callsign,
                    Callouts.CallTitle,
                    Callouts.PendingType != CalloutType.None,
                    PoliceData.IsOfficerBleeding,
                    inCruiser,
                    TrafficStopAndALPR.LastAlprPlate,
                    TrafficStopAndALPR.LastAlprModel,
                    TrafficStopAndALPR.LastAlprStatus,
                    TrafficStopAndALPR.LastAlprLevel);

                AiChat.DrawDialogueHud();
                QuickTouchAndRadar.Draw();
            }

            if (PoliceData.TrafficDensityOverride >= 0f)
            {
                Function.Call(Hash.SET_VEHICLE_DENSITY_MULTIPLIER_THIS_FRAME, PoliceData.TrafficDensityOverride);
                Function.Call(Hash.SET_RANDOM_VEHICLE_DENSITY_MULTIPLIER_THIS_FRAME, PoliceData.TrafficDensityOverride);
            }

            HandleTouchAndControllerInputs();

            if (Game.GameTime - _lastSlowTick >= 350)
            {
                _lastSlowTick = Game.GameTime;
                DutyAndTrunk.UpdateMedicalTick(350);
                TrafficStopAndALPR.TickSlow();
                SuspectAndEvidence.TickSlow();
                PartnerAndBackup.TickSlow();
                Callouts.TickSlow();
                GlobalAI.TickSlow();
                AiChat.TickSlow();
                PoliceData.ProcessCourtDocket();

                if (_wasOnCallout && Callouts.ActiveType == CalloutType.None && PoliceData.OnDuty)
                {
                    _wasOnCallout = false;
                    PoliceData.ShiftCallouts++;
                    PoliceData.AwardCareer(75, 200, "911 Callout Resolved");
                }
                else
                {
                    _wasOnCallout = Callouts.ActiveType != CalloutType.None;
                }
            }

            DrawStationMarkersAndPrompts();
        }

        private void AcceptCalloutWithRecommendedBackup()
        {
            CalloutType accepted = Callouts.PendingType;
            Callouts.AcceptPendingCallout();

            bool prevSup = AiChat.SuppressRadio;
            AiChat.SuppressRadio = true;
            try
            {
                if (accepted == CalloutType.ArmedRobbery)
                {
                    PartnerAndBackup.DispatchService(ServiceRole.LocalPatrol, 3);
                    PartnerAndBackup.DispatchService(ServiceRole.SheriffBackup, 3);
                }
                else if (accepted == CalloutType.StolenSupercar)
                {
                    PartnerAndBackup.DispatchService(ServiceRole.StatePatrol, 3);
                    PartnerAndBackup.DispatchService(ServiceRole.AirSupport, 3);
                }
                else if (accepted == CalloutType.ShotsFired)
                {
                    PartnerAndBackup.DispatchCode3AllUnits();
                    PartnerAndBackup.DispatchService(ServiceRole.EMS, 3);
                }
                else if (accepted == CalloutType.StolenArmoredTruck)
                {
                    PartnerAndBackup.DispatchService(ServiceRole.SwatTeam, 3);
                    PartnerAndBackup.DispatchService(ServiceRole.AirSupport, 3);
                }
                else if (accepted == CalloutType.NarcoticsDeal)
                {
                    PartnerAndBackup.DispatchService(ServiceRole.K9Unit, 2);
                }
                else if (accepted == CalloutType.DrunkDriver || accepted == CalloutType.DomesticDisturbance)
                {
                    PartnerAndBackup.DispatchService(ServiceRole.LocalPatrol, 2);
                }
            }
            finally { AiChat.SuppressRadio = prevSup; }
        }

        private void HandleTouchAndControllerInputs()
        {
            short f7State = GetAsyncKeyState(VK_F7);
            bool f7Down = (f7State & 0x8000) != 0;
            bool f7Tapped = (f7State & 0x0001) != 0;
            if (((f7Down && !_f7WasDown) || (!f7Down && !_f7WasDown && f7Tapped))
                && Game.GameTime - _lastInputMs >= 280)
            {
                _lastInputMs = Game.GameTime;
                _f7WasDown = f7Down;
                ToggleMainMenu();
                return;
            }
            _f7WasDown = f7Down;

            Ped player = Game.Player.Character;
            bool inCruiser = PoliceData.OnDuty && player.IsInVehicle() && player.CurrentVehicle != null
                && player.CurrentVehicle.ClassType == VehicleClass.Emergency;

            short f10State = GetAsyncKeyState(VK_F10);
            bool f10Down = (f10State & 0x8000) != 0;
            bool f10Tapped = (f10State & 0x0001) != 0;
            if (((f10Down && !_f10WasDown) || (!f10Down && !_f10WasDown && f10Tapped))
                && inCruiser && !IsAnyMenuOpen()
                && Game.GameTime - _lastInputMs >= 260)
            {
                _lastInputMs = Game.GameTime;
                _f10WasDown = f10Down;
                TrafficStopAndALPR.CycleSirenStage();
                return;
            }
            _f10WasDown = f10Down;

            short bState = GetAsyncKeyState(VK_B);
            bool bDown = (bState & 0x8000) != 0;
            bool bTapped = (bState & 0x0001) != 0;
            if (((bDown && !_bWasDown) || (!bDown && !_bWasDown && bTapped))
                && PoliceData.OnDuty
                && Callouts.PendingType != CalloutType.None
                && !IsAnyMenuOpen()
                && Game.GameTime - _lastInputMs >= 280)
            {
                _lastInputMs = Game.GameTime;
                _bWasDown = bDown;
                AcceptCalloutWithRecommendedBackup();
                return;
            }
            _bWasDown = bDown;

            // C key toggles Cruise Control while driving (when no menu/MDT is open)
            short cState = GetAsyncKeyState(VK_C);
            bool cDown = (cState & 0x8000) != 0;
            bool cTapped = (cState & 0x0001) != 0;
            if (((cDown && !_cWasDown) || (!cDown && !_cWasDown && cTapped))
                && player.IsInVehicle() && !IsAnyMenuOpen() && !VulcanMDT.IsVisible
                && Game.GameTime - _lastInputMs >= 280)
            {
                _lastInputMs = Game.GameTime;
                _cWasDown = cDown;
                QuickTouchAndRadar.ToggleCruiseControl();
                return;
            }
            _cWasDown = cDown;

            if (VulcanMDT.IsVisible) return;

            if (inCruiser && !IsAnyMenuOpen())
            {
                bool holdingStopKey = PoliceData.IsControlPressed(Control.Context)
                    || PoliceData.IsControlPressed(Control.VehicleHeadlight);
                if (holdingStopKey)
                {
                    if (_ctxHoldStartMs == 0) _ctxHoldStartMs = Game.GameTime;
                    else if (!_ctxHoldFired && Game.GameTime - _ctxHoldStartMs >= 320)
                    {
                        _ctxHoldFired = true;
                        _lastInputMs = Game.GameTime;
                        TrafficStopAndALPR.TryToggleTrafficStop();
                    }
                }
                else
                {
                    _ctxHoldStartMs = 0;
                    _ctxHoldFired = false;
                }
            }
            else
            {
                _ctxHoldStartMs = 0;
                _ctxHoldFired = false;
            }

            if (Game.GameTime - _lastInputMs < 280) return;

            if (PoliceData.IsControlPressed(Control.Aim) && PoliceData.IsControlJustPressed(Control.Context))
            {
                _lastInputMs = Game.GameTime;
                ToggleMainMenu();
                return;
            }
            if (PoliceData.IsControlJustPressed(Control.CharacterWheel))
            {
                if (Game.GameTime - _lastDownTapMs < 420)
                {
                    _lastInputMs = Game.GameTime;
                    _lastDownTapMs = 0;
                    ToggleMainMenu();
                    return;
                }
                _lastDownTapMs = Game.GameTime;
            }

            if (!IsAnyMenuOpen() && !player.IsInVehicle() && PoliceData.IsControlJustPressed(Control.VehicleRadioWheel))
            {
                _lastInputMs = Game.GameTime;
                if (PoliceData.OnDuty) VulcanMDT.Toggle();
                else PoliceData.Notify("~y~Go 10-41 On Duty first to access Vulcan MDT.");
                return;
            }

            if (inCruiser && !IsAnyMenuOpen() && PoliceData.IsControlJustPressed(Control.VehicleHorn))
            {
                _lastInputMs = Game.GameTime;
                TrafficStopAndALPR.TryToggleTrafficStop();
                return;
            }

            if (!IsAnyMenuOpen() && !player.IsInVehicle() && PoliceData.IsControlJustPressed(Control.Context))
            {
                if (DutyAndTrunk.HoldingFirstAidKit)
                {
                    Ped patient = SuspectAndEvidence.FindNearestWoundedCivilian(3.5f);
                    if (patient != null)
                    {
                        _lastInputMs = Game.GameTime;
                        SuspectAndEvidence.TreatCivilianWithFirstAid(patient);
                        return;
                    }
                    if (DutyAndTrunk.IsNearPatrolTrunk())
                    {
                        _lastInputMs = Game.GameTime;
                        DutyAndTrunk.StoreFirstAidKitInTrunk();
                        return;
                    }
                }

                if (DutyAndTrunk.TryOpenNearbyStationZone())
                {
                    _lastInputMs = Game.GameTime;
                    return;
                }

                StationLocation st = DutyAndTrunk.GetNearestStation(player.Position);
                if (st != null && player.Position.DistanceTo(st.Position) < 2.8f)
                {
                    _lastInputMs = Game.GameTime;
                    _dutyMenu.Visible = true;
                    return;
                }

                if (DutyAndTrunk.IsNearPatrolTrunk())
                {
                    _lastInputMs = Game.GameTime;
                    DutyAndTrunk.OpenTrunk(true);
                    _dutyMenu.Visible = true;
                    return;
                }

                if (PoliceData.OnDuty)
                {
                    if ((TrafficStopAndALPR.State == StopState.Stopped || TrafficStopAndALPR.State == StopState.FelonyStop)
                        && TrafficStopAndALPR.TargetVehicle != null && TrafficStopAndALPR.TargetVehicle.Exists()
                        && player.Position.DistanceTo(TrafficStopAndALPR.TargetVehicle.Position) < 4.8f)
                    {
                        _lastInputMs = Game.GameTime;
                        _aiChatMenu.Visible = true;
                        return;
                    }
                    if (SuspectAndEvidence.FindNearestInteractablePed(4.5f) != null || AiChat.FindTargetPed() != null)
                    {
                        _lastInputMs = Game.GameTime;
                        _aiChatMenu.Visible = true;
                        return;
                    }
                }
            }
        }

        private void DrawStationMarkersAndPrompts()
        {
            if (VulcanMDT.IsVisible) return;

            bool menuOpen = IsAnyMenuOpen();
            DutyAndTrunk.DrawStationZoneMarkers(menuOpen);

            if (menuOpen) return;

            Ped player = Game.Player.Character;

            if (DutyAndTrunk.HoldingFirstAidKit)
            {
                if (SuspectAndEvidence.FindNearestWoundedCivilian(3.5f) != null)
                {
                    PoliceData.ShowHelpThisFrame("Press ~INPUT_CONTEXT~ (~b~E~w~) to ~g~Treat Civilian with Red Medic Bag~w~!");
                    return;
                }
                if (DutyAndTrunk.IsNearPatrolTrunk())
                {
                    PoliceData.ShowHelpThisFrame("Press ~INPUT_CONTEXT~ (~b~E~w~) to store ~g~Red Medic Bag~w~ in cruiser trunk.");
                    return;
                }
            }
            else if (DutyAndTrunk.IsNearPatrolTrunk())
            {
                PoliceData.ShowHelpThisFrame("Press ~INPUT_CONTEXT~ (~b~E~w~) for Trunk Gear (~g~" + DutyAndTrunk.TrunkFirstAidUses + " medic uses~w~).");
                return;
            }
            else if (PoliceData.OnDuty && PoliceData.IsOfficerBleeding)
            {
                PoliceData.ShowHelpThisFrame("~r~BLEEDING:~w~ Tap ~b~F7~w~ -> Duty & HQ to apply ~g~CAT Tourniquet~w~!");
                return;
            }

            if (PoliceData.OnDuty && !player.IsInVehicle())
            {
                if ((TrafficStopAndALPR.State == StopState.Stopped || TrafficStopAndALPR.State == StopState.FelonyStop)
                    && TrafficStopAndALPR.TargetVehicle != null && TrafficStopAndALPR.TargetVehicle.Exists()
                    && player.Position.DistanceTo(TrafficStopAndALPR.TargetVehicle.Position) < 4.8f)
                {
                    PoliceData.ShowHelpThisFrame("Press ~INPUT_CONTEXT~ (~b~E~w~) to ~g~Talk (AI RP Chat)~w~.");
                }
                else if (SuspectAndEvidence.FindNearestInteractablePed(4.5f) != null)
                {
                    PoliceData.ShowHelpThisFrame("Press ~INPUT_CONTEXT~ (~b~E~w~) to ~g~Talk (AI RP Chat)~w~.");
                }
            }
        }

        private void ToggleMainMenu()
        {
            if (IsAnyMenuOpen())
            {
                VulcanMDT.Close();
                _mainMenu.Visible = false;
                _dutyMenu.Visible = false;
                if (DutyAndTrunk.ArmoryMenu != null) DutyAndTrunk.ArmoryMenu.Visible = false;
                if (DutyAndTrunk.GarageMenu != null) DutyAndTrunk.GarageMenu.Visible = false;
                if (DutyAndTrunk.BookingMenu != null) DutyAndTrunk.BookingMenu.Visible = false;
                _wardrobeMenu.Visible = false;
                _stopMenu.Visible = false;
                _suspectMenu.Visible = false;
                _backupMenu.Visible = false;
                _calloutMenu.Visible = false;
                _aiChatMenu.Visible = false;
                _animMenu.Visible = false;
            }
            else
            {
                _mainMenu.Description = PoliceData.Callsign + " | " + PoliceData.GetRankTitle(PoliceData.OfficerXP) + " | $" + PoliceData.OfficerCash;
                _mainMenu.Visible = true;
            }
        }

        private bool IsAnyMenuOpen()
        {
            return VulcanMDT.IsVisible || _mainMenu.Visible || _dutyMenu.Visible ||
                   (DutyAndTrunk.ArmoryMenu != null && DutyAndTrunk.ArmoryMenu.Visible) ||
                   (DutyAndTrunk.GarageMenu != null && DutyAndTrunk.GarageMenu.Visible) ||
                   (DutyAndTrunk.BookingMenu != null && DutyAndTrunk.BookingMenu.Visible) ||
                   _wardrobeMenu.Visible || _stopMenu.Visible || _suspectMenu.Visible ||
                   _backupMenu.Visible || _calloutMenu.Visible || _aiChatMenu.Visible || _animMenu.Visible;
        }

        private void OnAborted(object sender, EventArgs e)
        {
            PoliceData.TrafficDensityOverride = -1f;
            UiRenderer.ClearHeadshots();
            DutyAndTrunk.CleanupAll();
            PartnerAndBackup.DismissPartner();
            PartnerAndBackup.DismissAllBackup();
            Callouts.EndCallout(true);
            TrafficStopAndALPR.EndTrafficStop(false);
            QuickTouchAndRadar.CruiseEnabled = false;
            foreach (ActiveSpikeStrip s in QuickTouchAndRadar.ActiveSpikes)
                if (s.PropEntity != null && s.PropEntity.Exists()) s.PropEntity.Delete();
            QuickTouchAndRadar.ActiveSpikes.Clear();
        }
    }
}
