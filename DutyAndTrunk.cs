using System;
using System.Collections.Generic;
using System.Drawing;
using GTA;
using GTA.Math;
using GTA.Native;
using LemonUI;
using LemonUI.Menus;

namespace BlueLineLSPDFR
{
    public class StationLocation
    {
        public string Name;
        public Vector3 Position;     // Blue Office / Desk marker
        public Vector3 InteriorPos;  // MLO interior center
        public Vector3 ArmorySpot;   // Red Armory marker
        public Vector3 CellSpot;     // Yellow Cell Booking marker
        public Vector3 CellInside;   // Spot inside barred cell
        public Vector3 GarageSpawn;  // Green Garage Parking Space marker
        public float GarageHeading;
        public Blip MapBlip;
    }

    public static class DutyAndTrunk
    {
        public static readonly List<StationLocation> Stations = new List<StationLocation>
        {
            new StationLocation
            {
                Name = "Paleto Bay Sheriff's Office",
                Position = new Vector3(-447.6f, 6014.4f, 31.7f),
                InteriorPos = new Vector3(-443.8f, 6012.2f, 31.7f),
                ArmorySpot = new Vector3(-442.0f, 6008.8f, 31.7f),
                CellSpot = new Vector3(-441.2f, 6012.2f, 31.7f),
                CellInside = new Vector3(-439.2f, 6014.2f, 31.7f),
                GarageSpawn = new Vector3(-457.5f, 6001.5f, 31.3f),
                GarageHeading = 315f
            },
            new StationLocation
            {
                Name = "Rockford Hills Police Station",
                Position = new Vector3(-561.4f, -135.2f, 38.0f),
                InteriorPos = Vector3.Zero,
                ArmorySpot = new Vector3(-557.2f, -130.5f, 38.0f),
                CellSpot = new Vector3(-564.0f, -132.0f, 38.0f),
                CellInside = new Vector3(-564.0f, -132.0f, 38.0f),
                GarageSpawn = new Vector3(-572.5f, -128.0f, 37.6f),
                GarageHeading = 210f
            },
            new StationLocation
            {
                Name = "Vinewood Police Station",
                Position = new Vector3(639.8f, 1.8f, 82.8f),
                InteriorPos = Vector3.Zero,
                ArmorySpot = new Vector3(642.5f, 5.2f, 82.8f),
                CellSpot = new Vector3(636.0f, 4.5f, 82.8f),
                CellInside = new Vector3(636.0f, 4.5f, 82.8f),
                GarageSpawn = new Vector3(624.5f, 14.5f, 82.8f),
                GarageHeading = 250f
            },
            new StationLocation
            {
                Name = "Vespucci Police Station",
                Position = new Vector3(-1108.1f, -845.2f, 19.3f),
                InteriorPos = Vector3.Zero,
                ArmorySpot = new Vector3(-1103.5f, -841.0f, 19.3f),
                CellSpot = new Vector3(-1112.0f, -848.0f, 19.3f),
                CellInside = new Vector3(-1112.0f, -848.0f, 19.3f),
                GarageSpawn = new Vector3(-1121.0f, -856.0f, 13.5f),
                GarageHeading = 40f
            },
            new StationLocation
            {
                Name = "Sandy Shores Sheriff's Office",
                Position = new Vector3(1851.5f, 3683.8f, 34.2f),
                InteriorPos = new Vector3(1854.25f, 3686.74f, 34.2f),
                ArmorySpot = new Vector3(1857.2f, 3689.5f, 34.2f),
                CellSpot = new Vector3(1852.0f, 3689.5f, 34.2f),
                CellInside = new Vector3(1850.5f, 3691.5f, 34.2f),
                GarageSpawn = new Vector3(1866.0f, 3678.5f, 33.7f),
                GarageHeading = 210f
            }
        };

        public static Vehicle CurrentPatrolVehicle = null;
        private static int _tourniquetRemainingMs = 0;
        private static int _lastInteriorCheckMs = 0;
        private static Vector3 _savedOutsidePos = Vector3.Zero;

        // First Aid Kit Carry + Trunk Storage state
        public static bool HoldingFirstAidKit = false;
        public static int TrunkFirstAidKits = 0;
        private static Prop _heldMedkitProp = null;

        // Ambient Station Staff Peds
        private static readonly List<Ped> _stationStaff = new List<Ped>();
        private static StationLocation _staffStation = null;

        // Station Zone Menus
        public static NativeMenu ArmoryMenu;
        public static NativeMenu GarageMenu;
        public static NativeMenu BookingMenu;
        private static readonly List<ChargeDef> _bookingOffenses = new List<ChargeDef>();
        private static Ped _jailedDisplayPed = null;
        private static int _jailedDespawnAtMs = 0;

        public static void InitializeBlips()
        {
            Function.Call(Hash.REQUEST_IPL, "hei_cs1_16_interior_v_sheriff2_milo_");

            foreach (StationLocation s in Stations)
            {
                if (s.MapBlip != null && s.MapBlip.Exists()) continue;
                s.MapBlip = World.CreateBlip(s.Position);
                s.MapBlip.Sprite = BlipSprite.PoliceStation;
                s.MapBlip.Color = BlipColor.Blue;
                s.MapBlip.IsShortRange = false;
                s.MapBlip.Name = s.Name;
            }
        }

        public static void CleanupAll()
        {
            CleanupBlips();
            DespawnStationStaff();
            DropHeldMedkitProp();
            if (_jailedDisplayPed != null && _jailedDisplayPed.Exists()) _jailedDisplayPed.Delete();
        }

        public static void CleanupBlips()
        {
            foreach (StationLocation s in Stations)
            {
                if (s.MapBlip != null && s.MapBlip.Exists()) s.MapBlip.Delete();
                s.MapBlip = null;
            }
        }

        public static void ToggleDuty()
        {
            PoliceData.OnDuty = !PoliceData.OnDuty;
            Ped player = Game.Player.Character;
            PoliceData.PlayRadioBeep();

            if (PoliceData.OnDuty)
            {
                PoliceData.LastOfficerHealth = player.Health;
                PoliceData.IsOfficerBleeding = false;

                player.Armor = 100;
                player.Weapons.Give(WeaponHash.StunGun, 1, false, true);
                player.Weapons.Give(WeaponHash.CombatPistol, 180, true, true);
                player.Weapons.Give(WeaponHash.Flashlight, 1, false, true);
                player.Weapons.Give(WeaponHash.Nightstick, 1, false, true);

                Game.Player.WantedLevel = 0;
                Function.Call(Hash.SET_POLICE_IGNORE_PLAYER, Game.Player.Handle, true);

                PoliceData.Notify("~b~[DISPATCH]~w~ Copy " + PoliceData.OfficerName + ", 10-41 In Service (" + PoliceData.Callsign + ").");
            }
            else
            {
                Function.Call(Hash.SET_POLICE_IGNORE_PLAYER, Game.Player.Handle, false);
                PartnerAndBackup.DismissPartner();
                Callouts.EndCallout(true);
                TrafficStopAndALPR.EndTrafficStop(false);
                PoliceData.Notify("~b~[DISPATCH]~w~ Copy " + PoliceData.Callsign + ", 10-42 End of Patrol.");
            }
        }

        // --- First Aid Kit Hand Prop + Trunk Animations ---

        private static bool LoadAnim(string dict, int maxWaitMs = 300)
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

        public static void GrabFirstAidKitInHand(bool fromTrunk)
        {
            if (HoldingFirstAidKit)
            {
                PoliceData.Notify("~y~You are already holding a First Aid Kit.");
                return;
            }
            if (fromTrunk)
            {
                if (TrunkFirstAidKits <= 0)
                {
                    PoliceData.Notify("~y~No First Aid Kits left in cruiser trunk! Grab one from Station Armory.");
                    return;
                }
                OpenTrunk(true);
                TrunkFirstAidKits--;
            }

            Ped player = Game.Player.Character;
            if (LoadAnim("pickup_object", 280))
            {
                Function.Call(Hash.TASK_PLAY_ANIM, player.Handle, "pickup_object", "pickup_low",
                    8.0f, -8.0f, 1100, 48, 0f, false, false, false);
            }

            AttachMedkitToHand(player);
            HoldingFirstAidKit = true;
            PoliceData.PlayRadioBeep();

            if (fromTrunk)
            {
                Script.Wait(350);
                OpenTrunk(false);
                PoliceData.Notify("~g~[Trunk]~w~ Grabbed First Aid Kit (" + TrunkFirstAidKits + " left in trunk).");
            }
            else
            {
                PoliceData.Notify("~g~[Armory]~w~ Picked up First Aid Kit! Put it in your cruiser trunk or use on wounded civilians.");
            }
        }

        public static void StoreFirstAidKitInTrunk()
        {
            if (!HoldingFirstAidKit) return;
            Vehicle pv = GetPlayerPatrolVehicle();
            if (pv == null || !pv.Exists())
            {
                PoliceData.Notify("~y~Stand behind your patrol cruiser trunk.");
                return;
            }

            OpenTrunk(true);
            Ped player = Game.Player.Character;
            Function.Call(Hash.TASK_TURN_PED_TO_FACE_ENTITY, player.Handle, pv.Handle, 600);
            if (LoadAnim("mini@repair", 280))
            {
                Function.Call(Hash.TASK_PLAY_ANIM, player.Handle, "mini@repair", "fixing_a_ped",
                    8.0f, -8.0f, 1200, 48, 0f, false, false, false);
            }

            Script.Wait(500);
            DropHeldMedkitProp();
            HoldingFirstAidKit = false;
            TrunkFirstAidKits++;
            OpenTrunk(false);

            PoliceData.PlayRadioAck();
            PoliceData.Notify("~g~[Trunk]~w~ First Aid Kit stored in trunk (" + TrunkFirstAidKits + " total).");
        }

        private static void AttachMedkitToHand(Ped player)
        {
            DropHeldMedkitProp();
            Model m = new Model("prop_ld_health_pack");
            m.Request(500);
            if (!m.IsValid) return;

            _heldMedkitProp = World.CreateProp(m, player.Position + Vector3.WorldUp * 0.5f, false, false);
            if (_heldMedkitProp != null && _heldMedkitProp.Exists())
            {
                Function.Call(Hash.SET_ENTITY_COLLISION, _heldMedkitProp.Handle, false, false);
                int boneIdx = Function.Call<int>(Hash.GET_PED_BONE_INDEX, player.Handle, 57005); // SKEL_R_Hand
                Function.Call(Hash.ATTACH_ENTITY_TO_ENTITY, _heldMedkitProp.Handle, player.Handle, boneIdx,
                    0.14f, 0.02f, -0.04f, 0f, 90f, 180f, true, true, false, true, 1, true);
            }
        }

        public static void DropHeldMedkitProp()
        {
            if (_heldMedkitProp != null && _heldMedkitProp.Exists())
            {
                Function.Call(Hash.DETACH_ENTITY, _heldMedkitProp.Handle, true, true);
                _heldMedkitProp.Delete();
            }
            _heldMedkitProp = null;
        }

        // --- Station Staff Spawning ---

        private static void ManageStationStaff(StationLocation nearest)
        {
            Ped player = Game.Player.Character;
            if (nearest == null || player.Position.DistanceTo(nearest.Position) > 55f)
            {
                if (_stationStaff.Count > 0) DespawnStationStaff();
                return;
            }

            if (_staffStation == nearest && _stationStaff.Count > 0) return;
            DespawnStationStaff();
            _staffStation = nearest;

            // Spawn ambient officers at Paleto Bay (and other stations!)
            if (nearest == Stations[0]) // Paleto Bay
            {
                SpawnStaffOfficer(new Vector3(-448.6f, 6012.2f, 31.7f), 315f, "WORLD_HUMAN_CLIPBOARD", PedHash.Sheriff01SMY); // Front desk
                SpawnStaffOfficer(new Vector3(-443.4f, 6010.2f, 31.7f), 230f, "WORLD_HUMAN_GUARD_STAND", PedHash.Sheriff01SMY); // Armory hall
                SpawnStaffOfficer(new Vector3(-440.5f, 6013.5f, 31.7f), 140f, "WORLD_HUMAN_COP_IDLES", PedHash.Sheriff01SFY); // Cells guard
                SpawnStaffOfficer(new Vector3(-454.8f, 6005.0f, 31.3f), 315f, "WORLD_HUMAN_COP_IDLES", PedHash.Sheriff01SMY); // Parking lot
            }
            else
            {
                SpawnStaffOfficer(nearest.Position + new Vector3(1.8f, 1.2f, 0f), 180f, "WORLD_HUMAN_CLIPBOARD", PedHash.Cop01SMY);
                SpawnStaffOfficer(nearest.GarageSpawn + new Vector3(2.8f, 0f, 0f), nearest.GarageHeading, "WORLD_HUMAN_COP_IDLES", PedHash.Cop01SFY);
            }
        }

        private static void SpawnStaffOfficer(Vector3 pos, float heading, string scenario, PedHash hash)
        {
            Ped p = AppearanceAndFleet.SpawnOfficerByModel(hash, pos, heading);
            if (p != null && p.Exists())
            {
                p.IsPersistent = true;
                p.BlockPermanentEvents = true;
                p.IsInvincible = true;
                Function.Call(Hash.TASK_START_SCENARIO_IN_PLACE, p.Handle, scenario, 0, true);
                _stationStaff.Add(p);
            }
        }

        private static void DespawnStationStaff()
        {
            foreach (Ped p in _stationStaff)
                if (p != null && p.Exists()) p.Delete();
            _stationStaff.Clear();
            _staffStation = null;
        }

        // --- Fast-Travel & Interior ---

        private static void SafeTeleportEntity(Entity mover, Vector3 dest, float heading, bool isVehicle)
        {
            mover.IsPositionFrozen = true;
            Function.Call(Hash.REQUEST_COLLISION_AT_COORD, dest.X, dest.Y, dest.Z);
            Function.Call(Hash.SET_ENTITY_COORDS_NO_OFFSET, mover.Handle, dest.X, dest.Y, dest.Z + 0.6f, false, false, false);
            mover.Heading = heading;

            int start = Game.GameTime;
            while (!Function.Call<bool>(Hash.HAS_COLLISION_LOADED_AROUND_ENTITY, mover.Handle) && Game.GameTime - start < 2200)
            {
                Function.Call(Hash.REQUEST_COLLISION_AT_COORD, dest.X, dest.Y, dest.Z);
                Script.Wait(40);
            }

            OutputArgument outZ = new OutputArgument();
            float finalZ = dest.Z;
            if (Function.Call<bool>(Hash.GET_GROUND_Z_FOR_3D_COORD, dest.X, dest.Y, dest.Z + 1.2f, outZ, false))
            {
                float gz = outZ.GetResult<float>();
                if (gz > 1.0f && Math.Abs(gz - dest.Z) < 1.5f) finalZ = gz;
            }
            Function.Call(Hash.SET_ENTITY_COORDS_NO_OFFSET, mover.Handle, dest.X, dest.Y, finalZ + (isVehicle ? 0.5f : 0.8f), false, false, false);
            mover.IsPositionFrozen = false;
        }

        public static void FastTravelToStation(StationLocation st)
        {
            if (st == null) return;
            Ped player = Game.Player.Character;
            Vehicle pv = GetPlayerPatrolVehicle();
            bool inCar = pv != null && pv.Exists() && player.IsInVehicle(pv);

            Vector3 dest = inCar ? st.GarageSpawn : st.Position;
            float hdg = inCar ? st.GarageHeading : 135f;

            Function.Call(Hash.DO_SCREEN_FADE_OUT, 350);
            Script.Wait(380);

            SafeTeleportEntity(inCar ? (Entity)pv : (Entity)player, dest, hdg, inCar);

            if (!inCar && pv != null && pv.Exists())
            {
                Function.Call(Hash.SET_ENTITY_COORDS_NO_OFFSET, pv.Handle, st.GarageSpawn.X, st.GarageSpawn.Y, st.GarageSpawn.Z + 0.4f, false, false, false);
                pv.Heading = st.GarageHeading;
            }

            UnlockStationInteriorAndDoors(st);
            Function.Call(Hash.DO_SCREEN_FADE_IN, 450);
            PoliceData.Notify("~b~[HQ Transfer]~w~ Arrived at ~g~" + st.Name);
        }

        private static void UnlockStationInteriorAndDoors(StationLocation st)
        {
            if (st == null || st.InteriorPos == Vector3.Zero) return;
            Function.Call(Hash.REQUEST_IPL, "hei_cs1_16_interior_v_sheriff2_milo_");

            int interiorId = Function.Call<int>(Hash.GET_INTERIOR_AT_COORDS, st.InteriorPos.X, st.InteriorPos.Y, st.InteriorPos.Z);
            if (interiorId > 0)
            {
                Function.Call(Hash.PIN_INTERIOR_IN_MEMORY, interiorId);
                Function.Call(Hash.REFRESH_INTERIOR, interiorId);
            }

            Prop[] props = World.GetNearbyProps(st.InteriorPos, 18f);
            foreach (Prop pr in props)
            {
                if (pr == null || !pr.Exists()) continue;
                Function.Call(Hash.SET_STATE_OF_CLOSEST_DOOR_OF_TYPE, pr.Model.Hash,
                    pr.Position.X, pr.Position.Y, pr.Position.Z, false, 0.0f, false);
                Function.Call(Hash.FREEZE_ENTITY_POSITION, pr.Handle, false);
            }
        }

        public static void EnterOrExitPaletoSheriff()
        {
            Ped player = Game.Player.Character;
            StationLocation paleto = Stations[0];
            StationLocation sandy = Stations[4];

            int currentInterior = Function.Call<int>(Hash.GET_INTERIOR_FROM_ENTITY, player.Handle);
            if (currentInterior != 0)
            {
                Vector3 backPos = _savedOutsidePos != Vector3.Zero ? _savedOutsidePos : paleto.Position;
                Function.Call(Hash.DO_SCREEN_FADE_OUT, 300);
                Script.Wait(320);
                SafeTeleportEntity(player, backPos, 135f, false);
                Function.Call(Hash.DO_SCREEN_FADE_IN, 350);
                PoliceData.Notify("~b~Stepped outside Sheriff's Office.");
                return;
            }

            _savedOutsidePos = player.Position;
            UnlockStationInteriorAndDoors(paleto);
            OutputArgument outZ = new OutputArgument();
            bool hasPaletoFloor = Function.Call<bool>(Hash.GET_GROUND_Z_FOR_3D_COORD,
                paleto.InteriorPos.X, paleto.InteriorPos.Y, paleto.InteriorPos.Z + 1.0f, outZ, false);
            float pFloorZ = hasPaletoFloor ? outZ.GetResult<float>() : 0f;
            int paletoInt = Function.Call<int>(Hash.GET_INTERIOR_AT_COORDS, paleto.InteriorPos.X, paleto.InteriorPos.Y, paleto.InteriorPos.Z);

            Function.Call(Hash.DO_SCREEN_FADE_OUT, 300);
            Script.Wait(320);

            if (paletoInt != 0 && hasPaletoFloor && pFloorZ > 29.5f && pFloorZ < 33.5f)
            {
                SafeTeleportEntity(player, new Vector3(paleto.InteriorPos.X, paleto.InteriorPos.Y, pFloorZ), 315f, false);
                PoliceData.Notify("~g~Entered Paleto Bay Sheriff's Office.");
            }
            else
            {
                UnlockStationInteriorAndDoors(sandy);
                SafeTeleportEntity(player, sandy.InteriorPos, 20f, false);
                PoliceData.Notify("~g~Entered Sheriff Interior.");
            }
            Function.Call(Hash.DO_SCREEN_FADE_IN, 350);
        }

        public static void SpawnPatrolVehicle(string modelName, string label)
        {
            Ped player = Game.Player.Character;
            Model m = new Model(modelName);
            m.Request(800);
            if (!m.IsValid || !m.IsInCdImage) { m = new Model(VehicleHash.Police3); m.Request(800); }

            Vector3 spawnPos = player.Position + player.ForwardVector * 5.0f;
            float heading = player.Heading;

            StationLocation nearest = GetNearestStation(player.Position);
            if (nearest != null && player.Position.DistanceTo(nearest.Position) < 65f)
            {
                spawnPos = nearest.GarageSpawn;
                heading = nearest.GarageHeading;
            }

            if (CurrentPatrolVehicle != null && CurrentPatrolVehicle.Exists() && CurrentPatrolVehicle.Position.DistanceTo(player.Position) < 45f)
                CurrentPatrolVehicle.Delete();

            CurrentPatrolVehicle = World.CreateVehicle(m, spawnPos, heading);
            if (CurrentPatrolVehicle != null && CurrentPatrolVehicle.Exists())
            {
                CurrentPatrolVehicle.IsPersistent = true;
                AppearanceAndFleet.ApplyFleetStyleToVehicle(CurrentPatrolVehicle);
                player.SetIntoVehicle(CurrentPatrolVehicle, VehicleSeat.Driver);
                PoliceData.Notify("~g~Issued Cruiser:~w~ " + label);
            }
        }

        public static void RepairAndWashCruiser()
        {
            Vehicle pv = GetPlayerPatrolVehicle();
            if (pv == null || !pv.Exists()) { PoliceData.Notify("~y~No patrol cruiser nearby to repair."); return; }
            pv.Repair();
            pv.DirtLevel = 0f;
            PoliceData.PlayRadioAck();
            PoliceData.Notify("~g~[Motor Pool]~w~ Cruiser repaired & detailed!");
        }

        public static void UpdateMedicalTick(int deltaMs)
        {
            if (Game.GameTime - _lastInteriorCheckMs > 2000)
            {
                _lastInteriorCheckMs = Game.GameTime;
                StationLocation st = GetNearestStation(Game.Player.Character.Position);
                if (st != null && st.InteriorPos != Vector3.Zero && Game.Player.Character.Position.DistanceTo(st.Position) < 45f)
                    UnlockStationInteriorAndDoors(st);
                ManageStationStaff(st);
            }

            if (_jailedDisplayPed != null && _jailedDisplayPed.Exists() && Game.GameTime > _jailedDespawnAtMs)
            {
                _jailedDisplayPed.Delete();
                _jailedDisplayPed = null;
            }

            if (!PoliceData.OnDuty) return;
            Ped player = Game.Player.Character;
            if (player.IsDead)
            {
                PoliceData.IsOfficerBleeding = false;
                _tourniquetRemainingMs = 0;
                HoldingFirstAidKit = false;
                DropHeldMedkitProp();
                return;
            }

            if (player.Health < PoliceData.LastOfficerHealth - 15 && _tourniquetRemainingMs <= 0)
            {
                PoliceData.IsOfficerBleeding = true;
                PoliceData.Notify("~r~[KINETIC]~w~ Officer wounded! Apply CAT Tourniquet from Trunk/Armory.");
            }
            PoliceData.LastOfficerHealth = player.Health;

            if (PoliceData.IsOfficerBleeding && player.Health > 25)
            {
                player.Health -= 1;
                PoliceData.LastOfficerHealth = player.Health;
            }
            else if (_tourniquetRemainingMs > 0)
            {
                _tourniquetRemainingMs -= deltaMs;
                if (player.Health < player.MaxHealth)
                {
                    player.Health = Math.Min(player.MaxHealth, player.Health + 3);
                    PoliceData.LastOfficerHealth = player.Health;
                }
            }
        }

        public static void DrawStationZoneMarkers(bool anyMenuOpen)
        {
            Ped player = Game.Player.Character;
            StationLocation st = GetNearestStation(player.Position);
            if (st == null || player.Position.DistanceTo(st.Position) > 55f) return;

            // 1. Blue Office / Duty marker
            World.DrawMarker(MarkerType.Cylinder, st.Position - Vector3.WorldUp * 0.95f,
                Vector3.Zero, Vector3.Zero, new Vector3(1.3f, 1.3f, 0.8f), Color.FromArgb(145, 30, 130, 255));

            // 2. Red Armory marker
            World.DrawMarker(MarkerType.Cylinder, st.ArmorySpot - Vector3.WorldUp * 0.95f,
                Vector3.Zero, Vector3.Zero, new Vector3(1.2f, 1.2f, 0.8f), Color.FromArgb(145, 235, 55, 55));

            // 3. Yellow Holding Cell Booking marker
            World.DrawMarker(MarkerType.Cylinder, st.CellSpot - Vector3.WorldUp * 0.95f,
                Vector3.Zero, Vector3.Zero, new Vector3(1.2f, 1.2f, 0.8f), Color.FromArgb(145, 245, 185, 20));

            // 4. Green Garage Parking Space marker
            World.DrawMarker(MarkerType.Cylinder, st.GarageSpawn - Vector3.WorldUp * 0.95f,
                Vector3.Zero, Vector3.Zero, new Vector3(2.4f, 2.4f, 0.6f), Color.FromArgb(135, 34, 197, 94));

            if (anyMenuOpen) return;

            if (player.Position.DistanceTo(st.ArmorySpot) < 2.4f)
                PoliceData.ShowHelpThisFrame("Press ~INPUT_CONTEXT~ (~b~E~w~) to open ~r~Sheriff Armory~w~ (Gear & First Aid Kits).");
            else if (player.Position.DistanceTo(st.CellSpot) < 2.4f)
                PoliceData.ShowHelpThisFrame("Press ~INPUT_CONTEXT~ (~b~E~w~) for ~y~Cell Booking & Offenses~w~.");
            else if (player.Position.DistanceTo(st.GarageSpawn) < 3.4f)
                PoliceData.ShowHelpThisFrame("Press ~INPUT_CONTEXT~ (~b~E~w~) for ~g~Garage Motor Pool~w~ (Spawn Patrol Cars).");
            else if (player.Position.DistanceTo(st.Position) < 2.8f)
                PoliceData.ShowHelpThisFrame("Press ~INPUT_CONTEXT~ (~b~E~w~) or ~b~F7~w~ for ~b~Duty & Station Office~w~.");
        }

        public static bool TryOpenNearbyStationZone()
        {
            Ped player = Game.Player.Character;
            StationLocation st = GetNearestStation(player.Position);
            if (st == null || player.Position.DistanceTo(st.Position) > 55f) return false;

            if (player.Position.DistanceTo(st.ArmorySpot) < 2.4f) { ArmoryMenu.Visible = true; return true; }
            if (player.Position.DistanceTo(st.CellSpot) < 2.4f) { RefreshBookingMenu(); BookingMenu.Visible = true; return true; }
            if (player.Position.DistanceTo(st.GarageSpawn) < 3.4f) { GarageMenu.Visible = true; return true; }
            if (player.Position.DistanceTo(st.Position) < 2.8f) { return false; } // Let Main open Duty menu
            return false;
        }

        public static bool IsNearPatrolTrunk()
        {
            Vehicle v = GetPlayerPatrolVehicle();
            if (v == null || !v.Exists()) return false;
            Vector3 trunkPos = v.Position - v.ForwardVector * 2.8f;
            return Game.Player.Character.Position.DistanceTo(trunkPos) < 2.6f && !Game.Player.Character.IsInVehicle();
        }

        public static Vehicle GetPlayerPatrolVehicle()
        {
            Ped p = Game.Player.Character;
            if (p.IsInVehicle() && p.CurrentVehicle != null && p.CurrentVehicle.Exists()) CurrentPatrolVehicle = p.CurrentVehicle;
            if (CurrentPatrolVehicle != null && CurrentPatrolVehicle.Exists()) return CurrentPatrolVehicle;
            Vehicle last = p.LastVehicle;
            if (last != null && last.Exists() && last.ClassType == VehicleClass.Emergency) { CurrentPatrolVehicle = last; return last; }
            return null;
        }

        public static void OpenTrunk(bool open)
        {
            Vehicle v = GetPlayerPatrolVehicle();
            if (v == null || !v.Exists()) return;
            if (open) Function.Call(Hash.SET_VEHICLE_DOOR_OPEN, v.Handle, 5, false, false);
            else Function.Call(Hash.SET_VEHICLE_DOOR_SHUT, v.Handle, 5, false);
        }

        public static void ApplyTourniquet()
        {
            PoliceData.IsOfficerBleeding = false;
            _tourniquetRemainingMs = 15000;
            PoliceData.Notify("~g~[KINETIC]~w~ CAT Tourniquet applied! Bleeding stopped.");
        }

        public static StationLocation GetNearestStation(Vector3 pos)
        {
            StationLocation best = null;
            float bestDist = float.MaxValue;
            foreach (StationLocation s in Stations)
            {
                float d = pos.DistanceTo(s.Position);
                if (d < bestDist) { bestDist = d; best = s; }
            }
            return best;
        }

        public static Ped FindBookableSuspect()
        {
            if (SuspectAndEvidence.EscortedPed != null && SuspectAndEvidence.EscortedPed.Exists())
                return SuspectAndEvidence.EscortedPed;

            Ped near = SuspectAndEvidence.FindNearestInteractablePed(8f);
            if (near != null && SuspectAndEvidence.IsCuffed(near)) return near;

            Vehicle pv = GetPlayerPatrolVehicle();
            if (pv != null && pv.Exists())
            {
                foreach (Ped occ in pv.Occupants)
                    if (occ != null && occ.Exists() && SuspectAndEvidence.IsCuffed(occ)) return occ;
            }
            return null;
        }

        private static void RefreshBookingMenu()
        {
            BookingMenu.Clear();
            Ped suspect = FindBookableSuspect();
            PedRecord rec = suspect != null ? PoliceData.GetOrCreatePedRecord(suspect) : PoliceData.LastInspectedPed;
            string name = rec != null ? rec.FullName : "No Cuffed Suspect";

            BookingMenu.Name = "Suspect: " + name;

            int fine = 0; int months = 0;
            foreach (ChargeDef c in _bookingOffenses) { fine += c.BaseFine; months += c.MaxMonths; }

            NativeItem bookBtn = new NativeItem("~g~[SEND TO JAIL CELL]",
                suspect == null ? "Bring a cuffed suspect to the yellow cell marker."
                : string.Format("Lock {0} in cell | {1} offenses | ${2:N0} | {3} mo", name, _bookingOffenses.Count, fine, months));
            bookBtn.Activated += (s, e) =>
            {
                if (suspect == null || !suspect.Exists())
                {
                    PoliceData.Notify("~y~Bring a cuffed suspect (escorted or in your cruiser) first!");
                    return;
                }
                BookingMenu.Visible = false;
                JailSuspectInsideCell(suspect, rec);
            };
            BookingMenu.Add(bookBtn);

            NativeItem clearBtn = new NativeItem("Clear Selected Offenses (" + _bookingOffenses.Count + ")", "Reset charges.");
            clearBtn.Activated += (s, e) => { _bookingOffenses.Clear(); RefreshBookingMenu(); };
            BookingMenu.Add(clearBtn);

            foreach (ChargeDef c in PoliceData.PenalCode)
            {
                bool picked = _bookingOffenses.Contains(c);
                string tag = picked ? "~g~[X] " : "~w~[ ] ";
                NativeItem chItem = new NativeItem(tag + c.Code + " - " + c.Title,
                    string.Format("Fine: ${0} | Max Prison: {1} mo", c.BaseFine, c.MaxMonths));
                ChargeDef captured = c;
                chItem.Activated += (s, e) =>
                {
                    if (_bookingOffenses.Contains(captured)) _bookingOffenses.Remove(captured);
                    else _bookingOffenses.Add(captured);
                    RefreshBookingMenu();
                };
                BookingMenu.Add(chItem);
            }
        }

        private static void JailSuspectInsideCell(Ped suspect, PedRecord rec)
        {
            StationLocation st = GetNearestStation(Game.Player.Character.Position);
            Vector3 cellPos = st != null ? st.CellInside : suspect.Position;

            SuspectAndEvidence.CuffedPeds.Remove(suspect.Handle);
            if (SuspectAndEvidence.EscortedPed == suspect) SuspectAndEvidence.EscortedPed = null;

            List<ChargeDef> finalCharges = new List<ChargeDef>(_bookingOffenses);
            if (finalCharges.Count == 0) finalCharges.Add(PoliceData.PenalCode[15]); // PC 148 fallback

            PoliceData.FileReport(new CaseReport
            {
                OfficerName = PoliceData.OfficerName,
                SubjectName = rec != null ? rec.FullName : "Suspect",
                SubjectDOB = rec != null ? rec.DOB : "Unknown",
                Location = st != null ? st.Name : "Sheriff Cells",
                Outcome = ReportOutcome.Arrest,
                Charges = finalCharges,
                TaggedEvidence = new List<EvidenceItem>(PoliceData.TrunkEvidenceLocker),
                Narrative = string.Format("Booked {0} into {1} holding cell with {2} offense(s).",
                    rec != null ? rec.FullName : "suspect", st != null ? st.Name : "Station", finalCharges.Count)
            });

            _bookingOffenses.Clear();

            // Place suspect inside the barred cell cleanly for visual immersion!
            if (_jailedDisplayPed != null && _jailedDisplayPed.Exists()) _jailedDisplayPed.Delete();
            Function.Call(Hash.SET_ENABLE_HANDCUFFS, suspect.Handle, false);
            suspect.Position = cellPos;
            suspect.BlockPermanentEvents = true;
            suspect.Task.ClearAll();
            Function.Call(Hash.TASK_START_SCENARIO_IN_PLACE, suspect.Handle, "WORLD_HUMAN_STAND_IMPATIENT", 0, true);
            _jailedDisplayPed = suspect;
            _jailedDespawnAtMs = Game.GameTime + 45000;

            SuspectAndEvidence.PlayRadioAnim();
            PoliceData.PlayRadioAck();
            PoliceData.Notify("~g~[BOOKED IN CELL]~w~ " + (rec != null ? rec.FullName : "Suspect") + " locked up & sent to Court Docket!");
        }

        public static NativeMenu BuildMenu(ObjectPool pool)
        {
            // 1. Main Duty & Station Menu
            NativeMenu menu = new NativeMenu("Duty & Station HQ", "Office, Fast-Travel & Trunk");
            pool.Add(menu);

            NativeItem dutyItem = new NativeItem("Toggle Duty (10-41 / 10-42)", "Go on or off patrol duty.");
            dutyItem.Activated += (s, e) => ToggleDuty();
            menu.Add(dutyItem);

            string[] stNames = new string[Stations.Count];
            for (int i = 0; i < Stations.Count; i++) stNames[i] = Stations[i].Name;
            NativeListItem<string> travelItem = new NativeListItem<string>("Fast-Travel Precinct", "Warp cleanly to Paleto Bay or City HQ.", stNames);
            travelItem.Activated += (s, e) => { menu.Visible = false; FastTravelToStation(Stations[travelItem.SelectedIndex]); };
            menu.Add(travelItem);

            NativeItem enterPaleto = new NativeItem("Enter / Exit Sheriff Interior", "Step inside/outside Sheriff HQ.");
            enterPaleto.Activated += (s, e) => { menu.Visible = false; EnterOrExitPaletoSheriff(); };
            menu.Add(enterPaleto);

            NativeItem grabMedTrunk = new NativeItem("Trunk: Grab First Aid Kit", "Take First Aid Kit from trunk into your hand.");
            grabMedTrunk.Activated += (s, e) => { menu.Visible = false; GrabFirstAidKitInHand(true); };
            menu.Add(grabMedTrunk);

            NativeItem tqItem = new NativeItem("Medical: Apply CAT Tourniquet", "Stop active officer bleeding.");
            tqItem.Activated += (s, e) => ApplyTourniquet();
            menu.Add(tqItem);

            NativeItem closeTrunk = new NativeItem("Close Patrol Trunk", "Shut rear tailgate/trunk.");
            closeTrunk.Activated += (s, e) => OpenTrunk(false);
            menu.Add(closeTrunk);

            // 2. Armory Menu (triggered at Red Armory marker or submenu)
            ArmoryMenu = new NativeMenu("Sheriff Armory", "Weapons, Vests & First Aid");
            pool.Add(ArmoryMenu);
            ArmoryMenu.Parent = menu;

            NativeItem firstAidItem = new NativeItem("Take First Aid Kit (In Hand)", "Carry to trunk or treat wounded civilians!");
            firstAidItem.Activated += (s, e) => { ArmoryMenu.Visible = false; GrabFirstAidKitInHand(false); };
            ArmoryMenu.Add(firstAidItem);

            NativeItem armorItem = new NativeItem("Equip Patrol Armor & Ammo", "Full vest + pistol/rifle mags.");
            armorItem.Activated += (s, e) =>
            {
                Ped p = Game.Player.Character;
                LoadAnim("pickup_object", 250);
                Function.Call(Hash.TASK_PLAY_ANIM, p.Handle, "pickup_object", "pickup_low", 8.0f, -8.0f, 1000, 48, 0f, false, false, false);
                p.Armor = 100;
                p.Weapons.Give(WeaponHash.CombatPistol, 180, false, true);
                p.Weapons.Give(WeaponHash.CarbineRifle, 240, false, true);
                p.Weapons.Give(WeaponHash.StunGun, 1, false, true);
                PoliceData.Notify("~g~[Armory]~w~ Ballistic Vest & Ammo equipped.");
            };
            ArmoryMenu.Add(armorItem);

            NativeItem arItem = new NativeItem("Equip AR-15 Patrol Rifle", "Pull carbine from armory rack.");
            arItem.Activated += (s, e) =>
            {
                Game.Player.Character.Weapons.Give(WeaponHash.CarbineRifle, 240, true, true);
                PoliceData.Notify("~b~AR-15 Carbine~w~ locked and loaded.");
            };
            ArmoryMenu.Add(arItem);

            NativeItem sgItem = new NativeItem("Equip 12-Gauge Pump Shotgun", "Pull shotgun from armory rack.");
            sgItem.Activated += (s, e) =>
            {
                Game.Player.Character.Weapons.Give(WeaponHash.PumpShotgun, 48, true, true);
                PoliceData.Notify("~b~Pump Shotgun~w~ equipped.");
            };
            ArmoryMenu.Add(sgItem);

            NativeItem extItem = new NativeItem("Take Fire Extinguisher", "For burning crash vehicles.");
            extItem.Activated += (s, e) =>
            {
                Game.Player.Character.Weapons.Give(WeaponHash.FireExtinguisher, 2000, true, true);
                PoliceData.Notify("~y~Fire Extinguisher~w~ equipped.");
            };
            ArmoryMenu.Add(extItem);

            // 3. Garage Motor Pool Menu (triggered at Green Parking marker or submenu)
            GarageMenu = new NativeMenu("Garage Motor Pool", "Spawn Add-On Patrol Cars");
            pool.Add(GarageMenu);
            GarageMenu.Parent = menu;

            NativeItem repairItem = new NativeItem("Repair & Wash Current Cruiser", "Fixes damage and cleans car.");
            repairItem.Activated += (s, e) => RepairAndWashCruiser();
            GarageMenu.Add(repairItem);

            string[] models = { "polnscout", "polnscout3", "bcsoalamo", "bcsostanier" };
            string[] labels = {
                "Police Cruiser Utility (polnscout)",
                "Police Cruiser Slicktop (polnscout3)",
                "BCSO Alamo 2015 (bcsoalamo)",
                "BCSO Stanier (bcsostanier)"
            };
            for (int i = 0; i < models.Length; i++)
            {
                string mod = models[i];
                string lbl = labels[i];
                NativeItem carBtn = new NativeItem("Spawn: " + lbl, "Spawns right in the station parking bay.");
                carBtn.Activated += (s, e) => { GarageMenu.Visible = false; SpawnPatrolVehicle(mod, lbl); };
                GarageMenu.Add(carBtn);
            }

            // 4. Holding Cell Booking Menu (triggered at Yellow Cell marker or submenu)
            BookingMenu = new NativeMenu("Cell Booking", "Select Offenses & Jail");
            pool.Add(BookingMenu);
            BookingMenu.Parent = menu;

            // Link Armory, Garage & Cell Booking into main Duty menu too
            NativeItem openArmory = new NativeItem("Open Armory Menu", "Weapons, vest & First Aid Kit.");
            openArmory.Activated += (s, e) => { menu.Visible = false; ArmoryMenu.Visible = true; };
            menu.Add(openArmory);

            NativeItem openGarage = new NativeItem("Open Garage Motor Pool", "Spawn your 4 patrol cars or repair.");
            openGarage.Activated += (s, e) => { menu.Visible = false; GarageMenu.Visible = true; };
            menu.Add(openGarage);

            NativeItem openCell = new NativeItem("Open Cell Booking", "Choose offenses & jail suspect.");
            openCell.Activated += (s, e) => { menu.Visible = false; RefreshBookingMenu(); BookingMenu.Visible = true; };
            menu.Add(openCell);

            return menu;
        }
    }
}
