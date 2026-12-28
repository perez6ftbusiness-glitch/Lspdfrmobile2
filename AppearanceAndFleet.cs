using System;
using System.Collections.Generic;
using GTA;
using GTA.Math;
using GTA.Native;
using LemonUI;
using LemonUI.Menus;

namespace BlueLineLSPDFR
{
    public class OutfitPreset
    {
        public string Name;
        public PedHash Model;
        public bool IsFreemode;
        public int TopDraw, TopTex;
        public int UnderDraw, UnderTex;
        public int LegsDraw, LegsTex;
        public int ShoesDraw, ShoesTex;
        public int ArmorDraw, ArmorTex;
        public int AccDraw, AccTex;
        public int DecalDraw, DecalTex;
        public int HatDraw, HatTex;
        public int GlassesDraw, GlassesTex;
    }

    public class FleetPreset
    {
        public string Name;
        public string VehicleModel;
        public bool AllExtrasOn;
    }

    public static class AppearanceAndFleet
    {
        public static OutfitPreset CurrentOutfit = new OutfitPreset
        {
            Name = "Built-in LSPD Officer",
            Model = PedHash.Cop01SMY,
            IsFreemode = false,
            HatDraw = -1,
            GlassesDraw = -1
        };

        public static FleetPreset CurrentFleet = new FleetPreset
        {
            Name = "Police Cruiser Utility (polnscout)",
            VehicleModel = "polnscout",
            AllExtrasOn = true
        };

        // ONLY your 4 circled add-on patrol cars!
        public static readonly string[] LspdPatrolPool = { "polnscout", "polnscout3" };
        public static readonly string[] BcsoPatrolPool = { "bcsoalamo", "bcsostanier" };
        public static readonly List<string> ValidAddOnCars = new List<string>
        {
            "polnscout",
            "polnscout3",
            "bcsoalamo",
            "bcsostanier"
        };

        public static bool UseAddOnsForAi = true;
        private static int _lastRandomIdx = -1;

        public static readonly List<OutfitPreset> OutfitPresets = new List<OutfitPreset>
        {
            new OutfitPreset { Name = "Built-in LSPD Officer", Model = PedHash.Cop01SMY, IsFreemode = false, HatDraw = -1, GlassesDraw = -1 },
            new OutfitPreset { Name = "Built-in BCSO Deputy", Model = PedHash.Sheriff01SMY, IsFreemode = false, HatDraw = -1, GlassesDraw = -1 },
            new OutfitPreset { Name = "Built-in SAHP Trooper", Model = PedHash.Hwaycop01SMY, IsFreemode = false, HatDraw = -1, GlassesDraw = -1 },
            new OutfitPreset { Name = "Built-in SWAT Operator", Model = PedHash.Swat01SMY, IsFreemode = false, HatDraw = -1, GlassesDraw = -1 },
            new OutfitPreset
            {
                Name = "Freemode Tactical (M)", Model = PedHash.FreemodeMale01, IsFreemode = true,
                TopDraw = 55, TopTex = 0, UnderDraw = 58, UnderTex = 0, LegsDraw = 35, LegsTex = 0,
                ShoesDraw = 25, ShoesTex = 0, ArmorDraw = 16, ArmorTex = 0, AccDraw = 0, AccTex = 0,
                DecalDraw = 8, DecalTex = 0, HatDraw = 46, HatTex = 0, GlassesDraw = 5, GlassesTex = 0
            },
            new OutfitPreset
            {
                Name = "Freemode Female (F)", Model = PedHash.FreemodeFemale01, IsFreemode = true,
                TopDraw = 48, TopTex = 0, UnderDraw = 35, UnderTex = 0, LegsDraw = 34, LegsTex = 0,
                ShoesDraw = 25, ShoesTex = 0, ArmorDraw = 18, ArmorTex = 0, AccDraw = 0, AccTex = 0,
                DecalDraw = 7, DecalTex = 0, HatDraw = 45, HatTex = 0, GlassesDraw = -1, GlassesTex = 0
            }
        };

        public static readonly List<FleetPreset> FleetPresets = new List<FleetPreset>
        {
            new FleetPreset { Name = "Police Cruiser Utility (polnscout)", VehicleModel = "polnscout", AllExtrasOn = true },
            new FleetPreset { Name = "Police Cruiser Utility Slicktop (polnscout3)", VehicleModel = "polnscout3", AllExtrasOn = true },
            new FleetPreset { Name = "BCSO Alamo 2015 (bcsoalamo)", VehicleModel = "bcsoalamo", AllExtrasOn = true },
            new FleetPreset { Name = "BCSO Stanier (bcsostanier)", VehicleModel = "bcsostanier", AllExtrasOn = true }
        };

        public static string GetRandomAiPatrolCar(string fallbackModel)
        {
            if (!UseAddOnsForAi) return fallbackModel;
            string[] pool = ValidAddOnCars.ToArray();
            if (pool.Length == 0) return fallbackModel;
            int idx = PoliceData.Rng.Next(pool.Length);
            if (pool.Length > 1 && idx == _lastRandomIdx) idx = (idx + 1) % pool.Length;
            _lastRandomIdx = idx;
            return pool[idx];
        }

        public static string GetRandomLspdCar()
        {
            return UseAddOnsForAi ? LspdPatrolPool[PoliceData.Rng.Next(LspdPatrolPool.Length)] : "police3";
        }

        public static string GetRandomBcsoCar()
        {
            return UseAddOnsForAi ? BcsoPatrolPool[PoliceData.Rng.Next(BcsoPatrolPool.Length)] : "sheriff2";
        }

        public static void ApplyPresetToPlayer(OutfitPreset preset)
        {
            if (preset == null) return;
            CurrentOutfit = CopyPreset(preset);

            Model m = new Model(preset.Model);
            m.Request(900);
            if (!m.IsValid) return;

            Game.Player.ChangeModel(m);
            Ped p = Game.Player.Character;
            Function.Call(Hash.SET_PED_DEFAULT_COMPONENT_VARIATION, p.Handle);
            ApplyComponentsToPed(p, CurrentOutfit);

            p.Armor = 100;
            p.Weapons.Give(WeaponHash.StunGun, 1, false, true);
            p.Weapons.Give(WeaponHash.CombatPistol, 180, true, true);
            p.Weapons.Give(WeaponHash.CarbineRifle, 240, false, true);
            p.Weapons.Give(WeaponHash.Flashlight, 1, false, true);
            p.Weapons.Give(WeaponHash.Nightstick, 1, false, true);
            Function.Call(Hash.SET_POLICE_IGNORE_PLAYER, Game.Player.Handle, true);

            PoliceData.Notify("~b~[Wardrobe]~w~ Equipped: " + preset.Name);
        }

        public static void ApplyComponentsToPed(Ped p, OutfitPreset o)
        {
            if (p == null || !p.Exists() || o == null || !o.IsFreemode) return;
            SafeSetComp(p, 11, o.TopDraw, o.TopTex);
            SafeSetComp(p, 8, o.UnderDraw, o.UnderTex);
            SafeSetComp(p, 4, o.LegsDraw, o.LegsTex);
            SafeSetComp(p, 6, o.ShoesDraw, o.ShoesTex);
            SafeSetComp(p, 9, o.ArmorDraw, o.ArmorTex);
            SafeSetComp(p, 7, o.AccDraw, o.AccTex);
            SafeSetComp(p, 10, o.DecalDraw, o.DecalTex);
            if (o.HatDraw < 0) Function.Call(Hash.CLEAR_PED_PROP, p.Handle, 0);
            else SafeSetProp(p, 0, o.HatDraw, o.HatTex);
            if (o.GlassesDraw < 0) Function.Call(Hash.CLEAR_PED_PROP, p.Handle, 1);
            else SafeSetProp(p, 1, o.GlassesDraw, o.GlassesTex);
        }

        private static void SafeSetComp(Ped p, int compId, int draw, int tex)
        {
            int maxDraw = Function.Call<int>(Hash.GET_NUMBER_OF_PED_DRAWABLE_VARIATIONS, p.Handle, compId);
            if (maxDraw <= 0) return;
            int d = ((draw % maxDraw) + maxDraw) % maxDraw;
            int maxTex = Function.Call<int>(Hash.GET_NUMBER_OF_PED_TEXTURE_VARIATIONS, p.Handle, compId, d);
            int t = maxTex > 0 ? (((tex % maxTex) + maxTex) % maxTex) : 0;
            Function.Call(Hash.SET_PED_COMPONENT_VARIATION, p.Handle, compId, d, t, 0);
        }

        private static void SafeSetProp(Ped p, int propId, int draw, int tex)
        {
            int maxDraw = Function.Call<int>(Hash.GET_NUMBER_OF_PED_PROP_DRAWABLE_VARIATIONS, p.Handle, propId);
            if (maxDraw <= 0) return;
            int d = ((draw % maxDraw) + maxDraw) % maxDraw;
            Function.Call(Hash.SET_PED_PROP_INDEX, p.Handle, propId, d, Math.Max(0, tex), true);
        }

        public static Ped SpawnStyledOfficer(Vector3 pos, float heading)
        {
            return SpawnOfficerByModel(PedHash.Cop01SMY, pos, heading, WeaponHash.Unarmed);
        }

        public static Ped SpawnOfficerByModel(PedHash hash, Vector3 pos, float heading, WeaponHash rifle = WeaponHash.Unarmed)
        {
            Model m = new Model(hash);
            m.Request(600);
            if (!m.IsValid) m = new Model(PedHash.Cop01SMY);

            Ped p = World.CreatePed(m, pos, heading);
            if (p != null && p.Exists())
            {
                Function.Call(Hash.SET_PED_DEFAULT_COMPONENT_VARIATION, p.Handle);
                PoliceData.SetAsCop(p);
                p.Armor = 100;
                p.Weapons.Give(WeaponHash.CombatPistol, 150, false, true);
                p.Weapons.Give(WeaponHash.StunGun, 1, true, true);
                if (rifle != WeaponHash.Unarmed) p.Weapons.Give(rifle, 240, true, true);
            }
            return p;
        }

        public static void ApplyFleetStyleToVehicle(Vehicle v)
        {
            if (v == null || !v.Exists()) return;
            for (int extra = 1; extra <= 12; extra++)
            {
                if (Function.Call<bool>(Hash.DOES_EXTRA_EXIST, v.Handle, extra))
                    Function.Call(Hash.SET_VEHICLE_EXTRA, v.Handle, extra, !CurrentFleet.AllExtrasOn);
            }
        }

        public static Vehicle SpawnStyledCruiser(Vector3 pos, float heading)
        {
            return SpawnVehicleByName(CurrentFleet.VehicleModel, pos, heading);
        }

        public static Vehicle SpawnVehicleByName(string modelName, Vector3 pos, float heading)
        {
            Model vm = new Model(modelName);
            vm.Request(800);
            if (!vm.IsValid || !vm.IsInCdImage)
            {
                vm = new Model(VehicleHash.Police3);
                vm.Request(800);
            }
            Vehicle v = World.CreateVehicle(vm, pos, heading);
            if (v != null && v.Exists()) ApplyFleetStyleToVehicle(v);
            return v;
        }

        private static OutfitPreset CopyPreset(OutfitPreset s)
        {
            return new OutfitPreset
            {
                Name = s.Name, Model = s.Model, IsFreemode = s.IsFreemode,
                TopDraw = s.TopDraw, TopTex = s.TopTex, UnderDraw = s.UnderDraw, UnderTex = s.UnderTex,
                LegsDraw = s.LegsDraw, LegsTex = s.LegsTex, ShoesDraw = s.ShoesDraw, ShoesTex = s.ShoesTex,
                ArmorDraw = s.ArmorDraw, ArmorTex = s.ArmorTex, AccDraw = s.AccDraw, AccTex = s.AccTex,
                DecalDraw = s.DecalDraw, DecalTex = s.DecalTex, HatDraw = s.HatDraw, HatTex = s.HatTex,
                GlassesDraw = s.GlassesDraw, GlassesTex = s.GlassesTex
            };
        }

        public static NativeMenu BuildMenu(ObjectPool pool)
        {
            NativeMenu menu = new NativeMenu("Wardrobe & Fleet", "Your 4 Patrol Cars & Uniforms");
            pool.Add(menu);

            string[] fleetNames = new string[FleetPresets.Count];
            for (int i = 0; i < FleetPresets.Count; i++) fleetNames[i] = FleetPresets[i].Name;
            NativeListItem<string> fleetItem = new NativeListItem<string>("Spawn Patrol Car", "Your 4 selected add-on cars.", fleetNames);
            fleetItem.Activated += (s, e) =>
            {
                FleetPreset fp = FleetPresets[fleetItem.SelectedIndex];
                CurrentFleet = new FleetPreset { Name = fp.Name, VehicleModel = fp.VehicleModel, AllExtrasOn = fp.AllExtrasOn };
                DutyAndTrunk.SpawnPatrolVehicle(fp.VehicleModel, fp.Name);
                if (DutyAndTrunk.CurrentPatrolVehicle != null && DutyAndTrunk.CurrentPatrolVehicle.Exists())
                    ApplyFleetStyleToVehicle(DutyAndTrunk.CurrentPatrolVehicle);
                PoliceData.Notify("~b~[Fleet]~w~ Spawned: " + fp.Name);
            };
            menu.Add(fleetItem);

            NativeCheckboxItem aiAddOns = new NativeCheckboxItem("AI Uses Your 4 Cars Randomly", "polnscout, polnscout3, bcsoalamo, bcsostanier", UseAddOnsForAi);
            aiAddOns.CheckboxChanged += (s, e) => UseAddOnsForAi = aiAddOns.Checked;
            menu.Add(aiAddOns);

            NativeItem nextLivery = new NativeItem("Cycle Car Livery", "Switches decal/livery on patrol car.");
            nextLivery.Activated += (s, e) =>
            {
                Vehicle pv = DutyAndTrunk.GetPlayerPatrolVehicle();
                if (pv == null || !pv.Exists()) return;
                int cnt = Function.Call<int>(Hash.GET_VEHICLE_LIVERY_COUNT, pv.Handle);
                if (cnt > 0)
                {
                    int cur = Function.Call<int>(Hash.GET_VEHICLE_LIVERY, pv.Handle);
                    Function.Call(Hash.SET_VEHICLE_LIVERY, pv.Handle, (cur + 1) % cnt);
                }
            };
            menu.Add(nextLivery);

            NativeCheckboxItem extrasItem = new NativeCheckboxItem("All Lightbar / Pushbar Extras", "Toggle vehicle extras ON/OFF.", CurrentFleet.AllExtrasOn);
            extrasItem.CheckboxChanged += (s, e) =>
            {
                CurrentFleet.AllExtrasOn = extrasItem.Checked;
                Vehicle pv = DutyAndTrunk.GetPlayerPatrolVehicle();
                if (pv != null) ApplyFleetStyleToVehicle(pv);
            };
            menu.Add(extrasItem);

            string[] outfitNames = new string[OutfitPresets.Count];
            for (int i = 0; i < OutfitPresets.Count; i++) outfitNames[i] = OutfitPresets[i].Name;
            NativeListItem<string> presetItem = new NativeListItem<string>("Player Uniform", "Built-in LSPD/BCSO/SAHP/SWAT.", outfitNames);
            presetItem.Activated += (s, e) => ApplyPresetToPlayer(OutfitPresets[presetItem.SelectedIndex]);
            menu.Add(presetItem);

            return menu;
        }
    }
}
