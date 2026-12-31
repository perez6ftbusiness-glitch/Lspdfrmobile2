using System;
using System.Collections.Generic;
using System.IO;
using GTA;
using GTA.Math;
using GTA.Native;

namespace BlueLineLSPDFR
{
    public enum LicenseStatus { Valid, Suspended, Expired, Revoked }
    public enum ReportOutcome { Warning, Citation, Arrest }
    public enum NarcoticType { None, Prescription, Fentanyl, Methamphetamine, Cocaine }
    public enum DutyStatus { OffDuty, Available, Busy, Unavailable }

    public class ChargeDef
    {
        public string Code { get; set; }
        public string Title { get; set; }
        public string Category { get; set; }
        public bool IsFelony { get; set; }
        public int BaseFine { get; set; }
        public int MaxMonths { get; set; }

        public ChargeDef(string code, string title, string category, bool isFelony, int fine, int months)
        {
            Code = code; Title = title; Category = category; IsFelony = isFelony; BaseFine = fine; MaxMonths = months;
        }
    }

    public class EvidenceItem
    {
        public string Name { get; set; }
        public string FoundLocation { get; set; }
        public bool IsIllegal { get; set; }
        public bool IsNarcotic { get; set; }
        public NarcoticType ActualSubstance { get; set; }
        public bool FieldTested { get; set; }
        public string OwnerName { get; set; }
    }

    public class PedRecord
    {
        public int Handle { get; set; }
        public string FullName { get; set; }
        public string Gender { get; set; }
        public string DOB { get; set; }
        public string Address { get; set; }
        public LicenseStatus License { get; set; }
        public string WeaponPermit { get; set; }
        public bool OnProbation { get; set; }
        public bool HasWarrant { get; set; }
        public string WarrantReason { get; set; }
        public string PriorHistory { get; set; }
        public bool IsArmed { get; set; }
        public WeaponHash HiddenWeapon { get; set; }
        public bool WillFleeOrFight { get; set; }
        public bool Searched { get; set; }

        public bool IsIntoxicated { get; set; }
        public double BacLevel { get; set; }
        public string OralSwabResult { get; set; }
        public bool BreathTested { get; set; }
        public bool SwabTested { get; set; }

        public bool MedicalChecked { get; set; }
        public bool IsDoa { get; set; }

        public List<EvidenceItem> FoundItems { get; set; } = new List<EvidenceItem>();
    }

    public class VehicleRecord
    {
        public int Handle { get; set; }
        public string Plate { get; set; }
        public string ModelName { get; set; }
        public string OwnerName { get; set; }
        public string OwnerAddress { get; set; }
        public LicenseStatus OwnerLicense { get; set; }
        public bool RegistrationValid { get; set; }
        public bool InsuranceValid { get; set; }
        public bool IsStolen { get; set; }
        public bool AlprFlagged { get; set; }
        public bool Searched { get; set; }
        public List<EvidenceItem> FoundItems { get; set; } = new List<EvidenceItem>();
    }

    public class CaseReport
    {
        public string CaseNumber { get; set; }
        public string Timestamp { get; set; }
        public string OfficerName { get; set; }
        public string SubjectName { get; set; }
        public string SubjectDOB { get; set; }
        public string Location { get; set; }
        public ReportOutcome Outcome { get; set; }
        public List<ChargeDef> Charges { get; set; } = new List<ChargeDef>();
        public List<EvidenceItem> TaggedEvidence { get; set; } = new List<EvidenceItem>();
        public string Narrative { get; set; }
        public bool CourtResolved { get; set; }
        public string CourtVerdict { get; set; }
        public int TotalFine { get; set; }
        public int TotalMonths { get; set; }
        public int CreatedGameTime { get; set; }
    }

    public static class PoliceData
    {
        public static readonly Random Rng = new Random();

        public static bool OnDuty = false;
        public static DutyStatus CurrentDutyStatus = DutyStatus.OffDuty;
        public static string Callsign = "SAM-44";
        public static string OfficerName = "Sgt. M. Powers";
        public static string AgencyName = "Blaine County Sheriff's Office";

        public static int StopsCount = 0;
        public static int PlatesRunCount = 0;
        public static int AlprHitsCount = 0;
        public static int CitationsCount = 0;
        public static int ArrestsCount = 0;

        // Career & Shift Tracking
        public static int OfficerXP = 0;
        public static int OfficerCash = 0;
        public static int ShiftStops = 0;
        public static int ShiftCitations = 0;
        public static int ShiftArrests = 0;
        public static int ShiftCallouts = 0;
        public static int ShiftPayEarned = 0;
        private static bool _careerLoaded = false;

        public static bool IsOfficerBleeding = false;
        public static int LastOfficerHealth = 200;
        public static float TrafficDensityOverride = -1f;

        public static readonly Dictionary<int, PedRecord> PedCache = new Dictionary<int, PedRecord>();
        public static readonly Dictionary<int, VehicleRecord> VehicleCache = new Dictionary<int, VehicleRecord>();
        public static readonly List<VehicleRecord> RecentAlprHits = new List<VehicleRecord>();
        public static readonly List<CaseReport> Reports = new List<CaseReport>();
        public static readonly List<EvidenceItem> TrunkEvidenceLocker = new List<EvidenceItem>();

        public static PedRecord LastInspectedPed = null;
        public static VehicleRecord LastInspectedVehicle = null;
        public static string LastPursuitSummary = "None";

        private static readonly string[] CareerPaths =
        {
            @"scripts\BlueLineLSPDFR\career.txt",
            @"scripts\career.txt",
            @"mods\scripthook\scripts\BlueLineLSPDFR\career.txt"
        };

        public static string GetRankTitle(int xp)
        {
            if (xp >= 7000) return "Captain";
            if (xp >= 4000) return "Lieutenant";
            if (xp >= 2200) return "Sergeant";
            if (xp >= 1200) return "Corporal";
            if (xp >= 600) return "Senior Deputy";
            if (xp >= 250) return "Deputy II";
            return "Deputy I";
        }

        public static void LoadCareer()
        {
            if (_careerLoaded) return;
            _careerLoaded = true;
            foreach (string path in CareerPaths)
            {
                try
                {
                    if (!File.Exists(path)) continue;
                    string[] parts = File.ReadAllText(path).Trim().Split('|');
                    if (parts.Length >= 2)
                    {
                        int xp, cash;
                        if (int.TryParse(parts[0], out xp)) OfficerXP = Math.Max(0, xp);
                        if (int.TryParse(parts[1], out cash)) OfficerCash = Math.Max(0, cash);
                        return;
                    }
                }
                catch { }
            }
        }

        public static void SaveCareer()
        {
            try
            {
                string target = @"scripts\BlueLineLSPDFR\career.txt";
                if (!Directory.Exists(@"scripts\BlueLineLSPDFR"))
                {
                    if (Directory.Exists(@"scripts")) target = @"scripts\career.txt";
                    else Directory.CreateDirectory(@"scripts\BlueLineLSPDFR");
                }
                File.WriteAllText(target, OfficerXP + "|" + OfficerCash);
            }
            catch { }
        }

        public static void ResetShiftStats()
        {
            LoadCareer();
            ShiftStops = 0;
            ShiftCitations = 0;
            ShiftArrests = 0;
            ShiftCallouts = 0;
            ShiftPayEarned = 0;
        }

        public static void AwardCareer(int xp, int pay, string reason)
        {
            LoadCareer();
            string oldRank = GetRankTitle(OfficerXP);
            OfficerXP += xp;
            OfficerCash += pay;
            ShiftPayEarned += pay;
            SaveCareer();

            Notify(string.Format("~g~[+{0} XP | +${1}]~w~ {2}", xp, pay, reason));
            string newRank = GetRankTitle(OfficerXP);
            if (newRank != oldRank)
            {
                PlayRadioAck();
                Notify("~y~[PROMOTION!]~w~ Congratulations! Promoted to ~b~" + newRank + "~w~!");
            }
        }

        public static readonly List<ChargeDef> PenalCode = new List<ChargeDef>
        {
            new ChargeDef("VC 21703", "Following too closely", "Moving Violations", false, 238, 0),
            new ChargeDef("VC 22350", "Unsafe speed for conditions", "Moving Violations", false, 280, 0),
            new ChargeDef("VC 22349(a)", "Speeding over 65 mph", "Moving Violations", false, 360, 0),
            new ChargeDef("VC 14601.1(a)", "Driving on suspended license", "Moving Violations", false, 650, 3),
            new ChargeDef("VC 4000(a)", "Expired/unregistered vehicle", "Moving Violations", false, 290, 0),
            new ChargeDef("VC 26708", "Illegal underglow / window tint", "Moving Violations", false, 195, 0),
            new ChargeDef("VC 23152(a)", "Driving Under the Influence (DUI)", "DUI", false, 2200, 6),
            new ChargeDef("VC 23152(b)", "DUI — BAC 0.08% or higher", "DUI", false, 2500, 9),
            new ChargeDef("VC 23152(f)", "DUI — Under influence of drugs", "DUI", false, 2400, 9),
            new ChargeDef("VC 23103", "Reckless driving", "Felony Traffic", false, 1000, 6),
            new ChargeDef("VC 2800.2", "Felony reckless evading", "Felony Traffic", true, 5000, 24),
            new ChargeDef("VC 2800.1", "Evading a peace officer", "Felony Traffic", false, 1200, 12),
            new ChargeDef("VC 10851(a)", "Vehicle theft / GTA", "Felony Traffic", true, 4000, 36),
            new ChargeDef("PC 245(a)(2)", "Assault with a firearm", "Serious Offenses", true, 7500, 48),
            new ChargeDef("PC 417(a)(2)", "Brandishing a firearm / menacing", "Weapons", false, 1500, 12),
            new ChargeDef("PC 29800", "Prohibited firearm possession", "Weapons", true, 3500, 24),
            new ChargeDef("HS 11350", "Possession of controlled substance", "Narcotics", false, 1000, 12),
            new ChargeDef("HS 11370.1(a)", "Drug possession while armed", "Narcotics", true, 6000, 48),
            new ChargeDef("PC 148(a)(1)", "Resisting / obstructing officer", "Public Order", false, 1000, 12),
            new ChargeDef("PC 211", "Armed robbery", "Serious Offenses", true, 10000, 60),
            new ChargeDef("PC 647(f)", "Public intoxication", "Public Order", false, 500, 2)
        };

        private static readonly string[] FirstNamesMale = { "Jim", "Colin", "Jelmur", "Lance", "Evan", "Gussie", "Marcus", "Derek", "Tyler", "Carlos", "Devon", "Cole", "Nathan", "Andre" };
        private static readonly string[] FirstNamesFemale = { "Jessica", "Damen", "Rachel", "Michelle", "Megan", "Elena", "Tasha", "Chloe", "Brianna", "Sofia", "Nicole", "Maya" };
        private static readonly string[] LastNames = { "Kaput", "Henderson", "Fudd", "Black", "Woods", "Lewis", "Oleary", "Moore", "Vargas", "Morrison", "Reyes", "Keller", "Santos", "Carter" };
        private static readonly string[] Streets = { "371 Ginger St", "812 Great Ocean Hwy", "1240 Panorama Dr", "374 Galilio Ave", "224 Vespucci Blvd", "560 Olympic Fwy", "48 Alta St", "910 Vinewood Blvd" };

        private static readonly Dictionary<string, string> ZoneNames = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            { "ROCKF", "Rockford Hills" }, { "VINE", "Vinewood" }, { "WVINE", "West Vinewood" }, { "DTVINE", "Downtown Vinewood" },
            { "BURTON", "Burton" }, { "HAWICK", "Hawick" }, { "ALTA", "Alta" }, { "PBOX", "Pillbox Hill" },
            { "DOWNT", "Downtown" }, { "LEGION", "Legion Square" }, { "STRAW", "Strawberry" }, { "DAVIS", "Davis" },
            { "RANCHO", "Rancho" }, { "CHAMH", "Chamberlain Hills" }, { "LAMESA", "La Mesa" }, { "CYPRE", "Cypress Flats" },
            { "MORN", "Morningwood" }, { "DELPE", "Del Perro" }, { "BEACH", "Vespucci Beach" }, { "VESP", "Vespucci" },
            { "VCANA", "Vespucci Canals" }, { "KOREAT", "Little Seoul" }, { "MIRR", "Mirror Park" }, { "TEXTI", "Textile City" },
            { "SKID", "Mission Row" }, { "SANDY", "Sandy Shores" }, { "GRAPES", "Grapeseed" }, { "PALETO", "Paleto Bay" },
            { "HARMO", "Harmony" }, { "DESRT", "Grand Senora Desert" }, { "AIRP", "LSIA" }, { "EBURO", "El Burro Heights" },
            { "MURRI", "Murrieta Heights" }, { "RGLEN", "Richman Glen" }, { "RICHM", "Richman" }, { "GOLF", "GWC Golfing Society" }
        };

        public static PedRecord GetOrCreatePedRecord(Ped ped, bool forceHostile = false, bool forceArmed = false, bool forceDui = false)
        {
            if (ped == null || !ped.Exists()) return null;
            PedRecord existing;
            if (PedCache.TryGetValue(ped.Handle, out existing)) return existing;

            bool female = ped.Gender == Gender.Female;
            string fn = female ? FirstNamesFemale[Rng.Next(FirstNamesFemale.Length)] : FirstNamesMale[Rng.Next(FirstNamesMale.Length)];
            string ln = LastNames[Rng.Next(LastNames.Length)];
            int year = Rng.Next(1972, 2005); int month = Rng.Next(1, 13); int day = Rng.Next(1, 29);

            int licRoll = Rng.Next(100);
            LicenseStatus lic = LicenseStatus.Valid;
            if (licRoll < 18) lic = LicenseStatus.Suspended;
            else if (licRoll < 26) lic = LicenseStatus.Expired;
            else if (licRoll < 30) lic = LicenseStatus.Revoked;

            bool warrant = forceHostile || Rng.Next(100) < 12;
            bool probation = warrant || Rng.Next(100) < 15;
            bool armed = forceArmed || (warrant && Rng.Next(100) < 65) || Rng.Next(100) < 10;

            int duiRoll = Rng.Next(100);
            double bac = 0.00; bool intox = false;
            if (forceDui || duiRoll < 20) { bac = Math.Round(0.08 + Rng.NextDouble() * 0.16, 2); intox = true; }
            else if (duiRoll < 32) { bac = Math.Round(0.02 + Rng.NextDouble() * 0.05, 2); }

            string swab = "Negative";
            int swabRoll = Rng.Next(100);
            if (swabRoll < 6) swab = "Fentanyl";
            else if (swabRoll < 11) swab = "Methamphetamine";
            else if (swabRoll < 15) swab = "Cocaine";
            else if (swabRoll < 20) swab = "THC";

            PedRecord rec = new PedRecord
            {
                Handle = ped.Handle, FullName = fn + " " + ln, Gender = female ? "Female" : "Male",
                DOB = string.Format("{0:D4}-{1:D2}-{2:D2}", year, month, day), Address = Streets[Rng.Next(Streets.Length)],
                License = lic, WeaponPermit = Rng.Next(100) < 12 ? "Valid CCW" : "None",
                OnProbation = probation, HasWarrant = warrant,
                WarrantReason = warrant ? (Rng.Next(2) == 0 ? "Failure to Appear (PC 853.7)" : "Probation Violation (PC 1203.2)") : "None",
                PriorHistory = probation ? "Prior arrest: Brandishing / Traffic violations" : (intox ? "1 prior DUI warning, 2 traffic stops" : "2 prior traffic stops, no warrants"),
                IsArmed = armed,
                HiddenWeapon = armed ? (Rng.Next(2) == 0 ? WeaponHash.Pistol : WeaponHash.CombatPistol) : WeaponHash.Unarmed,
                WillFleeOrFight = forceHostile || (warrant && Rng.Next(100) < 55) || (lic == LicenseStatus.Suspended && Rng.Next(100) < 25),
                IsIntoxicated = intox, BacLevel = bac, OralSwabResult = swab,
                IsDoa = Rng.Next(100) < 45
            };

            int itemRoll = Rng.Next(100);
            if (armed) rec.FoundItems.Add(new EvidenceItem { Name = "Beretta 92FS (9mm Pistol)", FoundLocation = "Waistband", IsIllegal = rec.WeaponPermit == "None", OwnerName = rec.FullName });
            if (itemRoll < 30 || forceHostile)
            {
                NarcoticType sub = Rng.Next(100) < 50 ? NarcoticType.Fentanyl : (Rng.Next(2) == 0 ? NarcoticType.Methamphetamine : NarcoticType.Prescription);
                rec.FoundItems.Add(new EvidenceItem { Name = "Clear baggie with 5 unmarked tablets", FoundLocation = "Right front pocket", IsIllegal = sub != NarcoticType.Prescription, IsNarcotic = true, ActualSubstance = sub, OwnerName = rec.FullName });
            }
            else if (intox) rec.FoundItems.Add(new EvidenceItem { Name = "Open beer can / bottle", FoundLocation = "Console / pocket", IsIllegal = true, OwnerName = rec.FullName });
            else rec.FoundItems.Add(new EvidenceItem { Name = "Cracked phone & wallet", FoundLocation = "Pocket", IsIllegal = false, OwnerName = rec.FullName });

            PedCache[ped.Handle] = rec;
            return rec;
        }

        public static VehicleRecord GetOrCreateVehicleRecord(Vehicle veh, Ped driver = null)
        {
            if (veh == null || !veh.Exists()) return null;
            VehicleRecord existing;
            if (VehicleCache.TryGetValue(veh.Handle, out existing)) return existing;

            PedRecord driverRec = driver != null && driver.Exists() ? GetOrCreatePedRecord(driver) : null;
            bool borrowedCar = driverRec != null && Rng.Next(100) < 20;
            bool stolen = Rng.Next(100) < 8;
            string ownerName = driverRec != null && !borrowedCar ? driverRec.FullName : FirstNamesMale[Rng.Next(FirstNamesMale.Length)] + " " + LastNames[Rng.Next(LastNames.Length)];
            LicenseStatus ownerLic = driverRec != null && !borrowedCar ? driverRec.License : (Rng.Next(100) < 25 ? LicenseStatus.Suspended : LicenseStatus.Valid);

            string plate = Function.Call<string>(Hash.GET_VEHICLE_NUMBER_PLATE_TEXT, veh.Handle);
            if (string.IsNullOrWhiteSpace(plate)) plate = string.Format("{0:D2}{1}{2}{3:D3}", Rng.Next(10, 99), (char)Rng.Next('A', 'Z'), (char)Rng.Next('A', 'Z'), Rng.Next(100, 999));

            VehicleRecord vrec = new VehicleRecord
            {
                Handle = veh.Handle, Plate = plate.Trim(), ModelName = veh.DisplayName ?? "Vehicle",
                OwnerName = ownerName, OwnerAddress = Streets[Rng.Next(Streets.Length)],
                OwnerLicense = ownerLic, RegistrationValid = Rng.Next(100) > 12, InsuranceValid = Rng.Next(100) > 10, IsStolen = stolen
            };

            int carRoll = Rng.Next(100);
            if (carRoll < 22) vrec.FoundItems.Add(new EvidenceItem { Name = "Glass tube coated in white residue", FoundLocation = "Back right seat", IsIllegal = true, IsNarcotic = true, ActualSubstance = NarcoticType.Methamphetamine, OwnerName = ownerName });
            if (carRoll < 45) vrec.FoundItems.Add(new EvidenceItem { Name = "Empty liquor bottle & leather gloves", FoundLocation = "Passenger floorboard", IsIllegal = false, OwnerName = ownerName });

            VehicleCache[veh.Handle] = vrec;
            return vrec;
        }

        public static void FileReport(CaseReport report)
        {
            if (string.IsNullOrEmpty(report.CaseNumber)) report.CaseNumber = string.Format("R26-{0:D5}", Rng.Next(10000, 99999));
            report.Timestamp = DateTime.Now.ToString("HH:mm");
            report.CreatedGameTime = Game.GameTime;
            int fine = 0; int months = 0;
            foreach (ChargeDef c in report.Charges) { fine += c.BaseFine; months += c.MaxMonths; }
            report.TotalFine = fine; report.TotalMonths = months;
            if (report.Outcome == ReportOutcome.Citation)
            {
                CitationsCount++; ShiftCitations++;
                AwardCareer(45, 110, "Citation Filed");
            }
            else if (report.Outcome == ReportOutcome.Arrest)
            {
                ArrestsCount++; ShiftArrests++;
                AwardCareer(95, 240, "Arrest & Booking");
            }
            else
            {
                ShiftStops++;
                AwardCareer(25, 60, "Warning / Contact");
            }
            Reports.Insert(0, report);
        }

        public static void ProcessCourtDocket()
        {
            int now = Game.GameTime;
            for (int i = 0; i < Reports.Count; i++)
            {
                CaseReport r = Reports[i];
                if (!r.CourtResolved && r.Outcome != ReportOutcome.Warning && (now - r.CreatedGameTime) > 25000)
                {
                    r.CourtResolved = true;
                    if (r.Charges.Count == 0) r.CourtVerdict = "Dismissed / No Charges";
                    else
                    {
                        int actualMonths = r.TotalMonths > 0 ? Math.Max(1, (int)(r.TotalMonths * (0.65 + Rng.NextDouble() * 0.35))) : 0;
                        int actualFine = r.TotalFine > 0 ? (int)(r.TotalFine * (0.75 + Rng.NextDouble() * 0.25)) : 0;
                        r.CourtVerdict = actualMonths > 0 ? string.Format("Convicted - ${0:N0} fine, {1} months prison", actualFine, actualMonths) : string.Format("Guilty / Fine Paid - ${0:N0}", actualFine);
                    }
                    Notify("~b~[Court Docket]~w~ Case " + r.CaseNumber + " (" + r.SubjectName + "): " + r.CourtVerdict);
                }
            }
        }

        public static void Notify(string message)
        {
            Function.Call((Hash)0x202709F4C58A0424, "STRING");
            Function.Call((Hash)0x6C188BE134E074AA, message);
            Function.Call((Hash)0x2ED7843F8F801023, false, true);
        }

        public static void Subtitle(string message, int durationMs = 3500)
        {
            Function.Call((Hash)0xB87A37EEB3467E5D, "STRING");
            Function.Call((Hash)0x6C188BE134E074AA, message);
            Function.Call((Hash)0x9D77056A5306475B, durationMs, true);
        }

        public static void ShowHelpThisFrame(string message)
        {
            Function.Call((Hash)0x8509B634FBE7DA11, "STRING");
            Function.Call((Hash)0x6C188BE134E074AA, message);
            Function.Call((Hash)0x238FFE5C7B0498A6, 0, false, false, -1);
        }

        public static void PlayRadioBeep() { Function.Call(Hash.PLAY_SOUND_FRONTEND, -1, "Click", "DLC_HEIST_HACKING_SNAKE_SOUNDS", false); }
        public static void PlayRadioAck() { Function.Call(Hash.PLAY_SOUND_FRONTEND, -1, "CONFIRM_BEEP", "HUD_MINI_GAME_SOUNDSET", false); }
        public static void PlayDispatchTone() { Function.Call(Hash.PLAY_SOUND_FRONTEND, -1, "5_Second_Timer", "DLC_HEIST_GENERAL_FRONTEND_SOUNDS", false); }
        public static void PlayDispatchCode3Tone() { Function.Call(Hash.PLAY_SOUND_FRONTEND, -1, "Event_Start_Text", "GTAO_FM_Events_Soundset", false); }
        public static void PlayAlprAlertSound() { Function.Call(Hash.PLAY_SOUND_FRONTEND, -1, "Pin_Good", "DLC_HEIST_BIOLAB_PREP_HACKING_SOUNDS", false); }

        public static void PlayBreathalyzerBeep(bool overLimit)
        {
            Function.Call(Hash.PLAY_SOUND_FRONTEND, -1, overLimit ? "Beep_Red" : "Beep_Green", "DLC_HEIST_HACKING_SNAKE_SOUNDS", false);
        }

        public static bool IsControlPressed(Control ctrl) { return Function.Call<bool>((Hash)0xF3A21BCD95725A4A, 0, (int)ctrl); }
        public static bool IsControlJustPressed(Control ctrl) { return Function.Call<bool>((Hash)0x580417101DDB492F, 0, (int)ctrl); }

        public static string GetStreetName(Vector3 pos)
        {
            OutputArgument streetHash = new OutputArgument(); OutputArgument crossHash = new OutputArgument();
            Function.Call(Hash.GET_STREET_NAME_AT_COORD, pos.X, pos.Y, pos.Z, streetHash, crossHash);
            string s1 = Function.Call<string>(Hash.GET_STREET_NAME_FROM_HASH_KEY, streetHash.GetResult<int>());
            return string.IsNullOrEmpty(s1) ? "Route 1" : s1;
        }

        public static string GetFullLocationLabel(Vector3 pos)
        {
            OutputArgument streetHash = new OutputArgument(); OutputArgument crossHash = new OutputArgument();
            Function.Call(Hash.GET_STREET_NAME_AT_COORD, pos.X, pos.Y, pos.Z, streetHash, crossHash);
            string s1 = Function.Call<string>(Hash.GET_STREET_NAME_FROM_HASH_KEY, streetHash.GetResult<int>());
            string s2 = Function.Call<string>(Hash.GET_STREET_NAME_FROM_HASH_KEY, crossHash.GetResult<int>());
            string zoneCode = Function.Call<string>(Hash.GET_NAME_OF_ZONE, pos.X, pos.Y, pos.Z);
            string zone;
            if (string.IsNullOrEmpty(zoneCode) || !ZoneNames.TryGetValue(zoneCode, out zone)) zone = "Los Santos";
            if (!string.IsNullOrEmpty(s1) && !string.IsNullOrEmpty(s2)) return s1 + " / " + s2 + " • " + zone;
            if (!string.IsNullOrEmpty(s1)) return s1 + " • " + zone;
            return zone;
        }

        public static void SetAsCop(Ped ped)
        {
            if (ped == null || !ped.Exists()) return;
            Function.Call(Hash.SET_PED_AS_COP, ped.Handle, true);
            ped.RelationshipGroup = Game.Player.Character.RelationshipGroup;
        }

        public static void SetAsScriptedOfficer(Ped ped)
        {
            if (ped == null || !ped.Exists()) return;
            ped.RelationshipGroup = Game.Player.Character.RelationshipGroup;
        }

        public static Ped SpawnCopPed(Vector3 pos, float heading)
        {
            Model copModel = new Model(PedHash.Cop01SMY); copModel.Request(500);
            Ped p = World.CreatePed(copModel, pos, heading);
            if (p != null && p.Exists())
            {
                SetAsCop(p); p.Armor = 100;
                p.Weapons.Give(WeaponHash.CombatPistol, 120, false, true);
                p.Weapons.Give(WeaponHash.StunGun, 1, true, true);
            }
            return p;
        }
    }
}
