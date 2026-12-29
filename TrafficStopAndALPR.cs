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

        public static int SirenStage = 0;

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

        private static Vector3 _pulloverSpot = Vector3.Zero;
        private static int _pulloverStartMs = 0;
        private static bool _brakingStarted = false;

        private static Vehicle _chirpCruiser = null;
        private static int _muteSirenAtMs = 0;

        public static void SetSirenStage(int stage)
        {
            SirenStage = ((stage % 3) + 3) % 3;
            Vehicle pv = DutyAndTrunk.GetPlayerPatrolVehicle();
            if (pv == null || !pv.Exists()) return;

            _muteSirenAtMs = 0;
            if (SirenStage == 0)
            {
                pv.IsSirenActive = false;
                Function.Call((Hash)HASH_SET_MUTED_SIRENS, pv.Handle, false);
                PoliceData.Notify("~w~[Lights/Siren]~w~ OFF");
            }
            else if (SirenStage == 1)
            {
                pv.IsSirenActive = true;
                Function.Call((Hash)HASH_SET_MUTED_SIRENS, pv.Handle, true);
                PoliceData.Notify("~b~[Lights/Siren]~w~ LIGHTS ONLY (Silent)");
            }
            else
            {
                pv.IsSirenActive = true;
                Function.Call((Hash)HASH_SET_MUTED_SIRENS, pv.Handle, false);
                PoliceData.Notify("~r~[Lights/Siren]~w~ LIGHTS + SIREN (Code 3)");
            }
            PoliceData.PlayRadioBeep();
        }

        public static void CycleSirenStage()
        {
            SetSirenStage(SirenStage + 1);
        }

        public static void TriggerTrafficStopSirenChirp(Vehicle cruiser)
        {
            if (cruiser == null || !cruiser.Exists()) return;
            cruiser.IsSirenActive = true;
            Function.Call((Hash)HASH_SET_MUTED_SIRENS, cruiser.Handle, false);
            Function.Call((Hash)HASH_BLIP_SIREN, cruiser.Handle);
            _chirpCruiser = cruiser;
            _muteSirenAtMs = Game.GameTime + 900;
            SirenStage = 1;
        }

        public static void RunBreathalyzerOn(Ped target, PedRecord rec)
        {
            if (target == null || !target.Exists() || rec == null) { PoliceData.Notify("~y~No subject nearby."); return; }
            PoliceData.LastInspectedPed = rec; rec.BreathTested = true;

            Function.Call(Hash.REQUEST_ANIM_DICT, "mp_common");
            int wait = Game.GameTime;
            while (!Function.Call<bool>(Hash.HAS_ANIM_DICT_LOADED, "mp_common") && Game.GameTime - wait < 300) Script.Wait(15);
            if (Function.Call<bool>(Hash.HAS_ANIM_DICT_LOADED, "mp_common"))
            {
                if (!Game.Player.Character.IsInVehicle())
                {
                    Function.Call(Hash.TASK_TURN_PED_TO_FACE_ENTITY, Game.Player.Character.Handle, target.Handle, 600);
                    Function.Call(Hash.TASK_PLAY_ANIM, Game.Player.Character.Handle, "mp_common", "givetake1_b", 6.0f, -6.0f, 2600, 48, 0f, false, false, false);
                }
                if (!target.IsDead && !SuspectAndEvidence.IsCuffed(target))
                    Function.Call(Hash.TASK_PLAY_ANIM, target.Handle, "mp_common", "givetake1_a", 6.0f, -6.0f, 2600, 48, 0f, false, false, false);
            }

            string bacStr = string.Format("{0:0.00}%", rec.BacLevel);
            int level = rec.BacLevel >= 0.08 ? 2 : (rec.BacLevel >= 0.02 ? 1 : 0);
            string sub = rec.BacLevel >= 0.08 ? "OVER LEGAL LIMIT (DUI!)" : (rec.BacLevel >= 0.02 ? "LOW ALCOHOL DETECTED" : "PASS — SOBER");
            PoliceData.PlayRadioBeep();
            UiRenderer.ShowLabDevice("BREATHALYZER (PAS)", rec.FullName, bacStr, sub, level, 2600, 6500);
            PoliceData.Subtitle("~b~Officer:~w~ Take a deep breath and blow steadily...", 2600);
        }

        public static void RunOralSwabOn(Ped target, PedRecord rec)
        {
            if (target == null || !target.Exists() || rec == null) { PoliceData.Notify("~y~No subject nearby."); return; }
            PoliceData.LastInspectedPed = rec; rec.SwabTested = true;

            Function.Call(Hash.REQUEST_ANIM_DICT, "mp_common");
            int wait = Game.GameTime;
            while (!Function.Call<bool>(Hash.HAS_ANIM_DICT_LOADED, "mp_common") && Game.GameTime - wait < 300) Script.Wait(15);
            if (Function.Call<bool>(Hash.HAS_ANIM_DICT_LOADED, "mp_common"))
            {
                if (!Game.Player.Character.IsInVehicle())
                    Function.Call(Hash.TASK_PLAY_ANIM, Game.Player.Character.Handle, "mp_common", "givetake1_b", 6.0f, -6.0f, 2600, 48, 0f, false, false, false);
                if (!target.IsDead && !SuspectAndEvidence.IsCuffed(target))
                    Function.Call(Hash.TASK_PLAY_ANIM, target.Handle, "mp_common", "givetake1_a", 6.0f, -6.0f, 2600, 48, 0f, false, false, false);
            }

            bool pos = rec.OralSwabResult != "Negative";
            PoliceData.PlayRadioBeep();
            UiRenderer.ShowLabDevice("ORAL SWAB TEST", rec.FullName, pos ? rec.OralSwabResult.ToUpper() : "NEGATIVE",
                pos ? "CONTROLLED SUBSTANCE POSITIVE" : "ALL PANELS CLEAR", pos ? 2 : 0, 2800, 6500);
            PoliceData.Subtitle("~b~Officer:~w~ Swab the inside of your cheek...", 2600);
        }

        public static void TickSlow()
        {
            if (!PoliceData.OnDuty) return;
            int now = Game.GameTime;
            Ped player = Game.Player.Character;
            Vehicle playerCruiser = (player.IsInVehicle() && player.CurrentVehicle != null && player.CurrentVehicle.ClassType == VehicleClass.Emergency)
                ? player.CurrentVehicle : null;

            if (_muteSirenAtMs > 0 && now >= _muteSirenAtMs)
            {
                _muteSirenAtMs = 0;
                if (_chirpCruiser != null && _chirpCruiser.Exists() && SirenStage == 1)
                {
                    _chirpCruiser.IsSirenActive = true;
                    Function.Call((Hash)HASH_SET_MUTED_SIRENS, _chirpCruiser.Handle, true);
                }
                _chirpCruiser = null;
            }
            else if (playerCruiser != null && _muteSirenAtMs == 0)
            {
                if (SirenStage == 1 && playerCruiser.IsSirenActive)
                    Function.Call((Hash)HASH_SET_MUTED_SIRENS, playerCruiser.Handle, true);
                else if (SirenStage == 2 && playerCruiser.IsSirenActive)
                    Function.Call((Hash)HASH_SET_MUTED_SIRENS, playerCruiser.Handle, false);
            }

            if (AlprEnabled && State == StopState.None && playerCruiser != null && now - _lastAlprScanTime > 1000)
            {
                _lastAlprScanTime = now;
                ScanAlpr(playerCruiser);
            }

            if (State == StopState.PullingOver)
            {
                if (TargetVehicle == null || !TargetVehicle.Exists() || TargetDriver == null || !TargetDriver.Exists()) { EndTrafficStop(false); return; }
                float dist = TargetVehicle.Position.DistanceTo(_pulloverSpot);
                int elapsed = now - _pulloverStartMs;

                if (!_brakingStarted && (dist < 12f || elapsed > 3200))
                {
                    _brakingStarted = true;
                    Function.Call((Hash)HASH_TEMP_ACTION, TargetDriver.Handle, TargetVehicle.Handle, 27, 3500);
                    Function.Call(Hash.SET_DRIVE_TASK_CRUISE_SPEED, TargetDriver.Handle, 0f);
                }
                else if (_brakingStarted && TargetVehicle.Speed > 2.5f)
                {
                    Function.Call(Hash.SET_VEHICLE_FORWARD_SPEED, TargetVehicle.Handle, Math.Max(0f, TargetVehicle.Speed - 3.5f));
                }

                if ((_brakingStarted && TargetVehicle.Speed < 1.0f) || elapsed > 5500)
                {
                    State = StopState.Stopped;
                    TargetDriver.BlockPermanentEvents = true;
                    Function.Call(Hash.SET_PED_KEEP_TASK, TargetDriver.Handle, true);
                    Function.Call(Hash.SET_VEHICLE_FORWARD_SPEED, TargetVehicle.Handle, 0f);
                    Function.Call(Hash.SET_VEHICLE_HANDBRAKE, TargetVehicle.Handle, true);
                    Function.Call(Hash.SET_VEHICLE_INDICATOR_LIGHTS, TargetVehicle.Handle, 0, true);
                    Function.Call(Hash.SET_VEHICLE_INDICATOR_LIGHTS, TargetVehicle.Handle, 1, true);
                    Function.Call(Hash.ROLL_DOWN_WINDOW, TargetVehicle.Handle, 0);
                    PoliceData.Subtitle("Vehicle stopped. Walk to window & tap ~b~Use (E)~w~.", 4500);
                }
            }
            else if (State == StopState.Stopped || State == StopState.FelonyStop)
            {
                if (TargetVehicle == null || !TargetVehicle.Exists() || TargetDriver == null || !TargetDriver.Exists()) { EndTrafficStop(false); return; }
                if (TargetDriver.IsInVehicle(TargetVehicle) && TargetVehicle.Speed > 1.2f)
                {
                    Function.Call(Hash.SET_VEHICLE_FORWARD_SPEED, TargetVehicle.Handle, 0f);
                    Function.Call(Hash.SET_VEHICLE_HANDBRAKE, TargetVehicle.Handle, true);
                }
                if (TargetBlip == null || !TargetBlip.Exists())
                {
                    TargetBlip = TargetVehicle.AddBlip(); TargetBlip.Color = BlipColor.Red; TargetBlip.Scale = 1.0f; TargetBlip.Name = "Stopped Vehicle";
                }
                if (State == StopState.Stopped && !_occupantsAlerted && !player.IsInVehicle() && player.Position.DistanceTo(TargetVehicle.Position) < 4.2f)
                {
                    _occupantsAlerted = true;
                    if (TargetDriverRec != null && TargetDriverRec.WillFleeOrFight)
                    {
                        if (TargetDriverRec.IsArmed && PoliceData.Rng.Next(100) < 45) EscalateToGunfight();
                        else EscalateToPursuit("Suspect fled during traffic stop!");
                    }
                }
            }
            else if (State == StopState.Pursuit)
            {
                if (TargetDriver == null || !TargetDriver.Exists() || TargetDriver.IsDead || SuspectAndEvidence.IsCuffed(TargetDriver))
                {
                    PoliceData.LastPursuitSummary = TargetDriver != null && TargetDriver.Exists() && TargetDriver.IsDead
                        ? "Pursuit Concluded - Suspect Neutralized" : "Pursuit Concluded - Suspect Apprehended";
                    PoliceData.Notify("~g~[DISPATCH]~w~ " + PoliceData.LastPursuitSummary);
                    AiChat.PlayRadioExchange(
                        "pursuit_code4",
                        "Dispatch, Sam forty-four, pursuit is Code Four, suspect in custody.",
                        "Copy Sam forty-four, showing pursuit Code Four.",
                        "Dispatch, SAM-44, pursuit Code 4.",
                        "Copy SAM-44, showing pursuit Code 4.",
                        true);
                    EndTrafficStop(true);
                    return;
                }
                if (TargetBlip != null && TargetBlip.Exists() && now - _lastPursuitBlipUpdate > 450)
                    TargetBlip.Position = TargetDriver.Position;
            }
        }

        private static void ScanAlpr(Vehicle cruiser)
        {
            Vehicle[] nearby = World.GetNearbyVehicles(cruiser.Position + cruiser.ForwardVector * 14f, 18f);
            Vehicle closest = null; float bestDist = 999f;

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
                    rec.AlprFlagged = true; PoliceData.AlprHitsCount++; PoliceData.RecentAlprHits.Insert(0, rec);
                    if (PoliceData.RecentAlprHits.Count > 15) PoliceData.RecentAlprHits.RemoveAt(15);
                    LastAlprPlate = rec.Plate; LastAlprModel = rec.ModelName;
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
                    LastAlprPlate = cre.Plate; LastAlprModel = cre.ModelName;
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
                if (Game.GameTime - _pulloverStartMs < 1500) return;
                DismissTrafficStop();
                return;
            }
            Ped player = Game.Player.Character;
            if (!player.IsInVehicle() || player.CurrentVehicle == null)
            {
                PoliceData.Notify("~y~Get in your cruiser behind a vehicle.");
                return;
            }
            Vehicle cruiser = player.CurrentVehicle;
            Vehicle best = null; float bestDist = 40f;
            foreach (Vehicle v in World.GetNearbyVehicles(cruiser.Position + cruiser.ForwardVector * 16f, 36f))
            {
                if (v == null || !v.Exists() || v == cruiser || v.ClassType == VehicleClass.Emergency) continue;
                Ped drv = v.Driver;
                if (drv == null || !drv.Exists() || drv.IsDead) continue;
                Vector3 toCar = v.Position - cruiser.Position;
                float dist = toCar.Length();
                if (dist < 1f || dist > bestDist) continue;
                if (Vector3.Dot(cruiser.ForwardVector, toCar * (1f / dist)) < 0.30f) continue;
                bestDist = dist; best = v;
            }
            if (best == null) { PoliceData.Notify("~y~No vehicle detected ahead."); return; }
            TriggerTrafficStopSirenChirp(cruiser);
            BeginTrafficStop(best, "Traffic Violation");
        }

        public static void BeginTrafficStop(Vehicle v, string reason)
        {
            TargetVehicle = v; TargetDriver = v.Driver;
            TargetVehicleRec = PoliceData.GetOrCreateVehicleRecord(v, TargetDriver);
            TargetDriverRec = PoliceData.GetOrCreatePedRecord(TargetDriver);
            PoliceData.LastInspectedVehicle = TargetVehicleRec; PoliceData.LastInspectedPed = TargetDriverRec;
            PoliceData.StopsCount++; PoliceData.PlatesRunCount++;

            Function.Call(Hash.SET_ENTITY_AS_MISSION_ENTITY, TargetVehicle.Handle, true, true);
            if (TargetDriver != null && TargetDriver.Exists())
            {
                Function.Call(Hash.SET_ENTITY_AS_MISSION_ENTITY, TargetDriver.Handle, true, true);
                UiRenderer.GetHeadshotTxd(TargetDriver.Handle);
            }

            LastAlprPlate = TargetVehicleRec.Plate; LastAlprModel = TargetVehicleRec.ModelName;
            LastAlprStatus = TargetVehicleRec.IsStolen ? "STOLEN" : (TargetVehicleRec.OwnerLicense != LicenseStatus.Valid ? "SUSP LIC" : "STOPPED");
            LastAlprLevel = TargetVehicleRec.IsStolen ? 2 : (TargetVehicleRec.OwnerLicense != LicenseStatus.Valid ? 1 : 0);

            StopReason = reason; _occupantsAlerted = false; _brakingStarted = false;
            _pulloverStartMs = Game.GameTime; State = StopState.PullingOver;

            if (TargetBlip != null && TargetBlip.Exists()) TargetBlip.Delete();
            TargetBlip = TargetVehicle.AddBlip(); TargetBlip.Color = BlipColor.Red; TargetBlip.Scale = 1.0f; TargetBlip.Name = "Stopped Vehicle";

            if (TargetDriver != null && TargetDriver.Exists())
            {
                Function.Call(Hash.CLEAR_PED_TASKS, TargetDriver.Handle);
                Function.Call(Hash.SET_VEHICLE_HANDBRAKE, TargetVehicle.Handle, false);
                TargetDriver.BlockPermanentEvents = true;
                Function.Call(Hash.SET_PED_KEEP_TASK, TargetDriver.Handle, true);

                Vector3 probe = TargetVehicle.Position + TargetVehicle.ForwardVector * 20f;
                OutputArgument outPos = new OutputArgument(); OutputArgument outHeading = new OutputArgument();
                if (Function.Call<bool>(Hash.GET_CLOSEST_VEHICLE_NODE_WITH_HEADING, probe.X, probe.Y, probe.Z, outPos, outHeading, 1, 3.0f, 0))
                {
                    Vector3 nodePos = outPos.GetResult<Vector3>();
                    float nodeHeading = outHeading.GetResult<float>();
                    double rad = nodeHeading * (Math.PI / 180.0);
                    Vector3 nodeFwd = new Vector3(-(float)Math.Sin(rad), (float)Math.Cos(rad), 0f);
                    if (Vector3.Dot(TargetVehicle.ForwardVector, nodeFwd) < 0f) { nodeHeading = (nodeHeading + 180f) % 360f; rad = nodeHeading * (Math.PI / 180.0); }
                    Vector3 nodeRight = new Vector3((float)Math.Cos(rad), (float)Math.Sin(rad), 0f);
                    _pulloverSpot = nodePos + nodeRight * 2.0f;
                }
                else _pulloverSpot = TargetVehicle.Position + TargetVehicle.ForwardVector * 16f + TargetVehicle.RightVector * 1.8f;

                float slowSpeed = Math.Max(4.5f, Math.Min(9f, TargetVehicle.Speed * 0.50f));
                Function.Call(Hash.TASK_VEHICLE_DRIVE_TO_COORD, TargetDriver.Handle, TargetVehicle.Handle,
                    _pulloverSpot.X, _pulloverSpot.Y, _pulloverSpot.Z, slowSpeed, 0, TargetVehicle.Model.Hash, 786603, 4.0f, 1.0f);
            }
            PoliceData.PlayRadioBeep();
            PoliceData.Notify("~b~[DISPATCH]~w~ Stop on ~r~" + TargetVehicleRec.ModelName + " [" + TargetVehicleRec.Plate + "]");
            AiChat.PlayRadioExchange(
                "tstop_generic",
                "Dispatch, Sam forty-four, initiating a traffic stop, stand by.",
                "Copy Sam forty-four, showing you out on a traffic stop.",
                "Dispatch, SAM-44 initiating a traffic stop.",
                "Copy SAM-44, showing you on a traffic stop.",
                true);
        }

        public static void EscalateToPursuit(string message)
        {
            if (TargetDriver == null || !TargetDriver.Exists()) return;
            State = StopState.Pursuit;
            SetSirenStage(2);
            PoliceData.PlayDispatchTone();
            PoliceData.Notify("~r~[CODE 99 / PURSUIT]~w~ " + message);
            AiChat.PlayRadioExchange(
                "pursuit_99",
                "Dispatch, Sam forty-four, suspect is fleeing, I'm in pursuit!",
                "Copy Sam forty-four, all units be advised, pursuit in progress!",
                "Dispatch, SAM-44 — suspect fleeing, in pursuit!",
                "Copy SAM-44, all units respond to pursuit!",
                true);

            if (TargetBlip != null && TargetBlip.Exists()) TargetBlip.Delete();
            TargetBlip = TargetDriver.AddBlip(); TargetBlip.Color = BlipColor.Red; TargetBlip.Scale = 1.0f; TargetBlip.Name = "Fleeing Suspect";
            if (TargetVehicle != null && TargetVehicle.Exists()) Function.Call(Hash.SET_VEHICLE_HANDBRAKE, TargetVehicle.Handle, false);
            TargetDriver.BlockPermanentEvents = true;
            Function.Call(Hash.SET_PED_KEEP_TASK, TargetDriver.Handle, true);
            if (TargetVehicle != null && TargetVehicle.Exists() && TargetDriver.IsInVehicle())
            {
                Function.Call(Hash.SET_DRIVE_TASK_CRUISE_SPEED, TargetDriver.Handle, 42f);
                Function.Call(Hash.TASK_VEHICLE_DRIVE_WANDER, TargetDriver.Handle, TargetVehicle.Handle, 45f, 786468);
            }
            else TargetDriver.Task.FleeFrom(Game.Player.Character);
            PartnerAndBackup.RedirectBackupToPursuit(TargetDriver);
        }

        public static void EscalateToGunfight()
        {
            if (TargetDriver == null || !TargetDriver.Exists()) return;
            State = StopState.Pursuit;
            SetSirenStage(1);
            PoliceData.PlayDispatchTone();
            PoliceData.Notify("~r~[SHOTS FIRED]~w~ Suspect drew a weapon!");
            AiChat.PlayRadioExchange(
                "shots_fired",
                "Dispatch, Sam forty-four, shots fired! Suspect has a weapon!",
                "Copy Sam forty-four, all units respond Code Three, shots fired!",
                "Dispatch, SAM-44, SHOTS FIRED!",
                "Copy SAM-44, all units respond Code 3!",
                true);
            if (TargetVehicle != null && TargetVehicle.Exists()) Function.Call(Hash.SET_VEHICLE_HANDBRAKE, TargetVehicle.Handle, false);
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
            foreach (Ped p in TargetVehicle.Occupants)
            {
                if (p == null || !p.Exists()) continue;
                p.BlockPermanentEvents = true;
                Function.Call(Hash.SET_PED_KEEP_TASK, p.Handle, true);
                p.Task.LeaveVehicle(LeaveVehicleFlags.LeaveDoorOpen);
                if (felonyMode) Function.Call(Hash.TASK_HANDS_UP, p.Handle, 30000, Game.Player.Character.Handle, -1, false);
            }
            PoliceData.Subtitle(felonyMode ? "Felony Stop! Occupants ordered out." : "Driver asked to step out.");
        }

        public static void AskForIDAndExplain()
        {
            if (TargetDriverRec == null || TargetVehicleRec == null) { PoliceData.Notify("~y~No active traffic stop driver."); return; }
            PoliceData.LastInspectedPed = TargetDriverRec; PoliceData.LastInspectedVehicle = TargetVehicleRec;
            Function.Call(Hash.REQUEST_ANIM_DICT, "mp_common");
            int waitStart = Game.GameTime;
            while (!Function.Call<bool>(Hash.HAS_ANIM_DICT_LOADED, "mp_common") && Game.GameTime - waitStart < 300) Script.Wait(15);
            if (Function.Call<bool>(Hash.HAS_ANIM_DICT_LOADED, "mp_common"))
            {
                if (TargetDriver != null && TargetDriver.Exists() && !TargetDriver.IsDead)
                    Function.Call(Hash.TASK_PLAY_ANIM, TargetDriver.Handle, "mp_common", "givetake1_a", 8.0f, -8.0f, 1500, 48, 0f, false, false, false);
                if (!Game.Player.Character.IsInVehicle())
                    Function.Call(Hash.TASK_PLAY_ANIM, Game.Player.Character.Handle, "mp_common", "givetake1_b", 8.0f, -8.0f, 1500, 48, 0f, false, false, false);
            }
            UiRenderer.ShowDocuments(TargetDriverRec, TargetVehicleRec, 11000);
            SuspectAndEvidence.PlayRadioAnim();
            string ownerMsg = TargetDriverRec.FullName == TargetVehicleRec.OwnerName ? "It's registered to me." : "It's my buddy's car (" + TargetVehicleRec.OwnerName + ").";
            string licMsg = TargetDriverRec.License == LicenseStatus.Valid ? "Here's my license & registration." : "Wait, suspended?!";
            PoliceData.Subtitle("~y~" + TargetDriverRec.FullName + ":~w~ \"" + licMsg + " " + ownerMsg + "\"", 5000);
        }

        public static void DismissTrafficStop()
        {
            UiRenderer.HideDocuments();
            SetSirenStage(0);
            if (TargetDriver != null && TargetDriver.Exists() && !TargetDriver.IsDead && !SuspectAndEvidence.IsCuffed(TargetDriver))
            {
                TargetDriver.BlockPermanentEvents = false;
                Function.Call(Hash.SET_PED_KEEP_TASK, TargetDriver.Handle, false);
                if (TargetVehicle != null && TargetVehicle.Exists() && TargetDriver.IsInVehicle())
                {
                    Function.Call(Hash.SET_VEHICLE_HANDBRAKE, TargetVehicle.Handle, false);
                    Function.Call(Hash.SET_VEHICLE_INDICATOR_LIGHTS, TargetVehicle.Handle, 0, false);
                    Function.Call(Hash.SET_VEHICLE_INDICATOR_LIGHTS, TargetVehicle.Handle, 1, false);
                    Function.Call(Hash.TASK_VEHICLE_DRIVE_WANDER, TargetDriver.Handle, TargetVehicle.Handle, 18f, 786603);
                }
                else TargetDriver.Task.Wander();
                TargetDriver.MarkAsNoLongerNeeded();
            }
            if (TargetVehicle != null && TargetVehicle.Exists()) TargetVehicle.MarkAsNoLongerNeeded();
            EndTrafficStop(false);
            PoliceData.Notify("~g~Traffic Stop Cleared:~w~ Driver released.");
            AiChat.PlayRadioExchange(
                "tstop_clear",
                "Dispatch, Sam forty-four, traffic stop is Code Four, back available.",
                "Copy Sam forty-four, showing you Code Four.",
                "Dispatch, SAM-44, traffic stop Code 4.",
                "Copy SAM-44, showing you Code 4.",
                true);
        }

        public static void EndTrafficStop(bool keepEntities)
        {
            UiRenderer.HideDocuments();
            _muteSirenAtMs = 0;
            if (TargetBlip != null && TargetBlip.Exists()) TargetBlip.Delete();
            TargetBlip = null;
            if (!keepEntities) { TargetVehicle = null; TargetDriver = null; TargetVehicleRec = null; TargetDriverRec = null; }
            State = StopState.None;
        }

        public static NativeMenu BuildMenu(ObjectPool pool)
        {
            NativeMenu menu = new NativeMenu("Traffic Stop", "Curbside Stop & Lights");
            pool.Add(menu);

            NativeListItem<string> sirenMode = new NativeListItem<string>("Lights / Siren (or F10)", "Switch OFF, Lights Only, or Full Siren.",
                new string[] { "OFF", "LIGHTS ONLY (Silent)", "LIGHTS + SIREN" });
            sirenMode.Activated += (s, e) => SetSirenStage(sirenMode.SelectedIndex);
            menu.Add(sirenMode);

            NativeCheckboxItem alprToggle = new NativeCheckboxItem("Passive ALPR Scanner", "Live radar strip & alerts.", AlprEnabled);
            alprToggle.CheckboxChanged += (s, e) => AlprEnabled = alprToggle.Checked;
            menu.Add(alprToggle);

            NativeItem startStop = new NativeItem("Start / Clear Stop", "Or hold Lights behind car.");
            startStop.Activated += (s, e) => TryToggleTrafficStop();
            menu.Add(startStop);

            NativeItem askId = new NativeItem("Ask for Documents (ID)", "Shows License, Reg & Insurance.");
            askId.Activated += (s, e) => { menu.Visible = false; AskForIDAndExplain(); };
            menu.Add(askId);

            NativeItem breathItem = new NativeItem("DUI Breathalyzer", "Animated digital BAC% test.");
            breathItem.Activated += (s, e) => { menu.Visible = false; RunBreathalyzerOn(TargetDriver, TargetDriverRec); };
            menu.Add(breathItem);

            NativeItem swabItem = new NativeItem("Narcotics Oral Swab", "Checks Fentanyl/Meth/Cocaine/THC.");
            swabItem.Activated += (s, e) => { menu.Visible = false; RunOralSwabOn(TargetDriver, TargetDriverRec); };
            menu.Add(swabItem);

            NativeItem felonyOut = new NativeItem("Felony Stop: Order Out", "Everyone exits with hands up.");
            felonyOut.Activated += (s, e) => OrderOccupantsOut(true);
            menu.Add(felonyOut);

            NativeItem normalOut = new NativeItem("Driver Step Out", "Calmly exit vehicle.");
            normalOut.Activated += (s, e) => OrderOccupantsOut(false);
            menu.Add(normalOut);

            NativeItem searchCar = new NativeItem("Search Vehicle", "Inspect seats & trunk.");
            searchCar.Activated += (s, e) => SuspectAndEvidence.SearchVehicle(TargetVehicle);
            menu.Add(searchCar);

            NativeItem handPartner = new NativeItem("Partner: Handle Driver", "Officer walks up & checks docs.");
            handPartner.Activated += (s, e) => PartnerAndBackup.PartnerHandleStop();
            menu.Add(handPartner);

            NativeItem warnGo = new NativeItem("Verbal Warning & Clear", "Log warning & release.");
            warnGo.Activated += (s, e) =>
            {
                if (TargetDriverRec != null)
                {
                    PoliceData.FileReport(new CaseReport
                    {
                        OfficerName = PoliceData.OfficerName, SubjectName = TargetDriverRec.FullName, SubjectDOB = TargetDriverRec.DOB,
                        Location = PoliceData.GetStreetName(Game.Player.Character.Position), Outcome = ReportOutcome.Warning,
                        Narrative = "Traffic stop for " + StopReason + ". Issued verbal warning and released driver."
                    });
                }
                DismissTrafficStop();
            };
            menu.Add(warnGo);

            NativeItem openReport = new NativeItem("Open Vulcan MDT Report", "Write citation or arrest report.");
            openReport.Activated += (s, e) => { menu.Visible = false; VulcanMDT.OpenNewReport(menu); };
            menu.Add(openReport);

            return menu;
        }
    }
}
