using System;
using GTA;
using GTA.Native;
using LemonUI;
using LemonUI.Menus;

namespace BlueLineLSPDFR
{
    public enum CopPose { None, HoldVest, HandOnHolster, ShoulderMic, CopStance }

    public static class OfficerAnimations
    {
        private const ulong HASH_INVALIDATE_IDLE_CAM = 0xF4F2C0D4EE209E20;
        private const ulong HASH_INVALIDATE_VEH_IDLE_CAM = 0x9E4CFFF989258472;
        private const ulong HASH_REQUEST_CLIP_SET = 0xD2A71E1A77418A49;
        private const ulong HASH_HAS_CLIP_SET_LOADED = 0x318234F4F3738AF3;
        private const ulong HASH_SET_PED_MOVEMENT_CLIPSET = 0xAF8A94EDE7712BEF;
        private const ulong HASH_RESET_PED_MOVEMENT_CLIPSET = 0xAA74EC0CB0AAEA2C;
        private const ulong HASH_IS_ENTITY_PLAYING_ANIM = 0x1F0B79228E461EC9;

        public static bool DisableIdleCam = true;
        public static bool HolsterAnimEnabled = true;
        public static bool AutoRandomizeOnDuty = true;
        public static CopPose ActivePose = CopPose.None;
        public static string ActiveWalkStyle = "";

        private static bool _wasOnDuty = false;
        private static bool _wasInVehicle = false;
        private static int _lastIdleCamResetMs = 0;
        private static int _lastPoseMaintainMs = 0;
        private static WeaponHash _lastWeapon = WeaponHash.Unarmed;
        private static int _lastPlayerHandle = 0;

        private static int _drawStage = 0;
        private static int _drawNextAtMs = 0;

        private static bool LoadAnim(string dict, int maxWaitMs = 260)
        {
            Function.Call(Hash.REQUEST_ANIM_DICT, dict);
            int start = Game.GameTime;
            while (!Function.Call<bool>(Hash.HAS_ANIM_DICT_LOADED, dict))
            {
                if (Game.GameTime - start > maxWaitMs) return false;
                Script.Wait(10);
            }
            return true;
        }

        private static bool IsPlaying(Ped p, string dict, string clip)
        {
            return Function.Call<bool>((Hash)HASH_IS_ENTITY_PLAYING_ANIM, p.Handle, dict, clip, 3);
        }

        private static bool IsSidearm(WeaponHash w)
        {
            return w == WeaponHash.Pistol || w == WeaponHash.CombatPistol || w == WeaponHash.StunGun
                || w == WeaponHash.PistolMk2 || w == WeaponHash.HeavyPistol || w == WeaponHash.SNSPistol
                || w == WeaponHash.APPistol || w == WeaponHash.VintagePistol || w == WeaponHash.FlareGun;
        }

        private static CopPose RollWeightedPatrolPose()
        {
            // 65% Hold Vest (preferred default), 20% Hand on Holster, 15% Shoulder Mic
            int r = PoliceData.Rng.Next(100);
            if (r < 65) return CopPose.HoldVest;
            if (r < 85) return CopPose.HandOnHolster;
            return CopPose.ShoulderMic;
        }

        public static void SetPose(CopPose pose, bool silent = false)
        {
            ActivePose = pose;
            Ped p = Game.Player.Character;
            if (p == null || !p.Exists() || p.IsDead) return;

            Function.Call(Hash.CLEAR_PED_TASKS, p.Handle);
            if (pose == CopPose.None)
            {
                if (!silent) PoliceData.Notify("~y~[Stance]~w~ Pose cleared.");
                return;
            }
            ApplyPoseAnim(p, pose);
        }

        private static void ApplyPoseAnim(Ped p, CopPose pose)
        {
            if (p.IsInVehicle() || p.IsDead || p.IsShooting || p.IsInCombat) return;

            if (pose == CopPose.HoldVest)
            {
                if (LoadAnim("move_p_m_zero_rucksack"))
                    Function.Call(Hash.TASK_PLAY_ANIM, p.Handle, "move_p_m_zero_rucksack", "idle",
                        4.0f, -4.0f, -1, 49, 0f, false, false, false);
            }
            else if (pose == CopPose.HandOnHolster)
            {
                if (LoadAnim("move_m@intimidation@cop@unarmed"))
                    Function.Call(Hash.TASK_PLAY_ANIM, p.Handle, "move_m@intimidation@cop@unarmed", "idle",
                        4.0f, -4.0f, -1, 49, 0f, false, false, false);
            }
            else if (pose == CopPose.ShoulderMic)
            {
                if (LoadAnim("random@arrests"))
                    Function.Call(Hash.TASK_PLAY_ANIM, p.Handle, "random@arrests", "radio_chatter",
                        4.0f, -4.0f, -1, 49, 0f, false, false, false);
            }
            else if (pose == CopPose.CopStance)
            {
                if (LoadAnim("amb@world_human_cop_idles@male@idle_a"))
                    Function.Call(Hash.TASK_PLAY_ANIM, p.Handle, "amb@world_human_cop_idles@male@idle_a", "idle_a",
                        4.0f, -4.0f, -1, 49, 0f, false, false, false);
            }
        }

        public static void ApplyWalkStyle(string clipset, bool silent = false)
        {
            ActiveWalkStyle = clipset ?? "";
            Ped p = Game.Player.Character;
            if (p == null || !p.Exists()) return;

            if (string.IsNullOrEmpty(ActiveWalkStyle))
            {
                Function.Call((Hash)HASH_RESET_PED_MOVEMENT_CLIPSET, p.Handle, 0.35f);
                if (!silent) PoliceData.Notify("~y~[Walk Style]~w~ Reset to Default.");
                return;
            }

            Function.Call((Hash)HASH_REQUEST_CLIP_SET, ActiveWalkStyle);
            int start = Game.GameTime;
            while (!Function.Call<bool>((Hash)HASH_HAS_CLIP_SET_LOADED, ActiveWalkStyle) && Game.GameTime - start < 350)
                Script.Wait(15);

            if (Function.Call<bool>((Hash)HASH_HAS_CLIP_SET_LOADED, ActiveWalkStyle))
            {
                Function.Call((Hash)HASH_SET_PED_MOVEMENT_CLIPSET, p.Handle, ActiveWalkStyle, 0.35f);
                if (!silent) PoliceData.Notify("~b~[Walk Style]~w~ Tactical movement enabled.");
            }
        }

        public static void Tick()
        {
            int now = Game.GameTime;
            Ped p = Game.Player.Character;
            if (p == null || !p.Exists()) return;

            // 1. Auto-enable cop walk & weighted random pose when clocking IN (10-41), reset on clock OUT (10-42)
            if (PoliceData.OnDuty && !_wasOnDuty)
            {
                _wasOnDuty = true;
                if (AutoRandomizeOnDuty)
                {
                    ApplyWalkStyle("move_m@confident", true);
                    ActivePose = RollWeightedPatrolPose();
                }
            }
            else if (!PoliceData.OnDuty && _wasOnDuty)
            {
                _wasOnDuty = false;
                SetPose(CopPose.None, true);
                ApplyWalkStyle("", true);
            }

            // 2. Prevent GTA V AFK / first-person idle camera forever
            if (DisableIdleCam && now - _lastIdleCamResetMs >= 1000)
            {
                _lastIdleCamResetMs = now;
                Function.Call((Hash)HASH_INVALIDATE_IDLE_CAM);
                Function.Call((Hash)HASH_INVALIDATE_VEH_IDLE_CAM);
            }

            if (p.Handle != _lastPlayerHandle)
            {
                _lastPlayerHandle = p.Handle;
                _lastWeapon = p.Weapons.Current != null ? p.Weapons.Current.Hash : WeaponHash.Unarmed;
                if (!string.IsNullOrEmpty(ActiveWalkStyle))
                    ApplyWalkStyle(ActiveWalkStyle, true);
            }

            bool inVeh = p.IsInVehicle();
            // Roll fresh pose (preferring Hold Vest) each time you step out of cruiser on duty
            if (_wasInVehicle && !inVeh && PoliceData.OnDuty && AutoRandomizeOnDuty)
            {
                ActivePose = RollWeightedPatrolPose();
            }
            _wasInVehicle = inVeh;

            if (p.IsDead || inVeh)
            {
                _drawStage = 0;
                _lastWeapon = p.Weapons.Current != null ? p.Weapons.Current.Hash : WeaponHash.Unarmed;
                return;
            }

            // 3. Non-blocking Cop Holster / Draw animation on sidearm switch
            WeaponHash curWep = p.Weapons.Current != null ? p.Weapons.Current.Hash : WeaponHash.Unarmed;
            if (HolsterAnimEnabled)
            {
                if (_drawStage == 1 && now >= _drawNextAtMs)
                {
                    _drawStage = 0;
                    if (LoadAnim("rcmjosh4", 150))
                        Function.Call(Hash.TASK_PLAY_ANIM, p.Handle, "rcmjosh4", "josh_leadout_cop2",
                            8.0f, -8.0f, 380, 48, 0f, false, false, false);
                }
                else if (_drawStage == 2 && now >= _drawNextAtMs)
                {
                    _drawStage = 0;
                    if (LoadAnim("reaction@intimidation@cop@unarmed", 150))
                        Function.Call(Hash.TASK_PLAY_ANIM, p.Handle, "reaction@intimidation@cop@unarmed", "outro",
                            8.0f, -8.0f, 420, 48, 0f, false, false, false);
                }

                if (curWep != _lastWeapon)
                {
                    bool wasSide = IsSidearm(_lastWeapon);
                    bool nowSide = IsSidearm(curWep);

                    if (!wasSide && nowSide && !p.IsShooting)
                    {
                        if (LoadAnim("reaction@intimidation@cop@unarmed", 150))
                        {
                            Function.Call(Hash.TASK_PLAY_ANIM, p.Handle, "reaction@intimidation@cop@unarmed", "intro",
                                8.0f, -8.0f, 260, 48, 0f, false, false, false);
                            _drawStage = 1;
                            _drawNextAtMs = now + 220;
                        }
                    }
                    else if (wasSide && curWep == WeaponHash.Unarmed)
                    {
                        if (LoadAnim("rcmjosh4", 150))
                        {
                            Function.Call(Hash.TASK_PLAY_ANIM, p.Handle, "rcmjosh4", "josh_leadout_cop2",
                                8.0f, -8.0f, 260, 48, 0f, false, false, false);
                            _drawStage = 2;
                            _drawNextAtMs = now + 220;
                        }
                    }
                }
            }
            _lastWeapon = curWep;

            // 4. Maintain active upper-body pose while patrolling unarmed
            if (ActivePose != CopPose.None && _drawStage == 0 && curWep == WeaponHash.Unarmed && now - _lastPoseMaintainMs >= 850)
            {
                _lastPoseMaintainMs = now;
                if (!p.IsInCombat && !p.IsRagdoll && !p.IsClimbing && !p.IsJumping)
                {
                    bool playing = (ActivePose == CopPose.HoldVest && IsPlaying(p, "move_p_m_zero_rucksack", "idle"))
                        || (ActivePose == CopPose.HandOnHolster && IsPlaying(p, "move_m@intimidation@cop@unarmed", "idle"))
                        || (ActivePose == CopPose.ShoulderMic && IsPlaying(p, "random@arrests", "radio_chatter"))
                        || (ActivePose == CopPose.CopStance && IsPlaying(p, "amb@world_human_cop_idles@male@idle_a", "idle_a"));
                    if (!playing)
                        ApplyPoseAnim(p, ActivePose);
                }
            }
        }

        public static NativeMenu BuildMenu(ObjectPool pool)
        {
            NativeMenu menu = new NativeMenu("Animations & Stance", "Auto on 10-41 | Custom Overrides");
            pool.Add(menu);

            NativeCheckboxItem autoChk = new NativeCheckboxItem("Auto Pose & Walk on 10-41", "Defaults to Hold Vest + randomizes on foot.", AutoRandomizeOnDuty);
            autoChk.CheckboxChanged += (s, e) => AutoRandomizeOnDuty = autoChk.Checked;
            menu.Add(autoChk);

            NativeListItem<string> poseList = new NativeListItem<string>("Switch Pose Now", "Hold Vest, Hand on Holster, or Mic.",
                new string[] { "None (Normal)", "Hold Tactical Vest", "Hand on Holster", "Shoulder Radio Mic", "Authoritative Cop Stance" });
            poseList.Activated += (s, e) => SetPose((CopPose)poseList.SelectedIndex);
            menu.Add(poseList);

            NativeListItem<string> walkList = new NativeListItem<string>("Walk / Run Style", "Changes officer movement style.",
                new string[] { "Default", "Confident Cop Walk", "Tactical Tough Guy", "Hurry / Alert" });
            walkList.Activated += (s, e) =>
            {
                if (walkList.SelectedIndex == 0) ApplyWalkStyle("");
                else if (walkList.SelectedIndex == 1) ApplyWalkStyle("move_m@confident");
                else if (walkList.SelectedIndex == 2) ApplyWalkStyle("move_m@tough_guy@");
                else ApplyWalkStyle("move_m@hurry@a");
            };
            menu.Add(walkList);

            NativeCheckboxItem holsterChk = new NativeCheckboxItem("Weapon Draw / Holster Anim", "Reaches to hip when pulling/putting pistol.", HolsterAnimEnabled);
            holsterChk.CheckboxChanged += (s, e) => HolsterAnimEnabled = holsterChk.Checked;
            menu.Add(holsterChk);

            NativeCheckboxItem idleCamChk = new NativeCheckboxItem("Block First-Person Idle Cam", "Stops AFK camera zoom/switch forever.", DisableIdleCam);
            idleCamChk.CheckboxChanged += (s, e) => DisableIdleCam = idleCamChk.Checked;
            menu.Add(idleCamChk);

            return menu;
        }
    }
}
