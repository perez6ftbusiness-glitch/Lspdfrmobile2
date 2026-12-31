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

        public static bool CruiseEnabled = false;
        public static float CruiseSpeedMps = 0f;

        public static float RadarTargetMph = 0f;
        public static string RadarTargetModel = "CLEAR";
        public static int RadarSpeedLimit = 55;
        private static int _lastRadarBeepMs = 0;
        private static int _lastAmbientEventMs = 0;

        public static readonly List<ActiveSpikeStrip> ActiveSpikes = new List<ActiveSpikeStrip>();

        public static void Tick()
        {
            Ped player = Game.Player.Character;
            int now = Game.GameTime;

            if (player.IsInVehicle() && player.CurrentVehicle != null && player.CurrentVehicle.Exists())
            {
                Vehicle v = player.CurrentVehicle;
                if (CruiseEnabled)
                {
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
                        Function.Call((Hash)HASH_SET_VEHICLE_FORWARD_SPEED, v.Handle, CruiseSpeedMps);
                    }
                }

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

            UpdateSpikeStrips(player);
            UpdateAmbientPatrol(player, now);
        }

        private static void UpdateAmbientPatrol(Ped player, int now)
        {
            if (!PoliceData.OnDuty || PoliceData.CurrentDutyStatus != DutyStatus.Available) return;
            if (TrafficStopAndALPR.State != StopState.None || Callouts.ActiveType != CalloutType.None) return;
            if (!player.IsInVehicle() || now - _lastAmbientEventMs < 38000) return;
            _lastAmbientEventMs = now;

            // 65% chance: turn a nearby driver into a real speeder blasting past your radar
            // 35% chance: random street fight / fleeing suspect nearby
            int roll = PoliceData.Rng.Next(100);
            if (roll < 65)
            {
                foreach (Vehicle v in World.GetNearbyVehicles(player.Position + player.ForwardVector * 55f, 45f))
                {
                    if (v == null || !v.Exists() || v == player.CurrentVehicle || v.ClassType == VehicleClass.Emergency) continue;
                    Ped drv = v.Driver;
                    if (drv == null || !drv.Exists() || drv.IsDead) continue;
                    Function.Call(Hash.SET_DRIVE_TASK_CRUISE_SPEED, drv.Handle, 38f);
                    Function.Call(Hash.TASK_VEHICLE_DRIVE_WANDER, drv.Handle, v.Handle, 38f, 786468);
                    break;
                }
            }
            else
            {
                Ped perp = null;
                foreach (Ped p in World.GetNearbyPeds(player.Position + player.ForwardVector * 35f, 25f))
                {
                    if (p == null || !p.Exists() || p == player || p.IsDead || p.IsInVehicle()) continue;
                    int pt = Function.Call<int>(Hash.GET_PED_TYPE, p.Handle);
                    if (pt == 6 || pt == 27 || pt == 20) continue;
                    perp = p;
                    break;
                }
                if (perp != null)
                {
                    PedRecord rec = PoliceData.GetOrCreatePedRecord(perp, true, false);
                    perp.Task.FleeFrom(player);
                    PoliceData.Notify("~y~[Patrol]~w~ Suspicious runner spotted nearby (" + rec.FullName + ")!");
                }
            }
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

                foreach (Vehicle v in World.GetNearbyVehicles(s.Position, 3.8f))
                {
                    if (v == null || !v.Exists()) continue;
                    if (player.IsInVehicle() && v == player.CurrentVehicle) continue;

                    for (int tyre = 0; tyre < 6; tyre++)
                        Function.Call((Hash)HASH_SET_VEHICLE_TYRE_BURST, v.Handle, tyre, true, 1000.0f);

                    PoliceData.PlayRadioAck();
                    PoliceData.Notify("~r~[SPIKE STRIP]~w~ Target vehicle tires burst!");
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
                PoliceData.Notify("~y~Drive faster to lock cruise speed.");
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
                Function.Call(Hash.PLACE_OBJECT_ON_GROUND_OR_OBJECT_PROPERLY, pr.Handle);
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

        public static void DeployBackupRoadblock()
        {
            Ped anchor = (TrafficStopAndALPR.State == StopState.Pursuit && TrafficStopAndALPR.TargetDriver != null && TrafficStopAndALPR.TargetDriver.Exists())
                ? TrafficStopAndALPR.TargetDriver
                : Game.Player.Character;

            Vector3 probe = anchor.Position + anchor.ForwardVector * 95f;
            Vector3 roadPos = World.GetNextPositionOnStreet(probe);
            if (roadPos == Vector3.Zero) roadPos = probe;

            float crossHeading = (anchor.Heading + 85f) % 360f;
            Vector3 right = anchor.RightVector;

            for (int i = 0; i < 2; i++)
            {
                Vector3 carPos = roadPos + right * (i == 0 ? -3.0f : 3.0f);
                Vehicle v = AppearanceAndFleet.SpawnVehicleByName(AppearanceAndFleet.GetRandomLspdCar(), carPos, crossHeading);
                if (v == null || !v.Exists()) continue;

                v.IsPersistent = true;
                v.IsSirenActive = true;
                Function.Call(Hash.SET_VEHICLE_HANDBRAKE, v.Handle, true);

                Ped cop = AppearanceAndFleet.SpawnOfficerByModel(PedHash.Cop01SMY, carPos - anchor.ForwardVector * 2.0f, anchor.Heading + 180f, WeaponHash.CarbineRifle);
                if (cop == null || !cop.Exists()) { v.Delete(); continue; }
                cop.IsPersistent = true;
                cop.BlockPermanentEvents = false;

                Blip b = v.AddBlip();
                b.Color = BlipColor.Blue;
                b.Scale = 0.7f;
                b.Name = "Roadblock Unit";

                PartnerAndBackup.ActiveUnits.Add(new DispatchedUnit
                {
                    Role = ServiceRole.LocalPatrol,
                    State = UnitState.OnScene,
                    Veh = v,
                    CrewPed = cop,
                    AssignedRifle = WeaponHash.CarbineRifle,
                    Destination = carPos,
                    UnitBlip = b,
                    SpawnTime = Game.GameTime,
                    ArrivedTime = Game.GameTime,
                    HoldingPerimeter = true,
                    ArmedForAction = true
                });
            }

            PoliceData.PlayRadioAck();
            PoliceData.Notify("~b~[ROADBLOCK]~w~ 2-car police roadblock set ahead!");
        }

        public static void TriggerK9Action()
        {
            Ped dog = null;
            foreach (DispatchedUnit u in PartnerAndBackup.ActiveUnits)
            {
                if (u.Role == ServiceRole.K9Unit)
                {
                    foreach (Ped ex in u.ExtraCrew)
                    {
                        if (ex != null && ex.Exists() && !ex.IsDead && (uint)ex.Model.Hash == (uint)PedHash.Rottweiler)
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
                PoliceData.Notify("~y~[K9]~w~ Dispatch a K9 Unit first from Backup!");
                return;
            }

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
                PoliceData.Notify("~r~[K9 Attack]~w~ K9 deployed on suspect!");
                return;
            }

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
                    PoliceData.Notify("~g~[K9 Clear]~w~ No narcotics detected.");
                }
                return;
            }

            PoliceData.Notify("~y~[K9]~w~ No stopped car to sniff or fleeing suspect nearby.");
        }

        public static void Draw()
        {
            // Bottom-right clean Speedometer & Patrol Radar ONLY (no stuck mouse cursor!)
            Ped player = Game.Player.Character;
            if (!player.IsInVehicle() || player.CurrentVehicle == null || !player.CurrentVehicle.Exists()) return;

            Vehicle v = player.CurrentVehicle;
            int speedMph = (int)(v.Speed * 2.23694f);

            float w = 0.175f, h = 0.052f;
            float left = 0.790f, top = 0.770f;

            UiColor border = CruiseEnabled ? UiRenderer.StatusGreen : UiRenderer.BorderDim;
            UiRenderer.Card(left, top, w, h, new UiColor(12, 16, 24, 215), border);
            UiRenderer.Text(speedMph + " MPH", left + 0.012f, top + 0.008f, 0.37f, UiRenderer.TextPrimary, 4, 1);

            string statusText = CruiseEnabled ? ("CRUISE: " + (int)(CruiseSpeedMps * 2.23694f)) : (v.CurrentGear == 0 ? "GEAR: R" : "GEAR: " + v.CurrentGear);
            UiRenderer.Text(statusText, left + w - 0.010f, top + 0.013f, 0.20f, CruiseEnabled ? UiRenderer.StatusGreen : UiRenderer.TextMuted, 4, 2);

            if (PoliceData.OnDuty && v.ClassType == VehicleClass.Emergency)
            {
                float rH = 0.036f;
                float rTop = top - rH - 0.006f;
                bool speeding = RadarTargetMph > RadarSpeedLimit + 14;
                UiRenderer.Card(left, rTop, w, rH, new UiColor(10, 14, 22, 215), speeding ? UiRenderer.StatusRed : UiRenderer.BorderDim);
                UiRenderer.Text("RADAR", left + 0.008f, rTop + 0.005f, 0.21f, UiRenderer.AccentBlue, 4, 1);

                string rText = RadarTargetMph > 1.0f ? ((int)RadarTargetMph + " MPH  " + UiRenderer.Clip(RadarTargetModel, 9)) : "SCANNING...";
                UiRenderer.Text(rText, left + 0.048f, rTop + 0.005f, 0.21f, speeding ? UiRenderer.StatusRed : UiRenderer.TextPrimary, 0, 1);
            }
        }
    }
}
