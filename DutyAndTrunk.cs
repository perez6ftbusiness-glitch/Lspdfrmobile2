using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.IO;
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
        public Vector3 CellSpot;
        public Vector3 CellInside;
        public Vector3 GarageSpawn;
        public float GarageHeading;
        public Blip MapBlip;
    }

    public class SavedStaffSpot
    {
        public Vector3 Pos;
        public float Heading;
        public string Scenario;
        public bool Female;
        public bool IsSitting;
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
                ArmorySpot = new Vector3(-440.0f, 5991.3f, 31.7f),
                CellSpot = new Vector3(-428.9f, 5996.8f, 31.7f),
                CellInside = new Vector3(-427.2f, 5998.6f, 31.7f),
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

        public const int MaxBagUses = 5;
        public static bool HoldingFirstAidKit = false;
        public static int HeldFirstAidUses = 0;
        public static int TrunkFirstAidKits = 0;
        public static int TrunkFirstAidUses = 0;
        private static Prop _heldMedkitProp = null;

        private static readonly List<SavedStaffSpot> _paletoStaffSpots = new List<SavedStaffSpot>();
        private static readonly List<Ped> _stationStaff = new List<Ped>();
        private static StationLocation _staffStation = null;

        public static NativeMenu ArmoryMenu;
        public static NativeMenu GarageMenu;
        public static NativeMenu BookingMenu;
        private static readonly List<ChargeDef> _bookingOffenses = new List<ChargeDef>();
        private static Ped _jailedDisplayPed = null;
        private static int _jailedDespawnAtMs = 0;

        private static readonly string[] ZoneConfigPaths = {
            @"scripts\BlueLineLSPDFR\paleto_zones.txt",
            @"mods\scripthook\scripts\BlueLineLSPDFR\paleto_zones.txt"
        };

        private static readonly string[] StaffConfigPaths = {
            @"scripts\BlueLineLSPDFR\paleto_staff_v2.txt",
            @"mods\scripthook\scripts\BlueLineLSPDFR\paleto_staff_v2.txt"
        };

        public static void InitializeBlips()
        {
            Function.Call(Hash.REQUEST_IPL, "hei_cs1_16_interior_v_sheriff2_milo_");
            LoadPaletoZones();
            LoadDefaultOrSavedStaff();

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

        private static void LoadPaletoZones()
        {
            foreach (string path in ZoneConfigPaths)
            {
                try
                {
                    if (!File.Exists(path)) continue;
                    string[] lines = File.ReadAllLines(path);
                    StationLocation p = Stations[0];
                    foreach (string raw in lines)
                    {
                        string[] kv = raw.Split('=');
                        if (kv.Length != 2) continue;
                        string[] xyz = kv[1].Split(',');
                        if (xyz.Length != 3) continue;
                        Vector3 v = new Vector3(
                            float.Parse(xyz[0], CultureInfo.InvariantCulture),
                            float.Parse(xyz[1], CultureInfo.InvariantCulture),
                            float.Parse(xyz[2], CultureInfo.InvariantCulture));
                        if (kv[0] == "OFFICE") p.Position = v;
                        else if (kv[0] == "ARMORY") p.ArmorySpot = v;
                        else if (kv[0] == "CELL") p.CellSpot = v;
                        else if (kv[0] == "CELLIN") p.CellInside = v;
                        else if (kv[0] == "GARAGE") p.GarageSpawn = v;
                    }
                    return;
                }
                catch { }
            }
        }

        private static void SavePaletoZones()
        {
            try
            {
                string dir = @"scripts\BlueLineLSPDFR";
                if (!Directory.Exists(dir)) Directory.CreateDirectory(dir);
                StationLocation p = Stations[0];
                string[] lines = {
                    string.Format(CultureInfo.InvariantCulture, "OFFICE={0:F2},{1:F2},{2:F2}", p.Position.X, p.Position.Y, p.Position.Z),
                    string.Format(CultureInfo.InvariantCulture, "ARMORY={0:F2},{1:F2},{2:F2}", p.ArmorySpot.X, p.ArmorySpot.Y, p.ArmorySpot.Z),
                    string.Format(CultureInfo.InvariantCulture, "CELL={0:F2},{1:F2},{2:F2}", p.CellSpot.X, p.CellSpot.Y, p.CellSpot.Z),
                    string.Format(CultureInfo.InvariantCulture, "CELLIN={0:F2},{1:F2},{2:F2}", p.CellInside.X, p.CellInside.Y, p.CellInside.Z),
                    string.Format(CultureInfo.InvariantCulture, "GARAGE={0:F2},{1:F2},{2:F2}", p.GarageSpawn.X, p.GarageSpawn.Y, p.GarageSpawn.Z)
                };
                File.WriteAllLines(Path.Combine(dir, "paleto_zones.txt"), lines);
            }
            catch { }
        }

        private static void LoadDefaultOrSavedStaff()
        {
            _paletoStaffSpots.Clear();
            foreach (string path in StaffConfigPaths)
            {
                try
                {
                    if (!File.Exists(path)) continue;
                    foreach (string raw in File.ReadAllLines(path))
                    {
                        string[] parts = raw.Split('|');
                        if (parts.Length < 7) continue;
                        _paletoStaffSpots.Add(new SavedStaffSpot
                        {
                            Pos = new Vector3(
                                float.Parse(parts[0], CultureInfo.InvariantCulture),
                                float.Parse(parts[1], CultureInfo.InvariantCulture),
                                float.Parse(parts[2], CultureInfo.InvariantCulture)),
                            Heading = float.Parse(parts[3], CultureInfo.InvariantCulture),
                            Scenario = parts[4],
                            Female = parts[5] == "1",
                            IsSitting = parts[6] == "1"
                        });
                    }
                    if (_paletoStaffSpots.Count > 0) return;
                }
                catch { }
            }

            _paletoStaffSpots.Add(new SavedStaffSpot
            {
                Pos = new Vector3(-441.2f, 6002.4f, 31.7f), Heading = 213f,
                Scenario = "PROP_HUMAN_SEAT_CHAIR", Female = false, IsSitting = true
            });
            _paletoStaffSpots.Add(new SavedStaffSpot
            {
                Pos = new Vector3(-433.4f, 5995.7f, 31.7f), Heading = 41f,
                Scenario = "PROP_HUMAN_SEAT_CHAIR", Female = true, IsSitting = true
            });
            _paletoStaffSpots.Add(new SavedStaffSpot
            {
                Pos = new Vector3(-435.9f, 6005.4f, 31.7f), Heading = 253f,
                Scenario = "WORLD_HUMAN_CLIPBOARD", Female = false, IsSitting = false
            });
            _paletoStaffSpots.Add(new SavedStaffSpot
            {
                Pos = new Vector3(-455.8f, 6004.5f, 31.3f), Heading = 315f,
                Scenario = "WORLD_HUMAN_COP_IDLES", Female = true, IsSitting = false
            });
        }

        private static void SavePaletoStaff()
        {
            try
            {
                string dir = @"scripts\BlueLineLSPDFR";
                if (!Directory.Exists(dir)) Directory.CreateDirectory(dir);
                List<string> lines = new List<string>();
                foreach (SavedStaffSpot s in _paletoStaffSpots)
                {
                    lines.Add(string.Format(CultureInfo.InvariantCulture, "{0:F2}|{1:F2}|{2:F2}|{3:F1}|{4}|{5}|{6}",
                        s.Pos.X, s.Pos.Y, s.Pos.Z, s.Heading, s.Scenario, s.Female ? "1" : "0", s.IsSitting ? "1" : "0"));
                }
                File.WriteAllLines(Path.Combine(dir, "paleto_staff_v2.txt"), lines.ToArray());
            }
            catch { }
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

        public static void SetDutyStatus(DutyStatus newStatus)
        {
            bool wasOnDuty = PoliceData.OnDuty;
            PoliceData.CurrentDutyStatus = newStatus;
            PoliceData.OnDuty = newStatus != DutyStatus.OffDuty;

            Ped player = Game.Player.Character;
            PoliceData.PlayRadioBeep();

            if (PoliceData.OnDuty)
            {
                if (!wasOnDuty)
                {
                    PoliceData.ResetShiftStats();
                    PoliceData.LastOfficerHealth = player.Health;
                    PoliceData.IsOfficerBleeding = false;

                    player.Armor = 100;
                    player.Weapons.Give(WeaponHash.StunGun, 1, false, true);
                    player.Weapons.Give(WeaponHash.CombatPistol, 180, true, true);
                    player.Weapons.Give(WeaponHash.Flashlight, 1, false, true);
                    player.Weapons.Give(WeaponHash.Nightstick, 1, false, true);

                    Game.MaxWantedLevel = 0;
                    Game.Player.WantedLevel = 0;
                    int copGroup = Function.Call<int>(Hash.GET_HASH_KEY, "COP");
                    int pGroup = player.RelationshipGroup.Hash;
                    Function.Call(Hash.SET_POLICE_IGNORE_PLAYER, Game.Player.Handle, false);
                    Function.Call(Hash.SET_RELATIONSHIP_BETWEEN_GROUPS, 1, copGroup, pGroup);
                    Function.Call(Hash.SET_RELATIONSHIP_BETWEEN_GROUPS, 1, pGroup, copGroup);
                }

                if (newStatus == DutyStatus.Available)
                {
                    PoliceData.Notify("~g~[DISPATCH]~w~ Copy " + PoliceData.Callsign + ", 10-41 Available (" + PoliceData.GetRankTitle(PoliceData.OfficerXP) + ").");
                    AiChat.PlayRadioExchange(
                        "duty_1041",
                        "Dispatch, show me Sam forty-four, ten forty-one, available for calls.",
                        "Copy Sam forty-four, showing you ten forty-one, available.",
                        "Dispatch, show me SAM-44 10-41 available.",
                        "Copy SAM-44, showing you 10-41 available.",
                        true);
                }
                else if (newStatus == DutyStatus.Busy)
                {
                    PoliceData.Notify("~y~[DISPATCH]~w~ Copy " + PoliceData.Callsign + ", 10-6 Busy (new 911 calls paused).");
                    AiChat.PlayRadioExchange(
                        "duty_1006",
                        "Dispatch, show me Sam forty-four, ten-six, busy.",
                        "Copy Sam forty-four, showing you busy.",
                        "Dispatch, show me SAM-44 10-6 busy.",
                        "Copy SAM-44, showing you busy.",
                        true);
                }
                else if (newStatus == DutyStatus.Unavailable)
                {
                    PoliceData.Notify("~r~[DISPATCH]~w~ Copy " + PoliceData.Callsign + ", 10-7 Unavailable (out of service).");
                    AiChat.PlayRadioExchange(
                        "duty_1007",
                        "Dispatch, show me Sam forty-four, ten-seven, unavailable.",
                        "Copy Sam forty-four, showing you unavailable.",
                        "Dispatch, show me SAM-44 10-7 unavailable.",
                        "Copy SAM-44, showing you unavailable.",
                        true);
                }
            }
            else
            {
                Function.Call(Hash.SET_POLICE_IGNORE_PLAYER, Game.Player.Handle, false);
                Game.MaxWantedLevel = 5;
                PartnerAndBackup.DismissPartner();
                Callouts.EndCallout(true);
                TrafficStopAndALPR.EndTrafficStop(false);
                if (wasOnDuty) UiRenderer.ShowShiftSummary(11000);
                PoliceData.Notify("~b~[DISPATCH]~w~ Copy " + PoliceData.Callsign + ", 10-42 End of Patrol.");
                AiChat.PlayRadioExchange(
                    "duty_1042",
                    "Dispatch, show me Sam forty-four, ten forty-two, end of patrol.",
                    "Copy Sam forty-four, showing you ten forty-two. Stay safe.",
                    "Dispatch, show me SAM-44 10-42.",
                    "Copy SAM-44, showing you 10-42. Stay safe.",
                    true);
            }
        }

        public static void ToggleDuty()
        {
            SetDutyStatus(PoliceData.OnDuty ? DutyStatus.OffDuty : DutyStatus.Available);
        }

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
                PoliceData.Notify("~y~Holding Red Medic Bag (" + HeldFirstAidUses + "/" + MaxBagUses + " uses).");
                return;
            }
            if (fromTrunk)
            {
                if (TrunkFirstAidKits <= 0 && TrunkFirstAidUses <= 0)
                {
                    PoliceData.Notify("~y~No Medic Bag in trunk! Grab one at Red Armory.");
                    return;
                }
                OpenTrunk(true);
                HeldFirstAidUses = TrunkFirstAidUses > 0 ? Math.Min(MaxBagUses, TrunkFirstAidUses) : MaxBagUses;
                TrunkFirstAidUses = Math.Max(0, TrunkFirstAidUses - HeldFirstAidUses);
                TrunkFirstAidKits = TrunkFirstAidUses > 0 ? Math.Max(1, (TrunkFirstAidUses + MaxBagUses - 1) / MaxBagUses) : 0;
            }
            else HeldFirstAidUses = MaxBagUses;

            Ped player = Game.Player.Character;
            if (LoadAnim("pickup_object", 280))
                Function.Call(Hash.TASK_PLAY_ANIM, player.Handle, "pickup_object", "pickup_low", 8.0f, -8.0f, 1000, 48, 0f, false, false, false);

            AttachMedkitToHand(player);
            HoldingFirstAidKit = true;
            PoliceData.PlayRadioBeep();

            if (fromTrunk)
            {
                Script.Wait(350); OpenTrunk(false);
                PoliceData.Notify("~g~[Trunk]~w~ Red Medic Bag (" + HeldFirstAidUses + "/" + MaxBagUses + " uses).");
            }
            else PoliceData.Notify("~g~[Armory]~w~ Red Medic Bag (" + MaxBagUses + " uses)!");
        }

        public static void StoreFirstAidKitInTrunk()
        {
            if (!HoldingFirstAidKit) return;
            Vehicle pv = GetPlayerPatrolVehicle();
            if (pv == null || !pv.Exists()) { PoliceData.Notify("~y~Stand behind your cruiser trunk."); return; }

            OpenTrunk(true);
            Ped player = Game.Player.Character;
            Function.Call(Hash.TASK_TURN_PED_TO_FACE_ENTITY, player.Handle, pv.Handle, 600);
            if (LoadAnim("mini@repair", 280))
                Function.Call(Hash.TASK_PLAY_ANIM, player.Handle, "mini@repair", "fixing_a_ped", 8.0f, -8.0f, 1100, 48, 0f, false, false, false);

            Script.Wait(450);
            DropHeldMedkitProp();
            TrunkFirstAidUses += Math.Max(1, HeldFirstAidUses);
            TrunkFirstAidKits = (TrunkFirstAidUses + MaxBagUses - 1) / MaxBagUses;
            HeldFirstAidUses = 0; HoldingFirstAidKit = false;
            OpenTrunk(false);

            PoliceData.PlayRadioAck();
            PoliceData.Notify("~g~[Trunk]~w~ Bag stored (" + TrunkFirstAidUses + " uses total).");
        }

        public static void ReattachMedkitIfHolding()
        {
            if (HoldingFirstAidKit && HeldFirstAidUses > 0) AttachMedkitToHand(Game.Player.Character);
        }

        private static void AttachMedkitToHand(Ped player)
        {
            DropHeldMedkitProp();
            Model m = new Model("prop_med_bag_01"); m.Request(500);
            if (!m.IsValid || !m.IsInCdImage) { m = new Model("prop_ld_health_pack"); m.Request(400); }
            if (!m.IsValid) return;

            _heldMedkitProp = World.CreateProp(m, player.Position + Vector3.WorldUp * 0.5f, false, false);
            if (_heldMedkitProp != null && _heldMedkitProp.Exists())
            {
                Function.Call(Hash.SET_ENTITY_COLLISION, _heldMedkitProp.Handle, false, false);
                int boneIdx = Function.Call<int>(Hash.GET_PED_BONE_INDEX, player.Handle, 57005);
                Function.Call(Hash.ATTACH_ENTITY_TO_ENTITY, _heldMedkitProp.Handle, player.Handle, boneIdx,
                    0.18f, 0.0f, -0.02f, 0f, 270f, 0f, true, true, false, true, 1, true);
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

        private static void ManageStationStaff(StationLocation nearest)
        {
            Ped player = Game.Player.Character;
            if (nearest == null || player.Position.DistanceTo(nearest.Position) > 65f)
            {
                if (_stationStaff.Count > 0) DespawnStationStaff();
                return;
            }
            if (_staffStation == nearest && _stationStaff.Count > 0) return;

            DespawnStationStaff();
            _staffStation = nearest;

            if (nearest == Stations[0])
            {
                foreach (SavedStaffSpot s in _paletoStaffSpots)
                    SpawnCalmStaff(s.Pos, s.Heading, s.Scenario, s.Female ? PedHash.Sheriff01SFY : PedHash.Sheriff01SMY, s.IsSitting);
            }
            else
            {
                SpawnCalmStaff(nearest.Position + new Vector3(1.8f, 1.2f, 0f), 180f, "WORLD_HUMAN_CLIPBOARD", PedHash.Cop01SMY, false);
                SpawnCalmStaff(nearest.GarageSpawn + new Vector3(2.8f, 0f, 0f), nearest.GarageHeading, "WORLD_HUMAN_COP_IDLES", PedHash.Cop01SFY, false);
            }
        }

        private static void SpawnCalmStaff(Vector3 pos, float heading, string scenario, PedHash hash, bool isSitting)
        {
            Model m = new Model(hash); m.Request(600);
            if (!m.IsValid) m = new Model(PedHash.Sheriff01SMY);

            Ped p = World.CreatePed(m, pos, heading);
            if (p != null && p.Exists())
            {
                Function.Call(Hash.SET_PED_DEFAULT_COMPONENT_VARIATION, p.Handle);
                p.Weapons.RemoveAll();
                p.IsPersistent = true;
                p.BlockPermanentEvents = true;
                p.IsInvincible = true;
                p.CanRagdoll = false;
                Function.Call(Hash.SET_ENTITY_PROOFS, p.Handle, true, true, true, true, true, true, true, true);
                p.RelationshipGroup = Game.Player.Character.RelationshipGroup;
                Function.Call(Hash.SET_PED_COMBAT_ATTRIBUTES, p.Handle, 46, false);
                Function.Call(Hash.SET_PED_FLEE_ATTRIBUTES, p.Handle, 0, false);

                if (isSitting)
                {
                    Function.Call(Hash.TASK_START_SCENARIO_AT_POSITION, p.Handle, "PROP_HUMAN_SEAT_CHAIR",
                        pos.X, pos.Y, pos.Z - 0.52f, heading, 0, true, true);
                }
                else
                {
                    Function.Call(Hash.SET_ENTITY_COORDS_NO_OFFSET, p.Handle, pos.X, pos.Y, pos.Z, false, false, false);
                    Function.Call(Hash.TASK_START_SCENARIO_IN_PLACE, p.Handle, scenario, 0, true);
                }
                _stationStaff.Add(p);
            }
        }

        private static void DespawnStationStaff()
        {
            foreach (Ped p in _stationStaff) if (p != null && p.Exists()) p.Delete();
            _stationStaff.Clear();
            _staffStation = null;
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
            foreach (Prop pr in World.GetNearbyProps(st.InteriorPos, 18f))
            {
                if (pr == null || !pr.Exists()) continue;
                Function.Call(Hash.SET_STATE_OF_CLOSEST_DOOR_OF_TYPE, pr.Model.Hash, pr.Position.X, pr.Position.Y, pr.Position.Z, false, 0.0f, false);
                Function.Call(Hash.FREEZE_ENTITY_POSITION, pr.Handle, false);
            }
        }

        public static void SpawnPatrolVehicle(string modelName, string label, bool warpPlayerIn = true)
        {
            Ped player = Game.Player.Character;
            Model m = new Model(modelName); m.Request(800);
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
                if (warpPlayerIn) player.SetIntoVehicle(CurrentPatrolVehicle, VehicleSeat.Driver);
                PoliceData.Notify("~g~Issued Cruiser:~w~ " + label + (warpPlayerIn ? "" : " (in parking stall)"));
            }
        }

        public static void RepairAndWashCruiser()
        {
            Vehicle pv = GetPlayerPatrolVehicle();
            if (pv == null || !pv.Exists()) { PoliceData.Notify("~y~No patrol cruiser nearby."); return; }
            pv.Repair(); pv.DirtLevel = 0f;
            PoliceData.PlayRadioAck();
            PoliceData.Notify("~g~[Motor Pool]~w~ Cruiser repaired & detailed!");
        }

        public static void UpdateMedicalTick(int deltaMs)
        {
            if (Game.GameTime - _lastInteriorCheckMs > 2000)
            {
                _lastInteriorCheckMs = Game.GameTime;
                StationLocation st = GetNearestStation(Game.Player.Character.Position);
                if (st != null && st.InteriorPos != Vector3.Zero && Game.Player.Character.Position.DistanceTo(st.Position) < 55f)
                    UnlockStationInteriorAndDoors(st);
                ManageStationStaff(st);
            }

            if (_jailedDisplayPed != null && _jailedDisplayPed.Exists() && Game.GameTime > _jailedDespawnAtMs)
            {
                _jailedDisplayPed.Delete(); _jailedDisplayPed = null;
            }

            if (!PoliceData.OnDuty) return;
            Ped player = Game.Player.Character;
            if (player.IsDead)
            {
                PoliceData.IsOfficerBleeding = false; _tourniquetRemainingMs = 0;
                HoldingFirstAidKit = false; HeldFirstAidUses = 0; DropHeldMedkitProp();
                return;
            }

            if (player.Health < PoliceData.LastOfficerHealth - 15 && _tourniquetRemainingMs <= 0)
            {
                PoliceData.IsOfficerBleeding = true;
                PoliceData.Notify("~r~[KINETIC]~w~ Officer wounded! Apply CAT Tourniquet.");
            }
            PoliceData.LastOfficerHealth = player.Health;

            if (PoliceData.IsOfficerBleeding && player.Health > 25) { player.Health -= 1; PoliceData.LastOfficerHealth = player.Health; }
            else if (_tourniquetRemainingMs > 0)
            {
                _tourniquetRemainingMs -= deltaMs;
                if (player.Health < player.MaxHealth) { player.Health = Math.Min(player.MaxHealth, player.Health + 3); PoliceData.LastOfficerHealth = player.Health; }
            }
        }

        public static void DrawStationZoneMarkers(bool anyMenuOpen)
        {
            Ped player = Game.Player.Character;
            StationLocation st = GetNearestStation(player.Position);
            if (st == null || player.Position.DistanceTo(st.Position) > 65f) return;

            World.DrawMarker(MarkerType.Cylinder, st.Position - Vector3.WorldUp * 0.95f,
                Vector3.Zero, Vector3.Zero, new Vector3(1.1f, 1.1f, 0.7f), Color.FromArgb(145, 30, 130, 255));
            World.DrawMarker(MarkerType.Cylinder, st.ArmorySpot - Vector3.WorldUp * 0.95f,
                Vector3.Zero, Vector3.Zero, new Vector3(1.1f, 1.1f, 0.7f), Color.FromArgb(145, 235, 55, 55));
            World.DrawMarker(MarkerType.Cylinder, st.CellSpot - Vector3.WorldUp * 0.95f,
                Vector3.Zero, Vector3.Zero, new Vector3(1.1f, 1.1f, 0.7f), Color.FromArgb(145, 245, 185, 20));
            World.DrawMarker(MarkerType.Cylinder, st.GarageSpawn - Vector3.WorldUp * 0.95f,
                Vector3.Zero, Vector3.Zero, new Vector3(2.3f, 2.3f, 0.5f), Color.FromArgb(135, 34, 197, 94));

            if (anyMenuOpen) return;
            if (player.Position.DistanceTo(st.ArmorySpot) < 2.3f)
                PoliceData.ShowHelpThisFrame("Press ~INPUT_CONTEXT~ (~b~E~w~) for ~r~Armory~w~ (Gear & Red Medic Bag).");
            else if (player.Position.DistanceTo(st.CellSpot) < 2.3f)
                PoliceData.ShowHelpThisFrame("Press ~INPUT_CONTEXT~ (~b~E~w~) for ~y~Cell Booking & Offenses~w~.");
            else if (player.Position.DistanceTo(st.GarageSpawn) < 3.4f)
                PoliceData.ShowHelpThisFrame("Press ~INPUT_CONTEXT~ (~b~E~w~) for ~g~Garage Motor Pool~w~.");
            else if (player.Position.DistanceTo(st.Position) < 2.5f)
                PoliceData.ShowHelpThisFrame("Press ~INPUT_CONTEXT~ (~b~E~w~) or ~b~F7~w~ for ~b~Duty & Office~w~.");
        }

        public static bool TryOpenNearbyStationZone()
        {
            Ped player = Game.Player.Character;
            StationLocation st = GetNearestStation(player.Position);
            if (st == null || player.Position.DistanceTo(st.Position) > 65f) return false;
            if (player.Position.DistanceTo(st.ArmorySpot) < 2.3f) { ArmoryMenu.Visible = true; return true; }
            if (player.Position.DistanceTo(st.CellSpot) < 2.3f) { RefreshBookingMenu(); BookingMenu.Visible = true; return true; }
            if (player.Position.DistanceTo(st.GarageSpawn) < 3.4f) { GarageMenu.Visible = true; return true; }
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
            PoliceData.IsOfficerBleeding = false; _tourniquetRemainingMs = 15000;
            PoliceData.Notify("~g~[KINETIC]~w~ CAT Tourniquet applied! Bleeding stopped.");
        }

        public static StationLocation GetNearestStation(Vector3 pos)
        {
            StationLocation best = null; float bestDist = float.MaxValue;
            foreach (StationLocation s in Stations) { float d = pos.DistanceTo(s.Position); if (d < bestDist) { bestDist = d; best = s; } }
            return best;
        }

        public static Ped FindBookableSuspect()
        {
            if (SuspectAndEvidence.EscortedPed != null && SuspectAndEvidence.EscortedPed.Exists()) return SuspectAndEvidence.EscortedPed;
            Ped near = SuspectAndEvidence.FindNearestInteractablePed(8f);
            if (near != null && SuspectAndEvidence.IsCuffed(near)) return near;
            Vehicle pv = GetPlayerPatrolVehicle();
            if (pv != null && pv.Exists())
                foreach (Ped occ in pv.Occupants)
                    if (occ != null && occ.Exists() && SuspectAndEvidence.IsCuffed(occ)) return occ;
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
                suspect == null ? "Bring a cuffed suspect to yellow cell marker."
                : string.Format("Lock {0} in cell | {1} offenses | ${2:N0} | {3} mo", name, _bookingOffenses.Count, fine, months));
            bookBtn.Activated += (s, e) =>
            {
                if (suspect == null || !suspect.Exists()) { PoliceData.Notify("~y~Bring a cuffed suspect first!"); return; }
                BookingMenu.Visible = false;
                JailSuspectInsideCell(suspect, rec);
            };
            BookingMenu.Add(bookBtn);

            NativeItem clearBtn = new NativeItem("Clear Offenses (" + _bookingOffenses.Count + ")", "Reset charges.");
            clearBtn.Activated += (s, e) => { _bookingOffenses.Clear(); RefreshBookingMenu(); };
            BookingMenu.Add(clearBtn);

            foreach (ChargeDef c in PoliceData.PenalCode)
            {
                bool picked = _bookingOffenses.Contains(c);
                NativeItem chItem = new NativeItem((picked ? "~g~[X] " : "~w~[ ] ") + c.Code + " - " + c.Title,
                    string.Format("Fine: ${0} | Max: {1} mo", c.BaseFine, c.MaxMonths));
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
            if (finalCharges.Count == 0) finalCharges.Add(PoliceData.PenalCode[15]);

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
            PoliceData.Notify("~g~[BOOKED IN CELL]~w~ " + (rec != null ? rec.FullName : "Suspect") + " locked up!");
        }

        public static NativeMenu BuildMenu(ObjectPool pool)
        {
            NativeMenu menu = new NativeMenu("Duty & HQ", "Patrol Status, Staff & Gear");
            pool.Add(menu);

            NativeListItem<string> statusItem = new NativeListItem<string>("Patrol Status", "Switch Available, Busy, Unavailable, or Off Duty.",
                new string[] { "10-41 Available", "10-6 Busy", "10-7 Unavailable", "10-42 Off Duty" });
            statusItem.Activated += (s, e) =>
            {
                if (statusItem.SelectedIndex == 0) SetDutyStatus(DutyStatus.Available);
                else if (statusItem.SelectedIndex == 1) SetDutyStatus(DutyStatus.Busy);
                else if (statusItem.SelectedIndex == 2) SetDutyStatus(DutyStatus.Unavailable);
                else SetDutyStatus(DutyStatus.OffDuty);
            };
            menu.Add(statusItem);

            NativeItem dutyItem = new NativeItem("Quick Toggle (10-41 / 10-42)", "Instant clock in or clock out.");
            dutyItem.Activated += (s, e) => ToggleDuty();
            menu.Add(dutyItem);

            NativeListItem<string> calItem = new NativeListItem<string>("Move Marker", "Snap station zone to your feet.",
                new string[] { "Blue Office", "Red Armory", "Yellow Cell", "Cell Inside", "Green Garage" });
            calItem.Activated += (s, e) =>
            {
                Vector3 pos = Game.Player.Character.Position;
                StationLocation p = Stations[0];
                if (calItem.SelectedIndex == 0) p.Position = pos;
                else if (calItem.SelectedIndex == 1) p.ArmorySpot = pos;
                else if (calItem.SelectedIndex == 2) p.CellSpot = pos;
                else if (calItem.SelectedIndex == 3) p.CellInside = pos;
                else { p.GarageSpawn = pos; p.GarageHeading = Game.Player.Character.Heading; }
                SavePaletoZones();
                PoliceData.PlayRadioAck();
                PoliceData.Notify("~g~[Saved]~w~ Moved " + calItem.SelectedItem + " here!");
            };
            menu.Add(calItem);

            NativeListItem<string> placeStaff = new NativeListItem<string>("Add Officer", "Spawns & saves deputy here.",
                new string[] { "Sit Chair (M)", "Sit Chair (F)", "Clipboard (M)", "Guard (M)", "Idle (F)" });
            placeStaff.Activated += (s, e) =>
            {
                bool sit = placeStaff.SelectedIndex <= 1;
                bool fem = placeStaff.SelectedIndex == 1 || placeStaff.SelectedIndex == 4;
                string scen = sit ? "PROP_HUMAN_SEAT_CHAIR"
                    : (placeStaff.SelectedIndex == 3 ? "WORLD_HUMAN_GUARD_STAND"
                    : (placeStaff.SelectedIndex == 4 ? "WORLD_HUMAN_COP_IDLES" : "WORLD_HUMAN_CLIPBOARD"));

                SavedStaffSpot spot = new SavedStaffSpot
                {
                    Pos = Game.Player.Character.Position,
                    Heading = Game.Player.Character.Heading,
                    Scenario = scen, Female = fem, IsSitting = sit
                };
                _paletoStaffSpots.Add(spot);
                SavePaletoStaff();
                SpawnCalmStaff(spot.Pos, spot.Heading, spot.Scenario, fem ? PedHash.Sheriff01SFY : PedHash.Sheriff01SMY, sit);
                PoliceData.Notify("~g~[Staff Saved]~w~ Officer #" + _paletoStaffSpots.Count);
            };
            menu.Add(placeStaff);

            NativeItem undoStaff = new NativeItem("Undo Last Officer", "Removes last saved officer.");
            undoStaff.Activated += (s, e) =>
            {
                if (_paletoStaffSpots.Count == 0) return;
                _paletoStaffSpots.RemoveAt(_paletoStaffSpots.Count - 1);
                SavePaletoStaff(); DespawnStationStaff();
                ManageStationStaff(GetNearestStation(Game.Player.Character.Position));
                PoliceData.Notify("~y~Removed last station officer.");
            };
            menu.Add(undoStaff);

            NativeItem grabMedTrunk = new NativeItem("Trunk: Red Medic Bag", "Takes bag into hand.");
            grabMedTrunk.Activated += (s, e) => { menu.Visible = false; GrabFirstAidKitInHand(true); };
            menu.Add(grabMedTrunk);

            NativeItem tqItem = new NativeItem("Apply CAT Tourniquet", "Stop active officer bleeding.");
            tqItem.Activated += (s, e) => ApplyTourniquet();
            menu.Add(tqItem);

            NativeItem closeTrunk = new NativeItem("Close Patrol Trunk", "Shut rear tailgate/trunk.");
            closeTrunk.Activated += (s, e) => OpenTrunk(false);
            menu.Add(closeTrunk);

            ArmoryMenu = new NativeMenu("Sheriff Armory", "Weapons & Red Medic Bag");
            pool.Add(ArmoryMenu); ArmoryMenu.Parent = menu;

            NativeItem firstAidItem = new NativeItem("Take Red Medic Bag (5 Uses)", "Multi-use! Store in trunk or treat.");
            firstAidItem.Activated += (s, e) => { ArmoryMenu.Visible = false; GrabFirstAidKitInHand(false); };
            ArmoryMenu.Add(firstAidItem);

            NativeItem armorItem = new NativeItem("Equip Vest & Ammo", "Full armor + pistol/rifle mags.");
            armorItem.Activated += (s, e) =>
            {
                Ped p = Game.Player.Character;
                LoadAnim("pickup_object", 250);
                Function.Call(Hash.TASK_PLAY_ANIM, p.Handle, "pickup_object", "pickup_low", 8.0f, -8.0f, 1000, 48, 0f, false, false, false);
                p.Armor = 100; p.Weapons.Give(WeaponHash.CombatPistol, 180, false, true); p.Weapons.Give(WeaponHash.CarbineRifle, 240, false, true); p.Weapons.Give(WeaponHash.StunGun, 1, false, true);
                PoliceData.Notify("~g~[Armory]~w~ Vest & Ammo equipped.");
            };
            ArmoryMenu.Add(armorItem);

            NativeItem arItem = new NativeItem("Equip AR-15 Rifle", "Pull carbine from rack.");
            arItem.Activated += (s, e) => { Game.Player.Character.Weapons.Give(WeaponHash.CarbineRifle, 240, true, true); PoliceData.Notify("~b~AR-15~w~ equipped."); };
            ArmoryMenu.Add(arItem);

            NativeItem sgItem = new NativeItem("Equip Pump Shotgun", "Pull 12-gauge shotgun.");
            sgItem.Activated += (s, e) => { Game.Player.Character.Weapons.Give(WeaponHash.PumpShotgun, 48, true, true); PoliceData.Notify("~b~Shotgun~w~ equipped."); };
            ArmoryMenu.Add(sgItem);

            NativeItem extItem = new NativeItem("Fire Extinguisher", "For burning vehicles.");
            extItem.Activated += (s, e) => { Game.Player.Character.Weapons.Give(WeaponHash.FireExtinguisher, 2000, true, true); PoliceData.Notify("~y~Extinguisher~w~ equipped."); };
            ArmoryMenu.Add(extItem);

            GarageMenu = new NativeMenu("Motor Pool", "Spawn in Parking Bay");
            pool.Add(GarageMenu); GarageMenu.Parent = menu;

            NativeItem repairItem = new NativeItem("Repair & Wash Cruiser", "Fixes damage & cleans car.");
            repairItem.Activated += (s, e) => RepairAndWashCruiser();
            GarageMenu.Add(repairItem);

            string[] models = { "polnscout", "polnscout3", "bcsoalamo", "bcsostanier" };
            string[] labels = { "LSPD Utility (polnscout)", "LSPD Slicktop (polnscout3)", "BCSO Alamo (bcsoalamo)", "BCSO Stanier (bcsostanier)" };
            for (int i = 0; i < models.Length; i++)
            {
                string mod = models[i]; string lbl = labels[i];
                NativeItem carBtn = new NativeItem(lbl, "Spawns neatly in the parking bay.");
                carBtn.Activated += (s, e) => { GarageMenu.Visible = false; SpawnPatrolVehicle(mod, lbl, false); };
                GarageMenu.Add(carBtn);
            }

            BookingMenu = new NativeMenu("Cell Booking", "Select Offenses & Jail");
            pool.Add(BookingMenu); BookingMenu.Parent = menu;

            NativeItem openArmory = new NativeItem("Open Armory", "Weapons, vest & Red Medic Bag.");
            openArmory.Activated += (s, e) => { menu.Visible = false; ArmoryMenu.Visible = true; };
            menu.Add(openArmory);

            NativeItem openGarage = new NativeItem("Open Motor Pool", "Spawn cars in bay or repair.");
            openGarage.Activated += (s, e) => { menu.Visible = false; GarageMenu.Visible = true; };
            menu.Add(openGarage);

            NativeItem openCell = new NativeItem("Open Cell Booking", "Choose offenses & jail suspect.");
            openCell.Activated += (s, e) => { menu.Visible = false; RefreshBookingMenu(); BookingMenu.Visible = true; };
            menu.Add(openCell);

            return menu;
        }
    }
}
