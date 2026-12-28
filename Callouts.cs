using System;
using System.Collections.Generic;
using GTA;
using GTA.Math;
using GTA.Native;
using LemonUI;
using LemonUI.Menus;

namespace BlueLineLSPDFR
{
    public enum CalloutType
    {
        None,
        ArmedRobbery,
        StolenSupercar,
        ShotsFired,
        NarcoticsDeal,
        DrunkDriver,
        StolenArmoredTruck,
        DomesticDisturbance
    }

    public static class Callouts
    {
        public static bool AutoCalloutsEnabled = true;
        // 0 = Realistic (90-180s), 1 = Busy (45-90s), 2 = Slow (180-300s), 3 = Manual Only
        public static int IntervalPreset = 0;

        public static CalloutType ActiveType = CalloutType.None;
        public static CalloutType PendingType = CalloutType.None;
        public static Vector3 CallLocation = Vector3.Zero;
        public static string CallTitle = "None";
        public static string CallDetails = "No active call.";
        public static string CallTenCode = "";
        public static int CallPriority = 2;
        public static string CallIncidentId = "";
        public static Blip CallBlip = null;

        public static readonly List<Ped> CallSuspects = new List<Ped>();
        public static readonly List<Vehicle> CallVehicles = new List<Vehicle>();
        private static readonly List<Blip> _suspectBlips = new List<Blip>();

        private static int _nextAutoCallTime = 0;
        private static int _pendingExpireMs = 0;
        private static bool _sceneSpawned = false;

        // Multi-tone dispatch audio sequence timer
        private static int _secondToneAtMs = 0;
        private static bool _secondToneIsCode3 = false;

        private static int ComputeNextDelayMs()
        {
            if (IntervalPreset == 1) return PoliceData.Rng.Next(45000, 90000);   // Busy Shift
            if (IntervalPreset == 2) return PoliceData.Rng.Next(180000, 300000); // Slow Patrol
            return PoliceData.Rng.Next(90000, 180000);                           // Realistic (1.5 - 3 min)
        }

        public static void TickSlow()
        {
            if (!PoliceData.OnDuty) return;
            int now = Game.GameTime;

            // Play second chime of multi-tone dispatch radio alert
            if (_secondToneAtMs > 0 && now >= _secondToneAtMs)
            {
                _secondToneAtMs = 0;
                if (_secondToneIsCode3) PoliceData.PlayDispatchCode3Tone();
                else PoliceData.PlayRadioAck();
            }

            // Expire ignored pending callout cleanly after 28s
            if (PendingType != CalloutType.None && _pendingExpireMs > 0 && now >= _pendingExpireMs)
            {
                PendingType = CalloutType.None;
                _pendingExpireMs = 0;
                UiRenderer.HideDispatchCard();
                PoliceData.Notify("~y~[DISPATCH]~w~ Call reassigned to another unit.");
                _nextAutoCallTime = now + ComputeNextDelayMs();
            }

            if (ActiveType == CalloutType.None && PendingType == CalloutType.None && AutoCalloutsEnabled && IntervalPreset != 3)
            {
                if (_nextAutoCallTime == 0) _nextAutoCallTime = now + 45000;
                if (now > _nextAutoCallTime) OfferRandomCallout();
            }

            if (ActiveType != CalloutType.None)
            {
                Ped player = Game.Player.Character;
                if (!_sceneSpawned && player.Position.DistanceTo(CallLocation) < 120f)
                {
                    _sceneSpawned = true;
                    SpawnCalloutScene();
                }

                if (_sceneSpawned)
                {
                    int aliveFree = 0;
                    foreach (Ped p in CallSuspects)
                    {
                        if (p != null && p.Exists() && !p.IsDead && !SuspectAndEvidence.IsCuffed(p))
                            aliveFree++;
                    }
                    if (CallSuspects.Count > 0 && aliveFree == 0)
                    {
                        PoliceData.PlayRadioAck();
                        PoliceData.Notify("~g~[CODE 4]~w~ Callout '" + CallTitle + "' resolved!");
                        EndCallout(false);
                    }
                }
            }
        }

        public static void OfferRandomCallout()
        {
            CalloutType[] types =
            {
                CalloutType.ArmedRobbery,
                CalloutType.StolenSupercar,
                CalloutType.ShotsFired,
                CalloutType.NarcoticsDeal,
                CalloutType.DrunkDriver,
                CalloutType.StolenArmoredTruck,
                CalloutType.DomesticDisturbance
            };
            OfferCallout(types[PoliceData.Rng.Next(types.Length)]);
        }

        public static void OfferCallout(CalloutType type)
        {
            Ped player = Game.Player.Character;
            Vector3 offset = new Vector3(PoliceData.Rng.Next(-380, 380), PoliceData.Rng.Next(-380, 380), 0f);
            if (Math.Abs(offset.X) < 160f) offset.X = 240f;
            Vector3 street = World.GetNextPositionOnStreet(player.Position + offset);
            if (street == Vector3.Zero) street = player.Position + player.ForwardVector * 220f;

            PendingType = type;
            CallLocation = street;
            _pendingExpireMs = Game.GameTime + 28000;
            CallIncidentId = string.Format("INC-{0:D4}", PoliceData.Rng.Next(1000, 9999));

            string locLabel = PoliceData.GetFullLocationLabel(street);
            int distM = (int)player.Position.DistanceTo(street);

            if (type == CalloutType.ArmedRobbery)
            {
                CallTenCode = "10-31"; CallPriority = 3;
                CallTitle = "Armed Robbery in Progress";
                CallDetails = "2 armed suspects holding citizen at gunpoint. Shots possible. Backup advised.";
            }
            else if (type == CalloutType.StolenSupercar)
            {
                CallTenCode = "10-851"; CallPriority = 3;
                CallTitle = "Stolen Supercar Pursuit";
                CallDetails = "White prototype RE-7B reported stolen and fleeing at high speed. Intercept Code 3.";
            }
            else if (type == CalloutType.ShotsFired)
            {
                CallTenCode = "10-71"; CallPriority = 3;
                CallTitle = "Shots Fired / Officer Requested";
                CallDetails = "Multiple rifle shots fired, 1 civilian reported down on scene. Respond Code 3.";
            }
            else if (type == CalloutType.NarcoticsDeal)
            {
                CallTenCode = "11-350"; CallPriority = 2;
                CallTitle = "Suspected Narcotics Deal";
                CallDetails = "Known probation warrant subject dealing pills on corner. Approach with caution.";
            }
            else if (type == CalloutType.DrunkDriver)
            {
                CallTenCode = "10-55"; CallPriority = 2;
                CallTitle = "Reckless / Intoxicated Driver";
                CallDetails = "911 caller reports swerving vehicle nearly struck pedestrians. Conduct DUI stop.";
            }
            else if (type == CalloutType.StolenArmoredTruck)
            {
                CallTenCode = "10-99"; CallPriority = 3;
                CallTitle = "Stolen Armored Truck";
                CallDetails = "Hijacked Gruppe Sechs Stockade fleeing city limits. Air-1 & backup recommended.";
            }
            else
            {
                CallTenCode = "10-16"; CallPriority = 2;
                CallTitle = "Domestic Disturbance";
                CallDetails = "Heated verbal argument turned physical in street. Separate subjects & check IDs.";
            }

            // Trigger authentic multi-tone dispatch radio alert!
            PoliceData.PlayDispatchTone();
            _secondToneAtMs = Game.GameTime + 420;
            _secondToneIsCode3 = CallPriority == 3;

            UiRenderer.ShowDispatchCard(CallTenCode, CallPriority, CallIncidentId, CallTitle,
                locLabel + " (" + distM + "m)", CallDetails, 28000);

            PoliceData.Notify(string.Format("~r~[{0} / CODE {1}]~w~ {2}\n~b~{3}~w~ ({4}m)",
                CallTenCode, CallPriority, CallTitle, locLabel, distM));
            _nextAutoCallTime = Game.GameTime + ComputeNextDelayMs();
        }

        public static void AcceptPendingCallout()
        {
            if (PendingType == CalloutType.None) OfferRandomCallout();
            ActiveType = PendingType;
            PendingType = CalloutType.None;
            _pendingExpireMs = 0;
            _sceneSpawned = false;
            UiRenderer.HideDispatchCard();

            if (CallBlip != null && CallBlip.Exists()) CallBlip.Delete();
            CallBlip = World.CreateBlip(CallLocation);
            CallBlip.Color = CallPriority == 3 ? BlipColor.Red : BlipColor.Yellow;
            CallBlip.Name = CallTenCode + " " + CallTitle;
            Function.Call(Hash.SET_BLIP_ROUTE, CallBlip.Handle, true);

            PoliceData.PlayRadioAck();
            PoliceData.Notify("~b~[DISPATCH]~w~ Copy " + PoliceData.Callsign + ", en route to " + CallTenCode + " " + CallTitle + ".");
        }

        private static void SpawnCalloutScene()
        {
            CallSuspects.Clear();
            CallVehicles.Clear();
            ClearSuspectBlips();

            if (ActiveType == CalloutType.ArmedRobbery)
            {
                Model vm = new Model(VehicleHash.Asea); vm.Request(600);
                Vehicle car = World.CreateVehicle(vm, CallLocation, 90f);
                if (car != null && car.Exists()) CallVehicles.Add(car);
                for (int i = 0; i < 2; i++)
                {
                    Ped s = Ped.CreateRandom(CallLocation + new Vector3(i * 2.5f, 2f, 0f));
                    if (s != null && s.Exists())
                    {
                        PoliceData.GetOrCreatePedRecord(s, true, true);
                        s.Weapons.Give(i == 0 ? WeaponHash.MicroSMG : WeaponHash.Pistol, 120, true, true);
                        Function.Call(Hash.TASK_COMBAT_PED, s.Handle, Game.Player.Character.Handle, 0, 16);
                        AddSuspectBlip(s);
                        CallSuspects.Add(s);
                    }
                }
            }
            else if (ActiveType == CalloutType.StolenSupercar)
            {
                SpawnFleeingVehicle(VehicleHash.RE7B, true, "Stolen Supercar fleeing!");
            }
            else if (ActiveType == CalloutType.StolenArmoredTruck)
            {
                SpawnFleeingVehicle(VehicleHash.Stockade, true, "Stolen Armored Truck fleeing!");
            }
            else if (ActiveType == CalloutType.DrunkDriver)
            {
                Model vm = new Model(VehicleHash.Premier); vm.Request(600);
                Vehicle car = World.CreateVehicle(vm, CallLocation, 0f);
                if (car != null && car.Exists())
                {
                    CallVehicles.Add(car);
                    Ped drv = Ped.CreateRandom(CallLocation + new Vector3(2f, 0f, 0f));
                    if (drv != null && drv.Exists())
                    {
                        drv.SetIntoVehicle(car, VehicleSeat.Driver);
                        PoliceData.GetOrCreatePedRecord(drv, false, false, true); // Guaranteed DUI BAC >= 0.08%!
                        Function.Call(Hash.TASK_VEHICLE_DRIVE_WANDER, drv.Handle, car.Handle, 16f, 786468);
                        AddSuspectBlip(drv);
                        CallSuspects.Add(drv);
                        PoliceData.Notify("~y~[10-55]~w~ Target spotted! Pull them over and run the **Breathalyzer**.");
                    }
                }
            }
            else if (ActiveType == CalloutType.ShotsFired)
            {
                Ped victim = Ped.CreateRandom(CallLocation);
                if (victim != null && victim.Exists()) victim.Kill();
                for (int i = 0; i < 2; i++)
                {
                    Ped gunman = Ped.CreateRandom(CallLocation + new Vector3(3f + i * 2f, -2f, 0f));
                    if (gunman != null && gunman.Exists())
                    {
                        PoliceData.GetOrCreatePedRecord(gunman, true, true);
                        gunman.Weapons.Give(WeaponHash.CarbineRifle, 150, true, true);
                        Function.Call(Hash.TASK_COMBAT_PED, gunman.Handle, Game.Player.Character.Handle, 0, 16);
                        AddSuspectBlip(gunman);
                        CallSuspects.Add(gunman);
                    }
                }
            }
            else if (ActiveType == CalloutType.NarcoticsDeal)
            {
                Ped dealer = Ped.CreateRandom(CallLocation);
                if (dealer != null && dealer.Exists())
                {
                    PedRecord rec = PoliceData.GetOrCreatePedRecord(dealer, true, false);
                    rec.HasWarrant = true;
                    dealer.Task.FleeFrom(Game.Player.Character);
                    AddSuspectBlip(dealer);
                    CallSuspects.Add(dealer);
                }
            }
            else if (ActiveType == CalloutType.DomesticDisturbance)
            {
                Ped agg = Ped.CreateRandom(CallLocation + new Vector3(1.5f, 0f, 0f));
                Ped vic = Ped.CreateRandom(CallLocation - new Vector3(1.5f, 0f, 0f));
                if (vic != null && vic.Exists()) Function.Call(Hash.TASK_HANDS_UP, vic.Handle, 25000, Game.Player.Character.Handle, -1, false);
                if (agg != null && agg.Exists())
                {
                    PoliceData.GetOrCreatePedRecord(agg, false, false, true);
                    Function.Call(Hash.TASK_TURN_PED_TO_FACE_ENTITY, agg.Handle, Game.Player.Character.Handle, -1);
                    AddSuspectBlip(agg);
                    CallSuspects.Add(agg);
                }
            }
        }

        private static void SpawnFleeingVehicle(VehicleHash vh, bool stolen, string msg)
        {
            Model vm = new Model(vh); vm.Request(600);
            Vehicle car = World.CreateVehicle(vm, CallLocation, 0f);
            if (car == null || !car.Exists()) return;
            CallVehicles.Add(car);
            Ped drv = Ped.CreateRandom(CallLocation + new Vector3(2f, 0f, 0f));
            if (drv == null || !drv.Exists()) return;
            drv.SetIntoVehicle(car, VehicleSeat.Driver);
            PedRecord rec = PoliceData.GetOrCreatePedRecord(drv, true, true);
            VehicleRecord vrec = PoliceData.GetOrCreateVehicleRecord(car, drv);
            vrec.IsStolen = stolen;
            CallSuspects.Add(drv);
            TrafficStopAndALPR.TargetVehicle = car;
            TrafficStopAndALPR.TargetDriver = drv;
            TrafficStopAndALPR.TargetVehicleRec = vrec;
            TrafficStopAndALPR.TargetDriverRec = rec;
            TrafficStopAndALPR.EscalateToPursuit(msg);
        }

        private static void AddSuspectBlip(Ped p)
        {
            Blip b = p.AddBlip();
            b.Color = BlipColor.Red;
            b.Scale = 0.75f;
            _suspectBlips.Add(b);
        }

        private static void ClearSuspectBlips()
        {
            foreach (Blip b in _suspectBlips) if (b != null && b.Exists()) b.Delete();
            _suspectBlips.Clear();
        }

        public static void EndCallout(bool deleteEntities)
        {
            UiRenderer.HideDispatchCard();
            if (CallBlip != null && CallBlip.Exists()) CallBlip.Delete();
            CallBlip = null;
            ClearSuspectBlips();
            if (deleteEntities)
            {
                foreach (Ped p in CallSuspects) if (p != null && p.Exists()) p.Delete();
                foreach (Vehicle v in CallVehicles) if (v != null && v.Exists()) v.Delete();
            }
            CallSuspects.Clear();
            CallVehicles.Clear();
            ActiveType = CalloutType.None;
            PendingType = CalloutType.None;
            CallTitle = "None";
            CallDetails = "No active call.";
            _nextAutoCallTime = Game.GameTime + ComputeNextDelayMs();
        }

        public static NativeMenu BuildMenu(ObjectPool pool)
        {
            NativeMenu menu = new NativeMenu("Dispatch Callouts", "Realistic 911 Patrol Calls");
            pool.Add(menu);

            NativeListItem<string> intervalList = new NativeListItem<string>("Callout Interval", "Time between auto-dispatched calls.",
                new string[] { "Realistic (90-180s)", "Busy (45-90s)", "Slow (3-5 min)", "Manual Only" });
            intervalList.Activated += (s, e) =>
            {
                IntervalPreset = intervalList.SelectedIndex;
                AutoCalloutsEnabled = IntervalPreset != 3;
                _nextAutoCallTime = Game.GameTime + ComputeNextDelayMs();
                PoliceData.Notify("~b~[Dispatch]~w~ Interval: " + intervalList.SelectedItem);
            };
            menu.Add(intervalList);

            NativeItem acceptItem = new NativeItem("Accept / Request New Callout", "Accept pending or pull fresh 911 call.");
            acceptItem.Activated += (s, e) => AcceptPendingCallout();
            menu.Add(acceptItem);

            NativeListItem<string> pickCall = new NativeListItem<string>("Trigger Specific Callout", "Spawn any callout right now.",
                new string[] { "Armed Robbery", "Stolen Supercar", "Shots Fired (99)", "Narcotics Deal", "DUI Drunk Driver", "Stolen Armored Truck", "Domestic Disturbance" });
            pickCall.Activated += (s, e) =>
            {
                EndCallout(true);
                OfferCallout((CalloutType)(pickCall.SelectedIndex + 1));
                AcceptPendingCallout();
            };
            menu.Add(pickCall);

            NativeItem cancelCall = new NativeItem("Code 4 / Clear Active Callout", "Clear callout & remove GPS route.");
            cancelCall.Activated += (s, e) => { EndCallout(false); PoliceData.Notify("~g~Callout cleared (Code 4)."); };
            menu.Add(cancelCall);

            return menu;
        }
    }
}
