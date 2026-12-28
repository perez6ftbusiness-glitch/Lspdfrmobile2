using System;
using System.Collections.Generic;
using GTA;
using GTA.Math;
using GTA.Native;
using LemonUI;
using LemonUI.Menus;

namespace BlueLineLSPDFR
{
    public enum ServiceRole
    {
        LocalPatrol,
        SheriffBackup,
        StatePatrol,
        SwatTeam,
        K9Unit,
        AirSupport,
        Transport,
        EMS,
        FireDept,
        Coroner,
        TowTruck
    }

    public enum UnitState { EnRoute, Chasing, OnScene, Working, Dismissing, DrivingAway }

    public class DispatchedUnit
    {
        public ServiceRole Role;
        public UnitState State;
        public Vehicle Veh;
        public Ped CrewPed;
        public List<Ped> ExtraCrew = new List<Ped>();
        public Entity TargetEntity;
        public Vector3 Destination;
        public Vector3 NavWaypoint;
        public Blip UnitBlip;
        public int SpawnTime;
        public int ArrivedTime;
        public int WorkDoneAtMs;
        public int DismissTime;
        public int LastNavUpdateMs;
        public bool Arrived;
        public bool ApproachSlowed;
    }

    public static class PartnerAndBackup
    {
        private const ulong HASH_TASK_VEHICLE_CHASE = 0x3C08A8E30363B353;
        private const ulong HASH_SET_CHASE_DIST = 0x639B642FACBE4EDD;
        private const ulong HASH_SET_MUTED_SIRENS = 0xD8050E0EB60CF274;
        private const ulong HASH_TASK_HELI_CHASE = 0xAC83B1DB38D0ADA0;
        private const ulong HASH_SET_SEARCHLIGHT = 0x14E85C5EE7A4D542;
        private const ulong HASH_GET_CLOSEST_VEHICLE_NODE_WITH_HEADING = 0xFF071FB798B803B0;

        // Runs red lights, smoothly swerves/changes lanes around cars & objects without brake-checking every node
        private const int DRIVE_STYLE_CODE3 = 786492;
        private const int DRIVE_STYLE_NORMAL = 786603;

        public static Ped PartnerPed = null;
        public static Blip PartnerBlip = null;
        public static bool PartnerWaiting = false;
        private static int _lastPartnerTick = 0;

        public static readonly List<DispatchedUnit> ActiveUnits = new List<DispatchedUnit>();

        private static bool IsGroundPolice(ServiceRole role)
        {
            return role == ServiceRole.LocalPatrol || role == ServiceRole.SheriffBackup ||
                   role == ServiceRole.StatePatrol || role == ServiceRole.SwatTeam ||
                   role == ServiceRole.K9Unit;
        }

        private static bool LoadAnimDict(string dict, int maxWaitMs = 350)
        {
            Function.Call(Hash.REQUEST_ANIM_DICT, dict);
            int start = Game.GameTime;
            while (!Function.Call<bool>(Hash.HAS_ANIM_DICT_LOADED, dict))
            {
                if (Game.GameTime - start > maxWaitMs) return false;
                Script.Wait(15);
            }
            return true;
        }

        private static Vector3 SnapToStreet(Vector3 pos)
        {
            Vector3 road = World.GetNextPositionOnStreet(pos);
            return road != Vector3.Zero ? road : pos;
        }

        private static void GetRoadSpawnAndHeading(Vector3 probe, Vector3 faceTarget, out Vector3 spawnPos, out float spawnHeading)
        {
            OutputArgument outPos = new OutputArgument();
            OutputArgument outHeading = new OutputArgument();
            bool ok = Function.Call<bool>((Hash)HASH_GET_CLOSEST_VEHICLE_NODE_WITH_HEADING,
                probe.X, probe.Y, probe.Z, outPos, outHeading, 1, 3.0f, 0);

            if (ok)
            {
                spawnPos = outPos.GetResult<Vector3>();
                float roadHeading = outHeading.GetResult<float>();

                double rad = roadHeading * (Math.PI / 180.0);
                Vector3 fwd = new Vector3(-(float)Math.Sin(rad), (float)Math.Cos(rad), 0f);
                Vector3 toTarget = faceTarget - spawnPos;
                toTarget.Z = 0f;

                spawnHeading = Vector3.Dot(fwd, toTarget) < 0f
                    ? (roadHeading + 180f) % 360f
                    : roadHeading;
                return;
            }

            spawnPos = SnapToStreet(probe);
            spawnHeading = Game.Player.Character.Heading;
        }

        private static void IssueEnRouteDriveTask(DispatchedUnit u, float speed)
        {
            float dist = u.Veh.Position.DistanceTo(u.Destination);
            Vector3 target = u.Destination;
            if (dist > 220f)
            {
                Vector3 dir = u.Destination - u.Veh.Position;
                dir.Z = 0f;
                if (dir.Length() > 0.01f) dir.Normalize();
                Vector3 step = SnapToStreet(u.Veh.Position + dir * 180f);
                if (step.DistanceTo(u.Veh.Position) >= 90f) target = step;
            }

            u.NavWaypoint = target;
            u.LastNavUpdateMs = Game.GameTime;

            Function.Call(Hash.TASK_VEHICLE_DRIVE_TO_COORD, u.CrewPed.Handle, u.Veh.Handle,
                target.X, target.Y, target.Z, speed, 0, u.Veh.Model.Hash, DRIVE_STYLE_CODE3, 8.0f, -1.0f);
            Function.Call(Hash.SET_PED_KEEP_TASK, u.CrewPed.Handle, true);
        }

        public static void SpawnPartner()
        {
            DismissPartner();
            Ped player = Game.Player.Character;
            Vector3 spawnPos = player.Position - player.RightVector * 2.2f;
            PartnerPed = AppearanceAndFleet.SpawnOfficerByModel(PedHash.Cop01SMY, spawnPos, player.Heading, WeaponHash.CarbineRifle);
            if (PartnerPed == null || !PartnerPed.Exists()) return;

            PartnerPed.IsPersistent = true;
            Function.Call(Hash.SET_ENTITY_AS_MISSION_ENTITY, PartnerPed.Handle, true, true);
            PartnerBlip = PartnerPed.AddBlip();
            PartnerBlip.Color = BlipColor.Blue;
            PartnerBlip.Scale = 0.7f;
            PartnerBlip.Name = "Partner: LSPD Officer";

            PartnerWaiting = false;
            PoliceData.Notify("~b~[Partner]~w~ LSPD Partner is 10-41 with you.");
        }

        public static void DismissPartner()
        {
            if (PartnerBlip != null && PartnerBlip.Exists()) PartnerBlip.Delete();
            PartnerBlip = null;
            if (PartnerPed != null && PartnerPed.Exists()) PartnerPed.Delete();
            PartnerPed = null;
        }

        public static void PartnerHandleStop()
        {
            if (PartnerPed == null || !PartnerPed.Exists()) { PoliceData.Notify("~y~Spawn your partner first."); return; }
            if (TrafficStopAndALPR.TargetVehicle == null || !TrafficStopAndALPR.TargetVehicle.Exists()) { PoliceData.Notify("~y~No active traffic stop."); return; }
            PartnerWaiting = false;
            Vector3 windowPos = TrafficStopAndALPR.TargetVehicle.Position + TrafficStopAndALPR.TargetVehicle.RightVector * 1.9f;
            if (PartnerPed.IsInVehicle()) PartnerPed.Task.LeaveVehicle(LeaveVehicleFlags.LeaveDoorOpen);
            Function.Call(Hash.TASK_GO_TO_COORD_ANY_MEANS, PartnerPed.Handle, windowPos.X, windowPos.Y, windowPos.Z, 2.0f, 0, false, DRIVE_STYLE_NORMAL, 0f);
            TrafficStopAndALPR.AskForIDAndExplain();
            PoliceData.Notify("~b~[Partner]~w~ \"I've got the passenger side.\"");
        }

        public static void PartnerSearchSuspect(Ped target)
        {
            if (PartnerPed == null || !PartnerPed.Exists() || target == null || !target.Exists()) return;
            if (PartnerPed.IsInVehicle()) PartnerPed.Task.LeaveVehicle(LeaveVehicleFlags.LeaveDoorOpen);
            Function.Call(Hash.TASK_GO_TO_COORD_ANY_MEANS, PartnerPed.Handle, target.Position.X, target.Position.Y, target.Position.Z, 2.2f, 0, false, DRIVE_STYLE_NORMAL, 0f);
            SuspectAndEvidence.SearchPed(target);
            PoliceData.Notify("~b~[Partner]~w~ \"Checked pockets and logged contraband.\"");
        }

        public static void PartnerWriteReport()
        {
            if (PartnerPed == null || !PartnerPed.Exists()) { PoliceData.Notify("~y~Spawn your partner first."); return; }
            PedRecord rec = PoliceData.LastInspectedPed;
            if (rec == null) { PoliceData.Notify("~y~No suspect inspected yet."); return; }

            List<ChargeDef> charges = new List<ChargeDef>();
            if (rec.License != LicenseStatus.Valid) charges.Add(PoliceData.PenalCode[3]);
            if (rec.IsArmed && rec.WeaponPermit == "None") charges.Add(PoliceData.PenalCode[12]);
            foreach (EvidenceItem item in rec.FoundItems)
            {
                if (item.IsNarcotic && item.ActualSubstance != NarcoticType.Prescription)
                {
                    charges.Add(rec.IsArmed ? PoliceData.PenalCode[14] : PoliceData.PenalCode[13]);
                    break;
                }
            }
            if (charges.Count == 0) charges.Add(PoliceData.PenalCode[15]);

            PoliceData.FileReport(new CaseReport
            {
                OfficerName = "LSPD Partner",
                SubjectName = rec.FullName,
                SubjectDOB = rec.DOB,
                Location = PoliceData.GetStreetName(Game.Player.Character.Position),
                Outcome = ReportOutcome.Arrest,
                Charges = charges,
                TaggedEvidence = new List<EvidenceItem>(rec.FoundItems),
                Narrative = string.Format("UNIT REPORT BY LSPD PARTNER: Assisted {0} at {1}. Subject {2} ({3}).",
                    PoliceData.OfficerName, PoliceData.GetStreetName(Game.Player.Character.Position), rec.FullName, rec.DOB)
            });
            PoliceData.Notify("~g~[Partner]~w~ \"Report filed in Vulcan MDT for " + rec.FullName + ".\"");
        }

        public static void RedirectBackupToPursuit(Ped fleeingSuspect)
        {
            if (fleeingSuspect == null || !fleeingSuspect.Exists()) return;
            int chaseSlot = 0;
            foreach (DispatchedUnit u in ActiveUnits)
            {
                if (u.State == UnitState.Dismissing || u.State == UnitState.DrivingAway) continue;
                if (u.Veh == null || !u.Veh.Exists() || u.CrewPed == null || !u.CrewPed.Exists()) continue;

                if (u.Role == ServiceRole.AirSupport)
                {
                    u.TargetEntity = fleeingSuspect;
                    Function.Call((Hash)HASH_SET_SEARCHLIGHT, u.Veh.Handle, true, true);
                    Function.Call((Hash)HASH_TASK_HELI_CHASE, u.CrewPed.Handle, fleeingSuspect.Handle, -24f, -18f, 32f);
                    continue;
                }

                if (!IsGroundPolice(u.Role)) continue;

                u.TargetEntity = fleeingSuspect;
                u.State = UnitState.Chasing;
                Function.Call(Hash.SET_VEHICLE_HANDBRAKE, u.Veh.Handle, false);
                Function.Call((Hash)HASH_SET_MUTED_SIRENS, u.Veh.Handle, false);
                u.Veh.IsSirenActive = true;

                if (!u.CrewPed.IsInVehicle(u.Veh))
                {
                    Function.Call(Hash.TASK_ENTER_VEHICLE, u.CrewPed.Handle, u.Veh.Handle, 6000, -1, 2.5f, 1, 0);
                }
                else
                {
                    IssueChaseTask(u, fleeingSuspect, chaseSlot++);
                }
            }
        }

        private static void IssueChaseTask(DispatchedUnit u, Ped suspect, int slot)
        {
            if (u.CrewPed == null || !u.CrewPed.Exists() || suspect == null || !suspect.Exists()) return;
            Entity chaseEnt = (suspect.IsInVehicle() && suspect.CurrentVehicle != null && suspect.CurrentVehicle.Exists())
                ? (Entity)suspect.CurrentVehicle
                : (Entity)suspect;

            Function.Call(Hash.CLEAR_PED_TASKS, u.CrewPed.Handle);
            Function.Call(Hash.SET_BLOCKING_OF_NON_TEMPORARY_EVENTS, u.CrewPed.Handle, true);
            Function.Call((Hash)HASH_TASK_VEHICLE_CHASE, u.CrewPed.Handle, chaseEnt.Handle);
            Function.Call((Hash)HASH_SET_CHASE_DIST, u.CrewPed.Handle, 14f + (slot * 10f));
            Function.Call(Hash.SET_DRIVE_TASK_CRUISE_SPEED, u.CrewPed.Handle, 34f);
            Function.Call(Hash.SET_DRIVER_ABILITY, u.CrewPed.Handle, 1.0f);
            Function.Call(Hash.SET_DRIVER_AGGRESSIVENESS, u.CrewPed.Handle, 0.65f);
            Function.Call(Hash.SET_PED_KEEP_TASK, u.CrewPed.Handle, true);
        }

        public static void DispatchCode3AllUnits()
        {
            DispatchService(ServiceRole.LocalPatrol, 3);
            DispatchService(ServiceRole.SheriffBackup, 3);
            DispatchService(ServiceRole.AirSupport, 3);
            PoliceData.Notify("~r~[CODE 3 ALL UNITS]~w~ LSPD, Sheriff & Air-1 responding!");
        }

        public static void DispatchService(ServiceRole role, int codeLevel = 3)
        {
            Ped player = Game.Player.Character;
            Vector3 playerPos = player.Position;
            bool pursuitActive = TrafficStopAndALPR.State == StopState.Pursuit
                && TrafficStopAndALPR.TargetDriver != null && TrafficStopAndALPR.TargetDriver.Exists();
            bool calloutActive = Callouts.ActiveType != CalloutType.None;

            // Destination: 1) Fleeing suspect, 2) Crime Scene of Callout, 3) Current player location
            Vector3 scenePos = pursuitActive ? TrafficStopAndALPR.TargetDriver.Position
                : (calloutActive ? Callouts.CallLocation : playerPos);

            // --- AIR SUPPORT ---
            if (role == ServiceRole.AirSupport)
            {
                foreach (DispatchedUnit ex in ActiveUnits)
                {
                    if (ex.Role == ServiceRole.AirSupport && ex.State != UnitState.Dismissing && ex.State != UnitState.DrivingAway)
                    {
                        PoliceData.Notify("~y~Air Support (Air-1) is already on scene.");
                        return;
                    }
                }
                Vector3 heliSpawn = scenePos + player.ForwardVector * 70f - player.RightVector * 30f + Vector3.WorldUp * 40f;
                Vehicle heli = AppearanceAndFleet.SpawnVehicleByName("polmav", heliSpawn, player.Heading);
                if (heli == null || !heli.Exists()) return;

                heli.IsPersistent = true;
                Function.Call(Hash.SET_ENTITY_AS_MISSION_ENTITY, heli.Handle, true, true);
                Function.Call(Hash.SET_HELI_BLADES_FULL_SPEED, heli.Handle);
                Function.Call((Hash)HASH_SET_SEARCHLIGHT, heli.Handle, true, true);

                Ped pilot = AppearanceAndFleet.SpawnOfficerByModel(PedHash.Cop01SMY, heliSpawn + Vector3.WorldUp * 2f, player.Heading);
                if (pilot == null || !pilot.Exists()) { heli.Delete(); return; }
                pilot.IsPersistent = true;
                pilot.SetIntoVehicle(heli, VehicleSeat.Driver);

                Entity heliTarget = pursuitActive ? (Entity)TrafficStopAndALPR.TargetDriver : (Entity)player;
                Function.Call((Hash)HASH_TASK_HELI_CHASE, pilot.Handle, heliTarget.Handle, -24f, -18f, 32f);

                Blip hb = heli.AddBlip();
                hb.Sprite = BlipSprite.Helicopter;
                hb.Color = BlipColor.Blue;
                hb.Scale = 0.85f;
                hb.Name = "Air Support (Air-1)";

                ActiveUnits.Add(new DispatchedUnit
                {
                    Role = ServiceRole.AirSupport,
                    State = UnitState.Chasing,
                    Veh = heli,
                    CrewPed = pilot,
                    TargetEntity = heliTarget,
                    Destination = scenePos,
                    UnitBlip = hb,
                    SpawnTime = Game.GameTime,
                    Arrived = false
                });

                SuspectAndEvidence.PlayRadioAnim();
                PoliceData.PlayRadioBeep();
                PoliceData.Notify("~b~[AIR-1]~w~ Helicopter en route with searchlight!");
                return;
            }

            // Spawn 110-160m away on a real road node, facing toward the scene
            int slot = ActiveUnits.Count;
            float spawnDistance = 110f + (slot * 25f);
            Vector3 probePos = playerPos - player.ForwardVector * spawnDistance;
            Vector3 spawnPos;
            float spawnHeading;
            GetRoadSpawnAndHeading(probePos, scenePos, out spawnPos, out spawnHeading);
            if (spawnPos == Vector3.Zero || spawnPos.DistanceTo(playerPos) < 35f)
            {
                spawnPos = SnapToStreet(playerPos - player.ForwardVector * 75f + player.RightVector * 4f);
            }

            string vehName = "polnscout";
            PedHash pedHash = PedHash.Cop01SMY;
            WeaponHash rifle = WeaponHash.Unarmed;
            int extraOfficers = 0;
            bool addK9 = false;
            BlipColor bColor = BlipColor.Blue;
            string name = "LSPD Patrol";

            if (role == ServiceRole.LocalPatrol)
            {
                vehName = AppearanceAndFleet.GetRandomLspdCar();
                pedHash = PedHash.Cop01SMY; rifle = WeaponHash.CarbineRifle;
                extraOfficers = 1; bColor = BlipColor.Blue; name = "LSPD Patrol (2-Man)";
            }
            else if (role == ServiceRole.SheriffBackup)
            {
                vehName = AppearanceAndFleet.GetRandomBcsoCar();
                pedHash = PedHash.Sheriff01SMY; rifle = WeaponHash.PumpShotgun;
                extraOfficers = 1; bColor = BlipColor.Green; name = "BCSO Sheriff (2-Man)";
            }
            else if (role == ServiceRole.StatePatrol)
            {
                vehName = AppearanceAndFleet.GetRandomAiPatrolCar("polnscout3");
                pedHash = PedHash.Hwaycop01SMY; rifle = WeaponHash.CarbineRifle;
                bColor = BlipColor.Yellow; name = "SAHP Trooper";
            }
            else if (role == ServiceRole.SwatTeam)
            {
                vehName = "fbi2"; pedHash = PedHash.Swat01SMY; rifle = WeaponHash.CarbineRifle;
                extraOfficers = 3; bColor = BlipColor.Red; name = "SWAT / NOOSE (4-Man)";
            }
            else if (role == ServiceRole.K9Unit)
            {
                vehName = AppearanceAndFleet.GetRandomAiPatrolCar("polnscout");
                pedHash = PedHash.Cop01SMY; rifle = WeaponHash.CarbineRifle;
                addK9 = true; bColor = BlipColor.Blue; name = "LSPD K9 Unit";
            }
            else if (role == ServiceRole.Transport) { vehName = "policet"; pedHash = PedHash.Cop01SMY; bColor = BlipColor.Blue; name = "Prisoner Transport"; }
            else if (role == ServiceRole.EMS) { vehName = "ambulance"; pedHash = PedHash.Paramedic01SMM; bColor = BlipColor.Green; name = "EMS Medic"; }
            else if (role == ServiceRole.FireDept) { vehName = "firetruk"; pedHash = PedHash.Fireman01SMY; bColor = BlipColor.Red; name = "Fire Engine"; }
            else if (role == ServiceRole.Coroner) { vehName = "speedo"; pedHash = PedHash.Doctor01SMM; bColor = BlipColor.White; name = "Coroner / ME"; }
            else if (role == ServiceRole.TowTruck) { vehName = "flatbed"; pedHash = PedHash.Trucker01SMM; bColor = BlipColor.Yellow; name = "Flatbed Tow"; }

            Vehicle veh = AppearanceAndFleet.SpawnVehicleByName(vehName, spawnPos, spawnHeading);
            if (veh == null || !veh.Exists()) return;

            veh.IsPersistent = true;
            Function.Call(Hash.SET_ENTITY_AS_MISSION_ENTITY, veh.Handle, true, true);
            Function.Call(Hash.SET_VEHICLE_ENGINE_ON, veh.Handle, true, true, false);
            if (codeLevel >= 2)
            {
                Function.Call((Hash)HASH_SET_MUTED_SIRENS, veh.Handle, false);
                veh.IsSirenActive = true;
            }

            Ped driver = IsGroundPolice(role) || role == ServiceRole.Transport
                ? AppearanceAndFleet.SpawnOfficerByModel(pedHash, spawnPos + new Vector3(1f, 1f, 0f), spawnHeading, rifle)
                : World.CreatePed(new Model(pedHash), spawnPos + new Vector3(1f, 1f, 0f), spawnHeading);

            if (driver == null || !driver.Exists()) { veh.Delete(); return; }
            driver.IsPersistent = true;
            Function.Call(Hash.SET_ENTITY_AS_MISSION_ENTITY, driver.Handle, true, true);
            driver.SetIntoVehicle(veh, VehicleSeat.Driver);

            DispatchedUnit unit = new DispatchedUnit
            {
                Role = role,
                State = UnitState.EnRoute,
                Veh = veh,
                CrewPed = driver,
                Destination = scenePos,
                SpawnTime = Game.GameTime,
                Arrived = false,
                ApproachSlowed = false
            };

            VehicleSeat[] seats = { VehicleSeat.Passenger, VehicleSeat.LeftRear, VehicleSeat.RightRear };
            for (int e = 0; e < extraOfficers && e < seats.Length; e++)
            {
                Ped extra = AppearanceAndFleet.SpawnOfficerByModel(pedHash, spawnPos + new Vector3(2f + e, 1f, 0f), spawnHeading, rifle);
                if (extra != null && extra.Exists())
                {
                    extra.IsPersistent = true;
                    Function.Call(Hash.SET_ENTITY_AS_MISSION_ENTITY, extra.Handle, true, true);
                    extra.SetIntoVehicle(veh, seats[e]);
                    unit.ExtraCrew.Add(extra);
                }
            }

            if (addK9)
            {
                Model dogModel = new Model(PedHash.Rottweiler); dogModel.Request(500);
                if (dogModel.IsValid)
                {
                    Ped dog = World.CreatePed(dogModel, spawnPos + new Vector3(3f, 1f, 0f), spawnHeading);
                    if (dog != null && dog.Exists())
                    {
                        dog.IsPersistent = true;
                        dog.RelationshipGroup = player.RelationshipGroup;
                        dog.SetIntoVehicle(veh, VehicleSeat.Passenger);
                        unit.ExtraCrew.Add(dog);
                    }
                }
            }

            Blip b = veh.AddBlip();
            b.Color = bColor; b.Scale = 0.75f; b.Name = name;
            unit.UnitBlip = b;
            ActiveUnits.Add(unit);

            // ASSIGN DIRECT DRIVING TASK ONCE (NO SPAMMING, NO BRAKE-TAPPING)
            if (pursuitActive)
            {
                unit.TargetEntity = TrafficStopAndALPR.TargetDriver;
                unit.State = UnitState.Chasing;
                IssueChaseTask(unit, TrafficStopAndALPR.TargetDriver, slot);
                PoliceData.Notify("~r~[PURSUIT]~w~ " + name + " chasing suspect!");
            }
            else
            {
                Vector3 roadDest = SnapToStreet(scenePos);
                unit.Destination = roadDest;
                unit.State = UnitState.EnRoute;

                Function.Call(Hash.SET_BLOCKING_OF_NON_TEMPORARY_EVENTS, driver.Handle, true);
                Function.Call(Hash.SET_DRIVER_ABILITY, driver.Handle, 1.0f);
                Function.Call(Hash.SET_DRIVER_AGGRESSIVENESS, driver.Handle, 0.35f);
                IssueEnRouteDriveTask(unit, 24f);

                string destLabel = calloutActive ? Callouts.CallTitle : "Your Location";
                PoliceData.Notify("~b~[DISPATCH]~w~ " + name + " en route Code 3 to " + destLabel + ".");
            }

            SuspectAndEvidence.PlayRadioAnim();
            PoliceData.PlayRadioBeep();
        }

        private static Entity FindTargetForService(ServiceRole role, Vector3 centerPos)
        {
            if (role == ServiceRole.TowTruck)
            {
                if (TrafficStopAndALPR.TargetVehicle != null && TrafficStopAndALPR.TargetVehicle.Exists())
                    return TrafficStopAndALPR.TargetVehicle;
                foreach (Vehicle v in World.GetNearbyVehicles(centerPos, 50f))
                    if (v != null && v.Exists() && v.ClassType != VehicleClass.Emergency && (v.Driver == null || !v.Driver.Exists() || v.Driver.IsDead))
                        return v;
            }
            else if (role == ServiceRole.Coroner || role == ServiceRole.EMS)
            {
                Ped best = null; float bestDist = 65f;
                foreach (Ped p in World.GetNearbyPeds(centerPos, 65f))
                {
                    if (p != null && p.Exists() && p != Game.Player.Character && p.IsDead)
                    {
                        float d = p.Position.DistanceTo(centerPos);
                        if (d < bestDist) { bestDist = d; best = p; }
                    }
                }
                return best;
            }
            else if (role == ServiceRole.Transport)
            {
                foreach (Ped p in World.GetNearbyPeds(centerPos, 45f))
                    if (p != null && p.Exists() && SuspectAndEvidence.IsCuffed(p)) return p;
            }
            else if (role == ServiceRole.FireDept)
            {
                foreach (Vehicle v in World.GetNearbyVehicles(centerPos, 60f))
                    if (v != null && v.Exists() && v.IsOnFire) return v;
            }
            return null;
        }

        public static void NudgeStuckTowTruck()
        {
            int nudged = 0;
            foreach (DispatchedUnit u in ActiveUnits)
            {
                if (u.Role == ServiceRole.TowTruck && u.Veh != null && u.Veh.Exists())
                {
                    u.Veh.Position += Vector3.WorldUp * 0.5f + u.Veh.ForwardVector * 3.0f;
                    nudged++;
                }
            }
            PoliceData.Notify(nudged > 0 ? "~y~Tow truck nudged forward." : "~y~No active tow truck to nudge.");
        }

        public static void TickSlow()
        {
            int now = Game.GameTime;
            Ped me = Game.Player.Character;
            bool pursuitActive = TrafficStopAndALPR.State == StopState.Pursuit
                && TrafficStopAndALPR.TargetDriver != null && TrafficStopAndALPR.TargetDriver.Exists()
                && !TrafficStopAndALPR.TargetDriver.IsDead && !SuspectAndEvidence.IsCuffed(TrafficStopAndALPR.TargetDriver);

            // Partner follow
            if (PartnerPed != null && PartnerPed.Exists())
            {
                if (PartnerPed.IsDead) { PoliceData.Notify("~r~LSPD Partner is down!"); DismissPartner(); }
                else if (now - _lastPartnerTick > 650 && !PartnerWaiting)
                {
                    _lastPartnerTick = now;
                    if (me.IsInVehicle() && me.CurrentVehicle != null && me.CurrentVehicle.Exists())
                    {
                        if (!PartnerPed.IsInVehicle(me.CurrentVehicle) && PartnerPed.Position.DistanceTo(me.CurrentVehicle.Position) < 40f)
                            Function.Call(Hash.TASK_ENTER_VEHICLE, PartnerPed.Handle, me.CurrentVehicle.Handle, 8000, 0, 2.0f, 1, 0);
                    }
                    else
                    {
                        if (PartnerPed.IsInVehicle()) PartnerPed.Task.LeaveVehicle(LeaveVehicleFlags.LeaveDoorOpen);
                        else if (!PartnerPed.IsInCombat && PartnerPed.Position.DistanceTo(me.Position) > 4.0f)
                        {
                            if (PartnerPed.Position.DistanceTo(me.Position) > 45f)
                                PartnerPed.Position = me.Position - me.ForwardVector * 2.5f;
                            else
                                Function.Call(Hash.TASK_FOLLOW_TO_OFFSET_OF_ENTITY, PartnerPed.Handle, me.Handle,
                                    -1.2f, -1.5f, 0f, 2.2f, -1, 1.5f, true);
                        }
                    }
                }
            }

            for (int i = ActiveUnits.Count - 1; i >= 0; i--)
            {
                DispatchedUnit u = ActiveUnits[i];
                if (u.Veh == null || !u.Veh.Exists() || u.CrewPed == null || !u.CrewPed.Exists())
                {
                    CleanupUnit(u); ActiveUnits.RemoveAt(i); continue;
                }

                // Air Support tracking
                if (u.Role == ServiceRole.AirSupport)
                {
                    if (u.State == UnitState.Dismissing || u.State == UnitState.DrivingAway)
                    {
                        if (u.Veh.Position.DistanceTo(me.Position) > 190f || now - u.DismissTime > 20000)
                        {
                            CleanupUnit(u); ActiveUnits.RemoveAt(i);
                        }
                        continue;
                    }
                    Entity desired = pursuitActive ? (Entity)TrafficStopAndALPR.TargetDriver : (Entity)me;
                    if (u.TargetEntity != desired)
                    {
                        u.TargetEntity = desired;
                        Function.Call(Hash.SET_HELI_BLADES_FULL_SPEED, u.Veh.Handle);
                        Function.Call((Hash)HASH_SET_SEARCHLIGHT, u.Veh.Handle, true, true);
                        Function.Call((Hash)HASH_TASK_HELI_CHASE, u.CrewPed.Handle, desired.Handle, -24f, -18f, 32f);
                    }
                    continue;
                }

                // Dismissing / Driving away
                if (u.State == UnitState.Dismissing)
                {
                    if (u.CrewPed.IsInVehicle(u.Veh) || now - u.DismissTime > 8000)
                    {
                        if (!u.CrewPed.IsInVehicle(u.Veh)) u.CrewPed.SetIntoVehicle(u.Veh, VehicleSeat.Driver);
                        VehicleSeat[] seats = { VehicleSeat.Passenger, VehicleSeat.LeftRear, VehicleSeat.RightRear };
                        for (int e = 0; e < u.ExtraCrew.Count && e < seats.Length; e++)
                            if (u.ExtraCrew[e] != null && u.ExtraCrew[e].Exists() && !u.ExtraCrew[e].IsInVehicle(u.Veh))
                                u.ExtraCrew[e].SetIntoVehicle(u.Veh, seats[e]);

                        u.State = UnitState.DrivingAway;
                        Function.Call(Hash.SET_VEHICLE_HANDBRAKE, u.Veh.Handle, false);
                        u.Veh.IsSirenActive = false;
                        Function.Call(Hash.TASK_VEHICLE_DRIVE_WANDER, u.CrewPed.Handle, u.Veh.Handle, 18f, DRIVE_STYLE_NORMAL);
                    }
                    continue;
                }
                if (u.State == UnitState.DrivingAway)
                {
                    if (u.Veh.Position.DistanceTo(me.Position) > 95f || now - u.DismissTime > 20000)
                    {
                        CleanupUnit(u); ActiveUnits.RemoveAt(i);
                    }
                    continue;
                }

                // Pursuit active: if ground police are not chasing, start chase
                if (pursuitActive && IsGroundPolice(u.Role) && u.State != UnitState.Chasing)
                {
                    u.TargetEntity = TrafficStopAndALPR.TargetDriver;
                    u.State = UnitState.Chasing;
                    Function.Call(Hash.SET_VEHICLE_HANDBRAKE, u.Veh.Handle, false);
                    Function.Call((Hash)HASH_SET_MUTED_SIRENS, u.Veh.Handle, false);
                    u.Veh.IsSirenActive = true;
                    IssueChaseTask(u, TrafficStopAndALPR.TargetDriver, i);
                    continue;
                }

                // EnRoute: Monitoring arrival at destination
                if (u.State == UnitState.EnRoute)
                {
                    bool hasCallout = Callouts.ActiveType != CalloutType.None;
                    Vector3 liveScene = hasCallout ? Callouts.CallLocation : me.Position;
                    float distToDest = u.Veh.Position.DistanceTo(u.Destination);
                    float distToScene = u.Veh.Position.DistanceTo(liveScene);
                    float dist = Math.Min(distToDest, distToScene);

                    // Advance to next 180m road waypoint when heading to a distant callout (>220m)
                    if (u.NavWaypoint != u.Destination && u.Veh.Position.DistanceTo(u.NavWaypoint) < 65f && now - u.LastNavUpdateMs > 2500)
                    {
                        IssueEnRouteDriveTask(u, 24f);
                    }

                    // Slow down once inside 45m so the unit pulls up smoothly
                    if (!u.ApproachSlowed && dist < 45f)
                    {
                        u.ApproachSlowed = true;
                        Function.Call(Hash.SET_DRIVE_TASK_CRUISE_SPEED, u.CrewPed.Handle, 12f);
                    }

                    // Arrived within 22m of scene
                    if (dist < 22f || (dist < 32f && u.Veh.Speed < 2.0f))
                    {
                        u.State = UnitState.OnScene;
                        u.ArrivedTime = now;
                        Function.Call(Hash.SET_BLOCKING_OF_NON_TEMPORARY_EVENTS, u.CrewPed.Handle, false);
                        Function.Call(Hash.SET_VEHICLE_FORWARD_SPEED, u.Veh.Handle, 0f);
                        Function.Call(Hash.SET_VEHICLE_HANDBRAKE, u.Veh.Handle, true);
                        Function.Call((Hash)HASH_SET_MUTED_SIRENS, u.Veh.Handle, true);
                        Function.Call(Hash.CLEAR_PED_TASKS, u.CrewPed.Handle);

                        // Officers step out and secure scene
                        u.CrewPed.Task.LeaveVehicle(LeaveVehicleFlags.LeaveDoorOpen);
                        foreach (Ped ex in u.ExtraCrew)
                            if (ex != null && ex.Exists()) ex.Task.LeaveVehicle(LeaveVehicleFlags.LeaveDoorOpen);

                        if (IsGroundPolice(u.Role))
                        {
                            PoliceData.Notify("~b~[Backup]~w~ Unit on scene!");
                            if (Callouts.CallSuspects.Count > 0)
                            {
                                Ped susp = Callouts.CallSuspects[0];
                                if (susp != null && susp.Exists() && !susp.IsDead)
                                {
                                    Function.Call(Hash.TASK_COMBAT_PED, u.CrewPed.Handle, susp.Handle, 0, 16);
                                    foreach (Ped ex in u.ExtraCrew)
                                        if (ex != null && ex.Exists()) Function.Call(Hash.TASK_COMBAT_PED, ex.Handle, susp.Handle, 0, 16);
                                }
                            }
                        }
                    }
                    continue;
                }

                // OnScene: Non-police services seek out their target (body/vehicle)
                if (u.State == UnitState.OnScene && !IsGroundPolice(u.Role))
                {
                    Entity target = FindTargetForService(u.Role, u.Veh.Position);
                    if (target != null && target.Exists())
                    {
                        u.TargetEntity = target;
                        u.State = UnitState.Working;
                        u.WorkDoneAtMs = now + 4000;
                        Function.Call(Hash.TASK_GO_TO_COORD_ANY_MEANS, u.CrewPed.Handle, target.Position.X, target.Position.Y, target.Position.Z, 1.8f, 0, false, DRIVE_STYLE_NORMAL, 0f);
                    }
                    else if (now - u.ArrivedTime > 6000)
                    {
                        StartUnitDriveAway(u);
                    }
                    continue;
                }

                // Working: Non-police finish animation and drive off
                if (u.State == UnitState.Working && !IsGroundPolice(u.Role))
                {
                    if (now >= u.WorkDoneAtMs)
                    {
                        ExecuteServiceJobComplete(u);
                        StartUnitDriveAway(u);
                    }
                }
            }
        }

        private static void CleanupUnit(DispatchedUnit u)
        {
            if (u.UnitBlip != null && u.UnitBlip.Exists()) u.UnitBlip.Delete();
            foreach (Ped ex in u.ExtraCrew) if (ex != null && ex.Exists()) ex.Delete();
            u.ExtraCrew.Clear();
            if (u.CrewPed != null && u.CrewPed.Exists()) u.CrewPed.Delete();
            if (u.Veh != null && u.Veh.Exists()) u.Veh.Delete();
        }

        private static void ExecuteServiceJobComplete(DispatchedUnit u)
        {
            if (u.Role == ServiceRole.TowTruck)
            {
                Vehicle tv = u.TargetEntity as Vehicle;
                if (tv != null && tv.Exists()) { tv.Delete(); PoliceData.Notify("~y~[Tow]~w~ Vehicle impounded & cleared."); }
            }
            else if (u.Role == ServiceRole.Coroner)
            {
                Ped dp = u.TargetEntity as Ped;
                if (dp != null && dp.Exists())
                {
                    PedRecord rec = PoliceData.GetOrCreatePedRecord(dp);
                    dp.Delete();
                    PoliceData.Notify("~w~[Coroner]~w~ Recovered body (" + rec.FullName + ").");
                }
            }
            else if (u.Role == ServiceRole.EMS)
            {
                Ped ep = u.TargetEntity as Ped;
                if (ep != null && ep.Exists() && ep.IsDead)
                {
                    PedRecord rec = PoliceData.GetOrCreatePedRecord(ep);
                    rec.MedicalChecked = true;
                    if (rec.IsDoa) PoliceData.Notify("~r~[EMS]~w~ Patient is DOA — call Coroner!");
                    else { ep.Resurrect(); ep.Health = 120; PoliceData.Notify("~g~[EMS]~w~ Patient revived & stabilized!"); }
                }
            }
            else if (u.Role == ServiceRole.FireDept)
            {
                Vehicle fv = u.TargetEntity as Vehicle;
                if (fv != null && fv.Exists()) { Function.Call(Hash.STOP_ENTITY_FIRE, fv.Handle); PoliceData.Notify("~r~[SAFD]~w~ Fire extinguished!"); }
            }
            else if (u.Role == ServiceRole.Transport)
            {
                Ped tp = u.TargetEntity as Ped;
                if (tp != null && tp.Exists()) SuspectAndEvidence.BookSuspectIntoJail(tp);
            }
        }

        private static void StartUnitDriveAway(DispatchedUnit u)
        {
            if (u.State == UnitState.Dismissing || u.State == UnitState.DrivingAway) return;
            u.State = UnitState.Dismissing;
            u.DismissTime = Game.GameTime;
            if (u.UnitBlip != null && u.UnitBlip.Exists()) { u.UnitBlip.Delete(); u.UnitBlip = null; }

            if (u.Role == ServiceRole.AirSupport)
            {
                if (u.Veh != null && u.Veh.Exists() && u.CrewPed != null && u.CrewPed.Exists())
                {
                    Vector3 exitPos = u.Veh.Position + Game.Player.Character.ForwardVector * 300f + Vector3.WorldUp * 110f;
                    Function.Call((Hash)HASH_SET_SEARCHLIGHT, u.Veh.Handle, false, false);
                    Function.Call(Hash.TASK_HELI_MISSION, u.CrewPed.Handle, u.Veh.Handle, 0, 0,
                        exitPos.X, exitPos.Y, exitPos.Z, 4, 30f, 10f, -1f, 90, 90, -1.0f, 0);
                }
                return;
            }

            if (u.CrewPed != null && u.CrewPed.Exists() && u.Veh != null && u.Veh.Exists())
            {
                if (!u.CrewPed.IsInVehicle(u.Veh))
                    Function.Call(Hash.TASK_ENTER_VEHICLE, u.CrewPed.Handle, u.Veh.Handle, 7500, -1, 1.8f, 1, 0);
            }

            int[] seatIndices = { 0, 1, 2 };
            for (int e = 0; e < u.ExtraCrew.Count; e++)
            {
                Ped ex = u.ExtraCrew[e];
                if (ex != null && ex.Exists() && u.Veh != null && u.Veh.Exists() && !ex.IsInVehicle(u.Veh))
                {
                    int seatIdx = e < seatIndices.Length ? seatIndices[e] : 0;
                    Function.Call(Hash.TASK_ENTER_VEHICLE, ex.Handle, u.Veh.Handle, 7500, seatIdx, 1.8f, 1, 0);
                }
            }
        }

        public static void DismissAllBackup()
        {
            int count = 0;
            foreach (DispatchedUnit u in ActiveUnits)
            {
                if (u.State != UnitState.Dismissing && u.State != UnitState.DrivingAway)
                {
                    StartUnitDriveAway(u);
                    count++;
                }
            }
            PoliceData.Notify(count > 0 ? "~b~[DISPATCH]~w~ All units clearing scene." : "~y~No active units on scene.");
        }

        public static NativeMenu BuildMenu(ObjectPool pool)
        {
            NativeMenu menu = new NativeMenu("Backup & Units", "Full LSPDFR Dispatch Roster");
            pool.Add(menu);

            NativeItem spawnPartner = new NativeItem("Partner: Spawn LSPD Officer", "Spawns your LSPD partner.");
            spawnPartner.Activated += (s, e) => SpawnPartner();
            menu.Add(spawnPartner);

            NativeCheckboxItem waitPartner = new NativeCheckboxItem("Partner: Hold / Wait Here", "Pause partner following.", PartnerWaiting);
            waitPartner.CheckboxChanged += (s, e) => PartnerWaiting = waitPartner.Checked;
            menu.Add(waitPartner);

            NativeItem writeRep = new NativeItem("Partner: Write MDT Report", "Partner files arrest report.");
            writeRep.Activated += (s, e) => PartnerWriteReport();
            menu.Add(writeRep);

            NativeItem dismissPartner = new NativeItem("Partner: Dismiss", "Send partner off shift.");
            dismissPartner.Activated += (s, e) => DismissPartner();
            menu.Add(dismissPartner);

            NativeItem code3All = new NativeItem("~r~Code 3: ALL UNITS + AIR-1", "LSPD, Sheriff & Air-1 to scene!");
            code3All.Activated += (s, e) => DispatchCode3AllUnits();
            menu.Add(code3All);

            NativeItem lspdItem = new NativeItem("LSPD Patrol (2 Officers)", "Drives Code 3 straight to scene!");
            lspdItem.Activated += (s, e) => DispatchService(ServiceRole.LocalPatrol, 3);
            menu.Add(lspdItem);

            NativeItem sheriffItem = new NativeItem("BCSO Sheriff (2 Deputies)", "Uses bcsoalamo / bcsostanier!");
            sheriffItem.Activated += (s, e) => DispatchService(ServiceRole.SheriffBackup, 3);
            menu.Add(sheriffItem);

            NativeItem stateItem = new NativeItem("SAHP State Trooper", "High-speed pursuit unit.");
            stateItem.Activated += (s, e) => DispatchService(ServiceRole.StatePatrol, 3);
            menu.Add(stateItem);

            NativeItem swatItem = new NativeItem("SWAT / NOOSE (4 Armored)", "Heavy SUV + 4 rifle operators.");
            swatItem.Activated += (s, e) => DispatchService(ServiceRole.SwatTeam, 3);
            menu.Add(swatItem);

            NativeItem k9Item = new NativeItem("K9 Unit (Officer + Dog)", "Patrol unit with Rottweiler K9.");
            k9Item.Activated += (s, e) => DispatchService(ServiceRole.K9Unit, 3);
            menu.Add(k9Item);

            NativeItem airItem = new NativeItem("Air Support (Air-1 Heli)", "Visible low orbit w/ searchlight!");
            airItem.Activated += (s, e) => DispatchService(ServiceRole.AirSupport, 3);
            menu.Add(airItem);

            NativeItem transportItem = new NativeItem("Prisoner Transport Van", "Picks up cuffed suspect.");
            transportItem.Activated += (s, e) => DispatchService(ServiceRole.Transport, 2);
            menu.Add(transportItem);

            NativeItem emsItem = new NativeItem("EMS Paramedics", "Treats victim (realistic DOA).");
            emsItem.Activated += (s, e) => DispatchService(ServiceRole.EMS, 3);
            menu.Add(emsItem);

            NativeItem fireItem = new NativeItem("Fire Engine (SAFD)", "Extinguishes vehicle fires.");
            fireItem.Activated += (s, e) => DispatchService(ServiceRole.FireDept, 3);
            menu.Add(fireItem);

            NativeItem coronerItem = new NativeItem("Coroner / ME", "Kneels & recovers DOA body.");
            coronerItem.Activated += (s, e) => DispatchService(ServiceRole.Coroner, 1);
            menu.Add(coronerItem);

            NativeItem towItem = new NativeItem("Flatbed Tow Truck", "Hooks & clears stopped car.");
            towItem.Activated += (s, e) => DispatchService(ServiceRole.TowTruck, 1);
            menu.Add(towItem);

            NativeItem nudgeTow = new NativeItem("Tow Failsafe: Nudge", "Unstick tow AI if caught.");
            nudgeTow.Activated += (s, e) => NudgeStuckTowTruck();
            menu.Add(nudgeTow);

            NativeListItem<string> trafficCtrl = new NativeListItem<string>("Traffic Control", "Adjust traffic speed.",
                new string[] { "Resume Normal", "Slow Traffic", "Stop Traffic" });
            trafficCtrl.Activated += (s, e) =>
            {
                if (trafficCtrl.SelectedIndex == 0) PoliceData.TrafficDensityOverride = -1f;
                else if (trafficCtrl.SelectedIndex == 1) PoliceData.TrafficDensityOverride = 0.25f;
                else PoliceData.TrafficDensityOverride = 0.0f;
                PoliceData.Notify("~b~Traffic Control:~w~ " + trafficCtrl.SelectedItem);
            };
            menu.Add(trafficCtrl);

            NativeItem clearUnits = new NativeItem("Clear All Backup Units", "All ground & air units depart.");
            clearUnits.Activated += (s, e) => DismissAllBackup();
            menu.Add(clearUnits);

            return menu;
        }
    }
} using System;
using System.Collections.Generic;
using GTA;
using GTA.Math;
using GTA.Native;
using LemonUI;
using LemonUI.Menus;

namespace BlueLineLSPDFR
{
    public enum ServiceRole
    {
        LocalPatrol,
        SheriffBackup,
        StatePatrol,
        SwatTeam,
        K9Unit,
        AirSupport,
        Transport,
        EMS,
        FireDept,
        Coroner,
        TowTruck
    }

    public enum UnitState { EnRoute, Chasing, OnScene, Working, Dismissing, DrivingAway }

    public class DispatchedUnit
    {
        public ServiceRole Role;
        public UnitState State;
        public Vehicle Veh;
        public Ped CrewPed;
        public List<Ped> ExtraCrew = new List<Ped>();
        public Entity TargetEntity;
        public Vector3 Destination;
        public Vector3 NavWaypoint;
        public Blip UnitBlip;
        public int SpawnTime;
        public int ArrivedTime;
        public int WorkDoneAtMs;
        public int DismissTime;
        public int LastNavUpdateMs;
        public bool Arrived;
        public bool ApproachSlowed;
    }

    public static class PartnerAndBackup
    {
        private const ulong HASH_TASK_VEHICLE_CHASE = 0x3C08A8E30363B353;
        private const ulong HASH_SET_CHASE_DIST = 0x639B642FACBE4EDD;
        private const ulong HASH_SET_MUTED_SIRENS = 0xD8050E0EB60CF274;
        private const ulong HASH_TASK_HELI_CHASE = 0xAC83B1DB38D0ADA0;
        private const ulong HASH_SET_SEARCHLIGHT = 0x14E85C5EE7A4D542;
        private const ulong HASH_GET_CLOSEST_VEHICLE_NODE_WITH_HEADING = 0xFF071FB798B803B0;

        // Runs red lights, smoothly swerves/changes lanes around cars & objects without brake-checking every node
        private const int DRIVE_STYLE_CODE3 = 786492;
        private const int DRIVE_STYLE_NORMAL = 786603;

        public static Ped PartnerPed = null;
        public static Blip PartnerBlip = null;
        public static bool PartnerWaiting = false;
        private static int _lastPartnerTick = 0;

        public static readonly List<DispatchedUnit> ActiveUnits = new List<DispatchedUnit>();

        private static bool IsGroundPolice(ServiceRole role)
        {
            return role == ServiceRole.LocalPatrol || role == ServiceRole.SheriffBackup ||
                   role == ServiceRole.StatePatrol || role == ServiceRole.SwatTeam ||
                   role == ServiceRole.K9Unit;
        }

        private static bool LoadAnimDict(string dict, int maxWaitMs = 350)
        {
            Function.Call(Hash.REQUEST_ANIM_DICT, dict);
            int start = Game.GameTime;
            while (!Function.Call<bool>(Hash.HAS_ANIM_DICT_LOADED, dict))
            {
                if (Game.GameTime - start > maxWaitMs) return false;
                Script.Wait(15);
            }
            return true;
        }

        private static Vector3 SnapToStreet(Vector3 pos)
        {
            Vector3 road = World.GetNextPositionOnStreet(pos);
            return road != Vector3.Zero ? road : pos;
        }

        private static void GetRoadSpawnAndHeading(Vector3 probe, Vector3 faceTarget, out Vector3 spawnPos, out float spawnHeading)
        {
            OutputArgument outPos = new OutputArgument();
            OutputArgument outHeading = new OutputArgument();
            bool ok = Function.Call<bool>((Hash)HASH_GET_CLOSEST_VEHICLE_NODE_WITH_HEADING,
                probe.X, probe.Y, probe.Z, outPos, outHeading, 1, 3.0f, 0);

            if (ok)
            {
                spawnPos = outPos.GetResult<Vector3>();
                float roadHeading = outHeading.GetResult<float>();

                double rad = roadHeading * (Math.PI / 180.0);
                Vector3 fwd = new Vector3(-(float)Math.Sin(rad), (float)Math.Cos(rad), 0f);
                Vector3 toTarget = faceTarget - spawnPos;
                toTarget.Z = 0f;

                spawnHeading = Vector3.Dot(fwd, toTarget) < 0f
                    ? (roadHeading + 180f) % 360f
                    : roadHeading;
                return;
            }

            spawnPos = SnapToStreet(probe);
            spawnHeading = Game.Player.Character.Heading;
        }

        private static void IssueEnRouteDriveTask(DispatchedUnit u, float speed)
        {
            float dist = u.Veh.Position.DistanceTo(u.Destination);
            Vector3 target = u.Destination;
            if (dist > 220f)
            {
                Vector3 dir = u.Destination - u.Veh.Position;
                dir.Z = 0f;
                if (dir.Length() > 0.01f) dir.Normalize();
                Vector3 step = SnapToStreet(u.Veh.Position + dir * 180f);
                if (step.DistanceTo(u.Veh.Position) >= 90f) target = step;
            }

            u.NavWaypoint = target;
            u.LastNavUpdateMs = Game.GameTime;

            Function.Call(Hash.TASK_VEHICLE_DRIVE_TO_COORD, u.CrewPed.Handle, u.Veh.Handle,
                target.X, target.Y, target.Z, speed, 0, u.Veh.Model.Hash, DRIVE_STYLE_CODE3, 8.0f, -1.0f);
            Function.Call(Hash.SET_PED_KEEP_TASK, u.CrewPed.Handle, true);
        }

        public static void SpawnPartner()
        {
            DismissPartner();
            Ped player = Game.Player.Character;
            Vector3 spawnPos = player.Position - player.RightVector * 2.2f;
            PartnerPed = AppearanceAndFleet.SpawnOfficerByModel(PedHash.Cop01SMY, spawnPos, player.Heading, WeaponHash.CarbineRifle);
            if (PartnerPed == null || !PartnerPed.Exists()) return;

            PartnerPed.IsPersistent = true;
            Function.Call(Hash.SET_ENTITY_AS_MISSION_ENTITY, PartnerPed.Handle, true, true);
            PartnerBlip = PartnerPed.AddBlip();
            PartnerBlip.Color = BlipColor.Blue;
            PartnerBlip.Scale = 0.7f;
            PartnerBlip.Name = "Partner: LSPD Officer";

            PartnerWaiting = false;
            PoliceData.Notify("~b~[Partner]~w~ LSPD Partner is 10-41 with you.");
        }

        public static void DismissPartner()
        {
            if (PartnerBlip != null && PartnerBlip.Exists()) PartnerBlip.Delete();
            PartnerBlip = null;
            if (PartnerPed != null && PartnerPed.Exists()) PartnerPed.Delete();
            PartnerPed = null;
        }

        public static void PartnerHandleStop()
        {
            if (PartnerPed == null || !PartnerPed.Exists()) { PoliceData.Notify("~y~Spawn your partner first."); return; }
            if (TrafficStopAndALPR.TargetVehicle == null || !TrafficStopAndALPR.TargetVehicle.Exists()) { PoliceData.Notify("~y~No active traffic stop."); return; }
            PartnerWaiting = false;
            Vector3 windowPos = TrafficStopAndALPR.TargetVehicle.Position + TrafficStopAndALPR.TargetVehicle.RightVector * 1.9f;
            if (PartnerPed.IsInVehicle()) PartnerPed.Task.LeaveVehicle(LeaveVehicleFlags.LeaveDoorOpen);
            Function.Call(Hash.TASK_GO_TO_COORD_ANY_MEANS, PartnerPed.Handle, windowPos.X, windowPos.Y, windowPos.Z, 2.0f, 0, false, DRIVE_STYLE_NORMAL, 0f);
            TrafficStopAndALPR.AskForIDAndExplain();
            PoliceData.Notify("~b~[Partner]~w~ \"I've got the passenger side.\"");
        }

        public static void PartnerSearchSuspect(Ped target)
        {
            if (PartnerPed == null || !PartnerPed.Exists() || target == null || !target.Exists()) return;
            if (PartnerPed.IsInVehicle()) PartnerPed.Task.LeaveVehicle(LeaveVehicleFlags.LeaveDoorOpen);
            Function.Call(Hash.TASK_GO_TO_COORD_ANY_MEANS, PartnerPed.Handle, target.Position.X, target.Position.Y, target.Position.Z, 2.2f, 0, false, DRIVE_STYLE_NORMAL, 0f);
            SuspectAndEvidence.SearchPed(target);
            PoliceData.Notify("~b~[Partner]~w~ \"Checked pockets and logged contraband.\"");
        }

        public static void PartnerWriteReport()
        {
            if (PartnerPed == null || !PartnerPed.Exists()) { PoliceData.Notify("~y~Spawn your partner first."); return; }
            PedRecord rec = PoliceData.LastInspectedPed;
            if (rec == null) { PoliceData.Notify("~y~No suspect inspected yet."); return; }

            List<ChargeDef> charges = new List<ChargeDef>();
            if (rec.License != LicenseStatus.Valid) charges.Add(PoliceData.PenalCode[3]);
            if (rec.IsArmed && rec.WeaponPermit == "None") charges.Add(PoliceData.PenalCode[12]);
            foreach (EvidenceItem item in rec.FoundItems)
            {
                if (item.IsNarcotic && item.ActualSubstance != NarcoticType.Prescription)
                {
                    charges.Add(rec.IsArmed ? PoliceData.PenalCode[14] : PoliceData.PenalCode[13]);
                    break;
                }
            }
            if (charges.Count == 0) charges.Add(PoliceData.PenalCode[15]);

            PoliceData.FileReport(new CaseReport
            {
                OfficerName = "LSPD Partner",
                SubjectName = rec.FullName,
                SubjectDOB = rec.DOB,
                Location = PoliceData.GetStreetName(Game.Player.Character.Position),
                Outcome = ReportOutcome.Arrest,
                Charges = charges,
                TaggedEvidence = new List<EvidenceItem>(rec.FoundItems),
                Narrative = string.Format("UNIT REPORT BY LSPD PARTNER: Assisted {0} at {1}. Subject {2} ({3}).",
                    PoliceData.OfficerName, PoliceData.GetStreetName(Game.Player.Character.Position), rec.FullName, rec.DOB)
            });
            PoliceData.Notify("~g~[Partner]~w~ \"Report filed in Vulcan MDT for " + rec.FullName + ".\"");
        }

        public static void RedirectBackupToPursuit(Ped fleeingSuspect)
        {
            if (fleeingSuspect == null || !fleeingSuspect.Exists()) return;
            int chaseSlot = 0;
            foreach (DispatchedUnit u in ActiveUnits)
            {
                if (u.State == UnitState.Dismissing || u.State == UnitState.DrivingAway) continue;
                if (u.Veh == null || !u.Veh.Exists() || u.CrewPed == null || !u.CrewPed.Exists()) continue;

                if (u.Role == ServiceRole.AirSupport)
                {
                    u.TargetEntity = fleeingSuspect;
                    Function.Call((Hash)HASH_SET_SEARCHLIGHT, u.Veh.Handle, true, true);
                    Function.Call((Hash)HASH_TASK_HELI_CHASE, u.CrewPed.Handle, fleeingSuspect.Handle, -24f, -18f, 32f);
                    continue;
                }

                if (!IsGroundPolice(u.Role)) continue;

                u.TargetEntity = fleeingSuspect;
                u.State = UnitState.Chasing;
                Function.Call(Hash.SET_VEHICLE_HANDBRAKE, u.Veh.Handle, false);
                Function.Call((Hash)HASH_SET_MUTED_SIRENS, u.Veh.Handle, false);
                u.Veh.IsSirenActive = true;

                if (!u.CrewPed.IsInVehicle(u.Veh))
                {
                    Function.Call(Hash.TASK_ENTER_VEHICLE, u.CrewPed.Handle, u.Veh.Handle, 6000, -1, 2.5f, 1, 0);
                }
                else
                {
                    IssueChaseTask(u, fleeingSuspect, chaseSlot++);
                }
            }
        }

        private static void IssueChaseTask(DispatchedUnit u, Ped suspect, int slot)
        {
            if (u.CrewPed == null || !u.CrewPed.Exists() || suspect == null || !suspect.Exists()) return;
            Entity chaseEnt = (suspect.IsInVehicle() && suspect.CurrentVehicle != null && suspect.CurrentVehicle.Exists())
                ? (Entity)suspect.CurrentVehicle
                : (Entity)suspect;

            Function.Call(Hash.CLEAR_PED_TASKS, u.CrewPed.Handle);
            Function.Call(Hash.SET_BLOCKING_OF_NON_TEMPORARY_EVENTS, u.CrewPed.Handle, true);
            Function.Call((Hash)HASH_TASK_VEHICLE_CHASE, u.CrewPed.Handle, chaseEnt.Handle);
            Function.Call((Hash)HASH_SET_CHASE_DIST, u.CrewPed.Handle, 14f + (slot * 10f));
            Function.Call(Hash.SET_DRIVE_TASK_CRUISE_SPEED, u.CrewPed.Handle, 34f);
            Function.Call(Hash.SET_DRIVER_ABILITY, u.CrewPed.Handle, 1.0f);
            Function.Call(Hash.SET_DRIVER_AGGRESSIVENESS, u.CrewPed.Handle, 0.65f);
            Function.Call(Hash.SET_PED_KEEP_TASK, u.CrewPed.Handle, true);
        }

        public static void DispatchCode3AllUnits()
        {
            DispatchService(ServiceRole.LocalPatrol, 3);
            DispatchService(ServiceRole.SheriffBackup, 3);
            DispatchService(ServiceRole.AirSupport, 3);
            PoliceData.Notify("~r~[CODE 3 ALL UNITS]~w~ LSPD, Sheriff & Air-1 responding!");
        }

        public static void DispatchService(ServiceRole role, int codeLevel = 3)
        {
            Ped player = Game.Player.Character;
            Vector3 playerPos = player.Position;
            bool pursuitActive = TrafficStopAndALPR.State == StopState.Pursuit
                && TrafficStopAndALPR.TargetDriver != null && TrafficStopAndALPR.TargetDriver.Exists();
            bool calloutActive = Callouts.ActiveType != CalloutType.None;

            // Destination: 1) Fleeing suspect, 2) Crime Scene of Callout, 3) Current player location
            Vector3 scenePos = pursuitActive ? TrafficStopAndALPR.TargetDriver.Position
                : (calloutActive ? Callouts.CallLocation : playerPos);

            // --- AIR SUPPORT ---
            if (role == ServiceRole.AirSupport)
            {
                foreach (DispatchedUnit ex in ActiveUnits)
                {
                    if (ex.Role == ServiceRole.AirSupport && ex.State != UnitState.Dismissing && ex.State != UnitState.DrivingAway)
                    {
                        PoliceData.Notify("~y~Air Support (Air-1) is already on scene.");
                        return;
                    }
                }
                Vector3 heliSpawn = scenePos + player.ForwardVector * 70f - player.RightVector * 30f + Vector3.WorldUp * 40f;
                Vehicle heli = AppearanceAndFleet.SpawnVehicleByName("polmav", heliSpawn, player.Heading);
                if (heli == null || !heli.Exists()) return;

                heli.IsPersistent = true;
                Function.Call(Hash.SET_ENTITY_AS_MISSION_ENTITY, heli.Handle, true, true);
                Function.Call(Hash.SET_HELI_BLADES_FULL_SPEED, heli.Handle);
                Function.Call((Hash)HASH_SET_SEARCHLIGHT, heli.Handle, true, true);

                Ped pilot = AppearanceAndFleet.SpawnOfficerByModel(PedHash.Cop01SMY, heliSpawn + Vector3.WorldUp * 2f, player.Heading);
                if (pilot == null || !pilot.Exists()) { heli.Delete(); return; }
                pilot.IsPersistent = true;
                pilot.SetIntoVehicle(heli, VehicleSeat.Driver);

                Entity heliTarget = pursuitActive ? (Entity)TrafficStopAndALPR.TargetDriver : (Entity)player;
                Function.Call((Hash)HASH_TASK_HELI_CHASE, pilot.Handle, heliTarget.Handle, -24f, -18f, 32f);

                Blip hb = heli.AddBlip();
                hb.Sprite = BlipSprite.Helicopter;
                hb.Color = BlipColor.Blue;
                hb.Scale = 0.85f;
                hb.Name = "Air Support (Air-1)";

                ActiveUnits.Add(new DispatchedUnit
                {
                    Role = ServiceRole.AirSupport,
                    State = UnitState.Chasing,
                    Veh = heli,
                    CrewPed = pilot,
                    TargetEntity = heliTarget,
                    Destination = scenePos,
                    UnitBlip = hb,
                    SpawnTime = Game.GameTime,
                    Arrived = false
                });

                SuspectAndEvidence.PlayRadioAnim();
                PoliceData.PlayRadioBeep();
                PoliceData.Notify("~b~[AIR-1]~w~ Helicopter en route with searchlight!");
                return;
            }

            // Spawn 110-160m away on a real road node, facing toward the scene
            int slot = ActiveUnits.Count;
            float spawnDistance = 110f + (slot * 25f);
            Vector3 probePos = playerPos - player.ForwardVector * spawnDistance;
            Vector3 spawnPos;
            float spawnHeading;
            GetRoadSpawnAndHeading(probePos, scenePos, out spawnPos, out spawnHeading);
            if (spawnPos == Vector3.Zero || spawnPos.DistanceTo(playerPos) < 35f)
            {
                spawnPos = SnapToStreet(playerPos - player.ForwardVector * 75f + player.RightVector * 4f);
            }

            string vehName = "polnscout";
            PedHash pedHash = PedHash.Cop01SMY;
            WeaponHash rifle = WeaponHash.Unarmed;
            int extraOfficers = 0;
            bool addK9 = false;
            BlipColor bColor = BlipColor.Blue;
            string name = "LSPD Patrol";

            if (role == ServiceRole.LocalPatrol)
            {
                vehName = AppearanceAndFleet.GetRandomLspdCar();
                pedHash = PedHash.Cop01SMY; rifle = WeaponHash.CarbineRifle;
                extraOfficers = 1; bColor = BlipColor.Blue; name = "LSPD Patrol (2-Man)";
            }
            else if (role == ServiceRole.SheriffBackup)
            {
                vehName = AppearanceAndFleet.GetRandomBcsoCar();
                pedHash = PedHash.Sheriff01SMY; rifle = WeaponHash.PumpShotgun;
                extraOfficers = 1; bColor = BlipColor.Green; name = "BCSO Sheriff (2-Man)";
            }
            else if (role == ServiceRole.StatePatrol)
            {
                vehName = AppearanceAndFleet.GetRandomAiPatrolCar("polnscout3");
                pedHash = PedHash.Hwaycop01SMY; rifle = WeaponHash.CarbineRifle;
                bColor = BlipColor.Yellow; name = "SAHP Trooper";
            }
            else if (role == ServiceRole.SwatTeam)
            {
                vehName = "fbi2"; pedHash = PedHash.Swat01SMY; rifle = WeaponHash.CarbineRifle;
                extraOfficers = 3; bColor = BlipColor.Red; name = "SWAT / NOOSE (4-Man)";
            }
            else if (role == ServiceRole.K9Unit)
            {
                vehName = AppearanceAndFleet.GetRandomAiPatrolCar("polnscout");
                pedHash = PedHash.Cop01SMY; rifle = WeaponHash.CarbineRifle;
                addK9 = true; bColor = BlipColor.Blue; name = "LSPD K9 Unit";
            }
            else if (role == ServiceRole.Transport) { vehName = "policet"; pedHash = PedHash.Cop01SMY; bColor = BlipColor.Blue; name = "Prisoner Transport"; }
            else if (role == ServiceRole.EMS) { vehName = "ambulance"; pedHash = PedHash.Paramedic01SMM; bColor = BlipColor.Green; name = "EMS Medic"; }
            else if (role == ServiceRole.FireDept) { vehName = "firetruk"; pedHash = PedHash.Fireman01SMY; bColor = BlipColor.Red; name = "Fire Engine"; }
            else if (role == ServiceRole.Coroner) { vehName = "speedo"; pedHash = PedHash.Doctor01SMM; bColor = BlipColor.White; name = "Coroner / ME"; }
            else if (role == ServiceRole.TowTruck) { vehName = "flatbed"; pedHash = PedHash.Trucker01SMM; bColor = BlipColor.Yellow; name = "Flatbed Tow"; }

            Vehicle veh = AppearanceAndFleet.SpawnVehicleByName(vehName, spawnPos, spawnHeading);
            if (veh == null || !veh.Exists()) return;

            veh.IsPersistent = true;
            Function.Call(Hash.SET_ENTITY_AS_MISSION_ENTITY, veh.Handle, true, true);
            Function.Call(Hash.SET_VEHICLE_ENGINE_ON, veh.Handle, true, true, false);
            if (codeLevel >= 2)
            {
                Function.Call((Hash)HASH_SET_MUTED_SIRENS, veh.Handle, false);
                veh.IsSirenActive = true;
            }

            Ped driver = IsGroundPolice(role) || role == ServiceRole.Transport
                ? AppearanceAndFleet.SpawnOfficerByModel(pedHash, spawnPos + new Vector3(1f, 1f, 0f), spawnHeading, rifle)
                : World.CreatePed(new Model(pedHash), spawnPos + new Vector3(1f, 1f, 0f), spawnHeading);

            if (driver == null || !driver.Exists()) { veh.Delete(); return; }
            driver.IsPersistent = true;
            Function.Call(Hash.SET_ENTITY_AS_MISSION_ENTITY, driver.Handle, true, true);
            driver.SetIntoVehicle(veh, VehicleSeat.Driver);

            DispatchedUnit unit = new DispatchedUnit
            {
                Role = role,
                State = UnitState.EnRoute,
                Veh = veh,
                CrewPed = driver,
                Destination = scenePos,
                SpawnTime = Game.GameTime,
                Arrived = false,
                ApproachSlowed = false
            };

            VehicleSeat[] seats = { VehicleSeat.Passenger, VehicleSeat.LeftRear, VehicleSeat.RightRear };
            for (int e = 0; e < extraOfficers && e < seats.Length; e++)
            {
                Ped extra = AppearanceAndFleet.SpawnOfficerByModel(pedHash, spawnPos + new Vector3(2f + e, 1f, 0f), spawnHeading, rifle);
                if (extra != null && extra.Exists())
                {
                    extra.IsPersistent = true;
                    Function.Call(Hash.SET_ENTITY_AS_MISSION_ENTITY, extra.Handle, true, true);
                    extra.SetIntoVehicle(veh, seats[e]);
                    unit.ExtraCrew.Add(extra);
                }
            }

            if (addK9)
            {
                Model dogModel = new Model(PedHash.Rottweiler); dogModel.Request(500);
                if (dogModel.IsValid)
                {
                    Ped dog = World.CreatePed(dogModel, spawnPos + new Vector3(3f, 1f, 0f), spawnHeading);
                    if (dog != null && dog.Exists())
                    {
                        dog.IsPersistent = true;
                        dog.RelationshipGroup = player.RelationshipGroup;
                        dog.SetIntoVehicle(veh, VehicleSeat.Passenger);
                        unit.ExtraCrew.Add(dog);
                    }
                }
            }

            Blip b = veh.AddBlip();
            b.Color = bColor; b.Scale = 0.75f; b.Name = name;
            unit.UnitBlip = b;
            ActiveUnits.Add(unit);

            // ASSIGN DIRECT DRIVING TASK ONCE (NO SPAMMING, NO BRAKE-TAPPING)
            if (pursuitActive)
            {
                unit.TargetEntity = TrafficStopAndALPR.TargetDriver;
                unit.State = UnitState.Chasing;
                IssueChaseTask(unit, TrafficStopAndALPR.TargetDriver, slot);
                PoliceData.Notify("~r~[PURSUIT]~w~ " + name + " chasing suspect!");
            }
            else
            {
                Vector3 roadDest = SnapToStreet(scenePos);
                unit.Destination = roadDest;
                unit.State = UnitState.EnRoute;

                Function.Call(Hash.SET_BLOCKING_OF_NON_TEMPORARY_EVENTS, driver.Handle, true);
                Function.Call(Hash.SET_DRIVER_ABILITY, driver.Handle, 1.0f);
                Function.Call(Hash.SET_DRIVER_AGGRESSIVENESS, driver.Handle, 0.35f);
                IssueEnRouteDriveTask(unit, 24f);

                string destLabel = calloutActive ? Callouts.CallTitle : "Your Location";
                PoliceData.Notify("~b~[DISPATCH]~w~ " + name + " en route Code 3 to " + destLabel + ".");
            }

            SuspectAndEvidence.PlayRadioAnim();
            PoliceData.PlayRadioBeep();
        }

        private static Entity FindTargetForService(ServiceRole role, Vector3 centerPos)
        {
            if (role == ServiceRole.TowTruck)
            {
                if (TrafficStopAndALPR.TargetVehicle != null && TrafficStopAndALPR.TargetVehicle.Exists())
                    return TrafficStopAndALPR.TargetVehicle;
                foreach (Vehicle v in World.GetNearbyVehicles(centerPos, 50f))
                    if (v != null && v.Exists() && v.ClassType != VehicleClass.Emergency && (v.Driver == null || !v.Driver.Exists() || v.Driver.IsDead))
                        return v;
            }
            else if (role == ServiceRole.Coroner || role == ServiceRole.EMS)
            {
                Ped best = null; float bestDist = 65f;
                foreach (Ped p in World.GetNearbyPeds(centerPos, 65f))
                {
                    if (p != null && p.Exists() && p != Game.Player.Character && p.IsDead)
                    {
                        float d = p.Position.DistanceTo(centerPos);
                        if (d < bestDist) { bestDist = d; best = p; }
                    }
                }
                return best;
            }
            else if (role == ServiceRole.Transport)
            {
                foreach (Ped p in World.GetNearbyPeds(centerPos, 45f))
                    if (p != null && p.Exists() && SuspectAndEvidence.IsCuffed(p)) return p;
            }
            else if (role == ServiceRole.FireDept)
            {
                foreach (Vehicle v in World.GetNearbyVehicles(centerPos, 60f))
                    if (v != null && v.Exists() && v.IsOnFire) return v;
            }
            return null;
        }

        public static void NudgeStuckTowTruck()
        {
            int nudged = 0;
            foreach (DispatchedUnit u in ActiveUnits)
            {
                if (u.Role == ServiceRole.TowTruck && u.Veh != null && u.Veh.Exists())
                {
                    u.Veh.Position += Vector3.WorldUp * 0.5f + u.Veh.ForwardVector * 3.0f;
                    nudged++;
                }
            }
            PoliceData.Notify(nudged > 0 ? "~y~Tow truck nudged forward." : "~y~No active tow truck to nudge.");
        }

        public static void TickSlow()
        {
            int now = Game.GameTime;
            Ped me = Game.Player.Character;
            bool pursuitActive = TrafficStopAndALPR.State == StopState.Pursuit
                && TrafficStopAndALPR.TargetDriver != null && TrafficStopAndALPR.TargetDriver.Exists()
                && !TrafficStopAndALPR.TargetDriver.IsDead && !SuspectAndEvidence.IsCuffed(TrafficStopAndALPR.TargetDriver);

            // Partner follow
            if (PartnerPed != null && PartnerPed.Exists())
            {
                if (PartnerPed.IsDead) { PoliceData.Notify("~r~LSPD Partner is down!"); DismissPartner(); }
                else if (now - _lastPartnerTick > 650 && !PartnerWaiting)
                {
                    _lastPartnerTick = now;
                    if (me.IsInVehicle() && me.CurrentVehicle != null && me.CurrentVehicle.Exists())
                    {
                        if (!PartnerPed.IsInVehicle(me.CurrentVehicle) && PartnerPed.Position.DistanceTo(me.CurrentVehicle.Position) < 40f)
                            Function.Call(Hash.TASK_ENTER_VEHICLE, PartnerPed.Handle, me.CurrentVehicle.Handle, 8000, 0, 2.0f, 1, 0);
                    }
                    else
                    {
                        if (PartnerPed.IsInVehicle()) PartnerPed.Task.LeaveVehicle(LeaveVehicleFlags.LeaveDoorOpen);
                        else if (!PartnerPed.IsInCombat && PartnerPed.Position.DistanceTo(me.Position) > 4.0f)
                        {
                            if (PartnerPed.Position.DistanceTo(me.Position) > 45f)
                                PartnerPed.Position = me.Position - me.ForwardVector * 2.5f;
                            else
                                Function.Call(Hash.TASK_FOLLOW_TO_OFFSET_OF_ENTITY, PartnerPed.Handle, me.Handle,
                                    -1.2f, -1.5f, 0f, 2.2f, -1, 1.5f, true);
                        }
                    }
                }
            }

            for (int i = ActiveUnits.Count - 1; i >= 0; i--)
            {
                DispatchedUnit u = ActiveUnits[i];
                if (u.Veh == null || !u.Veh.Exists() || u.CrewPed == null || !u.CrewPed.Exists())
                {
                    CleanupUnit(u); ActiveUnits.RemoveAt(i); continue;
                }

                // Air Support tracking
                if (u.Role == ServiceRole.AirSupport)
                {
                    if (u.State == UnitState.Dismissing || u.State == UnitState.DrivingAway)
                    {
                        if (u.Veh.Position.DistanceTo(me.Position) > 190f || now - u.DismissTime > 20000)
                        {
                            CleanupUnit(u); ActiveUnits.RemoveAt(i);
                        }
                        continue;
                    }
                    Entity desired = pursuitActive ? (Entity)TrafficStopAndALPR.TargetDriver : (Entity)me;
                    if (u.TargetEntity != desired)
                    {
                        u.TargetEntity = desired;
                        Function.Call(Hash.SET_HELI_BLADES_FULL_SPEED, u.Veh.Handle);
                        Function.Call((Hash)HASH_SET_SEARCHLIGHT, u.Veh.Handle, true, true);
                        Function.Call((Hash)HASH_TASK_HELI_CHASE, u.CrewPed.Handle, desired.Handle, -24f, -18f, 32f);
                    }
                    continue;
                }

                // Dismissing / Driving away
                if (u.State == UnitState.Dismissing)
                {
                    if (u.CrewPed.IsInVehicle(u.Veh) || now - u.DismissTime > 8000)
                    {
                        if (!u.CrewPed.IsInVehicle(u.Veh)) u.CrewPed.SetIntoVehicle(u.Veh, VehicleSeat.Driver);
                        VehicleSeat[] seats = { VehicleSeat.Passenger, VehicleSeat.LeftRear, VehicleSeat.RightRear };
                        for (int e = 0; e < u.ExtraCrew.Count && e < seats.Length; e++)
                            if (u.ExtraCrew[e] != null && u.ExtraCrew[e].Exists() && !u.ExtraCrew[e].IsInVehicle(u.Veh))
                                u.ExtraCrew[e].SetIntoVehicle(u.Veh, seats[e]);

                        u.State = UnitState.DrivingAway;
                        Function.Call(Hash.SET_VEHICLE_HANDBRAKE, u.Veh.Handle, false);
                        u.Veh.IsSirenActive = false;
                        Function.Call(Hash.TASK_VEHICLE_DRIVE_WANDER, u.CrewPed.Handle, u.Veh.Handle, 18f, DRIVE_STYLE_NORMAL);
                    }
                    continue;
                }
                if (u.State == UnitState.DrivingAway)
                {
                    if (u.Veh.Position.DistanceTo(me.Position) > 95f || now - u.DismissTime > 20000)
                    {
                        CleanupUnit(u); ActiveUnits.RemoveAt(i);
                    }
                    continue;
                }

                // Pursuit active: if ground police are not chasing, start chase
                if (pursuitActive && IsGroundPolice(u.Role) && u.State != UnitState.Chasing)
                {
                    u.TargetEntity = TrafficStopAndALPR.TargetDriver;
                    u.State = UnitState.Chasing;
                    Function.Call(Hash.SET_VEHICLE_HANDBRAKE, u.Veh.Handle, false);
                    Function.Call((Hash)HASH_SET_MUTED_SIRENS, u.Veh.Handle, false);
                    u.Veh.IsSirenActive = true;
                    IssueChaseTask(u, TrafficStopAndALPR.TargetDriver, i);
                    continue;
                }

                // EnRoute: Monitoring arrival at destination
                if (u.State == UnitState.EnRoute)
                {
                    bool hasCallout = Callouts.ActiveType != CalloutType.None;
                    Vector3 liveScene = hasCallout ? Callouts.CallLocation : me.Position;
                    float distToDest = u.Veh.Position.DistanceTo(u.Destination);
                    float distToScene = u.Veh.Position.DistanceTo(liveScene);
                    float dist = Math.Min(distToDest, distToScene);

                    // Advance to next 180m road waypoint when heading to a distant callout (>220m)
                    if (u.NavWaypoint != u.Destination && u.Veh.Position.DistanceTo(u.NavWaypoint) < 65f && now - u.LastNavUpdateMs > 2500)
                    {
                        IssueEnRouteDriveTask(u, 24f);
                    }

                    // Slow down once inside 45m so the unit pulls up smoothly
                    if (!u.ApproachSlowed && dist < 45f)
                    {
                        u.ApproachSlowed = true;
                        Function.Call(Hash.SET_DRIVE_TASK_CRUISE_SPEED, u.CrewPed.Handle, 12f);
                    }

                    // Arrived within 22m of scene
                    if (dist < 22f || (dist < 32f && u.Veh.Speed < 2.0f))
                    {
                        u.State = UnitState.OnScene;
                        u.ArrivedTime = now;
                        Function.Call(Hash.SET_BLOCKING_OF_NON_TEMPORARY_EVENTS, u.CrewPed.Handle, false);
                        Function.Call(Hash.SET_VEHICLE_FORWARD_SPEED, u.Veh.Handle, 0f);
                        Function.Call(Hash.SET_VEHICLE_HANDBRAKE, u.Veh.Handle, true);
                        Function.Call((Hash)HASH_SET_MUTED_SIRENS, u.Veh.Handle, true);
                        Function.Call(Hash.CLEAR_PED_TASKS, u.CrewPed.Handle);

                        // Officers step out and secure scene
                        u.CrewPed.Task.LeaveVehicle(LeaveVehicleFlags.LeaveDoorOpen);
                        foreach (Ped ex in u.ExtraCrew)
                            if (ex != null && ex.Exists()) ex.Task.LeaveVehicle(LeaveVehicleFlags.LeaveDoorOpen);

                        if (IsGroundPolice(u.Role))
                        {
                            PoliceData.Notify("~b~[Backup]~w~ Unit on scene!");
                            if (Callouts.CallSuspects.Count > 0)
                            {
                                Ped susp = Callouts.CallSuspects[0];
                                if (susp != null && susp.Exists() && !susp.IsDead)
                                {
                                    Function.Call(Hash.TASK_COMBAT_PED, u.CrewPed.Handle, susp.Handle, 0, 16);
                                    foreach (Ped ex in u.ExtraCrew)
                                        if (ex != null && ex.Exists()) Function.Call(Hash.TASK_COMBAT_PED, ex.Handle, susp.Handle, 0, 16);
                                }
                            }
                        }
                    }
                    continue;
                }

                // OnScene: Non-police services seek out their target (body/vehicle)
                if (u.State == UnitState.OnScene && !IsGroundPolice(u.Role))
                {
                    Entity target = FindTargetForService(u.Role, u.Veh.Position);
                    if (target != null && target.Exists())
                    {
                        u.TargetEntity = target;
                        u.State = UnitState.Working;
                        u.WorkDoneAtMs = now + 4000;
                        Function.Call(Hash.TASK_GO_TO_COORD_ANY_MEANS, u.CrewPed.Handle, target.Position.X, target.Position.Y, target.Position.Z, 1.8f, 0, false, DRIVE_STYLE_NORMAL, 0f);
                    }
                    else if (now - u.ArrivedTime > 6000)
                    {
                        StartUnitDriveAway(u);
                    }
                    continue;
                }

                // Working: Non-police finish animation and drive off
                if (u.State == UnitState.Working && !IsGroundPolice(u.Role))
                {
                    if (now >= u.WorkDoneAtMs)
                    {
                        ExecuteServiceJobComplete(u);
                        StartUnitDriveAway(u);
                    }
                }
            }
        }

        private static void CleanupUnit(DispatchedUnit u)
        {
            if (u.UnitBlip != null && u.UnitBlip.Exists()) u.UnitBlip.Delete();
            foreach (Ped ex in u.ExtraCrew) if (ex != null && ex.Exists()) ex.Delete();
            u.ExtraCrew.Clear();
            if (u.CrewPed != null && u.CrewPed.Exists()) u.CrewPed.Delete();
            if (u.Veh != null && u.Veh.Exists()) u.Veh.Delete();
        }

        private static void ExecuteServiceJobComplete(DispatchedUnit u)
        {
            if (u.Role == ServiceRole.TowTruck)
            {
                Vehicle tv = u.TargetEntity as Vehicle;
                if (tv != null && tv.Exists()) { tv.Delete(); PoliceData.Notify("~y~[Tow]~w~ Vehicle impounded & cleared."); }
            }
            else if (u.Role == ServiceRole.Coroner)
            {
                Ped dp = u.TargetEntity as Ped;
                if (dp != null && dp.Exists())
                {
                    PedRecord rec = PoliceData.GetOrCreatePedRecord(dp);
                    dp.Delete();
                    PoliceData.Notify("~w~[Coroner]~w~ Recovered body (" + rec.FullName + ").");
                }
            }
            else if (u.Role == ServiceRole.EMS)
            {
                Ped ep = u.TargetEntity as Ped;
                if (ep != null && ep.Exists() && ep.IsDead)
                {
                    PedRecord rec = PoliceData.GetOrCreatePedRecord(ep);
                    rec.MedicalChecked = true;
                    if (rec.IsDoa) PoliceData.Notify("~r~[EMS]~w~ Patient is DOA — call Coroner!");
                    else { ep.Resurrect(); ep.Health = 120; PoliceData.Notify("~g~[EMS]~w~ Patient revived & stabilized!"); }
                }
            }
            else if (u.Role == ServiceRole.FireDept)
            {
                Vehicle fv = u.TargetEntity as Vehicle;
                if (fv != null && fv.Exists()) { Function.Call(Hash.STOP_ENTITY_FIRE, fv.Handle); PoliceData.Notify("~r~[SAFD]~w~ Fire extinguished!"); }
            }
            else if (u.Role == ServiceRole.Transport)
            {
                Ped tp = u.TargetEntity as Ped;
                if (tp != null && tp.Exists()) SuspectAndEvidence.BookSuspectIntoJail(tp);
            }
        }

        private static void StartUnitDriveAway(DispatchedUnit u)
        {
            if (u.State == UnitState.Dismissing || u.State == UnitState.DrivingAway) return;
            u.State = UnitState.Dismissing;
            u.DismissTime = Game.GameTime;
            if (u.UnitBlip != null && u.UnitBlip.Exists()) { u.UnitBlip.Delete(); u.UnitBlip = null; }

            if (u.Role == ServiceRole.AirSupport)
            {
                if (u.Veh != null && u.Veh.Exists() && u.CrewPed != null && u.CrewPed.Exists())
                {
                    Vector3 exitPos = u.Veh.Position + Game.Player.Character.ForwardVector * 300f + Vector3.WorldUp * 110f;
                    Function.Call((Hash)HASH_SET_SEARCHLIGHT, u.Veh.Handle, false, false);
                    Function.Call(Hash.TASK_HELI_MISSION, u.CrewPed.Handle, u.Veh.Handle, 0, 0,
                        exitPos.X, exitPos.Y, exitPos.Z, 4, 30f, 10f, -1f, 90, 90, -1.0f, 0);
                }
                return;
            }

            if (u.CrewPed != null && u.CrewPed.Exists() && u.Veh != null && u.Veh.Exists())
            {
                if (!u.CrewPed.IsInVehicle(u.Veh))
                    Function.Call(Hash.TASK_ENTER_VEHICLE, u.CrewPed.Handle, u.Veh.Handle, 7500, -1, 1.8f, 1, 0);
            }

            int[] seatIndices = { 0, 1, 2 };
            for (int e = 0; e < u.ExtraCrew.Count; e++)
            {
                Ped ex = u.ExtraCrew[e];
                if (ex != null && ex.Exists() && u.Veh != null && u.Veh.Exists() && !ex.IsInVehicle(u.Veh))
                {
                    int seatIdx = e < seatIndices.Length ? seatIndices[e] : 0;
                    Function.Call(Hash.TASK_ENTER_VEHICLE, ex.Handle, u.Veh.Handle, 7500, seatIdx, 1.8f, 1, 0);
                }
            }
        }

        public static void DismissAllBackup()
        {
            int count = 0;
            foreach (DispatchedUnit u in ActiveUnits)
            {
                if (u.State != UnitState.Dismissing && u.State != UnitState.DrivingAway)
                {
                    StartUnitDriveAway(u);
                    count++;
                }
            }
            PoliceData.Notify(count > 0 ? "~b~[DISPATCH]~w~ All units clearing scene." : "~y~No active units on scene.");
        }

        public static NativeMenu BuildMenu(ObjectPool pool)
        {
            NativeMenu menu = new NativeMenu("Backup & Units", "Full LSPDFR Dispatch Roster");
            pool.Add(menu);

            NativeItem spawnPartner = new NativeItem("Partner: Spawn LSPD Officer", "Spawns your LSPD partner.");
            spawnPartner.Activated += (s, e) => SpawnPartner();
            menu.Add(spawnPartner);

            NativeCheckboxItem waitPartner = new NativeCheckboxItem("Partner: Hold / Wait Here", "Pause partner following.", PartnerWaiting);
            waitPartner.CheckboxChanged += (s, e) => PartnerWaiting = waitPartner.Checked;
            menu.Add(waitPartner);

            NativeItem writeRep = new NativeItem("Partner: Write MDT Report", "Partner files arrest report.");
            writeRep.Activated += (s, e) => PartnerWriteReport();
            menu.Add(writeRep);

            NativeItem dismissPartner = new NativeItem("Partner: Dismiss", "Send partner off shift.");
            dismissPartner.Activated += (s, e) => DismissPartner();
            menu.Add(dismissPartner);

            NativeItem code3All = new NativeItem("~r~Code 3: ALL UNITS + AIR-1", "LSPD, Sheriff & Air-1 to scene!");
            code3All.Activated += (s, e) => DispatchCode3AllUnits();
            menu.Add(code3All);

            NativeItem lspdItem = new NativeItem("LSPD Patrol (2 Officers)", "Drives Code 3 straight to scene!");
            lspdItem.Activated += (s, e) => DispatchService(ServiceRole.LocalPatrol, 3);
            menu.Add(lspdItem);

            NativeItem sheriffItem = new NativeItem("BCSO Sheriff (2 Deputies)", "Uses bcsoalamo / bcsostanier!");
            sheriffItem.Activated += (s, e) => DispatchService(ServiceRole.SheriffBackup, 3);
            menu.Add(sheriffItem);

            NativeItem stateItem = new NativeItem("SAHP State Trooper", "High-speed pursuit unit.");
            stateItem.Activated += (s, e) => DispatchService(ServiceRole.StatePatrol, 3);
            menu.Add(stateItem);

            NativeItem swatItem = new NativeItem("SWAT / NOOSE (4 Armored)", "Heavy SUV + 4 rifle operators.");
            swatItem.Activated += (s, e) => DispatchService(ServiceRole.SwatTeam, 3);
            menu.Add(swatItem);

            NativeItem k9Item = new NativeItem("K9 Unit (Officer + Dog)", "Patrol unit with Rottweiler K9.");
            k9Item.Activated += (s, e) => DispatchService(ServiceRole.K9Unit, 3);
            menu.Add(k9Item);

            NativeItem airItem = new NativeItem("Air Support (Air-1 Heli)", "Visible low orbit w/ searchlight!");
            airItem.Activated += (s, e) => DispatchService(ServiceRole.AirSupport, 3);
            menu.Add(airItem);

            NativeItem transportItem = new NativeItem("Prisoner Transport Van", "Picks up cuffed suspect.");
            transportItem.Activated += (s, e) => DispatchService(ServiceRole.Transport, 2);
            menu.Add(transportItem);

            NativeItem emsItem = new NativeItem("EMS Paramedics", "Treats victim (realistic DOA).");
            emsItem.Activated += (s, e) => DispatchService(ServiceRole.EMS, 3);
            menu.Add(emsItem);

            NativeItem fireItem = new NativeItem("Fire Engine (SAFD)", "Extinguishes vehicle fires.");
            fireItem.Activated += (s, e) => DispatchService(ServiceRole.FireDept, 3);
            menu.Add(fireItem);

            NativeItem coronerItem = new NativeItem("Coroner / ME", "Kneels & recovers DOA body.");
            coronerItem.Activated += (s, e) => DispatchService(ServiceRole.Coroner, 1);
            menu.Add(coronerItem);

            NativeItem towItem = new NativeItem("Flatbed Tow Truck", "Hooks & clears stopped car.");
            towItem.Activated += (s, e) => DispatchService(ServiceRole.TowTruck, 1);
            menu.Add(towItem);

            NativeItem nudgeTow = new NativeItem("Tow Failsafe: Nudge", "Unstick tow AI if caught.");
            nudgeTow.Activated += (s, e) => NudgeStuckTowTruck();
            menu.Add(nudgeTow);

            NativeListItem<string> trafficCtrl = new NativeListItem<string>("Traffic Control", "Adjust traffic speed.",
                new string[] { "Resume Normal", "Slow Traffic", "Stop Traffic" });
            trafficCtrl.Activated += (s, e) =>
            {
                if (trafficCtrl.SelectedIndex == 0) PoliceData.TrafficDensityOverride = -1f;
                else if (trafficCtrl.SelectedIndex == 1) PoliceData.TrafficDensityOverride = 0.25f;
                else PoliceData.TrafficDensityOverride = 0.0f;
                PoliceData.Notify("~b~Traffic Control:~w~ " + trafficCtrl.SelectedItem);
            };
            menu.Add(trafficCtrl);

            NativeItem clearUnits = new NativeItem("Clear All Backup Units", "All ground & air units depart.");
            clearUnits.Activated += (s, e) => DismissAllBackup();
            menu.Add(clearUnits);

            return menu;
        }
    }
}
