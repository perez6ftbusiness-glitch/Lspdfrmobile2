using System;
using System.Collections.Generic;
using GTA;
using GTA.Math;
using GTA.Native;
using LemonUI;
using LemonUI.Menus;

namespace BlueLineLSPDFR
{
    public static class SuspectAndEvidence
    {
        public static readonly HashSet<int> CuffedPeds = new HashSet<int>();
        public static Ped EscortedPed = null;
        public static Ped CurrentTargetPed = null;

        // Non-blocking paired cuff animation state
        private static Ped _pendingCuffPed = null;
        private static int _pendingCuffEndMs = 0;

        // Non-blocking cruiser loading state (walk to open door -> climb in -> shut door)
        private static Ped _loadingPed = null;
        private static Vehicle _loadingCruiser = null;
        private static VehicleSeat _loadingSeat = VehicleSeat.RightRear;
        private static int _loadingDoorIndex = 3;
        private static int _loadingTimeoutMs = 0;

        // Officer search anim clear timer
        private static int _officerAnimEndMs = 0;

        public static bool IsCuffed(Ped p)
        {
            return p != null && p.Exists() && CuffedPeds.Contains(p.Handle);
        }

        private static bool LoadAnimDict(string dict, int maxWaitMs = 400)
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

        public static void PlayRadioAnim()
        {
            Ped player = Game.Player.Character;
            if (player.IsInVehicle() || player.IsDead) return;
            if (LoadAnimDict("random@arrests", 250))
            {
                Function.Call(Hash.TASK_PLAY_ANIM, player.Handle, "random@arrests", "generic_radio_chatter",
                    4.0f, -4.0f, 1800, 49, 0f, false, false, false);
                _officerAnimEndMs = Game.GameTime + 1900;
            }
        }

        public static Ped FindNearestInteractablePed(float radius = 4.5f)
        {
            Ped player = Game.Player.Character;
            Ped[] peds = World.GetNearbyPeds(player.Position, radius);
            Ped best = null;
            float bestDist = radius;
            foreach (Ped p in peds)
            {
                if (p == null || !p.Exists() || p == player) continue;
                if (PartnerAndBackup.PartnerPed != null && p == PartnerAndBackup.PartnerPed) continue;
                float d = p.Position.DistanceTo(player.Position);
                if (d < bestDist)
                {
                    bestDist = d;
                    best = p;
                }
            }
            CurrentTargetPed = best;
            return best;
        }

        public static void TickSlow()
        {
            int now = Game.GameTime;

            // 1. Finish paired cuffing sequence cleanly
            if (_pendingCuffPed != null && now >= _pendingCuffEndMs)
            {
                Ped p = _pendingCuffPed;
                _pendingCuffPed = null;
                if (p.Exists() && !p.IsDead)
                {
                    CuffedPeds.Add(p.Handle);
                    Function.Call(Hash.SET_ENABLE_HANDCUFFS, p.Handle, true);
                    if (LoadAnimDict("mp_arresting", 300))
                    {
                        Function.Call(Hash.TASK_PLAY_ANIM, p.Handle, "mp_arresting", "idle",
                            8.0f, -8.0f, -1, 49, 0f, false, false, false);
                    }
                    PedRecord rec = PoliceData.GetOrCreatePedRecord(p);
                    PoliceData.Notify("~g~Suspect in Custody:~w~ " + rec.FullName);
                }
                if (!Game.Player.Character.IsDead)
                {
                    Function.Call(Hash.CLEAR_PED_TASKS, Game.Player.Character.Handle);
                }
            }

            // 2. Clear temporary officer anim (pat-down / radio)
            if (_officerAnimEndMs > 0 && now >= _officerAnimEndMs)
            {
                _officerAnimEndMs = 0;
                if (_pendingCuffPed == null && !Game.Player.Character.IsDead && !Game.Player.Character.IsInVehicle())
                {
                    Function.Call(Hash.CLEAR_PED_TASKS, Game.Player.Character.Handle);
                }
            }

            // 3. Finish real walk-into-cruiser loading & close rear door
            if (_loadingPed != null && _loadingCruiser != null)
            {
                if (!_loadingPed.Exists() || !_loadingCruiser.Exists() || _loadingPed.IsDead)
                {
                    _loadingPed = null;
                    _loadingCruiser = null;
                }
                else if (_loadingPed.IsInVehicle(_loadingCruiser))
                {
                    Function.Call(Hash.SET_VEHICLE_DOOR_SHUT, _loadingCruiser.Handle, _loadingDoorIndex, false);
                    PoliceData.Notify("~g~Suspect secured in rear of cruiser.");
                    _loadingPed = null;
                    _loadingCruiser = null;
                }
                else if (now >= _loadingTimeoutMs)
                {
                    // Failsafe if blocked by wall/pole
                    _loadingPed.SetIntoVehicle(_loadingCruiser, _loadingSeat);
                    Function.Call(Hash.SET_VEHICLE_DOOR_SHUT, _loadingCruiser.Handle, _loadingDoorIndex, false);
                    PoliceData.Notify("~g~Suspect secured in rear of cruiser.");
                    _loadingPed = null;
                    _loadingCruiser = null;
                }
            }

            // 4. Escort walk follow loop
            if (EscortedPed != null)
            {
                if (!EscortedPed.Exists() || EscortedPed.IsDead || !IsCuffed(EscortedPed))
                {
                    EscortedPed = null;
                }
                else
                {
                    Ped player = Game.Player.Character;
                    if (player.IsInVehicle())
                    {
                        EscortedPed = null;
                    }
                    else
                    {
                        Vector3 followSpot = player.Position - player.ForwardVector * 1.15f + player.RightVector * 0.45f;
                        if (EscortedPed.Position.DistanceTo(followSpot) > 1.35f)
                        {
                            Function.Call(Hash.TASK_FOLLOW_TO_OFFSET_OF_ENTITY, EscortedPed.Handle, player.Handle,
                                0.45f, -1.15f, 0f, 1.4f, -1, 0.8f, true);
                        }
                    }
                }
            }

            // 5. Automatic Station Jail Drop-Off
            if (PoliceData.OnDuty)
            {
                Ped player = Game.Player.Character;
                StationLocation nearest = DutyAndTrunk.GetNearestStation(player.Position);
                if (nearest != null && player.Position.DistanceTo(nearest.Position) < 12f)
                {
                    Vehicle cruiser = DutyAndTrunk.GetPlayerPatrolVehicle();
                    if (cruiser != null && cruiser.Exists())
                    {
                        foreach (Ped occ in cruiser.Occupants)
                        {
                            if (occ != null && occ.Exists() && IsCuffed(occ))
                                BookSuspectIntoJail(occ);
                        }
                    }
                    if (EscortedPed != null && EscortedPed.Exists())
                        BookSuspectIntoJail(EscortedPed);
                }
            }
        }

        public static void StopPed(Ped p)
        {
            if (p == null || !p.Exists() || p.IsDead) return;
            PedRecord rec = PoliceData.GetOrCreatePedRecord(p);
            PoliceData.LastInspectedPed = rec;

            if (rec.WillFleeOrFight && !IsCuffed(p))
            {
                if (rec.IsArmed && PoliceData.Rng.Next(100) < 40)
                {
                    p.Weapons.Give(rec.HiddenWeapon, 90, true, true);
                    Function.Call(Hash.TASK_COMBAT_PED, p.Handle, Game.Player.Character.Handle, 0, 16);
                    PoliceData.Notify("~r~Suspect drew a weapon!");
                    return;
                }
                p.Task.FleeFrom(Game.Player.Character);
                PoliceData.Notify("~r~Suspect is fleeing on foot!");
                return;
            }

            p.BlockPermanentEvents = true;
            Function.Call(Hash.CLEAR_PED_TASKS_IMMEDIATELY, p.Handle);
            Function.Call(Hash.TASK_HANDS_UP, p.Handle, 35000, Game.Player.Character.Handle, -1, false);
            PlayRadioAnim();
            UiRenderer.ShowDocuments(rec, null, 8000);
            PoliceData.Subtitle("~b~Officer:~w~ Stop right there! Keep your hands up!");
        }

        public static void KneelSuspect(Ped p)
        {
            if (p == null || !p.Exists() || p.IsDead) return;
            p.BlockPermanentEvents = true;
            Function.Call(Hash.CLEAR_PED_TASKS_IMMEDIATELY, p.Handle);
            if (LoadAnimDict("random@arrests@busted", 350))
            {
                Function.Call(Hash.TASK_PLAY_ANIM, p.Handle, "random@arrests@busted", "idle_a",
                    8.0f, -8.0f, -1, 1, 0f, false, false, false);
                PoliceData.Subtitle("~b~Officer:~w~ Get down on your knees! Hands behind your head!");
            }
            else
            {
                Function.Call(Hash.TASK_HANDS_UP, p.Handle, 30000, Game.Player.Character.Handle, -1, false);
            }
        }

        public static void AskForPedID(Ped p)
        {
            if (p == null || !p.Exists()) return;
            PedRecord rec = PoliceData.GetOrCreatePedRecord(p);
            PoliceData.LastInspectedPed = rec;
            PoliceData.PlatesRunCount++;

            if (LoadAnimDict("mp_common", 300) && !IsCuffed(p) && !p.IsDead)
            {
                Function.Call(Hash.TASK_PLAY_ANIM, p.Handle, "mp_common", "givetake1_a",
                    8.0f, -8.0f, 1500, 48, 0f, false, false, false);
                if (!Game.Player.Character.IsInVehicle())
                {
                    Function.Call(Hash.TASK_PLAY_ANIM, Game.Player.Character.Handle, "mp_common", "givetake1_b",
                        8.0f, -8.0f, 1500, 48, 0f, false, false, false);
                    _officerAnimEndMs = Game.GameTime + 1600;
                }
            }
            UiRenderer.ShowDocuments(rec, null, 10000);
            PoliceData.Notify("~b~[ID Check]~w~ " + rec.FullName + " | Lic: " + rec.License);
        }

        public static void ToggleCuffPed(Ped p)
        {
            if (p == null || !p.Exists() || p.IsDead) return;
            PedRecord rec = PoliceData.GetOrCreatePedRecord(p);
            PoliceData.LastInspectedPed = rec;

            if (IsCuffed(p))
            {
                CuffedPeds.Remove(p.Handle);
                Function.Call(Hash.SET_ENABLE_HANDCUFFS, p.Handle, false);
                Function.Call(Hash.CLEAR_PED_TASKS, p.Handle);
                if (EscortedPed == p) EscortedPed = null;
                PoliceData.Notify("~y~Suspect uncuffed:~w~ " + rec.FullName);
                return;
            }

            Ped player = Game.Player.Character;
            EscortedPed = null;
            p.BlockPermanentEvents = true;
            p.Weapons.RemoveAll();

            // Position officer directly behind suspect for authentic paired cuff animation
            if (!player.IsInVehicle() && LoadAnimDict("mp_arrest_paired", 400))
            {
                Vector3 behindSpot = p.Position - p.ForwardVector * 0.72f;
                player.Position = behindSpot;
                player.Heading = p.Heading;

                Function.Call(Hash.CLEAR_PED_TASKS_IMMEDIATELY, p.Handle);
                Function.Call(Hash.CLEAR_PED_TASKS_IMMEDIATELY, player.Handle);

                Function.Call(Hash.TASK_PLAY_ANIM, p.Handle, "mp_arrest_paired", "crook_p2_back_right",
                    8.0f, -8.0f, 3200, 0, 0f, false, false, false);
                Function.Call(Hash.TASK_PLAY_ANIM, player.Handle, "mp_arrest_paired", "cop_p2_back_right",
                    8.0f, -8.0f, 3200, 0, 0f, false, false, false);

                _pendingCuffPed = p;
                _pendingCuffEndMs = Game.GameTime + 3050;
                PoliceData.Subtitle("~b~Officer:~w~ Put your hands behind your back, you're under arrest.");
            }
            else
            {
                CuffedPeds.Add(p.Handle);
                Function.Call(Hash.SET_ENABLE_HANDCUFFS, p.Handle, true);
                if (LoadAnimDict("mp_arresting", 300))
                {
                    Function.Call(Hash.TASK_PLAY_ANIM, p.Handle, "mp_arresting", "idle",
                        8.0f, -8.0f, -1, 49, 0f, false, false, false);
                }
                PoliceData.Notify("~g~Suspect in Custody:~w~ " + rec.FullName);
            }
        }

        public static void ToggleEscort(Ped p)
        {
            if (p == null || !p.Exists() || !IsCuffed(p))
            {
                PoliceData.Notify("~y~Handcuff the suspect first before escorting.");
                return;
            }
            if (EscortedPed == p)
            {
                EscortedPed = null;
                Function.Call(Hash.CLEAR_PED_TASKS, p.Handle);
                if (LoadAnimDict("mp_arresting", 300))
                {
                    Function.Call(Hash.TASK_PLAY_ANIM, p.Handle, "mp_arresting", "idle",
                        8.0f, -8.0f, -1, 49, 0f, false, false, false);
                }
                PoliceData.Notify("~y~Stopped escorting suspect.");
            }
            else
            {
                EscortedPed = p;
                PoliceData.Notify("~b~Escorting suspect.~w~ Walk to patrol car or station booking.");
            }
        }

        public static void PutInCruiser(Ped p)
        {
            if (p == null || !p.Exists() || !IsCuffed(p))
            {
                PoliceData.Notify("~y~Handcuff the suspect first.");
                return;
            }
            Vehicle cruiser = DutyAndTrunk.GetPlayerPatrolVehicle();
            if (cruiser == null || !cruiser.Exists())
            {
                PoliceData.Notify("~y~No patrol vehicle nearby.");
                return;
            }
            EscortedPed = null;

            bool useRight = cruiser.IsSeatFree(VehicleSeat.RightRear);
            VehicleSeat seat = useRight ? VehicleSeat.RightRear : VehicleSeat.LeftRear;
            int seatIndex = useRight ? 2 : 1; // native seat index: 1 = LeftRear, 2 = RightRear
            int doorIndex = useRight ? 3 : 2; // door index: 2 = LeftRear, 3 = RightRear

            // Open rear door and walk suspect inside instead of teleporting!
            Function.Call(Hash.SET_VEHICLE_DOOR_OPEN, cruiser.Handle, doorIndex, false, false);
            Function.Call(Hash.TASK_ENTER_VEHICLE, p.Handle, cruiser.Handle, 9500, seatIndex, 1.2f, 1, 0);

            if (!Game.Player.Character.IsInVehicle())
            {
                Function.Call(Hash.TASK_TURN_PED_TO_FACE_ENTITY, Game.Player.Character.Handle, cruiser.Handle, 1500);
            }

            _loadingPed = p;
            _loadingCruiser = cruiser;
            _loadingSeat = seat;
            _loadingDoorIndex = doorIndex;
            _loadingTimeoutMs = Game.GameTime + 10000;

            PoliceData.Subtitle("~b~Officer:~w~ Watch your head, step inside the back seat.");
        }

        public static void SearchPed(Ped p)
        {
            if (p == null || !p.Exists()) return;
            PedRecord rec = PoliceData.GetOrCreatePedRecord(p);
            PoliceData.LastInspectedPed = rec;
            rec.Searched = true;

            Ped player = Game.Player.Character;
            if (!player.IsInVehicle())
            {
                Function.Call(Hash.TASK_TURN_PED_TO_FACE_ENTITY, player.Handle, p.Handle, 800);
                if (LoadAnimDict("mini@repair", 300))
                {
                    Function.Call(Hash.TASK_PLAY_ANIM, player.Handle, "mini@repair", "fixing_a_ped",
                        8.0f, -8.0f, 2200, 48, 0f, false, false, false);
                    _officerAnimEndMs = Game.GameTime + 2300;
                }
            }

            PoliceData.Notify("~b~[Pat-Down]~w~ Searching " + rec.FullName + "...");
            foreach (EvidenceItem item in rec.FoundItems)
            {
                string tag = item.IsIllegal ? "~r~[CONTRABAND]~w~ " : "~g~[Item]~w~ ";
                PoliceData.Notify(tag + item.Name + " (" + item.FoundLocation + ")");
                if ((item.IsIllegal || item.IsNarcotic) && !PoliceData.TrunkEvidenceLocker.Contains(item))
                    PoliceData.TrunkEvidenceLocker.Add(item);
            }
        }

        public static void SearchVehicle(Vehicle v)
        {
            if (v == null || !v.Exists())
            {
                PoliceData.Notify("~y~No vehicle nearby to search.");
                return;
            }
            VehicleRecord vrec = PoliceData.GetOrCreateVehicleRecord(v);
            PoliceData.LastInspectedVehicle = vrec;
            vrec.Searched = true;

            Ped player = Game.Player.Character;
            if (!player.IsInVehicle() && LoadAnimDict("mini@repair", 300))
            {
                Function.Call(Hash.TASK_TURN_PED_TO_FACE_ENTITY, player.Handle, v.Handle, 800);
                Function.Call(Hash.TASK_PLAY_ANIM, player.Handle, "mini@repair", "fixing_a_ped",
                    8.0f, -8.0f, 2000, 48, 0f, false, false, false);
                _officerAnimEndMs = Game.GameTime + 2100;
            }

            PoliceData.Notify("~b~[Vehicle Search]~w~ Searching " + vrec.ModelName + " [" + vrec.Plate + "]...");
            if (vrec.FoundItems.Count == 0)
            {
                PoliceData.Notify("~g~Vehicle clear.~w~ Nothing suspicious found.");
                return;
            }
            foreach (EvidenceItem item in vrec.FoundItems)
            {
                string tag = item.IsIllegal ? "~r~[CONTRABAND]~w~ " : "~g~[Item]~w~ ";
                PoliceData.Notify(tag + item.Name + " (" + item.FoundLocation + ")");
                if ((item.IsIllegal || item.IsNarcotic) && !PoliceData.TrunkEvidenceLocker.Contains(item))
                    PoliceData.TrunkEvidenceLocker.Add(item);
            }
        }

        public static void FieldTestEvidence()
        {
            int tested = 0;
            foreach (EvidenceItem item in PoliceData.TrunkEvidenceLocker)
            {
                if (item.IsNarcotic && !item.FieldTested)
                {
                    item.FieldTested = true;
                    tested++;
                    string result = item.ActualSubstance == NarcoticType.Prescription
                        ? "~g~Negative (Valid Prescription)"
                        : "~r~POSITIVE for " + item.ActualSubstance.ToString().ToUpper();
                    PoliceData.Notify("~b~[Field Test]~w~ " + item.Name + " -> " + result);
                }
            }
            if (tested == 0)
                PoliceData.Notify("~y~No untested narcotics in evidence locker.");
        }

        public static void BookSuspectIntoJail(Ped p)
        {
            if (p == null || !p.Exists()) return;
            PedRecord rec = PoliceData.GetOrCreatePedRecord(p);
            CuffedPeds.Remove(p.Handle);
            if (EscortedPed == p) EscortedPed = null;

            bool hasReport = false;
            foreach (CaseReport r in PoliceData.Reports)
            {
                if (r.SubjectName == rec.FullName && r.Outcome == ReportOutcome.Arrest)
                {
                    hasReport = true;
                    break;
                }
            }
            if (!hasReport)
            {
                List<ChargeDef> autoCharges = new List<ChargeDef>();
                autoCharges.Add(PoliceData.PenalCode[15]);
                if (rec.License != LicenseStatus.Valid) autoCharges.Add(PoliceData.PenalCode[3]);
                PoliceData.FileReport(new CaseReport
                {
                    OfficerName = PoliceData.OfficerName,
                    SubjectName = rec.FullName,
                    SubjectDOB = rec.DOB,
                    Location = PoliceData.GetStreetName(p.Position),
                    Outcome = ReportOutcome.Arrest,
                    Charges = autoCharges,
                    Narrative = "Subject booked into county jail by " + PoliceData.OfficerName + "."
                });
            }

            PlayRadioAnim();
            p.Delete();
            PoliceData.Notify("~g~[JAIL BOOKING]~w~ " + rec.FullName + " booked & synced to Court Docket.");
        }

        public static NativeMenu BuildMenu(ObjectPool pool)
        {
            NativeMenu menu = new NativeMenu("Suspect & Evidence", "Policing & Animations");
            pool.Add(menu);

            NativeItem stopItem = new NativeItem("Stop Ped / Hands Up", "Freeze nearest ped.");
            stopItem.Activated += (s, e) =>
            {
                Ped t = FindNearestInteractablePed(8f);
                if (t != null) StopPed(t);
                else PoliceData.Notify("~y~No ped nearby.");
            };
            menu.Add(stopItem);

            NativeItem askIdItem = new NativeItem("Ask for ID (Photo Card)", "Shows live mugshot License card.");
            askIdItem.Activated += (s, e) =>
            {
                Ped t = FindNearestInteractablePed(5f);
                if (t != null) AskForPedID(t);
                else PoliceData.Notify("~y~Stand closer to suspect.");
            };
            menu.Add(askIdItem);

            NativeItem kneelItem = new NativeItem("Order Suspect to Kneel", "Hands behind head on knees.");
            kneelItem.Activated += (s, e) =>
            {
                Ped t = FindNearestInteractablePed(6f);
                if (t != null) KneelSuspect(t);
                else PoliceData.Notify("~y~No ped nearby.");
            };
            menu.Add(kneelItem);

            NativeItem cuffItem = new NativeItem("Handcuff / Uncuff (Animated)", "Full paired cuffing animation.");
            cuffItem.Activated += (s, e) =>
            {
                Ped t = FindNearestInteractablePed(4.5f);
                if (t != null) ToggleCuffPed(t);
                else PoliceData.Notify("~y~Stand closer to suspect.");
            };
            menu.Add(cuffItem);

            NativeItem escortItem = new NativeItem("Grab / Release Escort", "Walk cuffed suspect beside you.");
            escortItem.Activated += (s, e) =>
            {
                Ped t = EscortedPed != null ? EscortedPed : FindNearestInteractablePed(4.5f);
                if (t != null) ToggleEscort(t);
            };
            menu.Add(escortItem);

            NativeItem seatItem = new NativeItem("Load into Cruiser (Animated)", "Opens door, walks in & closes door.");
            seatItem.Activated += (s, e) =>
            {
                Ped t = EscortedPed != null ? EscortedPed : FindNearestInteractablePed(5.5f);
                if (t != null) PutInCruiser(t);
            };
            menu.Add(seatItem);

            NativeItem searchPedItem = new NativeItem("Pat-Down / Search (Animated)", "Searches pockets & logs contraband.");
            searchPedItem.Activated += (s, e) =>
            {
                Ped t = FindNearestInteractablePed(4.5f);
                if (t != null) SearchPed(t);
                else PoliceData.Notify("~y~No suspect nearby.");
            };
            menu.Add(searchPedItem);

            NativeItem partnerSearchItem = new NativeItem("Partner: Search Suspect", "Deputy Van searches & logs items.");
            partnerSearchItem.Activated += (s, e) =>
            {
                Ped t = FindNearestInteractablePed(7f);
                if (t != null) PartnerAndBackup.PartnerSearchSuspect(t);
            };
            menu.Add(partnerSearchItem);

            NativeItem searchVehItem = new NativeItem("Search Nearest Vehicle", "Search closest car for contraband.");
            searchVehItem.Activated += (s, e) =>
            {
                Vehicle[] vehs = World.GetNearbyVehicles(Game.Player.Character.Position, 6f);
                Vehicle target = null;
                foreach (Vehicle v in vehs)
                {
                    if (v != null && v.Exists() && v.ClassType != VehicleClass.Emergency) { target = v; break; }
                }
                SearchVehicle(target);
            };
            menu.Add(searchVehItem);

            NativeItem fieldTestItem = new NativeItem("Narcotics Field Test Kit", "Test seized items for Fentanyl/Meth.");
            fieldTestItem.Activated += (s, e) => FieldTestEvidence();
            menu.Add(fieldTestItem);

            NativeItem bookItem = new NativeItem("Book Suspect at Station", "Finalize jail booking.");
            bookItem.Activated += (s, e) =>
            {
                Ped t = EscortedPed != null ? EscortedPed : FindNearestInteractablePed(6f);
                if (t != null && IsCuffed(t)) BookSuspectIntoJail(t);
                else PoliceData.Notify("~y~No cuffed suspect ready to book.");
            };
            menu.Add(bookItem);

            return menu;
        }
    }
}
