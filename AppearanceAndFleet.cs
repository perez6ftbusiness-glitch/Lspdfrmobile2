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
        public string ModelName = "";
        public PedHash Model;
        public bool IsFreemode;
        public int HeadDraw, HeadTex;
        public int HairDraw, HairTex;
        public int TopDraw, TopTex;
        public int LegsDraw, LegsTex;
        public int AccDraw, AccTex;
        public int ArmorDraw, ArmorTex;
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
            Name = "LSPD Officer (EUP s_m_y_cop_02)",
            ModelName = "s_m_y_cop_02",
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

        public static readonly string[] LspdPatrolPool = { "polnscout", "polnscout3" };
        public static readonly string[] BcsoPatrolPool = { "bcsoalamo", "bcsostanier" };
        public static readonly List<string> ValidAddOnCars = new List<string>
        {
            "polnscout", "polnscout3", "bcsoalamo", "bcsostanier"
        };

        // Exact add-on ped names imported from your euppeds pack
        public static readonly string[] LspdPedPool =
        {
            "s_m_y_cop_02", "s_m_y_copb_01", "s_f_y_copb_01",
            "s_m_y_rhcop_01", "s_f_y_rhcop_01", "s_m_y_dpcop_01", "s_f_y_dpcop_01",
            "s_m_y_aircop_01", "s_f_y_aircop_01", "s_m_y_portcop_01", "s_f_y_portcop_01"
        };

        public static readonly string[] BcsoPedPool =
        {
            "s_m_y_sheriff_02", "s_m_y_deputy_01", "s_m_y_deputy_02", "s_f_y_deputy_01"
        };

        public static readonly string[] SahpPedPool =
        {
            "s_m_y_hwaycop_02", "s_f_y_hwaycop_02"
        };

        public static readonly string[] SwatPedPool =
        {
            "s_m_y_swat_02", "s_f_y_swat_01", "s_f_y_swat_02",
            "s_m_y_hrt_01", "s_m_y_hrt_02", "s_f_y_hrt_01", "s_f_y_hrt_02",
            "s_m_y_seb_01", "s_m_y_seb_02", "s_f_y_seb_02",
            "s_m_y_tru_01", "s_f_y_tru_01"
        };

        public static readonly string[] CoronerPedPool =
        {
            "s_m_m_coroner_01", "s_f_y_coroner_01"
        };

        public static bool UseAddOnsForAi = true;
        public static bool UseEupPedsForAi = true;
        private static int _lastRandomIdx = -1;

        public static readonly List<OutfitPreset> OutfitPresets = new List<OutfitPreset>
        {
            // EUP / PEDS Overhaul add-on uniforms
            new OutfitPreset { Name = "LSPD Officer (s_m_y_cop_02)", ModelName = "s_m_y_cop_02", Model = PedHash.Cop01SMY, HatDraw = -1, GlassesDraw = -1 },
            new OutfitPreset { Name = "LSPD Beat Cop M (s_m_y_copb_01)", ModelName = "s_m_y_copb_01", Model = PedHash.Cop01SMY, HatDraw = -1, GlassesDraw = -1 },
            new OutfitPreset { Name = "LSPD Beat Cop F (s_f_y_copb_01)", ModelName = "s_f_y_copb_01", Model = PedHash.Cop01SFY, HatDraw = -1, GlassesDraw = -1 },
            new OutfitPreset { Name = "Rockford Hills PD M (rhcop)", ModelName = "s_m_y_rhcop_01", Model = PedHash.Cop01SMY, HatDraw = -1, GlassesDraw = -1 },
            new OutfitPreset { Name = "Rockford Hills PD F (rhcop)", ModelName = "s_f_y_rhcop_01", Model = PedHash.Cop01SFY, HatDraw = -1, GlassesDraw = -1 },
            new OutfitPreset { Name = "Del Perro PD M (dpcop)", ModelName = "s_m_y_dpcop_01", Model = PedHash.Cop01SMY, HatDraw = -1, GlassesDraw = -1 },
            new OutfitPreset { Name = "Del Perro PD F (dpcop)", ModelName = "s_f_y_dpcop_01", Model = PedHash.Cop01SFY, HatDraw = -1, GlassesDraw = -1 },
            new OutfitPreset { Name = "LSIA Airport PD M (aircop)", ModelName = "s_m_y_aircop_01", Model = PedHash.Cop01SMY, HatDraw = -1, GlassesDraw = -1 },
            new OutfitPreset { Name = "Port Police M (portcop)", ModelName = "s_m_y_portcop_01", Model = PedHash.Cop01SMY, HatDraw = -1, GlassesDraw = -1 },
            new OutfitPreset { Name = "BCSO Sheriff (sheriff_02)", ModelName = "s_m_y_sheriff_02", Model = PedHash.Sheriff01SMY, HatDraw = -1, GlassesDraw = -1 },
            new OutfitPreset { Name = "BCSO Deputy M (deputy_01)", ModelName = "s_m_y_deputy_01", Model = PedHash.Sheriff01SMY, HatDraw = -1, GlassesDraw = -1 },
            new OutfitPreset { Name = "BCSO Deputy M2 (deputy_02)", ModelName = "s_m_y_deputy_02", Model = PedHash.Sheriff01SMY, HatDraw = -1, GlassesDraw = -1 },
            new OutfitPreset { Name = "BCSO Deputy F (deputy_01)", ModelName = "s_f_y_deputy_01", Model = PedHash.Sheriff01SFY, HatDraw = -1, GlassesDraw = -1 },
            new OutfitPreset { Name = "SAHP Trooper M (hwaycop_02)", ModelName = "s_m_y_hwaycop_02", Model = PedHash.Hwaycop01SMY, HatDraw = -1, GlassesDraw = -1 },
            new OutfitPreset { Name = "SAHP Trooper F (hwaycop_02)", ModelName = "s_f_y_hwaycop_02", Model = PedHash.Hwaycop01SMY, HatDraw = -1, GlassesDraw = -1 },
            new OutfitPreset { Name = "SWAT Tactical M (swat_02)", ModelName = "s_m_y_swat_02", Model = PedHash.Swat01SMY, HatDraw = -1, GlassesDraw = -1 },
            new OutfitPreset { Name = "SWAT Tactical F (swat_01)", ModelName = "s_f_y_swat_01", Model = PedHash.Swat01SMY, HatDraw = -1, GlassesDraw = -1 },
            new OutfitPreset { Name = "FIB HRT M (s_m_y_hrt_01)", ModelName = "s_m_y_hrt_01", Model = PedHash.Swat01SMY, HatDraw = -1, GlassesDraw = -1 },
            new OutfitPreset { Name = "BCSO SEB M (s_m_y_seb_01)", ModelName = "s_m_y_seb_01", Model = PedHash.Swat01SMY, HatDraw = -1, GlassesDraw = -1 },
            new OutfitPreset { Name = "Tactical TRU M (s_m_y_tru_01)", ModelName = "s_m_y_tru_01", Model = PedHash.Swat01SMY, HatDraw = -1, GlassesDraw = -1 },
            new OutfitPreset { Name = "Park Ranger M (ranger_02)", ModelName = "s_m_y_ranger_02", Model = PedHash.Sheriff01SMY, HatDraw = -1, GlassesDraw = -1 },
            new OutfitPreset { Name = "Prison Guard F (prisguard)", ModelName = "s_f_y_prisguard_01", Model = PedHash.Cop01SFY, HatDraw = -1, GlassesDraw = -1 },
            new OutfitPreset { Name = "EMS Paramedic F (euppeds)", ModelName = "s_f_y_paramedic_01", Model = PedHash.Paramedic01SMM, HatDraw = -1, GlassesDraw = -1 },
            new OutfitPreset { Name = "Firefighter M (fireman_02)", ModelName = "s_m_y_fireman_02", Model = PedHash.Fireman01SMY, HatDraw = -1, GlassesDraw = -1 },
            new OutfitPreset { Name = "Coroner M (coroner_01)", ModelName = "s_m_m_coroner_01", Model = PedHash.Doctor01SMM, HatDraw = -1, GlassesDraw = -1 },

            // Vanilla / Total Cop Overhaul presets
            new OutfitPreset { Name = "Vanilla/TCO LSPD Male", ModelName = "", Model = PedHash.Cop01SMY, HeadDraw = 1, HatDraw = -1, GlassesDraw = -1 },
            new OutfitPreset { Name = "Vanilla/TCO LSPD Female", ModelName = "", Model = PedHash.Cop01SFY, HeadDraw = 0, HatDraw = -1, GlassesDraw = -1 },
            new OutfitPreset { Name = "Vanilla/TCO BCSO Deputy", ModelName = "", Model = PedHash.Sheriff01SMY, HeadDraw = 1, HatDraw = 0, GlassesDraw = -1 },
            new OutfitPreset { Name = "Vanilla/TCO SAHP Trooper", ModelName = "", Model = PedHash.Hwaycop01SMY, HeadDraw = 1, HatDraw = 0, GlassesDraw = 0 },
            new OutfitPreset { Name = "Vanilla/TCO FIB Agent", ModelName = "", Model = PedHash.FibOffice01SMM, HeadDraw = 0, HatDraw = -1, GlassesDraw = -1 },
            new OutfitPreset { Name = "Vanilla/TCO SWAT", ModelName = "", Model = PedHash.Swat01SMY, HeadDraw = 0, HatDraw = -1, GlassesDraw = -1 }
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

        public static string GetRandomLspdCar() { return UseAddOnsForAi ? LspdPatrolPool[PoliceData.Rng.Next(LspdPatrolPool.Length)] : "police3"; }
        public static string GetRandomBcsoCar() { return UseAddOnsForAi ? BcsoPatrolPool[PoliceData.Rng.Next(BcsoPatrolPool.Length)] : "sheriff2"; }

        public static string GetRandomLspdPed() { return UseEupPedsForAi ? LspdPedPool[PoliceData.Rng.Next(LspdPedPool.Length)] : ""; }
        public static string GetRandomBcsoPed() { return UseEupPedsForAi ? BcsoPedPool[PoliceData.Rng.Next(BcsoPedPool.Length)] : ""; }
        public static string GetRandomSahpPed() { return UseEupPedsForAi ? SahpPedPool[PoliceData.Rng.Next(SahpPedPool.Length)] : ""; }
        public static string GetRandomSwatPed() { return UseEupPedsForAi ? SwatPedPool[PoliceData.Rng.Next(SwatPedPool.Length)] : ""; }
        public static string GetRandomCoronerPed() { return UseEupPedsForAi ? CoronerPedPool[PoliceData.Rng.Next(CoronerPedPool.Length)] : ""; }
        public static string GetRandomEmsPed() { return (UseEupPedsForAi && PoliceData.Rng.Next(2) == 0) ? "s_f_y_paramedic_01" : ""; }
        public static string GetFirePed() { return UseEupPedsForAi ? "s_m_y_fireman_02" : ""; }
        public static string GetAirPilotPed() { return UseEupPedsForAi ? "s_m_y_aircop_01" : ""; }

        public static Model ResolvePedModel(string modelName, PedHash fallbackHash)
        {
            if (!string.IsNullOrEmpty(modelName))
            {
                Model am = new Model(modelName);
                if (am.IsValid && am.IsInCdImage)
                {
                    am.Request(700);
                    if (am.IsLoaded) return am;
                }
            }
            Model fm = new Model(fallbackHash);
            fm.Request(600);
            if (!fm.IsValid)
            {
                fm = new Model(PedHash.Cop01SMY);
                fm.Request(600);
            }
            return fm;
        }

        public static void ApplyPresetToPlayer(OutfitPreset preset)
        {
            if (preset == null) return;
            CurrentOutfit = CopyPreset(preset);

            Model m = ResolvePedModel(preset.ModelName, preset.Model);
            if (!m.IsValid) return;

            Game.Player.ChangeModel(m);
            Ped p = Game.Player.Character;
            Function.Call(Hash.SET_PED_DEFAULT_COMPONENT_VARIATION, p.Handle);
            if (string.IsNullOrEmpty(preset.ModelName))
                ApplyComponentsToPed(p, CurrentOutfit);

            p.Armor = 100;
            p.Weapons.Give(WeaponHash.StunGun, 1, false, true);
            p.Weapons.Give(WeaponHash.CombatPistol, 180, true, true);
            p.Weapons.Give(WeaponHash.CarbineRifle, 240, false, true);
            p.Weapons.Give(WeaponHash.Flashlight, 1, false, true);
            p.Weapons.Give(WeaponHash.Nightstick, 1, false, true);

            PoliceData.Notify("~b~[Wardrobe]~w~ Equipped: " + preset.Name);
        }

        public static void ApplyComponentsToPed(Ped p, OutfitPreset o)
        {
            if (p == null || !p.Exists() || o == null) return;

            SafeSetComp(p, 0, o.HeadDraw, o.HeadTex);
            SafeSetComp(p, 2, o.HairDraw, o.HairTex);
            SafeSetComp(p, 3, o.TopDraw, o.TopTex);
            SafeSetComp(p, 4, o.LegsDraw, o.LegsTex);
            SafeSetComp(p, 8, o.AccDraw, o.AccTex);
            SafeSetComp(p, 9, o.ArmorDraw, o.ArmorTex);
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
            int maxTex = Function.Call<int>(Hash.GET_NUMBER_OF_PED_PROP_TEXTURE_VARIATIONS, p.Handle, propId, d);
            int t = maxTex > 0 ? (((tex % maxTex) + maxTex) % maxTex) : 0;
            Function.Call(Hash.SET_PED_PROP_INDEX, p.Handle, propId, d, t, true);
        }

        public static Ped SpawnStyledOfficer(Vector3 pos, float heading)
        {
            return SpawnOfficerByName(CurrentOutfit.ModelName, CurrentOutfit.Model, pos, heading, WeaponHash.Unarmed);
        }

        public static Ped SpawnOfficerByModel(PedHash hash, Vector3 pos, float heading, WeaponHash rifle = WeaponHash.Unarmed)
        {
            return SpawnOfficerByName("", hash, pos, heading, rifle);
        }

        public static Ped SpawnOfficerByName(string modelName, PedHash fallbackHash, Vector3 pos, float heading, WeaponHash rifle = WeaponHash.Unarmed)
        {
            Model m = ResolvePedModel(modelName, fallbackHash);
            Ped p = World.CreatePed(m, pos, heading);
            if (p != null && p.Exists())
            {
                if (!string.IsNullOrEmpty(modelName))
                    Function.Call(Hash.SET_PED_RANDOM_COMPONENT_VARIATION, p.Handle, 0);
                else
                {
                    Function.Call(Hash.SET_PED_DEFAULT_COMPONENT_VARIATION, p.Handle);
                    if (fallbackHash == CurrentOutfit.Model && string.IsNullOrEmpty(CurrentOutfit.ModelName))
                        ApplyComponentsToPed(p, CurrentOutfit);
                }
                PoliceData.SetAsScriptedOfficer(p);
                p.Armor = 100;
                p.BlockPermanentEvents = true;
                p.Weapons.Give(WeaponHash.CombatPistol, 150, false, true);
                p.Weapons.Give(WeaponHash.StunGun, 1, false, true);
                if (rifle != WeaponHash.Unarmed) p.Weapons.Give(rifle, 240, false, true);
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
                Name = s.Name, ModelName = s.ModelName, Model = s.Model, IsFreemode = s.IsFreemode,
                HeadDraw = s.HeadDraw, HeadTex = s.HeadTex,
                HairDraw = s.HairDraw, HairTex = s.HairTex,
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
            NativeMenu menu = new NativeMenu("Wardrobe & Fleet", "EUP Peds & 4 Add-On Cars");
            pool.Add(menu);

            string[] outfitNames = new string[OutfitPresets.Count];
            for (int i = 0; i < OutfitPresets.Count; i++) outfitNames[i] = OutfitPresets[i].Name;
            NativeListItem<string> presetItem = new NativeListItem<string>("Officer Model", "All EUP Peds + Vanilla/TCO models.", outfitNames);
            presetItem.Activated += (s, e) => ApplyPresetToPlayer(OutfitPresets[presetItem.SelectedIndex]);
            menu.Add(presetItem);

            NativeCheckboxItem eupAiToggle = new NativeCheckboxItem("AI Uses EUP Peds (euppeds)", "Backup, SWAT, EMS, Fire & Coroner wear EUP.", UseEupPedsForAi);
            eupAiToggle.CheckboxChanged += (s, e) => UseEupPedsForAi = eupAiToggle.Checked;
            menu.Add(eupAiToggle);

            AddCopGearCycler(menu, "Face / Head", () => CurrentOutfit.HeadDraw, v => CurrentOutfit.HeadDraw = v, () => CurrentOutfit.HeadTex, v => CurrentOutfit.HeadTex = v);
            AddCopGearCycler(menu, "Hair Style", () => CurrentOutfit.HairDraw, v => CurrentOutfit.HairDraw = v, () => CurrentOutfit.HairTex, v => CurrentOutfit.HairTex = v);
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
            NativeListItem<string> item = new NativeListItem<string>(label, "Cycle uniform variations.",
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
