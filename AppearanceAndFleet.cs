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
        public int UnderDraw, UnderTex; // Belt / undershirt
        public int LegsDraw, LegsTex;
        public int ShoesDraw, ShoesTex;
        public int ArmorDraw, ArmorTex; // Ballistic vest / plate carrier
        public int AccDraw, AccTex;     // Duty belt / chain / badge
        public int DecalDraw, DecalTex;
        public int HatDraw, HatTex;     // -1 = none
        public int GlassesDraw, GlassesTex;
    }

    public class FleetPreset
    {
        public string Name;
        public string VehicleModel;
        public int PrimaryColor;
        public int SecondaryColor;
        public int Livery;
        public int WindowTint;
        public bool AllExtrasOn;
    }

    public static class AppearanceAndFleet
    {
        // Current selected style — automatically applied to Player, Partner & Backup!
        public static OutfitPreset CurrentOutfit = new OutfitPreset
        {
            Name = "LSPD Tactical (Freemode)",
            Model = PedHash.FreemodeMale01,
            IsFreemode = true,
            TopDraw = 55, TopTex = 0,
            UnderDraw = 58, UnderTex = 0,
            LegsDraw = 35, LegsTex = 0,
            ShoesDraw = 25, ShoesTex = 0,
            ArmorDraw = 16, ArmorTex = 0, // Plate carrier / tactical vest
            AccDraw = 0, AccTex = 0,
            DecalDraw = 8, DecalTex = 0,
            HatDraw = -1, HatTex = 0,
            GlassesDraw = -1, GlassesTex = 0
        };

        public static FleetPreset CurrentFleet = new FleetPreset
        {
            Name = "LSPD Interceptor (Black/White)",
            VehicleModel = "police3",
            PrimaryColor = 0,    // Black
            SecondaryColor = 111, // Ice White
            Livery = 0,
            WindowTint = 2,
            AllExtrasOn = true
        };

        public static readonly List<OutfitPreset> OutfitPresets = new List<OutfitPreset>
        {
            new OutfitPreset
            {
                Name = "LSPD Tactical Vest (M)", Model = PedHash.FreemodeMale01, IsFreemode = true,
                TopDraw = 55, TopTex = 0, UnderDraw = 58, UnderTex = 0, LegsDraw = 35, LegsTex = 0,
                ShoesDraw = 25, ShoesTex = 0, ArmorDraw = 16, ArmorTex = 0, AccDraw = 0, AccTex = 0,
                DecalDraw = 8, DecalTex = 0, HatDraw = 46, HatTex = 0, GlassesDraw = 5, GlassesTex = 0
            },
            new OutfitPreset
            {
                Name = "BCSO Sheriff Vest (M)", Model = PedHash.FreemodeMale01, IsFreemode = true,
                TopDraw = 55, TopTex = 1, UnderDraw = 58, UnderTex = 0, LegsDraw = 35, LegsTex = 0,
                ShoesDraw = 25, ShoesTex = 0, ArmorDraw = 12, ArmorTex = 3, AccDraw = 0, AccTex = 0,
                DecalDraw = 8, DecalTex = 0, HatDraw = 13, HatTex = 0, GlassesDraw = -1, GlassesTex = 0
            },
            new OutfitPreset
            {
                Name = "SWAT Heavy Armor (M)", Model = PedHash.FreemodeMale01, IsFreemode = true,
                TopDraw = 53, TopTex = 0, UnderDraw = 15, UnderTex = 0, LegsDraw = 31, LegsTex = 0,
                ShoesDraw = 25, ShoesTex = 0, ArmorDraw = 15, ArmorTex = 2, AccDraw = 0, AccTex = 0,
                DecalDraw = 0, DecalTex = 0, HatDraw = 39, HatTex = 0, GlassesDraw = 9, GlassesTex = 0
            },
            new OutfitPreset
            {
                Name = "Plainclothes Detective (M)", Model = PedHash.FreemodeMale01, IsFreemode = true,
                TopDraw = 4, TopTex = 0, UnderDraw = 31, UnderTex = 0, LegsDraw = 24, LegsTex = 0,
                ShoesDraw = 10, ShoesTex = 0, ArmorDraw = 16, ArmorTex = 0, AccDraw = 0, AccTex = 0,
                DecalDraw = 0, DecalTex = 0, HatDraw = -1, HatTex = 0, GlassesDraw = 5, GlassesTex = 0
            },
            new OutfitPreset
            {
                Name = "LSPD Patrol (Female)", Model = PedHash.FreemodeFemale01, IsFreemode = true,
                TopDraw = 48, TopTex = 0, UnderDraw = 35, UnderTex = 0, LegsDraw = 34, LegsTex = 0,
                ShoesDraw = 25, ShoesTex = 0, ArmorDraw = 18, ArmorTex = 0, AccDraw = 0, AccTex = 0,
                DecalDraw = 7, DecalTex = 0, HatDraw = 45, HatTex = 0, GlassesDraw = -1, GlassesTex = 0
            },
            new OutfitPreset
            {
                Name = "Built-in BCSO Deputy", Model = PedHash.Sheriff01SMY, IsFreemode = false, HatDraw = -1, GlassesDraw = -1
            },
            new OutfitPreset
            {
                Name = "Built-in LSPD Officer", Model = PedHash.Cop01SMY, IsFreemode = false, HatDraw = -1, GlassesDraw = -1
            },
            new OutfitPreset
            {
                Name = "Built-in SAHP Trooper", Model = PedHash.Hwaycop01SMY, IsFreemode = false, HatDraw = -1, GlassesDraw = -1
            },
            new OutfitPreset
            {
                Name = "Built-in SWAT Operator", Model = PedHash.Swat01SMY, IsFreemode = false, HatDraw = -1, GlassesDraw = -1
            }
        };

        public static readonly List<FleetPreset> FleetPresets = new List<FleetPreset>
        {
            new FleetPreset { Name = "LSPD Interceptor (Blk/Wht)", VehicleModel = "police3", PrimaryColor = 0, SecondaryColor = 111, Livery = 0, WindowTint = 2, AllExtrasOn = true },
            new FleetPreset { Name = "LSPD Cruiser (Blk/Wht)", VehicleModel = "police", PrimaryColor = 0, SecondaryColor = 111, Livery = 0, WindowTint = 2, AllExtrasOn = true },
            new FleetPreset { Name = "LSPD Buffalo (Blk/Wht)", VehicleModel = "police2", PrimaryColor = 0, SecondaryColor = 111, Livery = 0, WindowTint = 2, AllExtrasOn = true },
            new FleetPreset { Name = "Sheriff SUV (Tahoe)", VehicleModel = "sheriff2", PrimaryColor = 111, SecondaryColor = 0, Livery = 0, WindowTint = 2, AllExtrasOn = true },
            new FleetPreset { Name = "Sheriff Cruiser (Tan/Wht)", VehicleModel = "sheriff", PrimaryColor = 111, SecondaryColor = 104, Livery = 0, WindowTint = 2, AllExtrasOn = true },
            new FleetPreset { Name = "Unmarked Stealth (Matte Blk)", VehicleModel = "police4", PrimaryColor = 12, SecondaryColor = 12, Livery = 0, WindowTint = 1, AllExtrasOn = true },
            new FleetPreset { Name = "FIB Buffalo (Midnight)", VehicleModel = "fbi", PrimaryColor = 141, SecondaryColor = 141, Livery = 0, WindowTint = 1, AllExtrasOn = true },
            new FleetPreset { Name = "FIB Granger SUV (Black)", VehicleModel = "fbi2", PrimaryColor = 0, SecondaryColor = 0, Livery = 0, WindowTint = 1, AllExtrasOn = true },
            new FleetPreset { Name = "Park Ranger SUV", VehicleModel = "pranger", PrimaryColor = 111, SecondaryColor = 53, Livery = 0, WindowTint = 2, AllExtrasOn = true },
            new FleetPreset { Name = "Police Motorbike", VehicleModel = "policeb", PrimaryColor = 111, SecondaryColor = 0, Livery = 0, WindowTint = 0, AllExtrasOn = true }
        };

        private static readonly int[] ColorChoices = { 0, 12, 111, 141, 64, 53, 104, 15, 27 }; // Black, MatteBlk, White, MidBlue, Blue, Green, Tan, Gray, Red
        private static readonly string[] ColorNames = { "Black", "Matte Black", "White", "Midnight Blue", "Police Blue", "Ranger Green", "Sheriff Tan", "Graphite", "Red" };
        private static int _primaryIdx = 0;
        private static int _secondaryIdx = 2;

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

            PoliceData.Notify("~b~[Wardrobe]~w~ Equipped: " + preset.Name + " (Synced to Partner & Backup!)");
        }

        public static void ApplyComponentsToPed(Ped p, OutfitPreset o)
        {
            if (p == null || !p.Exists() || o == null) return;
            if (!o.IsFreemode) return;

            SafeSetComp(p, 11, o.TopDraw, o.TopTex);      // Tops / Shirts / Jackets
            SafeSetComp(p, 8, o.UnderDraw, o.UnderTex);   // Undershirt / Inner Belt
            SafeSetComp(p, 4, o.LegsDraw, o.LegsTex);     // Pants
            SafeSetComp(p, 6, o.ShoesDraw, o.ShoesTex);   // Boots / Shoes
            SafeSetComp(p, 9, o.ArmorDraw, o.ArmorTex);   // Ballistic Vest / Plate Carrier
            SafeSetComp(p, 7, o.AccDraw, o.AccTex);       // Duty Belt / Accessories / Holsters
            SafeSetComp(p, 10, o.DecalDraw, o.DecalTex);  // Badges / Decals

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
            Model m = new Model(CurrentOutfit.Model);
            m.Request(600);
            if (!m.IsValid) m = new Model(PedHash.Sheriff01SMY);

            Ped p = World.CreatePed(m, pos, heading);
            if (p != null && p.Exists())
            {
                Function.Call(Hash.SET_PED_DEFAULT_COMPONENT_VARIATION, p.Handle);
                ApplyComponentsToPed(p, CurrentOutfit);
                PoliceData.SetAsCop(p);
                p.Armor = 100;
                p.Weapons.Give(WeaponHash.CombatPistol, 120, false, true);
                p.Weapons.Give(WeaponHash.StunGun, 1, true, true);
            }
            return p;
        }

        public static void ApplyFleetStyleToVehicle(Vehicle v)
        {
            if (v == null || !v.Exists() || CurrentFleet == null) return;
            Function.Call(Hash.SET_VEHICLE_COLOURS, v.Handle, CurrentFleet.PrimaryColor, CurrentFleet.SecondaryColor);
            Function.Call(Hash.SET_VEHICLE_WINDOW_TINT, v.Handle, CurrentFleet.WindowTint);

            int livCount = Function.Call<int>(Hash.GET_VEHICLE_LIVERY_COUNT, v.Handle);
            if (livCount > 0)
            {
                Function.Call(Hash.SET_VEHICLE_LIVERY, v.Handle, ((CurrentFleet.Livery % livCount) + livCount) % livCount);
            }

            for (int extra = 1; extra <= 12; extra++)
            {
                if (Function.Call<bool>(Hash.DOES_EXTRA_EXIST, v.Handle, extra))
                {
                    Function.Call(Hash.SET_VEHICLE_EXTRA, v.Handle, extra, !CurrentFleet.AllExtrasOn);
                }
            }
        }

        public static Vehicle SpawnStyledCruiser(Vector3 pos, float heading)
        {
            Model vm = new Model(CurrentFleet.VehicleModel);
            vm.Request(800);
            if (!vm.IsValid || !vm.IsInCdImage)
            {
                vm = new Model(VehicleHash.Police3);
                vm.Request(800);
            }
            Vehicle v = World.CreateVehicle(vm, pos, heading);
            if (v != null && v.Exists())
            {
                ApplyFleetStyleToVehicle(v);
            }
            return v;
        }

        private static OutfitPreset CopyPreset(OutfitPreset s)
        {
            return new OutfitPreset
            {
                Name = s.Name, Model = s.Model, IsFreemode = s.IsFreemode,
                TopDraw = s.TopDraw, TopTex = s.TopTex,
                UnderDraw = s.UnderDraw, UnderTex = s.UnderTex,
                LegsDraw = s.LegsDraw, LegsTex = s.LegsTex,
                ShoesDraw = s.ShoesDraw, ShoesTex = s.ShoesTex,
                ArmorDraw = s.ArmorDraw, ArmorTex = s.ArmorTex,
                AccDraw = s.AccDraw, AccTex = s.AccTex,
                DecalDraw = s.DecalDraw, DecalTex = s.DecalTex,
                HatDraw = s.HatDraw, HatTex = s.HatTex,
                GlassesDraw = s.GlassesDraw, GlassesTex = s.GlassesTex
            };
        }

        public static NativeMenu BuildMenu(ObjectPool pool)
        {
            NativeMenu menu = new NativeMenu("Wardrobe & Fleet", "Custom EUP & Patrol Cars");
            pool.Add(menu);

            // 1. Uniform Preset Picker
            string[] outfitNames = new string[OutfitPresets.Count];
            for (int i = 0; i < OutfitPresets.Count; i++) outfitNames[i] = OutfitPresets[i].Name;
            NativeListItem<string> presetItem = new NativeListItem<string>("Uniform Preset", "Applies to YOU, Partner & Backup!", outfitNames);
            presetItem.Activated += (s, e) => ApplyPresetToPlayer(OutfitPresets[presetItem.SelectedIndex]);
            menu.Add(presetItem);

            // 2. Fine-Tune Individual Layers (EUP-Lite)
            AddLayerCycler(menu, "Top / Uniform Shirt", 11, () => CurrentOutfit.TopDraw, v => CurrentOutfit.TopDraw = v, () => CurrentOutfit.TopTex, v => CurrentOutfit.TopTex = v);
            AddLayerCycler(menu, "Vest / Plate Carrier", 9, () => CurrentOutfit.ArmorDraw, v => CurrentOutfit.ArmorDraw = v, () => CurrentOutfit.ArmorTex, v => CurrentOutfit.ArmorTex = v);
            AddLayerCycler(menu, "Duty Belt / Accessories", 7, () => CurrentOutfit.AccDraw, v => CurrentOutfit.AccDraw = v, () => CurrentOutfit.AccTex, v => CurrentOutfit.AccTex = v);
            AddLayerCycler(menu, "Undershirt / Inner Belt", 8, () => CurrentOutfit.UnderDraw, v => CurrentOutfit.UnderDraw = v, () => CurrentOutfit.UnderTex, v => CurrentOutfit.UnderTex = v);
            AddLayerCycler(menu, "Pants / Cargo Trousers", 4, () => CurrentOutfit.LegsDraw, v => CurrentOutfit.LegsDraw = v, () => CurrentOutfit.LegsTex, v => CurrentOutfit.LegsTex = v);
            AddLayerCycler(menu, "Decals / Badges", 10, () => CurrentOutfit.DecalDraw, v => CurrentOutfit.DecalDraw = v, () => CurrentOutfit.DecalTex, v => CurrentOutfit.DecalTex = v);

            NativeItem cycleHat = new NativeItem("Cycle Hat / Helmet", "Cycles prop 0 (headgear).");
            cycleHat.Activated += (s, e) =>
            {
                if (!CurrentOutfit.IsFreemode) { PoliceData.Notify("~y~Pick a Freemode preset first."); return; }
                CurrentOutfit.HatDraw = (CurrentOutfit.HatDraw + 1) % 60;
                ApplyComponentsToPed(Game.Player.Character, CurrentOutfit);
            };
            menu.Add(cycleHat);

            NativeItem clearHat = new NativeItem("Remove Hat / Glasses", "Clear headgear & eyewear.");
            clearHat.Activated += (s, e) =>
            {
                CurrentOutfit.HatDraw = -1;
                CurrentOutfit.GlassesDraw = -1;
                ApplyComponentsToPed(Game.Player.Character, CurrentOutfit);
            };
            menu.Add(clearHat);

            // 3. Custom Patrol Car Fleet Picker
            string[] fleetNames = new string[FleetPresets.Count];
            for (int i = 0; i < FleetPresets.Count; i++) fleetNames[i] = FleetPresets[i].Name;
            NativeListItem<string> fleetItem = new NativeListItem<string>("Patrol Car Fleet", "Sets style for YOU & Backup units!", fleetNames);
            fleetItem.Activated += (s, e) =>
            {
                FleetPreset fp = FleetPresets[fleetItem.SelectedIndex];
                CurrentFleet = new FleetPreset
                {
                    Name = fp.Name, VehicleModel = fp.VehicleModel, PrimaryColor = fp.PrimaryColor,
                    SecondaryColor = fp.SecondaryColor, Livery = fp.Livery, WindowTint = fp.WindowTint, AllExtrasOn = fp.AllExtrasOn
                };
                DutyAndTrunk.SpawnPatrolVehicle(fp.VehicleModel, fp.Name);
                if (DutyAndTrunk.CurrentPatrolVehicle != null && DutyAndTrunk.CurrentPatrolVehicle.Exists())
                    ApplyFleetStyleToVehicle(DutyAndTrunk.CurrentPatrolVehicle);
                PoliceData.Notify("~b~[Fleet]~w~ Active Cruiser & Backup: " + fp.Name);
            };
            menu.Add(fleetItem);

            NativeListItem<string> priColor = new NativeListItem<string>("Car Primary Color", "Cycle cruiser body color.", ColorNames);
            priColor.Activated += (s, e) =>
            {
                _primaryIdx = priColor.SelectedIndex;
                CurrentFleet.PrimaryColor = ColorChoices[_primaryIdx];
                Vehicle pv = DutyAndTrunk.GetPlayerPatrolVehicle();
                if (pv != null) ApplyFleetStyleToVehicle(pv);
            };
            menu.Add(priColor);

            NativeListItem<string> secColor = new NativeListItem<string>("Car Secondary Color", "Cycle doors/roof/trim color.", ColorNames);
            secColor.Activated += (s, e) =>
            {
                _secondaryIdx = secColor.SelectedIndex;
                CurrentFleet.SecondaryColor = ColorChoices[_secondaryIdx];
                Vehicle pv = DutyAndTrunk.GetPlayerPatrolVehicle();
                if (pv != null) ApplyFleetStyleToVehicle(pv);
            };
            menu.Add(secColor);

            NativeItem nextLivery = new NativeItem("Cycle Car Livery", "Switches decal/livery on patrol car.");
            nextLivery.Activated += (s, e) =>
            {
                CurrentFleet.Livery++;
                Vehicle pv = DutyAndTrunk.GetPlayerPatrolVehicle();
                if (pv != null) ApplyFleetStyleToVehicle(pv);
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

            NativeItem syncPartner = new NativeItem("Sync Style to Partner Now", "Copies your current vest/belt/hat to Deputy Van.");
            syncPartner.Activated += (s, e) =>
            {
                if (PartnerAndBackup.PartnerPed != null && PartnerAndBackup.PartnerPed.Exists())
                {
                    ApplyComponentsToPed(PartnerAndBackup.PartnerPed, CurrentOutfit);
                    PoliceData.Notify("~g~Synced custom uniform to Deputy Van!");
                }
            };
            menu.Add(syncPartner);

            return menu;
        }

        private static void AddLayerCycler(NativeMenu menu, string label, int compId,
            Func<int> getDraw, Action<int> setDraw, Func<int> getTex, Action<int> setTex)
        {
            NativeListItem<string> item = new NativeListItem<string>(label, "Select to cycle model or color.",
                new string[] { "Next Model (+)", "Prev Model (-)", "Next Color/Tex" });
            item.Activated += (s, e) =>
            {
                if (!CurrentOutfit.IsFreemode)
                {
                    PoliceData.Notify("~y~Switch to a Freemode Uniform Preset first to customize layers.");
                    return;
                }
                if (item.SelectedIndex == 0) setDraw(getDraw() + 1);
                else if (item.SelectedIndex == 1) setDraw(Math.Max(0, getDraw() - 1));
                else setTex(getTex() + 1);

                ApplyComponentsToPed(Game.Player.Character, CurrentOutfit);
                PoliceData.Notify(string.Format("~b~{0}:~w~ #{1} (Tex {2})", label, getDraw(), getTex()));
            };
            menu.Add(item);
        }
    }
}
