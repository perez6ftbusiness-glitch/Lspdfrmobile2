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
        private const ulong HASH_BLIP_SIREN = 0x1B9025BDA76822B6;
        private const ulong HASH_SET_MUTED_SIRENS = 0xD8050E0EB60CF274;
        private const ulong HASH_TEMP_ACTION = 0xC429DCEEB339E129;

        public static bool AlprEnabled = true;
        public static StopState State = StopState.None;
        public static Vehicle TargetVehicle = null;
        public static Ped TargetDriver = null;
        public static VehicleRecord TargetVehicleRec = null;
        public static PedRecord TargetDriverRec = null;
        public static Blip TargetBlip = null;
        public static string StopReason = "Traffic Infraction";

        public static string LastAlprPlate = "";
        public static string LastAlprModel = "";
        public static string LastAlprStatus = "CLEAR";
        public static int LastAlprLevel = 0;

        private static int _lastAlprScanTime = 0;
        private static int _lastPursuitBlipUpdate = 0;
        private static bool _occupantsAlerted = false;

        // Pullover reliability state
        private static Vector3 _pulloverSpot = Vector3.Zero;
        private static int _pulloverStartMs = 0;
        private static bool _brakingStarted = false;

        // Brief siren chirp -> silent flashing lights timer
        private static Vehicle _chirpCruiser = null;
        private static int _muteSirenAtMs = 0;

        // Hold Lights button detector
        private static int _lightsHoldStartMs = 0;
        private static bool _lightsHoldFired = false;

        public static void TriggerTrafficStopSirenChirp(Vehicle cruiser)
        {
            if (cruiser == null || !cruiser.Exists()) return;
            cruiser.IsSirenActive = true;
            // Briefly unmute so BLIP_SIREN plays the short police chirp, then mute so lights flash silently!
            Function.Call((Hash)HASH_SET_MUTED_SIRENS, cruiser.Handle, false);
            Function.Call((Hash)HASH_BLIP_SIREN, cruiser.Handle);
            _chirpCruiser = cruiser;
            _muteSirenAtMs = Game.GameTime + 900;
        }

        public static void TickSlow()
        {
            if (!PoliceData.OnDuty) return;

            int now = Game.GameTime;
            Ped player = Game.Player.Character;

            // Mute continuous wail after short traffic-stop chirp (lights STAY flashing!)
            if (_muteSirenAtMs > 0 && now >= _muteSirenAtMs)
            {
                _muteSirenAtMs = 0;
                if (_chirpCruiser != null && _chirpCruiser.Exists() && State != StopState.Pursuit)
                {
                    Function.Call((Hash)HASH_SET_MUTED_SIRENS, _chirpCruiser.Handle, true);
                }
                _chirpCruiser = null;
            }

            if (player.IsInVehicle() && player.CurrentVehicle != null
                && player.CurrentVehicle.ClassType == VehicleClass.Emergency
                && !VulcanMDT.IsVisible)
            {
                bool holdingLights = PoliceData.IsControlPressed(Control.VehicleHeadlight);
                if (holdingLights)
                {
                    if (_lightsHoldStartMs == 0) _lightsHoldStartMs = now;
                    else if (!_lightsHoldFired && now - _lightsHoldStartMs >= 320)
                    {
                        _lightsHoldFired = true;
                        TryToggleTrafficStop();
                    }
                }
                else
                {
                    _lightsHoldStartMs = 0;
                    _lightsHoldFired = false;
                }
            }
            else
            {
                _lightsHoldStartMs = 0;
                _lightsHoldFired = false;
            }

            if (AlprEnabled && State == StopState.None && player.IsInVehicle() && player.CurrentVehicle != null && player.CurrentVehicle.ClassType == VehicleClass.Emergency)
            {
                if (now - _lastAlprScanTime > 1000)
                {
                    _lastAlprScanTime = now;
                    ScanAlpr(player.CurrentVehicle);
                }
            }

            if (State == StopState.PullingOver)
            {
                if (TargetVehicle == null || !TargetVehicle.Exists() || TargetDriver == null || !TargetDriver.Exists())
                {
                    EndTrafficStop(false);
                    return;
                }

                float dist = TargetVehicle.Position.DistanceTo(_pulloverSpot);
                int elapsed = now - _pulloverStartMs;

                // Actively slow & brake the car to a full stop (never let AI drive forever!)
                if (!_brakingStarted && (dist < 11f || elapsed > 4000))
                {
                    _brakingStarted = true;
                    Function.Call((Hash)HASH_TEMP_ACTION, TargetDriver.Handle, TargetVehicle.Handle, 27, 3000); // Brake to stop
                    Function.Call(Hash.SET_DRIVE_TASK_CRUISE_SPEED, TargetDriver.Handle, 0f);
                }
                else if (_brakingStarted && TargetVehicle.Speed > 3.5f)
                {
                    Function.Call(Hash.SET_VEHICLE_FORWARD_SPEED, TargetVehicle.Handle, Math.Max(0f, TargetVehicle.Speed - 3.5f));
                }

                if ((_brakingStarted && TargetVehicle.Speed < 0.9f) || elapsed > 6500)
                {
                    State = StopState.Stopped;
                    Function.Call(Hash.SET_VEHICLE_FORWARD_SPEED, TargetVehicle.Handle, 0f);
                    Function.Call(Hash.SET_VEHICLE_HANDBRAKE, TargetVehicle.Handle, true);
                    Function.Call(Hash.SET_VEHICLE_INDICATOR_LIGHTS, TargetVehicle.Handle, 0, true);
                    Function.Call(Hash.SET_VEHICLE_INDICATOR_LIGHTS, TargetVehicle.Handle, 1, true);
                    Function.Call(Hash.ROLL_DOWN_WINDOW, TargetVehicle.Handle, 0);
                    PoliceData.Subtitle("Vehicle stopped. Walk to window or press ~b~E / F7~w~.");
                }
            }
            else if (State == StopState.Stopped || State == StopState.FelonyStop)
            {
                if (TargetVehicle == null || !TargetVehicle.Exists() || TargetDriver == null || !TargetDriver.Exists())
                {
                    EndTrafficStop(false);
                    return;
                }

                if (State == StopState.Stopped && !_occupantsAlerted && !player.IsInVehicle()
                    && player.Position.DistanceTo(TargetVehicle.Position) < 4.2f)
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

                if (TargetBlip != null && TargetBlip.Exists() && now - _lastPursuitBlipUpdate > 500)
                {
                    _lastPursuitBlipUpdate = now;
                    TargetBlip.Position = TargetDriver.Position;
                }
            }
        }

        private static void ScanAlpr(Vehicle cruiser)
        {
            Vehicle[] nearby = World.GetNearbyVehicles(cruiser.Position + cruiser.ForwardVector * 14f, 18f);
            Vehicle closest = null;
            float bestDist = 999f;

            foreach (Vehicle v in nearby)
            {
                if (v == null || !v.Exists() || v == cruiser || v.ClassType == VehicleClass.Emergency) continue;
                Ped drv = v.Driver;
                if (drv == null || !drv.Exists()) continue;

                float d = cruiser.Position.DistanceTo(v.Position);
                if (d < bestDist) { bestDist = d; closest = v; }

                VehicleRecord rec = PoliceData.GetOrCreateVehicleRecord(v, drv);
                if (rec == null || rec.AlprFlagged) continue;

                if (rec.IsStolen || rec.OwnerLicense != LicenseStatus.Valid || !rec.RegistrationValid)
                {
                    rec.AlprFlagged = true;
                    PoliceData.AlprHitsCount++;
                    PoliceData.RecentAlprHits.Insert(0, rec);
                    if (PoliceData.RecentAlprHits.Count > 15) PoliceData.RecentAlprHits.RemoveAt(15);

                    LastAlprPlate = rec.Plate;
                    LastAlprModel = rec.ModelName;
                    if (rec.IsStolen) { LastAlprStatus = "STOLEN"; LastAlprLevel = 2; }
                    else if (rec.OwnerLicense != LicenseStatus.Valid) { LastAlprStatus = "SUSP LIC"; LastAlprLevel = 1; }
                    else { LastAlprStatus = "EXP REG"; LastAlprLevel = 1; }

                    PoliceData.PlayAlprAlertSound();
                    PoliceData.Notify("~b~[ALPR]~w~ " + rec.ModelName + " [" + rec.Plate + "] — " + LastAlprStatus);
                    return;
                }
            }

            if (closest != null && closest.Exists())
            {
                VehicleRecord cre = PoliceData.GetOrCreateVehicleRecord(closest, closest.Driver);
                if (cre != null)
                {
                    LastAlprPlate = cre.Plate;
                    LastAlprModel = cre.ModelName;
                    if (cre.IsStolen) { LastAlprStatus = "STOLEN"; LastAlprLevel = 2; }
                    else if (cre.OwnerLicense != LicenseStatus.Valid) { LastAlprStatus = "SUSP LIC"; LastAlprLevel = 1; }
                    else if (!cre.RegistrationValid) { LastAlprStatus = "EXP REG"; LastAlprLevel = 1; }
                    else { LastAlprStatus = "VALID"; LastAlprLevel = 0; }
                }
            }
        }

        public static void TryToggleTrafficStop()
        {
            if (State != StopState.None)
            {
                DismissTrafficStop();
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
            float bestDist = 36f;

            Vehicle[] nearby = World.GetNearbyVehicles(cruiser.Position + cruiser.ForwardVector * 14f, 32f);
            foreach (Vehicle v in nearby)
            {
                if (v == null || !v.Exists() || v == cruiser || v.ClassType == VehicleClass.Emergency) continue;
                Ped drv = v.Driver;
                if (drv == null || !drv.Exists() || drv.IsDead) continue;
                float d = cruiser.Position.DistanceTo(v.Position);
                if (d < bestDist) { bestDist = d; best = v; }
            }

            if (best == null)
            {
                PoliceData.Notify("~y~No target vehicle in range ahead of cruiser.");
                return;
            }

            TriggerTrafficStopSirenChirp(cruiser);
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

            // Pre-register live mugshot right away while driver is loaded!
            if (TargetDriver != null && TargetDriver.Exists())
                UiRenderer.GetHeadshotTxd(TargetDriver.Handle);

            LastAlprPlate = TargetVehicleRec.Plate;
            LastAlprModel = TargetVehicleRec.ModelName;
            LastAlprStatus = TargetVehicleRec.IsStolen ? "STOLEN" : (TargetVehicleRec.OwnerLicense != LicenseStatus.Valid ? "SUSP LIC" : "STOPPED");
            LastAlprLevel = TargetVehicleRec.IsStolen ? 2 : (TargetVehicleRec.OwnerLicense != LicenseStatus.Valid ? 1 : 0);

            StopReason = reason;
            _occupantsAlerted = false;
            _brakingStarted = false;
            _pulloverStartMs = Game.GameTime;
            State = StopState.PullingOver;

            if (TargetBlip != null && TargetBlip.Exists()) TargetBlip.Delete();
            TargetBlip = TargetVehicle.AddBlip();
            TargetBlip.Color = BlipColor.Red;
            TargetBlip.Name = "Stopped Vehicle";

            if (TargetDriver != null && TargetDriver.Exists())
            {
                Function.Call(Hash.CLEAR_PED_TASKS, TargetDriver.Handle);
                Function.Call(Hash.SET_VEHICLE_HANDBRAKE, TargetVehicle.Handle, false);
                TargetDriver.BlockPermanentEvents = true;

                Vector3 probe = TargetVehicle.Position + TargetVehicle.ForwardVector * 22f;
                OutputArgument outPos = new OutputArgument();
                OutputArgument outHeading = new OutputArgument();
                if (Function.Call<bool>(Hash.GET_CLOSEST_VEHICLE_NODE_WITH_HEADING,
                    probe.X, probe.Y, probe.Z, outPos, outHeading, 1, 3.0f, 0))
                {
                    Vector3 nodePos = outPos.GetResult<Vector3>();
                    float nodeHeading = outHeading.GetResult<float>();
                    double rad = nodeHeading * (Math.PI / 180.0);
                    Vector3 nodeFwd = new Vector3(-(float)Math.Sin(rad), (float)Math.Cos(rad), 0f);
                    if (Vector3.Dot(TargetVehicle.ForwardVector, nodeFwd) < 0f)
                    {
                        nodeHeading = (nodeHeading + 180f) % 360f;
                        rad = nodeHeading * (Math.PI / 180.0);
                    }
                    Vector3 nodeRight = new Vector3((float)Math.Cos(rad), (float)Math.Sin(rad), 0f);
                    _pulloverSpot = nodePos + nodeRight * 2.0f;
                }
                else
                {
                    _pulloverSpot = TargetVehicle.Position + TargetVehicle.ForwardVector * 18f + TargetVehicle.RightVector * 1.8f;
                }

                float slowSpeed = Math.Max(5f, Math.Min(10f, TargetVehicle.Speed * 0.55f));
                Function.Call(Hash.TASK_VEHICLE_DRIVE_TO_COORD, TargetDriver.Handle, TargetVehicle.Handle,
                    _pulloverSpot.X, _pulloverSpot.Y, _pulloverSpot.Z, slowSpeed, 0, TargetVehicle.Model.Hash, 786603, 4.0f, 1.0f);
            }

            PoliceData.PlayRadioBeep();
            PoliceData.Notify("~b~[DISPATCH]~w~ Stop on ~y~" + TargetVehicleRec.ModelName + " [" + TargetVehicleRec.Plate + "]");
        }

        public static void EscalateToPursuit(string message)
        {
            if (TargetDriver == null || !TargetDriver.Exists()) return;
            State = StopState.Pursuit;

            // Unmute cruiser siren for full Code 3 pursuit!
            Vehicle pv = DutyAndTrunk.GetPlayerPatrolVehicle();
            if (pv != null && pv.Exists())
            {
                Function.Call((Hash)HASH_SET_MUTED_SIRENS, pv.Handle, false);
                pv.IsSirenActive = true;
            }

            PoliceData.PlayDispatchTone();
            PoliceData.Notify("~r~[CODE 99 / PURSUIT]~w~ " + message);

            if (TargetBlip != null && TargetBlip.Exists()) TargetBlip.Delete();
            TargetBlip = TargetDriver.AddBlip();
            TargetBlip.Color = BlipColor.Red;
            TargetBlip.Name = "Fleeing Suspect";

            if (TargetVehicle != null && TargetVehicle.Exists())
                Function.Call(Hash.SET_VEHICLE_HANDBRAKE, TargetVehicle.Handle, false);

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

            // Immediately redirect any active patrol backup to CHASE the fleeing suspect!
            PartnerAndBackup.RedirectBackupToPursuit(TargetDriver);
        }

        public static void EscalateToGunfight()
        {
            if (TargetDriver == null || !TargetDriver.Exists()) return;
            State = StopState.Pursuit;
            PoliceData.PlayDispatchTone();
            PoliceData.Notify("~r~[SHOTS FIRED]~w~ Suspect drew a weapon!");

            if (TargetVehicle != null && TargetVehicle.Exists())
                Function.Call(Hash.SET_VEHICLE_HANDBRAKE, TargetVehicle.Handle, false);

            TargetDriver.BlockPermanentEvents = false;
            TargetDriver.Task.LeaveVehicle(LeaveVehicleFlags.LeaveDoorOpen);
            TargetDriver.Weapons.Give(TargetDriverRec != null && TargetDriverRec.HiddenWeapon != WeaponHash.Unarmed ? TargetDriverRec.HiddenWeapon : WeaponHash.Pistol, 120, true, true);
            Function.Call(Hash.TASK_COMBAT_PED, TargetDriver.Handle, Game.Player.Character.Handle, 0, 16);
            PartnerAndBackup.RedirectBackupToPursuit(TargetDriver);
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
                    Function.Call(Hash.TASK_HANDS_UP, p.Handle, 30000, Game.Player.Character.Handle, -1, false);
            }
            PoliceData.Subtitle(felonyMode ? "Felony Stop! Occupants ordered out with hands up." : "Driver asked to step out.");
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

            Function.Call(Hash.REQUEST_ANIM_DICT, "mp_common");
            int waitStart = Game.GameTime;
            while (!Function.Call<bool>(Hash.HAS_ANIM_DICT_LOADED, "mp_common") && Game.GameTime - waitStart < 300)
                Script.Wait(15);

            if (Function.Call<bool>(Hash.HAS_ANIM_DICT_LOADED, "mp_common"))
            {
                if (TargetDriver != null && TargetDriver.Exists() && !TargetDriver.IsDead)
                {
                    Function.Call(Hash.TASK_PLAY_ANIM, TargetDriver.Handle, "mp_common", "givetake1_a",
                        8.0f, -8.0f, 1500, 48, 0f, false, false, false);
                }
                if (!Game.Player.Character.IsInVehicle())
                {
                    Function.Call(Hash.TASK_PLAY_ANIM, Game.Player.Character.Handle, "mp_common", "givetake1_b",
                        8.0f, -8.0f, 1500, 48, 0f, false, false, false);
                }
            }

            UiRenderer.ShowDocuments(TargetDriverRec, TargetVehicleRec, 11000);
            SuspectAndEvidence.PlayRadioAnim();

            string ownerMsg = TargetDriverRec.FullName == TargetVehicleRec.OwnerName
                ? "It's registered to me."
                : "It's my buddy's car (" + TargetVehicleRec.OwnerName + "). He lent it to me.";
            string licMsg = TargetDriverRec.License == LicenseStatus.Valid
                ? "Here's my license & registration."
                : "Here's my ID... wait, suspended?! Nobody told me!";

            PoliceData.Subtitle("~y~" + TargetDriverRec.FullName + ":~w~ \"" + licMsg + " " + ownerMsg + "\"", 5000);
        }

        public static void DismissTrafficStop()
        {
            UiRenderer.HideDocuments();

            Vehicle pv = DutyAndTrunk.GetPlayerPatrolVehicle();
            if (pv != null && pv.Exists())
            {
                Function.Call((Hash)HASH_SET_MUTED_SIRENS, pv.Handle, false);
                pv.IsSirenActive = false;
            }

            if (TargetDriver != null && TargetDriver.Exists() && !TargetDriver.IsDead && !SuspectAndEvidence.IsCuffed(TargetDriver))
            {
                TargetDriver.BlockPermanentEvents = false;
                if (TargetVehicle != null && TargetVehicle.Exists() && TargetDriver.IsInVehicle())
                {
                    Function.Call(Hash.SET_VEHICLE_HANDBRAKE, TargetVehicle.Handle, false);
                    Function.Call(Hash.SET_VEHICLE_INDICATOR_LIGHTS, TargetVehicle.Handle, 0, false);
                    Function.Call(Hash.SET_VEHICLE_INDICATOR_LIGHTS, TargetVehicle.Handle, 1, false);
                    Function.Call(Hash.TASK_VEHICLE_DRIVE_WANDER, TargetDriver.Handle, TargetVehicle.Handle, 18f, 786603);
                }
                else
                {
                    TargetDriver.Task.Wander();
                }
                TargetDriver.MarkAsNoLongerNeeded();
            }
            if (TargetVehicle != null && TargetVehicle.Exists()) TargetVehicle.MarkAsNoLongerNeeded();
            EndTrafficStop(false);
            PoliceData.Notify("~g~Traffic Stop Cleared:~w~ Driver released.");
        }

        public static void EndTrafficStop(bool keepEntities)
        {
            UiRenderer.HideDocuments();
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
            NativeMenu menu = new NativeMenu("Traffic Stop", "Curbside Stop & ALPR");
            pool.Add(menu);

            NativeCheckboxItem alprToggle = new NativeCheckboxItem("Passive ALPR Scanner", "Live radar strip & plate alerts.", AlprEnabled);
            alprToggle.CheckboxChanged += (s, e) => AlprEnabled = alprToggle.Checked;
            menu.Add(alprToggle);

            NativeItem startStop = new NativeItem("Start / Clear Traffic Stop", "Or hold Lights button behind car.");
            startStop.Activated += (s, e) => TryToggleTrafficStop();
            menu.Add(startStop);

            NativeItem askId = new NativeItem("Ask for Documents (Photo ID)", "Shows Driver License, Reg & Insurance.");
            askId.Activated += (s, e) => { menu.Visible = false; AskForIDAndExplain(); };
            menu.Add(askId);

            NativeItem felonyOut = new NativeItem("Felony Stop: Order Out", "Everyone exits with hands up.");
            felonyOut.Activated += (s, e) => OrderOccupantsOut(true);
            menu.Add(felonyOut);

            NativeItem normalOut = new NativeItem("Ask Driver to Step Out", "Calmly exit vehicle.");
            normalOut.Activated += (s, e) => OrderOccupantsOut(false);
            menu.Add(normalOut);

            NativeItem searchCar = new NativeItem("Search Stopped Vehicle", "Inspect seats & trunk.");
            searchCar.Activated += (s, e) => SuspectAndEvidence.SearchVehicle(TargetVehicle);
            menu.Add(searchCar);

            NativeItem handPartner = new NativeItem("Partner: Handle Driver", "Deputy Van walks up & checks docs.");
            handPartner.Activated += (s, e) => PartnerAndBackup.PartnerHandleStop();
            menu.Add(handPartner);

            NativeItem warnGo = new NativeItem("Verbal Warning & Release", "Log warning & dismiss driver.");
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

            NativeItem openReport = new NativeItem("Open Vulcan MDT Report", "Write citation or arrest report.");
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
