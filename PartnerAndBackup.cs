using System;
using System.Collections.Generic;
using GTA;
using GTA.Math;
using GTA.Native;
using LemonUI;
using LemonUI.Menus;

namespace BlueLineLSPDFR
{
    public enum ServiceRole { PatrolBackup, EMS, FireDept, Coroner, TowTruck, Transport }

    public class DispatchedUnit
    {
        public ServiceRole Role;
        public Vehicle Veh;
        public Ped CrewPed;
        public Entity TargetEntity;
        public Blip UnitBlip;
        public bool Arrived;
        public int SpawnTime;
    }

    public static class PartnerAndBackup
    {
        public static Ped PartnerPed = null;
        public static Blip PartnerBlip = null;
        public static bool PartnerWaiting = false;
        private static int _lastPartnerTick = 0;

        public static readonly List<DispatchedUnit> ActiveUnits = new List<DispatchedUnit>();

        public static void SpawnPartner()
        {
            DismissPartner();
            Ped player = Game.Player.Character;
            Vector3 spawnPos = player.Position - player.RightVector * 2.2f;
            PartnerPed = PoliceData.SpawnCopPed(spawnPos, player.Heading);
            if (PartnerPed == null || !PartnerPed.Exists()) return;

            PartnerPed.IsPersistent = true;
            PartnerPed.Weapons.Give(WeaponHash.CarbineRifle, 180, false, true);
            PartnerBlip = PartnerPed.AddBlip();
            PartnerBlip.Color = BlipColor.Blue;
            PartnerBlip.Scale = 0.7f;
            PartnerBlip.Name = "Partner: Deputy Van";

            PartnerWaiting = false;
            PoliceData.Notify("~b~[Partner]~w~ Deputy Van Wilder is 10-41 with you.");
        }

        public static void DismissPartner()
        {
            if (PartnerBlip != null && PartnerBlip.Exists()) PartnerBlip.Delete();
            PartnerBlip = null;
            if (PartnerPed != null && PartnerPed.Exists()) PartnerPed.Delete();
            PartnerPed = null;
        }

        public static void PartnerHandleStop()
        {
            if (PartnerPed == null || !PartnerPed.Exists())
            {
                PoliceData.Notify("~y~Spawn your partner first from Backup & Units.");
                return;
            }
            if (TrafficStopAndALPR.TargetVehicle == null || !TrafficStopAndALPR.TargetVehicle.Exists())
            {
                PoliceData.Notify("~y~No active traffic stop to hand off.");
                return;
            }
            PartnerWaiting = false;
            Vector3 windowPos = TrafficStopAndALPR.TargetVehicle.Position + TrafficStopAndALPR.TargetVehicle.RightVector * 1.9f;
            if (PartnerPed.IsInVehicle()) PartnerPed.Task.LeaveVehicle(LeaveVehicleFlags.LeaveDoorOpen);
            Function.Call(Hash.TASK_GO_TO_COORD_ANY_MEANS, PartnerPed.Handle, windowPos.X, windowPos.Y, windowPos.Z, 2.0f, 0, false, 786603, 0f);
            TrafficStopAndALPR.AskForIDAndExplain();
            PoliceData.Notify("~b~[Deputy Van]~w~ \"I've got the passenger side, Sergeant.\"");
        }

        public static void PartnerSearchSuspect(Ped target)
        {
            if (PartnerPed == null || !PartnerPed.Exists())
            {
                PoliceData.Notify("~y~Spawn your partner first.");
                return;
            }
            if (target == null || !target.Exists()) return;

            if (PartnerPed.IsInVehicle()) PartnerPed.Task.LeaveVehicle(LeaveVehicleFlags.LeaveDoorOpen);
            Function.Call(Hash.TASK_GO_TO_COORD_ANY_MEANS, PartnerPed.Handle, target.Position.X, target.Position.Y, target.Position.Z, 2.2f, 0, false, 786603, 0f);
            SuspectAndEvidence.SearchPed(target);
            PoliceData.Notify("~b~[Deputy Van]~w~ \"Checked their pockets and logged anything illegal, Sarge.\"");
        }

        public static void PartnerWriteReport()
        {
            if (PartnerPed == null || !PartnerPed.Exists())
            {
                PoliceData.Notify("~y~Spawn your partner first.");
                return;
            }
            PedRecord rec = PoliceData.LastInspectedPed;
            if (rec == null)
            {
                PoliceData.Notify("~y~No suspect inspected yet to write a report on.");
                return;
            }

            List<ChargeDef> charges = new List<ChargeDef>();
            if (rec.License != LicenseStatus.Valid) charges.Add(PoliceData.PenalCode[3]);
            if (rec.IsArmed && rec.WeaponPermit == "None") charges.Add(PoliceData.PenalCode[12]);
            foreach (EvidenceItem item in rec.FoundItems)
            {
                if (item.IsNarcotic && item.ActualSubstance != NarcoticType.Prescription)
                {
                    charges.Add(rec.IsArmed ? PoliceData.PenalCode[14] : PoliceData.PenalCode[13]);
                    break;
                }
            }
            if (TrafficStopAndALPR.State == StopState.Pursuit || PoliceData.LastPursuitSummary.Contains("Pursuit"))
                charges.Add(PoliceData.PenalCode[7]);
            if (charges.Count == 0) charges.Add(PoliceData.PenalCode[15]);

            string narrative = string.Format(
                "UNIT REPORT BY DEPUTY VAN WILDER: Assisted {0} on scene at {1}. Subject {2} (DOB {3}) was detained and searched. " +
                "Records check indicated license status: {4}, warrant status: {5}. All seized evidence logged to Vulcan MDT.",
                PoliceData.OfficerName, PoliceData.GetStreetName(Game.Player.Character.Position),
                rec.FullName, rec.DOB, rec.License, rec.HasWarrant ? rec.WarrantReason : "Clear");

            PoliceData.FileReport(new CaseReport
            {
                OfficerName = "Deputy Van Wilder",
                SubjectName = rec.FullName,
                SubjectDOB = rec.DOB,
                Location = PoliceData.GetStreetName(Game.Player.Character.Position),
                Outcome = ReportOutcome.Arrest,
                Charges = charges,
                TaggedEvidence = new List<EvidenceItem>(rec.FoundItems),
                Narrative = narrative
            });
            PoliceData.Notify("~g~[Deputy Van]~w~ \"Report filed in Vulcan MDT for " + rec.FullName + ".\"");
        }

        public static void DispatchService(ServiceRole role, int codeLevel = 3)
        {
            Ped player = Game.Player.Character;
            Vehicle cruiser = DutyAndTrunk.GetPlayerPatrolVehicle();
            Vector3 refPos = (cruiser != null && cruiser.Exists()) ? cruiser.Position : player.Position;
            Vector3 refFwd = (cruiser != null && cruiser.Exists()) ? cruiser.ForwardVector : player.ForwardVector;

            // Spawn along the road behind the player facing the same direction
            Vector3 spawnProbe = refPos - refFwd * 60f;
            OutputArgument sPos = new OutputArgument();
            OutputArgument sHdg = new OutputArgument();
            Vector3 roadSpawn;
            float roadHeading;
            if (Function.Call<bool>(Hash.GET_CLOSEST_VEHICLE_NODE_WITH_HEADING, spawnProbe.X, spawnProbe.Y, spawnProbe.Z, sPos, sHdg, 1, 3.0f, 0))
            {
                roadSpawn = sPos.GetResult<Vector3>();
                roadHeading = sHdg.GetResult<float>();
                double rad = roadHeading * (Math.PI / 180.0);
                Vector3 nodeFwd = new Vector3(-(float)Math.Sin(rad), (float)Math.Cos(rad), 0f);
                if (Vector3.Dot(refFwd, nodeFwd) < 0f) roadHeading = (roadHeading + 180f) % 360f;
            }
            else
            {
                roadSpawn = refPos - refFwd * 45f;
                roadHeading = player.Heading;
            }

            VehicleHash vHash = VehicleHash.Sheriff;
            PedHash pHash = PedHash.Sheriff01SMY;
            BlipColor bColor = BlipColor.Blue;
            string name = "Backup Unit";

            if (role == ServiceRole.EMS)
            {
                vHash = VehicleHash.Ambulance;
                pHash = PedHash.Paramedic01SMM;
                bColor = BlipColor.Green;
                name = "EMS Medic";
            }
            else if (role == ServiceRole.FireDept)
            {
                vHash = VehicleHash.FireTruck;
                pHash = PedHash.Fireman01SMY;
                bColor = BlipColor.Red;
                name = "Fire Engine";
            }
            else if (role == ServiceRole.Coroner)
            {
                vHash = VehicleHash.Speedo;
                pHash = PedHash.Doctor01SMM;
                bColor = BlipColor.White;
                name = "Coroner / ME";
            }
            else if (role == ServiceRole.TowTruck)
            {
                vHash = VehicleHash.Flatbed;
                pHash = PedHash.Trucker01SMM;
                bColor = BlipColor.Yellow;
                name = "Flatbed Tow";
            }
            else if (role == ServiceRole.Transport)
            {
                vHash = VehicleHash.Police3;
                pHash = PedHash.Cop01SMY;
                bColor = BlipColor.Blue;
                name = "Prisoner Transport";
            }

            Model vm = new Model(vHash);
            Model pm = new Model(pHash);
            vm.Request(600);
            pm.Request(600);

            Vehicle veh = World.CreateVehicle(vm, roadSpawn, roadHeading);
            if (veh == null || !veh.Exists()) return;
            veh.IsPersistent = true;
            if (codeLevel >= 2) veh.IsSirenActive = true;

            Ped driver = World.CreatePed(pm, roadSpawn + new Vector3(1f, 0f, 0f), roadHeading);
            if (driver == null || !driver.Exists()) { veh.Delete(); return; }
            driver.IsPersistent = true;
            driver.SetIntoVehicle(veh, VehicleSeat.Driver);
            if (role == ServiceRole.PatrolBackup || role == ServiceRole.Transport)
            {
                PoliceData.SetAsCop(driver);
                driver.Weapons.Give(WeaponHash.CarbineRifle, 120, false, true);
            }

            Entity targetEnt = FindTargetForService(role);
            // Stage neatly inline BEHIND the player's cruiser (never sideways across the street!)
            Vector3 stagePos = (targetEnt != null && targetEnt.Exists())
                ? targetEnt.Position - refFwd * 10f
                : refPos - refFwd * 11f;

            Function.Call(Hash.TASK_VEHICLE_PARK, driver.Handle, veh.Handle,
                stagePos.X, stagePos.Y, stagePos.Z, roadHeading, 0, 12f, true);

            Blip b = veh.AddBlip();
            b.Color = bColor;
            b.Scale = 0.75f;
            b.Name = name;

            ActiveUnits.Add(new DispatchedUnit
            {
                Role = role,
                Veh = veh,
                CrewPed = driver,
                TargetEntity = targetEnt,
                UnitBlip = b,
                Arrived = false,
                SpawnTime = Game.GameTime
            });

            PoliceData.PlayRadioBeep();
            PoliceData.Notify("~b~[DISPATCH]~w~ " + name + " en route Code " + codeLevel + ".");
        }

        private static Entity FindTargetForService(ServiceRole role)
        {
            Ped player = Game.Player.Character;
            if (role == ServiceRole.TowTruck)
            {
                if (TrafficStopAndALPR.TargetVehicle != null && TrafficStopAndALPR.TargetVehicle.Exists())
                    return TrafficStopAndALPR.TargetVehicle;
                foreach (Vehicle v in World.GetNearbyVehicles(player.Position, 40f))
                {
                    if (v != null && v.Exists() && v.ClassType != VehicleClass.Emergency && (v.Driver == null || !v.Driver.Exists() || v.Driver.IsDead))
                        return v;
                }
            }
            else if (role == ServiceRole.Coroner || role == ServiceRole.EMS)
            {
                foreach (Ped p in World.GetNearbyPeds(player.Position, 45f))
                {
                    if (p != null && p.Exists() && p != player && p.IsDead) return p;
                }
            }
            else if (role == ServiceRole.Transport)
            {
                foreach (Ped p in World.GetNearbyPeds(player.Position, 35f))
                {
                    if (p != null && p.Exists() && SuspectAndEvidence.IsCuffed(p)) return p;
                }
            }
            else if (role == ServiceRole.FireDept)
            {
                foreach (Vehicle v in World.GetNearbyVehicles(player.Position, 45f))
                {
                    if (v != null && v.Exists() && v.IsOnFire) return v;
                }
            }
            return null;
        }

        public static void NudgeStuckTowTruck()
        {
            int nudged = 0;
            foreach (DispatchedUnit u in ActiveUnits)
            {
                if (u.Role == ServiceRole.TowTruck && u.Veh != null && u.Veh.Exists())
                {
                    u.Veh.Position += Vector3.WorldUp * 0.5f + u.Veh.ForwardVector * 3.0f;
                    nudged++;
                }
            }
            PoliceData.Notify(nudged > 0 ? "~y~Tow truck nudged forward." : "~y~No active tow truck to nudge.");
        }

        public static void TickSlow()
        {
            if (PartnerPed != null && PartnerPed.Exists())
            {
                if (PartnerPed.IsDead)
                {
                    PoliceData.Notify("~r~Deputy Van is down! Calling EMS!");
                    DismissPartner();
                }
                else if (Game.GameTime - _lastPartnerTick > 650 && !PartnerWaiting)
                {
                    _lastPartnerTick = Game.GameTime;
                    Ped player = Game.Player.Character;

                    if (player.IsInVehicle() && player.CurrentVehicle != null && player.CurrentVehicle.Exists())
                    {
                        Vehicle pv = player.CurrentVehicle;
                        if (!PartnerPed.IsInVehicle(pv) && PartnerPed.Position.DistanceTo(pv.Position) < 40f)
                        {
                            Function.Call(Hash.TASK_ENTER_VEHICLE, PartnerPed.Handle, pv.Handle, 8000, 0, 2.0f, 1, 0);
                        }
                    }
                    else
                    {
                        if (PartnerPed.IsInVehicle())
                        {
                            PartnerPed.Task.LeaveVehicle(LeaveVehicleFlags.LeaveDoorOpen);
                        }
                        else if (!PartnerPed.IsInCombat && PartnerPed.Position.DistanceTo(player.Position) > 4.0f)
                        {
                            if (PartnerPed.Position.DistanceTo(player.Position) > 45f)
                            {
                                PartnerPed.Position = player.Position - player.ForwardVector * 2.5f;
                            }
                            else
                            {
                                Function.Call(Hash.TASK_FOLLOW_TO_OFFSET_OF_ENTITY, PartnerPed.Handle, player.Handle,
                                    -1.2f, -1.5f, 0f, 2.2f, -1, 1.5f, true);
                            }
                        }
                    }
                }
            }

            Ped me = Game.Player.Character;
            for (int i = ActiveUnits.Count - 1; i >= 0; i--)
            {
                DispatchedUnit u = ActiveUnits[i];
                if (u.Veh == null || !u.Veh.Exists() || u.CrewPed == null || !u.CrewPed.Exists())
                {
                    if (u.UnitBlip != null && u.UnitBlip.Exists()) u.UnitBlip.Delete();
                    ActiveUnits.RemoveAt(i);
                    continue;
                }

                Vector3 goal = (u.TargetEntity != null && u.TargetEntity.Exists()) ? u.TargetEntity.Position : me.Position;
                float dist = u.Veh.Position.DistanceTo(goal);

                if (!u.Arrived && (dist < 18f || (Game.GameTime - u.SpawnTime > 22000 && dist < 32f)))
                {
                    u.Arrived = true;
                    u.Veh.IsSirenActive = false;
                    u.CrewPed.Task.LeaveVehicle(LeaveVehicleFlags.LeaveDoorOpen);
                    ExecuteServiceArrival(u);
                }
                else if (u.Arrived && Game.GameTime - u.SpawnTime > 38000 && u.Role != ServiceRole.PatrolBackup)
                {
                    if (u.UnitBlip != null && u.UnitBlip.Exists()) u.UnitBlip.Delete();
                    u.CrewPed.Delete();
                    u.Veh.Delete();
                    ActiveUnits.RemoveAt(i);
                }
            }
        }

        private static void ExecuteServiceArrival(DispatchedUnit u)
        {
            if (u.Role == ServiceRole.TowTruck)
            {
                Vehicle tv = u.TargetEntity as Vehicle;
                if (tv != null && tv.Exists())
                {
                    tv.Delete();
                    PoliceData.Notify("~y~[Tow Service]~w~ Impounded & cleared vehicle from scene.");
                }
            }
            else if (u.Role == ServiceRole.Coroner)
            {
                Ped dp = u.TargetEntity as Ped;
                if (dp != null && dp.Exists())
                {
                    PedRecord rec = PoliceData.GetOrCreatePedRecord(dp);
                    dp.Delete();
                    PoliceData.Notify("~w~[Coroner]~w~ Recovered body (" + rec.FullName + "). Autopsy logged.");
                }
            }
            else if (u.Role == ServiceRole.EMS)
            {
                Ped ep = u.TargetEntity as Ped;
                if (ep != null && ep.Exists() && ep.IsDead)
                {
                    ep.Resurrect();
                    ep.Health = 120;
                    PoliceData.Notify("~g~[EMS Medic]~w~ Subject stabilized & revived on scene.");
                }
            }
            else if (u.Role == ServiceRole.FireDept)
            {
                Vehicle fv = u.TargetEntity as Vehicle;
                if (fv != null && fv.Exists())
                {
                    Function.Call(Hash.STOP_ENTITY_FIRE, fv.Handle);
                    PoliceData.Notify("~r~[SAFD]~w~ Vehicle fire extinguished.");
                }
            }
            else if (u.Role == ServiceRole.Transport)
            {
                Ped tp = u.TargetEntity as Ped;
                if (tp != null && tp.Exists())
                {
                    SuspectAndEvidence.BookSuspectIntoJail(tp);
                }
            }
            else if (u.Role == ServiceRole.PatrolBackup)
            {
                u.CrewPed.BlockPermanentEvents = false;
                Vector3 watchSpot = Game.Player.Character.Position - Game.Player.Character.ForwardVector * 3.5f + Game.Player.Character.RightVector * 2.2f;
                Function.Call(Hash.TASK_GO_TO_COORD_ANY_MEANS, u.CrewPed.Handle, watchSpot.X, watchSpot.Y, watchSpot.Z, 1.5f, 0, false, 786603, 0f);
                PoliceData.Notify("~b~[Backup]~w~ Unit staged behind your cruiser.");
            }
        }

        public static void DismissAllBackup()
        {
            foreach (DispatchedUnit u in ActiveUnits)
            {
                if (u.UnitBlip != null && u.UnitBlip.Exists()) u.UnitBlip.Delete();
                if (u.CrewPed != null && u.CrewPed.Exists()) u.CrewPed.MarkAsNoLongerNeeded();
                if (u.Veh != null && u.Veh.Exists()) u.Veh.MarkAsNoLongerNeeded();
            }
            ActiveUnits.Clear();
            PoliceData.Notify("~b~[DISPATCH]~w~ All backup units cleared from scene.");
        }

        public static NativeMenu BuildMenu(ObjectPool pool)
        {
            NativeMenu menu = new NativeMenu("Backup & Units", "Partner & Dispatch Controls");
            pool.Add(menu);

            NativeItem spawnPartner = new NativeItem("Partner: Spawn Deputy Van", "Spawns your AI partner in full gear.");
            spawnPartner.Activated += (s, e) => SpawnPartner();
            menu.Add(spawnPartner);

            NativeCheckboxItem waitPartner = new NativeCheckboxItem("Partner: Hold / Wait Here", "Pause partner following.", PartnerWaiting);
            waitPartner.CheckboxChanged += (s, e) => PartnerWaiting = waitPartner.Checked;
            menu.Add(waitPartner);

            NativeItem writeRep = new NativeItem("Partner: Write MDT Report", "Deputy Van files arrest report.");
            writeRep.Activated += (s, e) => PartnerWriteReport();
            menu.Add(writeRep);

            NativeItem dismissPartner = new NativeItem("Partner: Dismiss", "Send partner off shift.");
            dismissPartner.Activated += (s, e) => DismissPartner();
            menu.Add(dismissPartner);

            NativeItem callBackup = new NativeItem("Backup: Patrol Unit (Code 3)", "Stages behind your cruiser.");
            callBackup.Activated += (s, e) => DispatchService(ServiceRole.PatrolBackup, 3);
            menu.Add(callBackup);

            NativeItem callEms = new NativeItem("Service: EMS Paramedics", "Send ambulance to treat/revive peds.");
            callEms.Activated += (s, e) => DispatchService(ServiceRole.EMS, 3);
            menu.Add(callEms);

            NativeItem callFire = new NativeItem("Service: Fire Engine (SAFD)", "Extinguish vehicle fires.");
            callFire.Activated += (s, e) => DispatchService(ServiceRole.FireDept, 3);
            menu.Add(callFire);

            NativeItem callCoroner = new NativeItem("Service: Coroner / ME", "Recover DOA bodies from scene.");
            callCoroner.Activated += (s, e) => DispatchService(ServiceRole.Coroner, 1);
            menu.Add(callCoroner);

            NativeItem callTow = new NativeItem("Service: Flatbed Tow Truck", "Impound stopped/abandoned car.");
            callTow.Activated += (s, e) => DispatchService(ServiceRole.TowTruck, 1);
            menu.Add(callTow);

            NativeItem nudgeTow = new NativeItem("Tow Failsafe: Nudge Truck", "Unstick tow AI if caught.");
            nudgeTow.Activated += (s, e) => NudgeStuckTowTruck();
            menu.Add(nudgeTow);

            NativeItem callTransport = new NativeItem("Service: Prisoner Transport", "Picks up cuffed suspect & books.");
            callTransport.Activated += (s, e) => DispatchService(ServiceRole.Transport, 2);
            menu.Add(callTransport);

            NativeListItem<string> trafficCtrl = new NativeListItem<string>("Traffic Control", "Adjust nearby traffic speed.",
                new string[] { "Resume Normal", "Slow Traffic", "Stop Traffic" });
            trafficCtrl.Activated += (s, e) =>
            {
                if (trafficCtrl.SelectedIndex == 0) PoliceData.TrafficDensityOverride = -1f;
                else if (trafficCtrl.SelectedIndex == 1) PoliceData.TrafficDensityOverride = 0.25f;
                else PoliceData.TrafficDensityOverride = 0.0f;
                PoliceData.Notify("~b~Traffic Control:~w~ " + trafficCtrl.SelectedItem);
            };
            menu.Add(trafficCtrl);

            NativeItem clearUnits = new NativeItem("Clear All Backup Units", "Dismiss responding AI units.");
            clearUnits.Activated += (s, e) => DismissAllBackup();
            menu.Add(clearUnits);

            return menu;
        }
    }
}
