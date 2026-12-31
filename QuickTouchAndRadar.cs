using System;
using System.Collections.Generic;
using GTA;
using GTA.Math;
using GTA.Native;

namespace BlueLineLSPDFR
{
    public class ActiveSpikeStrip
    {
        public Prop PropEntity;
        public Vector3 Position;
        public int CreatedMs;
    }

    public static class QuickTouchAndRadar
    {
        private const ulong HASH_SET_VEHICLE_TYRE_BURST = 0xEC6A0DEBFEE2A20A;
        private const ulong HASH_SET_VEHICLE_FORWARD_SPEED = 0xAB54A438726D25D5;
        private const ulong HASH_SHOW_CURSOR_THIS_FRAME = 0xAAE7CE1D63167423;
        private const ulong HASH_GET_CONTROL_NORMAL = 0xEC7E480E1A629CAB;
        private const ulong HASH_IS_CONTROL_JUST_PRESSED = 0x580417101DDB492F;

        // Cruise Control state
        public static bool CruiseEnabled = false;
        public static float CruiseSpeedMps = 0f;

        // Radar state
        public static float RadarTargetMph = 0f;
        public static string RadarTargetModel = "NONE";
        public static bool RadarLocked = false;
        public static int RadarSpeedLimit = 55;
        private static int _lastRadarBeepMs = 0;

        // Active deployed spike strips
        public static readonly List<ActiveSpikeStrip> ActiveSpikes = new List<ActiveSpikeStrip>();

        // Touch dock geometry (Top-Right under FPS counter)
        private const float DOCK_X = 0.865f;
        private const float DOCK_Y = 0.065f;
        private const float BTN_W = 0.125f;
        private const float BTN_H = 0.040f;
        private const float BTN_GAP = 0.007f;

        public static void Tick()
        {
            Ped player = Game.Player.Character;
            int now = Game.GameTime;

            // 1. Cruise Control logic
            if (player.IsInVehicle() && player.CurrentVehicle != null && player.CurrentVehicle.Exists())
            {
                Vehicle v = player.CurrentVehicle;
                if (CruiseEnabled)
                {
                    // Disengage if player presses brake or gas
                    bool touchingPedals = PoliceData.IsControlPressed(Control.VehicleBrake)
                        || PoliceData.IsControlPressed(Control.VehicleHandbrake)
                        || PoliceData.IsControlPressed(Control.VehicleAccelerate);

                    if (touchingPedals || v.IsDead || v.Speed < 1.0f)
                    {
                        CruiseEnabled = false;
                        PoliceData.Notify("~y~[Cruise Control]~w~ Disengaged.");
                    }
                    else
                    {
                        // Maintain locked speed smoothly
                        Function.Call((Hash)HASH_SET_VEHICLE_FORWARD_SPEED, v.Handle, CruiseSpeedMps);
                    }
                }

                // 2. Patrol Radar gun scanning ahead
                if (PoliceData.OnDuty && v.ClassType == VehicleClass.Emergency)
                {
                    UpdatePatrolRadar(v, now);
                }
            }
            else
            {
                CruiseEnabled = false;
                RadarTargetMph = 0f;
            }

            // 3. Spike strip collision detection against fleeing/nearby vehicles
            UpdateSpikeStrips(player);
        }

        private static void UpdatePatrolRadar(Vehicle cruiser, int now)
        {
            Vehicle target = null;
            float bestDist = 55f;
            Vector3 scanPos = cruiser.Position + cruiser.ForwardVector * 18f;

            foreach (Vehicle check in World.GetNearbyVehicles(scanPos, 35f))
            {
                if (check == null || !check.Exists() || check == cruiser) continue;
                if (check.ClassType == VehicleClass.Emergency) continue;

                Vector3 toVeh = check.Position - cruiser.Position;
                float d = toVeh.Length();
                if (d < 3f || d > bestDist) continue;

                toVeh.Normalize();
                if (Vector3.Dot(cruiser.ForwardVector, toVeh) < 0.35f) continue;

                bestDist = d;
                target = check;
            }

            if (target != null && target.Exists())
            {
                RadarTargetMph = target.Speed * 2.23694f;
                RadarTargetModel = target.DisplayName ?? "VEHICLE";

                // Beep if vehicle is speeding +15 MPH over limit
                if (RadarTargetMph > RadarSpeedLimit + 14 && now - _lastRadarBeepMs > 2500)
                {
                    _lastRadarBeepMs = now;
                    PoliceData.PlayBreathalyzerBeep(true);
                }
            }
            else
            {
                RadarTargetMph = 0f;
                RadarTargetModel = "CLEAR";
            }
        }

        private static void UpdateSpikeStrips(Ped player)
        {
            for (int i = ActiveSpikes.Count - 1; i >= 0; i--)
            {
                ActiveSpikeStrip s = ActiveSpikes[i];
                if (s.PropEntity == null || !s.PropEntity.Exists() || Game.GameTime - s.CreatedMs > 90000)
                {
                    if (s.PropEntity != null && s.PropEntity.Exists()) s.PropEntity.Delete();
                    ActiveSpikes.RemoveAt(i);
                    continue;
                }

                // Check vehicles passing over spikes
                foreach (Vehicle v in World.GetNearbyVehicles(s.Position, 3.8f))
                {
                    if (v == null || !v.Exists()) continue;
                    if (player.IsInVehicle() && v == player.CurrentVehicle) continue;

                    // Pop tires!
                    for (int tyre = 0; tyre < 6; tyre++)
                        Function.Call((Hash)HASH_SET_VEHICLE_TYRE_BURST, v.Handle, tyre, true, 1000.0f);

                    PoliceData.PlayRadioAck();
                    PoliceData.Notify("~r~[SPIKE STRIP]~w~ Suspect tires burst!");
                }
            }
        }

        public static void ToggleCruiseControl()
        {
            Ped player = Game.Player.Character;
            if (!player.IsInVehicle() || player.CurrentVehicle == null || !player.CurrentVehicle.Exists())
            {
                PoliceData.Notify("~y~Get in a vehicle first.");
                return;
            }
            Vehicle v = player.CurrentVehicle;
            if (v.Speed < 2.5f)
            {
                PoliceData.Notify("~y~Drive faster to set cruise speed.");
                return;
            }

            CruiseEnabled = !CruiseEnabled;
            if (CruiseEnabled)
            {
                CruiseSpeedMps = v.Speed;
                int mph = (int)(CruiseSpeedMps * 2.23694f);
                PoliceData.PlayRadioAck();
                PoliceData.Notify("~g~[Cruise Control]~w~ Locked at ~b~" + mph + " MPH~w~.");
            }
            else
            {
                PoliceData.Notify("~y~[Cruise Control]~w~ Disengaged.");
            }
        }

        public static void DeploySpikeStrip()
        {
            Ped player = Game.Player.Character;
            Vector3 dropPos;
            float heading;

            if (player.IsInVehicle() && player.CurrentVehicle != null && player.CurrentVehicle.Exists())
            {
                dropPos = player.CurrentVehicle.Position - player.CurrentVehicle.ForwardVector * 4.2f;
                heading = player.CurrentVehicle.Heading;
            }
            else
            {
                dropPos = player.Position + player.ForwardVector * 1.5f;
                heading = player.Heading + 90f;
            }

            Model m = new Model("p_ld_stinger_s");
            m.Request(400);
            if (!m.IsValid || !m.IsInCdImage) m = new Model("prop_barrier_work05");

            Prop pr = World.CreateProp(m, dropPos, false, false);
            if (pr != null && pr.Exists())
            {
                pr.Heading = heading;
                pr.PlaceOnGround();
                ActiveSpikes.Add(new ActiveSpikeStrip
                {
                    PropEntity = pr,
                    Position = pr.Position,
                    CreatedMs = Game.GameTime
                });
                PoliceData.PlayRadioAck();
                PoliceData.Notify("~g~[Tactical]~w~ Spike strip deployed on road!");
            }
        }

        public static void TriggerK9Action()
        {
            Ped me = Game.Player.Character;
            Ped dog = null;

            // Find deployed K9 dog in active units
            foreach (DispatchedUnit u in PartnerAndBackup.ActiveUnits)
            {
                if (u.Role == ServiceRole.K9Unit)
                {
                    foreach (Ped ex in u.ExtraCrew)
                    {
                        if (ex != null && ex.Exists() && !ex.IsDead && ex.Model.Hash == (int)PedHash.Rottweiler)
                        {
                            dog = ex;
                            break;
                        }
                    }
                }
                if (dog != null) break;
            }

            if (dog == null)
            {
                PoliceData.Notify("~y~[K9]~w~ Dispatch a K9 Unit first from Backup menu!");
                return;
            }

            // If suspect is fleeing or hostile nearby -> Attack/Bite!
            Ped suspect = null;
            if (TrafficStopAndALPR.State == StopState.Pursuit && TrafficStopAndALPR.TargetDriver != null && TrafficStopAndALPR.TargetDriver.Exists())
                suspect = TrafficStopAndALPR.TargetDriver;

            if (suspect == null && Callouts.ActiveType != CalloutType.None)
            {
                foreach (Ped s in Callouts.CallSuspects)
                    if (s != null && s.Exists() && !s.IsDead && (s.IsFleeing || s.IsInCombat)) { suspect = s; break; }
            }

            if (suspect != null && !suspect.IsInVehicle())
            {
                dog.BlockPermanentEvents = false;
                Function.Call(Hash.TASK_COMBAT_PED, dog.Handle, suspect.Handle, 0, 16);
                PoliceData.Notify("~r~[K9 Attack]~w~ K9 deployed on fleeing suspect!");
                return;
            }

            // Otherwise, sniff stopped vehicle for narcotics
            if (TrafficStopAndALPR.TargetVehicle != null && TrafficStopAndALPR.TargetVehicle.Exists())
            {
                Vehicle tv = TrafficStopAndALPR.TargetVehicle;
                dog.Task.RunTo(tv.Position + tv.RightVector * 2.0f);
                PoliceData.Notify("~b~[K9 Search]~w~ Dog sniffing vehicle for narcotics...");

                bool hasDrugs = false;
                if (TrafficStopAndALPR.TargetVehicleRec != null)
                {
                    foreach (EvidenceItem item in TrafficStopAndALPR.TargetVehicleRec.FoundItems)
                        if (item.IsNarcotic) { hasDrugs = true; break; }
                }
                if (TrafficStopAndALPR.TargetDriverRec != null)
                {
                    foreach (EvidenceItem item in TrafficStopAndALPR.TargetDriverRec.FoundItems)
                        if (item.IsNarcotic) { hasDrugs = true; break; }
                }

                if (hasDrugs)
                {
                    PoliceData.PlayBreathalyzerBeep(true);
                    PoliceData.Notify("~r~[K9 ALERT]~w~ Dog alerted positive for narcotics!");
                }
                else
                {
                    PoliceData.PlayRadioAck();
                    PoliceData.Notify("~g~[K9 Clear]~w~ Dog showed no indication of narcotics.");
                }
                return;
            }

            PoliceData.Notify("~y~[K9]~w~ No vehicle to sniff or fleeing suspect nearby.");
        }

        public static void TriggerSmartAction()
        {
            Ped player = Game.Player.Character;

            // 1. In cruiser behind car -> toggle traffic stop
            if (player.IsInVehicle())
            {
                TrafficStopAndALPR.TryToggleTrafficStop();
                return;
            }

            // 2. On foot near cuffed ped -> load into cruiser or toggle cuff
            Ped near = SuspectAndEvidence.FindNearestInteractablePed(4.5f);
            if (near != null)
            {
                if (SuspectAndEvidence.IsCuffed(near))
                {
                    if (DutyAndTrunk.GetPlayerPatrolVehicle() != null && player.Position.DistanceTo(DutyAndTrunk.GetPlayerPatrolVehicle().Position) < 7f)
                        SuspectAndEvidence.PutInCruiser(near);
                    else
                        SuspectAndEvidence.ToggleEscort(near);
                }
                else
                {
                    SuspectAndEvidence.ToggleCuffPed(near);
                }
                return;
            }

            PoliceData.Notify("~y~No vehicle ahead or subject nearby.");
        }

        public static void Draw()
        {
            // Keep cursor active on touch so iPad taps register directly
            Function.Call((Hash)HASH_SHOW_CURSOR_THIS_FRAME);

            float touchX = Function.Call<float>((Hash)HASH_GET_CONTROL_NORMAL, 0, 239);
            float touchY = Function.Call<float>((Hash)HASH_GET_CONTROL_NORMAL, 0, 240);
            bool tapped = Function.Call<bool>((Hash)HASH_IS_CONTROL_JUST_PRESSED, 0, 237)
                || Function.Call<bool>((Hash)HASH_IS_CONTROL_JUST_PRESSED, 0, 24);

            // 1. Draw Touch Action Dock (Top Right)
            DrawTouchDock(touchX, touchY, tapped);

            // 2. Draw Speedometer & Radar HUD (Bottom Right above mini controls)
            DrawVehicleHud();
        }

        private static void DrawTouchDock(float tx, float ty, bool tapped)
        {
            string[,] buttons =
            {
                { "⚡ ACTION", "Smart context action (Stop/Cuff)" },
                { "🎙️ AI TALK", "Talk to nearest subject/driver" },
                { "🚔 BACKUP", "Call Code 3 backup now" },
                { "🦔 SPIKES", "Drop spike strip on road" },
                { CruiseEnabled ? "⏱️ CRUISE: ON" : "⏱️ CRUISE", "Lock current vehicle speed" },
                { "🐕 K9 UNIT", "Order dog to attack/sniff" }
            };

            for (int i = 0; i < buttons.GetLength(0); i++)
            {
                float by = DOCK_Y + (i * (BTN_H + BTN_GAP));
                bool hovered = tx >= DOCK_X && tx <= DOCK_X + BTN_W && ty >= by && ty <= by + BTN_H;

                UiColor fill = hovered ? UiRenderer.BgCardHover : UiRenderer.BgCard;
                UiColor border = hovered ? UiRenderer.AccentBlue : UiRenderer.BorderDim;
                if (i == 0) border = UiRenderer.StatusAmber;
                if (i == 4 && CruiseEnabled) { fill = UiRenderer.BadgeBgGreen; border = UiRenderer.StatusGreen; }

                UiRenderer.Card(DOCK_X, by, BTN_W, BTN_H, fill, border);
                UiRenderer.Text(buttons[i, 0], DOCK_X + BTN_W * 0.5f, by + BTN_H * 0.16f, 0.22f, UiRenderer.TextPrimary, 4, 0);

                if (hovered && tapped)
                {
                    HandleDockButtonPress(i);
                }
            }
        }

        private static void HandleDockButtonPress(int idx)
        {
            if (idx == 0) TriggerSmartAction();
            else if (idx == 1)
            {
                Ped t = AiChat.FindTargetPed();
                if (t != null) AiChat.AskPed(t, "Hello, I'm an officer. Do you have a second to talk?");
                else PoliceData.Notify("~y~Move closer to a person or driver.");
            }
            else if (idx == 2) PartnerAndBackup.DispatchService(ServiceRole.LocalPatrol, 3);
            else if (idx == 3) DeploySpikeStrip();
            else if (idx == 4) ToggleCruiseControl();
            else if (idx == 5) TriggerK9Action();
        }

        private static void DrawVehicleHud()
        {
            Ped player = Game.Player.Character;
            if (!player.IsInVehicle() || player.CurrentVehicle == null || !player.CurrentVehicle.Exists()) return;

            Vehicle v = player.CurrentVehicle;
            int speedMph = (int)(v.Speed * 2.23694f);

            float w = 0.170f, h = 0.054f;
            float left = 0.795f, top = 0.770f;

            // Speedometer card
            UiColor border = CruiseEnabled ? UiRenderer.StatusGreen : UiRenderer.BorderDim;
            UiRenderer.Card(left, top, w, h, new UiColor(12, 16, 24, 215), border);

            string speedText = speedMph + " MPH";
            UiRenderer.Text(speedText, left + 0.012f, top + 0.008f, 0.38f, UiRenderer.TextPrimary, 4, 1);

            string statusText = CruiseEnabled ? ("CRUISE: " + (int)(CruiseSpeedMps * 2.23694f) + " MPH") : (v.CurrentGear == 0 ? "GEAR: R" : "GEAR: " + v.CurrentGear);
            UiColor statColor = CruiseEnabled ? UiRenderer.StatusGreen : UiRenderer.TextMuted;
            UiRenderer.Text(statusText, left + w - 0.010f, top + 0.012f, 0.20f, statColor, 4, 2);

            // Radar display if in emergency vehicle
            if (PoliceData.OnDuty && v.ClassType == VehicleClass.Emergency)
            {
                float rH = 0.038f;
                float rTop = top - rH - 0.006f;
                bool speeding = RadarTargetMph > RadarSpeedLimit + 14;
                UiColor rBorder = speeding ? UiRenderer.StatusRed : UiRenderer.BorderDim;

                UiRenderer.Card(left, rTop, w, rH, new UiColor(10, 14, 22, 215), rBorder);
                UiRenderer.Text("RADAR", left + 0.008f, rTop + 0.006f, 0.21f, UiRenderer.AccentBlue, 4, 1);

                string rText = RadarTargetMph > 1.0f ? ((int)RadarTargetMph + " MPH  (" + RadarTargetModel + ")") : "SEARCHING...";
                UiColor rCol = speeding ? UiRenderer.StatusRed : UiRenderer.TextPrimary;
                UiRenderer.Text(rText, left + 0.046f, rTop + 0.006f, 0.21f, rCol, 0, 1);
            }
        }
    }
}
