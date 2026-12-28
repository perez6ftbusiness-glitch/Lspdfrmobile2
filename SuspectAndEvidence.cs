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

        public static bool IsCuffed(Ped p)
        {
            return p != null && p.Exists() && CuffedPeds.Contains(p.Handle);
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
                        Vector3 followSpot = player.Position - player.ForwardVector * 1.1f + player.RightVector * 0.45f;
                        if (EscortedPed.Position.DistanceTo(followSpot) > 1.3f)
                        {
                            Function.Call(Hash.TASK_FOLLOW_TO_OFFSET_OF_ENTITY, EscortedPed.Handle, player.Handle,
                                0.45f, -1.1f, 0f, 1.5f, -1, 0.8f, true);
                        }
                    }
                }
            }

            // Automatic Station Jail Drop-Off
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
            Function.Call(Hash.TASK_HANDS_UP, p.Handle, 25000, Game.Player.Character.Handle, -1, false);
            PoliceData.Subtitle("~b~Officer:~w~ Stop right there! Keep your hands up!");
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
                p.Task.ClearAll();
                if (EscortedPed == p) EscortedPed = null;
                PoliceData.Notify("~y~Suspect uncuffed:~w~ " + rec.FullName);
            }
            else
            {
                CuffedPeds.Add(p.Handle);
                p.BlockPermanentEvents = true;
                p.Weapons.RemoveAll();
                Function.Call(Hash.CLEAR_PED_TASKS_IMMEDIATELY, p.Handle);
                Function.Call(Hash.SET_ENABLE_HANDCUFFS, p.Handle, true);
                Function.Call(Hash.REQUEST_ANIM_DICT, "mp_arresting");
                Script.Wait(100);
                Function.Call(Hash.TASK_PLAY_ANIM, p.Handle, "mp_arresting", "idle", 8.0f, -8.0f, -1, 49, 0, false, false, false);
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
                p.Task.ClearAll();
                Function.Call(Hash.TASK_PLAY_ANIM, p.Handle, "mp_arresting", "idle", 8.0f, -8.0f, -1, 49, 0, false, false, false);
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
            if (p == null || !p.Exists() || !IsCuffed(p)) return;
            Vehicle cruiser = DutyAndTrunk.GetPlayerPatrolVehicle();
            if (cruiser == null || !cruiser.Exists())
            {
                PoliceData.Notify("~y~No patrol vehicle nearby.");
                return;
            }
            EscortedPed = null;
            VehicleSeat seat = cruiser.IsSeatFree(VehicleSeat.RightRear) ? VehicleSeat.RightRear : VehicleSeat.LeftRear;
            p.SetIntoVehicle(cruiser, seat);
            PoliceData.Notify("~g~Suspect placed in rear of cruiser.");
        }

        public static void SearchPed(Ped p)
        {
            if (p == null || !p.Exists()) return;
            PedRecord rec = PoliceData.GetOrCreatePedRecord(p);
            PoliceData.LastInspectedPed = rec;
            rec.Searched = true;

            PoliceData.Notify("~b~[Pat-Down]~w~ Searching " + rec.FullName + " (" + rec.DOB + ")...");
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

            p.Delete();
            PoliceData.Notify("~g~[JAIL BOOKING]~w~ " + rec.FullName + " booked & synced to Court Docket.");
        }

        public static NativeMenu BuildMenu(ObjectPool pool)
        {
            NativeMenu menu = new NativeMenu("Suspect & Evidence", "Policing & Field Tests");
            pool.Add(menu);

            NativeItem stopItem = new NativeItem("Order Nearby Ped to Stop / Hands Up", "Freeze nearest ped and verify ID.");
            stopItem.Activated += (s, e) =>
            {
                Ped t = FindNearestInteractablePed(8f);
                if (t != null) StopPed(t);
                else PoliceData.Notify("~y~No ped nearby.");
            };
            menu.Add(stopItem);

            NativeItem cuffItem = new NativeItem("Handcuff / Uncuff Suspect", "Restrain or release nearest suspect.");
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

            NativeItem seatItem = new NativeItem("Place Suspect in Cruiser Rear Seat", "Load cuffed suspect into back of patrol car.");
            seatItem.Activated += (s, e) =>
            {
                Ped t = EscortedPed != null ? EscortedPed : FindNearestInteractablePed(5f);
                if (t != null) PutInCruiser(t);
            };
            menu.Add(seatItem);

            NativeItem searchPedItem = new NativeItem("Pat-Down / Search Suspect", "Inspect pockets & confiscate weapons/drugs.");
            searchPedItem.Activated += (s, e) =>
            {
                Ped t = FindNearestInteractablePed(4.5f);
                if (t != null) SearchPed(t);
                else PoliceData.Notify("~y~No suspect nearby to search.");
            };
            menu.Add(searchPedItem);

            NativeItem partnerSearchItem = new NativeItem("Partner: Search Nearest Suspect", "Order Deputy Van to search & report items.");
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

            NativeItem fieldTestItem = new NativeItem("Narcotics Field Test Kit", "Test seized baggies/tablets for Fentanyl/Meth.");
            fieldTestItem.Activated += (s, e) => FieldTestEvidence();
            menu.Add(fieldTestItem);

            NativeItem bookItem = new NativeItem("Book Nearest / Escorted Suspect at Station", "Finalize booking when at any Police Station.");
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
