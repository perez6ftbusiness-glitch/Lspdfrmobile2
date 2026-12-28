using System;
using GTA;
using GTA.Math;
using GTA.Native;
using LemonUI;
using LemonUI.Menus;

namespace BlueLineLSPDFR
{
    public enum StopState { None, PullingOver, Stopped, FelonyStop, Pursuit }

    public static class TrafficStopAndALPR
    {
        public static bool AlprEnabled = true;
        public static StopState State = StopState.None;
        public static Vehicle TargetVehicle = null;
        public static Ped TargetDriver = null;
        public static VehicleRecord TargetVehicleRec = null;
        public static PedRecord TargetDriverRec = null;
        public static Blip TargetBlip = null;
        public static string StopReason = "Traffic Infraction";

        private static int _lastAlprScanTime = 0;
        private static int _lastPursuitBlipUpdate = 0;
        private static bool _occupantsAlerted = false;

        public static void TickSlow()
        {
            if (!PoliceData.OnDuty) return;

            Ped player = Game.Player.Character;
            if (AlprEnabled && State == StopState.None && player.IsInVehicle() && player.CurrentVehicle != null && player.CurrentVehicle.ClassType == VehicleClass.Emergency)
            {
                if (Game.GameTime - _lastAlprScanTime > 1200)
                {
                    _lastAlprScanTime = Game.GameTime;
                    ScanAlpr(player.CurrentVehicle);
                }
            }

            if (State == StopState.PullingOver || State == StopState.Stopped || State == StopState.FelonyStop)
            {
                if (TargetVehicle == null || !TargetVehicle.Exists() || TargetDriver == null || !TargetDriver.Exists())
                {
                    EndTrafficStop(false);
                    return;
                }

                if (State == StopState.PullingOver && TargetVehicle.Speed < 1.2f)
                {
                    State = StopState.Stopped;
                    Function.Call(Hash.SET_VEHICLE_INDICATOR_LIGHTS, TargetVehicle.Handle, 0, true);
                    Function.Call(Hash.SET_VEHICLE_INDICATOR_LIGHTS, TargetVehicle.Handle, 1, true);
                    PoliceData.Subtitle("Suspect pulled over. Approach window or open ~b~Traffic Stop Menu~w~.");
                }

                if (State == StopState.Stopped && !_occupantsAlerted && !player.IsInVehicle()
                    && player.Position.DistanceTo(TargetVehicle.Position) < 4.5f)
                {
                    _occupantsAlerted = true;
                    if (TargetDriverRec != null && TargetDriverRec.WillFleeOrFight)
                    {
                        if (TargetDriverRec.IsArmed && PoliceData.Rng.Next(100) < 45)
                            EscalateToGunfight();
                        else
                            EscalateToPursuit("Suspect fled during traffic stop!");
                    }
                }
            }
            else if (State == StopState.Pursuit)
            {
                if (TargetDriver == null || !TargetDriver.Exists() || TargetDriver.IsDead || SuspectAndEvidence.IsCuffed(TargetDriver))
                {
                    PoliceData.LastPursuitSummary = TargetDriver != null && TargetDriver.Exists() && TargetDriver.IsDead
                        ? "Pursuit Concluded - Suspect Neutralized"
                        : "Pursuit Concluded - Suspect Apprehended";
                    PoliceData.Notify("~g~[DISPATCH]~w~ " + PoliceData.LastPursuitSummary);
                    EndTrafficStop(true);
                    return;
                }

                if (TargetBlip != null && TargetBlip.Exists() && Game.GameTime - _lastPursuitBlipUpdate > 500)
                {
                    _lastPursuitBlipUpdate = Game.GameTime;
                    TargetBlip.Position = TargetDriver.Position;
                }
            }
        }

        private static void ScanAlpr(Vehicle cruiser)
        {
            Vehicle[] nearby = World.GetNearbyVehicles(cruiser.Position + cruiser.ForwardVector * 14f, 16f);
            foreach (Vehicle v in nearby)
            {
                if (v == null || !v.Exists() || v == cruiser || v.ClassType == VehicleClass.Emergency) continue;
                Ped drv = v.Driver;
                if (drv == null || !drv.Exists()) continue;

                VehicleRecord rec = PoliceData.GetOrCreateVehicleRecord(v, drv);
                if (rec == null || rec.AlprFlagged) continue;

                if (rec.IsStolen || rec.OwnerLicense != LicenseStatus.Valid || !rec.RegistrationValid)
                {
                    rec.AlprFlagged = true;
                    PoliceData.AlprHitsCount++;
                    PoliceData.RecentAlprHits.Insert(0, rec);
                    if (PoliceData.RecentAlprHits.Count > 15) PoliceData.RecentAlprHits.RemoveAt(15);

                    PoliceData.PlayAlprAlertSound();
                    string reason = rec.IsStolen ? "~r~STOLEN VEHICLE"
                        : (rec.OwnerLicense != LicenseStatus.Valid ? "~o~Owner License " + rec.OwnerLicense
                        : "~y~Expired Registration");
                    PoliceData.Notify("~b~[ALPR HIT]~w~ " + rec.ModelName + " [" + rec.Plate + "] - " + reason);
                    break;
                }
            }
        }

        public static void TryToggleTrafficStop()
        {
            if (State != StopState.None)
            {
                EndTrafficStop(true);
                return;
            }

            Ped player = Game.Player.Character;
            if (!player.IsInVehicle() || player.CurrentVehicle == null)
            {
                PoliceData.Notify("~y~Get in your cruiser behind a vehicle to initiate a traffic stop.");
                return;
            }

            Vehicle cruiser = player.CurrentVehicle;
            Vehicle best = null;
            float bestDist = 35f;

            Vehicle[] nearby = World.GetNearbyVehicles(cruiser.Position + cruiser.ForwardVector * 15f, 32f);
            foreach (Vehicle v in nearby)
            {
                if (v == null || !v.Exists() || v == cruiser || v.ClassType == VehicleClass.Emergency) continue;
                Ped drv = v.Driver;
                if (drv == null || !drv.Exists() || drv.IsDead) continue;
                float d = cruiser.Position.DistanceTo(v.Position);
                if (d < bestDist)
                {
                    bestDist = d;
                    best = v;
                }
            }

            if (best == null)
            {
                PoliceData.Notify("~y~No target vehicle in range ahead of cruiser.");
                return;
            }

            BeginTrafficStop(best, "Traffic Violation");
        }

        public static void BeginTrafficStop(Vehicle v, string reason)
        {
            TargetVehicle = v;
            TargetDriver = v.Driver;
            TargetVehicleRec = PoliceData.GetOrCreateVehicleRecord(v, TargetDriver);
            TargetDriverRec = PoliceData.GetOrCreatePedRecord(TargetDriver);
            PoliceData.LastInspectedVehicle = TargetVehicleRec;
            PoliceData.LastInspectedPed = TargetDriverRec;
            PoliceData.StopsCount++;
            PoliceData.PlatesRunCount++;

            StopReason = reason;
            _occupantsAlerted = false;
            State = StopState.PullingOver;

            if (TargetBlip != null && TargetBlip.Exists()) TargetBlip.Delete();
            TargetBlip = TargetVehicle.AddBlip();
            TargetBlip.Color = BlipColor.Red;
            TargetBlip.Name = "Stopped Vehicle";

            if (TargetDriver != null && TargetDriver.Exists())
            {
                TargetDriver.BlockPermanentEvents = true;
                Vector3 curbSpot = TargetVehicle.Position + TargetVehicle.ForwardVector * 16f + TargetVehicle.RightVector * 4.5f;
                Vector3 roadSafe = World.GetNextPositionOnStreet(curbSpot);
                Vector3 parkPos = roadSafe.DistanceTo(curbSpot) < 12f ? roadSafe + TargetVehicle.RightVector * 2.5f : curbSpot;

                Function.Call(Hash.TASK_VEHICLE_PARK, TargetDriver.Handle, TargetVehicle.Handle,
                    parkPos.X, parkPos.Y, parkPos.Z, TargetVehicle.Heading, 1, 20f, true);
            }

            PoliceData.PlayRadioBeep();
            PoliceData.Notify("~b~[DISPATCH]~w~ Traffic Stop on ~y~" + TargetVehicleRec.ModelName + " [" + TargetVehicleRec.Plate + "]~w~ at " + PoliceData.GetStreetName(v.Position));
        }

        public static void EscalateToPursuit(string message)
        {
            if (TargetDriver == null || !TargetDriver.Exists()) return;
            State = StopState.Pursuit;
            PoliceData.PlayDispatchTone();
            PoliceData.Notify("~r~[CODE 99 / PURSUIT]~w~ " + message);

            if (TargetBlip != null && TargetBlip.Exists()) TargetBlip.Delete();
            TargetBlip = TargetDriver.AddBlip();
            TargetBlip.Color = BlipColor.Red;
            TargetBlip.Name = "Fleeing Suspect";

            TargetDriver.BlockPermanentEvents = true;
            if (TargetVehicle != null && TargetVehicle.Exists() && TargetDriver.IsInVehicle())
            {
                Function.Call(Hash.SET_DRIVE_TASK_CRUISE_SPEED, TargetDriver.Handle, 42f);
                Function.Call(Hash.TASK_VEHICLE_DRIVE_WANDER, TargetDriver.Handle, TargetVehicle.Handle, 45f, 786468);
            }
            else
            {
                TargetDriver.Task.FleeFrom(Game.Player.Character);
            }
        }

        public static void EscalateToGunfight()
        {
            if (TargetDriver == null || !TargetDriver.Exists()) return;
            State = StopState.Pursuit;
            PoliceData.PlayDispatchTone();
            PoliceData.Notify("~r~[SHOTS FIRED]~w~ Suspect brandished a weapon during the stop!");

            TargetDriver.BlockPermanentEvents = false;
            TargetDriver.Task.LeaveVehicle(LeaveVehicleFlags.LeaveDoorOpen);
            TargetDriver.Weapons.Give(TargetDriverRec != null && TargetDriverRec.HiddenWeapon != WeaponHash.Unarmed ? TargetDriverRec.HiddenWeapon : WeaponHash.Pistol, 120, true, true);
            Function.Call(Hash.TASK_COMBAT_PED, TargetDriver.Handle, Game.Player.Character.Handle, 0, 16);
        }

        public static void OrderOccupantsOut(bool felonyMode)
        {
            if (TargetVehicle == null || !TargetVehicle.Exists()) return;
            State = felonyMode ? StopState.FelonyStop : StopState.Stopped;

            Ped[] occupants = TargetVehicle.Occupants;
            foreach (Ped p in occupants)
            {
                if (p == null || !p.Exists()) continue;
                p.BlockPermanentEvents = true;
                p.Task.LeaveVehicle(LeaveVehicleFlags.LeaveDoorOpen);
                if (felonyMode)
                {
                    Function.Call(Hash.TASK_HANDS_UP, p.Handle, 30000, Game.Player.Character.Handle, -1, false);
                }
            }
            PoliceData.Subtitle(felonyMode ? "Felony Stop! Occupants ordered out with hands up." : "Driver asked to step out of the vehicle.");
        }

        public static void AskForIDAndExplain()
        {
            if (TargetDriverRec == null || TargetVehicleRec == null)
            {
                PoliceData.Notify("~y~No active traffic stop driver.");
                return;
            }
            PoliceData.LastInspectedPed = TargetDriverRec;
            PoliceData.LastInspectedVehicle = TargetVehicleRec;

            string ownerMsg = TargetDriverRec.FullName == TargetVehicleRec.OwnerName
                ? "It's registered to me."
                : "It's my buddy's car (" + TargetVehicleRec.OwnerName + "). He lent it to me.";
            string licMsg = TargetDriverRec.License == LicenseStatus.Valid
                ? "Here's my license & registration."
                : "Here's my ID... wait, suspended?! Nobody told me!";

            PoliceData.Subtitle("~y~" + TargetDriverRec.FullName + ":~w~ \"" + licMsg + " " + ownerMsg + "\"", 5000);
            PoliceData.Notify("~b~[ID Obtained]~w~ " + TargetDriverRec.FullName + " | DOB: " + TargetDriverRec.DOB + " | Lic: " + TargetDriverRec.License);
        }

        public static void DismissTrafficStop()
        {
            if (TargetDriver != null && TargetDriver.Exists() && !TargetDriver.IsDead && !SuspectAndEvidence.IsCuffed(TargetDriver))
            {
                TargetDriver.BlockPermanentEvents = false;
                if (TargetVehicle != null && TargetVehicle.Exists() && TargetDriver.IsInVehicle())
                {
                    Function.Call(Hash.SET_VEHICLE_INDICATOR_LIGHTS, TargetVehicle.Handle, 0, false);
                    Function.Call(Hash.SET_VEHICLE_INDICATOR_LIGHTS, TargetVehicle.Handle, 1, false);
                    Function.Call(Hash.TASK_VEHICLE_DRIVE_WANDER, TargetDriver.Handle, TargetVehicle.Handle, 18f, 786603);
                }
                else
                {
                    TargetDriver.Task.WanderAround();
                }
                TargetDriver.MarkAsNoLongerNeeded();
            }
            if (TargetVehicle != null && TargetVehicle.Exists()) TargetVehicle.MarkAsNoLongerNeeded();
            EndTrafficStop(false);
            PoliceData.Notify("~g~Traffic Stop Cleared:~w~ Driver released.");
        }

        public static void EndTrafficStop(bool keepEntities)
        {
            if (TargetBlip != null && TargetBlip.Exists()) TargetBlip.Delete();
            TargetBlip = null;
            if (!keepEntities)
            {
                TargetVehicle = null;
                TargetDriver = null;
                TargetVehicleRec = null;
                TargetDriverRec = null;
            }
            State = StopState.None;
        }

        public static NativeMenu BuildMenu(ObjectPool pool)
        {
            NativeMenu menu = new NativeMenu("Traffic Stop & ALPR", "Curbside Pullover Controls");
            pool.Add(menu);

            NativeCheckboxItem alprToggle = new NativeCheckboxItem("Passive ALPR Scanner", "Automatically scan plates while patrolling.", AlprEnabled);
            alprToggle.CheckboxChanged += (s, e) => AlprEnabled = alprToggle.Checked;
            menu.Add(alprToggle);

            NativeItem startStop = new NativeItem("Initiate / Clear Traffic Stop", "Pull over vehicle ahead (or clear active stop).");
            startStop.Activated += (s, e) => TryToggleTrafficStop();
            menu.Add(startStop);

            NativeItem askId = new NativeItem("Ask for ID, Reg & Question Driver", "Get driver's info, story, and sync to Vulcan MDT.");
            askId.Activated += (s, e) => AskForIDAndExplain();
            menu.Add(askId);

            NativeItem felonyOut = new NativeItem("Felony Stop: Order Occupants Out", "Order everyone out at gunpoint with hands up.");
            felonyOut.Activated += (s, e) => OrderOccupantsOut(true);
            menu.Add(felonyOut);

            NativeItem normalOut = new NativeItem("Ask Driver to Step Out", "Have driver exit vehicle calmly.");
            normalOut.Activated += (s, e) => OrderOccupantsOut(false);
            menu.Add(normalOut);

            NativeItem searchCar = new NativeItem("Search Stopped Vehicle", "Search seats and trunk for contraband.");
            searchCar.Activated += (s, e) => SuspectAndEvidence.SearchVehicle(TargetVehicle);
            menu.Add(searchCar);

            NativeItem handPartner = new NativeItem("Partner: Take Over Traffic Stop", "Have Deputy Van handle driver contact & checks.");
            handPartner.Activated += (s, e) => PartnerAndBackup.PartnerHandleStop();
            menu.Add(handPartner);

            NativeItem warnGo = new NativeItem("Issue Verbal Warning & Release", "Log quick verbal warning and dismiss driver.");
            warnGo.Activated += (s, e) =>
            {
                if (TargetDriverRec != null)
                {
                    PoliceData.FileReport(new CaseReport
                    {
                        OfficerName = PoliceData.OfficerName,
                        SubjectName = TargetDriverRec.FullName,
                        SubjectDOB = TargetDriverRec.DOB,
                        Location = PoliceData.GetStreetName(Game.Player.Character.Position),
                        Outcome = ReportOutcome.Warning,
                        Narrative = "Traffic stop for " + StopReason + ". Issued verbal warning and released driver."
                    });
                }
                DismissTrafficStop();
            };
            menu.Add(warnGo);

            NativeItem openReport = new NativeItem("Open MDT Citation / Arrest Builder", "Issue formal citation or file arrest in Vulcan MDT.");
            openReport.Activated += (s, e) =>
            {
                menu.Visible = false;
                VulcanMDT.OpenNewReport(menu);
            };
            menu.Add(openReport);

            return menu;
        }
    }
}
