using System;
using GTA;
using GTA.Native;
using LemonUI;
using LemonUI.Menus;

namespace BlueLineLSPDFR
{
    public enum CopPose { None, HoldVest, HandsOnBelt, HandOnHolster, ArmsCrossed }

    public static class OfficerAnimations
    {
        private const ulong HASH_INVALIDATE_IDLE_CAM = 0xF4F2C0D4EE209E20;
        private const ulong HASH_INVALIDATE_VEH_IDLE_CAM = 0x9E4CFFF989258472;
        private const ulong HASH_REQUEST_CLIP_SET = 0xD2A71E1A77418A49;
        private const ulong HASH_HAS_CLIP_SET_LOADED = 0x318234F4F3738AF3;
        private const ulong HASH_SET_PED_MOVEMENT_CLIPSET = 0xAF8A94EDE7712BEF;
        private const ulong HASH_RESET_PED_MOVEMENT_CLIPSET = 0xAA74EC0CB0AAEA2C;
        private const ulong HASH_IS_ENTITY_PLAYING_ANIM = 0x1F0B79228E461EC9;
        private const ulong HASH_CLEAR_PED_SECONDARY_TASK = 0x176CECF6F920D707;

        public static bool DisableIdleCam = true;
        public static bool HolsterAnimEnabled = true;
        public static bool AutoRandomizeOnDuty = true;
        public static CopPose ActivePose = CopPose.None;
        public static string ActiveWalkStyle = "";

        private static bool _wasOnDuty = false;
        private static bool _wasInVehicle = false;
        private static bool _poseCurrentlyActive = false;
        private static int _stoodStillAtMs = 0;
        private static int _lastIdleCamResetMs = 0;
        private static int _lastPoseMaintainMs = 0;
        private static int _radioHoldUntilMs = 0;
        private static WeaponHash _lastWeapon = WeaponHash.Unarmed;
        private static int _lastPlayerHandle = 0;

        private static int _drawStage = 0;
        private static int _drawNextAtMs = 0;

        private static bool LoadAnim(string dict, int maxWaitMs = 220)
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
            // 65% Hold Vest, 20% Hands on Belt, 15% Hand on Holster
            int r = PoliceData.Rng.Next(100);
            if (r < 65) return CopPose.HoldVest;
            if (r < 85) return CopPose.HandsOnBelt;
            return CopPose.HandOnHolster;
        }

        public static void SetPose(CopPose pose, bool silent = false)
        {
            ActivePose = pose;
            _poseCurrentlyActive = false;
            Ped p = Game.Player.Character;
            if (p == null || !p.Exists() || p.IsDead) return;

            Function.Call((Hash)HASH_CLEAR_PED_SECONDARY_TASK, p.Handle);
            if (pose == CopPose.None)
            {
                if (!silent) PoliceData.Notify("~y~[Stance]~w~ Pose cleared.");
                return;
            }
            _stoodStillAtMs = Game.GameTime - 1000;
        }

        private static void ApplyPoseAnim(Ped p, CopPose pose)
        {
            if (p.IsInVehicle() || p.IsDead || p.IsShooting || p.IsInCombat) return;

            if (pose == CopPose.HoldVest)
            {
                // Auto-use Custom Tactical Poses (BlueLine vest-tuck) if installed; otherwise vanilla 2-hand vest straps
                if (LoadAnim("anim@male@holding_vest_siege_2", 80))
                    Function.Call(Hash.TASK_PLAY_ANIM, p.Handle, "anim@male@holding_vest_siege_2", "holding_vest_siege_2_clip",
                        4.0f, -4.0f, -1, 49, 0f, false, false, false);
                else if (LoadAnim("move_p_m_zero_rucksack"))
                    Function.Call(Hash.TASK_PLAY_ANIM, p.Handle, "move_p_m_zero_rucksack", "idle",
                        4.0f, -4.0f, -1, 49, 0f, false, false, false);
            }
            else if (pose == CopPose.HandsOnBelt)
            {
                if (LoadAnim("amb@world_human_cop_idles@male@base"))
                    Function.Call(Hash.TASK_PLAY_ANIM, p.Handle, "amb@world_human_cop_idles@male@base", "base",
                        4.0f, -4.0f, -1, 49, 0f, false, false, false);
            }
            else if (pose == CopPose.HandOnHolster)
            {
                if (LoadAnim("move_m@intimidation@cop@unarmed"))
                    Function.Call(Hash.TASK_PLAY_ANIM, p.Handle, "move_m@intimidation@cop@unarmed", "idle",
                        4.0f, -4.0f, -1, 49, 0f, false, false, false);
            }
            else if (pose == CopPose.ArmsCrossed)
            {
                if (LoadAnim("anim@heists@heist_corona@single_team"))
                    Function.Call(Hash.TASK_PLAY_ANIM, p.Handle, "anim@heists@heist_corona@single_team", "single_team_loop_boss",
                        4.0f, -4.0f, -1, 49, 0f, false, false, false);
            }
            _poseCurrentlyActive = true;
        }

        private static bool IsPoseAnimPlaying(Ped p, CopPose pose)
        {
            if (pose == CopPose.HoldVest)
                return IsPlaying(p, "anim@male@holding_vest_siege_2", "holding_vest_siege_2_clip")
                    || IsPlaying(p, "move_p_m_zero_rucksack", "idle");
            if (pose == CopPose.HandsOnBelt)
                return IsPlaying(p, "amb@world_human_cop_idles@male@base", "base");
            if (pose == CopPose.HandOnHolster)
                return IsPlaying(p, "move_m@intimidation@cop@unarmed", "idle");
            if (pose == CopPose.ArmsCrossed)
                return IsPlaying(p, "anim@heists@heist_corona@single_team", "single_team_loop_boss");
            return false;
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

            // 1. Auto-enable cop walk & weighted pose on 10-41, reset on 10-42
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
            if (_wasInVehicle && !inVeh && PoliceData.OnDuty && AutoRandomizeOnDuty)
            {
                ActivePose = RollWeightedPatrolPose();
                _stoodStillAtMs = now;
            }
            _wasInVehicle = inVeh;

            // 3. Key up shoulder radio mic whenever talking to Dispatch!
            if (AiChat.TriggerOfficerRadioAnim)
            {
                AiChat.TriggerOfficerRadioAnim = false;
                if (!inVeh && !p.IsDead && !p.IsInCombat && LoadAnim("random@arrests", 180))
                {
                    _poseCurrentlyActive = false;
                    _radioHoldUntilMs = now + 2600;
                    Function.Call(Hash.TASK_PLAY_ANIM, p.Handle, "random@arrests", "generic_radio_chatter",
                        5.0f, -5.0f, 2400, 49, 0f, false, false, false);
                }
            }

            if (p.IsDead || inVeh)
            {
                _drawStage = 0;
                _poseCurrentlyActive = false;
                _lastWeapon = p.Weapons.Current != null ? p.Weapons.Current.Hash : WeaponHash.Unarmed;
                return;
            }

            // 4. Non-blocking Cop Holster / Draw animation on sidearm switch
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
                        _poseCurrentlyActive = false;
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
                        _poseCurrentlyActive = false;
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

            // 5. IDLE-ONLY Pose: drop pose immediately when moving; apply only after standing still!
            bool isMoving = p.Velocity.Length() > 0.25f
                || PoliceData.IsControlPressed(Control.MoveUpDown)
                || PoliceData.IsControlPressed(Control.MoveLeftRight)
                || PoliceData.IsControlPressed(Control.Sprint)
                || PoliceData.IsControlPressed(Control.Jump);

            bool busy = isMoving || curWep != WeaponHash.Unarmed || _drawStage != 0
                || now < _radioHoldUntilMs || p.IsInCombat || p.IsShooting || p.IsRagdoll || p.IsClimbing;

            if (busy)
            {
                _stoodStillAtMs = now;
                if (_poseCurrentlyActive && isMoving)
                {
                    _poseCurrentlyActive = false;
                    Function.Call((Hash)HASH_CLEAR_PED_SECONDARY_TASK, p.Handle);
                }
                return;
            }

            if (ActivePose != CopPose.None && now - _stoodStillAtMs >= 900 && now - _lastPoseMaintainMs >= 700)
            {
                _lastPoseMaintainMs = now;
                if (!IsPoseAnimPlaying(p, ActivePose))
                    ApplyPoseAnim(p, ActivePose);
            }
        }

        public static NativeMenu BuildMenu(ObjectPool pool)
        {
            NativeMenu menu = new NativeMenu("Animations & Stance", "Idle-Only Poses | Auto on 10-41");
            pool.Add(menu);

            NativeCheckboxItem autoChk = new NativeCheckboxItem("Auto Pose & Walk on 10-41", "Defaults to Hold Vest + randomizes when idle.", AutoRandomizeOnDuty);
            autoChk.CheckboxChanged += (s, e) => AutoRandomizeOnDuty = autoChk.Checked;
            menu.Add(autoChk);

            NativeListItem<string> poseList = new NativeListItem<string>("Idle Pose (When Still)", "Hold Vest, Hands on Belt, Holster, or Crossed.",
                new string[] { "None (Normal)", "Hold Vest Straps", "Hands on Front Belt", "Hand on Holster", "Arms Crossed" });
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
