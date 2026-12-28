using System;
using System.Collections.Generic;
using GTA;
using GTA.Math;
using GTA.Native;
using LemonUI;
using LemonUI.Menus;

namespace BlueLineLSPDFR
{
    public enum CalloutType { None, ArmedRobbery, StolenSupercar, ShotsFired, NarcoticsDeal }

    public static class Callouts
    {
        public static bool AutoCalloutsEnabled = true;
        public static CalloutType ActiveType = CalloutType.None;
        public static CalloutType PendingType = CalloutType.None;
        public static Vector3 CallLocation = Vector3.Zero;
        public static string CallTitle = "None";
        public static string CallDetails = "No active call.";
        public static Blip CallBlip = null;

        public static readonly List<Ped> CallSuspects = new List<Ped>();
        public static readonly List<Vehicle> CallVehicles = new List<Vehicle>();
        private static readonly List<Blip> _suspectBlips = new List<Blip>();

        private static int _nextAutoCallTime = 0;
        private static bool _sceneSpawned = false;

        public static void TickSlow()
        {
            if (!PoliceData.OnDuty) return;

            if (ActiveType == CalloutType.None && PendingType == CalloutType.None && AutoCalloutsEnabled)
            {
                if (_nextAutoCallTime == 0) _nextAutoCallTime = Game.GameTime + 20000;
                if (Game.GameTime > _nextAutoCallTime)
                {
                    OfferRandomCallout();
                }
            }

            if (ActiveType != CalloutType.None)
            {
                Ped player = Game.Player.Character;
                if (!_sceneSpawned && player.Position.DistanceTo(CallLocation) < 110f)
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
                        PoliceData.Notify("~g~[CODE 4]~w~ Callout '" + CallTitle + "' concluded! Request Coroner/EMS/Tow if needed.");
                        EndCallout(false);
                    }
                }
            }
        }

        public static void OfferRandomCallout()
        {
            CalloutType[] types = { CalloutType.ArmedRobbery, CalloutType.StolenSupercar, CalloutType.ShotsFired, CalloutType.NarcoticsDeal };
            OfferCallout(types[PoliceData.Rng.Next(types.Length)]);
        }

        public static void OfferCallout(CalloutType type)
        {
            Ped player = Game.Player.Character;
            Vector3 offset = new Vector3(PoliceData.Rng.Next(-380, 380), PoliceData.Rng.Next(-380, 380), 0f);
            if (Math.Abs(offset.X) < 150f) offset.X = 230f;
            Vector3 street = World.GetNextPositionOnStreet(player.Position + offset);
            if (street == Vector3.Zero) street = player.Position + player.ForwardVector * 220f;

            PendingType = type;
            CallLocation = street;

            if (type == CalloutType.ArmedRobbery)
            {
                CallTitle = "Armed Robbery in Progress";
                CallDetails = "911 reports 2 armed subjects holding victim at gunpoint near " + PoliceData.GetStreetName(street) + ". Respond Code 3.";
            }
            else if (type == CalloutType.StolenSupercar)
            {
                CallTitle = "Stolen Supercar Pursuit";
                CallDetails = "Stolen white prototype vehicle spotted fleeing southbound near " + PoliceData.GetStreetName(street) + ". Respond Code 3.";
            }
            else if (type == CalloutType.ShotsFired)
            {
                CallTitle = "Shots Fired / Code 99";
                CallDetails = "Multiple gunshots reported with 1 civilian down at " + PoliceData.GetStreetName(street) + ". Respond Code 3.";
            }
            else
            {
                CallTitle = "Narcotics Deal / Warrant Subject";
                CallDetails = "Known probation warrant suspect spotted dealing narcotics at " + PoliceData.GetStreetName(street) + ". Respond Code 2.";
            }

            PoliceData.PlayDispatchTone();
            PoliceData.Notify("~r~[911 CALLOUT]~w~ " + CallTitle + "!\nTap ~y~Context (D-Pad Right/E)~w~ or use Callouts Menu to Accept.");
            _nextAutoCallTime = Game.GameTime + 65000;
        }

        public static void AcceptPendingCallout()
        {
            if (PendingType == CalloutType.None)
            {
                OfferRandomCallout();
            }
            ActiveType = PendingType;
            PendingType = CalloutType.None;
            _sceneSpawned = false;

            if (CallBlip != null && CallBlip.Exists()) CallBlip.Delete();
            CallBlip = World.CreateBlip(CallLocation);
            CallBlip.Color = BlipColor.Red;
            CallBlip.Name = CallTitle;
            Function.Call(Hash.SET_BLIP_ROUTE, CallBlip.Handle, true);

            PoliceData.PlayRadioBeep();
            PoliceData.Notify("~b~[DISPATCH]~w~ " + PoliceData.Callsign + " en route to " + CallTitle + ".");
        }

        private static void SpawnCalloutScene()
        {
            CallSuspects.Clear();
            CallVehicles.Clear();
            ClearSuspectBlips();

            if (ActiveType == CalloutType.ArmedRobbery)
            {
                Model vm = new Model(VehicleHash.Asea);
                vm.Request(600);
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
                        Blip b = s.AddBlip();
                        b.Color = BlipColor.Red;
                        b.Scale = 0.7f;
                        _suspectBlips.Add(b);
                        CallSuspects.Add(s);
                    }
                }
                PoliceData.Subtitle("~r~Suspect:~w~ \"What are the cops doing here?!\"");
            }
            else if (ActiveType == CalloutType.StolenSupercar)
            {
                Model vm = new Model(VehicleHash.RE7B);
                vm.Request(600);
                Vehicle car = World.CreateVehicle(vm, CallLocation, 0f);
                if (car != null && car.Exists())
                {
                    CallVehicles.Add(car);
                    Ped drv = Ped.CreateRandom(CallLocation + new Vector3(2f, 0f, 0f));
                    if (drv != null && drv.Exists())
                    {
                        drv.SetIntoVehicle(car, VehicleSeat.Driver);
                        PedRecord rec = PoliceData.GetOrCreatePedRecord(drv, true, true);
                        VehicleRecord vrec = PoliceData.GetOrCreateVehicleRecord(car, drv);
                        vrec.IsStolen = true;
                        CallSuspects.Add(drv);
                        TrafficStopAndALPR.TargetVehicle = car;
                        TrafficStopAndALPR.TargetDriver = drv;
                        TrafficStopAndALPR.TargetVehicleRec = vrec;
                        TrafficStopAndALPR.TargetDriverRec = rec;
                        TrafficStopAndALPR.EscalateToPursuit("Stolen Supercar fleeing!");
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
                        Blip b = gunman.AddBlip();
                        b.Color = BlipColor.Red;
                        b.Scale = 0.7f;
                        _suspectBlips.Add(b);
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
                    Blip b = dealer.AddBlip();
                    b.Color = BlipColor.Red;
                    b.Scale = 0.7f;
                    _suspectBlips.Add(b);
                    CallSuspects.Add(dealer);
                }
            }
        }

        private static void ClearSuspectBlips()
        {
            foreach (Blip b in _suspectBlips)
            {
                if (b != null && b.Exists()) b.Delete();
            }
            _suspectBlips.Clear();
        }

        public static void EndCallout(bool deleteEntities)
        {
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
            _nextAutoCallTime = Game.GameTime + 45000;
        }

        public static NativeMenu BuildMenu(ObjectPool pool)
        {
            NativeMenu menu = new NativeMenu("Dispatch Callouts", "Accept, Request & Manage Calls");
            pool.Add(menu);

            NativeCheckboxItem autoToggle = new NativeCheckboxItem("Auto-Dispatch Callouts", "Receive random 911 calls while on patrol.", AutoCalloutsEnabled);
            autoToggle.CheckboxChanged += (s, e) => AutoCalloutsEnabled = autoToggle.Checked;
            menu.Add(autoToggle);

            NativeItem acceptItem = new NativeItem("Accept / Request New Callout", "Accept pending call or pull a fresh 911 call.");
            acceptItem.Activated += (s, e) => AcceptPendingCallout();
            menu.Add(acceptItem);

            NativeListItem<string> pickCall = new NativeListItem<string>("Trigger Specific Callout", "Force a specific 911 callout.",
                new string[] { "Armed Robbery", "Stolen Supercar Pursuit", "Shots Fired (Code 99)", "Narcotics Deal" });
            pickCall.Activated += (s, e) =>
            {
                EndCallout(true);
                OfferCallout((CalloutType)(pickCall.SelectedIndex + 1));
                AcceptPendingCallout();
            };
            menu.Add(pickCall);

            NativeItem cancelCall = new NativeItem("Code 4 / Cancel Active Callout", "Clear active callout and remove waypoint.");
            cancelCall.Activated += (s, e) =>
            {
                EndCallout(false);
                PoliceData.Notify("~g~Callout cleared (Code 4).");
            };
            menu.Add(cancelCall);

            return menu;
        }
    }
}
