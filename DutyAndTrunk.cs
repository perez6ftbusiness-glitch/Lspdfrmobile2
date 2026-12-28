using System;
using System.Collections.Generic;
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
        public Vector3 Position;
        public Vector3 InteriorPos;
        public Vector3 ArmorySpot;
        public Vector3 GarageSpawn;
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
                ArmorySpot = new Vector3(-440.5f, 6011.2f, 31.7f),
                GarageSpawn = new Vector3(-460.5f, 6008.2f, 31.3f),
                GarageHeading = 315f
            },
            new StationLocation
            {
                Name = "Rockford Hills Police Station",
                Position = new Vector3(-561.4f, -135.2f, 38.0f),
                InteriorPos = Vector3.Zero,
                ArmorySpot = new Vector3(-557.2f, -130.5f, 38.0f),
                GarageSpawn = new Vector3(-572.5f, -128.0f, 37.6f),
                GarageHeading = 210f
            },
            new StationLocation
            {
                Name = "Vinewood Police Station",
                Position = new Vector3(639.8f, 1.8f, 82.8f),
                InteriorPos = Vector3.Zero,
                ArmorySpot = new Vector3(642.5f, 5.2f, 82.8f),
                GarageSpawn = new Vector3(624.5f, 14.5f, 82.8f),
                GarageHeading = 250f
            },
            new StationLocation
            {
                Name = "Vespucci Police Station",
                Position = new Vector3(-1108.1f, -845.2f, 19.3f),
                InteriorPos = Vector3.Zero,
                ArmorySpot = new Vector3(-1103.5f, -841.0f, 19.3f),
                GarageSpawn = new Vector3(-1121.0f, -856.0f, 13.5f),
                GarageHeading = 40f
            },
            new StationLocation
            {
                Name = "Sandy Shores Sheriff's Office",
                Position = new Vector3(1851.5f, 3683.8f, 34.2f),
                InteriorPos = new Vector3(1854.25f, 3686.74f, 34.2f),
                ArmorySpot = new Vector3(1857.2f, 3689.5f, 34.2f),
                GarageSpawn = new Vector3(1866.0f, 3678.5f, 33.7f),
                GarageHeading = 210f
            }
        };

        public static Vehicle CurrentPatrolVehicle = null;
        private static int _tourniquetRemainingMs = 0;
        private static int _lastInteriorCheckMs = 0;
        private static Vector3 _savedOutsidePos = Vector3.Zero;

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

            Prop[] props = World.GetNearbyProps(st.InteriorPos, 16f);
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
                // Safely return outside to where you entered from
                Vector3 backPos = _savedOutsidePos != Vector3.Zero ? _savedOutsidePos : paleto.Position;
                Function.Call(Hash.DO_SCREEN_FADE_OUT, 300);
                Script.Wait(320);
                SafeTeleportEntity(player, backPos, 135f, false);
                Function.Call(Hash.DO_SCREEN_FADE_IN, 350);
                PoliceData.Notify("~b~Stepped outside Sheriff's Office.");
                return;
            }

            _savedOutsidePos = player.Position;

            // Check if Paleto Bay has an MLO floor loaded (e.g. Paleto Bay Extended Interior)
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
                // Fallback to real Sandy Shores Sheriff's Office interior (v_sheriff) so you never fall in a void!
                UnlockStationInteriorAndDoors(sandy);
                SafeTeleportEntity(player, sandy.InteriorPos, 20f, false);
                PoliceData.Notify("~g~Entered Sheriff Interior~w~ (Install Paleto MLO for Paleto's own rooms).");
            }

            Function.Call(Hash.DO_SCREEN_FADE_IN, 350);
        }

        public static void SpawnPatrolVehicle(string modelName, string label)
        {
            Ped player = Game.Player.Character;
            Model m = new Model(modelName);
            m.Request(800);
            if (!m.IsValid || !m.IsInCdImage)
            {
                m = new Model(VehicleHash.Police3);
                m.Request(800);
            }

            Vector3 spawnPos = player.Position + player.ForwardVector * 5.0f;
            float heading = player.Heading;

            StationLocation nearest = GetNearestStation(player.Position);
            if (nearest != null && player.Position.DistanceTo(nearest.Position) < 60f)
            {
                spawnPos = nearest.GarageSpawn;
                heading = nearest.GarageHeading;
            }

            if (CurrentPatrolVehicle != null && CurrentPatrolVehicle.Exists() && CurrentPatrolVehicle.Position.DistanceTo(player.Position) < 40f)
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
            if (pv == null || !pv.Exists())
            {
                PoliceData.Notify("~y~No patrol cruiser nearby to repair.");
                return;
            }
            pv.Repair();
            pv.DirtLevel = 0f;
            PoliceData.PlayRadioAck();
            PoliceData.Notify("~g~[Motor Pool]~w~ Cruiser repaired & detailed!");
        }

        public static void UpdateMedicalTick(int deltaMs)
        {
            if (Game.GameTime - _lastInteriorCheckMs > 2500)
            {
                _lastInteriorCheckMs = Game.GameTime;
                StationLocation st = GetNearestStation(Game.Player.Character.Position);
                if (st != null && st.InteriorPos != Vector3.Zero && Game.Player.Character.Position.DistanceTo(st.Position) < 45f)
                {
                    UnlockStationInteriorAndDoors(st);
                }
            }

            if (!PoliceData.OnDuty) return;
            Ped player = Game.Player.Character;
            if (player.IsDead) { PoliceData.IsOfficerBleeding = false; _tourniquetRemainingMs = 0; return; }

            if (player.Health < PoliceData.LastOfficerHealth - 15 && _tourniquetRemainingMs <= 0)
            {
                PoliceData.IsOfficerBleeding = true;
                PoliceData.Notify("~r~[KINETIC]~w~ Officer wounded! Apply CAT Tourniquet from Duty/Trunk Menu.");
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
            if (p.IsInVehicle() && p.CurrentVehicle != null && p.CurrentVehicle.Exists())
                CurrentPatrolVehicle = p.CurrentVehicle;
            if (CurrentPatrolVehicle != null && CurrentPatrolVehicle.Exists()) return CurrentPatrolVehicle;
            Vehicle last = p.LastVehicle;
            if (last != null && last.Exists() && last.ClassType == VehicleClass.Emergency)
            {
                CurrentPatrolVehicle = last;
                return last;
            }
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

        public static NativeMenu BuildMenu(ObjectPool pool)
        {
            NativeMenu menu = new NativeMenu("Duty & Station HQ", "Office, Armory & Garage Bay");
            pool.Add(menu);

            NativeItem dutyItem = new NativeItem("Toggle Duty (10-41 / 10-42)", "Go on or off patrol duty.");
            dutyItem.Activated += (s, e) => ToggleDuty();
            menu.Add(dutyItem);

            string[] stNames = new string[Stations.Count];
            for (int i = 0; i < Stations.Count; i++) stNames[i] = Stations[i].Name;
            NativeListItem<string> travelItem = new NativeListItem<string>("Fast-Travel Precinct", "Warp cleanly to Paleto Bay or City HQ.", stNames);
            travelItem.Activated += (s, e) => { menu.Visible = false; FastTravelToStation(Stations[travelItem.SelectedIndex]); };
            menu.Add(travelItem);

            NativeItem enterPaleto = new NativeItem("Enter / Exit Sheriff Interior", "Step inside real Sheriff HQ (no void fall!).");
            enterPaleto.Activated += (s, e) => { menu.Visible = false; EnterOrExitPaletoSheriff(); };
            menu.Add(enterPaleto);

            NativeItem repairItem = new NativeItem("Garage: Repair & Wash Cruiser", "Fixes damage and cleans patrol car.");
            repairItem.Activated += (s, e) => RepairAndWashCruiser();
            menu.Add(repairItem);

            NativeListItem<string> carList = new NativeListItem<string>("Garage: Spawn Add-On Cruiser", "Your 4 selected patrol vehicles.",
                new string[] { "Police Cruiser Utility (polnscout)", "Police Cruiser Slicktop (polnscout3)", "BCSO Alamo 2015 (bcsoalamo)", "BCSO Stanier (bcsostanier)" });
            carList.Activated += (s, e) =>
            {
                string[] models = { "polnscout", "polnscout3", "bcsoalamo", "bcsostanier" };
                SpawnPatrolVehicle(models[carList.SelectedIndex], carList.SelectedItem);
            };
            menu.Add(carList);

            NativeItem armorItem = new NativeItem("Armory: Replenish Armor & Ammo", "Fresh ballistic vest & reload mags.");
            armorItem.Activated += (s, e) =>
            {
                OpenTrunk(true);
                Ped p = Game.Player.Character;
                p.Armor = 100;
                p.Weapons.Give(WeaponHash.CombatPistol, 180, false, true);
                p.Weapons.Give(WeaponHash.CarbineRifle, 240, false, true);
                PoliceData.Notify("~g~[Armory]~w~ Armor & Ammo replenished.");
            };
            menu.Add(armorItem);

            NativeItem arItem = new NativeItem("Armory: Equip AR-15 Carbine", "Pull patrol rifle from rack.");
            arItem.Activated += (s, e) =>
            {
                OpenTrunk(true);
                Game.Player.Character.Weapons.Give(WeaponHash.CarbineRifle, 240, true, true);
                PoliceData.Notify("~b~AR-15 Carbine~w~ locked and loaded.");
            };
            menu.Add(arItem);

            NativeItem sgItem = new NativeItem("Armory: Equip Pump Shotgun", "Pull 12-gauge shotgun.");
            sgItem.Activated += (s, e) =>
            {
                OpenTrunk(true);
                Game.Player.Character.Weapons.Give(WeaponHash.PumpShotgun, 48, true, true);
                PoliceData.Notify("~b~Pump Shotgun~w~ equipped.");
            };
            menu.Add(sgItem);

            NativeItem extItem = new NativeItem("Trunk: Grab Fire Extinguisher", "Use on vehicle fires.");
            extItem.Activated += (s, e) =>
            {
                OpenTrunk(true);
                Game.Player.Character.Weapons.Give(WeaponHash.FireExtinguisher, 2000, true, true);
                PoliceData.Notify("~y~Fire Extinguisher~w~ ready.");
            };
            menu.Add(extItem);

            NativeItem tqItem = new NativeItem("Medical: Apply CAT Tourniquet", "Stop active bleeding.");
            tqItem.Activated += (s, e) => ApplyTourniquet();
            menu.Add(tqItem);

            NativeItem closeTrunk = new NativeItem("Close Patrol Trunk", "Shut rear tailgate/trunk.");
            closeTrunk.Activated += (s, e) => OpenTrunk(false);
            menu.Add(closeTrunk);

            return menu;
        }
    }
}
