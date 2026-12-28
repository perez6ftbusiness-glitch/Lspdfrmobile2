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

    public enum UnitState { EnRoute, Escorting, Chasing, Remounting, Exiting, WalkingToTarget, Working, Dismissing, DrivingAway }

    public class DispatchedUnit
    {
        public ServiceRole Role;
        public UnitState State;
        public Vehicle Veh;
        public Ped CrewPed;
        public List<Ped> ExtraCrew = new List<Ped>();
        public Entity TargetEntity;
        public Entity EscortTarget;
        public Blip UnitBlip;
        public Vector3 StagePos;
        public int SlotIndex;
        public int SpawnTime;
        public int ArrivedTime;
        public int WorkDoneAtMs;
        public int DismissTime;
        public int RemountTime;
        public int LastOrderMs;
        public int StuckSinceMs;
        public bool JobFinished;
        public bool StoppedForPlayer;
    }

    public static class PartnerAndBackup
    {
        private const ulong HASH_TASK_VEHICLE_CHASE = 0x3C08A8E30363B353;
        private const ulong HASH_SET_CHASE_DIST = 0x639B642FACBE4EDD;
        private const ulong HASH_TASK_VEHICLE_FOLLOW = 0xFC545A9F0626E3B6;
        private const ulong HASH_SET_MUTED_SIRENS = 0xD8050E0EB60CF274;
        private const ulong HASH_TASK_HELI_CHASE = 0xAC83B1DB38D0ADA0;
        private const ulong HASH_SET_SEARCHLIGHT = 0x14E85C5EE7A4D542;
        private const ulong HASH_TEMP_ACTION = 0xC429DCEEB339E129;

        private const int DRIVE_STYLE_SAFE = 786603;
        // Official SHVDN AvoidTraffic: swerves around cars/objects, ignores red lights, NO StopForVehicles!
        private const int DRIVE_STYLE_CODE3 = 786468;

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
            Function.Call(Hash.TASK_GO_TO_COORD_ANY_MEANS, PartnerPed.Handle, windowPos.X, windowPos.Y, windowPos.Z, 2.0f, 0, false, DRIVE_STYLE_SAFE, 0f);
            TrafficStopAndALPR.AskForIDAndExplain();
        }

        public static void PartnerSearchSuspect(Ped target)
        {
            if (PartnerPed == null || !PartnerPed.Exists() || target == null || !target.Exists()) return;
            if (PartnerPed.IsInVehicle()) PartnerPed.Task.LeaveVehicle(LeaveVehicleFlags.LeaveDoorOpen);
            Function.Call(Hash.TASK_GO_TO_COORD_ANY_MEANS, PartnerPed.Handle, target.Position.X, target.Position.Y, target.Position.Z, 2.2f, 0, false, DRIVE_STYLE_SAFE, 0f);
            SuspectAndEvidence.SearchPed(target);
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
                Narrative = string.Format("UNIT REPORT BY LSPD PARTNER: Assisted {0} with {1} ({2}).", PoliceData.OfficerName, rec.FullName, rec.DOB)
            });
            PoliceData.Notify("~g~[Partner]~w~ Report filed in Vulcan MDT.");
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
                u.SlotIndex = chaseSlot++;
                u.StoppedForPlayer = false;
                Function.Call(Hash.SET_VEHICLE_HANDBRAKE, u.Veh.Handle, false);
                Function.Call((Hash)HASH_SET_MUTED_SIRENS, u.Veh.Handle, false);
                u.Veh.IsSirenActive = true;

                if (!u.CrewPed.IsInVehicle(u.Veh))
                {
                    u.State = UnitState.Remounting;
                    u.RemountTime = Game.GameTime;
                    OrderCrewIntoVehicle(u);
                }
                else
                {
                    u.State = UnitState.Chasing;
                    IssueChaseTask(u, fleeingSuspect);
                }
            }
        }

        private static void OrderCrewIntoVehicle(DispatchedUnit u)
        {
            if (u.CrewPed != null && u.CrewPed.Exists() && !u.CrewPed.IsInVehicle(u.Veh))
                Function.Call(Hash.TASK_ENTER_VEHICLE, u.CrewPed.Handle, u.Veh.Handle, 7000, -1, 2.5f, 1, 0);

            VehicleSeat[] seats = { VehicleSeat.Passenger, VehicleSeat.LeftRear, VehicleSeat.RightRear };
            for (int e = 0; e < u.ExtraCrew.Count && e < seats.Length; e++)
            {
                Ped ex = u.ExtraCrew[e];
                if (ex != null && ex.Exists() && !ex.IsInVehicle(u.Veh))
                    Function.Call(Hash.TASK_ENTER_VEHICLE, ex.Handle, u.Veh.Handle, 7000, (int)seats[e], 2.5f, 1, 0);
            }
        }

        private static void IssueChaseTask(DispatchedUnit u, Ped suspect)
        {
            if (u.CrewPed == null || !u.CrewPed.Exists() || suspect == null || !suspect.Exists()) return;
            Entity chaseEnt = (suspect.IsInVehicle() && suspect.CurrentVehicle != null && suspect.CurrentVehicle.Exists())
                ? (Entity)suspect.CurrentVehicle
                : (Entity)suspect;
            Function.Call(Hash.SET_DRIVER_ABILITY, u.CrewPed.Handle, 1.0f);
            Function.Call(Hash.SET_DRIVER_AGGRESSIVENESS, u.CrewPed.Handle, 0.9f);
            Function.Call((Hash)HASH_TASK_VEHICLE_CHASE, u.CrewPed.Handle, chaseEnt.Handle);
            Function.Call((Hash)HASH_SET_CHASE_DIST, u.CrewPed.Handle, 14f + (u.SlotIndex * 12f));
            Function.Call(Hash.SET_DRIVE_TASK_CRUISE_SPEED, u.CrewPed.Handle, 40f);
            Function.Call(Hash.SET_PED_KEEP_TASK, u.CrewPed.Handle, true);
            u.LastOrderMs = Game.GameTime;
            u.StuckSinceMs = 0;
        }

        private static Vehicle GetConvoyLeader(DispatchedUnit self, Vehicle playerVeh)
        {
            Vehicle prev = playerVeh;
            foreach (DispatchedUnit u in ActiveUnits)
            {
                if (u == self) return prev;
                if (IsGroundPolice(u.Role) && u.State != UnitState.Dismissing && u.State != UnitState.DrivingAway
                    && u.Veh != null && u.Veh.Exists())
                {
                    prev = u.Veh;
                }
            }
            return prev;
        }

        private static void IssueFollowTaskOnce(DispatchedUnit u, Vehicle leader)
        {
            if (leader == null || !leader.Exists() || u.CrewPed == null || !u.CrewPed.Exists() || u.Veh == null || !u.Veh.Exists()) return;
            u.EscortTarget = leader;
            u.StoppedForPlayer = false;
            u.LastOrderMs = Game.GameTime;
            u.StuckSinceMs = 0;

            Function.Call(Hash.SET_VEHICLE_HANDBRAKE, u.Veh.Handle, false);
            Function.Call(Hash.SET_DRIVER_ABILITY, u.CrewPed.Handle, 1.0f);
            Function.Call(Hash.SET_DRIVER_AGGRESSIVENESS, u.CrewPed.Handle, 0.85f);
            // TASK_VEHICLE_FOLLOW called ONCE — smoothly tracks target with AvoidTraffic (786468), NO GPS reset spam!
            Function.Call((Hash)HASH_TASK_VEHICLE_FOLLOW, u.CrewPed.Handle, u.Veh.Handle, leader.Handle,
                42f, DRIVE_STYLE_CODE3, 14);
            Function.Call(Hash.SET_PED_KEEP_TASK, u.CrewPed.Handle, true);
        }

        private static bool IsSpotClear(Vector3 candidate, Vector3 playerPos)
        {
            if (candidate.DistanceTo(playerPos) < 18f) return false;
            foreach (DispatchedUnit u in ActiveUnits)
            {
                if (u.Veh != null && u.Veh.Exists() && u.Veh.Position.DistanceTo(candidate) < 14f)
                    return false;
            }
            return true;
        }

        private static Vector3 FindSpacedRoadSpawn(Vector3 refPos, Vector3 refFwd, int slotIndex, out float heading, out Vector3 nodeRight)
        {
            OutputArgument sPos = new OutputArgument();
            OutputArgument sHdg = new OutputArgument();
            Vector3 baseNode = refPos - refFwd * 42f;
            heading = Game.Player.Character.Heading;
            Vector3 nodeFwd = refFwd;

            if (Function.Call<bool>(Hash.GET_CLOSEST_VEHICLE_NODE_WITH_HEADING,
                baseNode.X, baseNode.Y, baseNode.Z, sPos, sHdg, 1, 3.0f, 0))
            {
                baseNode = sPos.GetResult<Vector3>();
                heading = sHdg.GetResult<float>();
                double rad = heading * (Math.PI / 180.0);
                nodeFwd = new Vector3(-(float)Math.Sin(rad), (float)Math.Cos(rad), 0f);
                if (Vector3.Dot(refFwd, nodeFwd) < 0f)
                {
                    heading = (heading + 180f) % 360f;
                    rad = heading * (Math.PI / 180.0);
                    nodeFwd = new Vector3(-(float)Math.Sin(rad), (float)Math.Cos(rad), 0f);
                }
            }

            double hRad = heading * (Math.PI / 180.0);
            nodeRight = new Vector3((float)Math.Cos(hRad), (float)Math.Sin(hRad), 0f);

            for (int attempt = 0; attempt < 8; attempt++)
            {
                float backDist = (slotIndex + attempt) * 18.0f;
                Vector3 candidate = baseNode - nodeFwd * backDist + nodeRight * 1.6f;

                OutputArgument gz = new OutputArgument();
                if (Function.Call<bool>(Hash.GET_GROUND_Z_FOR_3D_COORD, candidate.X, candidate.Y, baseNode.Z + 4.0f, gz, false))
                {
                    float z = gz.GetResult<float>();
                    if (z > 0.5f && Math.Abs(z - baseNode.Z) < 6.0f) candidate.Z = z + 0.4f;
                    else candidate.Z = baseNode.Z + 0.4f;
                }
                else candidate.Z = baseNode.Z + 0.4f;

                if (IsSpotClear(candidate, refPos)) return candidate;
            }

            return baseNode - nodeFwd * (slotIndex * 22.0f + 18.0f);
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

            if (role == ServiceRole.AirSupport)
            {
                foreach (DispatchedUnit ex in ActiveUnits)
                {
                    if (ex.Role == ServiceRole.AirSupport && ex.State != UnitState.Dismissing && ex.State != UnitState.DrivingAway)
                    {
                        PoliceData.Notify("~y~Air Support (Air-1) is already airborne.");
                        return;
                    }
                }
                Vector3 heliPos = player.Position + player.ForwardVector * 55f - player.RightVector * 25f + Vector3.WorldUp * 36f;
                Vehicle heli = AppearanceAndFleet.SpawnVehicleByName("polmav", heliPos, (player.Heading + 180f) % 360f);
                if (heli == null || !heli.Exists()) return;

                heli.IsPersistent = true;
                heli.IsVisible = true;
                Function.Call(Hash.SET_ENTITY_AS_MISSION_ENTITY, heli.Handle, true, true);
                Function.Call(Hash.SET_VEHICLE_LIVERY, heli.Handle, 0);
                Function.Call(Hash.SET_VEHICLE_ENGINE_ON, heli.Handle, true, true, false);
                Function.Call(Hash.SET_HELI_BLADES_FULL_SPEED, heli.Handle);
                Function.Call((Hash)HASH_SET_SEARCHLIGHT, heli.Handle, true, true);

                Ped pilot = AppearanceAndFleet.SpawnOfficerByModel(PedHash.Cop01SMY, heliPos + Vector3.WorldUp * 2f, player.Heading);
                if (pilot == null || !pilot.Exists()) { heli.Delete(); return; }
                pilot.IsPersistent = true;
                pilot.SetIntoVehicle(heli, VehicleSeat.Driver);

                Entity heliTarget = (TrafficStopAndALPR.State == StopState.Pursuit && TrafficStopAndALPR.TargetDriver != null && TrafficStopAndALPR.TargetDriver.Exists())
                    ? (Entity)TrafficStopAndALPR.TargetDriver : (Entity)player;
                Function.Call((Hash)HASH_TASK_HELI_CHASE, pilot.Handle, heliTarget.Handle, -24f, -18f, 32f);

                Blip hb = heli.AddBlip();
                hb.Sprite = BlipSprite.Helicopter; hb.Color = BlipColor.Blue; hb.Scale = 0.85f; hb.Name = "Air Support (Air-1)";

                ActiveUnits.Add(new DispatchedUnit
                {
                    Role = ServiceRole.AirSupport, State = UnitState.Chasing, Veh = heli, CrewPed = pilot,
                    TargetEntity = heliTarget, UnitBlip = hb, SpawnTime = Game.GameTime, LastOrderMs = Game.GameTime
                });
                SuspectAndEvidence.PlayRadioAnim();
                PoliceData.PlayRadioBeep();
                PoliceData.Notify("~b~[AIR-1]~w~ Helicopter inbound w/ searchlight!");
                return;
            }

            Vehicle cruiser = DutyAndTrunk.GetPlayerPatrolVehicle();
            Vector3 refPos = (cruiser != null && cruiser.Exists()) ? cruiser.Position : player.Position;
            Vector3 refFwd = (cruiser != null && cruiser.Exists()) ? cruiser.ForwardVector : player.ForwardVector;

            int slotIndex = 0;
            foreach (DispatchedUnit ex in ActiveUnits)
                if (ex.Role != ServiceRole.AirSupport && ex.State != UnitState.Dismissing && ex.State != UnitState.DrivingAway)
                    slotIndex++;

            float spawnHeading; Vector3 spawnRight;
            Vector3 spawnPos = FindSpacedRoadSpawn(refPos, refFwd, slotIndex, out spawnHeading, out spawnRight);

            string vehName = "polnscout";
            PedHash pedHash = PedHash.Cop01SMY;
            WeaponHash rifle = WeaponHash.Unarmed;
            int extraOfficers = 0;
            bool addK9 = false;
            BlipColor bColor = BlipColor.Blue;
            string name = "LSPD Patrol";

            if (role == ServiceRole.LocalPatrol) { vehName = AppearanceAndFleet.GetRandomLspdCar(); pedHash = PedHash.Cop01SMY; rifle = WeaponHash.CarbineRifle; extraOfficers = 1; bColor = BlipColor.Blue; name = "LSPD Patrol (2-Man)"; }
            else if (role == ServiceRole.SheriffBackup) { vehName = AppearanceAndFleet.GetRandomBcsoCar(); pedHash = PedHash.Sheriff01SMY; rifle = WeaponHash.PumpShotgun; extraOfficers = 1; bColor = BlipColor.Green; name = "BCSO Sheriff (2-Man)"; }
            else if (role == ServiceRole.StatePatrol) { vehName = AppearanceAndFleet.GetRandomAiPatrolCar("polnscout3"); pedHash = PedHash.Hwaycop01SMY; rifle = WeaponHash.CarbineRifle; bColor = BlipColor.Yellow; name = "SAHP Trooper"; }
            else if (role == ServiceRole.SwatTeam) { vehName = "fbi2"; pedHash = PedHash.Swat01SMY; rifle = WeaponHash.CarbineRifle; extraOfficers = 3; bColor = BlipColor.Red; name = "SWAT / NOOSE (4-Man)"; }
            else if (role == ServiceRole.K9Unit) { vehName = AppearanceAndFleet.GetRandomAiPatrolCar("polnscout"); pedHash = PedHash.Cop01SMY; rifle = WeaponHash.CarbineRifle; addK9 = true; bColor = BlipColor.Blue; name = "LSPD K9 Unit"; }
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
                ? AppearanceAndFleet.SpawnOfficerByModel(pedHash, spawnPos + spawnRight * 2.0f, spawnHeading, rifle)
                : World.CreatePed(new Model(pedHash), spawnPos + spawnRight * 2.0f, spawnHeading);

            if (driver == null || !driver.Exists()) { veh.Delete(); return; }
            driver.IsPersistent = true;
            Function.Call(Hash.SET_ENTITY_AS_MISSION_ENTITY, driver.Handle, true, true);
            driver.SetIntoVehicle(veh, VehicleSeat.Driver);

            DispatchedUnit unit = new DispatchedUnit
            {
                Role = role, State = UnitState.EnRoute, Veh = veh, CrewPed = driver,
                SlotIndex = slotIndex, SpawnTime = Game.GameTime, LastOrderMs = Game.GameTime
            };

            VehicleSeat[] seats = { VehicleSeat.Passenger, VehicleSeat.LeftRear, VehicleSeat.RightRear };
            for (int e = 0; e < extraOfficers && e < seats.Length; e++)
            {
                Ped extra = AppearanceAndFleet.SpawnOfficerByModel(pedHash, spawnPos + spawnRight * (2.5f + e), spawnHeading, rifle);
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
                    Ped dog = World.CreatePed(dogModel, spawnPos + spawnRight * 3.0f, spawnHeading);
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

            if (IsGroundPolice(role) && TrafficStopAndALPR.State == StopState.Pursuit
                && TrafficStopAndALPR.TargetDriver != null && TrafficStopAndALPR.TargetDriver.Exists())
            {
                unit.TargetEntity = TrafficStopAndALPR.TargetDriver;
                unit.State = UnitState.Chasing;
                IssueChaseTask(unit, TrafficStopAndALPR.TargetDriver);
                PoliceData.Notify("~r~[PURSUIT]~w~ " + name + " chasing suspect!");
            }
            else if (IsGroundPolice(role) && player.IsInVehicle() && player.CurrentVehicle != null)
            {
                unit.State = UnitState.Escorting;
                IssueFollowTaskOnce(unit, GetConvoyLeader(unit, player.CurrentVehicle));
                PoliceData.Notify("~b~[DISPATCH]~w~ " + name + " following you Code " + codeLevel + "!");
            }
            else
            {
                Entity targetEnt = FindTargetForService(role);
                unit.TargetEntity = targetEnt;
                Vector3 driveTarget = (targetEnt != null && targetEnt.Exists() && !IsGroundPolice(role))
                    ? targetEnt.Position
                    : (Callouts.ActiveType != CalloutType.None && player.Position.DistanceTo(Callouts.CallLocation) > 55f
                        ? Callouts.CallLocation
                        : refPos - refFwd * (12f + slotIndex * 10f));
                unit.StagePos = driveTarget;
                Function.Call(Hash.SET_DRIVER_ABILITY, driver.Handle, 1.0f);
                Function.Call(Hash.TASK_VEHICLE_DRIVE_TO_COORD_LONGRANGE, driver.Handle, veh.Handle,
                    driveTarget.X, driveTarget.Y, driveTarget.Z, 26f, codeLevel >= 2 ? DRIVE_STYLE_CODE3 : DRIVE_STYLE_SAFE, 10.0f);
                PoliceData.Notify("~b~[DISPATCH]~w~ " + name + " en route.");
            }

            SuspectAndEvidence.PlayRadioAnim();
            PoliceData.PlayRadioBeep();
        }

        private static Entity FindTargetForService(ServiceRole role)
        {
            Ped player = Game.Player.Character;
            if (role == ServiceRole.TowTruck)
            {
                if (TrafficStopAndALPR.TargetVehicle != null && TrafficStopAndALPR.TargetVehicle.Exists())
                    return TrafficStopAndALPR.TargetVehicle;
                foreach (Vehicle v in World.GetNearbyVehicles(player.Position, 60f))
                    if (v != null && v.Exists() && v.ClassType != VehicleClass.Emergency && (v.Driver == null || !v.Driver.Exists() || v.Driver.IsDead))
                        return v;
            }
            else if (role == ServiceRole.Coroner || role == ServiceRole.EMS)
            {
                Ped best = null; float bestDist = 75f;
                foreach (Ped p in World.GetNearbyPeds(player.Position, 75f))
                {
                    if (p != null && p.Exists() && p != player && p.IsDead)
                    {
                        float d = p.Position.DistanceTo(player.Position);
                        if (d < bestDist) { bestDist = d; best = p; }
                    }
                }
                return best;
            }
            else if (role == ServiceRole.Transport)
            {
                foreach (Ped p in World.GetNearbyPeds(player.Position, 45f))
                    if (p != null && p.Exists() && SuspectAndEvidence.IsCuffed(p)) return p;
            }
            else if (role == ServiceRole.FireDept)
            {
                foreach (Vehicle v in World.GetNearbyVehicles(player.Position, 65f))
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
            bool meInVeh = me.IsInVehicle() && me.CurrentVehicle != null && me.CurrentVehicle.Exists();
            bool pursuitActive = TrafficStopAndALPR.State == StopState.Pursuit
                && TrafficStopAndALPR.TargetDriver != null && TrafficStopAndALPR.TargetDriver.Exists()
                && !TrafficStopAndALPR.TargetDriver.IsDead && !SuspectAndEvidence.IsCuffed(TrafficStopAndALPR.TargetDriver);

            // Partner follow loop
            if (PartnerPed != null && PartnerPed.Exists())
            {
                if (PartnerPed.IsDead) { PoliceData.Notify("~r~LSPD Partner is down!"); DismissPartner(); }
                else if (now - _lastPartnerTick > 650 && !PartnerWaiting)
                {
                    _lastPartnerTick = now;
                    if (meInVeh)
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

                // --- AIR SUPPORT ---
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
                    if (u.TargetEntity != desired || now - u.LastOrderMs > 5000)
                    {
                        u.TargetEntity = desired; u.LastOrderMs = now;
                        Function.Call(Hash.SET_HELI_BLADES_FULL_SPEED, u.Veh.Handle);
                        Function.Call((Hash)HASH_SET_SEARCHLIGHT, u.Veh.Handle, true, true);
                        Function.Call((Hash)HASH_TASK_HELI_CHASE, u.CrewPed.Handle, desired.Handle, -24f, -18f, 32f);
                    }
                    continue;
                }

                // --- DISMISSING / DRIVING AWAY ---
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
                        Function.Call(Hash.TASK_VEHICLE_DRIVE_WANDER, u.CrewPed.Handle, u.Veh.Handle, 18f, DRIVE_STYLE_SAFE);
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

                // --- AUTO-REMOUNT IF LEFT BEHIND OR PURSUIT STARTS ---
                if (IsGroundPolice(u.Role) && u.State == UnitState.Working)
                {
                    float distToMe = u.Veh.Position.DistanceTo(me.Position);
                    if (pursuitActive || (meInVeh && distToMe > 38f))
                    {
                        u.State = UnitState.Remounting;
                        u.RemountTime = now;
                        Function.Call(Hash.SET_VEHICLE_HANDBRAKE, u.Veh.Handle, false);
                        Function.Call((Hash)HASH_SET_MUTED_SIRENS, u.Veh.Handle, false);
                        u.Veh.IsSirenActive = true;
                        OrderCrewIntoVehicle(u);
                    }
                    continue;
                }

                // --- REMOUNTING ---
                if (u.State == UnitState.Remounting)
                {
                    if (u.CrewPed.IsInVehicle(u.Veh) || now - u.RemountTime > 6500)
                    {
                        if (!u.CrewPed.IsInVehicle(u.Veh)) u.CrewPed.SetIntoVehicle(u.Veh, VehicleSeat.Driver);
                        VehicleSeat[] seats = { VehicleSeat.Passenger, VehicleSeat.LeftRear, VehicleSeat.RightRear };
                        for (int e = 0; e < u.ExtraCrew.Count && e < seats.Length; e++)
                            if (u.ExtraCrew[e] != null && u.ExtraCrew[e].Exists() && !u.ExtraCrew[e].IsInVehicle(u.Veh))
                                u.ExtraCrew[e].SetIntoVehicle(u.Veh, seats[e]);

                        if (pursuitActive)
                        {
                            u.TargetEntity = TrafficStopAndALPR.TargetDriver;
                            u.State = UnitState.Chasing;
                            IssueChaseTask(u, TrafficStopAndALPR.TargetDriver);
                        }
                        else
                        {
                            u.State = UnitState.Escorting;
                            u.EscortTarget = null;
                            if (meInVeh) IssueFollowTaskOnce(u, GetConvoyLeader(u, me.CurrentVehicle));
                        }
                    }
                    continue;
                }

                // --- CHASING (PURSUIT) ---
                if (u.State == UnitState.Chasing)
                {
                    Ped target = u.TargetEntity as Ped;
                    if (!pursuitActive || target == null || !target.Exists() || target.IsDead || SuspectAndEvidence.IsCuffed(target))
                    {
                        u.State = UnitState.Escorting;
                        u.EscortTarget = null;
                        if (meInVeh) IssueFollowTaskOnce(u, GetConvoyLeader(u, me.CurrentVehicle));
                        continue;
                    }
                    if (!u.CrewPed.IsInVehicle(u.Veh))
                    {
                        if (u.CrewPed.Position.DistanceTo(target.Position) < 28f)
                        {
                            Function.Call(Hash.TASK_COMBAT_PED, u.CrewPed.Handle, target.Handle, 0, 16);
                            foreach (Ped ex in u.ExtraCrew)
                                if (ex != null && ex.Exists()) Function.Call(Hash.TASK_COMBAT_PED, ex.Handle, target.Handle, 0, 16);
                        }
                        else { u.State = UnitState.Remounting; u.RemountTime = now; OrderCrewIntoVehicle(u); }
                    }
                    continue;
                }

                // --- ESCORTING (USES TASK_VEHICLE_FOLLOW ONCE + AVOIDTRAFFIC 786468!) ---
                if (u.State == UnitState.Escorting)
                {
                    if (pursuitActive)
                    {
                        u.TargetEntity = TrafficStopAndALPR.TargetDriver;
                        u.State = UnitState.Chasing;
                        IssueChaseTask(u, TrafficStopAndALPR.TargetDriver);
                        continue;
                    }

                    float dMe = u.Veh.Position.DistanceTo(me.Position);
                    bool playerStopped = !meInVeh || (me.CurrentVehicle != null && me.CurrentVehicle.Speed < 2.5f);

                    // Stop cleanly right behind player when player stops or steps out
                    if (playerStopped && dMe < 30f)
                    {
                        u.EscortTarget = null;
                        u.StoppedForPlayer = true;
                        u.StuckSinceMs = 0;
                        Function.Call((Hash)HASH_TEMP_ACTION, u.CrewPed.Handle, u.Veh.Handle, 27, 2500);
                        if (u.Veh.Speed < 1.8f)
                        {
                            Function.Call(Hash.SET_VEHICLE_FORWARD_SPEED, u.Veh.Handle, 0f);
                            Function.Call(Hash.SET_VEHICLE_HANDBRAKE, u.Veh.Handle, true);
                            if (!meInVeh)
                            {
                                u.State = UnitState.Exiting;
                                u.ArrivedTime = now;
                                Function.Call((Hash)HASH_SET_MUTED_SIRENS, u.Veh.Handle, true);
                                Function.Call(Hash.CLEAR_PED_TASKS, u.CrewPed.Handle);
                                u.CrewPed.Task.LeaveVehicle(LeaveVehicleFlags.LeaveDoorOpen);
                                foreach (Ped ex in u.ExtraCrew)
                                    if (ex != null && ex.Exists()) ex.Task.LeaveVehicle(LeaveVehicleFlags.LeaveDoorOpen);
                            }
                        }
                        continue;
                    }

                    if (meInVeh && me.CurrentVehicle != null)
                    {
                        // Track stuck timer cleanly without interrupting normal driving!
                        if (u.Veh.Speed < 1.0f && dMe > 50f)
                        {
                            if (u.StuckSinceMs == 0) u.StuckSinceMs = now;
                        }
                        else u.StuckSinceMs = 0;

                        bool stuckLong = u.StuckSinceMs > 0 && (now - u.StuckSinceMs > 9000);
                        if (dMe > 180f || stuckLong)
                        {
                            float hdg; Vector3 rt;
                            Vector3 catchPos = FindSpacedRoadSpawn(me.Position, me.ForwardVector, u.SlotIndex, out hdg, out rt);
                            u.Veh.Position = catchPos;
                            u.Veh.Heading = hdg;
                            Function.Call(Hash.SET_VEHICLE_ON_GROUND_PROPERLY, u.Veh.Handle);
                            IssueFollowTaskOnce(u, GetConvoyLeader(u, me.CurrentVehicle));
                            continue;
                        }

                        // Only call TASK_VEHICLE_FOLLOW ONCE when leader changes or player resumes driving!
                        Vehicle leader = GetConvoyLeader(u, me.CurrentVehicle);
                        if (u.StoppedForPlayer || u.EscortTarget != leader || u.EscortTarget == null || !u.EscortTarget.Exists())
                        {
                            if (!playerStopped || dMe >= 30f)
                                IssueFollowTaskOnce(u, leader);
                        }
                    }
                    else if (!playerStopped || dMe >= 30f)
                    {
                        if (u.EscortTarget != me)
                        {
                            u.EscortTarget = me;
                            u.LastOrderMs = now;
                            Function.Call(Hash.SET_VEHICLE_HANDBRAKE, u.Veh.Handle, false);
                            Function.Call(Hash.SET_DRIVER_ABILITY, u.CrewPed.Handle, 1.0f);
                            Function.Call((Hash)HASH_TASK_VEHICLE_FOLLOW, u.CrewPed.Handle, u.Veh.Handle, me.Handle,
                                35f, DRIVE_STYLE_CODE3, 14);
                        }
                    }
                    continue;
                }

                // --- EN ROUTE (SERVICES) ---
                if (u.State == UnitState.EnRoute)
                {
                    if (IsGroundPolice(u.Role)) { u.State = UnitState.Escorting; continue; }

                    Vector3 dest = (u.TargetEntity != null && u.TargetEntity.Exists()) ? u.TargetEntity.Position : u.StagePos;
                    float dist = u.Veh.Position.DistanceTo(dest);
                    if (dist < 14f)
                    {
                        u.State = UnitState.Exiting;
                        u.ArrivedTime = now;
                        Function.Call(Hash.SET_VEHICLE_FORWARD_SPEED, u.Veh.Handle, 0f);
                        Function.Call(Hash.SET_VEHICLE_HANDBRAKE, u.Veh.Handle, true);
                        Function.Call((Hash)HASH_SET_MUTED_SIRENS, u.Veh.Handle, true);
                        Function.Call(Hash.CLEAR_PED_TASKS, u.CrewPed.Handle);
                        u.CrewPed.Task.LeaveVehicle(LeaveVehicleFlags.LeaveDoorOpen);
                    }
                    else if (u.Veh.Speed < 1.0f && now - u.LastOrderMs > 8000)
                    {
                        u.LastOrderMs = now;
                        Function.Call(Hash.SET_DRIVER_ABILITY, u.CrewPed.Handle, 1.0f);
                        Function.Call(Hash.TASK_VEHICLE_DRIVE_TO_COORD_LONGRANGE, u.CrewPed.Handle, u.Veh.Handle,
                            dest.X, dest.Y, dest.Z, 24f, DRIVE_STYLE_CODE3, 8.0f);
                    }
                    continue;
                }

                // --- EXITING ---
                if (u.State == UnitState.Exiting)
                {
                    if (!u.CrewPed.IsInVehicle(u.Veh))
                    {
                        u.State = UnitState.WalkingToTarget;
                        u.LastOrderMs = now;
                        if (IsGroundPolice(u.Role))
                        {
                            u.CrewPed.BlockPermanentEvents = false;
                            Vector3 watchSpot = me.Position - me.ForwardVector * 3.0f + me.RightVector * 2.0f;
                            Function.Call(Hash.TASK_GO_TO_COORD_ANY_MEANS, u.CrewPed.Handle, watchSpot.X, watchSpot.Y, watchSpot.Z, 1.5f, 0, false, DRIVE_STYLE_SAFE, 0f);
                            for (int e = 0; e < u.ExtraCrew.Count; e++)
                            {
                                Ped ex = u.ExtraCrew[e];
                                if (ex == null || !ex.Exists()) continue;
                                ex.BlockPermanentEvents = false;
                                Vector3 ep = me.Position - me.ForwardVector * (3.5f + e) - me.RightVector * 2.0f;
                                Function.Call(Hash.TASK_GO_TO_COORD_ANY_MEANS, ex.Handle, ep.X, ep.Y, ep.Z, 1.5f, 0, false, DRIVE_STYLE_SAFE, 0f);
                            }
                            PoliceData.Notify("~b~[Backup]~w~ Unit on scene assisting.");
                            u.State = UnitState.Working;
                        }
                        else if (u.TargetEntity != null && u.TargetEntity.Exists())
                        {
                            Vector3 tp = u.TargetEntity.Position;
                            Function.Call(Hash.TASK_GO_TO_COORD_ANY_MEANS, u.CrewPed.Handle, tp.X, tp.Y, tp.Z, 1.8f, 0, false, DRIVE_STYLE_SAFE, 0f);
                        }
                        else
                        {
                            PoliceData.Notify("~y~[" + u.Role + "]~w~ Arrived — no target found.");
                            StartUnitDriveAway(u);
                        }
                    }
                    else if (now - u.ArrivedTime > 4000)
                    {
                        u.CrewPed.Task.LeaveVehicle(LeaveVehicleFlags.LeaveDoorOpen);
                        u.ArrivedTime = now;
                    }
                    continue;
                }

                // --- WALKING TO TARGET ---
                if (u.State == UnitState.WalkingToTarget)
                {
                    if (u.TargetEntity == null || !u.TargetEntity.Exists()) { StartUnitDriveAway(u); continue; }
                    float walkDist = u.CrewPed.Position.DistanceTo(u.TargetEntity.Position);
                    if (walkDist <= 3.6f || now - u.LastOrderMs > 9000)
                    {
                        u.State = UnitState.Working;
                        u.WorkDoneAtMs = now + 4000;
                        Function.Call(Hash.TASK_TURN_PED_TO_FACE_ENTITY, u.CrewPed.Handle, u.TargetEntity.Handle, 600);

                        if (u.Role == ServiceRole.EMS || u.Role == ServiceRole.Coroner)
                        {
                            if (LoadAnimDict("amb@medic@standing@kneel@base", 300))
                                Function.Call(Hash.TASK_PLAY_ANIM, u.CrewPed.Handle, "amb@medic@standing@kneel@base", "base",
                                    8.0f, -8.0f, 4000, 1, 0f, false, false, false);
                            PoliceData.Notify(u.Role == ServiceRole.EMS ? "~g~[EMS]~w~ Treating patient..." : "~w~[Coroner]~w~ Examining body...");
                        }
                        else if (u.Role == ServiceRole.TowTruck)
                        {
                            if (LoadAnimDict("mini@repair", 300))
                                Function.Call(Hash.TASK_PLAY_ANIM, u.CrewPed.Handle, "mini@repair", "fixing_a_ped",
                                    8.0f, -8.0f, 3500, 48, 0f, false, false, false);
                            PoliceData.Notify("~y~[Tow]~w~ Hooking vehicle...");
                        }
                    }
                    continue;
                }

                // --- WORKING (NON-POLICE SERVICES) ---
                if (u.State == UnitState.Working && !IsGroundPolice(u.Role))
                {
                    if (!u.JobFinished && now >= u.WorkDoneAtMs)
                    {
                        u.JobFinished = true;
                        Function.Call(Hash.CLEAR_PED_TASKS, u.CrewPed.Handle);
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
            OrderCrewIntoVehicle(u);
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

            NativeItem code3All = new NativeItem("~r~Code 3: ALL UNITS + AIR-1", "LSPD, Sheriff & low-orbit Air-1!");
            code3All.Activated += (s, e) => DispatchCode3AllUnits();
            menu.Add(code3All);

            NativeItem lspdItem = new NativeItem("LSPD Patrol (2 Officers)", "Follows smoothly & overtakes!");
            lspdItem.Activated += (s, e) => DispatchService(ServiceRole.LocalPatrol, 3);
            menu.Add(lspdItem);

            NativeItem sheriffItem = new NativeItem("BCSO Sheriff (2 Deputies)", "Uses bcsoalamo / bcsostanier!");
            sheriffItem.Activated += (s, e) => DispatchService(ServiceRole.SheriffBackup, 3);
            menu.Add(sheriffItem);

            NativeItem stateItem = new NativeItem("SAHP State Trooper", "Fast escort & pursuit unit.");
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
