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
                Position = new Vector3(-448.1f, 6012.5f, 31.7f),
                GarageSpawn = new Vector3(-455.8f, 6001.2f, 31.3f),
                GarageHeading = 315f
            },
            new StationLocation
            {
                Name = "Sandy Shores Sheriff's Office",
                Position = new Vector3(1853.2f, 3686.5f, 34.2f),
                GarageSpawn = new Vector3(1862.5f, 3681.5f, 33.7f),
                GarageHeading = 210f
            },
            new StationLocation
            {
                Name = "Mission Row Police Station",
                Position = new Vector3(441.2f, -981.9f, 30.6f),
                GarageSpawn = new Vector3(431.5f, -1018.8f, 28.8f),
                GarageHeading = 90f
            },
            new StationLocation
            {
                Name = "Vespucci Police Station",
                Position = new Vector3(-1108.1f, -845.2f, 19.3f),
                GarageSpawn = new Vector3(-1121.0f, -856.0f, 13.5f),
                GarageHeading = 40f
            }
        };

        public static Vehicle CurrentPatrolVehicle = null;
        private static int _tourniquetRemainingMs = 0;

        public static void InitializeBlips()
        {
            foreach (StationLocation s in Stations)
            {
                if (s.MapBlip != null && s.MapBlip.Exists()) continue;
                s.MapBlip = World.CreateBlip(s.Position);
                s.MapBlip.Sprite = BlipSprite.PoliceStation;
                s.MapBlip.Color = BlipColor.Blue;
                s.MapBlip.IsShortRange = true;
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

        public static void SpawnPatrolVehicle(string modelName, string label)
        {
            Ped player = Game.Player.Character;
            Model m = new Model(modelName);
            m.Request(800);
            if (!m.IsValid || !m.IsInCdImage)
            {
                m = new Model(VehicleHash.Sheriff2);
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
            {
                CurrentPatrolVehicle.Delete();
            }

            CurrentPatrolVehicle = World.CreateVehicle(m, spawnPos, heading);
            if (CurrentPatrolVehicle != null && CurrentPatrolVehicle.Exists())
            {
                CurrentPatrolVehicle.IsPersistent = true;
                player.SetIntoVehicle(CurrentPatrolVehicle, VehicleSeat.Driver);
                PoliceData.Notify("~g~Issued Cruiser:~w~ " + label);
            }
        }

        public static void SetPlayerUniform(PedHash hash, string label)
        {
            Model m = new Model(hash);
            m.Request(800);
            if (m.IsValid)
            {
                Game.Player.ChangeModel(m);
                Ped p = Game.Player.Character;
                p.Armor = 100;
                p.Weapons.Give(WeaponHash.StunGun, 1, false, true);
                p.Weapons.Give(WeaponHash.CombatPistol, 180, true, true);
                p.Weapons.Give(WeaponHash.Flashlight, 1, false, true);
                Function.Call(Hash.SET_POLICE_IGNORE_PLAYER, Game.Player.Handle, true);
                PoliceData.Notify("~b~Uniform Equipped:~w~ " + label);
            }
        }

        public static void UpdateMedicalTick(int deltaMs)
        {
            if (!PoliceData.OnDuty) return;
            Ped player = Game.Player.Character;
            if (player.IsDead)
            {
                PoliceData.IsOfficerBleeding = false;
                _tourniquetRemainingMs = 0;
                return;
            }

            if (player.Health < PoliceData.LastOfficerHealth - 15 && _tourniquetRemainingMs <= 0)
            {
                PoliceData.IsOfficerBleeding = true;
                PoliceData.Notify("~r~[KINETIC]~w~ Officer wounded and bleeding! Apply CAT Tourniquet from Duty/Trunk Menu.");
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
            {
                CurrentPatrolVehicle = p.CurrentVehicle;
            }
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
            PoliceData.Notify("~g~[KINETIC]~w~ CAT Tourniquet applied! Bleeding stopped, vitals stabilizing.");
        }

        public static StationLocation GetNearestStation(Vector3 pos)
        {
            StationLocation best = null;
            float bestDist = float.MaxValue;
            foreach (StationLocation s in Stations)
            {
                float d = pos.DistanceTo(s.Position);
                if (d < bestDist)
                {
                    bestDist = d;
                    best = s;
                }
            }
            return best;
        }

        public static NativeMenu BuildMenu(ObjectPool pool)
        {
            NativeMenu menu = new NativeMenu("Duty & Trunk Arsenal", "Station Locker & Patrol Gear");
            pool.Add(menu);

            NativeItem dutyItem = new NativeItem("Toggle Duty (10-41 / 10-42)", "Go on or off patrol duty instantly.");
            dutyItem.Activated += (s, e) => ToggleDuty();
            menu.Add(dutyItem);

            NativeListItem<string> uniformList = new NativeListItem<string>("Equip Uniform", "Select agency uniform.",
                new string[] { "BCSO Sheriff Deputy", "LSPD Patrol Officer", "SAHP Highway Trooper" });
            uniformList.Activated += (s, e) =>
            {
                if (uniformList.SelectedIndex == 0) SetPlayerUniform(PedHash.Sheriff01SMY, "BCSO Deputy");
                else if (uniformList.SelectedIndex == 1) SetPlayerUniform(PedHash.Cop01SMY, "LSPD Officer");
                else SetPlayerUniform(PedHash.Hwaycop01SMY, "SAHP Trooper");
            };
            menu.Add(uniformList);

            NativeListItem<string> carList = new NativeListItem<string>("Issue Patrol Vehicle", "Spawn patrol unit.",
                new string[] { "Sheriff SUV (Tahoe)", "Sheriff Cruiser", "LSPD Interceptor", "Unmarked Cruiser" });
            carList.Activated += (s, e) =>
            {
                if (carList.SelectedIndex == 0) SpawnPatrolVehicle("sheriff2", "Sheriff SUV");
                else if (carList.SelectedIndex == 1) SpawnPatrolVehicle("sheriff", "Sheriff Cruiser");
                else if (carList.SelectedIndex == 2) SpawnPatrolVehicle("police3", "LSPD Interceptor");
                else SpawnPatrolVehicle("police4", "Unmarked Cruiser");
            };
            menu.Add(carList);

            NativeItem armorItem = new NativeItem("Trunk: Replenish Armor & Ammo", "Put on a fresh ballistic vest and reload all mags.");
            armorItem.Activated += (s, e) =>
            {
                OpenTrunk(true);
                Ped p = Game.Player.Character;
                p.Armor = 100;
                p.Weapons.Give(WeaponHash.CombatPistol, 180, false, true);
                p.Weapons.Give(WeaponHash.CarbineRifle, 240, false, true);
                PoliceData.Notify("~g~[KINETIC]~w~ Armor & Ammo replenished.");
            };
            menu.Add(armorItem);

            NativeItem arItem = new NativeItem("Trunk: Equip AR-15 Carbine", "Pull patrol rifle from trunk rack.");
            arItem.Activated += (s, e) =>
            {
                OpenTrunk(true);
                Game.Player.Character.Weapons.Give(WeaponHash.CarbineRifle, 240, true, true);
                PoliceData.Notify("~b~AR-15 Carbine~w~ locked and loaded.");
            };
            menu.Add(arItem);

            NativeItem sgItem = new NativeItem("Trunk: Equip Pump Shotgun", "Pull 12-gauge shotgun from trunk.");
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

            NativeItem tqItem = new NativeItem("Medical: Apply CAT Tourniquet", "Stop active bleeding & stabilize officer health.");
            tqItem.Activated += (s, e) => ApplyTourniquet();
            menu.Add(tqItem);

            NativeItem closeTrunk = new NativeItem("Close Patrol Trunk", "Shut the rear tailgate/trunk.");
            closeTrunk.Activated += (s, e) => OpenTrunk(false);
            menu.Add(closeTrunk);

            return menu;
        }
    }
}
