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

    public enum UnitState
    {
        EnRoute,
        EnteringVehicleForPursuit,
        EnteringVehicleToFollow,
        Chasing,
        OnScene,
        Working,
        Dismissing,
        DrivingAway
    }

    public class DispatchedUnit
    {
        public ServiceRole Role;
        public UnitState State;
        public Vehicle Veh;
        public Ped CrewPed;
        public List<Ped> ExtraCrew = new List<Ped>();
        public WeaponHash AssignedRifle = WeaponHash.Unarmed;
        public Entity TargetEntity;
        public Vector3 Destination;
        public Vector3 ParkOffset;
        public Blip UnitBlip;
        public int SpawnTime;
        public int ArrivedTime;
        public int StateEnteredMs;
        public int LastTaskMs;
        public int LastRouteUpdateMs;
        public int LastMoveCheckMs;
        public int LastChaseReissueMs;
        public int LastChaseTargetVehHandle;
        public Vector3 LastMovePos;
        public int WorkDoneAtMs;
        public int DismissTime;
        public int CodeLevel = 3;
        public bool Arrived;
        public bool ApproachSlowed;
        public bool ArmedForAction;
        public bool WorkingAnimStarted;
        public bool HoldingPerimeter;
    }

    public static class PartnerAndBackup
    {
        private const ulong HASH_SET_MUTED_SIRENS = 0xD8050E0EB60CF274;
        private const ulong HASH_TASK_HELI_CHASE = 0xAC83B1DB38D0ADA0;
        private const ulong HASH_SET_SEARCHLIGHT = 0x14E85C5EE7A4D542;
        private const ulong HASH_GET_CLOSEST_VEHICLE_NODE_WITH_HEADING = 0xFF071FB798B803B0;
        private const ulong HASH_TASK_VEHICLE_MISSION = 0x659427E0EF36BCDE;
        private const ulong HASH_TASK_VEHICLE_MISSION_PED_TARGET = 0x9454528DF15D657A;
        private const ulong HASH_TASK_VEHICLE_MISSION_COORS_TARGET = 0xF0AF20AA7731F8C3;
        private const ulong HASH_SET_DRIVER_RACING_MODIFIER = 0xDED5AF5A0EA4B297;
        private const ulong HASH_TASK_AIM_GUN_AT_ENTITY = 0x9B53BB6E8943AF53;
        private const ulong HASH_TASK_TURN_PED_TO_FACE_ENTITY = 0x5AD23D40115353AC;
        private const ulong HASH_IS_PED_GETTING_INTO_A_VEHICLE = 0xBB062B2B5722478E;
        private const ulong HASH_IS_PED_IN_COMBAT = 0x4859F1FC66A6278E;

        private const int DRIVE_STYLE_CODE3 = 786468;
        private const int DRIVE_STYLE_CODE2 = 786603;
        private const int DRIVE_STYLE_NORMAL = 786603;

        public static Ped PartnerPed = null;
        public static Blip PartnerBlip = null;
        public static bool PartnerWaiting = false;
        public static bool BackupFollowMode = true;

        private static int _lastPartnerTick = 0;
        private static int _lastPartnerTaskMs = 0;
        private static int _lastUnitCombatScanMs = 0;
        private static readonly Dictionary<int, int> _pedLastTarget = new Dictionary<int, int>();

        public static readonly List<DispatchedUnit> ActiveUnits = new List<DispatchedUnit>();

        private static bool IsGroundPolice(ServiceRole role)
        {
            return role == ServiceRole.LocalPatrol || role == ServiceRole.SheriffBackup ||
                   role == ServiceRole.StatePatrol || role == ServiceRole.SwatTeam ||
                   role == ServiceRole.K9Unit;
        }

        private static bool IsK9Dog(DispatchedUnit u, Ped p)
        {
            return u.Role == ServiceRole.K9Unit && p != u.CrewPed;
        }

        private static bool IsPedGettingInCar(Ped p)
        {
            return p != null && p.Exists() && Function.Call<bool>((Hash)HASH_IS_PED_GETTING_INTO_A_VEHICLE, p.Handle);
        }

        private static bool IsPedInCombatWith(Ped p, Ped target)
        {
            if (p == null || !p.Exists() || target == null || !target.Exists()) return false;
            return Function.Call<bool>((Hash)HASH_IS_PED_IN_COMBAT, p.Handle, target.Handle);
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

        private static Vector3 GetStaggeredSceneDestination(Vector3 sceneCenter, int slot)
        {
            Vector3 baseRoad = SnapToStreet(sceneCenter);
            if (TrafficStopAndALPR.TargetVehicle != null && TrafficStopAndALPR.TargetVehicle.Exists() &&
                (TrafficStopAndALPR.State == StopState.PullingOver ||
                 TrafficStopAndALPR.State == StopState.Stopped ||
                 TrafficStopAndALPR.State == StopState.FelonyStop))
            {
                Vehicle tv = TrafficStopAndALPR.TargetVehicle;
                float backDist = 11f + (slot * 7.5f);
                float sideDist = (slot % 2 == 0) ? -2.2f : 2.8f;
                return SnapToStreet(tv.Position - tv.ForwardVector * backDist + tv.RightVector * sideDist);
            }

            float angle = (slot * 55f) * (float)(Math.PI / 180.0);
            Vector3 off = new Vector3((float)Math.Cos(angle) * 10f, (float)Math.Sin(angle) * 10f, 0f);
            Vector3 candidate = SnapToStreet(baseRoad + off);
            if (candidate.DistanceTo(sceneCenter) > 28f) return baseRoad;
            return candidate;
        }

        private static string GetEupModelForRole(ServiceRole role)
        {
            if (role == ServiceRole.LocalPatrol || role == ServiceRole.K9Unit)
                return AppearanceAndFleet.GetRandomLspdPed();
            if (role == ServiceRole.SheriffBackup)
                return AppearanceAndFleet.GetRandomBcsoPed();
            if (role == ServiceRole.StatePatrol)
                return AppearanceAndFleet.GetRandomSahpPed();
            if (role == ServiceRole.SwatTeam)
                return AppearanceAndFleet.GetRandomSwatPed();
            if (role == ServiceRole.EMS)
                return AppearanceAndFleet.GetRandomEmsPed();
            if (role == ServiceRole.FireDept)
                return AppearanceAndFleet.GetFirePed();
            if (role == ServiceRole.Coroner)
                return AppearanceAndFleet.GetRandomCoronerPed();
            return "";
        }

        private static void PlayBackupRadio(ServiceRole role, int codeLevel)
        {
            if (role == ServiceRole.LocalPatrol)
            {
                if (codeLevel == 2)
                    AiChat.PlayRadioExchange("bk_lspd_2",
                        "Dispatch, Sam forty-four, send a Code Two unit to back me up.",
                        "Copy Sam forty-four, LSPD unit responding Code Two.",
                        "Dispatch, SAM-44 requesting Code 2 backup.",
                        "Copy SAM-44, LSPD unit en route Code 2.", true);
                else
                    AiChat.PlayRadioExchange("bk_lspd_3",
                        "Dispatch, Sam forty-four, requesting Code Three backup to my location!",
                        "Copy Sam forty-four, LSPD unit en route Code Three.",
                        "Dispatch, SAM-44 requesting Code 3 backup!",
                        "Copy SAM-44, LSPD unit en route Code 3.", true);
            }
            else if (role == ServiceRole.SheriffBackup)
                AiChat.PlayRadioExchange("bk_bcso",
                    "Dispatch, Sam forty-four, requesting county sheriff backup.",
                    "Copy Sam forty-four, Blaine County Sheriff unit en route.",
                    "Dispatch, SAM-44 requesting Sheriff backup.",
                    "Copy SAM-44, BCSO deputy en route.", true);
            else if (role == ServiceRole.StatePatrol)
                AiChat.PlayRadioExchange("bk_sahp",
                    "Dispatch, Sam forty-four, requesting highway patrol backup.",
                    "Copy Sam forty-four, State Trooper responding to your location.",
                    "Dispatch, SAM-44 requesting SAHP Trooper.",
                    "Copy SAM-44, SAHP Trooper responding.", true);
            else if (role == ServiceRole.SwatTeam)
                AiChat.PlayRadioExchange("bk_swat",
                    "Dispatch, Sam forty-four, requesting SWAT tactical team!",
                    "Copy Sam forty-four, SWAT rolling Code Three to your twenty.",
                    "Dispatch, SAM-44 requesting SWAT!",
                    "Copy SAM-44, SWAT rolling Code 3.", true);
            else if (role == ServiceRole.K9Unit)
                AiChat.PlayRadioExchange("bk_k9",
                    "Dispatch, Sam forty-four, requesting a K-nine unit.",
                    "Copy Sam forty-four, K-nine unit is en route.",
                    "Dispatch, SAM-44 requesting K9 unit.",
                    "Copy SAM-44, K9 unit en route.", true);
            else if (role == ServiceRole.AirSupport)
                AiChat.PlayRadioExchange("bk_air",
                    "Dispatch, Sam forty-four, requesting Air One overhead.",
                    "Copy Sam forty-four, Air One lifting off to your location.",
                    "Dispatch, SAM-44 requesting Air-1.",
                    "Copy SAM-44, Air-1 en route overhead.", true);
            else if (role == ServiceRole.Transport)
                AiChat.PlayRadioExchange("bk_trans",
                    "Dispatch, Sam forty-four, requesting prisoner transport.",
                    "Copy Sam forty-four, transport van dispatched.",
                    "Dispatch, SAM-44 requesting prisoner transport.",
                    "Copy SAM-44, transport van en route.", true);
            else if (role == ServiceRole.EMS)
                AiChat.PlayRadioExchange("bk_ems",
                    "Dispatch, Sam forty-four, requesting paramedics to my location.",
                    "Copy Sam forty-four, EMS ambulance rolling Code Three.",
                    "Dispatch, SAM-44 requesting EMS.",
                    "Copy SAM-44, EMS rolling Code 3.", true);
            else if (role == ServiceRole.FireDept)
                AiChat.PlayRadioExchange("bk_fire",
                    "Dispatch, Sam forty-four, requesting fire department.",
                    "Copy Sam forty-four, fire engine responding.",
                    "Dispatch, SAM-44 requesting Fire Dept.",
                    "Copy SAM-44, Fire engine responding.", true);
            else if (role == ServiceRole.Coroner)
                AiChat.PlayRadioExchange("bk_coroner",
                    "Dispatch, Sam forty-four, requesting the coroner for a D-O-A.",
                    "Copy Sam forty-four, coroner unit is en route.",
                    "Dispatch, SAM-44 requesting Coroner (DOA).",
                    "Copy SAM-44, Coroner unit en route.", true);
            else if (role == ServiceRole.TowTruck)
                AiChat.PlayRadioExchange("bk_tow",
                    "Dispatch, Sam forty-four, requesting a flatbed tow truck.",
                    "Copy Sam forty-four, tow truck dispatched to your twenty.",
                    "Dispatch, SAM-44 requesting flatbed tow.",
                    "Copy SAM-44, tow truck dispatched.", true);
        }

        private static Ped SpawnCleanDriver(string modelName, PedHash fallbackHash, Vector3 pos, float heading)
        {
            Model m = AppearanceAndFleet.ResolvePedModel(modelName, fallbackHash);
            Ped p = World.CreatePed(m, pos, heading);
            if (p != null && p.Exists())
            {
                if (!string.IsNullOrEmpty(modelName))
                    Function.Call(Hash.SET_PED_RANDOM_COMPONENT_VARIATION, p.Handle, 0);
                else
                    Function.Call(Hash.SET_PED_DEFAULT_COMPONENT_VARIATION, p.Handle);
                p.Armor = 100;
            }
            return p;
        }

        private static void ArmOfficerForScene(Ped p, WeaponHash rifle)
        {
            if (p == null || !p.Exists() || p.IsDead) return;
            PoliceData.SetAsScriptedOfficer(p);
            p.Weapons.Give(WeaponHash.CombatPistol, 150, false, true);
            p.Weapons.Give(WeaponHash.StunGun, 1, false, true);
            if (rifle != WeaponHash.Unarmed)
                p.Weapons.Give(rifle, 240, false, true);
        }

        private static void ArmUnitForAction(DispatchedUnit u)
        {
            if (u.ArmedForAction) return;
            if (!IsGroundPolice(u.Role) && u.Role != ServiceRole.Transport) return;
            u.ArmedForAction = true;

            ArmOfficerForScene(u.CrewPed, u.AssignedRifle);
            foreach (Ped ex in u.ExtraCrew)
            {
                if (ex == null || !ex.Exists()) continue;
                if (IsK9Dog(u, ex))
                {
                    ex.RelationshipGroup = Game.Player.Character.RelationshipGroup;
                    continue;
                }
                ArmOfficerForScene(ex, u.AssignedRifle);
            }
        }

        private static void SetOfficerCrewEventsBlocked(DispatchedUnit u, bool blocked)
        {
            if (u.CrewPed != null && u.CrewPed.Exists())
            {
                u.CrewPed.BlockPermanentEvents = blocked;
                Function.Call(Hash.SET_BLOCKING_OF_NON_TEMPORARY_EVENTS, u.CrewPed.Handle, blocked);
            }
            foreach (Ped ex in u.ExtraCrew)
            {
                if (ex != null && ex.Exists())
                {
                    ex.BlockPermanentEvents = blocked;
                    Function.Call(Hash.SET_BLOCKING_OF_NON_TEMPORARY_EVENTS, ex.Handle, blocked);
                }
            }
        }

        private static void IssueEnRouteDriveTask(DispatchedUnit u, float speed)
        {
            if (u.CrewPed == null || !u.CrewPed.Exists() || u.Veh == null || !u.Veh.Exists()) return;
            Vector3 target = u.Destination;
            u.LastRouteUpdateMs = Game.GameTime;

            int driveStyle = u.CodeLevel >= 3 ? DRIVE_STYLE_CODE3 : DRIVE_STYLE_CODE2;
            Function.Call(Hash.SET_VEHICLE_HANDBRAKE, u.Veh.Handle, false);
            Function.Call(Hash.SET_DRIVER_ABILITY, u.CrewPed.Handle, 1.0f);
            Function.Call(Hash.SET_DRIVER_AGGRESSIVENESS, u.CrewPed.Handle, u.CodeLevel >= 3 ? 0.35f : 0.25f);
            Function.Call((Hash)HASH_SET_DRIVER_RACING_MODIFIER, u.CrewPed.Handle, u.CodeLevel >= 3 ? 1.0f : 0.5f);
            Function.Call((Hash)HASH_TASK_VEHICLE_MISSION_COORS_TARGET, u.CrewPed.Handle, u.Veh.Handle,
                target.X, target.Y, target.Z, 4, speed, driveStyle, 8.0f, 12.0f, false);
            Function.Call(Hash.SET_PED_KEEP_TASK, u.CrewPed.Handle, true);
        }

        private static void CommandCrewIntoVehicle(DispatchedUnit u, int timeoutMs = 8000)
        {
            if (u.Veh == null || !u.Veh.Exists()) return;
            if (u.CrewPed != null && u.CrewPed.Exists() && !u.CrewPed.IsInVehicle(u.Veh) && !IsPedGettingInCar(u.CrewPed))
            {
                Function.Call(Hash.TASK_ENTER_VEHICLE, u.CrewPed.Handle, u.Veh.Handle, timeoutMs, -1, 2.2f, 1, 0);
            }

            int[] seatIndices = { 0, 1, 2 };
            for (int e = 0; e < u.ExtraCrew.Count; e++)
            {
                Ped ex = u.ExtraCrew[e];
                if (ex == null || !ex.Exists() || ex.IsDead || ex.IsInVehicle(u.Veh) || IsPedGettingInCar(ex)) continue;
                int seatIdx = e < seatIndices.Length ? seatIndices[e] : 0;
                Function.Call(Hash.TASK_ENTER_VEHICLE, ex.Handle, u.Veh.Handle, timeoutMs, seatIdx, 2.2f, 1, 0);
            }
        }

        private static void ForceCrewIntoVehicle(DispatchedUnit u)
        {
            if (u.Veh == null || !u.Veh.Exists()) return;
            if (u.CrewPed != null && u.CrewPed.Exists() && !u.CrewPed.IsInVehicle(u.Veh))
                u.CrewPed.SetIntoVehicle(u.Veh, VehicleSeat.Driver);

            VehicleSeat[] seats = { VehicleSeat.Passenger, VehicleSeat.LeftRear, VehicleSeat.RightRear };
            for (int e = 0; e < u.ExtraCrew.Count && e < seats.Length; e++)
            {
                Ped ex = u.ExtraCrew[e];
                if (ex != null && ex.Exists() && !ex.IsDead && !ex.IsInVehicle(u.Veh))
                    ex.SetIntoVehicle(u.Veh, seats[e]);
            }
        }

        private static bool IsFriendlyPed(Ped p)
        {
            if (p == null || !p.Exists()) return true;
            Ped me = Game.Player.Character;
            if (p == me) return true;
            if (PartnerPed != null && p == PartnerPed) return true;
            foreach (DispatchedUnit u in ActiveUnits)
            {
                if (u.CrewPed == p) return true;
                if (u.ExtraCrew.Contains(p)) return true;
            }
            int pedType = Function.Call<int>(Hash.GET_PED_TYPE, p.Handle);
            if (pedType == 6 || pedType == 27 || pedType == 20) return true;
            return false;
        }

        private static Ped GetActivePursuitSuspect()
        {
            if (TrafficStopAndALPR.State == StopState.Pursuit
                && TrafficStopAndALPR.TargetDriver != null && TrafficStopAndALPR.TargetDriver.Exists()
                && !TrafficStopAndALPR.TargetDriver.IsDead && !SuspectAndEvidence.IsCuffed(TrafficStopAndALPR.TargetDriver))
                return TrafficStopAndALPR.TargetDriver;

            if (Callouts.ActiveType != CalloutType.None)
            {
                foreach (Ped s in Callouts.CallSuspects)
                {
                    if (s != null && s.Exists() && !s.IsDead && !SuspectAndEvidence.IsCuffed(s) && s.IsFleeing)
                        return s;
                }
            }
            return null;
        }

        private static Ped FindNearestActiveThreat(Vector3 origin, float maxRange)
        {
            Ped best = null;
            float bestDist = maxRange;
            Ped me = Game.Player.Character;

            if (Callouts.ActiveType != CalloutType.None)
            {
                foreach (Ped s in Callouts.CallSuspects)
                {
                    if (s == null || !s.Exists() || s.IsDead || SuspectAndEvidence.IsCuffed(s)) continue;
                    float d = s.Position.DistanceTo(origin);
                    if (d < bestDist)
                    {
                        bool hostile = Callouts.ActiveType == CalloutType.ArmedRobbery
                            || Callouts.ActiveType == CalloutType.ShotsFired
                            || s.IsShooting || s.IsInCombat || s.IsFleeing;
                        if (hostile) { bestDist = d; best = s; }
                    }
                }
                if (best != null) return best;
            }

            Ped pursuitSuspect = GetActivePursuitSuspect();
            if (pursuitSuspect != null && pursuitSuspect.Position.DistanceTo(origin) < maxRange)
                return pursuitSuspect;

            foreach (Ped p in World.GetNearbyPeds(origin, maxRange))
            {
                if (p == null || !p.Exists() || p.IsDead || IsFriendlyPed(p) || SuspectAndEvidence.IsCuffed(p)) continue;
                bool attackingUs = p.IsShooting || IsPedInCombatWith(p, me)
                    || (PartnerPed != null && PartnerPed.Exists() && IsPedInCombatWith(p, PartnerPed));
                if (!attackingUs)
                {
                    foreach (DispatchedUnit u in ActiveUnits)
                    {
                        if (!IsGroundPolice(u.Role)) continue;
                        if (u.CrewPed != null && u.CrewPed.Exists() && IsPedInCombatWith(p, u.CrewPed)) { attackingUs = true; break; }
                    }
                }
                if (attackingUs)
                {
                    float d = p.Position.DistanceTo(origin);
                    if (d < bestDist) { bestDist = d; best = p; }
                }
            }

            return best;
        }

        private static Vector3 GetLiveScenePosition()
        {
            Ped me = Game.Player.Character;
            Ped pursuitSuspect = GetActivePursuitSuspect();
            if (pursuitSuspect != null) return pursuitSuspect.Position;

            if ((TrafficStopAndALPR.State == StopState.PullingOver
                || TrafficStopAndALPR.State == StopState.Stopped
                || TrafficStopAndALPR.State == StopState.FelonyStop)
                && TrafficStopAndALPR.TargetVehicle != null && TrafficStopAndALPR.TargetVehicle.Exists())
                return TrafficStopAndALPR.TargetVehicle.Position;

            if (Callouts.ActiveType != CalloutType.None && Callouts.CallLocation != Vector3.Zero)
                return Callouts.CallLocation;

            return me.Position;
        }

        private static void AssignOfficerCombatTask(Ped cop, Ped threat, bool isDog, WeaponHash preferredRifle, int now)
        {
            if (cop == null || !cop.Exists() || cop.IsDead || threat == null || !threat.Exists() || threat.IsDead) return;

            int prevTarget = 0;
            bool sameTarget = _pedLastTarget.TryGetValue(cop.Handle, out prevTarget) && prevTarget == threat.Handle;
            if (sameTarget && IsPedInCombatWith(cop, threat)) return;

            _pedLastTarget[cop.Handle] = threat.Handle;
            if (!isDog)
            {
                if (threat.IsFleeing && !threat.IsShooting && cop.Weapons.HasWeapon(WeaponHash.StunGun))
                    cop.Weapons.Select(WeaponHash.StunGun, true);
                else if (preferredRifle != WeaponHash.Unarmed && cop.Weapons.HasWeapon(preferredRifle))
                    cop.Weapons.Select(preferredRifle, true);
                else if (cop.Weapons.HasWeapon(WeaponHash.CombatPistol))
                    cop.Weapons.Select(WeaponHash.CombatPistol, true);
            }
            Function.Call(Hash.TASK_COMBAT_PED, cop.Handle, threat.Handle, 0, 16);
        }

        public static void SpawnPartner()
        {
            DismissPartner();
            Ped player = Game.Player.Character;
            Vector3 spawnPos = player.Position - player.RightVector * 2.2f;
            string partnerModel = AppearanceAndFleet.GetRandomLspdPed();
            PartnerPed = AppearanceAndFleet.SpawnOfficerByName(partnerModel, PedHash.Cop01SMY, spawnPos, player.Heading, WeaponHash.CarbineRifle);
            if (PartnerPed == null || !PartnerPed.Exists()) return;

            PartnerPed.BlockPermanentEvents = false;
            PartnerPed.IsPersistent = true;
            Function.Call(Hash.SET_ENTITY_AS_MISSION_ENTITY, PartnerPed.Handle, true, true);
            PartnerBlip = PartnerPed.AddBlip();
            PartnerBlip.Color = BlipColor.Blue;
            PartnerBlip.Scale = 0.7f;
            PartnerBlip.Name = "Partner: LSPD Officer";

            PartnerWaiting = false;
            PoliceData.Notify("~b~[Partner]~w~ Partner is 10-41 with you.");
        }

        public static void DismissPartner()
        {
            if (PartnerPed != null && PartnerPed.Exists()) _pedLastTarget.Remove(PartnerPed.Handle);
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
            int now = Game.GameTime;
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

                u.HoldingPerimeter = false;
                u.TargetEntity = fleeingSuspect;
                ArmUnitForAction(u);
                Function.Call(Hash.SET_VEHICLE_HANDBRAKE, u.Veh.Handle, false);
                Function.Call((Hash)HASH_SET_MUTED_SIRENS, u.Veh.Handle, false);
                u.Veh.IsSirenActive = true;

                if (!fleeingSuspect.IsInVehicle() && u.CrewPed.Position.DistanceTo(fleeingSuspect.Position) < 42f)
                {
                    u.State = UnitState.OnScene;
                    u.StateEnteredMs = now;
                    SetOfficerCrewEventsBlocked(u, false);
                    if (u.CrewPed.IsInVehicle()) u.CrewPed.Task.LeaveVehicle(LeaveVehicleFlags.LeaveDoorOpen);
                    AssignOfficerCombatTask(u.CrewPed, fleeingSuspect, false, u.AssignedRifle, now);
                    foreach (Ped ex in u.ExtraCrew)
                    {
                        if (ex == null || !ex.Exists() || ex.IsDead) continue;
                        if (ex.IsInVehicle()) ex.Task.LeaveVehicle(LeaveVehicleFlags.LeaveDoorOpen);
                        AssignOfficerCombatTask(ex, fleeingSuspect, IsK9Dog(u, ex), u.AssignedRifle, now);
                    }
                    continue;
                }

                if (!u.CrewPed.IsInVehicle(u.Veh))
                {
                    u.State = UnitState.EnteringVehicleForPursuit;
                    u.StateEnteredMs = now;
                    SetOfficerCrewEventsBlocked(u, true);
                    CommandCrewIntoVehicle(u, 7000);
                }
                else
                {
                    u.State = UnitState.Chasing;
                    u.StateEnteredMs = now;
                    IssueChaseTask(u, fleeingSuspect, chaseSlot++);
                }
            }
        }

        private static void IssueChaseTask(DispatchedUnit u, Ped suspect, int slot)
        {
            if (u.CrewPed == null || !u.CrewPed.Exists() || u.Veh == null || !u.Veh.Exists() || suspect == null || !suspect.Exists()) return;

            SetOfficerCrewEventsBlocked(u, true);
            Function.Call(Hash.SET_VEHICLE_HANDBRAKE, u.Veh.Handle, false);
            Function.Call(Hash.SET_VEHICLE_ENGINE_ON, u.Veh.Handle, true, true, false);
            Function.Call(Hash.CLEAR_PED_TASKS, u.CrewPed.Handle);
            Function.Call(Hash.SET_DRIVER_ABILITY, u.CrewPed.Handle, 1.0f);
            Function.Call(Hash.SET_DRIVER_AGGRESSIVENESS, u.CrewPed.Handle, 0.75f);
            Function.Call((Hash)HASH_SET_DRIVER_RACING_MODIFIER, u.CrewPed.Handle, 1.0f);

            bool inVeh = suspect.IsInVehicle() && suspect.CurrentVehicle != null && suspect.CurrentVehicle.Exists();
            if (inVeh)
            {
                Vehicle targetVeh = suspect.CurrentVehicle;
                u.LastChaseTargetVehHandle = targetVeh.Handle;
                // Rockstar missionType 2 = Pursue / Intercept target vehicle dynamically!
                Function.Call((Hash)HASH_TASK_VEHICLE_MISSION, u.CrewPed.Handle, u.Veh.Handle, targetVeh.Handle,
                    2, 42f, DRIVE_STYLE_CODE3, 7.0f + (slot * 4f), 12.0f, false);
            }
            else
            {
                u.LastChaseTargetVehHandle = 0;
                Function.Call((Hash)HASH_TASK_VEHICLE_MISSION_PED_TARGET, u.CrewPed.Handle, u.Veh.Handle, suspect.Handle,
                    2, 30f, DRIVE_STYLE_CODE3, 14.0f, 10.0f, false);
            }

            u.LastChaseReissueMs = Game.GameTime;
            Function.Call(Hash.SET_PED_KEEP_TASK, u.CrewPed.Handle, true);
        }

        public static void RegroupAllBackupOnPlayer()
        {
            Ped me = Game.Player.Character;
            int now = Game.GameTime;
            int count = 0;

            for (int i = 0; i < ActiveUnits.Count; i++)
            {
                DispatchedUnit u = ActiveUnits[i];
                if (!IsGroundPolice(u.Role) || u.State == UnitState.Dismissing || u.State == UnitState.DrivingAway) continue;
                if (u.Veh == null || !u.Veh.Exists() || u.CrewPed == null || !u.CrewPed.Exists()) continue;

                u.HoldingPerimeter = false;
                float dist = u.CrewPed.Position.DistanceTo(me.Position);

                if (dist > 35f || me.IsInVehicle())
                {
                    u.Destination = GetStaggeredSceneDestination(me.Position, i);
                    if (u.CrewPed.IsInVehicle(u.Veh))
                    {
                        u.State = UnitState.EnRoute;
                        u.ApproachSlowed = false;
                        u.CodeLevel = 3;
                        u.Veh.IsSirenActive = true;
                        Function.Call((Hash)HASH_SET_MUTED_SIRENS, u.Veh.Handle, false);
                        IssueEnRouteDriveTask(u, 24f);
                    }
                    else
                    {
                        u.State = UnitState.EnteringVehicleToFollow;
                        u.StateEnteredMs = now;
                        SetOfficerCrewEventsBlocked(u, true);
                        CommandCrewIntoVehicle(u, 7500);
                    }
                    count++;
                }
                else
                {
                    Vector3 flank = me.Position - me.ForwardVector * (3.5f + i * 2.0f) + me.RightVector * (i % 2 == 0 ? 2.5f : -2.5f);
                    Function.Call(Hash.TASK_GO_TO_COORD_ANY_MEANS, u.CrewPed.Handle, flank.X, flank.Y, flank.Z, 2.2f, 0, false, DRIVE_STYLE_NORMAL, 0f);
                    foreach (Ped ex in u.ExtraCrew)
                    {
                        if (ex == null || !ex.Exists() || ex.IsDead) continue;
                        Vector3 exPos = flank + me.RightVector * 1.5f;
                        Function.Call(Hash.TASK_GO_TO_COORD_ANY_MEANS, ex.Handle, exPos.X, exPos.Y, exPos.Z, 2.2f, 0, false, DRIVE_STYLE_NORMAL, 0f);
                    }
                    count++;
                }
            }
            PoliceData.Notify(count > 0 ? "~b~[Backup]~w~ All units regrouping on your position!" : "~y~No active backup units.");
        }

        public static void OrderBackupReturnToCars()
        {
            int now = Game.GameTime;
            int count = 0;
            foreach (DispatchedUnit u in ActiveUnits)
            {
                if (!IsGroundPolice(u.Role) || u.State == UnitState.Dismissing || u.State == UnitState.DrivingAway) continue;
                u.HoldingPerimeter = true;
                u.State = UnitState.EnteringVehicleToFollow;
                u.StateEnteredMs = now;
                u.Destination = u.Veh.Position;
                SetOfficerCrewEventsBlocked(u, true);
                CommandCrewIntoVehicle(u, 7500);
                count++;
            }
            PoliceData.Notify(count > 0 ? "~b~[Backup]~w~ Units returning to cruisers." : "~y~No active backup units.");
        }

        public static void DispatchCode3AllUnits()
        {
            bool prevSup = AiChat.SuppressRadio;
            AiChat.SuppressRadio = true;
            try
            {
                DispatchService(ServiceRole.LocalPatrol, 3);
                DispatchService(ServiceRole.SheriffBackup, 3);
                DispatchService(ServiceRole.AirSupport, 3);
            }
            finally { AiChat.SuppressRadio = prevSup; }

            PoliceData.Notify("~r~[CODE 3 ALL UNITS]~w~ LSPD, Sheriff & Air-1 responding!");
            AiChat.PlayRadioExchange(
                "bk_all_code3",
                "Dispatch, Sam forty-four, requesting all units Code Three to my location!",
                "All units respond Code Three to Sam forty-four. LSPD, Sheriff, and Air One en route!",
                "Dispatch, SAM-44, send ALL UNITS Code 3!",
                "All units Code 3 — LSPD, Sheriff & Air-1 en route!",
                true);
        }

        public static void DispatchService(ServiceRole role, int codeLevel = 3)
        {
            Ped player = Game.Player.Character;
            Vector3 playerPos = player.Position;
            Ped pursuitSuspect = GetActivePursuitSuspect();
            bool pursuitActive = pursuitSuspect != null;
            bool calloutActive = Callouts.ActiveType != CalloutType.None;

            Vector3 scenePos = GetLiveScenePosition();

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

                Ped pilot = AppearanceAndFleet.SpawnOfficerByName(AppearanceAndFleet.GetAirPilotPed(), PedHash.Cop01SMY, heliSpawn + Vector3.WorldUp * 2f, player.Heading);
                if (pilot == null || !pilot.Exists()) { heli.Delete(); return; }
                pilot.IsPersistent = true;
                pilot.SetIntoVehicle(heli, VehicleSeat.Driver);

                Entity heliTarget = pursuitActive ? (Entity)pursuitSuspect : (Entity)player;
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
                PlayBackupRadio(ServiceRole.AirSupport, codeLevel);
                return;
            }

            int slot = ActiveUnits.Count;
            float spawnDistance = 110f + (slot * 25f);
            Vector3 probePos = scenePos - player.ForwardVector * spawnDistance;
            Vector3 spawnPos;
            float spawnHeading;
            GetRoadSpawnAndHeading(probePos, scenePos, out spawnPos, out spawnHeading);
            if (spawnPos == Vector3.Zero || spawnPos.DistanceTo(scenePos) < 40f)
            {
                spawnPos = SnapToStreet(scenePos - player.ForwardVector * 85f + player.RightVector * 5f);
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
            if (codeLevel == 2)
            {
                veh.IsSirenActive = true;
                Function.Call((Hash)HASH_SET_MUTED_SIRENS, veh.Handle, true);
            }
            else if (codeLevel >= 3)
            {
                Function.Call((Hash)HASH_SET_MUTED_SIRENS, veh.Handle, false);
                veh.IsSirenActive = true;
            }

            Ped driver = SpawnCleanDriver(GetEupModelForRole(role), pedHash, spawnPos + new Vector3(1f, 1f, 0f), spawnHeading);
            if (driver == null || !driver.Exists()) { veh.Delete(); return; }
            driver.IsPersistent = true;
            driver.BlockPermanentEvents = true;
            Function.Call(Hash.SET_BLOCKING_OF_NON_TEMPORARY_EVENTS, driver.Handle, true);
            Function.Call(Hash.SET_ENTITY_AS_MISSION_ENTITY, driver.Handle, true, true);
            driver.SetIntoVehicle(veh, VehicleSeat.Driver);

            DispatchedUnit unit = new DispatchedUnit
            {
                Role = role,
                State = UnitState.EnRoute,
                Veh = veh,
                CrewPed = driver,
                AssignedRifle = rifle,
                Destination = scenePos,
                CodeLevel = codeLevel,
                SpawnTime = Game.GameTime,
                StateEnteredMs = Game.GameTime,
                LastMoveCheckMs = Game.GameTime,
                LastMovePos = veh.Position,
                Arrived = false,
                ApproachSlowed = false,
                ArmedForAction = false,
                WorkingAnimStarted = false,
                HoldingPerimeter = !BackupFollowMode
            };

            VehicleSeat[] seats = { VehicleSeat.Passenger, VehicleSeat.LeftRear, VehicleSeat.RightRear };
            for (int e = 0; e < extraOfficers && e < seats.Length; e++)
            {
                Ped extra = SpawnCleanDriver(GetEupModelForRole(role), pedHash, spawnPos + new Vector3(2f + e, 1f, 0f), spawnHeading);
                if (extra != null && extra.Exists())
                {
                    extra.IsPersistent = true;
                    extra.BlockPermanentEvents = true;
                    Function.Call(Hash.SET_BLOCKING_OF_NON_TEMPORARY_EVENTS, extra.Handle, true);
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
                        dog.BlockPermanentEvents = true;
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

            if (pursuitActive && IsGroundPolice(role))
            {
                ArmUnitForAction(unit);
                unit.TargetEntity = pursuitSuspect;
                unit.State = UnitState.Chasing;
                IssueChaseTask(unit, pursuitSuspect, slot);
                PoliceData.Notify("~r~[PURSUIT]~w~ " + name + " chasing suspect!");
            }
            else
            {
                Vector3 roadDest = GetStaggeredSceneDestination(scenePos, slot);
                unit.Destination = roadDest;
                unit.State = UnitState.EnRoute;
                IssueEnRouteDriveTask(unit, codeLevel >= 3 ? 25f : 18f);

                string codeTag = codeLevel >= 3 ? "Code 3" : (codeLevel == 2 ? "Code 2" : "Code 1");
                string destLabel = calloutActive ? Callouts.CallTitle : "Your Location";
                PoliceData.Notify("~b~[DISPATCH]~w~ " + name + " en route " + codeTag + " to " + destLabel + ".");
            }

            SuspectAndEvidence.PlayRadioAnim();
            PoliceData.PlayRadioBeep();
            PlayBackupRadio(role, codeLevel);
        }

        private static Entity FindTargetForService(ServiceRole role, Vector3 centerPos)
        {
            if (role == ServiceRole.TowTruck)
            {
                if (TrafficStopAndALPR.TargetVehicle != null && TrafficStopAndALPR.TargetVehicle.Exists())
                    return TrafficStopAndALPR.TargetVehicle;
                foreach (Vehicle v in World.GetNearbyVehicles(centerPos, 55f))
                    if (v != null && v.Exists() && v.ClassType != VehicleClass.Emergency && (v.Driver == null || !v.Driver.Exists() || v.Driver.IsDead))
                        return v;
            }
            else if (role == ServiceRole.Coroner || role == ServiceRole.EMS)
            {
                Ped best = null; float bestDist = 70f;
                foreach (Ped p in World.GetNearbyPeds(centerPos, 70f))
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
                foreach (Ped p in World.GetNearbyPeds(centerPos, 55f))
                    if (p != null && p.Exists() && SuspectAndEvidence.IsCuffed(p)) return p;
            }
            else if (role == ServiceRole.FireDept)
            {
                foreach (Vehicle v in World.GetNearbyVehicles(centerPos, 65f))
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

        private static void UpdatePartner(int now, Ped me)
        {
            if (PartnerPed == null || !PartnerPed.Exists()) return;
            if (PartnerPed.IsDead) { PoliceData.Notify("~r~LSPD Partner is down!"); DismissPartner(); return; }
            if (now - _lastPartnerTick < 500) return;
            _lastPartnerTick = now;

            Ped threat = FindNearestActiveThreat(PartnerPed.Position, 50f);
            if (threat != null)
            {
                if (PartnerPed.IsInVehicle() && (!threat.IsInVehicle() || PartnerPed.Position.DistanceTo(threat.Position) < 28f))
                    PartnerPed.Task.LeaveVehicle(LeaveVehicleFlags.LeaveDoorOpen);
                else if (!PartnerPed.IsInVehicle())
                    AssignOfficerCombatTask(PartnerPed, threat, false, WeaponHash.CarbineRifle, now);
                return;
            }

            if (PartnerWaiting) return;

            if (TrafficStopAndALPR.State == StopState.FelonyStop && TrafficStopAndALPR.TargetVehicle != null && TrafficStopAndALPR.TargetVehicle.Exists() && !me.IsInVehicle())
            {
                if (PartnerPed.IsInVehicle()) PartnerPed.Task.LeaveVehicle(LeaveVehicleFlags.LeaveDoorOpen);
                else if (now - _lastPartnerTaskMs > 2000)
                {
                    _lastPartnerTaskMs = now;
                    Entity aimTarget = (TrafficStopAndALPR.TargetDriver != null && TrafficStopAndALPR.TargetDriver.Exists())
                        ? (Entity)TrafficStopAndALPR.TargetDriver : (Entity)TrafficStopAndALPR.TargetVehicle;
                    PartnerPed.Weapons.Select(WeaponHash.CombatPistol, true);
                    Function.Call((Hash)HASH_TASK_AIM_GUN_AT_ENTITY, PartnerPed.Handle, aimTarget.Handle, 4000, false);
                }
                return;
            }

            if (me.IsInVehicle() && me.CurrentVehicle != null && me.CurrentVehicle.Exists())
            {
                if (!PartnerPed.IsInVehicle(me.CurrentVehicle) && !IsPedGettingInCar(PartnerPed))
                {
                    float d = PartnerPed.Position.DistanceTo(me.CurrentVehicle.Position);
                    if (d < 45f)
                        Function.Call(Hash.TASK_ENTER_VEHICLE, PartnerPed.Handle, me.CurrentVehicle.Handle, 8000, 0, 2.2f, 1, 0);
                }
            }
            else
            {
                if (PartnerPed.IsInVehicle()) PartnerPed.Task.LeaveVehicle(LeaveVehicleFlags.LeaveDoorOpen);
                else if (PartnerPed.Position.DistanceTo(me.Position) > 4.2f)
                {
                    if (PartnerPed.Position.DistanceTo(me.Position) > 55f)
                        PartnerPed.Position = me.Position - me.ForwardVector * 2.5f;
                    else if (now - _lastPartnerTaskMs > 1200)
                    {
                        _lastPartnerTaskMs = now;
                        Function.Call(Hash.TASK_FOLLOW_TO_OFFSET_OF_ENTITY, PartnerPed.Handle, me.Handle,
                            -1.3f, -1.6f, 0f, 2.3f, -1, 1.5f, true);
                    }
                }
            }
        }

        private static void UpdateGroundPoliceOnScene(DispatchedUnit u, int unitIndex, int now, Ped me)
        {
            ArmUnitForAction(u);

            List<Ped> crew = new List<Ped>();
            if (u.CrewPed != null && u.CrewPed.Exists() && !u.CrewPed.IsDead) crew.Add(u.CrewPed);
            foreach (Ped ex in u.ExtraCrew)
                if (ex != null && ex.Exists() && !ex.IsDead) crew.Add(ex);

            if (crew.Count == 0) return;

            Ped threat = FindNearestActiveThreat(me.Position, 65f);
            if (threat == null && u.CrewPed != null && u.CrewPed.Exists())
                threat = FindNearestActiveThreat(u.CrewPed.Position, 55f);

            if (threat != null)
            {
                if (threat.IsInVehicle() && u.CrewPed != null && u.CrewPed.Position.DistanceTo(threat.Position) > 40f && u.Veh != null && u.Veh.Exists())
                {
                    u.TargetEntity = threat;
                    u.State = UnitState.EnteringVehicleForPursuit;
                    u.StateEnteredMs = now;
                    SetOfficerCrewEventsBlocked(u, true);
                    CommandCrewIntoVehicle(u, 7000);
                    return;
                }

                foreach (Ped c in crew)
                {
                    if (c.IsInVehicle())
                    {
                        c.Task.LeaveVehicle(LeaveVehicleFlags.LeaveDoorOpen);
                        continue;
                    }
                    AssignOfficerCombatTask(c, threat, IsK9Dog(u, c), u.AssignedRifle, now);
                }
                return;
            }

            if (TrafficStopAndALPR.State == StopState.FelonyStop && TrafficStopAndALPR.TargetVehicle != null && TrafficStopAndALPR.TargetVehicle.Exists())
            {
                if (now - u.LastTaskMs < 2200) return;
                u.LastTaskMs = now;

                Vehicle tv = TrafficStopAndALPR.TargetVehicle;
                Entity aimTarget = (TrafficStopAndALPR.TargetDriver != null && TrafficStopAndALPR.TargetDriver.Exists())
                    ? (Entity)TrafficStopAndALPR.TargetDriver : (Entity)tv;

                for (int cIdx = 0; cIdx < crew.Count; cIdx++)
                {
                    Ped c = crew[cIdx];
                    if (c.IsInVehicle()) { c.Task.LeaveVehicle(LeaveVehicleFlags.LeaveDoorOpen); continue; }
                    if (IsK9Dog(u, c))
                    {
                        Function.Call((Hash)HASH_TASK_TURN_PED_TO_FACE_ENTITY, c.Handle, aimTarget.Handle, 2500);
                        continue;
                    }

                    Vector3 coverSpot = tv.Position - tv.ForwardVector * (9f + unitIndex * 4f) + tv.RightVector * ((cIdx % 2 == 0) ? -3.0f : 3.4f);
                    if (c.Position.DistanceTo(coverSpot) > 3.5f)
                        Function.Call(Hash.TASK_GO_TO_COORD_ANY_MEANS, c.Handle, coverSpot.X, coverSpot.Y, coverSpot.Z, 2.0f, 0, false, DRIVE_STYLE_NORMAL, 0f);
                    else
                    {
                        c.Weapons.Select(c.Weapons.HasWeapon(u.AssignedRifle) && u.AssignedRifle != WeaponHash.Unarmed ? u.AssignedRifle : WeaponHash.CombatPistol, true);
                        Function.Call((Hash)HASH_TASK_AIM_GUN_AT_ENTITY, c.Handle, aimTarget.Handle, 3500, false);
                    }
                }
                return;
            }

            if ((TrafficStopAndALPR.State == StopState.Stopped || TrafficStopAndALPR.State == StopState.PullingOver)
                && TrafficStopAndALPR.TargetVehicle != null && TrafficStopAndALPR.TargetVehicle.Exists())
            {
                if (now - u.LastTaskMs < 2400) return;
                u.LastTaskMs = now;

                Vehicle tv = TrafficStopAndALPR.TargetVehicle;
                for (int cIdx = 0; cIdx < crew.Count; cIdx++)
                {
                    Ped c = crew[cIdx];
                    if (c.IsInVehicle()) { c.Task.LeaveVehicle(LeaveVehicleFlags.LeaveDoorOpen); continue; }

                    Vector3 watchSpot = tv.Position - tv.ForwardVector * (4.5f + unitIndex * 3.5f) + tv.RightVector * ((cIdx % 2 == 0) ? 2.4f : -2.6f);
                    if (c.Position.DistanceTo(watchSpot) > 3.2f)
                        Function.Call(Hash.TASK_GO_TO_COORD_ANY_MEANS, c.Handle, watchSpot.X, watchSpot.Y, watchSpot.Z, 1.8f, 0, false, DRIVE_STYLE_NORMAL, 0f);
                    else
                        Function.Call((Hash)HASH_TASK_TURN_PED_TO_FACE_ENTITY, c.Handle, tv.Handle, 2800);
                }
                return;
            }

            if (!BackupFollowMode || u.HoldingPerimeter) return;

            float playerDist = u.CrewPed != null && u.CrewPed.Exists() ? u.CrewPed.Position.DistanceTo(me.Position) : 0f;

            if (me.IsInVehicle() && playerDist > 55f && u.Veh != null && u.Veh.Exists())
            {
                u.Destination = GetStaggeredSceneDestination(me.Position, unitIndex);
                u.State = UnitState.EnteringVehicleToFollow;
                u.StateEnteredMs = now;
                SetOfficerCrewEventsBlocked(u, true);
                CommandCrewIntoVehicle(u, 7500);
                return;
            }

            if (!me.IsInVehicle() && playerDist > 16f && playerDist <= 65f)
            {
                if (now - u.LastTaskMs < 2000) return;
                u.LastTaskMs = now;
                for (int cIdx = 0; cIdx < crew.Count; cIdx++)
                {
                    Ped c = crew[cIdx];
                    if (c.IsInVehicle()) { c.Task.LeaveVehicle(LeaveVehicleFlags.LeaveDoorOpen); continue; }
                    float side = ((unitIndex + cIdx) % 2 == 0) ? 2.2f + cIdx : -(2.2f + cIdx);
                    float back = 2.8f + unitIndex * 2.0f;
                    Function.Call(Hash.TASK_FOLLOW_TO_OFFSET_OF_ENTITY, c.Handle, me.Handle, side, -back, 0f, 2.5f, -1, 1.5f, true);
                }
            }
            else if (!me.IsInVehicle() && playerDist > 65f && u.Veh != null && u.Veh.Exists())
            {
                u.Destination = GetStaggeredSceneDestination(me.Position, unitIndex);
                u.State = UnitState.EnteringVehicleToFollow;
                u.StateEnteredMs = now;
                SetOfficerCrewEventsBlocked(u, true);
                CommandCrewIntoVehicle(u, 7500);
            }
        }

        public static void TickSlow()
        {
            int now = Game.GameTime;
            Ped me = Game.Player.Character;
            Ped pursuitSuspect = GetActivePursuitSuspect();
            bool pursuitActive = pursuitSuspect != null;

            UpdatePartner(now, me);

            bool runCombatScan = now - _lastUnitCombatScanMs >= 600;
            if (runCombatScan) _lastUnitCombatScanMs = now;

            for (int i = ActiveUnits.Count - 1; i >= 0; i--)
            {
                DispatchedUnit u = ActiveUnits[i];
                if (u.Veh == null || !u.Veh.Exists() || u.CrewPed == null || !u.CrewPed.Exists())
                {
                    CleanupUnit(u); ActiveUnits.RemoveAt(i); continue;
                }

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
                    Entity desired = pursuitActive ? (Entity)pursuitSuspect : (Entity)me;
                    if (u.TargetEntity != desired)
                    {
                        u.TargetEntity = desired;
                        Function.Call(Hash.SET_HELI_BLADES_FULL_SPEED, u.Veh.Handle);
                        Function.Call((Hash)HASH_SET_SEARCHLIGHT, u.Veh.Handle, true, true);
                        Function.Call((Hash)HASH_TASK_HELI_CHASE, u.CrewPed.Handle, desired.Handle, -24f, -18f, 32f);
                    }
                    continue;
                }

                if (u.State == UnitState.Dismissing)
                {
                    if (u.CrewPed.IsInVehicle(u.Veh) || now - u.DismissTime > 8000)
                    {
                        ForceCrewIntoVehicle(u);
                        u.State = UnitState.DrivingAway;
                        Function.Call(Hash.SET_VEHICLE_HANDBRAKE, u.Veh.Handle, false);
                        u.Veh.IsSirenActive = false;
                        Function.Call(Hash.TASK_VEHICLE_DRIVE_WANDER, u.CrewPed.Handle, u.Veh.Handle, 18f, DRIVE_STYLE_NORMAL);
                    }
                    continue;
                }
                if (u.State == UnitState.DrivingAway)
                {
                    if (u.Veh.Position.DistanceTo(me.Position) > 105f || now - u.DismissTime > 22000)
                    {
                        CleanupUnit(u); ActiveUnits.RemoveAt(i);
                    }
                    continue;
                }

                if (u.State == UnitState.EnteringVehicleForPursuit)
                {
                    if (!pursuitActive)
                    {
                        u.State = UnitState.OnScene;
                        u.StateEnteredMs = now;
                        SetOfficerCrewEventsBlocked(u, false);
                        continue;
                    }
                    if (u.CrewPed.IsInVehicle(u.Veh) || now - u.StateEnteredMs > 6500)
                    {
                        ForceCrewIntoVehicle(u);
                        u.State = UnitState.Chasing;
                        u.StateEnteredMs = now;
                        u.Veh.IsSirenActive = true;
                        Function.Call((Hash)HASH_SET_MUTED_SIRENS, u.Veh.Handle, false);
                        IssueChaseTask(u, pursuitSuspect, i);
                    }
                    continue;
                }

                if (u.State == UnitState.EnteringVehicleToFollow)
                {
                    if (u.CrewPed.IsInVehicle(u.Veh) || now - u.StateEnteredMs > 7500)
                    {
                        ForceCrewIntoVehicle(u);
                        if (u.HoldingPerimeter)
                        {
                            u.State = UnitState.OnScene;
                        }
                        else
                        {
                            u.State = UnitState.EnRoute;
                            u.ApproachSlowed = false;
                            u.Destination = GetStaggeredSceneDestination(GetLiveScenePosition(), i);
                            u.CodeLevel = 2;
                            u.Veh.IsSirenActive = true;
                            Function.Call((Hash)HASH_SET_MUTED_SIRENS, u.Veh.Handle, true);
                            IssueEnRouteDriveTask(u, 20f);
                        }
                    }
                    continue;
                }

                // Pursuit active!
                if (pursuitActive && IsGroundPolice(u.Role))
                {
                    float distToSuspect = u.Veh.Position.DistanceTo(pursuitSuspect.Position);
                    bool suspectInCar = pursuitSuspect.IsInVehicle() && pursuitSuspect.CurrentVehicle != null && pursuitSuspect.CurrentVehicle.Exists();
                    bool carWreckedOrStopped = suspectInCar && pursuitSuspect.CurrentVehicle.Speed < 1.8f && distToSuspect < 22f;

                    // Bail out & pursue/engage on foot if suspect is on foot nearby OR suspect car stopped right beside us!
                    if ((!suspectInCar && distToSuspect < 38f) || carWreckedOrStopped)
                    {
                        ArmUnitForAction(u);
                        u.State = UnitState.OnScene;
                        SetOfficerCrewEventsBlocked(u, false);
                        Function.Call(Hash.SET_VEHICLE_HANDBRAKE, u.Veh.Handle, true);
                        if (u.CrewPed.IsInVehicle()) u.CrewPed.Task.LeaveVehicle(LeaveVehicleFlags.LeaveDoorOpen);
                        AssignOfficerCombatTask(u.CrewPed, pursuitSuspect, false, u.AssignedRifle, now);
                        foreach (Ped ex in u.ExtraCrew)
                        {
                            if (ex == null || !ex.Exists() || ex.IsDead) continue;
                            if (ex.IsInVehicle()) ex.Task.LeaveVehicle(LeaveVehicleFlags.LeaveDoorOpen);
                            AssignOfficerCombatTask(ex, pursuitSuspect, IsK9Dog(u, ex), u.AssignedRifle, now);
                        }
                        continue;
                    }

                    if (u.State != UnitState.Chasing)
                    {
                        ArmUnitForAction(u);
                        u.TargetEntity = pursuitSuspect;
                        Function.Call(Hash.SET_VEHICLE_HANDBRAKE, u.Veh.Handle, false);
                        Function.Call((Hash)HASH_SET_MUTED_SIRENS, u.Veh.Handle, false);
                        u.Veh.IsSirenActive = true;

                        if (u.CrewPed.IsInVehicle(u.Veh))
                        {
                            u.State = UnitState.Chasing;
                            IssueChaseTask(u, pursuitSuspect, i);
                        }
                        else
                        {
                            u.State = UnitState.EnteringVehicleForPursuit;
                            u.StateEnteredMs = now;
                            SetOfficerCrewEventsBlocked(u, true);
                            CommandCrewIntoVehicle(u, 6500);
                        }
                    }
                    else
                    {
                        // Chase watchdog: re-issue if suspect swapped cars/bailed out or unit stalled!
                        int curVehHandle = suspectInCar ? pursuitSuspect.CurrentVehicle.Handle : 0;
                        bool targetChanged = curVehHandle != u.LastChaseTargetVehHandle || u.TargetEntity != pursuitSuspect;
                        bool stalled = u.Veh.Speed < 2.2f && distToSuspect > 32f && now - u.LastChaseReissueMs > 3500;
                        if (targetChanged || stalled)
                        {
                            if (stalled) u.Veh.Position += Vector3.WorldUp * 0.35f + u.Veh.ForwardVector * 2.0f;
                            u.TargetEntity = pursuitSuspect;
                            IssueChaseTask(u, pursuitSuspect, i);
                        }
                    }
                    continue;
                }

                if (!pursuitActive && u.State == UnitState.Chasing && IsGroundPolice(u.Role))
                {
                    u.State = UnitState.OnScene;
                    u.ArrivedTime = now;
                    SetOfficerCrewEventsBlocked(u, false);
                    Function.Call(Hash.SET_VEHICLE_FORWARD_SPEED, u.Veh.Handle, 0f);
                    Function.Call(Hash.SET_VEHICLE_HANDBRAKE, u.Veh.Handle, true);
                    Function.Call((Hash)HASH_SET_MUTED_SIRENS, u.Veh.Handle, true);
                    u.CrewPed.Task.LeaveVehicle(LeaveVehicleFlags.LeaveDoorOpen);
                    foreach (Ped ex in u.ExtraCrew)
                        if (ex != null && ex.Exists()) ex.Task.LeaveVehicle(LeaveVehicleFlags.LeaveDoorOpen);
                    continue;
                }

                if (u.State == UnitState.EnRoute)
                {
                    Vector3 liveScene = GetLiveScenePosition();

                    if (IsGroundPolice(u.Role) && !u.HoldingPerimeter && liveScene.DistanceTo(u.Destination) > 45f && now - u.LastRouteUpdateMs > 4000)
                    {
                        u.Destination = GetStaggeredSceneDestination(liveScene, i);
                        u.ApproachSlowed = false;
                        IssueEnRouteDriveTask(u, u.CodeLevel >= 3 ? 25f : 19f);
                    }

                    float distToDest = u.Veh.Position.DistanceTo(u.Destination);
                    float distToScene = u.Veh.Position.DistanceTo(liveScene);
                    float dist = Math.Min(distToDest, distToScene);

                    if (now - u.LastMoveCheckMs > 7000)
                    {
                        float moved = u.Veh.Position.DistanceTo(u.LastMovePos);
                        u.LastMoveCheckMs = now;
                        u.LastMovePos = u.Veh.Position;
                        if (dist > 45f && moved < 3.0f && u.Veh.Speed < 1.5f)
                        {
                            u.Veh.Position += Vector3.WorldUp * 0.4f + u.Veh.ForwardVector * 2.5f;
                            IssueEnRouteDriveTask(u, u.CodeLevel >= 3 ? 24f : 18f);
                        }
                    }

                    if (!u.ApproachSlowed && dist < 45f)
                    {
                        u.ApproachSlowed = true;
                        Function.Call(Hash.SET_DRIVE_TASK_CRUISE_SPEED, u.CrewPed.Handle, 11f);
                    }

                    if (dist < 22f || (dist < 32f && u.Veh.Speed < 2.0f))
                    {
                        u.State = UnitState.OnScene;
                        u.ArrivedTime = now;
                        u.StateEnteredMs = now;
                        u.LastTaskMs = 0;

                        if (IsGroundPolice(u.Role)) ArmUnitForAction(u);
                        SetOfficerCrewEventsBlocked(u, false);

                        Function.Call(Hash.SET_VEHICLE_FORWARD_SPEED, u.Veh.Handle, Math.Min(u.Veh.Speed, 2.5f));
                        Function.Call(Hash.SET_VEHICLE_HANDBRAKE, u.Veh.Handle, true);
                        Function.Call((Hash)HASH_SET_MUTED_SIRENS, u.Veh.Handle, true);
                        Function.Call(Hash.CLEAR_PED_TASKS, u.CrewPed.Handle);

                        u.CrewPed.Task.LeaveVehicle(LeaveVehicleFlags.LeaveDoorOpen);
                        foreach (Ped ex in u.ExtraCrew)
                            if (ex != null && ex.Exists()) ex.Task.LeaveVehicle(LeaveVehicleFlags.LeaveDoorOpen);

                        if (IsGroundPolice(u.Role))
                            PoliceData.Notify("~b~[Backup]~w~ " + (u.UnitBlip != null ? u.UnitBlip.Name : "Unit") + " on scene!");
                    }
                    continue;
                }

                if (u.State == UnitState.OnScene && IsGroundPolice(u.Role))
                {
                    if (runCombatScan) UpdateGroundPoliceOnScene(u, i, now, me);
                    continue;
                }

                if (u.State == UnitState.OnScene && !IsGroundPolice(u.Role))
                {
                    Entity target = FindTargetForService(u.Role, u.Veh.Position);
                    if (target != null && target.Exists())
                    {
                        u.TargetEntity = target;
                        u.State = UnitState.Working;
                        u.StateEnteredMs = now;
                        u.WorkingAnimStarted = false;
                        u.WorkDoneAtMs = now + 12000;
                        Function.Call(Hash.TASK_GO_TO_COORD_ANY_MEANS, u.CrewPed.Handle, target.Position.X, target.Position.Y, target.Position.Z, 1.8f, 0, false, DRIVE_STYLE_NORMAL, 0f);
                    }
                    else if (now - u.ArrivedTime > 6500)
                    {
                        StartUnitDriveAway(u);
                    }
                    continue;
                }

                if (u.State == UnitState.Working && !IsGroundPolice(u.Role))
                {
                    if (u.TargetEntity == null || !u.TargetEntity.Exists())
                    {
                        StartUnitDriveAway(u);
                        continue;
                    }

                    float targetDist = u.CrewPed.Position.DistanceTo(u.TargetEntity.Position);
                    if (!u.WorkingAnimStarted && targetDist < 3.6f)
                    {
                        u.WorkingAnimStarted = true;
                        u.WorkDoneAtMs = now + 3500;
                        Function.Call((Hash)HASH_TASK_TURN_PED_TO_FACE_ENTITY, u.CrewPed.Handle, u.TargetEntity.Handle, 600);
                        if ((u.Role == ServiceRole.EMS || u.Role == ServiceRole.Coroner) && LoadAnimDict("amb@medic@standing@kneel@base", 300))
                        {
                            Function.Call(Hash.TASK_PLAY_ANIM, u.CrewPed.Handle, "amb@medic@standing@kneel@base", "base",
                                8.0f, -8.0f, 3500, 1, 0f, false, false, false);
                        }
                    }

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
            foreach (Ped ex in u.ExtraCrew)
            {
                if (ex != null && ex.Exists()) { _pedLastTarget.Remove(ex.Handle); ex.Delete(); }
            }
            u.ExtraCrew.Clear();
            if (u.CrewPed != null && u.CrewPed.Exists()) { _pedLastTarget.Remove(u.CrewPed.Handle); u.CrewPed.Delete(); }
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

            CommandCrewIntoVehicle(u, 7500);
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
            if (count > 0)
            {
                AiChat.PlayRadioExchange(
                    "bk_clear",
                    "Dispatch, Sam forty-four, all backup units can clear, scene is secure.",
                    "Copy Sam forty-four, all units clear and return to patrol.",
                    "Dispatch, SAM-44, backup can clear.",
                    "Copy SAM-44, all units clear.",
                    true);
            }
        }

        public static NativeMenu BuildMenu(ObjectPool pool)
        {
            NativeMenu menu = new NativeMenu("Backup & Units", "LSPDFR / Ultimate Backup Roster");
            pool.Add(menu);

            NativeCheckboxItem followMode = new NativeCheckboxItem("Backup: Follow & Support Me", "OFF = hold perimeter where they arrive.", BackupFollowMode);
            followMode.CheckboxChanged += (s, e) =>
            {
                BackupFollowMode = followMode.Checked;
                foreach (DispatchedUnit u in ActiveUnits)
                    if (IsGroundPolice(u.Role)) u.HoldingPerimeter = !BackupFollowMode;
                PoliceData.Notify(BackupFollowMode ? "~b~[Backup]~w~ Mode: Follow & Support" : "~y~[Backup]~w~ Mode: Hold Perimeter");
            };
            menu.Add(followMode);

            NativeItem regroupItem = new NativeItem("Backup: Regroup On Me", "Calls active units to your current spot.");
            regroupItem.Activated += (s, e) => RegroupAllBackupOnPlayer();
            menu.Add(regroupItem);

            NativeItem returnCars = new NativeItem("Backup: Return To Cruisers", "Units get back in their cars.");
            returnCars.Activated += (s, e) => OrderBackupReturnToCars();
            menu.Add(returnCars);

            NativeItem spawnPartner = new NativeItem("Partner: Spawn Officer", "Spawns your patrol partner.");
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

            NativeItem lspdCode2 = new NativeItem("LSPD Patrol — Code 2 (Silent)", "Lights only, backs up traffic stop.");
            lspdCode2.Activated += (s, e) => DispatchService(ServiceRole.LocalPatrol, 2);
            menu.Add(lspdCode2);

            NativeItem lspdItem = new NativeItem("LSPD Patrol — Code 3 (2-Man)", "Full siren, tactical response!");
            lspdItem.Activated += (s, e) => DispatchService(ServiceRole.LocalPatrol, 3);
            menu.Add(lspdItem);

            NativeItem sheriffItem = new NativeItem("BCSO Sheriff (2 Deputies)", "EUP Sheriff / Deputy!");
            sheriffItem.Activated += (s, e) => DispatchService(ServiceRole.SheriffBackup, 3);
            menu.Add(sheriffItem);

            NativeItem stateItem = new NativeItem("SAHP State Trooper", "High-speed pursuit unit.");
            stateItem.Activated += (s, e) => DispatchService(ServiceRole.StatePatrol, 3);
            menu.Add(stateItem);

            NativeItem swatItem = new NativeItem("SWAT / NOOSE (4 Armored)", "Heavy SUV + 4 tactical operators.");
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

            NativeItem emsItem = new NativeItem("EMS Paramedics", "Walks up & treats victim (DOA/revive).");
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
