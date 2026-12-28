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

            _mainMenu = new NativeMenu("BLUELINE PATROL", PoliceData.Callsign + " | iPad Portable");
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

            // Modern dark slate theme + shifted clear of Keypad & L3+R3 on iPad
            StyleMenu(_mainMenu);
            StyleMenu(_dutyMenu);
            StyleMenu(_stopMenu);
            StyleMenu(_suspectMenu);
            StyleMenu(_backupMenu);
            StyleMenu(_calloutMenu);

            LinkSubmenu("Duty & Trunk Arsenal", "10-41/42, Uniforms, Cruisers, Vest & Tourniquet", _dutyMenu);
            LinkSubmenu("Traffic Stop & ALPR", "Parallel curb stops, felony stop & questioning", _stopMenu);
            LinkSubmenu("Suspect & Evidence", "Stop ped, cuff, escort, search & field test", _suspectMenu);
            LinkSubmenu("Backup & Units", "Deputy Van AI, Code 3, EMS, Fire, Coroner, Tow", _backupMenu);
            LinkSubmenu("Dispatch Callouts", "Accept, trigger or clear 911 callouts", _calloutMenu);

            NativeItem mdtItem = new NativeItem("Vulcan MDT Tablet", "Open dark-mode records, ALPR, report & docket UI.");
            mdtItem.Activated += (s, e) =>
            {
                _mainMenu.Visible = false;
                VulcanMDT.Open(0);
            };
            _mainMenu.Add(mdtItem);
        }

        private void StyleMenu(NativeMenu menu)
        {
            menu.Offset = new PointF(175f, 80f);
            menu.Width = 420f;
            menu.Banner = new ScaledRectangle(PointF.Empty, new SizeF(420f, 100f)) { Color = Color.FromArgb(245, 14, 20, 32) };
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
            }

            if (PoliceData.TrafficDensityOverride >= 0f)
            {
                Function.Call(Hash.SET_VEHICLE_DENSITY_MULTIPLIER_THIS_FRAME, PoliceData.TrafficDensityOverride);
                Function.Call(Hash.SET_RANDOM_VEHICLE_DENSITY_MULTIPLIER_THIS_FRAME, PoliceData.TrafficDensityOverride);
            }

            HandleTouchAndControllerInputs();

            // 350ms throttled tick for cooler M5 iPad thermals
            if (Game.GameTime - _lastSlowTick >= 350)
            {
                _lastSlowTick = Game.GameTime;
                DutyAndTrunk.UpdateMedicalTick(350);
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
            // F7 toggles Main BlueLine Menu (or closes Vulcan MDT tablet if open)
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

            if (VulcanMDT.IsVisible) return;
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
                    VulcanMDT.Toggle();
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
            if (VulcanMDT.IsVisible) return;

            Ped player = Game.Player.Character;
            StationLocation nearest = DutyAndTrunk.GetNearestStation(player.Position);
            if (nearest != null)
            {
                float d = player.Position.DistanceTo(nearest.Position);
                if (d < 28f)
                {
                    World.DrawMarker(MarkerType.Cylinder, nearest.Position - Vector3.WorldUp * 0.95f,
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
                PoliceData.ShowHelpThisFrame("~r~BLEEDING:~w~ Tap ~b~F7~w~ -> Duty/Trunk to apply ~g~CAT Tourniquet~w~!");
            }
        }

        private void ToggleMainMenu()
        {
            if (IsAnyMenuOpen())
            {
                VulcanMDT.Close();
                _mainMenu.Visible = false;
                _dutyMenu.Visible = false;
                _stopMenu.Visible = false;
                _suspectMenu.Visible = false;
                _backupMenu.Visible = false;
                _calloutMenu.Visible = false;
            }
            else
            {
                _mainMenu.Visible = true;
            }
        }

        private bool IsAnyMenuOpen()
        {
            return VulcanMDT.IsVisible || _mainMenu.Visible || _dutyMenu.Visible ||
                   _stopMenu.Visible || _stopMenu.Visible || _suspectMenu.Visible ||
                   _backupMenu.Visible || _calloutMenu.Visible;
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
