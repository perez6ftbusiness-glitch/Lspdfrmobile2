using System;
using System.Drawing;
using System.Runtime.InteropServices;
using GTA;
using GTA.Math;
using GTA.Native;
using LemonUI;
using LemonUI.Menus;

namespace BlueLineLSPDFR
{
    public class Main : Script
    {
        [DllImport("user32.dll")]
        private static extern short GetAsyncKeyState(int vKey);

        private const int VK_F7 = 0x76;
        private bool _f7WasDown = false;

        private readonly ObjectPool _pool = new ObjectPool();
        private NativeMenu _mainMenu;
        private NativeMenu _dutyMenu;
        private NativeMenu _stopMenu;
        private NativeMenu _suspectMenu;
        private NativeMenu _backupMenu;
        private NativeMenu _calloutMenu;

        private int _lastSlowTick = 0;
        private int _lastInputMs = 0;
        private int _lastDownTapMs = 0;

        public Main()
        {
            Tick += OnTick;
            Aborted += OnAborted;
            Interval = 0;

            DutyAndTrunk.InitializeBlips();

            _mainMenu = new NativeMenu("BlueLine LSPDFR", PoliceData.Callsign + " | iPad Portable");
            _dutyMenu = DutyAndTrunk.BuildMenu(_pool);
            _stopMenu = TrafficStopAndALPR.BuildMenu(_pool);
            _suspectMenu = SuspectAndEvidence.BuildMenu(_pool);
            _backupMenu = PartnerAndBackup.BuildMenu(_pool);
            _calloutMenu = Callouts.BuildMenu(_pool);

            VulcanMDT.Initialize(_pool, _backupMenu);
            _pool.Add(_mainMenu);

            _dutyMenu.Parent = _mainMenu;
            _stopMenu.Parent = _mainMenu;
            _suspectMenu.Parent = _mainMenu;
            _backupMenu.Parent = _mainMenu;
            _calloutMenu.Parent = _mainMenu;

            LinkSubmenu("Duty & Trunk Arsenal", "10-41/42, Uniforms, Cruisers, Vest/AR-15 & Tourniquet", _dutyMenu);
            LinkSubmenu("Traffic Stop & ALPR", "Pullovers, Felony Stop, Questioning & Driver Story", _stopMenu);
            LinkSubmenu("Suspect & Evidence", "Stop Ped, Cuff, Escort, Search & Fentanyl Field Test", _suspectMenu);
            LinkSubmenu("Partner, Backup & Services", "Deputy Van AI, Code 3 Backup, EMS, Fire, Coroner, Tow", _backupMenu);
            LinkSubmenu("Dispatch Callouts", "Accept, Request or Clear 911 Callouts", _calloutMenu);
            LinkSubmenu("Vulcan MDT", "Records, ALPR Alerts, Penal Code Builder & Court Docket", VulcanMDT.MainMdtMenu);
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

            if (PoliceData.TrafficDensityOverride >= 0f)
            {
                Function.Call(Hash.SET_VEHICLE_DENSITY_MULTIPLIER_THIS_FRAME, PoliceData.TrafficDensityOverride);
                Function.Call(Hash.SET_RANDOM_VEHICLE_DENSITY_MULTIPLIER_THIS_FRAME, PoliceData.TrafficDensityOverride);
            }

            HandleTouchAndControllerInputs();

            if (Game.GameTime - _lastSlowTick >= 250)
            {
                _lastSlowTick = Game.GameTime;
                DutyAndTrunk.UpdateMedicalTick(250);
                TrafficStopAndALPR.TickSlow();
                SuspectAndEvidence.TickSlow();
                PartnerAndBackup.TickSlow();
                Callouts.TickSlow();
                GlobalAI.TickSlow();
                PoliceData.ProcessCourtDocket();
            }

            DrawStationMarkersAndPrompts();
        }

        private void HandleTouchAndControllerInputs()
        {
            // F7 toggles the Main BlueLine Menu (supports both holds and fast touch taps)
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

            if (Game.GameTime - _lastInputMs < 280) return;

            Ped player = Game.Player.Character;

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
                if (PoliceData.OnDuty)
                    VulcanMDT.MainMdtMenu.Visible = true;
                else
                    PoliceData.Notify("~y~Go 10-41 On Duty first to access Vulcan MDT.");
                return;
            }

            if (PoliceData.OnDuty && !IsAnyMenuOpen() && player.IsInVehicle() && player.CurrentVehicle != null
                && player.CurrentVehicle.ClassType == VehicleClass.Emergency
                && PoliceData.IsControlJustPressed(Control.VehicleHorn))
            {
                _lastInputMs = Game.GameTime;
                TrafficStopAndALPR.TryToggleTrafficStop();
                return;
            }

            if (!IsAnyMenuOpen() && PoliceData.IsControlJustPressed(Control.Context))
            {
                StationLocation st = DutyAndTrunk.GetNearestStation(player.Position);
                if (st != null && player.Position.DistanceTo(st.Position) < 4.0f)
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

                if (PoliceData.OnDuty && Callouts.PendingType != CalloutType.None)
                {
                    _lastInputMs = Game.GameTime;
                    Callouts.AcceptPendingCallout();
                    return;
                }

                if (PoliceData.OnDuty && !player.IsInVehicle())
                {
                    if (TrafficStopAndALPR.State == StopState.Stopped && TrafficStopAndALPR.TargetVehicle != null
                        && TrafficStopAndALPR.TargetVehicle.Exists() && player.Position.DistanceTo(TrafficStopAndALPR.TargetVehicle.Position) < 4.5f)
                    {
                        _lastInputMs = Game.GameTime;
                        _stopMenu.Visible = true;
                        return;
                    }
                    if (SuspectAndEvidence.FindNearestInteractablePed(4.2f) != null)
                    {
                        _lastInputMs = Game.GameTime;
                        _suspectMenu.Visible = true;
                        return;
                    }
                }
            }
        }

        private void DrawStationMarkersAndPrompts()
        {
            Ped player = Game.Player.Character;
            StationLocation nearest = DutyAndTrunk.GetNearestStation(player.Position);
            if (nearest != null)
            {
                float d = player.Position.DistanceTo(nearest.Position);
                if (d < 28f)
                {
                    World.DrawMarker(MarkerType.VerticalCylinder, nearest.Position - Vector3.WorldUp * 0.95f,
                        Vector3.Zero, Vector3.Zero, new Vector3(1.5f, 1.5f, 0.9f), Color.FromArgb(140, 0, 120, 255));
                    if (d < 3.5f && !IsAnyMenuOpen())
                    {
                        PoliceData.ShowHelpThisFrame("Press ~INPUT_CONTEXT~ (D-Pad Right / E) or ~b~F7~w~ for Duty & Locker Menu.");
                    }
                }
            }

            if (DutyAndTrunk.IsNearPatrolTrunk() && !IsAnyMenuOpen())
            {
                PoliceData.ShowHelpThisFrame("Press ~INPUT_CONTEXT~ (D-Pad Right / E) or ~b~F7~w~ for Trunk Arsenal & Tourniquet.");
            }
            else if (PoliceData.OnDuty && PoliceData.IsOfficerBleeding && !IsAnyMenuOpen())
            {
                PoliceData.ShowHelpThisFrame("~r~BLEEDING:~w~ Tap ~b~F7~w~ → Duty/Trunk to apply ~g~CAT Tourniquet~w~!");
            }
        }

        private void ToggleMainMenu()
        {
            if (IsAnyMenuOpen())
            {
                _mainMenu.Visible = false;
                _dutyMenu.Visible = false;
                _stopMenu.Visible = false;
                _suspectMenu.Visible = false;
                _backupMenu.Visible = false;
                _calloutMenu.Visible = false;
                VulcanMDT.MainMdtMenu.Visible = false;
            }
            else
            {
                _mainMenu.Visible = true;
            }
        }

        private bool IsAnyMenuOpen()
        {
            return _mainMenu.Visible || _dutyMenu.Visible || _stopMenu.Visible ||
                   _suspectMenu.Visible || _backupMenu.Visible || _calloutMenu.Visible ||
                   VulcanMDT.MainMdtMenu.Visible;
        }

        private void OnAborted(object sender, EventArgs e)
        {
            PoliceData.TrafficDensityOverride = -1f;
            DutyAndTrunk.CleanupBlips();
            PartnerAndBackup.DismissPartner();
            PartnerAndBackup.DismissAllBackup();
            Callouts.EndCallout(true);
            TrafficStopAndALPR.EndTrafficStop(false);
        }
    }
}
