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
        public int TopDraw, TopTex;     // Built-in cop: Comp 3 (Shirt/Sleeves)
        public int LegsDraw, LegsTex;   // Built-in cop: Comp 4 (Pants)
        public int AccDraw, AccTex;     // Built-in cop: Comp 8 (Mic/Nightstick/Belt)
        public int ArmorDraw, ArmorTex; // Built-in cop: Comp 9 (Vest/Armor)
        public int DecalDraw, DecalTex; // Built-in cop: Comp 10 (Rank/Name Tag)
        public int HatDraw, HatTex;     // Prop 0 (Cap / Campaign Hat)
        public int GlassesDraw, GlassesTex; // Prop 1 (Sunglasses / Shades on Head)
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
            Name = "LSPD Male (Total Cop Overhaul)",
            Model = PedHash.Cop01SMY,
            IsFreemode = false,
            TopDraw = 0, TopTex = 0,
            LegsDraw = 0, LegsTex = 0,
            AccDraw = 0, AccTex = 0,
            ArmorDraw = 0, ArmorTex = 0,
            DecalDraw = 0, DecalTex = 0,
            HatDraw = -1, HatTex = 0,
            GlassesDraw = -1, GlassesTex = 0
        };

        public static FleetPreset CurrentFleet = new FleetPreset
        {
            Name = "Police Cruiser Utility (polnscout)",
            VehicleModel = "polnscout",
            AllExtrasOn = true
        };

        public static readonly string[] LspdPatrolPool = { "polnscout", "polnscout3" };
        public static readonly string[] BcsoPatrolPool = { "bcsoalamo", "bcsostanier" };
        public static readonly List<string> ValidAddOnCars = new List<string>
        {
            "polnscout", "polnscout3", "bcsoalamo", "bcsostanier"
        };

        public static bool UseAddOnsForAi = true;
        private static int _lastRandomIdx = -1;

        public static readonly List<OutfitPreset> OutfitPresets = new List<OutfitPreset>
        {
            new OutfitPreset { Name = "LSPD Male (Total Cop Overhaul)", Model = PedHash.Cop01SMY, IsFreemode = false, HatDraw = -1, GlassesDraw = -1 },
            new OutfitPreset { Name = "LSPD Female (Total Cop Overhaul)", Model = PedHash.Cop01SFY, IsFreemode = false, HatDraw = -1, GlassesDraw = -1 },
            new OutfitPreset { Name = "BCSO Sheriff Deputy", Model = PedHash.Sheriff01SMY, IsFreemode = false, HatDraw = -1, GlassesDraw = -1 },
            new OutfitPreset { Name = "SAHP Highway Trooper", Model = PedHash.Hwaycop01SMY, IsFreemode = false, HatDraw = -1, GlassesDraw = -1 },
            new OutfitPreset { Name = "SWAT Tactical Operator", Model = PedHash.Swat01SMY, IsFreemode = false, HatDraw = -1, GlassesDraw = -1 },
            new OutfitPreset
            {
                Name = "Freemode Tactical (M)", Model = PedHash.FreemodeMale01, IsFreemode = true,
                TopDraw = 55, LegsDraw = 35, ArmorDraw = 16, DecalDraw = 8, HatDraw = 46, GlassesDraw = 5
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
            if (p == null || !p.Exists() || o == null) return;

            if (o.IsFreemode)
            {
                SafeSetComp(p, 11, o.TopDraw, o.TopTex);
                SafeSetComp(p, 4, o.LegsDraw, o.LegsTex);
                SafeSetComp(p, 9, o.ArmorDraw, o.ArmorTex);
                SafeSetComp(p, 10, o.DecalDraw, o.DecalTex);
            }
            else
            {
                // Built-in cop ped / Total Cop Overhaul component slots
                SafeSetComp(p, 3, o.TopDraw, o.TopTex);     // Shirt / Sleeves
                SafeSetComp(p, 4, o.LegsDraw, o.LegsTex);   // Pants
                SafeSetComp(p, 8, o.AccDraw, o.AccTex);     // Mic / Belt / Nightstick / Vest
                SafeSetComp(p, 9, o.ArmorDraw, o.ArmorTex); // Vest / Armor
                SafeSetComp(p, 10, o.DecalDraw, o.DecalTex);// Rank / Patches / Name Tag
            }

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
            int maxTex = Function.Call<int>(Hash.GET_NUMBER_OF_PED_PROP_TEXTURE_VARIATIONS, p.Handle, propId, d);
            int t = maxTex > 0 ? (((tex % maxTex) + maxTex) % maxTex) : 0;
            Function.Call(Hash.SET_PED_PROP_INDEX, p.Handle, propId, d, t, true);
        }

        public static Ped SpawnStyledOfficer(Vector3 pos, float heading)
        {
            return SpawnOfficerByModel(CurrentOutfit.Model, pos, heading, WeaponHash.Unarmed);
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
                if (hash == CurrentOutfit.Model) ApplyComponentsToPed(p, CurrentOutfit);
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
                TopDraw = s.TopDraw, TopTex = s.TopTex,
                LegsDraw = s.LegsDraw, LegsTex = s.LegsTex,
                ArmorDraw = s.ArmorDraw, ArmorTex = s.ArmorTex,
                AccDraw = s.AccDraw, AccTex = s.AccTex,
                DecalDraw = s.DecalDraw, DecalTex = s.DecalTex,
                HatDraw = s.HatDraw, HatTex = s.HatTex,
                GlassesDraw = s.GlassesDraw, GlassesTex = s.GlassesTex
            };
        }

        public static NativeMenu BuildMenu(ObjectPool pool)
        {
            NativeMenu menu = new NativeMenu("Wardrobe & Fleet", "Cop Gear & 4 Add-On Cars");
            pool.Add(menu);

            string[] outfitNames = new string[OutfitPresets.Count];
            for (int i = 0; i < OutfitPresets.Count; i++) outfitNames[i] = OutfitPresets[i].Name;
            NativeListItem<string> presetItem = new NativeListItem<string>("Officer Model", "LSPD, Female LSPD, Sheriff, SAHP, SWAT.", outfitNames);
            presetItem.Activated += (s, e) => ApplyPresetToPlayer(OutfitPresets[presetItem.SelectedIndex]);
            menu.Add(presetItem);

            // Total Cop Overhaul component cyclers (works on both built-in cops & freemode!)
            AddCopGearCycler(menu, "Shirt / Sleeves", () => CurrentOutfit.TopDraw, v => CurrentOutfit.TopDraw = v, () => CurrentOutfit.TopTex, v => CurrentOutfit.TopTex = v);
            AddCopGearCycler(menu, "Vest / Gear / Mic", () => CurrentOutfit.AccDraw, v => CurrentOutfit.AccDraw = v, () => CurrentOutfit.AccTex, v => CurrentOutfit.AccTex = v);
            AddCopGearCycler(menu, "Body Armor / Task", () => CurrentOutfit.ArmorDraw, v => CurrentOutfit.ArmorDraw = v, () => CurrentOutfit.ArmorTex, v => CurrentOutfit.ArmorTex = v);
            AddCopGearCycler(menu, "Rank / Patches / Tag", () => CurrentOutfit.DecalDraw, v => CurrentOutfit.DecalDraw = v, () => CurrentOutfit.DecalTex, v => CurrentOutfit.DecalTex = v);
            AddCopGearCycler(menu, "Trousers / Pants", () => CurrentOutfit.LegsDraw, v => CurrentOutfit.LegsDraw = v, () => CurrentOutfit.LegsTex, v => CurrentOutfit.LegsTex = v);

            NativeListItem<string> hatItem = new NativeListItem<string>("Police Hat / Cap", "Toggle cap or campaign hat.",
                new string[] { "Next Hat (+)", "Next Texture", "Remove Hat" });
            hatItem.Activated += (s, e) =>
            {
                if (hatItem.SelectedIndex == 0) CurrentOutfit.HatDraw++;
                else if (hatItem.SelectedIndex == 1) CurrentOutfit.HatTex++;
                else CurrentOutfit.HatDraw = -1;
                ApplyComponentsToPed(Game.Player.Character, CurrentOutfit);
            };
            menu.Add(hatItem);

            NativeListItem<string> glassItem = new NativeListItem<string>("Sunglasses / Shades", "Wear or put shades on head.",
                new string[] { "Next Shades (+)", "Next Texture", "Remove Shades" });
            glassItem.Activated += (s, e) =>
            {
                if (glassItem.SelectedIndex == 0) CurrentOutfit.GlassesDraw++;
                else if (glassItem.SelectedIndex == 1) CurrentOutfit.GlassesTex++;
                else CurrentOutfit.GlassesDraw = -1;
                ApplyComponentsToPed(Game.Player.Character, CurrentOutfit);
            };
            menu.Add(glassItem);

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

            return menu;
        }

        private static void AddCopGearCycler(NativeMenu menu, string label,
            Func<int> getDraw, Action<int> setDraw, Func<int> getTex, Action<int> setTex)
        {
            NativeListItem<string> item = new NativeListItem<string>(label, "Cycle Total Cop Overhaul variations.",
                new string[] { "Next Style (+)", "Prev Style (-)", "Next Color/Patch" });
            item.Activated += (s, e) =>
            {
                if (item.SelectedIndex == 0) setDraw(getDraw() + 1);
                else if (item.SelectedIndex == 1) setDraw(Math.Max(0, getDraw() - 1));
                else setTex(getTex() + 1);
                ApplyComponentsToPed(Game.Player.Character, CurrentOutfit);
            };
            menu.Add(item);
        }
    }
}
