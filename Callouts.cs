using System;
using System.Collections.Generic;
using GTA;
using GTA.Math;
using GTA.Native;
using LemonUI;
using LemonUI.Menus;

namespace BlueLineLSPDFR
{
    public enum CalloutType
    {
        None,
        ArmedRobbery,
        StolenSupercar,
        ShotsFired,
        NarcoticsDeal,
        DrunkDriver,
        StolenArmoredTruck,
        DomesticDisturbance,
        PorchPirate,
        SovereignCitizen,
        WelfareCheck,
        Shoplifting,
        SuspiciousPerson,
        PersonWithWeapon,
        HitAndRun
    }

    public enum PedMood { Calm, Nervous, Defensive, Intoxicated, Panicked, Hostile }

    public static class Callouts
    {
        public static bool AutoCalloutsEnabled = true;
        public static int IntervalPreset = 0;

        public static CalloutType ActiveType = CalloutType.None;
        public static CalloutType PendingType = CalloutType.None;
        public static Vector3 CallLocation = Vector3.Zero;
        public static string CallTitle = "None";
        public static string CallDetails = "No active call.";
        public static string CallTenCode = "";
        public static int CallPriority = 2;
        public static string CallIncidentId = "";
        public static Blip CallBlip = null;

        public static readonly List<Ped> CallSuspects = new List<Ped>();
        public static readonly List<Ped> CallWitnesses = new List<Ped>();
        public static readonly List<Vehicle> CallVehicles = new List<Vehicle>();
        private static readonly List<Blip> _suspectBlips = new List<Blip>();
        private static readonly List<Blip> _witnessBlips = new List<Blip>();

        private static PedMood _suspectMood = PedMood.Nervous;
        private static int _suspectTalkStage = 0;
        private static int _witnessTalkStage = 0;
        private static int _outcomeRoll = 0;
        private static bool _calloutEscalated = false;
        private static bool _welfareIsDoa = false;
        private static bool _welfareIsMedical = false;
        private static bool _weaponDropped = false;
        private static string _witnessStory = "";
        private static string _suspectIntroLine = "";
        private static string _suspectFollowLine = "";
        private static string _suspectConfrontLine = "";
        private static string _suspectDeEscLine = "";

        private static int _nextAutoCallTime = 0;
        private static int _pendingExpireMs = 0;
        private static bool _sceneSpawned = false;

        private static int _secondToneAtMs = 0;
        private static bool _secondToneIsCode3 = false;

        private static readonly string[] CalloutMenuLabels =
        {
            "Armed Robbery (10-31)",
            "Stolen Supercar (10-851)",
            "Shots Fired (10-71 / Code 99)",
            "Narcotics Deal (11-350)",
            "DUI Drunk Driver (10-55)",
            "Stolen Armored Truck (10-99)",
            "Domestic Disturbance (10-16)",
            "Porch Pirate / Theft (484)",
            "Sovereign Citizen Stop (10-15)",
            "Welfare Check (10-56)",
            "Shoplifting / Retail (459.5)",
            "Suspicious Person (10-37)",
            "Person With Knife/Weapon (417)",
            "Hit & Run Investigation (20002)"
        };

        private static int ComputeNextDelayMs()
        {
            if (IntervalPreset == 1) return PoliceData.Rng.Next(45000, 90000);
            if (IntervalPreset == 2) return PoliceData.Rng.Next(180000, 300000);
            return PoliceData.Rng.Next(90000, 180000);
        }

        private static bool LoadAnim(string dict, int maxWaitMs = 280)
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

        private static void PlayTalkAnim(Ped p)
        {
            if (p == null || !p.Exists() || p.IsDead || SuspectAndEvidence.IsCuffed(p)) return;
            Function.Call(Hash.TASK_TURN_PED_TO_FACE_ENTITY, p.Handle, Game.Player.Character.Handle, 900);
            if (LoadAnim("gestures@m@standing@casual", 220))
                Function.Call(Hash.TASK_PLAY_ANIM, p.Handle, "gestures@m@standing@casual", "gesture_hand_left",
                    6.0f, -6.0f, 1600, 48, 0f, false, false, false);
        }

        private static Ped GetClosestCallPed(List<Ped> list, float maxRange)
        {
            Ped me = Game.Player.Character;
            Ped best = null;
            float bestDist = maxRange;
            foreach (Ped p in list)
            {
                if (p == null || !p.Exists()) continue;
                float d = p.Position.DistanceTo(me.Position);
                if (d < bestDist) { bestDist = d; best = p; }
            }
            return best;
        }

        private static void PlayCode4Radio()
        {
            AiChat.PlayRadioExchange(
                "callout_code4",
                "Dispatch, Sam forty-four, scene is Code Four, back available.",
                "Copy Sam forty-four, showing you Code Four.",
                "Dispatch, SAM-44, scene is Code 4.",
                "Copy SAM-44, showing you Code 4.",
                true);
        }

        public static void TickSlow()
        {
            if (!PoliceData.OnDuty) return;
            int now = Game.GameTime;

            if (_secondToneAtMs > 0 && now >= _secondToneAtMs)
            {
                _secondToneAtMs = 0;
                if (_secondToneIsCode3) PoliceData.PlayDispatchCode3Tone();
                else PoliceData.PlayRadioAck();
            }

            if (PendingType != CalloutType.None && _pendingExpireMs > 0 && now >= _pendingExpireMs)
            {
                PendingType = CalloutType.None;
                _pendingExpireMs = 0;
                UiRenderer.HideDispatchCard();
                PoliceData.Notify("~y~[DISPATCH]~w~ Call reassigned to another unit.");
                _nextAutoCallTime = now + ComputeNextDelayMs();
            }

            if (ActiveType == CalloutType.None && PendingType == CalloutType.None && AutoCalloutsEnabled && IntervalPreset != 3)
            {
                if (_nextAutoCallTime == 0) _nextAutoCallTime = now + 45000;
                if (now > _nextAutoCallTime) OfferRandomCallout();
            }

            if (ActiveType != CalloutType.None)
            {
                Ped player = Game.Player.Character;
                if (!_sceneSpawned && player.Position.DistanceTo(CallLocation) < 135f)
                {
                    _sceneSpawned = true;
                    SpawnCalloutScene();
                }

                if (_sceneSpawned)
                {
                    int aliveFree = 0;
                    foreach (Ped p in CallSuspects)
                    {
                        if (p != null && p.Exists() && !p.IsDead && !SuspectAndEvidence.IsCuffed(p))
                            aliveFree++;
                    }
                    if (CallSuspects.Count > 0 && aliveFree == 0 && ActiveType != CalloutType.WelfareCheck)
                    {
                        PoliceData.PlayRadioAck();
                        PoliceData.Notify("~g~[CODE 4]~w~ Callout '" + CallTitle + "' resolved!");
                        PlayCode4Radio();
                        EndCallout(false);
                    }
                }
            }
        }

        public static void OfferRandomCallout()
        {
            CalloutType[] types =
            {
                CalloutType.ArmedRobbery,
                CalloutType.StolenSupercar,
                CalloutType.ShotsFired,
                CalloutType.NarcoticsDeal,
                CalloutType.DrunkDriver,
                CalloutType.StolenArmoredTruck,
                CalloutType.DomesticDisturbance,
                CalloutType.PorchPirate,
                CalloutType.SovereignCitizen,
                CalloutType.WelfareCheck,
                CalloutType.Shoplifting,
                CalloutType.SuspiciousPerson,
                CalloutType.PersonWithWeapon,
                CalloutType.HitAndRun
            };
            OfferCallout(types[PoliceData.Rng.Next(types.Length)]);
        }

        public static void OfferCallout(CalloutType type)
        {
            Ped player = Game.Player.Character;
            Vector3 offset = new Vector3(PoliceData.Rng.Next(-380, 380), PoliceData.Rng.Next(-380, 380), 0f);
            if (Math.Abs(offset.X) < 170f) offset.X = offset.X < 0 ? -240f : 240f;
            Vector3 street = World.GetNextPositionOnStreet(player.Position + offset);
            if (street == Vector3.Zero) street = player.Position + player.ForwardVector * 220f;

            PendingType = type;
            CallLocation = street;
            _pendingExpireMs = Game.GameTime + 28000;
            CallIncidentId = string.Format("INC-{0:D4}", PoliceData.Rng.Next(1000, 9999));

            string locLabel = PoliceData.GetFullLocationLabel(street);
            string streetOnly = PoliceData.GetStreetName(street);
            int distM = (int)player.Position.DistanceTo(street);

            if (type == CalloutType.ArmedRobbery)
            {
                CallTenCode = "10-31"; CallPriority = 3;
                CallTitle = "Armed Robbery in Progress";
                CallDetails = "2 armed suspects robbing victim near vehicle. Respond Code 3, backup advised.";
            }
            else if (type == CalloutType.StolenSupercar)
            {
                CallTenCode = "10-851"; CallPriority = 3;
                CallTitle = "Stolen Supercar Pursuit";
                CallDetails = "Stolen RE-7B prototype fleeing at high speed. Intercept Code 3.";
            }
            else if (type == CalloutType.ShotsFired)
            {
                CallTenCode = "10-71"; CallPriority = 3;
                CallTitle = "Shots Fired";
                CallDetails = "Rifle shots fired, 1 civilian reported down. Code 3 + EMS requested.";
            }
            else if (type == CalloutType.NarcoticsDeal)
            {
                CallTenCode = "11-350"; CallPriority = 2;
                CallTitle = "Suspected Narcotics Deal";
                CallDetails = "Caller reports hand-to-hand drug exchange. Question subject or run ID.";
            }
            else if (type == CalloutType.DrunkDriver)
            {
                CallTenCode = "10-55"; CallPriority = 2;
                CallTitle = "Intoxicated Driver";
                CallDetails = "Swerving vehicle nearly struck pedestrians. Conduct stop & DUI test.";
            }
            else if (type == CalloutType.StolenArmoredTruck)
            {
                CallTenCode = "10-99"; CallPriority = 3;
                CallTitle = "Stolen Armored Truck";
                CallDetails = "Hijacked Gruppe Sechs Stockade fleeing. SWAT & Air-1 recommended.";
            }
            else if (type == CalloutType.DomesticDisturbance)
            {
                CallTenCode = "10-16"; CallPriority = 2;
                CallTitle = "Domestic Disturbance";
                CallDetails = "Loud argument turned physical. Separate both parties & question each.";
            }
            else if (type == CalloutType.PorchPirate)
            {
                CallTenCode = "484"; CallPriority = 2;
                CallTitle = "Package Theft";
                CallDetails = "Homeowner saw subject steal a delivery box. Speak with caller & suspect.";
            }
            else if (type == CalloutType.SovereignCitizen)
            {
                CallTenCode = "10-15"; CallPriority = 2;
                CallTitle = "Uncooperative Driver";
                CallDetails = "Driver refusing to ID or exit parked car. Claims to be 'traveling'.";
            }
            else if (type == CalloutType.WelfareCheck)
            {
                CallTenCode = "10-56"; CallPriority = 2;
                CallTitle = "Welfare Check";
                CallDetails = "Neighbor reports person slumped near curb. Check pulse — EMS/Coroner ready.";
            }
            else if (type == CalloutType.Shoplifting)
            {
                CallTenCode = "459.5"; CallPriority = 2;
                CallTitle = "Shoplifting";
                CallDetails = "Store clerk reports suspect walked out with unpaid merchandise.";
            }
            else if (type == CalloutType.SuspiciousPerson)
            {
                CallTenCode = "10-37"; CallPriority = 2;
                CallTitle = "Suspicious Person";
                CallDetails = "Caller says individual is peeking into cars. Make contact & verify ID.";
            }
            else if (type == CalloutType.PersonWithWeapon)
            {
                CallTenCode = "PC 417"; CallPriority = 3;
                CallTitle = "Person With a Knife";
                CallDetails = "Subject brandishing a knife and shouting. Attempt de-escalation or arrest.";
            }
            else
            {
                CallTenCode = "20002"; CallPriority = 2;
                CallTitle = "Hit and Run";
                CallDetails = "Victim's car struck; witness saw fleeing driver nearby. Question witness first.";
            }

            PoliceData.PlayDispatchTone();
            _secondToneAtMs = Game.GameTime + 420;
            _secondToneIsCode3 = CallPriority == 3;

            UiRenderer.ShowDispatchCard(CallTenCode, CallPriority, CallIncidentId, CallTitle,
                locLabel + " (" + distM + "m)", CallDetails, 28000);

            PoliceData.Notify(string.Format("~r~[{0} / CODE {1}]~w~ {2}\n~b~{3}~w~ ({4}m)",
                CallTenCode, CallPriority, CallTitle, locLabel, distM));

            string codeWords = CallPriority == 3 ? "Code Three" : "Code Two";
            AiChat.PlayDispatchOnly(
                "callout_offer",
                "Attention Sam forty-four, we have a " + CallTitle + " near " + streetOnly + ". Respond " + codeWords + ".",
                "911 Dispatch (" + CallTenCode + ")",
                CallTitle + " near " + streetOnly + " (" + codeWords + ").",
                false);

            _nextAutoCallTime = Game.GameTime + ComputeNextDelayMs();
        }

        public static void AcceptPendingCallout()
        {
            if (PendingType == CalloutType.None) OfferRandomCallout();
            ActiveType = PendingType;
            PendingType = CalloutType.None;
            _pendingExpireMs = 0;
            _sceneSpawned = false;
            _suspectTalkStage = 0;
            _witnessTalkStage = 0;
            _calloutEscalated = false;
            _welfareIsDoa = false;
            _welfareIsMedical = false;
            _weaponDropped = false;
            _outcomeRoll = PoliceData.Rng.Next(100);
            UiRenderer.HideDispatchCard();

            if (CallBlip != null && CallBlip.Exists()) CallBlip.Delete();
            CallBlip = World.CreateBlip(CallLocation);
            CallBlip.Color = CallPriority == 3 ? BlipColor.Red : BlipColor.Yellow;
            CallBlip.Name = CallTenCode + " " + CallTitle;
            Function.Call(Hash.SET_BLIP_ROUTE, CallBlip.Handle, true);

            if (ActiveType == CalloutType.PersonWithWeapon || ActiveType == CalloutType.SovereignCitizen)
            {
                bool prevSup = AiChat.SuppressRadio;
                AiChat.SuppressRadio = true;
                try { PartnerAndBackup.DispatchService(ServiceRole.LocalPatrol, 2); }
                finally { AiChat.SuppressRadio = prevSup; }
            }

            PoliceData.PlayRadioAck();
            PoliceData.Notify("~b~[DISPATCH]~w~ Copy " + PoliceData.Callsign + ", en route to " + CallTenCode + " " + CallTitle + ".");
            AiChat.PlayRadioExchange(
                "callout_accept_" + ActiveType.ToString().ToLowerInvariant(),
                "Dispatch, Sam forty-four, copy that, I'm en route to the " + CallTitle + ".",
                "Copy Sam forty-four, showing you en route.",
                "Dispatch, SAM-44 en route to " + CallTitle + ".",
                "Copy SAM-44, showing you en route.",
                true);
        }

        private static Ped SpawnWitness(Vector3 pos, string story)
        {
            Ped w = Ped.CreateRandom(pos);
            if (w != null && w.Exists())
            {
                w.BlockPermanentEvents = true;
                Function.Call(Hash.TASK_TURN_PED_TO_FACE_ENTITY, w.Handle, Game.Player.Character.Handle, -1);
                Blip b = w.AddBlip();
                b.Color = BlipColor.Blue;
                b.Scale = 0.7f;
                b.Name = "Caller / Witness";
                _witnessBlips.Add(b);
                CallWitnesses.Add(w);
                _witnessStory = story;
            }
            return w;
        }

        private static void SpawnCalloutScene()
        {
            CallSuspects.Clear();
            CallWitnesses.Clear();
            CallVehicles.Clear();
            ClearBlips();

            Ped me = Game.Player.Character;
            _suspectTalkStage = 0;
            _witnessTalkStage = 0;
            _calloutEscalated = false;

            _witnessStory = "Officer, I'm the one who called it in. They're right over there — be careful.";
            _suspectIntroLine = "Whoa, hey Officer. What's going on? Did I do something?";
            _suspectFollowLine = "I'm just trying to get home, man. No trouble.";
            _suspectConfrontLine = "Alright fine, maybe I didn't tell you the whole story...";
            _suspectDeEscLine = "Okay, okay! I'm calming down. Just don't shoot.";

            if (ActiveType == CalloutType.ArmedRobbery)
            {
                _suspectMood = PedMood.Hostile;
                Model vm = new Model(VehicleHash.Asea); vm.Request(600);
                Vehicle car = World.CreateVehicle(vm, CallLocation, 90f);
                if (car != null && car.Exists()) CallVehicles.Add(car);
                SpawnWitness(CallLocation + new Vector3(-3.5f, -1.5f, 0f),
                    "They pulled guns on me and took my wallet! One had a submachine gun!");
                for (int i = 0; i < 2; i++)
                {
                    Ped s = Ped.CreateRandom(CallLocation + new Vector3(i * 2.5f, 2f, 0f));
                    if (s != null && s.Exists())
                    {
                        PoliceData.GetOrCreatePedRecord(s, true, true);
                        s.Weapons.Give(i == 0 ? WeaponHash.MicroSMG : WeaponHash.Pistol, 120, true, true);
                        AddSuspectBlip(s); CallSuspects.Add(s);
                        if (_outcomeRoll < 70)
                            Function.Call(Hash.TASK_COMBAT_PED, s.Handle, me.Handle, 0, 16);
                        else
                        {
                            s.BlockPermanentEvents = true;
                            _suspectIntroLine = "Back off, cop! Nobody moves or somebody gets hurt!";
                            _suspectDeEscLine = "Alright man... it ain't worth dying over. I'm dropping it!";
                        }
                    }
                }
                PoliceData.Notify("~r~[10-31]~w~ Suspects on scene — engage or try ~b~De-escalate~w~!");
            }
            else if (ActiveType == CalloutType.StolenSupercar)
            {
                SpawnFleeingVehicle(VehicleHash.RE7B, true, "Stolen Supercar fleeing!");
            }
            else if (ActiveType == CalloutType.StolenArmoredTruck)
            {
                SpawnFleeingVehicle(VehicleHash.Stockade, true, "Stolen Armored Truck fleeing!");
            }
            else if (ActiveType == CalloutType.DrunkDriver)
            {
                Model vm = new Model(VehicleHash.Premier); vm.Request(600);
                Vehicle car = World.CreateVehicle(vm, CallLocation, 0f);
                if (car != null && car.Exists())
                {
                    CallVehicles.Add(car);
                    Ped drv = Ped.CreateRandom(CallLocation + new Vector3(2f, 0f, 0f));
                    if (drv != null && drv.Exists())
                    {
                        drv.SetIntoVehicle(car, VehicleSeat.Driver);
                        PoliceData.GetOrCreatePedRecord(drv, false, false, true);
                        Function.Call(Hash.TASK_VEHICLE_DRIVE_WANDER, drv.Handle, car.Handle, 16f, 786468);
                        AddSuspectBlip(drv); CallSuspects.Add(drv);
                        PoliceData.Notify("~y~[10-55]~w~ Target spotted! Pull them over and run the **Breathalyzer**.");
                    }
                }
            }
            else if (ActiveType == CalloutType.ShotsFired)
            {
                _suspectMood = PedMood.Hostile;
                Ped victim = Ped.CreateRandom(CallLocation);
                if (victim != null && victim.Exists()) victim.Kill();
                for (int i = 0; i < 2; i++)
                {
                    Ped gunman = Ped.CreateRandom(CallLocation + new Vector3(3f + i * 2f, -2f, 0f));
                    if (gunman != null && gunman.Exists())
                    {
                        PoliceData.GetOrCreatePedRecord(gunman, true, true);
                        gunman.Weapons.Give(WeaponHash.CarbineRifle, 150, true, true);
                        Function.Call(Hash.TASK_COMBAT_PED, gunman.Handle, me.Handle, 0, 16);
                        AddSuspectBlip(gunman); CallSuspects.Add(gunman);
                    }
                }
                PoliceData.Notify("~r~[10-71]~w~ Gunmen active! Victim down — treat or call EMS/Coroner.");
            }
            else if (ActiveType == CalloutType.NarcoticsDeal)
            {
                _suspectMood = _outcomeRoll < 50 ? PedMood.Nervous : PedMood.Defensive;
                Ped dealer = Ped.CreateRandom(CallLocation);
                if (dealer != null && dealer.Exists())
                {
                    PedRecord rec = PoliceData.GetOrCreatePedRecord(dealer, _outcomeRoll >= 65, false);
                    rec.HasWarrant = _outcomeRoll >= 45;
                    dealer.BlockPermanentEvents = true;
                    _suspectIntroLine = "Nah man, I was just giving my cousin a ride. I don't sell nothing.";
                    _suspectFollowLine = "Why you checking my pockets? I know my rights!";
                    _suspectConfrontLine = "Alright look, it's just a couple pills for my back pain... I swear.";
                    _suspectDeEscLine = "Fine, fine. I'll cooperate, just don't slam me on the ground.";
                    AddSuspectBlip(dealer); CallSuspects.Add(dealer);
                }
                SpawnWitness(CallLocation + new Vector3(-5f, 3f, 0f),
                    "That guy's been handing little baggies to cars for 20 minutes straight.");
                PoliceData.Notify("~y~[11-350]~w~ On scene! Tap ~b~Use (E)~w~ to talk with AI or use Dispatch Callouts.");
            }
            else if (ActiveType == CalloutType.DomesticDisturbance)
            {
                _suspectMood = _outcomeRoll < 50 ? PedMood.Defensive : PedMood.Intoxicated;
                SpawnWitness(CallLocation - new Vector3(2.2f, 0f, 0f),
                    _outcomeRoll < 50
                        ? "He got drunk, threw my phone into the street, and started screaming in my face!"
                        : "It was just a loud argument, nobody hit anybody — the neighbors overreacted.");
                Ped agg = Ped.CreateRandom(CallLocation + new Vector3(2.2f, 0f, 0f));
                if (agg != null && agg.Exists())
                {
                    PoliceData.GetOrCreatePedRecord(agg, _outcomeRoll >= 70, _outcomeRoll >= 85, _outcomeRoll < 50);
                    agg.BlockPermanentEvents = true;
                    Function.Call(Hash.TASK_TURN_PED_TO_FACE_ENTITY, agg.Handle, me.Handle, -1);
                    _suspectIntroLine = _outcomeRoll < 50
                        ? "She's lying to you, Officer! I barely had two beers and she went crazy!"
                        : "Listen, we just had a bad fight. I'm sorry the neighbors called you out here.";
                    _suspectFollowLine = "I'm not going to jail over an argument! Tell her to give my keys back!";
                    _suspectConfrontLine = "Okay I threw her phone! I messed up, alright? I'll step back.";
                    _suspectDeEscLine = "You're right, Officer... I need to cool off. Let me grab my stuff and leave.";
                    AddSuspectBlip(agg); CallSuspects.Add(agg);
                }
                PoliceData.Notify("~y~[10-16]~w~ Separate & talk to BOTH the caller (blue) and subject (red).");
            }
            else if (ActiveType == CalloutType.PorchPirate)
            {
                _suspectMood = _outcomeRoll < 40 ? PedMood.Nervous : PedMood.Defensive;
                SpawnWitness(CallLocation + new Vector3(-3.5f, 1.5f, 0f),
                    "I saw him on my camera grab an Amazon box off my porch and walk right down the street!");
                Ped thief = Ped.CreateRandom(CallLocation + new Vector3(4.5f, -2.0f, 0f));
                if (thief != null && thief.Exists())
                {
                    PedRecord rec = PoliceData.GetOrCreatePedRecord(thief, _outcomeRoll >= 65, false);
                    rec.FoundItems.Add(new EvidenceItem { Name = "Stolen Delivery Box (Neighbor's Address)", FoundLocation = "Backpack", IsIllegal = true, OwnerName = rec.FullName });
                    thief.BlockPermanentEvents = true;
                    _suspectIntroLine = "A box? Nah, that's MY package! I just picked it up from my buddy's place.";
                    _suspectFollowLine = "Stop following me! I don't gotta prove what's in my bag!";
                    _suspectConfrontLine = "Man, times are tough okay? I saw it sitting there and took it... here.";
                    _suspectDeEscLine = "Alright, I'll give the box back and wait right here.";
                    AddSuspectBlip(thief); CallSuspects.Add(thief);
                }
                PoliceData.Notify("~y~[484]~w~ Question the homeowner (blue) and confront the suspect (red).");
            }
            else if (ActiveType == CalloutType.SovereignCitizen)
            {
                _suspectMood = PedMood.Defensive;
                Model vm = new Model(VehicleHash.Washington); vm.Request(600);
                Vehicle car = World.CreateVehicle(vm, CallLocation, 180f);
                if (car != null && car.Exists())
                {
                    CallVehicles.Add(car);
                    Function.Call(Hash.SET_VEHICLE_HANDBRAKE, car.Handle, true);
                    Ped drv = Ped.CreateRandom(CallLocation + new Vector3(2f, 0f, 0f));
                    if (drv != null && drv.Exists())
                    {
                        drv.SetIntoVehicle(car, VehicleSeat.Driver);
                        PedRecord rec = PoliceData.GetOrCreatePedRecord(drv, _outcomeRoll >= 60, _outcomeRoll >= 85);
                        rec.License = LicenseStatus.Suspended;
                        drv.BlockPermanentEvents = true;
                        _suspectIntroLine = "I'm NOT driving, Officer — I'm TRAVELING. You have no jurisdiction over me!";
                        _suspectFollowLine = "Am I being detained or am I free to go? Call your supervisor right now!";
                        _suspectConfrontLine = "Under the Maritime Flag Act I don't contract with your corporation! Show me the injured party!";
                        _suspectDeEscLine = "Fine... I don't want my window smashed. I'll hand you my ID card.";
                        TrafficStopAndALPR.TargetVehicle = car;
                        TrafficStopAndALPR.TargetDriver = drv;
                        TrafficStopAndALPR.TargetVehicleRec = PoliceData.GetOrCreateVehicleRecord(car, drv);
                        TrafficStopAndALPR.TargetDriverRec = rec;
                        AddSuspectBlip(drv); CallSuspects.Add(drv);
                    }
                }
                PoliceData.Notify("~y~[10-15]~w~ Sovereign citizen in parked car! Walk up & tap ~b~Use (E)~w~.");
            }
            else if (ActiveType == CalloutType.WelfareCheck)
            {
                SpawnWitness(CallLocation + new Vector3(-3.0f, 2.0f, 0f),
                    "He hasn't moved in ten minutes! I yelled at him and he didn't answer!");
                Ped subj = Ped.CreateRandom(CallLocation);
                if (subj != null && subj.Exists())
                {
                    PedRecord rec = PoliceData.GetOrCreatePedRecord(subj, _outcomeRoll >= 82, false, true);
                    AddSuspectBlip(subj); CallSuspects.Add(subj);
                    if (_outcomeRoll < 28)
                    {
                        _welfareIsDoa = true; rec.IsDoa = true; subj.Kill();
                        PoliceData.Notify("~r~[10-56]~w~ Subject unresponsive! Check with **First Aid / EMS / Coroner**.");
                    }
                    else if (_outcomeRoll < 55)
                    {
                        _welfareIsMedical = true; rec.IsDoa = false; subj.Kill();
                        PoliceData.Notify("~y~[10-56]~w~ Subject unconscious! Treat with **Red Medic Bag** or call **EMS**.");
                    }
                    else
                    {
                        _suspectMood = _outcomeRoll >= 82 ? PedMood.Hostile : PedMood.Intoxicated;
                        subj.BlockPermanentEvents = true;
                        _suspectIntroLine = "Huh? Wha... I'm fine man! Just takin' a quick nap on the concrete...";
                        _suspectFollowLine = "I had like three shots... maybe five... okay maybe a whole bottle.";
                        _suspectConfrontLine = "Hey! Don't wake me up like that, I ain't hurting nobody!";
                        _suspectDeEscLine = "Alright thanks Officer... I'll call my brother to pick me up.";
                        PoliceData.Notify("~y~[10-56]~w~ Subject is awake! Question them or run Breathalyzer.");
                    }
                }
            }
            else if (ActiveType == CalloutType.Shoplifting)
            {
                _suspectMood = _outcomeRoll < 45 ? PedMood.Panicked : PedMood.Defensive;
                SpawnWitness(CallLocation + new Vector3(-3.8f, -1.0f, 0f),
                    "He stuffed two liquor bottles and headphones in his jacket and bolted past the register!");
                Ped shop = Ped.CreateRandom(CallLocation + new Vector3(3.0f, 1.5f, 0f));
                if (shop != null && shop.Exists())
                {
                    PedRecord rec = PoliceData.GetOrCreatePedRecord(shop, _outcomeRoll >= 55, false);
                    rec.FoundItems.Add(new EvidenceItem { Name = "Unpaid Liquor & Headphones ($240)", FoundLocation = "Jacket", IsIllegal = true, OwnerName = rec.FullName });
                    shop.BlockPermanentEvents = true;
                    _suspectIntroLine = "I didn't steal anything! Tell that cashier to check the cameras!";
                    _suspectFollowLine = "I just forgot to scan it at self-checkout! My bad!";
                    _suspectConfrontLine = "Okay I took the headphones... please don't arrest me, I'll pay!";
                    _suspectDeEscLine = "Alright man, I'm sorry. Take everything out of my jacket.";
                    AddSuspectBlip(shop); CallSuspects.Add(shop);
                }
                PoliceData.Notify("~y~[459.5]~w~ Talk to clerk (blue) & suspect (red) — watch out for runners!");
            }
            else if (ActiveType == CalloutType.SuspiciousPerson)
            {
                _suspectMood = _outcomeRoll < 35 ? PedMood.Calm : (_outcomeRoll < 70 ? PedMood.Nervous : PedMood.Hostile);
                SpawnWitness(CallLocation + new Vector3(-4.0f, 2.5f, 0f),
                    "Someone's been peering into parked cars with a flashlight for the past few minutes.");
                Ped susp = Ped.CreateRandom(CallLocation + new Vector3(2.0f, -1.0f, 0f));
                if (susp != null && susp.Exists())
                {
                    PedRecord rec = PoliceData.GetOrCreatePedRecord(susp, _outcomeRoll >= 60, _outcomeRoll >= 80);
                    susp.BlockPermanentEvents = true;
                    _suspectIntroLine = _outcomeRoll < 35
                        ? "Oh hey Officer — I dropped my car keys near the bumper, just looking for 'em."
                        : "I'm just waiting for my Uber, bro. Ain't illegal to stand on a public sidewalk.";
                    _suspectFollowLine = "My name? Uh... John Smith. No I don't have my ID on me right now.";
                    _suspectConfrontLine = _outcomeRoll < 35
                        ? "Look, here's my ID and keys. I live right up the block."
                        : "Don't touch me man! You got no probable cause!";
                    _suspectDeEscLine = "Alright, fair enough. Here's my real ID, Officer.";
                    AddSuspectBlip(susp); CallSuspects.Add(susp);
                }
                PoliceData.Notify("~y~[10-37]~w~ Make contact — they might be innocent, wanted, or armed!");
            }
            else if (ActiveType == CalloutType.PersonWithWeapon)
            {
                _suspectMood = PedMood.Hostile;
                SpawnWitness(CallLocation + new Vector3(-5.0f, -2.0f, 0f),
                    "Stay back! He's waving a knife at everyone walking by!");
                Ped knifePed = Ped.CreateRandom(CallLocation + new Vector3(2.0f, 1.0f, 0f));
                if (knifePed != null && knifePed.Exists())
                {
                    PoliceData.GetOrCreatePedRecord(knifePed, true, true);
                    knifePed.Weapons.Give(WeaponHash.Knife, 1, true, true);
                    knifePed.BlockPermanentEvents = true;
                    _suspectIntroLine = "STAY BACK! I'm not going back to that place — stay away from me!";
                    _suspectFollowLine = "Drop the badge! Don't take another step closer!";
                    _suspectConfrontLine = "You think I'm playing?! Come get it then!";
                    _suspectDeEscLine = "Okay... okay, I hear you... I'm dropping the knife. Please help me.";
                    AddSuspectBlip(knifePed); CallSuspects.Add(knifePed);
                    if (_outcomeRoll >= 75)
                        Function.Call(Hash.TASK_COMBAT_PED, knifePed.Handle, me.Handle, 0, 16);
                }
                PoliceData.Notify("~r~[PC 417]~w~ Suspect has a knife! Try **De-escalate** before escalating.");
            }
            else if (ActiveType == CalloutType.HitAndRun)
            {
                SpawnWitness(CallLocation + new Vector3(-3.0f, 0f, 0f),
                    "A guy slammed right into my bumper and took off down the road! His car is beat up!");
                Model vm = new Model(VehicleHash.Blista); vm.Request(600);
                Vehicle vicCar = World.CreateVehicle(vm, CallLocation + new Vector3(-5.5f, 1.5f, 0f), 90f);
                if (vicCar != null && vicCar.Exists())
                {
                    vicCar.EngineHealth = 400f;
                    CallVehicles.Add(vicCar);
                }
                SpawnFleeingVehicle(VehicleHash.Buffalo, false, "Hit & run driver spotted fleeing nearby!");
            }
        }

        public static void QuestionWitness()
        {
            if (ActiveType == CalloutType.None || !_sceneSpawned) { PoliceData.Notify("~y~Arrive on an active callout first."); return; }
            Ped w = GetClosestCallPed(CallWitnesses, 20f);
            if (w == null) { PoliceData.Notify("~y~Move closer to the blue Caller/Witness blip."); return; }
            PlayTalkAnim(w);
            _witnessTalkStage++;
            if (_witnessTalkStage == 1)
                PoliceData.Subtitle("~b~Caller/Witness:~w~ \"" + _witnessStory + "\"", 6000);
            else
                PoliceData.Subtitle("~b~Caller/Witness:~w~ \"Please handle this safely, Officer. I'm willing to give a statement for the report.\"", 5000);
        }

        public static void QuestionSuspect()
        {
            if (ActiveType == CalloutType.None || !_sceneSpawned) { PoliceData.Notify("~y~Arrive on an active callout first."); return; }
            Ped s = GetClosestCallPed(CallSuspects, 22f);
            if (s == null) { PoliceData.Notify("~y~Move closer to the suspect (red blip)."); return; }
            if (s.IsDead) { PoliceData.Notify("~y~Subject is unresponsive — use First Aid / EMS / Coroner."); return; }

            PedRecord rec = PoliceData.GetOrCreatePedRecord(s);
            PoliceData.LastInspectedPed = rec;
            PlayTalkAnim(s);
            _suspectTalkStage++;

            string line = _suspectTalkStage == 1 ? _suspectIntroLine : _suspectFollowLine;
            PoliceData.Subtitle("~y~" + rec.FullName + " (" + _suspectMood + "):~w~ \"" + line + "\"", 6000);

            if (!_calloutEscalated && _suspectTalkStage >= 2 && _suspectMood == PedMood.Hostile && _outcomeRoll >= 70)
                EscalateCalloutSuspect(s, rec);
        }

        public static void DeEscalateSuspect()
        {
            if (ActiveType == CalloutType.None || !_sceneSpawned) { PoliceData.Notify("~y~Arrive on an active callout first."); return; }
            Ped s = GetClosestCallPed(CallSuspects, 22f);
            if (s == null || s.IsDead) { PoliceData.Notify("~y~No active suspect nearby."); return; }

            PedRecord rec = PoliceData.GetOrCreatePedRecord(s);
            PoliceData.LastInspectedPed = rec;
            PlayTalkAnim(s);

            if (ActiveType == CalloutType.PersonWithWeapon && !_weaponDropped && _outcomeRoll < 70)
            {
                _weaponDropped = true;
                s.Weapons.RemoveAll();
                Function.Call(Hash.TASK_HANDS_UP, s.Handle, 30000, Game.Player.Character.Handle, -1, false);
                PoliceData.Subtitle("~g~" + rec.FullName + ":~w~ \"" + _suspectDeEscLine + "\"", 5500);
                PoliceData.Notify("~g~[DE-ESCALATED]~w~ Suspect dropped the weapon and surrendered!");
                return;
            }

            if (_outcomeRoll < 65)
            {
                _suspectMood = PedMood.Calm;
                s.BlockPermanentEvents = true;
                Function.Call(Hash.TASK_HANDS_UP, s.Handle, 25000, Game.Player.Character.Handle, -1, false);
                PoliceData.Subtitle("~g~" + rec.FullName + ":~w~ \"" + _suspectDeEscLine + "\"", 5500);
                PoliceData.Notify("~g~[RP]~w~ Subject calmed down and is cooperating.");
            }
            else
            {
                PoliceData.Subtitle("~r~" + rec.FullName + ":~w~ \"Stop telling me to calm down!\"", 4500);
                EscalateCalloutSuspect(s, rec);
            }
        }

        public static void ConfrontSuspect()
        {
            if (ActiveType == CalloutType.None || !_sceneSpawned) { PoliceData.Notify("~y~Arrive on an active callout first."); return; }
            Ped s = GetClosestCallPed(CallSuspects, 22f);
            if (s == null || s.IsDead) { PoliceData.Notify("~y~No active suspect nearby."); return; }

            PedRecord rec = PoliceData.GetOrCreatePedRecord(s);
            PoliceData.LastInspectedPed = rec;
            PlayTalkAnim(s);

            if (_outcomeRoll < 40)
            {
                PoliceData.Subtitle("~y~" + rec.FullName + ":~w~ \"" + _suspectConfrontLine + "\"", 5500);
                Function.Call(Hash.TASK_HANDS_UP, s.Handle, 25000, Game.Player.Character.Handle, -1, false);
                PoliceData.Notify("~g~[RP]~w~ Suspect confessed & put hands up.");
            }
            else
            {
                PoliceData.Subtitle("~r~" + rec.FullName + ":~w~ \"Forget this, I'm out!\"", 4000);
                EscalateCalloutSuspect(s, rec);
            }
        }

        public static void CheckCalloutSuspectID()
        {
            if (ActiveType == CalloutType.None || !_sceneSpawned) { PoliceData.Notify("~y~No active callout."); return; }
            Ped s = GetClosestCallPed(CallSuspects, 18f);
            if (s == null) { PoliceData.Notify("~y~Move closer to the suspect."); return; }
            PedRecord rec = PoliceData.GetOrCreatePedRecord(s);
            PoliceData.LastInspectedPed = rec;
            if (ActiveType == CalloutType.SovereignCitizen && _outcomeRoll >= 45 && !_calloutEscalated)
            {
                PoliceData.Subtitle("~r~" + rec.FullName + ":~w~ \"I don't consent to ID! Am I being detained?!\"", 4500);
                if (_outcomeRoll >= 75) EscalateCalloutSuspect(s, rec);
                return;
            }
            UiRenderer.ShowDocuments(rec, null, 10000);
            PoliceData.Notify("~b~[ID Check]~w~ " + rec.FullName + (rec.HasWarrant ? " — ~r~WARRANT!" : " — Clear"));
        }

        private static void EscalateCalloutSuspect(Ped s, PedRecord rec)
        {
            if (s == null || !s.Exists() || s.IsDead || SuspectAndEvidence.IsCuffed(s)) return;
            _calloutEscalated = true;
            s.BlockPermanentEvents = false;

            if (s.IsInVehicle() && s.CurrentVehicle != null && s.CurrentVehicle.Exists())
            {
                TrafficStopAndALPR.TargetVehicle = s.CurrentVehicle;
                TrafficStopAndALPR.TargetDriver = s;
                TrafficStopAndALPR.TargetVehicleRec = PoliceData.GetOrCreateVehicleRecord(s.CurrentVehicle, s);
                TrafficStopAndALPR.TargetDriverRec = rec;
                TrafficStopAndALPR.EscalateToPursuit(CallTitle + " — suspect fled in vehicle!");
            }
            else if (rec.IsArmed || ActiveType == CalloutType.PersonWithWeapon || ActiveType == CalloutType.ArmedRobbery)
            {
                if (!s.Weapons.HasWeapon(WeaponHash.Knife) && !s.Weapons.HasWeapon(WeaponHash.Pistol))
                    s.Weapons.Give(rec.HiddenWeapon != WeaponHash.Unarmed ? rec.HiddenWeapon : WeaponHash.Pistol, 90, true, true);
                Function.Call(Hash.TASK_COMBAT_PED, s.Handle, Game.Player.Character.Handle, 0, 16);
                PoliceData.Notify("~r~[ESCALATION]~w~ Suspect attacked! Backup engaging!");
            }
            else
            {
                TrafficStopAndALPR.TargetDriver = s;
                TrafficStopAndALPR.TargetDriverRec = rec;
                s.Task.FleeFrom(Game.Player.Character);
                PoliceData.Notify("~r~[FOOT CHASE]~w~ Suspect bolted on foot!");
                PartnerAndBackup.RedirectBackupToPursuit(s);
            }
        }

        private static void SpawnFleeingVehicle(VehicleHash vh, bool stolen, string msg)
        {
            Model vm = new Model(vh); vm.Request(600);
            Vehicle car = World.CreateVehicle(vm, CallLocation, 0f);
            if (car == null || !car.Exists()) return;
            CallVehicles.Add(car);
            Ped drv = Ped.CreateRandom(CallLocation + new Vector3(2f, 0f, 0f));
            if (drv == null || !drv.Exists()) return;
            drv.SetIntoVehicle(car, VehicleSeat.Driver);
            PedRecord rec = PoliceData.GetOrCreatePedRecord(drv, true, true);
            VehicleRecord vrec = PoliceData.GetOrCreateVehicleRecord(car, drv);
            vrec.IsStolen = stolen;
            CallSuspects.Add(drv);
            TrafficStopAndALPR.TargetVehicle = car;
            TrafficStopAndALPR.TargetDriver = drv;
            TrafficStopAndALPR.TargetVehicleRec = vrec;
            TrafficStopAndALPR.TargetDriverRec = rec;
            TrafficStopAndALPR.EscalateToPursuit(msg);
        }

        private static void AddSuspectBlip(Ped p)
        {
            Blip b = p.AddBlip();
            b.Color = BlipColor.Red;
            b.Scale = 0.78f;
            b.Name = "Callout Suspect";
            _suspectBlips.Add(b);
        }

        private static void ClearBlips()
        {
            foreach (Blip b in _suspectBlips) if (b != null && b.Exists()) b.Delete();
            _suspectBlips.Clear();
            foreach (Blip b in _witnessBlips) if (b != null && b.Exists()) b.Delete();
            _witnessBlips.Clear();
        }

        public static void EndCallout(bool deleteEntities)
        {
            UiRenderer.HideDispatchCard();
            if (CallBlip != null && CallBlip.Exists()) CallBlip.Delete();
            CallBlip = null;
            ClearBlips();
            if (deleteEntities)
            {
                foreach (Ped p in CallSuspects) if (p != null && p.Exists()) p.Delete();
                foreach (Ped w in CallWitnesses) if (w != null && w.Exists()) w.Delete();
                foreach (Vehicle v in CallVehicles) if (v != null && v.Exists()) v.Delete();
            }
            CallSuspects.Clear();
            CallWitnesses.Clear();
            CallVehicles.Clear();
            ActiveType = CalloutType.None;
            PendingType = CalloutType.None;
            CallTitle = "None";
            CallDetails = "No active call.";
            _sceneSpawned = false;
            _nextAutoCallTime = Game.GameTime + ComputeNextDelayMs();
        }

        public static NativeMenu BuildMenu(ObjectPool pool)
        {
            NativeMenu menu = new NativeMenu("Dispatch Callouts", "Realistic RP 911 Calls");
            pool.Add(menu);

            NativeItem qWitness = new NativeItem("~b~RP: Question Caller / Witness", "Talk to the blue-blip witness for story.");
            qWitness.Activated += (s, e) => { menu.Visible = false; QuestionWitness(); };
            menu.Add(qWitness);

            NativeItem qSuspect = new NativeItem("~y~RP: Talk / Question Suspect", "Hear their excuse & mood.");
            qSuspect.Activated += (s, e) => { menu.Visible = false; QuestionSuspect(); };
            menu.Add(qSuspect);

            NativeItem deEsc = new NativeItem("~g~RP: De-escalate / Calm Down", "Talk suspect into cooperating/dropping weapon.");
            deEsc.Activated += (s, e) => { menu.Visible = false; DeEscalateSuspect(); };
            menu.Add(deEsc);

            NativeItem confront = new NativeItem("~r~RP: Confront / Press Story", "Can confess, flee, or attack!");
            confront.Activated += (s, e) => { menu.Visible = false; ConfrontSuspect(); };
            menu.Add(confront);

            NativeItem checkId = new NativeItem("RP: Request Subject ID", "Shows photo ID & checks warrants.");
            checkId.Activated += (s, e) => { menu.Visible = false; CheckCalloutSuspectID(); };
            menu.Add(checkId);

            NativeListItem<string> intervalList = new NativeListItem<string>("Callout Interval", "Time between auto-dispatched calls.",
                new string[] { "Realistic (90-180s)", "Busy (45-90s)", "Slow (3-5 min)", "Manual Only" });
            intervalList.Activated += (s, e) =>
            {
                IntervalPreset = intervalList.SelectedIndex;
                AutoCalloutsEnabled = IntervalPreset != 3;
                _nextAutoCallTime = Game.GameTime + ComputeNextDelayMs();
                PoliceData.Notify("~b~[Dispatch]~w~ Interval: " + intervalList.SelectedItem);
            };
            menu.Add(intervalList);

            NativeItem acceptItem = new NativeItem("Accept / Request New Call", "Accept pending or pull fresh 911 call.");
            acceptItem.Activated += (s, e) => AcceptPendingCallout();
            menu.Add(acceptItem);

            NativeListItem<string> pickCall = new NativeListItem<string>("Trigger Callout", "Launch any of the 14 RP calls now.", CalloutMenuLabels);
            pickCall.Activated += (s, e) =>
            {
                EndCallout(true);
                OfferCallout((CalloutType)(pickCall.SelectedIndex + 1));
                AcceptPendingCallout();
            };
            menu.Add(pickCall);

            NativeItem cancelCall = new NativeItem("Code 4 / Close Callout", "Clear callout & remove GPS route.");
            cancelCall.Activated += (s, e) =>
            {
                if (ActiveType != CalloutType.None) PlayCode4Radio();
                EndCallout(false);
                PoliceData.Notify("~g~Callout cleared (Code 4).");
            };
            menu.Add(cancelCall);

            return menu;
        }
    }
}
